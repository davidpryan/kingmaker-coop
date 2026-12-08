using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "packdeath" part (Beneath the Stolen Lands; rule in src/Packdeath.cs, research in
    // docs/research/dungeon-dlc-systems.md sections 2 and 4).
    //
    // Hook (Main.InstallPackdeathHooks): Kingmaker.Dungeon.Units.UnitPartEndlessDungeon.HandleUnitBecameFinallyDead(
    // UnitEntityData) (public, on an internal class: found by name). The prefix skips it on a joined copy for the part's
    // own unit; on the host it counts the area's map objects, and the postfix asks for a save for everyone when the call
    // spawned one or added a vendor slot. Nothing else hooks this method.
    //
    // Game members used (2.1.7b, read with Cecil; nothing here has run in the game): UnitPart.Owner (UnitDescriptor),
    // UnitDescriptor.Unit; UnitPartEndlessDungeon's public fields ExtendVendorTableOnDeath and OpenPortalOnDeath (bool,
    // [Json]) by reflection; Game.State.MapObjects; PlayerDungeonState.Boon, AvailableBoons, m_IsBoonApplied (private,
    // reflection), Stage, StageArea, PreviousGameStage, DelveNumber, AdditionalMainVendorItemsCount,
    // AdditionalDivineVendorItemsCount; Player.ExperienceRatePercent (int, [Json]).
    //
    // Bot: "packdeath-stats" (any copy): skipped/ran/saves-asked. "dungeon-state" (any copy, read-only): the party's
    // dungeon state, for expect-same. "dungeon-kill-pack <member>" (host): kills every living unit of the dungeon pack
    // nearest to that member with the game's own kill, so the pack's death runs as in a fight.
    public partial class GameBridge
    {
        static int _packdeathSkipped, _packdeathRan, _packdeathSaves;

        /// <summary>The internal UnitPartEndlessDungeon type, or null when the game has none (no DLC code).</summary>
        internal static Type PackdeathPartType
        {
            get { return FindGameType("Kingmaker.Dungeon.Units.UnitPartEndlessDungeon"); }
        }

        static Type FindGameType(string name)
        {
#if !COOP_STUBS
            return typeof(Kingmaker.Game).Assembly.GetType(name, false);
#else
            return null;
#endif
        }

        static bool PackdeathFlag(object part, string field)
        {
            if (part == null) return false;
            try
            {
                FieldInfo f = part.GetType().GetField(field, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                return f != null && f.FieldType == typeof(bool) && (bool)f.GetValue(part);
            }
            catch (Exception) { return false; }
        }

#if !COOP_STUBS
        /// <summary>Prefix: false when this copy leaves the death to the host. <paramref name="before"/>: the host's count of
        /// map objects before the call, -1 when the postfix has nothing to do.</summary>
        public static bool PackdeathBegin(UnitPart part, UnitEntityData dead, out int before)
        {
            before = -1;
            GameBridge bridge = Main.Bridge;
            if (bridge == null || part == null || part.Owner == null) return true;
            bool own = dead != null && part.Owner.Unit == dead;
            bool on = FeatureSwitches.On(FeatureSwitches.PackDeath);
            Packdeath.Decision d = Packdeath.Decide(Main.HostDecidesOutcomes, own, on);
            if (d == Packdeath.Decision.Skip)
            {
                _packdeathSkipped++;
                bridge.Log(Packdeath.SkipLine(dead.CharacterName, PackdeathFlag(part, "ExtendVendorTableOnDeath"), PackdeathFlag(part, "OpenPortalOnDeath")));
                return false;
            }
            if (!own) return true;
            _packdeathRan++;
            Session s = bridge.Session;
            if (on && s != null && s.Mode == SessionMode.Host) before = PackdeathObjectCount();
            return true;
        }

        /// <summary>Postfix on the host: asks for a save for everyone when the death made something they must share.</summary>
        public static void PackdeathEnd(UnitPart part, UnitEntityData dead, int before)
        {
            if (before < 0) return;
            GameBridge bridge = Main.Bridge;
            Session s = bridge != null ? bridge.Session : null;
            if (s == null || s.Mode != SessionMode.Host) return;
            string why = Packdeath.SaveReason(FeatureSwitches.On(FeatureSwitches.PackDeath), true, before, PackdeathObjectCount(),
                PackdeathFlag(part, "ExtendVendorTableOnDeath"), dead != null ? dead.CharacterName : null);
            if (why == null) return;
            _packdeathSaves++;
            bridge.Log("Co-op: " + why + "; the others get it with the host's save after the fight");
            s.RequestHandoff(why);
        }

        /// <summary>State check (fourth review pass O2): the dungeon state a pack death changes, compared on every copy.</summary>
        void PackdeathDigest(Dictionary<string, string> d)
        {
            Game game = Game.Instance;
            var state = game != null && game.Player != null ? game.Player.DungeonState : null;
            if (state == null) return;
            string v = Packdeath.DungeonValue(state.Stage, state.DelveNumber, state.Boon != null ? state.Boon.AssetGuid : "", state.AdditionalMainVendorItemsCount, state.AdditionalDivineVendorItemsCount);
            if (v != null) d[Packdeath.DungeonKey] = v;
        }

        static int PackdeathObjectCount()
        {
            Game game = Game.Instance;
            if (game == null || game.State == null) return 0;
            int n = 0;
            foreach (MapObjectEntityData d in game.State.MapObjects) if (d != null) n++;
            return n;
        }

        string PackdeathBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "packdeath-stats") return "ok: " + Packdeath.Stats(_packdeathSkipped, _packdeathRan, _packdeathSaves) + " switch " + (FeatureSwitches.On(FeatureSwitches.PackDeath) ? "on" : "off");
            if (w[0] == "dungeon-state") return DungeonStateLine();
            if (w[0] != "dungeon-kill-pack") return null;
            if (session != null && session.Mode == SessionMode.Client) return "fail: dungeon-kill-pack is for the host (a joined copy's kills are the host's)";
            Game game = Game.Instance;
            if (!InGame || game == null || game.Player == null) return "fail: not in a game";
            if (!(game.CurrentlyLoadedArea is Kingmaker.Dungeon.Blueprints.BlueprintDungeonArea)) return "skip: not in a Beneath the Stolen Lands stage";
            Type partType = PackdeathPartType;
            if (partType == null) return "skip: this game has no UnitPartEndlessDungeon";
            if (w.Length < 2) return "fail: dungeon-kill-pack <party member>";
            UnitEntityData member = BotUnit(w[1]);
            if (member == null) return "fail: no party member " + w[1];
            MethodInfo get = typeof(UnitDescriptor).GetMethod("Get", Type.EmptyTypes);
            MethodInfo getPart = get != null && get.IsGenericMethodDefinition ? get.MakeGenericMethod(partType) : null;
            if (getPart == null) return "fail: UnitDescriptor.Get<T>() not found";
            UnitEntityData nearest = null; float best = float.MaxValue;
            foreach (UnitEntityData u in game.State.Units)
            {
                if (u == null || !u.IsInGame || u.Descriptor.State.IsDead || !member.IsEnemy(u)) continue;
                object p = null;
                try { p = getPart.Invoke(u.Descriptor, null); } catch (Exception) { }
                if (p == null) continue;
                float dist = (u.Position - member.Position).magnitude;
                if (dist < best) { best = dist; nearest = u; }
            }
            if (nearest == null) return "skip: no living dungeon pack unit in this stage";
            var pack = new List<UnitEntityData>();
            if (nearest.Group != null) foreach (UnitEntityData u in nearest.Group) if (u != null && !u.Descriptor.State.IsDead) pack.Add(u);
            if (!pack.Contains(nearest)) pack.Add(nearest);
            object nearPart = null;
            try { nearPart = getPart.Invoke(nearest.Descriptor, null); } catch (Exception) { }
            foreach (UnitEntityData u in pack)
            {
                Kingmaker.Designers.GameHelper.KillUnit(u, member, false);
                if (u.IsSleeping) u.AwakeTimer = Math.Max(u.AwakeTimer, 2f);
            }
            return "ok: " + pack.Count + " unit(s) of the pack of " + nearest.CharacterName + " (" + best.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " m) marked to die"
                + (PackdeathFlag(nearPart, "ExtendVendorTableOnDeath") ? ", vendor slot" : "") + (PackdeathFlag(nearPart, "OpenPortalOnDeath") ? ", portal" : "")
                + (game.IsPaused ? " (game is paused: nothing happens until it is unpaused)" : "");
        }

        /// <summary>"dungeon-state": the party's PlayerDungeonState, one "key value" pair per field, for expect-same.</summary>
        string DungeonStateLine()
        {
            Game game = Game.Instance;
            if (!InGame || game == null || game.Player == null) return "fail: not in a game";
            var st = game.Player.DungeonState;
            if (st == null) return "skip: no dungeon state";
            object applied = null;
            try { FieldInfo f = st.GetType().GetField("m_IsBoonApplied", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public); applied = f != null ? f.GetValue(st) : null; } catch (Exception) { }
            var offered = new List<string>();
            if (st.AvailableBoons != null) foreach (var b in st.AvailableBoons) if (b != null) offered.Add(b.name);   // no lambda: coretypes
            offered.Sort(StringComparer.Ordinal);
            string offer = string.Join(",", offered.ToArray());
            var kv = new List<string>
            {
                "stage " + st.Stage,
                "prevstage " + st.PreviousGameStage,
                "stagearea " + (st.StageArea != null ? st.StageArea.name : "none"),
                "delve " + st.DelveNumber,
                "boon " + (st.Boon != null ? st.Boon.name : "none"),
                "boonapplied " + (applied != null ? applied.ToString().ToLowerInvariant() : "?"),
                "offer " + (offer.Length > 0 ? offer : "none"),
                "vendormain " + st.AdditionalMainVendorItemsCount,
                "vendordivine " + st.AdditionalDivineVendorItemsCount,
                "xprate " + game.Player.ExperienceRatePercent,
            };
            return "ok: " + string.Join(" ", kv.ToArray()) + "; packdeath " + Packdeath.Stats(_packdeathSkipped, _packdeathRan, _packdeathSaves);
        }
#else
        string PackdeathBotAction(string[] w, Session session) { return null; }
#endif
    }
}
