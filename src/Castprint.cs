using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KingmakerCoop
{
    // Thread "castcheck" (issue #89, step 1 of #18): the texts the state check compares for one party member's
    // ability uses, spell slots and known spells (game-free half). Report only: the keys start with "info.", so a
    // difference is listed with both values and nothing is corrected or reloaded.
    //
    //   res              <resource blueprint name>=<amount>,...        sorted by name; "none" without resources
    //   slots.<book>     sp=<l1>/<l2>/...                              spontaneous book: casts left per spell level 1-9
    //                    mem=<ready>.<filled>/... #<hash>              prepared book: per spell level 1-9 the slots that
    //                                                                  hold a spell and are ready, and the slots that hold
    //                                                                  a spell; the hash is over what is in the slots
    //   known.<book>     <count>:<hash>                                the known spells (level and blueprint guid)
    //
    // Levels after the last one that is not 0 are left out (at least level 1 is written). Every text is the same
    // whatever order the game hands the entries over in: names are sorted and the hashes are order-free (Bag).
    // Cantrips (level 0) are not counted in the slots: they are never spent. No game, Unity or Steam types here.
    public static class Castprint
    {
        /// <summary>The value of every key while the party is in combat (a cast in flight would differ on every check).</summary>
        public const string Combat = "combat";
        public const string NoResources = "none";

        /// <summary>"name=amount,..." sorted by name (then amount); "none" when there are none.</summary>
        public static string Resources(IEnumerable<KeyValuePair<string, int>> amounts)
        {
            var list = new List<KeyValuePair<string, int>>();
            if (amounts != null) foreach (KeyValuePair<string, int> kv in amounts) list.Add(new KeyValuePair<string, int>(kv.Key ?? "", kv.Value));
            if (list.Count == 0) return NoResources;
            list.Sort((x, y) => { int c = string.CompareOrdinal(x.Key, y.Key); return c != 0 ? c : x.Value.CompareTo(y.Value); });
            var sb = new StringBuilder();
            foreach (KeyValuePair<string, int> kv in list)
            {
                if (sb.Length > 0) sb.Append(',');
                sb.Append(kv.Key).Append('=').Append(kv.Value.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        /// <summary>"sp=l1/l2/...": casts left per spell level. perLevel is indexed by spell level (index 0, cantrips, is not written).</summary>
        public static string Spontaneous(IList<int> perLevel)
        {
            int last = LastUsed(perLevel, null);
            var sb = new StringBuilder("sp=");
            for (int level = 1; level <= last; level++)
            {
                if (level > 1) sb.Append('/');
                sb.Append(At(perLevel, level).ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        /// <summary>
        /// "mem=ready.filled/... #hash": per spell level the prepared slots that are ready and the slots that hold a
        /// spell. Both lists are indexed by spell level (index 0 is not written). prepared is the order-free hash of
        /// what the slots hold (see Bag); null leaves the hash out.
        /// </summary>
        public static string Memorized(IList<int> ready, IList<int> filled, Bag prepared)
        {
            int last = LastUsed(ready, filled);
            var sb = new StringBuilder("mem=");
            for (int level = 1; level <= last; level++)
            {
                if (level > 1) sb.Append('/');
                sb.Append(At(ready, level).ToString(CultureInfo.InvariantCulture)).Append('.').Append(At(filled, level).ToString(CultureInfo.InvariantCulture));
            }
            if (prepared != null) sb.Append(" #").Append(prepared.Hash);
            return sb.ToString();
        }

        /// <summary>"count:hash" of the known spells added to the bag.</summary>
        public static string Known(Bag known)
        {
            return known == null ? "0:" + new Bag().Hash : known.Count.ToString(CultureInfo.InvariantCulture) + ":" + known.Hash;
        }

        /// <summary>The bot's one-line result: "res &lt;hash&gt; slots &lt;hash&gt; known &lt;hash&gt;" (for expect-same res 5).</summary>
        public static string Print(string res, IEnumerable<string> slots, IEnumerable<string> known)
        {
            return "res " + Hash(new[] { res ?? "" }) + " slots " + Hash(slots) + " known " + Hash(known);
        }

        /// <summary>A short hash of the texts in the order given (8 hex digits).</summary>
        public static string Hash(IEnumerable<string> parts)
        {
            unchecked
            {
                uint h = 2166136261;
                if (parts != null)
                    foreach (string part in parts) { h = Fold(h, part); h ^= 31; h *= 16777619; }
                return h.ToString("x8");
            }
        }

        static uint Fold(uint h, string text)
        {
            unchecked
            {
                if (text != null) for (int i = 0; i < text.Length; i++) { h ^= text[i]; h *= 16777619; }
                return h;
            }
        }

        static int At(IList<int> list, int index) { return list != null && index < list.Count ? list[index] : 0; }

        static int LastUsed(IList<int> a, IList<int> b)
        {
            int last = 1;
            for (int level = 1; level <= 9; level++) if (At(a, level) != 0 || At(b, level) != 0) last = level;
            return last;
        }

        /// <summary>
        /// An order-free hash of (number, text) entries: each entry is hashed by itself and the results are summed and
        /// xored, so no sorting and no list is needed and the game's own order does not matter. The same entry twice
        /// counts twice.
        /// </summary>
        public sealed class Bag
        {
            uint _sum, _xor;
            public int Count { get; private set; }

            public void Add(int number, string text) { Add(number, text, 0); }

            public void Add(int number, string text, int flag)
            {
                unchecked
                {
                    uint h = 2166136261;
                    h ^= (uint)number; h *= 16777619;
                    h ^= (uint)flag; h *= 16777619;
                    h = Fold(h, text);
                    h ^= h >> 15; h *= 2246822519; h ^= h >> 13;   // spread, so that sums of near-equal entries do not cancel
                    _sum += h; _xor ^= h * 31 + 7;
                    Count++;
                }
            }

            public string Hash
            {
                get { unchecked { return (_sum ^ (_xor * 16777619) ^ ((uint)Count * 2654435761)).ToString("x8"); } }
            }
        }
    }
}
