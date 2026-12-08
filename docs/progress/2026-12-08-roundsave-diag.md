## 2026-12-08 — roundsave: say why the joined copy kept its save; target far enough that a round passes

Windows run G of roundsave (after #625): the fight started, Hold Person landed, the joined copy copied the buff, but logged
no "a per-round saving throw" and `roundsave-state` said 0 skipped. The likely cause is that the party of six killed the held
kobold before a round passed; that is a guess, not shown. Changes, none run in the game:
- `roundsave-state` also says how many round saves the hook was asked about and how many were kept here, with the latest
  reason (`Roundsave.WhyKept`, game-free, tested). Asked 0 = the hook never ran (no combat round on the joined copy, or
  the target died first); kept with "did not carry this unit's buffs" = a real sync gap (widen `CoveredSeconds`).
- `roundsave.txt` spawns the target 24 m away so the party has to walk to it.
- Not touched: the "protect all" count of summons (summon thread) and the "host decision attack ... came after this copy
  rolled its own ... dropped" line (a separate question: the joined copy rolled before the host's decision arrived).
Whole suite before the commit: 6491 ok, 0 failed, after the scenario change too.
