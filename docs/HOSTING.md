# Hosting and troubleshooting (for players)

The short way through a first evening with a friend over Steam, and what to do when something goes wrong. The full
guide, with every option and the list of what is not yet tried, is `PLAYING.md`.

First time? Read [FIRST-SESSION.md](FIRST-SESSION.md) for the one-page checklist for both players.

What has been tried: two copies of the game on one Mac (many sessions), and one session on two Macs with a Steam join
code (2026-11-29, an older build). Anything marked "not yet seen in the game" has not run on two computers.

## Before you start (both players)

- **Same game:** Pathfinder: Kingmaker 2.1.7b. The host refuses a different game release, and the reason is shown to
  the joiner.
- **Same mod build:** the version in `Mods/KingmakerCoop/Info.json` (0.9.5 on main). The host refuses a joiner with
  another mod version unless the host ticks the option to allow other versions in the mod window. That option is not
  saved: it is unticked again each time the game starts.
- **DLC and other mods:** different DLC or mods only give a warning on both sides. Cheat and tweak mods belong on the
  host's copy only; on a joined copy their changes are undone at the next reload of the host's save.
- **Install:** on a Mac, run `Install Kingmaker Co-op.command` (see `PLAYING.md`). After a Steam update of the game, or
  a Steam "Verify integrity of game files", run it again: the game starts without mods until you do.
- **Test bot off:** delete `Mods/KingmakerCoop/autotest/enable.txt` if it exists.

## Hosting through Steam

1. **Host:** load your save (Load Game). Only the host loads a save; everyone else gets the host's save when they join.
2. **Host:** press Ctrl+F10 for the mod window, then **Host through Steam (friends only)**. The window shows a join
   code such as `K7Q-2M9X`. Send it to your friend.
3. **Friend:** type the code into **Join code**, press **Join by code**. The window then says it is waiting; the
   host's save arrives and loads by itself.
4. **Both:** look at the small light in the top-left corner. Green means your game matches the host's.

If your friend is not on your Steam friends list, tick "When I host through Steam, make it a public lobby" before you
press Host. Then each new player waits for your **Let in** or **Refuse**, and no answer in 2 minutes counts as refused.

## When it goes wrong

**Your friend's join fails**
- *Host refused:* the game release or the mod build differs. Check both against the list above.
- *Waiting for the host's answer, then nothing:* the host did not press Let in within 120 seconds, or the host is not
  hosting. Ask them to check the mod window.
- *Wrong code:* the host may have hosted again, and a new code appeared. Ask for the code shown now.

**Loading takes a long time**
- Loads vary a lot between computers: in the test runs of 2026-12-02 they ranged from 28 seconds to over 15 minutes.
  The mod waits longer when loads are longer (up to 30 minutes), so a slow load is not a failure.
- The light is yellow while a load or a correction is in progress. Wait for it, and do not restart the game.

**The connection drops**
- Your game notices within about 30 seconds and tries to reconnect by itself: every 10 seconds for 3 minutes, then
  every 30 seconds for up to 15 minutes. Do not restart the game while it tries. **Stop trying to reconnect** ends it.
  (The 15-minute limit is built but not yet seen in the game.)
- If the host's Steam connection dropped, the host's game opens a new lobby and shows a new join code. Your game should
  find it by itself. If it does not, press **Stop trying to reconnect** and join with the new code.
- If the host sits at the main menu for 10 minutes, your game stops waiting and you play on alone (not yet seen in the game).

**Your game is out of step (light is red)**
- Press **Sync to Host** in the mod window, then press it again within 8 seconds to confirm (the first press only arms
  it). It copies the host's current state first and loads the host's save only if that is not enough; the save means a
  loading screen of a few seconds. The button then waits 30 seconds, and the line under it says what is happening.
  The log gets a line "Sync to Host pressed by the player". Switch **syncbutton** off gives the old one-press button.
  (Built and tested against the fake game; not yet run in the game.)
- Loading your own save while joined (F9 included) is blocked. Use the button above instead.

**Something odd happened**
- Press **Mark this moment in the log** and note the marker name, then press **Save my logs** and send the zip from
  `Mods/KingmakerCoop/logs/`. It contains no saves, and player names are replaced by short codes.

## Steam Cloud and the mod's saves

- The mod's own saves (the "Coop sync" handoff saves and the "Coop solo backup") are kept out of Steam Cloud by the
  switch **cloudskip**, which is on by default. This protects your real saves from being pushed out of a nearly full
  cloud. The side effect: these saves exist only on the computer that made them. Copy any you want to keep.
- Your own saves go to Steam Cloud as usual.
- Built and on main; not yet run in the game.

## The solo backup

If the host drops and you carry on alone, your copy makes a save of your solo progress when you rejoin, before it loads
the host's save. It is named **Coop solo backup** in the Load Game list, and the mod window says where it went. The
newest three are kept. Load it to continue from it. Without a backup, the host's save replaces your solo progress.

## Who can do what

**Player 2 (joined) can:**
- give orders to, equip and level up the characters they control;
- take part in conversations, skill checks, vendor deals, rests and fights;
- click area exits (the host's game moves the party);
- press Out of step, save logs, mark moments, and pause (the pause is shared).

**Player 2 cannot:**
- give orders to the host's characters, or to characters another player controls;
- load their own save while joined (the mod asks the host for a fresh one);
- decide the outcome of a roll, a hit, a deal or a save: the host decides, and everyone gets the host's result;
- change the host's save. The host's save wins whenever the copies disagree.
- host from an older save of their own after someone else has hosted, if you use taking turns at hosting. Load the
  newest save handed to you (see `PLAYING.md`, "Taking turns at hosting").

## More

- `PLAYING.md`: the full guide, including every option, known limits and what is built but not yet seen in the game.
- `README.md`: how the mod is built and tested.
