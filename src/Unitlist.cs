using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// "The host sends a list of unit ids" (game-free; #266 prone, and meant for #216 stealth too). The host passes the ids
    /// (host ids, as HostId(unit) gives them) of the units that have some state, with its area; HostTick says when to send
    /// (the list changed, a player joined, or <see cref="Every"/> seconds passed). A client keeps the newest list
    /// (OnMessage) and asks Diff what to change here: ids the host has and this copy does not (Add), and ids this copy
    /// has and the host does not (Remove). One instance per topic and side.
    /// </summary>
    public sealed class HostUnitList
    {
        /// <summary>The most ids one message carries (more are cut, sorted order: the same ones every time).</summary>
        public const int Cap = 64;
        /// <summary>A list older than this many seconds is not acted on (the host stopped sending: a save, a loading screen).</summary>
        public const double StaleSeconds = 5;
        public readonly double Every;

        public HostUnitList(double every) { Every = every; }

        // ---- host
        string _sentIds, _sentArea;
        double _sentAt = double.NegativeInfinity;
        int _sentPlayers, _sentArrivals;
        /// <summary>Host: messages built so far.</summary>
        public int Sent { get; private set; }

        /// <summary>Host: the message to send now (keys "ids", "area", "n"), or null. Nothing while alone.</summary>
        public Dictionary<string, string> HostTick(double now, IEnumerable<string> ids, string area, int players, int arrivals = 0)
        {
#if COOP_MUT
            if (!Mut.On("unitlist_sends_alone"))
#endif
            if (players < 2) { _sentPlayers = players; _sentArrivals = arrivals; return null; }
            string enc = Encode(ids);
            area = area ?? "";
            bool due = enc != _sentIds || area != _sentArea || players > _sentPlayers || arrivals != _sentArrivals || now - _sentAt >= Every || now < _sentAt;
            _sentPlayers = players; _sentArrivals = arrivals;
            if (!due) return null;
            _sentIds = enc; _sentArea = area; _sentAt = now; Sent++;
            return new Dictionary<string, string> { { "ids", enc }, { "area", area }, { "n", Count(enc).ToString(CultureInfo.InvariantCulture) } };
        }

        // ---- client
        /// <summary>Client: a list has arrived since the last Reset.</summary>
        public bool Known { get; private set; }
        public string Area { get; private set; } = "";
        public HashSet<string> Ids { get; private set; } = new HashSet<string>(StringComparer.Ordinal);
        public int Received { get; private set; }
        public double ReceivedAt { get; private set; } = double.NegativeInfinity;

        /// <summary>Client: take the host's message. False when it cannot be read (it is then ignored).</summary>
        public bool OnMessage(Dictionary<string, string> v, double now)
        {
            string ids, area;
            if (v == null || !v.TryGetValue("ids", out ids)) return false;
            Ids = Decode(ids);
            Area = v.TryGetValue("area", out area) && area != null ? area : "";
            Known = true; Received++; ReceivedAt = now;
            return true;
        }

        /// <summary>Client: the newest list may be acted on here (known, fresh, and for the area this copy is in).</summary>
        public bool Usable(double now, string localArea)
        {
#if COOP_MUT
            if (Mut.On("unitlist_area_ignored")) return Known && now - ReceivedAt <= StaleSeconds && now >= ReceivedAt;
#endif
            return Known && now - ReceivedAt <= StaleSeconds && now >= ReceivedAt && (Area == "" || Area == (localArea ?? ""));
        }

        public void Reset()
        {
            _sentIds = null; _sentArea = null; _sentAt = double.NegativeInfinity; _sentPlayers = 0; _sentArrivals = 0; Sent = 0;
            Known = false; Area = ""; Ids = new HashSet<string>(StringComparer.Ordinal); Received = 0; ReceivedAt = double.NegativeInfinity;
        }

        // ---- the rule
        /// <summary>Sorted, without duplicates, empty ids or ids with a comma; at most <see cref="Cap"/>; ","-joined.</summary>
        public static string Encode(IEnumerable<string> ids)
        {
            if (ids == null) return "";
            var list = ids.Where(i => !string.IsNullOrEmpty(i) && i.IndexOf(',') < 0).Distinct(StringComparer.Ordinal).OrderBy(i => i, StringComparer.Ordinal).Take(Cap).ToArray();
            return string.Join(",", list);
        }

        public static HashSet<string> Decode(string s)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(s)) return set;
            foreach (string p in s.Split(',')) { string t = p.Trim(); if (t.Length > 0 && set.Count < Cap) set.Add(t); }
            return set;
        }

        static int Count(string enc) { return enc.Length == 0 ? 0 : enc.Split(',').Length; }

        /// <summary>What to change here: <paramref name="add"/> = in the host's list, known here (<paramref name="known"/>) and not
        /// set here; <paramref name="remove"/> = set here and not in the host's list. Ids this copy does not know are left out.</summary>
        public static void Diff(ICollection<string> host, ICollection<string> here, ICollection<string> known, out List<string> add, out List<string> remove)
        {
            add = new List<string>(); remove = new List<string>();
            host = host ?? new string[0]; here = here ?? new string[0];
#if COOP_MUT
            if (Mut.On("unitlist_diff_unknown_added")) known = null;
#endif
            foreach (string id in host.OrderBy(i => i, StringComparer.Ordinal)) if (!here.Contains(id) && (known == null || known.Contains(id))) add.Add(id);
            foreach (string id in here.OrderBy(i => i, StringComparer.Ordinal)) if (!host.Contains(id)) remove.Add(id);
        }
    }
}
