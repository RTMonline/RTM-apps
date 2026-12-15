using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using AOSharp.Bootstrap.IPC;
using EasyHook;
using RTMsharp.Models;

namespace RTMsharp.Services;

/// <summary>
/// The real injection pipeline, matching AOSharp.Profile.Inject (token 0x0600007c): inject the
/// bootstrap into the running Anarchy Online client with EasyHook, open the IPC channel, and send the
/// enabled plugin paths for the bootstrap to load. Requires the live 32-bit client — so it is only
/// reached when a client PID is found (never during the headless build checks).
/// </summary>
public static class InjectionService
{
    public const string BootstrapLibrary = "AOSharp.Bootstrap.dll";
    public const int IpcConnectTimeoutMs = 10000;

    /// <summary>
    /// Headless modes (--self-test, --screenshot) set this: nothing may reach EasyHook or a client's
    /// IPC channel, even when a real game client is running. InjectOrReload throws instead.
    /// </summary>
    public static bool Offline { get; set; }

    /// <summary>
    /// The client already has an AOSharp bootstrap attached that this RTMsharp didn't inject (another
    /// RTMsharp, AOSharp itself, or an earlier run). The bootstrap accepts one IPC connection, ever, so
    /// it can't be taken over, and a second EasyHook inject fails (STATUS_INTERNAL_ERROR, code 15).
    /// </summary>
    public sealed class AlreadyAttachedException : InvalidOperationException
    {
        public AlreadyAttachedException(string message) : base(message) { }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern bool WaitNamedPipe(string name, uint timeoutMs);

    public enum PipeState { None, Listening, Busy }

