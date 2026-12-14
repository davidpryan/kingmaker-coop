using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "wearer" (switch "wearer"), follow-up of the 2026-12-13 nightly (vendor-buyback, docs/progress/2026-12-14-vendor-buyback-setup.md):
    /// the host's game took an item out of a slot of a character another player owns (the host sold it; a script, a use or
    /// a trade can do the same), and that player's copy kept it on. Equipment follows the owner's copy (its list is the
    /// truth), so neither the host's equipment backstop nor the "eq" part of a catch-up took it off there: "DESYNC not
    /// mended by resending inv, eq". The same shape as the shared lessons' class 6 (a host-only event not forwarded): a
    /// change the host's game makes to state another copy is the truth for.
    ///
    /// Rule: the host remembers, per character of another player, which items of the owner's list it has had at least one
    /// copy of (worn copies count; the sell table counts, #39). When such an item has no copy left on the host at all, the
    /// host's game took it: the host empties those slots in the list it holds, relays the corrected list to every player,
    /// and tells the owner (the "equip.wearer" message with "gone"), again every ResendSeconds until the owner's list no
    /// longer names it or the host has a copy again (a lost message, a copy that was loading). An item the host never had
    /// (the owner's own pick-up still on its way) is left alone, as before. Second way (lessons 1): after a catch-up, the
    /// owner takes off items it wears of which the host's inventory has none (GoneHere). Game-free.
    /// </summary>
    public sealed class Geargone
    {
        /// <summary>The owner is told again this often while its list still names a gone item (seconds).</summary>
        public const double ResendSeconds = 10;

        readonly Dictionary<string, HashSet<string>> _had = new Dictionary<string, HashSet<string>>();
        readonly Dictionary<string, List<Wearer.Pick>> _pending = new Dictionary<string, List<Wearer.Pick>>();
        readonly Dictionary<string, double> _sentAt = new Dictionary<string, double>();

        static int Count(IDictionary<string, int> totals, string item) { int n; return totals != null && item != null && totals.TryGetValue(item, out n) ? n : 0; }

        /// <summary>Characters with a gone item the owner has not dropped from its list yet.</summary>
        public int PendingUnits { get { return _pending.Count; } }

        /// <summary>The slots still to be taken off on the owner's copy (empty when none).</summary>
        public List<Wearer.Pick> PendingOf(string unit)
        {
            List<Wearer.Pick> p;
            return unit != null && _pending.TryGetValue(unit, out p) ? new List<Wearer.Pick>(p) : new List<Wearer.Pick>();
        }

        /// <summary>
        /// Host, once a second. lists: the owners' lists the host holds for other players' characters; totals: the host's
        /// party inventory (worn copies included). Returns, per character, the slots whose item has just gone (no copy left
        /// on the host after it had one). Tables are kept only for the characters in lists, so they stay party-sized.
        /// </summary>
        public Dictionary<string, List<Wearer.Pick>> Look(IDictionary<string, List<string>> lists, IDictionary<string, int> totals)
        {
            var gone = new Dictionary<string, List<Wearer.Pick>>();
            if (lists == null || totals == null) return gone;
            foreach (string u in _had.Keys.Where(k => !lists.ContainsKey(k)).ToList()) _had.Remove(u);
            foreach (string u in _pending.Keys.Where(k => !lists.ContainsKey(k)).ToList()) { _pending.Remove(u); _sentAt.Remove(u); }
            foreach (var kv in lists)
            {
                if (kv.Key == null || kv.Value == null) continue;
                HashSet<string> had;
                if (!_had.TryGetValue(kv.Key, out had)) _had[kv.Key] = had = new HashSet<string>();
                var named = new HashSet<string>(kv.Value.Where(g => !string.IsNullOrEmpty(g)));
                had.RemoveWhere(g => !named.Contains(g));
                var picks = new List<Wearer.Pick>();
                for (int i = 0; i < kv.Value.Count; i++)
                {
                    string item = kv.Value[i];
                    if (string.IsNullOrEmpty(item)) continue;
                    if (Count(totals, item) > 0) { had.Add(item); continue; }
#if COOP_MUT
                    if (Mut.On("geargone_never")) continue;   // twin: the host never notices that its game took the item
#endif
                    if (had.Contains(item)) picks.Add(new Wearer.Pick { UnitId = kv.Key, Slot = i, Item = item });
                }
                if (picks.Count == 0) continue;
                foreach (Wearer.Pick p in picks) had.Remove(p.Item);
                gone[kv.Key] = picks;
                List<Wearer.Pick> pend;
                if (!_pending.TryGetValue(kv.Key, out pend)) _pending[kv.Key] = pend = new List<Wearer.Pick>();
                foreach (Wearer.Pick p in picks) if (!pend.Any(x => x.Slot == p.Slot && x.Item == p.Item)) pend.Add(p);
                _sentAt.Remove(kv.Key);   // due at once
            }
            return gone;
        }

        /// <summary>
        /// Host, when the owner's new list arrives: the slots of it that still name a pending gone item the host has no copy
        /// of (to refuse again). Pending slots the list no longer names, or whose item the host has again, are forgotten.
        /// </summary>
        public List<Wearer.Pick> OnOwnerList(string unit, IList<string> list, IDictionary<string, int> totals)
        {
            var again = new List<Wearer.Pick>();
            List<Wearer.Pick> pend;
            if (unit == null || !_pending.TryGetValue(unit, out pend)) return again;
            var keep = new List<Wearer.Pick>();
            foreach (Wearer.Pick p in pend)
            {
                if (list == null || Count(totals, p.Item) > 0 || !list.Contains(p.Item)) continue;
                keep.Add(p);
                for (int i = 0; i < list.Count; i++) if (list[i] == p.Item && !again.Any(x => x.Slot == i)) again.Add(new Wearer.Pick { UnitId = unit, Slot = i, Item = p.Item });
            }
            if (keep.Count == 0) { _pending.Remove(unit); _sentAt.Remove(unit); }
            else _pending[unit] = keep;
            return again;
        }

        /// <summary>Host: characters whose owner should be told (again) now.</summary>
        public List<string> Due(double now)
        {
            var due = new List<string>();
            foreach (var kv in _pending)
            {
                double at;
                if (kv.Value.Count > 0 && (!_sentAt.TryGetValue(kv.Key, out at) || now - at >= ResendSeconds)) due.Add(kv.Key);
            }
            return due;
        }

        public void Sent(string unit, double now) { if (unit != null) _sentAt[unit] = now; }

        public void Clear() { _had.Clear(); _pending.Clear(); _sentAt.Clear(); }

        /// <summary>
        /// Owner, after a catch-up from the host: the slots of its own character that hold an item of which the host's
        /// inventory has no copy at all, except items kept for a pick-up still on its way (keep).
        /// </summary>
        public static List<Wearer.Pick> GoneHere(string unit, IList<string> worn, IDictionary<string, int> hostTotals, ICollection<string> keep)
        {
            var picks = new List<Wearer.Pick>();
            if (worn == null || hostTotals == null) return picks;
            for (int i = 0; i < worn.Count; i++)
            {
                string item = worn[i];
                if (string.IsNullOrEmpty(item) || Count(hostTotals, item) > 0 || (keep != null && keep.Contains(item))) continue;
                picks.Add(new Wearer.Pick { UnitId = unit, Slot = i, Item = item });
            }
            return picks;
        }

        /// <summary>The owner's line when its character takes off an item the host's game no longer has.</summary>
        public static string Line(string unitName)
        {
            return (string.IsNullOrEmpty(unitName) ? "Your character" : unitName) + " took off an item the host's game no longer has (sold, used or taken by the story there)";
        }
    }
}
