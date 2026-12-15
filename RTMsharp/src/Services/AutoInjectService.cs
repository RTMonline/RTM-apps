using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using RTMsharp.Models;

namespace RTMsharp.Services;

/// <summary>
/// Auto-inject watcher. While running, it periodically looks at the Anarchy Online clients that are
/// open, figures out which character each one is logged in as, and — for any character whose profile
/// has its per-character <see cref="Profile.AutoInject"/> toggle on — injects that profile's plugins
/// automatically, once per client. So you can log a character in and RTMsharp injects for you.
///
/// Identifying WHICH character a given client is logged in as uses the same trick as the original
/// (AOSharp.Models.ProfilesModel.RefreshProfiles, token 0x0600008f): the Anarchy Online client puts
/// the character name in its window title ("Anarchy Online - &lt;Name&gt;"), so we read
/// Process.MainWindowTitle and take the part after the dash — no injection needed to know who logged
/// in. Only the final EasyHook inject itself needs the live 32-bit game. The toggle, per-client
/// de-duplication, the match, and the trigger are real and unit-tested via --self-test.
/// </summary>
public sealed class AutoInjectService
{
    /// <summary>A detected client: its process id and, if known, the character logged into it.</summary>
    public readonly record struct Login(int ProcessId, string? Character);

    private readonly AppConfig _config;
    private readonly Func<IEnumerable<Login>> _detectLogins;
    private readonly Action<Profile, Login, IReadOnlyList<string>> _inject;
    /// <summary>A client (pid) with a given character logged in (lower-case name).</summary>
    private readonly record struct ClientKey(int Pid, string Character);

    /// <summary>Client+character pairs already dealt with (skipped, gave up, or injected without a session).</summary>
    private readonly HashSet<ClientKey> _done = new();
    private System.Threading.Timer? _timer;

    /// <summary>Human-readable log of what the watcher did (newest last).</summary>
    public List<string> Log { get; } = new();

    /// <summary>Raised (on a background thread) when the watcher auto-injects a client.</summary>
    public event Action<string>? Injected;

    public AutoInjectService(
        AppConfig config,
        Func<IEnumerable<Login>>? detectLogins = null,
        Action<Profile, Login, IReadOnlyList<string>>? inject = null)
    {
        _config = config;
        _detectLogins = detectLogins ?? DefaultDetectLogins;
        // Default: the real EasyHook injection. Throws on failure so Poll can retry; the session is
        // registered so the client can be ejected/reloaded later.
        _inject = inject ?? ((profile, login, paths) =>
            InjectionService.InjectOrReload(login.ProcessId, profile.Name.Trim(), paths, _config.ShadowCopy));
    }

    public bool IsRunning => _timer is not null;

    /// <summary>Any profile currently opted in to auto-inject?</summary>
    public bool AnyProfileEnabled => _config.Profiles.Any(p => p.AutoInject);

    public void Start(int intervalMs = 2000)
    {
        if (_timer is not null) return;
        if (InjectionService.Offline) return; // headless modes never watch real clients
        _timer = new System.Threading.Timer(_ => SafePoll(), null, 0, intervalMs);
    }

    public void Stop()
    {
        _timer?.Dispose();
        _timer = null;
    }

    // 1 while a poll is running. An inject can block for up to the 10 s IPC connect timeout, far longer
    // than the 2 s timer period; without this guard the next tick would inject the same client again.
    private int _polling;

    /// <summary>Failed inject attempts per client+character; retried on later polls up to <see cref="MaxAttempts"/>.</summary>
    private readonly Dictionary<ClientKey, int> _failures = new();
    public const int MaxAttempts = 3;

    private void SafePoll()
    {
        if (System.Threading.Interlocked.Exchange(ref _polling, 1) == 1) return;
        try { Poll(); }
        catch (Exception ex) { AppLog.Write($"Auto-inject poll error: {ex.Message}"); /* never crash the app */ }
        finally { System.Threading.Volatile.Write(ref _polling, 0); }
    }