    /// <summary>
    /// State of the named pipe <paramref name="name"/>: None (no such pipe), Listening (a server waits
    /// for a client) or Busy (every instance has a client connected). Never connects to it.
    /// </summary>
    public static PipeState GetPipeState(string name)
    {
        // 1 ms, not 0: 0 means "the pipe's default timeout".
        if (WaitNamedPipe(@"\\.\pipe\" + name, 1)) return PipeState.Listening;
        int err = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
        return err == 2 /* ERROR_FILE_NOT_FOUND */ ? PipeState.None : PipeState.Busy;
    }

    /// <summary>
    /// The bootstrap opens a pipe named after the pid (the channel RTMsharp passes) and closes it when
    /// its launcher disconnects, so an existing pipe means a bootstrap is live in that client.
    /// </summary>
    public static PipeState BootstrapPipe(int pid) => GetPipeState(pid.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// The enabled plugins' file paths for a profile — the exact payload the bootstrap loads over IPC
    /// (LoadAssemblyMessage.Assemblies).
    /// </summary>
    public static IReadOnlyList<string> ResolveEnabledPluginPaths(AppConfig config, Profile? profile)
    {
        if (profile is null) return Array.Empty<string>();
        return profile.EnabledPlugins
            .Where(config.Plugins.ContainsKey)
            .Select(id => config.Plugins[id].Path)
            .ToList();
    }

    /// <summary>
    /// Inject the bootstrap into <paramref name="pid"/> and send the plugin list. Returns the connected
    /// IPC client (keep it to Eject later). Throws if EasyHook/the client reject the injection.
    /// </summary>
    public static IPCClient Inject(int pid, IReadOnlyList<string> pluginPaths)
    {
        string channel = pid.ToString(CultureInfo.InvariantCulture);

        // Absolute path to the bootstrap (robust regardless of the working directory).
        string lib = Path.Combine(AppContext.BaseDirectory, BootstrapLibrary);
        if (!File.Exists(lib))
            throw new FileNotFoundException("Bootstrap not found next to RTMsharp.", lib);

        // Same call AOSharp makes: attach to the running client by PID and inject the bootstrap DLL.
        RemoteHooking.Inject(pid, lib, string.Empty, new object[] { channel });

        var ipc = new IPCClient(channel);
        ipc.Connect(IpcConnectTimeoutMs);
        ipc.Send(new LoadAssemblyMessage { Assemblies = pluginPaths.ToList() });

        AppLog.Write($"Injected {pluginPaths.Count} plugin(s) into pid {pid}.");
        return ipc;
    }

    /// <summary>
    /// Inject a client, or — if RTMsharp already injected it — re-send the plugin list over the open
    /// channel, which makes the bootstrap unload its plugin AppDomain and load the new set (a live
    /// reload, no second bootstrap). Returns true when it was a reload. Throws on failure.
    /// With <paramref name="shadowCopy"/>, the game loads fresh copies (see ShadowCopyService) so the
    /// originals stay unlocked and can be rebuilt.
    /// </summary>
    public static bool InjectOrReload(int pid, string character, IReadOnlyList<string> pluginPaths, bool shadowCopy = false)
    {
        if (Offline)
            throw new InvalidOperationException($"Offline mode (self-test/screenshot): not injecting pid {pid}.");

        // Manual Inject (UI), auto-inject (timer) and auto-reload (file watcher) can race.
        lock (InjectLock)
            return InjectOrReloadLocked(pid, character, pluginPaths, shadowCopy);
    }

    private static readonly object InjectLock = new object();

    private static IReadOnlyList<string> PrepareLoad(IReadOnlyList<string> pluginPaths, bool shadowCopy)
    {
        if (!shadowCopy) return pluginPaths;
        // Delete generations nobody loads any more (the one before the current is usually unlocked by now).
        ShadowCopyService.Cleanup(InjectionSessions.All().SelectMany(s => s.LoadedPaths));
        return ShadowCopyService.Prepare(pluginPaths);
    }

    private static bool InjectOrReloadLocked(int pid, string character, IReadOnlyList<string> pluginPaths, bool shadowCopy)
    {
        if (InjectionSessions.TryGet(pid, out var existing))
        {
            try
            {
                var load = PrepareLoad(pluginPaths, shadowCopy);
                existing.Ipc.Send(new LoadAssemblyMessage { Assemblies = load.ToList() });
                existing.Plugins = pluginPaths;
                existing.LoadedPaths = load;
                existing.PluginsFor = character; // whose set is loaded now; Character tracks the window title
                InjectionSessions.RaiseChanged();
                AppLog.Write($"Reloaded {pluginPaths.Count} plugin(s) in pid {pid} ({character}){(shadowCopy ? " from shadow copies" : "")}.");
                return true;
            }
            catch (Exception ex)
            {
                // Channel is dead (bootstrap gone) — forget it and inject fresh below.
                AppLog.Write($"Reload failed for pid {pid}, re-injecting: {ex.Message}");
                InjectionSessions.Eject(pid);
            }
        }

        // Not ours, but a bootstrap is already in there: injecting again would fail inside EasyHook.
        switch (BootstrapPipe(pid))
        {
            case PipeState.Busy:
                throw new AlreadyAttachedException(
                    $"Client pid {pid} already has AOSharp plugins attached by another launcher (another RTMsharp window or AOSharp). "
                    + "Use that launcher, or close it (the plugins unload when it disconnects), then inject again.");
            case PipeState.Listening:
                throw new AlreadyAttachedException(
                    $"Client pid {pid} has an AOSharp bootstrap waiting from an earlier inject that never connected. "
                    + "Restart that game client, then inject again.");
        }

        EnsureCoreInGameFolder(GameFolder(pid));
        var loaded = PrepareLoad(pluginPaths, shadowCopy);
        var ipc = Inject(pid, loaded);
        InjectionSessions.Add(new InjectionSession(pid, character, ipc, pluginPaths, loaded));
        return false;
    }

    /// <summary>The folder the AO client runs from (where the bootstrap loads AOSharp.Core.dll).</summary>
    public static string GameFolder(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return Path.GetDirectoryName(p.MainModule?.FileName ?? "") ?? "";
        }
        catch { return ""; }
    }

    // The complete AOSharp runtime the injected bootstrap resolves from the GAME folder: the bootstrap
    // itself (the "plugins" sub-AppDomain loads PluginProxy from it), Core, and all their dependencies.
    private static readonly string[] GameFolderFiles =
    {
        "AOSharp.Bootstrap.dll", "AOSharp.Bootstrap.dll.config", "AOSharp.Common.dll",
        "AOSharp.Core.dll", "AOSharp.Core.dll.config", "EasyHook.dll", "EasyHook32.dll",
        "Serilog.dll", "Serilog.Sinks.File.dll", "Serilog.Sinks.Console.dll", "Serilog.Sinks.Debug.dll",
        "Newtonsoft.Json.dll", "HtmlAgilityPack.dll", "System.Memory.dll", "System.Buffers.dll",
        "System.Runtime.CompilerServices.Unsafe.dll", "System.Threading.Tasks.Extensions.dll",
        "System.Diagnostics.DiagnosticSource.dll", "System.Threading.Channels.dll", "System.Numerics.Vectors.dll"
    };

    /// <summary>
    /// Inside the game, the bootstrap resolves AOSharp.Core/Bootstrap and all their dependencies from the
    /// GAME folder (the injected process's AppDomain base). If any are missing, plugins fail to load with
    /// 0x80070002. Seed the complete set from RTMsharp's own folder — copying only files that are missing,
    /// so a working AOSharp install is never overwritten. Returns true if anything was copied.
    /// </summary>
    public static bool EnsureCoreInGameFolder(string gameDir)
    {
        if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir)) return false;
        int copied = 0;
        foreach (var name in GameFolderFiles)
        {
            try
            {
                var src = Path.Combine(AppContext.BaseDirectory, name);
                var dst = Path.Combine(gameDir, name);
                if (File.Exists(src) && !File.Exists(dst)) { File.Copy(src, dst); copied++; }
            }
            catch (Exception ex) { AppLog.Write($"Could not copy {name} to game folder (try running as admin): {ex.Message}"); }
        }
        if (copied > 0) AppLog.Write($"Seeded {copied} AOSharp file(s) into the game folder: {gameDir}");
        return copied > 0;
    }

