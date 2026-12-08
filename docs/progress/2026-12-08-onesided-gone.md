## 2026-12-08 — a unit the host no longer has is taken out on a joined copy (#744)

Found by the 4-player soak on the Windows PC (run 2, build ed876e6): in a crowd-aoe cycle one test enemy (FirstKobold) died
and was removed on the host but stayed alive on C1 (host in game 59, C1 60). The state check counted it as one-sided, and
nothing live mended it: the last resort is the host's save, twice a session, long spent in a night. C1 stayed in a fight
the host did not have until the soak stopped ("in combat for five minutes"); run 1's glide-stuck trip had the same unit.

Now a here-only unit that this copy once matched to one of the host's units, and that has been one-sided for the usual
settle time (10 s of running game, two looks), is taken out of the joined copy's game (`IsInGame = false`, as spawn-hide)
with a log line, under the switch `onesided`. A unit the host never had still takes the old path (catch-up, then a save).
Rule in `src/Onesided.cs` (`NoteMatched`, `GoneOnHost`; forgotten on a reset), game part `GameBridge.Onesided.cs`, counter
`onesided.takenout` in the metrics. Tests: `OnesidedTest` (gone, never matched, not settled, host-only, excused, reset); scenario
`onesided-gone`. Compiled against the 2.1.7b libraries (`coretypes: ok`). Never run in the game.
