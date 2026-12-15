# Changelog - Travel (AO# plugin)

Versions go up by 0.1 per change. 1.0 to 2.4 were built with the Craft Anything tool before this
project followed the RTM.Craft process; none of them were shared. 2.5 is the first shared version.

## 2.6 - 2026-12-15
- New fixed key **Ctrl+T**: team toggle for all injected characters.
  - Pressed on a character that is not in a team: that character leads, and every other injected
    character asks it for an invite (again every 4 s, up to 20 s). A character in someone else's team
    leaves it first.
  - Pressed on a character that is in a team: every injected character leaves its team (the leader disbands).
  - Ignores "Join in"; results show in chat and in the Travel window.
- Team invites from anyone (buffers, warpers) are accepted automatically. New per-character box in the
  window, "Accept team invites from anyone", on by default; invites from your own Ctrl+T leader are
  always accepted.
- Window opens at 600 x 760 (minimum 460 x 610) to fit the new lines.

## 2.5 - 2026-12-14
- No change in behaviour from 2.4.
- The version is set in one place (`TravelPlugin.csproj`); chat, window title and the DLL's file
  version all read it. (2.4 said "2.4" in game but its DLL file version was 1.0.0.0.)
- Project cleaned up to the standard layout, release script (`build-release.ps1`) and
  README-FIRST.txt for friends added.

## 2.4 - 2026-11-22
- Each of the five keys can be set to **Camp**: the Nano/Item button cycles Nano -> Item -> Camp.
  Camp makes every injected character with "Join in" ticked /camp (AO# `Game.Camp()`).
  "(clear this key)" in a Camp row's list turns it back into an empty nano key.
- New fixed key **Ctrl+End** = /quit on every injected character (AO# `Game.Quit()`), ignores "Join in".

## 2.3 - 2026-11-22
- The window title shows the version, e.g. "Travel 2.3".

## 2.2 - 2026-11-22
- Pick lists no longer have a fixed size; each sits in a column that stretches with the window.
- Opens at about 600 x 700; minimum 460 x 560.

## 2.1 - 2026-11-22
- The window can be resized; each character remembers its own window size.

## 2.0 - 2026-11-22
- Pressing the same hotkey again while its travel nano is running cancels it on all characters.
- `/travel off` and the window button "Cancel travel nanos (all characters)" stop every travel nano.
- The Test button casts, or cancels if the nano is running.
- Nanos are cast through the game's own cast function (1.0's raw cast message was ignored by the game);
  the game's reply is shown in the Travel window.
- The Travel bag is opened automatically after inject so its contents are known.

## 1.0 - 2026-11-22
- First version: five hotkeys (Ctrl+I, O, P, L, G) fire each character's own nano or Travel-bag item on
  all injected characters; `/travel` window per character; settings saved per character.
