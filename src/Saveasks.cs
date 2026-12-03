using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// #430 step 0 (docs/design/client-requests.md): a joined copy counts each ask for the host's whole save by its
    /// cause, and names the last request this copy sent the host within the 10 s before it. Report only: it changes
    /// nothing, it gives the data that says which actions to turn into requests first.
    /// Game-free: the session calls NoteRequest for each game message it sends the host and Record for each save ask.
    /// </summary>
    public sealed class Saveasks
    {
        public const double RecentSeconds = 10;
        public const int MaxCauses = 24;   // distinct causes kept; the rest are counted as "other"
        public const int MaxCauseLength = 60;

        /// <summary>Messages a joined copy sends because its player did something (a request or a change to be confirmed).
        /// Every topic ending in ".ask" counts too. State reports sent on a timer do not.</summary>
        static readonly HashSet<string> RequestTopics = new HashSet<string>(StringComparer.Ordinal)
        {
            "players.party", "levelup", "item.use", "item.copy", "exit", "map.travel", "local.interact", "stash.put", "stash.from",
            "trade", "toggles.set", "players.stealth", "players.weaponset", "dialog.answer", "spellprep.book",
        };

        readonly Dictionary<string, int> _counts = new Dictionary<string, int>(StringComparer.Ordinal);
        string _lastRequest;
        double _lastRequestAt = double.NegativeInfinity;

        public int Total { get; private set; }

        public static bool IsRequest(string topic)
        {
            if (string.IsNullOrEmpty(topic)) return false;
            return RequestTopics.Contains(topic) || topic.EndsWith(".ask", StringComparison.Ordinal);
        }

        /// <summary>A game message this copy sent the host. Only player requests are remembered.</summary>
        public void NoteRequest(string topic, double now)
        {
            if (!IsRequest(topic)) return;
            _lastRequest = topic; _lastRequestAt = now;
        }

        /// <summary>The last request sent within RecentSeconds before now, or null.</summary>
        public string RecentRequest(double now, out double ago)
        {
            ago = now - _lastRequestAt;
            return _lastRequest != null && ago >= 0 && ago <= RecentSeconds ? _lastRequest : null;
        }

        /// <summary>A cause as a short key: lower case, no spaces, at most MaxCauseLength characters; "other" when empty.</summary>
        public static string Key(string cause)
        {
            if (string.IsNullOrEmpty(cause)) return "other";
            var b = new System.Text.StringBuilder();
            foreach (char c in cause.Trim().ToLowerInvariant())
                b.Append(char.IsLetterOrDigit(c) || c == '.' || c == '+' || c == '-' || c == ':' ? c : '-');
            string k = b.ToString().Trim('-');
            if (k.Length == 0) return "other";
            return k.Length > MaxCauseLength ? k.Substring(0, MaxCauseLength) : k;
        }

        /// <summary>The cause for a state check's story keys: "story:" and the keys, sorted, joined by "+".</summary>
        public static string StoryCause(IEnumerable<string> keys)
        {
            var list = (keys ?? Enumerable.Empty<string>()).Where(k => !string.IsNullOrEmpty(k)).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToArray();
            return "story:" + (list.Length == 0 ? "?" : string.Join("+", list));
        }

        /// <summary>Count one save ask. Returns the log line.</summary>
        public string Record(string cause, double now)
        {
            string key = Key(cause);
            if (!_counts.ContainsKey(key) && _counts.Count >= MaxCauses) key = "other";
            int n; _counts.TryGetValue(key, out n); _counts[key] = n + 1;
            Total++;
            double ago;
            string recent = RecentRequest(now, out ago);
            return "Co-op: save ask " + Total + " (cause " + key + ", " + (n + 1) + " for this cause)"
                + (recent != null ? "; the last request this copy sent was " + recent + ", " + ago.ToString("0.0", CultureInfo.InvariantCulture) + " s before" : "; no request sent in the " + RecentSeconds + " s before");
        }

        /// <summary>Counts by cause, most first.</summary>
        public List<KeyValuePair<string, int>> Counts()
        {
            return _counts.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).ToList();
        }

        /// <summary>"cause=n, cause=n" or "none".</summary>
        public string Summary()
        {
            return Total == 0 ? "none" : string.Join(", ", Counts().Select(kv => kv.Key + "=" + kv.Value).ToArray());
        }

        public void Clear() { _counts.Clear(); Total = 0; _lastRequest = null; _lastRequestAt = double.NegativeInfinity; }
    }
}
