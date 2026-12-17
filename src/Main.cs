using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Harmony12;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using KingmakerCoop.Net;
using UnityEngine;
using UnityModManagerNet;
#if !COOP_STUBS
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Controllers.Rest;
using Kingmaker.Items;
using Kingmaker.View.MapObjects;
using UnitReference = Kingmaker.EntitySystem.Entities.UnitReference;
using TargetWrapper = Kingmaker.Utility.TargetWrapper;
using UnitDescriptor = Kingmaker.UnitLogic.UnitDescriptor;
#endif

namespace KingmakerCoop
{
    [EnableReloading]
    public static class Main
    {
#if !COOP_STUBS
        /// <summary>Call from the hook list in Load, after the rest hook.</summary>
        static void InstallGapHooks(HarmonyInstance harmony)
        {
            var items = typeof(ItemEntity);
            Hook(harmony, "item charges (a client's used potion flickers back for a second)", items, "SpendCharges", new[] { typeof(UnitDescriptor) }, "NothingPrefix", false, "SpendChargesPostfix");
            Hook(harmony, "inventory use (a client's potion from the inventory only works on its own copy)", items, "TryUseFromInventory", new[] { typeof(UnitEntityData), typeof(TargetWrapper) }, "UseFromInventoryPrefix");
            var rest = typeof(RestController);
            Hook(harmony, "camp marker (a client could camp on its own)", rest, "SpawnCampPlace", new[] { typeof(Vector3) }, "SpawnCampPlacePrefix");
            Hook(harmony, "camp fire (a client could camp on its own)", typeof(RestInteraction), "OnInteract", new[] { typeof(UnitEntityData) }, "RestInteractPrefix");
            Hook(harmony, "camp start", rest, "Start", new[] { typeof(CampPlaceView) }, "RestStartPrefix", false, "RestStartPostfix");
            Hook(harmony, "scripted camp (a client's FakePartyRest would roll its own hunting, cooking and building)", rest, "StartScripted", new[] { typeof(bool) }, "RestScriptedPrefix", true);
            Hook(harmony, "camp end (no save is sent after the host camps)", rest, "Stop", new Type[0], "NothingPrefix", false, "RestStopPostfix");
            Hook(harmony, "camp encounter", rest, "StartRandomEncounter", new[] { typeof(bool) }, "CampEncounterPrefix", true, "CampEncounterPostfix");
            // PC runs q886/q906b (camp-watch, rest-encounter, rng-gens): the night's ambush in an area never calls StartRandomEncounter
            // (that is the hunting critical fail only); TryRollRandomEncounter spawns, places and starts the fight itself [IL 2.1.7b].
            // The catch rule in src/Catchpath.cs checks that every caller of SpawnCampRandomEncounter is hooked like this.
            Hook(harmony, "camp night ambush", rest, "TryRollRandomEncounter", new Type[0], "CampEncounterPrefix", true, "CampEncounterPostfix");
            var cutscene = typeof(CutscenePlayerData);
            Hook(harmony, "cutscene start", cutscene, "Start", new[] { typeof(bool) }, "NothingPrefix", true, "CutsceneStartPostfix");
            Hook(harmony, "cutscene finished", cutscene, "set_IsFinished", new[] { typeof(bool) }, "NothingPrefix", true, "CutsceneFinishedPostfix");
            Hook(harmony, "cutscene stopped", cutscene, "Stop", new Type[0], "NothingPrefix", true, "CutsceneStopPostfix");
        }
        /// <summary>RNG diagnostics (thread "rng"): counts the rules' dice; report only, never skips the original.</summary>
        static void InstallRngHooks(HarmonyInstance harmony)
        {
            // Private static RulebookEvent.Dice.D(int rolls, DiceType dice): every rules die is drawn here (checked in the IL).
            // A prefix, because the method counts its own 'rolls' argument down. Quiet: the mod plays the same without it.
            Hook(harmony, "rng diagnostics: dice (report only)", typeof(RulebookEvent.Dice), "D", new[] { typeof(int), typeof(DiceType) }, "RngDicePrefix", true);
            // Issue #6 (report only): one-shot generators a keyed state swap could cover. Real parameter names checked:
            // AddLoot.OnEntityCreated(UnitEntityData entity) public; KingdomTimelineManager.UpdateTimelineOneDay() and
            // RestController.TryRollRandomEncounter() private, no parameters. Prefix and postfix only measure; never skip.
            Hook(harmony, "rng diagnostics: spawned loot (report only)", typeof(Kingmaker.UnitLogic.FactLogic.AddLoot), "OnEntityCreated", new[] { typeof(UnitEntityData) }, "RngGenLootPrefix", true, "RngGenPostfix");
            Hook(harmony, "rng diagnostics: kingdom day (report only)", typeof(Kingmaker.Kingdom.KingdomTimelineManager), "UpdateTimelineOneDay", new Type[0], "RngGenKingdomPrefix", true, "RngGenPostfix");
            Hook(harmony, "rng diagnostics: camp encounter roll (report only)", typeof(RestController), "TryRollRandomEncounter", new Type[0], "RngGenCampPrefix", true, "RngGenPostfix");
        }
        /// <summary>Thread "soak": which save the game in progress came from, so a soak runs only on a soak or co-op save.</summary>
        static void InstallSoakHooks(HarmonyInstance harmony)
        {
            // Real parameter name: Game.LoadGame(SaveInfo saveInfo) (public); every load goes through it (menu, load window, the mod's own).
            Hook(harmony, "game load (a soak could not tell which save it runs on)", typeof(Kingmaker.Game), "LoadGame",
                new[] { typeof(Kingmaker.EntitySystem.Persistence.SaveInfo) }, "SoakLoadPrefix", true);
        }
        /// <summary>Turn-based combat (thread "turns"): clients follow the host's turns; end-turn and delay only for the owner.</summary>
        static void InstallTurnsHooks(HarmonyInstance harmony)
        {
            var combat = typeof(TurnBased.Controllers.CombatController);
            var turn = typeof(TurnBased.Controllers.TurnController);
            Hook(harmony, "turn-based: next unit (a client would choose its own next turn)", combat, "ChooseNextUnit", new Type[0], "TurnsChooseNextPrefix");
            Hook(harmony, "turn-based: turn start (a client would start turns the host has not)", combat, "StartTurn", new[] { typeof(UnitEntityData) }, "TurnsStartTurnPrefix", false, "TurnsStartTurnPostfix");
            Hook(harmony, "turn-based: turn end (a client would end the host's turns on its own)", turn, "ToEnd", new Type[0], "TurnsToEndPrefix");
            Hook(harmony, "turn-based: end-turn key (a player could end another player's turn)", typeof(Kingmaker.Game), "PauseBind", new Type[0], "TurnsPauseBindPrefix");
            Hook(harmony, "turn-based: delay (a delay would change the order on one copy only)", turn, "DelayInitiaive", new[] { typeof(UnitEntityData) }, "TurnsDelayPrefix");
            Hook(harmony, "turn-based: mode button and key (a joined player would switch only their own copy's mode mid-fight)", typeof(Kingmaker.UI.IngameMenu.IngameMenuController), "OnTBMToggle", new Type[0], "TbhostTogglePrefix");   // #379
        }
        /// <summary>Hooks from the relay audit (thread "confirm").</summary>
        static void InstallConfirmHooks(HarmonyInstance harmony)
        {
            // A client's deal is sent to the host once VendorLogic.Deal() has run here (it used to go from the prefix).
            GameBridge.ConfirmDealPostfix = Hook(harmony, "vendor deals, after (a client's deal is sent before the game has made it)", typeof(VendorLogic), "Deal", new Type[0], "NothingPrefix", true, "DealPostfix");
        }

        /// <summary>Vendor stock from the host (thread "vendor"): sent when trading opens and after deals.</summary>
        static void InstallVendorHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "vendor window opened (a vendor's goods are not copied from the host)", typeof(VendorLogic), "BeginTrading", new[] { typeof(UnitEntityData) }, "NothingPrefix", false, "VendorBeginTradingPostfix");
            Hook(harmony, "vendor deals, host (the host's purchases do not reach the other players' vendors)", typeof(VendorLogic), "Deal", new Type[0], "NothingPrefix", false, "VendorDealPostfix");
        }

        /// <summary>Loads, the party screen, mercenaries, respec, stealth button, dropping items (thread "players").</summary>
        static void InstallPlayersHooks(HarmonyInstance harmony)
        {
            GameBridge.PlayersLoadHooked = Hook(harmony, "loading a save (a client's own load, F9 included, would put it out of step)", typeof(Kingmaker.Game), "LoadGame", new[] { typeof(Kingmaker.EntitySystem.Persistence.SaveInfo) }, "PlayersLoadPrefix");
            var group = typeof(Kingmaker.UI.Group.GroupManager);
            Hook(harmony, "party screen confirm (a client's party choice would not reach the host)", group, "SetGroup", new[] { typeof(List<Kingmaker.EntitySystem.Entities.UnitReference>) }, "PlayersSetGroupPrefix");
            Hook(harmony, "party screen open or closed", group, "Show", new[] { typeof(bool) }, "NothingPrefix", true, "PlayersGroupShowPostfix");
            Hook(harmony, "dismissing a companion (a client could dismiss one on its own copy)", typeof(Kingmaker.UI.Group.GroupManagerBase), "DismissCompanion", new[] { typeof(Kingmaker.EntitySystem.Entities.UnitReference) }, "PlayersDismissPrefix");
            Hook(harmony, "hiring a mercenary (a client would create its own)", typeof(Kingmaker.Player), "CreateCustomCompanion", new[] { typeof(Action), typeof(int?), typeof(bool) }, "PlayersCustomCompanionPrefix");
            // #312: the character window's done (switch "mercask": a joined player's mercenary goes to the host instead of being made here)
            Hook(harmony, "mercenary window done (a joined player's mercenary would be made on its own copy only)", typeof(Kingmaker.UI.LevelUp.CharacterBuildController), "Commit", new Type[0], "MercCommitPrefix");
            Hook(harmony, "respec (a client would rebuild a character on its own copy)", typeof(Kingmaker.Player), "RespecCompanion", new[] { typeof(UnitEntityData), typeof(Action) }, "PlayersRespecPrefix");
            Hook(harmony, "stealth button (a client's stealth would not reach the host)", typeof(Kingmaker.UI.ActionBar.StealthSwitchButton), "SetStealthEnabled", new[] { typeof(UnitEntityData), typeof(bool) }, "PlayersStealthPrefix");
            Hook(harmony, "dropping an item (a client's dropped item would be copied back)", typeof(ItemsCollection), "DropItem", new[] { typeof(ItemEntity) }, "PlayersDropPrefix");
        }
#endif
#if !COOP_STUBS
        /// <summary>Rolls a client would make on its own (locks, traps, perception, identification, the kingdom's day).</summary>
        static void InstallLocalHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "map-object use (a client would pick locks, disarm traps and search on its own)", typeof(InteractionComponent), "Interact", new[] { typeof(UnitEntityData) }, "LocalInteractPrefix");
            Hook(harmony, "trap trigger (a client's traps would go off on their own)", typeof(TrapObjectView), "TriggerTrap", new[] { typeof(UnitEntityData) }, "LocalTriggerTrapPrefix");
            Hook(harmony, "perception of hidden objects (a client would roll its own)", typeof(Kingmaker.Controllers.MapObjects.PartyPerceptionController), "RollPerception", new[] { typeof(UnitEntityData), typeof(Kingmaker.EntitySystem.StaticEntityData) }, "LocalPerceptionPrefix");
            // #263: the world map's own reveal rolls (Perception against each hidden location near the marker, and the
            // reveals by distance). On a joined copy they used its own dice, its own party and the marker "mappawn" moves;
            // the host's save carries the host's reveals. Not tied to "mappawn": a standing marker rolls as well.
            Hook(harmony, "world-map location reveals (a client would roll its own)", typeof(Kingmaker.Controllers.GlobalMap.LocationRevealController), "Tick", new Type[0], "LocalMapRevealPrefix");
            Hook(harmony, "item identification (a client would roll its own)", typeof(ItemEntity), "TryIdentify", new[] { typeof(UnitReference), typeof(int) }, "LocalIdentifyPrefix");
            Hook(harmony, "kingdom day (a client would roll its own kingdom events)", typeof(Kingmaker.Kingdom.KingdomTimelineManager), "UpdateTimeline", new Type[0], "LocalKingdomDayPrefix", false, "LocalKingdomDayPostfix");
        }
