# RTMsharp - AOSharp plugin launcher for Anarchy Online

RTMsharp loads AOSharp plugins (C# DLLs) into the Anarchy Online client. It does the same job as the
AOSharp launcher, using AOSharp's own runtime, and adds what helps when you play several characters at once:

- **Auto-inject per character**: a character's plugins load by themselves when it logs in.
- **Several clients at once**: each character gets its own plugins, and never the wrong ones.
- **Reload plugins** without restarting the game, and **Eject** per character.
- **Unload at logout**: plugins are unloaded when a client goes back to character select and restored
  when the same character logs in again. This prevents the client crash on "Back" or the login timeout.
- **AO button**: starts the game, with optional start parameters.
- For plugin developers: shadow-copy plugins and automatic reload when a plugin is rebuilt.

Current version: **1.7** - see [src/CHANGELOG.md](src/CHANGELOG.md).

## Built on AOSharp

RTMsharp is built on **[AOSharp](https://gitlab.com/never-knows-best/aosharp)**, the plugin framework for
Anarchy Online by **Tyler Delmus and the AOSharp contributors**. RTMsharp uses AOSharp's runtime unchanged
(the bootstrap that is injected into the game, and AOSharp.Core that plugins run on) and AOSharp's
`config.json` format, so existing AOSharp plugins and configs work as they are.

The foundation, and the credit for it, belong to the AOSharp developers. RTMsharp is an independent
launcher on top of AOSharp; it is not made or supported by them, so please report RTMsharp problems here,
not to them. Details: [src/CREDITS.md](src/CREDITS.md) and
[src/THIRD-PARTY-NOTICES.txt](src/THIRD-PARTY-NOTICES.txt).

## Install (ready-to-run zip)

Needs Windows 10 or 11 (.NET Framework 4.8 is part of Windows) and Anarchy Online.

1. Download [releases/RTMsharp-1.7.zip](releases/RTMsharp-1.7.zip) (open the link, then click the
   download button at the top right).
2. **Before unzipping:** right-click the zip > Properties > tick **Unblock** > OK. Windows marks downloaded
   files as unsafe; if you skip this, the game refuses the AOSharp files and plugins silently fail to load.
3. Unzip into its own folder, for example `C:\Games\RTMsharp` (not inside the game folder), and keep all
   files together.
4. Run `RTMsharp.exe`. SmartScreen may say "Windows protected your PC" because the program isn't signed:
   "More info" > "Run anyway".
5. The window starts empty. **+ Add** a profile named exactly like your character, **+ Add plugin...**,
   tick it, log the character in and press **Inject**.

Coming from AOSharp? Copy its `config.json` next to `RTMsharp.exe` before the first start to keep your
plugins and profiles. The full guide is `README.txt` inside the zip (also here:
[src/release-readme.txt](src/release-readme.txt)).

Game installed under `C:\Program Files`? Run RTMsharp as administrator for the first inject: it copies
the AOSharp runtime files into the game folder (only missing files, never overwriting).

Injecting plugins modifies the game client. Use at your own risk.

## Problems and feedback

Open an [issue](https://github.com/RTMonline/RTM-apps/issues) with "RTMsharp" and the version in the
title. Include `rtmsharp.log` (button **Open logs**), `AOSharp.Bootstrapper.txt` from the game folder if it
exists, and a screenshot of any popup.

## Build from source

Needs the .NET SDK (tested with 9.0) and the .NET Framework 4.8 Developer Pack. The app targets
.NET Framework 4.8, AnyCPU prefer-32-bit (to match the 32-bit game and EasyHook). The AOSharp and other
binaries it uses are in `src/libs`.

    cd src
    dotnet build RTMsharp.csproj
    bin\Debug\net48\RTMsharp.exe --self-test report.json

Expected: 0 errors, and all three steps in `report.json` (`move`, `act`, `hud`) with `"passed": true`.
The headless modes never touch a running game client. `--screenshot <file.png>` renders the main window
offscreen (`--window tweaks` for the Tweaks window). `build-release.ps1` builds the release zip.
Developer notes: [src/README.md](src/README.md), [src/ANALYSIS.md](src/ANALYSIS.md),
[src/MECHANICS.md](src/MECHANICS.md).
