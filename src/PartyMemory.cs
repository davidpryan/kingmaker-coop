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
            foreach (KeyValuePair<string, List<string>> kv in byIdentity.OrderBy(k => k.Key, StringComparer.Ordinal).Take(MaxIdentities))
            {
                List<string> units = (kv.Value ?? new List<string>()).Where(u => !string.IsNullOrEmpty(u)).Distinct().OrderBy(u => u, StringComparer.Ordinal).Take(MaxUnitsEach).ToList();
                if (string.IsNullOrEmpty(kv.Key) || units.Count == 0) continue;
                sb.Append(Escape(kv.Key)).Append('\t').Append(string.Join(",", units.Select(Escape).ToArray())).Append('\n');
            }
            return sb.ToString();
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
    }
}
