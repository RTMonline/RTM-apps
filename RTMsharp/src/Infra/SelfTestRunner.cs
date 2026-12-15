using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using RTMsharp.Models;
using RTMsharp.Services;
using RTMsharp.ViewModels;

namespace RTMsharp.Infra;

/// <summary>
/// --self-test mode: drive the launcher's core loop with scripted input (no mouse), measure the
/// result from the app's own state, and write the JSON report. The launcher is a tool, not a game,
/// so the steps mirror ITS core loop rather than move/act/hud:
///   configure -> the config loads/creates with profiles (the "state exists" step)
///   manage    -> add a plugin, add a profile, enable it; must persist through save/reload (the main action)
///   tweak     -> the Large-Address-Aware patch actually flips the PE flag (a second real action)
///   hud       -> the on-screen information the launcher shows (profiles, plugins, status) is populated
/// </summary>
public static class SelfTestRunner
{
    private sealed class Step
    {
        public string step { get; set; } = "";
        public bool passed { get; set; }
        public string detail { get; set; } = "";
    }

    public static void Run(string outputPath)
    {
        var steps = new List<Step>();
        // Keep scratch inside the app's own output folder (never OS temp or anywhere outside the project).
        var scratchDir = Path.Combine(AppContext.BaseDirectory, "selftest-scratch");
        Directory.CreateDirectory(scratchDir);
        var cfgPath = Path.Combine(scratchDir, "config.json");
        try { if (File.Exists(cfgPath)) File.Delete(cfgPath); } catch { }

        // The launcher is a tool, so the three required steps map onto ITS core loop:
        //   move -> navigate (switch the active profile; the plugin list follows)
        //   act  -> the main actions (add+enable a plugin that persists; apply the LAA tweak; inject readiness)
        //   hud  -> the on-screen information the launcher shows is populated

        // move: switching profiles changes which plugins show as enabled.
        try
        {
            var vm = new MainViewModel(cfgPath);
            vm.ActiveProfile = vm.Profiles[0];
            int enabledFirst = vm.PluginRows.Count(r => r.IsEnabled);
            vm.ActiveProfile = vm.Profiles[1];
            int enabledSecond = vm.PluginRows.Count(r => r.IsEnabled);
            bool moved = vm.PluginRows.Count > 0 && enabledFirst != enabledSecond;
            steps.Add(new Step
            {
                step = "move",
                passed = moved,
                detail = $"switched profile '{vm.Profiles[0].Name}' ({enabledFirst} enabled) -> " +
                         $"'{vm.Profiles[1].Name}' ({enabledSecond} enabled); plugin list updated"
            });
        }
        catch (Exception ex) { steps.Add(Fail("move", ex)); }

        // act: the main actions — add + enable a plugin (must persist), apply the LAA tweak, check inject readiness.
        try
        {
            var vm = new MainViewModel(cfgPath);
            vm.AddProfile("SelfTest");
            string id = vm.AddPlugin(new PluginEntry { Name = "SelfTest Plugin", Version = "1.0.0.0", Path = cfgPath });
            vm.SetPluginEnabled(id, true);
            var reloaded = ConfigService.Load(cfgPath);
            bool persisted = reloaded.Plugins.ContainsKey(id)
                             && reloaded.Profiles.Any(p => p.Name == "SelfTest" && p.EnabledPlugins.Contains(id));

            var pe = BuildSyntheticPe();
            bool laaOk = LargeAddressAwareService.ApplyToBuffer(pe)
                         && LargeAddressAwareService.Inspect(pe) == LargeAddressAwareService.State.Applied;

            // Exercise the real integrity-check byte pattern decompiled from the original.
            var buf = BuildBufferWithIntegrityPattern();
            var replacer = new BinaryPatternReplacer(GameTweakService.IntegrityCheckFind, GameTweakService.IntegrityCheckReplace);
            var hits = replacer.FindAndReplace(buf, replace: true);
            bool integrityOk = hits.Count == 1 && buf[200] == 0x90 && buf[207] == 0xEB;

            int hookCount = HookTable.Hooks.Count;
            var readiness = vm.Inject();

            // Auto-inject: turn the per-character toggle on, simulate that character's client appearing,
            // and confirm the watcher injects exactly once (and not again while the client stays up).
            var autoCfg = ConfigService.Load(cfgPath);
            var target = autoCfg.Profiles.First(p => p.Name == "SelfTest");
            target.AutoInject = true;
            int alivePid = Process.GetCurrentProcess().Id; // a real, running pid so de-dup holds
            int injected = 0;
            var watcher = new AutoInjectService(
                autoCfg,
                detectLogins: () => new[] { new AutoInjectService.Login(alivePid, "SelfTest") },
                inject: (prof, login, paths) => injected++);
            watcher.Poll();
            watcher.Poll(); // same client still up -> must not re-inject
            // Character detection from the window title, like the original.
            bool titleOk = AutoInjectService.CharacterFromWindowTitle("Anarchy Online - SelfTest") == "SelfTest"
                           && AutoInjectService.CharacterFromWindowTitle("Anarchy Online") is null;
            bool autoOk = injected == 1 && watcher.MatchProfile("nobody") is null && titleOk;
            bool relogOk = RelogCheck(autoCfg, alivePid);
            bool logoutOk = LogoutCheck(vm, cfgPath, alivePid);
            bool placementOk = PlacementCheck(scratchDir);
            bool launchOk = GameLaunchCheck(vm, cfgPath, scratchDir);
            bool logFilterOk = LogFilterCheck();

            // Rename + delete a profile (own scratch config so the other steps' counts are untouched).
            var rdPath = Path.Combine(scratchDir, "rename-delete.json");
            try { if (File.Exists(rdPath)) File.Delete(rdPath); } catch { }
            var rdVm = new MainViewModel(rdPath);
            rdVm.AddProfile("ToRename");
            rdVm.RenameActiveProfile("Renamed");
            var afterRename = ConfigService.Load(rdPath);
            bool renameOk = afterRename.Profiles.Any(x => x.Name == "Renamed")
                            && afterRename.Profiles.All(x => x.Name != "ToRename");
            rdVm.DeleteActiveProfile();
            var afterDelete = ConfigService.Load(rdPath);
            bool deleteOk = afterDelete.Profiles.All(x => x.Name != "Renamed");

            // Plugin import rules from the original: empty + \obj\ guards and version-info metadata.
            var objMsg = PluginImport.ValidatePluginPath(@"C:\proj\obj\Plugin.dll");
            bool importOk = PluginImport.ValidatePluginPath("") != null
                            && objMsg != null && objMsg.Contains("\\bin\\")
                            && PluginImport.ValidatePluginPath(cfgPath) is null
                            && !string.IsNullOrEmpty(
                                   PluginImport.BuildPluginEntry(Process.GetCurrentProcess().MainModule?.FileName ?? "").Version);

            bool shadowOk = ShadowReloadCheck(scratchDir);
            bool offlineOk = OfflineGuardCheck(vm);
            bool attachedOk = AttachedPipeCheck();
            bool freshOk = FreshStartCheck(scratchDir);

            bool ok = persisted && laaOk && integrityOk && hookCount >= 22
                      && autoOk && renameOk && deleteOk && importOk && shadowOk && relogOk && logFilterOk
                      && offlineOk && attachedOk && logoutOk && placementOk && launchOk && freshOk;
            steps.Add(new Step
            {
                step = "act",
                passed = ok,
                detail = $"plugin persisted={persisted}; LAA bit set={laaOk}; integrity patched={integrityOk}; " +
                         $"{hookCount} native hooks; auto-inject once={autoOk}; rename={renameOk} delete={deleteOk}; " +
                         $"import rules={importOk}; relog in same client={relogOk}; unload at logout + restore={logoutOk}; " +
                         $"window placement saved={placementOk}; game launch command={launchOk}; " +
                         $"log since inject={logFilterOk}; shadow copy + rebuild watch={shadowOk}; " +
                         $"offline guard={offlineOk}; attached-client check={attachedOk}; " +
                         $"fresh start empty={freshOk}; inject readiness " +
                         $"({(readiness.CanInjectNow ? "client running, left untouched" : "no game client")})"
            });
        }
        catch (Exception ex) { steps.Add(Fail("act", ex)); }

        // hud: the information the launcher presents is populated.
        try
        {
            var vm = new MainViewModel(cfgPath);
            var readiness = vm.Inject();
            bool ok = vm.Profiles.Count > 0 && vm.PluginRows.Count > 0
                      && !string.IsNullOrEmpty(vm.Status) && readiness.Notes.Count > 0;
            steps.Add(new Step
            {
                step = "hud",
                passed = ok,
                detail = $"{vm.Profiles.Count} profiles, {vm.PluginRows.Count} plugins and a status line are shown"
            });
        }
        catch (Exception ex) { steps.Add(Fail("hud", ex)); }

        var report = new { version = 1, steps };
        var json = JsonConvert.SerializeObject(report, Formatting.Indented);

        var full = Path.GetFullPath(outputPath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(full, json);
    }

    /// <summary>
    /// Headless runs never reach EasyHook: the injector refuses, auto-inject won't start, and the
    /// Inject button only reports what it would have done (a real client may be running right now).
    /// </summary>
    private static bool OfflineGuardCheck(MainViewModel vm)
    {
        if (!InjectionService.Offline) return false;
        bool refused;
        try
        {
            InjectionService.InjectOrReload(Process.GetCurrentProcess().Id, "SelfTest", new[] { "x.dll" });
            refused = false;
        }
        catch (InvalidOperationException ex) { refused = ex.Message.StartsWith("Offline"); }

        var cfg = new AppConfig();
        cfg.Profiles.Add(new Profile { Name = "SelfTest", AutoInject = true });
        var watcher = new AutoInjectService(cfg);
        watcher.Start();
        bool watcherIdle = !watcher.IsRunning;

        vm.Inject(); // must not inject; status is either "no client" or "Offline mode: would inject"
        bool noRealInject = !vm.Status.StartsWith("Injected") && !vm.Status.StartsWith("Reloaded")
                            && !vm.Status.StartsWith("Failed");
        return refused && watcherIdle && noRealInject;
    }

    /// <summary>
    /// A client whose bootstrap pipe exists is attached to another launcher: the pipe probe must see a
    /// listening and a connected pipe, and no pipe at all, without connecting to anything real.
    /// </summary>
    private static bool AttachedPipeCheck()
    {
        string name = "rtmsharp-selftest-" + Guid.NewGuid().ToString("N");
        bool none = InjectionService.GetPipeState(name) == InjectionService.PipeState.None;

        using var server = new System.IO.Pipes.NamedPipeServerStream(name, System.IO.Pipes.PipeDirection.InOut, 1,
            System.IO.Pipes.PipeTransmissionMode.Message, System.IO.Pipes.PipeOptions.Asynchronous);
        var wait = server.WaitForConnectionAsync();
        bool listening = InjectionService.GetPipeState(name) == InjectionService.PipeState.Listening;

        using var client = new System.IO.Pipes.NamedPipeClientStream(".", name, System.IO.Pipes.PipeDirection.InOut);
        client.Connect(2000);
        wait.Wait(2000);
        bool busy = InjectionService.GetPipeState(name) == InjectionService.PipeState.Busy;
        return none && listening && busy;
    }

    /// <summary>
    /// A real first run (no config.json, not headless) starts empty: no sample profiles or plugins.
    /// The window model must cope with no profile (Inject disabled) and take a first profile.
    /// </summary>
    private static bool FreshStartCheck(string scratchDir)
    {
        var path = Path.Combine(scratchDir, "fresh.json");
        try { if (File.Exists(path)) File.Delete(path); } catch { }
        bool was = ConfigService.SampleWhenMissing;
        ConfigService.SampleWhenMissing = false;
        try
        {
            var cfg = ConfigService.Load(path);
            bool empty = cfg.Profiles.Count == 0 && cfg.Plugins.Count == 0;
            var vm = new MainViewModel(path);
            bool noProfileOk = vm.ActiveProfile is null && !vm.InjectCommand.CanExecute(null)
                               && vm.PluginRows.Count == 0 && vm.Status == MainViewModel.FirstStepsHint;
            vm.AddProfile("First");
            bool addOk = vm.ActiveProfile?.Name == "First"
                         && ConfigService.Load(path).Profiles.Count == 1;
            return empty && noProfileOk && addOk;
        }
        finally { ConfigService.SampleWhenMissing = was; }
    }

    private static Step Fail(string name, Exception ex) => new() { step = name, passed = false, detail = ex.Message };

    /// <summary>A minimal valid PE32 header with the LAA bit clear, for testing the tweak.</summary>
    private static byte[] BuildSyntheticPe()
    {
        var pe = new byte[0x100];
        pe[0] = (byte)'M';
        pe[1] = (byte)'Z';
        int eLfanew = 0x80;
        pe[0x3C] = (byte)(eLfanew & 0xFF);
        pe[0x3D] = (byte)((eLfanew >> 8) & 0xFF);
        pe[eLfanew + 0] = (byte)'P';
        pe[eLfanew + 1] = (byte)'E';
        pe[eLfanew + 2] = 0;
        pe[eLfanew + 3] = 0;
        // Characteristics at eLfanew + 22 left as 0 (LAA not set).
        return pe;
    }

    /// <summary>A buffer containing the real integrity-check find-pattern once, at offset 200.</summary>
    private static byte[] BuildBufferWithIntegrityPattern()
    {
        var buf = new byte[256];
        int o = 200;
        byte?[] p =
        {
            0xE8, null, null, null, null, 0x84, 0xC0, 0x75, null, 0x39,
            0x1D, null, null, null, null, 0x75, null, 0x8B, 0xCF
        };
        for (int i = 0; i < p.Length; i++) buf[o + i] = p[i] ?? (byte)0x11;
        return buf;
    }

    /// <summary>
    /// Shadow copy + auto-reload, minus the game: the plugin's folder is copied to a new generation,
    /// the original can be rewritten while the copy is held open (as the game would hold it), the
    /// watcher reports a rebuild of a watched DLL exactly once (debounced) and ignores other DLLs,
    /// and cleanup removes generations nobody is loading.
    /// </summary>
    private static bool ShadowReloadCheck(string scratchDir)
    {
        var root = Path.Combine(scratchDir, "shadow-test");
        var src = Path.Combine(root, "src");
        var shadowRoot = Path.Combine(root, "shadow");
        try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        Directory.CreateDirectory(src);
        var plugin = Path.Combine(src, "MyPlugin.dll");
        var dep = Path.Combine(src, "MyDep.dll");
        File.WriteAllBytes(plugin, new byte[] { 1, 2, 3 });
        File.WriteAllBytes(dep, new byte[] { 4 });
        File.WriteAllText(Path.Combine(src, "settings.json"), "{}");

        var loaded = ShadowCopyService.Prepare(new[] { plugin }, shadowRoot);
        var copy = loaded[0];
        var copyDir = Path.GetDirectoryName(copy)!;
        bool copiedOk = loaded.Count == 1 && !copy.StartsWith(src, StringComparison.OrdinalIgnoreCase)
                        && File.ReadAllBytes(copy).SequenceEqual(new byte[] { 1, 2, 3 })
                        && File.Exists(Path.Combine(copyDir, "MyDep.dll"))
                        && File.Exists(Path.Combine(copyDir, "settings.json"));

        using var watcher = new PluginWatcher { DebounceMs = 300 };
        var fired = new List<IReadOnlyList<string>>();
        using var signal = new System.Threading.ManualResetEventSlim();
        watcher.Changed += c => { lock (fired) fired.Add(c); signal.Set(); };
        watcher.Watch(new[] { plugin });

        bool unlockedOk;
        using (new FileStream(copy, FileMode.Open, FileAccess.Read, FileShare.None)) // the game's lock
        {
            try
            {
                File.WriteAllBytes(plugin, new byte[] { 9, 9 }); // "rebuild" (several writes)
                File.WriteAllBytes(plugin, new byte[] { 9, 9, 9 });
                File.WriteAllBytes(dep, new byte[] { 5 });       // not watched
                unlockedOk = true;
            }
            catch { unlockedOk = false; }
        }
        signal.Wait(5000);
        System.Threading.Thread.Sleep(600); // a second (wrong) event would land in this window
        bool watchOk;
        lock (fired)
            watchOk = fired.Count == 1 && fired[0].Count == 1
                      && string.Equals(fired[0][0], Path.GetFullPath(plugin), StringComparison.OrdinalIgnoreCase);

        // Reload makes a new generation from the rebuilt file; cleanup keeps it and drops the old one.
        var reloaded = ShadowCopyService.Prepare(new[] { plugin }, shadowRoot);
        bool reloadOk = File.ReadAllBytes(reloaded[0]).SequenceEqual(new byte[] { 9, 9, 9 });
        int deleted = ShadowCopyService.Cleanup(reloaded, shadowRoot);
        bool cleanupOk = deleted == 1 && File.Exists(reloaded[0]) && !File.Exists(copy);

        return copiedOk && unlockedOk && watchOk && reloadOk && cleanupOk;
    }

    /// <summary>
    /// Relogging to another character in the SAME client (same pid) must count as a new login:
    ///  1. without a session: A injects once, B (auto-inject on) injects, character select does nothing;
    ///  2. with a real session holding A's plugins: B logging in relabels the session (SyncCharacters)
    ///     and auto-inject reloads B's set into that client exactly once.
    /// </summary>
    private static bool RelogCheck(AppConfig cfg, int pid)
    {
        var a = cfg.Profiles.First(p => p.Name == "SelfTest");
        var b = cfg.Profiles.First(p => p.Name != "SelfTest" && p.EnabledPlugins.Count > 0);
        a.AutoInject = true;
        b.AutoInject = true;
        var bName = b.Name.Trim();

        // 1. No session (fake injector).
        string? current = "SelfTest";
        var calls = new List<string>();
        var w1 = new AutoInjectService(cfg,
            detectLogins: () => new[] { new AutoInjectService.Login(pid, current) },
            inject: (prof, login, paths) => calls.Add(prof.Name.Trim()));
        w1.Poll(); w1.Poll();                 // A once
        current = null; w1.Poll();            // character select: nothing
        current = bName; w1.Poll(); w1.Poll(); // relog to B: once
        bool noSessionOk = calls.SequenceEqual(new[] { "SelfTest", bName });

        // 2. Real session for this pid with A's plugins loaded (IPC client never connected).
        var ipc = new AOSharp.Bootstrap.IPC.IPCClient("rtmsharp-selftest-" + pid);
        InjectionSessions.Add(new InjectionSession(pid, "SelfTest", ipc, new[] { "a.dll" }, new[] { "a.dll" }));
        try
        {
            current = "SelfTest";
            var reloads = new List<string>();
            var w2 = new AutoInjectService(cfg,
                detectLogins: () => new[] { new AutoInjectService.Login(pid, current) },
                inject: (prof, login, paths) =>
                {
                    reloads.Add(prof.Name.Trim());
                    // what InjectOrReload does on a reload
                    if (InjectionSessions.TryGet(login.ProcessId, out var s)) s.PluginsFor = prof.Name.Trim();
                });
            w2.Poll();                          // A's plugins already loaded: nothing
            current = bName; w2.Poll(); w2.Poll(); // relog to B: one reload
            InjectionSessions.TryGet(pid, out var sess);
            bool sessionOk = reloads.SequenceEqual(new[] { bName })
                             && sess is not null && sess.Character == bName && sess.PluginsFor == bName;
            return noSessionOk && sessionOk;
        }
        finally { InjectionSessions.Eject(pid); }
    }

    /// <summary>
    /// Logout to character select (title without a name):
    ///  1. EjectOnLogout is on by default, also for config files written before 1.5;
    ///  2. a client injected at character select is left alone until its character has been in game;
    ///  3. a blank title only counts after the grace period, then the client is ejected once and its
    ///     plugins are remembered;
    ///  4. the same character logging back in gets the same plugins again, without auto-inject on;
    ///  5. a different character logging in drops the record instead (normal rules apply);
    ///  6. with the setting off nothing is ejected.
    /// The sessions use an IPC client that never connected, so nothing real is touched.
    /// </summary>
    private static bool LogoutCheck(MainViewModel vm, string cfgPath, int pid)
    {
        bool defaultOk = new AppConfig().EjectOnLogout
                         && JsonConvert.DeserializeObject<AppConfig>("{\"Profiles\":[]}")!.EjectOnLogout
                         && vm.EjectOnLogout;

        var plugin = cfgPath; // any existing file stands in for a plugin DLL
        InjectionSession NewSession(string who) =>
            new InjectionSession(pid, who, new AOSharp.Bootstrap.IPC.IPCClient("rtmsharp-selftest-" + Guid.NewGuid().ToString("N")),
                                 new[] { plugin }, new[] { plugin });
        var inGame = new[] { new AutoInjectService.Login(pid, "SelfTest") };
        var charSelect = new[] { new AutoInjectService.Login(pid, null) };
        var t0 = new DateTime(2026, 12, 13, 12, 0, 0);

        try
        {
            // 2. Injected at character select: never ejected before the character has been in game.
            InjectionSessions.Add(NewSession("SelfTest"));
            int early = vm.ApplyLogouts(charSelect, t0) + vm.ApplyLogouts(charSelect, t0.AddSeconds(10));
            bool charSelectOk = early == 0 && InjectionSessions.IsInjected(pid);

            // 3. In game, then logged out: nothing within the grace period, then one eject.
            vm.ApplyLogouts(inGame, t0.AddSeconds(11));
            int during = vm.ApplyLogouts(charSelect, t0.AddSeconds(12)) + vm.ApplyLogouts(charSelect, t0.AddSeconds(14));
            int after = vm.ApplyLogouts(charSelect, t0.AddSeconds(15));
            int again = vm.ApplyLogouts(charSelect, t0.AddSeconds(16));
            bool ejectOk = during == 0 && after == 1 && again == 0 && !InjectionSessions.IsInjected(pid)
                           && InjectionSessions.TryGetUnloaded(pid, out var u) && u.Character == "SelfTest"
                           && u.Plugins.SequenceEqual(new[] { plugin });

            // 4. Same character back in: restored once, even though its profile has auto-inject off.
            var cfg = new AppConfig();
            cfg.Profiles.Add(new Profile { Name = "SelfTest", AutoInject = false });
            var restored = new List<string>();
            var w = new AutoInjectService(cfg, () => inGame,
                (prof, login, paths) => restored.Add(prof.Name + ":" + string.Join(",", paths)));
            w.Poll(); w.Poll();
            bool restoreOk = restored.SequenceEqual(new[] { "SelfTest:" + plugin })
                             && !InjectionSessions.TryGetUnloaded(pid, out _);

            // 5. Logged out again, but a different character logs in: no restore, record dropped.
            InjectionSessions.Add(NewSession("SelfTest"));
            vm.ApplyLogouts(inGame, t0.AddSeconds(20));
            vm.ApplyLogouts(charSelect, t0.AddSeconds(21));
            vm.ApplyLogouts(charSelect, t0.AddSeconds(25));
            var other = new List<string>();
            var w2 = new AutoInjectService(cfg, () => new[] { new AutoInjectService.Login(pid, "SomeoneElse") },
                (prof, login, paths) => other.Add(prof.Name));
            w2.Poll();
            bool otherOk = other.Count == 0 && !InjectionSessions.TryGetUnloaded(pid, out _);

            // 6. Setting off: a logged-out client keeps its plugins.
            vm.EjectOnLogout = false;
            InjectionSessions.Add(NewSession("SelfTest"));
            vm.ApplyLogouts(inGame, t0.AddSeconds(30));
            int off = vm.ApplyLogouts(charSelect, t0.AddSeconds(31)) + vm.ApplyLogouts(charSelect, t0.AddSeconds(40));
            bool offOk = off == 0 && InjectionSessions.IsInjected(pid);

            return defaultOk && charSelectOk && ejectOk && restoreOk && otherOk && offOk;
        }
        finally
        {
            vm.EjectOnLogout = true;
            InjectionSessions.Eject(pid);
            InjectionSessions.ForgetUnloaded(pid);
        }
    }

    /// <summary>
    /// The AO button: start parameters typed alone or pasted as a whole shortcut line (quoted or not)
    /// give the same arguments; a folder in the path field means its AnarchyOnline.exe; and in offline
    /// mode the button only reports the command (nothing is started).
    /// </summary>
    private static bool GameLaunchCheck(MainViewModel vm, string existingFile, string scratchDir)
    {
        const string exe = @"E:\Games\Anarchy Online\AnarchyOnline.exe";
        bool argsOk = GameLauncher.NormalizeArguments("IA1 IP2 DU", exe) == "IA1 IP2 DU"
                      && GameLauncher.NormalizeArguments(@"E:\AO1\Anarchy Online\AnarchyOnline.exe IA1 IP2 DU", exe) == "IA1 IP2 DU"
                      && GameLauncher.NormalizeArguments("\"E:\\AO1\\Anarchy Online\\AnarchyOnline.exe\"  IA1 IP2", exe) == "IA1 IP2"
                      && GameLauncher.NormalizeArguments("AnarchyOnline.exe", exe) == ""
                      && GameLauncher.NormalizeArguments("   ", exe) == ""
                      && GameLauncher.NormalizeArguments("Other.exe IA1", exe) == "Other.exe IA1"
                      && GameLauncher.Describe(exe, null) == "\"" + exe + "\"";
        bool pathOk = GameLauncher.NormalizeClientPath(scratchDir) == Path.Combine(scratchDir, "AnarchyOnline.exe")
                      && GameLauncher.NormalizeClientPath("  \"" + existingFile + "\" ") == existingFile;

        var oldPath = vm.Config.ClientPath;
        var oldArgs = vm.Config.LaunchArguments;
        try
        {
            vm.Config.ClientPath = existingFile; // any existing file stands in for the client
            vm.Config.LaunchArguments = "IA1 IP2 DU";
            var status = vm.LaunchGame();
            bool offlineOk = status.StartsWith("Offline mode") && status.Contains("IA1 IP2 DU")
                             && vm.LaunchToolTip.Contains("IA1 IP2 DU");
            return argsOk && pathOk && offlineOk;
        }
        finally
        {
            vm.Config.ClientPath = oldPath;
            vm.Config.LaunchArguments = oldArgs;
        }
    }

    /// <summary>The window's size and position survive a save and load of config.json; old configs have none.</summary>
    private static bool PlacementCheck(string scratchDir)
    {
        var path = Path.Combine(scratchDir, "placement.json");
        try { if (File.Exists(path)) File.Delete(path); } catch { }
        var cfg = new AppConfig
        {
            Window = new WindowPlacement { Left = -1200, Top = 40, Width = 900, Height = 500, Maximized = true }
        };
        ConfigService.Save(cfg, path);
        var w = ConfigService.Load(path).Window;
        bool roundTrip = w is not null && w.Left == -1200 && w.Top == 40 && w.Width == 900 && w.Height == 500 && w.Maximized;
        bool oldConfig = JsonConvert.DeserializeObject<AppConfig>("{\"Profiles\":[]}")!.Window is null;
        return roundTrip && oldConfig;
    }

    /// <summary>The inject popup shows only bootstrap log entries from this inject (stack traces included).</summary>
    private static bool LogFilterCheck()
    {
        var since = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.FromHours(1));
        var log = string.Join("\r\n",
            "2026-12-10 23:54:54.163 +01:00 [ERR] old error",
            "   at Old.Trace()",
            "2026-12-11 10:00:01.000 +01:00 [ERR] new error",
            "   at New.Trace()",
            "");
        var lines = InjectionService.EntriesSince(log, since).ToList();
        bool filterOk = lines.Count == 2 && lines[0].EndsWith("new error") && lines[1].Contains("New.Trace");
        bool emptyOk = !InjectionService.EntriesSince(log, since.AddDays(1)).Any();
        return filterOk && emptyOk;
    }
}
