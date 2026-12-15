# MECHANICS — RTMsharp

AOSharp/RTMsharp is a **tool**, not a game, so this sheet records the constants and rules that shape
how the launcher and the injection pipeline behave, each with where it came from. Items I could not
confirm from the evidence are marked **estimated**.

## Launcher

| Thing | Value | Source |
|---|---|---|
| Config file | `config.json` beside the exe | original Release folder |
| Plugins | map `id -> { Name, Version, Path }` | `config.json`, `AOSharp.Config`/`PluginModel` |
| Profiles | list `{ Name, EnabledPlugins:[id] }` | `config.json`, `AOSharp.Profile` |
| Window actions | Add plugin, Remove, toggle enabled, Inject, Eject, Tweaks | `MainWindow` methods (ev_0b4d6b32c338) |
| Invalid-path cue | a plugin whose `.dll` is missing is flagged | `PathIsInvalidConverter` in launcher |
| Original look | WPF + MahApps.Metro, dark | dependencies (ev_b9c372529bf7) |
| Original runtime | .NET Framework 4.8 | `AOSharp.exe.config` |

### Plugin & profile model (decompiled)

| Thing | Value | Source |
|---|---|---|
| Plugin fields | `PluginModel { Name, Version, Path, IsEnabled, RemoveCommand }` | token `0x0200000d` |
| Enabled state | runtime UI flag only; **persisted per profile** via `Profile.EnabledPlugins` (ids) | `PluginModel.IsEnabled` 0x06000066 + config.json |
| Remove plugin | by **key** — `RemovePluginConverter` (0x06000059) → `Tuple<dict,key>`; `Remove` (0x0600006d) → `dict.Remove(key)` | tokens shown |
| Add plugin: Name | `FileVersionInfo.ProductName` of the DLL | AddPluginButton_Click token `0x060000a6` |
| Add plugin: Version | `FileVersionInfo.FileVersion` of the DLL | token `0x060000a6` |
| Add plugin: key | `Utils.HashFromFile` (MD5) | tokens `0x060000a6` / `0x06000031` |
| Add plugin: guards | empty → "No plugin path specified."; path with `\obj\` rejected, suggest `\bin\`; missing file ignored | token `0x060000a6` |
| Enable/disable plugin | add/remove the plugin **key** in `Profile.EnabledPlugins`, then `Config.Save()` (adds the profile to Config if it was login-auto-created) | `PluginEnabledCheckBox_Click` |
| Select profile | each plugin's `IsEnabled` = `profile.EnabledPlugins.Contains(key)` | `ProfileListBox_SelectionChanged` |
| Eject | `Profile.Eject()` (IPC disconnect) + re-enable the plugin grid | `EjectButton_Clicked` + `Profile.Eject` 0x0600007d |
| Rename / delete profile | **not in the original** (profiles auto-created from logins) — an RTMsharp addition | RefreshProfiles 0x0600008f |

RTMsharp mirrors this: `PluginRow.IsEnabled` is runtime state, persistence is per-profile, and
`RemovePlugin` removes by the MD5 key (and also clears the id from every profile — a small correctness
improvement over the original, which leaves dangling ids).

RTMsharp reproduces the behaviour with in-box WPF (dark style recreated) on **net9.0-windows**, and
System.Text.Json instead of Newtonsoft.Json — so it builds with no package restore.

## Large Address Aware tweak (fully implemented, decompiled from `LargeAddressAwareTweak`)

Type token `0x02000013`; `Run()` is token `0x06000094`; `PatchLargeAddressAware` is token
`0x06000098` (rva 14952). The IL confirms my implementation byte-for-byte:

| Thing | Value (from IL) | Source token |
|---|---|---|
| MZ check | `ReadUInt16() == 23117` (0x5A4D) | 0x06000098 |
| `e_lfanew` | seek `60` (0x3C), `ReadInt32` | 0x06000098 |
| PE check | `ReadUInt32() == 17744` (0x4550) | 0x06000098 |
| Characteristics | seek `e_lfanew + 22`, `ReadUInt16` | 0x06000098 |
| Flag test/set | `(ch & 32)==32` skip; else `ch | 32`, write back | 0x06000098 |
| Target (LAA) | `AnarchyOnline.exe` (the client) | 0x06000098 |

The full original `Run()` also does more, now reproduced in `Services/GameTweakService.cs`:

| Thing | Value (from IL) | Source token |
|---|---|---|
| Integrity patch target | `Anarchy.exe` (the launcher) | 0x06000096 |
| Integrity find pattern | `E8 ?? ?? ?? ?? 84 C0 75 ?? 39 1D ?? ?? ?? ?? 75 ?? 8B CF` | 0x06000093 |
| Integrity replace pattern | `90 90 90 90 90 90 90 EB ?? 39 1D ?? ?? ?? ?? ?? ?? ?? ??` | 0x06000093 |
| "New engine" guard | refuse if `Cheetah.dll` exists in install folder | `IsNewEngine` 0x0600009a |
| Version | read `version.id`, trim | 0x06000093 |
| Backup naming | `<exe>_<version>.bak` | 0x06000093 |
| Preflight codes | Passed=0, NewEngine=4, CantOpenAnarchy.exe=5, CantOpenAnarchyOnline.exe=6, IntegrityNotFound=8 | `_errorMessages` 0x06000093 |

Verified in `--self-test`: the LAA bit on a synthetic PE and the integrity pattern find/replace.

## Injection pipeline (studied; live inject is the next milestone)

Real launcher-side inject flow — `AOSharp.Profile.Inject(enabledPluginPaths)` (token `0x0600007c`),
reached from `InjectButton_Clicked` (token `0x060000aa`, which gathers `Config.Plugins` enabled in
the active profile and selects their `Path`s; errors `"No plugins selected."` / `"Failed to
inject."`):

