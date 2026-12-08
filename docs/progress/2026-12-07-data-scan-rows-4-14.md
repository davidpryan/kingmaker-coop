## 2026-12-07 — game data scan rows 4 to 14: five switches (pairclosest, poolsync, npccheck, itemtrig, savebuffhost skill checks)

Worked the ranked list in `docs/risks/game-data-scan.md` from row 4 down, plus the late-chapter code items (dungeon floor
seed, Lantern King clones). New switches, all on by default, all fake-game tested only: `pairclosest` (script-made and
spell-made units paired by globally closest pairs, `src/Pairing.cs`; the five-clone ring case is in PairingTest),
`poolsync` (the host's summon-pool membership sent with its script units and registered on the joined copy; scenario
`pool-wave`), `npccheck` (report-only state check of hidden non-party units and changed factions; bot `npc-print`),
`itemtrig` (`ItemTrigger` skipped on a joined copy and run once at the host's moment over the `healthtrig` channel).
`savebuffhost` now also covers `ContextActionSkillCheck` (as a random pick) and `Demoralize` (skipped whole for a
target whose buffs are carried). Rows 9, 13, 14 and the dungeon seed were read in IL with no code change needed; details
in `docs/research/data-scan-rows-4-14.md` and NOTES.md. `tools/gen-docs.py` now matches rule files case-insensitively,
so Linux and the Mac write the same `docs/generated/`. Cloud build against the 2.1.7b assemblies: `coretypes: ok`.
Whole suite on the tree merged with main: 6128 ok, 3 failed (`tools/test-quiet.sh`). The 3 failures (LoadinggapTest
#529.3, RejoinnoteTest "save was arriving" x2) fail the same way on origin/main alone in this container, so they are not
from this change; main fixed them in #620. After merging main again (#606 to #618, #620, #629): whole suite 6379 ok, 0 failed, exit 0. Main's `time-weather-leg` (#609) failed BotrestTest's "puts back what it changed with an 'always' line" (an indented `FAIL:` that test-quiet does not count, so only the exit code showed it); fixed here with `always H weather-set 0`. Never run in the game.
