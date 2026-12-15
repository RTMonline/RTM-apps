using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows.Input;
using RTMsharp.Models;
using RTMsharp.Services;

namespace RTMsharp.ViewModels;

/// <summary>
/// Drives the launcher: the profile list, the plugin list for the active profile, and the
/// Inject / Eject / Tweaks actions. Usable headless (for the self-test) as well as from the UI.
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    private readonly string _configPath;
    private AppConfig _config;
    private Profile? _activeProfile;
    private string _status = "Ready.";

    public ObservableCollection<Profile> Profiles { get; } = new();
    public ObservableCollection<PluginRow> PluginRows { get; } = new();

    public ICommand AddProfileCommand { get; }
    public ICommand AddPluginCommand { get; }
    public ICommand RemovePluginCommand { get; }
    public ICommand InjectCommand { get; }
    public ICommand EjectCommand { get; }
    public ICommand TweaksCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand ToggleAutoInjectCommand { get; }
    public ICommand RenameProfileCommand { get; }
    public ICommand DeleteProfileCommand { get; }
    public ICommand OpenLogsCommand { get; }
    public ICommand LaunchGameCommand { get; }

    /// <summary>Watches injected plugin DLLs for rebuilds (active when AutoReload is on).</summary>
    public PluginWatcher PluginWatcher { get; } = new PluginWatcher();

    /// <summary>Raised (on a background thread) after plugins were auto-reloaded, or the reload failed.</summary>
    public event Action<string>? AutoReloaded;

    /// <summary>The background auto-inject watcher (started/stopped by the window).</summary>
    public AutoInjectService AutoInject { get; }

    /// <summary>Raised when the Tweaks action is invoked, so the View can open the tweaks window.</summary>
    public event Action? TweaksRequested;

    /// <summary>Raised when Add-plugin is invoked with no entry, so the View can show a file dialog.</summary>
    public event Action? AddPluginRequested;

    /// <summary>Raised to let the View prompt for a new profile name.</summary>
    public event Action? RenameRequested;

    /// <summary>Raised to let the View confirm deleting the active profile.</summary>
    public event Action? DeleteRequested;

    public MainViewModel(string? configPath = null)
    {
        _configPath = configPath ?? ConfigService.DefaultPath;
        _config = ConfigService.Load(_configPath);

        AddProfileCommand = new RelayCommand(_ => AddProfile("New Profile"));
        AddPluginCommand = new RelayCommand(p =>
        {
            if (p is PluginEntry entry) AddPlugin(entry);
            else AddPluginRequested?.Invoke();
        });
        RemovePluginCommand = new RelayCommand(p => { if (p is PluginRow r) RemovePlugin(r.Id); });
        InjectCommand = new RelayCommand(async _ => await InjectAsync(), _ => HasProfileSelected && !IsBusy);
        EjectCommand = new RelayCommand(_ => Eject());
        TweaksCommand = new RelayCommand(_ => TweaksRequested?.Invoke());
        SaveCommand = new RelayCommand(_ => Save());
        ToggleAutoInjectCommand = new RelayCommand(_ =>
        {
            Save();
            SyncWatcher();
            Status = _activeProfile is { AutoInject: true }
                ? $"Auto-inject ON for '{_activeProfile.Name.Trim()}' — it will inject when that character logs in."
                : $"Auto-inject OFF for '{_activeProfile?.Name.Trim()}'.";
        });

        RenameProfileCommand = new RelayCommand(_ => RenameRequested?.Invoke(), _ => HasProfileSelected);
        DeleteProfileCommand = new RelayCommand(_ => DeleteRequested?.Invoke(), _ => HasProfileSelected);
        OpenLogsCommand = new RelayCommand(_ => OpenLogs());
        LaunchGameCommand = new RelayCommand(_ => LaunchGame());

        AutoInject = new AutoInjectService(_config);

        // Live dev loop: watch the injected plugins' DLLs and reload when they're rebuilt.
        PluginWatcher.Changed += OnPluginsRebuilt;
        InjectionSessions.Changed += SyncPluginWatcher;
        if (_config.ShadowCopy)
            ShadowCopyService.Cleanup(InjectionSessions.All().SelectMany(s => s.LoadedPaths)); // leftovers from last run

        RefreshProfiles();
        ActiveProfile = Profiles.FirstOrDefault();
        if (Profiles.Count == 0) Status = FirstStepsHint;
    }

    /// <summary>Shown when there is no profile yet (a fresh install, or the last one was deleted).</summary>
    public const string FirstStepsHint =
        "Start: + Add a profile named exactly like your character, then + Add plugin... and tick it.";

    public AppConfig Config => _config;

    public bool HasProfileSelected => _activeProfile is not null;

    public Profile? ActiveProfile
    {
        get => _activeProfile;
        set
        {
            if (Set(ref _activeProfile, value))
            {
                Raise(nameof(HasProfileSelected));
                Raise(nameof(InjectLabel));
                RebuildPluginRows();
            }
        }
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    /// <summary>Let the view surface a message (e.g. the watcher reporting an auto-inject).</summary>
    public void ShowStatus(string message) => Status = message;

    private string _detected = "No Anarchy Online client detected.";
    /// <summary>Live summary of which characters are logged in (shown in the header).</summary>
    public string Detected { get => _detected; private set => Set(ref _detected, value); }

    /// <summary>Raised for results the View should pop up (inject success/failure, etc.).</summary>
    public event Action<string>? UserMessage;

    /// <summary>
    /// Poll the game for logged-in characters and reflect them in the UI — the launcher equivalent of
    /// AOSharp's 1-second ProfilesModel.RefreshProfiles. Marks matching profiles "online".
    /// </summary>
    private readonly System.Collections.Generic.HashSet<string> _relogNotices = new();

    public void RefreshLogins()
    {
        var logins = AutoInjectService.DetectLogins();
        var names = logins
            .Where(l => !string.IsNullOrWhiteSpace(l.Character))
            .Select(l => l.Character!.Trim())
            .ToList();

        InjectionSessions.Prune();
        InjectionSessions.SyncCharacters(logins); // a relog keeps the pid; relabel the client
        ApplyLogouts(logins, DateTime.Now);
        var sessions = InjectionSessions.All();
        foreach (var p in Profiles)
        {
            var pname = p.Name.Trim();
            p.Online = names.Any(n => string.Equals(n, pname, StringComparison.OrdinalIgnoreCase));
            // "injected" = THIS character is in game and its plugins are loaded in its client (not left
            // over from a relog, and not a client sitting at character select).
            p.Injected = p.Online
                         && sessions.Any(s => string.Equals(s.Character, pname, StringComparison.OrdinalIgnoreCase)
                                              && string.Equals(s.PluginsFor, pname, StringComparison.OrdinalIgnoreCase));
        }
        Raise(nameof(InjectLabel));

        // Tell the user once per relog when a client still runs the previous character's plugins.
        // (If the new character has auto-inject on, the watcher reloads and its message follows.)
        foreach (var s in sessions)
        {
            if (string.Equals(s.Character, s.PluginsFor, StringComparison.OrdinalIgnoreCase)) continue;
            var key = $"{s.ProcessId}|{s.Character}|{s.PluginsFor}";
            if (!_relogNotices.Add(key)) continue;
            bool hasProfile = Profiles.Any(p => string.Equals(p.Name.Trim(), s.Character, StringComparison.OrdinalIgnoreCase));
            Status = $"'{s.Character}' logged in on the client that still has '{s.PluginsFor}' plugins loaded. "
                     + (hasProfile ? $"Select '{s.Character}' and press Inject to load its plugins, or Eject."
                                   : "Select a profile named after that character to load its plugins, or Eject.");
        }

        Detected = logins.Count == 0
            ? "No Anarchy Online client detected."
            : "Clients: " + string.Join(", ", logins.Select(l => DescribeClient(l, sessions)));
    }

    /// <summary>One client in the header: the character in game, or a client at login/character select.</summary>
    private static string DescribeClient(AutoInjectService.Login l, System.Collections.Generic.IReadOnlyList<InjectionSession> sessions)
    {
        var session = sessions.FirstOrDefault(s => s.ProcessId == l.ProcessId);
        if (string.IsNullOrWhiteSpace(l.Character))
            return session is null
                ? $"not in game (pid {l.ProcessId})"
                : $"not in game (pid {l.ProcessId}, '{session.PluginsFor}' plugins still loaded)";
        var name = l.Character!.Trim();
        return session is not null && string.Equals(session.PluginsFor, name, StringComparison.OrdinalIgnoreCase)
            ? name + " (injected)"
            : name;
    }

    /// <summary>
    /// Unload the plugins of clients whose character logged out (title without a name for a few
    /// seconds), when <see cref="AppConfig.EjectOnLogout"/> is on. Public so --self-test can drive it.
    /// </summary>
    public int ApplyLogouts(System.Collections.Generic.IEnumerable<AutoInjectService.Login> logins, DateTime now)
    {
        var due = InjectionSessions.TrackLogouts(logins, now, InjectionSessions.LogoutGrace);
        if (!_config.EjectOnLogout) return 0;
        int n = 0;
        foreach (var s in due)
        {
            if (!InjectionSessions.EjectAtLogout(s)) continue;
            n++;
            Status = $"'{s.Character}' logged out: plugins unloaded from pid {s.ProcessId} at {now:HH:mm:ss}. "
                     + "Wait a few seconds before pressing Back.";
        }
        if (n > 0) SyncWatcher(); // the watcher restores the plugins when the character logs back in
        return n;
    }

    /// <summary>Unload plugins at logout and restore them on re-login (see <see cref="AppConfig.EjectOnLogout"/>).</summary>
    public bool EjectOnLogout
    {
        get => _config.EjectOnLogout;
        set
        {
            if (_config.EjectOnLogout == value) return;
            _config.EjectOnLogout = value;
            Save();
            Raise();
            SyncWatcher();
            Status = value
                ? "Unload at logout ON: plugins unload when a character logs out and come back when it logs in again."
                : "Unload at logout OFF: plugins stay loaded at character select. Eject before pressing Back, or the client may crash.";
        }
    }

    private void RefreshProfiles()
    {
        Profiles.Clear();
        foreach (var p in _config.Profiles)
            Profiles.Add(p);
    }

    private void RebuildPluginRows()
    {
        PluginRows.Clear();
        foreach (var kv in _config.Plugins)
        {
            bool enabled = _activeProfile?.EnabledPlugins.Contains(kv.Key) ?? false;
            PluginRows.Add(new PluginRow(kv.Key, kv.Value.Name, kv.Value.Version, kv.Value.Path, enabled, OnPluginToggled));
        }
    }

    private void OnPluginToggled(PluginRow row)
    {
        if (_activeProfile is null) return;
        if (row.IsEnabled)
        {
            if (!_activeProfile.EnabledPlugins.Contains(row.Id))
                _activeProfile.EnabledPlugins.Add(row.Id);
        }
        else
        {
            _activeProfile.EnabledPlugins.RemoveAll(id => id == row.Id);
        }
        Save();
        Status = $"{(row.IsEnabled ? "Enabled" : "Disabled")} '{row.Name}' in profile '{_activeProfile.Name}'.";
    }

    // ---- Operations (also used by the self-test) ----

    public Profile AddProfile(string name)
    {
        var p = new Profile { Name = name };
        _config.Profiles.Add(p);
        RefreshProfiles();
        ActiveProfile = p;
        Save();
        Status = $"Added profile '{name}'.";
        return p;
    }

    public void RenameActiveProfile(string newName)
    {
        if (_activeProfile is null) return;
        newName = newName.Trim();
        if (string.IsNullOrEmpty(newName)) return;
        var old = _activeProfile.Name.Trim();
        _activeProfile.Name = newName; // notifies -> the profile list updates live
        Save();
        Status = $"Renamed profile '{old}' to '{newName}'.";
    }

    public void DeleteActiveProfile()
    {
        if (_activeProfile is null) return;
        var name = _activeProfile.Name.Trim();
        _config.Profiles.Remove(_activeProfile);
        RefreshProfiles();
        ActiveProfile = Profiles.FirstOrDefault();
        Save();
        SyncWatcher(); // the deleted profile may have had auto-inject on
        Status = Profiles.Count == 0 ? $"Deleted profile '{name}'. {FirstStepsHint}" : $"Deleted profile '{name}'.";
    }

    public string AddPlugin(PluginEntry entry)
    {
        // Real id scheme: MD5 of the DLL (AOSharp.Utils.HashFromFile). Fall back to a GUID if the
        // file isn't present so the launcher still works offline.
        string id = !string.IsNullOrWhiteSpace(entry.Path) && File.Exists(entry.Path)
            ? ConfigService.PluginId(entry.Path)
            : Guid.NewGuid().ToString("N").ToUpperInvariant();
        _config.Plugins[id] = entry;
        RebuildPluginRows();
        Save();
        Status = $"Added plugin '{entry.Name}'.";
        return id;
    }

    public void RemovePlugin(string id)
    {
        _config.Plugins.Remove(id);
        foreach (var prof in _config.Profiles)
            prof.EnabledPlugins.RemoveAll(x => x == id);
        RebuildPluginRows();
        Save();
        Status = "Removed plugin.";
    }

    public void SetPluginEnabled(string id, bool enabled)
    {
        var row = PluginRows.FirstOrDefault(r => r.Id == id);
        if (row is not null) row.IsEnabled = enabled; // triggers OnPluginToggled + Save
    }

    private bool _isBusy;
    /// <summary>True while an inject/reload is in flight (it can block for the 10 s IPC connect).</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set { if (Set(ref _isBusy, value)) Raise(nameof(InjectLabel)); }
    }

    /// <summary>"Reload plugins" when the active character's client is already injected, else "Inject".</summary>
    public string InjectLabel => IsBusy ? "Working…" : _activeProfile is { Injected: true } ? "Reload plugins" : "Inject";

    /// <summary>Inject from the UI without freezing the window (the IPC connect can take up to 10 s).</summary>
    public async System.Threading.Tasks.Task InjectAsync()
    {
        if (IsBusy) return;
        var profile = _activeProfile;
        IsBusy = true;
        Status = "Injecting…";
        InjectResult result;
        try { result = await System.Threading.Tasks.Task.Run(() => InjectCore(profile)); }
        finally { IsBusy = false; }
        Report(result);
        RefreshLogins();
    }

    /// <summary>Synchronous inject (used by --self-test). Returns the readiness report.</summary>
    public InjectionService.Readiness Inject()
    {
        var r = InjectionService.CheckReadiness(_config.ClientPath);
        Report(InjectCore(_activeProfile));
        return r;
    }

    /// <summary>
    /// Outcome of an Inject press. A clean success only updates the status line (the profile's
    /// "injected" badge and the header show the rest); anything that needs attention also pops up.
    /// </summary>
    private readonly record struct InjectResult(string Message, bool NeedsAttention);

    private static InjectResult Problem(string msg) => new(msg, true);

    private void Report(InjectResult r)
    {
        Status = FirstLine(r.Message);
        if (r.NeedsAttention) UserMessage?.Invoke(r.Message);
    }

    private InjectResult InjectCore(Profile? profile)
    {
        if (profile is null) return Problem("Select a profile first.");
        var name = profile.Name.Trim();

        var paths = InjectionService.ResolveEnabledPluginPaths(_config, profile);
        if (paths.Count == 0) return Problem($"No plugins enabled in '{name}'. Tick some first.");

        var missing = paths.Where(p => !File.Exists(p)).ToList();
        if (missing.Count > 0)
            return Problem($"{missing.Count} enabled plugin file(s) for '{name}' are missing on disk:\n"
                           + string.Join("\n", missing) + "\n\nRebuild them or untick them, then try again.");

        var (pid, why) = FindTargetPid(profile);
        if (pid == 0) return Problem(why);

        if (InjectionService.Offline)
            return new InjectResult($"Offline mode (self-test/screenshot): would inject {paths.Count} plugin(s) into '{name}' (pid {pid}); nothing was sent.", false);

        try
        {
            var gameDir = InjectionService.GameFolder(pid);
            var started = DateTimeOffset.Now; // only log entries from this inject belong in the popup
            bool reloaded = InjectionService.InjectOrReload(pid, name, paths, _config.ShadowCopy);

            // Give the bootstrap a moment to load the plugins, then read ITS log (the real result).
            System.Threading.Thread.Sleep(700);
            string boot = InjectionService.ReadBootstrapperLog(gameDir, started, out bool bootLogged);
            AppLog.Write($"Bootstrapper log since inject (pid {pid}):\n{boot}");

            string done = (reloaded
                              ? $"Reloaded {paths.Count} plugin(s) in '{name}' (pid {pid})"
                              : $"Injected {paths.Count} plugin(s) into '{name}' (pid {pid})")
                          + $" at {DateTime.Now:HH:mm:ss}.";

            // The bootstrap writes its log mainly when something goes wrong (e.g. a plugin failed to load).
            return bootLogged
                ? Problem(done + " The bootstrap reported something — check that the plugins work."
                          + "\n\nBootstrap log from the game folder, this inject only:\n" + boot)
                : new InjectResult(done, false);
        }
        catch (Exception ex)
        {
            AppLog.Write($"Inject failed (pid {pid}): {ex}");
            return Problem($"Failed to inject: {ex.Message}\n\nPress 'Open logs' for details.");
        }
    }

    private static string FirstLine(string s)
    {
        int i = s.IndexOf('\n');
        return i < 0 ? s : s.Substring(0, i);
    }

    /// <summary>
    /// Find the AO client for a profile: the client whose window title names that character. With a
    /// single client still at character select (no name in the title yet) that one is used; a client
    /// logged in as a DIFFERENT character is never picked, so plugins can't land on the wrong toon.
    /// </summary>
    private static (int pid, string why) FindTargetPid(Profile profile)
    {
        var name = profile.Name.Trim();
        var logins = AutoInjectService.DetectLogins();
        foreach (var login in logins)
            if (string.Equals(login.Character?.Trim(), name, StringComparison.OrdinalIgnoreCase))
                return (login.ProcessId, "");

        if (logins.Count == 1 && string.IsNullOrWhiteSpace(logins[0].Character))
            return (logins[0].ProcessId, "");

        if (logins.Count == 0)
            return (0, $"No Anarchy Online client is running. Start the game, log '{name}' in, then press Inject.");

        var online = string.Join(", ", logins.Select(l => l.Character?.Trim()).Where(c => !string.IsNullOrEmpty(c)));
        return (0, $"No client is logged in as '{name}' (logged in: {online}). " +
                   "Select that character's profile, or rename this profile to match the character.");
    }

    /// <summary>Eject the active character's client; with no profile selected, eject every client.</summary>
    public void Eject()
    {
        if (_activeProfile is null)
        {
            int n = InjectionSessions.EjectAll();
            Status = n == 0 ? "Nothing is injected." : $"Ejected {n} client(s).";
        }
        else
        {
            var name = _activeProfile.Name.Trim();
            var session = InjectionSessions.All().FirstOrDefault(s =>
                string.Equals(s.Character, name, StringComparison.OrdinalIgnoreCase));
            Status = session is not null && InjectionSessions.Eject(session.ProcessId)
                ? $"Ejected '{name}' (pid {session.ProcessId}) — its plugins unload on the next client update."
                : $"'{name}' is not injected.";
        }
        RefreshLogins();
    }

    // ---- Shadow copy + auto-reload on rebuild ----

    /// <summary>Load copies of the plugins so their build output isn't locked while injected.</summary>
    public bool ShadowCopy
    {
        get => _config.ShadowCopy;
        set
        {
            if (_config.ShadowCopy == value) return;
            _config.ShadowCopy = value;
            if (!value) _config.AutoReload = false; // reload-on-rebuild can't work while the DLLs are locked
            Save();
            Raise(); Raise(nameof(AutoReload));
            SyncPluginWatcher();
            Status = value
                ? "Shadow copy ON — new injects load copies, so you can rebuild plugins while they're loaded."
                  + (InjectionSessions.All().Any(s => !s.ShadowCopied) ? " Press Reload plugins once to switch clients already injected." : "")
                : "Shadow copy OFF — plugins load straight from their build folder again (from the next inject/reload).";
        }
    }

    /// <summary>Reload injected plugins automatically when their DLL is rebuilt. Turns ShadowCopy on.</summary>
    public bool AutoReload
    {
        get => _config.AutoReload;
        set
        {
            if (_config.AutoReload == value) return;
            _config.AutoReload = value;
            if (value && !_config.ShadowCopy) { _config.ShadowCopy = true; Raise(nameof(ShadowCopy)); }
            Save();
            Raise();
            SyncPluginWatcher();
            Status = value
                ? "Auto-reload ON — rebuild an injected plugin and RTMsharp reloads it in the game."
                  + (InjectionSessions.All().Any(s => !s.ShadowCopied) ? " Press Reload plugins once first, so your build output gets unlocked." : "")
                : "Auto-reload OFF.";
        }
    }

    /// <summary>Point the watcher at the DLLs of every injected client (or nothing if auto-reload is off).</summary>
    public void SyncPluginWatcher()
    {
        var files = _config.AutoReload && _config.ShadowCopy
            ? InjectionSessions.All().SelectMany(s => s.Plugins).Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            : new System.Collections.Generic.List<string>();
        PluginWatcher.Watch(files);
    }

    /// <summary>Some watched plugin DLLs were rebuilt: reload every client that has one of them loaded.</summary>
    private void OnPluginsRebuilt(System.Collections.Generic.IReadOnlyList<string> changed)
    {
        if (!_config.AutoReload) return;
        var changedNames = string.Join(", ", changed.Select(Path.GetFileName));
        foreach (var session in InjectionSessions.All())
        {
            if (!session.Plugins.Any(p => changed.Contains(Path.GetFullPath(p), StringComparer.OrdinalIgnoreCase)))
                continue;
            string msg;
            try
            {
                InjectionService.InjectOrReload(session.ProcessId, session.PluginsFor, session.Plugins, shadowCopy: true);
                msg = $"Auto-reloaded {session.Plugins.Count} plugin(s) in '{session.Character}' after {changedNames} was rebuilt ({DateTime.Now:HH:mm:ss}).";
            }
            catch (Exception ex)
            {
                AppLog.Write($"Auto-reload failed for {session.Character} (pid {session.ProcessId}): {ex}");
                msg = $"Auto-reload failed for '{session.Character}': {ex.Message} (see Open logs).";
            }
            AppLog.Write(msg);
            AutoReloaded?.Invoke(msg);
        }
    }

    /// <summary>Eject every injected client (used on exit if the user chooses to).</summary>
    public int EjectAll()
    {
        int n = InjectionSessions.EjectAll();
        RefreshLogins();
        return n;
    }

    // ---- AO button: start the game ----

    /// <summary>Hover text for the AO button: the exact command it runs, or how to set it up.</summary>
    public string LaunchToolTip
    {
        get
        {
            var exe = GameLocator.FindClientExe(_config.ClientPath);
            return exe is null
                ? "Start Anarchy Online. Set the game in Tweaks first."
                : "Start Anarchy Online:\n" + GameLauncher.Describe(exe, _config.LaunchArguments)
                  + "\n(game and start parameters are set in Tweaks)";
        }
    }

    /// <summary>The game path or start parameters changed (Tweaks closed): refresh the AO button's tooltip.</summary>
    public void RefreshLaunchInfo() => Raise(nameof(LaunchToolTip));

    /// <summary>Start the game client with the start parameters from Tweaks. Returns the status shown.</summary>
    public string LaunchGame()
    {
        var exe = GameLocator.FindClientExe(_config.ClientPath);
        if (exe is null)
        {
            Report(Problem("RTMsharp doesn't know where Anarchy Online is installed yet.\n\n"
                           + "Press Tweaks and pick AnarchyOnline.exe with Browse (or start the game once the usual "
                           + "way; RTMsharp then finds it by itself)."));
            return Status;
        }
        var command = GameLauncher.Describe(exe, _config.LaunchArguments);
        if (InjectionService.Offline)
        {
            Status = $"Offline mode (self-test/screenshot): would start {command}; nothing was started.";
            return Status;
        }
        try
        {
            int pid = GameLauncher.Start(exe, _config.LaunchArguments);
            if (string.IsNullOrWhiteSpace(_config.ClientPath)) { _config.ClientPath = exe; Save(); } // found it: remember
            AppLog.Write($"Started the game (pid {pid}): {command}");
            var args = GameLauncher.NormalizeArguments(_config.LaunchArguments, exe);
            Status = $"Started Anarchy Online (pid {pid}) at {DateTime.Now:HH:mm:ss}"
                     + (args.Length == 0 ? "." : $" with: {args}");
        }
        catch (Exception ex)
        {
            AppLog.Write($"Starting the game failed: {command}: {ex}");
            Report(Problem($"Could not start Anarchy Online:\n{ex.Message}\n\nCommand: {command}"));
        }
        return Status;
    }

    private void OpenLogs()
    {
        try
        {
            Directory.CreateDirectory(AppLog.Dir);
            Process.Start(new ProcessStartInfo { FileName = AppLog.Dir, UseShellExecute = true });
            Status = $"Opened log folder: {AppLog.Dir}";
        }
        catch (Exception ex) { Status = "Could not open logs: " + ex.Message; }
    }

    public void Save() => ConfigService.Save(_config, _configPath);

    /// <summary>
    /// Run the watcher while a character has auto-inject on, or while unload-at-logout is on (the
    /// watcher restores a character's plugins when it logs back in).
    /// </summary>
    public void SyncWatcher()
    {
        if (AutoInject.AnyProfileEnabled || _config.EjectOnLogout) AutoInject.Start();
        else AutoInject.Stop();
    }
}