#endif
#if !COOP_STUBS
        /// <summary>Items moved into the shared stash, chests and bodies (thread "stash").</summary>
        static void InstallStashHooks(HarmonyInstance harmony)
        {
            // Every public Transfer and TransferWithoutMerge, so every UI path, ends in this private overload.
            Hook(harmony, "moving items into the stash or a container (a client's item came back into its inventory)", typeof(ItemsCollection), "Transfer",
                new[] { typeof(ItemEntity), typeof(int), typeof(ItemsCollection), typeof(bool) }, "StashTransferPrefix", false, "StashTransferPostfix");
        }
        /// <summary>Traps: the host tells the clients when one of its traps went off, so they can show it (region "traps").</summary>
        static void InstallTrapsHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "trap went off (clients would not see the host's traps go off)", typeof(TrapObjectView), "TriggerTrap", new[] { typeof(UnitEntityData) }, "TrapsTriggerPrefix", false, "TrapsTriggerPostfix");
        }

        /// <summary>Area part changes (thread "parts"): the host's stairs inside one area, followed on the clients.</summary>
        static void InstallPartsHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "area part change (another player's copy would stay on the old floor, in darkness)", typeof(Kingmaker.Game), "Teleport",
                new[] { typeof(Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint) }, "NothingPrefix", false, "PartsTeleportPostfix");
        }

        /// <summary>
        /// Spell preparation (issue #198, step 1 of #15, switch "spellprep"): what a joined player prepares goes to the host.
        /// Checked signatures (2.1.7b, all public, not virtual, on Kingmaker.UnitLogic.Spellbook): bool Memorize(AbilityData data,
        /// SpellSlot slot), void ForgetMemorized(SpellSlot spell), void SwapSlots(SpellSlot s1, SpellSlot s2),
        /// void AddCustomSpell(AbilityData abilityData), void RemoveCustomSpell(AbilityData abilityData). Postfixes only.
        /// </summary>
        static void InstallSpellprepHooks(HarmonyInstance harmony)
        {
            Type book = typeof(Kingmaker.UnitLogic.Spellbook);
            Hook(harmony, "spell preparation, memorize (a player's prepared spells would stay on their copy)", book, "Memorize", new[] { typeof(Kingmaker.UnitLogic.Abilities.AbilityData), typeof(Kingmaker.UnitLogic.SpellSlot) }, "NothingPrefix", false, "SpellprepMemorizePostfix");
            Hook(harmony, "spell preparation, forget", book, "ForgetMemorized", new[] { typeof(Kingmaker.UnitLogic.SpellSlot) }, "NothingPrefix", false, "SpellprepForgetPostfix");
            Hook(harmony, "spell preparation, move to another slot", book, "SwapSlots", new[] { typeof(Kingmaker.UnitLogic.SpellSlot), typeof(Kingmaker.UnitLogic.SpellSlot) }, "NothingPrefix", false, "SpellprepSwapPostfix");
            Hook(harmony, "spell preparation, metamagic spell written", book, "AddCustomSpell", new[] { typeof(Kingmaker.UnitLogic.Abilities.AbilityData) }, "NothingPrefix", false, "SpellprepCustomAddPostfix");
            Hook(harmony, "spell preparation, metamagic spell removed", book, "RemoveCustomSpell", new[] { typeof(Kingmaker.UnitLogic.Abilities.AbilityData) }, "NothingPrefix", false, "SpellprepCustomRemovePostfix");
        }

        /// <summary>
        /// Copying a scroll or recipe (issue #90, switch "copyitem"): a joined player's copy is done by the host's game.
        /// Checked signature: CopyItem.Copy(ItemEntity item, UnitEntityData unit), public, not virtual, returns bool
        /// (declared on the base only, so CopyScroll and CopyRecipe both pass through it).
        /// </summary>
        static void InstallCopyitemHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "copy a scroll or recipe (a player's copied spell would stay on their copy and be lost with the host's next save)", typeof(Kingmaker.Blueprints.Items.Components.CopyItem), "Copy", new[] { typeof(ItemEntity), typeof(UnitEntityData) }, "CopyitemCopyPrefix");
        }

        /// <summary>
        /// Toggle abilities (issue #14, switch "toggles"): a player's click on a toggle reaches the host. Checked signatures:
        /// MechanicActionBarSlotActivableAbility.OnClick() and MechanicActionBarSlotItem.OnClick() (public, no parameters),
        /// QuickBarButton+&lt;&gt;c__DisplayClass20_0.&lt;InitActivableAbilityButton&gt;b__0() (the quick-bar lambda, internal, no
        /// parameters), ActivatableAbility.set_IsOn(bool value) (public). The UI prefixes and postfixes only mark the click.
        /// </summary>
        static void InstallTogglesHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "toggle abilities, action bar (a player's Power Attack, Rage or performance would not reach the host)", typeof(Kingmaker.UI.UnitSettings.MechanicActionBarSlotActivableAbility), "OnClick", new Type[0], "TogglesClickPrefix", false, "TogglesClickPostfix");
            Hook(harmony, "toggle abilities, item slot", typeof(Kingmaker.UI.UnitSettings.MechanicActionBarSlotItem), "OnClick", new Type[0], "TogglesClickPrefix", true, "TogglesClickPostfix");
            Type togglesQuickBar = typeof(Kingmaker.UI.ActionBar.QuickBarButton).GetNestedType("<>c__DisplayClass20_0", BindingFlags.NonPublic | BindingFlags.Public);
            if (togglesQuickBar != null) Hook(harmony, "toggle abilities, quick bar", togglesQuickBar, "<InitActivableAbilityButton>b__0", new Type[0], "TogglesClickPrefix", true, "TogglesClickPostfix");
            Hook(harmony, "toggle abilities, switching (a player's toggle would not reach the host)", typeof(Kingmaker.UnitLogic.ActivatableAbilities.ActivatableAbility), "set_IsOn", new[] { typeof(bool) }, "TogglesSetPrefix");
        }

        /// <summary>
        /// Thread "abil" (#219, switch "statdamage"): ability score damage and drain are the host's. Both public,
        /// OnTrigger(RulebookEventContext context). The prefix skips the rule on a joined copy whose host sends the
        /// numbers; the postfix only asks for an early look at the units.
        /// </summary>
        static void InstallAbilHooks(HarmonyInstance harmony)
        {
            GameBridge.AbilDealHooked = Hook(harmony, "ability damage and drain (each copy will roll its own)", typeof(Kingmaker.RuleSystem.Rules.RuleDealStatDamage), "OnTrigger", new[] { typeof(RulebookEventContext) }, "AbilOutcomePrefix", false, "AbilOutcomePostfix");
            GameBridge.AbilHealHooked = Hook(harmony, "ability damage healing (each copy will heal its own)", typeof(Kingmaker.RuleSystem.Rules.RuleHealStatDamage), "OnTrigger", new[] { typeof(RulebookEventContext) }, "AbilOutcomePrefix", false, "AbilOutcomePostfix");
        }

        /// <summary>
        /// #217 step 1: the game's auto-pause reads RuleDealDamage.Damage after the rule ran (public void
        /// AutoPauseController.OnEventDidTrigger(RuleDealDamage evt): "low health", then "weapon is ineffective" when
        /// Damage is 0 or less). On a joined copy OutcomePrefix skips RuleDealDamage.OnTrigger, the only setter of Damage,
        /// so every hit there reads 0 and "pause when weapon is ineffective" paused everyone on every hit.
        /// </summary>
        static void InstallAutopauseHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "auto-pause on damage (a joined player's 'weapon is ineffective' pause would stop everyone on every hit)", typeof(Kingmaker.Controllers.AutoPauseController), "OnEventDidTrigger", new[] { typeof(RuleDealDamage) }, "AutopauseDamagePrefix");
            // #217 step 2: private static bool Pause(bool condition, UnitEntityData unit), the one place the controller pauses
            // (true when it set Game.IsPaused). The postfix tells the others, so their pause line says "auto-pause".
            // #450 item 3 (switch "autopausehost"): the same method's prefix keeps a joined copy from pausing on events that
            // are copies of the host's; OnApplicationFocusChanged(bool) (public) marks the one pause that is this player's own.
            Hook(harmony, "auto-pause named (the others' pause line will not say it was the game's auto-pause)", typeof(Kingmaker.Controllers.AutoPauseController), "Pause", new[] { typeof(bool), typeof(UnitEntityData) }, "NothingPrefix", false, "AutopausePausePostfix");
            Hook(harmony, "auto-pause from the host's game (a joined copy's own auto-pause options would pause everyone on copies of the host's events)", typeof(Kingmaker.Controllers.AutoPauseController), "Pause", new[] { typeof(bool), typeof(UnitEntityData) }, "AutopauseHostPrefix");
            Hook(harmony, "auto-pause on focus loss kept as the player's own (with 'Auto-pause from the host's game' on, a joined player's window losing focus would no longer pause)", typeof(Kingmaker.Controllers.AutoPauseController), "OnApplicationFocusChanged", new[] { typeof(bool) }, "AutopauseFocusPrefix");
            // #380 (switch "holdslow"): public void Tick(), which sets TimeController.PlayerTimeScale to 0.6 or 1 every tick.
            Hook(harmony, "hold-to-play speed (another player's hold-to-play key will not slow this copy)", typeof(Kingmaker.Controllers.UnpauseController), "Tick", new Type[0], "NothingPrefix", false, "HoldslowTickPostfix");
        }

        /// <summary>
        /// Part "prone" (#266, switch "pronehost"): a joined copy skips its own trips and knockdowns once the host sends
        /// who lies prone. Both public: RuleCombatManeuver.OnTrigger(RulebookEventContext context) (also patched by the
        /// autonomy loop, whose prefix asks OutcomeLeftToHost) and ContextActionKnockdownTarget.RunAction().
        /// </summary>
        static void InstallProneHooks(HarmonyInstance harmony)
        {
            GameBridge.ProneManeuverHooked = Hook(harmony, "trips and combat maneuvers (each copy will roll its own, a character can be prone on one copy only)", typeof(Kingmaker.RuleSystem.Rules.RuleCombatManeuver), "OnTrigger", new[] { typeof(RulebookEventContext) }, "ProneManeuverPrefix");
            GameBridge.ProneKnockdownHooked = Hook(harmony, "knockdowns (each copy will knock down on its own)", typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionKnockdownTarget), "RunAction", new Type[0], "ProneKnockdownPrefix");
        }

        /// <summary>
        /// Issue #384 (switch "inspecthost"): a joined copy rolls no knowledge check on monsters of its own once the host
        /// sends its values. Checked signature (2.1.7b): InspectUnitsManager.TryMakeKnowledgeCheck(UnitEntityData unit),
        /// public, not virtual; called by InspectUnitsController.Tick and DescriptionBuilder.UnitInspect. Nothing else hooks it.
        /// </summary>
        static void InstallInspectHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "knowledge checks on monsters (each copy will roll its own and show different enemy info)", typeof(Kingmaker.Inspect.InspectUnitsManager), "TryMakeKnowledgeCheck", new[] { typeof(UnitEntityData) }, "InspectPrefix");
        }

        /// <summary>
        /// Issue #367 (switch "killhost"): a joined copy leaves save-or-die kills to the host. Checked signature (2.1.7b):
        /// ContextActionKillTarget.RunAction(), public override, no parameters. Nothing else hooks it (the autonomy log asks
        /// ActionLeftToHost, which asks the same rule).
        /// </summary>
        static void InstallKillhostHooks(HarmonyInstance harmony)
        {
            GameBridge.KillhostHooked = Hook(harmony, "save-or-die kills (each copy will kill by its own save, a unit can die on one copy only)", typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionKillTarget), "RunAction", new Type[0], "KillhostPrefix");
        }

        /// <summary>
        /// Issue #366 (switch "savebuffhost"): a joined copy leaves buffs its own saving throw decides to the host. Checked
        /// signatures (2.1.7b), all public override, no parameters: ContextActionConditionalSaved.RunAction(),
        /// ContextActionApplyBuff.RunAction(), ContextActionRemoveBuff.RunAction(). Nothing else hooks them.
        /// </summary>
        static void InstallSavebuffHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "save branches (buffs a saving throw decides cannot be told apart)", typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionConditionalSaved), "RunAction", new Type[0], "SavebuffBranchPrefix", false, "SavebuffBranchPostfix");
            GameBridge.SavebuffApplyHooked = Hook(harmony, "buffs applied (each copy will apply its own save's buffs)", typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionApplyBuff), "RunAction", new Type[0], "SavebuffApplyPrefix");
            GameBridge.SavebuffRemoveHooked = Hook(harmony, "buffs removed (each copy will remove by its own save)", typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionRemoveBuff), "RunAction", new Type[0], "SavebuffRemovePrefix");
            // #370/#387: random picks in spells. Their namespace was not read from the 2.1.7b IL (guessed: the one of
            // ContextActionConditionalSaved); RunAction() is public override, no parameters (docs/research/scripted-actions.md).
            // A type that is not there is a failed hook like any other: buffs it picks then stay this copy's own.
            Type randomize = typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionConditionalSaved).Assembly.GetType("Kingmaker.UnitLogic.Mechanics.Actions.ContextActionRandomize");
            Type randomAround = typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionConditionalSaved).Assembly.GetType("Kingmaker.UnitLogic.Mechanics.Actions.ContextActionOnRandomTargetsAround");
            Type randomArea = typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionConditionalSaved).Assembly.GetType("Kingmaker.UnitLogic.Mechanics.Actions.ContextActionOnRandomAreaTarget");
            Hook(harmony, "random branches in spells (buffs of another branch than the host's)", randomize, "RunAction", new Type[0], "SavebuffRandomPrefix", false, "SavebuffRandomPostfix");
            Hook(harmony, "random targets around (buffs on other units than the host's)", randomAround, "RunAction", new Type[0], "SavebuffRandomPrefix", false, "SavebuffRandomPostfix");
            Hook(harmony, "random target in an area (buffs on another unit than the host's)", randomArea, "RunAction", new Type[0], "SavebuffRandomPrefix", false, "SavebuffRandomPostfix");
            // Game data scan row 8, checked in 2.1.7b: ContextActionSkillCheck.RunAction() (public override; a RuleSkillCheck
            // with this copy's dice picks Success or Failure) counts as a random pick; Demoralize.RunAction() (a RuleSkillCheck,
            // then UnitHelper.AddBuff) is skipped whole on a joined copy for a target whose buffs the corrections carry.
            Hook(harmony, "skill checks in spells (buffs of another branch than the host's)", typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionSkillCheck), "RunAction", new Type[0], "SavebuffRandomPrefix", false, "SavebuffRandomPostfix");
            Hook(harmony, "Demoralize (Shaken on one copy only)", typeof(Kingmaker.UnitLogic.Mechanics.Actions.Demoralize), "RunAction", new Type[0], "SavebuffDemoralizePrefix");
        }

        /// <summary>
        /// Thread "stealth" (#216, switch "stealthhost"): who is hidden is the host's. Checked signature (2.1.7b):
        /// UnitStealthController.TickUnit(UnitEntityData unit), public, not virtual, the only place that rolls stealth and
        /// spotting. The prefix skips it on a joined copy that has a fresh set from the host; nothing else hooks it.
        /// </summary>
        static void InstallStealthHooks(HarmonyInstance harmony)
        {
            GameBridge.StealthHooked = Hook(harmony, "stealth rolls (each copy would roll its own stealth and spotting)", typeof(Kingmaker.Controllers.Units.UnitStealthController), "TickUnit", new[] { typeof(UnitEntityData) }, "StealthTickUnitPrefix");
        }

        /// <summary>
        /// Thread "confuse" (#218 step 2, switch "confusionhost"): protected override void
        /// UnitConfusionController.TickOnUnit(UnitEntityData unit), checked in 2.1.7b. The prefix skips it on a joined copy
        /// for a confused unit; the postfix sends the host's new rounds. Both do nothing with the switch off.
        /// </summary>
        static void InstallConfuseHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "confusion rounds (each copy will roll its own)", typeof(Kingmaker.Controllers.Units.UnitConfusionController), "TickOnUnit", new[] { typeof(UnitEntityData) }, "ConfuseTickPrefix", false, "ConfuseTickPostfix");
        }

        static void InstallDualownerHooks(HarmonyInstance harmony)
        {
            // Wildcards twins (switch "dualowner"), checked in 2.1.7b: public void UnitPartDualCompanion.SwitchOut().
            // Never blocks; the host gives the twin that came in to the player whose twin went out.
            Hook(harmony, "the twins' switch (the sister who comes in would become the host's)", typeof(Kingmaker.UnitLogic.Parts.UnitPartDualCompanion), "SwitchOut", new Type[0], "NothingPrefix", false, "DualownerSwitchOutPostfix");
        }

        static void InstallPoolsyncHooks(HarmonyInstance harmony)
        {
            // Game data scan row 4 (switch "poolsync"), checked in 2.1.7b: public void SummonPool.Register(UnitEntityData unit).
            // Never blocks; the host notes which pools a unit joined.
            Hook(harmony, "summon pools (a unit made for the host would join no pool on the others)", typeof(Kingmaker.AreaLogic.SummonPool.SummonPool), "Register", new[] { typeof(UnitEntityData) }, "NothingPrefix", false, "PoolsyncRegisterPostfix");
        }

        static void InstallItemtrigHooks(HarmonyInstance harmony)
        {
            // Game data scan row 11 (switch "itemtrig"), checked in 2.1.7b: public void ItemTrigger.HandleItemsAdded /
            // HandleItemsRemoved(ItemsCollection collection, ItemEntity item, int count). False skips a joined copy's own firing.
            Hook(harmony, "item triggers (story actions when an item enters the party's inventory would run on corrections here)", typeof(Kingmaker.Designers.EventConditionActionSystem.Events.ItemTrigger), "HandleItemsAdded", new[] { typeof(Kingmaker.Items.ItemsCollection), typeof(Kingmaker.Items.ItemEntity), typeof(int) }, "ItemtrigAddedPrefix");
            Hook(harmony, "item triggers (story actions when an item leaves the party's inventory would run on corrections here)", typeof(Kingmaker.Designers.EventConditionActionSystem.Events.ItemTrigger), "HandleItemsRemoved", new[] { typeof(Kingmaker.Items.ItemsCollection), typeof(Kingmaker.Items.ItemEntity), typeof(int) }, "ItemtrigRemovedPrefix");
        }

        static void InstallGuardhostHooks(HarmonyInstance harmony)
        {
            // Scene scan row 4 (switch "guardhost"), checked in 2.1.7b: protected override void
            // UnitGuardController.TickOnUnit(UnitEntityData unit). False skips a joined copy's guard; the host names detections.
            Hook(harmony, "level guards (a joined copy's guard would spot the party and start a fight there only)", typeof(Kingmaker.Controllers.Units.UnitGuardController), "TickOnUnit", new[] { typeof(UnitEntityData) }, "GuardhostTickPrefix", false, "GuardhostTickPostfix");
        }

        static void InstallSpawnpickHooks(HarmonyInstance harmony)
        {
            // Scene scan row 3 (switch "spawnpicks"), checked in 2.1.7b: public UnitEntityData UnitSpawner.Spawn(). Never
            // blocks; the prefix and postfix mark the spawner whose SpawnActions run inside.
            Hook(harmony, "spawner picks (a random pick in a spawner's actions would pair by run order)", typeof(Kingmaker.View.Spawners.UnitSpawner), "Spawn", new Type[0], "SpawnpickSpawnPrefix", false, "SpawnpickSpawnPostfix");
        }

        static void InstallLoottrigHooks(HarmonyInstance harmony)
        {
            // Scene scan High risk (switch "loottrig"), checked in 2.1.7b: public void LootComponent.HandleItemsRemoved(ItemsCollection
            // collection, ItemEntity item, int count) and private void LootComponent.OnLootClosed(). A joined copy skips the
            // container's own lists (the host runs them); the host names what ran.
            Hook(harmony, "loot container scripts (a chest's item-taken actions would run on every copy)", typeof(Kingmaker.View.MapObjects.LootComponent), "HandleItemsRemoved", new[] { typeof(Kingmaker.Items.ItemsCollection), typeof(Kingmaker.Items.ItemEntity), typeof(int) }, "LoottrigTakenPrefix", false, "LoottrigTakenPostfix");
            Hook(harmony, "loot container scripts (a chest's window-closed actions would run only on the copy that looted it)", typeof(Kingmaker.View.MapObjects.LootComponent), "OnLootClosed", new Type[0], "LoottrigClosedPrefix", false, "LoottrigClosedPostfix");
        }

        static void InstallSavekeepHooks(HarmonyInstance harmony)
        {
            // Thread "savekeep" (switch "savekeep"), checked in 2.1.7b: public void Player.TurnOff(), public void Player.TurnOn(),
            // public static void UberDebug.LogException(Exception, UnityEngine.Object) (Assembly-CSharp-firstpass; the one-argument
            // overload the save calls is 8 IL bytes that only call this one, small enough for Mono to inline, so it is not hooked). A save whose thread fails leaves
            // Player.CrossSceneState null and the game drops to the main menu; the guard puts the party state back.
            Hook(harmony, "game saves (a failed save thread left the party's state gone and dropped the game to the menu)", typeof(Kingmaker.Player), "TurnOff", new Type[0], "NothingPrefix", false, "SavekeepTurnOffPostfix");
            Hook(harmony, "game saves, the end (puts back the party's state a failed save thread lost)", typeof(Kingmaker.Player), "TurnOn", new Type[0], "SavekeepTurnOnPrefix");
            Hook(harmony, "game saves, their errors (named in the mod's log; the game keeps them in its own log only)", typeof(UberDebug), "LogException", new[] { typeof(Exception), typeof(UnityEngine.Object) }, "SavekeepExceptionPrefix", true);
        }

        static void InstallDrainwakeHooks(HarmonyInstance harmony)
        {
            // Thread "drainwake" (switch "drainwake"), checked in 2.1.7b: public static void
            // UnitReturnToConsciousController.MakeUnitConscious(UnitEntityData unit) (554 IL bytes). Its loop over the unit's
            // negative levels never ends when only permanent ones are left (the game hangs); the prefix takes them down first.
            Hook(harmony, "standing up a unit killed by negative levels (the game's own loop hangs on permanent levels)", typeof(Kingmaker.Controllers.Units.UnitReturnToConsciousController), "MakeUnitConscious", new[] { typeof(UnitEntityData) }, "DrainwakePrefix");
        }

        static void InstallObstacleguardHooks(HarmonyInstance harmony)
        {
            // Thread "obstacleguard" (switch "obstacleguard"), checked in 2.1.7b: private static void
            // ObstaclesHelper.TryConnectUnits(UnitMovementAgentBase, UnitMovementAgentBase) (208 IL bytes) reads both units'
            // EntityData.Descriptor.Faction with only the view null-checked; a load disposes units' data before their agents'
            // OnDisable re-groups them, and it throws. The prefix skips the call only for a unit already torn down.
            Hook(harmony, "re-grouping standing units (the game throws on a unit a load already took down)", typeof(Kingmaker.View.ObstaclesHelper), "TryConnectUnits", new[] { typeof(Kingmaker.View.UnitMovementAgentBase), typeof(Kingmaker.View.UnitMovementAgentBase) }, "ObstacleguardPrefix");
        }

        static void InstallCharlistguardHooks(HarmonyInstance harmony)
        {
            // Thread "charlistguard" (switch "charlistguard"), checked in 2.1.7b: private void Player.UpdateCharacterLists()
            // (188 IL bytes) reads PartyCharacters and CrossSceneState without a null check, and private void
            // Player.AddCharacterToLists(UnitEntityData) (226 IL bytes) reads unit.Descriptor.IsPet without one; both throw
            // while a joined copy loads the host's save (soak 2026-12-17). The prefixes skip only what would throw.
            Hook(harmony, "rebuilding the party lists (the game throws on a player or unit a load took down)", typeof(Kingmaker.Player), "UpdateCharacterLists", Type.EmptyTypes, "CharlistRebuildPrefix", postfix: "CharlistRebuildPostfix");
            Hook(harmony, "adding a unit to the party lists (the game throws on a unit a load took down)", typeof(Kingmaker.Player), "AddCharacterToLists", new[] { typeof(UnitEntityData) }, "CharlistAddPrefix");
            // LootWindowController.Update() (157 IL bytes) reads EncumbranceHelper.GetPartyCarryingCapacity(null) and Player.Party
            // every frame; with the window left open across a load both throw (soak 2026-12-17, load probe). Skipped while loading.
            Hook(harmony, "the loot window's frame update during a load (the game throws reading the party being taken down)", typeof(Kingmaker.UI.Loot.LootWindowController), "Update", Type.EmptyTypes, "CharlistLootUpdatePrefix");
        }

        static void InstallPartyselHooks(HarmonyInstance harmony)
        {
            // Risk S9 (switch "partysel"), checked in 2.1.7b: public override void ShowPartySelection.RunAction().
            // False skips the story's party screen on a joined copy; the host only notes it.
            Hook(harmony, "story party screen (a joined copy would pick its own party)", typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.ShowPartySelection), "RunAction", new Type[0], "PartyselPrefix");
        }

        static void InstallScenesetsHooks(HarmonyInstance harmony)
        {
            // Thread "scenesets" (src/Scenesets.cs), checked in the 2.1.7b IL: public bool BlueprintAreaPart.AdditionalDynamicEntry.Check()
            // is the only place an area's extra scene is asked for (by the loader, the sound banks and ChangeableDynamicIsLoaded);
            // protected override bool IsDLCEnabled.CheckCondition() reads this copy's DLC. Host: DLC scenes only from the DLC
            // every copy has; joined copy: the host's pick.
            Hook(harmony, "area scene picked (each copy picks an area's extra scenes from its own DLC, party and flags)", typeof(Kingmaker.Blueprints.Area.BlueprintAreaPart.AdditionalDynamicEntry), "Check", new Type[0], "SceneEntryCheckPrefix", false, "SceneEntryCheckPostfix");
            Hook(harmony, "DLC asked while an area scene is picked (a DLC only the host has adds units on the host only)", typeof(Kingmaker.Designers.EventConditionActionSystem.Conditions.IsDLCEnabled), "CheckCondition", new Type[0], "NothingPrefix", false, "SceneDlcCheckPostfix");
            // Review H3: public void Game.ReloadAreaMechanic(bool) and public override void ReloadMechanic.RunAction() (a story
            // step; runs on every copy on its own schedule). A joined copy's reload before the host's new list keeps its own picks.
            Hook(harmony, "area reloaded here (a joined copy reloading before the host's new scene list would be forced to the old one)", typeof(Kingmaker.Game), "ReloadAreaMechanic", new[] { typeof(bool) }, "SceneReloadPrefix");
            Hook(harmony, "story step reloads the area (a joined copy reloading before the host's new scene list would be forced to the old one)", typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.ReloadMechanic), "RunAction", new Type[0], "SceneReloadPrefix");
        }

        static void InstallDlgactorHooks(HarmonyInstance harmony)
        {
            // Risk walkthrough-middle 7 (switch "dlgactor"), checked in 2.1.7b: public UnitEntityData CharacterSelection.SelectUnit(
            // BlueprintAnswer answer, UnitEntityData manualSelection, bool forceManual). The host notes a Random answer's draw; a
            // joined copy playing the host's answer returns the host's unit.
            Hook(harmony, "random speakers of conversation answers (each copy would pick its own)", typeof(Kingmaker.DialogSystem.CharacterSelection), "SelectUnit", new[] { typeof(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer), typeof(UnitEntityData), typeof(bool) }, "DlgactorSelectPrefix", false, "DlgactorSelectPostfix");
        }

        static void InstallFlagechoHooks(HarmonyInstance harmony)
        {
            // Switch "flagecho" (src/Flagecho.cs), checked in the 2.1.7b IL: IncrementFlagValue.RunAction() unlocks the flag and adds
            // its Value. A joined copy skips its own increment when the host's flag copy already brought that raise.
            Type inc = typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.IncrementFlagValue);
            Hook(harmony, "counter flag increments (a joined copy may count the host's raise twice)", inc, "RunAction", Type.EmptyTypes, "FlagIncrementPrefix");
        }

        static void InstallZonesyncHooks(HarmonyInstance harmony)
        {
            // Switch "zonehost" (src/Zonesync.cs), checked in the 2.1.7b IL: private void ScriptZone.AddUnit(UnitEntityData unit)
            // and private void ScriptZone.RemoveUnit(UnitEntityData unit) are the only places a script zone is entered or
            // left (from CheckUnit and HandleUnitDestroyed). Host: sends; joined copy: its own calls are skipped.
            Type zone = typeof(Kingmaker.View.MapObjects.SriptZones.ScriptZone);
            Hook(harmony, "script zone entered (each copy will decide from its own positions)", zone, "AddUnit", new[] { typeof(UnitEntityData) }, "ZoneAddPrefix");
            Hook(harmony, "script zone left (each copy will decide from its own positions)", zone, "RemoveUnit", new[] { typeof(UnitEntityData) }, "ZoneRemovePrefix");
            // Review 2026-12-08: the zone's own TriggerConditions are checked once, on the host, and the joined copy runs the
            // actions by the host's verdict (private void OnUnitEnter/OnUnitExit(UnitEntityData), 2.1.7b IL).
            Hook(harmony, "script zone actions (each copy will check the zone's conditions against its own state)", zone, "OnUnitEnter", new[] { typeof(UnitEntityData) }, "ZoneEnterActionsPrefix");
            Hook(harmony, "script zone actions (each copy will check the zone's conditions against its own state)", zone, "OnUnitExit", new[] { typeof(UnitEntityData) }, "ZoneExitActionsPrefix");
        }

        static void InstallHealthtrigHooks(HarmonyInstance harmony)
        {
            // Issue #386, checked in 2.1.7b: public void HandleDamageDealt(RuleDealDamage dealDamage) on the three unit
            // triggers, public void DamageToMapObjectTrigger.Trigger(RuleDealDamage dealDamage), public void ActionList.Run().
            // The host only notes and sends; nothing is skipped (the prefixes return void).
            Hook(harmony, "health triggers (a boss phase on the host would not happen on the others)", typeof(Kingmaker.Designers.EventConditionActionSystem.Events.UnitHealthTrigger), "HandleDamageDealt", new[] { typeof(RuleDealDamage) }, "HealthtrigPrefix", false, "HealthtrigPostfix");
            Hook(harmony, "health triggers, evaluated unit (a boss phase on the host would not happen on the others)", typeof(Kingmaker.Designers.EventConditionActionSystem.Events.EvaluatedUnitHealthTrigger), "HandleDamageDealt", new[] { typeof(RuleDealDamage) }, "HealthtrigPrefix", false, "HealthtrigPostfix");
            Hook(harmony, "damage type triggers (their actions on the host would not happen on the others)", typeof(Kingmaker.Designers.EventConditionActionSystem.Events.DamageTypeTrigger), "HandleDamageDealt", new[] { typeof(RuleDealDamage) }, "HealthtrigPrefix", false, "HealthtrigPostfix");
            Hook(harmony, "damage to map objects (a wall broken on the host would stand on the others)", typeof(Kingmaker.Designers.EventConditionActionSystem.Events.DamageToMapObjectTrigger), "Trigger", new[] { typeof(RuleDealDamage) }, "HealthtrigPrefix", false, "HealthtrigPostfix");
            Hook(harmony, "health triggers, their action lists (a boss phase on the host would not happen on the others)", typeof(Kingmaker.ElementsSystem.ActionList), "Run", new Type[0], "HealthtrigListPrefix");
        }

        /// <summary>
        /// Thread "pit" (#262, switch "pithost"), checked in 2.1.7b: UnitInPitController's protected override
        /// TickOnUnit(UnitEntityData unit) and its private statics ReflexCheck(UnitPartInPit unitInPit) and
        /// TryClimbOut(UnitPartInPit unitInPit). All do nothing with the switch off.
        /// </summary>
        /// <summary>
        /// Part "areahost" (#368 step 2, switch "areahost", opt-in), checked in 2.1.7b: AreaEffectEntityData.
        /// TryOvercomeSpellResistance(UnitEntityData unit) (private, bool). The prefix skips it on a joined copy only when
        /// it forces the host's result (or holds the unit outside); the postfix runs on both copies.
        /// </summary>
        static void InstallAreadecideHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "dispel magic (each copy will roll its own)", typeof(Kingmaker.RuleSystem.Rules.RuleDispelMagic), "OnTrigger", new[] { typeof(RulebookEventContext) }, "DispelPrefix", false, "DispelPostfix");
            Hook(harmony, "dispel magic buff removal (each copy will roll its own)", typeof(Kingmaker.UnitLogic.Buffs.Buff), "Remove", new Type[0], "DispelBuffRemovePrefix");
            Hook(harmony, "dispel magic area end (each copy will roll its own)", typeof(AreaEffectEntityData), "ForceEnd", new Type[0], "DispelAreaEndPrefix");
            // Quiet: without it the postfix removes what the host removed itself, so a failure must not switch dispelhost off.
            Hook(harmony, "dispel magic result follows the host's", typeof(Kingmaker.RuleSystem.Rules.RuleDispelMagic), "get_Success", new Type[0], "DispelSuccessPrefix", true);
            Hook(harmony, "random conversation cues (each copy will pick its own)", typeof(Kingmaker.DialogSystem.CueSelection), "Select", new Type[0], "DialogcuePrefix", false, "DialogcuePostfix");
            Hook(harmony, "single-target spell resistance (each copy will roll its own)", typeof(Kingmaker.RuleSystem.Rules.RuleSpellResistanceCheck), "OnTrigger", new[] { typeof(RulebookEventContext) }, "SrCheckPrefix", false, "SrCheckPostfix");
            Hook(harmony, "area spell resistance (each copy will roll its own)", typeof(AreaEffectEntityData), "TryOvercomeSpellResistance", new[] { typeof(UnitEntityData) }, "AreaSrPrefix", false, "AreaSrPostfix");
            // Switch "srwait" (src/Srwait.cs): private static AbilityExecutionProcess.DoApplyEffect(AbilityExecutionContext context, TargetWrapper target, AbilityApplyEffect applyEffect), 2.1.7b IL.
            Hook(harmony, "spell effects wait for the host's spell resistance result (a joined player's own spell would roll its own first)", typeof(Kingmaker.Controllers.AbilityExecutionProcess), "DoApplyEffect",
                new[] { typeof(Kingmaker.UnitLogic.Abilities.AbilityExecutionContext), typeof(Kingmaker.Utility.TargetWrapper), typeof(Kingmaker.UnitLogic.Abilities.Components.Base.AbilityApplyEffect) }, "SrWaitPrefix");
        }

        /// <summary>
        /// Issue #374 (switch "dlcimporthost"), checked in 2.1.7b: SaveInjectorInGameViewModel.HandleImportFromDLC(DlcType
        /// dlc, List&lt;SaveInfo&gt; saves) and InGameUiStaticPartContext.HandleImportFromDLC(DlcType dlc, List&lt;SaveInfo&gt;
        /// possibleSaves) (both public virtual, the handlers of the event Game.MaybeSuggestDLCImport raises);
        /// DlcRoot.DlcImportSettings.DoImport(SaveInfo save) and CancelImport() (public). Skipped on a joined copy only.
        /// </summary>
        static void InstallDlcimportHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "DLC import window (player 2 could import from their own saves alone)", typeof(Kingmaker.UI.SaveLoadWindow.SaveInjectorInGameViewModel), "HandleImportFromDLC", new[] { typeof(Kingmaker.Blueprints.Root.DlcType), typeof(List<Kingmaker.EntitySystem.Persistence.SaveInfo>) }, "DlcOfferPrefix");
            Hook(harmony, "DLC import window, console layout (player 2 could import from their own saves alone)", typeof(Kingmaker.UI._ConsoleUI.Context.InGame.InGameUiStaticPartContext), "HandleImportFromDLC", new[] { typeof(Kingmaker.Blueprints.Root.DlcType), typeof(List<Kingmaker.EntitySystem.Persistence.SaveInfo>) }, "DlcOfferPrefix", true);
            Type settings = typeof(Kingmaker.Blueprints.Root.DlcRoot.DlcImportSettings);
            Hook(harmony, "DLC import (player 2 could import from their own saves alone)", settings, "DoImport", new[] { typeof(Kingmaker.EntitySystem.Persistence.SaveInfo) }, "DlcDoImportPrefix");
            Hook(harmony, "DLC import declined (player 2's copy alone would remember it)", settings, "CancelImport", new Type[0], "DlcCancelImportPrefix");
        }

        /// <summary>
        /// Part "areafollow" (#368, switch "areafollow", opt-in), checked in 2.1.7b: AreaEffectEntityData.ShouldUnitBeInside(UnitEntityData
        /// unit) (private, bool; only UpdateSingleUnit calls it). A postfix only: on a joined copy it replaces the answer with
        /// the host's for an area paired with one of the host's (src/Arealist.cs); nothing is skipped.
        /// </summary>
        static void InstallArealistHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "who is inside area effects (each copy will decide from its own positions)", typeof(AreaEffectEntityData), "ShouldUnitBeInside", new[] { typeof(UnitEntityData) }, "NothingPrefix", false, "AreaInsidePostfix");
        }

        /// <summary>
        /// Thread "fizzle" (#324 item 3, switch "fizzlehost", opt-in), checked in 2.1.7b: UnitUseAbility.
        /// MakeConcentrationCheck(RuleDealDamage damage) (public) and MakeConcentrationCheckIfCastingIsDifficult()
        /// (private). The prefixes skip them on a joined copy only, with the switch on: the host's result is used.
        /// </summary>
        static void InstallFizzleHooks(HarmonyInstance harmony)
        {
            Type cast = typeof(Kingmaker.UnitLogic.Commands.UnitUseAbility);
            Hook(harmony, "concentration while casting (each copy will roll its own)", cast, "MakeConcentrationCheck", new[] { typeof(RuleDealDamage) }, "FizzleCheckPrefix");
            Hook(harmony, "concentration for a difficult cast (each copy will roll its own)", cast, "MakeConcentrationCheckIfCastingIsDifficult", new Type[0], "FizzleDifficultPrefix");
        }

        /// <summary>
        /// Issue #351 (switch "cloudskip"). SteamSavesReplicator: member names from the issue's IL reading (RegisterSave(SaveInfo),
        /// DeleteSave(SaveInfo), PullUpdates()), not checked against the dll here; its namespace is not known, so the type is found
        /// by name in the game's assembly. The SaveInfo parameter is taken as __0 (its name is not known). PullUpdates is quiet when missing.
        /// </summary>
        static void InstallCloudskipHooks(HarmonyInstance harmony)
        {
            // The full name is a GUESS (the scanner of tools/hook-inventory reads it; a wrong one shows there); the search by name is the fallback.
            Type rep = typeof(Kingmaker.Game).Assembly.GetType("Kingmaker.EntitySystem.Persistence.SteamSavesReplicator");
            if (rep == null) foreach (Type t in typeof(Kingmaker.Game).Assembly.GetTypes()) if (t.Name == "SteamSavesReplicator") { rep = t; break; }
            if (rep == null) throw new MissingMethodException("SteamSavesReplicator not found in the game's assembly");
            Type info = typeof(Kingmaker.EntitySystem.Persistence.SaveInfo);
            Hook(harmony, "Steam Cloud upload of the mod's co-op saves", rep, "RegisterSave", new[] { info }, "CloudRegisterPrefix");
            Hook(harmony, "Steam Cloud delete of the mod's co-op saves", rep, "DeleteSave", new[] { info }, "CloudDeletePrefix");
            Hook(harmony, "Steam Cloud download on a test copy", rep, "PullUpdates", new Type[0], "CloudPullPrefix", true);
        }

        /// <summary>
        /// Thread "reward" (switch "rewardhost"), checked in 2.1.7b: public void ActionList.Run() (no parameters), also
        /// hooked by "autonomy" and "healthtrig" with their own patches. Prefix and postfix only mark the outermost list;
        /// nothing is skipped.
        /// </summary>
        static void InstallRewardHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "scripted rewards on a joined copy (each would be reported to the host as a pick-up)", typeof(Kingmaker.ElementsSystem.ActionList), "Run", new Type[0], "RewardListPrefix", false, "RewardListPostfix");
        }

        static void InstallD20chanceHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "d20 replacement chance of buffs such as the Lantern King's curse (each copy will draw its own)", typeof(Kingmaker.Designers.Mechanics.Facts.ModifyD20), "OnEventAboutToTrigger", new[] { typeof(Kingmaker.RuleSystem.Rules.RuleRollD20) }, "D20ChancePrefix", false, "D20ChancePostfix");
        }

        /// <summary>
        /// Beneath the Stolen Lands, switch "packdeath" (src/Packdeath.cs), checked in 2.1.7b: public virtual void
        /// UnitPartEndlessDungeon.HandleUnitBecameFinallyDead(UnitEntityData unit) on an internal class (found by name; a
        /// game without it is a failed hook like any other). The prefix skips it on a joined copy for the part's own unit;
        /// the host's postfix asks for a save when it spawned loot, a rest icon or a portal, or added a vendor slot.
        /// </summary>
        static void InstallPackdeathHooks(HarmonyInstance harmony)
        {
            Type part = typeof(Kingmaker.Game).Assembly.GetType("Kingmaker.Dungeon.Units.UnitPartEndlessDungeon");
            Hook(harmony, "dungeon pack deaths (each copy would spawn its own loot, rest icon and portal)", part, "HandleUnitBecameFinallyDead", new[] { typeof(UnitEntityData) }, "PackdeathPrefix", false, "PackdeathPostfix");
        }

        static void InstallPitHooks(HarmonyInstance harmony)
        {
            Type pit = typeof(Kingmaker.Controllers.Units.UnitInPitController);
            Hook(harmony, "pit creatures (the host's saves and climbs)", pit, "TickOnUnit", new[] { typeof(UnitEntityData) }, "PitTickPrefix", false, "PitTickPostfix");
            Hook(harmony, "pit Reflex save (each copy will roll its own)", pit, "ReflexCheck", new[] { typeof(Kingmaker.UnitLogic.Parts.UnitPartInPit) }, "PitReflexPrefix");
            Hook(harmony, "pit climb (each copy will roll its own)", pit, "TryClimbOut", new[] { typeof(Kingmaker.UnitLogic.Parts.UnitPartInPit) }, "PitClimbPrefix");
        }

        /// <summary>
        /// Thread "hostlist" (#388, switch "hostlists", opt-in), checked in 2.1.7b: InteractionSkillCheck.OnInteract(UnitEntityData
        /// user) (protected override), TrapObjectView.TriggerTrap(UnitEntityData triggeringUnit) (private) and
        /// TrapObjectView.Interact(UnitEntityData user) (public). Host postfixes only; nothing is skipped.
        /// </summary>
        static void InstallHostlistHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "host lists: skill-check objects (a joined copy would not hear what the host's object did)", typeof(Kingmaker.View.MapObjects.InteractionSkillCheck), "OnInteract", new[] { typeof(UnitEntityData) }, "NothingPrefix", false, "HostlistSkillCheckPostfix");
            Hook(harmony, "host lists: traps going off", typeof(TrapObjectView), "TriggerTrap", new[] { typeof(UnitEntityData) }, "NothingPrefix", false, "HostlistTrapPostfix");
            Hook(harmony, "host lists: traps disarmed", typeof(TrapObjectView), "Interact", new[] { typeof(UnitEntityData) }, "HostlistDisarmPrefix", false, "HostlistDisarmPostfix");
        }

        /// <summary>
        /// Thread "scriptroll" (#376, #387, #370 script side; switch "scriptrolls", opt-in), checked in 2.1.7b: the public
        /// overrides RollSkillCheck.RunAction(), RollPartySkillCheck.RunAction(), RandomAction.RunAction() and
        /// RandomPartyUnit.GetValue(), and RulePartySkillCheck.OnTrigger(RulebookEventContext context). A RollSkillCheck's
        /// own RuleSkillCheck goes through the core skill-check hook. All do nothing with the switch off.
        /// </summary>
        /// <summary>
        /// Part "scenestep" (game-data scan row 2; switch "scenesteps"), checked in 2.1.7b: the private
        /// CutscenePlayerData.TrackData.StartNextCommand(), and the public CutscenePlayerData.GateData.Activate() and
        /// GateData.StopExtraTracksOnStart(), all without parameters. All do nothing with the switch off.
        /// </summary>
        static void InstallScenestepHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "cutscene steps (a joined copy plays each cutscene at its own pace, with its own random waits)", typeof(CutscenePlayerData.TrackData), "StartNextCommand", new Type[0], "SceneNextPrefix", false, "SceneNextPostfix");
            Hook(harmony, "cutscene gate openings (cutscene steps cannot be paired with the host's)", typeof(CutscenePlayerData.GateData), "Activate", new Type[0], "SceneGateActivatePrefix", false, "SceneGateActivatePostfix");
            Hook(harmony, "cutscene track picks (each copy will pick its own branch of a cutscene)", typeof(CutscenePlayerData.GateData), "StopExtraTracksOnStart", new Type[0], "SceneGatePickPrefix", false, "SceneGatePickPostfix");
        }

        static void InstallScriptrollHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "scripted skill checks (each copy will roll its own outside conversations)", typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.RollSkillCheck), "RunAction", new Type[0], "ScriptCheckPrefix", false, "ScriptCheckPostfix");
            Hook(harmony, "scripted party skill checks (each copy will roll its own outside conversations)", typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.RollPartySkillCheck), "RunAction", new Type[0], "ScriptPartyActionPrefix", false, "ScriptCheckPostfix");
            Hook(harmony, "party skill check result (each copy will roll its own outside conversations)", typeof(Kingmaker.RuleSystem.Rules.RulePartySkillCheck), "OnTrigger", new[] { typeof(RulebookEventContext) }, "ScriptPartyRulePrefix", false, "ScriptPartyRulePostfix");
            Hook(harmony, "scripted random branches (each copy will pick its own)", typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.RandomAction), "RunAction", new Type[0], "ScriptRandomPrefix");
            Hook(harmony, "area scripts with random picks (a joined copy would run them before the host's picks come)", typeof(Kingmaker.Designers.EventConditionActionSystem.Events.ActivateTrigger), "OnFactActivate", new Type[0], "TriggerHoldPrefix");
            Hook(harmony, "random party member in scripts (each copy will pick its own)", typeof(Kingmaker.Designers.EventConditionActionSystem.Evaluators.RandomPartyUnit), "GetValue", new Type[0], "ScriptPartyUnitPrefix", false, "ScriptPartyUnitPostfix");
        }

        /// <summary>
        /// Scripted rolls inside an area effect's round (src/Arearound.cs; switch "scriptrolls"), checked in 2.1.7b: the
        /// public BlueprintAbilityAreaEffect.HandleRound(MechanicsContext context, AreaEffectEntityData areaEffect), called
        /// once per area and round. The round is counted with the switch off too (both copies keep the same count).
        /// </summary>
        static void InstallArearoundHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "area effect rounds (a random pick inside one would be paired with the wrong round)", typeof(Kingmaker.UnitLogic.Abilities.Blueprints.BlueprintAbilityAreaEffect), "HandleRound", new[] { typeof(Kingmaker.UnitLogic.Mechanics.MechanicsContext), typeof(AreaEffectEntityData) }, "ArearoundRoundPrefix", false, "ArearoundRoundPostfix");
        }

        /// <summary>
        /// Step 3 of #41 (switch "clogquiet"): a joined copy's own attack line and floating attack and save texts, rolled
        /// with dice the host ignores, are held back while the host's results arrive. All public in 2.1.7b, parameter
        /// names as in the game: BattleLogManager.HandleAttackHitRoll(RuleAttackRoll rollAttackHit),
        /// CombatTextManager.HandleAttackHitRoll(RuleAttackRoll rollAttackHit), CombatTextManager.OnEventDidTrigger(RuleSavingThrow evt).
        /// </summary>
        static void InstallClogHooks(HarmonyInstance harmony)
        {
            GameBridge.ClogLogAttackHooked = Hook(harmony, "attack lines in the combat log (a joined player would see their own dice)", typeof(Kingmaker.UI.Log.BattleLogManager), "HandleAttackHitRoll", new[] { typeof(Kingmaker.RuleSystem.Rules.RuleAttackRoll) }, "ClogLogAttackPrefix");
            GameBridge.ClogTextAttackHooked = Hook(harmony, "floating miss texts (a joined player would see their own dice)", typeof(Kingmaker.UI.CombatText.CombatTextManager), "HandleAttackHitRoll", new[] { typeof(Kingmaker.RuleSystem.Rules.RuleAttackRoll) }, "ClogTextAttackPrefix");
            GameBridge.ClogTextSaveHooked = Hook(harmony, "floating saving-throw texts (a joined player would see their own dice)", typeof(Kingmaker.UI.CombatText.CombatTextManager), "OnEventDidTrigger", new[] { typeof(Kingmaker.RuleSystem.Rules.RuleSavingThrow) }, "ClogTextSavePrefix");
        }

        /// <summary>
        /// Part "mirror" (#267, switch "mirrorhost"): a joined copy pops no Mirror Image image of its own once the host
        /// sends which are left. Public: UnitPartMirrorImage.TryAbsorbHit(bool force), called only by RuleAttackRoll.OnTrigger.
        /// </summary>
        static void InstallMirrorHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "mirror images (each copy will pop its own on every attack)", typeof(Kingmaker.UnitLogic.Parts.UnitPartMirrorImage), "TryAbsorbHit", new[] { typeof(bool) }, "MirrorAbsorbPrefix");
        }

        /// <summary>
        /// #369 (switch "attackhost"): the host's attack dice. Checked in 2.1.7b: public override void
        /// RuleAttackRoll.OnTrigger(RulebookEventContext context); private static int RulebookEvent.Dice.D(int rolls,
        /// DiceType dice), where every die of an attack is drawn (also hooked by the report-only RngDicePrefix).
        /// Switch "visiblehold": protected override void UnitLifeController.TickOnUnit(UnitEntityData unit), which turns
        /// MarkedForDeath/ForceKill into a death; private Buff BuffCollection.TriggerRuleApplyBuff(BlueprintBuff blueprint,
        /// MechanicsContext context, TimeSpan? duration), which both public AddBuff overloads call.
        /// </summary>
        static void InstallAttackrollHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "attack rolls (each copy will roll its own attacks)", typeof(Kingmaker.RuleSystem.Rules.RuleAttackRoll), "OnTrigger", new[] { typeof(RulebookEventContext) }, "AttackRollPrefix", false, "AttackRollPostfix");
            Hook(harmony, "attack dice (each copy will roll its own attacks)", typeof(RulebookEvent.Dice), "D", new[] { typeof(int), typeof(DiceType) }, "AttackDicePrefix", false, "AttackDicePostfix");
            Hook(harmony, "swings wait for the host's dice (player 2's swing would roll its own before the host's result is there)", typeof(Kingmaker.UnitLogic.Commands.Base.UnitCommand), "Tick", new Type[0], "AttackWaitPrefix");
            // Rays and touch spells: AbilityExecutionProcess.Tick() (public, no parameters) runs the ability's routine, whose
            // AbilityDeliverProjectile (NeedAttackRoll) / AbilityDeliverTouch makes the RuleAttackRoll (2.1.7b IL).
            Hook(harmony, "ray and touch spells wait for the host's attack dice (player 2's ray would hit or miss on its own roll)", typeof(Kingmaker.Controllers.AbilityExecutionProcess), "Tick", new Type[0], "SpellAttackWaitPrefix");
            Hook(harmony, "deaths held until the host agrees (a death rolled here shows at once)", typeof(Kingmaker.Controllers.Units.UnitLifeController), "TickOnUnit", new[] { typeof(UnitEntityData) }, "VholdLifePrefix");
            Hook(harmony, "buffs held until the host agrees (a buff rolled here shows at once)", typeof(Kingmaker.UnitLogic.Buffs.BuffCollection), "TriggerRuleApplyBuff",
                new[] { typeof(Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff), typeof(Kingmaker.UnitLogic.Mechanics.MechanicsContext), typeof(TimeSpan?) }, "VholdBuffPrefix");
        }

        /// <summary>
        /// #377 (switch "stophold"): the Stop and Hold keys and menu-bar buttons end in SelectionManagerBase.Stop() / .Hold()
        /// (public, no parameters, 2.1.7b), which act on the selected units without UnitCommands.Run.
        /// </summary>
        static void InstallStopholdHooks(HarmonyInstance harmony)
        {
#if !COOP_STUBS
            Hook(harmony, "Stop key and button (would stop a character on this copy only)", typeof(SelectionManagerBase), "Stop", new Type[0], "StopholdStopPrefix");
            Hook(harmony, "Hold key and button (would hold a character on this copy only)", typeof(SelectionManagerBase), "Hold", new Type[0], "StopholdHoldPrefix");
#endif
        }

        /// <summary>
        /// Part "roundsave" (#365, switch "roundsavehost"): a joined copy rolls no per-round save of its own for units the
        /// host's corrections cover. Both public virtual, no parameters, declared on the type (2.1.7b):
        /// BuffStatusCondition.OnNewRound() and BuffSaveOrDieEachRound.OnNewRound(). Nothing else hooks them.
        /// </summary>
        static void InstallRoundsaveHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "per-round saves of conditions (each copy will roll its own, against DC 11 once the host's buff is copied)", typeof(Kingmaker.Designers.Mechanics.Buffs.BuffStatusCondition), "OnNewRound", new Type[0], "RoundsaveStatusPrefix");
            Hook(harmony, "per-round save-or-die (each copy will roll its own and kill on its own)", typeof(Kingmaker.Designers.Mechanics.Buffs.BuffSaveOrDieEachRound), "OnNewRound", new Type[0], "RoundsaveDiePrefix");
            Hook(harmony, "per-round saves of poisons and diseases (each copy will roll its own and count its own)", typeof(Kingmaker.Designers.Mechanics.Buffs.BuffPoisonStatDamage), "OnNewRound", new Type[0], "RoundsavePoisonPrefix");
        }

        /// <summary>
        /// Issue #372 (switches "questclock", opt-in, and "hostgameover"), checked in 2.1.7b: TimedQuestController.Tick()
        /// (public; nothing else hooks it), QuestObjective.Fail() (public), and GameOver.RunAction() (public override,
        /// Kingmaker.Designers.EventConditionActionSystem.Actions). The tick prefix skips a joined copy's quest deadlines
        /// with "questclock" on; the GameOver prefix keeps a joined copy's game going unless the host's is over.
        /// </summary>
        static void InstallQuestclockHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "quest deadlines (each copy will run its own)", typeof(Kingmaker.Controllers.TimedQuestController), "Tick", new Type[0], "QuestTickPrefix", false, "QuestTickPostfix");
            Hook(harmony, "quest deadline fails (not logged, the host's check not made urgent)", typeof(Kingmaker.AreaLogic.QuestSystem.QuestObjective), "Fail", new Type[0], "NothingPrefix", false, "QuestFailPostfix");
            Hook(harmony, "story game-over action (a joined copy's game would end on its own)", typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.GameOver), "RunAction", new Type[0], "GameOverActionPrefix");
        }

        /// <summary>Gap 2 (switch "partywipe"), checked in 2.1.7b: GameOverController.Tick() (the game's party-defeated check; Kingmaker.Controllers.Combat). Nothing else hooks it.</summary>
        static void InstallPartywipeHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "game over (a client's own game would end on its own)", typeof(Kingmaker.Controllers.Combat.GameOverController), "Tick", new Type[0], "GameOverPrefix");
        }

        /// <summary>
        /// Issue #375 (switch "storybox", opt-in; the kingdom box's rule is on with ClientWaitsForHostRolls), checked in
        /// 2.1.7b: ShowDialogBox.RunAction(), ShowMessageBox.RunAction(), EnterKingdomArea.RunAction() (public overrides,
        /// Kingmaker.Designers.EventConditionActionSystem.Actions) and the public static UIUtility.ShowMessageBox(string
        /// messageText, BoxType boxType, Action&lt;BoxButton&gt; onClose, Action&lt;TMP_LinkInfo&gt; onLinkInvoke). Nothing else hooks them.
        /// </summary>
        static void InstallStoryboxHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "story yes/no boxes (each player answers their own)", typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.ShowDialogBox), "RunAction", new Type[0], "StoryBoxDialogPrefix", false, "StoryBoxActionPostfix");
            Hook(harmony, "story message boxes (each player closes their own)", typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.ShowMessageBox), "RunAction", new Type[0], "StoryBoxMessagePrefix", false, "StoryBoxActionPostfix");
            Hook(harmony, "kingdom 'spend time' box (a joined copy would run a kingdom day by itself)", typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.EnterKingdomArea), "RunAction", new Type[0], "StoryBoxKingdomPrefix", false, "StoryBoxActionPostfix");
            Hook(harmony, "message boxes of story actions (not relayed)", typeof(Kingmaker.UI.Common.UIUtility), "ShowMessageBox", new[] { typeof(string), typeof(Kingmaker.UI.DialogMessageBoxBase.BoxType), typeof(Action<Kingmaker.UI.DialogMessageBoxBase.BoxButton>), typeof(Action<TMPro.TMP_LinkInfo>) }, "StoryBoxShowPrefix");
        }

        /// <summary>Fixes from the first two-computer session (2026-11-29): a loot window opening on every copy.</summary>
        static void InstallSeenHooks(HarmonyInstance harmony)
        {
            Type lw = typeof(Kingmaker.UI.Loot.LootWindowController);
            Hook(harmony, "loot window (another player's chest opened the window on every copy)", lw, "HandleLootInterraction",
                new[] { typeof(UnitEntityData), typeof(Kingmaker.Items.ItemsCollection), typeof(string) }, "LootWindowItemsPrefix");
            Hook(harmony, "loot window, containers (another player's chest opened the window on every copy)", lw, "HandleLootInterraction",
                new[] { typeof(UnitEntityData), typeof(Kingmaker.View.EntityViewBase[]), typeof(Kingmaker.View.MapObjects.LootContainerType), typeof(Action) }, "LootWindowObjectsPrefix");
        }

        /// <summary>
        /// Client-autonomy log (thread "autonomy", step A: log only, nothing skipped): the controller loop, scripted action
        /// lists and every rule type's own OnTrigger. All prefixes return void; they never stop the original.
        /// Checked signatures: GameMode.Tick(), ActionList.Run() (both no parameters, each step inside its own try/catch, so
        /// the postfixes always run), RulebookEvent.OnTrigger(RulebookEventContext context) overridden in 47 rule types.
        /// </summary>
        /// <summary>
        /// Design #436 step 2 (switch "orderorigin"): scope hooks for telling a player's ability click and the fear
        /// controller's orders. Signatures read in the 2.1.7b IL: UnitFearController.TickOnUnit(UnitEntityData);
        /// ClickWithSelectedAbilityHandler.OnClick(GameObject, Vector3, int, bool, bool); MechanicActionBarSlot.OnClick()
        /// and its own override in five subclasses; InteractiveObjectOvertipController.OnClick(). The ActionList and
        /// confusion scopes ride on the existing autonomy and confusion pairs.
        /// </summary>
        static void InstallOrderoriginHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "order origin: fear controller", typeof(Kingmaker.Controllers.Units.UnitFearController), "TickOnUnit", new[] { typeof(UnitEntityData) }, "OrderoriginFearPrefix", true, "OrderoriginFearPostfix");
            Hook(harmony, "order origin: ability click", typeof(Kingmaker.Controllers.Clicks.Handlers.ClickWithSelectedAbilityHandler), "OnClick",
                new[] { typeof(UnityEngine.GameObject), typeof(UnityEngine.Vector3), typeof(int), typeof(bool), typeof(bool) }, "OrderoriginClickPrefix", true, "OrderoriginClickPostfix");
            Hook(harmony, "order origin: map object click", typeof(Kingmaker.UI.MapObjectOvertip.InteractiveObjectOvertipController), "OnClick", new Type[0], "OrderoriginClickPrefix", true, "OrderoriginClickPostfix");
            // Step 5 (#443): orders a running order queues first. Real parameter name: AddToQueueFirst(UnitCommand cmd).
            Hook(harmony, "order origin: follow-up orders", typeof(Kingmaker.UnitLogic.Commands.UnitCommands), "AddToQueueFirst", new[] { typeof(Kingmaker.UnitLogic.Commands.Base.UnitCommand) }, "OrderoriginFollowUpPrefix", true);
            // One line each (not a loop), so tools/hook-inventory lists every one.
            Hook(harmony, "order origin: action bar click (MechanicActionBarSlot)", typeof(Kingmaker.UI.UnitSettings.MechanicActionBarSlot), "OnClick", new Type[0], "OrderoriginClickPrefix", true, "OrderoriginClickPostfix");
            Hook(harmony, "order origin: action bar click (MechanicActionBarSlotAbility)", typeof(Kingmaker.UI.UnitSettings.MechanicActionBarSlotAbility), "OnClick", new Type[0], "OrderoriginClickPrefix", true, "OrderoriginClickPostfix");
            Hook(harmony, "order origin: action bar click (MechanicActionBarSlotItem)", typeof(Kingmaker.UI.UnitSettings.MechanicActionBarSlotItem), "OnClick", new Type[0], "OrderoriginClickPrefix", true, "OrderoriginClickPostfix");
            Hook(harmony, "order origin: action bar click (MechanicActionBarSlotMemorizedSpell)", typeof(Kingmaker.UI.UnitSettings.MechanicActionBarSlotMemorizedSpell), "OnClick", new Type[0], "OrderoriginClickPrefix", true, "OrderoriginClickPostfix");
            Hook(harmony, "order origin: action bar click (MechanicActionBarSlotSpontaneusSpell)", typeof(Kingmaker.UI.UnitSettings.MechanicActionBarSlotSpontaneusSpell), "OnClick", new Type[0], "OrderoriginClickPrefix", true, "OrderoriginClickPostfix");
            Hook(harmony, "order origin: action bar click (MechanicActionBarSlotSpontaneusConvertedSpell)", typeof(Kingmaker.UI.UnitSettings.MechanicActionBarSlotSpontaneusConvertedSpell), "OnClick", new Type[0], "OrderoriginClickPrefix", true, "OrderoriginClickPostfix");
        }

        static void InstallAutonomyHooks(HarmonyInstance harmony)
        {
            GameBridge.AutonomyModeHooked = Hook(harmony, "client-autonomy log: controller loop", typeof(Kingmaker.GameModes.GameMode), "Tick", new Type[0], "AutonomyModeTickPrefix", true, "AutonomyModeTickPostfix");
            GameBridge.AutonomyActionsHooked = Hook(harmony, "client-autonomy log: scripted actions", typeof(Kingmaker.ElementsSystem.ActionList), "Run", new Type[0], "AutonomyActionsPrefix", true, "AutonomyActionsPostfix");
            GameBridge.AutonomyRulesHooked.Clear(); GameBridge.AutonomyRulesSkipped.Clear();
            Type rule = typeof(RulebookEvent);
            Type[] types;
            try { types = rule.Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); }
            var prefix = new HarmonyMethod(typeof(Hooks).GetMethod("AutonomyRulePrefix", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public));
            foreach (Type t in types.Where(t => rule.IsAssignableFrom(t)).OrderBy(t => t.FullName))
            {
                // Only a type's own override: AccessTools.Method would find the inherited one and patch it twice.
                MethodInfo own = t.GetMethod("OnTrigger", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, new[] { typeof(RulebookEventContext) }, null);
                if (own == null) { if (!t.IsAbstract) GameBridge.AutonomyRulesSkipped.Add(t.Name + " (inherits its OnTrigger; counted under its own name)"); continue; }
                if (own.IsAbstract || t.ContainsGenericParameters || own.GetMethodBody() == null) { GameBridge.AutonomyRulesSkipped.Add(t.Name + (own.IsAbstract ? " (abstract)" : t.ContainsGenericParameters ? " (generic)" : " (no body)")); continue; }
                try { harmony.Patch(own, prefix: prefix); GameBridge.AutonomyRulesHooked.Add(t.Name); }
                catch (Exception ex) { GameBridge.AutonomyRulesSkipped.Add(t.Name + " (" + ex.GetType().Name + ": " + ex.Message + ")"); }
            }
            _bridge.Log("Co-op: client-autonomy log hooks: controller loop " + (GameBridge.AutonomyModeHooked ? "yes" : "no") + ", scripted actions " + (GameBridge.AutonomyActionsHooked ? "yes" : "no")
                + ", rule types " + GameBridge.AutonomyRulesHooked.Count + (GameBridge.AutonomyRulesSkipped.Count > 0 ? "; not hooked: " + string.Join(", ", GameBridge.AutonomyRulesSkipped.ToArray()) : ""));
        }
