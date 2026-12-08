## 2026-12-08 — Uncovered risks "timing": Hour of Rage outcome, Jaethal Has News, quest "Fails" events (scenarios, no fix)

Rows of `docs/risks/COVERAGE.md` (PR 659's refresh): "Addendum 5 Hour of Rage late page", "Addendum middle item 5",
"Addendum 6 Chase my Shadow timing", "Addendum to 4: per-quest warnings and 'Fails' events". Nothing here has run in
the game.

What the game data says (areas.jsonl, curse.jsonl, blueprint-names.tsv; read, not run):

- Hour of Rage (area `BrevoyBorderlandsOutdoor`) has no timer or day count. Its `UnitDeathTrigger` and
  `SummonPoolTrigger` lists branch on whether any allied Brevoy group (`FirstBrevoyGroup`, `SecondBrevoyGroup`,
  `ThirdBrevoyGroup`) still has a member (or flag `Envoy` = 1) when an enemy dies: `LebedaSceneShown` plus a cutscene, or
  `Objective_0001` complete, `Objective_0002` given and a spawn. "Tardiness" is allies lost before the enemy falls
  [inferred]. A joined copy runs these death triggers itself when the host's corrections kill its units
  (docs/research/scripted-actions.md), so deaths in one host frame may be counted in another order there. The lasting
  result (flags set and cleared, quest and objective states) is copied from the host by the story repair; a one-copy
  cutscene or spawn in between is the remaining gap (no fix: a host-only death-trigger gate like "healthtrig" is a feature
  of its own and needs a run that shows the difference first). The day measures are the kingdom's
  (`DoomCounter_TwiceBornWarlord`: AutoFailDays 60, StartOnKingdomTime), host-only under "questclock". The setter of flag
  `BrevoyBorderlandsLate` is not in the data at hand [unknown].
- Jaethal Has News: events `KTC41-JaethalQ2`, `KTC41-JaethalQ2Warning`, `KTC41-JaethalQ2_Fail`, quest
  `Q2_Follow_My_Shadow`, objective `Obj00_JaethalQ2_TimeFail`. Amiri: quest `Amiri_Q1_Proof_of_Worth`, objective
  `Amiri_Q1_TimeFail`, events `KTC21-Amiri_Q1Warning`, `KTC22-Amiri_Q1_Fail`, flags `KTC22-Amiri_Q1_Failed(_KEStart)`. The
  event bodies (day, AND/OR conditions) are not in the dumps, so the wiki's AND/OR fault is neither confirmed nor refuted.
  Kingdom days run on the host only ("kingdomhold"), deadlines too ("questclock"), and quests and flags are repaired to
  the host's: the outcome is host-only already (read, not run).

Added: bot word `kill-pool <pool>[|<pool>...]` (host, after a backup; `src/Game/GameBridge.BotTiming.cs`), scenarios
`build-ch4-rage` (fixture recipe: ch4-synth taken to the battlefield, tag `ch4-rage`), `hour-of-rage-late`,
`jaethal-news-day` (ch4-synth, kingdom day 723 -> 726, then the event started and failed), `quest-fails-event`
(ch2-kingdom, Amiri's objective and kingdom day 379 -> 382). Tests: Bot and Wiring suites, then the whole suite
(`COOP_TEST_PORT_OFFSET=2000 tools/test-quiet.sh`); the real build ends with `coretypes: ok`.

Run line for the owner's test copies (after `scenarios: build-ch4` and with the ch2-kingdom fixture present):
`scenarios: build-ch4-rage, hour-of-rage-late, jaethal-news-day, quest-fails-event`.
