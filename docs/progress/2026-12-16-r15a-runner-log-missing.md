## 2026-12-16 — Runner: a chunk ended at boot reading a game log not made yet (coronation-stats, spellcast-variant 0/0/0)

PC job 2026-12-16-hollow-rerun (main 02433f0c): the first chunk on each pair (qccc940c51001 spellcast-variant..., qccc940c51002
coronation-stats...) ran no step. Each chunk's output is only `Select-String: ...onepair.ps1:32 ... Cannot find path
'...\logs\a-<chunk>.log' because it does not exist.` and nothing after it (no "booted" line). Label: **SETUP-ERROR** (runner).

Cause: the boot wait reads each copy's game log with `Select-String -Path ... -ErrorAction SilentlyContinue` 3 s after the
start. When the game has not made the log yet, Select-String raises a terminating error; inside `try {}` (onepair.ps1 has
try/finally) that ends the script whatever -ErrorAction says [PowerShell semantics; no pwsh in the cloud to run it]. The
error printed despite SilentlyContinue and the missing "booted" line agree with that. Both chunks were the first boot of the job.

Fix: onepair.ps1 and tablerun.ps1 test the log path (`Test-Path -LiteralPath`) before every Select-String on a game log
(the crash check after the run too: "<copy> made no log" instead of an error).
Checks added: `fullsuite.py --selftest` fails when a ps1 line runs Select-String on a game log without the test (it fails on
main's onepair.ps1); triage label `runner-log-missing` (setup) with test data `tools/triage/testdata/qtriage01-logmissing.out`.

PC rerun: coronation-stats, spellcast-variant (and the rest of their chunks: throne-queue ... zone-fight; timeskip-object ...
dlc-event-guest), with this branch's ps1 files on the PC checkout.
