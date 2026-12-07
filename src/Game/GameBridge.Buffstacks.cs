using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker.Blueprints;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "buffstacks" part (#324 item 1, step S5 of docs/research/players-architecture.md; the rule is
    // src/Buffstacks.cs). Called at the end of MatchBuffs: for a blueprint both copies have, the joined copy gets as many
    // instances as the host's snapshot lists (one entry per instance, GameBridge.cs where snapshots are made).
    // GUESSED (never run in the game, not compiled here): that BlueprintBuff has a field "Stacking" whose value prints
    // "Stack" for buffs that keep several instances (read by reflection so a wrong name only logs once and does nothing);
    // that AddBuff of such a blueprint adds a new instance rather than prolonging the old one; that Buff.Remove() takes
    // one instance away. Only "Stack" buffs are touched: for the others a second instance cannot exist.
    public partial class GameBridge
    {
        #region buffstacks
#if !COOP_STUBS
        int _buffStackAdds, _buffStackRemoves;
        static System.Reflection.FieldInfo _stackingField;
        static bool _stackingLooked;

        static bool BuffStacks(BlueprintBuff bp)
        {
            // soft lookup (not in the hook list until a run shows it right; then a direct read and tools/regen.sh)
            if (!_stackingLooked) { _stackingLooked = true; _stackingField = typeof(BlueprintBuff).GetFields().FirstOrDefault(f => f.Name == "Stacking"); }
            if (_stackingField == null || bp == null) return false;
            object v = _stackingField.GetValue(bp);
            return v != null && v.ToString() == "Stack";
        }

        // Named, not lambdas: mcs would cache a Func<Buff, ...> in a class-level field (tools/coretypes).
        static bool BuffstacksCounted(Buff b) { return b != null && b.Blueprint != null && !SkipBuff(b.Blueprint); }
        static string BuffstacksGuid(Buff b) { return b.Blueprint.AssetGuid; }

        void BuffstacksMatch(UnitEntityData unit, UnitSnapshot s, HashSet<string> stillPending)
        {
            if (!FeatureSwitches.On(FeatureSwitches.BuffStacks)) return;
            if (!_stackingLooked) { BuffStacks(null); if (_stackingField == null) Once("buffstacks-field", "Co-op: stacking buffs: BlueprintBuff has no field 'Stacking' here; counts are not matched (#324)"); }
            if (_stackingField == null) return;
            List<Buff> local = unit.Descriptor.Buffs.Enumerable.Where(new Func<Buff, bool>(BuffstacksCounted)).ToList();
            Dictionary<string, int> plan = Buffstacks.Plan(s.Buffs.Select(b => b.Guid), local.Select(new Func<Buff, string>(BuffstacksGuid)));
            foreach (KeyValuePair<string, int> kv in plan)
            {
                List<Buff> mine = local.Where(b => b.Blueprint.AssetGuid == kv.Key).ToList();
                if (mine.Count == 0 || !BuffStacks(mine[0].Blueprint)) continue;
                string key = Buffstacks.Key(s.UnitId, kv.Key, kv.Value);
                if (!_pendingBuffChanges.Contains(key)) { stillPending.Add(key); continue; }   // two corrections in a row
                if (!Guard.Allow("buff.fix", s.UnitId)) continue;
                try
                {
                    if (kv.Value > 0)
                    {
                        double frameHours = Session != null ? Session.AppliedGameHours : double.NaN;
                        float left = s.Buffs.Where(b => b.Guid == kv.Key).Select(b => Snapdelta.LeftAt(s, b, frameHours)).DefaultIfEmpty(-1f).Max();
                        TimeSpan? duration = left < 0 ? (TimeSpan?)null : TimeSpan.FromSeconds(Math.Max(1f, left));
                        for (int i = 0; i < kv.Value; i++) { VholdBuffBypass = true; try { BuffparamsAdd(unit, mine[0].Blueprint, duration, s.UnitId); } finally { VholdBuffBypass = false; } _buffStackAdds++; }
                    }
                    else
                    {
                        foreach (Buff extra in mine.Skip(mine.Count + kv.Value).ToList()) { extra.Remove(); _buffStackRemoves++; }
                    }
                    Once("buffstacks+" + kv.Key, "Co-op: stacking buff " + mine[0].Blueprint.name + " on " + unit.CharacterName + ": " + (kv.Value > 0 ? "added " : "took away ") + Math.Abs(kv.Value) + " to match the host's count (first time for this buff, #324)");
                }
                catch (Exception ex) { Once("buffstacks-fail" + kv.Key, "Co-op: could not match the count of " + mine[0].Blueprint.name + " on " + unit.CharacterName + ": " + ex.Message); }
            }
        }
#else
        void BuffstacksMatch(UnitEntityData unit, UnitSnapshot s, HashSet<string> stillPending) { }
#endif
        #endregion
    }
}
