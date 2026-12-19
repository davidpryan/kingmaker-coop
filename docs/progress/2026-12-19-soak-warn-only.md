# 2026-12-19 - soak report: collection-sized frames and the game's save timing out are warnings, not red flags

The two soak jobs of 2026-12-18 (census, loadunload) ended FAIL with every step passing (803/0, 720/0) and no desync. Their red flags
were an in-play mod frame of 508-695 ms at `bridge.leave` with a collection running, and one `System.Net.WebException: ConnectFailure`
inside the game's own save routine. Owner (2026-12-19): these should only warn.

`SoakReport.Build` (src/Soak.cs) now writes `WARN` lines instead of `FLAG` for (a) a worst in-play frame above 100 ms and up to 1000 ms,
(b) a side's exceptions when every problem line of that side is the game's save reporting a WebException. Everything else stays red:
a stall above 1 s, any other exception, heap or table growth, guard trips, failed steps, early stops. `tools/soak-report.py` reads
`WARN` lines, prints them under "WARNINGS" and its exit code (the queue job's PASS/FAIL) ignores them.
Checks: SoakTest `WarnOnly` (695 ms warns; 1500 ms stays red; the save timeout warns; a NullReferenceException stays red); the old
240 ms check now expects a WARN. Whole suite in the PR. Not run in the game.