#endif
#if !COOP_STUBS
        /// <summary>The same ids on every copy (thread "ids"): a unit made for the host gets the host's id.</summary>
        static void InstallIdsHooks(HarmonyInstance harmony)
        {
            // Real parameter names: SpawnEntityWithView(EntityViewBase view, SceneEntitiesState state).
            Hook(harmony, "unit ids (a summon made for the host gets its own id, and is matched by kind and distance)", typeof(Kingmaker.Controllers.EntityCreationController), "SpawnEntityWithView",
                new[] { typeof(Kingmaker.View.EntityViewBase), typeof(Kingmaker.EntitySystem.SceneEntitiesState) }, "IdsSpawnViewPrefix");
        }
#endif
#if !COOP_STUBS
        /// <summary>Turn-based extras (thread "tbmore"): delays reach the other players; no AI planning on a turn a client holds for the host.</summary>
        static void InstallTbmoreHooks(HarmonyInstance harmony)
        {
            // Real parameter names: CombatController.HandleDelayTurn(UnitEntityData unit, UnitEntityData targetUnit) (private);
            // AiBrainController.TickBrain(UnitEntityData unit) (private static).
            Hook(harmony, "turn-based: delay carried out (other players would not see a delay)", typeof(TurnBased.Controllers.CombatController), "HandleDelayTurn",
                new[] { typeof(UnitEntityData), typeof(UnitEntityData) }, "NothingPrefix", false, "TbmoreDelayDonePostfix");
            Hook(harmony, "turn-based: AI brain on a held turn (a client would plan the enemy's turn every frame)", typeof(Kingmaker.Controllers.Brain.AiBrainController), "TickBrain",
                new[] { typeof(UnitEntityData) }, "TbmoreTickBrainPrefix", true);
        }
        /// <summary>Dropped-loot bags share the host's id (thread "lootwin").</summary>
        static void InstallLootwinHooks(HarmonyInstance harmony)
        {
            // Real parameter names: UnitEntityData.DropLootToGround(bool dismember, Vector3? overridePos);
            // EntityCreationController.SpawnEntityWithView(EntityViewBase view, SceneEntitiesState state).
            Hook(harmony, "loot bags from units (a client's bag would get its own id and its own items)", typeof(UnitEntityData), "DropLootToGround",
                new[] { typeof(bool), typeof(Vector3?) }, "LootwinDropLootPrefix", false, "LootwinDropLootPostfix");
            Hook(harmony, "loot bag ids (a bag made for the host gets its own id)", typeof(Kingmaker.Controllers.EntityCreationController), "SpawnEntityWithView",
                new[] { typeof(Kingmaker.View.EntityViewBase), typeof(Kingmaker.EntitySystem.SceneEntitiesState) }, "LootwinSpawnViewPrefix");
        }
#endif
        public const string ModTag = "KingmakerCoop";

        #region lanes
        /// <summary>
        /// No game hooks: hands the session what pausing while a player loads needs (whether the party is in combat).
        /// Called next to InstallGapHooks in Load.
        /// </summary>
        static void InstallLanesHooks(HarmonyInstance harmony)
        {
            _session.InCombat = _bridge.LanesInCombat;
        }

        /// <summary>Mod window: the loading-pause options (host) and the latest line about it (everyone).</summary>
        static void LanesGUI()
        {
            if (_session.Mode == SessionMode.Host)
            {
                _session.PauseForLoadingInCombat = GUILayout.Toggle(_session.PauseForLoadingInCombat, " Pause for everyone while a player is loading, in combat");
                _session.PauseForLoadingOutOfCombat = GUILayout.Toggle(_session.PauseForLoadingOutOfCombat, " ... and out of combat (anyone can unpause; that wins until they are back)");
            }
            if (!string.IsNullOrEmpty(_session.LoadPauseNotice)) GUILayout.Label(_session.LoadPauseNotice);
            if (!string.IsNullOrEmpty(_session.TravelNotice)) GUILayout.Label(_session.TravelNotice);   // #187
        }
        #endregion

        #region net
        /// <summary>Call from the hook list in Load, next to InstallGapHooks. Also hands the session what it needs for
        /// real networks: the mod's version for the join fingerprint, and simulated lag when autotest/lag.txt exists.</summary>
        static void InstallNetHooks(HarmonyInstance harmony)
        {
            GameBridge.ModVersionText = _mod.Info.Version ?? "";
            _session.WrapTransport = LagFromFile;
            Hook(harmony, "conversation answer run (a client could play an answer before the host's skill-check results arrive)", typeof(Kingmaker.Controllers.Dialog.DialogController), "SelectAnswer",
                new[] { typeof(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer), typeof(UnitEntityData) }, "NothingPrefix", false, "DialogAnsweredPostfix");
        }

        static string NetProfileNames()
        {
            var names = "";
            foreach (var p in NetProfile.Named) names += (names.Length == 0 ? "" : ", ") + p.Name;
            return names;
        }

        /// <summary>
        /// For tests: Mods/KingmakerCoop/autotest/lag.txt holding "latency_ms jitter_ms loss_percent" (for example
        /// "150 50 5"), or a profile name ("good-wifi", "bad-link", "far-flaky", "four-home": NetProfile.Named), puts a simulated slow network
        /// under every session this copy starts. Read at each start. Optional words: "shared" (on the host: one upload for all
        /// players) and "stall <every_s> <len_s>" (the line stops now and then); see LagSettings. A lag.txt in the mod folder
        /// itself is this copy's own and wins over the (on a table, shared) autotest one.
        /// </summary>
        static ITransport LagFromFile(ITransport transport)
        {
            // Internet hardening (2026-12-08): a table's copies share one autotest folder, so lag.txt there is the same for
            // all of them; lag.txt in the mod folder itself is this copy's own and wins (host "good-wifi shared", players
            // each on their own line).
            string own = System.IO.Path.Combine(_mod.Path, "lag.txt");
            string file = System.IO.File.Exists(own) ? own : System.IO.Path.Combine(System.IO.Path.Combine(_mod.Path, "autotest"), "lag.txt");
            if (!System.IO.File.Exists(file)) return transport;
            string which = file == own ? "lag.txt in the mod folder" : "autotest/lag.txt";
            LagSettings settings;
            if (!LagSettings.TryParse(System.IO.File.ReadAllText(file), out settings))
            {
                _bridge.Log("Co-op: " + which + " should read 'latency_ms jitter_ms loss_percent [upload_KB_per_s [packet_bytes]]' (e.g. 150 50 5 1024) or a profile name (" + NetProfileNames() + "), then optionally 'shared' and 'stall <every_s> <len_s>'; no simulated lag");
                return transport;
            }
            // #29: loss is per 1200-byte packet (Steam's size) unless a fifth number says otherwise (0 = per whole message).
            var lag = settings.Wrap(transport, LagTransport.SteamPacketBytes);
            _bridge.Log("Co-op: simulated network lag ON (" + which + "): " + lag.Describe());
            return lag;
        }
        #endregion

        static UnityModManager.ModEntry _mod;
        static GameBridge _bridge;
        internal static GameBridge Bridge { get { return _bridge; } }
        static bool _saveFolderDone;
        static Session _session;
        static TestBot _bot;
        static bool _enabled;
        static readonly List<string> _hookErrors = new List<string>();
        static int _hooksInstalled, _hooksWanted;
        static HarmonyInstance _harmony;

#if !COOP_STUBS
        // Issue #44: what Harmony has on one original, every owner included, as { kind, owner } pairs. The list is
        // global (not per Harmony instance), so other mods' patches are in it, also those of mods loaded after this one.
        static List<string[]> ForeignPatchInfo(MethodBase original)
        {
            if (_harmony == null || original == null) return null;
            Patches info = _harmony.GetPatchInfo(original);
            var list = new List<string[]>();
            if (info == null) return list;
            if (info.Prefixes != null) foreach (Patch p in info.Prefixes) list.Add(new[] { "prefix", p.owner });
            if (info.Postfixes != null) foreach (Patch p in info.Postfixes) list.Add(new[] { "postfix", p.owner });
            if (info.Transpilers != null) foreach (Patch p in info.Transpilers) list.Add(new[] { "transpiler", p.owner });
            return list;
        }

        static void ForeignFakePostfix() { }

        /// <summary>Test bot: add or remove a do-nothing postfix under another Harmony id. Returns a problem, or null.</summary>
        static string ForeignFake(MethodBase original, bool on)
        {
            if (original == null) return "no method";
            HarmonyInstance other = HarmonyInstance.Create(ForeignRules.FakeOwner);
            if (on) other.Patch(original, postfix: new HarmonyMethod(typeof(Main).GetMethod("ForeignFakePostfix", BindingFlags.Static | BindingFlags.NonPublic)));
            else other.Unpatch(original, HarmonyPatchType.Postfix, ForeignRules.FakeOwner);
            return null;
        }
#endif
        static string _markerNote = "";

        static string _name = "Player";
        static string _address = "127.0.0.1";
        static string _port = Protocol.DefaultPort.ToString();
        static string _lobbyText = "";

        // Steam is optional and may come up late: the game starts it some time after mods load.
        enum SteamState { Waiting, Ready, Unavailable }
        static SteamState _steam = SteamState.Waiting;
        static string _steamProblem = "";
        static float _steamRetryTimer, _steamWaited;
        const float SteamRetrySeconds = 2f, SteamGiveUpSeconds = 180f;
        static List<KeyValuePair<ulong, string>> _friends;
        static float _friendsAge;

        /// <summary>#79: every line to the mod manager's log without player names, the home folder or Steam IDs.</summary>
        static void UmmLog(UnityModManager.ModEntry mod, string text) { mod.Logger.Log(LogScrub.Clean(text)); }

        // Entry point named in Info.json.
        static bool Load(UnityModManager.ModEntry modEntry)
        {
            _mod = modEntry;
            Savecompat.ModVersion = modEntry.Info != null ? modEntry.Info.Version ?? "" : "";   // thread "savecompat": written in the header of the mod's files
            LogScrub.SetHome(Environment.GetEnvironmentVariable("HOME"));   // #79: before the first line is logged
            LogScrub.SetHome(Environment.GetEnvironmentVariable("USERPROFILE"));
            try { LogScrub.SetMachine(Environment.MachineName); } catch (Exception) { }   // weak-spot sweep item 11
            GameBridge.ModId = modEntry.Info.Id;
            GameBridge.LogFolder = System.IO.Path.Combine(modEntry.Path, "logs");
            _bridge = new GameBridge(text => modEntry.Logger.Log(text));   // GameBridge.Log has cleaned the line already (#79)
            _session = new Session(_bridge);
            _bridge.Session = _session;
            _session.PartyMemoryFolder = modEntry.Path; _session.CampaignId = GameBridge.CampaignIdOrNull;   // #21
            _session.LoadTimesFile = System.IO.Path.Combine(modEntry.Path, "load-times.txt");   // #397: the last few load times, kept between sessions
            _session.FreeMbOf = GameBridge.FreeMbOf;   // #398
            _session.SaveBaseFolder = System.IO.Path.Combine(modEntry.Path, "session");   // #25 step 2: the kept copy of the host's last save
            _session.SentDirsFile = System.IO.Path.Combine(modEntry.Path, "sent-save-dirs.bin");   // thread "savecarry"
            { string packWhy; Savepack.Codec = IonicCodec.Find(out packWhy); _bridge.Log(Savepack.Codec != null ? "Co-op: save pack: the game's zip library is there; saves can be packed (switch savepack)" : "Co-op: save pack: off, the game's zip library was not usable (" + packWhy + ")"); }   // thread "savepack"
            _session.MemReader = GameBridge.ReadMemory;   // #424
            _session.LocalBuildSource = _bridge.BuildFingerprint;   // told to the host at join
            _session.LocalOs = GameBridge.OsWord();   // #471: told to the host at join
            _session.SummonerLookup = _bridge.SummonlinkOf;   // #445: a summon or pet the host did not see linked (design #436 step 7, src/Summonlink.cs)
            _bridge.SwitchesStart(System.IO.Path.Combine(modEntry.Path, "switches.txt"));   // thread "switches": read before any hook can run
            _bridge.BlackboxStart(modEntry.Path);   // thread "blackbox": session recordings in logs/recordings
            GameBridge.LogPruneStart();   // #392: old logs, bundles and reports out of logs/, on a worker thread
            GameBridge.GuardSetup(modEntry.Path, _session, text => UmmLog(modEntry, text));
            GameBridge.HookcheckStart(modEntry.Path, text => _bridge.Log(text));   // thread "hookcheck": before any hook, after the switches
            _saveFolderDone = false; GameBridge.SaveFolderOverride = null;
            _bot = new TestBot(modEntry.Path, () =>
            {
                // The mod manager's Reload is not public; it is the same call its own Reload button makes.
                MethodInfo reload = modEntry.GetType().GetMethod("Reload", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (reload != null) reload.Invoke(modEntry, null);
                else UmmLog(modEntry, "Cannot reload: the mod manager has no Reload method");
            }, _session, _bridge);
            try
            {
                // Test pairs on one PC: autotest/port.txt gives this copy's pair its own port (both copies of a pair carry the same one).
                string portFile = System.IO.Path.Combine(System.IO.Path.Combine(modEntry.Path, "autotest"), Pairtag.PortFile);
                if (System.IO.File.Exists(portFile))
                {
                    TestBot.Port = Pairtag.ParsePort(System.IO.File.ReadAllText(portFile), TestBot.Port);
                    _port = TestBot.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    _bridge.Log("Bot port: " + TestBot.Port + " (autotest/port.txt)");
                }
            }
            catch (Exception ex) { UmmLog(modEntry, "Could not read autotest/port.txt: " + ex.Message); }
            _bot.Steam = new BotSteam();   // the bot's Steam mode (autotest/steam.txt) hosts and joins through SteamGlue
            TestBot bot = _bot; _bridge.LogTap = bot.Heard;   // log-seen, marker-seen
            GameBridge.FrozenRun = why => bot.WriteFrozenResult(why);   // thread "hostfreeze": a frozen host's run gets a result file
            GameBridge.BotRunning = () => _bot != null && _bot.Running;   // thread "botspawn" (#141): a client makes the host bot's test units only then
            _bridge.CloudoffTick(modEntry.Path, 99f);   // #351: a test copy's saves stay out of the Steam account's cloud (first check at once)
            _enabled = true;

            // Each hook is installed on its own, so one wrong name does not take the others down,
            // and the window shows how many of them took.
            _hookErrors.Clear(); _hooksInstalled = 0; _hooksWanted = 0;
            HarmonyInstance harmony = _harmony = HarmonyInstance.Create(modEntry.Info.Id);
            Safely("InstallCoreHooks", () => InstallCoreHooks(harmony));   // hookcheck: own methods, so a game type missing in a new build cannot stop Load
#if !COOP_STUBS
            Safely("InstallGapHooks", () => InstallGapHooks(harmony));
            Safely("InstallRngHooks", () => InstallRngHooks(harmony));
            Safely("InstallAutonomyHooks", () => InstallAutonomyHooks(harmony));
            Safely("InstallOrderoriginHooks", () => InstallOrderoriginHooks(harmony));   // design #436 step 2
            Safely("InstallVendorHooks", () => InstallVendorHooks(harmony));
            Safely("InstallRecoverHooks", () => InstallRecoverHooks(harmony));
            Safely("InstallTurnsHooks", () => InstallTurnsHooks(harmony));
            Safely("InstallTbmoreHooks", () => InstallTbmoreHooks(harmony));
            Safely("InstallTrapsHooks", () => InstallTrapsHooks(harmony));
            Safely("InstallSeenHooks", () => InstallSeenHooks(harmony));
            Safely("InstallTogglesHooks", () => InstallTogglesHooks(harmony));
            Safely("InstallAbilHooks", () => InstallAbilHooks(harmony));
            Safely("InstallStealthHooks", () => InstallStealthHooks(harmony));
            Safely("InstallConfuseHooks", () => InstallConfuseHooks(harmony));
            Safely("InstallPitHooks", () => InstallPitHooks(harmony));
            Safely("InstallPackdeathHooks", () => InstallPackdeathHooks(harmony));
            Safely("InstallD20chanceHooks", () => InstallD20chanceHooks(harmony));
            Safely("InstallCloudskipHooks", () => InstallCloudskipHooks(harmony));   // issue #351
            Safely("InstallDlcimportHooks", () => InstallDlcimportHooks(harmony));   // issue #374
            Safely("InstallAreadecideHooks", () => InstallAreadecideHooks(harmony));
            Safely("InstallArealistHooks", () => InstallArealistHooks(harmony));
            Safely("InstallFizzleHooks", () => InstallFizzleHooks(harmony));   // #324 item 3
            Safely("InstallHealthtrigHooks", () => InstallHealthtrigHooks(harmony));
            Safely("InstallItemtrigHooks", () => InstallItemtrigHooks(harmony));   // game data scan row 11
            Safely("InstallGuardhostHooks", () => InstallGuardhostHooks(harmony));   // scene scan row 4
            Safely("InstallSpawnpickHooks", () => InstallSpawnpickHooks(harmony));   // scene scan row 3
            Safely("InstallLoottrigHooks", () => InstallLoottrigHooks(harmony));   // scene scan High risk
            Safely("InstallSavekeepHooks", () => InstallSavekeepHooks(harmony));   // kingdom autosave crash to the menu (PR 749 run)
            Safely("InstallDrainwakeHooks", () => InstallDrainwakeHooks(harmony));   // the game's MakeUnitConscious hang on permanent negative levels
            Safely("InstallObstacleguardHooks", () => InstallObstacleguardHooks(harmony));   // the game's TryConnectUnits error while a load takes units down
            Safely("InstallCharlistguardHooks", () => InstallCharlistguardHooks(harmony));   // the game's party-list errors while a load takes units down
            Safely("InstallPartyselHooks", () => InstallPartyselHooks(harmony));   // risk S9 (switch "partysel")
            Safely("InstallDlgactorHooks", () => InstallDlgactorHooks(harmony));   // risk walkthrough-middle 7: random conversation speakers
            Safely("InstallPoolsyncHooks", () => InstallPoolsyncHooks(harmony));   // game data scan row 4
            Safely("InstallDualownerHooks", () => InstallDualownerHooks(harmony));   // Wildcards twins (switch "dualowner")
            Safely("InstallZonesyncHooks", () => InstallZonesyncHooks(harmony));   // switch "zonehost"
            Safely("InstallFlagechoHooks", () => InstallFlagechoHooks(harmony));   // switch "flagecho"
            Safely("InstallScenesetsHooks", () => InstallScenesetsHooks(harmony));   // thread "scenesets"
            Safely("InstallHostlistHooks", () => InstallHostlistHooks(harmony));
            Safely("InstallScriptrollHooks", () => InstallScriptrollHooks(harmony));
            Safely("InstallArearoundHooks", () => InstallArearoundHooks(harmony));   // scripted rolls in area rounds (src/Arearound.cs)
            Safely("InstallScenestepHooks", () => InstallScenestepHooks(harmony));   // part "scenestep"
            Safely("InstallClogHooks", () => InstallClogHooks(harmony));
            Safely("InstallClickhostHooks", () => InstallClickhostHooks(harmony));   // thread "clickhost" (game-data scan row 3)
            Safely("InstallCopyitemHooks", () => InstallCopyitemHooks(harmony));
            Safely("InstallSpellprepHooks", () => InstallSpellprepHooks(harmony));
            Safely("InstallPartsHooks", () => InstallPartsHooks(harmony));
            Safely("InstallLanesHooks", () => InstallLanesHooks(harmony));
            Safely("InstallConfirmHooks", () => InstallConfirmHooks(harmony));
            Safely("InstallPlayersHooks", () => InstallPlayersHooks(harmony));
            Safely("InstallLocalHooks", () => InstallLocalHooks(harmony));
            Safely("InstallStashHooks", () => InstallStashHooks(harmony));
            Safely("InstallIdsHooks", () => InstallIdsHooks(harmony));
            Safely("InstallLootwinHooks", () => InstallLootwinHooks(harmony));
            Safely("InstallSoakHooks", () => InstallSoakHooks(harmony));
            Safely("InstallAutopauseHooks", () => InstallAutopauseHooks(harmony));
            Safely("InstallProneHooks", () => InstallProneHooks(harmony));
            Safely("InstallInspectHooks", () => InstallInspectHooks(harmony));
            Safely("InstallKillhostHooks", () => InstallKillhostHooks(harmony));
            Safely("InstallSavebuffHooks", () => InstallSavebuffHooks(harmony));
            Safely("InstallMirrorHooks", () => InstallMirrorHooks(harmony));
            Safely("InstallAttackrollHooks", () => InstallAttackrollHooks(harmony));
            Safely("InstallRoundsaveHooks", () => InstallRoundsaveHooks(harmony));
            Safely("InstallQuestclockHooks", () => InstallQuestclockHooks(harmony));
            Safely("InstallPartywipeHooks", () => InstallPartywipeHooks(harmony));
            Safely("InstallStoryboxHooks", () => InstallStoryboxHooks(harmony));
            Safely("InstallStopholdHooks", () => InstallStopholdHooks(harmony));
            Safely("InstallRewardHooks", () => InstallRewardHooks(harmony));   // thread "reward" (switch "rewardhost")
#endif
            Safely("InstallNetHooks", () => InstallNetHooks(harmony));
            Safely("InstallLeaveHooks", () => InstallLeaveHooks(harmony));
            Safely("InstallTravelsaveHooks", () => InstallTravelsaveHooks(harmony));
            Safely("InstallOwnsaveHooks", () => InstallOwnsaveHooks(harmony));
            Safely("InstallScriptunitsHooks", () => InstallScriptunitsHooks(harmony));
            Safely("InstallScripttravelHooks", () => InstallScripttravelHooks(harmony));
            Safely("InstallPrecheckHooks", () => InstallPrecheckHooks(harmony));
            Safely("InstallCoreLateHooks", () => InstallCoreLateHooks(harmony));

            UmmLog(modEntry, "Hooks installed: " + _hooksInstalled + " of " + _hooksWanted);
            try { _bridge.LogEnvironment(modEntry.Info.Version); _bridge.Log("Hooks installed: " + _hooksInstalled + " of " + _hooksWanted); }
            catch (Exception ex) { UmmLog(modEntry, "Could not write the environment to the log: " + ex.Message); }

            TrySteam();

            try   // thread "playreport": the crash marker, the exception count and the bundle's about.txt
            {
                if (GameBridge.LeaveModFolder == null) GameBridge.LeaveModFolder = modEntry.Path;
                GameBridge.PlayreportAbout = LogsAbout;
                GameBridge.PlayreportTap();
                _bridge.PlayreportMarkerStart(modEntry.Info.Version);
                AppDomain.CurrentDomain.UnhandledException -= OnUnhandled;
                AppDomain.CurrentDomain.UnhandledException += OnUnhandled;   // weak-spot sweep item 12
            }
            catch (Exception ex) { UmmLog(modEntry, "Playtest reports not set up: " + ex.Message); }

            modEntry.OnToggle = OnToggle;
            modEntry.OnUpdate = OnUpdate;
            modEntry.OnGUI = OnGUI;
            modEntry.OnUnload = OnUnload;
            return true;
        }

        static void OnUnhandled(object sender, UnhandledExceptionEventArgs e)
        {
            try { if (_bridge != null) _bridge.PlayreportFatal(e.ExceptionObject, e.IsTerminating); } catch (Exception) { }
        }

        /// <summary>
        /// Lets Unity Mod Manager's Reload button swap in a new build without restarting the game:
        /// leave any session and take every hook back out, so the new copy starts clean.
        /// </summary>
        static bool OnUnload(UnityModManager.ModEntry modEntry)
        {
            try
            {
                _bridge.Log("Unloading for a reload");
                GameBridge.FrozenRun = null;   // thread "hostfreeze": the old build's watch thread keeps running and would see a stall forever
                Application.quitting -= OnQuitting;
                try { _bridge.PlayreportMarkerEnd(); GameBridge.PlayreportUntap(); AppDomain.CurrentDomain.UnhandledException -= OnUnhandled; } catch (Exception) { }   // thread "playreport": a reload is a clean end
                // Audit R7: each step on its own, so a failing Stop can never leave this build's hooks in for the next one.
                try { _session.Stop(); } catch (Exception ex) { UmmLog(modEntry, "Unload: stopping the session failed: " + ex); }
                try { RecoverUnload(); } catch (Exception ex) { UmmLog(modEntry, "Unload: recover step failed: " + ex); }
            }
            catch (Exception ex) { UmmLog(modEntry, "Unload failed: " + ex); }
            finally
            {
                try { if (_harmony != null) _harmony.UnpatchAll(modEntry.Info.Id); }
                catch (Exception ex) { UmmLog(modEntry, "Unload: removing the hooks failed: " + ex); }
            }
            GameBridge.LogfileClosing(true);   // #153: the buffered log is written out and the file released
            _enabled = false;
            return true;
        }

        #region hookcheck
        /// <summary>The hooks that used to sit in Load itself (orders, outcomes, conversations, vendors, saves). In their own
        /// method so a game type that a new game build no longer has fails this method only, not the whole load.</summary>
        static void InstallCoreHooks(HarmonyInstance harmony)
        {
            // The game's public Run(cmd) only forwards to an internal Run(cmd, fromQueue, doNotClearQueue), which is
            // also what starts queued orders. Hooking the inner one catches both; the outer one is the fallback.
            if (!Hook(harmony, "unit orders, inner", typeof(UnitCommands), "Run", new[] { typeof(UnitCommand), typeof(bool), typeof(bool) }, "RunPrefix", true))
                Hook(harmony, "unit orders (co-op cannot work without this)", typeof(UnitCommands), "Run", new[] { typeof(UnitCommand) }, "RunPrefix");
            GameBridge.OutcomeDamageHooked = Hook(harmony, "damage (clients will apply their own damage)", typeof(RuleDealDamage), "OnTrigger", new[] { typeof(RulebookEventContext) }, "OutcomePrefix");
            GameBridge.OutcomeHealHooked = Hook(harmony, "healing (clients will apply their own healing)", typeof(RuleHealDamage), "OnTrigger", new[] { typeof(RulebookEventContext) }, "OutcomePrefix");
            var dialogs = typeof(Kingmaker.Controllers.Dialog.DialogController);
            Hook(harmony, "conversation start (conversations will not be shared)", dialogs, "StartDialog", new[] { typeof(Kingmaker.DialogSystem.Blueprints.BlueprintDialog), typeof(UnitEntityData), typeof(UnitEntityData), typeof(Kingmaker.View.MapObjects.MapObjectView), typeof(Kingmaker.Localization.LocalizedString) }, "DialogStartPrefix");
            Hook(harmony, "conversation begins", dialogs, "StartScheduledDialogImmediately", new Type[0], "DialogBeganPrefix", false, "DialogBeganPostfix");
            Hook(harmony, "conversation answers (conversations will not be shared)", dialogs, "SelectAnswer", new[] { typeof(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer), typeof(UnitEntityData) }, "DialogAnswerPrefix");
            Hook(harmony, "conversation end", dialogs, "StopDialog", new Type[0], "DialogStopPrefix");
            Hook(harmony, "skill checks in conversations", typeof(Kingmaker.RuleSystem.Rules.RuleSkillCheck), "OnTrigger", new[] { typeof(RulebookEventContext) }, "SkillCheckPrefix", false, "SkillCheckPostfix");
            Hook(harmony, "vendor deals (a client's purchases will not reach the host)", typeof(Kingmaker.Items.VendorLogic), "Deal", new Type[0], "DealPrefix");
            var saves = typeof(Kingmaker.EntitySystem.Persistence.SaveManager);
            Hook(harmony, "save folder, list refresh", saves, "UpdateSaveListAsync", new Type[0], "NothingPrefix", true, "SaveListFix");
            Hook(harmony, "save folder, list task", saves, "UpdateSaveListTask", new Type[0], "SaveListFix", true);
            Hook(harmony, "save folder, new saves", saves, "PrepareSave", new[] { typeof(Kingmaker.EntitySystem.Persistence.SaveInfo) }, "NothingPrefix", true, "NewSaveFix");
        }

        /// <summary>The hooks that came after the Install list in Load (rests, summons, level-ups, world map, kingdom).</summary>
        static void InstallCoreLateHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "rests (clients will keep used spells after the host rests)", typeof(Kingmaker.Controllers.Rest.RestController), "ApplyRest", new[] { typeof(Kingmaker.UnitLogic.UnitDescriptor) }, "NothingPrefix", false, "RestPostfix");
