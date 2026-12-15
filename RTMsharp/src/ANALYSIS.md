# AOSharp — analysis, and the plan for RTMsharp

## What AOSharp is

AOSharp is a **.NET Framework 4.8 plugin-injection framework** for the MMO *Anarchy Online*. It lets
people write C# plugins (bots, helpers, UI add-ons) and load them into the game at runtime. It ships
as four assemblies plus the native EasyHook runtime:

| Assembly | Role | Size |
|---|---|---|
| **AOSharp.exe** | WPF/MahApps launcher: manage plugins & profiles, tweaks, inject | 30 types |
| **AOSharp.Bootstrap.dll** | EasyHook `IEntryPoint` injected into the game; installs hooks + IPC | 42 types |
| **AOSharp.Core.dll** | The plugin SDK that plugins reference | 327 types / 1509 methods |
| **AOSharp.Common.dll** | Shared game-data model (stats, ids, identities, enums) | 590 types / 5229 fields |
| EasyHook32.dll, EasyLoad32.dll, EasyHook32Svc.exe | native hooking/injection | — |

### How it works, end to end

1. **Launcher** reads `config.json` (a `Plugins` map and named `Profiles`), lets you add/remove
   plugin DLLs and toggle which are enabled per profile.
2. Clicking **Inject** uses **EasyHook** to launch or attach to `AnarchyOnline.exe` and inject
   `AOSharp.Bootstrap`.
3. **Bootstrap** (`Main`, an `IEntryPoint`) opens an **IPC** channel back to the launcher and
   **hooks named engine functions** — the game loop `N3EngineClientAnarchy_RunEngine`, dynel spawns,
   nano casts, chat, network send/recv, UI events (see `MECHANICS.md`).
4. The launcher sends `LoadAssemblyMessage` over IPC; **AOSharp.Core** loads the enabled plugin DLLs
   inside the game and raises clean events from the raw hooks.
5. **Plugins** implement `IAOPluginEntry` and use the Core SDK: `DynelManager`, `LocalPlayer`,
   `SimpleChar`, `Spell`/`SpellData`, inventory (`SimpleItem`, `WeaponItem`), `Mission`, `Team`,
   `Trade`, `Targeting`, `Network`/`PacketFactory`, `Movement.MovementController`/`Path`, an in-game
   `UI` toolkit (windows, buttons, list views), `Coroutine`, and the `Offsets` table of client
   memory addresses.

## Decision for this first build

The user asked to "analyze AOsharp and start creating my own version." Because this is a tool (and
the request names "RTM**sharp**"), RTMsharp is built in **C#/.NET**, not the game-default stack. The
honest first increment is the piece that is user-facing, runnable, and testable here: the
**launcher**. The injection engine and the large SDK are a multi-session effort and — critically —
can only be *run* against the live game, which isn't present in this environment.

## What RTMsharp contains now

- A modern **WPF launcher** (net9.0-windows), offline-safe, dark Metro style recreated.
- Drop-in **config.json** compatibility (same schema).
- Profiles + plugin enable/disable with immediate save; missing-DLL detection.
- **Large Address Aware** tweak — fully implemented and unit-tested (flips the real PE flag).
- **Injection readiness** check wired to Inject/Eject (finds the client, running process, runtime).
- `--screenshot` and `--self-test` entry points for automated checks.

## Roadmap (ordered)

1. **Injection engine** — reference EasyHook (32-bit), implement `RemoteHooking.CreateAndInject`
   from the launcher, and a `RTMsharp.Bootstrap` `IEntryPoint` with the IPC channel. Testable only
   with the game running.
2. **Hook layer** — re-establish the engine hooks (game loop, dynel spawn, cast, chat, network).
   The function **offsets/signatures must be re-derived against the current AO client** — the single
   biggest piece of work, and the main thing that rots in the original.
3. **Plugin SDK** — rebuild the `IAOPluginEntry` contract and the high-value surface first
   (`LocalPlayer`, `DynelManager`, `Spell`, inventory, `MovementController`), so existing-style
   plugins can be ported.
4. **Shared data model** — port the enums/ids/identity structures as needed by the SDK.
5. **Improvements over AOSharp** (the "better version"): modern .NET, a plugin manager that can
   hot-reload, clearer logging, and per-profile launch options — to be prioritised with the user.

## Open unknowns

- Whether an AO client is installed/running here to exercise injection (recorded; high severity).
- Which improvements the user wants first (the person asked me to decide; see the build summary).
