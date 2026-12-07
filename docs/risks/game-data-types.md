# Every game type the content uses (generated)

Made by `tools/game-data-scan/report.py` from a scan of the 2.1.7b test copy; do not edit by hand. Read `docs/risks/game-data-scan.md` first: it ranks these and says what the columns mean.

Columns: **library** = instances in the blueprint library (sharedassets1.assets), **scenes** = instances inside area scenes, **scene files** = how many scene files hold one, **mod** = times the type's short name appears in `src/` (0 means no code names it; it is still subject to the general corrections), **calls** = what the type's own code calls (random, rule, travel, units, ui, time, kingdom, items, xp, save), from its IL.

## GameAction (218 types, 61805 instances)

| type | library | scenes | scene files | mod | calls |
|---|---:|---:|---:|---:|---|
| `Designers.EventConditionActionSystem.Actions.Conditional` | 7808 | 180 | 47 | 3 |  |
| `Designers.EventConditionActionSystem.Actions.HideMapObject` | 4413 | 165 | 21 | 3 |  |
| `Designers.EventConditionActionSystem.Actions.UnlockFlag` | 3750 | 127 | 30 | 1 |  |
| `Designers.EventConditionActionSystem.Actions.PlayCutscene` | 3050 | 225 | 73 | 6 |  |
| `Designers.EventConditionActionSystem.Actions.ShowBarkShared` | 3125 | 55 | 16 | 0 | ui |
| `Designers.EventConditionActionSystem.Actions.TrapCastSpell` | 2945 | 0 | 0 | 4 | rule |
| `Designers.EventConditionActionSystem.Actions.SetObjectiveStatus` | 2417 | 12 | 9 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ShowBark` | 1459 | 334 | 36 | 0 | ui |
| `Designers.EventConditionActionSystem.Actions.IncrementFlagValue` | 1779 | 13 | 4 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.SummonPoolUnits` | 1544 | 11 | 9 | 1 | units |
| `Kingdom.Actions.KingdomActionStartEvent` | 1430 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.Spawn` | 1146 | 13 | 7 | 13 | units |
| `Designers.EventConditionActionSystem.Actions.UnitLookAt` | 1151 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.GiveObjective` | 1129 | 12 | 10 | 5 |  |
| `Designers.EventConditionActionSystem.Actions.HideUnit` | 1097 | 6 | 6 | 1 |  |
| `Designers.EventConditionActionSystem.Actions.AttachBuff` | 916 | 183 | 54 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.TranslocateUnit` | 1009 | 0 | 0 | 1 |  |
| `Designers.EventConditionActionSystem.Actions.PartyUnits` | 967 | 7 | 5 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.StartCombat` | 937 | 17 | 14 | 8 |  |
| `Designers.EventConditionActionSystem.Actions.SwitchToEnemy` | 879 | 23 | 11 | 6 |  |
| `Designers.EventConditionActionSystem.Actions.Destroy` | 848 | 3 | 2 | 9 | ui |
| `Designers.EventConditionActionSystem.Actions.TeleportParty` | 719 | 33 | 13 | 19 | travel |
| `Kingdom.Actions.KingdomActionModifyStats` | 659 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.SpawnFx` | 588 | 54 | 20 | 2 | units |
| `Designers.EventConditionActionSystem.Actions.StopCutscene` | 611 | 14 | 8 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.LockFlag` | 601 | 12 | 2 | 0 |  |
| `Kingdom.Actions.KingdomActionGiveLoot` | 516 | 0 | 0 | 0 | kingdom,items |
| `Designers.EventConditionActionSystem.Actions.DetachBuff` | 463 | 8 | 2 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ItemGive` | 454 | 15 | 5 | 2 | units,items |
| `Kingdom.Actions.KingdomActionResolveEvent` | 450 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.Kill` | 413 | 5 | 5 | 1 | xp |
| `Designers.EventConditionActionSystem.Actions.RandomAction` | 290 | 93 | 35 | 15 | random |
| `Designers.EventConditionActionSystem.Actions.RunActionHolder` | 323 | 53 | 5 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.RomanceIncrease` | 370 | 0 | 0 | 0 | ui |
| `Designers.EventConditionActionSystem.Actions.ScriptZoneDeactivate` | 363 | 1 | 1 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.GainExp` | 341 | 11 | 5 | 0 | xp |
| `Designers.EventConditionActionSystem.Actions.Play2DSound` | 338 | 1 | 1 | 2 |  |
| `Designers.EventConditionActionSystem.Actions.StartDialog` | 316 | 12 | 10 | 3 |  |
| `Kingdom.Actions.KingdomActionAddBuff` | 300 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.SwitchToNeutral` | 275 | 18 | 10 | 0 |  |
| `Kingdom.Actions.KingdomActionRemoveEvent` | 290 | 0 | 0 | 1 | kingdom |
| `Designers.EventConditionActionSystem.Actions.SwitchFaction` | 257 | 23 | 17 | 2 |  |
| `Designers.EventConditionActionSystem.Actions.OpenDoor` | 246 | 22 | 4 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ItemRemove` | 256 | 1 | 1 | 0 | items |
| `Kingdom.Actions.KingdomActionSetPossibleLeader` | 243 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.Summon` | 234 | 0 | 0 | 9 | units |
| `Designers.EventConditionActionSystem.Actions.DisableMapObjectInteraction` | 185 | 42 | 9 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.PlayCustomMusic` | 219 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.FinishCutsceneCommand` | 211 | 2 | 2 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.StopCustomMusic` | 210 | 0 | 0 | 0 |  |
| `Kingdom.Actions.KingdomActionModifyUnrest` | 203 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.FadeOutAndDestroy` | 192 | 3 | 2 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.AddFact` | 189 | 2 | 2 | 3 |  |
| `Designers.EventConditionActionSystem.Actions.UnlockLocation` | 177 | 1 | 1 | 0 | travel |
| `Designers.EventConditionActionSystem.Actions.ScriptZoneActivate` | 149 | 2 | 2 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.RomanceLock` | 150 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ToggleObjectFx` | 139 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.Recruit` | 128 | 5 | 1 | 28 | units,xp |
| `Designers.EventConditionActionSystem.Actions.RomanceDecrease` | 120 | 0 | 0 | 0 | ui |
| `Designers.EventConditionActionSystem.Actions.RemoveFact` | 117 | 0 | 0 | 2 |  |
| `Designers.EventConditionActionSystem.Actions.DisableInteraction` | 100 | 16 | 5 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ReloadMechanic` | 107 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.LocalMapSetDirty` | 104 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.DealDamage` | 90 | 10 | 3 | 0 | rule |
| `Designers.EventConditionActionSystem.Actions.UnlockCompanionStory` | 98 | 0 | 0 | 0 |  |
| `Kingdom.Actions.KingdomActionRemoveBuff` | 97 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.AddUnitToSummonPool` | 95 | 0 | 0 | 0 | units |
| `Achievements.ActionAchievementUnlock` | 92 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.Unrecruit` | 92 | 0 | 0 | 12 | units,ui |
| `Designers.EventConditionActionSystem.Actions.ChangeUnitName` | 81 | 6 | 4 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.RunCommand` | 85 | 0 | 0 | 2 |  |
| `Designers.EventConditionActionSystem.Actions.RomanceSetMaximum` | 77 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ShowTutorial` | 76 | 1 | 1 | 0 | ui |
| `Designers.EventConditionActionSystem.Actions.SwitchBrain` | 76 | 1 | 1 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.Play3DSound` | 74 | 0 | 0 | 2 | units |
| `Designers.EventConditionActionSystem.Actions.RomanceSetMinimum` | 74 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.LevelUpUnit` | 73 | 0 | 0 | 0 | xp |
| `Designers.EventConditionActionSystem.Actions.EnableMapObjectInteraction` | 55 | 15 | 2 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.StartTrade` | 67 | 2 | 2 | 6 |  |
| `Designers.EventConditionActionSystem.Actions.MarkUnitEssential` | 67 | 0 | 0 | 0 |  |
| `Kingdom.Actions.KingdomActionGetArtisanGiftWithCertainTier` | 67 | 0 | 0 | 0 | kingdom,items |
| `Designers.EventConditionActionSystem.Actions.CameraToPosition` | 66 | 0 | 0 | 0 | ui |
| `Designers.EventConditionActionSystem.Actions.EvaluatedTrapCastSpell` | 63 | 2 | 1 | 3 | rule |
| `Designers.EventConditionActionSystem.Actions.DeleteUnitFromSummonPool` | 60 | 0 | 0 | 0 | units |
| `Kingdom.Actions.KingdomActionImproveStat` | 55 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.PlayAnimationOneShot` | 53 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.TimeSkip` | 50 | 2 | 2 | 10 | time |
| `Designers.EventConditionActionSystem.Actions.ItemGiveToUnit` | 49 | 2 | 1 | 2 | items |
| `Kingdom.Actions.KingdomActionModifyLeaderBonus` | 51 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.FakePartyRest` | 50 | 0 | 0 | 3 |  |
| `Designers.EventConditionActionSystem.Actions.ItemRemoveFromUnit` | 48 | 0 | 0 | 0 | items |
| `Designers.EventConditionActionSystem.Actions.HideFogOfWar` | 47 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.DamageParty` | 18 | 28 | 11 | 0 | rule |
| `Kingdom.Actions.KingdomActionRequestArtisanGift` | 46 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.AttackCommand` | 45 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ShowInFogOfWar` | 42 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.InterruptAllActions` | 41 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.RemoveAmbush` | 40 | 1 | 1 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.MarkAreaFinished` | 38 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.CloseDoor` | 36 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.TranslocatePlayer` | 35 | 0 | 0 | 0 | ui |
| `Kingdom.Actions.KingdomActionModifyEventDC` | 35 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.ItemAddVendorTable` | 24 | 10 | 1 | 2 |  |
| `Designers.EventConditionActionSystem.Actions.HealDamage` | 33 | 0 | 0 | 0 | rule |
| `Kingdom.Actions.KingdomActionAddFreeBuilding` | 29 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.AddCampingEncounter` | 27 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.RemoveCampingEncounter` | 27 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.OpenDoorEvaluated` | 26 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.UnequipAllItems` | 26 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.AddFatigue` | 24 | 1 | 1 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.RecruitInactive` | 25 | 0 | 0 | 6 | units,xp |
| `Kingdom.Actions.KingdomActionGetArtisanGift` | 25 | 0 | 0 | 0 | kingdom,items |
| `Designers.EventConditionActionSystem.Actions.ItemGiveToLoot` | 24 | 0 | 0 | 0 | items |
| `Designers.TempMapCode.VordakaiTomb.SoulEaterMakePersonalEnemy` | 23 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.MarkLocationClosed` | 22 | 0 | 0 | 0 | travel |
| `Designers.EventConditionActionSystem.Actions.AddItemsToVendor` | 21 | 0 | 0 | 2 | items |
| `Designers.EventConditionActionSystem.Actions.DoNotGiveExperienceOnDeath` | 21 | 0 | 0 | 0 | xp |
| `Designers.EventConditionActionSystem.Actions.MakeServiceCaster` | 17 | 4 | 4 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.SummonUnitCopy` | 21 | 0 | 0 | 5 | units,ui |
| `Kingdom.Actions.KingdomActionUnlockArtisan` | 19 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.SplitUnitGroup` | 18 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.UnlockMapEdge` | 18 | 0 | 0 | 0 | travel |
| `Designers.TempMapCode.Capital.CapitalExit` | 18 | 0 | 0 | 4 | travel |
| `Kingdom.Actions.KingdomActionImproveSettlement` | 18 | 0 | 0 | 1 | kingdom |
| `Designers.EventConditionActionSystem.Actions.GlobalMapTeleport` | 17 | 0 | 0 | 2 | travel |
| `Designers.EventConditionActionSystem.Actions.MeleeAttack` | 17 | 0 | 0 | 0 | rule |
| `Designers.EventConditionActionSystem.Actions.PartyUseAbility` | 17 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.RiseDead` | 16 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.GameOver` | 15 | 0 | 0 | 49 |  |
| `Designers.EventConditionActionSystem.Actions.HealCrippled` | 15 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.HideWeapons` | 15 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.MarkLocationExplored` | 15 | 0 | 0 | 0 | travel |
| `Designers.EventConditionActionSystem.Actions.SetPortrait` | 15 | 0 | 0 | 3 |  |
| `Designers.EventConditionActionSystem.Actions.ToggleObjectMusic` | 15 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.CameraToPlayer` | 14 | 0 | 0 | 0 | ui |
| `Designers.EventConditionActionSystem.Actions.UnmarkAnswersSelected` | 14 | 0 | 0 | 0 |  |
| `Kingdom.Actions.KingdomActionAddBPRandom` | 14 | 0 | 0 | 0 | random,kingdom |
| `Designers.EventConditionActionSystem.Actions.PartyMembersSwapAttachedAndDetached` | 12 | 1 | 1 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.PartyMembersAttach` | 12 | 0 | 0 | 0 |  |
| `Dungeon.Actions.ActionIncreaseDungeonStage` | 12 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ItemRestoreVendorValue` | 10 | 1 | 1 | 0 | items |
| `Designers.EventConditionActionSystem.Actions.MakeItemNonRemovable` | 11 | 0 | 0 | 1 | items |
| `Designers.EventConditionActionSystem.Actions.PartyMembersDetachEvaluated` | 9 | 1 | 1 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.RollSkillCheck` | 10 | 0 | 0 | 12 | random,rule |
| `Designers.EventConditionActionSystem.Actions.SwitchDualCompanion` | 10 | 0 | 0 | 0 |  |
| `Kingdom.Actions.KingdomActionPullRankupChangesIntoDialog` | 10 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.CreaturesAround` | 9 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.SwitchChapter` | 9 | 0 | 0 | 7 |  |
| `Kingdom.Actions.KingdomActionSetRegionalIncome` | 9 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.AddPremiumReward` | 8 | 0 | 0 | 3 | items |
| `Designers.EventConditionActionSystem.Actions.SellCollectibleItems` | 8 | 0 | 0 | 0 | items |
| `Kingdom.Actions.KingdomActionConquerRegion` | 8 | 0 | 0 | 0 | kingdom |
| `Kingdom.Actions.KingdomActionFillSettlement` | 8 | 0 | 0 | 1 | kingdom |
| `Designers.EventConditionActionSystem.Actions.CreateCustomCompanion` | 7 | 0 | 0 | 14 | items,xp |
| `Designers.EventConditionActionSystem.Actions.GlobalMapTeleportLast` | 7 | 0 | 0 | 0 | travel |
| `Designers.EventConditionActionSystem.Actions.HideEntityView` | 7 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ItemUnequip` | 7 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ShowPartySelection` | 6 | 1 | 1 | 5 |  |
| `Designers.EventConditionActionSystem.Actions.SpotMapObject` | 6 | 1 | 1 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.SwitchRoaming` | 7 | 0 | 0 | 0 |  |
| `Achievements.ActionAchievementIncrementCounter` | 6 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.LinkDualCompanions` | 6 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.RollPartySkillCheck` | 6 | 0 | 0 | 13 | random,rule |
| `Designers.EventConditionActionSystem.Actions.SetDeviceState` | 6 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.SetVendorPriceModifier` | 3 | 3 | 3 | 1 |  |
| `Designers.EventConditionActionSystem.Actions.EnterKingdomArea` | 1 | 4 | 1 | 18 | ui,kingdom |
| `Designers.EventConditionActionSystem.Actions.ItemRemoveFromLoot` | 2 | 3 | 1 | 0 | items |
| `Designers.EventConditionActionSystem.Actions.PartyMembersDetach` | 5 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ResetLocationPerceptionCheck` | 5 | 0 | 0 | 0 | travel |
| `Designers.EventConditionActionSystem.Actions.ShowExCompanion` | 5 | 0 | 0 | 2 |  |
| `Designers.EventConditionActionSystem.Actions.ActionChangeAlignment` | 4 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.AddObjectiveStartTime` | 4 | 0 | 0 | 2 |  |
| `Designers.EventConditionActionSystem.Actions.AreaEntranceChange` | 4 | 0 | 0 | 0 | travel |
| `Designers.EventConditionActionSystem.Actions.HealParty` | 4 | 0 | 0 | 0 | rule |
| `Designers.EventConditionActionSystem.Actions.MakeAutoSave` | 3 | 1 | 1 | 7 | save |
| `Designers.EventConditionActionSystem.Actions.ReplaceFeatureInProgression` | 4 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.RespecCompanion` | 4 | 0 | 0 | 3 | time,items |
| `Designers.EventConditionActionSystem.Actions.SetUnitFreeformData` | 4 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ShowMessageBox` | 4 | 0 | 0 | 16 | ui |
| `Designers.EventConditionActionSystem.Actions.ShowMultiMap` | 4 | 0 | 0 | 0 | travel |
| `Designers.EventConditionActionSystem.Actions.AnimatorSetIntVariable` | 3 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.RelockInteraction` | 3 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.SpotUnit` | 2 | 1 | 1 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.UnlinkDualCompanions` | 3 | 0 | 0 | 0 |  |
| `Kingdom.Actions.KingdomActionModifyClaims` | 3 | 0 | 0 | 0 | kingdom |
| `Kingdom.Actions.KingdomActionModifyMapSpeedBySetting` | 3 | 0 | 0 | 0 | travel,kingdom |
| `Kingdom.Actions.KingdomActionSetAlignment` | 3 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.ControlCompanionList` | 2 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ItemSetCharges` | 2 | 0 | 0 | 1 | items |
| `Designers.EventConditionActionSystem.Actions.RemoveDuplicateItems` | 2 | 0 | 0 | 0 | items |
| `Designers.EventConditionActionSystem.Actions.StatusEffect` | 2 | 0 | 0 | 0 |  |
| `Dungeon.Actions.ActionSetDungeonStage` | 2 | 0 | 0 | 0 |  |
| `Kingdom.Actions.KingdomActionFoundKingdom` | 1 | 1 | 1 | 1 | kingdom |
| `Kingdom.Actions.KingdomActionModifyRE` | 2 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Actions.AdvanceUnitLevel` | 1 | 0 | 0 | 0 | xp |
| `Designers.EventConditionActionSystem.Actions.AlignmentSelector` | 1 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.AttachBuffDiceFormula` | 1 | 0 | 0 | 0 | random,rule |
| `Designers.EventConditionActionSystem.Actions.ClearBlood` | 1 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.DebugLog` | 1 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ItemRemoveVendorItemsByCheck` | 1 | 0 | 0 | 0 | items |
| `Designers.EventConditionActionSystem.Actions.MakePet` | 1 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.MarkAreasFinishedAll` | 1 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.OpenLootContainer` | 0 | 1 | 1 | 1 |  |
| `Designers.EventConditionActionSystem.Actions.SetStartDate` | 1 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ShowDialogBox` | 1 | 0 | 0 | 10 | ui |
| `Designers.EventConditionActionSystem.Actions.ShowEndlessStatistic` | 1 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Actions.ShowUIWarning` | 1 | 0 | 0 | 0 |  |
| `Designers.TempMapCode.ShowWinScreen` | 1 | 0 | 0 | 0 | ui |
| `Dungeon.Actions.ActionEnterToDungeon` | 1 | 0 | 0 | 3 |  |
| `Dungeon.Actions.ActionGoDeeperIntoDungeon` | 1 | 0 | 0 | 3 | travel,xp |
| `Kingdom.Actions.KingdomActionArtisanRequestHelp` | 1 | 0 | 0 | 0 | kingdom |
| `Kingdom.Actions.KingdomActionDisable` | 1 | 0 | 0 | 0 | kingdom |
| `Kingdom.Actions.KingdomActionMakeRoll` | 1 | 0 | 0 | 0 | rule,kingdom |
| `Kingdom.Actions.KingdomActionModifyBuildTime` | 1 | 0 | 0 | 0 | kingdom |
| `Kingdom.Actions.KingdomActionModifyMapSpeed` | 1 | 0 | 0 | 0 | travel,kingdom |
| `Kingdom.Actions.KingdomActionModifyRankTime` | 1 | 0 | 0 | 0 | kingdom |
| `Kingdom.Actions.KingdomActionModifyStatRandom` | 1 | 0 | 0 | 0 | random,kingdom |
| `Kingdom.Actions.KingdomActionRestartEvent` | 1 | 0 | 0 | 0 | kingdom |

## ContextAction (65 types, 6293 instances)

| type | library | scenes | scene files | mod | calls |
|---|---:|---:|---:|---:|---|
| `UnitLogic.Mechanics.Actions.ContextActionApplyBuff` | 2175 | 0 | 0 | 7 |  |
| `UnitLogic.Mechanics.Actions.ContextActionDealDamage` | 1010 | 0 | 0 | 1 |  |
| `UnitLogic.Mechanics.Actions.ContextActionConditionalSaved` | 632 | 0 | 0 | 11 |  |
| `UnitLogic.Mechanics.Actions.ContextActionSavingThrow` | 562 | 0 | 0 | 1 |  |
| `UnitLogic.Mechanics.Actions.ContextActionRemoveBuff` | 418 | 0 | 0 | 7 |  |
| `UnitLogic.Mechanics.Actions.ContextActionSpawnMonster` | 193 | 0 | 0 | 8 | units |
| `UnitLogic.Mechanics.Actions.ContextActionRemoveSelf` | 152 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionSpawnFx` | 152 | 0 | 0 | 0 | units |
| `UnitLogic.Mechanics.Actions.ContextActionRemoveBuffsByDescriptor` | 117 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionDispelMagic` | 104 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionSpawnAreaEffect` | 84 | 0 | 0 | 4 | units |
| `UnitLogic.Mechanics.Actions.ContextActionCastSpell` | 83 | 0 | 0 | 0 | rule |
| `UnitLogic.Mechanics.Actions.ContextActionHealTarget` | 69 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionRemoveBuffSingleStack` | 55 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionChangeSharedValue` | 47 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionKillTarget` | 41 | 0 | 0 | 10 |  |
| `UnitLogic.Mechanics.Actions.ContextActionRandomize` | 40 | 0 | 0 | 5 | random |
| `UnitLogic.Mechanics.Actions.ContextActionAddFeature` | 27 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionHealStatDamage` | 26 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionClearSummonPool` | 24 | 0 | 0 | 0 | units |
| `UnitLogic.Mechanics.Actions.ContextActionOnContextCaster` | 24 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionCombatManeuver` | 22 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionEnchantWornItem` | 22 | 0 | 0 | 1 |  |
| `UnitLogic.Buffs.Actions.BuffActionAddStatBonus` | 18 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionSwarmTarget` | 16 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionReduceBuffDuration` | 12 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionBreakFree` | 11 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionDealWeaponDamage` | 11 | 0 | 0 | 0 | rule |
| `UnitLogic.Mechanics.Actions.ContextActionSkillCheck` | 11 | 0 | 0 | 0 | random |
| `UnitLogic.Mechanics.Actions.ContextActionKnockdownTarget` | 10 | 0 | 0 | 5 |  |
| `UnitLogic.Mechanics.Actions.ContextActionHealEnergyDrain` | 9 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionResurrect` | 9 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionOnSwarmTargets` | 8 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionProvokeAttackOfOpportunity` | 8 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.Demoralize` | 8 | 0 | 0 | 0 | random |
| `UnitLogic.Mechanics.Actions.ContextActionMeleeAttack` | 6 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionOnRandomTargetsAround` | 6 | 0 | 0 | 3 |  |
| `UnitLogic.Mechanics.Actions.ContextActionShowBark` | 6 | 0 | 0 | 0 | ui |
| `UnitLogic.Mechanics.Actions.ContextActionWeaponEnchantPool` | 6 | 0 | 0 | 1 |  |
| `UnitLogic.Mechanics.Actions.ContextActionOnRandomAreaTarget` | 5 | 0 | 0 | 3 |  |
| `UnitLogic.Mechanics.Actions.ContextActionSelectByValue` | 5 | 0 | 0 | 0 |  |
| `Assets.UnitLogic.Mechanics.Actions.ContextActionPlaySound` | 4 | 0 | 0 | 0 |  |
| `Assets.UnitLogic.Mechanics.Actions.ContextActionSwarmAttack` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionBreathOfLife` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionPartyMembers` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionProjectileFx` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionGrapple` | 3 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionRemoveDeathDoor` | 3 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.MagicFang` | 3 | 0 | 0 | 1 |  |
| `UnitLogic.Mechanics.Actions.ContextActionCombatManeuverCustom` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionGiveExperience` | 2 | 0 | 0 | 0 | xp |
| `UnitLogic.Mechanics.Actions.ContextActionHideInPlainSight` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionSpawnUnlinkedMonster` | 2 | 0 | 0 | 4 | units |
| `Assets.UnitLogic.Mechanics.Actions.ContextActionResetAlignment` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.Actions.ContextActionAcceptBurn` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.Actions.ContextActionHealBurn` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionBatteringBlast` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionDropItems` | 1 | 0 | 0 | 1 |  |
| `UnitLogic.Mechanics.Actions.ContextActionProvokeAttackFromCaster` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionSwallowWhole` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionUnsummon` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextActionsOnPet` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.ContextSpendResource` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Actions.SwordlordAdaptiveTacticsAdd` | 1 | 0 | 0 | 0 | random |
| `UnitLogic.Mechanics.Actions.SwordlordAdaptiveTacticsClear` | 1 | 0 | 0 | 0 |  |

## CutsceneCommand (40 types, 23167 instances)

| type | library | scenes | scene files | mod | calls |
|---|---:|---:|---:|---:|---|
| `AreaLogic.Cutscenes.Commands.CommandDelay` | 6120 | 0 | 0 | 4 | random |
| `AreaLogic.Cutscenes.CommandAction` | 4830 | 0 | 0 | 1 |  |
| `AreaLogic.Cutscenes.Commands.CommandMoveUnit` | 2591 | 0 | 0 | 2 |  |
| `AreaLogic.Cutscenes.Commands.CommandUnitPlayCutsceneAnimation` | 2222 | 0 | 0 | 1 | random |
| `AreaLogic.Cutscenes.Commands.CommandBark` | 1442 | 0 | 0 | 1 | ui |
| `AreaLogic.Cutscenes.Commands.CommandUnitLookAt` | 983 | 0 | 0 | 1 |  |
| `AreaLogic.Cutscenes.Commands.CommandLockControls` | 899 | 0 | 0 | 4 |  |
| `AreaLogic.Cutscenes.Commands.CommandMoveCamera` | 637 | 0 | 0 | 1 | ui |
| `AreaLogic.Cutscenes.Commands.CommandSetCombatMode` | 483 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CommandFadeout` | 444 | 0 | 0 | 1 | ui |
| `AreaLogic.Cutscenes.Commands.CommandUnitCastSpell` | 348 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CommandAddFogOfWarRevealer` | 347 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CommandMarkUnitControlled` | 337 | 0 | 0 | 1 |  |
| `AreaLogic.Cutscenes.Commands.CommandStartDialog` | 308 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CommandCameraFollow` | 296 | 0 | 0 | 1 | ui |
| `AreaLogic.Cutscenes.Commands.CommandUnitAttack` | 270 | 0 | 0 | 0 | rule |
| `AreaLogic.Cutscenes.Commands.CommandExternallyFinishable` | 112 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CommandIgnoreCombat` | 84 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CommandStopUnit` | 74 | 0 | 0 | 1 |  |
| `AreaLogic.Cutscenes.CommandActivateGate` | 73 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CommandCameraShake` | 51 | 0 | 0 | 1 | ui |
| `AreaLogic.Cutscenes.Commands.CommandEndCombat` | 50 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CommandMoveParty` | 50 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CommandMoveOnGlobalMap` | 25 | 0 | 0 | 0 | travel |
| `AreaLogic.Cutscenes.Commands.Timeline.CommandPlayTimeline` | 21 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.CommandRecordVideo` | 14 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CommandReevaluateParameters` | 11 | 0 | 0 | 1 |  |
| `AreaLogic.Cutscenes.Commands.CommandTeleportParty` | 10 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CommandInstantiatePrefab` | 7 | 0 | 0 | 0 | units |
| `AreaLogic.Cutscenes.Commands.CommandPlayAnimationSequence` | 6 | 0 | 0 | 1 |  |
| `AreaLogic.Cutscenes.Commands.CommandSkipTime` | 6 | 0 | 0 | 0 | time |
| `AreaLogic.Cutscenes.Commands.CommandForceCampUI` | 5 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CommandCrossfadeToIdle` | 2 | 0 | 0 | 1 |  |
| `AreaLogic.Cutscenes.Commands.CommandStartSpecialEncounter` | 2 | 0 | 0 | 0 | travel,units |
| `Assets.AreaLogic.Cutscenes.Commands.CommandCustomLoadingScreen` | 2 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.CommandDefaultTeleport` | 1 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CommandAddFact` | 1 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CommandDebugLog` | 1 | 0 | 0 | 1 |  |
| `AreaLogic.Cutscenes.Commands.CommandMoveUnitInCamp` | 1 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CommandResolveRankUp` | 1 | 0 | 0 | 0 | kingdom |