1. `EasyHook.RemoteHooking.Inject(Process.Id, "AOSharp.Bootstrap.dll", "", [pid])` — attaches to the
   already-running client **by PID** and injects the bootstrap (not `CreateAndInject`).
2. `new IPCClient(pid).Connect(10000)` — 10 000 ms IPC connect timeout.
3. `Send(LoadAssemblyMessage { Assemblies = enabledPluginPaths })` — the enabled plugin **file paths**
   are the payload the bootstrap loads.
4. On IPC disconnect → clear client + `IsInjected=false`; on failure → Serilog `"Failed to inject
   bootloader."`. `Eject` (token `0x0600007d`) calls `IPCClient.Disconnect()`.

Inside the client, `AOSharp.Bootstrap.Main` is the EasyHook `IEntryPoint`: it starts an IPC server,
then **`SetupHooks` resolves native exports by their MSVC-decorated symbol name** (not by offset) and
routes each to a managed delegate via `CreateHook(module, symbol, delegate)`. It loads
`plugins\AOSharp.Core.dll` over IPC and logs to `AOSharp.Bootstrapper.txt`.

RTMsharp **implements** the launcher side for real on **.NET Framework 4.8 / prefer-32-bit** (to match
the client + EasyHook), reusing the person's own `EasyHook` + `AOSharp.Bootstrap` binaries:
`Services/InjectionService.Inject(pid, paths)` calls `RemoteHooking.Inject(pid, "AOSharp.Bootstrap.dll",
"", [pid])`, then `new IPCClient(pid).Connect(10000)` and `Send(LoadAssemblyMessage { Assemblies =
paths })` — verbatim `Profile.Inject`. Plugin ids are the MD5 of the DLL (`ConfigService.PluginId`).
The target PID is the client whose window-title character matches the profile (else the only client).

