## 2026-12-08 — Fourth review pass over PRs 730–818

Six reviewers read the 64 PRs merged after the third pass, one area each. Findings and their status are in
`docs/reviews/2026-12-08-fourth-pass.md`: 16 fixed or already fixed, 10 left open with a reason. No high-severity
sync bug was found.

- #834: re-arm stops again on differences reloads could not cure (one reload per new host change, not three); the loot
  sweep takes only the answer to its newest ask; resends "on arrival" also go once the newcomer has loaded.
- #835: the topic-drift scan reads the bulk lane (three topics declared); savepack stops packing only for unpacking
  faults, and never asks for packed saves with `saveworker` off.
- #836: four scenarios' `expect-same state` checks that could not pass, `ids-mark`; `fixture-set kingdom-age`
  for the 24 build recipes (the kingdom clock was frozen, from the IL); nightly comparison python, desync viewer,
  release.sh, n-twins-switch cleanup.
- #843: the host says when a conversation ends; `boxspeaker` off by default until `box-speaker.txt` passes.
- The exit warning per asker was already fixed by #819.

Ran: the full suite on each PR (`tools/test-quiet.sh`: 8473, 8467, 8466, 8733 ok, 0 failed) and a real build with
`tools/build-mcs.sh` (coretypes ok). Nothing ran in the game. Next: rebuild the build-* fixtures on the PC (kingdom-age),
then run ch6-house-bosses and the three boss-form scenarios. The open rows O1–O4 are the next fixes worth doing.
