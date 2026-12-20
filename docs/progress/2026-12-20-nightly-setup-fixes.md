# 2026-12-20 - nightly failures read in the cloud: three set-up faults fixed, the two hung chunks did not come back

Nightlies 2026-12-18, -19 and -20 (workflow nightly-submit works; the PC runner took all three). PC was reachable (runner status 12:51Z).
- **attack-agree, kingdom-coronation** (HUNG on the 12-18 nightly: one frozen game, one copy closed): both PASS on the 12-19 nightly (main 31f9523c).
  The chunk output kept no log (recordings stayed on the PC), so the cause is unknown; not reproduced. Not fixed: if one hangs again,
  queue it alone with `--bring-back "Co-op: stall watch"` and the minidump line before anything else.
- **dialog-gated-answer** (FAIL on all three nightlies, triage SETUP-ERROR member-in-reserve): `pick gone any owned H not-main` took member 1,
  the same Valerie as `{hosts}`, so the second `H talk {hosts}` found her dismissed. `gone` is now `2|3|any ...`.
- **lantern-curse-rolls** (FAIL since 12-19): "only 4 attacks paired (want 5)", yet 4 of 4 agreed, differs 0. The number of attacks in 40 s is random
  (scenario rule: never assert a random outcome as certain); the check is now `expect-agree 3`.
- **ch5-bard-defection-4** (FAIL 12-20, SETUP-ERROR spawned-target-dead): the party killed the fresh enemy before `C1 attack`; the header already
  said that is not a failure, the bot said fail. `attack` takes `if-any` (ok when no living enemy is left); the scenario's ten attack lines use it.
- **attack-wait** (FAIL 12-20, passed 12-14): "1 host result came after this copy rolled its own", 15 swings held under lag. Not read yet.
- Checks that would have caught these: triage already labels member-in-reserve and spawned-target-dead; no new lint (a pick-collision rule needs
  the member lists the bot sees only in the game).

Ran: scenariolint 0 findings; preflight --changed (3 scenarios) ok; real build `coretypes: ok`; whole suite in the PR. Not run in the game.
