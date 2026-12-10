## 2026-12-10 — Four-player coverage for core systems (combat, camp, kingdom, map, saves, party, vendor)

Asked: find what fails with 3-4 players in the cross-cutting systems and fix it. Found (PC history up to 2026-12-10 14:47
on BIG-DIPPER): every 3-4 player table scenario in these areas passes; the scorecard for 2026-12-10 gives 4 players 91%
(the 52% quoted was the 2026-12-09 page, before the PR 923 table run). The one 3-4 player failure, n-summon, belongs to
the summons thread. A read-only sweep of src/ for single-joiner assumptions (scalar per-player fields, first-answer
waits, sends to one player, "both copies" checks) found nothing with real impact beyond N-PLAYER.md's F3/F9, which stay
as described there (benign / unlikely under dlgspeaker).

The gap is depth: each system area had one or two table scenarios. Added eight 4-player ports, each with a concurrent
part (C1-C3 acting at once): turns-4, camp-ambush-4, rest-encounter-4, kingdom-screen-4, save-game-quick-4,
party-ask-4, map-encounter-4, and vendor-buyers-4 (three buyers at once, from the n-two-buyers draft). BotTest's #323
rule now also accepts `retry <s> C1|C* expect-with-host` after a goto-area or map-encounter.

Ran: scenariolint (0 findings), `tools/preflight/run.sh --static` (0), full preflight with the game dlls on the eight
files (0 findings, 130 steps reached the game), scorecard area and fullsuite table size checked for each. Whole suite (`tools/test-quiet.sh`):
9646 ok, 0 failed, 252 suites. None has run in the game; queued for one table of 4 on the PC.
