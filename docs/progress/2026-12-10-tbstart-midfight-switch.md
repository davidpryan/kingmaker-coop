## 2026-12-10 — Turn-based fight not set up on a joined copy after a mid-fight switch (verify round 2, "turns")

- Run q931x001 (round 2, scenario `turns`): after `H tb-set on` mid-fight the joined copy wrote the host's setting and
  was in turn-based combat, but its `CombatController` held no units (tb-state `order` empty, `current none`, round 0
  one millisecond after the switch); `TurnsApplyInitiative` found every unit missing for 35 s. The host's copy set up.
- Game code read (IL, 2.1.7b; notes in `src/Tbstart.cs` and `docs/game/README.md`): only `HandleCombatStart` sets a
  fight up, reached only through EventBus events that `CombatController` hears in the Default and Cutscene modes alone;
  `Enable` is a no-op once `m_Enabled` is true; the EventBus swallows a subscriber's exception into the game's own log;
  in turn-based combat Pause cannot start, so no mode change heals it. Not known which of these hit q931x001 (round 0
  right after the switch: `HandleCombatStart` did not get as far as the round; the game's own log was not kept). One
  path is certain from the IL: a party fight that starts while Pause is on top (the host's auto-pause arriving first)
  with turn-based mode on is never set up.
- Fix (`src/Tbstart.cs`, `TurnsStartTick` in `GameBridge.Turns.cs`, feature `turns`): on every copy, a turn-based
  fight with no units or not Initialized for 1 s gets the game's own `Reset(true, false)` (Enable's body), at most 3
  tries 3 s apart per fight; the line names the state before and after, or the exception with its first stack line
  (so the next run says which cause it was). A joined copy then takes the host's initiative at once.
- Tests: `tests/TbstartTest.cs` (fake controller with the game's rules, replay of q931x001's state, the Pause path,
  hold, tries, wiring); whole suite run before the commit (see the PR). Real build and `coretypes: ok` in the cloud.
  Not run in the game. Rerun: `turns` (the failure), then `spawn-turns tb-scripted tb-join tb-init-compare tb-surprise tb-surprise-round` (they touch the same set-up).
