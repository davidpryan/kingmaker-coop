# Deadline calendar and stranded quests (risk items G and H)

Written 2026-12-07 from PR 613's `docs/risks/wiki-systems.md` items G and H. Nothing here has run in the game.

## G. The game-over calendar

What the code already does (read, not run): the ladder events are throne-room events on the kingdom day, and only the host
advances it (`GameBridge.Local` blocks `KingdomTimelineManager.UpdateTimeline` on a welcomed joined copy). A rung's effects
reach the joined copy through the state check (`story.kingdom`, `story.quests`, flags), and a game over through `hostgameover`
(the joined copy's own game-over action is refused) and `showgameover` (it shows the host's end screen). `questclock` is about
objective timers, not about this; the wiki's guess that the ladder runs through the same code is not needed, the day step is
what counts.

What was missing was a way to stand a test next to a rung. Added:

- `src/Calendar.cs` (game-free): the ladders as a table (Troll Trouble 218 to 278, Season of Bloom 427 to 487, Varnhold
  630 to 690, Twice-Born Warlord 880 to 940, Against All Odds 1540 to 1600; days are from the wiki, unverified), where a day
  stands on each, the day a scenario jumps to, a one-word report (`expect-same calendar`) and a verdict on two copies
  (joined AHEAD of the host on a ladder is the bug; BEHIND is the state check not having run yet). War of the River Kings is
  left out: its trigger day is unknown.
- Bot words (`src/Game/GameBridge.BotCalendar.cs`, not yet built against the game's dlls): `calendar-print`,
  `calendar-jump <ladder> [<rung>|over] [before <days>]` (host, after a `backup-save`; sets the kingdom day directly, then
  `kingdom-day` passes the rung by the game's own step).
- Scenario `deadline-ladder`: jump to the day before the first Troll Trouble warning, pass it, compare the copies; then to
  three days before the game-over rung, pass it, check `hostgameover` and `showgameover`.

No behaviour fix and no new switch: the existing guards cover the path the risk names, and a fix needs a run that shows a
difference first.

## H. Quests stranded by a chapter advance

The repair (`RepairQuests`, `RepairChapter` in `GameBridge.Repair.cs`) copies the host's quest and objective states and the
chapter towards the host, and the chapter only goes forward. So a quest the host's story left open and unsolvable is copied
as it is, which is right; the wrong results are a joined copy that starts again what the host failed or completed
("revived"), or one that runs the errand's deadline itself.

- `src/Strand.cs` (game-free): the quest report word (`expect-same quests`), the differences between two reports with the
  revived case named, the chapter-set rule (1 to 9, forward only).
- Bot words: `quest-print [part]`, `chapter-print`, `chapter-set <n>` (host, after a `backup-save`).
- Scenario `chapter-strand`: start any objective with a deadline, move the chapter, compare chapter and quests, check
  `quest-clock expect-fails 0`. It needs no named quest; a Second Breath fixture (a save in chapter 1 before the berries)
  would be the next step.

## Not covered here

- The camp, rest and day clock are the camp/rest/time thread's (PR 609, scenario `deadline-rest`): a deadline passing
  during a long rest. `deadline-ladder` jumps the kingdom day directly and does not use the camp clock.
- Kingdom collapse by stats (PR 617, `kingdom-gameover`).
- The DLC enable days (risk #25 in PR 613's list): the DLC-start days and events were not found in the pages this work
  could reach, so no table was made. Open.
