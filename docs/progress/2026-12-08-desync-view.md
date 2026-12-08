## 2026-12-08 — Desync diff viewer (tools/desync-view/)

A script that turns `diff-*.txt`, `state.txt` and playtest report bundles (folders or the host.zip / playerN.zip inside
`report-<time>-<why>/`) into one static HTML page: host against each player (any number of copies), differences grouped
by system (units, inventory, quests and flags, kingdom, area effects, zones, other), the first divergence in time marked,
and each value linked to the log lines that mention it. Report-only `info.*` values are listed last.

Run on a real report from the 2026-12-07 PC stall run (`stall-oldsycamore.zip`, one joined copy and the host's log): it
found the 2 counted differences and 17 report-only ones and linked the unit buff to its log lines. A synthetic test
(`test_desync_view.py`, 4 copies in a bundle) passes. Not run on a full playreport bundle from the game (none existed in
the cloud; PC runs write them to `local/playtest-reports`), so the state.txt path is only covered by its format.
The C# suite was not run (Python tool only, no source changed).