#if !COOP_STUBS
            GameBridge.SpawnMonsterHooked = Hook(harmony, "summons, clients (each copy would make its own summons, the enemy's not at all)", typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionSpawnMonster), "RunAction", new Type[0], "SpawnMonsterPrefix");
            Hook(harmony, "summons, host (clients will not see the host's summons)", typeof(Kingmaker.RuleSystem.Rules.RuleSummonUnit), "OnTrigger", new[] { typeof(RulebookEventContext) }, "NothingPrefix", false, "SummonPostfix");
            // LevelUpController.Commit() is the level-up window's "done" (CharacterBuildController.Commit calls it).
            // Prefix: Commit's ApplyLevelup empties LevelUpActions, so the plan must be read before it runs.
            Hook(harmony, "level-ups (a client's level-up will be replaced by the host's save)", typeof(Kingmaker.UnitLogic.Class.LevelUp.LevelUpController), "Commit", new Type[0], "LevelUpCommitPrefix", false, "LevelUpCommitPostfix");
            // #430 step 3: the level-up window's opening (the event handler). Its JToken parameter is from Newtonsoft.Json,
            // which the build does not reference: it is looked up by name (the hook scanner reads `Type x = Type.GetType("...")`).
            Type jtoken = Type.GetType("Newtonsoft.Json.Linq.JToken, Newtonsoft.Json");
            Hook(harmony, "level-up check (a joined player could open the level-up window for a level-up the host refuses)", typeof(Kingmaker.UI.LevelUp.CharacterBuildController), "HandleLevelUpStart",
                new[] { typeof(Kingmaker.UnitLogic.UnitDescriptor), jtoken, typeof(Action), typeof(Kingmaker.UnitLogic.Class.LevelUp.LevelUpState.CharBuildMode) }, "LevelCheckPrefix");
#endif
#if !COOP_STUBS
            // World map: the clicks a player's travel ends in. On a client they are cancelled and sent to the host,
            // which makes the same call. Only the host's clock, encounter rolls and pawn move.
            var map = typeof(Kingmaker.Globalmap.GlobalMapRules);
            Hook(harmony, "world map: travel to a location (a client's travel would split the clock)", map, "GoToLocationRevealed", new[] { typeof(Kingmaker.Globalmap.GlobalMapLocation) }, "MapGoToLocationPrefix");
            Hook(harmony, "world map: travel to a marker", map, "GoToMarker", new[] { typeof(Kingmaker.Globalmap.GlobalMapUiDirectionMarker) }, "MapGoToMarkerPrefix");
            Hook(harmony, "world map: travel by compass direction", map, "TravelByDirection", new[] { typeof(Kingmaker.Globalmap.GlobalMapLocation) }, "MapDirectionPrefix");
            Hook(harmony, "world map: travel to a position (console UI)", map, "TravelToMapPosition", new[] { typeof(Kingmaker.Globalmap.State.MapPosition) }, "MapPositionPrefix", true);
            Hook(harmony, "world map: pause or continue travel", map, "OnBreak", new Type[0], "MapBreakPrefix");
            Hook(harmony, "world map: stop button", typeof(Kingmaker.Globalmap.GlobalMapUI), "OnStop", new Type[0], "MapStopPrefix", true);
            Hook(harmony, "world map: enter a location", map, "EnterLocation", new Type[0], "MapEnterPrefix");
            Hook(harmony, "world map: enter an encounter", map, "EnterEncounter", new Type[0], "MapEncounterPrefix");
            Hook(harmony, "world map: teleport circle", typeof(Kingmaker.UI.GlobalMap.Teleport.TeleportModel), "Go", new Type[0], "MapTeleportPrefix", true);
            Hook(harmony, "world map: claim a resource", typeof(Kingmaker.Globalmap.State.LocationData), "ClaimResource", new Type[0], "MapClaimPrefix");

            // Kingdom: host-only. On a client each of these is cancelled with a log line; the host's change reaches
            // the client through the state check (story.kingdom) and a save.
            var task = typeof(Kingmaker.Kingdom.Tasks.KingdomTask);
            var settlement = typeof(Kingmaker.Kingdom.Settlements.SettlementState);
            Hook(harmony, "kingdom: start an event or project", task, "Start", new[] { typeof(bool) }, "KingdomAlwaysPrefix");
            Hook(harmony, "kingdom: start an event (event override)", typeof(Kingmaker.Kingdom.Tasks.KingdomTaskEvent), "Start", new[] { typeof(bool) }, "KingdomAlwaysPrefix");
            Hook(harmony, "kingdom: assign an advisor to an event", task, "HandleByLeader", new[] { typeof(Kingmaker.Kingdom.LeaderState) }, "KingdomScreenPrefix");
            Hook(harmony, "kingdom: take an advisor off an event", task, "CancelLeader", new[] { typeof(bool) }, "KingdomScreenPrefix");
            Hook(harmony, "kingdom: cancel an event", task, "Cancel", new Type[0], "KingdomScreenPrefix");
            Hook(harmony, "kingdom: ignore an event", task, "IgnoreTask", new[] { typeof(bool) }, "KingdomAlwaysPrefix");
            Hook(harmony, "kingdom: ignore an event (event override)", typeof(Kingmaker.Kingdom.Tasks.KingdomTaskEvent), "IgnoreTask", new[] { typeof(bool) }, "KingdomAlwaysPrefix");
            Hook(harmony, "kingdom: choose an advisor", typeof(Kingmaker.Kingdom.LeaderState), "SetLeaderSelection", new[] { typeof(Kingmaker.Kingdom.LeaderState.Leader) }, "KingdomAlwaysPrefix");
            Hook(harmony, "kingdom: build", settlement, "Build", new[] { typeof(Kingmaker.Kingdom.Settlements.BlueprintSettlementBuilding), typeof(Kingmaker.Kingdom.Settlements.SettlementGridTopology.Slot), typeof(bool) }, "KingdomScreenPrefix");
            Hook(harmony, "kingdom: sell a building", settlement, "Sell", new[] { typeof(Kingmaker.Kingdom.Settlements.SettlementBuilding) }, "KingdomAlwaysPrefix");
            Hook(harmony, "kingdom: upgrade a building", settlement, "UpgradeBuilding", new[] { typeof(Kingmaker.Kingdom.Settlements.SettlementBuilding) }, "KingdomAlwaysPrefix");
            Hook(harmony, "kingdom: upgrade a settlement", settlement, "LevelUp", new Type[0], "KingdomScreenPrefix");
            Hook(harmony, "kingdom: found a settlement", typeof(Kingmaker.Kingdom.RegionState), "FoundSettlement", new[] { typeof(Kingmaker.Kingdom.RegionSettlementLocation), typeof(string) }, "KingdomAlwaysPrefix");
            Hook(harmony, "kingdom: skip a day", typeof(Kingmaker.Kingdom.KingdomState), "SkipTime", new Type[0], "KingdomAlwaysPrefix");
            Hook(harmony, "kingdom: name the kingdom", typeof(Kingmaker.Kingdom.KingdomState), "SetKingdomName", new[] { typeof(string) }, "KingdomAlwaysPrefix");
            Hook(harmony, "kingdom: buy build points", typeof(Kingmaker.UI.Kingdom.KingdomPurchaseBuildPoint), "OnConfirmClick", new Type[0], "KingdomAlwaysPrefix", true);
            // #269: three changes the kingdom screen could still make on a joined copy. The claim and the take-back are
            // UI methods (no caller in the game's own code besides its windows); a settlement's name is also set by the
            // game when it builds RegionState and founds a settlement, so it is refused only in the screen, in a game.
            Hook(harmony, "kingdom: start a region claim", typeof(Kingmaker.Kingdom.UI.KingdomRegionUIView), "StartClaimProject", new Type[0], "KingdomAlwaysPrefix");
            Hook(harmony, "kingdom: take back an ignored event", typeof(Kingmaker.Kingdom.UI.KingdomEventUIView), "UnignoreTask", new[] { typeof(bool) }, "KingdomAlwaysPrefix");
            Hook(harmony, "kingdom: rename a settlement", settlement, "set_Name", new[] { typeof(string) }, "KingdomRenamePrefix");
#endif
        }

        /// <summary>Runs one part of the hook installation; anything it throws (a game type gone, say) is logged, never fatal.</summary>
        static void Safely(string what, Action install)
        {
            try { install(); }
            catch (Exception ex)
            {
                _hooksWanted++;
                _hookErrors.Add(what + ": " + ex.GetType().Name + ": " + ex.Message);
                try { UmmLog(_mod, "Co-op: " + what + " failed, the hooks after the failure in it are not installed: " + ex); } catch (Exception) { }
            }
        }
        #endregion

        static bool Hook(HarmonyInstance harmony, string label, Type type, string method, Type[] args, string prefix, bool quietIfMissing = false, string postfix = null)
        {
            if (!quietIfMissing) _hooksWanted++;
            try
            {
                // Always name the parameter types: a lookup by name alone throws on an overloaded method.
                MethodInfo original = AccessTools.Method(type, method, args);
                if (original == null) throw new MissingMethodException(type.Name + "." + method + " not found");
                MethodInfo patch = typeof(Hooks).GetMethod(prefix, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo after = postfix == null ? null : typeof(Hooks).GetMethod(postfix, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                // A misnamed or misplaced patch method used to install silently without it (the floors postfix did, 2026-11-29).
                if (patch == null) throw new MissingMethodException("patch method Hooks." + prefix + " not found");
                if (postfix != null && after == null) throw new MissingMethodException("patch method Hooks." + postfix + " not found");
                string skip = GameBridge.HookcheckSkip(original, prefix, postfix);   // hookcheck: its feature is off for this run
                if (skip != null) { UmmLog(_mod, "Co-op: hook not installed - " + label + ": " + skip); if (!quietIfMissing) _hookErrors.Add(label + ": not installed, " + skip); return false; }
                harmony.Patch(original, prefix: new HarmonyMethod(patch), postfix: after == null ? null : new HarmonyMethod(after));
                GameBridge.HookcheckInstalled(original, label);
                GameBridge.ForeignNote(original, label, prefix, postfix);   // issue #44
                if (quietIfMissing) _hooksWanted++;
                _hooksInstalled++;
                return true;
            }
            catch (Exception ex)
            {
                UmmLog(_mod, "Hook failed - " + label + ": " + ex);
                if (!quietIfMissing) _hookErrors.Add(label + ": " + ex.Message);
                GameBridge.HookcheckFailed(label, prefix, postfix, quietIfMissing, ex.Message);   // hookcheck: a feature's hook takes its feature off
                return false;
            }
        }

        static void TrySteam()
        {
            try
            {
                SteamGlue.Install();
                _steam = SteamState.Ready;
                _name = SteamGlue.Name();
                LogScrub.Learn(_name, true);   // #79: before the sign-in line below
                try { _session.PlayerKey = SteamGlue.MyKey(); } catch (Exception) { }
                if (_bridge != null) _bridge.Log("Steam: signed in as '" + _name + "' after " + _steamWaited.ToString("0") + " s; invites available");
            }
            catch (InvalidOperationException)
            {
                // Steam is not up yet. Checking once at start-up is not enough; keep trying for a while.
                if (_steamWaited >= SteamGiveUpSeconds) SteamFailed("Steam did not start");
            }
            catch (Exception ex)
            {
                SteamFailed(ex.GetType().Name);
                UmmLog(_mod, "Steam invites unavailable: " + ex.Message);
            }
        }

        /// <summary>The test bot's Steam mode: null when Steam is signed in, else why not (yet).</summary>
        internal static string SteamProblemForBot()
        {
            if (_steam == SteamState.Ready) return null;
            return _steam == SteamState.Waiting ? "the game has not started Steam yet" : "Steam is not available (" + _steamProblem + ")";
        }

        /// <summary>Audit R3: errors that can repeat every frame or every order: the stack once per kind, then at most
        /// one short line per kind every 10 s with the count left out.</summary>
        static readonly FailLog _failLog = new FailLog(10);
        static void FailLine(string what, Exception ex)
        {
            string line = _failLog.Line(what, ex, UnityEngine.Time.realtimeSinceStartup);
            if (line != null && _bridge != null) _bridge.Log(line);
        }

        static void SteamFailed(string why)
        {
            _steam = SteamState.Unavailable;
            _steamProblem = why;
            if (_bridge != null) _bridge.Log("Steam: not available (" + why + "); direct connection only");
        }

        static float _steamInviteFailLoggedAt = -1000f;

        /// <summary>Audit R6: an error while taking a Steam invite turns Steam off only when Steam itself is missing (no
        /// library, no entry point, a type that does not load). Anything else (a session step, a lobby that went away)
        /// is logged, at most once every 30 s with its stack, and Steam stays usable for the next invite.</summary>
        static void SteamInviteFailed(UnityModManager.ModEntry modEntry, Exception ex)
        {
            if (ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is TypeLoadException)
            {
                SteamFailed(ex.GetType().Name); UmmLog(modEntry, "Steam invite handling failed: " + ex);
                return;
            }
            float now = UnityEngine.Time.realtimeSinceStartup;
            if (now - _steamInviteFailLoggedAt < 30f) return;
            _steamInviteFailLoggedAt = now;
            UmmLog(modEntry, "Steam invite handling failed (Steam stays on): " + ex);
            if (_bridge != null) _bridge.Log("Steam: an invite could not be taken (" + ex.GetType().Name + ": " + ex.Message + "); Steam stays on, try the invite again");
        }

        static bool OnToggle(UnityModManager.ModEntry modEntry, bool value)
        {
            _enabled = value;
            if (!value) _session.Stop();
            return true;
        }

        /// <summary>#435: the test bot's tick, timed outside the mod's frame total (the host's crowd-spawn was not counted anywhere).</summary>
        static readonly int FcBot = Framecost.RegisterHook("bot.tick");

        static void OnUpdate(UnityModManager.ModEntry modEntry, float dt)
        {
            // The mod manager passes game time, which stands still while the game is paused. The session's timers
            // (corrections, state checks, the test bot's waits) must keep running then, so use real time.
            dt = Math.Min(UnityEngine.Time.unscaledDeltaTime, 1f);

            if (!_enabled) return;
            GameBridge.StallBeat();   // thread "stallwatch": a frame finished; a stall of 10 s is logged from another thread
            _bridge.TestfxTick(modEntry.Path, dt);   // speed: lighter graphics on test copies (autotest/testfx.txt)
            _bridge.BotTutorialTick(dt);   // q886: the game's tutorial windows closed while the test bot runs (they hold the game in EscMode)

            if (_steam == SteamState.Waiting)
            {
                _steamRetryTimer += dt; _steamWaited += dt;
                if (_steamRetryTimer >= SteamRetrySeconds) { _steamRetryTimer = 0; TrySteam(); }
            }
            else if (_steam == SteamState.Ready)
            {
                // Accepting a Steam invite or pressing "Join Game" lands here, also when it started the game.
                try { SteamGlue.JoinIfInvited(_session, _name); }
                catch (Exception ex) { SteamInviteFailed(modEntry, ex); }
            }

            Framecost.AllocBegin();   // #156: heap growth and collections while each top slot runs
            long fc = Framecost.Begin();   // thread "framecost": the two top slots of the mod's frame
            GameBridge.Stalls.Part("session");
            try { _session.Update(dt); }
            catch (Exception ex) { FailLine("Update failed", ex); }
            GameBridge.Stalls.Part("bridge");
            Framecost.End(Framecost.Session, fc); Framecost.AllocEnd(Framecost.Session); Framecost.AllocBegin(); fc = Framecost.Begin();
            try { _bridge.Tick(dt, _session); }
            catch (Exception ex) { FailLine("Diagnostics failed", ex); }   // audit R3: into the mod's own log too (the file "Save my logs" collects)
            Framecost.End(Framecost.Bridge, fc); Framecost.AllocEnd(Framecost.Bridge);
            GameBridge.Stalls.Part(null);
            _bridge.FramecostFrameEnd(_session);
            try { _session.FlushSends(); } catch (Exception) { }   // audit P2: this frame's sends leave now, not next frame
            if (!_saveFolderDone && Kingmaker.Game.Instance != null && Kingmaker.Game.Instance.SaveManager != null)
            {
                // Mods/KingmakerCoop/savefolder.txt names a folder for this copy's saves (relative to the game's folder,
                // or absolute). Meant for a test copy, so it stops writing into the real saves.
                _saveFolderDone = true;
                try
                {
                    string file = System.IO.Path.Combine(modEntry.Path, "savefolder.txt");
                    string pairFile = System.IO.Path.Combine(modEntry.Path, Pairtag.PairFile);
                    string pair = System.IO.File.Exists(pairFile) ? Pairtag.ParseId(System.IO.File.ReadAllText(pairFile)) : "";
                    string gameFolder = System.IO.Path.GetFullPath(System.IO.Path.Combine(modEntry.Path, "..", ".."));
                    string folder = Pairtag.ResolveSaveFolder(gameFolder, System.IO.File.Exists(file) ? System.IO.File.ReadAllText(file) : "", pair);
                    if (pair != "") _bridge.Log("Test pair \"" + pair + "\": own save folder and port (pair.txt)");
                    if (folder.Length > 0)
                    {
                        // (pair copies and plain savefolder copies alike)
                        // The game unpacks the loaded save's areas into one folder under LocalLow that every copy on this
                        // PC shares, and empties it on each load: two copies loading at once fail. A copy with its own save folder (pair or savefolder) gets its own.
                        var stash = typeof(Kingmaker.Game).Assembly.GetType("Kingmaker.EntitySystem.Persistence.AreaDataStash");
                        var areas = stash == null ? null : stash.GetField("s_Folder", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                        if (areas == null) _bridge.Log("Areas folder: still shared (AreaDataStash.s_Folder not found)");
                        else
                        {
                            string own = System.IO.Path.Combine(gameFolder, "KcAreas");
                            System.IO.Directory.CreateDirectory(own);
                            areas.SetValue(null, own);
                            _bridge.Log("Areas folder: " + own);
                        }
                    }
                    if (folder.Length > 0)
                    {
                        string usual = Kingmaker.Game.Instance.SaveManager.SavePath;
                        _bridge.Log("Save folder: " + _bridge.UseSaveFolder(folder, usual, Pairtag.MaySeedFromUsual(pair)));
                    }
                }
                catch (Exception ex) { _bridge.Log("Could not switch the save folder: " + ex.Message); }
            }
            long fcBot = Framecost.Begin();   // #435: the test bot's own steps (a crowd-spawn on the host), listed apart from the mod's frame
            try { _bot.Tick(dt); }
            catch (Exception ex) { UmmLog(modEntry, "Test bot failed: " + ex.Message); }
            Framecost.End(FcBot, fcBot);
            _bridge.CloudoffTick(modEntry.Path, dt);   // #351: on a test copy the game's Steam Cloud copy of saves is off
        }

        /// <summary>True when this machine must leave damage and healing to the host.</summary>
        internal static bool HostDecidesOutcomes
        {
            get { return _enabled && _session != null && _session.HostDecidesOutcomes; }
        }

        /// <summary>Used by the Harmony hook. Returns false to cancel an order on this machine.</summary>
        internal static bool AllowLocalRun(UnitCommands commands, UnitCommand cmd)
        {
            if (!_enabled || _session == null) return true;
            try { return _bridge.OnLocalRun(_session, commands, cmd); }
            catch (Exception ex)
            {
                FailLine("Order hook failed", ex);
                return true;
            }
        }

        // ---------------------------------------------------------------- mod manager window (Ctrl+F10)

        static void OnGUI(UnityModManager.ModEntry modEntry)
        {
            foreach (string error in _hookErrors)
                GUILayout.Label("WARNING: hook failed - " + error);
            if (_hooksInstalled == 0)
                GUILayout.Label("WARNING: no game hooks could be installed. The mod does not match this game version and will do nothing.");

            GUILayout.Label("Status: " + _session.Status + "   (hooks " + _hooksInstalled + "/" + _hooksWanted + ")");
            GameBridge.HookcheckGUI();   // thread "hookcheck"
            if (GameBridge.VendorNotice != "") GUILayout.Label(GameBridge.VendorNotice);
            if (_session.RefusalRecent) GUILayout.Label("Not done on the host: " + _session.LastRefusal);
            if (_bot != null && _bot.Enabled) GUILayout.Label("Test bot enabled (autotest/enable.txt): " + (_bot.Status == "" ? "waiting for autotest/run.txt" : _bot.Status));

            // For testing: drop a numbered line in this copy's log, so "after marker 3 I looted the chest" can be matched up.
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Mark this moment in the log", GUILayout.Width(240))) { _session.AddMarker(); _markerNote = "Marker " + _session.LastMarker + " written" + (_session.LastMarker.Contains("-") ? " in every copy's log" : ""); }
            GUILayout.Label(_markerNote);
            GUILayout.EndHorizontal();
            LeaveGUI();
            PrecheckGUI();
            GameBridge.SwitchesGUI(_session);   // thread "switches": the Features section, also before joining

            if (_session.Mode == SessionMode.Offline) { OfflineGUI(modEntry); return; }

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(_session.Mode == SessionMode.Host ? "Stop hosting" : "Leave", GUILayout.Width(140)))
            {
                GUILayout.EndHorizontal();
                _session.Leave(_session.Mode == SessionMode.Host ? "stopped hosting" : "left");
                return;
            }
            // #396 (switch "hostturns"): end with one more save handed over to everyone, with who controls whom
            if (_session.CanHandOver && GUILayout.Button("End session and hand over the save", GUILayout.Width(280))) _session.EndAndHandOver();
            GUILayout.EndHorizontal();

            foreach (string warning in _session.Warnings) GUILayout.Label("WARNING: " + warning);
            if (_session.Mode == SessionMode.Host) JoinAskGUI();   // #49
            if (_session.AreaMismatch)
                GUILayout.Label("WARNING: the host is in '" + _session.HostArea + "' but you are somewhere else. Load the host's save.");

            if (_session.Mode == SessionMode.Host) SteamHostGUI(modEntry);
            if (_session.Mode == SessionMode.Host) DirectHostGUI();

            // ---- saves
            if (_session.Mode == SessionMode.Host)
            {
                _session.AutoSendSaves = GUILayout.Toggle(_session.AutoSendSaves, " Send my save automatically (when someone joins, after travel, rest and level-ups)");
                // Issue #50: off, a joiner with another version of this mod is refused, with both versions named.
                _allowOtherMods = GUILayout.Toggle(_allowOtherMods, " Let a player with another version of this mod join (not advised: things go out of step in places)");
                _session.AllowOtherModVersions = _allowOtherMods;
                SteamGlue.AllowOtherVersions(_allowOtherMods);   // issue #121: the Steam lobby says so to joiners
                if (GUILayout.Button("Send my newest save to everyone now", GUILayout.Width(300))) _session.SendLatestSave();
                BackupGUI();
            }
            else
            {
                _session.AutoLoadSaves = GUILayout.Toggle(_session.AutoLoadSaves, " Load the host's saves automatically");
                if (GUILayout.Button(_session.SyncButtonLabel, GUILayout.Width(300))) _session.PressSyncToHost();   // by hand (#112); switch "syncbutton": confirm + wait
                if (_session.SyncButtonNote != "" && FeatureSwitches.On(FeatureSwitches.SyncButton)) GUILayout.Label(_session.SyncButtonNote);
            }
            if (!string.IsNullOrEmpty(_session.SaveNotice)) GUILayout.Label(_session.SaveNotice);
            if (_session.DiskNotice != "" && _session.DiskNotice != _session.SaveNotice) GUILayout.Label(_session.DiskNotice);   // #398
            if (!string.IsNullOrEmpty(_session.SoloBackupNotice)) GUILayout.Label(_session.SoloBackupNotice);   // follow-up to #24
            if (_bridge != null && _bridge.StashStatusLine != "") GUILayout.Label(_bridge.StashStatusLine);
            RecoverGUI();
            LanesGUI();

            // ---- what is shared live
            _session.SyncBelongings = GUILayout.Toggle(_session.SyncBelongings, " Share inventory, gold, experience and equipment live (same setting on every machine)");
            GameBridge.SyncBuffs = GUILayout.Toggle(GameBridge.SyncBuffs, " Copy the host's buffs and conditions (same setting on every machine)");
            { bool autonomy = GUILayout.Toggle(GameBridge.AutonomyLog, " Joined player: log what this copy still runs on its own (logs/autonomy-*.txt; changes nothing)"); if (autonomy != GameBridge.AutonomyLog) _session.SetFeature(FeatureSwitches.Autonomy, autonomy, "mod window"); }   // the "autonomy" switch

            GUILayout.Label("Players:");
            foreach (PlayerInfo p in _session.Players)
                GUILayout.Label("  " + p.Name + (p.Id == _session.LocalId ? " (you)" : "") + (p.Id == Session.HostId ? " [host]" : ""));
            GroupRulesGUI();   // N-PLAYER P2: conversation speaker, stand-in, kingdom screen

            GUILayout.Label(_session.Mode == SessionMode.Host ? "Party (click a name to hand the character to the next player):" : "Party:");
            foreach (PartySlot slot in _session.Party)
            {
                int owner = _session.OwnerOf(slot.UnitId);
                GUILayout.BeginHorizontal();
                GUILayout.Label("  " + slot.Name, GUILayout.Width(220));
                if (_session.Mode == SessionMode.Host)
                {
                    if (GUILayout.Button(_session.PlayerName(owner), GUILayout.Width(200)))
                        _session.Assign(slot.UnitId, NextPlayer(owner));
                }
                else
                {
                    GUILayout.Label(_session.PlayerName(owner) + (owner == _session.LocalId ? " (you)" : ""), GUILayout.Width(200));
                }
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>Host (#49): each player waiting to be let in from the public lobby, with Let in and Refuse.</summary>
        static void JoinAskGUI()
        {
            if (!_session.AskBeforeLettingIn) return;
            List<Session.JoinAsk> asks = _session.JoinAsks;
            if (asks.Count == 0) { GUILayout.Label("Public lobby: you are asked before each new player is let in."); return; }
            foreach (Session.JoinAsk ask in asks)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(ask.Name + " asks to join (" + _session.JoinAskSecondsLeft(ask) + " s left)", GUILayout.Width(360));
                bool letIn = GUILayout.Button("Let in", GUILayout.Width(90));
                bool refuse = GUILayout.Button("Refuse", GUILayout.Width(90));
                GUILayout.EndHorizontal();
                if (letIn) _session.LetIn(ask.Conn);
                else if (refuse) _session.RefuseJoin(ask.Conn);
            }
        }

        static void OfflineGUI(UnityModManager.ModEntry modEntry)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Your name", GUILayout.Width(110));
            _name = GUILayout.TextField(_name, 24, GUILayout.Width(200));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Steam", GUILayout.Width(110));
            if (_steam == SteamState.Ready)
            {
                if (GUILayout.Button(_openToCode ? "Host through Steam (public lobby)" : "Host through Steam (friends only)", GUILayout.Width(260)))
                {
                    try { SteamGlue.Host(_session, _name, _openToCode); }
                    catch (Exception ex) { SteamFailed(ex.GetType().Name); UmmLog(modEntry, "Steam hosting failed: " + ex); }
                }
                GUILayout.Label("To join: accept a friend's invite, or use Join Game on them in your friends list.");
            }
            else if (_steam == SteamState.Waiting) GUILayout.Label("Waiting for the game to start Steam...");
            else GUILayout.Label("Steam invites unavailable (" + _steamProblem + "). Use the address fields below.");
            GUILayout.EndHorizontal();

            if (_steam == SteamState.Ready)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Join code", GUILayout.Width(110));
                _lobbyText = GUILayout.TextField(_lobbyText, 24, GUILayout.Width(200));
                if (GUILayout.Button("Join by code", GUILayout.Width(180)))
                {
                    ulong lobby = P2PTransport.ParseLobbyCode(_lobbyText);
                    if (lobby == 0) _joinHint = "That is not a join code: it looks like K7Q-2M9X (or the long lobby number).";
                    else
                    {
                        _joinHint = "";
                        try { SteamGlue.Join(_session, _name, lobby); }
                        catch (Exception ex) { SteamFailed(ex.GetType().Name); UmmLog(modEntry, "Steam join failed: " + ex); }
                    }
                }
                GUILayout.EndHorizontal();
                _openToCode = GUILayout.Toggle(_openToCode, " When I host through Steam, make it a public lobby: anyone who finds it or has the join code can ask to join, and I am asked before each new player is let in");
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label("Direct: port", GUILayout.Width(110));
            _port = GUILayout.TextField(_port, 5, GUILayout.Width(80));
            if (GUILayout.Button("Host a game", GUILayout.Width(140))) { _session.AskBeforeLettingIn = false; _session.StartHost(ParsePort(), _name); }   // #49: only the public Steam lobby asks
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Direct: address", GUILayout.Width(110));
            _address = GUILayout.TextField(_address, 64, GUILayout.Width(200));
            if (GUILayout.Button("Join", GUILayout.Width(140))) DirectJoin();
            GUILayout.EndHorizontal();

            // A failed join used to show for one frame before the window went back to this page: keep the reason here.
            if (!string.IsNullOrEmpty(_joinHint)) GUILayout.Label(_joinHint);
            if (!string.IsNullOrEmpty(_session.LastProblem))
            {
                GUILayout.Label("Last attempt: " + _session.LastProblem);
                GUILayout.Label(JoinAdvice(_session.LastProblem));
            }

            GUILayout.Label("The host loads their save first. Everyone else just joins: the host's save is sent and loaded automatically.");
        }

        /// <summary>Invite controls for a host using Steam. P2PTransport itself names no Steam types.</summary>
        static void SteamHostGUI(UnityModManager.ModEntry modEntry)
        {
            var lagged = _session.Net as LagTransport;
            var steam = (lagged != null ? lagged.Inner : _session.Net) as P2PTransport;
            if (steam == null || !steam.LobbyReady) return;
            try
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Invite friends (Steam overlay)", GUILayout.Width(240))) steam.InviteFriends();
                string code = P2PTransport.LobbyCode(steam.LobbyId);
                GUILayout.Label("Join code " + code, GUILayout.Width(200));
                if (GUILayout.Button("Copy", GUILayout.Width(70))) GUIUtility.systemCopyBuffer = code;
                GUILayout.EndHorizontal();

                // The overlay does not open in every game or on every system, so friends can also be invited from here.
                _friendsAge += Time.unscaledDeltaTime;
                if (_friends == null || _friendsAge > 10f) { _friends = steam.OnlineFriends(); _friendsAge = 0; }
                if (_friends.Count > 0) GUILayout.Label("Or invite a friend who is online:");
                int shown = 0;
                foreach (KeyValuePair<ulong, string> friend in _friends)
                {
                    if (shown++ >= 12) break;
                    if (GUILayout.Button("Invite " + friend.Value, GUILayout.Width(300))) steam.Invite(friend.Key);
                }
            }
            catch (Exception ex) { SteamFailed(ex.GetType().Name); UmmLog(modEntry, "Steam invite failed: " + ex); }
        }

        // ---------------------------------------------------------------- leave: notices, rejoin, logs, kept co-op saves

        static string _keepSavesText;

        /// <summary>
        /// Thread "leave": the hook that remembers which save is in play (so it is never tidied away), the quit handler
        /// that says goodbye, the mod folder for the log bundle and the list of co-op saves the mod made, and the
        /// number of co-op saves to keep (Mods/KingmakerCoop/keep-coop-saves.txt, default 5).
        /// </summary>
        /// <summary>Thread "travelsave" (#187): the host's save for the others is made in the loading screen of an area change.</summary>
        static void InstallTravelsaveHooks(HarmonyInstance harmony)
        {
#if !COOP_STUBS
            Hook(harmony, "area change begins (travel save in the loading screen)", typeof(Kingmaker.Game), "LoadArea",
                new[] { typeof(Kingmaker.Blueprints.Area.BlueprintArea), typeof(Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint), typeof(Kingmaker.EntitySystem.Persistence.AutoSaveMode), typeof(bool), typeof(Kingmaker.EntitySystem.Persistence.SaveInfo) },
                "TravelsaveLoadAreaPrefix");
            Hook(harmony, "area change, last step (travel save in the loading screen)", typeof(Kingmaker.Game), "AreaLoadingComplete", new Type[0], "TravelsaveAreaCompletePrefix");
#endif
        }

        /// <summary>#373 (switch "skipautosave", opt-in): a joined copy skips the game's own autosaves (GameBridge.Ownsave.cs).</summary>
        static void InstallOwnsaveHooks(HarmonyInstance harmony)
        {
#if !COOP_STUBS
            Hook(harmony, "the game's autosaves on a joined copy (skipped with skipautosave)", typeof(Kingmaker.Game), "SaveGame",
                new[] { typeof(Kingmaker.EntitySystem.Persistence.SaveInfo), typeof(Action) }, "OwnsaveSaveGamePrefix");
            Hook(harmony, "the game's area-change autosave on a joined copy (skipped with skipautosave)", typeof(Kingmaker.Game), "LoadArea",
                new[] { typeof(Kingmaker.Blueprints.Area.BlueprintArea), typeof(Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint), typeof(Kingmaker.EntitySystem.Persistence.AutoSaveMode), typeof(bool), typeof(Kingmaker.EntitySystem.Persistence.SaveInfo) },
                "OwnsaveLoadAreaPrefix");
#endif
        }

        /// <summary>Thread "scriptunits" (#389): units made by level scripts are named by the host and paired, made or hidden on a joined copy.
        /// Each is a public override of GameAction.RunAction() in 2.1.7b. Never blocks the call.</summary>
        static void InstallScriptunitsHooks(HarmonyInstance harmony)
        {
#if !COOP_STUBS
            Hook(harmony, "script spawn (units from a level script get the host's ids)", typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.Spawn), "RunAction", new Type[0], "ScriptunitsPrefix", false, "ScriptunitsPostfix");
            Hook(harmony, "script summon (units from a level script get the host's ids)", typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.Summon), "RunAction", new Type[0], "ScriptunitsPrefix", false, "ScriptunitsPostfix");
            Hook(harmony, "script unit copy (units from a level script get the host's ids)", typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.SummonUnitCopy), "RunAction", new Type[0], "ScriptunitsPrefix", false, "ScriptunitsPostfix");
            Hook(harmony, "script recruit of an inactive companion (paired with the host's id)", typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.RecruitInactive), "RunAction", new Type[0], "ScriptunitsPrefix", false, "ScriptunitsPostfix");
            Hook(harmony, "unlinked monster spawn (units from a level script get the host's ids)", typeof(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionSpawnUnlinkedMonster), "RunAction", new Type[0], "ScriptunitsPrefix", false, "ScriptunitsPostfix");
