# 2026-12-08 Keep main green with many sessions merging

- Found: main red since #784 (TopicdriftTest: `loot.closed` declared twice, src/Topicdrift.cs and src/Loottrig.cs),
  and no run on main had finished since 12:29: `concurrency` with `cancel-in-progress: true` let every merge cancel
  the run of the one before. Merged #827 (the fix) after TopicdriftTest, LoottrigTest and the cross-file suites passed
  on it merged into current main.
- tests.yml: main runs are no longer cancelled (pull request runs still are).
- New: `.github/workflows/main-watch.yml` + `tools/main-watch.sh` open/close a `main-red` issue after each main run
  (tried with DRY_RUN=1 against this morning's failed run 48031435876; the workflow itself runs only once on main).
- New: `tools/merge-pr.sh <n>` tests a PR merged into current main (cross-file suites + changed suites of both sides,
  ~30 s) right before merging with `sha=`. Used for #827.
- docs/ci.md: "Red main" and "Merging". docs/agent-briefing.md points to the script.
