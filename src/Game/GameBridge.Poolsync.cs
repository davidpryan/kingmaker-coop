using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.AreaLogic.SummonPool;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "poolsync" part (game data scan row 4, switch "poolsync"). The format is game-free in
    // src/Poolsync.cs. Checked in the 2.1.7b IL (read in the cloud from the test copy's Assembly-CSharp.dll; nothing
    // here has run in the game): public void SummonPool.Register(UnitEntityData unit) is where every unit joins a pool
    // (SummonPoolsManager.Register(BlueprintSummonPool, UnitEntityData), used by UnitSpawner for its m_SummonPools, and
    // SummonPoolsManager.Summon both call it); SummonPool.Blueprint (BlueprintSummonPool); Game.Instance.SummonPools
    // (SummonPoolsManager).Register(BlueprintSummonPool pool, UnitEntityData unit), public.
    // Host: a postfix on SummonPool.Register notes unit id -> pool guids while hosting (cleared on a new area); the
    // script.units announcement (GameBridge.Scriptunits.cs) carries them under "pools".
    // Joined copy: the pools of each announced unit are kept by host id; when ScriptunitsTick makes the host's unit
    // here, it is registered in the same pools (switch on).
    public partial class GameBridge
    {
        readonly Dictionary<string, List<string>> _poolsOfUnit = new Dictionary<string, List<string>>();
        string _poolsArea = "";
        int _poolsJoined, _poolsMissing;

#if !COOP_STUBS
        /// <summary>Hook, postfix on SummonPool.Register: the host notes which pools a unit joined.</summary>
        public static void PoolsyncRegistered(SummonPool pool, UnitEntityData unit)
        {
            GameBridge bridge = Main.Bridge;
            if (bridge == null || pool == null || unit == null || pool.Blueprint == null) return;
            Session session = bridge.Session;
            if (session == null || session.Mode != SessionMode.Host) return;
            bridge.PoolsyncNote(unit.UniqueId, pool.Blueprint.AssetGuid);
        }

        void PoolsyncNote(string unitId, string poolGuid)
        {
            string area = AreaId;
            if (area != _poolsArea) { _poolsOfUnit.Clear(); _poolsArea = area; }
            if (string.IsNullOrEmpty(unitId) || string.IsNullOrEmpty(poolGuid)) return;
            List<string> list;
            if (!_poolsOfUnit.TryGetValue(unitId, out list)) _poolsOfUnit[unitId] = list = new List<string>();
            if (!list.Contains(poolGuid)) list.Add(poolGuid);
            if (_poolsOfUnit.Count > 4000) _poolsOfUnit.Clear();   // a long stay in one area: forget, the next units note again
        }

        /// <summary>Host: the "pools" value for these units (in the announcement's order).</summary>
        string PoolsyncValue(IList<CampUnit> units)
        {
            var per = new List<IList<string>>();
            foreach (CampUnit u in units)
            {
                List<string> list;
                per.Add(_poolsOfUnit.TryGetValue(u.Id ?? "", out list) ? list : null);
            }
            return Poolsync.Encode(per);
        }

        /// <summary>Joined copy: keep the pools of the host's announced units by host id.</summary>
        void PoolsyncHostSaid(string area, IList<CampUnit> units, string value)
        {
            if (area != _poolsArea) { _poolsOfUnit.Clear(); _poolsArea = area ?? ""; }
            foreach (KeyValuePair<int, List<string>> kv in Poolsync.Decode(value))
                if (kv.Key < units.Count && !string.IsNullOrEmpty(units[kv.Key].Id)) _poolsOfUnit[units[kv.Key].Id] = kv.Value;
        }

        /// <summary>Joined copy: a unit just made here for the host joins the host's pools.</summary>
        void PoolsyncJoin(string hostId, UnitEntityData made)
        {
            List<string> pools;
            if (made == null || !_poolsOfUnit.TryGetValue(hostId ?? "", out pools)) return;
            _poolsOfUnit.Remove(hostId);
            if (!Poolsync.JoinHere(Session != null && Session.Mode == SessionMode.Client, FeatureSwitches.On(FeatureSwitches.PoolSync), true, pools.Count))
            {
                if (!FeatureSwitches.On(FeatureSwitches.PoolSync)) Once("poolsync-off", "Co-op: units made here for the host join no summon pool ('poolsync' is off): a script acting on the whole pool later leaves them out here");
                return;
            }
            foreach (string guid in pools)
            {
                try
                {
                    var bp = ResourcesLibrary.TryGetBlueprint<BlueprintSummonPool>(guid);
                    if (bp == null) { _poolsMissing++; continue; }
                    Game.Instance.SummonPools.Register(bp, made);
                    _poolsJoined++;
                }
                catch (Exception ex) { _poolsMissing++; Once("poolsync-fail", "Co-op: a unit made for the host could not join its summon pool: " + ex.Message); }
            }
            Log("Co-op: the host's " + (made.Blueprint != null ? made.Blueprint.name : "unit") + " (" + hostId + ") joined " + pools.Count + " summon pool(s) here, as on the host");
        }

        /// <summary>The blueprint of type T named exactly like part (any case), else the first by name containing it.</summary>
        static T PoolsyncPick<T>(string part) where T : BlueprintScriptableObject
        {
            T best = null;
            foreach (T bp in ResourcesLibrary.GetBlueprints<T>())
            {
                if (bp == null || string.IsNullOrEmpty(bp.name)) continue;
                if (string.Equals(bp.name, part, StringComparison.OrdinalIgnoreCase)) return bp;
                if (bp.name.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0 && (best == null || string.CompareOrdinal(bp.name, best.name) < 0)) best = bp;
            }
            return best;
        }

        /// <summary>The first unit blueprint by name whose faction is the game's neutral one (pool-summon ... neutral).</summary>
        static BlueprintUnit PoolsyncNeutralUnit()
        {
            var neutrals = Kingmaker.Blueprints.Root.BlueprintRoot.Instance.SystemMechanics.FactionNeutrals;
            BlueprintUnit best = null;
            foreach (BlueprintUnit bp in ResourcesLibrary.GetBlueprints<BlueprintUnit>())
                if (bp != null && bp.Faction == neutrals && !string.IsNullOrEmpty(bp.name) && (best == null || string.CompareOrdinal(bp.name, best.name) < 0)) best = bp;
            return best;
        }

        /// <summary>
        /// Test bot:
        ///   pool-summon &lt;pool name part&gt; &lt;unit name part&gt; [count]   runs the game's own Summon action (as a level script
        ///       would) count times at the main character, into that pool; run it on the host only to stand for a script
        ///       only the host ran (the joined copy then makes the host's units, "scriptunits", and puts them in the pool)
        ///   pool-state &lt;pool name part&gt; [expect &lt;n&gt;]   ok: "pool &lt;name&gt; members &lt;n&gt; &lt;first 8 of each host id, sorted&gt;
        ///       (living in game a, hidden h, dead d)" and the counters; expect: fails unless the pool holds n (src/Poolcount.cs)
        ///       unit "neutral": the first unit blueprint (by name) of the neutral faction, so no fight starts
        ///   pool-hide &lt;pool name part&gt;   every member is taken out of the game on this copy only (IsInGame false)
        /// </summary>
        string PoolsyncBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "pool-state" && w[0] != "pool-summon" && w[0] != "pool-hide")) return null;
            if (!InGame) return "fail: not in a game";
            if (w.Length < 2) return "fail: " + w[0] + " needs a summon pool's name (part)";
            BlueprintSummonPool pool = PoolsyncPick<BlueprintSummonPool>(w[1]);
            if (pool == null) return "fail: no summon pool named like " + w[1];
            SummonPoolsManager manager = Game.Instance.SummonPools;
            try
            {
                if (w[0] == "pool-summon")
                {
                    if (w.Length < 3) return "fail: pool-summon needs a pool and a unit name (part)";
                    BlueprintUnit unit = w[2] == "neutral" ? PoolsyncNeutralUnit() : PoolsyncPick<BlueprintUnit>(w[2]);
                    if (unit == null) return "fail: no unit blueprint named like " + w[2];
                    int count = 1;
                    if (w.Length > 3 && (!int.TryParse(w[3], out count) || count < 1 || count > 10)) return "fail: count 1-10";
                    UnitEntityData main = Game.Instance.Player.MainCharacter.Value;
                    if (main == null || main.View == null) return "fail: no main character in the area";
                    int before = manager.HasPool(pool) ? manager.GetPool(pool).Count : 0;
                    for (int i = 0; i < count; i++)
                    {
                        var at = UnityEngine.ScriptableObject.CreateInstance<BotPoolTransform>();
                        at.At = main.View.transform;
                        var summon = UnityEngine.ScriptableObject.CreateInstance<Kingmaker.Designers.EventConditionActionSystem.Actions.Summon>();
                        summon.Unit = unit; summon.SummonPool = pool; summon.Transform = at;
                        summon.Offset = new UnityEngine.Vector3(3f + 1.5f * i, 0f, 3f);
                        summon.OnSummmon = new Kingmaker.ElementsSystem.ActionList { Actions = new Kingmaker.ElementsSystem.GameAction[0] };
                        summon.RunAction();   // the scriptunits and poolsync hooks see it as a script's Summon
                    }
                    int after = manager.HasPool(pool) ? manager.GetPool(pool).Count : 0;
                    return "ok: summoned " + count + " " + unit.name + " into " + pool.name + " (members " + before + " -> " + after + ")";
                }
                if (w[0] == "pool-hide")
                {
                    if (!manager.HasPool(pool)) return "skip: no pool " + pool.name + " in this area";
                    int n = 0;
                    foreach (UnitEntityData u in manager.GetPool(pool).Units) if (u != null && u.IsInGame) { u.IsInGame = false; n++; }
                    return "ok: " + n + " member(s) of " + pool.name + " taken out of the game on this copy only (as a HideUnit only this copy ran)";
                }
                var ids = new List<string>();
                var counts = new Poolcount.Counts();
                if (manager.HasPool(pool))
                    foreach (UnitEntityData u in manager.GetPool(pool).Units)
                        if (u != null) { string id = HostId(u); ids.Add(id.Substring(0, Math.Min(8, id.Length))); Poolcount.Add(ref counts, u.IsInGame, u.Descriptor.State.IsDead); }
                ids.Sort(StringComparer.Ordinal);
                string expect = Poolcount.Expect(w, counts);   // "expect <n>": null for a print (src/Poolcount.cs)
                string line = "pool " + pool.name + " members " + ids.Count + " " + (ids.Count > 0 ? string.Join(",", ids.ToArray()) : "none")
                    + Poolcount.Detail(counts) + " | joined here " + _poolsJoined + ", pool not found " + _poolsMissing;
                return expect == null || expect == "" ? "ok: " + line : "fail: " + expect + "; " + line;
            }
            catch (Exception ex) { return "fail: " + w[0] + ": " + ex.Message; }
        }
#else
        string PoolsyncBotAction(string[] w, Session session) { return null; }
#endif
    }

#if !COOP_STUBS
    /// <summary>Test bot only (pool-summon): a transform evaluator that gives a fixed transform.</summary>
    public class BotPoolTransform : Kingmaker.ElementsSystem.TransformEvaluator
    {
        public UnityEngine.Transform At;
        public override UnityEngine.Transform GetValue() { return At; }
        public override string GetCaption() { return "co-op bot: a fixed place"; }
    }
#endif
}