#endif
        }

        /// <summary>Thread "scripttravel" (#371): a joined copy leaves a story script's change to another area to the host's save.
        /// Each is a public override of GameAction.RunAction() in 2.1.7b.</summary>
        static void InstallScripttravelHooks(HarmonyInstance harmony)
        {
#if !COOP_STUBS
            bool a = Hook(harmony, "story teleport to another area (a joined copy waits for the host's save)", typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.TeleportParty), "RunAction", new Type[0], "ScripttravelPrefix");
            bool b = Hook(harmony, "story entry to the kingdom (a joined copy waits for the host)", typeof(Kingmaker.Designers.EventConditionActionSystem.Actions.EnterKingdomArea), "RunAction", new Type[0], "ScripttravelPrefix");
            bool c = Hook(harmony, "story exit from the capital (a joined copy waits for the host's save)", typeof(Kingmaker.Designers.TempMapCode.Capital.CapitalExit), "RunAction", new Type[0], "ScripttravelPrefix");
            bool d = Hook(harmony, "story entry to the dungeon (a joined copy waits for the host's save)", typeof(Kingmaker.Dungeon.Actions.ActionEnterToDungeon), "RunAction", new Type[0], "ScripttravelPrefix");
            bool e = Hook(harmony, "story step deeper into the dungeon (a joined copy waits for the host's save)", typeof(Kingmaker.Dungeon.Actions.ActionGoDeeperIntoDungeon), "RunAction", new Type[0], "ScripttravelPrefix");
            GameBridge.ScripttravelHooked = a || b || c || d || e;
#endif
        }

        static void InstallLeaveHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "loaded save (old co-op saves are not tidied without it)", typeof(Kingmaker.Game), "LoadGame", new[] { typeof(Kingmaker.EntitySystem.Persistence.SaveInfo) }, "LeaveLoadGamePrefix");
            GameBridge.LeaveModFolder = _mod.Path;
            try
            {
                string file = System.IO.Path.Combine(_mod.Path, "keep-coop-saves.txt");
                int keep;
                string kept = SafeFile.Read(file);   // #395
                if (kept != null && int.TryParse(kept.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out keep) && keep >= 1 && keep <= 100)
                    GameBridge.KeepCoopSaves = keep;
            }
            catch (Exception ex) { UmmLog(_mod, "Could not read keep-coop-saves.txt: " + ex.Message); }
            _keepSavesText = GameBridge.KeepCoopSaves.ToString();
            Application.quitting -= OnQuitting;
            Application.quitting += OnQuitting;
        }

        /// <summary>The game is closing: tell the others, so the host or the players see "left" instead of waiting for silence.</summary>
        static void OnQuitting()
        {
            GameBridge.LogfileClosing(false);   // #153: no frame may follow; flush now and every later line at once
            try { _bridge.PlayreportMarkerEnd(); } catch (Exception) { }   // thread "playreport": closed cleanly, no crash report next time
            try
            {
                if (_session == null || _session.Mode == SessionMode.Offline) return;
                try { _bridge.AutonomyQuit(); } catch (Exception) { }
                _bridge.Log("Co-op: the game is closing; saying goodbye");
                _session.Leave("quit the game");
            }
            catch (Exception) { }
        }

        static float _restoreAskedAt = -100f;

        /// <summary>The host's backups: what the newest one is, and "Restore last backup for everyone" with a second click to confirm (it replaces everyone's progress since then).</summary>
        static void BackupGUI()
        {
            if (!FeatureSwitches.On(FeatureSwitches.AutoBackup)) return;
            GUILayout.Label(_session.RestoreOffer());
            if (!string.IsNullOrEmpty(_session.BackupNotice)) GUILayout.Label(_session.BackupNotice);
            bool asked = Time.realtimeSinceStartup - _restoreAskedAt < 10f;
            if (_session.BackupBusy) { GUILayout.Label("A backup or restore is under way..."); return; }
            if (!asked)
            {
                if (GUILayout.Button("Restore last backup for everyone", GUILayout.Width(300))) _restoreAskedAt = Time.realtimeSinceStartup;
                return;
            }
            GUILayout.Label("This loads the newest backup on your game and on every connected player's. Progress since then is lost. Sure?");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Yes, restore it", GUILayout.Width(150))) { _restoreAskedAt = -100f; _session.RestoreLastBackup(); }
            if (GUILayout.Button("No", GUILayout.Width(80))) _restoreAskedAt = -100f;
            GUILayout.EndHorizontal();
        }

        /// <summary>Design N-PLAYER F6: the earlier notice lines a newer one replaced (only when there are any).</summary>
        static void RecentNoticesGUI()
        {
            List<Noticelog.Line> recent = _session.Notices.Recent(_session.Now);
            if (recent.Count < 2) return;
            GUILayout.Label("Recent:");
            foreach (Noticelog.Line l in recent) GUILayout.Label("  " + Noticelog.Show(l, _session.Now));
        }

        /// <summary>about.txt of "Save my logs" and of each copy's part of a playtest report.</summary>
        static string LogsAbout()
        {
            return "Kingmaker Co-op logs, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " (" + Logfile.ZoneText(DateTimeOffset.Now) + ")" + Environment.NewLine
                + "Mod " + _mod.Info.Version + ", Unity " + Application.unityVersion + ", " + SystemInfo.operatingSystem + Environment.NewLine
                + "Session: " + _session.Mode + " - " + _session.Status + Environment.NewLine
                + "Notice: " + _session.LeaveNotice + Environment.NewLine
                + "Hooks " + _hooksInstalled + "/" + _hooksWanted + (_hookErrors.Count > 0 ? "; failed: " + string.Join("; ", _hookErrors.ToArray()) : "") + Environment.NewLine
                + "Feature switches: " + FeatureSwitches.Summary() + Environment.NewLine + "  " + FeatureSwitches.List() + Environment.NewLine
                + GameBridge.FramecostReport();
        }

        static void LeaveGUI()
        {
            if (!string.IsNullOrEmpty(_session.LeaveNotice)) GUILayout.Label(_session.LeaveNotice);
            RecentNoticesGUI();   // design N-PLAYER F6
            if (!string.IsNullOrEmpty(_session.RescueNotice)) GUILayout.Label(_session.RescueNotice);   // #24
            if (!string.IsNullOrEmpty(_session.SoloBackupNotice)) GUILayout.Label(_session.SoloBackupNotice);   // follow-up to #24
            if (!string.IsNullOrEmpty(_session.TurnNotice)) GUILayout.Label(_session.TurnNotice);   // #396
            GUILayout.BeginHorizontal();
            if (_session.CanRejoin && !_session.Rejoining && GUILayout.Button("Rejoin " + (_session.RejoinTarget == "" ? "the host" : _session.RejoinTarget), GUILayout.Width(300)))
                _session.Rejoin();
            if (_session.Rejoining && GUILayout.Button("Stop trying to reconnect", GUILayout.Width(200))) _session.StopRejoining();
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Save my logs", GUILayout.Width(240)))
            {
                try   // #393: a failure here is reported in the log, never in the player's way
                {
                    string about = LogsAbout();
                    _bridge.SaveLogs(about);
                }
                catch (Exception ex) { _bridge.Log("Co-op: Save my logs failed: " + ex.Message); }
            }
            string saved = _bridge.LogBundleResult;
            GUILayout.Label(saved == "" ? "Puts the game's, the mod manager's and this mod's logs into one zip (no saves)." : "Logs: " + saved);
            GUILayout.EndHorizontal();

            // Thread "playreport": every copy's logs and state into one folder on the host's computer.
            Playreport report = _bridge.PlayreportNow;
            if (report != null)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Report a problem", GUILayout.Width(240)))
                {
                    try { report.Start(ReportWhy.Button, "pressed by the player"); }
                    catch (Exception ex) { _bridge.Log("Co-op: Report a problem failed: " + ex.Message); }
                }
                GUILayout.Label(report.Note != "" ? report.Note
                    : _session.Mode == SessionMode.Offline ? "Puts this copy's logs and state into one zip in logs/reports."
                    : "Collects every player's logs and state into one folder on the host's computer.");
                GUILayout.EndHorizontal();
            }

            if (GameBridge.SaveFolderOverride == null)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Co-op saves to keep in your saves folder", GUILayout.Width(280));
                string text = GUILayout.TextField(_keepSavesText ?? "5", 3, GUILayout.Width(50));
                if (text != _keepSavesText)
                {
                    _keepSavesText = text;
                    int keep;
                    if (int.TryParse(text.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out keep) && keep >= 1 && keep <= 100 && keep != GameBridge.KeepCoopSaves)
                    {
                        GameBridge.KeepCoopSaves = keep;
                        try { SafeFile.Write(System.IO.Path.Combine(_mod.Path, "keep-coop-saves.txt"), keep.ToString(System.Globalization.CultureInfo.InvariantCulture)); }   // #395
                        catch (Exception ex) { _bridge.Log("Could not write keep-coop-saves.txt: " + ex.Message); }
                    }
                }
                GUILayout.Label("(only the mod's own \"Coop sync\" saves; yours are never touched)");
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>
        /// The group rules (docs/design/N-PLAYER.md P2): who picks the answers in the open conversation and the button to
        /// hand it on ("dlgspeaker"), the stand-in a joined player names ("standin"), and who is looking at the kingdom
        /// screen (the host runs the kingdom; others look).
        /// </summary>
        static void GroupRulesGUI()
        {
            GameBridge bridge = _bridge;
            if (bridge != null)
            {
                string talk = bridge.DlgspeakerWindowLine();
                int speaker = bridge.DlgspeakerNow;
                if (talk != "" || speaker >= 0)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(talk != "" ? talk : "Conversation: " + _session.PlayerName(speaker) + " picks the answers", GUILayout.Width(460));
                    GUILayout.EndHorizontal();
                    var targets = Handpick.Targets(_session.Players.Select(p => p.Id).ToList(), speaker, _session.LocalId, Session.HostId, bridge.DlgspeakerCanTake);   // D10: one button per player
                    if (targets.Count > 0)
                    {
                        GUILayout.BeginHorizontal();
                        foreach (int to in targets)
                            if (GUILayout.Button(Handpick.Label(to, _session.LocalId, _session.PlayerName(to)), GUILayout.Width(160)))
                            {
                                string why = bridge.DlgspeakerHandTo(to);
                                if (why != null) bridge.Log("Co-op: conversation not handed on: " + why);
                            }
                        GUILayout.EndHorizontal();
                    }
                }
            }
            if (_session.Mode == SessionMode.Client && FeatureSwitches.On(FeatureSwitches.Standin))
            {
                int named = _session.StandinWanted;
                GUILayout.BeginHorizontal();
                GUILayout.Label("While you are in the Esc menu or the kingdom screens, or gone, your characters are played by:", GUILayout.Width(460));
                if (GUILayout.Button(named < 0 ? "the host" : _session.PlayerName(named), GUILayout.Width(200)))
                {
                    int next = NextPlayer(named < 0 ? Session.HostId : named);
                    if (next == _session.LocalId) next = NextPlayer(next);
                    string why = _session.NameStandin(next == Session.HostId ? -1 : next);
                    if (why != null && bridge != null) bridge.Log("Co-op: stand-in not set: " + why);
                }
                GUILayout.EndHorizontal();
            }
            if (!string.IsNullOrEmpty(_session.StandinNotice)) GUILayout.Label(_session.StandinNotice);
            if (_session.Mode == SessionMode.Host)
            {
                var looking = _session.Players.Where(p => p.Id != Session.HostId && Activity.Clean(_session.PlayerActivity(p.Id)) == Activity.Kingdom).Select(p => p.Name).ToArray();
                if (looking.Length > 0) GUILayout.Label("Kingdom screen: " + string.Join(", ", looking) + (looking.Length == 1 ? " is" : " are") + " looking; only you change the kingdom.");
            }
        }

        static int NextPlayer(int current)
        {
            var players = _session.Players;
            int index = players.FindIndex(p => p.Id == current);
            return players.Count == 0 ? Session.HostId : players[(index + 1) % players.Count].Id;
        }

        static string _joinHint = "";
        static bool _openToCode;
        static bool _allowOtherMods;

        /// <summary>Reads "1.2.3.4", "1.2.3.4:7777", "host.name", with stray spaces or a pasted "http://".</summary>
        static void DirectJoin()
        {
            string text = (_address ?? "").Trim();
            if (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) text = text.Substring(7);
            if (text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) text = text.Substring(8);
            text = text.Trim('/', ' ');
            int port = ParsePort();
            int colon = text.LastIndexOf(':');
            if (colon > 0 && text.IndexOf(':') == colon)   // one colon: address:port (an IPv6 address has several)
            {
                int p;
                if (int.TryParse(text.Substring(colon + 1), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out p) && p > 0 && p < 65536)
                { port = p; _port = p.ToString(System.Globalization.CultureInfo.InvariantCulture); }
                text = text.Substring(0, colon);
            }
            if (text.Length == 0) { _joinHint = "Type the host's address first (for example 192.168.1.20)."; return; }
            _joinHint = "";
            _address = text;
            _session.Join(text, port, _name);
        }

        static string JoinAdvice(string problem)
        {
            string p = problem.ToLowerInvariant();
            if (p.Contains("refused") && p.Contains("could not connect"))
                return "Nothing answered on that address and port. Check that the host has pressed \"Host a game\" and that the port is the same on both sides. "
                    + "On the same home network use the host's local address (shown in the host's mod window, usually 192.168.x.x); "
                    + "over the internet the host's router must forward the port to the host's computer.";
            if (p.Contains("timed out") || p.Contains("no answer"))
                return "The host's computer did not answer at all. Usually a firewall: on a Mac, System Settings > Network > Firewall must allow Kingmaker; "
                    + "on Windows, allow Kingmaker in Windows Defender Firewall (private networks). Over the internet, the port must be forwarded. "
                    + "Guest Wi-Fi networks often block computers from reaching each other.";
            if (p.Contains("no such host") || p.Contains("name") && p.Contains("resol") || p.Contains("unknown host") || p.Contains("could not resolve"))
                return "That address could not be found: check for a typo. Use numbers like 192.168.1.20.";
            if (p.Contains("no route to host"))
                return "This computer could not reach that address. On a Mac this is usually macOS blocking the game from the local network: "
                    + "System Settings > Privacy & Security > Local Network, switch Kingmaker on, then restart the game. "
                    + "Otherwise the two computers are on different networks (guest Wi-Fi, a hotspot, a VPN), or the address is wrong.";
            if (p.Contains("unreachable"))
                return "This computer has no route to that address: check that both computers are online and the address is right.";
            if (p.Contains("version") || p.Contains("protocol"))
                return "Both players need the same mod version and the same game version.";
            if (p.Contains("steam"))
                return "Check that both players are signed in to Steam and are Steam friends, or that the host ticked \"anyone with the join code\".";
            return "If it keeps failing, try \"Host through Steam\" and a join code instead: it needs no address or port forwarding.";
        }

        /// <summary>This computer's own network addresses, to tell the other player (IPv4, not the loopback one).</summary>
        static List<string> LocalAddresses()
        {
            var found = new List<string>();
            try
            {
                foreach (var nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != System.Net.NetworkInformation.OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Loopback) continue;
                    foreach (var a in nic.GetIPProperties().UnicastAddresses)
                        if (a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a.Address)
                            && !a.Address.ToString().StartsWith("169.254.")) found.Add(a.Address.ToString());
                }
            }
            catch (Exception) { }
            if (found.Count == 0)
            {
                try
                {
                    foreach (var a in System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName()))
                        if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !System.Net.IPAddress.IsLoopback(a)) found.Add(a.ToString());
                }
                catch (Exception) { }
            }
            return found.Distinct().ToList();
        }
        static List<string> _localAddresses;
        static float _localAddressesAge = 999f;

        /// <summary>For a host without Steam: what to tell the other player, and whether anyone has got through yet.</summary>
        static void DirectHostGUI()
        {
            if (!(_session.Net is Transport)) return;
            _localAddressesAge += Time.unscaledDeltaTime;
            if (_localAddresses == null || _localAddressesAge > 15f) { _localAddresses = LocalAddresses(); _localAddressesAge = 0; }
            string port = ParsePort().ToString(System.Globalization.CultureInfo.InvariantCulture);
            GUILayout.Label(_localAddresses.Count == 0
                ? "Your local address could not be read; look it up in your network settings. Port " + port + "."
                : "On the same network the other player joins with: " + string.Join("  or  ", _localAddresses.Select(a => a + ":" + port).ToArray()));
            GUILayout.Label("Over the internet: your public address (search \"what is my IP\") with port " + port + " forwarded to this computer, or use Host through Steam instead.");
            GUILayout.Label(_session.IncomingConnections == 0
                ? "No one has reached this computer yet. If the other player's join fails, see the advice in their mod window; allow Kingmaker in this computer's firewall."
                : "Connections received: " + _session.IncomingConnections + " (see the player list below).");
        }

        static int ParsePort()
        {
            int port;
            return int.TryParse(_port, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out port) && port > 0 && port < 65536
                ? port : Protocol.DefaultPort;
        }
        #region precheck
        // ---------------------------------------------------------------- precheck: "Check before playing"
        static bool _precheckShow = true;

        /// <summary>Thread "precheck": no game hooks. Hands the check what only Main knows (hooks, Steam, the mod folder).</summary>
        static void InstallPrecheckHooks(HarmonyInstance harmony)
        {
            GameBridge.PrecheckHooks = () => new[] { _hooksInstalled, _hooksWanted };
#if !COOP_STUBS
            GameBridge.ForeignOwnId = _harmony != null ? _harmony.Id : GameBridge.ModId;   // issue #44
            GameBridge.ForeignPatchInfo = ForeignPatchInfo;
            GameBridge.ForeignFake = ForeignFake;
#endif
            GameBridge.PrecheckSteam = () => _steam == SteamState.Ready ? "ready" : _steam == SteamState.Waiting ? "waiting" : "unavailable: " + _steamProblem;
            GameBridge.PrecheckModFolder = _mod.Path;
        }

        /// <summary>The button, the one-line result and the lines behind it (before joining: this computer only).</summary>
        static void PrecheckGUI()
        {
            PrecheckExchange check = _bridge != null ? _bridge.PrecheckNow : null;
            if (check == null) return;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(check.Running ? "Checking..." : "Check before playing", GUILayout.Width(240)) && !check.Running)
            {
                _precheckShow = true;
                _bridge.PrecheckStart(false);
            }
            string summary = check.Running ? "Checking both computers (a few seconds)..." : check.Runs == 0
                ? (_session.Mode == SessionMode.Offline ? "Checks this computer now; once joined, both computers." : "Run it on both computers once joined.")
                : "Result: " + check.Summary;
            GUILayout.Label(summary);
            if (check.Runs > 0 && !check.Running && GUILayout.Button(_precheckShow ? "Hide details" : "Show details", GUILayout.Width(120))) _precheckShow = !_precheckShow;
            GUILayout.EndHorizontal();
            if (check.Runs == 0 || !_precheckShow) return;
            foreach (PrecheckLine line in check.Lines) GUILayout.Label("    " + line.Marked);
            GUILayout.Label("    (OK = fine, -- = for information, !! = to fix" + (_bridge.PrecheckFile == "" ? "" : "; written to " + _bridge.PrecheckFile) + ")");
        }
        #endregion

        #region recover
        // ---------------------------------------------------------------- recover: the sync light, catch-up and reports in the window
#if !COOP_STUBS
        const string SyncLightName = "KingmakerCoop.SyncLight";
        static GameObject _syncLight;

        /// <summary>Thread "recover": no game hooks. Puts the sync light on screen (its own object, drawn with Unity's
        /// immediate-mode GUI outside the mod manager's window), replacing one left by an earlier copy of the mod.</summary>
        static void InstallRecoverHooks(HarmonyInstance harmony)
        {
            try
            {
                GameObject old = GameObject.Find(SyncLightName);
                if (old != null) UnityEngine.Object.Destroy(old);
                _syncLight = new GameObject(SyncLightName);
                UnityEngine.Object.DontDestroyOnLoad(_syncLight);
                _syncLight.AddComponent<SyncLightView>();
            }
            catch (Exception ex) { UmmLog(_mod, "Co-op: the sync light could not be put on screen: " + ex.Message); }
        }

        /// <summary>
        /// Thread "clickhost" (switch "clickhost", src/Clickhost.cs), read from 2.1.7b's IL and compiled against it: the three
        /// places a player's click uses a map object (ClickMapObjectHandler.TryInteract(InteractionComponent, List&lt;UnitEntityData&gt;,
        /// bool) private static; InteractiveObjectOvertipController.OnClick() virtual; EntityOvertipVM.Interact(InteractionComponent),
        /// the console overtips, quiet when missing) get a prefix and a postfix that only mark the click; the three story
        /// triggers that listen to IInteractionHandler (GenericInteractionTrigger, DeviceInteractionTrigger,
        /// DoorInteractionViewTrigger: OnInteract and OnInteractionRestricted(UnitEntityData unit, InteractionComponent
        /// interaction)) get a prefix that holds one back on a joined copy for a loot container this click opened there.
        /// </summary>
        static void InstallClickhostHooks(HarmonyInstance harmony)
        {
            Hook(harmony, "clickhost: a click on a map object", typeof(Kingmaker.Controllers.Clicks.Handlers.ClickMapObjectHandler), "TryInteract", new[] { typeof(InteractionComponent), typeof(List<UnitEntityData>), typeof(bool) }, "ClickhostClickPrefix", false, "ClickhostClickPostfix");
            Hook(harmony, "clickhost: a click on a map object's overtip", typeof(Kingmaker.UI.MapObjectOvertip.InteractiveObjectOvertipController), "OnClick", new Type[0], "ClickhostClickPrefix", false, "ClickhostClickPostfix");
            Hook(harmony, "clickhost: a console overtip's use", typeof(Kingmaker.UI._ConsoleUI.Overtips.EntityOvertipVM), "Interact", new[] { typeof(InteractionComponent) }, "ClickhostClickPrefix", true, "ClickhostClickPostfix");
            // Walk-up objects (2026-12-08): the arrival of a UnitInteractWithObject order (OnAction calls Interact(Executor)).
            Hook(harmony, "clickhost: the use at the end of a walk-up order", typeof(Kingmaker.UnitLogic.Commands.UnitInteractWithObject), "OnAction", new Type[0], "ClickhostArrivalPrefix", false, "ClickhostArrivalPostfix");
            Hook(harmony, "clickhost: GenericInteractionTrigger of a loot container opened by a joined player", typeof(Kingmaker.Designers.EventConditionActionSystem.Events.GenericInteractionTrigger), "OnInteract", new[] { typeof(UnitEntityData), typeof(InteractionComponent) }, "ClickhostTriggerPrefix");
            Hook(harmony, "clickhost: GenericInteractionTrigger (restricted) of a loot container opened by a joined player", typeof(Kingmaker.Designers.EventConditionActionSystem.Events.GenericInteractionTrigger), "OnInteractionRestricted", new[] { typeof(UnitEntityData), typeof(InteractionComponent) }, "ClickhostRestrictedPrefix");
            Hook(harmony, "clickhost: DeviceInteractionTrigger of a loot container opened by a joined player", typeof(Kingmaker.Designers.EventConditionActionSystem.Events.DeviceInteractionTrigger), "OnInteract", new[] { typeof(UnitEntityData), typeof(InteractionComponent) }, "ClickhostTriggerPrefix");
            Hook(harmony, "clickhost: DeviceInteractionTrigger (restricted) of a loot container opened by a joined player", typeof(Kingmaker.Designers.EventConditionActionSystem.Events.DeviceInteractionTrigger), "OnInteractionRestricted", new[] { typeof(UnitEntityData), typeof(InteractionComponent) }, "ClickhostRestrictedPrefix");
            Hook(harmony, "clickhost: DoorInteractionViewTrigger of a loot container opened by a joined player", typeof(Kingmaker.Designers.EventConditionActionSystem.Events.DoorInteractionViewTrigger), "OnInteract", new[] { typeof(UnitEntityData), typeof(InteractionComponent) }, "ClickhostTriggerPrefix");
            Hook(harmony, "clickhost: DoorInteractionViewTrigger (restricted) of a loot container opened by a joined player", typeof(Kingmaker.Designers.EventConditionActionSystem.Events.DoorInteractionViewTrigger), "OnInteractionRestricted", new[] { typeof(UnitEntityData), typeof(InteractionComponent) }, "ClickhostRestrictedPrefix");
        }
