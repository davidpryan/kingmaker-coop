## 2026-12-10 — State hash: m_TurnOnTime and empty PersistentModifierList are not compared (verify round 1, H3)

- What failed: `reports` (q930002, step 158) `statehash-expect-same`, party round 2, two units differed and still did
  on recheck: Amiri's rage `ActivatableAbilities.m_Facts[...].m_TurnOnTime` host ts:714 here ts:708, and Ekundayo's
  `ModifiableValueSkill[8]/[9].PersistentModifierList` host `[]` here `null`.
- IL (2.1.7b, Assembly-CSharp from the project's gamelibs, read by reflection): `ActivatableAbility.m_TurnOnTime` is
  written by `set_IsOn` (and `Stop`) with that copy's game time; its only reader is `OnTurnOn`, which orders the unit's
  toggles of one group to switch the oldest off. The joined copy takes the host's on/off (Togglesync) up to a second
  later, so the time is per-copy, like `State.DeathTime`. Not a sync gap: on/off (`IsOn`) is still compared.
- IL: `ModifiableValue.get_PersistentModifierList` is null while `m_ModifierList` has no key and `[]` once a key was
  added and emptied; the setter reads null as empty (`EmptyIfNull`). Same state either way.
- Change: `StateHashRules.Default()` drops `m_TurnOnTime` and reads `PersistentModifierList: null` as `[]` (new
  `NullIsEmpty` rule set, kept by `Clone`). Test `StateHashTest.RunQ930` (failed before: no such rule).
- Tests: full suite (`tools/test-quiet.sh`): 9577 ok, 0 failed, 249 suites. Not yet seen in a game run: rerun `reports`.
