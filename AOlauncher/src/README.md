# AO Launcher - developer README

Windows app that starts several Anarchy Online clients, logs each into an account, picks a
character and places each window at a saved position. End-user instructions are in
`README.txt` (shipped in the release zip). History is in `CHANGELOG.md`.

## Build

Requires the .NET SDK (any recent version builds `net48`). Target is .NET Framework 4.8 (WPF, x64),
which ships with Windows 10/11, so users need no runtime install.

```powershell
dotnet build -c Release
```

Output: `bin\Release\net48\AoLauncher.exe` (+ `.exe.config`, `Newtonsoft.Json.dll`).
Expected: 0 errors, 0 warnings.

## Headless checks

```powershell
Start-Process bin\Release\net48\AoLauncher.exe -ArgumentList '--self-test','--out','selftest.txt' -Wait -PassThru
```

Exit code 0 = all checks passed; the report lists each check. The self-test uses a throwaway
data folder, never touches Windows Credential Manager, never starts the game, never sends keys.

```powershell
Start-Process bin\Release\net48\AoLauncher.exe -ArgumentList '--screenshot','main.png','--expand' -Wait
Start-Process bin\Release\net48\AoLauncher.exe -ArgumentList '--screenshot','settings.png','--window','settings' -Wait
```

Renders a window to PNG with demo data (made-up accounts `main`, `alt`, `bank`; one loadout uses
a missing account) in a throwaway data folder. `--expand` opens all expanders.
`--data-dir <folder>` points any mode at another data folder instead of `%AppData%\AoLauncher`.

## Source files

| File | What it does |
|---|---|
| `App.xaml(.cs)` | Dark theme styles; startup: normal / `--self-test` / `--screenshot`; splash; global error handler |
| `MainWindow.xaml(.cs)` | Main UI: favorites, layout/loadout bar, position cards, Screen Layout and Accounts editors, Launch/Stop, log |
| `SettingsWindow.xaml(.cs)` | Paths to the client, AutoHotkey script and AOSharp; Cancel restores |
| `Model.cs` | `Position`, `Layout`, `Loadout`, `Assignment`, `PositionRow`; `Store` (store.json load/save, seed, legacy rename, add/remove layout) |
| `Settings.cs` | `AppSettings` (settings.json) |
| `AppPaths.cs` | Data folder, safe write (temp + swap), keep-bad-copy, error log |
| `Credentials.cs` | Windows Credential Manager wrapper; targets are `AoLauncher:<label>` |
| `BootEngine.cs` | `LaunchSettings` (timings), `LaunchCheck` (pre-launch validation), `BootEngine` (per-client launch sequence, cancellable) |
| `Native.cs` | All Win32: PostMessage login input, SendInput char-select input, foreground forcing, readiness polling, window placement |
| `SelfTest.cs` | The `--self-test` checks |
| `release.ps1` | Builds, self-tests and zips a release into `..\releases\` |

## How a launch works

Per client, each on its own task, start times 3 s apart (AO locks files in its folder at startup):

1. Start `AnarchyOnline.exe IA700453413 IP7505 DU` (straight to login, skipping EULA/settings).
2. Wait for the window and for it to stay responsive (`WM_NULL` via `SendMessageTimeout`).
3. Login by **background** `PostMessage`: Tab, 17x Delete (clear remembered name), username as
   `WM_CHAR`, Tab, password, Enter. Text must be `WM_CHAR` only (`WM_KEYDOWN` too gives doubled
   lowercase letters); control keys must be keydown/up only (adding `WM_CHAR` submits twice).
4. Wait for character select to settle.
5. Character select reads raw input, so it needs **foreground** `SendInput` scancodes. One client
   at a time (semaphore): force foreground, verify it took (else skip, no keys sent), 12x Up to
   reach the top of the list (it does not wrap), (N-1)x Down, Enter.
6. Wait for in-game, then `SetWindowPos` so the *client area* is W x H at X,Y.

Readiness timeouts and settle times are in `LaunchSettings`. Stop is checked between steps; a key
burst that has started always finishes. The launcher never closes a game window.

## Data

`%AppData%\AoLauncher\` holds `store.json` (layouts, loadouts), `settings.json` (paths) and
`error.log`. Passwords are never in these files: they are in Windows Credential Manager.
Nothing is stored next to the exe, so a release zip carries no personal data.

## Releasing

See `HANDOVER.md` in the project folder. In short: bump `<Version>` in `AoLauncher.csproj`,
update `CHANGELOG.md`, build, self-test, commit, tag `vX.Y`, then run `release.ps1`.
