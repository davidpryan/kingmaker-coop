using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace KingmakerCoop
{
    // Thread "castfix" (issue #208, step 2 of #18): the host's ability uses and spell slots win on a joined copy.
    // Game-free: the texts the host's figures travel in, what a copy has to change to reach them, and the rule for
    // when to ask. GameBridge.Castfix.cs reads the real character and applies the changes.
    //
    //   counts   <name>=<amount>,...                 ability uses per resource (the resource blueprint's guid), sorted
    //   levels   <n0>/<n1>/.../<n9>                  a spontaneous book's casts left per spell level
    //   slots    <SlotAddr>=<SpellRef or ->@<0|1>,...  a preparing book's slots: what is in each and whether it is ready
    //
    // Only what both copies have is changed: a resource, a slot or a level that one copy lacks is left alone, and so
    // is a slot that holds another spell here than on the host (preparation is not this part's business, see #15);
    // those are counted so the log can say what was left. Parsers answer null on bad input; nothing here throws.
    // No game, Unity or Steam types.
    public static class Castfix
    {
        /// <summary>A casting note must have stayed this long (seconds, out of combat) before the host is asked.</summary>
        public const float StayFor = 10f;
        /// <summary>The host is asked about one character at most once in this many seconds.</summary>
        public const float AskEvery = 30f;

        // ---------------------------------------------------------------- counts

        public static string EncodeCounts(IEnumerable<KeyValuePair<string, int>> counts)
        {
            var entries = new List<KeyValuePair<string, int>>();
            if (counts != null) foreach (KeyValuePair<string, int> kv in counts) if (Spelltag.IsName(kv.Key) && kv.Value >= 0) entries.Add(kv);
            entries.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            var sb = new StringBuilder();
            foreach (KeyValuePair<string, int> kv in entries)
            {
                if (sb.Length > 0) sb.Append(',');
                sb.Append(kv.Key).Append('=').Append(kv.Value.ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        /// <summary>"" is no counts; null, a bad entry or the same name twice gives null.</summary>
        public static Dictionary<string, int> ParseCounts(string text)
        {
            if (text == null) return null;
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            if (text.Length == 0) return counts;
            foreach (string entry in text.Split(','))
            {
                string[] f = entry.Split('=');
                int amount;
                if (f.Length < 2 || !Spelltag.IsName(f[0]) || !Spelltag.Number(f[1], out amount) || counts.ContainsKey(f[0])) return null;
                counts[f[0]] = amount;
            }
            return counts;
        }

        /// <summary>
        /// (name, host's amount minus this copy's) for every name both have with another amount, sorted by name.
        /// <paramref name="oneSided"/>: names only one of the two has (left alone).
        /// </summary>
        public static List<KeyValuePair<string, int>> CountChanges(IDictionary<string, int> host, IDictionary<string, int> here, out int oneSided)
        {
            var changes = new List<KeyValuePair<string, int>>();
            oneSided = 0;
            if (host == null || here == null) return changes;
            foreach (KeyValuePair<string, int> kv in host)
            {
                int mine;
                if (!here.TryGetValue(kv.Key, out mine)) { oneSided++; continue; }
                if (mine != kv.Value) changes.Add(new KeyValuePair<string, int>(kv.Key, kv.Value - mine));
            }
            foreach (KeyValuePair<string, int> kv in here) if (!host.ContainsKey(kv.Key)) oneSided++;
            changes.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            return changes;
        }

        // ---------------------------------------------------------------- levels

        public static string EncodeLevels(int[] left)
        {
            if (left == null) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < left.Length; i++)
            {
                if (i > 0) sb.Append('/');
                sb.Append(Math.Max(0, left[i]).ToString(CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        /// <summary>Null for null, "" or a bad number.</summary>
        public static int[] ParseLevels(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string[] f = text.Split('/');
            var left = new int[f.Length];
            for (int i = 0; i < f.Length; i++) if (!Spelltag.Number(f[i], out left[i])) return null;
            return left;
        }

        /// <summary>Per level, the host's count minus this copy's; null when either is missing or they differ in length.</summary>
        public static int[] LevelChanges(int[] host, int[] here)
        {
            if (host == null || here == null || host.Length != here.Length) return null;
            var delta = new int[host.Length];
            for (int i = 0; i < host.Length; i++) delta[i] = host[i] - here[i];
            return delta;
        }

        // ---------------------------------------------------------------- slots

        /// <summary>One prepared slot: the spell in it (null: empty) and whether it is ready (not spent).</summary>
        public struct SlotState
        {
            public readonly SpellRef Spell;
            public readonly bool Ready;
            public SlotState(SpellRef spell, bool ready) { Spell = spell; Ready = ready; }
        }

        public static string EncodeSlots(IDictionary<SlotAddr, SlotState> slots)
        {
            if (slots == null || slots.Count == 0) return "";
            var addrs = new List<SlotAddr>(slots.Keys);
            addrs.Sort();
            var sb = new StringBuilder();
            foreach (SlotAddr a in addrs)
            {
                if (sb.Length > 0) sb.Append(',');
                sb.Append(a.Encode()).Append('=').Append(SpellRef.EncodeOrNone(slots[a].Spell)).Append('@').Append(slots[a].Ready ? '1' : '0');
            }
            return sb.ToString();
        }

        /// <summary>"" is no slots; null, a bad entry or the same address twice gives null.</summary>
        public static Dictionary<SlotAddr, SlotState> ParseSlots(string text)
        {
            if (text == null) return null;
            var slots = new Dictionary<SlotAddr, SlotState>();
            if (text.Length == 0) return slots;
            foreach (string entry in text.Split(','))
            {
                string[] f = entry.Split('=');
                if (f.Length < 2) return null;
                string[] v = f[1].Split('@');
                SlotAddr addr; SpellRef spell;
                if (v.Length < 2 || (v[1] != "0" && v[1] != "1") || !SlotAddr.TryParse(f[0], out addr) || !SpellRef.TryParseOrNone(v[0], out spell) || slots.ContainsKey(addr)) return null;
                slots[addr] = new SlotState(spell, v[1] == "1");
            }
            return slots;
        }

        /// <summary>
        /// (slot, the host's "ready") for every slot both copies have with the same spell in it and another "ready",
        /// sorted. <paramref name="other"/>: slots only one copy has, or with another spell here (left alone). An
        /// empty slot is never changed.
        /// </summary>
        public static List<KeyValuePair<SlotAddr, bool>> SlotChanges(IDictionary<SlotAddr, SlotState> host, IDictionary<SlotAddr, SlotState> here, out int other)
        {
            var changes = new List<KeyValuePair<SlotAddr, bool>>();
            other = 0;
            if (host == null || here == null) return changes;
            foreach (KeyValuePair<SlotAddr, SlotState> kv in host)
            {
                SlotState mine;
#if COOP_MUT
                if (Mut.On("castfix_slot_other_spell") && here.TryGetValue(kv.Key, out mine)) { if (kv.Value.Spell != null && mine.Ready != kv.Value.Ready) changes.Add(new KeyValuePair<SlotAddr, bool>(kv.Key, kv.Value.Ready)); continue; }
#endif
                if (!here.TryGetValue(kv.Key, out mine) || !SpellRef.Same(kv.Value.Spell, mine.Spell)) { other++; continue; }
                if (kv.Value.Spell != null && mine.Ready != kv.Value.Ready) changes.Add(new KeyValuePair<SlotAddr, bool>(kv.Key, kv.Value.Ready));
            }
            foreach (KeyValuePair<SlotAddr, SlotState> kv in here) if (!host.ContainsKey(kv.Key)) other++;
            changes.Sort((a, b) => a.Key.CompareTo(b.Key));
            return changes;
        }

        // ---------------------------------------------------------------- when to ask

        const string PartyPrefix = "info.party.", ResEnd = ".res", SlotsPart = ".slots.";

        /// <summary>
        /// The party members (the state check's names for them) that the notes list an ability-use or spell-slot
        /// difference for. <paramref name="notes"/>: Session.LastStateNotes, "key: host=a here=b; key: ...". A note
        /// where either side says "combat" does not count (that copy was mid-fight when it was read).
        /// </summary>
        public static List<string> NotedMembers(string notes)
        {
            var members = new List<string>();
            if (string.IsNullOrEmpty(notes)) return members;
            foreach (string raw in notes.Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!raw.StartsWith(PartyPrefix, StringComparison.Ordinal)) continue;
                int colon = raw.IndexOf(": host=", StringComparison.Ordinal);
                if (colon < 0) continue;
                string key = raw.Substring(PartyPrefix.Length, colon - PartyPrefix.Length), values = raw.Substring(colon + 2);
                if (values.StartsWith("host=combat ", StringComparison.Ordinal) || values.EndsWith(" here=combat", StringComparison.Ordinal)) continue;
                string who = null;
                int slots = key.IndexOf(SlotsPart, StringComparison.Ordinal);
                if (key.EndsWith(ResEnd, StringComparison.Ordinal)) who = key.Substring(0, key.Length - ResEnd.Length);
                else if (slots > 0) who = key.Substring(0, slots);
                if (!string.IsNullOrEmpty(who) && !members.Contains(who)) members.Add(who);
            }
            return members;
        }

        /// <summary>Per character: since when a casting note has stayed, and when the host was last asked.</summary>
        public sealed class Watch
        {
            readonly Dictionary<string, float> _since = new Dictionary<string, float>(StringComparer.Ordinal);
            readonly Dictionary<string, float> _asked = new Dictionary<string, float>(StringComparer.Ordinal);

            /// <summary>
            /// True when the host should be asked about <paramref name="who"/> now: the note has stayed StayFor
            /// seconds in a row while <paramref name="quiet"/> (out of combat, in a game), and the last ask is
            /// AskEvery seconds back. The count starts again when the note goes or the quiet ends.
            /// </summary>
            public bool Tick(string who, bool noted, bool quiet, float now)
            {
                if (who == null) return false;
                if (!noted) { _since.Remove(who); return false; }
                float since;
                if (!quiet || !_since.TryGetValue(who, out since)) { _since[who] = now; return false; }
                if (now - since < StayFor) return false;
                float asked;
#if COOP_MUT
                if (!Mut.On("castfix_ask_every_tick"))
#endif
                if (_asked.TryGetValue(who, out asked) && now - asked < AskEvery) return false;
                _asked[who] = now;
                return true;
            }

            public void Clear() { _since.Clear(); _asked.Clear(); }
        }
    }
}
