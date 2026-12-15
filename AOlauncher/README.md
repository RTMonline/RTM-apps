# AO Launcher - start and log in several Anarchy Online clients at once

AO Launcher is a small Windows app for players who multibox Anarchy Online. With one click it
starts several game clients, logs each one into an account, selects a character and puts each
window at a position on the screen that you choose.

- **Layouts**: how many clients and where each window goes (1 to 8 clients; capture a position
  from an open game window).
- **Loadouts**: a saved team (an account and character number for each position). Pin one as
  a favorite to load it with one click.
- **Accounts** are stored in Windows Credential Manager (encrypted by Windows), never in a file.
- Optionally starts an AutoHotkey script and/or AOSharp together with the clients.
- **No injection**: characters are selected with Up/Down/Enter only. The launcher does nothing more
  with the clients once the characters are in the game.

Current version: **1.3** - see [src/CHANGELOG.md](src/CHANGELOG.md).

## Install (ready-to-run zip)
1. Download [releases/AOlauncher-v1.3.zip](releases/AOlauncher-v1.3.zip) and unzip it anywhere.
2. Run `AoLauncher.exe`. If Windows warns about an unknown publisher, click "More info", then
   "Run anyway". Windows 10 and 11 already have everything it needs (.NET Framework 4.8).
3. Click Settings and set the path to `AnarchyOnline.exe`.
4. Open "Accounts", add your accounts, then pick a layout, set an account and character number
   for each position, and click LAUNCH. Don't touch the mouse or keyboard until the characters
   are selected.

The launcher starts empty: your own data is kept in `%AppData%\AoLauncher` and Windows
Credential Manager, never in the launcher folder. Full instructions are in `README.txt` inside
the zip.

## Build from source
Needs the .NET SDK (tested with 9.0); the app targets .NET Framework 4.8 (WPF, x64).

    cd src
    dotnet build -c Release
    Start-Process bin\Release\net48\AoLauncher.exe -ArgumentList '--self-test','--out','selftest.txt' -Wait -PassThru

Expected: 0 errors, 0 warnings, exit code 0 and `PASS: 15 checks` in `selftest.txt`. The self-test
uses a throwaway data folder and never touches Credential Manager or the game.
More detail: [src/README.md](src/README.md).

## License
[PolyForm Noncommercial 1.0.0](src/LICENSE.md): free for non-commercial use, changes and sharing.
Anarchy Online is a trademark of Funcom; this is a fan-made tool, not made or endorsed by Funcom.
