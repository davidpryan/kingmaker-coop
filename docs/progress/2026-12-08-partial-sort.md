## 2026-12-08 — Partial risk rows sorted, run list made (docs only)

The 101 Partial rows of `docs/risks/COVERAGE.md` are sorted by what is missing in `docs/risks/partial-sort.md`
(mechanical first pass over the Note column: 20 only a run, 72 a scenario detail or bot action, 7 fixture or unknown, 2 a hook).
`docs/risks/partial-run-list.md` lists the 93 scenarios those rows name that have not passed in a PC game run, grouped by
the save they need, in `scenarios:` form for the PC thread. Results read: 45 scenarios in `local/autotest*/result-*.txt`
(PC runs of 2026-12-07/08, build 0.9.5). Of the scenarios named by Partial rows only cutscene-steps, motion, respec,
save-load-cross and zone-edge have run clean; romance-counter-sync skipped (no started counter), pool-wave failed 2.
**No row was promoted**: none of the passing five closes its row's gap text. Rows are promoted in COVERAGE.md PRs once
the run list comes back. Docs only; no code changed, no tests run.
