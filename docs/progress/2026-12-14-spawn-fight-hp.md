## 2026-12-14 — spawn-fight: the party killed the spawned enemy before the joined player's attack (hp 300)

PC rerun 2026-12-14 (job 2026-12-14-rerun-round3, qa31ee7f21008): `C attack {mine} -> fail: no living enemy within 120 m of
Vyleen`. The kobold is spawned 8 m from the party, then the scenario waits and unpauses (up to about 45 s with the two
spawn-check retries) before the attack. The party's own AI fights it. It passed on 12-09 because of timing. A set-up fault
(scenario rule 2), not a sync bug: the same class as roundsave/savebuff (PR 993), for an attack order this time.

Fix: `H spawn enemy near {mine} dist 8 hp 300`. The spawn's hp raise also reaches the joined copies (`hpraise`,
GameBridge.Botspawn). `kill-enemy` is a forced kill (`GameHelper.KillUnit`, ForceKill), so the later steps are unchanged.
Not `area-immortal`: its cheat buff clears every damage bundle, and the clog steps want the host's damage numbers.
Checks: scenariolint `attack-unprotected` (a `C attack` after `H spawn enemy` and a wait/unpause, with no `area-immortal`
and no `hp` of 100 or more; 2 selftest cases). 12 more scenarios have the same latent gap; each passed in its last run, and
raising hp would change their fights, so they are listed in known.txt for their own changes. The triage label
`spawned-target-dead` now also matches this answer.

Ran: whole suite (see the PR), scenariolint 0 + selftest, triage selftest, full preflight on spawn-fight 0 findings.
PC: rerun spawn-fight.
