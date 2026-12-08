## 2026-12-08 — the joined copy takes the host's alignment (switch `alignsync`)

Game run on 2026-12-08, scenario `align-shift`: the host's main character was shifted to ChaoticEvil by the game's own
`UnitAlignment.Shift`, and the joined copy stayed TrueNeutral for the whole wait. The mod did not carry alignment over at
all, and alignment decides which conversation answers exist and which quests open.

- New switch `alignsync` (both copies, on by default, `.MustMatch()`), rule `src/Alignsync.cs`, game part
  `src/Game/GameBridge.Alignsync.cs`, built like `weather`: once a second the host sends its main character's
  `UnitAlignment.Vector` (topic `alignsync`, x and y with 5 decimals) when it changes, when someone joins and every 20 s.
  A joined copy whose vector differs by more than 0.0001 writes the host's vector. Nothing is sent or written with the
  switch off. Wired into GameBridge's tick, message dispatch and bot actions; `alignsync` is in Blackbox's status topics.
- How the vector is written (IL of Assembly-CSharp 2.1.7b): the property's private setter (`set_Vector` only writes the
  backing field; a reflection lookup `AlignVectorSetter`, owned by `alignsync` in the hook list), then the public
  `UpdateValue()` (only sets `m_Value` from the vector, raises nothing). `Shift` is not used, because its `OnChanged` raises
  `IAlignmentShiftHandler` (`GentlePersuasionConditioning` gives reward or punishment buffs) and adds a history record.
  `Set(Alignment)` is not used either, because it snaps the vector to the alignment's own point and clears the history. When the named alignment
  changed, the joined copy raises `IAlignmentChangeHandler.HandleAlignmentChange(unit, new, previous)` itself. Its
  listeners only recompute what follows from the current value (`ForbidSpellbookOnAlignmentDeviation`,
  `AddFeatureOnAlignment`) plus the log line.
- Bot action `alignsync [expect-host]`. Scenario `align-shift` now names `alignsync` in `# features:`, and after each
  shift it runs `retry 10 C alignsync expect-host` before the existing `align-print` / `expect-same align` comparison.
- Guessed, not run in the game: that `Player.MainCharacter` is the same character on both copies, and that raising the
  change notice outside `OnChanged` is harmless. Only the main character is synced; companions keep their own
  (fixed) alignment.

Checks: `tools/build-mcs.sh` against the 2.1.7b libraries (COOP_SKIP_REGEN=1), ending with `coretypes: ok`.
`tools/regen.sh` ran afterwards: the hook list gained the `UnitAlignment::Vector` lookup, and 81 of 81 lookups match.
Suites `Alignsync Bot Hookcheck Wiring Switches Blackbox Joincheck Orderorigin` passed with 0 failed
(`COOP_TEST_PORT_OFFSET=9300 tools/test-quiet.sh ...`). The whole suite was not run. The switch has never run in the game.

Also in this PR: `artisan-tier` skips 5 kingdom days instead of 30 and waits twice for the joined copy (PC run on PR 712: joined copy's story state far behind after 30 days; not run since).
