Travel {VERSION} - multibox travel hotkeys for Anarchy Online (AO# plugin)
==========================================================================

Press one hotkey and every character you have injected uses its own travel
nano or travel item (grid can, beacon and so on), in a team or not.

WHAT YOU NEED
- AO# (AOSharp) or another AO# launcher that injects plugins.
- All your game clients on the same PC (or the same local network).

INSTALL
1. Unzip and copy the folder "Travel" somewhere permanent.
   Keep TravelPlugin.dll and the UI folder together.
2. In your launcher, add Travel\TravelPlugin.dll to the plugins you inject
   on your characters.
3. Inject. Each character writes "[Travel] {VERSION} active" in its chat.
   The plugin works from that moment; the window stays closed.

SET UP (once per character)
- Type /travel to open or close that character's Travel window.
- There are five rows, one per hotkey: Ctrl+I, Ctrl+O, Ctrl+P, Ctrl+L, Ctrl+G.
- The button on each row switches between:
    Nano - pick a nano from the character's nano list (travel nanos first).
    Item - pick an item from an inventory bag named "Travel".
    Camp - the key makes every character /camp.
- "Test" fires the row on this character only.
- "Join in" (ticked by default) decides if this character follows the hotkeys.
- "Accept team invites from anyone" (ticked by default): this character
  accepts every team invite, e.g. from a buffer or warper. Invites from your
  own Ctrl+T leader are always accepted.
- Settings are saved per character, on every change, in
  %LOCALAPPDATA%\AOSharp\Travel\<character id>\Config.json
  They survive updates of the plugin.

USE
- Press a hotkey in any of your game windows: every injected character with
  "Join in" ticked fires its own pick for that row.
- Press the same key again while its travel nano is running: all characters
  cancel that nano.
- /travel off stops every travel nano on all characters.
- Ctrl+T teams up all injected characters. The character you press it on
  becomes the leader; the others ask it for an invite and accept it
  automatically. Press Ctrl+T again (on a character in the team) and every
  character leaves the team. Ignores "Join in".
- Ctrl+End quits the game on ALL injected characters (fixed key, ignores
  "Join in"). Same as Alt+F4 on each.

GOOD TO KNOW
- The bag must be named exactly "Travel" (capitals do not matter). The plugin
  opens it shortly after inject so the game knows what is inside, then closes
  it again.
- Items and nanos are used through the game itself; if the game refuses (not
  enough nano, moving, cooldown) its message shows in the Travel window.
- The old-school yalm cannot be used from a bag, so it is not an option.
- The hotkeys only react while that game window is in front.
- A team holds at most 6 characters. A character that gets no invite within
  20 seconds says so in chat (too far away, team full).
