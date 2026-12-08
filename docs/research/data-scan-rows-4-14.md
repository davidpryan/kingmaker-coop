# Game data scan, rows 4 to 14: what was done and what was read (2026-12-07)

Follow-up to [`docs/risks/game-data-scan.md`](../risks/game-data-scan.md) rows 4 onward (rows 1 to 3, script zones,
cutscenes and map-object clicks, are worked elsewhere) and to the code items of
[`docs/risks/walkthrough-late.md`](../risks/walkthrough-late.md) (dungeon floor seed, Lantern King clones). Tags as in
`docs/game/README.md`: **[IL]** read in the 2.1.7b `Assembly-CSharp.dll`, **[code]** the mod's source, **[guess]**.
**Nothing here has run in the game.** Every new switch is tested against the fake game only and compiled against the
2.1.7b assemblies (cloud build, `coretypes: ok`).

## Code changes (each behind its own switch, on by default)

| Row | Switch | What it does |
|---|---|---|
| 4, late items | `pairclosest` | Script-made and spell-made units are paired host-to-local by the globally closest pairs first (`src/Pairing.cs`), not one host unit at a time. With five identical clones in a ring (the Lantern King fight) the old rule could take a near neighbour and push the last clone to a far match or none. Used by `scriptunits` (`ScriptMatch`) and the summon pairing. |
| 4 | `poolsync` | The host sends, with its script-made units, the summon pools each one joined (`SummonPool.Register`); the joined copy registers its paired unit in the same pools, so later `SummonPoolUnits` / `FirstUnitFromSummonPool` lists act on the same members. Scenario `pool-wave`. |
| 5 | `npccheck` | The state check lists, report-only (`info.` keys, never a reload), non-party units out of the game (`HideUnit`) and units whose faction differs from their blueprint's (`SwitchToEnemy` / `SwitchFaction`) on both copies. Bot `npc-print`. A first look before deciding to copy these. |
| 11 | `itemtrig` | `ItemTrigger` (fires on items added or removed) is skipped on a joined copy; the host sends its firing on the `healthtrig` decision channel, and the joined copy runs the trigger's list once, at the host's moment. Before this the mod's own inventory corrections could fire it again, or at a different time. |
| 8 | `savebuffhost` (extended) | `ContextActionSkillCheck` (11 uses, Success / Failure lists) counts as a random pick, so the buffs it applies on a joined copy are left to the host as in `ContextActionRandomize`. `Demoralize` (8 uses; rolls its own `RuleSkillCheck` and adds Shaken / Frightened with `UnitHelper.AddBuff`, outside any buff action [IL]) is skipped whole on a joined copy for a target whose buffs the corrections carry. |

## Read, no code change

- **Row 9, story travel [IL].** None of the unnamed actions loads an area: `TranslocatePlayer` and
  `CommandTeleportParty` move within the current area (corrected by position snapshots); `GlobalMapTeleportLast` moves
  the world-map pawn and adds `GameTime += SkipHours`; `AreaEntranceChange` only sets location data;
  `CommandMoveOnGlobalMap` calls `ForceGoToMapPosition`; `CommandStartSpecialEncounter` calls `StartEncounter` and
  `SpawnEncounterPawn` (the encounter's load goes through the normal travel path); `ShowMultiMap` raises a UI event. So
  `scripttravel` needs no new entries. Open: the `SkipHours` of `GlobalMapTeleportLast` on the joined copy is left to
  `clock` [guess].
- **Row 14 and late item 1, dungeon floor seed [IL].** `PlayerDungeonState.m_Seed` and `AvailableBoons` are
  `[JsonProperty]`, so they are in the save. `DungeonStageInitializer.HandleAreaLoaded` runs `Initialize` (loot, DCs,
  secret doors, shrines, chests and traps from `UnityEngine.Random`) only when `StageArea != CurrentlyLoadedArea`, that
  is the first load of a stage. Entering and going deeper wait for the host's save (`scripttravel`), so the joined copy
  loads an already-initialised stage and does not roll its own [IL + code; not run]. What remains: the death handler
  of `UnitPartEndlessDungeon` (`AddItemsToVendors` with `Random.value`, the boss portal) runs on the joined copy through
  the death correction; vendor stock and the portal may then differ until the next save. A scenario needs a DLC save.
- **Late item, Lantern King clones [code].** Party units are keyed by unique id, so duplicate names are only a risk for
  the pairing of script-made units by position; `pairclosest` covers that.
- **Row 6, buff damage triggers.** No change: their actions run on the host and come back as HP and party/combat buffs.
  A resource or counter-buff on a non-party unit is not carried. Scenario `onhit-proc` not written.
- **Row 13, local-only triggers.** `PlayerOpenItemDescriptionFirstTimeTrigger` and `UIEventTrigger` have one use each;
  their lists cannot be read without type trees. Left as is.
- **Rows 7, 10, 12, 15 to 18** belong to the kingdom, party, camp/time and dialogue work or need no change.
