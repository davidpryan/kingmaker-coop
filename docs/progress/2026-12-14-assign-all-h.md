## 2026-12-14 — "H assign all H": every table scenario starts with the host owning the party

PC rerun 2026-12-14 (round 4): ch1-end-chapter-switch-4 and ch1-oleg-defence-4 passed hollow — `pick c 3|any owned H`
found no host-owned member because the copy before them had left members with C1/C2, and the next session gave them
back (guess: the party memory, not checked). A scenario assumed the ownership the previous one left (scenario rule 1).

- `src/Ownreset.cs` (game-free, `tests/OwnresetTest.cs`): which members go back to the host and the answer text.
- Test bot: `H assign all H` hands every party member back to the host before any other step (BotTest p6).
- 37 table scenarios (`-4` and the other ones that pick or assign by owner) now start with `H assign all H`;
  soak-/fuzz- scenarios keep their own ownership set-up.
- scenariolint `owners-unknown`: a step that picks or tests by owner (`owned H|C..`, `owner-is`) with no
  `assign all H` before it is flagged (3 selftest cases). known.txt line numbers shifted by the three inserted lines.

Ran: OwnresetTest + BotTest pass; scenariolint 0 findings, selftest 105 cases 0 wrong; full suite line in the PR.
Not run in the game. PC reruns: ch1-end-chapter-switch-4, ch1-oleg-defence-4, fight-4.
