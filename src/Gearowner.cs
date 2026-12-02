using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "gearowner" (issue #147): a character's equipment is its owner's; every other copy puts back what the
    /// owner reported, once a second. This is the game-free part: telling "this copy undoes a change made here" from
    /// "this copy applies the owner's change", how often that is said per character, and the wording. Display only.
    /// </summary>
    public sealed class GearOwner
    {
        /// <summary>The same character is explained again after this long (repeated tries do not spam).</summary>
        public const double Seconds = 20;
        /// <summary>The game layer shows the line only when the player used the mouse at most this long before.</summary>
        public const double InputSeconds = 2.5;
        /// <summary>The game layer drops a line it could not show (screen busy) after this long.</summary>
        public const double HoldSeconds = 4;

        // What the owner wanted the last time this copy's character matched it: a difference from THAT list was made here.
        readonly Dictionary<string, string> _settled = new Dictionary<string, string>();
        readonly Dictionary<string, double> _saidAt = new Dictionary<string, double>();

        /// <summary>Changes made on this copy to another player's character that were put back.</summary>
        public int Undone { get; private set; }

        static string Key(IList<string> slots) { return string.Join("|", new List<string>(slots).ToArray()); }

        /// <summary>
        /// Before the owner's list is applied to a character of another player. True when the character had matched
        /// this very list before and differs now: the difference was made on this copy and is about to be undone.
        /// False when the owner's list is new (the owner changed something), when the character never matched it yet
        /// (an item still missing here), or when the slot layouts differ (left to the next save).
        /// </summary>
        public bool Undoes(string unitId, IList<string> wanted, IList<string> here)
        {
            if (string.IsNullOrEmpty(unitId) || wanted == null || here == null || wanted.Count != here.Count) return false;
            string want = Key(wanted);
            if (Key(here) == want) { _settled[unitId] = want; return false; }
            string settled;
#if COOP_MUT
            if (Mut.On("gearowner_new_list_undone") && _settled.ContainsKey(unitId)) { Undone++; return true; }
#endif
            if (!_settled.TryGetValue(unitId, out settled) || settled != want) return false;
            Undone++;
            return true;
        }

        /// <summary>True when a line for this character is due at <paramref name="now"/> (at most one in Seconds).</summary>
        public bool Due(string unitId, double now)
        {
            double at;
#if COOP_MUT
            if (!Mut.On("gearowner_due_always"))
#endif
            if (_saidAt.TryGetValue(unitId ?? "", out at) && now - at < Seconds) return false;
            _saidAt[unitId ?? ""] = now;
            return true;
        }

        /// <summary>A new session, or the character changed hands: nothing is known about it any more.</summary>
        public void Forget(string unitId = null)
        {
            if (unitId == null) { _settled.Clear(); _saidAt.Clear(); }
            else _settled.Remove(unitId);
        }

        /// <summary>The line for the screen.</summary>
        public static string Line(string unitName, string ownerName)
        {
            string who = string.IsNullOrEmpty(unitName) ? "That character" : unitName;
            string owner = string.IsNullOrEmpty(ownerName) ? "another player" : ownerName;
            return who + " is " + owner + "'s character: only they can change its equipment (the item is back in the shared inventory for them to put on)";
        }

        /// <summary>Game layer: was the difference the player's own doing (a mouse button released shortly before)?</summary>
        public static bool PlayerDidIt(double now, double inputAt) { return now - inputAt <= InputSeconds && now >= inputAt; }
    }
    /// <summary>
    /// Issue #382: one copy of an item, two wearers. The party inventory is shared and each player equips their own
    /// characters, so two players can put the same single item on two characters at the same moment; each copy then
    /// keeps its own wearer and the other's list can never be applied there. The host decides: when an owner's list
    /// names an item every copy of which the host already gives to another character, those slots are refused (the
    /// owner's copy takes the item off, with a line). Every copy also looks for the split itself: a character of this
    /// copy's player wearing an item that another character's list (as the host stands behind it) needs and cannot
    /// get here, for want of an unworn copy. That character takes it off (the later wearer, since the host refused the
    /// other order). Game-free; the session does the taking off through IGame.ApplyEquipment.
    /// </summary>
    public static class Wearer
    {
        /// <summary>A joined copy waits this long before its own character gives up an item on its own: the host's refusal or its corrected list normally settles it sooner.</summary>
        public const double ClientGraceSeconds = 5;
        /// <summary>The host's own character gives an item up only for a list the host accepted at most this long ago.</summary>
        public const double HostWindowSeconds = 10;

        /// <summary>One slot to give up: Item in Slot of UnitId, which Other (another party member) gets.</summary>
        public sealed class Pick
        {
            public string UnitId, Item, Other;
            public int Slot;
            public override string ToString() { return UnitId + "#" + Slot + "=" + Item + ">" + Other; }
        }

        static int Count(IDictionary<string, int> totals, string item) { int n; return totals != null && totals.TryGetValue(item, out n) ? n : 0; }

        /// <summary>
        /// Host, when the owner's new list for unitId arrives. others: for every other party member the list the host
        /// holds it to (an accepted owner's list, else what it wears on the host); totals: the host's party inventory
        /// (worn copies included). Returns the slots of wanted that cannot be given: the item's copies are all held by
        /// others. An item nobody else holds is never refused (missing here: left to the inventory sync, as before).
        /// </summary>
        public static List<Pick> Contested(string unitId, IList<string> wanted, IDictionary<string, List<string>> others, IDictionary<string, int> totals)
        {
            var refused = new List<Pick>();
            if (wanted == null || others == null) return refused;
            var seen = new HashSet<string>();
            foreach (string item in wanted)
            {
                if (string.IsNullOrEmpty(item) || !seen.Add(item)) continue;
                int held = 0;
                string by = null;
                foreach (var kv in others)
                {
                    if (kv.Key == unitId || kv.Value == null) continue;
                    int n = 0;
                    foreach (string g in kv.Value) if (g == item) n++;
                    if (n > 0 && (by == null || string.CompareOrdinal(kv.Key, by) < 0)) by = kv.Key;
                    held += n;
                }
                if (held == 0) continue;
                int allowed = Math.Max(0, Count(totals, item) - held);
#if COOP_MUT
                if (Mut.On("wearer_contested_ignores_others")) allowed = int.MaxValue;   // twin: the host accepts every list
#endif
                int kept = 0;
                for (int i = 0; i < wanted.Count; i++)
                {
                    if (wanted[i] != item) continue;
                    if (kept < allowed) { kept++; continue; }
                    refused.Add(new Pick { UnitId = unitId, Slot = i, Item = item, Other = by });
                }
            }
            return refused;
        }

        /// <summary>
        /// Every copy, once a second. mine: this copy's player's characters; worn: what every party member wears here;
        /// claims: for the other players' characters, the list their owner reported (through the host, which refused
        /// what it could not give); totals: this copy's party inventory, worn copies included. An item a claim names in
        /// a slot that does not hold it here, with fewer unworn copies here than such slots (copies a claimant wears in
        /// a slot its list empties count as unworn), is taken from this player's own characters, as many as are short.
        /// </summary>
        public static List<Pick> Yield(ICollection<string> mine, IDictionary<string, List<string>> worn, IDictionary<string, List<string>> claims, IDictionary<string, int> totals)
        {
            var picks = new List<Pick>();
            if (mine == null || worn == null || claims == null || totals == null) return picks;
            var demand = new Dictionary<string, int>();
            var freed = new Dictionary<string, int>();
            var claimant = new Dictionary<string, string>();
            foreach (var kv in claims.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                List<string> here;
                if (mine.Contains(kv.Key) || kv.Value == null || !worn.TryGetValue(kv.Key, out here) || here == null || here.Count != kv.Value.Count) continue;
                for (int i = 0; i < here.Count; i++)
                {
                    if (here[i] == kv.Value[i]) continue;
                    if (kv.Value[i] != "") { int d; demand.TryGetValue(kv.Value[i], out d); demand[kv.Value[i]] = d + 1; if (!claimant.ContainsKey(kv.Value[i])) claimant[kv.Value[i]] = kv.Key; }
                    if (here[i] != "") { int f; freed.TryGetValue(here[i], out f); freed[here[i]] = f + 1; }
                }
            }
            if (demand.Count == 0) return picks;
            var wornCount = new Dictionary<string, int>();
            foreach (var kv in worn)
                if (kv.Value != null)
                    foreach (string g in kv.Value) if (g != "") { int n; wornCount.TryGetValue(g, out n); wornCount[g] = n + 1; }
            foreach (var kv in demand.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                int w, f;
                wornCount.TryGetValue(kv.Key, out w); freed.TryGetValue(kv.Key, out f);
                int free = Count(totals, kv.Key) - w + f;
                int shortBy = kv.Value - Math.Max(0, free);
#if COOP_MUT
                if (Mut.On("wearer_yield_never")) shortBy = 0;   // twin: a split is never settled by this copy
#endif
                foreach (string u in mine.OrderBy(x => x, StringComparer.Ordinal))
                {
                    List<string> here;
                    if (shortBy <= 0 || !worn.TryGetValue(u, out here) || here == null) continue;
                    for (int i = here.Count - 1; i >= 0 && shortBy > 0; i--)
                        if (here[i] == kv.Key) { picks.Add(new Pick { UnitId = u, Slot = i, Item = kv.Key, Other = claimant[kv.Key] }); shortBy--; }
                }
            }
            return picks;
        }

        /// <summary>The list with the given slots emptied where they still hold that item (the owner may have moved on).</summary>
        public static List<string> Without(IList<string> here, IEnumerable<Pick> picks)
        {
            var list = new List<string>(here ?? new List<string>());
            foreach (Pick p in picks) if (p.Slot >= 0 && p.Slot < list.Count && list[p.Slot] == p.Item) list[p.Slot] = "";
            return list;
        }

        /// <summary>Host to the owner whose list was refused.</summary>
        public static string RefusedLine(string unitName, string otherName)
        {
            return (string.IsNullOrEmpty(unitName) ? "your character" : unitName) + " cannot wear that item: the host's game already has it on " + (string.IsNullOrEmpty(otherName) ? "another character" : otherName) + " (it was taken off and is back in the shared inventory)";
        }

        /// <summary>This copy took the item off its own character.</summary>
        public static string YieldLine(string unitName, string otherName)
        {
            return (string.IsNullOrEmpty(unitName) ? "Your character" : unitName) + " took off an item that " + (string.IsNullOrEmpty(otherName) ? "another character" : otherName) + " wears in the host's game (one copy, one wearer; it is back in the shared inventory)";
        }
    }
}
