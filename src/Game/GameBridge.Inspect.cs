using System;
using System.Collections.Generic;
using KingmakerCoop.Net;
using UnityEngine;
#if !COOP_STUBS
using System.Globalization;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Inspect;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "inspect" part (issue #384, switch "inspecthost", both copies). The rule and the wire
    // format are Inspectwire in src/Inspectwire.cs (game-free).
    //
    // InspectUnitsController.Tick calls InspectUnitsManager.TryMakeKnowledgeCheck(unit) for each newly revealed unit
    // (DescriptionBuilder.UnitInspect calls it too): a RuleSkillCheck on the unit type's KnowledgeStat for each conscious
    // party member, rolled with this copy's own dice, and UnitInfo.SetCheck(roll, member), which keeps the highest value
    // (m_CheckValue) and unlocks parts up to KnownPartsCount. Player.InspectUnitsManager and its m_UnitInfos are saved.
    // So each copy knew different things about the same enemy, the joined copy's combat log showed a Knowledge roll the
    // host never made, and the host's save replaced the joined copy's table at each hand-off.
    // Here, with the switch on on both copies:
    //   host:   once a second, the blueprints whose check value rose (UnitInfo.DC + UnitInfo.SuccessMargin, both public:
    //           SuccessMargin is m_CheckValue - DC) go out on topic "inspect.known"; all of them again when a player joins;
    //           an empty message every 30 s;
    //   client: once the host has sent, InspectPrefix (src/Main.cs) skips TryMakeKnowledgeCheck here, and each value
    //           from the host that is higher than this copy's is written with UnitInfo.SetCheck(value, null) (a new
    //           UnitInfo(blueprint) is added to m_UnitInfos first when this copy has none for it).
    // Not covered: UnitPartInspectedBuffs.MakeCheck (the check that shows an enemy's buffs, kept per unit and caster) is
    // still rolled on each copy.
    //
    // Bot action: inspect-info   "ok: table <hash> entries <n>; ..." over the blueprints with a check value above 0
    //                             (expect-same table compares the copies), plus the counters.
    //
    // Game members used (2.1.7b member lists and IL; none of this has run in the game): Player.InspectUnitsManager
    // (public field), InspectUnitsManager.UnitInfos (public IEnumerable<UnitInfo>), GetInfo(BlueprintUnit),
    // TryMakeKnowledgeCheck(UnitEntityData) (public, not virtual), m_UnitInfos (private List<UnitInfo>, [JsonProperty]),
    // UnitInfo(BlueprintUnit) (public ctor: sets Blueprint only), UnitInfo.Blueprint (public field), DC, SuccessMargin
    // (public getters), SetCheck(int, UnitEntityData) (public; the unit is passed on to TryUnlock, which does not read it).
    // GUESSED: that writing a UnitInfo without raising IKnowledgeHandler leaves nothing stale in an open inspect window
    // (it reads the table when shown), and that no other code unlocks parts outside SetCheck.
    public partial class GameBridge
    {
        public static readonly Inspectwire InspectRule = new Inspectwire();
        float _inspectAt = -100f;
        static System.Reflection.FieldInfo _inspectListField;
        static bool _inspectListLooked;

        /// <summary>Client: this copy's own knowledge check is the host's (asked by InspectPrefix in src/Main.cs).</summary>
        public static bool InspectLeftToHost()
        {
            bool on = FeatureSwitches.On(FeatureSwitches.InspectHost);
            if (!on) return false;
            bool client = Main.Bridge != null && Main.Bridge.Session != null && Main.Bridge.Session.Mode == SessionMode.Client;
            if (!Inspectwire.LeaveToHost(client, Main.HostDecidesOutcomes, on, InspectRule.HostSends)) return false;
            InspectRule.Skipped++;
            return true;
        }

        void InspectTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline || !FeatureSwitches.On(FeatureSwitches.InspectHost))
            {
                if (InspectRule.HostSends || InspectRule.Sent > 0) InspectRule.Reset();
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (now - _inspectAt < Inspectwire.Every && now >= _inspectAt) return;
            _inspectAt = now;
#if !COOP_STUBS
            if (!InGame) return;
            InspectUnitsManager mgr = Game.Instance.Player.InspectUnitsManager;
            if (mgr == null) return;
            if (session.Mode == SessionMode.Host)
            {
                Dictionary<string, string> msg = InspectRule.HostTick(now, InspectTable(mgr), session.PlayerCount, session.Arrivals);
                if (msg != null) session.SendGame("inspect.known", msg);
                return;
            }
            if (InspectRule.Pending.Count == 0) return;
            var left = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var kv in InspectRule.Pending)
            {
                BlueprintUnit bp = ResourcesLibrary.TryGetBlueprint<BlueprintUnit>(kv.Key);
                if (bp == null) { Once("inspect-nobp-" + kv.Key, "Co-op: the host knows about a unit blueprint this copy does not have (" + kv.Key + "); left out"); continue; }
                InspectUnitsManager.UnitInfo info = mgr.GetInfo(bp);
                if (info == null)
                {
                    if (!InspectLookup()) { left[kv.Key] = kv.Value; continue; }
                    info = new InspectUnitsManager.UnitInfo(bp);
                    var list = _inspectListField.GetValue(mgr) as List<InspectUnitsManager.UnitInfo>;
                    if (list == null) { left[kv.Key] = kv.Value; continue; }
                    list.Add(info);
                }
                if (!Inspectwire.Raise(info.DC + info.SuccessMargin, kv.Value)) continue;
                info.SetCheck(kv.Value, null);
                InspectRule.Applied++;
                if (InspectRule.Applied <= 20) Log("Co-op: knowledge about " + bp.name + " from the host (check " + kv.Value + ", " + info.CurrentKnownPartsCount + " part(s) known)");
            }
            InspectRule.Pending.Clear();
            foreach (var kv in left) InspectRule.Pending[kv.Key] = kv.Value;
#endif
        }