#endif

        /// <summary>From OnUnload: take the sync light off the screen.</summary>
        static void RecoverUnload()
        {
#if !COOP_STUBS
            try { if (_syncLight != null) UnityEngine.Object.Destroy(_syncLight); } catch (Exception) { }
            _syncLight = null;
#endif
        }

        /// <summary>What the corner light shows now (Level 0: nothing).</summary>
        internal static Session.SyncLightInfo SyncLightNow()
        {
            if (!_enabled || _session == null || !GameBridge.ShowSyncLight) return new Session.SyncLightInfo();
            try { return _session.SyncLight; } catch (Exception) { return new Session.SyncLightInfo(); }
        }

        /// <summary>Switch "syncpanel": the rows under the corner light now (empty: nothing).</summary>
        internal static List<Syncpanel.Row> SyncPanelNow()
        {
            if (!_enabled || _session == null || !GameBridge.ShowSyncLight) return new List<Syncpanel.Row>();
            try { return _session.SyncRows(); } catch (Exception) { return new List<Syncpanel.Row>(); }
        }

        static string _readyMinutesText, _recoverNote = "";

        static string LightColourName(int level) { return level == 1 ? "green" : level == 2 ? "yellow" : level == 3 ? "red" : "off"; }

        /// <summary>The window's part for thread "recover": the light in words, its toggle, the save kept ready, reports.</summary>
        static void RecoverGUI()
        {
            Session.SyncLightInfo light = _session.SyncLight;
            if (light.Level > 0) GUILayout.Label("Sync light: " + LightColourName(light.Level) + " - " + light.Text);
            foreach (string line in _session.Guards.WindowLines()) GUILayout.Label(line);   // thread "guard"
            if (_session.Mode != SessionMode.Offline || _session.Rejoining) GUILayout.Label("Phase: " + _session.PhaseSummary());   // thread "phases"
            GameBridge.ShowSyncLight = GUILayout.Toggle(GameBridge.ShowSyncLight, " Show the sync light in the top-left corner of the screen");
            if (_session.Mode == SessionMode.Client)
            {
                GUILayout.Label("The 'Sync to Host' button first catches up from the host's current state; the host's save is loaded only if that is not enough.");
                if (_session.LastCatchUp != "") GUILayout.Label("Last catch-up: " + _session.LastCatchUp);
            }
            if (_session.Mode == SessionMode.Host)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Keep a co-op save ready every (minutes, 0 = off)", GUILayout.Width(320));
                if (_readyMinutesText == null) _readyMinutesText = _session.ReadySaveMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string text = GUILayout.TextField(_readyMinutesText, 4, GUILayout.Width(50));
                if (text != _readyMinutesText)
                {
                    _readyMinutesText = text;
                    double minutes;
                    if (double.TryParse(text.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out minutes) && minutes >= 0 && minutes <= 240)
                        _session.ReadySaveMinutes = minutes;
                }
                GUILayout.Label(_session.ReadySaveAt < 0 ? "none kept yet" : "one is kept ready");
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Write a difference report", GUILayout.Width(240)))
            {
                string path = _session.WriteDiffReportNow("asked for in the mod window");
                _recoverNote = path == "" ? "No report written (not in a session, or too many already)." : "Written: " + path;
            }
            GUILayout.Label(_recoverNote != "" ? _recoverNote : "Both copies' state summaries side by side, into the logs folder ('Save my logs' takes them along).");
            GUILayout.EndHorizontal();
        }
        #endregion
    }

    /// <summary>
    /// The only place Main touches Steam types. Each method is kept out of line so that, on a copy of the
    /// game without Steamworks, the failure happens inside the call (where Main catches it) and not
    /// while Main's own methods are being prepared.
    /// </summary>
#if !COOP_STUBS
    /// <summary>Thread "recover": the sync light, a small box in the top-left corner of the screen while in a session.</summary>
    class SyncLightView : MonoBehaviour
    {
        Session.SyncLightInfo _light;
        List<Syncpanel.Row> _rows = new List<Syncpanel.Row>();
        string[] _rowText = new string[0];
        string _advice = "";
        float _next;
        string _text = "";
        Vector2 _size;
        GUIStyle _style;

        // #669: the rows' GUIContent, sizes and colours are made here (every 0.25 s, only when a text changed), not per GUI
        // event in DrawRows; sizes need the style, made in the first OnGUI, so they are measured there once per change.
        GUIContent[] _rowContent = new GUIContent[0];
        Vector2[] _rowSize = new Vector2[0];
        int[] _rowLevel = new int[0];
        readonly GUIContent _adviceContent = new GUIContent();
        Vector2 _adviceSize;
        bool _sizesStale = true;

        void Update()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.25f;
            _light = Main.SyncLightNow();
            _rows = Main.SyncPanelNow();
            bool changed = _rowText.Length != _rows.Count;
            if (changed) { _rowText = new string[_rows.Count]; _rowContent = new GUIContent[_rows.Count]; _rowSize = new Vector2[_rows.Count]; _rowLevel = new int[_rows.Count]; }
            for (int i = 0; i < _rows.Count; i++)
            {
                string line = Syncpanel.Line(_rows[i]);
                _rowLevel[i] = Syncpanel.Level(_rows[i]);
                if (_rowContent[i] == null) _rowContent[i] = new GUIContent();
                if (line != _rowText[i]) { _rowText[i] = line; _rowContent[i].text = line; changed = true; }
            }
            string advice = _rows.Count == 0 ? "" : Syncpanel.Advice(_rows, _rows[0].IsHost);
            if (advice != _advice) { _advice = advice; _adviceContent.text = advice; changed = true; }
            if (changed) _sizesStale = true;
        }

        static Color LevelColour(int level) { return level == 1 ? new Color(0.25f, 0.85f, 0.3f) : level == 2 ? new Color(1f, 0.8f, 0.15f) : level == 3 ? new Color(1f, 0.25f, 0.2f) : new Color(0.6f, 0.6f, 0.6f); }

        /// <summary>Switch "syncpanel": one small row per player under the light, a dot coloured by the row's worst state.</summary>
        void DrawRows(float top)
        {
            if (_rowText.Length == 0) return;
            if (_sizesStale)
            {
                for (int i = 0; i < _rowContent.Length; i++) _rowSize[i] = _style.CalcSize(_rowContent[i]);
                _adviceSize = _advice == "" ? Vector2.zero : _style.CalcSize(_adviceContent);
                _sizesStale = false;
            }
            float y = top;
            Color before = GUI.color;
            for (int i = 0; i < _rowText.Length; i++)
            {
                Vector2 size = _rowSize[i];
                var box = new Rect(6f, y, size.x + 26f, Mathf.Max(16f, size.y + 2f));
                GUI.color = new Color(0f, 0f, 0f, 0.5f);
                GUI.DrawTexture(box, Texture2D.whiteTexture);
                GUI.color = LevelColour(_rowLevel[i]);
                GUI.DrawTexture(new Rect(box.x + 6f, box.y + (box.height - 7f) / 2f, 7f, 7f), Texture2D.whiteTexture);
                GUI.color = before;
                GUI.Label(new Rect(box.x + 19f, box.y + (box.height - size.y) / 2f, size.x + 4f, size.y), _rowContent[i], _style);
                y += box.height + 1f;
            }
            if (_advice != "")
            {
                Vector2 size = _adviceSize;
                var box = new Rect(6f, y, size.x + 12f, Mathf.Max(16f, size.y + 2f));
                GUI.color = new Color(0f, 0f, 0f, 0.5f);
                GUI.DrawTexture(box, Texture2D.whiteTexture);
                GUI.color = before;
                GUI.Label(new Rect(box.x + 6f, box.y + (box.height - size.y) / 2f, size.x + 4f, size.y), _adviceContent, _style);
            }
        }

        void OnGUI()
        {
            if (_light.Level == 0 || string.IsNullOrEmpty(_light.Text)) return;
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = false, padding = new RectOffset(0, 0, 0, 0) };
                _style.normal.textColor = Color.white;
                _text = "";
                _sizesStale = true;
            }
            if (_text != _light.Text) { _text = _light.Text; _size = _style.CalcSize(new GUIContent(_text)); }
            var box = new Rect(6f, 6f, _size.x + 26f, Mathf.Max(18f, _size.y + 4f));
            Color before = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = _light.Level == 1 ? new Color(0.25f, 0.85f, 0.3f) : _light.Level == 2 ? new Color(1f, 0.8f, 0.15f) : new Color(1f, 0.25f, 0.2f);
            GUI.DrawTexture(new Rect(box.x + 6f, box.y + (box.height - 9f) / 2f, 9f, 9f), Texture2D.whiteTexture);
            GUI.color = before;
            GUI.Label(new Rect(box.x + 21f, box.y + (box.height - _size.y) / 2f, _size.x + 4f, _size.y), _text, _style);
            DrawRows(box.y + box.height + 2f);
        }
    }
