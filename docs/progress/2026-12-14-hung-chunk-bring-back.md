## 2026-12-14 — hung chunks: their output is brought back, triage lists them

Nightly 2026-12-13 (main 11944100): ch2-audience-stuck (q70d844631016, 7/1/0) and n-drop-kingdom (q70d844631040, 12/1/0)
were HUNG-OR-CRASHED in done.tsv, but the results had no `chunks/<chunk>.out` for either, and triage did not list them
(it reads only chunks/*.out). Cause: `pcqueue.py collect` kept a chunk's .out only when its text said FAIL/HUNG; a hung
chunk is judged by the runner from the missing result, so its .out carries no such word.
Fixed: `collect_chunks` also keeps the .out of every chunk done.tsv marks other than PASS/SKIPPED, and writes
`<chunk>.missing` when there is none; triage adds a `hung-chunk` row for each HUNG-OR-CRASHED done.tsv line whose chunk
has no .out (selftests for both).
Both hung scenarios do a joined copy's drop/rejoin while the host is in the kingdom screens (`C rejoin 5` after
`kingdom-event start`; `C1 soak-drop` / `C2 rejoin 25` after `kingdom-enter`); both hung before too (ch2-audience-stuck
b2p002, q20261210002; n-drop-kingdom qb2844ee01001). Not decided without the copies' logs: bring back the host's and the
rejoining copy's coop-*.log of those two chunks (last 300 lines each).
Ran: pcqueue selftest ok, triage selftest ok, suite (see the PR).
