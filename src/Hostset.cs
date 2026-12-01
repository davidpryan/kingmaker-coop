using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// "The host sends a list of unit ids" (issue #216 stealth; meant for #266 prone and the like too), free of game
    /// types. The host's game decides which units are in some state (hidden, prone, ...); the host sends the set of
    /// their host ids on a change, when the number of players or the area changes, and every ResendSeconds, under a
    /// topic of the caller's choosing. A joined copy keeps the newest set and says which of its own units must enter
    /// or leave the state (Diff). A set older than StaleSeconds counts as gone (the host switched the part off, or
    /// was lost), so the caller can give the decision back to its own copy.
    /// Message values: "ids" (sorted, ','-joined, at most Cap), "more" ("1" when the host had more than Cap: units
    /// not listed are then not taken out of the state), "area" (the host's area key, for the caller to compare).
    /// </summary>
    public sealed class HostIdSet
    {
        public const int Cap = 64;
        public const double ResendSeconds = 5;
        public const double StaleSeconds = 15;

        /// <summary>The ids as sent: distinct, sorted (ordinal), without empty ids or ids holding ','; at most Cap.</summary>
        public static List<string> Clean(IEnumerable<string> ids, out bool more)
        {
            List<string> all = (ids ?? Enumerable.Empty<string>()).Where(i => !string.IsNullOrEmpty(i) && i.IndexOf(',') < 0).Distinct(StringComparer.Ordinal).OrderBy(i => i, StringComparer.Ordinal).ToList();
            more = all.Count > Cap;
            return more ? all.Take(Cap).ToList() : all;
        }

        public static string Encode(IEnumerable<string> ids)
        {
            bool more;
            return string.Join(",", Clean(ids, out more).ToArray());
        }

        public static List<string> Decode(string text)
        {
            bool more;
            return Clean((text ?? "").Split(','), out more);
        }

        /// <summary>
        /// What a joined copy changes: <paramref name="enter"/> = ids the host has and this copy has not;
        /// <paramref name="leave"/> = ids this copy has and the host has not (none when the host's list was cut at Cap).
        /// </summary>
        public static void Diff(ICollection<string> host, ICollection<string> local, bool hostListCut, out List<string> enter, out List<string> leave)
        {
            var h = new HashSet<string>(host ?? new string[0], StringComparer.Ordinal);
            var l = new HashSet<string>(local ?? new string[0], StringComparer.Ordinal);
            enter = h.Where(i => !l.Contains(i)).OrderBy(i => i, StringComparer.Ordinal).ToList();
            leave = hostListCut ? new List<string>() : l.Where(i => !h.Contains(i)).OrderBy(i => i, StringComparer.Ordinal).ToList();
        }

        // ---- host
        string _sent; string _sentArea; int _sentPlayers = -1; double _sentAt = -1000;
        public int Sent { get; private set; }

        /// <summary>Host, at most once a second: the message to send now, or null (sent on a change, a new player count or area, and every ResendSeconds).</summary>
        public Dictionary<string, string> HostTick(double now, IEnumerable<string> ids, string area, int players)
        {
            bool more;
            string text = string.Join(",", Clean(ids, out more).ToArray());
            if (text == _sent && area == _sentArea && players == _sentPlayers && now - _sentAt < ResendSeconds) return null;
            _sent = text; _sentArea = area; _sentPlayers = players; _sentAt = now; Sent++;
            var v = new Dictionary<string, string> { { "ids", text }, { "area", area ?? "" } };
            if (more) v["more"] = "1";
            return v;
        }

        // ---- client
        double _gotAt = -1000;
        public List<string> HostIds { get; private set; }
        public string HostArea { get; private set; }
        public bool HostCut { get; private set; }
        public int Received { get; private set; }
        /// <summary>Units this copy put into the state / took out of it because of the host's set.</summary>
        public int Entered, Left;

        public HostIdSet() { HostIds = new List<string>(); HostArea = ""; }

        /// <summary>Client: the host's message. False when it cannot be read (then nothing changes).</summary>
        public bool OnMessage(Dictionary<string, string> v, double now)
        {
            string ids;
            if (v == null || !v.TryGetValue("ids", out ids)) return false;
            string area, more;
            HostIds = Decode(ids);
            HostArea = v.TryGetValue("area", out area) ? area ?? "" : "";
            HostCut = v.TryGetValue("more", out more) && more == "1";
            _gotAt = now; Received++;
            return true;
        }

        /// <summary>A set from the host arrived less than StaleSeconds ago: the host decides.</summary>
        public bool Live(double now) { return Received > 0 && now - _gotAt < StaleSeconds; }

        /// <summary>A new session, or none.</summary>
        public void Reset()
        {
            _sent = null; _sentArea = null; _sentPlayers = -1; _sentAt = -1000; Sent = 0;
            _gotAt = -1000; HostIds = new List<string>(); HostArea = ""; HostCut = false; Received = 0; Entered = 0; Left = 0;
        }
    }
}
