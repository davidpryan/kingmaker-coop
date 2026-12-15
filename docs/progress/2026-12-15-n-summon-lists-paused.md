## 2026-12-15 — n-summon: summon lists compared paused, per dog; the first dog's end raced the looks

PC rerun 2026-12-15 (job rerun-round5, main 37390a8d, q94663c491005, table of 3): every `summon-side` passed on H, C1 and C2
for both dogs (each linked to its summoner and owned by that player on every copy), then the second `expect-same lists 1`
failed: "host 'ctl8-all8', C1 'ctl7-all7'". Read as a scenario fault (timing), not a missing summon: C1 had shown both dogs
moments before (`retry 20 C1 summon-side {a}` and `{b}` passed), and the compared word is the size of the game's own
ControllableCharacters/AllCharacters, which hold every summon, alive or dead (NOTES.md, run G). A Summon Monster I lasts one
round per caster level; the lists were looked at about 20 s after the first dog, with the game running, so the first dog was
ending (or being destroyed) on one copy before the other looked. [guess] that it was the first dog: the line holds only totals.

- Scenario: after each dog's three `summon-side` checks the host pauses (`H pause`, `wait 3`) and the lists are compared then;
  for the second dog the dog's own entry (`expect-same summon 1`: in-ctl, in-all, alive) and the state check's party print
  (`summon-counts`, summons left out: `expect-same print 1`) are compared instead of the raw totals.
- Check added: scenariolint `summon-lists-running` (an `expect-same lists` over summon-lists looks taken while the game runs
  after a summon spell; 2 selftest cases). It flags the old n-summon:47 and :50; soak-fight:50 goes into known.txt (soak only;
  a pause in its fight changes the later steps).

If the rerun still differs paused on the dog's own entry, that is a sync result (a summon missing or ended on one copy only):
bring back the three `summon-lists {b}` lines and `C* ids-stats`.
Ran: scenariolint 560 files 0 findings, selftest 0 wrong; preflight --static ok; full preflight on n-summon; whole suite (line
in the PR). Not run in the game. PC rerun: n-summon (table of 3).
