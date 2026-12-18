using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #1115: a joined copy keeps about 1.3 MB per load of the host's save (the host's own loads about 0.1 MB), and
    /// neither the session nor GameBridge's own tables nor the autonomy log were it. With switch "loadprobe" the game layer
    /// counts, after each probed load, every collection it can reach (the game's event bus, the mod's static and nested
    /// tables, Unity objects alive by type) and this class names the counts that grew: since the last load and since the
    /// first. Something that grows by a steady step each load is what keeps the memory. Game-free.
    /// </summary>
    public sealed class HeapCensus
    {
        Dictionary<string, long> _first, _last;
        public int Readings { get; private set; }

        /// <summary>Takes this load's counts; returns the line naming the largest growths (top each way), or the first line.</summary>
        public string Step(Dictionary<string, long> now, int top = 10)
        {
            Readings++;
            if (now == null) now = new Dictionary<string, long>();
            string line;
            if (_last == null) line = "first reading, " + now.Count + " counts; largest: " + Join(now.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Take(top).Select(kv => kv.Key + "=" + N(kv.Value)));
            else
            {
                line = "grew since the last load: " + Grew(_last, now, top) + " | since the first (" + (Readings - 1) + " load(s) ago): " + Grew(_first, now, top);
            }
            if (_first == null) _first = new Dictionary<string, long>(now, StringComparer.Ordinal);
            _last = new Dictionary<string, long>(now, StringComparer.Ordinal);
            return line;
        }

        /// <summary>The counts that grew most from <paramref name="was"/> to <paramref name="now"/> (new ones count from 0).</summary>
        public static string Grew(Dictionary<string, long> was, Dictionary<string, long> now, int top)
        {
            var rows = new List<KeyValuePair<string, long>>();
            foreach (var kv in now)
            {
                long before;
                if (!was.TryGetValue(kv.Key, out before)) before = 0;
                if (kv.Value > before) rows.Add(new KeyValuePair<string, long>(kv.Key, kv.Value - before));
            }
            if (rows.Count == 0) return "nothing";
            return Join(rows.OrderByDescending(r => r.Value).ThenBy(r => r.Key, StringComparer.Ordinal).Take(top).Select(r => r.Key + " +" + N(r.Value) + " (" + N(now[r.Key]) + ")"));
        }

        static string Join(IEnumerable<string> parts) { string s = string.Join(", ", parts.ToArray()); return s.Length == 0 ? "nothing" : s; }
        static string N(long v) { return v.ToString(CultureInfo.InvariantCulture); }
    }
}