    /// <summary>One scan pass. Public so --self-test can drive it deterministically.</summary>
    /// <remarks>
    /// Decisions are per client AND character: logging a different character into the same client
    /// (same pid) is a new login. If RTMsharp injected that client, the session says whose plugins
    /// are loaded (<see cref="InjectionSession.PluginsFor"/>); when that isn't the character now
    /// logged in and the new character has auto-inject on, its plugins are reloaded in place.
    /// </remarks>
    public void Poll()
    {
        // Forget clients that have closed, so a fresh client re-triggers.
        _done.RemoveWhere(k => !ProcessAlive(k.Pid));
        foreach (var dead in _failures.Keys.Where(k => !ProcessAlive(k.Pid)).ToList())
            _failures.Remove(dead);

        var logins = _detectLogins().ToList();
        InjectionSessions.SyncCharacters(logins); // relabel injected clients after a relog

        foreach (var login in logins)
        {
            var character = login.Character?.Trim();
            if (string.IsNullOrEmpty(character)) continue; // at character select → wait
            var key = new ClientKey(login.ProcessId, character!.ToLowerInvariant());

            bool hasSession = InjectionSessions.TryGet(login.ProcessId, out var session);
            string? loadedFor = hasSession ? session.PluginsFor : null;

            // This client's plugins were unloaded when its character logged out (EjectOnLogout).
            if (!hasSession && InjectionSessions.TryGetUnloaded(login.ProcessId, out var unloaded))
            {
                if (string.Equals(unloaded.Character, character, StringComparison.OrdinalIgnoreCase))
                {
                    Restore(unloaded, login, key);
                    continue;
                }
                InjectionSessions.ForgetUnloaded(login.ProcessId); // another character: the normal rules apply
            }

            // The right plugins are already loaded (auto- or hand-injected for this character).
            if (hasSession && string.Equals(loadedFor, character, StringComparison.OrdinalIgnoreCase)) continue;
            // Already dealt with this character in this client (skipped, gave up, or injected without a session).
            if (_done.Contains(key)) continue;

            var profile = MatchProfile(character);
            if (profile is null) continue; // no auto-inject for this character → leave the client alone

            var paths = InjectionService.ResolveEnabledPluginPaths(_config, profile);
            if (paths.Count == 0)
            {
                _done.Add(key);
                Report($"Auto-inject skipped '{profile.Name.Trim()}': no plugins are ticked in that profile.");
                continue;
            }

            try
            {
                _inject(profile, login, paths);
            }
            catch (Exception ex)
            {
                _failures.TryGetValue(key, out int n);
                _failures[key] = ++n;
                // Another launcher owns this client: retrying can't succeed.
                if (ex is InjectionService.AlreadyAttachedException) _failures[key] = n = MaxAttempts;
                AppLog.Write($"Auto-inject failed for {profile.Name.Trim()} (pid {login.ProcessId}, attempt {n}): {ex}");
                if (n >= MaxAttempts)
                {
                    _done.Add(key);
                    Report($"Auto-inject gave up on '{profile.Name.Trim()}' after {n} attempts: {ex.Message} (see Open logs).");
                }
                continue; // retry on a later poll
            }

            _failures.Remove(key);
            // A real inject registers a session, which is the record from now on. Without one (the
            // self-test's fake injector), remember the client+character here so it isn't repeated.
            if (!InjectionSessions.IsInjected(login.ProcessId)) _done.Add(key);

            Report(hasSession
                ? $"'{character}' logged in on the client that had '{loadedFor}' plugins — auto-reloaded '{profile.Name.Trim()}' ({paths.Count} plugins) in pid {login.ProcessId}."
                : $"Auto-injected '{profile.Name.Trim()}' ({paths.Count} plugins) into client pid {login.ProcessId}.");
        }
    }