## Condition (125 types, 31765 instances)

| type | library | scenes | scene files | mod | calls |
|---|---:|---:|---:|---:|---|
| `Designers.EventConditionActionSystem.Conditions.FlagUnlocked` | 7320 | 235 | 56 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.ObjectiveStatus` | 2833 | 54 | 22 | 0 |  |
| `Kingdom.Conditions.KingdomLeaderIs` | 2667 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Conditions.CueSeen` | 2420 | 29 | 9 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.QuestStatus` | 2072 | 23 | 15 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.AnswerSelected` | 1678 | 5 | 2 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.LessThan` | 1246 | 2 | 2 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.OrAndLogic` | 1182 | 7 | 3 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.CompanionInParty` | 1085 | 9 | 5 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.CheckLos` | 750 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.ItemsEnough` | 723 | 9 | 6 | 0 | items |
| `UnitLogic.Mechanics.Conditions.ContextConditionHasFact` | 648 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.IsPartyInNaturalSetting` | 624 | 0 | 0 | 0 | travel |
| `Designers.EventConditionActionSystem.Conditions.FlagInRange` | 562 | 0 | 0 | 0 |  |
| `Kingdom.Conditions.KingdomStatCheck` | 509 | 10 | 1 | 0 | kingdom |
| `Kingdom.Conditions.KingdomEventIsActive` | 469 | 8 | 1 | 0 | kingdom |
| `UnitLogic.Mechanics.Conditions.ContextConditionCasterHasFact` | 292 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.UnitIsDead` | 187 | 2 | 1 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.CheckPassed` | 178 | 0 | 0 | 5 |  |
| `Designers.EventConditionActionSystem.Conditions.UnitInScriptZone` | 163 | 2 | 1 | 0 |  |
| `Kingdom.Conditions.KingdomRegionIsConquered` | 159 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Conditions.HasFact` | 155 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionHasBuff` | 147 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.False` | 140 | 0 | 0 | 76 |  |
| `Kingdom.Conditions.KingdomProjectIsAvailable` | 119 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Conditions.IsUnitLevelLessThan` | 113 | 0 | 0 | 0 |  |
| `Kingdom.Conditions.KingdomBuffIsActive` | 100 | 0 | 0 | 0 | kingdom |
| `Kingdom.Conditions.KingdomLeaderSelectionAvailable` | 91 | 8 | 2 | 0 | kingdom |
| `Kingdom.Conditions.KingdomAlignmentIs` | 97 | 0 | 0 | 0 | kingdom |
| `UnitLogic.Mechanics.Conditions.ContextConditionIsEnemy` | 96 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.UnitIsHidden` | 90 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionHitDice` | 90 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionAlignment` | 87 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.IsInCombat` | 79 | 5 | 4 | 70 |  |
| `Designers.EventConditionActionSystem.Conditions.PcRace` | 84 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.ChangeableDynamicIsLoaded` | 83 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionCharacterClass` | 80 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.CheckFailed` | 79 | 0 | 0 | 3 |  |
| `Designers.EventConditionActionSystem.Conditions.UnitBlueprint` | 79 | 0 | 0 | 0 |  |
| `Kingdom.Conditions.KingdomArtisanState` | 74 | 4 | 2 | 0 | kingdom |
| `Kingdom.Conditions.KingdomRegionIsUpgraded` | 76 | 0 | 0 | 0 | kingdom |
| `UnitLogic.Mechanics.Conditions.ContextConditionIsAlly` | 73 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.HasBuff` | 68 | 2 | 1 | 0 |  |
| `Kingdom.Conditions.KingdomSettlementCount` | 70 | 0 | 0 | 0 | kingdom |
| `Kingdom.Conditions.KingdomDay` | 69 | 0 | 0 | 0 | kingdom |
| `UnitLogic.Mechanics.Conditions.ContextConditionTargetIsBlueprint` | 67 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.UnitEqual` | 64 | 0 | 0 | 0 |  |
| `Kingdom.Conditions.KingdomExists` | 58 | 1 | 1 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Conditions.CheckConditionsHolder` | 51 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.LocationRevealed` | 50 | 0 | 0 | 0 | travel |
| `Designers.EventConditionActionSystem.Conditions.PartyUnits` | 46 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.UnitFromSummonPool` | 46 | 0 | 0 | 0 | units |
| `Designers.EventConditionActionSystem.Conditions.CurrentChapter` | 45 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionIsMainTarget` | 44 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.UnitIsNull` | 43 | 0 | 0 | 0 |  |
| `Kingdom.Conditions.KingdomRegionHasBuilding` | 43 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Conditions.CompanionIsDead` | 41 | 1 | 1 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionHasBuffFromCaster` | 40 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.PcMale` | 39 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.IsDLCEnabled` | 37 | 0 | 0 | 0 |  |
| `Kingdom.Conditions.AutoKingdom` | 36 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Conditions.PlayerAlignmentIs` | 35 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionIsCaster` | 34 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionSharedValueHigher` | 34 | 0 | 0 | 0 |  |
| `Assets.Designers.EventConditionActionSystem.Conditions.DialogSeen` | 32 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.AlignmentCheck` | 31 | 0 | 0 | 0 |  |
| `Kingdom.Conditions.KingdomBPCheck` | 23 | 0 | 0 | 0 | kingdom |
| `Kingdom.Conditions.KingdomEventIsBeingResolved` | 23 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Conditions.PartyCanUseAbility` | 20 | 0 | 0 | 0 |  |
| `Kingdom.Conditions.KingdomStatIsMaximum` | 20 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Conditions.CurrentAreaIs` | 19 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.IsPartyMember` | 19 | 0 | 0 | 3 |  |
| `Kingdom.Conditions.KingdomUnrestCheck` | 19 | 0 | 0 | 0 | kingdom |
| `Designers.EventConditionActionSystem.Conditions.PcFemale` | 18 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionCompare` | 18 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.UnitGender` | 15 | 2 | 1 | 0 |  |
| `Kingdom.Conditions.KingdomProjectIsDone` | 17 | 0 | 0 | 0 | kingdom |
| `UnitLogic.Mechanics.Conditions.ContextConditionIsInCombat` | 17 | 0 | 0 | 0 |  |
| `Assets.Designers.EventConditionActionSystem.Conditions.BarkBanterPlayed` | 14 | 0 | 0 | 0 |  |
| `Assets.Designers.EventConditionActionSystem.Conditions.DualCompanionInactive` | 14 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.CompanionIsLost` | 13 | 1 | 1 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionStatValue` | 13 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionCompareTargetHP` | 12 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionIsPartyMember` | 11 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionAlive` | 8 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionSize` | 8 | 0 | 0 | 0 |  |
| `Assets.Code.Designers.EventConditionActionSystem.Conditions.CheckUnitSeeUnit` | 6 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.DayOfTheMonth` | 6 | 0 | 0 | 0 | time |
| `Designers.EventConditionActionSystem.Conditions.HasEnoughMoneyForCustomCompanion` | 6 | 0 | 0 | 0 | items |
| `Kingdom.Conditions.KingdomHasUpgradeableSettlement` | 6 | 0 | 0 | 0 | kingdom |
| `UnitLogic.Mechanics.Conditions.ContextConditionIsWeaponEquipped` | 6 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextSwarmHasEnemiesInInnerCircle` | 6 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionHasBuffWithDescriptor` | 5 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.AnswerListShown` | 4 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.DayTime` | 4 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.HasEnoughMoneyForRespec` | 4 | 0 | 0 | 0 | items |
| `UnitLogic.Mechanics.Conditions.ContextConditionIsUnconscious` | 4 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.DayOfTheWeek` | 3 | 0 | 0 | 0 | time |
| `Designers.EventConditionActionSystem.Conditions.IsRespecAllowed` | 3 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.UnitFreeformData` | 3 | 0 | 0 | 0 |  |
| `UnitLogic.Buffs.Conditions.BuffConditionCheckRoundNumber` | 3 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.CompanionIsUnconscious` | 2 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.RespecIsFree` | 2 | 0 | 0 | 0 |  |
| `Kingdom.Conditions.KingdomHasResolvableEvent` | 2 | 0 | 0 | 0 | kingdom |
| `Kingdom.Conditions.KingdomLeaderIsAssigned` | 2 | 0 | 0 | 0 | kingdom |
| `UnitLogic.Mechanics.Conditions.ContextConditionAlignmentDifference` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionHasUniqueBuff` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionIsFlatFooted` | 2 | 0 | 0 | 0 | rule |
| `UnitLogic.Mechanics.Conditions.ContextConditionIsShieldEquipped` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionSharedValueHitDice` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionUnconsciousAllyFarThan` | 2 | 0 | 0 | 0 |  |
| `Assets.Designers.EventConditionActionSystem.Conditions.AreaVisited` | 1 | 0 | 0 | 0 |  |
| `Assets.Designers.EventConditionActionSystem.Conditions.Paused` | 1 | 0 | 0 | 80 |  |
| `Designers.EventConditionActionSystem.Conditions.CompanionStoryUnlocked` | 1 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Conditions.IsInTurnBasedCombat` | 1 | 0 | 0 | 4 |  |
| `Designers.EventConditionActionSystem.Conditions.MonthFromList` | 1 | 0 | 0 | 0 | time |
| `Designers.EventConditionActionSystem.Conditions.SummonPoolExistsAndEmpty` | 1 | 0 | 0 | 0 | units |
| `UnitLogic.Mechanics.Conditions.ContextConditionDifficultyHigherThan` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionDistanceToTarget` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionFavoredEnemy` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionGender` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionHasTouchSpellCharge` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionIsHelpless` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionPeaceful` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Conditions.ContextConditionTargetIsArcaneCaster` | 1 | 0 | 0 | 0 |  |

## Evaluator (62 types, 61982 instances)

| type | library | scenes | scene files | mod | calls |
|---|---:|---:|---:|---:|---|
| `Designers.EventConditionActionSystem.Evaluators.UnitFromSpawner` | 14731 | 100 | 34 | 1 | units |
| `Designers.EventConditionActionSystem.Evaluators.LocatorPosition` | 5698 | 44 | 7 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.TrapTriggeringUnit` | 3952 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.CompanionInParty` | 3460 | 9 | 3 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.UnitPosition` | 3305 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.IntConstant` | 3071 | 30 | 18 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.Trap` | 2961 | 0 | 0 | 6 |  |
| `Designers.EventConditionActionSystem.Evaluators.TrapPosition` | 2673 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.PartyUnits` | 2580 | 6 | 4 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.MapObjectFromScene` | 2253 | 226 | 25 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.PlayerCharacter` | 2312 | 22 | 19 | 1 |  |
| `Designers.EventConditionActionSystem.Evaluators.TrapActorPosition` | 2303 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.SummonPoolUnit` | 2009 | 13 | 9 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.FlagValue` | 1353 | 1 | 1 | 0 |  |
| `AreaLogic.Cutscenes.NamedParameterUnit` | 1349 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.SpawnedUnit` | 924 | 298 | 87 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.FirstUnitFromSummonPool` | 806 | 0 | 0 | 0 | units |
| `Designers.EventConditionActionSystem.Evaluators.TrapTargetPointPosition` | 778 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.LocatorTransform` | 773 | 1 | 1 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.ClickedUnit` | 286 | 359 | 48 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.UnitTransform` | 439 | 13 | 10 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.ConditionalPositionEvaluator` | 338 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.DialogFirstSpeaker` | 276 | 0 | 0 | 2 |  |
| `ElementsSystem.Dialog` | 263 | 0 | 0 | 85 |  |
| `Designers.EventConditionActionSystem.Evaluators.InteractedMapObject` | 150 | 73 | 13 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.ScriptZoneUnit` | 152 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.InteractingUnit` | 92 | 45 | 11 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.MapObjectPosition` | 137 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.MastersPet` | 122 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.FactOwner` | 111 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.KingdomLeader` | 110 | 0 | 0 | 0 | kingdom |
| `AreaLogic.Cutscenes.NamedParameterPosition` | 109 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.SummonPoolUnitsCount` | 89 | 1 | 1 | 0 | units |
| `Designers.EventConditionActionSystem.Evaluators.RecruitedUnit` | 84 | 5 | 1 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.DialogActingUnit` | 78 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.LocatorReference` | 29 | 46 | 1 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.DialogCurrentSpeaker` | 69 | 0 | 0 | 1 |  |
| `Designers.EventConditionActionSystem.Evaluators.MapObjectTransform` | 40 | 21 | 5 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.PositionRelativeToUnit` | 56 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.ClosestPosition` | 52 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.NamedParameterMapObject` | 34 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.TrapActor` | 34 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.ConditionalUnitEvaluator` | 31 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.ActiveDualCompanionEvaluator` | 28 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.CreaturesAroundUnit` | 27 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.EvaluatedMapObjectTransform` | 8 | 19 | 7 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.KingdomStat` | 25 | 0 | 0 | 0 | kingdom |
| `AreaLogic.Cutscenes.NamedParameterBlueprint` | 19 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.AbilityTargetUnit` | 15 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.CurrentPartySize` | 15 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.EntityFromScene` | 7 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.NamedLocatorTransform` | 5 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.DeadUnit` | 5 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.DialogInitiator` | 5 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.UnitCurrentHP` | 5 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.PointOnLine` | 4 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.UnitCurrentHPPercent` | 3 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.ItemsCount` | 2 | 0 | 0 | 0 | items |
| `Designers.EventConditionActionSystem.Evaluators.Subtraction` | 2 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.CasterUnit` | 1 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Evaluators.CheckPassedUnit` | 1 | 0 | 0 | 0 | random |
| `Designers.EventConditionActionSystem.Evaluators.RandomPartyUnit` | 1 | 0 | 0 | 14 |  |

## Component (768 types, 44207 instances)

| type | library | scenes | scene files | mod | calls |
|---|---:|---:|---:|---:|---|
| `Blueprints.Classes.Experience.Experience` | 5527 | 0 | 0 | 31 | xp |
| `Blueprints.Classes.AddClassLevels` | 2644 | 0 | 0 | 4 | rule |
| `Blueprints.Loot.LootItemsPackFixed` | 2191 | 0 | 0 | 0 | items |
| `UnitLogic.Mechanics.Components.ContextRankConfig` | 1620 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityEffectRunAction` | 1538 | 0 | 0 | 2 |  |
| `Blueprints.Classes.Spells.SpellDescriptorComponent` | 1405 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Spells.SpellListComponent` | 1279 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddFacts` | 1238 | 0 | 0 | 11 |  |
| `UnitLogic.FactLogic.AddStatBonus` | 1104 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Spells.SpellComponent` | 1046 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddLoot` | 938 | 0 | 0 | 6 |  |
| `UnitLogic.Abilities.Components.Base.AbilitySpawnFx` | 912 | 0 | 0 | 3 | units |
| `Kingdom.Blueprints.EventFinalResults` | 707 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.ActivateTrigger` | 682 | 0 | 0 | 0 |  |
| `Blueprints.Items.Components.CopyScroll` | 585 | 0 | 0 | 3 | random,rule,items |
| `Blueprints.Classes.Prerequisites.PrerequisiteFeature` | 574 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddTags` | 563 | 0 | 0 | 0 |  |
| `UnitLogic.Interaction.DialogOnClick` | 538 | 0 | 0 | 11 |  |
| `UnitLogic.Mechanics.Components.AddFactContextActions` | 445 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityResourceLogic` | 425 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AllowDyingCondition` | 409 | 0 | 0 | 1 |  |
| `Designers.EventConditionActionSystem.ObjectiveEvents.ObjectiveStatusTrigger` | 358 | 0 | 0 | 1 |  |
| `UnitLogic.Abilities.Components.AbilityDeliverProjectile` | 304 | 0 | 0 | 2 |  |
| `Designers.Mechanics.EquipmentEnchants.AddUnitFeatureEquipment` | 295 | 0 | 0 | 0 |  |
| `Designers.TempMapCode.Ambush.BuffOnEntityCreated` | 293 | 0 | 0 | 1 |  |
| `UnitLogic.Mechanics.Components.ContextCalculateSharedValue` | 289 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AddFeatureIfHasFact` | 288 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityTargetsAround` | 280 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.SummonPoolTrigger` | 279 | 0 | 0 | 0 | units |
| `Designers.Mechanics.EquipmentEnchants.AddStatBonusEquipment` | 277 | 0 | 0 | 0 | items |
| `UnitLogic.Mechanics.Components.AddInitiatorAttackWithWeaponTrigger` | 260 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Prerequisites.PrerequisiteClassLevel` | 256 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.EvaluatedUnitCombatTrigger` | 246 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddAbilityToCharacterComponent` | 234 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddDamageResistanceEnergy` | 234 | 0 | 0 | 0 |  |
| `Blueprints.Classes.ClassLevelLimit` | 227 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.ScriptZoneTrigger` | 209 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.MobCaster` | 205 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AddAbilityResources` | 204 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AddFeatureOnClassLevel` | 203 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddContextStatBonus` | 203 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddConditionImmunity` | 202 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.ContextCalculateAbilityParamsBasedOnClass` | 185 | 0 | 0 | 0 |  |
| `Blueprints.Items.Components.EquipmentRestrictionClass` | 180 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.AbilityKineticist` | 170 | 0 | 0 | 0 |  |
| `Visual.Sound.UnitAsksComponent` | 170 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.LearnSpells` | 169 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddDamageResistancePhysical` | 166 | 0 | 0 | 0 |  |
| `UnitLogic.Buffs.Polymorph` | 164 | 0 | 0 | 0 | ui |
| `Designers.EventConditionActionSystem.Events.GenericInteractionTrigger` | 162 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddKnownSpell` | 162 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.BuffDescriptorImmunity` | 162 | 0 | 0 | 0 |  |
| `UnitLogic.ActivatableAbilities.ActivatableAbilityResourceLogic` | 161 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityExecuteActionOnCast` | 158 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddCondition` | 152 | 0 | 0 | 3 |  |
| `Blueprints.CharGen.PreloadCharacterEquipmentComponent` | 147 | 0 | 0 | 0 |  |
| `Kingdom.Settlements.BuildingComponents.BuildingAdjacencyBonus` | 146 | 0 | 0 | 0 | kingdom |
| `UnitLogic.Interaction.ActionsOnClick` | 146 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Prerequisites.PrerequisiteStatValue` | 145 | 0 | 0 | 0 |  |
| `Blueprints.PretendUnit` | 140 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.TargetCheckers.AbilityTargetHasFact` | 139 | 0 | 0 | 0 |  |
| `Kingdom.Buffs.KingdomConditionalStatChange` | 138 | 0 | 0 | 1 | kingdom |
| `UnitLogic.Abilities.Components.AbilityShowIfCasterHasFact` | 135 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Prerequisites.PrerequisiteNoFeature` | 132 | 0 | 0 | 0 |  |
| `Controllers.Rest.Special.CampingSpecialAbility` | 132 | 0 | 0 | 0 | kingdom |
| `UnitLogic.Mechanics.Components.ContextCalculateAbilityParams` | 129 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AreaEffects.AbilityAreaEffectRunAction` | 127 | 0 | 0 | 1 |  |
| `Designers.Mechanics.Buffs.BuffMovementSpeed` | 122 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponFocus` | 113 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.EvaluatedUnitDeathTrigger` | 112 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.ReplaceAsksList` | 110 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponTypeDamageBonus` | 108 | 0 | 0 | 0 |  |
| `Kingdom.Buffs.EveryDayTrigger` | 105 | 0 | 0 | 0 | kingdom |
| `UnitLogic.FactLogic.AddMechanicsFeature` | 105 | 0 | 0 | 0 |  |
| `Kingdom.Blueprints.EventAISolution` | 101 | 0 | 0 | 0 |  |
| `Kingdom.Buffs.KingdomEventModifier` | 98 | 0 | 0 | 0 | random,kingdom |
| `UnitLogic.Buffs.Components.AddAreaEffect` | 98 | 0 | 0 | 0 | units |
| `Designers.EventConditionActionSystem.Events.DeactivateTrigger` | 97 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityDeliverTouch` | 96 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.DeviceInteractionTrigger` | 93 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.UnitDeathTrigger` | 92 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.RecalculateOnStatChange` | 88 | 0 | 0 | 0 |  |
| `Blueprints.ComponentsList` | 87 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Recommendations.RecommendationNoFeatFromGroup` | 87 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ReplaceAbilitiesStat` | 86 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavingThrowBonusAgainstDescriptor` | 82 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AutoMetamagic` | 79 | 0 | 0 | 0 |  |
| `Kingdom.Buffs.EventResolutonTrigger` | 79 | 0 | 0 | 0 | kingdom |
| `Kingdom.Settlements.BuildingComponents.BuildingUpgradeBonus` | 79 | 0 | 0 | 0 | kingdom |
| `UnitLogic.Abilities.Components.AbilityVariants` | 78 | 0 | 0 | 2 |  |
| `Designers.Mechanics.Facts.ReplaceAbilityParamsWithContext` | 76 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.CombatStateTrigger` | 75 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddProficiencies` | 73 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.ItemTrigger` | 69 | 0 | 0 | 0 | items |
| `UnitLogic.FactLogic.AddEnergyVulnerability` | 68 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffStatusCondition` | 67 | 0 | 0 | 7 | rule |
| `Designers.Mechanics.Buffs.BuffPoisonStatDamage` | 66 | 0 | 0 | 0 | rule |
| `Designers.Mechanics.Facts.ReplaceSourceBone` | 66 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.SpellImmunityToSpellDescriptor` | 66 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.RemoveFeatureOnApply` | 65 | 0 | 0 | 0 |  |
| `Kingdom.Blueprints.EventRecurrence` | 64 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddSpecialSpellList` | 64 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddOutgoingPhysicalDamageProperty` | 62 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AreaEffects.AbilityAreaEffectBuff` | 61 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.ContextSetAbilityParams` | 61 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.IncreaseSpellSchoolDC` | 60 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Prerequisites.PrerequisiteClassSpellLevel` | 58 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddVendorItems` | 58 | 0 | 0 | 9 | items |
| `Designers.Mechanics.Buffs.EmptyHandWeaponOverride` | 57 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponTypeCriticalEdgeIncrease` | 57 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.AddInitiatorAttackRollTrigger` | 57 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityEffectStickyTouch` | 56 | 0 | 0 | 0 | rule |
| `UnitLogic.Abilities.Components.CasterCheckers.AbilityCasterHasFacts` | 53 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.CasterCheckers.AbilityCasterNotPolymorphed` | 53 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.IncreaseResourceAmount` | 53 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.AddTargetAttackRollTrigger` | 53 | 0 | 0 | 0 |  |
| `Designers.Mechanics.EquipmentEnchants.AddCasterLevelEquipment` | 52 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityAoERadius` | 49 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityUseOnRest` | 49 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.UnitHealthTrigger` | 48 | 0 | 0 | 7 |  |
| `Designers.Mechanics.Buffs.AddStatBonusAbilityValue` | 48 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.BindAbilitiesToClass` | 48 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.ActionPanelLogic` | 48 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Prerequisites.PrerequisiteFeaturesFromList` | 46 | 0 | 0 | 0 |  |
| `Blueprints.Loot.LootRandomItem` | 44 | 0 | 0 | 1 | random,items |
| `Blueprints.PortraitDollSettings` | 43 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.EvaluatedUnitHealthTrigger` | 43 | 0 | 0 | 6 |  |
| `Designers.Mechanics.Buffs.ResistEnergy` | 42 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.TargetCheckers.AbilityTargetHasNoFactUnless` | 39 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ReplaceCasterLevelOfAbility` | 38 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponConditionalDamageDice` | 38 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddStartingEquipment` | 38 | 0 | 0 | 0 | items |
| `UnitLogic.FactLogic.AddImmunityToCriticalHits` | 37 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponEnergyDamageDice` | 35 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddEnergyImmunity` | 35 | 0 | 0 | 0 |  |
| `UnitLogic.Buffs.Components.AddGenericStatBonus` | 34 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddAmbushBehaviour` | 34 | 0 | 0 | 1 |  |
| `Blueprints.Classes.Prerequisites.PrerequisiteAlignment` | 33 | 0 | 0 | 0 | ui |
| `Designers.Mechanics.Facts.WeaponConditionalEnhancementBonus` | 33 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.CasterCheckers.AbilityCasterHasNoFacts` | 33 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.LearnSpellList` | 33 | 0 | 0 | 0 |  |
| `Blueprints.Classes.StatsDistributionPreset` | 32 | 0 | 0 | 0 |  |
| `Kingdom.Settlements.BuildingComponents.UnlockRestriction` | 32 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddSpecialSpellListForArchetype` | 32 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Prerequisites.PrerequisiteNotProficient` | 31 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.Blindsense` | 31 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SpellLevelByClassLevel` | 30 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddImmunityToPrecisionDamage` | 30 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffAllSkillsBonus` | 29 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Recommendations.RecommendationBaseAttackPart` | 29 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffAllSavesBonus` | 28 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ACBonusAgainstAttacks` | 28 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.UniqueAreaEffect` | 28 | 0 | 0 | 0 | units |
| `Blueprints.Items.Components.CopyRecipe` | 27 | 0 | 0 | 2 | items |
| `UnitLogic.FactLogic.AddClassSkill` | 27 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Prerequisites.PrerequisiteNoClassLevel` | 26 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.DamageToMapObjectTrigger` | 26 | 0 | 0 | 11 |  |
| `Designers.Mechanics.Facts.AuraFeatureComponent` | 26 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponTypeDamageStatReplacement` | 26 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddSharedVendor` | 26 | 0 | 0 | 6 | items |
| `Designers.Mechanics.Facts.IncreaseSpellDescriptorDC` | 25 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddEnergyDamageImmunity` | 25 | 0 | 0 | 0 | rule |
| `Blueprints.Classes.Prerequisites.PrerequisiteNoArchetype` | 24 | 0 | 0 | 0 |  |
| `Blueprints.Items.Components.EquipmentRestrictionAlignment` | 24 | 0 | 0 | 0 |  |
| `Dungeon.Blueprints.Boons.BoonLogicItem` | 24 | 0 | 0 | 0 | random,items |
| `Globalmap.Blueprints.LocationRestriction` | 24 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityDeliverChain` | 24 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddSpellResistance` | 24 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.ChangeUnitSize` | 23 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AddFeatureOnAlignment` | 23 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.MetamagicRodMechanics` | 23 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.RecommendedClass` | 23 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.AddKineticistBurnModifier` | 23 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.ForbidSpellbookOnAlignmentDeviation` | 23 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.IncreaseActivatableAbilityGroupSize` | 23 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.OverrideVisionRange` | 23 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ModifyD20` | 22 | 0 | 0 | 0 | random,rule |
| `Designers.Mechanics.Facts.WeaponGroupAttackBonus` | 22 | 0 | 0 | 0 |  |
| `Kingdom.AI.SettlementAISettings` | 22 | 0 | 0 | 1 |  |
| `UnitLogic.Abilities.Components.AbilityEffectMiss` | 22 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.LockEquipmentSlot` | 22 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Prerequisites.PrerequisiteArchetypeLevel` | 21 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Spells.ChirurgeonSpell` | 21 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SpellSpecializationParametrized` | 21 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponGroupDamageBonus` | 21 | 0 | 0 | 0 |  |
| `Kingdom.Settlements.BuildingComponents.AlignmentRestriction` | 21 | 0 | 0 | 0 | kingdom |
| `UnitLogic.Abilities.Components.AbilityCustomDimensionDoor` | 21 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddStatModifier` | 21 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AdvanceArmorStats` | 20 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ManeuverBonus` | 20 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavingThrowBonusAgainstAbilityType` | 20 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddBondProperty` | 20 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddFamiliar` | 20 | 0 | 0 | 0 | travel,units |
| `Blueprints.Area.OverrideCampingAction` | 19 | 0 | 0 | 0 |  |
| `Blueprints.Items.Components.AddFactToEquipmentWielder` | 19 | 0 | 0 | 0 |  |
| `Designers.Mechanics.EquipmentEnchants.AllSavesBonusEquipment` | 19 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SpellPenetrationBonus` | 19 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Recommendations.PureRecommendation` | 19 | 0 | 0 | 0 |  |
| `Designers.TempMapCode.Capital.CapitalCompanionLogic` | 19 | 0 | 0 | 1 | units,ui,time,items |
| `Kingdom.Settlements.BuildingComponents.BuildingCountsAs` | 19 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.CasterCheckers.AbilityCasterAlignment` | 19 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddAdditionalLimb` | 19 | 0 | 0 | 0 | items |
| `UnitLogic.FactLogic.AddFavoredEnemy` | 19 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.DropLootAndDestroyOnDeactivate` | 19 | 0 | 0 | 2 |  |
| `Designers.Mechanics.Buffs.BuffAbilityRollsBonus` | 18 | 0 | 0 | 0 | random |
| `Designers.Mechanics.Facts.ACBonusAgainstFactOwner` | 18 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AddFeatureOnApply` | 18 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ConcentrationBonus` | 18 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DraconicBloodlineArcana` | 18 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Recommendations.RecommendationHasFeature` | 18 | 0 | 0 | 0 |  |
| `Dungeon.Blueprints.Boons.BoonLogicPartyBuff` | 18 | 0 | 0 | 0 | random |
| `Kingdom.Settlements.BuildingComponents.BuildingAttachedBuff` | 18 | 0 | 0 | 0 | kingdom |
| `UnitLogic.Buffs.Components.RemoveBuffIfCasterIsMissing` | 18 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddSpellImmunity` | 18 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DerivativeStatBonus` | 17 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ManeuverImmunity` | 17 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityDeliverDelay` | 17 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityDeliveredByWeapon` | 17 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityKineticBlade` | 17 | 0 | 0 | 0 |  |
| `UnitLogic.Buffs.Components.AddEffectFastHealing` | 17 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.ActivatableAbility.RestrictionCanUseKineticBlade` | 17 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.AddKineticistBlade` | 17 | 0 | 0 | 0 | units,items |
| `UnitLogic.Class.Kineticist.WeaponKineticBlade` | 17 | 0 | 0 | 1 |  |
| `Designers.Mechanics.Facts.AddCasterLevelForAbility` | 16 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ManeuverDefenceBonus` | 16 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Recommendations.RecommendationRequiresSpellbook` | 16 | 0 | 0 | 0 |  |
| `Designers.Mechanics.EquipmentEnchants.ACBonusAgainstFactOwnerEquipment` | 15 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AttackBonusAgainstFactOwner` | 15 | 0 | 0 | 0 |  |
| `DialogSystem.Blueprints.PartyBanter` | 15 | 0 | 0 | 0 |  |
| `UnitLogic.Buffs.Components.AddEffectRegeneration` | 15 | 0 | 0 | 2 | time |
| `UnitLogic.FactLogic.BuffEnchantWornItem` | 15 | 0 | 0 | 1 |  |
| `Designers.EventConditionActionSystem.Events.AreaDidLoadTrigger` | 14 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.ArmorFocus` | 14 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ManeuverTrigger` | 14 | 0 | 0 | 0 |  |
| `Kingdom.Buffs.RegionBasedPartyBuff` | 14 | 0 | 0 | 0 | kingdom |
| `UnitLogic.FactLogic.AddFactsFromCaster` | 14 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.SpontaneousSpellConversion` | 14 | 0 | 0 | 0 |  |
| `UnitLogic.Interaction.BarkOnClick` | 14 | 0 | 0 | 0 | ui |
| `Blueprints.Classes.Spells.PretendSpellLevel` | 13 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffExtraAttack` | 13 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.ResistEnergyContext` | 13 | 0 | 0 | 0 |  |
| `Designers.Mechanics.EquipmentEnchants.AddConditionImmunityEquipment` | 13 | 0 | 0 | 0 |  |
| `Designers.Mechanics.EquipmentEnchants.AddUnitFactEquipment` | 13 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavingThrowBonusAgainstSchool` | 13 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.CasterCheckers.AbilityCasterInCombat` | 13 | 0 | 0 | 0 |  |
| `UnitLogic.ActivatableAbilities.Restrictions.RestrictionHasFact` | 13 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddResurrectOnRest` | 13 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.AddAreaDamageTrigger` | 13 | 0 | 0 | 0 | time |
| `Blueprints.CharGen.PregenUnitComponent` | 12 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Prerequisites.PrerequisitePet` | 12 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Prerequisites.PrerequisiteProficiency` | 12 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Spells.CantripComponent` | 12 | 0 | 0 | 0 |  |
| `Blueprints.Loot.LootItemsPackVariable` | 12 | 0 | 0 | 0 | random,items |
| `Designers.Mechanics.Facts.CriticalConfirmationBonus` | 12 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.MetamagicOnNextSpell` | 12 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavingThrowBonusAgainstFact` | 12 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponCategoryAttackBonus` | 12 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddBuffOnApplyingSpell` | 12 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.TemporaryHitPointsFromAbilityValue` | 11 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AddBuffOnCombatStart` | 11 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AddFeatureToCompanion` | 11 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ReplaceAbilityDC` | 11 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponEnhancementBonus` | 11 | 0 | 0 | 0 |  |
| `Kingdom.Settlements.BuildingComponents.ArtisanRestriction` | 11 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityEffectRunActionOnClickedTarget` | 11 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.TargetCheckers.AbilityTargetIsPartyMember` | 11 | 0 | 0 | 0 |  |
| `UnitLogic.ActivatableAbilities.AddActivatableAbilityComponent` | 11 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddImmunityToAbilityScoreDamage` | 11 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddImmunityToEnergyDrain` | 11 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddMetamagicFeat` | 11 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddPet` | 11 | 0 | 0 | 1 | units |
| `UnitLogic.FactLogic.WeaponTraining` | 11 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Components.DestroyCutsceneOnLoad` | 10 | 0 | 0 | 0 |  |
| `Blueprints.Items.Ecnchantments.ArmorEnhancementBonus` | 10 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ACBonusAgainstWeaponType` | 10 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ArmorClassBonusAgainstAlignment` | 10 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AttackTypeAttackBonus` | 10 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DamageBonusAgainstFactOwner` | 10 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.Evasion` | 10 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavesFixerRecalculate` | 10 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavingThrowBonusAgainstAlignment` | 10 | 0 | 0 | 0 |  |
| `DialogSystem.ActingCompanion` | 10 | 0 | 0 | 0 |  |
| `Kingdom.Settlements.BuildingComponents.StatRankRestriction` | 10 | 0 | 0 | 0 | kingdom |
| `UnitLogic.Abilities.Components.AbilityDifficultyLimitDC` | 10 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.UniqueBuff` | 10 | 0 | 0 | 0 |  |
| `Blueprints.Area.AreaSettlementLink` | 9 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.SpellCastTrigger` | 9 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AddCasterLevel` | 9 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AdditionalDamageOnHit` | 9 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AttackBonusConditional` | 9 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.LearnSpellParametrized` | 9 | 0 | 0 | 0 |  |
| `Kingdom.Tasks.BuildingCostModifier` | 9 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.AddIncomingDamageTrigger` | 9 | 0 | 0 | 0 |  |
| `Blueprints.Quests.Logic.QuestObjectiveCallback` | 8 | 0 | 0 | 1 |  |
| `Designers.Mechanics.Buffs.AttackBonusAgainstTarget` | 8 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffInvisibility` | 8 | 0 | 0 | 0 |  |
| `Designers.Mechanics.EquipmentEnchants.EquipmentWeaponTypeEnhancement` | 8 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AddCalculatedWeapon` | 8 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.FlatFootedIgnore` | 8 | 0 | 0 | 0 | rule |
| `Designers.Mechanics.Recommendations.RecommendationWeaponTypeFocus` | 8 | 0 | 0 | 0 |  |
| `Designers.Mechanics.WeaponEnchants.WeaponCriticalEdgeStackable` | 8 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddConcealment` | 8 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddEquipmentEntity` | 8 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddHealTrigger` | 8 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddMagusMechanicPart` | 8 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddOppositionSchool` | 8 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.AddInitiatorSkillRollTrigger` | 8 | 0 | 0 | 0 | random |
| `UnitLogic.Mechanics.Components.AddTargetAttackWithWeaponTrigger` | 8 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Spells.IsSinMagicSpecialistSpellbook` | 7 | 0 | 0 | 0 |  |
| `Blueprints.TurnBasedModifiers.AbilityIsFullRoundInTurnBased` | 7 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.RestTrigger` | 7 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffAllSkillsBonusAbilityValue` | 7 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffSkillBonus` | 7 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.MysticTheurgeSpellbook` | 7 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.WizardEnergyAbsorption` | 7 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AddSpellbookLevel` | 7 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ArcaneArmorProficiency` | 7 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.OnSpawnBuff` | 7 | 0 | 0 | 0 | units |
| `Designers.Mechanics.Facts.RecalculateOnFactsChange` | 7 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Recommendations.RecommendationWeaponSubcategoryFocus` | 7 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AreaEffects.AbilityAreaEffectMovement` | 7 | 0 | 0 | 0 | time |
| `UnitLogic.ActivatableAbilities.Restrictions.RestrictionHasUnitCondition` | 7 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.AbilityAcceptBurnOnCast` | 7 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.AddKineticistBurnValueChangedTrigger` | 7 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddPostLoadActions` | 7 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.SpecificBuffImmunity` | 7 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.SuppressBuffs` | 7 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.AddEnergyDamageTrigger` | 7 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.DeathActions` | 7 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.Fixers.FixUnitOnPostLoad_AddNewFact` | 7 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Spells.SpellDLCRestriction` | 6 | 0 | 0 | 0 |  |
| `Blueprints.PortraitPremiumSetting` | 6 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.AddStatBonusScaled` | 6 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.DamageBonusAgainstTarget` | 6 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.FavoredTerrain` | 6 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.ProtectionFromEnergy` | 6 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.TemporaryHitPointsPerLevel` | 6 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.TemporaryHitPointsRandom` | 6 | 0 | 0 | 0 | random,rule |
| `Designers.Mechanics.EquipmentEnchants.DamageBonusAgainstFactOwnerEquipment` | 6 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AddFortification` | 6 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DungeonClassRestrictedBuff` | 6 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.PointBlankMaster` | 6 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavesFixerFactReplacer` | 6 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponParametersAttackBonus` | 6 | 0 | 0 | 0 |  |
| `Kingdom.Buffs.BuildingTrigger` | 6 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.TargetCheckers.AbilityTargetBreathOfLife` | 6 | 0 | 0 | 0 |  |
| `UnitLogic.ActivatableAbilities.Restrictions.RestrictionRangedWeapon` | 6 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddLocalMapMarker` | 6 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.ChangeSpellElementalDamage` | 6 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Prerequisites.PrerequisiteCasterTypeSpellLevel` | 5 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Prerequisites.PrerequisiteSelectionPossible` | 5 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Spells.NoSelectionIfAlreadyHasFeature` | 5 | 0 | 0 | 0 |  |
| `Blueprints.Quests.Logic.TimedObjectiveTrigger` | 5 | 0 | 0 | 3 |  |
| `Designers.Mechanics.Buffs.DamageBonusConditional` | 5 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.MysticTheurgeCombinedSpells` | 5 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.WizardAbjurationResistance` | 5 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AbilityScoreCheckBonus` | 5 | 0 | 0 | 0 | random |
| `Designers.Mechanics.Facts.DispelCasterLevelCheckBonus` | 5 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ImprovedEvasion` | 5 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.IncreaseSpellDC` | 5 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ManeuverIncreaseDuration` | 5 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavingThrowContextBonusAgainstDescriptor` | 5 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponParametersDamageBonus` | 5 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponTypeCriticalMultiplierIncrease` | 5 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Recommendations.RecommendationStatMiminum` | 5 | 0 | 0 | 0 |  |
| `Kingdom.Buffs.KingdomEventFixedBonus` | 5 | 0 | 0 | 0 | kingdom |
| `UnitLogic.Abilities.Components.AbilityCustomDimensionDoorTargets` | 5 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AreaEffects.AreaEffectPit` | 5 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.TargetCheckers.AbilityTargetHPCondition` | 5 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.TargetCheckers.AbilityTargetIsDeadCompanion` | 5 | 0 | 0 | 0 |  |
| `UnitLogic.Buffs.Components.SpecialAnimationState` | 5 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.AddKineticistAcceptBurnTrigger` | 5 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.ChangeFaction` | 5 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.DisableEquipmentSlot` | 5 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.SpellResistanceAgainstAlignment` | 5 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.Untargetable` | 5 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.AdditionalDiceOnAttack` | 5 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.AdditionalStatBonusOnAttackDamage` | 5 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.PerceptionTrigger` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.RemovedByHeal` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AddWearinessHours` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ArmorCheckPenaltyIncrease` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.BlindnessACCompensation` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.CMBBonusAgainstSize` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.CMDBonusAgainstSize` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.CannotSneakAttack` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ClassLevelsForPrerequisites` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.CriticalConfirmationACBonus` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.FactSinglify` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.IgnoreConcealment` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.MaxDexBonusIncrease` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SpellFixedDC` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponDamageAgainstAlignment` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponExtraAttack` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Recommendations.RecommendationStatComparison` | 4 | 0 | 0 | 0 |  |
| `Designers.Mechanics.WeaponEnchants.WeaponCriticalMultiplierIncrease` | 4 | 0 | 0 | 0 |  |
| `Kingdom.Buffs.LeaderAssignedTrigger` | 4 | 0 | 0 | 0 | kingdom |
| `Kingdom.Settlements.BuildingComponents.LoneSlotRestriction` | 4 | 0 | 0 | 0 |  |
| `Kingdom.Settlements.BuildingComponents.OtherBuildingRestriction` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityCustomMeleeAttack` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityDeliverAttackWithWeapon` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.CasterCheckers.AbilityCasterMainWeaponCheck` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.ActivatableAbilities.DeactivateImmediatelyIfNoAttacksThisRound` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.ActivatableAbilities.Restrictions.RestrictionUnlockableFlag` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.Buffs.Components.AddMirrorImage` | 4 | 0 | 0 | 4 |  |
| `UnitLogic.FactLogic.AddSpellLevelLimit` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddTemporaryFeat` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AttackStatReplacement` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.ForbidSpellCasting` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.SwarmAoeVulnerability` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.SwarmDamageResistance` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.AllAttacksEnhancement` | 4 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.OutcomingDamageAndHealingModifier` | 4 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Prerequisites.PrerequisiteCharacterLevel` | 3 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Prerequisites.PrerequisiteParametrizedFeature` | 3 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Prerequisites.PrerequisiteParametrizedWeaponSubcategory` | 3 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Spells.UniqueSpellComponent` | 3 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.DLC3ImportTrigger` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffParticleEffectPlay` | 3 | 0 | 0 | 0 | units |
| `Designers.Mechanics.Buffs.DamageOverTime` | 3 | 0 | 0 | 0 | rule |
| `Designers.Mechanics.Buffs.MonkNoArmorFeatureUnlock` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.SpeedBonusInArmorCategory` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.WeaponTrainingBonuses` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.EquipmentEnchants.WeaponRangeTypeAttackBonusEquipment` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ArcaneSpellFailureIncrease` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.BuffSubstitutionOnApply` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.IncreaseFeatRankByGroup` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.IncreaseSpellDescriptorCasterLevel` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.MadDogPackTactics` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.MeleeWeaponSizeChange` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.RemoveBuffOnAttack` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.RerollConcealment` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavingThrowBonusAgainstFactMultiple` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavingThrowBonusAgainstSchoolAbilityValue` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SpellFocusParametrized` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponEnergyBurst` | 3 | 0 | 0 | 0 | rule |
| `Designers.Mechanics.Facts.WeaponTypeAttackEnchant` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.WeaponEnchants.WeaponCriticalEdgeIncrease` | 3 | 0 | 0 | 0 |  |
| `Designers.Mechanics.WeaponEnchants.WeaponDamageMultiplierStatReplacement` | 3 | 0 | 0 | 0 |  |
| `Designers.TempMapCode.Ambush.Fake_TraderImmortality` | 3 | 0 | 0 | 1 |  |
| `Kingdom.Settlements.BuildingComponents.BuildingLoneSlotBonus` | 3 | 0 | 0 | 0 |  |
| `Kingdom.Settlements.BuildingComponents.TeleportationCircle` | 3 | 0 | 0 | 0 | travel |
| `UnitLogic.Abilities.Components.AbilityCustomOverrun` | 3 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityRequirementHasItemInHands` | 3 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityRestoreSpellSlot` | 3 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.TargetCheckers.AbilityTargetAlignment` | 3 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.TargetCheckers.AbilityTargetHasMeleeWeaponInPrimaryHand` | 3 | 0 | 0 | 0 |  |
| `UnitLogic.Buffs.Components.WeaponAttackTypeDamageBonus` | 3 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.ActivatableAbility.RestrictionCanGatherPower` | 3 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.AddKineticistPart` | 3 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.SetKineticistGatherPowerMode` | 3 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddNimbusDamageDivisor` | 3 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.DeflectArrows` | 3 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.DuelistParry` | 3 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Spells.AddCustomSpells` | 2 | 0 | 0 | 0 |  |
| `Blueprints.DualCompanionComponent` | 2 | 0 | 0 | 1 |  |
| `Blueprints.Items.Components.EquipmentRestrictionSpecialUnit` | 2 | 0 | 0 | 0 |  |
| `Blueprints.LockedCompanionComponent` | 2 | 0 | 0 | 1 |  |
| `Designers.EventConditionActionSystem.Events.DamageTypeTrigger` | 2 | 0 | 0 | 7 |  |
| `Designers.EventConditionActionSystem.Events.ItemInContainerTrigger` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.ACBonusAgainstTarget` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffDamageEachRound` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.CannyDefensePermanent` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.DamageWithDescriptorRecievedTrigger` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.IgnoreTargetDR` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.MonkNoArmorAndMonkWeaponFeatureUnlock` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.ShieldFocus` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.StatBonusWeaponRestriction` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.EquipmentEnchants.AttackBonusAgainstFactOwnerEquipment` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.EquipmentEnchants.MithralEnchantment` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ACBonusAgainstBuffOwner` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AddFeatureToNPC` | 2 | 0 | 0 | 0 | rule |
| `Designers.Mechanics.Facts.BuffExtraEffects` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DRAgainstRangedWithPool` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DamageGrace` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.EvasionWithTowerShield` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.FlankedAttackBonus` | 2 | 0 | 0 | 0 | rule |
| `Designers.Mechanics.Facts.FullSpeedInStealth` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.IgnoreDamageReductionOnAttack` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ImpromptuSneakAttack` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.IncreaseCasterLevel` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.KensaiPowerfulCrit` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ManeuverOnAttack` | 2 | 0 | 0 | 0 | rule |
| `Designers.Mechanics.Facts.MonkReplaceAbilityDC` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.OutflankAttackBonus` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.PeacefulZone` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.PenetratingStrike` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.PowerAttackWatcher` | 2 | 0 | 0 | 0 | rule |
| `Designers.Mechanics.Facts.PreciseShotDivineHunterTarget` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.RecalculateConcealment` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.RendFeature` | 2 | 0 | 0 | 0 | rule |
| `Designers.Mechanics.Facts.ReplaceCombatManeuverStat` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ReplaceStatForPrerequisites` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavesFixerLinkCompanionsBack` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavesFixerSolveLinkedCompanionIssues` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavingSlash` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ShareFavoredEnemies` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SpendChargesOnSpellCast` | 2 | 0 | 0 | 0 | items |
| `Designers.Mechanics.Facts.ToughnessLogic` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponFocusParametrized` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponSpecializationParametrized` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Prerequisites.PrerequisiteFullStatValue` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Recommendations.RecommendationRequiresSpellbookSource` | 2 | 0 | 0 | 0 |  |
| `Designers.Mechanics.WeaponEnchants.SuppressBane` | 2 | 0 | 0 | 0 |  |
| `Designers.TempMapCode.VordakaiTomb.NPC_HealthGuard` | 2 | 0 | 0 | 0 |  |
| `Dungeon.Blueprints.Boons.BoonLogicExperience` | 2 | 0 | 0 | 0 | xp |
| `Dungeon.Blueprints.DungeonVendorItemsComponent` | 2 | 0 | 0 | 0 | random |
| `Kingdom.Blueprints.ExclusiveProjects` | 2 | 0 | 0 | 0 | ui,kingdom |
| `Kingdom.Buffs.KingdomUnrestChangeTrigger` | 2 | 0 | 0 | 1 |  |
| `Kingdom.Buffs.SettlementTrigger` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityCustomCharge` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityRequirementHasCondition` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AreaEffects.AbilityAreaEffectSpecialBehaviour` | 2 | 0 | 0 | 0 | random,rule |
| `UnitLogic.Abilities.Components.CasterCheckers.AbilityCasterIsOnFavoredTerrain` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.CasterCheckers.AbilityCasterMainWeaponIsTwoHanded` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.TargetCheckers.AbilitySwtichDualCompanionChecker` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.TargetCheckers.AbilityTargetStatCondition` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.ActivatableAbilities.Restrictions.RestrictionKensaiWeapon` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Buffs.Components.AddCheatDamageBonus` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.AddKineticistElementalOverflow` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.Properties.KineticistBurnPropertyGetter` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddClusteredAttack` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddCumulativeDamageBonus` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddDamageResistanceForce` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddForceMove` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddImmortality` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddSkillPoint` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddSpellFailureChance` | 2 | 0 | 0 | 0 | units |
| `UnitLogic.FactLogic.CompanionImmortality` | 2 | 0 | 0 | 1 |  |
| `UnitLogic.FactLogic.FastBombs` | 2 | 0 | 0 | 0 | rule |
| `UnitLogic.FactLogic.ForbidRotation` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.IncreaseResourceAmountBySharedValue` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.IncreaseResourcesByClass` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.SetMagusFeatureActive` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.ShroudOfWater` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.SpellResistanceAgainstSpellDescriptor` | 2 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.IncreaseAttackerMissChance` | 2 | 0 | 0 | 0 |  |
| `EventDynamicCostFeast` | 1 | 0 | 0 | 0 | kingdom |
| `Blueprints.Classes.Prerequisites.PrerequisiteCasterType` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Spells.IsAlchemistSpellbook` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Spells.SkipLevelsForSpellProgression` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Items.Components.BuildPointsReplacement` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Items.Components.ConsumableEventBonusReplacement` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Items.Components.EquipmentRestrictionCannotEquip` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Items.Components.EquipmentRestrictionMainPlayer` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Items.Components.EquipmentRestrictionStat` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Items.Components.MoneyReplacement` | 1 | 0 | 0 | 0 |  |
| `Blueprints.UnitAggroFilter` | 1 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.AnyUnitDeathTrigger` | 1 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.PlayerOpenItemDescriptionFirstTimeTrigger` | 1 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.TimeOfDayChangedTrigger` | 1 | 0 | 0 | 0 |  |
| `Designers.EventConditionActionSystem.Events.UIEventTrigger` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.ACBonusAgainstCaster` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.AddAdditionalLimbIfHasFact` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.AddStatBonusIfHasFact` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.Afterbuff` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.ArmagsBladeEnrage` | 1 | 0 | 0 | 0 | rule |
| `Designers.Mechanics.Buffs.AttackBonusAgainstCaster` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffAllSkillsBonusRankDependent` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffExtraAttackWeaponSpecific` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffIncomingDamageIncrease` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffOnArmor` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffOnHealthTickingTrigger` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffSaveEachRound` | 1 | 0 | 0 | 0 | rule |
| `Designers.Mechanics.Buffs.BuffSkillLoreNatureBonus` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffSkillStealthBonus` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.BuffSleeping` | 1 | 0 | 0 | 0 | random,rule,time |
| `Designers.Mechanics.Buffs.BurstBarrier` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.DamageOnRemove` | 1 | 0 | 0 | 0 | rule |
| `Designers.Mechanics.Buffs.DifficultyStatAdvancement` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.IncreaseSpellDamageByClassLevel` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.IntenseSpells` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.LiquidateTowerShieldPenalty` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.PowerfulCharge` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.PummelingCharge` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.SaveSuccessIfBonus` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.SkillSuccessIfBonus` | 1 | 0 | 0 | 0 | random |
| `Designers.Mechanics.Buffs.TemporaryHitPointsConstitutionBased` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Buffs.TowerShieldSpecialistTotalCover` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.EquipmentEnchants.AddSpellbookEquipment` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.EquipmentEnchants.AddStatBonusEquipmentUnlessEnchant` | 1 | 0 | 0 | 0 | items |
| `Designers.Mechanics.EquipmentEnchants.EquipmentWeaponTypeDamageStatReplacement` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.EquipmentEnchants.IncreaseStatEquipment` | 1 | 0 | 0 | 0 | items |
| `Designers.Mechanics.Facts.ACBonusAgainstFactOwnerMultiple` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ACBonusAgainstSpellsWithDescriptor` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ACBonusAgainstWeaponGroup` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ACBonusAgainstWeaponSubcategory` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ACBonusUnlessFactMultiple` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AbilityFocusParametrized` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AddClassLevelToSummonDuration` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AdditionalSneakDamageOnHit` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AllSpellsParamsOverride` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AlliedSpellcaster` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ArcaneBloodlineArcana` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ArmorSpeedPenaltyRemoval` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AttackBonusAgainstFriendly` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AttackOfOpportunityAttackBonus` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AttackTypeChange` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.AttackTypeCriticalMultiplierIncrease` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.BackToBack` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.Behavior.ImpatienceCalmingPart` | 1 | 0 | 0 | 2 |  |
| `Designers.Mechanics.Facts.Behavior.ImpatienceWatcherTickingResolve` | 1 | 0 | 0 | 2 | random,rule |
| `Designers.Mechanics.Facts.BindAbilitiesToHighest` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.BodyguardACBonus` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.BrilliantEnergy` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.CompanionBoon` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ConstructHealth` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.CoordinatedDefense` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.CoordinatedManeuvers` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.CritAutoconfirmAgainstAlignment` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.CriticalConfirmationACBonusInHeavyArmor` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DRWithPool` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DamageReductionAgainstRangedWeapons` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DamageReductionAgainstSpells` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DeathOnLevelStacks` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DefaultSourceBone` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DefensiveCombatTraining` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DetachBuffOnNearMiss` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DisableRegenerationOnCriticalHit` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DispelBonusOnDescriptor` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DistanceAttackBonus` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DistanceDamageBonus` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DoNotBenefitFromConcealment` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DoubleDamageDiceOnAttack` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.DuelistPreciseStrike` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.Hardy` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.IgnoreDamageReductionOnCriticalHit` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.IgnorePartialConcealmentOnRangedAttacks` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.IgnoreSpellResistanceForSpells` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ImprovedCriticalParametrized` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.InHarmsWay` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.IncreaseAllSpellsDC` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.IncreaseSpellSchoolCasterLevel` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.IncreaseWeaponDamageByBuffStack` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.KensaiChosenWeapon` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.KensaiCriticalPerfection` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.KensaiIaijutsuFocus` | 1 | 0 | 0 | 0 | rule |
| `Designers.Mechanics.Facts.KensaiPerfectStrike` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.KensaiWeaponMastery` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ManeuverBonusFromStat` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ManeuverProvokeAttack` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.MissAgainstFactOwner` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.NeutralToPlayer` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.NewRoundTrigger` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.Opportunist` | 1 | 0 | 0 | 0 | time |
| `Designers.Mechanics.Facts.OutflankProvokeAttack` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.PetManeuverProvokeAttack` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.PointBlankMasterParametrized` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.PreciseShot` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.PreciseStrike` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.RangedWeaponSizeChange` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavesFixedRecalculateThievery` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavesFixerParamSpellSchool` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavesFixerReplaceInProgression` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavingThrowBonusAgainstAlignmentDifference` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavingThrowBonusAgainstSpecificSpells` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SavingThrowBonusUnlessFactMultiple` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ShakeItOff` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ShareFeaturesWithCompanion` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ShatterConfidence` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ShieldWall` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.ShieldedCaster` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SiezeTheMoment` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SpecificSpellDamageBonus` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.SurpriseSpells` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.Take10ForSuccess` | 1 | 0 | 0 | 0 | random |
| `Designers.Mechanics.Facts.TargetCritAutoconfirm` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.TargetCritAutoconfirmFromCaster` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.TransferDescriptorBonusToTouchAC` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.TrapPerceptionBonus` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.TwoWeaponFightingAttackPenalty` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.TwoWeaponFightingAttacks` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.TwoWeaponFightingDamagePenalty` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.UndeadHealth` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.UnwillingShield` | 1 | 0 | 0 | 0 | rule |
| `Designers.Mechanics.Facts.UnwillingShieldTarget` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponAlignment` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponBuffOnAttack` | 1 | 0 | 0 | 0 | units |
| `Designers.Mechanics.Facts.WeaponCritAutoconfirmAgainstAlignment` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponDebuffOnAttack` | 1 | 0 | 0 | 2 | rule,units |
| `Designers.Mechanics.Facts.WeaponGroupEnchant` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponMagic` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponMasterwork` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponMasteryParametrized` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponParametersCriticalEdgeIncrease` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponReality` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponSizeChange` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Facts.WeaponTypeCriticalEdgeIncreaseStackable` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Recommendations.RecommendationAccomplishedSneakAttacker` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.Recommendations.RecommendationCompanionBoon` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.WeaponEnchants.WeaponDamageStatReplacement` | 1 | 0 | 0 | 0 |  |
| `Designers.Mechanics.WeaponEnchants.WeaponOversized` | 1 | 0 | 0 | 0 |  |
| `Designers.TempMapCode.Ambush.Fake_TrollDeath` | 1 | 0 | 0 | 1 |  |
| `Designers.TempMapCode.Ambush.LifeGuard` | 1 | 0 | 0 | 1 |  |
| `Dungeon.Blueprints.Boons.BoonLogicExperienceRate` | 1 | 0 | 0 | 0 |  |
| `Globalmap.Blueprints.LocationRadiusBuff` | 1 | 0 | 0 | 0 |  |
| `Kingdom.Buffs.BirthdayTrigger` | 1 | 0 | 0 | 0 | kingdom |
| `Kingdom.Settlements.BuildingComponents.AdjacencyRestriction` | 1 | 0 | 0 | 0 |  |
| `Kingdom.Settlements.BuildingComponents.Aviary` | 1 | 0 | 0 | 0 |  |
| `Kingdom.Settlements.BuildingComponents.CaptalLevelRestriction` | 1 | 0 | 0 | 0 |  |
| `Kingdom.Settlements.BuildingComponents.DLCRestriction` | 1 | 0 | 0 | 0 |  |
| `Kingdom.Tasks.KingdomIncomePerUnrest` | 1 | 0 | 0 | 0 | kingdom |
| `UnitLogic.Abilities.Components.AbilityCustomAnimationByBuff` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityCustomCleave` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityCustomDweomerLeap` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityCustomFlashStep` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityCustomFly` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityCustomTongueGrab` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityDeliverClashingRocks` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityMagusSpellRecallCostCalculator` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilityRestoreSpontaneousSpell` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilitySillyFeed` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.AbilitySwitchDualCompanion` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.CasterCheckers.AbilityCasterHasWeaponWithRangeType` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.TargetCheckers.AbilityTargetDivineTroth` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.TargetCheckers.AbilityTargetHasCondition` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.TargetCheckers.AbilityTargetHasConditionOrBuff` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.TargetCheckers.AbilityTargetMaximumHitDice` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Components.TargetCheckers.AbilityTargetStoneToFlesh` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.ActivatableAbilities.ActivatableAbilityUnitCommand` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.ActivatableAbilities.Restrictions.RestrictionUnitConditionUnlessFact` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Buffs.Components.AddDispelMagicFailedTrigger` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Buffs.Components.NegativeLevelComponent` | 1 | 0 | 0 | 0 | random |
| `UnitLogic.Buffs.Components.ResurrectionLogic` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Buffs.Components.SummonedUnitBuff` | 1 | 0 | 0 | 1 | units |
| `UnitLogic.Class.Kineticist.Properties.BaseAttackPropertyWithFeatureList` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.Properties.CurrentMeleeWeaponDamageStatGetter` | 1 | 0 | 0 | 0 | rule |
| `UnitLogic.Class.Kineticist.Properties.CurrentWeaponCriticalMultiplierGetter` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.Properties.FightingDefensivelyACBonusProperty` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.Properties.FightingDefensivelyAttackPenaltyProperty` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Class.Kineticist.Properties.KineticistMainStatBonusPropertyGetter` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AccomplishedSneakAttacker` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddBuffInBadWeather` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddEnergyDamageDivisor` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddFallProneTrigger` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddFotification` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddIdentifyBonus` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddImmunityFirebrand` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddIncomingDamageWeaponProperty` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddIncorporealDamageDivisor` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddOffensiveActionTrigger` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddPartyEncumbrance` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddRestTrigger` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddRunwayLogic` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AddSecondaryAttacks` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.AdditionalDamageOnSneakAttack` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.Bugurt` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.ChangeVendorPrices` | 1 | 0 | 0 | 4 |  |
| `UnitLogic.FactLogic.CompleteDamageImmunity` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.DweomerLeapLogic` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.EnhancePotion` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.ForbidSpellbookOnArmorEquip` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.FreeActionSpell` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.GentlePersuasionConditioning` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.GhostCriticalAndPrecisionImmunity` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.GreaterCombatMeneuver` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.RaiseBAB` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.RemoveBuffIfPartyNotInCombat` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.ScrollSpecialization` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.UnearthlyGrace` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.FactLogic.UnholyGrace` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.AddInitiatorPartySkillRollTrigger` | 1 | 0 | 0 | 0 | random |
| `UnitLogic.Mechanics.Components.AddInitiatorSavingThrowTrigger` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.AddOutgoingDamageTrigger` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.BashingFinish` | 1 | 0 | 0 | 0 | rule |
| `UnitLogic.Mechanics.Components.FlamewardenBurningRenewal` | 1 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Components.ShieldMaster` | 1 | 0 | 0 | 0 |  |
| `Visual.HitSystem.InPowerDismemberComponent` | 1 | 0 | 0 | 0 |  |

## Blueprint (183 types, 81302 instances)

| type | library | scenes | scene files | mod | calls |
|---|---:|---:|---:|---:|---|
| `DialogSystem.Blueprints.BlueprintCue` | 20399 | 0 | 0 | 6 |  |
| `DialogSystem.Blueprints.BlueprintAnswer` | 10086 | 0 | 0 | 30 | random,rule |
| `AreaLogic.Cutscenes.Gate` | 4518 | 0 | 0 | 26 |  |
| `Blueprints.Classes.BlueprintFeature` | 3484 | 0 | 0 | 0 |  |
| `Blueprints.BlueprintUnit` | 2986 | 0 | 0 | 81 |  |
| `Blueprints.Area.BlueprintTrap` | 2982 | 0 | 0 | 5 |  |
| `Blueprints.Loot.BlueprintLoot` | 2562 | 0 | 0 | 1 |  |
| `Blueprints.BlueprintUnlockableFlag` | 2108 | 0 | 0 | 18 |  |
| `UnitLogic.Buffs.Blueprints.BlueprintBuff` | 2027 | 0 | 0 | 38 |  |
| `AreaLogic.Cutscenes.Cutscene` | 1998 | 0 | 0 | 70 |  |
| `Blueprints.Items.Weapons.BlueprintItemWeapon` | 1978 | 0 | 0 | 0 |  |
| `DialogSystem.Blueprints.BlueprintAnswersList` | 1976 | 0 | 0 | 5 |  |
| `UnitLogic.Abilities.Blueprints.BlueprintAbility` | 1722 | 0 | 0 | 45 | ui |
| `DialogSystem.Blueprints.BlueprintDialog` | 1281 | 0 | 0 | 20 |  |
| `Blueprints.Area.BlueprintAreaEnterPoint` | 1219 | 0 | 0 | 48 |  |
| `BarkBanters.BlueprintBarkBanter` | 989 | 0 | 0 | 0 | items |
| `Blueprints.Quests.BlueprintQuestObjective` | 982 | 0 | 0 | 6 |  |
| `Globalmap.Blueprints.BlueprintMapEdge` | 925 | 0 | 0 | 4 |  |
| `Blueprints.Items.Equipment.BlueprintItemEquipmentUsable` | 906 | 0 | 0 | 8 | ui |
| `Blueprints.BlueprintSummonPool` | 884 | 0 | 0 | 0 |  |
| `DialogSystem.Blueprints.BlueprintCueSequence` | 844 | 0 | 0 | 5 |  |
| `DialogSystem.Blueprints.BlueprintSequenceExit` | 843 | 0 | 0 | 2 |  |
| `Controllers.Brain.Blueprints.BlueprintAiCastSpell` | 816 | 0 | 0 | 0 |  |
| `Globalmap.Blueprints.BlueprintLocation` | 706 | 0 | 0 | 22 |  |
| `Kingdom.Blueprints.BlueprintKingdomEvent` | 681 | 0 | 0 | 0 | kingdom |
| `DialogSystem.Blueprints.BlueprintCheck` | 616 | 0 | 0 | 7 |  |
| `Blueprints.Area.BlueprintScriptZone` | 541 | 0 | 0 | 0 |  |
| `Blueprints.Area.BlueprintAreaPreset` | 535 | 0 | 0 | 0 | travel,kingdom,items,xp |
| `DialogSystem.Blueprints.BlueprintBookPage` | 527 | 0 | 0 | 4 |  |
| `Blueprints.Encyclopedia.Blocks.BlueprintEncyclopediaBlockText` | 516 | 0 | 0 | 0 |  |
| `Blueprints.Area.BlueprintArea` | 413 | 0 | 0 | 13 | kingdom |
| `Blueprints.Encyclopedia.BlueprintEncyclopediaPage` | 381 | 0 | 0 | 0 |  |
| `Blueprints.Items.Armors.BlueprintItemArmor` | 373 | 0 | 0 | 0 | items |
| `UnitLogic.ActivatableAbilities.BlueprintActivatableAbility` | 373 | 0 | 0 | 0 |  |
| `Kingdom.Blueprints.BlueprintKingdomProject` | 369 | 0 | 0 | 0 | kingdom |
| `Blueprints.Items.BlueprintItem` | 310 | 0 | 0 | 48 |  |
| `Blueprints.Items.Ecnchantments.BlueprintWeaponEnchantment` | 294 | 0 | 0 | 0 |  |
| `Blueprints.Items.Ecnchantments.BlueprintEquipmentEnchantment` | 292 | 0 | 0 | 0 |  |
| `Visual.CharacterSystem.KingmakerEquipmentEntity` | 283 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.BlueprintBrain` | 274 | 0 | 0 | 0 |  |
| `Blueprints.BlueprintPortrait` | 235 | 0 | 0 | 0 |  |
| `Globalmap.Blueprints.BlueprintRandomEncounter` | 228 | 0 | 0 | 12 |  |
| `Blueprints.Classes.BlueprintProgression` | 217 | 0 | 0 | 0 |  |
| `Kingdom.Blueprints.BlueprintKingdomBuff` | 191 | 0 | 0 | 0 |  |
| `UnitLogic.Abilities.Blueprints.BlueprintAbilityAreaEffect` | 184 | 0 | 0 | 3 | units |
| `Blueprints.BlueprintAbilityResource` | 173 | 0 | 0 | 0 |  |
| `Blueprints.Items.BlueprintItemNote` | 173 | 0 | 0 | 0 |  |
| `Visual.Sound.BlueprintUnitAsksList` | 170 | 0 | 0 | 0 |  |
| `Blueprints.BlueprintProjectile` | 169 | 0 | 0 | 1 |  |
| `Blueprints.Quests.BlueprintQuest` | 161 | 0 | 0 | 3 |  |
| `Blueprints.Classes.Selection.BlueprintFeatureSelection` | 157 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.BuffConsideration` | 144 | 0 | 0 | 0 |  |
| `Blueprints.Loot.BlueprintUnitLoot` | 142 | 0 | 0 | 1 | items |
| `Blueprints.Items.Ecnchantments.BlueprintArmorEnchantment` | 138 | 0 | 0 | 0 |  |
| `Kingdom.Settlements.BlueprintSettlementBuilding` | 134 | 0 | 0 | 1 |  |
| `Blueprints.Items.Weapons.BlueprintWeaponType` | 122 | 0 | 0 | 0 |  |
| `EntitySystem.Persistence.Versioning.BlueprintPlayerUpgrader` | 119 | 0 | 0 | 0 |  |
| `Blueprints.Area.BlueprintLogicConnector` | 107 | 0 | 0 | 0 |  |
| `Blueprints.BlueprintUnitType` | 104 | 0 | 0 | 0 |  |
| `Dungeon.Blueprints.BlueprintDungeonArea` | 104 | 0 | 0 | 0 | ui |
| `Blueprints.Tutorial.BlueprintTutorialPage` | 98 | 0 | 0 | 0 |  |
| `Blueprints.Area.BlueprintAreaPart` | 89 | 0 | 0 | 7 |  |
| `Blueprints.BlueprintFaction` | 87 | 0 | 0 | 9 |  |
| `Blueprints.Items.Equipment.BlueprintItemEquipmentHead` | 81 | 0 | 0 | 0 |  |
| `Achievements.AchievementData` | 74 | 0 | 0 | 0 |  |
| `Blueprints.Area.BlueprintAreaTransition` | 73 | 0 | 0 | 0 |  |
| `Blueprints.Facts.BlueprintUnitFact` | 69 | 0 | 0 | 7 |  |
| `Blueprints.BlueprintCompanionStory` | 67 | 0 | 0 | 3 |  |
| `Blueprints.Items.Equipment.BlueprintItemEquipmentRing` | 65 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Spells.BlueprintSpellList` | 59 | 0 | 0 | 1 |  |
| `Blueprints.Classes.BlueprintFeatureReplaceSpellbook` | 58 | 0 | 0 | 0 |  |
| `Blueprints.Items.Equipment.BlueprintItemEquipmentNeck` | 56 | 0 | 0 | 0 |  |
| `Blueprints.Items.Shields.BlueprintItemShield` | 55 | 0 | 0 | 0 | items |
| `Blueprints.Classes.BlueprintArchetype` | 51 | 0 | 0 | 0 |  |
| `Blueprints.BlueprintProjectileTrajectory` | 50 | 0 | 0 | 0 |  |
| `Dungeon.Blueprints.BlueprintDungeonBoon` | 49 | 0 | 0 | 0 |  |
| `Blueprints.Items.BlueprintItemKey` | 47 | 0 | 0 | 0 |  |
| `Kingdom.AI.SettlementBuildList` | 47 | 0 | 0 | 0 | kingdom |
| `Blueprints.BlueprintComponentList` | 44 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Selection.BlueprintParametrizedFeature` | 44 | 0 | 0 | 0 |  |
| `Kingdom.Artisans.ArtisanItemDeck` | 44 | 0 | 0 | 0 |  |
| `Blueprints.Items.BlueprintSharedVendorTable` | 43 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.BuffsAroundConsideration` | 42 | 0 | 0 | 0 |  |
| `Blueprints.Classes.BlueprintCharacterClass` | 41 | 0 | 0 | 4 |  |
| `Blueprints.Items.Equipment.BlueprintItemEquipmentBelt` | 41 | 0 | 0 | 0 |  |
| `Blueprints.Items.Equipment.BlueprintItemEquipmentShoulders` | 36 | 0 | 0 | 0 |  |
| `Blueprints.CharGen.BlueprintRaceVisualPreset` | 33 | 0 | 0 | 0 |  |
| `Kingdom.Blueprints.BlueprintKingdomDeck` | 31 | 0 | 0 | 0 |  |
| `Kingdom.Blueprints.BlueprintKingdomUpgrade` | 31 | 0 | 0 | 0 | kingdom |
| `Controllers.Brain.Blueprints.BlueprintAiAttack` | 30 | 0 | 0 | 0 |  |
| `Blueprints.Items.Equipment.BlueprintItemEquipmentGloves` | 28 | 0 | 0 | 0 |  |
| `Controllers.Rest.Cooking.BlueprintCookingRecipe` | 28 | 0 | 0 | 0 | items |
| `Globalmap.Blueprints.BlueprintCampingEncounter` | 26 | 0 | 0 | 0 |  |
| `Blueprints.Classes.Spells.BlueprintSpellbook` | 25 | 0 | 0 | 3 |  |
| `Blueprints.Encyclopedia.BlueprintEncyclopediaSkillPage` | 23 | 0 | 0 | 0 |  |
| `Blueprints.Items.Equipment.BlueprintItemEquipmentWrist` | 19 | 0 | 0 | 0 |  |
| `Dungeon.Blueprints.BlueprintDungeonShrine` | 18 | 0 | 0 | 0 | units |
| `Blueprints.Classes.Spells.BlueprintSpellsTable` | 15 | 0 | 0 | 0 |  |
| `Blueprints.Encyclopedia.BlueprintEncyclopediaChapter` | 15 | 0 | 0 | 0 |  |
| `Blueprints.Credits.BlueprintCreditsGroup` | 14 | 0 | 0 | 0 |  |
| `Blueprints.Items.Armors.BlueprintArmorType` | 14 | 0 | 0 | 0 |  |
| `Blueprints.Classes.BlueprintRace` | 13 | 0 | 0 | 0 |  |
| `Blueprints.Items.Equipment.BlueprintItemEquipmentFeet` | 13 | 0 | 0 | 0 |  |
| `Kingdom.Blueprints.BlueprintRegion` | 13 | 0 | 0 | 4 |  |
| `Blueprints.Classes.BlueprintStatProgression` | 11 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.UnitsAroundConsideration` | 11 | 0 | 0 | 0 |  |
| `Kingdom.Artisans.BlueprintKingdomArtisan` | 11 | 0 | 0 | 0 |  |
| `Kingdom.Blueprints.BlueprintKingdomClaim` | 11 | 0 | 0 | 6 | kingdom |
| `Blueprints.GameDifficulties.BlueprintGameDifficulty` | 10 | 0 | 0 | 1 |  |
| `Blueprints.BlueprintRomanceCounter` | 8 | 0 | 0 | 0 |  |
| `UnitLogic.Mechanics.Properties.BlueprintUnitProperty` | 8 | 0 | 0 | 0 |  |
| `Blueprints.Credits.BlueprintCreditsRoles` | 7 | 0 | 0 | 0 |  |
| `UnitLogic.Customization.UnitCustomizationPreset` | 7 | 0 | 0 | 0 | random |
| `Controllers.Brain.Blueprints.Considerations.HealthConsideration` | 6 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.TargetClassConsideration` | 6 | 0 | 0 | 0 |  |
| `UnitLogic.Customization.RaceGenderDistribution` | 6 | 0 | 0 | 0 |  |
| `BlueprintDungeonSpawnable` | 5 | 0 | 0 | 0 |  |
| `Blueprints.BlueprintUnitTemplate` | 5 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.BlueprintAiSwitchWeapon` | 5 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.FactConsideration` | 5 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.UnitsThreateningConsideration` | 5 | 0 | 0 | 0 |  |
| `Formations.BlueprintPartyFormation` | 5 | 0 | 0 | 0 |  |
| `Kingdom.Blueprints.BlueprintKingdomResource` | 5 | 0 | 0 | 0 |  |
| `Blueprints.Encyclopedia.Blocks.BlueprintEncyclopediaBlockPages` | 4 | 0 | 0 | 0 |  |
| `Blueprints.Items.Armors.BlueprintShieldType` | 4 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.CommandCooldownConsideration` | 4 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.ComplexConsideration` | 4 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.HealthAroundConsideration` | 4 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.InRangeConsideration` | 4 | 0 | 0 | 0 |  |
| `Blueprints.Encyclopedia.Blocks.BlueprintEncyclopediaBlockImage` | 3 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.DistanceConsideration` | 3 | 0 | 0 | 0 |  |
| `Blueprints.Area.BlueprintDynamicMapObject` | 2 | 0 | 0 | 0 |  |
| `Blueprints.Credits.BlueprintCreditsTeams` | 2 | 0 | 0 | 0 |  |
| `Blueprints.Loot.TrashLootSettings` | 2 | 0 | 0 | 1 |  |
| `Controllers.Brain.Blueprints.BlueprintAiFollow` | 2 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.BlueprintAiTouch` | 2 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.ArmorTypeConsideration` | 2 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.LastTargetConsideration` | 2 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.ManualTargetConsideration` | 2 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.RandomConsideration` | 2 | 0 | 0 | 0 | random |
| `Controllers.Brain.Blueprints.Considerations.TargetSelfConsideration` | 2 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.ThreatedByConsideration` | 2 | 0 | 0 | 0 |  |
| `Globalmap.Blueprints.LocationMultiMap` | 2 | 0 | 0 | 0 |  |
| `Visual.LightSelector.BlueprintTimeOfDaySettings` | 2 | 0 | 0 | 0 |  |
| `BlueprintUITutorials` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Console.GamePadIcons` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Console.GamePadTexts` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Encyclopedia.Blocks.BlueprintEncyclopediaBlockBestiaryUnit` | 1 | 0 | 0 | 0 |  |
| `Blueprints.GameDifficulties.BlueprintDifficultyList` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Items.Equipment.BlueprintItemEquipmentHandSimple` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Items.Weapons.BlueprintCategoryDefaults` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Quests.BlueprintQuestGroups` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.BlueprintRoot` | 1 | 0 | 0 | 59 |  |
| `Blueprints.Root.ConsoleRoot` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.FormationsRoot` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.FxRoot` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.PlayerUpgradeActionsRoot` | 1 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.ActiveCommandConsideration` | 1 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.AlignmentConsideration` | 1 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.CanUseSpellCombatConsideration` | 1 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.CasterClassConsideration` | 1 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.ConditionConsideration` | 1 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.HasAutoCastConsideraion` | 1 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.HasManualTargetConsideration` | 1 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.HitThisRoundConsideration` | 1 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.LifeStateConsideration` | 1 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.LineOfSightConsideration` | 1 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.NotImpatientConsideration` | 1 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.SpecificUnitBlueprintConsideration` | 1 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.StatConsideration` | 1 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.SwarmTargetsConsideration` | 1 | 0 | 0 | 0 |  |
| `Controllers.Brain.Blueprints.Considerations.TargetMainCharacter` | 1 | 0 | 0 | 0 |  |
| `DialogSystem.Blueprints.BlueprintPartyBantersCollection` | 1 | 0 | 0 | 0 |  |
| `Dungeon.Blueprints.BlueprintDungeonLocalizedStrings` | 1 | 0 | 0 | 0 |  |
| `Dungeon.Blueprints.BlueprintDungeonRoot` | 1 | 0 | 0 | 0 |  |
| `Dungeon.Blueprints.BlueprintDungeonTutorials` | 1 | 0 | 0 | 0 |  |
| `Dungeon.Blueprints.BlueprintGenericPackLoot` | 1 | 0 | 0 | 0 |  |
| `Kingdom.Blueprints.BlueprintKingdomEventTimeline` | 1 | 0 | 0 | 0 |  |
| `Kingdom.Blueprints.KingdomRoot` | 1 | 0 | 0 | 2 |  |
| `Kingdom.KingdomUIRoot` | 1 | 0 | 0 | 0 | travel,kingdom |
| `UI.LoadingScreen.LoadingScreenHints` | 1 | 0 | 0 | 0 | random,kingdom |
| `UnitLogic.Abilities.Blueprints.BlueprintAreaEffectPitVisualSettings` | 1 | 0 | 0 | 0 |  |
| `Visual.HitSystem.HitSystemRoot` | 1 | 0 | 0 | 1 |  |

