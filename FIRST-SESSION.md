# Playing together: a short guide for the two of you (0.8.5)

This is for both players: the **host** (whose game counts) and the **friend** who joins. Read it once before you
start. `PLAYING.md` has more detail on every part; `docs/SETUP.md` (`SETUP.md` in the zip) is the same set-up on
one page, with the Windows installer and what to do when a join is refused.

Two computers have played together only once so far, on an older version. Much of what 0.8.5 adds has only been
tried with two copies of the game on one computer. Things will go wrong. That is fine: every problem you write
down is one we can fix.

Plan about two hours. Talk over voice chat while you play.

## 1. Install (both of you)

1. Copy your saves folder somewhere safe.
2. Quit the game. Unzip `KingmakerCoop-0.8.5-Mac.zip` and double-click **Install Kingmaker Co-op.command**.
   - If your Mac says it cannot check the file: open System Settings > Privacy & Security, click **Open Anyway**,
     and double-click the file again.
   - If it says Terminal "was prevented from modifying apps", or it stops with "could not copy" or "could not
     rename": allow Terminal under System Settings > Privacy & Security > App Management, then run it again.
3. Start the game **from Steam** as usual.
4. In the game, press **Ctrl+F10** (on a laptop: **Fn+Ctrl+F10**). The co-op mod window opens. You will use it a lot.

Both computers must use the **same zip**. A different version is turned away when joining. Leave other mods out
for tonight. After a Steam update of the game, run the installer again.

If you play on a custom difficulty, set the same options on both computers. **Check before playing** compares them.

## 2. Host and join

**Host:**
1. Load a save where nothing is going on: a town or a cleared area, with no fight and no conversation.
2. In the mod window, press **Host through Steam (friends only)**. A **join code** such as `K7Q-2M9X` appears,
   with a **Copy** button. Read it out or send it.

