## 2026-12-15 — ch5-dominate-owned: the joined player's move on a dominated member is cancelled by design ("may-cancel")

Nightly 2026-12-15 (main a7d7d9ee, q3f531f0b1017): `C move {victim} 2 0 -> fail: Valerie ordered to 21.7,23.3; but the order was
cancelled on this copy (cancelled here: the host decides this)`, step 264 [ch5-dominate-owned:28]. The step before it,
`H last-order {victim} expect control lost`, passed: the host's game controls the dominated member.

Who may order a dominated owned member: nobody's player. Its owner row stays C1's (owner-is), but while the host's game holds
control (DominatePersonBuff: the unit is not directly controllable) the host's AI acts and a joined copy's order is cancelled
there (the session's "host decides" verdict, switches orderhost/orderorigin). That is the scenario's own "Passing" text ("C1's own
move is refused or cancelled"). Scenario fault: the step lacked `may-cancel` (TestBot.OrderCheck fails a cancelled move since
the 2026-12-08 audit). Not a sync bug.

- Scenario: `C move {victim} 2 0 may-cancel` while dominated; the move after buff-drop stays strict.
- Check: scenariolint `control-lost-order` (a C move/attack of a member after `H last-order <x> expect control lost` and before
  its buff-drop, without may-cancel); 2 selftest cases; it flags ch5-dominate-owned:49 only.
- Open: the run's 11 skips start with "Valerie has no buff named like 'Dominate'" although buff-apply adds it permanent
  (AddBuff with no duration); whether the buff ended by itself on the host is not known from the chunk.

Ran: scenariolint 560 files 0 findings, selftest 0 wrong; whole suite (line in the PR). No game code changed. Not run in the game.
PC rerun: ch5-dominate-owned. Bring back both `C move {victim}` lines, both `C last-order {victim}` lines and every
`buff-list {victim} Dominate` / `buff-drop` line.