## Scene (257 types, 169954 instances)

| type | library | scenes | scene files | mod | calls |
|---|---:|---:|---:|---:|---|
| `Utility.ApplyPrefabAtRuntime` | 2329 | 75728 | 502 | 0 |  |
| `View.LocatorView` | 0 | 12254 | 331 | 0 |  |
| `View.Spawners.UnitSpawner` | 0 | 10346 | 465 | 2 | units,items |
| `ObjectRotator` | 36 | 7366 | 28 | 0 |  |
| `Visual.Particles.FxLocator` | 7192 | 0 | 0 | 0 |  |
| `View.MapObjects.MapObjectView` | 0 | 6751 | 519 | 21 | ui |
| `AnimatedLight` | 138 | 4050 | 111 | 0 |  |
| `QA.MegatronPoint` | 0 | 3815 | 310 | 0 |  |
| `View.Equipment.EquipmentOffsets` | 417 | 2998 | 50 | 0 |  |
| `View.MapObjects.LootComponent` | 1 | 2290 | 274 | 42 | items |
| `UnitLogic.Interaction.SpawnerInteractionActions` | 0 | 2123 | 94 | 0 | units |
| `Assets.Visual.FlickeringLight` | 1 | 1795 | 19 | 0 | random |
| `Localization.LocalizedUIText` | 5 | 1560 | 22 | 0 | ui |
| `View.MapObjects.SriptZones.ScriptZone` | 26 | 1473 | 298 | 1 |  |
| `View.PerceptionCheckComponent` | 25 | 1447 | 220 | 0 |  |
| `View.Spawners.SpawnerCustomization` | 0 | 1408 | 113 | 0 | units |
| `View.Spawners.UnitGroupView` | 0 | 1342 | 300 | 0 | units |
| `Blueprints.Area.FactHolder` | 22 | 1100 | 205 | 6 |  |
| `SoundAnimation` | 5 | 1111 | 136 | 0 |  |
| `View.AreaEnterPoint` | 0 | 1097 | 463 | 33 | random |
| `View.MapObjects.StandardDoor` | 0 | 1091 | 132 | 3 |  |
| `Visual.Particles.ParticlesMaterialController` | 936 | 0 | 0 | 0 | random |
| `View.MapObjects.AreaTransition` | 0 | 915 | 432 | 22 |  |
| `View.Spawners.CRCalculator` | 0 | 914 | 211 | 0 |  |
| `View.MapObjects.InteractionSkillCheck` | 0 | 854 | 147 | 10 | travel,ui,xp |
| `View.Roaming.RoamingWaypointView` | 0 | 817 | 45 | 0 |  |
| `Globalmap.GlobalMapEdge` | 0 | 814 | 2 | 4 | travel |
| `View.MapObjects.SriptZones.ScriptZonePolygon` | 21 | 717 | 133 | 0 |  |
| `View.Roaming.RoamingUnitInitializer` | 0 | 709 | 110 | 0 |  |
| `Kingdom.Settlements.BuildingSlot` | 174 | 526 | 22 | 0 | kingdom |
| `Globalmap.GlobalMapLocation` | 0 | 647 | 2 | 15 | travel |
| `View.FogOfWarRevealerSettings` | 0 | 464 | 99 | 0 |  |
| `View.MapObjects.SriptZones.ScriptZoneBox` | 4 | 457 | 126 | 0 |  |
| `View.MapObjects.TrapObjectView` | 25 | 415 | 85 | 47 | random,rule,units,ui |
| `View.MapObjects.ShowBark` | 0 | 438 | 95 | 0 | ui |
| `View.MapObjects.DisableTrapInteractionComponent` | 24 | 384 | 77 | 1 |  |
| `View.MapObjects.CampPositionMarker` | 141 | 256 | 4 | 0 |  |
| `Kingdom.RegionSettlementLocation` | 0 | 383 | 1 | 1 |  |
| `UnitLogic.Interaction.SpawnerInteractionBark` | 0 | 380 | 57 | 0 | units,ui |
| `AudioFade` | 0 | 356 | 356 | 0 |  |
| `UnitLogic.Interaction.SpawnerInteractionDialog` | 0 | 337 | 137 | 2 | units |
| `View.MapObjects.SriptZones.ScriptZoneCylinder` | 1 | 334 | 150 | 0 |  |
| `Visual.Particles.WeaponParticlesSnapMap` | 329 | 0 | 0 | 0 | units |
| `View.MapObjects.InteractionRestrictions.DisableDeviceRestriction` | 0 | 321 | 104 | 4 | random,rule |
| `Utility.AutoDestroy` | 280 | 27 | 6 | 0 |  |
| `Visual.SnapToTerrain` | 290 | 0 | 0 | 0 |  |
| `Visual.Particles.SnapToLocator` | 284 | 0 | 0 | 0 | time |
| `View.Roaming.RoamingSettings` | 0 | 278 | 55 | 0 |  |
| `Visual.Particles.ParticlesSnapController` | 234 | 0 | 0 | 0 |  |
| `Visual.Particles.PooledFx` | 215 | 0 | 0 | 0 |  |
| `Kingdom.Settlements.SettlementBuildingItem` | 0 | 166 | 8 | 0 | kingdom |
| `Globalmap.GlobalMapLocationVisual` | 0 | 164 | 3 | 0 | travel |
| `View.MapObjects.StandardButton` | 0 | 152 | 48 | 0 |  |
| `Visual.Particles.WeaponParticlesSnapController` | 149 | 0 | 0 | 0 |  |
| `Kingdom.Settlements.BuildingSlotGrid` | 36 | 102 | 22 | 0 |  |
| `Kingdom.RegionEventLocation` | 0 | 134 | 1 | 0 | kingdom |
| `Visual.Sound.SoundFx` | 130 | 0 | 0 | 0 |  |
| `Visual.Billboard` | 126 | 0 | 0 | 0 |  |
| `View.MapObjects.ShowDialog` | 0 | 119 | 29 | 0 |  |
| `Designers.TempMapCode.Capital.CapitalCompanionSpawnPlace` | 0 | 104 | 24 | 0 | units |
| `View.MapObjects.InteractionRestrictions.ScriptRestriction` | 0 | 94 | 14 | 0 |  |
| `Visual.MaterialEffects.Dissolve.DissolveSetup` | 94 | 0 | 0 | 0 |  |
| `Visual.FoliageInteraction.FoliageInteractionEmitter` | 93 | 0 | 0 | 0 |  |
| `Visual.Fluid.FxFluidFogInteraction` | 89 | 0 | 0 | 0 | random |
| `ImpactsOnSpawn` | 0 | 87 | 10 | 0 | units |
| `Visual.MaterialEffects.RimLighting.RimLightingAnimationSetup` | 83 | 0 | 0 | 0 |  |
| `Assets.UI.LevelUp.CharBSelectionSwitchItem` | 0 | 77 | 3 | 0 | ui |
| `Visual.Particles.WeaponTrail` | 75 | 0 | 0 | 0 |  |
| `Kingdom.UI.RegionBorder` | 0 | 70 | 2 | 0 |  |
| `View.Spawners.UnitMimicInitializer` | 0 | 70 | 8 | 0 |  |
| `Visual.MaterialEffects.ColorTint.ColorTintAnimationSetup` | 62 | 0 | 0 | 0 |  |
| `Assets.UI.LevelUp.CharBuildSelectorItem` | 0 | 57 | 2 | 0 | ui |
| `Visual.Decals.FxDecal` | 56 | 0 | 0 | 0 |  |
| `DungeonArchitect.DungeonDoorsManager` | 0 | 54 | 54 | 0 |  |
| `UnitLogic.Scene.PropsSettings` | 0 | 54 | 53 | 0 |  |
| `Visual.Fluid.Fluid2DEmitter` | 50 | 0 | 0 | 0 |  |
| `View.MapObjects.MapObjectFxComponent` | 0 | 48 | 8 | 0 | units |
| `Visual.Particles.FxFadeOut` | 48 | 0 | 0 | 0 |  |
| `View.MapObjects.StaticRendererLink` | 0 | 42 | 14 | 0 |  |
| `Kingdom.Settlements.BuildingSlotDecoration` | 0 | 40 | 6 | 0 |  |
| `Visual.CameraShakeFx` | 40 | 0 | 0 | 0 | random,ui |
| `ResourceLinks.ExcludeFromResources` | 36 | 0 | 0 | 0 |  |
| `Assets.UI.LevelUp.CharBSelectorLayer` | 0 | 35 | 9 | 0 |  |
| `View.MapObjects.InteractionRestrictions.KeyRestriction` | 0 | 35 | 16 | 0 | items |
| `TMPLinkHandler` | 0 | 35 | 15 | 0 |  |
| `UnitLogic.Scene.LockedProp` | 0 | 33 | 5 | 0 |  |
| `Visual.MaterialEffects.Petrification.PetrificationSetup` | 30 | 0 | 0 | 0 |  |
| `Kingdom.KingdomRegionTitleView` | 0 | 29 | 2 | 0 | kingdom |
| `View.MapObjects.LocalMapMarker` | 0 | 29 | 13 | 4 |  |
| `Visual.RadialBlur.RadialBlurSetup` | 29 | 0 | 0 | 0 |  |
| `Assets.UI.LevelUp.CharBFeatureSelector` | 0 | 28 | 9 | 0 |  |
| `FindLightProbesAnchor` | 6 | 19 | 4 | 0 |  |
| `Globalmap.GlobalMapLandmark` | 0 | 24 | 3 | 0 | travel |
| `Visual.MaterialEffects.StandardMaterialController` | 24 | 0 | 0 | 0 |  |
| `Utility.PrefabArtLinkValidator` | 0 | 23 | 22 | 0 |  |
| `Kingdom.Settlements.SettlementGameModeStarter` | 0 | 22 | 22 | 0 | travel,ui,kingdom |
| `Visual.Decals.FootprintDecal` | 22 | 0 | 0 | 0 |  |
| `Visual.RandomRotationOnStart` | 22 | 0 | 0 | 0 | random |
| `Visual.Particles.FxDestroyOnStop` | 20 | 0 | 0 | 0 |  |
| `Visual.Particles.ParticlesSnapMap` | 20 | 0 | 0 | 0 |  |
| `Visual.BloodyFaceController` | 18 | 0 | 0 | 0 |  |
| `Visual.CharacterSystem.CharacterCloakColliders` | 18 | 0 | 0 | 0 |  |
| `Visual.Decals.FootprintsDecalsController` | 18 | 0 | 0 | 0 |  |
| `Visual.Fluid.FluidFogInteraction` | 18 | 0 | 0 | 0 |  |
| `View.UnitMovementAgent` | 3 | 13 | 5 | 2 | random,time |
| `Visual.CharactersRigidbody.RigidbodyCreatureController` | 16 | 0 | 0 | 0 | random,units |
| `Kingdom.RegionObject` | 0 | 14 | 1 | 0 | kingdom |
| `Kingdom.UI.RegionObjectSimple` | 0 | 14 | 1 | 0 |  |
| `View.MapObjects.CampCameraAnchor` | 6 | 8 | 4 | 0 |  |
| `View.Spawners.UnitGuardSettings` | 0 | 14 | 4 | 0 |  |
| `AlignmentLayout` | 0 | 12 | 7 | 0 |  |
| `AreaLogic.Cutscenes.Commands.Timeline.DirectorAdapter` | 0 | 12 | 3 | 0 | units |
| `Assets.UI.Common.DraggbleWindow` | 0 | 12 | 11 | 0 | ui |
| `View.MapObjects.InteractionRestrictions.ConditionalRestriction` | 0 | 12 | 5 | 0 |  |
| `Visual.Particles.DynamicLightImportance` | 12 | 0 | 0 | 0 |  |
| `View.MapObjects.MusicPlayerComponent` | 0 | 11 | 6 | 0 |  |
| `Visual.DistortionMesh` | 11 | 0 | 0 | 0 |  |
| `EncumbranceBar` | 0 | 10 | 4 | 0 |  |
| `Visual.Trails.InstancedCompositeTrail` | 10 | 0 | 0 | 0 |  |
| `Assets.UI.MainCanvas` | 0 | 9 | 9 | 0 |  |
| `View.MapObjects.InvisibleKittenComponent` | 0 | 9 | 2 | 4 | units |
| `Visual.RecursiveFx` | 9 | 0 | 0 | 0 | units |
| `ShadowStatic` | 0 | 9 | 3 | 0 |  |
| `DecalRotator` | 0 | 8 | 8 | 0 |  |
| `Designers.EventConditionActionSystem.Events.DoorInteractionViewTrigger` | 0 | 8 | 5 | 0 |  |
| `SaveField` | 0 | 8 | 5 | 0 | ui |
| `TVSW_SetFactions` | 0 | 8 | 1 | 0 |  |
| `Assets.Console.GamepadInput.ControlButton` | 0 | 7 | 2 | 0 |  |
| `Kingdom.KingdomBack` | 0 | 7 | 3 | 0 |  |
| `UI.SettingsUI.SettingsListItemGameDifficultyItem` | 7 | 0 | 0 | 0 |  |
| `View.MapObjects.AreaEffectView` | 0 | 7 | 5 | 0 | units |
| `View.MapObjects.InteractionRestrictions.UnlockRestriction` | 0 | 7 | 4 | 0 |  |
| `Assets.UI.LevelUp.CharBSelectionSwitch` | 0 | 6 | 3 | 0 |  |
| `Assets.UI._ConsoleUI.EscMenu.EscMenuView` | 0 | 6 | 6 | 0 |  |
| `UI.Settlement.SettlementsBuildSlots` | 6 | 0 | 0 | 0 | kingdom |
| `View.MapObjects.CampPlaceView` | 2 | 4 | 4 | 7 | travel,units,ui |
| `View.MapObjects.RestInteraction` | 2 | 4 | 4 | 10 |  |
| `View.MapObjects.StandardDevice` | 0 | 6 | 3 | 3 |  |
| `View.ProjectileView` | 0 | 6 | 3 | 0 |  |
| `Visual.Particles.ArrowDeflectorSurface` | 6 | 0 | 0 | 0 | random |
| `Visual.Particles.SnapToTransform` | 6 | 0 | 0 | 0 |  |
| `Visual.Trails.CompositeTrailRenderer` | 6 | 0 | 0 | 0 |  |
| `Assets.Code.UI._ConsoleUI.Common.ButtonHintView` | 0 | 5 | 1 | 0 |  |
| `Assets.UI.Config.GameOverPartUiConfig` | 0 | 5 | 5 | 0 |  |
| `Globalmap.GlobalMapPawnRandomEncounter` | 5 | 0 | 0 | 0 | travel |
| `Kingdom.UI.CityBuilderCameraAnchor` | 0 | 5 | 5 | 0 | ui |
| `View.MapObjects.KingdomLootComponent` | 0 | 5 | 5 | 0 | items |
| `Visual.Critters.CritterMoveAgent` | 5 | 0 | 0 | 0 |  |
| `Visual.Critters.Rabbit` | 5 | 0 | 0 | 0 | random |
| `Visual.Particles.DismemberUnitFX` | 5 | 0 | 0 | 0 |  |
| `Visual.Particles.OrientationMode` | 5 | 0 | 0 | 0 |  |
| `Assets.Console.GamepadInput.ControlCursor` | 0 | 4 | 1 | 0 |  |
| `Globalmap.MultiEntranceTransitionManager` | 0 | 4 | 4 | 0 |  |
| `Assets.UI._ConsoleUI.InGameClock.InGameClockView` | 0 | 3 | 3 | 0 |  |
| `View.EntityFader` | 3 | 0 | 0 | 0 |  |
| `View.UnitEntityView` | 3 | 0 | 0 | 3 | units,ui,time |
| `Visual.LightSelector.TimeOfDaySelector` | 3 | 0 | 0 | 0 |  |
| `RimLightSettings` | 0 | 3 | 3 | 0 |  |
| `ClothSwitcher` | 0 | 2 | 1 | 0 |  |
| `FPSCounter` | 0 | 2 | 2 | 0 |  |
| `Assets.Code.UI._ConsoleUI.Overtips.ObjectInteractionOvertipView` | 0 | 2 | 2 | 0 | ui,kingdom |
| `Assets.Code.UI._ConsoleUI.Overtips.StandardObjectOvertip` | 0 | 2 | 2 | 0 | ui |
| `Assets.UI.Config.MainMenuUiStaticPartConfig` | 0 | 2 | 2 | 0 |  |
| `Assets.UI.EndlessHistory.EndlessHistoryEntityItem` | 0 | 2 | 2 | 0 |  |
| `Assets.Visual.MainMenuLightmapFixer` | 0 | 2 | 2 | 0 |  |
| `Cheats.Logic.FPSFreezer` | 0 | 2 | 2 | 0 | random |
| `Designers.TempMapCode.RiverFord.FreeformDataOnSummonPool` | 0 | 2 | 1 | 0 | units |
| `Designers.TempMapCode.TrollLairLevel1.GiveUnlockOnDeviceState` | 0 | 2 | 1 | 0 |  |
| `FirstAprilJoke.FirstAprilJokeView` | 0 | 2 | 2 | 0 |  |
| `Globalmap.GlobalMapLightController` | 0 | 2 | 2 | 0 |  |
| `Globalmap.GlobalMapNaturalSettingsZones` | 0 | 2 | 2 | 0 | travel |
| `Globalmap.GlobalMapNewLocationManager` | 0 | 2 | 2 | 0 | travel |
| `Globalmap.GlobalMapPawn` | 0 | 2 | 2 | 2 | travel |
| `Globalmap.GlobalMapRules` | 0 | 2 | 2 | 63 | travel,units,ui,time,kingdom |
| `Globalmap.GlobalMapSoundManager` | 0 | 2 | 2 | 0 | travel |
| `Globalmap.MultiEntranceRoot` | 0 | 2 | 2 | 0 | ui |
| `Kingdom.Settlements.SettlementBuildingWindowTooltip` | 0 | 2 | 2 | 0 | ui,kingdom |
| `QA.GameRevision` | 0 | 2 | 2 | 0 |  |
| `TurnBasedMode.PathVisualizer` | 0 | 2 | 2 | 0 |  |
| `UI.Kingdom.KingdomUIEventMapMarker` | 2 | 0 | 0 | 0 | kingdom |
| `View.MapObjects.DynamicMapObjectView` | 2 | 0 | 0 | 0 |  |
| `View.MapObjects.HideListComponent` | 0 | 2 | 1 | 0 |  |
| `View.Spawners.AssetsPreload` | 0 | 2 | 2 | 0 |  |
| `View.Spawners.ExCompanionSpawner` | 0 | 2 | 1 | 0 |  |
| `Visual.Animation.IKController` | 2 | 0 | 0 | 0 | time |
| `Visual.CharacterSystem.Character` | 2 | 0 | 0 | 2 |  |
| `Visual.OccludedObjectHighlighting.OccludedObjectHighlighter` | 2 | 0 | 0 | 0 |  |
| `Visual.Particles.HighlightAnimation` | 2 | 0 | 0 | 0 |  |
| `MainMenuAnimationsController` | 0 | 2 | 2 | 0 |  |
| `OvertipsUiConfig` | 0 | 2 | 2 | 0 |  |
| `UIInputUserManager` | 0 | 2 | 2 | 0 |  |
| `DistanceTool` | 0 | 1 | 1 | 0 |  |
| `AreaLogic.Cutscenes.Commands.CutscenePath` | 0 | 1 | 1 | 0 |  |
| `Assets.UI.CanvasAnimation` | 1 | 0 | 0 | 0 |  |
| `Assets.UI.Config.CityBuilder.CityBuilderUiConfig` | 0 | 1 | 1 | 0 |  |
| `Assets.UI.Config.CityBuilder.CityBuilderUiStaticPartConfig` | 0 | 1 | 1 | 0 |  |
| `Assets.UI.Config.GlobalMapUiCommonPartConfig` | 0 | 1 | 1 | 0 |  |
| `Assets.UI.Config.GlobalMapUiConfig` | 0 | 1 | 1 | 0 |  |
| `Assets.UI.Config.GlobalMapUiStaticPartConfig` | 0 | 1 | 1 | 0 |  |
| `Assets.UI.Config.InGameUiConfig` | 0 | 1 | 1 | 0 |  |
| `Assets.UI.Config.Kingdom.KingdomUiConfig` | 0 | 1 | 1 | 0 |  |
| `Assets.UI.Config.Kingdom.KingdomUiStaticPartConfig` | 0 | 1 | 1 | 0 |  |
| `Assets.UI.Config.LoadingScreen.LoadingScreenConfig` | 0 | 1 | 1 | 0 |  |
| `Assets.UI.Config.MainMenuCanvasPartConfig` | 0 | 1 | 1 | 0 |  |
| `Assets.UI.Config.MainMenuUiConfig` | 0 | 1 | 1 | 0 |  |
| `Assets.UI.EndlessHistory.EndlessHistoryStatisticBlock` | 0 | 1 | 1 | 0 |  |
| `Assets.UI.EndlessHistory.EndlessHistoryWindowView` | 0 | 1 | 1 | 0 |  |
| `Blueprints.LibraryReference` | 0 | 1 | 1 | 0 |  |
| `Blueprints.ShaderVariantCollectionReference` | 0 | 1 | 1 | 0 |  |
| `Console.XBox.EngagementScreen` | 1 | 0 | 0 | 0 |  |
| `Console.XBox.MainMenuPresenceSetter` | 0 | 1 | 1 | 0 |  |
| `Designers.Quests.VSQuests.Ambush.SpawnCommon` | 0 | 1 | 1 | 0 | units |
| `Designers.TempMapCode.TrollLairLevel1.SecretDoorButton` | 0 | 1 | 1 | 0 |  |
| `GameStarter` | 0 | 1 | 1 | 1 |  |
| `Globalmap.GlobalMapNewLocationsController` | 0 | 1 | 1 | 0 | travel |
| `Globalmap.GlobalMapUI` | 0 | 1 | 1 | 1 | travel,kingdom |
| `Globalmap.GlobalMapUiDirectionMarker` | 0 | 1 | 1 | 4 | travel,ui |
| `Globalmap.MultiEntranceTransitionController` | 0 | 1 | 1 | 0 | travel |
| `Kingdom.CopyLocationsFromGlobalMap` | 0 | 1 | 1 | 0 |  |
| `Kingdom.KingdomRegionGlowController` | 0 | 1 | 1 | 0 | ui,kingdom |
| `Kingdom.KingdomStarter` | 0 | 1 | 1 | 4 | ui,time,kingdom |
| `Kingdom.Settlements.SettlementBuildingWindow` | 0 | 1 | 1 | 0 | ui |
| `Kingdom.Settlements.SettlementStat` | 0 | 1 | 1 | 0 | kingdom |
| `Kingdom.UI.CityBuilderUIBack` | 0 | 1 | 1 | 0 | travel,kingdom |
| `MainMenu` | 0 | 1 | 1 | 7 | ui,xp,save |
| `QA.OwlcatProtocolServer` | 0 | 1 | 1 | 0 |  |
| `QA.QAModeExceptionReporter` | 0 | 1 | 1 | 0 |  |
| `Runner` | 0 | 1 | 1 | 0 | travel |
| `UI.Kingdom.KingdomUISettlementEmptyMarker` | 1 | 0 | 0 | 0 | kingdom |
| `UI.Kingdom.KingdomUISettlementMarker` | 1 | 0 | 0 | 0 | kingdom |
| `UI.Selection.ClickableObject` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsListGammaCorrection` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsListItemBrightness` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsListItemControllerModeReset` | 1 | 0 | 0 | 0 | ui |
| `UI.SettingsUI.SettingsListItemGameDifficulty` | 1 | 0 | 0 | 0 | ui |
| `UI.SettingsUI.SettingsListItemStatisticsOptOut` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.VisibleConditions` | 1 | 0 | 0 | 0 |  |
| `UI.Tooltip.TooltipTrigger` | 1 | 0 | 0 | 0 | ui |
| `UI.UICamera` | 1 | 0 | 0 | 0 | ui |
| `UI.UICanvas` | 1 | 0 | 0 | 0 |  |
| `UI._ConsoleUI.Settings.Entities.SettingsListEntityBrightnessCorrectionView` | 1 | 0 | 0 | 0 |  |
| `UI._ConsoleUI.Settings.Entities.SettingsListEntityResetModeView` | 1 | 0 | 0 | 0 | ui |
| `Utility.CameraBoundsPolygon` | 0 | 1 | 1 | 0 |  |
| `Utility.FakeButtonPresser` | 0 | 1 | 1 | 0 |  |
| `Utility.SteamScript` | 0 | 1 | 1 | 0 |  |
| `View.CameraRig` | 0 | 1 | 1 | 2 | travel,ui,time |
| `View.CameraZoom` | 0 | 1 | 1 | 0 |  |
| `View.GridGizmo` | 0 | 1 | 1 | 0 |  |
| `View.KingdomDynamicMapLight` | 0 | 1 | 1 | 0 | ui,kingdom |
| `View.ListenerZoom` | 0 | 1 | 1 | 0 |  |
| `View.MapObjects.DroppedLoot` | 1 | 0 | 0 | 32 |  |
| `Visual.Animation.Misc.KineticistIdleObjectSelector` | 1 | 0 | 0 | 0 |  |
| `Visual.Critters.SillyCheatCritterSprinkler` | 1 | 0 | 0 | 0 | units |
| `Visual.GammaAdjustment` | 1 | 0 | 0 | 0 |  |
| `NobleFromRiverKingdomEvents` | 0 | 1 | 1 | 0 | units,kingdom |
| `TrollhoundVsWolves` | 0 | 1 | 1 | 0 | units |
| `WolfTrigger` | 0 | 1 | 1 | 0 | units |

