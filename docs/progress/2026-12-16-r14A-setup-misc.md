## 2026-12-16 — hollow passes: travel that never happened, an object pick read as a party pick, missing story state (8 scenarios)

PC job 2026-12-16-hollow68 (main d968183c). Label: **SETUP-ERROR** throughout; no sync bug.

- **companion-required** ("always H goto-area home -> skip: no trip was made"): its only travel line was `goto-area list
  ArmagsTomb_Enter`, which lists enter points and goes nowhere, so the party compare after it compared Oleg's with Oleg's. A real
  `goto-area ArmagsTomb_Enter` + `retry 120 C expect-with-host` follows the list now. **edge-split** and **rejoin-in-dungeon** had the
  same fault (their headers said `list` travels); they passed only because an earlier scenario of the chunk had made a trip.
  Check: scenariolint **`home-without-trip`** (flags all three old files).
- **candle-puzzle** ("H pick 2 candle -> no party member like 'candle'"): the bot read the host's object pick (`pick <index>
  <object>`) as its own variable pick; only `C pick` reached the object pick. A number in the name's place is now the object pick
  (`TestBot.IsObjectPick`, BotTest p7). Oleg's has no candles: the scenario travels to AbandonedKeep_Interior (scene tour:
  `_Candle_1`..`_Candle_6` about 72 m from the FromBloom enter point) and picks `_Candle_` within 150 m.
- **dlc-event-guest** ("DLC2-KT-MaegarVarn cannot start in any claimed region"): its TriggerCondition needs VarnholdVanished
  completed. It now starts DLC1-KT-TieflingTwins_MidGame (Tieflings DLC on the host, Kanerah_Baronation_dialog not seen,
  AgainstAllOdds not started).
- **romance-counter-sync** ("no started romance counter"): the scenario starts Valerie's counter itself on every copy
  (ValerieRomanceCounterValue 5, cut-offs 0/100, from the misc dump), checks in step, and a backup puts it back.
- **ch1-envoy-choice** (no fixture save, no build script): cannot run; the full suite now reports a missing fixture save as
  **NOT-RUN** (fullsuite NOT_STARTED, selftest case), not a hollow PASS. The header names what a recipe still lacks
  (Dialogue_Jamandi_Official needs Cue_0001 of Dialogue_Lander or Dialogue_Natala seen).
- **day-triggered-talk** (no conversation after the kingdom day): `retry 60 H dialog-state open` now FAILs when a day queues no
  talk instead of passing hollow (known.txt dialog-order: the opener is the day). Needs a save where a talk is due.

Verified: Fieldtrip `goto-area list` only lists (src/Game/GameBridge.Fieldtrip.cs); the kingdom-event conditions (kingdom dump); the
romance counter's three flags (misc dump; GameBridge.Romancecheck.cs reads the same fields). Guessed: that the candles are usable
before the story reaches the keep, that the PC's host owns the Tieflings DLC (the twins scenarios run there), that set-flag on
every copy starts the counter as the game's own Increase would.

Checks run: whole suite (offset 3000, --par 4), `test-quiet: 10599 ok, 0 failed, exit 0, 287 s`; real build + `coretypes: ok`; preflight with the game dlls on the 8 scenarios
0 findings; datacheck 0; scenariolint 0 (selftest 164 cases); fullsuite selftest 0 failed.
PC rerun: companion-required edge-split rejoin-in-dungeon candle-puzzle dlc-event-guest romance-counter-sync day-triggered-talk (expected FAIL until a fixture), ch1-envoy-choice (expected NOT-RUN)
