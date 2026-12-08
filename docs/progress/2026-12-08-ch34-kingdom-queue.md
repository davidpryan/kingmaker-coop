## 2026-12-08 — ch3-kingdom-queue: the chapter 3 kingdom countdown, and the Varnhold ladder from the game's data

**Step:** walkthrough-middle item 1 and Addendum 1 (COVERAGE "ch3-kingdom-queue", not built before), for the chapters 3-4
sync-test thread.

**Done**
- Read the game's own Kingdom Event Timeline (bpdump `kingdom.jsonl`, `BlueprintKingdomEventTimeline` 32138d56...). The
  chapter 3 queue is that timeline, not a chain started by the curse quest: day 600 C31-CyclopsAttacks + KTC31-Linzi_Q2,
  645 KTC31-Valerie_Q2Warning + KTC31-NokNok_Q1Warning, 660 C31-CyclopsAttacks + C31-OculusWarning1Month (several entries
  on one tick); C31-CyclopsAttacks recurs every ~20 days (ResolutionTime 28, not auto-resolved); companion quests fail by
  expiry as auto-resolved throne events (KTC31-OctaviaRegongar_Q2_Fail 675, KTC31-Valerie_Q2_Fail 687); the Oculus
  warnings are 630, 660, 669, 676, 683 and C31-OculusDestroyedYourKingdom ("Call of Abaddon") is 690 [data].
- `tests/scenarios/ch3-kingdom-queue.txt` (fixture `ch3-varnhold`, any table of 2-4 copies, all joined-copy lines `C*`):
  the host jumps to day 597 and passes 600, 620, 640, 645 in steps with no advisor assigned, then 660, 669, 675, 676,
  then the game over at 690; after each part expect-same stats, unrest, bp, day, events, finished, eventnames, quests,
  KTC31/C31 flags and calendar; joined copies never load a kingdom save while the host is in the screens, fail no quest by
  their own clock, and `gameover-try` is refused.
- **Gap fixed (bot/test check, not mod behaviour):** `src/Calendar.cs` had only the wiki's first and last Varnhold
  warning (630, 683, 690), so a joined copy that had passed the 669 warning while the host stood on 661 compared `Same`
  and the "joined copy ahead" verdict missed it. The ladder now has all six rungs from the timeline; `CalendarTest`
  checks them and that case. The warlord ladder in the same file has the same shortfall (the timeline has 880, 910, 919,
  926, 933, 940; the table has 880, 933, 940): left for the chapter 4 ladder work.
- Looked for a mod-side gap in this shape (several events due on one tick, a recurring unassigned event, expiry on a
  joined copy before the host's result): none found. A welcomed joined copy skips `KingdomTimelineManager.UpdateTimeline`
  entirely (GameBridge.Local), and event expiry, auto-resolution and the timeline entries all run inside it, so they are
  the host's and arrive by its save. Not seen in the game.

**Tests:** `COOP_TEST_PORT_OFFSET=3000 tools/test-quiet.sh Bot Calendar Questclock` 253 ok, 0 failed; Wiring,
Kingdomsteps, Kingdomrisk, Playreport, Partybot, Storyfix, Storychoice, Fixture, Fixturecheck, Verbs 424 ok, 0 failed.
Whole suite not run in this step (left to the thread's merge).

**Not run in the game.** For the PC: `scenarios: build-ch3-varnhold` alone, then `scenarios: check-ch3-varnhold,
ch3-kingdom-queue` (last; it ends the host's game and loads the backup back). Unknown: whether a calendar-jump over
timeline days fires the skipped entries on the next day; on the synthetic fixture the companion-quest entries need
companions in the party and will likely stay quiet.
