## 2026-12-11 — SaveworkerTest waits for the joined copy's store before the second save

CI failure (run 48515988409): the second save went whole instead of as parts ("player 1 keeps no earlier save the host knows
of") because the test pumped a fixed 12 short rounds for the joined copy's "have", but with the saveworker switch on the copy
sends it only after its worker stored the first save, which a busy runner can take longer than that. The test now pumps until
the copy's worker is idle and the kept file exists (at most 30 s real time) before the fixed rounds. SyncpanelTest's ping flake
was already waited out on main (line 141 of its Flow). P2PLobbyTest weight in `ShardWeights` set from CI (316 s; P2PTest 259 s).
Ran: full `tools/test-quiet.sh`, 0 failed; SaveworkerTest 3x at COOP_TEST_SLOW=3.
