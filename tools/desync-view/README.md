# Desync diff viewer

Turns the mod's mismatch output into one static HTML page: host against each player, side by side.

```
python3 tools/desync-view/desync_view.py [-o report.html] PATH [PATH ...]
```

PATH is a `diff-*.txt`, a `state.txt`, a `.zip` (host.zip, player1.zip ...), or a folder (searched recursively,
so a whole `report-<time>-<why>` bundle or `D:\kingmaker-coop\local\playtest-reports` works; `*.log` files are read as logs).
No game, no dependencies beyond Python 3. Test: `python3 -I tools/desync-view/test_desync_view.py`.

The page shows
- the **first divergence in time** (the earliest report) and the differing value with the oldest log mention;
- differences **grouped by system**: units, inventory, quests and flags, kingdom, area effects, zones, other;
  a column per copy (host, player 1, 2, 3 ...), red where it differs from the host; report-only (`info.*`) values last;
- **log links**: each value links to the log lines that mention it (or its unit), and the logs are listed below with those lines marked.

Grouping is by key name (`SYSTEMS` at the top of the script); add a pattern there when a new key family appears.
