## 2026-12-10 — PC queue: KC_ROOT is the job's checkout

First install on the PC (HOLD, check ok, task registered for the current user) found that the runner passed the owner's checkout as KC_ROOT; it was 307 commits behind main and had no tools/fullsuite helpers. KC_ROOT is now the job's own checkout; KC_LOCAL stays the owner's local/. install.ps1 registers the logon trigger for the current user (no admin). Ran: `python3 -I tools/pcqueue/pcqueue.py --selftest` ok. Not run on the PC.
