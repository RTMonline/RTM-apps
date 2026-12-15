RTMsharp {VERSION} - Anarchy Online plugin launcher
====================================================

RTMsharp loads AOSharp plugins (C# DLLs) into the Anarchy Online client. It does the
same job as AOSharp, using AOSharp's own runtime, and adds auto-inject per character,
live reloading, protection against injecting the wrong character, and tools for people
who write their own plugins.

RTMsharp is built on AOSharp by Tyler Delmus and the AOSharp contributors
(https://gitlab.com/never-knows-best/aosharp). The foundation, and the credit for it,
belong to them. See section 20.

Latest version and source: https://github.com/RTMonline/RTM-apps/tree/main/RTMsharp

Contents
  1. Unblock the files
  2. Requirements
  3. First start
  4. The window at a glance
  5. Profiles (one per character)
  6. Plugins
  7. Inject, Reload plugins and Eject
  8. Auto-inject
  9. Playing several characters at once
 10. Logging out and relogging
 11. Shadow-copy plugins (for plugin developers)
 12. Reload automatically when a plugin is rebuilt (for plugin developers)
 13. Tweaks (game, AO button, Large Address Aware)
 14. Open logs
 15. Files RTMsharp creates
 16. Coming from AOSharp
 17. Troubleshooting
 18. Not tested in-game yet
 19. Reporting a problem
 20. Credits and licenses


1. UNBLOCK THE FILES
--------------------
Windows marks downloaded files as unsafe. Blocked files make the game refuse the AOSharp
files, and your plugins silently fail to load.

The easy way is BEFORE unzipping: right-click the .zip file > Properties > tick
"Unblock" > OK, then unzip. (The download page says so too.)

Already unzipped without unblocking? Unblock the whole folder at once: open PowerShell
and run (with your own folder):

    Get-ChildItem "C:\Games\RTMsharp" -Recurse | Unblock-File

Do the same for any plugin DLL (or plugin .zip) you download.


2. REQUIREMENTS
---------------
- Windows 10 or 11. .NET Framework 4.8 is already part of Windows; nothing to install.
- Anarchy Online installed.
- Keep all files from the zip together in one folder (for example C:\Games\RTMsharp).
  Don't move RTMsharp.exe out of it, and don't put the folder inside the game folder.


3. FIRST START
--------------
1. Run RTMsharp.exe. Windows SmartScreen may say "Windows protected your PC", because the
   program isn't signed: click "More info" > "Run anyway". Your antivirus may also
   complain: injecting into a game is something malware does too. Only use a copy from
   the download page above or from someone you trust.
2. On first start the window is empty. The status line says how to begin: "+ Add" a
   profile named exactly like your character (section 5), then "+ Add plugin..." and
   tick it (section 6). Your settings are saved in config.json next to RTMsharp.exe.
   Coming from AOSharp? Copy its config.json first (section 16).
3. If Anarchy Online is installed under C:\Program Files, run RTMsharp as administrator
   (right-click > Run as administrator) the first time you inject. RTMsharp copies the
   AOSharp runtime files into the game folder on the first inject; Windows only allows
   that there as administrator. It only ADDS missing files and never overwrites existing
   ones, so an existing AOSharp setup is left alone.

Only one RTMsharp window can run at a time. Starting it again just brings the open
window to the front.


4. THE WINDOW AT A GLANCE
-------------------------
  Top right    "Clients: ..." - every running game client and the character logged
               into it. "(injected)" after a name means its plugins are loaded.
               "not in game (pid ...)" is a client at the login or character screen;
               "... plugins still loaded" means it still has a character's plugins.
  Top line     "+ Add", "Rename", "Delete" for profiles; the "Auto-inject" and "Unload
               plugins at logout" options; "+ Add plugin..." and "Remove" for plugins.
  Left         The profiles, one per character.
                 green dot          that character is logged in right now
                 "auto" badge       auto-inject is on for that character
                 "injected" badge   that character's plugins are loaded in its client
  Right        The plugins RTMsharp knows, one per line: tick box, name, path and
               version. The tick box says whether the selected character uses it. A
               red path means the DLL is missing. Hover a line to see the full path.
  Bottom       Status line (what just happened; hover it to read a long message), and
               the buttons Open logs, Tweaks, Eject, AO (start the game, section 13)
               and Inject / Reload plugins.

RTMsharp remembers the window's size and position for next time.


5. PROFILES (ONE PER CHARACTER)
-------------------------------
A profile is the list of plugins one character uses.

- The profile name must be EXACTLY the character's name (capitals don't matter).
  RTMsharp finds the character by the game window's title, "Anarchy Online - <Name>",
  so a profile called "Main" never matches anyone.
- "+ Add" creates a profile called "New Profile": select it and press "Rename".
- "Delete" removes the selected profile (asks first; cannot be undone).
- Select a profile to see and change its plugins on the right.


6. PLUGINS
----------
- "+ Add plugin..." and pick the plugin's DLL. RTMsharp reads the plugin's name and
  version from the file. Pick the DLL from the plugin's bin folder, not from an \obj\ folder
  (RTMsharp refuses \obj\ paths: that is a half-finished build).
- Tick the plugins the SELECTED character should use. Every character has its own ticks;
  the plugin list itself is shared.
- "Remove" (with a plugin selected) removes it from RTMsharp and from every profile.
  The DLL file itself is not deleted.
- RTMsharp remembers where each DLL is. If you move or delete the file, its path turns
  red and Inject tells you which one is missing.


7. INJECT, RELOAD PLUGINS AND EJECT
-----------------------------------
Inject
  1. Start the game and log the character in (into the game world).
  2. Select that character's profile and press Inject.
  3. Done when the profile shows the green "injected" badge, the header shows
     "<Name> (injected)" and the status line says "Injected N plugin(s) ... at <time>".
     There is no popup when it works. A popup appears only when something went wrong,
     or when the AOSharp bootstrap reported a problem (usually a plugin that failed to
     load); it shows what happened.

  RTMsharp only injects into the client where THAT character is logged in, so plugins
  can't land on the wrong character. With a single client still at the character
  screen, Inject uses that client.

Reload plugins
  When the selected character is already injected, the Inject button says "Reload
  plugins". Pressing it unloads that character's plugins and loads the currently ticked
  set again, without restarting the game. Use it after ticking/unticking plugins, or
  after installing a newer version of a plugin.

Eject
  Unloads the plugins from the selected character's client. With no profile selected
  (Ctrl+click the selected profile to deselect it), Eject unloads every client.
  The plugins stop on the game's next update (a moment later).

Keep RTMsharp open while you play. Closing RTMsharp disconnects it from the game, and
the plugins unload then, the same as with AOSharp.


8. AUTO-INJECT
--------------
Tick "Auto-inject when this character logs in" on a profile, and RTMsharp
injects that character by itself as soon as it enters the game. The profile gets an
"auto" badge.

- RTMsharp checks every 2 seconds. It waits while a client is at the character screen.
- Each character is injected once per login. If it fails, RTMsharp tries 3 times and
  then gives up with a message in the status line (see Open logs for details).
- The setting is saved per character and stays on until you untick it.
- Auto-inject only works while RTMsharp is running, so start RTMsharp first.


9. PLAYING SEVERAL CHARACTERS AT ONCE
-------------------------------------
Run one game client per character, as usual. RTMsharp shows them all in the header and
handles each one separately: inject, reload and eject act on the selected character's
own client only. With auto-inject on for each character, they are all injected as they
log in.


10. LOGGING OUT AND RELOGGING
-----------------------------
Logging out doesn't close the game, so the plugins would stay loaded at the character
screen. That causes a crash: with plugins still loaded, pressing "Back" to the account
screen, or letting the login time out, makes the client crash ("Anarchy crashed"). The
original AOSharp has the same problem.

That's why "Unload plugins at logout (restored on re-login)" is ON by default. It is a
setting for all characters, next to the auto-inject box above the plugin list:

- When a client goes back to the character screen, RTMsharp unloads its plugins after
  about 3 seconds. The status line says "'<Name>' logged out: plugins unloaded ...".
  Plugins keep working until the logout itself, so a plugin key that logs your
  characters out still works.
- Wait about 5 seconds at the character screen before pressing "Back". Pressing it
  right away can still crash, because the plugins haven't been unloaded yet.
- Log the SAME character in again in that window: RTMsharp loads the same plugins again
  by itself (also without auto-inject).
- Log ANOTHER character in: it gets its own plugins if auto-inject is on for it;
  otherwise select its profile and press Inject.

With the setting OFF, the plugins stay loaded at the character screen:
- Logging in another character keeps the old character's plugins. If the new character
  has auto-inject on, RTMsharp reloads its plugins in that client; otherwise the status
  line tells you, and you select the new character's profile and press Inject, or Eject.
- Before pressing "Back" or letting the login time out, press Eject and wait a few
  seconds, or the client crashes.


11. SHADOW-COPY PLUGINS (FOR PLUGIN DEVELOPERS)
-----------------------------------------------
Normally the game loads your plugin DLL straight from its folder and keeps it locked, so
Visual Studio can't rebuild it while it's injected.

Both developer options are in the Tweaks window (press "Tweaks"), under "Plugin
development". You don't need them for playing.

With "Shadow-copy plugins" on, RTMsharp copies the plugin's folder into its own "shadow"
folder (next to RTMsharp.exe) and the game loads the copy. Your original stays unlocked
and you can rebuild it any time; press "Reload plugins" to load the new build.

- Applies to all characters, from the next Inject or Reload. If a client is already
  injected when you turn it on, press "Reload plugins" once to switch it to copies.
- Old copies are cleaned up automatically when no client uses them any more.
- Caveat: a plugin that saves its settings next to its own DLL writes them into the
  copy, and those changes are lost at the next reload. Leave shadow copy off for such
  plugins if you need their settings to stick.

Not a plugin developer? Leave this off.


12. RELOAD AUTOMATICALLY WHEN A PLUGIN IS REBUILT (FOR PLUGIN DEVELOPERS)
-------------------------------------------------------------------------
In Tweaks, tick "Reload automatically when a plugin is rebuilt" (this also turns shadow
copy on).
RTMsharp then watches the DLLs of every injected plugin. When you rebuild one, it waits
until the build has finished writing (about 1.5 seconds of quiet) and reloads the
plugins in every client that uses that DLL. The status line says what was reloaded.

The dev loop becomes: edit code > build > look in the game. No clicks in RTMsharp.


13. TWEAKS (GAME, AO BUTTON, LARGE ADDRESS AWARE)
-------------------------------------------------
The Tweaks window has three parts: Game and Large Address Aware (this section), and
Plugin development (sections 11 and 12).

Game
  - "Anarchy Online client": where AnarchyOnline.exe is. Pick it with "Browse..." (or
    type the game folder). The line under it shows the game folder and whether it is
    saved. If the game is running, RTMsharp finds it by itself; it is saved when you
    close Tweaks.
  - "Start parameters for the AO button": optional. Leave it empty to start the game
    normally. If your game shortcut has parameters after AnarchyOnline.exe (for example
    IA<address> IP<port> DU), enter them here. Pasting the whole shortcut line, with
    the AnarchyOnline.exe path in front, works too.

The AO button
  "AO" next to Inject starts Anarchy Online from its own folder, with the start
  parameters above. Hover it to see the exact command. Each press starts another game
  window. If the game isn't set yet, it tells you to set it in Tweaks.

Large Address Aware
Optional, and not needed for plugins. The classic Anarchy Online client is a 32-bit
program limited to about 2 GB of memory, which can cause crashes in busy places or with
many plugins. "Large Address Aware" lets it use up to about 4 GB. This is the same tweak
AOSharp offers.

Close the game first (Windows locks the files while it runs), then press "Tweaks". The
tweak works on the client set under Game:
  - "Check status"   tells you whether the tweak is already applied. Changes nothing.
  - "Apply tweak"    sets the Large-Address-Aware flag in AnarchyOnline.exe. A backup
                     copy (.bak) is kept next to it.
  - "Full tweak"     does the same AND patches the integrity check in Anarchy.exe (the
                     launcher) so it accepts the changed client, exactly like AOSharp's
                     tweak. Backups are kept as <exe>_<game version>.bak.
                     Refused on the new engine client (it already has the feature).

Notes:
  - Under C:\Program Files you need to run RTMsharp as administrator for this.
  - A game patch can replace the files; check status after an update and apply again.
  - To undo: close the game and copy the .bak file back over the original name.


14. OPEN LOGS
-------------
Opens RTMsharp's log folder. rtmsharp.log records every inject, reload, eject and error,
with the details the popups and the status line leave out. AOSharp's own log is
AOSharp.Bootstrapper.txt in the Anarchy Online game folder.


15. FILES RTMSHARP CREATES
--------------------------
  Next to RTMsharp.exe:
    config.json     your profiles, plugins and settings. Saved after every change.
                    If it ever gets damaged, RTMsharp keeps the broken file as
                    config.json.corrupt-<time>, warns you, and starts fresh.
    logs\           RTMsharp's log.
    shadow\         plugin copies (only with shadow copy on).
  In the Anarchy Online folder (first inject only, only files that are missing):
    the AOSharp runtime (AOSharp.*.dll, EasyHook*.dll, Serilog*.dll, Newtonsoft.Json.dll,
    HtmlAgilityPack.dll and some System.*.dll files).


16. COMING FROM AOSHARP
-----------------------
RTMsharp uses the same config.json format as AOSharp. To keep your plugins and profiles,
copy AOSharp's config.json next to RTMsharp.exe BEFORE starting RTMsharp the first time.

Use one launcher per game client: don't inject the same character with both AOSharp and
RTMsharp. If you try, RTMsharp tells you that another launcher is already attached to
that client instead of injecting twice. Close the other launcher (its plugins unload),
then inject with RTMsharp.


17. TROUBLESHOOTING
-------------------
"No client is logged in as '<Name>'"
    The profile name doesn't match the character name exactly, or that character isn't
    logged in yet. Rename the profile to the character's exact name.

"No Anarchy Online client is running"
    Start the game and log in first.

"... already has AOSharp plugins attached by another launcher"
    AOSharp (or another RTMsharp) is attached to that client. Close it, then inject again.

"... has an AOSharp bootstrap waiting from an earlier inject that never connected"
    An earlier inject got stuck halfway. Restart that game client, then inject again.

"... plugin file(s) ... are missing on disk"
    A ticked plugin's DLL was moved or deleted. Add it again, or untick it.

Injected, but the plugins don't do anything
    - Did you unblock the files (section 1)? Unblock the plugin DLLs too.
    - Look at the popup, or Open logs, and at AOSharp.Bootstrapper.txt in the game folder.
    - "Could not copy ... (try running as admin)" in the log: the game is under
      C:\Program Files; run RTMsharp as administrator once and inject again.

"Anarchy crashed" after pressing Back, or after the login timed out
    The plugins were still loaded. Keep "Unload plugins at logout" on,
    and wait about 5 seconds at the character screen before pressing Back (section 10).

The tweak says it can't open the file
    The game is still running, or RTMsharp needs to run as administrator.


18. NOT TESTED IN-GAME YET
--------------------------
These work in RTMsharp's own tests but haven't been tried in the real game yet. Please
report how they behave:
  - the plugin reload after relogging to another character in the same window with
    "Unload plugins at logout" off (section 10),
  - auto-reload when a plugin is rebuilt (section 12),
  - long loading screens: if you ever see "logged out: plugins unloaded" while you are
    still in the game (for example after zoning), please report it.


19. REPORTING A PROBLEM
-----------------------
Open an issue at https://github.com/RTMonline/RTM-apps/issues (put "RTMsharp" and the
version in the title), or tell the person who gave you RTMsharp. Say what you did, what
you expected and what happened, and include:
  - rtmsharp.log (press "Open logs"),
  - AOSharp.Bootstrapper.txt from your Anarchy Online folder, if it exists,
  - a screenshot of any popup.
Please don't send RTMsharp problems to the AOSharp developers.

Injecting plugins modifies the game client. Use at your own risk.


20. CREDITS AND LICENSES
------------------------
RTMsharp is built on AOSharp, the plugin framework for Anarchy Online by Tyler Delmus
and the AOSharp contributors (https://gitlab.com/never-knows-best/aosharp). RTMsharp
uses AOSharp's runtime unchanged (the bootstrap that is injected, and AOSharp.Core that
plugins run on) and AOSharp's config.json format. The foundation, and the credit for
it, belong to the AOSharp developers. RTMsharp is an independent launcher on top of it,
not made or supported by them.

The zip also contains EasyHook, Newtonsoft.Json, HtmlAgilityPack, Serilog and some
Microsoft System.*.dll files. Their authors and licenses are listed in
THIRD-PARTY-NOTICES.txt.