#if !COOP_STUBS
        static Dictionary<string, int> InspectTable(InspectUnitsManager mgr)
        {
            var t = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (InspectUnitsManager.UnitInfo info in mgr.UnitInfos)
            {
                if (info == null || info.Blueprint == null) continue;
                int value = info.DC + info.SuccessMargin;
                if (value > 0) Inspectwire.Merge(t, info.Blueprint.AssetGuid, value);
            }
            return t;
        }

        bool InspectLookup()
        {
            if (!_inspectListLooked)
            {
                _inspectListLooked = true;
                try { _inspectListField = typeof(InspectUnitsManager).GetField("m_UnitInfos", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic); }
                catch (Exception) { _inspectListField = null; }
                if (_inspectListField == null) Log("Co-op: the game's list of monster knowledge was not found; knowledge about enemies this copy has never seen cannot be taken from the host");
            }
            return _inspectListField != null;
        }
#endif

        bool InspectMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "inspect.known") return false;
            if (Session == null || Session.Mode != SessionMode.Client || !FeatureSwitches.On(FeatureSwitches.InspectHost)) return true;
            bool first = !InspectRule.HostSends;
            if (!InspectRule.OnMessage(v)) { Once("inspect-bad", "Co-op: the host's monster knowledge could not be read; ignored"); return true; }
            if (first) Log("Co-op: the host rolls knowledge checks on monsters; this copy rolls none of its own from now on");
            return true;
        }

        string InspectBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "inspect-info") return null;
            string counters = "switch " + (FeatureSwitches.On(FeatureSwitches.InspectHost) ? "on" : "off")
                + (session != null && session.Mode == SessionMode.Host ? "; sent " + InspectRule.Sent + " message(s), " + InspectRule.EntriesSent + " value(s)" : "")
                + (session != null && session.Mode == SessionMode.Client ? "; host sends " + (InspectRule.HostSends ? "yes" : "no") + ", received " + InspectRule.Received + ", written " + InspectRule.Applied + ", own checks skipped " + InspectRule.Skipped + ", waiting " + InspectRule.Pending.Count : "");
#if COOP_STUBS
            return "skip: no game; " + counters;
#else
            if (!InGame) return "fail: not in the game";
            InspectUnitsManager mgr = Game.Instance.Player.InspectUnitsManager;
            if (mgr == null) return "fail: no knowledge table";
            Dictionary<string, int> t = InspectTable(mgr);
            var keys = new List<string>(t.Keys);
            keys.Sort(StringComparer.Ordinal);
            uint h = 2166136261;
            foreach (string k in keys)
                foreach (char c in k + "=" + t[k].ToString(CultureInfo.InvariantCulture) + ";") { h ^= c; h *= 16777619; }
            return "ok: table " + h.ToString("x8", CultureInfo.InvariantCulture) + " entries " + keys.Count + "; " + counters;
#endif
        }
    }
}
