using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    // Design docs/design/efficiency.md, stage 2: the state hash in two tiers (game-free part).
    //
    // Game run C: the state hash cost 4-17 ms a frame on average and single items took up to 1.5 s, because every round
    // serialized every item of a section with the game's JSON settings and parsed the text back (about 9 MB of text for
    // one area). Now most rounds are "quick": each item's sum is a signature of a few fields read directly from the game
    // (no JSON), and only the items whose quick sums differ are serialized, through the recheck path that already
    // existed (statehash.want / statehash.json: both copies serialize that item and compare the text). Every DeepEvery-th
    // round of a section (the 4th, 8th, ...: a new area starts quick) and every forced round (bot "statehash-now", a client's request)
    // are "deep": today's JSON sums for every item, so fields the quick sums do not read are still compared now and then.
    // In a deep round that is not forced, items whose JSON was over CapChars the last time are left out ("skipped"):
    // the host decides and names them in statehash.begin, so both copies leave out the same ones.
    //
    // A quick sum is "q:" + 16 hex digits, a deep one is StateHash.Hash's text, a skipped one "skip"; the three never
    // compare equal to each other, so a round's mode is part of what is compared.
    public sealed class StateTier
    {
        public const int DeepEvery = 4;
        /// <summary>JSON text above this (characters) is left out of deep rounds that are not forced. Run C's longest
        /// item (1.5 s) was well above it; the median area item was about 50 KB.</summary>
        public const int CapChars = 1500000;
        public const string Skipped = "skip";

        readonly Dictionary<string, int> _rounds = new Dictionary<string, int>(StringComparer.Ordinal);
        readonly Dictionary<string, int> _sizes = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>Host: whether this section's next round is deep (and counts the round).</summary>
        public bool NextIsDeep(string section, bool forced)
        {
            int n;
            _rounds.TryGetValue(section ?? "", out n);
            _rounds[section ?? ""] = n + 1;
            return forced || n % DeepEvery == DeepEvery - 1;
        }

        /// <summary>Host: the JSON size of an item last time it was serialized here.</summary>
        public void NoteSize(string key, int chars) { if (key != null) _sizes[key] = chars; }

        /// <summary>Host: the keys to leave out of a deep round that is not forced (sorted).</summary>
        public List<string> SkipList(IEnumerable<string> keys, bool forced)
        {
            var skip = new List<string>();
            if (forced || keys == null) return skip;
            foreach (string k in keys)
            {
                int size;
                if (k != null && _sizes.TryGetValue(k, out size) && size > CapChars) skip.Add(k);
            }
            skip.Sort(StringComparer.Ordinal);
            return skip;
        }

        public void Clear() { _rounds.Clear(); _sizes.Clear(); }

        /// <summary>The quick sum's text.</summary>
        public static string Quick(Sigsum sum) { return "q:" + sum.Value.ToString("x16", CultureInfo.InvariantCulture); }

        /// <summary>True for a quick sum's text.</summary>
        public static bool IsQuick(string sum) { return sum != null && sum.StartsWith("q:", StringComparison.Ordinal); }

        /// <summary>Folds a text field (a blueprint guid, a type name) into a quick sum, by content.</summary>
        public static void AddText(ref Sigsum sum, ulong field, string text) { sum.Add(field, Flagsig.Text(text)); }

        /// <summary>Folds a number into a quick sum.</summary>
        public static void AddNumber(ref Sigsum sum, ulong field, long value) { sum.Add(field, (ulong)value); }

        /// <summary>A unit's quick sum from the fields the game side reads (blueprint, damage, dead, level, experience,
        /// in game, and the buffs' blueprints in any order). Position is left out: units walk between the two copies'
        /// reads, and snapshots already keep positions together.</summary>
        public static Sigsum Unit(string blueprint, int damage, bool dead, int level, int experience, bool inGame)
        {
            var sum = new Sigsum();
            AddText(ref sum, 1, blueprint);
            AddNumber(ref sum, 2, damage);
            AddNumber(ref sum, 3, dead ? 1 : 0);
            AddNumber(ref sum, 4, level);
            AddNumber(ref sum, 5, experience);
            AddNumber(ref sum, 6, inGame ? 1 : 0);
            return sum;
        }

        /// <summary>Folds one buff (by blueprint guid) into a unit's quick sum.</summary>
        public static void AddBuff(ref Sigsum sum, string guid) { AddText(ref sum, 7, guid); }

        /// <summary>The skip list as sent in statehash.begin ("\n"-separated) and back.</summary>
        public static string FormatKeys(List<string> keys) { return keys == null || keys.Count == 0 ? "" : string.Join("\n", keys.ToArray()); }

        public static HashSet<string> ParseKeys(string text)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(text)) return set;
            foreach (string k in text.Split('\n')) if (k.Length > 0) set.Add(k);
            return set;
        }
    }
}
