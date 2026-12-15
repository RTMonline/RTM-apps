# Travel (AOtravel) - multibox travel hotkeys for Anarchy Online

Travel is an AO# (AOSharp) plugin for players who run several Anarchy Online characters at once.
Press one hotkey in any game window and every injected character fires its own pick for that key.

- **Ctrl+I, Ctrl+O, Ctrl+P, Ctrl+L, Ctrl+G**: each key is set per character to a travel nano, an item
  from an inventory bag named "Travel" (grid can, beacon...), or /camp. Press a key again while its
  travel nano runs to cancel it on all characters.
- **Ctrl+T**: team up all injected characters (the one you press on leads), press again to team off.
  Team invites from anyone (buffers, warpers) are accepted automatically (can be turned off per character).
- **Ctrl+End**: /quit on all injected characters.
- `/travel` opens the settings window on that character. Settings are saved per character.

All game clients must run on the same PC or local network.

Current version: **2.6** - see [src/CHANGELOG.md](src/CHANGELOG.md).

## Install (ready-to-run zip)
1. Download [releases/Travel-2.6.zip](releases/Travel-2.6.zip) and unzip it.
2. Copy the folder `Travel` somewhere permanent (keep `TravelPlugin.dll` and the `UI` folder together).
3. In your AO# launcher, add `Travel\TravelPlugin.dll` to the plugins you inject on your characters.
4. Inject. Each character writes "[Travel] 2.6 active" in chat. Type `/travel` to set it up.

Full instructions are in `README-FIRST.txt` inside the zip.

## Build from source
Needs the .NET SDK (tested with 9.0); the plugin targets .NET Framework 4.8. The AO# DLLs it compiles
against are in `src/lib`.

    cd src
    dotnet build ConfigTest\ConfigTest.csproj -c Release
    ConfigTest\bin\Release\net48\ConfigTest.exe

Expected: 0 errors, 0 warnings, last line `PASS`. The plugin is in `TravelPlugin\bin\Release\`
(`TravelPlugin.dll` + `UI\TravelWindow.xml`). `build-release.ps1` builds, self-tests and zips a release.
More detail: [src/README.md](src/README.md) and [src/MECHANICS.md](src/MECHANICS.md).
