# 2026-12-16 — merge of the hollow-pass fixes (PRs 1085-1096)

Integration of the twelve PRs that make the 65 hollow scenarios from PC job 2026-12-16-hollow68 run every step.
Conflicts were in tools/scenariolint (lint.py, README.md, known.txt) and tools/datacheck (check.py, selftest.py, README.md);
each side's rules were kept. Changes made here:
- host-turns and host-turns-swap: PR 1088 made them tables of 3 (each joined copy has its own key), PR 1096 added
  `# accounts: 2`, which leaves them out of every run; the accounts line is dropped so the table-of-3 run happens.
- ch5-irovetti-revive: PR 1095 shifted its lines, so its known.txt exemptions went stale; instead of re-exempting,
  the scenario now pauses before each mid-state/crowd-count comparison and waits for a state check after fixture-set.
  Stale known.txt entries for it and for cutscene/cutscene-steps (rewritten by PR 1092) are removed.
Tests: see the merge PR.
