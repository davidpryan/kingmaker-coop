## 2026-12-14 — fuzz-talk ran outside the soak; fullsuite never runs a scenario with soak placeholders

PC rerun round 4 (job 2026-12-14-rerun-round4, main 40acee6f, q31f34fd21001): `H need talker $unit -> fail: no party member
'$unit'` at fuzz-talk's first step. Runner fault, not sync, and not PR 1029's edit (it added only the end-dialog before the last
state check; the first line has always been `H need talker $unit`).

Cause: `classify` (tools/fullsuite/fullsuite.py) leaves soak-/fuzz- scenarios out ("run by the soak, not the suite"), but a
scenario named in KC_ONLY was run anyway, and a selective run (`KC_SELECT=changed`, and `--rerun-failed`) puts every scenario a
change touched into the same list. PR 1029 touched fuzz-talk, so the round-4 job ran it; `$who`, `$unit`, `$a1`.. are filled in
only by the soak (src/Soak.cs).
Fix: a soak-/fuzz- scenario whose steps hold a soak placeholder is left out even when named or selected, with the placeholders as
the reason (`soak_picks`). The soak scenarios without placeholders (soak-fight, soak-camp, ...) can still be named.
Checks: fullsuite selftest `soak_picks` case; triage label `soak-placeholder` (setup), ahead of `fixture-missing-member` which
used to take this line.

Ran: fullsuite --selftest (0 failed), triage selftest; whole suite (see the PR). Not run in the game.
Rerun on the PC: nothing (fuzz-talk belongs to the soak's random play: `docs/soak.md`).
