# RTMsharp changelog

Versions are MAJOR.MINOR (PATCH only for a quick fix of a released version). The version lives in
one place, `<Version>` in `RTMsharp.csproj`. Every version shared with others gets a MINOR bump, an
entry here, a git commit tagged `v<version>`, and a package from `build-release.ps1`
(`releases\RTMsharp-<version>.zip`). A released package is never rebuilt under the same number.

## 1.7 — 2026-12-15 (first public release)

- A fresh install starts with an empty window instead of the sample "Main"/"Alt" profiles and the fake
  "Sample ..." plugins. The status line says how to begin (add a profile named like the character, then
  add and tick a plugin); the same hint shows after the last profile is deleted.
- Credit for AOSharp, the foundation RTMsharp is built on (Tyler Delmus and the AOSharp contributors),
  in the readme, `CREDITS.md` and the new `THIRD-PARTY-NOTICES.txt`, which lists every bundled library
  with its authors and license. The notices file is in the zip too.
- The readme in the zip is now `README.txt` (was `README-FIRST.txt`). Its first section explains how to
  unblock the files also after unzipping (one PowerShell line); the steps to take before unzipping are on
  the download page. Problems can be reported as GitHub issues. The "test version" wording is gone.
- Developer: `--screenshot <file> --fresh` renders the first-run (empty) window; the self-test checks
  that a fresh start is empty, Inject is disabled without a profile, and a first profile can be added.

## 1.6 — 2026-12-14 (stable test version)

- Slimmer main window: one line per plugin (tick, name, path, version; full path on hover), a one-line
  header with the version, profile actions, options and plugin actions on a single toolbar line, a
  smaller footer and a narrower profile column. Default size 980x560 (was 1100x700), and the window's
  size and position are remembered in config.json. About 13 plugins fit at the default size (was 7).
- "AO" button next to Inject starts the game, with optional start parameters (e.g. `IA<address> IP<port> DU`)
  set in Tweaks under "Game". A pasted whole shortcut line is accepted; the hover text shows the command.
- Tweaks shows and saves the game path: picking it with Browse saves it at once (before, it was only saved
  by Apply/Full tweak, so the field came back empty), a folder is accepted, the line under it shows the
  game folder and whether it is saved, and a running client's install is found automatically.
- Fixed: a plugin whose DLL is missing now really shows its path in red (the colour was overridden before).
- Fixed: tooltips were light text on a light background; tooltips now have a dark background.

Tested in-game by the author: unload at logout and restore on re-login (one and several clients, Back
and the login timeout without crashing), the AO button with start parameters, the game path in Tweaks,
the slimmer window and the tooltips. Not specifically tested: whether a long loading screen ever blanks
the window title for 3 seconds (that would unload the plugins; auto-inject or re-login restores them),
the plugin reload after a relog with "Unload plugins at logout" off, and auto-reload on rebuild.

## 1.5 — 2026-12-13 (shared with testers)

- Logout detection: a client whose title loses the character name (back at character select) no longer
  shows that character as online or injected. The header lists every client ("Clients: ..."), and a
  client out of game shows "not in game", plus "plugins still loaded" if it still has some.
- Unload plugins at logout (on by default, setting "Unload plugins at logout (restored on re-login)"): after
  3 seconds at character select the client is ejected, which prevents the crash on Back to account
  selection or after the login times out (AOSharp's hooks stay in the engine otherwise; the original
  AOSharp crashes the same way). Ejecting by hand at character select was tested in-game: no crash, and
  the client can be injected again.
- The same character logging back in on that client gets the same plugins again, also without auto-inject.
  Another character follows the normal rules (auto-inject or press Inject).
- Auto-inject and unload-at-logout share one line; the plugin-development options (shadow copy,
  auto-reload on rebuild) moved to the Tweaks window under "Plugin development".
- `--screenshot <png> --window tweaks` renders the Tweaks window (headless, like `--screenshot`).

The 1.5 package was built before its git commit; the `v1.5` commit was made afterwards from the source
backup taken right after that build (its README is identical to the shipped one, and a rebuild matches
the shipped exe except for build-path data).

## 1.4 — 2026-12-13 (first version shared for testing)

- Inject plugins into Anarchy Online clients using AOSharp's own runtime (EasyHook + AOSharp bootstrap),
  reading and writing AOSharp's `config.json` format.
- Profiles per character; auto-inject when that character logs in; Reload plugins and Eject per character;
  relog detection in the same client.
- Several clients at once, with a guard against injecting the wrong character.
- No popup after a successful inject: the profile's "injected" badge, the header and the status line show it.
  Popups only for failures or when the bootstrap reports a problem.
- Refuses to inject a client another launcher is already attached to (instead of EasyHook error code 15),
  and only one RTMsharp window runs at a time.
- Plugin development: shadow copies and auto-reload when a plugin DLL is rebuilt (opt-in).
- Tweaks: Large Address Aware flag and the integrity patch for the game client.
- Config protection: an unreadable config.json is kept aside, and saves are atomic.
- App icon and version shown in the title bar and header.

Not yet tested in-game (please report): two or more clients injected at once, the plugin reload after
relogging to another character in the same client, and auto-reload when a plugin is rebuilt.