    /// <summary>
    /// The character whose plugins were unloaded at logout is back in the same client: load the same
    /// plugin set again, whether or not its profile has auto-inject on.
    /// </summary>
    private void Restore(InjectionSessions.Unloaded unloaded, Login login, ClientKey key)
    {
        var paths = unloaded.Plugins.Where(System.IO.File.Exists).ToList();
        if (paths.Count == 0)
        {
            InjectionSessions.ForgetUnloaded(login.ProcessId);
            Report($"'{unloaded.Character}' logged back in, but its plugin files are gone, so nothing was restored.");
            return;
        }
        var profile = _config.Profiles.FirstOrDefault(p =>
                          string.Equals(p.Name.Trim(), unloaded.Character, StringComparison.OrdinalIgnoreCase))
                      ?? new Profile { Name = unloaded.Character };
        try
        {
            _inject(profile, login, paths);
        }
        catch (Exception ex)
        {
            _failures.TryGetValue(key, out int n);
            _failures[key] = ++n;
            if (ex is InjectionService.AlreadyAttachedException) _failures[key] = n = MaxAttempts;
            AppLog.Write($"Restore after logout failed for {unloaded.Character} (pid {login.ProcessId}, attempt {n}): {ex}");
            if (n >= MaxAttempts)
            {
                InjectionSessions.ForgetUnloaded(login.ProcessId);
                _done.Add(key);
                Report($"Could not restore '{unloaded.Character}' plugins after {n} attempts: {ex.Message} (see Open logs). Press Inject to try again.");
            }
            return; // retry on a later poll
        }
        _failures.Remove(key);
        InjectionSessions.ForgetUnloaded(login.ProcessId);
        if (!InjectionSessions.IsInjected(login.ProcessId)) _done.Add(key);
        Report($"'{unloaded.Character}' logged back in: restored its {paths.Count} plugin(s) in pid {login.ProcessId}.");
    }

    private void Report(string msg)
    {
        Log.Add(msg);
        AppLog.Write(msg);
        Injected?.Invoke(msg);
    }

    /// <summary>Match a detected character to an auto-inject-enabled profile by name (trimmed, case-insensitive).</summary>
    public Profile? MatchProfile(string? character)
    {
        if (string.IsNullOrWhiteSpace(character)) return null;
        return _config.Profiles.FirstOrDefault(p =>
            p.AutoInject && string.Equals(p.Name.Trim(), character.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    // Default detector: enumerate AO clients and read the character name from each window title,
    // exactly like AOSharp.Models.ProfilesModel.RefreshProfiles (token 0x0600008f).
    private static IEnumerable<Login> DefaultDetectLogins()
    {
        var logins = new List<Login>();
        foreach (var name in GameLocator.ProcessNames.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Process[] procs;
            try { procs = Process.GetProcessesByName(name); }
            catch { continue; }

            foreach (var p in procs)
            {
                string? title = null;
                try { title = p.MainWindowTitle; } catch { /* access denied */ }
                logins.Add(new Login(p.Id, CharacterFromWindowTitle(title)));
            }
        }
        return logins;
    }

    /// <summary>
    /// Extract the character name from an AO client window title: "Anarchy Online - &lt;Name&gt;"
    /// split on '-' into two, take the trailing part (as the original does). Null if not logged in yet.
    /// </summary>
    public static string? CharacterFromWindowTitle(string? title)
    {
        if (string.IsNullOrEmpty(title)) return null;
        var parts = title.Split(new[] { '-' }, 2);
        if (parts.Length < 2) return null;
        var name = parts[1].Trim();
        return string.IsNullOrEmpty(name) ? null : name;
    }

    /// <summary>Public wrapper so the launcher can find the client PID for a character (deduped by pid).</summary>
    public static IReadOnlyList<Login> DetectLogins()
    {
        var seen = new HashSet<int>();
        var list = new List<Login>();
        foreach (var login in DefaultDetectLogins())
            if (seen.Add(login.ProcessId))
                list.Add(login);
        return list;
    }

    private static bool ProcessAlive(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch { return false; }
    }
}
