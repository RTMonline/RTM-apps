# RTMsharp

A launcher for **AOSharp** plugins, the C# plugins that are injected into the game **Anarchy Online**:
a modern, runnable **launcher** plus a roadmap for the injection runtime and plugin SDK.

> **Built on AOSharp.** RTMsharp uses the runtime of AOSharp by Tyler Delmus and the AOSharp
> contributors (<https://gitlab.com/never-knows-best/aosharp>) unchanged. The foundation, and the
> credit for it, belong to them. See `CREDITS.md` and `THIRD-PARTY-NOTICES.txt`.

> Not a game. AOSharp (and therefore RTMsharp) is a developer/modding tool. The self-test's
> move/act/hud steps map onto the launcher's own core loop; see `ANALYSIS.md` for what was built and why.

## What works today

- **Launcher UI** (WPF, dark Metro style) — manage plugins and profiles, drop-in compatible with
  AOSharp's `config.json`.
- **Profiles** — group plugins per character/playstyle; enable/disable with checkboxes; changes save
  immediately.
- **Tweaks → Large Address Aware** — flips the real PE flag in `AnarchyOnline.exe` so the 32-bit
  client can use ~4 GB of memory (keeps a `.bak`).
- **Inject / Eject** — **real EasyHook injection** into the running client (reusing AOSharp's proven
  bootstrap): it finds the client for the selected character, injects `AOSharp.Bootstrap.dll`, and
  sends the enabled plugins to load. Needs the live 32-bit game, so it isn't exercised by the headless
  build checks.
- **Open logs** — opens the log folder (`logs\` next to the exe) for easy debugging.
- **Auto-inject on login** — a per-character toggle: turn it on for a profile and RTMsharp watches
  for that character's Anarchy Online client and injects its plugins automatically, once per client,
  so you don't switch back to click Inject. It reads *which* character a client is from the game's
  window title (the same way the original does) and then performs the real EasyHook injection. Toggle,
  detection, matching, injection and trigger are all wired; verify injection on your machine with the game.

- **Reload plugins** — when a character is already injected, the Inject button becomes *Reload plugins*:
  it re-sends the ticked plugins over the open channel and the bootstrap swaps them live (no second
  inject). Eject unloads only the selected character; an *injected* badge shows which ones are live.
- **Plugin dev loop (opt-in)** — *Shadow-copy plugins* makes the game load copies (in `shadow\` next to
  the exe), so your build output isn't locked and you can rebuild while injected. *Reload automatically
  when a plugin is rebuilt* watches the injected DLLs and reloads them in every client that uses them
  (~1.5 s after the build goes quiet). Caveat: a plugin that saves settings next to its own DLL writes
  into the copy, and those changes are lost on reload. If you switch shadow copy on while a client is
  already injected, press *Reload plugins* once so the game lets go of the originals.

## Build & run

```
dotnet build RTMsharp.csproj          # net48, AnyCPU prefer-32-bit; references the binaries in libs\
bin\Debug\net48\RTMsharp.exe          # open the launcher
```

Headless modes used by the automated checks:

```
RTMsharp.exe --screenshot shots/now.png     # draws ~120 frames offscreen (no focus), saves a PNG, exits
RTMsharp.exe --screenshot shots/tw.png --window tweaks  # same, for the Tweaks window
RTMsharp.exe --screenshot shots/fr.png --fresh          # the main window as a first run shows it (empty)
RTMsharp.exe --self-test  shots/report.json # scripts the core loop, writes pass/fail JSON, exits
```

Both headless modes run **offline**: they never inject, reload or auto-inject a real client, even
while the game is running (the Inject step only reports what it would have done).

A real first run (no `config.json`) starts **empty**, with a hint in the status line. The headless
modes use sample profiles and plugins instead when no config exists (`ConfigService.SampleWhenMissing`),
so the self-test can switch profiles and the screenshot shows a filled window; `--fresh` turns that off.

Only one RTMsharp window runs at a time (any build); starting a second one brings the first to the
front. Before a fresh inject, RTMsharp checks for the bootstrap's pipe (`\\.\pipe\<pid>`): if another
launcher already attached that client, it says so instead of injecting a second time (which EasyHook
rejects with `STATUS_INTERNAL_ERROR`, code 15).

## Release build (test it with the game)

A ready-to-run release is built to the **`app\publish`** folder — run **`RTMsharp.exe`** inside it.
RTMsharp targets **.NET Framework 4.8, prefer-32-bit** (to match the 32-bit game and EasyHook), which
Windows already has, so no install is needed; just keep the folder's files together. Rebuild it with
`build-release.ps1` from the `app` folder (it runs `dotnet publish -c Release`). The script also makes
the package to share, `..\releases\RTMsharp-<version>.zip`, with `README.txt` (from
`release-readme.txt`) and `THIRD-PARTY-NOTICES.txt`, and no personal files.

To test with Anarchy Online:
1. Put your `config.json` next to `RTMsharp.exe` (or let RTMsharp create a fresh one), then add your
   plugin DLLs and build profiles named after your characters.
2. **Tweaks → Full tweak**: point it at your AO install folder to set Large Address Aware (and the
   integrity patch) on the real client — this works now.
3. **Auto-inject**: turn the per-character toggle on, then log that character in — RTMsharp reads the
   game's window title and detects the login. This works now.
4. **Inject**: with your character logged in, press Inject. RTMsharp finds that character's client,
   makes sure the whole AOSharp runtime (bootstrap, Core, Common, EasyHook and their dependencies) is
   present in the game folder — copying only what's missing, never overwriting your own files — injects
   the bootstrap via EasyHook, and sends the profile's enabled plugins. **Eject** unloads. (Auto-inject
   does the same automatically when the toggle is on.) The confirmation popup now shows the **bootstrap's
   own log from the game folder** — that is the real result of loading the plugins (e.g. "Core not
   found", a plugin load error, or success). If plugins still don't take effect, read that text (also
   in `logs\rtmsharp.log` via **Open logs**): it tells you exactly what the in-game loader did.

This release is .NET Framework 4.8, prefer-32-bit, to match the 32-bit client and EasyHook. The
injection reuses your AOSharp bootstrap, which resolves **`AOSharp.Core.dll` (and its dependencies)
relative to the bootstrap's own folder** — so RTMsharp keeps `AOSharp.Core.dll` right next to
`RTMsharp.exe` (the same layout AOSharp uses) and also seeds the full set into your Anarchy Online
folder if it's missing there. Keep the release folder's files together, and keep your plugin DLLs
where your profiles point. Injection can only be verified on your machine with the game running — it
could not be tested in this build environment.

## Roadmap

See `ANALYSIS.md` for the full architecture study and the ordered plan for the injection engine
(EasyHook bootstrap + IPC), the plugin SDK (`IAOPluginEntry`, `DynelManager`, `LocalPlayer`, …) and
the shared game-data model.
