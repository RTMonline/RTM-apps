# Changelog

All notable changes to AO Launcher. Versions are `major.minor`; the exe shows `v<major>.<minor>`.

## 1.3 - 2026-12-15

First version prepared for sharing.

### Added
- Delete saved accounts: saved accounts are listed as chips in the Accounts section.
  Click a chip to edit it, or click its x to delete it from Windows Credential Manager.
- Custom layouts: in Screen Layout, add a layout with 1 to 8 clients (tiled side by side to start),
  or delete the selected layout together with its loadouts.
- STOP: while a launch runs, the Launch button becomes STOP. Stopping sends no further keys;
  game clients that were already started stay open.
- Checks before launching: the game path, an account for every position, saved accounts and
  character numbers (1 to 12) are checked first. Nothing starts if any check fails.
- A loadout that uses a deleted account says so on that position's row.
- Confirmation before deleting a loadout.
- `--self-test`, `--screenshot` and `--data-dir` command-line options for headless checks.
- Error log: unexpected errors are written to `%AppData%\AoLauncher\error.log` and shown
  in a message box instead of closing the app.

### Changed
- Settings window: Cancel or the window's X now discards changes. Only Save & Close keeps them.
- The three standard layouts are only created when there are no layouts at all, so a deleted
  standard layout stays deleted.
- Position cards stay at the top of the window instead of stretching to fill it.
- The splash screen is no longer shown when running in self-test or screenshot mode.

### Fixed
- An unreadable `store.json` or `settings.json` is now kept as `*.bad-<date>` and reported.
  Before, the next save overwrote it and all layouts and loadouts were lost.
- Data files are written safely (temp file, then swap), so a crash mid-save cannot corrupt them.
- A failed save is reported instead of crashing the app.
- A client that never became ready could hang its launch slot forever; all waits now time out.

## 1.2 - 2026-06-15

Baseline: the version that existed before the project was restructured (built from an earlier
repository). Layouts Clientx1/x2/x3, loadouts and favorites, accounts in Windows Credential
Manager, optional AutoHotkey/AOSharp start, background login and foreground character select.