#endif

    static class SteamGlue
    {
#if NO_STEAM
        // Built with -p:NoSteam=true: every Steam feature reports itself as unavailable.
        public static void Install() { throw new NotSupportedException("built without Steam support"); }
        public static string Name() { return "Player"; }
        public static void Host(Session session, string name, bool openToCode) { }
        public static void AllowOtherVersions(bool allow) { }
        public static void Join(Session session, string name, ulong lobby) { }
        public static void JoinIfInvited(Session session, string name) { }
        public static string MyKey() { return ""; }
#else
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Install() { SteamBackend.Install(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static string Name() { return SteamBackend.PersonaName(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Host(Session session, string name, bool openToCode)
        {
            SteamBackend.OpenToAnyoneWithCode = openToCode;
            session.AskBeforeLettingIn = openToCode;   // #49: a public lobby is found by any lobby search: the host lets each new player in
            _hostLast = P2PTransport.Host(new SteamBackend(), Main.ModTag, GameBridge.ModVersionText ?? "", session.AllowOtherModVersions);
            session.StartHost(_hostLast, name, "Opening a Steam lobby...");
        }

        // Issue #121: the lobby this copy hosts, so the "other versions" tick box reaches its data when it changes.
        static P2PTransport _hostLast;

        /// <summary>Host: the tick box's state for the Steam lobby (called every window frame; only a change is written).</summary>
        public static void AllowOtherVersions(bool allow)
        {
            try { if (_hostLast != null) _hostLast.SetAllowOtherVersions(allow); } catch (Exception) { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static string MyKey() { return SteamBackend.MyKey(); }

        // The host last joined through Steam, for rejoining: its lobby, and its Steam id once it has answered (a host
        // that restarts its game, or that Steam took out of its lobby, opens a new one, found again through its
        // "Join Game" presence). Issue #257: P2PRejoin lets a reconnect in only to that host, not to the lobby's new owner.
        static P2PRejoin _rejoin;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Join(Session session, string name, ulong lobby)
        {
            _rejoin = new P2PRejoin(NewBackend, FriendLobby, Main.ModTag, GameBridge.ModVersionText ?? "", lobby) { Log = RejoinLog, SearchLobby = SearchLobby, SearchEnabled = LobbySearchOn };   // #327
            ITransport first = _rejoin.First();
            try { session.PlayerKey = SteamBackend.MyKey(); } catch (Exception) { }
            session.Join(first, name, "Joining through Steam...", Reconnect, "the Steam lobby " + lobby);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static IP2PBackend NewBackend() { return new SteamBackend(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static ulong FriendLobby(ulong host) { return SteamBackend.FriendLobby(host); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static ulong SearchLobby(ulong host, string modTag) { return SteamBackend.LobbyOfHost(host, modTag); }

        static bool LobbySearchOn() { return FeatureSwitches.On(FeatureSwitches.LobbySearch); }

        static void RejoinLog(string line) { Main.Bridge.Log(line); }

        static ITransport Reconnect() { return _rejoin.Next(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void JoinIfInvited(Session session, string name)
        {
            ulong lobby = SteamBackend.TakePendingLobby();
            if (lobby != 0) Join(session, name, lobby);
        }
#endif
    }

    /// <summary>
    /// The test bot's Steam side (autotest/steam.txt): the mod's own Steam host and join (SteamGlue) and a few reads
    /// of Steam's lobby and presence state. Every Steamworks call goes through SteamBackend; until Main has seen Steam
    /// signed in, Problem says so and nothing is called.
    /// </summary>
    sealed class BotSteam : IBotSteam
    {
        public string Problem { get { return Main.SteamProblemForBot(); } }
#if NO_STEAM
        public ulong MyId { get { return 0; } }
        public void Host(Session session, string name, bool publicLobby) { }
        public void Join(Session session, string name, ulong lobby) { }
        public ulong LobbyOwner(ulong lobby) { return 0; }
        public List<ulong> LobbyMembers(ulong lobby) { return new List<ulong>(); }
        public string Presence(ulong user) { return ""; }
        public ulong FriendLobby(ulong user) { return 0; }
        public void LeaveLobby(ulong lobby) { }
        public ulong SearchLobby(ulong host) { return 0; }
#else
        public ulong MyId { get { try { return Id(); } catch (Exception) { return 0; } } }
        [MethodImpl(MethodImplOptions.NoInlining)] static ulong Id() { return new SteamBackend().MyId; }
        public void Host(Session session, string name, bool publicLobby) { SteamGlue.Host(session, name, publicLobby); }
        public void Join(Session session, string name, ulong lobby) { SteamGlue.Join(session, name, lobby); }
        [MethodImpl(MethodImplOptions.NoInlining)] public ulong LobbyOwner(ulong lobby) { return new SteamBackend().LobbyOwner(lobby); }
        [MethodImpl(MethodImplOptions.NoInlining)] public List<ulong> LobbyMembers(ulong lobby) { return new SteamBackend().LobbyMembers(lobby); }
        [MethodImpl(MethodImplOptions.NoInlining)] public string Presence(ulong user) { return SteamBackend.Presence(user); }
        [MethodImpl(MethodImplOptions.NoInlining)] public ulong FriendLobby(ulong user) { return SteamBackend.FriendLobby(user); }
        [MethodImpl(MethodImplOptions.NoInlining)] public void LeaveLobby(ulong lobby) { new SteamBackend().LeaveLobby(lobby); }
        [MethodImpl(MethodImplOptions.NoInlining)] public ulong SearchLobby(ulong host) { return SteamBackend.LobbyOfHost(host, Main.ModTag); }
#endif
    }

    static class Hooks
    {
#if !COOP_STUBS
        // Moved from Main (2026-11-29): Hook() looks up patch methods in Hooks only, so in Main this postfix never ran.
        // Real parameter name: Game.Teleport(BlueprintAreaEnterPoint areaEnterPoint) (public).
        static void PartsTeleportPostfix(Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint areaEnterPoint)
        {
            try { Main.Bridge.PartsAfterTeleport(areaEnterPoint); } catch (Exception ex) { Main.Bridge.Log("Area part hook failed: " + ex.Message); }
        }
#endif

#if !COOP_STUBS
        static void SpendChargesPostfix(ItemEntity __instance, bool __result)
        {
            try { Main.Bridge.AfterSpendCharges(__instance, __result); } catch (Exception ex) { Main.Bridge.Log("Item charge hook failed: " + ex); }
        }

        // Real parameter names: TryUseFromInventory(UnitEntityData user, TargetWrapper target).
        static bool UseFromInventoryPrefix(ItemEntity __instance, UnitEntityData user, TargetWrapper target, ref bool __result)
        {
            try
            {
                bool result;
                bool run = Main.Bridge.OnUseFromInventory(__instance, user, target, out result);
                if (!run) __result = result;
                return run;
            }
            catch (Exception ex) { Main.Bridge.Log("Item use hook failed: " + ex); return true; }
        }

        static bool SpawnCampPlacePrefix(Vector3 worldPosition)
        {
            try { return Main.Bridge.OnSpawnCampPlace(worldPosition); } catch (Exception ex) { Main.Bridge.Log("Camp hook failed: " + ex); return true; }
        }

        static bool RestInteractPrefix(UnitEntityData user)
        {
            try { return Main.Bridge.OnRestInteract(user); } catch (Exception ex) { Main.Bridge.Log("Camp hook failed: " + ex); return true; }
        }

        static bool RestStartPrefix(CampPlaceView campPlace)
        {
            try { return Main.Bridge.OnRestStart(campPlace); } catch (Exception ex) { Main.Bridge.Log("Camp hook failed: " + ex); return true; }
        }

        static bool RestScriptedPrefix(bool immediate)
        {
            try { return Main.Bridge.OnRestScripted(immediate); } catch (Exception ex) { Main.Bridge.Log("Camp hook failed: " + ex); return true; }
        }

        static void RestStartPostfix(CampPlaceView campPlace)
        {
            try { Main.Bridge.AfterRestStart(campPlace); } catch (Exception ex) { Main.Bridge.Log("Camp hook failed: " + ex); }
        }

        static void RestStopPostfix()
        {
            try { Main.Bridge.AfterRestStop(); } catch (Exception ex) { Main.Bridge.Log("Camp hook failed: " + ex); }
        }

        /// <summary>Thread "campunits" (#211): notes the units that exist, so the postfix can tell which the encounter made. Never blocks.</summary>
        static void CampEncounterPrefix()
        {
            try { Main.Bridge.BeforeCampEncounter(); } catch (Exception ex) { Main.Bridge.Log("Camp hook failed: " + ex); }
        }

        static void CampEncounterPostfix(bool __result)
        {
            try { Main.Bridge.AfterCampEncounter(__result); } catch (Exception ex) { Main.Bridge.Log("Camp hook failed: " + ex); }
        }

        static void CutsceneStartPostfix(CutscenePlayerData __instance)
        {
            try { Main.Bridge.AfterCutsceneStart(__instance); } catch (Exception ex) { Main.Bridge.Log("Cutscene hook failed: " + ex); }
        }

        static void CutsceneFinishedPostfix(CutscenePlayerData __instance, bool value)
        {
            if (!value) return;
            try { Main.Bridge.AfterCutsceneEnd(__instance, false); } catch (Exception ex) { Main.Bridge.Log("Cutscene hook failed: " + ex); }
        }

        static void CutsceneStopPostfix(CutscenePlayerData __instance)
        {
            try { Main.Bridge.AfterCutsceneEnd(__instance, true); } catch (Exception ex) { Main.Bridge.Log("Cutscene hook failed: " + ex); }
        }

        // part "scenestep" (src/Game/GameBridge.Scenestep.cs)
        static bool SceneNextPrefix(CutscenePlayerData.TrackData __instance)
        {
            try { return Main.Bridge == null || Main.Bridge.SceneNextBefore(__instance); } catch (Exception ex) { if (Main.Bridge != null) Main.Bridge.Log("Cutscene step hook failed: " + ex.Message); return true; }
        }

        static void SceneNextPostfix(CutscenePlayerData.TrackData __instance)
        {
            try { if (Main.Bridge != null) Main.Bridge.SceneNextAfter(__instance); } catch (Exception ex) { if (Main.Bridge != null) Main.Bridge.Log("Cutscene step hook failed: " + ex.Message); }
        }

        static void SceneGateActivatePrefix(CutscenePlayerData.GateData __instance)
        {
            try { if (Main.Bridge != null) Main.Bridge.SceneGateActivating(__instance); } catch (Exception ex) { if (Main.Bridge != null) Main.Bridge.Log("Cutscene gate hook failed: " + ex.Message); }
        }

        static void SceneGateActivatePostfix(CutscenePlayerData.GateData __instance)
        {
            try { if (Main.Bridge != null) Main.Bridge.SceneGateActivated(__instance); } catch (Exception ex) { if (Main.Bridge != null) Main.Bridge.Log("Cutscene gate hook failed: " + ex.Message); }
        }

        static bool SceneGatePickPrefix(CutscenePlayerData.GateData __instance)
        {
            try { return Main.Bridge == null || Main.Bridge.ScenePickBefore(__instance); } catch (Exception ex) { if (Main.Bridge != null) Main.Bridge.Log("Cutscene pick hook failed: " + ex.Message); return true; }
        }

        static void SceneGatePickPostfix(CutscenePlayerData.GateData __instance)
        {
            try { if (Main.Bridge != null) Main.Bridge.ScenePickAfter(__instance); } catch (Exception ex) { if (Main.Bridge != null) Main.Bridge.Log("Cutscene pick hook failed: " + ex.Message); }
        }

        #region turns
        static bool TurnsChooseNextPrefix(TurnBased.Controllers.CombatController __instance)
        {
            try { return Main.Bridge.TurnsAllowChooseNext(__instance); } catch (Exception ex) { Main.Bridge.Log("Co-op: turn-based next-unit hook failed: " + ex.Message); return true; }
        }

        static bool TurnsStartTurnPrefix(TurnBased.Controllers.CombatController __instance, UnitEntityData unit)
        {
            try { return Main.Bridge.TurnsAllowStartTurn(__instance, unit); } catch (Exception ex) { Main.Bridge.Log("Co-op: turn-based turn-start hook failed: " + ex.Message); return true; }
        }

        static void TurnsStartTurnPostfix(TurnBased.Controllers.CombatController __instance, UnitEntityData unit)
        {
            try { Main.Bridge.TurnsAfterStartTurn(__instance, unit); } catch (Exception ex) { Main.Bridge.Log("Co-op: turn-based turn-start hook (after) failed: " + ex.Message); }
        }

        static bool TurnsToEndPrefix(TurnBased.Controllers.TurnController __instance)
        {
            try { return Main.Bridge.TurnsAllowToEnd(__instance); } catch (Exception ex) { Main.Bridge.Log("Co-op: turn-based turn-end hook failed: " + ex.Message); return true; }
        }

        static bool TurnsPauseBindPrefix()
        {
            try { return Main.Bridge.TurnsAllowEndTurnKey(); } catch (Exception ex) { Main.Bridge.Log("Co-op: turn-based end-turn key hook failed: " + ex.Message); return true; }
        }

        static bool TbhostTogglePrefix()
        {
            try { return Main.Bridge.TbhostAllowToggle(); } catch (Exception ex) { Main.Bridge.Log("Co-op: turn-based mode button hook failed: " + ex.Message); return true; }
        }

        static bool TurnsDelayPrefix(TurnBased.Controllers.TurnController __instance, UnitEntityData delayTarget)
        {
            try { return Main.Bridge.TurnsAllowDelay(__instance, delayTarget); } catch (Exception ex) { Main.Bridge.Log("Co-op: turn-based delay hook failed: " + ex.Message); return true; }
        }

        // thread "tbmore"
        static void TbmoreDelayDonePostfix(TurnBased.Controllers.CombatController __instance, UnitEntityData unit, UnitEntityData targetUnit)
        {
            try { Main.Bridge.TbmoreAfterDelay(__instance, unit, targetUnit); } catch (Exception ex) { Main.Bridge.Log("Co-op: turn-based delay-done hook failed: " + ex.Message); }
        }

        static bool TbmoreTickBrainPrefix(UnitEntityData unit)
        {
            var bridge = Main.Bridge;   // called for every AI unit's brain tick: keep it cheap
            long fc = Framecost.Begin();   // #156
            try { return bridge == null || bridge.TbmoreAllowBrain(unit); } catch (Exception) { return true; }
            finally { Framecost.End(GameBridge.FcHookBrain, fc); }
        }
        #endregion
        #region players
        // Real parameter names: Game.LoadGame(SaveInfo saveInfo); GroupManager.SetGroup(List<UnitReference> newCompanions);
        // GroupManager.Show(bool state); GroupManagerBase.DismissCompanion(UnitReference unitReference);
        // Player.RespecCompanion(UnitEntityData unit, Action successCallback);
        // StealthSwitchButton.SetStealthEnabled(UnitEntityData unit, bool enabled); ItemsCollection.DropItem(ItemEntity item).
        static bool PlayersLoadPrefix(Kingmaker.EntitySystem.Persistence.SaveInfo saveInfo)
        {
            try { return Main.Bridge.OnGameLoad(saveInfo); } catch (Exception ex) { Main.Bridge.Log("Load hook failed: " + ex); return true; }
        }

        static bool PlayersSetGroupPrefix(List<Kingmaker.EntitySystem.Entities.UnitReference> newCompanions)
        {
            try { return Main.Bridge.OnPartyChosen(newCompanions); } catch (Exception ex) { Main.Bridge.Log("Party screen hook failed: " + ex); return true; }   // #430: false with "partyask" on a joined copy
        }

        static void PlayersGroupShowPostfix(bool state)
        {
            try { Main.Bridge.AfterGroupScreenShow(state); } catch (Exception) { }
        }

        static bool PlayersDismissPrefix(Kingmaker.EntitySystem.Entities.UnitReference unitReference)
        {
            try { return Main.Bridge.OnDismissCompanion(unitReference); } catch (Exception ex) { Main.Bridge.Log("Dismiss hook failed: " + ex); return true; }
        }

        // Real parameter names: Player.CreateCustomCompanion(Action successCallback, int? xp, bool importable).
        static bool PlayersCustomCompanionPrefix(Action successCallback, int? xp, bool importable)
        {
            try { return Main.Bridge.OnCreateCustomCompanion(successCallback, xp, importable); } catch (Exception ex) { Main.Bridge.Log("Mercenary hook failed: " + ex); return true; }
        }

        /// <summary>#312 (switch "mercask"): the character window's done on a joined copy with the hire's window open is sent, not made.</summary>
        static bool MercCommitPrefix(Kingmaker.UI.LevelUp.CharacterBuildController __instance)
        {
            try { return Main.Bridge.BeforeCharBuildCommit(__instance); } catch (Exception ex) { Main.Bridge.Log("Mercenary window hook failed: " + ex); return true; }
        }

        static bool PlayersRespecPrefix(UnitEntityData unit)
        {
            try { return Main.Bridge.OnRespecCompanion(unit); } catch (Exception ex) { Main.Bridge.Log("Respec hook failed: " + ex); return true; }
        }

        static bool PlayersStealthPrefix(UnitEntityData unit, bool enabled)
        {
            try { return Main.Bridge.OnStealthToggle(unit, enabled); } catch (Exception ex) { Main.Bridge.Log("Stealth hook failed: " + ex); return true; }
        }

        static bool PlayersDropPrefix(ItemEntity item, ref bool __result)
        {
            try
            {
                bool result;
                bool run = Main.Bridge.OnDropItem(item, out result);
                if (!run) __result = result;
                return run;
            }
            catch (Exception ex) { Main.Bridge.Log("Drop hook failed: " + ex); return true; }
        }
        #endregion
        #region lootwin
        static bool LootwinDropLootPrefix(UnitEntityData __instance)
        {
            try { return Main.Bridge == null || Main.Bridge.LootwinBeforeDropLoot(__instance); } catch (Exception ex) { Main.Bridge.Log("Loot bag hook failed: " + ex.Message); return true; }
        }

        static void LootwinDropLootPostfix() { GameBridge.LootwinAfterDropLoot(); }

        static void LootwinSpawnViewPrefix(Kingmaker.View.EntityViewBase view)
        {
            try { if (Main.Bridge != null) Main.Bridge.LootwinBeforeSpawnView(view); } catch (Exception ex) { Main.Bridge.Log("Loot bag id hook failed: " + ex.Message); }
        }
        #endregion
        #region ids
        static void IdsSpawnViewPrefix(Kingmaker.View.EntityViewBase view)
        {
            try { GameBridge.IdsBeforeSpawnView(view); } catch (Exception ex) { Main.Bridge.Log("Unit id hook failed: " + ex.Message); }
        }
        #endregion
        #region autonomy
        // Client-autonomy log: void prefixes (never skip the original); the static flag is read first so a host or an
        // offline game pays one field read per call.
        static void AutonomyModeTickPrefix(Kingmaker.GameModes.GameMode __instance)
        {
            if (!GameBridge.AutonomyActive) return;
            try { Main.Bridge.AutonomyModeTick(__instance); } catch (Exception) { }
        }

        static void AutonomyModeTickPostfix(Kingmaker.GameModes.GameMode __instance)
        {
            if (!GameBridge.AutonomyActive) return;
            try { Main.Bridge.AutonomyModeTicked(__instance); } catch (Exception) { }
        }

        static void AutonomyActionsPrefix(Kingmaker.ElementsSystem.ActionList __instance)
        {
            GameBridge.OrderScopeEnter(OrderScopes.Kind.Script);   // design #436 step 2: orders made by a script
            if (!GameBridge.AutonomyActive || __instance == null) return;
            try { Main.Bridge.AutonomyActions(__instance); } catch (Exception) { }
        }

        static void AutonomyActionsPostfix()
        {
            GameBridge.OrderScopeExit(OrderScopes.Kind.Script);
            if (!GameBridge.AutonomyActive) return;
            GameBridge.AutonomyActionsDone();
        }

        static void AutonomyRulePrefix(RulebookEvent __instance)
        {
            if (!GameBridge.AutonomyActive || __instance == null) return;
            try { Main.Bridge.AutonomyRule(__instance); } catch (Exception) { }
        }
        #endregion
        #region stash
        // Real parameter names: ItemsCollection.Transfer(ItemEntity item, int count, ItemsCollection to, bool noAutoMerge), private.
        static void StashTransferPrefix(ItemsCollection __instance, ItemEntity item, int count, ItemsCollection to, out object __state)
        {
            __state = null;
            try { if (Main.Bridge != null) __state = Main.Bridge.StashBeforeTransfer(__instance, item, count, to); }
            catch (Exception ex) { Main.Bridge.Log("Stash hook failed: " + ex.Message); }
        }

        static void StashTransferPostfix(ItemEntity __result, object __state)
        {
            if (__state == null) return;
            try { Main.Bridge.StashAfterTransfer(__state, __result); } catch (Exception ex) { Main.Bridge.Log("Stash hook failed: " + ex); }
        }
        #endregion
#endif
        /// <summary>
        /// Every order a unit starts goes through UnitCommands.Run. Hooking it lets the mod send orders to
        /// the other players and cancel orders this machine is not allowed to give.
        /// </summary>
        static bool RunPrefix(UnitCommands __instance, UnitCommand cmd)
        {
            long fc = Framecost.Begin();   // #156
            try { return Main.AllowLocalRun(__instance, cmd); }
            finally { Framecost.End(GameBridge.FcHookOrder, fc); }
        }

        /// <summary>
        /// On a joined client, damage and healing are skipped: hit points come from the host's corrections,
        /// so each machine's own dice no longer decide who lives.
        /// </summary>
        static bool DialogStartPrefix(Kingmaker.DialogSystem.Blueprints.BlueprintDialog dialog, UnitEntityData initiator, UnitEntityData unit, Kingmaker.View.MapObjects.MapObjectView mapObject)
        {
            try { return Main.Bridge.OnDialogStart(dialog, initiator, unit, mapObject); } catch (Exception ex) { Main.Bridge.Log("Conversation hook failed: " + ex); return true; }
        }

        static bool DialogAnswerPrefix(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer answer, UnitEntityData manualUnitSelection)
        {
            try { return Main.Bridge.OnDialogAnswer(answer, manualUnitSelection); } catch (Exception ex) { Main.Bridge.Log("Answer hook failed: " + ex); return true; }
        }

        static bool GameOverPrefix()
        {
            try { return Main.Bridge.AllowGameOverCheck(); } catch (Exception) { return true; }
        }

        static void DialogBeganPrefix()
        {
            try { Main.Bridge.BeforeDialogBegin(); } catch (Exception ex) { Main.Bridge.Log("Conversation hook (before) failed: " + ex.Message); }   // switch "dlgreplace"
        }

        static void DialogBeganPostfix()
        {
            try { Main.Bridge.AfterDialogBeginReplace(); } catch (Exception ex) { Main.Bridge.Log("Conversation replacement hook failed: " + ex.Message); }   // switch "dlgreplace"
            try { Main.Bridge.AfterDialogBegan(); } catch (Exception ex) { Main.Bridge.Log("Conversation hook failed: " + ex); }
        }

        static void DialogStopPrefix()
        {
            try { Main.Bridge.OnDialogStop(); } catch (Exception ex) { Main.Bridge.Log("Conversation end hook failed: " + ex); }
        }

        static void SkillCheckPrefix(Kingmaker.RuleSystem.Rules.RuleSkillCheck __instance)
        {
            try { Main.Bridge.BeforeSkillCheck(__instance); } catch (Exception ex) { Main.Bridge.Log("Skill check hook failed: " + ex); }
        }

        static void SkillCheckPostfix(Kingmaker.RuleSystem.Rules.RuleSkillCheck __instance)
        {
            try { Main.Bridge.AfterSkillCheck(__instance); } catch (Exception ex) { Main.Bridge.Log("Skill check hook failed: " + ex); }
        }

#if !COOP_STUBS
        static bool SpawnMonsterPrefix()
        {
            try { return Main.Bridge.AllowSpawnMonster(); } catch (Exception ex) { Main.Bridge.Log("Summon hook failed: " + ex); return true; }
        }

        static void SummonPostfix(Kingmaker.RuleSystem.Rules.RuleSummonUnit __instance)
        {
            try { Main.Bridge.AfterSummonRule(__instance); } catch (Exception ex) { Main.Bridge.Log("Summon hook failed: " + ex); }
        }
        static void LevelUpCommitPrefix(Kingmaker.UnitLogic.Class.LevelUp.LevelUpController __instance)
        {
            try { Main.Bridge.BeforeLevelUpCommit(__instance); } catch (Exception ex) { Main.Bridge.Log("Level-up hook failed: " + ex); }
        }

        // Real parameter names: CharacterBuildController.HandleLevelUpStart(UnitDescriptor unit, JToken unitJson, Action onSuccess, CharBuildMode mode).
        static bool LevelCheckPrefix(Kingmaker.UnitLogic.UnitDescriptor unit, Kingmaker.UnitLogic.Class.LevelUp.LevelUpState.CharBuildMode mode)
        {
            try { return Main.Bridge.BeforeLevelUpWindow(unit, mode); } catch (Exception ex) { Main.Bridge.Log("Level-up check hook failed: " + ex); return true; }
        }

        static void LevelUpCommitPostfix(Kingmaker.UnitLogic.Class.LevelUp.LevelUpController __instance)
        {
            try { Main.Bridge.AfterLevelUpCommit(__instance); } catch (Exception ex) { Main.Bridge.Log("Level-up hook failed: " + ex); }
        }
#endif

#if !COOP_STUBS
        static bool MapGoToLocationPrefix(Kingmaker.Globalmap.GlobalMapLocation selectedLocation)
        {
            try { return Main.Bridge.OnMapClick("location", selectedLocation, null); } catch (Exception ex) { Main.Bridge.Log("World map hook failed: " + ex); return true; }
        }

        static bool MapGoToMarkerPrefix(Kingmaker.Globalmap.GlobalMapUiDirectionMarker marker)
        {
            try { return Main.Bridge.OnMapMarker(marker); } catch (Exception ex) { Main.Bridge.Log("World map hook failed: " + ex); return true; }
        }

        static bool MapDirectionPrefix(Kingmaker.Globalmap.GlobalMapLocation location)
        {
            try { return Main.Bridge.OnMapClick("direction", location, null); } catch (Exception ex) { Main.Bridge.Log("World map hook failed: " + ex); return true; }
        }

        static bool MapPositionPrefix(Kingmaker.Globalmap.State.MapPosition pos)
        {
            try { return Main.Bridge.OnMapClick("position", null, pos); } catch (Exception ex) { Main.Bridge.Log("World map hook failed: " + ex); return true; }
        }

        static bool MapBreakPrefix()
        {
            try { return Main.Bridge.OnMapClick("break", null, null); } catch (Exception ex) { Main.Bridge.Log("World map hook failed: " + ex); return true; }
        }

        static bool MapStopPrefix()
        {
            try { return Main.Bridge.OnMapClick("stop", null, null); } catch (Exception ex) { Main.Bridge.Log("World map hook failed: " + ex); return true; }
        }

        static bool MapEnterPrefix()
        {
            try { return Main.Bridge.OnMapClick("enter", null, null); } catch (Exception ex) { Main.Bridge.Log("World map hook failed: " + ex); return true; }
        }

        static bool MapEncounterPrefix()
        {
            bool run;
            try { run = Main.Bridge.OnMapClick("encounter", null, null); } catch (Exception ex) { Main.Bridge.Log("World map hook failed: " + ex); return true; }
            // thread "encounter" (#210): the host's game goes on to enter; tell the others what was rolled first
            if (run) try { Main.Bridge.EncounterOnEnter(); } catch (Exception ex) { Main.Bridge.Log("Co-op: sending the world-map encounter failed: " + ex.Message); }
            return run;
        }

        static bool MapTeleportPrefix(Kingmaker.UI.GlobalMap.Teleport.TeleportModel __instance)
        {
            try { return Main.Bridge.OnMapTeleport(__instance); } catch (Exception ex) { Main.Bridge.Log("World map hook failed: " + ex); return true; }
        }

        static bool MapClaimPrefix(Kingmaker.Globalmap.State.LocationData __instance)
        {
            try { return Main.Bridge.OnMapClick("claim", null, null, __instance); } catch (Exception ex) { Main.Bridge.Log("World map hook failed: " + ex); return true; }
        }

        // Harmony fills __originalMethod (Harmony 1.2 has it) so one prefix can name what it cancelled.
        static bool KingdomAlwaysPrefix(MethodBase __originalMethod)
        {
            try { return Main.Bridge.OnKingdomAction(__originalMethod, false); } catch (Exception ex) { Main.Bridge.Log("Kingdom hook failed: " + ex); return true; }
        }

        /// <summary>#269: SettlementState.set_Name: refused on a joined copy only in the kingdom screen and outside a loading
        /// process (the game also names settlements when it builds the kingdom's state from a save).</summary>
        static bool KingdomRenamePrefix(MethodBase __originalMethod)
        {
            try { return !Main.Bridge.InGame || Main.Bridge.OnKingdomAction(__originalMethod, true); } catch (Exception ex) { Main.Bridge.Log("Kingdom hook failed: " + ex); return true; }
        }

        static bool KingdomScreenPrefix(MethodBase __originalMethod)
        {
            try { return Main.Bridge.OnKingdomAction(__originalMethod, true); } catch (Exception ex) { Main.Bridge.Log("Kingdom hook failed: " + ex); return true; }
        }
#endif

        static void NothingPrefix() { }
#if !COOP_STUBS
        // Thread "soak". Real parameter name: Game.LoadGame(SaveInfo saveInfo). Never skips the load.
        static void SoakLoadPrefix(Kingmaker.EntitySystem.Persistence.SaveInfo saveInfo)
        {
            try { GameBridge.SoakSawLoad(saveInfo); } catch (Exception) { }
        }
#endif

        // Real parameter names: SelectAnswer(BlueprintAnswer answer, UnitEntityData manualUnitSelection).
        static void DialogAnsweredPostfix(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer answer)
        {
            try { Main.Bridge.AfterDialogAnswer(answer); } catch (Exception ex) { Main.Bridge.Log("Answer hook failed: " + ex); }
        }

        static void NewSaveFix(Kingmaker.EntitySystem.Persistence.SaveInfo save)
        {
            try { GameBridge.MoveNewSave(save); } catch (Exception ex) { Main.Bridge.Log("Save folder hook failed: " + ex); }
            try { if (Main.Bridge != null) Main.Bridge.DlcsaveNoteNewSave(save); } catch (Exception ex) { Main.Bridge.Log("Co-op: new-save hook failed: " + ex.Message); }
        }

        static void SaveListFix(Kingmaker.EntitySystem.Persistence.SaveManager __instance)
        {
            try { GameBridge.ForceSavePath(__instance); } catch (Exception ex) { Main.Bridge.Log("Save folder hook failed: " + ex); }
        }

        static void RestPostfix(Kingmaker.UnitLogic.UnitDescriptor unit)
        {
            try { Main.Bridge.AfterRest(unit); } catch (Exception ex) { Main.Bridge.Log("Rest hook failed: " + ex); }
        }

        static void DealPrefix(Kingmaker.Items.VendorLogic __instance)
        {
            try { Main.Bridge.OnVendorDeal(__instance); } catch (Exception ex) { Main.Bridge.Log("Vendor hook failed: " + ex); }
        }

#if !COOP_STUBS
        static void DealPostfix(Kingmaker.Items.VendorLogic __instance)
        {
            try { Main.Bridge.ConfirmAfterDeal(__instance); } catch (Exception ex) { Main.Bridge.Log("Vendor hook (after) failed: " + ex); }
        }

        // ---- vendor: stock from the host (GameBridge region "vendor")
        static void VendorBeginTradingPostfix(Kingmaker.Items.VendorLogic __instance, UnitEntityData vendor)
        {
            try { Main.Bridge.VendorAfterBeginTrading(__instance, vendor); } catch (Exception ex) { Main.Bridge.Log("Vendor hook (trading opened) failed: " + ex); }
        }

        static void VendorDealPostfix(Kingmaker.Items.VendorLogic __instance)
        {
            try { Main.Bridge.VendorAfterDeal(__instance); } catch (Exception ex) { Main.Bridge.Log("Vendor hook (host's deal) failed: " + ex); }
        }

        // ---- local: rolls a client leaves to the host (GameBridge region "local")
        static bool LocalInteractPrefix(InteractionComponent __instance, UnitEntityData user)
        {
            try { return Main.Bridge.OnInteract(__instance, user); } catch (Exception ex) { Main.Bridge.Log("Map-object hook failed: " + ex); return true; }
        }

        // ---- clickhost: a joined player's click on a map object (GameBridge.Clickhost.cs)
        static void ClickhostClickPrefix()
        {
            try { if (Main.Bridge != null) Main.Bridge.ClickhostEnter(); } catch (Exception) { }
        }

        static void ClickhostClickPostfix()
        {
            try { if (Main.Bridge != null) Main.Bridge.ClickhostLeave(); } catch (Exception ex) { Main.Bridge.Log("Click hook (end) failed: " + ex); }
        }

        static bool ClickhostArrivalPrefix(Kingmaker.UnitLogic.Commands.UnitInteractWithObject __instance)
        {
            try { if (Main.Bridge != null) Main.Bridge.ClickhostArrivalEnter(__instance.Executor); } catch (Exception) { }
            try { if (Main.Bridge != null && !Main.Bridge.RecentuseArrival(__instance.Executor, __instance.Interaction)) return false; }   // n-edge A4: walk-up uses too
            catch (Exception ex) { if (Main.Bridge != null) Main.Bridge.Log("Walk-up hook (recent use) failed: " + ex.Message); }
            return true;
        }

        static void ClickhostArrivalPostfix()
        {
            try { if (Main.Bridge != null) Main.Bridge.ClickhostArrivalLeave(); } catch (Exception ex) { if (Main.Bridge != null) Main.Bridge.Log("Walk-up hook (end) failed: " + ex.Message); }
        }

        static bool ClickhostTriggerPrefix(InteractionComponent interaction)
        {
            try { return Main.Bridge == null || Main.Bridge.ClickhostAllowTrigger(interaction, false); } catch (Exception) { return true; }
        }

        static bool ClickhostRestrictedPrefix(InteractionComponent interaction)
        {
            try { return Main.Bridge == null || Main.Bridge.ClickhostAllowTrigger(interaction, true); } catch (Exception) { return true; }
        }

        static bool LocalTriggerTrapPrefix(TrapObjectView __instance)
        {
            try { return Main.Bridge.OnTriggerTrap(__instance); } catch (Exception ex) { Main.Bridge.Log("Trap hook failed: " + ex); return true; }
        }

        // ---- traps: the host's traps shown on the clients (GameBridge region "traps").
        // Real parameter name: TrapObjectView.TriggerTrap(UnitEntityData triggeringUnit) (private).
        static void TrapsTriggerPrefix(TrapObjectView __instance, out bool __state)
        {
            __state = __instance != null && __instance.TrapActive;
        }

        static void TrapsTriggerPostfix(TrapObjectView __instance, UnitEntityData triggeringUnit, bool __state)
        {
            try { Main.Bridge.AfterTriggerTrap(__instance, triggeringUnit, __state); } catch (Exception ex) { Main.Bridge.Log("Trap hook (after) failed: " + ex); }
        }

        // ---- loot window: only the player whose character opened the container sees the window.
        // On a joined client it then waits (at most a second) for the host's list of what it holds (part "loot").
        // Real parameter names: HandleLootInterraction(UnitEntityData unit, ItemsCollection loot, String lootCOntainerName)
        // and HandleLootInterraction(UnitEntityData unit, EntityViewBase[] objects, LootContainerType containerType, Action closeCallback).
        static bool LootWindowItemsPrefix(UnitEntityData unit, Kingmaker.Items.ItemsCollection loot, string lootCOntainerName)
        {
            try { return Main.Bridge.LootWindowAllowed(unit, null) && Main.Bridge.LootWindowWait(unit, loot, lootCOntainerName, null, default(Kingmaker.View.MapObjects.LootContainerType), null, false); } catch (Exception) { return true; }
        }

        static bool LootWindowObjectsPrefix(UnitEntityData unit, Kingmaker.View.EntityViewBase[] objects, Kingmaker.View.MapObjects.LootContainerType containerType, Action closeCallback)
        {
            try { return Main.Bridge.LootWindowAllowed(unit, closeCallback) && Main.Bridge.LootWindowWait(unit, null, null, objects, containerType, closeCallback, true); } catch (Exception) { return true; }
        }

        // Real parameter names: RulebookEvent.Dice.D(int rolls, DiceType dice). Never skips the original.
        static void RngDicePrefix(int rolls)
        {
            GameBridge.RngNoteDice(rolls);
        }

        // Issue #6: report-only measuring around one-shot generators (GameBridge.Rnggen.cs). Never skip the original.
        static void RngGenLootPrefix(UnitEntityData entity, out object __state)
        {
            __state = null;
            try { __state = GameBridge.RngGenLootEnter(entity); } catch (Exception) { }
        }

        static void RngGenKingdomPrefix(out object __state)
        {
            __state = null;
            try { __state = GameBridge.RngGenKingdomEnter(); } catch (Exception) { }
        }

        static void RngGenCampPrefix(out object __state)
        {
            __state = null;
            try { __state = GameBridge.RngGenCampEnter(); } catch (Exception) { }
        }

        static void RngGenPostfix(object __state)
        {
            if (__state == null) return;
            try { GameBridge.RngGenExit(__state); } catch (Exception) { }
        }

        static bool LocalPerceptionPrefix()
        {
            long fc = Framecost.Begin();   // #156
            try { return Main.Bridge.AllowPerceptionRoll(); } catch (Exception ex) { Main.Bridge.Log("Perception hook failed: " + ex); return true; }
            finally { Framecost.End(GameBridge.FcHookPerception, fc); }
        }

        static bool LocalMapRevealPrefix()
        {
            try { return Main.Bridge.AllowMapRevealTick(); } catch (Exception ex) { Main.Bridge.Log("World-map reveal hook failed: " + ex); return true; }
        }

        static bool LocalIdentifyPrefix(ItemEntity __instance)
        {
            try { return Main.Bridge.AllowIdentifyRoll(__instance); } catch (Exception ex) { Main.Bridge.Log("Identify hook failed: " + ex); return true; }
        }

        static bool LocalKingdomDayPrefix(ref bool __result)
        {
            try
            {
                if (Main.Bridge.OnKingdomTimeline()) return true;
                __result = false;
                return false;
            }
            catch (Exception ex) { Main.Bridge.Log("Kingdom day hook failed: " + ex); return true; }
        }

        static void LocalKingdomDayPostfix()
        {
            try { Main.Bridge.AfterKingdomTimeline(); } catch (Exception ex) { Main.Bridge.Log("Kingdom day hook failed: " + ex); }
        }
#endif

#if !COOP_STUBS
        // Real parameter names: CopyItem.Copy(ItemEntity item, UnitEntityData unit).
        static bool CopyitemCopyPrefix(Kingmaker.Blueprints.Items.Components.CopyItem __instance, ItemEntity item, UnitEntityData unit, ref bool __result)
        {
            try
            {
                bool result;
                bool run = Main.Bridge.OnCopyItem(__instance, item, unit, out result);
                if (!run) __result = result;
                return run;
            }
            catch (Exception ex) { Main.Bridge.Log("Copy hook failed: " + ex.Message); return true; }
        }
#endif

#if !COOP_STUBS
        // Thread "spellprep" (#198): the five ways the spellbook window changes what is prepared or written.
        static void SpellprepChanged(Kingmaker.UnitLogic.Spellbook book)
        {
            try { Main.Bridge.OnSpellbookChanged(book); } catch (Exception ex) { Main.Bridge.Log("Spell preparation hook failed: " + ex.Message); }
        }
        static void SpellprepMemorizePostfix(Kingmaker.UnitLogic.Spellbook __instance, bool __result) { if (__result) SpellprepChanged(__instance); }
        static void SpellprepForgetPostfix(Kingmaker.UnitLogic.Spellbook __instance) { SpellprepChanged(__instance); }
        static void SpellprepSwapPostfix(Kingmaker.UnitLogic.Spellbook __instance) { SpellprepChanged(__instance); }
        static void SpellprepCustomAddPostfix(Kingmaker.UnitLogic.Spellbook __instance) { SpellprepChanged(__instance); }
        static void SpellprepCustomRemovePostfix(Kingmaker.UnitLogic.Spellbook __instance) { SpellprepChanged(__instance); }
#endif

#if !COOP_STUBS
        static void TogglesClickPrefix() { GameBridge.TogglesClickStart(); }

        static void TogglesClickPostfix()
        {
            try { Main.Bridge.TogglesClickEnd(); } catch (Exception ex) { Main.Bridge.Log("Toggle hook failed: " + ex.Message); }
        }

        static void TogglesSetPrefix(Kingmaker.UnitLogic.ActivatableAbilities.ActivatableAbility __instance)
        {
            try { GameBridge.TogglesBeforeSet(__instance); } catch (Exception) { }
        }
#endif

        // Issue #384: the joined copy's own knowledge check is skipped; the host's values come on "inspect.known".
        static bool InspectPrefix()
        {
            try { return !GameBridge.InspectLeftToHost(); }
            catch (Exception) { return true; }
        }
#if !COOP_STUBS
        // Issue #367. Keep in step with GameBridge.ActionLeftToHost (it asks KillhostLeftToHost too).
        static bool KillhostPrefix(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionKillTarget __instance)
        {
            try { return !GameBridge.KillhostLeftToHost(__instance, true); }
            catch (Exception) { return true; }
        }
#endif
        // Issue #366. The branch prefix/postfix only count; keep the two buff prefixes in step with GameBridge.ActionLeftToHost.
        static void SavebuffBranchPrefix() { GameBridge.SavebuffRule.Enter(); }
        static void SavebuffBranchPostfix() { GameBridge.SavebuffRule.Leave(); }
        // #370/#387: random picks in spells only count too.
        static void SavebuffRandomPrefix() { GameBridge.SavebuffRule.EnterRandom(); }
        static void SavebuffRandomPostfix() { GameBridge.SavebuffRule.LeaveRandom(); }

        // Game data scan row 8: false skips this copy's own Demoralize (the host's comes with its corrections); any failure lets it run.
        static bool SavebuffDemoralizePrefix(Kingmaker.UnitLogic.Mechanics.Actions.Demoralize __instance)
        {
            try { return !GameBridge.SavebuffDemoralizeLeftToHost(__instance); } catch (Exception) { return true; }
        }
#if !COOP_STUBS
        static bool SavebuffApplyPrefix(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionApplyBuff __instance)
        {
            try { return !GameBridge.SavebuffLeftToHost(__instance, __instance.ToCaster, false, true); }
            catch (Exception) { return true; }
        }

        static bool SavebuffRemovePrefix(Kingmaker.UnitLogic.Mechanics.Actions.ContextActionRemoveBuff __instance)
        {
            try { return !GameBridge.SavebuffLeftToHost(__instance, __instance.ToCaster, true, true); }
            catch (Exception) { return true; }
        }
#endif

        // Part "prone" (#266). Keep in step with GameBridge.OutcomeLeftToHost / ActionLeftToHost (they ask ProneLeftToHost too).
        static bool ProneManeuverPrefix()
        {
            if (!GameBridge.ProneLeftToHost()) return true;
            GameBridge.ProneSkipped++;
            return false;
        }

        static bool ProneKnockdownPrefix()
        {
            if (!GameBridge.ProneLeftToHost()) return true;
            GameBridge.ProneSkipped++;
            return false;
        }

#if !COOP_STUBS
        // Part "roundsave" (#365): the joined copy's own round save is skipped; the host's result comes with its corrections.
        static bool RoundsaveStatusPrefix(Kingmaker.Designers.Mechanics.Buffs.BuffStatusCondition __instance)
        {
            try
            {
                if (!__instance.SaveEachRound) { GameBridge.RoundsaveRule.Asked++; return true; }   // nothing is rolled then
                var owner = __instance.Owner;
                return !GameBridge.RoundsaveLeftToHost(Roundsave.Kind.StatusCondition, true, owner != null && owner.Unit != null ? owner.Unit.UniqueId : null);
            }
            catch (Exception) { return true; }
        }

        static bool RoundsavePoisonPrefix(Kingmaker.Designers.Mechanics.Buffs.BuffPoisonStatDamage __instance)
        {
            try
            {
                var owner = __instance.Owner;
                return !GameBridge.RoundsaveLeftToHost(Roundsave.Kind.PoisonStat, true, owner != null && owner.Unit != null ? owner.Unit.UniqueId : null);
            }
            catch (Exception) { return true; }
        }

        static bool RoundsaveDiePrefix(Kingmaker.Designers.Mechanics.Buffs.BuffSaveOrDieEachRound __instance)
        {
            try
            {
                var owner = __instance.Owner;
                return !GameBridge.RoundsaveLeftToHost(Roundsave.Kind.SaveOrDie, false, owner != null && owner.Unit != null ? owner.Unit.UniqueId : null);
            }
            catch (Exception) { return true; }
        }
#endif

#if !COOP_STUBS
        // #369 "attackhost". Never throw into the game's rules.
        static void AttackRollPrefix(Kingmaker.RuleSystem.Rules.RuleAttackRoll __instance, out object __state)
        {
            __state = null;
            try { __state = GameBridge.AttackRollEnter(__instance); } catch (Exception) { }
        }

        static void AttackRollPostfix(Kingmaker.RuleSystem.Rules.RuleAttackRoll __instance, object __state)
        {
            try { GameBridge.AttackRollLeave(__instance, __state); } catch (Exception) { }
        }

        // Real parameter names: Dice.D(int rolls, DiceType dice). 'rolls' is counted down inside, so the prefix keeps it.
        static bool AttackDicePrefix(int rolls, DiceType dice, ref int __result, out int __state)
        {
            __state = rolls;
            try
            {
                int v;
                if (GameBridge.AttackDiceReplay((int)dice, rolls, out v)) { __result = v; return false; }
            }
            catch (Exception) { }
            return true;
        }

        static void AttackDicePostfix(DiceType dice, int __result, int __state)
        {
            try { GameBridge.AttackDiceNote((int)dice, __state, __result); } catch (Exception) { }
        }

        // "attackwait": a swing whose animation has acted waits for the host's dice (UnitCommand.Tick, public, no parameters).
        static bool AttackWaitPrefix(Kingmaker.UnitLogic.Commands.Base.UnitCommand __instance)
        {
            try { return !GameBridge.AttackWaitHolds(__instance); } catch (Exception) { return true; }
        }

        // "attackwait": a ray or touch spell's ability routine waits, before it starts, for the host's attack dice.
        static bool SpellAttackWaitPrefix(Kingmaker.Controllers.AbilityExecutionProcess __instance)
        {
            try { return !GameBridge.SpellAttackWaitHolds(__instance); } catch (Exception) { return true; }
        }

        // "visiblehold": skip the life tick of a unit whose death rolled here is held.
        static bool VholdLifePrefix(UnitEntityData unit)
        {
            try { return !GameBridge.VholdHoldsDeath(unit); } catch (Exception) { return true; }
        }

        // Real parameter names: TriggerRuleApplyBuff(BlueprintBuff blueprint, MechanicsContext context, TimeSpan? duration).
        // A null buff is what the game itself returns when a buff is refused (immunity), so callers handle it.
        static bool VholdBuffPrefix(Kingmaker.UnitLogic.Buffs.BuffCollection __instance, Kingmaker.UnitLogic.Buffs.Blueprints.BlueprintBuff blueprint, ref Kingmaker.UnitLogic.Buffs.Buff __result)
        {
            try
            {
                var owner = __instance == null ? null : __instance.Owner;
                if (owner == null || Main.Bridge == null || !Main.Bridge.VholdHoldsBuff(owner.Unit, blueprint)) return true;
                __result = null;
                return false;
            }
            catch (Exception) { return true; }
        }
#endif

        // Part "mirror" (#267): 0 is "no image hit" (RuleAttackRoll.OnTrigger tests HitMirrorImageIndex > 0).
        static bool MirrorAbsorbPrefix(ref int __result)
        {
            if (!GameBridge.MirrorLeftToHost()) return true;
            GameBridge.MirrorSkipped++;
            __result = 0;
            return false;
        }

        static bool OutcomePrefix()
        {
            // Keep in step with GameBridge.OutcomeLeftToHost: the autonomy prefix on the same OnTrigger asks it (#33).
            // Keep in step with AutopauseDamagePrefix too (#217): it skips the auto-pause that reads the damage skipped here.
            if (!Main.HostDecidesOutcomes) return true;
            GameBridge.OutcomesSkipped++;
            return false;
        }

        // #217 step 1. Same condition as OutcomePrefix (tests/WiringTest.cs checks it): where RuleDealDamage.OnTrigger is
        // skipped, Damage stays 0, so the game's "low health" and "weapon is ineffective" auto-pauses would read a hit that
        // did nothing. The host's copy dealt the real damage and runs its own auto-pause on it.
        static bool AutopauseDamagePrefix()
        {
            if (!Main.HostDecidesOutcomes) return true;
            GameBridge.AutopauseSkipped++; GameBridge.AutopauseSkippedTotal++;
            return false;
        }

        // #450 item 3, #217 step 4 (switch "autopausehost"). AutoPauseController.Pause(bool condition, UnitEntityData unit)
        // is the one place the game's auto-pause sets Game.IsPaused (all its handlers call it, 2.1.7b IL). On a joined copy
        // (same condition as OutcomePrefix) every such event is a copy of the host's, so the host's game decides the pause;
        // only OnApplicationFocusChanged is this player's own (marked for the frame by AutopauseFocusPrefix). __result false:
        // AutopausePausePostfix then sends no auto-pause note.
        static int _autopauseFocusFrame = -1;
        static void AutopauseFocusPrefix() { _autopauseFocusFrame = UnityEngine.Time.frameCount; }
        static bool AutopauseHostPrefix(bool condition, ref bool __result)
        {
            bool focus = _autopauseFocusFrame == UnityEngine.Time.frameCount;
            if (!AutopauseRules.LeaveToHost(Main.HostDecidesOutcomes, FeatureSwitches.On(FeatureSwitches.AutopauseHost), focus, condition)) return true;
            GameBridge.AutopauseHostSkippedTotal++;
            __result = false;
            return false;
        }

#if !COOP_STUBS
        // #217 step 2. Real parameter names: Pause(bool condition, UnitEntityData unit); true when it paused the game.
        static void AutopausePausePostfix(bool __result, UnitEntityData unit)
        {
            if (!__result) return;
            try { Session s = Main.Bridge == null ? null : Main.Bridge.Session; if (s != null && s.Mode != SessionMode.Offline) GameBridge.AutopauseNoted(s, unit); } catch (Exception ex) { Main.Bridge.Log("Co-op: auto-pause hook failed: " + ex.Message); }
        }

        static bool _holdslowFailed;
        static void HoldslowTickPostfix()
        {
            try { GameBridge.HoldslowApply(); }
            catch (Exception ex) { if (!_holdslowFailed) { _holdslowFailed = true; Main.Bridge.Log("Co-op: hold-to-play speed hook failed: " + ex.Message); } }
        }
#endif

#if !COOP_STUBS
        // Thread "abil" (#219). Keep in step with GameBridge.AbilLeftToHost: the autonomy prefix on the same OnTrigger asks it through OutcomeLeftToHost (#33).
        static bool AbilOutcomePrefix(RulebookEvent __instance)
        {
            if (!GameBridge.AbilLeftToHost(__instance)) return true;
            GameBridge.AbilSkipped++;
            return false;
        }

        // Runs whether or not the rule ran (Harmony 2); it only sets a flag the host's next tick reads.
        static void AbilOutcomePostfix() { GameBridge.AbilDirty = true; }

        // Thread "stealth" (#216): UnitStealthController.TickUnit(UnitEntityData unit). Nothing else prefixes it, so no
        // other prefix's "false" has to be honoured here (Harmony 2 runs them all).
        static bool StealthTickUnitPrefix()
        {
            if (!GameBridge.StealthLeftToHost()) return true;
            GameBridge.StealthSkipped++;
            return false;
        }

        // Issue #372. TimedQuestController.Tick, QuestObjective.Fail and GameOver.RunAction: nothing else hooks them, so no
        // other prefix's "false" has to be honoured (Harmony 2 runs them all); the tick postfix runs either way.
        static bool QuestTickPrefix()
        {
            GameBridge bridge = Main.Bridge;
            try { return bridge == null || bridge.QuestTickBegin(); } catch (Exception ex) { if (bridge != null) bridge.Log("Quest deadline hook failed: " + ex); return true; }
        }

        static void QuestTickPostfix() { GameBridge.QuestTickEnd(); }

        static void QuestFailPostfix(Kingmaker.AreaLogic.QuestSystem.QuestObjective __instance)
        {
            GameBridge bridge = Main.Bridge;
            try { if (bridge != null) bridge.AfterObjectiveFail(__instance); } catch (Exception ex) { if (bridge != null) bridge.Log("Quest fail hook failed: " + ex); }
        }

        static bool GameOverActionPrefix(Kingmaker.Designers.EventConditionActionSystem.Actions.GameOver __instance)
        {
            GameBridge bridge = Main.Bridge;
            try { return bridge == null || bridge.AllowGameOverAction(__instance); } catch (Exception ex) { if (bridge != null) bridge.Log("Game-over action hook failed: " + ex); return true; }
        }

        // Issue #375. Real parameter names (2.1.7b): UIUtility.ShowMessageBox(string messageText, BoxType boxType,
        // Action<BoxButton> onClose, Action<TMPro.TMP_LinkInfo> onLinkInvoke). Nothing else hooks these methods.
        static void StoryBoxDialogPrefix(Kingmaker.Designers.EventConditionActionSystem.Actions.ShowDialogBox __instance)
        {
            GameBridge bridge = Main.Bridge;
            try { if (bridge != null && __instance != null) bridge.StoryBoxBegin("ShowDialogBox", __instance.Text); } catch (Exception ex) { if (bridge != null) bridge.Log("Story box hook failed: " + ex); }
        }

        static void StoryBoxMessagePrefix(Kingmaker.Designers.EventConditionActionSystem.Actions.ShowMessageBox __instance)
        {
            GameBridge bridge = Main.Bridge;
            try { if (bridge != null && __instance != null) bridge.StoryBoxBegin("ShowMessageBox", __instance.Text); } catch (Exception ex) { if (bridge != null) bridge.Log("Story box hook failed: " + ex); }
        }

        static void StoryBoxKingdomPrefix()
        {
            GameBridge bridge = Main.Bridge;
            try { if (bridge != null) bridge.StoryBoxBegin(StoryBoxes.KingdomKey, null); } catch (Exception ex) { if (bridge != null) bridge.Log("Story box hook failed: " + ex); }
        }

        static void StoryBoxActionPostfix() { GameBridge bridge = Main.Bridge; if (bridge != null) bridge.StoryBoxEnd(); }

        static bool StoryBoxShowPrefix(string messageText, Kingmaker.UI.DialogMessageBoxBase.BoxType boxType, ref Action<Kingmaker.UI.DialogMessageBoxBase.BoxButton> onClose)
        {
            GameBridge bridge = Main.Bridge;
            try { return bridge == null || bridge.StoryBoxShow(messageText, (int)boxType, ref onClose); } catch (Exception ex) { if (bridge != null) bridge.Log("Story box hook failed: " + ex); return true; }
        }

        // Thread "confuse" (#218 step 2). Real parameter name: TickOnUnit(UnitEntityData unit).
        static bool ConfuseTickPrefix(UnitEntityData unit)
        {
            GameBridge.OrderScopeEnter(OrderScopes.Kind.Ai);   // design #436 step 2: closed in the postfix, which runs either way
            return !GameBridge.ConfuseSkipTick(unit);
        }

        // Runs whether or not the original ran; only the host sends.
        static void ConfuseTickPostfix(UnitEntityData unit)
        {
            GameBridge.OrderScopeExit(OrderScopes.Kind.Ai);
            GameBridge bridge = Main.Bridge;
            if (bridge != null) bridge.ConfuseAfterTick(unit);
        }

        // Design #436 step 2 (switch "orderorigin", log only): scopes around game code that makes orders. Each prefix
        // only counts up and returns void; each postfix counts down (both run even when another prefix skipped the original).
        static void OrderoriginFearPrefix() { GameBridge.OrderScopeEnter(OrderScopes.Kind.Ai); }
        static void OrderoriginFearPostfix() { GameBridge.OrderScopeExit(OrderScopes.Kind.Ai); }
        static void OrderoriginFollowUpPrefix(Kingmaker.UnitLogic.Commands.Base.UnitCommand cmd)
        {
            GameBridge bridge = Main.Bridge;
            try { if (bridge != null) bridge.OrderoriginMarkFollowUp(cmd); } catch (Exception) { }
        }
        static void OrderoriginClickPrefix() { GameBridge.OrderScopeEnter(OrderScopes.Kind.Click); }
        static void OrderoriginClickPostfix() { GameBridge.OrderScopeExit(OrderScopes.Kind.Click); }

        // Issue #386. Real parameter name on all four: dealDamage. Each only notes or clears; none stops the original.
        static void HealthtrigPrefix(Kingmaker.Blueprints.GameLogicComponent __instance, RuleDealDamage dealDamage)
        {
            try { GameBridge.HealthtrigBefore(__instance, dealDamage); } catch (Exception) { }
        }

        static void HealthtrigPostfix() { GameBridge.HealthtrigAfter(); }

        // Wildcards twins: UnitPartDualCompanion.SwitchOut(). Never blocks.
        static void DualownerSwitchOutPostfix(Kingmaker.UnitLogic.Parts.UnitPartDualCompanion __instance)
        {
            try { GameBridge.DualownerSwitchedOut(__instance); } catch (Exception) { }
        }

        // Game data scan row 4: SummonPool.Register(UnitEntityData unit). Never blocks.
        static void PoolsyncRegisterPostfix(Kingmaker.AreaLogic.SummonPool.SummonPool __instance, UnitEntityData unit)
        {
            try { GameBridge.PoolsyncRegistered(__instance, unit); } catch (Exception) { }
        }

        // Risk S9: ShowPartySelection.RunAction. False skips a joined copy's story party screen; any failure lets it open.
        static bool PartyselPrefix()
        {
            try { return Main.Bridge == null || Main.Bridge.PartyselAllow(); } catch (Exception ex) { if (Main.Bridge != null) Main.Bridge.Log("Co-op: story party screen hook failed (the screen opens here): " + ex.Message); return true; }
        }

        // Game data scan row 11: ItemTrigger.HandleItemsAdded/Removed. False skips a joined copy's own firing; any failure lets it run.
        static bool ItemtrigAddedPrefix(Kingmaker.Designers.EventConditionActionSystem.Events.ItemTrigger __instance, Kingmaker.Items.ItemsCollection collection, Kingmaker.Items.ItemEntity item)
        {
            try { return GameBridge.ItemtrigAllow(__instance, collection, item, true); } catch (Exception) { return true; }
        }

        static bool ItemtrigRemovedPrefix(Kingmaker.Designers.EventConditionActionSystem.Events.ItemTrigger __instance, Kingmaker.Items.ItemsCollection collection, Kingmaker.Items.ItemEntity item)
        {
            try { return GameBridge.ItemtrigAllow(__instance, collection, item, false); } catch (Exception) { return true; }
        }

        // Scene scan row 4 "guardhost": level guards spot the party on the host only.
        static bool GuardhostTickPrefix(UnitEntityData unit)
        {
            try { return GameBridge.GuardhostBefore(unit); } catch (Exception) { return true; }
        }

        static void GuardhostTickPostfix(UnitEntityData unit)
        {
            try { GameBridge.GuardhostAfter(unit); } catch (Exception) { }
        }

        // Scene scan row 3 "spawnpicks": the spawner whose SpawnActions run inside UnitSpawner.Spawn.
        static void SpawnpickSpawnPrefix(Kingmaker.View.Spawners.UnitSpawner __instance)
        {
            try { GameBridge.SpawnpickBegin(__instance); } catch (Exception) { }
        }

        static void SpawnpickSpawnPostfix()
        {
            try { GameBridge.SpawnpickEnd(); } catch (Exception) { }
        }

        // Scene scan High risk "loottrig": a loot container's own item-taken and window-closed lists run on the host only.
        static void LoottrigTakenPrefix(Kingmaker.View.MapObjects.LootComponent __instance, Kingmaker.Items.ItemsCollection collection, Kingmaker.Items.ItemEntity item)
        {
            try { GameBridge.LoottrigTakeBefore(__instance, collection, item); } catch (Exception) { }
        }

        static void LoottrigTakenPostfix(Kingmaker.View.MapObjects.LootComponent __instance)
        {
            try { GameBridge.LoottrigTakeAfter(__instance); } catch (Exception) { }
        }

        static bool LoottrigClosedPrefix(Kingmaker.View.MapObjects.LootComponent __instance)
        {
            try { return GameBridge.LoottrigCloseBefore(__instance); } catch (Exception) { return true; }
        }

        static void LoottrigClosedPostfix(Kingmaker.View.MapObjects.LootComponent __instance)
        {
            try { GameBridge.LoottrigCloseAfter(__instance); } catch (Exception) { }
        }

        // Thread "savekeep": a game save whose thread failed must not leave the party's state gone (crash to the menu).
        static void SavekeepTurnOffPostfix(Kingmaker.Player __instance)
        {
            try { GameBridge.SavekeepTurnedOff(__instance); } catch (Exception) { }
        }

        static void SavekeepTurnOnPrefix(Kingmaker.Player __instance)
        {
            try { GameBridge.SavekeepTurnedOn(__instance); } catch (Exception) { }
        }

        static void SavekeepExceptionPrefix(Exception __0)
        {
            try { GameBridge.SavekeepReported(__0); } catch (Exception) { }
        }

        // Thread "drainwake": the game's MakeUnitConscious must not loop for ever on permanent negative levels.
        static void DrainwakePrefix(UnitEntityData __0)
        {
            try { GameBridge.DrainwakeBefore(__0); } catch (Exception) { }
        }

        // Thread "obstacleguard": the game's TryConnectUnits must not throw on a unit a load already took down.
        static bool ObstacleguardPrefix(Kingmaker.View.UnitMovementAgentBase __0, Kingmaker.View.UnitMovementAgentBase __1)
        {
            try { return GameBridge.ObstacleguardBefore(__0, __1); } catch (Exception) { return true; }
        }

        // Thread "charlistguard": the game's party-list rebuild must not throw on a player or unit a load took down.
        static bool CharlistRebuildPrefix(Kingmaker.Player __instance)
        {
            try { return GameBridge.CharlistRebuildBefore(__instance); } catch (Exception) { return true; }
        }

        static void CharlistRebuildPostfix(Kingmaker.Player __instance)
        {
            try { GameBridge.CharlistRebuildAfter(__instance); } catch (Exception) { }
        }

        static bool CharlistAddPrefix(UnitEntityData __0)
        {
            try { return GameBridge.CharlistAddBefore(__0); } catch (Exception) { return true; }
        }

        static bool CharlistLootUpdatePrefix()
        {
            try { return GameBridge.CharlistLootUpdateBefore(); } catch (Exception) { return true; }
        }

        // Thread "scenesets": the loader asks one area scene's condition; the joined copy's answer becomes the host's.
        static void SceneEntryCheckPrefix()
        {
            try { GameBridge.ScenesetsCheckBefore(); } catch (Exception) { }
        }

        static void SceneEntryCheckPostfix(Kingmaker.Blueprints.Area.BlueprintAreaPart.AdditionalDynamicEntry __instance, ref bool __result)
        {
            try { GameBridge.ScenesetsCheckAfter(__instance != null && __instance.Scene != null ? __instance.Scene.SceneName : null, ref __result); } catch (Exception) { }
        }

        static void SceneReloadPrefix()
        {
            try { GameBridge.ScenesetsLocalReload(); } catch (Exception) { }
        }

        static void SceneDlcCheckPostfix(Kingmaker.Designers.EventConditionActionSystem.Conditions.IsDLCEnabled __instance, ref bool __result)
        {
            try { if (__instance != null) GameBridge.ScenesetsDlcAfter(__instance.DLC.ToString(), ref __result); } catch (Exception) { }
        }

        // Switch "dlgactor". Real parameter names: answer, manualSelection, forceManual. False returns the host's unit; any failure lets the game draw.
        static bool DlgactorSelectPrefix(Kingmaker.DialogSystem.CharacterSelection __instance, Kingmaker.DialogSystem.Blueprints.BlueprintAnswer answer, ref UnitEntityData __result)
        {
            try { return GameBridge.DlgactorBefore(__instance, answer, ref __result); } catch (Exception) { return true; }
        }

        static void DlgactorSelectPostfix(Kingmaker.DialogSystem.CharacterSelection __instance, UnitEntityData __result)
        {
            try { GameBridge.DlgactorAfter(__instance, __result); } catch (Exception) { }
        }

        // Switch "zonehost". Real parameter name on both: unit. False skips a joined copy's own enter or exit.
        static bool FlagIncrementPrefix(Kingmaker.Designers.EventConditionActionSystem.Actions.IncrementFlagValue __instance)
        {
            try { return Main.Bridge == null || Main.Bridge.FlagechoBefore(__instance); } catch (Exception) { return true; }
        }

        static bool ZoneAddPrefix(Kingmaker.View.MapObjects.SriptZones.ScriptZone __instance, UnitEntityData unit)
        {
            try { return GameBridge.ZoneBefore(__instance, unit, true); } catch (Exception) { return true; }
        }

        static bool ZoneRemovePrefix(Kingmaker.View.MapObjects.SriptZones.ScriptZone __instance, UnitEntityData unit)
        {
            try { return GameBridge.ZoneBefore(__instance, unit, false); } catch (Exception) { return true; }
        }

        static bool ZoneEnterActionsPrefix(Kingmaker.View.MapObjects.SriptZones.ScriptZone __instance, UnitEntityData triggeringUnit)   // the original's own parameter name (Harmony binds by name)
        {
            try { return GameBridge.ZoneActionsBefore(__instance, triggeringUnit, true); } catch (Exception) { return true; }
        }

        static bool ZoneExitActionsPrefix(Kingmaker.View.MapObjects.SriptZones.ScriptZone __instance, UnitEntityData triggeringUnit)   // the original's own parameter name (Harmony binds by name)
        {
            try { return GameBridge.ZoneActionsBefore(__instance, triggeringUnit, false); } catch (Exception) { return true; }
        }

        static void HealthtrigListPrefix(Kingmaker.ElementsSystem.ActionList __instance)
        {
            try { GameBridge.HealthtrigListRuns(__instance); } catch (Exception) { }
        }

        static void DispelPrefix(Kingmaker.RuleSystem.Rules.RuleDispelMagic __instance)
        {
            try { if (Main.Bridge != null) Main.Bridge.DispelBefore(__instance); } catch (Exception) { }
        }

        static void DispelPostfix(Kingmaker.RuleSystem.Rules.RuleDispelMagic __instance)
        {
            try { if (Main.Bridge != null) Main.Bridge.DispelAfter(__instance); } catch (Exception) { }
        }

        static bool DispelBuffRemovePrefix()
        {
            try { return Main.Bridge == null || Main.Bridge.DispelRemovalAllowed(); } catch (Exception) { return true; }
        }

        static bool DispelAreaEndPrefix()
        {
            try { return Main.Bridge == null || Main.Bridge.DispelRemovalAllowed(); } catch (Exception) { return true; }
        }

        static bool DispelSuccessPrefix(Kingmaker.RuleSystem.Rules.RuleDispelMagic __instance, ref bool __result)
        {
            try
            {
                bool? forced = Main.Bridge == null ? null : Main.Bridge.DispelReportedSuccess(__instance);
                if (forced == null) return true;
                __result = forced.Value;
                return false;
            }
            catch (Exception) { return true; }
        }

        static bool DialogcuePrefix(Kingmaker.DialogSystem.CueSelection __instance, ref Kingmaker.DialogSystem.Blueprints.BlueprintCueBase __result)
        {
            try { return Main.Bridge == null || Main.Bridge.DialogcueBefore(__instance, ref __result); } catch (Exception) { return true; }
        }

        static void DialogcuePostfix(Kingmaker.DialogSystem.CueSelection __instance, Kingmaker.DialogSystem.Blueprints.BlueprintCueBase __result)
        {
            try { if (Main.Bridge != null) Main.Bridge.DialogcueAfter(__instance, __result); } catch (Exception) { }
        }

        static void SrCheckPrefix(Kingmaker.RuleSystem.Rules.RuleSpellResistanceCheck __instance)
        {
            try { if (Main.Bridge != null) Main.Bridge.SrCheckBefore(__instance); } catch (Exception) { }
        }

        // Part "srwait": false skips the game's DoApplyEffect now (the effect waits for the host's spell resistance result
        // and GameBridge.SrWaitTick runs it again); never throws into the game.
        static bool SrWaitPrefix(Kingmaker.UnitLogic.Abilities.AbilityExecutionContext context, Kingmaker.Utility.TargetWrapper target, Kingmaker.UnitLogic.Abilities.Components.Base.AbilityApplyEffect applyEffect)
        {
            try { return !GameBridge.SrWaitHolds(context, target, applyEffect); } catch (Exception) { return true; }
        }

        static void SrCheckPostfix(Kingmaker.RuleSystem.Rules.RuleSpellResistanceCheck __instance)
        {
            try { if (Main.Bridge != null) Main.Bridge.SrCheckAfter(__instance); } catch (Exception) { }
        }

        // Part "areahost" (#368). Real parameter name: TryOvercomeSpellResistance(UnitEntityData unit). Harmony 2 runs this
        // postfix also after another prefix skipped the method; AreaSrAfter acts only on a pair it has not settled yet.
        static bool AreaSrPrefix(AreaEffectEntityData __instance, UnitEntityData unit, ref bool __result)
        {
            bool? host = null;
            try { if (Main.Bridge != null) host = Main.Bridge.AreaSrAnswer(__instance, unit); } catch (Exception) { }
            if (host == null) return true;
            __result = host.Value;
            return false;
        }

        static void AreaSrPostfix(AreaEffectEntityData __instance, UnitEntityData unit, bool __result)
        {
            try { if (Main.Bridge != null) Main.Bridge.AreaSrAfter(__instance, unit, __result); } catch (Exception) { }
        }

        // Issue #374. Real parameter names: HandleImportFromDLC(DlcType dlc, ...); DoImport(SaveInfo save); CancelImport().
        static bool DlcOfferPrefix(Kingmaker.Blueprints.Root.DlcType dlc)
        {
            try { return Main.Bridge == null || Main.Bridge.DlcimportAllow(Dlcimport.Step.Offer, dlc.ToString()); } catch (Exception) { return true; }
        }

        static bool DlcDoImportPrefix(Kingmaker.Blueprints.Root.DlcRoot.DlcImportSettings __instance)
        {
            try { return Main.Bridge == null || Main.Bridge.DlcimportAllow(Dlcimport.Step.Import, __instance != null ? __instance.Dlc.ToString() : ""); } catch (Exception) { return true; }
        }

        static bool DlcCancelImportPrefix(Kingmaker.Blueprints.Root.DlcRoot.DlcImportSettings __instance)
        {
            try { return Main.Bridge == null || Main.Bridge.DlcimportAllow(Dlcimport.Step.Decline, __instance != null ? __instance.Dlc.ToString() : ""); } catch (Exception) { return true; }
        }

        // Part "areafollow" (#368). Real parameter name: ShouldUnitBeInside(UnitEntityData unit).
        static void AreaInsidePostfix(AreaEffectEntityData __instance, UnitEntityData unit, ref bool __result)
        {
            try { if (Main.Bridge != null) __result = Main.Bridge.AreaInside(__instance, unit, __result); } catch (Exception) { }
        }

        // Thread "fizzle" (#324 item 3). Real parameter name: MakeConcentrationCheck(RuleDealDamage damage).
        static bool FizzleCheckPrefix()
        {
            try { return GameBridge.FizzleAllowOwnCheck(); } catch (Exception) { return true; }
        }

        static bool FizzleDifficultPrefix()
        {
            try { return GameBridge.FizzleAllowOwnCheck(); } catch (Exception) { return true; }
        }

        // Issue #351. The SaveInfo parameter is __0: its real name is not known.
        static bool CloudRegisterPrefix(Kingmaker.EntitySystem.Persistence.SaveInfo __0)
        {
            try { return Main.Bridge == null || !Main.Bridge.CloudskipSkip("upload", __0); } catch (Exception) { return true; }
        }

        static bool CloudDeletePrefix(Kingmaker.EntitySystem.Persistence.SaveInfo __0)
        {
            try { return Main.Bridge == null || !Main.Bridge.CloudskipSkip("delete", __0); } catch (Exception) { return true; }
        }

        static bool CloudPullPrefix()
        {
            try { return Main.Bridge == null || !Main.Bridge.CloudskipSkipPull(); } catch (Exception) { return true; }
        }

        // Thread "reward" (switch "rewardhost"): mark the outermost action list; the bridge measures the party's belongings around it.
        static void RewardListPrefix()
        {
            try { GameBridge.RewardScopeEnter(); } catch (Exception) { }
        }

        static void RewardListPostfix()
        {
            try { GameBridge.RewardScopeExit(); } catch (Exception) { }
        }

        // Blueprint scan 2026-12-08 (switch "d20chance"). ModifyD20.OnEventAboutToTrigger(RuleRollD20 evt), public override.
        static bool D20ChancePrefix(Kingmaker.Designers.Mechanics.Facts.ModifyD20 __instance, Kingmaker.RuleSystem.Rules.RuleRollD20 evt, out GameBridge.D20State __state)
        {
            __state = null;
            try { return Main.Bridge == null || Main.Bridge.D20Before(__instance, evt, out __state); }
            catch (Exception) { return true; }
        }

        static void D20ChancePostfix(Kingmaker.Designers.Mechanics.Facts.ModifyD20 __instance, Kingmaker.RuleSystem.Rules.RuleRollD20 evt, GameBridge.D20State __state)
        {
            try { if (Main.Bridge != null) Main.Bridge.D20After(__instance, evt, __state); } catch (Exception) { }
        }

        // Switch "packdeath" (src/Packdeath.cs). Real parameter name: HandleUnitBecameFinallyDead(UnitEntityData unit); the
        // declaring class is internal, so __instance is its public base UnitPart.
        static bool PackdeathPrefix(Kingmaker.UnitLogic.UnitPart __instance, UnitEntityData unit, out int __state)
        {
            __state = -1;
            try { return GameBridge.PackdeathBegin(__instance, unit, out __state); } catch (Exception) { return true; }
        }

        static void PackdeathPostfix(Kingmaker.UnitLogic.UnitPart __instance, UnitEntityData unit, int __state)
        {
            try { GameBridge.PackdeathEnd(__instance, unit, __state); } catch (Exception) { }
        }

        // Thread "pit" (#262). Real parameter names: TickOnUnit(UnitEntityData unit); ReflexCheck / TryClimbOut(UnitPartInPit unitInPit).
        static bool PitTickPrefix(UnitEntityData unit, out object __state)
        {
            __state = null;
            try { return Main.Bridge == null || Main.Bridge.PitBeforeTick(unit, out __state); }
            catch (Exception) { return true; }
        }

        // Runs whether or not the original ran; the host sends, a joined copy that rolled its own keeps its result (#433).
        static void PitTickPostfix(UnitEntityData unit, object __state)
        {
            if (__state != null && Main.Bridge != null) Main.Bridge.PitAfterTick(unit, __state);
        }

        static bool PitReflexPrefix(Kingmaker.UnitLogic.Parts.UnitPartInPit unitInPit, ref bool __result)
        {
            bool? host = null;
            try { if (Main.Bridge != null) host = Main.Bridge.PitAnswer(unitInPit, Pitwire.Evade); } catch (Exception) { }
            if (host == null) return true;
            __result = host.Value;
            return false;
        }

        static bool PitClimbPrefix(Kingmaker.UnitLogic.Parts.UnitPartInPit unitInPit, ref bool __result)
        {
            bool? host = null;
            try { if (Main.Bridge != null) host = Main.Bridge.PitAnswer(unitInPit, Pitwire.Climb); } catch (Exception) { }
            if (host == null) return true;
            __result = host.Value;
            return false;
        }

        // Thread "hostlist" (#388, switch "hostlists"): host postfixes, each does nothing with the switch off or on a joined copy.
        static void HostlistSkillCheckPostfix(Kingmaker.View.MapObjects.InteractionSkillCheck __instance)
        {
            try { if (Main.Bridge != null) Main.Bridge.HostlistAfterSkillCheck(__instance); } catch (Exception) { }
        }

        static void HostlistTrapPostfix(TrapObjectView __instance)
        {
            try { if (Main.Bridge != null) Main.Bridge.HostlistAfterTrap(__instance); } catch (Exception) { }
        }

        static void HostlistDisarmPrefix(TrapObjectView __instance, out bool __state)
        {
            __state = false;
            try { __state = __instance != null && __instance.TrapActive; } catch (Exception) { }
        }

        static void HostlistDisarmPostfix(TrapObjectView __instance, bool __state)
        {
            try { if (Main.Bridge != null) Main.Bridge.HostlistAfterDisarm(__instance, __state); } catch (Exception) { }
        }

        // Thread "scriptroll" (#376, #387, #370; switch "scriptrolls"). Each does nothing with the switch off.
        static void ScriptCheckPrefix(Kingmaker.Designers.EventConditionActionSystem.Actions.RollSkillCheck __instance)
        {
            try { if (Main.Bridge != null) Main.Bridge.ScriptCheckBegin(__instance, Scriptroll.Check); } catch (Exception) { }
        }

        static void ScriptPartyActionPrefix(Kingmaker.Designers.EventConditionActionSystem.Actions.RollPartySkillCheck __instance)
        {
            try { if (Main.Bridge != null) Main.Bridge.ScriptCheckBegin(__instance, Scriptroll.Party); } catch (Exception) { }
        }

        static void ScriptCheckPostfix()
        {
            try { if (Main.Bridge != null) Main.Bridge.ScriptCheckEnd(); } catch (Exception) { }
        }

        static void ScriptPartyRulePrefix(Kingmaker.RuleSystem.Rules.RulePartySkillCheck __instance)
        {
            try { if (Main.Bridge != null) Main.Bridge.ScriptBeforePartyCheck(__instance); } catch (Exception) { }
        }

        static void ScriptPartyRulePostfix(Kingmaker.RuleSystem.Rules.RulePartySkillCheck __instance)
        {
            try { if (Main.Bridge != null) Main.Bridge.ScriptAfterPartyCheck(__instance); } catch (Exception) { }
        }

        static bool TriggerHoldPrefix(Kingmaker.Designers.EventConditionActionSystem.Events.ActivateTrigger __instance)
        {
            try { return Main.Bridge == null || Main.Bridge.OnActivateTrigger(__instance); }
            catch (Exception ex) { if (Main.Bridge != null) Main.Bridge.Log("Co-op: holding an area script failed: " + ex.Message); return true; }
        }

        static bool ScriptRandomPrefix(Kingmaker.Designers.EventConditionActionSystem.Actions.RandomAction __instance)
        {
            bool ran = false;
            try { return Main.Bridge == null || Main.Bridge.ScriptRandomAction(__instance, out ran); }
            catch (Exception ex) { if (Main.Bridge != null) Main.Bridge.Log("Co-op: scripted rolls: random branch failed: " + ex.Message); return !ran; }
        }

        // Scripted rolls in area rounds (src/Arearound.cs). Real parameter names: HandleRound(MechanicsContext context,
        // AreaEffectEntityData areaEffect). The postfix pops what the prefix pushed; a round that threw leaves an entry the
        // next push drops (another frame).
        static void ArearoundRoundPrefix(AreaEffectEntityData areaEffect)
        {
            try { if (Main.Bridge != null) Main.Bridge.ArearoundRoundBegin(areaEffect); } catch (Exception) { }
        }

        static void ArearoundRoundPostfix()
        {
            try { if (Main.Bridge != null) Main.Bridge.ArearoundRoundEnd(); } catch (Exception) { }
        }

        static bool ScriptPartyUnitPrefix(Kingmaker.Designers.EventConditionActionSystem.Evaluators.RandomPartyUnit __instance, ref UnitEntityData __result, out bool __state)
        {
            __state = false;
            try
            {
                UnitEntityData host = Main.Bridge != null ? Main.Bridge.ScriptPartyUnitBefore(__instance) : null;
                if (host == null) return true;
                __result = host; __state = true;
                return false;
            }
            catch (Exception) { return true; }
        }

        static void ScriptPartyUnitPostfix(Kingmaker.Designers.EventConditionActionSystem.Evaluators.RandomPartyUnit __instance, UnitEntityData __result, bool __state)
        {
            if (__state) return;   // the host's pick was used
            try { if (Main.Bridge != null) Main.Bridge.ScriptPartyUnitAfter(__instance, __result); } catch (Exception) { }
        }

        // Step 3 of #41 (switch "clogquiet"). Display handlers only: holding one back changes no rule. Another mod's
        // postfix on them still runs (Harmony 2), which is harmless here.
        static bool ClogLogAttackPrefix()
        {
            try { return !GameBridge.ClogHidesLocal(true); } catch (Exception) { return true; }
        }

        // The event reaches every unit's text holder that is subscribed to it; only the target's shows a text, so only that one is counted.
        static bool ClogTextAttackPrefix(Kingmaker.UI.CombatText.CombatTextManager __instance, Kingmaker.RuleSystem.Rules.RuleAttackRoll rollAttackHit)
        {
            try
            {
                if (__instance == null || rollAttackHit == null || rollAttackHit.Target != __instance.GetSubscribingUnit()) return true;
                return !GameBridge.ClogHidesLocal(false);
            }
            catch (Exception) { return true; }
        }

        static bool ClogTextSavePrefix(Kingmaker.UI.CombatText.CombatTextManager __instance, Kingmaker.RuleSystem.Rules.RuleSavingThrow evt)
        {
            try
            {
                if (__instance == null || evt == null) return true;
                return !GameBridge.ClogHidesLocal(false);
            }
            catch (Exception) { return true; }
        }
#endif

#if !COOP_STUBS
        // Thread "scriptunits" (#389): GameAction.RunAction() overrides of the script actions that make units. Never block.
        static void ScriptunitsPrefix(Kingmaker.ElementsSystem.GameAction __instance)
        {
            try { Main.Bridge.ScriptunitsBefore(__instance); } catch (Exception ex) { Main.Bridge.Log("Co-op: units-from-scripts hook failed (before): " + ex.Message); }
        }

        static void ScriptunitsPostfix(Kingmaker.ElementsSystem.GameAction __instance)
        {
            try { Main.Bridge.ScriptunitsAfter(__instance); } catch (Exception ex) { Main.Bridge.Log("Co-op: units-from-scripts hook failed (after): " + ex.Message); }
        }
#endif

#if !COOP_STUBS
        // Thread "scripttravel" (#371): GameAction.RunAction() overrides of the story actions that change area. False skips
        // the action on a joined copy (switch on, another area); any failure lets it run.
        static bool ScripttravelPrefix(Kingmaker.ElementsSystem.GameAction __instance)
        {
            try { return Main.Bridge.ScripttravelAllow(__instance); }
            catch (Exception ex) { Main.Bridge.Log("Co-op: story-travel hook failed (the area change runs here): " + ex.Message); return true; }
        }

        // Real parameter names: private Game.LoadArea(BlueprintArea area, BlueprintAreaEnterPoint enterPoint,
        // AutoSaveMode autoSaveMode, bool forceUnload, SaveInfo saveInfo). Never blocks the call.
        static void TravelsaveLoadAreaPrefix(Kingmaker.Blueprints.Area.BlueprintArea area, Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint enterPoint, Kingmaker.EntitySystem.Persistence.SaveInfo saveInfo)
        {
            try { Main.Bridge.TravelsaveOnLoadArea(area, enterPoint, saveInfo, Main.Bridge.Session); } catch (Exception ex) { Main.Bridge.Log("Co-op: travel-save hook failed (area change begins): " + ex.Message); }
        }

        // #377: SelectionManagerBase.Stop() / .Hold(). False when the mod did the work itself (or refused it for another
        // player's character); true (the game's own) when the switch is off, outside a session or in turn-based combat.
        static bool StopholdStopPrefix(SelectionManagerBase __instance)
        {
            try { return Main.Bridge.StopholdOnSelection(__instance, false); } catch (Exception ex) { Main.Bridge.Log("Co-op: Stop hook failed: " + ex.Message); return true; }
        }

        static bool StopholdHoldPrefix(SelectionManagerBase __instance)
        {
            try { return Main.Bridge.StopholdOnSelection(__instance, true); } catch (Exception ex) { Main.Bridge.Log("Co-op: Hold hook failed: " + ex.Message); return true; }
        }

        // Game.AreaLoadingComplete() (private, no parameters; returns the last step of the loading process). Never blocks the call.
        static void TravelsaveAreaCompletePrefix()
        {
            try { Main.Bridge.TravelsaveOnAreaComplete(); } catch (Exception ex) { Main.Bridge.Log("Co-op: travel-save hook failed (last step): " + ex.Message); }
        }

        // #373: real parameter name Game.SaveGame(SaveInfo saveInfo, Action callback). False skips an autosave on a joined
        // copy, as the game itself returns for an autosave when its autosave setting is off (no callback either way).
        static bool OwnsaveSaveGamePrefix(Kingmaker.EntitySystem.Persistence.SaveInfo saveInfo)
        {
            try { return Main.Bridge.OwnsaveAllowSave(saveInfo); } catch (Exception ex) { Main.Bridge.Log("Co-op: autosave hook failed: " + ex.Message); return true; }
        }

        // #373: real parameter name autoSaveMode of the private Game.LoadArea (see TravelsaveLoadAreaPrefix). Never blocks the call.
        static void OwnsaveLoadAreaPrefix(ref Kingmaker.EntitySystem.Persistence.AutoSaveMode autoSaveMode)
        {
            try { Main.Bridge.OwnsaveAreaMode(ref autoSaveMode); } catch (Exception ex) { Main.Bridge.Log("Co-op: area-change autosave hook failed: " + ex.Message); }
        }
#endif

        // Real parameter name: Game.LoadGame(SaveInfo saveInfo).
        static void LeaveLoadGamePrefix(Kingmaker.EntitySystem.Persistence.SaveInfo saveInfo)
        {
            try { GameBridge.OnLoadGame(saveInfo); } catch (Exception ex) { Main.Bridge.Log("Loaded-save hook failed: " + ex); }
        }
    }
}
