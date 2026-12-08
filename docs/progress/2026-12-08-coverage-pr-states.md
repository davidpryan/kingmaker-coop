## 2026-12-08 — COVERAGE.md: PR-state column refreshed

The "PR state" column of `docs/risks/COVERAGE.md` named PRs 603-626 as open; all of them except none-left-open are now merged (checked with the GitHub API), so
"open #N" became "merged #N" (rows that still name an unmerged PR keep it, with the merged ones marked). Statuses (partial, in-progress, ...) were not
re-audited. Also merged: PR 630 (scenario `cutscene-buff`, rows "25 Timed buffs" and "Addendum 25"). PR 634 (candle-puzzle, edge-split, portal-oneway, quest-order, size-change, tb-scripted, ...) was still open when this was written.
Tests: docs only, nothing run.
