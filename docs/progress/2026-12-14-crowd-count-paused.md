## 2026-12-14 — ch1-oleg-defence(-4): compare crowd counts only while paused

PC rerun 2026-12-14 (job 2026-12-14-rerun-round3, qa31ee7f21031, a table of 4): `expect-same living 1 -> host '8', C1 '7'`,
and the same for C2 and C3. The crowd-count looks were taken 10 s into a running fight: the host looks first, and each joined
copy a moment later. All three joined copies showed one fewer living unit. That fits a death on the host between its look
and theirs, which the snapshots then carried (a joined copy does not decide deaths). A timing fault in the scenario
(scenario rule 5), not a sync bug. The scenario passed on 12-13 and failed on 12-10, so timing is the likely cause. Guessed: no logs came back.

Fix: `H pause` + `wait 3` before both crowd-count comparisons, in ch1-oleg-defence-4 and in its pair ch1-oleg-defence
(the same steps). The pause stays on through trap-stats, owners and expect-instep until the scenario's own `H unpause`.
Check: scenariolint `crowd-count-running` (crowd-count + `expect-same living|hurt|dead` after an unpause/attack with no
`H pause`, in a scenario that spawns; 2 selftest cases). It finds 19 more comparisons in 11 scenarios that have passed
so far; they go in known.txt for their own changes. Triage has no label for this: a failing count could also be a
real sync fault, so it stays UNKNOWN.

Ran: whole suite (see the PR), scenariolint 0 + selftest, full preflight on both scenarios 0 findings.
PC: rerun ch1-oleg-defence-4 (table of 4) and ch1-oleg-defence.
