# Co-op readiness scorecard

`scorecard.py` writes one page per day (Pacific time) with, for every game area (prologue to epilogue, the DLCs, and
systems such as combat, dialog, camp, kingdom, world map, saves, party, multiplayer): scenarios, how many ran on the
test PC, the latest pass rate, failures split into real bugs / test faults / not triaged, and 3-4 player coverage.
It also writes `SUMMARY.md` and `summary.html` (one chart and table of every day). No game, no PC.

    tools/scorecard/fetch-prs.sh > <data>/prs.tsv
    python3 -I tools/scorecard/scorecard.py --data <data> --out <out> [--day YYYY-MM-DD]   # default: yesterday
    python3 -I tools/scorecard/scorecard.py --selftest                                       # CI

Inputs in `<data>` (private ones stay out of git; the project keeps them in its files under `scorecards/data/`):

- `test-history.tsv`: the PC's result history (`local\test-history.tsv`, appended by `tools/fullsuite/fullsuite.py`).
- `triage.tsv`: `scenario, class, PR, merged, cause[, date]`. Classes as the fixer briefs use them: a test/set-up fault,
  b real co-op bug, c cascade, d unknown. The newest row per scenario wins; a row counts from its PR's merge day (or its
  date column).
- `prs.tsv`: merged pull requests (`fetch-prs.sh`).

Every page says which numbers are counts and which are formulas. In short: *Playable* is the mean over areas of
passes / (passes + real bugs + untriaged failures), test faults and skips not counted, an area never run counts 0;
the 4-player value scales it by the pass share of 3-4 player table scenarios and by how many areas had a table run;
*Done* is the mean over areas of clean passes over all scenarios. "Newest triage" re-reads past days' failures with
the triage known today, which is the fair way to compare days. Equal weight per area is a choice, not a measurement.
