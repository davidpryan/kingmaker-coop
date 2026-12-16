// Issue #21: who controls which character, remembered per campaign across host restarts. Game-free: the format of the
// file and its name. Session reads and writes it (host only); the game layer supplies the campaign id.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    public static class PartyMemory
    {
        /// <summary>At most this many players are kept (the same limit as the session's memory of departed players).</summary>
        public const int MaxIdentities = 32;
        const int MaxUnitsEach = 64, MaxIdLength = 200;

        /// <summary>The file for a campaign: party-&lt;id&gt;.txt, or null when there is no usable campaign id (nothing is stored then).</summary>
        public static string FileName(string campaignId)
        {
            if (string.IsNullOrEmpty(campaignId)) return null;
            var sb = new StringBuilder();
            foreach (char c in campaignId.Trim())
            {
                if (sb.Length >= 64) break;
                sb.Append((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' ? c : '_');
            }
            return sb.Length == 0 ? null : "party-" + sb + ".txt";
        }

        /// <summary>One line per player: identity, a tab, their characters' ids separated by commas. Sorted, so equal content is equal text.</summary>
        public static string Format(IDictionary<string, List<string>> byIdentity)
        {
            var sb = new StringBuilder();
            if (byIdentity == null) return "";
            int start = 0;
            foreach (KeyValuePair<string, List<string>> kv in byIdentity.OrderBy(k => k.Key, StringComparer.Ordinal).Take(MaxIdentities))
            {
                List<string> units = (kv.Value ?? new List<string>()).Where(u => !string.IsNullOrEmpty(u)).Distinct().OrderBy(u => u, StringComparer.Ordinal).Take(MaxUnitsEach).ToList();
                if (string.IsNullOrEmpty(kv.Key) || units.Count == 0) continue;
                if (sb.Length == 0) { sb.Append(Savecompat.Header(Savecompat.ModVersion)); start = sb.Length; }   // thread "savecompat": schema 1
                sb.Append(Escape(kv.Key)).Append('\t').Append(string.Join(",", units.Select(Escape).ToArray())).Append('\n');
            }
            return sb.Length == start ? "" : sb.ToString();
        }

        /// <summary>Reads what Format wrote. Lines that do not fit are skipped; never throws.</summary>
        public static Dictionary<string, List<string>> Parse(string text)
        {
            var result = new Dictionary<string, List<string>>();
            if (string.IsNullOrEmpty(text)) return result;
            foreach (string raw in text.Split('\n'))
            {
                if (result.Count >= MaxIdentities) break;
                string line = raw.TrimEnd('\r');
                int tab = line.IndexOf('\t');
                if (tab <= 0 || tab > MaxIdLength * 3) continue;
                string identity = Current(Unescape(line.Substring(0, tab)));
#if COOP_MUT
                if (Mut.On("pm_old_lines_by_name")) identity = Unescape(line.Substring(0, tab));   // twin: old key|name lines are not read by their key (#390)
#endif
                List<string> units = line.Substring(tab + 1).Split(',').Select(Unescape).Where(u => u.Length > 0 && u.Length <= MaxIdLength).Distinct().Take(MaxUnitsEach).ToList();
                if (identity.Length == 0 || units.Count == 0) continue;
                List<string> before;
                if (result.TryGetValue(identity, out before)) { result[identity] = before.Union(units).Take(MaxUnitsEach).ToList(); continue; }   // #390: one account under two old names
                result[identity] = units;
            }
            return result;
        }

        /// <summary>#390: what a player's characters are kept under: "&lt;key&gt;|&lt;name&gt;" (a session's identity, and
        /// every line of older files) by its key alone ("&lt;key&gt;|"); key-less identities ("|&lt;name&gt;") and keys
        /// alone are returned as they are.</summary>
        public static string Current(string identity)
        {
            if (string.IsNullOrEmpty(identity)) return identity ?? "";
            int bar = identity.IndexOf('|');
            return bar > 0 ? identity.Substring(0, bar + 1) : identity;
        }

        static string Escape(string s)
        {
            return (s ?? "").Replace("%", "%25").Replace("\t", "%09").Replace("\n", "%0A").Replace("\r", "%0D").Replace(",", "%2C");
        }

        static string Unescape(string s)
        {
            return (s ?? "").Replace("%2C", ",").Replace("%0D", "\r").Replace("%0A", "\n").Replace("%09", "\t").Replace("%25", "%");
        }

    /// <summary>
    /// Issue #383: what player 2 set up for their own characters on their own copy (action bar order, helmet and
    /// backpack shown, the party formation) is stored in the save, so each host save they load put back the host's
    /// copy of it. The joined copy writes down its own before a load and puts it back after. Game-free: the book of
    /// layouts (per unit id; slot keys, not slot objects, so nothing of the old world is kept) and the rule that
    /// rearranges the slots the loaded save brought into the remembered order. Kept in memory on the joined copy only.
    /// </summary>
    public sealed class LayoutBook
    {
        public sealed class Unit
        {
            /// <summary>One key per action bar slot ("" an empty slot): kind and blueprint, made by the game layer.</summary>
            public string[] Slots = new string[0];
            public bool ShowHelm, ShowBackpack;
        }

        readonly Dictionary<string, Unit> _units = new Dictionary<string, Unit>(StringComparer.Ordinal);
        /// <summary>The formation index chosen on this copy (-1: none written down).</summary>
        public int Formation = -1;
        /// <summary>True between a write-down before a load and the put-back after it.</summary>
        public bool Pending { get; private set; }
        public int Restores { get; private set; }

        public int Count { get { return _units.Count; } }

        /// <summary>Before a load: the layouts of this player's own characters now (replaces what was written before
        /// for those ids; others are kept, so a character handed away and back still has its layout).</summary>
        public void Remember(string unitId, Unit layout)
        {
            if (string.IsNullOrEmpty(unitId) || layout == null) return;
            _units[unitId] = layout;
        }

        public void MarkPending() { Pending = true; }

        public Unit Find(string unitId)
        {
            Unit u;
            return unitId != null && _units.TryGetValue(unitId, out u) ? u : null;
        }

        /// <summary>After the put-back.</summary>
        public void Done() { Pending = false; Restores++; }

        /// <summary>
        /// Bot "layout-fill" (hollow rerun 2026-12-16, layout-keep: "layout-swap ... slots 0 and 1 are both empty"): which of the
        /// member's own abilities go into the wanted empty slots. <paramref name="candidates"/>: keys of the abilities and
        /// toggles the member has, in the game's order; <paramref name="bar"/>: the keys now on the bar per position ("" empty).
        /// Returns, per wanted slot, the candidate index to put there, or -1 (the slot is filled already, or no candidate is
        /// left). A key already somewhere on the bar is not taken again, and each candidate is used once.
        /// </summary>
        public static int[] FillPicks(IList<string> candidates, IList<string> bar, IList<int> wanted)
        {
            var picks = new int[wanted == null ? 0 : wanted.Count];
            var used = new HashSet<string>(StringComparer.Ordinal);
            if (bar != null) foreach (string k in bar) if (!string.IsNullOrEmpty(k)) used.Add(k);
            int next = 0;
            for (int i = 0; i < picks.Length; i++)
            {
                picks[i] = -1;
                int at = wanted[i];
                if (bar == null || at < 0 || at >= bar.Count || !string.IsNullOrEmpty(bar[at])) continue;
                while (candidates != null && next < candidates.Count && (string.IsNullOrEmpty(candidates[next]) || used.Contains(candidates[next]))) next++;
                if (candidates == null || next >= candidates.Count) continue;
                picks[i] = next; used.Add(candidates[next]); next++;
            }
            return picks;
        }

        /// <summary>Left the session or a new campaign: nothing is kept.</summary>
        public void Forget() { _units.Clear(); Formation = -1; Pending = false; }

        /// <summary>
        /// The new order of the action bar. <paramref name="wanted"/>: the remembered keys per position;
        /// <paramref name="current"/>: the keys of the slots the loaded save has, per position ("" empty). Returns, per
        /// position, the index of the current slot to put there, or -1 for an empty slot. Each remembered key takes the
        /// first unused current slot with that key. A current slot the remembered bar did not have (a spell or item
        /// gained since) keeps its own position if that is free, else takes the first free one; one that finds no room
        /// is counted in <paramref name="dropped"/> (the caller then leaves the bar as it is).
        /// </summary>
        public static int[] Arrange(IList<string> wanted, IList<string> current, out int dropped)
        {
            dropped = 0;
            int n = current == null ? 0 : current.Count;
            var result = new int[n];
            for (int i = 0; i < n; i++) result[i] = -1;
            var used = new bool[n];
            for (int i = 0; i < n && wanted != null && i < wanted.Count; i++)
            {
                if (string.IsNullOrEmpty(wanted[i])) continue;
                for (int j = 0; j < n; j++)
                    if (!used[j] && current[j] == wanted[i]) { result[i] = j; used[j] = true; break; }
            }
            for (int j = 0; j < n; j++)
            {
                if (used[j] || string.IsNullOrEmpty(current[j])) continue;
                int at = -1;
                if (result[j] == -1 && !WantedAt(wanted, j)) at = j;
                for (int i = 0; at < 0 && i < n; i++) if (result[i] == -1 && !WantedAt(wanted, i)) at = i;
                for (int i = 0; at < 0 && i < n; i++) if (result[i] == -1) at = i;
                if (at < 0) { dropped++; continue; }
                result[at] = j; used[j] = true;
            }
            return result;
        }

        static bool WantedAt(IList<string> wanted, int i) { return wanted != null && i < wanted.Count && !string.IsNullOrEmpty(wanted[i]); }

        /// <summary>True when the arrangement changes nothing (every position keeps its own slot or stays empty).</summary>
        public static bool Unchanged(int[] order, IList<string> current)
        {
            for (int i = 0; i < order.Length; i++)
                if (order[i] != i && !(order[i] == -1 && string.IsNullOrEmpty(current[i]))) return false;
            return true;
        }
    }
    }
}
