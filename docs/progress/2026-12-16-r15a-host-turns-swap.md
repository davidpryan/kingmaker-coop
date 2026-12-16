## 2026-12-16 — host-turns-swap: left out of the full suite with its reason (the other copy must host)

PC job 2026-12-16-hollow-rerun (main 02433f0c), table chunk qccc940c51013: host-turns passed (its `C turn-check` found the kept
hand-over save on the joined copy), then host-turns-swap step 1 `H turn-check -> fail: no kept hand-over save in the saves
folder; who controls whom for 3 player(s)` on the same host. Label: **SETUP-ERROR** (runner).

The scenario's own header says it needs host.txt naming the copy that was the joined player in host-turns, so that copy hosts
from the save it kept. The full suite keeps one host for a whole chunk (the bot's host election favours host.txt's copy) and
moves every save away at the start of each chunk (onepair.ps1/tablerun.ps1), so neither the same chunk nor a later one can give
it that set-up: it FAILs for sure. Fix: a `# by-hand: <reason>` header, which fullsuite's classify turns into a left-out with that
reason (as `# accounts: 2`, `Needs: ONE copy`); host-turns-swap carries it. Check: `fullsuite.py --selftest` case for the header.

Not done (needs the owner's call): a runner step that ends the bot run after host-turns, writes host.txt for the old joined
copy and starts host-turns-swap as a second run in the same game processes, so the pair runs unattended.
PC rerun: none (it is now listed under "Left out").
