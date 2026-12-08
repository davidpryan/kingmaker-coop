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
- The DLC enable days (risk #25 in PR 613's list): see the section below.

## DLC enable days (risk #25), read from the game's own blueprints

Source: the DLC blueprints dumped from the game on the PC (`dlc-settings.json.gz`, the DLC settings in BlueprintRoot, and
`dlc-named.jsonl.gz`, 64 named DLC blueprints). [read, from the game's data; none of it run in the co-op mod]

What the data says, against the wiki's "3 days after Season of Bloom, 1 day after Troubles in the Barony, 7 days after":

- **No day counts anywhere in the DLC blueprints.** The DLC kingdom events fire on *conditions*, not on a delay:
  - `DLC1-KT-TieflingTwins_MidGame` ("A Traveler Waits at the Castle"): the Tieflings DLC is enabled, the dialogue
    `Kanerah_Baronation_dialog` has not been seen, and Against All Odds is not started.
  - `DLC1-KT-TieflingTwins_Devil` ("An Unexpected Visitor Arrived at the Castle"): Tieflings enabled, quest
    `Q1_TT_DoingItWrong` completed, flag `DLC1_TieflingsExiled` not set, Against All Odds not started.
  - `DLC2-KT-MaegarVarn` ("Maegar Varn Requests an Audience"): Varnhold enabled, quest `VarnholdVanished` completed, flag
    `VordakaiSaved` not set.
  - `DLC3-DreamAboutHub` and `DLC3-First/Second/ThirdDepthUnlock`: only "Endless dungeon DLC enabled" (they are info
    events, one day to resolve, no throne room visit); the unlock flags `DLC3-*DepthUnlockFlag` are set by the dungeon.
  So the wiki's day offsets are the kingdom's own event-start timing after those conditions become true (the game checks
  triggers once per kingdom day), not a number stored on the DLC. Treat them as [web, unverified] and do not build a
  day table; a scenario should wait for the condition, not for a day.
- **The two story events have a 200-day clock**: `ResolutionTime` 200 with auto-resolve to Fail, and they need a visit to
  the throne room. That is a deadline of the same kind as the ladders (kingdom day, host only) and the one number here
  that is real: an unanswered Tiefling or Varn event resolves by itself to Fail 200 kingdom days after it starts.
- **`IsDLCEnabled` is per copy.** The condition reads which DLC this copy owns. The kingdom day runs only on the host, so
  these events appear if and only if the HOST owns the DLC; a guest without it still receives the outcome (flags, quest
  states, the event list) from the host through the state check and then meets content it does not own. That matches the
  `dlc-missing-guest` bot scenario's concern and is the case to test, not the day.
- DLC settings: Tieflings (`IsRequiredInSaves` true, no import), Varnhold (a start preset
  `RestovThroneRoom_DLC2_StartGame_Preset`, import into and from the main campaign both allowed, import condition: quest
  `VarnholdVanished` not "None"), Endless (start preset `DungeonStartHub_Roguelike_Enter_Preset`, no import), Arcane
  (`IsRequiredInSaves` true, no import). Steam/GOG/Epic ids are in the dump.

Scenario `dlc-event-guest` (written 2026-12-08, never run in the game): the guest is told it owns neither DLC (`dlc-off`),
the host starts `DLC2-KT-MaegarVarn` and passes 205 kingdom days with no advisor assigned (past the 200-day auto-fail), and
the copies must agree on events, finished events, event names and the day with no load or game over of the guest's own. The
Tiefling twins' event has the same 200 days and can be run the same way by changing the name. It may SKIP where the event's
trigger conditions refuse the start on the fixture.
