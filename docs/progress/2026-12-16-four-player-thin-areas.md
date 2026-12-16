## 2026-12-16 — Table-of-four variants for the five thinnest areas (issue #1117)

Issue #1117: five scorecard areas had one 3-4 player scenario each. Seven `-4` variants added, each a port of a scenario that
passed on two copies in the PC history (newest row), where extra players change the outcome. Areas checked with
`tools/scorecard/scorecard.py area_of`.

| New file | Area | What the extra players change |
|---|---|---|
| `prologue-hallway-trap-4` | Prologue | three members owned by C1-C3 stand in the trap corridor; trap and hit points of the hit member and of the two not hit must agree on four copies |
| `ch6-pludok-fate-4` | Chapter 6 | C1, C2, C3 all answer Pludok's conversation, different options, while the host answers: only the host's answer counts |
| `dungeon-hub-rest-4` | DLC: Beneath the Stolen Lands | all three joined players click the once-per-stage rest table at once: one 8-hour rest, not two or three |
| `dungeon-state-same-4` | DLC: Beneath the Stolen Lands | the dungeon state is the same on three joined copies that each own a member, owners digest included |
| `dlc-flag-guest-4` | DLC: general | host-set DLC story flags reach all three joined copies |
| `resync-gold-4` | Other | only C2 drifts: its resend is targeted (C1, C3 show none) and all four end in step |
| `random-ally-arrival-4` | Other | three joined copies ask for the same random pick: all follow the host's |

Also `lag-four-home-4` (area Multiplayer session): includes `fight-4`, `party-ask-4`, `save-game-quick-4` and says to put
`four-home` in `autotest/lag.txt` first. That is the only mechanism there is: the lag profile is a file read at session start
(`docs/test-tables.md`, "Internet conditions on a table"), no bot word sets it from a scenario, so the scenario names the
file in its header as `lag-moderate` does. Nothing is invented on the game side.

Ran: `scenariolint` (572 files, 0 findings), `tools/preflight/run.sh --static` (0 findings), `preflight --changed` with the
game libraries (8 scenarios, 106 steps, 0 findings), `datacheck` on each new file (0 findings), `fullsuite --budget HEAD
--strict` (exit 0), `COOP_TEST_PORT_OFFSET=3000 tools/test-quiet.sh Bot` (222 ok, 0 failed) and the whole suite (see commit).
**Nothing ran in the game.** The new scenarios have never run on three or four copies; expect set-up faults in the first run.
Not done: the other thin-area originals (ch6-house-companions, dungeon-pack-loot, dlc-scene-capital, dlc-import).
