## 2026-12-08 — Timing-dependent tests in the game-free suite: found, reproduced, fixed in the tests

Several whole-suite runs had one failure each that passed when the suite ran alone (PR 716 syncpanel, PR 711 cadence,
PR 698 verbs alone, saveworker). Reproduced by running the suites pinned to one CPU next to two busy loops
(`taskset -c 0`); a whole-suite run pinned that way on main failed 6 checks (saveworker x5, syncpanel), and the named
suites failed in cadence, syncpanel, buffparams and verbs. Only tests changed; no rule or session code.

- **Suites ran with different switches in the whole suite than alone.** `SwitchesTest` and `HookcheckTest` ended with
  "All on" after safe mode, which leaves the opt-in switches off, so every later suite ran with them off (alone they
  are on). `VerbsTest` passed only because of that and failed alone (rejoinhold on: Ann rejoins at once and keeps
  Amiri). Both now reset to the defaults, `VerbsTest` runs with rejoinhold off (`NoHold.Around`, as PR 698), and the
  runner (`Suites.RunAll`) starts every suite from the default switches and fails a suite that leaves one changed
  (`[suites] X left feature switches changed ...`).
- **Fake-clock steps over real sockets with a plain `Thread.Sleep(3)`** instead of `TW.Nap` (#300: wait for the messages
  on their way): syncpanel, buffparams, confuse, confusewire, decisions, healthtrig, loadinggap, orderorigin, pitwire,
  rewardhost, savedelta, stealth, syncbutton, zonesync, saveworker. Thirty simulated seconds passed in ~0.4 s of real
  time, so a busy machine ran the clock out before a message arrived.
- **syncpanel**: the wait also covers the joined copy's own ping of the host (the check read it; the wait did not).
- **cadence wiring**: a snapshot still in the TCP send queue is a backlog and the host holds the next one ("behind");
  each frame now settles (`TW.Nap(0)`), so the count no longer depends on when the sender thread runs.
- **saveworker**: the handoff waits are bounded by 30 s of real time too (the parts and the store run on worker threads),
  and the two wall-clock benchmarks are measured again with the switch on (at most twice) when they miss, keeping the
  shortest time; a GC before each flow.
- **framecost**: the 20 us per frame bound is checked against the fastest of 5 x 1000 frames (one run is ~2 ms, so one
  lost time slice could fail it).
- **lanes (P2PTest.cs LoadPause)** "a player's pause made during the loading pause is left in place afterwards": whether
  the host saw Bob's unpause a step before his pause was a thread race. Both now reach the host in the same step. In the
  other order the check fails 4 times in 6: the host's "Unpaused by Bob" reaches Bob's copy in the step his pause is
  read and undoes it. That is a session behaviour (a pause pressed while one's own unpause is echoed), left for the owner.

Tests: the touched suites 5 times pinned to one CPU with two busy loops, 3 times as two parallel copies with six busy
loops, once with `COOP_TEST_SLOW=3`: 0 failed. Whole suite (`COOP_TEST_PORT_OFFSET=8000 tools/test-quiet.sh`): 6980 ok,
0 failed (main pinned to one CPU had 6 failures). Fake game only; nothing here runs in the game.
