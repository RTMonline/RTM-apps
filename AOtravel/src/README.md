# Travel - developer README

AO# plugin for Anarchy Online: multibox travel hotkeys. End-user text is `release-readme.txt`
(shipped as README-FIRST.txt); version history is `CHANGELOG.md`; behaviour and the reason behind
each value is `MECHANICS.md`.

## Layout
| Path | What |
|---|---|
| `TravelPlugin\Travel.cs` | The plugin: hotkeys, IPC between characters, nano cast/cancel, bag loading, window |
| `TravelPlugin\Team.cs` | 2.6: Ctrl+T team toggle (IPC "invite me" to the leader) and auto-accept of team invites |
| `TravelPlugin\Config.cs` | Per-character settings, `%LOCALAPPDATA%\AOSharp\Travel\<char id>\Config.json` |
| `TravelPlugin\IPCMessages\TravelMessages.cs` | IPC messages (channel 117) between injected characters: press, result, team command, team join request |
| `TravelPlugin\UI\TravelWindow.xml` | Window layout, copied next to the DLL as `UI\TravelWindow.xml` |
| `ConfigTest\` | Self-test: settings round trip and upgrade of a 2.5 file, prints PASS, exit code 0 |
| `lib\` | AO# DLLs referenced at compile time only (not shipped) |
| `build-release.ps1` | Clean build + self-test + version check + package/zip into `..\releases\` |

## Build and self-test
.NET SDK (any recent, tested with 9.0) targeting .NET Framework 4.8, C# 7.3.

    dotnet build ConfigTest\ConfigTest.csproj -c Release
    ConfigTest\bin\Release\net48\ConfigTest.exe

The first line builds both projects (ConfigTest references TravelPlugin). Expected: 0 warnings,
0 errors, last line `PASS`, exit code 0. Plugin output: `TravelPlugin\bin\Release\` (DLL + `UI\`).

The rest of the plugin can only be tested in game.

## Version
Set only in `TravelPlugin\TravelPlugin.csproj` (`<Version>`). `Travel.Version` reads it from the
assembly, so chat, window title and file version always agree.

## Release
1. Raise `<Version>` by 0.1, add the entry to `CHANGELOG.md`, update `release-readme.txt` if needed.
2. Build and self-test (above), test in game.
3. Commit, tag `vX.Y`.
4. `powershell -ExecutionPolicy Bypass -File build-release.ps1`
   -> `..\releases\Travel-X.Y.zip`. It refuses to overwrite an existing version.
