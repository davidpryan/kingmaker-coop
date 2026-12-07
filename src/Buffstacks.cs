using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// #324 item 1, step S5 of docs/research/players-architecture.md (switch "buffstacks"): a buff that stacks (several
    /// instances of one blueprint on one unit, poison-like) is counted, not only matched. The host's snapshot carries one
    /// entry per instance; the joined copy used to key both sides by blueprint, so two stacks on the host and one here
    /// looked the same. This rule says, per blueprint both sides have, how many instances to add or take away here.
    /// Blueprints one side lacks entirely are left to the existing add/remove (MatchBuffs). Game-free.
    /// </summary>
    public static class Buffstacks
    {
        /// <summary>At most this many instances are added or taken away for one blueprint in one correction.</summary>
        public const int MaxStep = 4;

        /// <summary>Instances per blueprint guid.</summary>
        public static Dictionary<string, int> Count(IEnumerable<string> guids)
        {
            var d = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string g in guids ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrEmpty(g)) continue;
                int n; d.TryGetValue(g, out n); d[g] = n + 1;
            }
            return d;
        }

        /// <summary>
        /// Blueprint guid -> instances to add here (positive) or take away (negative), for blueprints both sides have
        /// and whose counts differ; at most MaxStep either way per call.
        /// </summary>
        public static Dictionary<string, int> Plan(IEnumerable<string> host, IEnumerable<string> local)
        {
            Dictionary<string, int> h = Count(host), l = Count(local);
            var plan = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, int> kv in h)
            {
                int here;
                if (!l.TryGetValue(kv.Key, out here) || here == kv.Value) continue;
                int diff = kv.Value - here;
                plan[kv.Key] = Math.Max(-MaxStep, Math.Min(MaxStep, diff));
            }
            return plan;
        }

        /// <summary>The pending key that must be seen in two corrections in a row before acting (like other buff fixes).</summary>
        public static string Key(string unitId, string guid, int change) { return unitId + "|n" + guid + (change > 0 ? "+" : "-") + Math.Abs(change); }
    }
}
