using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using AOSharp.Bootstrap.IPC;

namespace RTMsharp.Services;

/// <summary>One live injection: the client's pid, who it is, and the open IPC channel to its bootstrap.</summary>
public sealed class InjectionSession
{
    public int ProcessId { get; }
    /// <summary>
    /// The character logged into this client NOW. Updated when the window title changes, because a
    /// relog to another character keeps the same process (and the same loaded plugins).
    /// </summary>
    public string Character { get; internal set; }

    /// <summary>The character whose profile's plugin set was last sent to this client.</summary>
    public string PluginsFor { get; internal set; }
    public IPCClient Ipc { get; }
    public DateTime InjectedAt { get; }
    /// <summary>The plugin DLLs as configured (the build output) — what a reload re-reads.</summary>
    public IReadOnlyList<string> Plugins { get; internal set; }

    /// <summary>What the game actually loaded: shadow copies when shadow-copy is on, else = Plugins.</summary>
    public IReadOnlyList<string> LoadedPaths { get; internal set; }

    public bool ShadowCopied => !ReferenceEquals(Plugins, LoadedPaths);

    /// <summary>
    /// The client's title has named a character since this inject. A client injected at character
    /// select must log in first before its title going blank counts as a logout.
    /// </summary>
    internal bool SeenInGame { get; set; }

    /// <summary>When the title lost the character name (logout to character select); null while in game.</summary>
    internal DateTime? LeftGameAt { get; set; }

    internal InjectionSession(int pid, string character, IPCClient ipc, IReadOnlyList<string> plugins, IReadOnlyList<string> loaded)
    {
        ProcessId = pid;
        Character = character;
        PluginsFor = character;
        Ipc = ipc;
        Plugins = plugins;
        LoadedPaths = loaded;
        InjectedAt = DateTime.Now;
    }
}

/// <summary>
/// Every client RTMsharp has injected, keyed by pid — shared by manual Inject and the auto-inject
/// watcher. Keeping the IPC client referenced here means:
///   - a second Inject on the same client re-sends the plugin list over the open channel (the
///     bootstrap unloads its "plugins" AppDomain and loads the new set) instead of injecting a second
///     bootstrap into the same process;
///   - auto-injected clients can be ejected too (their IPC client used to be dropped on the floor);
///   - several characters can be injected at once without one overwriting the other's channel.
/// Thread-safe: the watcher runs on a timer thread.
/// </summary>
public static class InjectionSessions
{
    private static readonly object Gate = new object();
    private static readonly Dictionary<int, InjectionSession> Sessions = new Dictionary<int, InjectionSession>();

    /// <summary>Raised (on any thread) when a session is added or removed.</summary>
    public static event Action? Changed;

    public static bool TryGet(int pid, out InjectionSession session)
    {
        lock (Gate) return Sessions.TryGetValue(pid, out session!);
    }

    public static bool IsInjected(int pid)
    {
        lock (Gate) return Sessions.ContainsKey(pid);
    }

    public static IReadOnlyList<InjectionSession> All()
    {
        lock (Gate) return Sessions.Values.ToList();
    }

    public static void Add(InjectionSession session)
    {
        lock (Gate)
        {
            Sessions[session.ProcessId] = session;
            UnloadedAtLogout.Remove(session.ProcessId); // injected again: nothing left to restore
        }
        // The bootstrap closes the pipe when the game exits or the plugins unload.
        session.Ipc.OnDisconnected += _ => Remove(session.ProcessId, session);
        Changed?.Invoke();
    }

    private static void Remove(int pid, InjectionSession? only = null)
    {
        bool removed;
        lock (Gate)
        {
            removed = Sessions.TryGetValue(pid, out var s) && (only is null || ReferenceEquals(s, only))
                      && Sessions.Remove(pid);
        }
        if (removed) Changed?.Invoke();
    }

    /// <summary>A client relogged: same process, different character.</summary>
    public readonly record struct Relog(int ProcessId, string From, string To, string PluginsFor);

    /// <summary>
    /// Bring each session's <see cref="InjectionSession.Character"/> up to date from the detected
    /// window titles. A client at character select (no name in the title) keeps its last name.
    /// Returns the relogs found, so callers can tell the user or reload the new character's plugins.
    /// </summary>
    public static IReadOnlyList<Relog> SyncCharacters(IEnumerable<AutoInjectService.Login> logins)
    {
        var relogs = new List<Relog>();
        lock (Gate)
        {
            foreach (var login in logins)
            {
                var name = login.Character?.Trim();
                if (string.IsNullOrEmpty(name)) continue;
                if (!Sessions.TryGetValue(login.ProcessId, out var s)) continue;
                if (string.Equals(s.Character, name, StringComparison.OrdinalIgnoreCase)) continue;
                relogs.Add(new Relog(s.ProcessId, s.Character, name!, s.PluginsFor));
                s.Character = name!;
            }
        }
        foreach (var r in relogs)
            AppLog.Write($"Client pid {r.ProcessId} relogged from '{r.From}' to '{r.To}' (plugins loaded: '{r.PluginsFor}').");
        if (relogs.Count > 0) Changed?.Invoke();
        return relogs;
    }

