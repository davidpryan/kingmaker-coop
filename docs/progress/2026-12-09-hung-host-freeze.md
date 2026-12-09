## 2026-12-09 — Hung scenarios of the PC full suite: one host freeze in reload-state, a hold that never ended

Read the PC's hung-scenarios summary (main 9b326b9). The five "rejoin group" hangs (rejoin-dialogue, rejoin-fight,
rejoin-in-dungeon, reload-buffs, reload-state) are one: the host's game finished no frame after reload-state's
`negl-apply` (second time, after ce3c63d3), and the runner, with no result file, blamed the first scenario of each
chunk and ran the rest again into the same freeze. The joined copy did what it should (lost the host after 30 s of
silence, wrote its rescue save, kept reconnecting; its bot gave up at 300 s). host-stall shows a frozen host that comes
back is rejoined in the game. Not hangs: epilogue-end (bare `activity`, fixed by #881), scene-tour (one-copy tour, ended
by the host-out-of-game limit), ch3-kingdom-queue (long, not part of "all"; one pause difference after the fixture).
n-join-menu: the host bot's 240 s busy hold restarted every time the host came back from its own save.

Thread "hostfreeze" (`src/Hostfreeze.cs`, `tests/HostfreezeTest.cs`): the stall watch now writes a frozen host's run
as stopped after 300 s without a frame (`result-<id>.txt`, the freeze charged to its own scenario, the watch's reason
in the FAIL line); the joined copy's bot says how long it waited and why reconnecting ended; the busy hold's clock is
paused, not restarted, by the host's own save or load. New scenarios `negl-freeze-paused` and `negl-freeze-noprotect`
bisect the freeze. The freeze's cause is NOT found: it needs the host's "stall watch" line.

Ran: suites Hostfreeze, Stallwatch, Bot, Rejoinhold, Linkloss, Botswitches, Fixture, Fieldtrip, Wiring, Testfiles
(`COOP_TEST_ONLY`, 475 check lines, 0 FAIL; Hostfreeze 28/0); the whole suite was not run in this round. Real build
(`tools/build-mcs.sh`) with `coretypes: ok`: yes; no hook file changed. No in-repo full-suite list exists, so dropping
scene-tour and ch3-kingdom-queue from the full suite is left to the PC's runner. Not run in the game.
