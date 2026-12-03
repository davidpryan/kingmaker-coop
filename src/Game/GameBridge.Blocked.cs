using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
#if !COOP_STUBS
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.Class.LevelUp;
#endif
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using UnityModManagerNet;
#if !COOP_STUBS
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Controllers.Rest;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif


namespace KingmakerCoop
{
    // Part of GameBridge: the "blocked" part (issues #19 and #33). UMM 0.33.3's Harmony12 is a wrapper over Harmony 2.0.1:
    // when one prefix returns false the original is skipped, but every other prefix and postfix on it still runs. So a
    // patch that shares an original with a blocking prefix must ask whether this call was blocked before it acts.
    // Two ways, both independent of the order Harmony runs the prefixes in:
    // - the blocking prefix's verdict is a side-effect-free test (outcomes, summons): the other patch asks the same test;
    // - the verdict has side effects (a blocked load asks the host for a resync): the blocking prefix notes the call here
    //   (NoteBlocked), and the other patches ask WasBlocked as well as the side-effect-free part of the test.
    public partial class GameBridge
    {
        static object _blockedCall;
        static int _blockedFrame = -1;

        /// <summary>A blocking prefix returned false for this call (an argument or instance that names the call).</summary>
        public static void NoteBlocked(object call)
        {
            if (call == null) return;
            _blockedCall = call; _blockedFrame = Time.frameCount;
        }

        /// <summary>True when a blocking prefix noted this same call (same object, same frame).</summary>
        public static bool WasBlocked(object call)
        {
            return call != null && ReferenceEquals(call, _blockedCall) && _blockedFrame == Time.frameCount;
        }

        /// <summary>Set by Main: OutcomePrefix is on RuleDealDamage.OnTrigger / RuleHealDamage.OnTrigger, SpawnMonsterPrefix on
        /// ContextActionSpawnMonster.RunAction. A hook that is not installed blocks nothing.</summary>
        public static bool OutcomeDamageHooked, OutcomeHealHooked, SpawnMonsterHooked;
        /// <summary>Set by Main: PlayersLoadPrefix is on Game.LoadGame (without it no load is blocked).</summary>
        public static bool PlayersLoadHooked;

        /// <summary>
        /// For the other prefixes on Game.LoadGame (soak, loaded save): true when PlayersLoadPrefix blocks or blocked this
        /// load (#19). Before PlayersLoadPrefix has run, its side-effect-free test gives the same verdict; after, its note.
        /// </summary>
        public static bool LoadBlockedHere(SaveInfo saveInfo)
        {
            bool blocked = WasBlocked(saveInfo);
#if !COOP_STUBS
            try { if (!blocked && PlayersLoadHooked && Main.Bridge != null) blocked = Main.Bridge.ClientOwnLoadBlocked(); } catch (Exception) { }
#endif
            return blocked;
        }

        /// <summary>Called by the soak and loaded-save prefixes when they skip a blocked load: one log line per kind.</summary>
        public static void BlockedLoadNotRecorded(string what)
        {
            if (Main.Bridge != null) Main.Bridge.Once("blocked-load-" + what, "Co-op: a blocked load is not recorded as the " + what + " (the save in play is unchanged; said once)");
        }

#if !COOP_STUBS
        /// <summary>True when ContextActionSpawnMonster.RunAction is skipped here (AllowSpawnMonster returns false): the same test, no side effects.</summary>
        public bool SpawnLeftToHost()
        {
            return SpawnMonsterHooked && !SpawningForHost && Session != null && Session.HostDecidesOutcomes;
        }

        /// <summary>True when OutcomePrefix skips this rule's OnTrigger here (a joined client leaves damage and healing to the host).</summary>
        public static bool OutcomeLeftToHost(Kingmaker.RuleSystem.RulebookEvent rule)
        {
            if (rule == null || !Main.HostDecidesOutcomes) return false;
            if (AbilLeftToHost(rule)) return true;   // thread "abil" (#219): AbilOutcomePrefix skips ability damage and its healing
            if (rule is Kingmaker.RuleSystem.Rules.Damage.RuleDealDamage) return OutcomeDamageHooked;
            if (rule is Kingmaker.RuleSystem.Rules.Damage.RuleHealDamage) return OutcomeHealHooked;
            if (rule is Kingmaker.RuleSystem.Rules.RuleCombatManeuver) return ProneManeuverHooked && ProneLeftToHost();   // #266: ProneManeuverPrefix
            return false;
        }

        /// <summary>True when this scripted action's own run is skipped here by the mod (summons on a joined client; with
        /// "scripttravel", a story script's change to another area).</summary>
        bool ActionLeftToHost(Kingmaker.ElementsSystem.GameAction act)
        {
            if (act is Kingmaker.UnitLogic.Mechanics.Actions.ContextActionKnockdownTarget) return ProneKnockdownHooked && ProneLeftToHost();   // #266: ProneKnockdownPrefix
            if (act is Kingmaker.UnitLogic.Mechanics.Actions.ContextActionKillTarget) return KillhostHooked && KillhostLeftToHost(act, false);   // #367: KillhostPrefix
            var apply = act as Kingmaker.UnitLogic.Mechanics.Actions.ContextActionApplyBuff;   // #366: SavebuffApplyPrefix
            if (apply != null) return SavebuffApplyHooked && SavebuffLeftToHost(apply, apply.ToCaster, false, false);
            var remove = act as Kingmaker.UnitLogic.Mechanics.Actions.ContextActionRemoveBuff;   // #366: SavebuffRemovePrefix
            if (remove != null) return SavebuffRemoveHooked && SavebuffLeftToHost(remove, remove.ToCaster, true, false);
            if (ScripttravelLeftToHost(act)) return true;   // #371: ScripttravelPrefix
            return act is Kingmaker.UnitLogic.Mechanics.Actions.ContextActionSpawnMonster && SpawnLeftToHost();
        }
#endif
    }
}