    /// <summary>Tell listeners a session's plugin set changed (after a reload).</summary>
    internal static void RaiseChanged() => Changed?.Invoke();

    /// <summary>Disconnect one client's bootstrap (it unloads the plugins). False if it wasn't injected.</summary>
    public static bool Eject(int pid)
    {
        if (!TryGet(pid, out var s)) return false;
        try { s.Ipc.Disconnect(); }
        catch (Exception ex) { AppLog.Write($"Eject error (pid {pid}): {ex.Message}"); }
        Remove(pid);
        AppLog.Write($"Ejected pid {pid} ({s.Character}).");
        return true;
    }

    public static int EjectAll()
    {
        int n = 0;
        foreach (var s in All())
            if (Eject(s.ProcessId)) n++;
        return n;
    }

    /// <summary>Drop sessions (and restore records) whose client process has exited.</summary>
    public static void Prune()
    {
        foreach (var s in All())
            if (!ProcessAlive(s.ProcessId)) Remove(s.ProcessId);
        List<int> dead;
        lock (Gate) dead = UnloadedAtLogout.Keys.ToList();
        foreach (var pid in dead.Where(p => !ProcessAlive(p)))
            ForgetUnloaded(pid);
    }

    private static bool ProcessAlive(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch { return false; }
    }

    // ---- Logout handling ----
    // AOSharp's bootstrap keeps its hooks into the game engine after a logout. Going Back to account
    // selection (or the login timing out) then crashes the client. Ejecting at character select removes
    // the hooks first; tested in-game: no crash, and the client can be injected again afterwards.

    /// <summary>How long a client's title must stay without a character name before it counts as logged out.</summary>
    public static readonly TimeSpan LogoutGrace = TimeSpan.FromSeconds(3);

    /// <summary>Plugins unloaded because their character logged out; restored if it logs back in.</summary>
    public readonly record struct Unloaded(int ProcessId, string Character, IReadOnlyList<string> Plugins);

    private static readonly Dictionary<int, Unloaded> UnloadedAtLogout = new Dictionary<int, Unloaded>();

    /// <summary>
    /// Follow each injected client's title: a client that was in game and has shown no character name
    /// for <paramref name="grace"/> is returned as logged out. The grace period keeps a brief blank
    /// title (e.g. a loading screen) from counting.
    /// </summary>
    public static IReadOnlyList<InjectionSession> TrackLogouts(IEnumerable<AutoInjectService.Login> logins, DateTime now, TimeSpan grace)
    {
        var due = new List<InjectionSession>();
        lock (Gate)
        {
            foreach (var login in logins)
            {
                if (!Sessions.TryGetValue(login.ProcessId, out var s)) continue;
                if (!string.IsNullOrWhiteSpace(login.Character))
                {
                    s.SeenInGame = true;
                    s.LeftGameAt = null;
                    continue;
                }
                if (!s.SeenInGame) continue; // injected at character select: wait for the login
                s.LeftGameAt ??= now;
                if (now - s.LeftGameAt.Value >= grace) due.Add(s);
            }
        }
        return due;
    }

    /// <summary>
    /// Eject a client whose character logged out, remembering its plugins so they can be restored
    /// when the same character logs back in on that client.
    /// </summary>
    public static bool EjectAtLogout(InjectionSession s)
    {
        if (!TryGet(s.ProcessId, out var current) || !ReferenceEquals(current, s)) return false;
        // After a relog without reload, the plugins belong to another character: don't restore those.
        bool restorable = string.Equals(s.Character, s.PluginsFor, StringComparison.OrdinalIgnoreCase);
        if (!Eject(s.ProcessId)) return false;
        if (restorable)
            lock (Gate) UnloadedAtLogout[s.ProcessId] = new Unloaded(s.ProcessId, s.PluginsFor, s.Plugins);
        AppLog.Write($"'{s.Character}' logged out of pid {s.ProcessId}: plugins unloaded"
                     + (restorable ? " (restored if it logs back in)." : "."));
        return true;
    }

    public static bool TryGetUnloaded(int pid, out Unloaded unloaded)
    {
        lock (Gate) return UnloadedAtLogout.TryGetValue(pid, out unloaded);
    }

    public static void ForgetUnloaded(int pid)
    {
        lock (Gate) UnloadedAtLogout.Remove(pid);
    }
}