Bootstrap side (decompiled `Main`, for reference — these are the person's binaries, not reimplemented):

| Thing | Value | Source |
|---|---|---|
| IPC server name | `inChannelName` = the pid passthru from `RemoteHooking.Inject` | `Main..ctor` |
| Bootstrap log | `AOSharp.Bootstrapper.txt`, 1 GB rolling, 31 files | `Main..ctor` |
| `Run` | wait up to 10 s for connect, then block on the unload event | `Main.Run` |
| Plugin domain | a new AppDomain **named** "plugins" (name, not a path), `ApplicationBase = CurrentDomain.BaseDirectory` = the **game folder** | `OnAssembliesChanged` |
| Core load | `<game folder>\AOSharp.Core.dll` | `OnAssembliesChanged` |
| Plugin load | each **absolute path** in `LoadAssemblyMessage.Assemblies` | `OnAssembliesChanged` |
| Core load detail | `Assembly.LoadFile(core)` + `Assembly.Load` of **every** Core reference, then bind `AOSharp.Core.Game.Init/Teardown/OnUpdateInternal`, `DynelManager.OnDynelSpawned`, `Network.On*Message`, `UIController.On*` … and call **`Game.Init()`** (this installs the hooks) | `PluginProxy.LoadCore` |
| Core deps needed in game folder | AOSharp.Common, Serilog(+File/Console/Debug sinks), Newtonsoft.Json, HtmlAgilityPack, System.Memory/Buffers/Unsafe/Threading.Tasks.Extensions/Diagnostics.DiagnosticSource/Threading.Channels/Numerics.Vectors | `PluginProxy.LoadCore` |
| Plugin requirements | a **public** type implementing `AOSharp.Core.IAOPluginEntry` with instance `Init` + `Teardown` and a parameterless ctor | `PluginProxy.LoadPlugin` |

**Consequence:** if plugins "inject but do nothing", the usual cause is `LoadCore` failing because Core or
one of its dependencies is missing from the game folder — visible in `AOSharp.Bootstrapper.txt`. RTMsharp
now seeds the whole set into the game folder when `AOSharp.Core.dll` is absent, and surfaces that log.

**Consequence (confirmed via `EasyHook.InjectionLoader`):** EasyHook loads the bootstrap into the
target's **default AppDomain** without changing the base, so inside AnarchyOnline.exe
`CurrentDomain.BaseDirectory` = the **game folder**. The bootstrap's "plugins" sub-AppDomain therefore
resolves `AOSharp.Bootstrap.dll` (for PluginProxy), `AOSharp.Core.dll` and **all their dependencies**
from the **game folder**. If any is missing there, loading fails with `0x80070002` (file-not-found).
RTMsharp therefore seeds the **complete** runtime set (bootstrap, Core, Common, EasyHook, Serilog(+sinks),
Newtonsoft, HtmlAgilityPack, System.* shims) into the game folder on inject — copying only the files that
are missing, so a working AOSharp install is never overwritten.

Real hook table — module → decorated export → purpose (decompiled from `SetupHooks`,
ev_7cde06b6; reproduced verbatim in `Services/HookTable.cs`):

| Module | Export (decorated) | Purpose |
|---|---|---|
| Gamecode.dll | `?RunEngine@n3EngineClientAnarchy_t@@UAEXM@Z` | game loop (per-frame, float dt) |
| Gamecode.dll | `?N3Msg_CastNanoSpell@n3EngineClientAnarchy_t@@...` | cast nano/spell |
| Gamecode.dll | `?N3Msg_PerformSpecialAction@n3EngineClientAnarchy_t@@...` | special action |
| Gamecode.dll | `?PlayfieldInit@n3EngineClientAnarchy_t@@UAEXI@Z` | playfield init |
| Gamecode.dll | `?N3Msg_SendInPlayMessage@n3EngineClientAnarchy_t@@QBE_NXZ` | send in-play message |
| N3.dll | `?AddChildDynel@n3Playfield_t@@...` | dynel (entity) spawn |
| GUI.dll | `?TeleportStartedMessage@FlowControlModule_t@@CAXXZ` | teleport started |
| Gamecode.dll | `?TeleportFailed@TeleportTrier_t@@QAEXXZ` | teleport failed |
| GUI.dll | `?ModuleActivated@OptionPanelModule_c@@...` | option panel activated |
| GUI.dll | `?ViewDeleted@WindowController_c@@...`, `?RemoveWindow@WindowController_c@@...` | window lifecycle |
| MessageProtocol.dll | `?DataBlockToMessage@@YAPAVMessage_t@@IPAX@Z` | decode incoming packet |
| GUI.dll | `?SlotJoinTeamRequest@TeamViewModule_c@@...` (+TooLow/TooHigh) | team join |
| GUI.dll | `?HandleGroupMessage@ChatGUIModule_c@@...` | group chat message |
| GUI.dll | `?SlotContainerOpened@InventoryGUIModule_c@@...` | container opened |
| GUI.dll | `?SetValue@ButtonBase_c@@...`, `?SlotButtonToggled@CheckBox_c@@...`, `?Select@MultiListViewItem_c@@...` | UI widgets |
| AFCM.dll | `?GetID@DynamicID_t@@QAEHPBD_N@Z` | resolve dynamic id |
| Connection.dll | `?Send@Connection_t@@QAEHIIPBX@Z` | network send |
| ws2_32.dll | `recv` | raw socket recv |

| Thing | Value | Source |
|---|---|---|
| Plugin entry contract | `IAOPluginEntry` / `AOPluginEntry` | `AOSharp.Core` (ev_9913122058bb) |
| Core loaded from | `plugins\AOSharp.Core.dll` | `Main.OnAssembliesChanged` (ev_7cde06b6) |
| Bootstrap log file | `AOSharp.Bootstrapper.txt` | `Main..ctor` (ev_7cde06b6) |
| AO client process name | `AnarchyOnline` | **estimated** (common client name) |

**Why the live inject isn't exercised here:** it requires the running 32-bit Anarchy Online client
and the native EasyHook runtime, neither present in this build/check environment. RTMsharp instead
runs a readiness check (client found? running? runtime present?) and reports exactly what's missing.
Recorded as an open unknown in the investigation.

## Auto-inject on login (RTMsharp feature, not in the original)

A per-character toggle (`Profile.AutoInject`, persisted in config.json). `Services/AutoInjectService`
polls every 2000 ms: it lists the open AO clients, resolves which character each is (via an injectable
resolver), and for any character whose profile has the toggle on it injects that profile's plugins —
exactly **once per client process id**, re-arming when the client closes. Match rule: logged-in
character equals the profile name (trimmed, case-insensitive).

Reading *which* character a client is logged in as reuses the original's own trick
(`AOSharp.Models.ProfilesModel.RefreshProfiles`, token `0x0600008f`, which polls on a 1 s
`DispatcherTimer`): the AO client puts the character in its **window title** `"Anarchy Online -
<Name>"`, so RTMsharp reads `Process.MainWindowTitle` and takes the part after the `'-'` (split into
2). No injection is needed to know who logged in — that part is live and real. (This is also why
config.json profile names carry a leading space: they come from `title.Split('-', 2)[1]`.) Only the
final EasyHook inject still needs the live 32-bit game. The toggle, window-title detection, matching,
per-client de-duplication and inject trigger are verified in `--self-test`.

| Thing | Value | Source |
|---|---|---|
| Client process name | `AnarchyOnline` | RefreshProfiles token `0x0600008f` |
| Original refresh poll | 1 s `DispatcherTimer` | ProfilesModel ctor token `0x0600008e` |
| Character from title | `MainWindowTitle.Split('-', 2)[1]` | RefreshProfiles token `0x0600008f` |
| Profile match | original: `profile.Name == Split('-',2)[1]` (ordinal, case-sensitive, keeps leading space); RTMsharp trims + ignores case (more forgiving) | `b__0` token `0x060000af` |
