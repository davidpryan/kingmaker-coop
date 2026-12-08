## 2026-12-08 — Chapters 3-4: throne-room queue and the Varnhold / Twice-Born Warlord ladders on chapter fixtures

Three new bot scenarios for chapters 3 and 4. All three are WRITTEN, NOT RUN in the game, and they use the synthetic
fixtures from PR 720 and earlier, which hold story state only.

- `tests/scenarios/throne-queue.txt` (walkthrough-middle items 9 and 24, Addendum 9; the COVERAGE row "throne-queue" was
  not built): runs on `ch4-synth`. The host passes 14 kingdom days, then starts the Coronation (KTC41-Coronation) and a
  second event in the same screen visit, works both, and leaves a further week of events waiting. Every joined copy (`C*`,
  2 to 4 copies) tries skip-day, advisor, start and claim while the host is in the screen. Each try must be refused, with
  no save loaded. After the host leaves, the scenario compares `throne-state`, `quest-print`, `kingdom-stats`,
  `kingdom-full` and the ruler's `stat-look` on every copy. The fixture has neither Betrayer's Flight nor the Twice-Born
  Warlord done, so the Coronation start may SKIP. A run on a real chapter 4 save is still needed.
- `tests/scenarios/deadline-ladder-ch3.txt` (Varnhold, days 630-690, fixture `ch3-varnhold`) and `deadline-ladder-ch4.txt`
  (Twice-Born Warlord, days 880-940, fixture `ch4-rage`): each is deadline-ladder-late's check on its own chapter's
  fixture and ladder only. The first warning passes by the day step, then the game-over rung. Each part checks
  `expect-same calendar` on every joined copy, `kingdom-loads at-most 1`, and that `gameover-try` is refused.
- Sync-gap search (game-free rules: `src/Calendar.cs`, `Autobackup.KingdomKey`, `Kingdomsteps`, `Kingdomrisk`, and the
  throne bot part): no failing case was found. A ladder rung is a host-only kingdom-day event, and a throne event opened on
  the host is not run on a joined copy (kingdomhold). Two events opened in one host frame reach joined copies only through
  the state check, which is what throne-queue compares. Nothing was changed in `src/`.

Tests: `COOP_TEST_PORT_OFFSET=6000 tools/test-quiet.sh` with Bot and Calendar (224 ok); Autobackup, Botcombat, Botpick,
Botrest, Fieldtrip, Fixture, Kingdomsteps, Partybot, Kingdomrisk, Soak, Tbhost and Storychoice (536 ok); and Wiring (30 ok).
All passed, 0 failed. These are partial runs, not the whole suite.

Game run (PC, test copies). Build the fixtures first, each alone: `scenarios: build-ch3-varnhold`, then
`scenarios: build-ch4`, then `scenarios: build-ch4-rage`. Then `scenarios: deadline-ladder-ch3`, `scenarios:
deadline-ladder-ch4` and `scenarios: throne-queue`, one per session. A table of 3-4 copies is useful for throne-queue.
