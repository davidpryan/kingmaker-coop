using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KingmakerCoop
{
    // Thread "spelltag" (issue #88, step 1 of #16): the one shared text format for spells (game-free).
    //
    // Used by the cast relay (#16), spell preparation (#15), scroll copying (#17) and the slot checks (#18), so that
    // they do not each invent a format. Nothing here sends or changes anything; it only writes and reads strings.
    //
    //   SpellRef    <blueprint guid>                         a plain spell
    //               <guid>*<mask>*<cost>*<heighten>          the same with metamagic (decimal; only when one is not 0)
    //                 mask     = the game's Metamagic flags (Empower=1, Maximize=2, Quicken=4, Extend=8, Heighten=16, Reach=32)
    //                 cost     = MetamagicData.SpellLevelCost
    //                 heighten = MetamagicData.HeightenLevel
    //                 (the game compares all three when it looks for the prepared slot, so all three travel)
    //   cast tag    spell:<book guid>:<mask>*<cost>*<heighten>:<SpellRef of ConvertedFrom, or ->
    //                 carried in CommandMsg.SpellbookGuid, like the "item:" tag. The book may be empty (an ability
    //                 that is in no spellbook). A plain cast (no metamagic, no ConvertedFrom) is never tagged: it
    //                 keeps the bare book guid, so the common case and older copies are unchanged.
    //   SlotAddr    <SpellLevel>.<(int)SpellSlotType>.<Index>      one prepared slot
    //   PrepTable   <addr>=<SpellRef or ->,...                     sorted by addr; "-" is an empty slot
    //   CustomList  <level>=<SpellRef>,...                         the metamagic spells written in a book
    //
    // Every parser ignores unknown trailing fields (a later step can add one without breaking older copies) and
    // answers false or null on bad input; nothing here throws. No game, Unity or Steam types.

    /// <summary>A spell: its blueprint guid and, if any, its metamagic numbers.</summary>
    public sealed class SpellRef : IEquatable<SpellRef>
    {
        public readonly string Guid;
        public readonly int Mask, Cost, Heighten;

        public SpellRef(string guid, int mask = 0, int cost = 0, int heighten = 0)
        {
            Guid = guid ?? ""; Mask = mask; Cost = cost; Heighten = heighten;
        }

        public bool HasMetamagic { get { return Mask != 0 || Cost != 0 || Heighten != 0; } }

        /// <summary>"guid" or "guid*mask*cost*heighten".</summary>
        public string Encode()
        {
            return HasMetamagic ? Guid + "*" + Spelltag.Meta(Mask, Cost, Heighten) : Guid;
        }

        /// <summary>The text for a spell that may be missing: "-" for null.</summary>
        public static string EncodeOrNone(SpellRef r) { return r == null ? Spelltag.None : r.Encode(); }

        public static bool TryParse(string text, out SpellRef result)
        {
            result = null;
            if (string.IsNullOrEmpty(text)) return false;
            string[] f = text.Split('*');
            if (!Spelltag.IsName(f[0])) return false;
            if (f.Length == 1) { result = new SpellRef(f[0]); return true; }
            int mask, cost, heighten;
            if (f.Length < 4 || !Spelltag.Number(f[1], out mask) || !Spelltag.Number(f[2], out cost) || !Spelltag.Number(f[3], out heighten)) return false;
            result = new SpellRef(f[0], mask, cost, heighten);
            return true;
        }

        /// <summary>Like TryParse, but "-" is a valid answer meaning "no spell" (result null).</summary>
        public static bool TryParseOrNone(string text, out SpellRef result)
        {
            result = null;
            return text == Spelltag.None || TryParse(text, out result);
        }

        public bool Equals(SpellRef o)
        {
            return (object)o != null && string.Equals(Guid, o.Guid, StringComparison.Ordinal) && Mask == o.Mask && Cost == o.Cost && Heighten == o.Heighten;
        }
        public override bool Equals(object o) { return Equals(o as SpellRef); }
        public override int GetHashCode() { return StringComparer.Ordinal.GetHashCode(Guid) ^ (Mask * 31 + Cost * 961 + Heighten * 29791); }
        public override string ToString() { return Encode(); }

        /// <summary>Equality that takes null on either side (two empty slots are the same).</summary>
        public static bool Same(SpellRef a, SpellRef b) { return (object)a == null ? (object)b == null : a.Equals(b); }
    }

    /// <summary>What a tagged cast order says beyond the cast blueprint.</summary>
    public sealed class CastTag
    {
        /// <summary>The spellbook's blueprint guid; "" for an ability that is in no spellbook.</summary>
        public string Book = "";
        public int Mask, Cost, Heighten;
        /// <summary>The spell the cast was converted from (a variant's parent, a spontaneous conversion's slot); null if none.</summary>
        public SpellRef From;
    }

    /// <summary>One prepared slot: spell level, slot type (the game's SpellSlotType as a number) and index.</summary>
    public struct SlotAddr : IEquatable<SlotAddr>, IComparable<SlotAddr>
    {
        public readonly int Level, Type, Index;
        public SlotAddr(int level, int type, int index) { Level = level; Type = type; Index = index; }

        public string Encode()
        {
            return Level.ToString(CultureInfo.InvariantCulture) + "." + Type.ToString(CultureInfo.InvariantCulture) + "." + Index.ToString(CultureInfo.InvariantCulture);
        }

        public static bool TryParse(string text, out SlotAddr result)
        {
            result = default(SlotAddr);
            if (string.IsNullOrEmpty(text)) return false;
            string[] f = text.Split('.');
            int level, type, index;
            if (f.Length < 3 || !Spelltag.Number(f[0], out level) || !Spelltag.Number(f[1], out type) || !Spelltag.Number(f[2], out index)) return false;
            result = new SlotAddr(level, type, index);
            return true;
        }

        public bool Equals(SlotAddr o) { return Level == o.Level && Type == o.Type && Index == o.Index; }
        public override bool Equals(object o) { return o is SlotAddr && Equals((SlotAddr)o); }
        public override int GetHashCode() { return Level * 1000003 + Type * 1009 + Index; }
        public int CompareTo(SlotAddr o)
        {
            if (Level != o.Level) return Level.CompareTo(o.Level);
            if (Type != o.Type) return Type.CompareTo(o.Type);
            return Index.CompareTo(o.Index);
        }
        public override string ToString() { return Encode(); }
    }

    /// <summary>The cast tag and the helpers the formats share.</summary>
    public static class Spelltag
    {
        public const string CastPrefix = "spell:";
        /// <summary>The text for "no spell" (an empty slot, no ConvertedFrom).</summary>
        public const string None = "-";

        /// <summary>
        /// #325: the reasons a tagged cast was not found are written for the host ("on the host", "the host's
        /// character"). A joined copy replaying another player's cast (three or more players) fails to find it on
        /// its own copy: there the same reason names "this copy". On the host (<paramref name="onHost"/>) unchanged.
        /// </summary>
        public static string WhereFound(string why, bool onHost)
        {
            if (onHost || string.IsNullOrEmpty(why)) return why;
            return why.Replace("the host's ", "this copy's ").Replace(" on the host", " on this copy");
        }

        /// <summary>True for a "spell:" tag; false for a bare book guid, an "item:" tag, "" or null.</summary>
        public static bool IsSpellTag(string spellbookField)
        {
            return spellbookField != null && spellbookField.StartsWith(CastPrefix, StringComparison.Ordinal);
        }

        /// <summary>
        /// What to put in CommandMsg.SpellbookGuid. A plain cast (no metamagic, no source spell) gives the bare book
        /// guid ("" without a book), exactly what was sent before this format existed; anything else gives the tag.
        /// </summary>
        public static string EncodeCastTag(string bookGuid, int mask, int cost, int heighten, SpellRef from)
        {
            string book = bookGuid ?? "";
            if (mask == 0 && cost == 0 && heighten == 0 && from == null) return book;
            return CastPrefix + book + ":" + Meta(mask, cost, heighten) + ":" + SpellRef.EncodeOrNone(from);
        }

        /// <summary>Reads a "spell:" tag. False (and null) for anything else, including a bare book guid.</summary>
        public static bool TryParseCastTag(string spellbookField, out CastTag tag)
        {
            tag = null;
            if (!IsSpellTag(spellbookField)) return false;
            string[] f = spellbookField.Split(':');
            if (f.Length < 4) return false;
            if (f[1].Length > 0 && !IsName(f[1])) return false;
            string[] m = f[2].Split('*');
            int mask, cost, heighten;
            if (m.Length < 3 || !Number(m[0], out mask) || !Number(m[1], out cost) || !Number(m[2], out heighten)) return false;
            SpellRef from;
            if (!SpellRef.TryParseOrNone(f[3], out from)) return false;
            tag = new CastTag { Book = f[1], Mask = mask, Cost = cost, Heighten = heighten, From = from };
            return true;
        }

        internal static string Meta(int mask, int cost, int heighten)
        {
            return mask.ToString(CultureInfo.InvariantCulture) + "*" + cost.ToString(CultureInfo.InvariantCulture) + "*" + heighten.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>A non-negative decimal number, digits only.</summary>
        internal static bool Number(string text, out int value)
        {
            value = 0;
            if (string.IsNullOrEmpty(text) || text.Length > 9) return false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c < '0' || c > '9') { value = 0; return false; }
                value = value * 10 + (c - '0');
            }
            return true;
        }

        /// <summary>A guid-like name: not empty, not "-", only letters, digits, '-' and '_' (so no separator of any format).</summary>
        internal static bool IsName(string text)
        {
            if (string.IsNullOrEmpty(text) || text == None) return false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '-' || c == '_';
                if (!ok) return false;
            }
            return true;
        }
    }

    /// <summary>The prepared slots of one spellbook: slot address -> spell (null for an empty slot).</summary>
    public static class PrepTable
    {
        /// <summary>"addr=ref,addr=-,..." sorted by address; "" for an empty or null table.</summary>
        public static string Encode(IDictionary<SlotAddr, SpellRef> table)
        {
            if (table == null || table.Count == 0) return "";
            var addrs = new List<SlotAddr>(table.Keys);
            addrs.Sort();
            var sb = new StringBuilder();
            foreach (SlotAddr a in addrs)
            {
                if (sb.Length > 0) sb.Append(',');
                sb.Append(a.Encode()).Append('=').Append(SpellRef.EncodeOrNone(table[a]));
            }
            return sb.ToString();
        }

        /// <summary>Reads a table. "" is an empty table; null, a bad entry or the same address twice gives null.</summary>
        public static Dictionary<SlotAddr, SpellRef> Parse(string text)
        {
            if (text == null) return null;
            var table = new Dictionary<SlotAddr, SpellRef>();
            if (text.Length == 0) return table;
            foreach (string entry in text.Split(','))
            {
                string[] f = entry.Split('=');
                SlotAddr addr; SpellRef spell;
                if (f.Length < 2 || !SlotAddr.TryParse(f[0], out addr) || !SpellRef.TryParseOrNone(f[1], out spell)) return null;
                if (table.ContainsKey(addr)) return null;
                table[addr] = spell;
            }
            return table;
        }

        /// <summary>
        /// The addresses where the two tables differ, sorted: another spell (or metamagic) in the slot, a slot only
        /// in a, a slot only in b. A slot that is empty in one table and missing in the other also differs. A null
        /// table counts as empty.
        /// </summary>
        public static List<SlotAddr> Diff(IDictionary<SlotAddr, SpellRef> a, IDictionary<SlotAddr, SpellRef> b)
        {
            var differing = new List<SlotAddr>();
            if (a != null)
                foreach (KeyValuePair<SlotAddr, SpellRef> kv in a)
                {
                    SpellRef other;
                    if (b == null || !b.TryGetValue(kv.Key, out other) || !SpellRef.Same(kv.Value, other)) differing.Add(kv.Key);
                }
            if (b != null)
                foreach (KeyValuePair<SlotAddr, SpellRef> kv in b)
                    if (a == null || !a.ContainsKey(kv.Key)) differing.Add(kv.Key);
            differing.Sort();
            return differing;
        }
    }

    /// <summary>Thread "spellprep" (#198, step 1 of #15): a list of slot addresses, "addr,addr,..." sorted (the second slots of two-slot spells).</summary>
    public static class SlotList
    {
        public static string Encode(IEnumerable<SlotAddr> addrs)
        {
            if (addrs == null) return "";
            var list = new List<SlotAddr>(addrs);
            list.Sort();
            var sb = new StringBuilder();
            foreach (SlotAddr a in list)
            {
                if (sb.Length > 0) sb.Append(',');
                sb.Append(a.Encode());
            }
            return sb.ToString();
        }

        /// <summary>Reads a list. "" or null is an empty list (an older copy sends none); a bad entry gives null.</summary>
        public static HashSet<SlotAddr> Parse(string text)
        {
            var set = new HashSet<SlotAddr>();
            if (string.IsNullOrEmpty(text)) return set;
            foreach (string entry in text.Split(','))
            {
                SlotAddr a;
                if (!SlotAddr.TryParse(entry, out a)) return null;
                set.Add(a);
            }
            return set;
        }
    }

    /// <summary>
    /// Thread "spellprep" (#198, step 1 of #15): which spellbooks changed and have been quiet long enough to send.
    /// A book is touched on every change; it is due once nothing touched it for QuietSeconds, so a burst of clicks
    /// in the spellbook window gives one message with the final table. Game-free; the caller supplies the clock.
    /// </summary>
    public sealed class PrepDebounce
    {
        public const double QuietSeconds = 1.0;
        readonly Dictionary<string, double> _touched = new Dictionary<string, double>(StringComparer.Ordinal);

        public int Count { get { return _touched.Count; } }
        public bool Pending(string key) { return key != null && _touched.ContainsKey(key); }
        public void Touch(string key, double now) { if (!string.IsNullOrEmpty(key)) _touched[key] = now; }
        public void Clear() { _touched.Clear(); }

        /// <summary>The keys quiet for QuietSeconds (or touched "in the future": the clock was reset), sorted; they are forgotten.</summary>
        public List<string> Due(double now)
        {
            var due = new List<string>();
            if (_touched.Count == 0) return due;
            foreach (KeyValuePair<string, double> kv in _touched)
                if (now - kv.Value >= QuietSeconds || now < kv.Value) due.Add(kv.Key);
            foreach (string key in due) _touched.Remove(key);
            due.Sort(string.CompareOrdinal);
            return due;
        }
    }

    /// <summary>Thread "spellprep" (#199, step 2 of #15): one change to a spellbook's prepared slots.</summary>
    public sealed class PrepStep
    {
        public const int Swap = 0, Forget = 1, Memorize = 2;
        public readonly int Kind;
        public readonly SlotAddr A, B;      // B: the other slot of a swap
        public readonly SpellRef Spell;     // the spell to memorize
        public PrepStep(int kind, SlotAddr a, SlotAddr b, SpellRef spell) { Kind = kind; A = a; B = b; Spell = spell; }
        public override string ToString()
        {
            return Kind == Swap ? "swap " + A.Encode() + " " + B.Encode() : Kind == Forget ? "forget " + A.Encode() : "memorize " + A.Encode() + " " + SpellRef.EncodeOrNone(Spell);
        }
    }

    /// <summary>
    /// Thread "spellprep" (#199, step 2 of #15): how a copy makes its prepared table match another copy's, and when
    /// the host may do so for a player. Game-free, so both rules are tested without the game:
    /// an identical table gives no step (memorizing again would spend a ready slot), and a table from a player who
    /// does not own the character is refused before anything is planned.
    /// </summary>
    public static class PrepPlan
    {
        /// <summary>True when the sender is the player who controls the character.</summary>
        public static bool SenderOwns(int owner, int fromPlayer) { return owner == fromPlayer; }

        /// <summary>
        /// Host: why a player's table is not applied, or null when it may be. The owner is asked first: no other
        /// answer is given for a character the sender does not control.
        /// </summary>
        public static string Refusal(int owner, int fromPlayer, bool switchOn, bool inGame, bool bookFound, bool spontaneous, bool inCombat)
        {
#if COOP_MUT
            if (!Mut.On("prepplan_owner_ignored"))
#endif
            if (!SenderOwns(owner, fromPlayer)) return "not your character";
            if (!switchOn) return "the host has 'Host applies your spell preparation' switched off";
            if (!inGame) return "the host was saving or loading; change a slot again to resend";
            if (!bookFound) return "that character or spellbook is not there on the host";
            if (spontaneous) return "that spellbook does not prepare spells";
            if (inCombat) return "the host's game is in combat; prepare again after the fight";
            return null;
        }

        /// <summary>
        /// The steps that turn <paramref name="have"/> into <paramref name="want"/>: swaps first (a spell moved to
        /// another slot of the same level and type keeps its ready state), then every forget, then every memorize,
        /// each group sorted by address. Only slots BOTH tables have are touched; <paramref name="oneSided"/> counts
        /// the differing slots only one table has. The slots in <paramref name="linked"/> (the wanting copy's second
        /// slots of two-slot spells; may be null) are left to the game, which fills them with the first slot.
        /// Equal tables give an empty list.
        /// </summary>
        public static List<PrepStep> Make(IDictionary<SlotAddr, SpellRef> have, IDictionary<SlotAddr, SpellRef> want, ICollection<SlotAddr> linked, out int oneSided)
        {
            var steps = new List<PrepStep>();
            oneSided = 0;
            if (have == null || want == null) return steps;
            var todo = new List<SlotAddr>();
            foreach (SlotAddr a in PrepTable.Diff(have, want))
            {
                if (!have.ContainsKey(a) || !want.ContainsKey(a)) { oneSided++; continue; }
                if (linked != null && linked.Contains(a)) continue;
                todo.Add(a);
            }
            var swapped = new HashSet<SlotAddr>();
            for (int i = 0; i < todo.Count; i++)
            {
                SlotAddr a = todo[i];
                if (swapped.Contains(a)) continue;
                for (int j = i + 1; j < todo.Count; j++)
                {
                    SlotAddr b = todo[j];
                    if (swapped.Contains(b) || a.Level != b.Level || a.Type != b.Type) continue;
                    if (!SpellRef.Same(have[a], want[b]) || !SpellRef.Same(have[b], want[a])) continue;
                    steps.Add(new PrepStep(PrepStep.Swap, a, b, null));
                    swapped.Add(a); swapped.Add(b);
                    break;
                }
            }
            foreach (SlotAddr a in todo)
                if (!swapped.Contains(a) && have[a] != null) steps.Add(new PrepStep(PrepStep.Forget, a, a, null));
            foreach (SlotAddr a in todo)
                if (!swapped.Contains(a) && want[a] != null) steps.Add(new PrepStep(PrepStep.Memorize, a, a, want[a]));
            return steps;
        }

        /// <summary>The table after the steps (one-slot spells; for the tests and for logging what is expected).</summary>
        public static Dictionary<SlotAddr, SpellRef> After(IDictionary<SlotAddr, SpellRef> have, IEnumerable<PrepStep> steps)
        {
            var t = new Dictionary<SlotAddr, SpellRef>();
            if (have != null) foreach (KeyValuePair<SlotAddr, SpellRef> kv in have) t[kv.Key] = kv.Value;
            if (steps != null)
                foreach (PrepStep s in steps)
                {
                    if (s == null || !t.ContainsKey(s.A)) continue;
                    if (s.Kind == PrepStep.Swap) { if (!t.ContainsKey(s.B)) continue; SpellRef x = t[s.A]; t[s.A] = t[s.B]; t[s.B] = x; }
                    else if (s.Kind == PrepStep.Forget) t[s.A] = null;
                    else if (s.Kind == PrepStep.Memorize) t[s.A] = s.Spell;
                }
            return t;
        }
    }

    /// <summary>
    /// Thread "spellprep" (#223, step 3 of #15): which written (metamagic) spells a copy adds and removes so that its
    /// list matches another copy's. The same spell may be written twice, so the lists are compared as bags.
    /// </summary>
    public static class CustomPlan
    {
        /// <summary>More written spells than this in one list: not applied (a real book has a few dozen at most).</summary>
        public const int MaxEntries = 300;

        /// <summary>A written spell a copy may be asked to add: metamagic of some kind, level 0-9, cost and heighten 0-9.</summary>
        public static bool Sane(int level, SpellRef r)
        {
            return r != null && r.HasMetamagic && level >= 0 && level <= 9 && r.Cost >= 0 && r.Cost <= 9 && r.Heighten >= 0 && r.Heighten <= 9 && r.Mask >= 0 && r.Mask < 0x10000;
        }

        /// <summary>Fills <paramref name="add"/> and <paramref name="remove"/> (both sorted like CustomList); equal lists leave both empty. A null list counts as empty.</summary>
        public static void Make(IEnumerable<KeyValuePair<int, SpellRef>> have, IEnumerable<KeyValuePair<int, SpellRef>> want, List<KeyValuePair<int, SpellRef>> add, List<KeyValuePair<int, SpellRef>> remove)
        {
            var count = new Dictionary<string, int>(StringComparer.Ordinal);
            var byKey = new Dictionary<string, KeyValuePair<int, SpellRef>>(StringComparer.Ordinal);
            if (want != null)
                foreach (KeyValuePair<int, SpellRef> kv in want)
                {
                    if (kv.Value == null) continue;
                    string key = Key(kv); int n; count.TryGetValue(key, out n); count[key] = n + 1; byKey[key] = kv;
                }
            if (have != null)
                foreach (KeyValuePair<int, SpellRef> kv in have)
                {
                    if (kv.Value == null) continue;
                    string key = Key(kv); int n; count.TryGetValue(key, out n); count[key] = n - 1; byKey[key] = kv;
                }
            var keys = new List<string>(count.Keys);
            keys.Sort((x, y) => byKey[x].Key != byKey[y].Key ? byKey[x].Key.CompareTo(byKey[y].Key) : string.CompareOrdinal(x, y));
            foreach (string key in keys)
            {
                for (int i = count[key]; i > 0; i--) add.Add(byKey[key]);
                for (int i = count[key]; i < 0; i++) remove.Add(byKey[key]);
            }
        }

        static string Key(KeyValuePair<int, SpellRef> kv) { return kv.Key.ToString(CultureInfo.InvariantCulture) + "=" + kv.Value.Encode(); }
    }

    /// <summary>Thread "copyitem" (#90): one spell a spellbook gained (a copied scroll): the book's guid, the spell level, the spell's guid.</summary>
    public sealed class LearnedSpell
    {
        public readonly string Book, Spell;
        public readonly int Level;
        public LearnedSpell(string book, int level, string spell) { Book = book ?? ""; Level = level; Spell = spell ?? ""; }
        public string Encode() { return Book + "@" + Level.ToString(CultureInfo.InvariantCulture) + "@" + Spell; }
    }

    /// <summary>The spells a copied scroll taught: "&lt;book guid&gt;@&lt;level&gt;@&lt;spell guid&gt;,...".</summary>
    public static class LearnedList
    {
        /// <summary>The entries in the order given; "" for none or null. Null entries are left out.</summary>
        public static string Encode(IEnumerable<LearnedSpell> spells)
        {
            var sb = new StringBuilder();
            if (spells != null)
                foreach (LearnedSpell l in spells)
                {
                    if (l == null) continue;
                    if (sb.Length > 0) sb.Append(',');
                    sb.Append(l.Encode());
                }
            return sb.ToString();
        }

        /// <summary>Reads a list. "" is an empty list; null or a bad entry gives null. Unknown trailing fields of an entry are ignored.</summary>
        public static List<LearnedSpell> Parse(string text)
        {
            if (text == null) return null;
            var list = new List<LearnedSpell>();
            if (text.Length == 0) return list;
            foreach (string entry in text.Split(','))
            {
                string[] f = entry.Split('@');
                int level;
                if (f.Length < 3 || !Spelltag.IsName(f[0]) || !Spelltag.Number(f[1], out level) || !Spelltag.IsName(f[2])) return null;
                list.Add(new LearnedSpell(f[0], level, f[2]));
            }
            return list;
        }

        /// <summary>The entries of <paramref name="after"/> that are not in <paramref name="before"/> (same book, level and spell), in after's order, each once.</summary>
        public static List<LearnedSpell> Added(IEnumerable<LearnedSpell> before, IEnumerable<LearnedSpell> after)
        {
            var had = new HashSet<string>(StringComparer.Ordinal);
            if (before != null) foreach (LearnedSpell l in before) if (l != null) had.Add(l.Encode());
            var added = new List<LearnedSpell>();
            if (after != null) foreach (LearnedSpell l in after) if (l != null && had.Add(l.Encode())) added.Add(l);
            return added;
        }
    }

    /// <summary>The custom (metamagic) spells written in one spellbook: (spell level, spell) pairs.</summary>
    public static class CustomList
    {
        /// <summary>"level=ref,..." sorted by level, then by the spell's text; "" for none. Null spells are left out.</summary>
        public static string Encode(IEnumerable<KeyValuePair<int, SpellRef>> spells)
        {
            if (spells == null) return "";
            var entries = new List<KeyValuePair<int, string>>();
            foreach (KeyValuePair<int, SpellRef> kv in spells)
                if (kv.Value != null) entries.Add(new KeyValuePair<int, string>(kv.Key, kv.Value.Encode()));
            entries.Sort((x, y) => x.Key != y.Key ? x.Key.CompareTo(y.Key) : string.CompareOrdinal(x.Value, y.Value));
            var sb = new StringBuilder();
            foreach (KeyValuePair<int, string> e in entries)
            {
                if (sb.Length > 0) sb.Append(',');
                sb.Append(e.Key.ToString(CultureInfo.InvariantCulture)).Append('=').Append(e.Value);
            }
            return sb.ToString();
        }

        /// <summary>Reads a list (the same spell may be there twice). "" is an empty list; null or a bad entry gives null.</summary>
        public static List<KeyValuePair<int, SpellRef>> Parse(string text)
        {
            if (text == null) return null;
            var list = new List<KeyValuePair<int, SpellRef>>();
            if (text.Length == 0) return list;
            foreach (string entry in text.Split(','))
            {
                string[] f = entry.Split('=');
                int level; SpellRef spell;
                if (f.Length < 2 || !Spelltag.Number(f[0], out level) || !SpellRef.TryParse(f[1], out spell)) return null;
                list.Add(new KeyValuePair<int, SpellRef>(level, spell));
            }
            return list;
        }
    }

    /// <summary>One spell a copy's spellbook could cast: a prepared slot's spell, a custom (metamagic) spell or a known spell.</summary>
    public sealed class SpellCandidate
    {
        public SpellRef Spell;
        /// <summary>SpellPick.Slot, Custom or Known.</summary>
        public int Source;
        /// <summary>A prepared slot that is not spent (SpellSlot.Available). Custom and known spells: unused.</summary>
        public bool Available;
        public SpellCandidate(SpellRef spell, int source, bool available = true) { Spell = spell; Source = source; Available = available; }
    }

    /// <summary>
    /// Thread "spellcast" (step 2 of #16): what a cast order's spellbook field says, and which of a copy's own spells
    /// a wanted spell stands for. Game-free, so the choice is tested without the game; GameBridge.Spellcast.cs
    /// builds the candidates from the real spellbook and turns the index back into the game's own object.
    /// </summary>
    public static class SpellPick
    {
        public const int Slot = 0, Custom = 1, Known = 2;

        /// <summary>
        /// The spellbook field of a cast order. With the switch off or for a plain cast it is the bare book guid
        /// ("" without a book), exactly as before these steps. A spellbook spell with metamagic gets the "spell:" tag
        /// (step 2 of #16). A cast made from another spell or ability (<paramref name="from"/>: a variant's parent,
        /// the spell a spontaneous conversion spends; step 3 of #16) gets the tag with that source, with or without
        /// a book.
        /// </summary>
        public static string CastField(string bookGuid, int mask, int cost, int heighten, SpellRef from, bool switchOn)
        {
            string book = bookGuid ?? "";
            if (!switchOn) return book;
            if (from == null && book.Length == 0) return book;
            return Spelltag.EncodeCastTag(book, mask, cost, heighten, from);
        }

        /// <summary>
        /// The index of the candidate that stands for <paramref name="want"/>, or -1 with the reason in <paramref name="why"/>.
        /// Order: a prepared slot that is not spent with the same spell and the same metamagic numbers (the game
        /// spends exactly that slot); then a custom spell with the same numbers; then, only for a spell without
        /// metamagic, the known spell. A cast (<paramref name="forCast"/>) from a book that prepares its spells
        /// (not <paramref name="spontaneous"/>) with metamagic needs the slot: the custom spell there is only what
        /// could be prepared, the game would find no slot to spend.
        /// </summary>
        public static int Choose(IList<SpellCandidate> candidates, SpellRef want, bool forCast, bool spontaneous, out string why)
        {
            why = null;
            if (want == null || candidates == null) { why = "no spell named"; return -1; }
            bool spentSlot = false, otherMeta = false;
            for (int i = 0; i < candidates.Count; i++)
            {
                SpellCandidate c = candidates[i];
                if (c == null || c.Spell == null || c.Source != Slot) continue;
                if (!string.Equals(c.Spell.Guid, want.Guid, StringComparison.Ordinal)) continue;
                if (!c.Spell.Equals(want)) { otherMeta = true; continue; }
                if (c.Available) return i;
                spentSlot = true;
            }
            bool needsSlot = forCast && !spontaneous && want.HasMetamagic;
            if (!needsSlot)
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    SpellCandidate c = candidates[i];
                    if (c != null && c.Spell != null && c.Source == Custom && c.Spell.Equals(want)) return i;
                }
                if (!want.HasMetamagic)
                    for (int i = 0; i < candidates.Count; i++)
                    {
                        SpellCandidate c = candidates[i];
                        if (c != null && c.Spell != null && c.Source == Known && string.Equals(c.Spell.Guid, want.Guid, StringComparison.Ordinal)) return i;
                    }
            }
            if (spentSlot) why = "the slot prepared with that metamagic is used up on the host";
            else if (needsSlot) why = otherMeta ? "it is prepared on the host, but not with that metamagic" : "it is not prepared with that metamagic on the host";
            else if (want.HasMetamagic) why = "that metamagic version is not written in the spellbook on the host";
            else why = "that spell is not known on the host";
            return -1;
        }
    }

    /// <summary>
    /// Thread "spellcast" (step 3 of #16): a cast made from another spell or ability. The game builds all of them
    /// the same way (the cast blueprint with ConvertedFrom naming the source, which is what is spent): a variant
    /// (the cast blueprint is one of the source blueprint's variants) or a spontaneous conversion (the cast
    /// blueprint is one of the spells the book offers in place of the source). Game-free: GameBridge.Spellcast.cs
    /// finds the source on this copy and lists its variants and conversions; this says what the cast is, or why not.
    /// </summary>
    public static class SpellConvert
    {
        public const int Variant = 0, Conversion = 1;
        /// <summary>The source is an ability of the unit, not a spellbook spell (for <c>source</c>).</summary>
        public const int Ability = -1;

        /// <summary>
        /// Variant, Conversion, or -1 with the reason in <paramref name="why"/>.
        /// <paramref name="source"/>: where this copy found the source spell (SpellPick.Slot, Custom or Known), or
        /// Ability. A book that prepares its spells (<paramref name="spontaneous"/> false) spends the source's
        /// prepared slot, so above level 0 the source must be a slot that is not spent; a known spell there means
        /// it is not prepared or used up on this copy. <paramref name="variants"/>: the source blueprint's variants;
        /// <paramref name="conversions"/>: what the book offers in place of the source (null without a book).
        /// A variant wins over a conversion when a blueprint is in both lists (the same object is built).
        /// </summary>
        public static int Kind(string castGuid, int source, bool spontaneous, int sourceLevel, IList<string> variants, IList<string> conversions, out string why)
        {
            why = null;
            if (string.IsNullOrEmpty(castGuid)) { why = "no spell named"; return -1; }
            bool book = source != Ability;
            if (book && !spontaneous && sourceLevel > 0 && source != SpellPick.Slot)
            {
                why = "the spell it is made from is not prepared on the host, or its slot is used up";
                return -1;
            }
            if (Has(variants, castGuid)) return Variant;
            if (book && Has(conversions, castGuid)) return Conversion;
            bool anyVariant = variants != null && variants.Count > 0, anyConversion = book && conversions != null && conversions.Count > 0;
            if (!book) why = anyVariant ? "it is not a variant of that ability on the host" : "that ability has no variants on the host";
            else if (anyVariant && !anyConversion) why = "it is not a variant of that spell on the host";
            else if (anyConversion && !anyVariant) why = "the host's spellbook does not offer that conversion for the spent spell";
            else if (anyVariant) why = "it is neither a variant of that spell nor a conversion the host's spellbook offers for it";
            else why = "the spell it is made from has no variants and no conversions on the host";
            return -1;
        }

        static bool Has(IList<string> list, string guid)
        {
            if (list == null) return false;
            for (int i = 0; i < list.Count; i++) if (string.Equals(list[i], guid, StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>
        /// Sender: whether a cast with a source is tagged. Not an item's ability (the "item:" tag carries those), and
        /// the cast and its source must agree on having a spellbook. Without a book the tag is only sent when the
        /// cast blueprint is not itself an ability of the unit: if it is, the copies find it as before this step.
        /// </summary>
        public static bool Tagged(bool fromItem, bool castHasBook, bool sourceHasBook, bool castIsOwnAbility)
        {
            if (fromItem || castHasBook != sourceHasBook) return false;
            return castHasBook || !castIsOwnAbility;
        }
    }
}
