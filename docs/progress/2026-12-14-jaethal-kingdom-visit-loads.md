## 2026-12-14 — jaethal-news-day: two saves for two kingdom visits is the design; one mark per visit, lint rule

PC run qda2e6b4d1004 (2026-12-13, main 367697eb), 2-copy pair: `FAIL step 345 [jaethal-news-day:47]: C kingdom-loads at-most 1
-> 2 since the mark; saves loaded 19, kingdom holds 0`.

Cause (test fault, not a double load): the scenario marks once and then makes two kingdom visits. Since PR 958 added the
recruit and objective lines, the first visit's day pass starts KTC41-JaethalQ2 (both copies list it in `eventnames` after
the first visit, steps 317-324) and the second visit starts and resolves it (steps 328-330). A new or resolved event is not
copied in place: `KingdomPatch.PlainParts` is turn, bp, unrest, name; events travel only in a save
(`Session.KingdomScreenTravel`: "plain kingdom values are corrected in place, anything else loads the host's save once").
So each return loads the host's save once, by design: 2 loads for 2 visits. Before PR 958 the event never started on the
synthetic fixture (12-09 PASS-SKIPS), so one mark over both visits held. Not seen in the logs (the run brought back only
bot and flag lines): which visit each load came after. The split below shows it in the next run.

Fix:
- `jaethal-news-day` and `jaethal-news-day-4`: `kingdom-loads at-most 1` after the first visit, a new mark, and the old
  check after the second visit (at most one save per visit, no visit loading twice).
- `ch5-war-clock` part 4 had the same shape (event start in one visit, a deadline day pass in the next, one mark): split too.
- Every mistake becomes a check: scenariolint rule `kingdom-visit-loads` (`kingdom-loads at-most N` over more than N kingdom
  visits that change the kingdom; a visit followed by the host's game over sends no save and is not counted, so the
  deadline-ladder family stays as it is). 4 selftest cases.

Checks: `python3 -I tools/scenariolint/lint.py` 560 files, 0 findings; `--selftest` 48 cases, 0 wrong;
`tools/preflight/run.sh --static --changed` ok; `tools/preflight/run.sh /mnt/project-files/gamelibs --changed` 3 scenarios,
0 findings. Whole suite: see the pull request.

Rerun on the PC: jaethal-news-day (then jaethal-news-day-4), ch5-war-clock. Bring back "from the kingdom screens" and
"Loading the host" lines of the joined copies.