**Friend:**
1. Type the code into **Join code** and press **Join by code**. (Accepting the host's Steam invite works too.)
2. Wait. The mod window shows, one after the other: "In the Steam lobby, contacting the host...", "Receiving the
   host's save... 40%", "Loading the host's save...". Then you stand next to the host. This can take a minute or
   two. Do not click anything meanwhile.

**Friends only or public?** Leave the box "make it a public lobby" **unticked** when you are Steam friends. Tick
it (before pressing Host) only for someone who is not on your friends list. The button then says **Host through
Steam (public lobby)**. Anyone who finds the lobby can ask to join, so the mod asks you about each new player:
- Host: a line says "Co-op: *name* asks to join. Open the co-op mod window to let them in or refuse (120 s)." In the
  mod window press **Let in** or **Refuse**.
- Friend: the window says "The host is asked to let you in; waiting for their answer (up to 120 s)...". If the
  host refuses, or does not answer in 2 minutes, you are told so and your game stops trying.

## 3. Check before playing (both of you, once joined)

Press **Check before playing**. Wait a few seconds.
- **Result: Ready** means go.
- **Result: Fix: ...** lists what differs. **Show details** shows every line: OK is fine, -- is for information,
  !! is something to fix. Fix it if you can (same zip, same difficulty, no other mods). If the only line is "slow
  connection", you can still play: it means the connection is slow, for example because you live far apart. Write the number down.

## 4. Who controls which character

At first the host controls everyone. In the mod window's Party list, the host clicks the button next to a
character until it shows the friend's name. The friend's list then says "(you)" next to it.

- You can only give orders to your own characters, and only change your own characters' gear. Gear you put on
  someone else's character is taken off again, with a line saying why. It goes back to the shared inventory.
- Travel, camping and the kingdom are the host's. The friend can click an area exit; the host's game leads the
  party there.
- If the friend leaves, their characters go back to the host. They get them back when they rejoin.

## 5. What the screen tells you

**The light** in the top-left corner shows how things are going. Its words say why.
- **Green, "in step":** both games agree.
- **Yellow:** busy for a moment: "loading", "catching up", "waiting for the host's save", "the host is in the
  inventory (its game is stopped)". Yellow for a few seconds is normal.
- **Red:** "no word from the host", "the host is in another area", or a number of "differences" that stays.
- The number in ms is the time a message takes there and back. Under 250 is good.

**Lines on screen** start with "Co-op:". They also go into the combat log, so you can read them again.

| Line | What it means |
|---|---|
| Paused by *name* / Unpaused by *name* | The other player pressed Space. "...'s auto-pause" means their game paused itself (one of the game's own auto-pause options). |
| Paused: the host is in the inventory. Your game unpauses when they close it (press Space to play on now). | Friend only. The host's game stands still in a menu (inventory, character sheet, spellbook, level-up, vendor, camp, Esc menu...), so yours pauses too. Press Space if you want to play on. |
| Unpaused: the host is back in the game | The host closed the menu. |
| *name* asks to join... | Host only, public lobby. See section 2. |
| not done on the host - *reason* | Something you did was not accepted by the host's game, and here is why. |

**In the mod window:**
- "Receiving the host's save... N%", then "Loading the host's save...": the host's save is on its way to the friend
  and loads by itself. Other characters may move in jumps until it has arrived.
- "Paused while *name* is loading": everyone waits for a player in a loading screen. Anyone can press Space to play on.
- "No word from the host for N s": the connection is quiet. Wait.
- "Rejoining ..." and then "Back in the session": the friend's game lost the host and found it again by itself.
- "Still out of step with the host after 3 reloads": see the next section.

## 6. When something looks wrong

First press **Mark this moment in the log** in the mod window, then write down the name it shows (such as
"Marker 2-3") and what happened. One press puts the same marker into both computers' logs.

| You see | Do this |
|---|---|
| Something differs between the two screens, or a red light that stays | Friend: press **Out of step? Ask the host for a fresh save**. It first catches up without a loading screen, and loads the host's save only if that is not enough. |
| Your game is paused and you do not know why | Read the newest "Co-op:" line (also in the combat log). Press Space to go on. |
| The friend's game keeps pausing with the host's menus and that is annoying | Friend: press Space each time, or open **Features** and switch off "Pause with the host's menus". Tell us. |
| One part of the mod misbehaves (sliding characters, a window that waits) | Open **Features** and switch that part off on **both** computers, or press **Safe mode** on both. **All on** undoes it. |
| The connection drops | Wait. The friend's game tries to reconnect by itself for up to 15 minutes. If the host's internet dropped, the host's join code changes and the friend should still find it. If not, the friend presses **Stop trying to reconnect** and joins with the new code. |
| Joining fails | The friend's window shows the reason under "Last attempt". A version problem means: install the same zip. |
| A loading screen that will not end | Wait up to 4 minutes. Then the friend presses **Leave** and joins again. |
| It is all a mess | Both press **Save my logs**. The friend presses **Leave**, the host saves, and you start again from section 2. |

**Please do not (yet):**
- Friend: do not load a save of your own (F9 included). The mod stops it and asks the host for a fresh save instead.
- Friend: do not drop items on the ground, hire mercenaries, dismiss companions or rebuild a character. Ask the host.
- Do not both shop, loot the same chest, or click the same door at the same moment.
- Leave the switches under "Diagnostics" in Features off. They are not ready for play yet.

## 7. At the end (both of you)

1. Press **Save my logs** in the mod window. It says "Logs: ..." with the name of a zip file in the mod's `logs`
   folder. Player names in it are replaced by a code, and your home folder's name is taken out.
2. Send both zips to the owner, with your notes: marker names, what you did, and what each screen showed.
3. Three short answers each: what worked, what broke, what was most annoying.

The owner has a step-by-step list of things to try this evening (issue #151 on GitHub). If you are the friend,
just follow along.
