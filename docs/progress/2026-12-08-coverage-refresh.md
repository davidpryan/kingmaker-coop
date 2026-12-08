## 2026-12-08 — risk coverage table refreshed (docs only)

`docs/risks/COVERAGE.md` (PR 627) re-checked row by row against main and the open PRs: 606-626, 628, 629, 637, 640 merged;
630-636, 638, 639, 641-658 open. Statuses are now Covered, In progress, Partial, Uncovered, Not coverable; the
run column is taken from `runs/runD`, `runE`, `runF` (none of the scenarios of PRs 606-658 has run in the game; no
result for them is in docs/progress/ or HANDOFF.md yet). 22 rows added from the blueprint scans of PR 654 and PR 657.
Counts and the Uncovered list are at the top of the file. Statuses were assigned partly by rule (the audit's In progress
rows whose PR merged became Partial) and by reading PR file lists, not by running anything; a Partial row's note still
lists its gaps. No code changed, no tests run (docs only). Written on the PR 627 branch because 627 had not merged.
