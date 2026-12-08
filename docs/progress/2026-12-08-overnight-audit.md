## 2026-12-08 — Overnight audit: architecture, performance at four players, robustness, tests

Five read-only audits of `main` at `6729366` (architecture, performance and network volume at four players, robustness,
four-player edge cases beyond N-PLAYER.md section 8, tests and bot). Ranked summary in
`docs/reviews/2026-12-08-overnight-audit.md` (37 items, each with benefit, risk, effort and timing, plus four owner
decisions); full findings with `file:line` in `docs/reviews/audit-2026-12-08/`. Highest: a join or resync save goes to
every joined copy (F1), must-match switches only warn (A1), the switch list is cut at 400 characters silently (A2), a
failed request is acknowledged as done (R1), one bad unit stops a whole snapshot (R4). Docs only; no code changed in this
entry. Nothing here has run in the game.

Second round (same day): fixed F1 (join saves to the joiners only), A1 (host's must-match switches win, switch
`hostswitches`), R4 (per-unit catch in snapshots), A3 (`hostturns.*` topics, wiring check 4b), F9 (held-order cap per
player), F7 (one camp fire at a time), T8 (`autotest/slow.txt`), F3 (copies on one account kept apart). Details in
section 7 of the audit page. Not run in the game.
