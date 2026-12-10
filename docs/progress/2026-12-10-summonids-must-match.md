## 2026-12-10 — "summonids" must match on every copy; a joined copy links a host summon at once

From the overnight sort (n-summon and soak-fight summon-side, class b; PC q879 on main 40daf6a, tables of 3 and 4).
The evidence is the extracted log lines (`summon879-lines.md` in the project files); the q879 recordings are not in the
cloud replay corpus, so no replay was run.

What the lines show [run]: on one joined copy (C1, the caster's) every host summon "got its own id here; an alias is
still needed": the soak's dog and the bot's FirstKobold alike, while C2 made the same dog under the host's id. A
copy-wide cause, not a summon-specific one. `IdsBeforeSpawnView` gives the view the host's id unless switch
"summonids" is off (or the blueprint differs, which it did not: C2 matched). [guess, strong] That copy had "summonids"
off in its switches.txt; the PC's copies c and d were seen with other switches differing from the host's in the same
days (q15, sr878), and nothing brought a plain switch back to the host's value. With its own id and the pair lost, C1
answered "linked here no, owner 0 (summoner's 1)". 2026-12-09's `summon-pairs` change (pair grace, joined-copy sweep)
already made the link independent of the pair; it has not run on the PC yet.

Changes:
- `summonids` is marked `.MustMatch()`: a joined copy whose own file has it off takes the host's value for the session
  (audit A1, `TakeHostSwitches`), and the switch check reports it. The both-copies list check in `LoopbackTest` now
  accepts a plain switch with the mark (it required opt-ins only).
- `OnHostSummon` notes the summoner link under the host's id right after making the unit, so a joined copy has the
  link the host's table uses even before its sweep and whatever happens to the pair later.
- `SummonlinkTest.HostIds`: three copies, the second joined copy with "summonids" off; it must take the host's "on" and
  the first must be left alone. Failed 2 checks before the change, passes after.

Ran: the whole suite (`tools/test-quiet.sh`, see the commit), real build with the 2.1.7b dlls, coretypes ok. Not run in
the game. PC check: n-summon and soak-fight on a table of 3 (and 4); C1's `ids-stats` should show host summons made with
the host's id, and `summon-side` "linked here yes" on every copy.
