## 2026-12-16 — load-combat-save: load a save made just before a fight (no save in a fight exists); combat-state; lint own-save-in-combat

PC job 2026-12-16-rerun-round9 (main 3f22df2b): load-combat-save passed hollow (16/0/32): `retry 60 H own-save combatplain
in-combat -> skip: the game refuses to save in combat (SaveManager.IsSaveAllowed is false)`, and 32 steps after it were skipped.

Cause (scenario fault, not a sync bug): the premise is impossible. The game refuses every save while the party is in combat
(`SaveManager.IsSaveAllowed`; `Game.SaveGame`'s SaveRoutine returns without saving then: docs/game/README.md and
`GameBridge.Travelsave.cs` notes, [IL]), so no player has a save made in a fight. docs/game/README.md also says "a save taken
just before a fight loads straight into it" [run + IL], which is the case a player really meets.

- Rework: spawn two enemies by the party (a spawned enemy does not start a fight by itself), check `combat-state out`, write
  `own-save precombat` out of combat, kill the enemies, load the save (`load-save manual name precombat`), check the joined
  copy follows (expect-with-host, instep, log line, flags), then the joined player's character attacks the loaded enemies and
  `combat-state in` must hold on both copies; the fight is ended, both copies `combat-state out` and in step; the backup and
  restore steps stay.
- New bot word `combat-state in|out` (any copy): game-free answer `src/Combatstate.cs` with `tests/CombatstateTest.cs`
  (9 checks); game part in `GameBridge.Botloadsave.cs` reads `Player.IsInCombat`, `UnitEntityData.IsInCombat`/`IsEnemy`.
- Check: scenariolint `own-save-in-combat` (any `own-save ... in-combat` can only skip; flags the old scenario; 2 selftest cases).
- Verified: the members used are ones already used elsewhere in src/Game and built against the 2.1.7b dlls (preflight's real
  build); the IsSaveAllowed refusal (the run's own skip text). Guessed: that the spawned enemies are in the manual save and come
  back with the load on both copies; that the joined player's attack starts the fight within 30 s.
- Ran: CombatstateTest 10 ok; scenariolint selftest 149 cases 0 wrong, lint 560 files 0 findings; preflight (gamelibs, real
  build) on the scenario 0 findings; whole suite (see the PR).
- PC: rerun load-combat-save. Bring back: `combat-state|own-save|load-save|loaded-save|the host's save loaded in`.
