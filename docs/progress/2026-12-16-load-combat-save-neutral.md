## 2026-12-16 — load-combat-save: spawn the units neutral, save, load, turn one hostile; lint save-after-enemy-spawn

PC job 2026-12-16-rerun-round10b (main b891e99f): load-combat-save failed at step 13 `H combat-state out -> the party is in
combat in OlegsTradingPost, 2 living enemies in combat here`, then `own-save precombat -> the game cannot be saved now (in
combat True)` and the load steps skipped (no manual save). The two enemies spawned 6 and 8 m from the party started the
fight as soon as the game ran, so the "save just before a fight" premise of the 2026-12-16 rework never held.

Cause: scenario fault (not a sync bug). Rework:
- `spawn enemy ... neutral hp 300` twice (the game's test enemy on the neutral side: no fight, the save is allowed), `wait 5`,
  `combat-state out`, `own-save precombat`, `cleanup fight` kills them, `load-save manual name precombat`.
- After the load and the joined copy's follow checks: `H mid-side enemy` turns the last spawned unit (back from the save)
  hostile, as a script's SwitchFaction does; `expect-instep 30`; `retry 20 C attack {mine}` (the joined copy must see the
  loaded unit as an enemy), then `combat-state in` on both copies; the rest as before.
- Check: scenariolint `save-after-enemy-spawn` (an `own-save` after an enemy-side spawn with no `cleanup` between; flags the
  old scenario; 3 selftest cases).
- Verified: words and members already built against 2.1.7b (preflight real build); the fight starting at once (the run).
  Guessed: that the loaded unit keeps its UniqueId so `mid-side` finds it after the load (a SKIP there would mean not); that
  the side change reaches the joined copy within 20 s (sidesend); that the fight starts within 30 s.
- Ran: scenariolint selftest 158 cases 0 wrong, lint 560 files 0 findings; preflight (gamelibs) 0 findings; whole suite (PR).
- PC: rerun load-combat-save. Bring back: `combat-state|own-save|load-save|loaded-save|mid-side|ordered to attack|the host's save loaded in|side`.
