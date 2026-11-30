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
    // Issue #5 ("coretypes"): delegate targets for lambdas whose delegate type names a feature-only game type.
    // mcs stores every lambda or method group that captures nothing in a static field of the class that writes it
    // (<>f__am$cacheN, <>f__mg$cacheN). Mono resolves the type of every field when the class first loads, so one
    // such field naming a game type that a game build lacks makes all of GameBridge fail to load (the whole mod).
    // An explicit `new Func<...>(Method)` makes no cache field: a missing type then fails only the method that uses
    // it, when it runs, inside its feature's try/catch. tools/coretypes/run.sh lists what is left (core types only).
    public partial class GameBridge
    {
        static bool CtFlagNotNull(KeyValuePair<BlueprintUnlockableFlag, int> kv) { return kv.Key != null; }                        // state check (also in the stand-in build)
        static string CtFlagPrint(KeyValuePair<BlueprintUnlockableFlag, int> kv) { return kv.Key.AssetGuid + "=" + kv.Value; }   // state check (core; also in the stand-in build)
#if !COOP_STUBS
        static string CtDlcName(DlcType d) { return d.ToString(); }                                                  // Dlcsave
        static string CtEnchantGuid(Kingmaker.Blueprints.Items.Ecnchantments.ItemEnchantment e) { return e.Blueprint.AssetGuid; }   // Itemstate
        static void CtKingdomTimeChanged(Kingmaker.Kingdom.IKingdomTimeChanged h) { h.OnTimeChanged(true); }          // Kingdom
        static string CtBuildingPrint(Kingmaker.Kingdom.Settlements.SettlementBuilding b) { return GuidOf(b.Blueprint) + (b.IsFinished ? "" : "*"); }   // Kingdom
        static string CtBagKey(KeyValuePair<string, DroppedLoot> b) { return b.Key; }                                // Lootwin (bot)
        static bool CtPartNotNull(Kingmaker.Blueprints.Area.BlueprintAreaPart p) { return p != null; }                // Parts (bot)
        static string CtPartName(Kingmaker.Blueprints.Area.BlueprintAreaPart p) { return p.name; }                   // Parts (bot)
        static string CtEnterPointPrint(Kingmaker.View.AreaEnterPoint p) { return p.Blueprint.name + "(" + PartName(PartAt(p.transform.position)) + ")"; }   // Parts (bot)
        static string CtEnterPointGuid(Kingmaker.View.AreaEnterPoint p) { return p.Blueprint.AssetGuid; }           // Soak (bot)
        static bool CtObjectiveChanged(ObjectiveWant w) { return (int)w.Objective.State != w.State; }                // Repair
        static int CtObjectiveOrder(Kingmaker.AreaLogic.QuestSystem.QuestObjective o) { return o.Order; }           // Repair
        static bool CtProjectileDone(Kingmaker.Controllers.Projectiles.Projectile x) { return x == null || x.IsHit || x.Destroyed; }   // Traps
        static string CtLocationName(Kingmaker.Globalmap.State.LocationData l) { return l.Blueprint.name; }         // bot
        static bool CtLocationNotNull(Kingmaker.Globalmap.Blueprints.BlueprintLocation k) { return k != null; }     // bot
        static string CtLocationBpName(Kingmaker.Globalmap.Blueprints.BlueprintLocation k) { return k.name; }       // bot
        static bool CtSelectionOpen(Kingmaker.UnitLogic.Class.LevelUp.FeatureSelectionState s) { return !s.Selected; }   // bot
#endif
    }
}
