# 2026-12-08 decisions fuzz oracle fix

The four failing seeds of the 300000-302999 campaign (300892, 301407, 301855, 302278) were a flaw in the fuzz
oracle, not in `src/Decisions.cs` (see `docs/research/decisions-fuzz-failures.md`). The oracle wiped its record of
the joined copy's drift when the host loaded, and positions of different worlds collided. Fix, in
`tests/DecisionsTest.cs` only: drift positions are keyed by world, and the host load no longer clears them.

Ran: `COOP_FUZZ_DECIDE=1 COOP_FUZZ_RUNS=3000 COOP_FUZZ_SEED=300000` passes (87 ok); the four seeds pass singly
(apart from the coverage line, which needs many runs). Whole suite result is in the commit message.
