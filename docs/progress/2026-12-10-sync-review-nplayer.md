## 2026-12-10 — Sync review for N players: nine fixes, four open

A full review of the networking and sync layer for "player 2" assumptions, races and missing host checks, by four
independent readers; findings and status in `docs/reviews/2026-12-10-nplayer-sync.md`. Fixed: a save made for a
player who left went to everyone (S1); the hand-over save could be dropped behind a parts resend (S2); a newcomer's
fallback save forgot another player's resync ask (S3); a failed rebuild asked a save for everyone (S4); an arrival by
the copy's own area change counted as having loaded the host's save (S5); a first join in the host's area counted host
decisions from 0 (S6); cast verdicts went out of step after a character changed hands between joined players (S7); a
copy in another area opened the host's conversation (S8); a camp ask from another area placed a fire there (S9).
New suite `tests/NhandoffTest.cs` (host and three joined players; FakeGame got `OnBeginSave`), new checks in
`CastwaitTest` and `DlgscopeTest`; seven new mutation twins, all caught (`tools/mutants/run.sh --suites ...`).

Ran: whole suite (`tools/test-quiet.sh`: 9714 ok, 0 failed), `tools/build-mcs.sh` against the project's 2.1.7b libraries
(coretypes ok, hook list unchanged); replay corpus output identical to the base commit. Nothing ran in the game. Worth a PC run: S8 (enter a location that opens with a conversation while
the others are on the world map, 3-4 copies), S7 (reassign a caster between two joined players mid-fight), S1/S5
(a newcomer who quits while the host saves for them). Every mistake becomes a check: no test or set-up fault was
involved; each fix has its own test or twin.