## Other (113 types, 12809 instances)

| type | library | scenes | scene files | mod | calls |
|---|---:|---:|---:|---:|---|
| `Localization.SharedStringAsset` | 10028 | 1056 | 159 | 1 |  |
| `ElementsSystem.ActionsHolder` | 137 | 622 | 168 | 5 |  |
| `HighlightingSystem.Highlighter` | 203 | 0 | 0 | 0 |  |
| `AreaLogic.Cutscenes.Commands.Timeline.BarkPlayableAsset` | 0 | 128 | 3 | 0 | ui |
| `ElementsSystem.ConditionsHolder` | 1 | 127 | 58 | 0 |  |
| `UI.SettingsUI.SettingsEntityKeybind` | 91 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityBool` | 85 | 0 | 0 | 11 |  |
| `Visual.CharacterSystem.Skeleton` | 50 | 0 | 0 | 0 |  |
| `UnitLogic.Scene.PropsSettingsPreset` | 0 | 28 | 27 | 0 |  |
| `AreaLogic.Cutscenes.Commands.Timeline.BarksTrack` | 0 | 25 | 3 | 0 |  |
| `UI.SettingsUI.SettingsGroup` | 22 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownState` | 21 | 0 | 0 | 4 |  |
| `UI.SettingsUI.SettingsEntitySlider` | 14 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.GlossaryStrings` | 10 | 0 | 0 | 0 |  |
| `View.Animation.UnitAnimationDecoratorObject` | 10 | 0 | 0 | 0 |  |
| `LayoutRedirectElement` | 0 | 8 | 5 | 0 |  |
| `UI.VerticalLayoutGroupWorkaround` | 7 | 0 | 0 | 0 |  |
| `UI.HorizontalLayoutGroupWorkaround` | 6 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdown` | 6 | 0 | 0 | 0 |  |
| `UI.Common.ContentSizeFitterExtended` | 4 | 0 | 0 | 0 |  |
| `UI.SettingsUI.GraphicsQualitySet` | 4 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionBuffState` | 4 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionHandEquip` | 4 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionSpecialAttack` | 4 | 0 | 0 | 0 |  |
| `Visual.PolymorphTransitionSettings` | 4 | 0 | 0 | 0 |  |
| `_2dxFX_Pixel8bitsBW` | 4 | 0 | 0 | 0 |  |
| `UI.CanvasScalerWorkaround` | 2 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityBrightnessCorrection` | 2 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownEnumKingdomDifficulty` | 2 | 0 | 0 | 1 |  |
| `UI.SettingsUI.SettingsEntityResetControllerMode` | 2 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionClip` | 2 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionHandAttack` | 2 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionSequence` | 2 | 0 | 0 | 0 |  |
| `Visual.CharacterSystem.CharacterFxBonesMap` | 2 | 0 | 0 | 0 |  |
| `_2dxFX_DestroyedFX` | 2 | 0 | 0 | 0 |  |
| `HighlightingSystem.HighlighterBlocker` | 1 | 0 | 0 | 0 |  |
| `InputModules.PS4InputModule` | 0 | 1 | 1 | 0 |  |
| `Blueprints.CalendarRoot` | 1 | 0 | 0 | 0 | ui,time |
| `Blueprints.DirectSerialization.SerializationAssetList` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Encyclopedia.ChapterList` | 1 | 0 | 0 | 0 |  |
| `Blueprints.LibraryScriptableObject` | 1 | 0 | 0 | 1 |  |
| `Blueprints.Root.StatusBuffsRoot` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.AbilityModifiersStrings` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.AbilityRangeStrings` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.AbilityTargetStrings` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.AbilityTypeString` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.ActionNamesStrings` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.AttackTypeString` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.BonusSourceStrings` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.CombatManeuverString` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.ConditionsString` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.DamageAlignmentString` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.DamageEnergyString` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.DamageFormString` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.DamageMaterialString` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.DamageRealityString` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.GameLog.GameLogStrings` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.InspectPartString` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.ItemTypeNameString` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.ItemsFilterStrings` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.ItemsStrings` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.MetamagicString` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.ReasonStrings` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.SizeStrings` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.SpellDescriptorString` | 1 | 0 | 0 | 0 | ui |
| `Blueprints.Root.Strings.SpellSchoolString` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.StatsStrings` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.UIStrings` | 1 | 0 | 0 | 1 |  |
| `Blueprints.Root.Strings.UsableItemTypeString` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.WarningNotificationString` | 1 | 0 | 0 | 0 |  |
| `Blueprints.Root.Strings.WeaponSubCategoryString` | 1 | 0 | 0 | 0 |  |
| `Kingdom.Blueprints.RegionsMask` | 1 | 0 | 0 | 0 |  |
| `UI.Common.UIDataProvider` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownDecalsQuality` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownEnumAutolevelup` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownEnumCharacterAtlasResolution` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownEnumClothPhysicsQuality` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownEnumCriticalHitPower` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownEnumEnemyDifficulty` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownEnumGrassDensity` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownEnumLocale` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownEnumShadowquality` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownEnumSsaoQuality` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownEnumStatsAdjustments` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownEnumTutorial` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownInt` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownLightsQuality` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityDropdownTextureQuality` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityGameDifficulty` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityGammaCorrection` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityPresetDropdown` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntitySliderScaleFont` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsEntityStatisticsOptOut` | 1 | 0 | 0 | 0 |  |
| `UI.SettingsUI.SettingsRoot` | 1 | 0 | 0 | 25 |  |
| `Visual.Animation.AnimSnapToClothAnimationSettings` | 1 | 0 | 0 | 0 |  |
| `Visual.Animation.AnimationSet` | 1 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionCastSpell` | 1 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionDialogAngry` | 1 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionDialogBow` | 1 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionDialogHail` | 1 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionDialogNeutral` | 1 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionDodge` | 1 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionHit` | 1 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionInteract` | 1 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionLocoMotionHuman` | 1 | 0 | 0 | 0 | random |
| `Visual.Animation.Actions.UnitAnimationActionMicroIdle` | 1 | 0 | 0 | 0 | random |
| `Visual.Animation.Actions.UnitAnimationActionProne` | 1 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionStandUp` | 1 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionStun` | 1 | 0 | 0 | 0 |  |
| `Visual.Animation.Actions.UnitAnimationActionVariantIdle` | 1 | 0 | 0 | 0 | random |
| `Visual.Animation.Actions.UnitAnimationCustomTongueGrab` | 1 | 0 | 0 | 0 |  |
| `Visual.Animation.Transition` | 1 | 0 | 0 | 0 |  |
| `Visual.Sound.SurfaceTypeData` | 1 | 0 | 0 | 0 |  |
