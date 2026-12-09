## 2026-12-09 — Summon fix seen on the PC; soak-fight runs on any table; new 3-copy scenario n-summon

PC on main 1ff2dec (with PR 874), table of 3: summon-owner 26/0, summon-party 29/0, pet-growth 58/0 ("Kobold Sentinel ...
controllable yes, summoner seen yes, linked here yes, owner 2 (summoner's 2)"; "Dog ... follows Ekundayo's player now (pet,
controllable yes)"). soak-fight on a pair after "H assign 0 C": 33/0 (8 skipped, the C2 part): the game's Summon Monster I
dog "controllable no, summoner seen yes, linked here yes, owner 1 (summoner's 1)" on the host and C1. [run]
soak-fight on the table of 3 skipped 34 steps: it needed a preamble to have given C1 a member. It now gives a member to C1
(and, after a "C2" line that skips the rest on a pair, one to C2) itself and gives them back at the end.
New tests/scenarios/n-summon.txt (players: 3): C1's and C2's characters each cast Summon Monster I; summon-side on all three
copies for both dogs, lists the same. Ran: the whole suite (see the commit). Not yet run in the game.
