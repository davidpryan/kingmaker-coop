## 2026-12-08 — overnight soak on tables of three or four copies, with cycle scenarios

The soak (`src/Soak.cs`) was a two-copy run of safe random steps only. For an overnight run that looks for differences that
only show over hours on four copies, it now:

- runs on a table of three or four (`table.txt`, PR 683): a character each for C1-C3 in the preamble, random steps, rejoins
  and drops spread over the joined copies, samples per copy (`side=C2`, `side=C3`), lag changes to `C*`. A table of two makes
  exactly the steps it made before for the same seed (tested);
- runs scenario files in turn between the random steps (`cycle a,b,c`, `cycle-every <min>`), each run under its own label so a
  skip ends only that run; `H cleanup` inside one gives back to the owners at the cycle's start; no conversation or fight stop
  while one runs;
- adds a timed state check (`check-every <min>`);
- counts a step a skip left out as skipped in the soak section too (it was counted as failed; no soak had skipped scenarios before).

New cycle scenarios with the game's own names (bp-dump of 2026-12-07): `soak-fight` (SummonMonsterISingle, StinkingCloud,
Grease), `soak-travel` and `soak-camp` (ThornRiverCamp_Enter), `soak-saveload` (handoff, quicksave, the host's load-latest),
`soak-talk` (table of four, C2 leads the conversation). `docs/soak.md` has the overnight line.

Built on PRs 700 (with 683) and 695, merged into this branch. Tests: `SoakTest` (tables, cycles, a bot soak with a cycle
scenario that skips), whole suite (see the pull request). Never run in the game.
