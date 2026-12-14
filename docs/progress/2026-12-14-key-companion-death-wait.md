## 2026-12-14 — key-companion-death: wait for the kill and the revive to take

Nightly 2026-12-13 (main 11944100), chunk q70d844631012: `key-companion-death` failed at `H revive 1` with "Valerie is
not down", 6 s after `H down {fallen} final`. The steps before that passed, including `expect-same life`: both copies
agreed, but the step does not say whether she was dead. The game decides the kill in its life tick, which does not run
while paused (docs/game/README.md, Life). raise-after-death failed the same way on 2026-12-08, and was fixed by unpausing
and waiting for `life ... expect Dead`. key-companion-death never got that fix. A scenario fault, most likely; whether the
game was paused here is not known (no copy logs came back).
Changed: unpause around the kill and the revive, and `retry 20 H` / `retry 10 C life {fallen} expect Dead|Conscious`
before each comparison. Checks added: scenariolint `revive-unchecked` (3 selftest cases; only this scenario was
found) and triage `revive-not-down`.
If the rerun fails at `retry 20 H life {fallen} expect Dead`, the kill itself does not take on the host: its answer gives
the life state and whether she is dead for good. Bring that back.
Ran: scenariolint, triage selftest, preflight --static and the full preflight with gamelibs (0 findings), suite (see the PR).
