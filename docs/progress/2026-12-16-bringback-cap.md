## 2026-12-16 — pcqueue bring-back: cap per pattern per file, 3000 in all

Round 9's `bring-back.txt` (job 2026-12-16-rerun-round9) was cut at 60 lines per file and 600 in all, so a chatty pattern
in one copy's log hid the other patterns' lines and later files never made it in. `Runner.collect` in
`tools/pcqueue/pcqueue.py` now keeps up to 40 lines per pattern per file (`BRING_BACK_PER_PATTERN`) and 3000 lines in all
(`BRING_BACK_TOTAL`). A line that matches several patterns counts for each. New selftest case: a file with 100 lines of
one pattern and one late line of another keeps exactly 40 of the first and the late line (fails on the old code).

Ran: `python3 -I tools/pcqueue/pcqueue.py --selftest` ok; whole suite (see the PR).

**The PC runner does not update itself:** it runs from `D:\kingmaker-coop\local\pcqueue\tools-checkout`, so this change
reaches the PC only after that checkout is pulled to a main that has it (`git -C <that folder> pull`) and the runner is
restarted. Until then bring-back keeps the old caps.
