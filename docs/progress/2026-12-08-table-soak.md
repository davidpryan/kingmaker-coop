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

First PC run (2026-12-08, build ed876e6, table of four, 147 minutes of a planned 600): 2923 steps ok, 30 failed, 164 skipped;
1841 state checks on C1, 7 differing; 8 forced drops and 40 rejoins all ok. It stopped on one guard trip on C3
(`pos.glide.stuck` 11 times in a minute). Fixed from it: `guard go-on` (a trip is flagged, the soak goes on), `H need talker
200` in n-dialog and soak-talk (200 was read as a party member; a suite check now catches a number there), soak-fight's
summon cast aims at the enemies and is found with summon-side. Camp-start's NullReferenceException was fixed in main (#716).
Open: the glide trip itself, crowd-aoe's "living host 8 client 10" and "with-buff 2/0" at minute 145 (300 ms/10 % loss
then), the joined copies' live heap +29 MB/hour.
