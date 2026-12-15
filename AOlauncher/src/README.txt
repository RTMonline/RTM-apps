AO Launcher
===========

AO Launcher helps you multibox Anarchy Online. With one click it starts several game
clients, logs each one into an account, picks a character and puts each window at a
position on the screen that you choose.


Install
-------

1. Unzip the folder anywhere you like (for example C:\Games\AOlauncher).
2. Run AoLauncher.exe.
   Windows may warn that the app is from an unknown publisher: click "More info" and
   "Run anyway". Windows 10 and 11 already have everything the launcher needs.
3. Click Settings and set the path to AnarchyOnline.exe. Optionally set an AutoHotkey
   script and/or AOSharp if you want those started together with the clients.
   Click Save & Close.

The launcher starts empty: no accounts, no saved loadouts. Your own data is kept in
%AppData%\AoLauncher (and passwords in Windows Credential Manager), never in the
launcher folder, so you can replace the folder with a newer version without losing it.


Add your accounts
-----------------

Open "Accounts" at the bottom of the window:
- LABEL: any name you like, shown in the launcher (for example "main").
- USERNAME and PASSWORD: your Anarchy Online account login.
Click "Save account". The password is stored in Windows Credential Manager (encrypted by
Windows), not in a file.

Your saved accounts are listed above the fields. Click one to change its username or
password, or click its x to delete it.


Set up and launch a team
------------------------

1. Layout: pick how many clients to run (Clientx1, Clientx2, Clientx3, or your own).
2. For each position pick an account and the character number (see below).
3. Optional: type a name and click "Save Loadout". Click the star to pin it as a
   favorite; favorites appear as cards at the top. Click a card to load it.
4. Click LAUNCH. Do not touch the mouse or keyboard until the characters are selected.
   While a launch is running the button says STOP: click it to stop. Clients that have
   already started stay open.

Before anything starts, the launcher checks the game path, the accounts and the
character numbers. If something is wrong it tells you and starts nothing.


Screen layout
-------------

Open "Screen Layout" to set where each position's window goes:
- X / Y: top-left corner of the window on the screen.
- W / H: the game's resolution (the inside of the window).
"Capture (3s)": click it, then click an open game window within 3 seconds; its position
and size are copied in. Click "Save layouts" to keep your changes.

To add a layout, type a name and the number of clients (1 to 8) next to "New layout" and
click Add. The windows start side by side; adjust them and click Save layouts.
"Delete layout" deletes the layout shown in the Layout box, and the loadouts that use it.

Resolution tip: the AO client does not scale well to every size. If the shape is wrong,
some pixel lines get squeezed and small text can be hard to read. Sizes with the same
shape as 1600 x 1040 work well. To find a size you like: start the game normally, change
the resolution in its settings, then use Capture in the launcher and save.


Character number
----------------

Character number 1 is the top character in the list, 2 the next one, and so on.
The launcher selects the character by pressing Up/Down and Enter in the character
selection screen. That is the reason you must not touch the mouse or keyboard during
launch: the keys go to the game window that is in front.

The launcher deliberately does not inject anything into the game client. The character
selection screen is the only place a character can be deleted, so the launcher only
sends Up, Down and Enter there. Once the characters are in the game, the launcher does
nothing more with the clients.


About the game client
---------------------

The launcher starts the client with the options "IA700453413 IP7505 DU", which go
straight to the login screen and skip the EULA and settings windows. To change the
client's own settings, start the game the normal way, without the launcher.


If something goes wrong
-----------------------

- Open "Log" at the bottom of the window to see what happened step by step.
- Unexpected errors are written to %AppData%\AoLauncher\error.log.
- If your saved layouts or settings could not be read, the launcher tells you and keeps
  the unreadable file as store.json.bad-<date> (or settings.json.bad-<date>).


License and credits
-------------------

AO Launcher is licensed under the PolyForm Noncommercial License 1.0.0 (see LICENSE.txt).
You may use, copy, change and share it for non-commercial purposes. Commercial use,
selling it, paid redistribution or including it in a commercial product needs written
permission from the copyright holder.

Anarchy Online is a trademark of Funcom. AO Launcher is a fan-made tool and is not made,
supported or endorsed by Funcom. The splash screen image is Funcom artwork released for
free use in fan projects. The icon and banner are original images in the style of the game.

See CHANGELOG.txt for what changed in each version.