    /// <summary>
    /// What the bootstrap logged (in the game folder) since <paramref name="since"/> — so the popup
    /// shows THIS inject's result, not old errors. AOSharp's bootstrap writes there mainly when
    /// something fails, so "nothing new" is the normal outcome of a good inject. Every
    /// AOSharp.Bootstrapper*.txt is read: with several clients sharing a game folder, a second
    /// client may log to a numbered file because the first one holds the main file open.
    /// </summary>
    public static string ReadBootstrapperLog(string gameDir, DateTimeOffset since, int maxLines = 25)
        => ReadBootstrapperLog(gameDir, since, out _, maxLines);

    /// <param name="hasNew">True when the bootstrap logged anything since the inject — usually a failure.</param>
    public static string ReadBootstrapperLog(string gameDir, DateTimeOffset since, out bool hasNew, int maxLines = 25)
    {
        hasNew = false;
        try
        {
            if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir))
                return "(game folder unknown — could not read the bootstrap log)";

            var files = Directory.GetFiles(gameDir, "AOSharp.Bootstrapper*.txt")
                .Where(f => File.GetLastWriteTime(f) >= since.LocalDateTime.AddSeconds(-5))
                .OrderBy(File.GetLastWriteTime)
                .ToList();

            var fresh = new List<string>();
            foreach (var f in files)
                fresh.AddRange(EntriesSince(ReadShared(f), since.AddSeconds(-1)));

            if (fresh.Count == 0)
                return "Nothing new in the bootstrap log since this inject — AOSharp's bootstrap writes there "
                       + "mainly when something goes wrong, so this usually means the plugins loaded.";
            hasNew = true;
            return string.Join("\n", fresh.Skip(Math.Max(0, fresh.Count - maxLines))).Trim();
        }
        catch (Exception ex) { return "(could not read bootstrap log: " + ex.Message + ")"; }
    }

    private static string ReadShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs);
        return sr.ReadToEnd();
    }

    /// <summary>
    /// Lines from entries stamped at or after <paramref name="since"/>. Serilog entries start with
    /// "yyyy-MM-dd HH:mm:ss.fff +zz:zz"; lines without a stamp (stack traces) belong to the entry above.
    /// </summary>
    public static IEnumerable<string> EntriesSince(string logText, DateTimeOffset since)
    {
        bool keep = false;
        foreach (var raw in logText.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.Length >= 30 && DateTimeOffset.TryParseExact(line.Substring(0, 30), "yyyy-MM-dd HH:mm:ss.fff zzz",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var stamp))
                keep = stamp >= since;
            if (keep && line.Length > 0) yield return line;
        }
    }

    public sealed class Readiness
    {
        public bool ClientFound { get; init; }
        public bool ClientRunning { get; init; }
        public bool RuntimePresent { get; init; }
        public List<string> Notes { get; } = new List<string>();

        public bool CanInjectNow => RuntimePresent && ClientRunning;
    }

    public static Readiness CheckReadiness(string? configuredClientPath)
    {
        var clientExe = GameLocator.FindClientExe(configuredClientPath);
        var pid = GameLocator.RunningClientPid();
        bool runtime = File.Exists(Path.Combine(AppContext.BaseDirectory, "EasyHook32.dll"))
                       && File.Exists(Path.Combine(AppContext.BaseDirectory, BootstrapLibrary));

        var r = new Readiness
        {
            ClientFound = clientExe is not null,
            ClientRunning = pid is not null,
            RuntimePresent = runtime,
        };

        r.Notes.Add(pid is not null
            ? $"A client is running (pid {pid})."
            : "No Anarchy Online client running — start the game and log in first.");
        r.Notes.Add(runtime
            ? "EasyHook + bootstrap present."
            : "EasyHook/bootstrap files missing next to RTMsharp.");
        return r;
    }
}
