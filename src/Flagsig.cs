using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace KingmakerCoop
{
    // Thread "flagsig" (issue #20): a change signature over the game's story-flag dictionary (game-free half).
    //
    // The game keeps its unlocked story flags in one live Dictionary<BlueprintUnlockableFlag,int>. The mod used to
    // rebuild a name-keyed copy of it every frame (TraceFlags) and to sort and join every flag once a second
    // (GetDigest). Both only need to know whether anything changed since last time. Signature folds, for every entry,
    // the key's identity hash (RuntimeHelpers.GetHashCode: no virtual call, no engine call, no string) and its value,
    // with a commutative sum and xor (so the dictionary's enumeration order does not matter), and the entry count.
    // It walks the dictionary with its struct enumerator: no allocation. Equal signatures mean "very probably
    // unchanged"; the callers only skip work they would redo identically, and a changed signature redoes it in full.
    // No game, Unity or Steam types here, so the tests run without the game.
    public static class Flagsig
    {
        /// <summary>The change signature of the dictionary (0 for null). Same entries in any order give the same value.</summary>
        public static long Of<TKey>(Dictionary<TKey, int> flags) where TKey : class
        {
            if (flags == null) return 0;
            ulong sum = 0, xor = 0;
            int counted = 0;
            foreach (KeyValuePair<TKey, int> kv in flags)
            {
                if (kv.Key == null) continue;
                ulong id = (uint)RuntimeHelpers.GetHashCode(kv.Key);
                ulong m = Mix((id << 32) | (uint)kv.Value);
                sum += m;
                xor ^= Mix(m ^ 0x9E3779B97F4A7C15UL);
                counted++;
            }
            return (long)(Mix(sum + (ulong)counted) ^ xor);
        }

        // Issue #155: the same kind of signature for the other once-a-second rebuilds (the flag sync, the item print,
        // the quest list). Text is hashed by content, so nothing depends on object identity; a collision would need
        // two different states with the same 64-bit value.

        /// <summary>FNV-1a over the characters, 64 bits. No allocation.</summary>
        public static ulong Text(string s)
        {
            ulong h = 14695981039346656037UL;
            if (s == null) return h;
            for (int i = 0; i < s.Length; i++) { h ^= s[i]; h *= 1099511628211UL; }
            return h;
        }

        /// <summary>Signature of a name -> text dictionary by content, in any order (0 for null, never 0 otherwise).</summary>
        public static long OfText(Dictionary<string, string> values)
        {
            if (values == null) return 0;
            var sum = new Sigsum();
            foreach (KeyValuePair<string, string> kv in values) sum.Add(Text(kv.Key), Text(kv.Value));
            return sum.Value;
        }

        /// <summary>Signature of a name -> count dictionary by content, in any order (0 for null, never 0 otherwise).</summary>
        public static long OfCounts(Dictionary<string, int> values)
        {
            if (values == null) return 0;
            var sum = new Sigsum();
            foreach (KeyValuePair<string, int> kv in values) sum.Add(Text(kv.Key), (uint)kv.Value);
            return sum.Value;
        }

        /// <summary>Folds one item state (place, blueprint, state text such as "c=2;id=1") into an item signature. No
        /// allocation. The host's itemstate watcher uses it to see whether its list changed without building the list.</summary>
        public static void AddItemState(ref Sigsum sum, string place, string guid, string state)
        {
            sum.Add(Mix(Text(place)) + Text(guid), Text(state));
        }

        /// <summary>SplitMix64's finaliser: every input bit moves about half of the output bits.</summary>
        public static ulong Mix(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    /// <summary>Issue #155: folds (what, value) pairs into one signature that does not depend on their order. Changing
    /// one pair's value always changes the sums; Value is never 0, so 0 can mean "not known".</summary>
    public struct Sigsum
    {
        ulong _sum, _xor;
        int _count;

        public void Add(ulong what, ulong value)
        {
            ulong m = Flagsig.Mix(Flagsig.Mix(what) + value * 0x9E3779B97F4A7C15UL);
            _sum += m;
            _xor ^= Flagsig.Mix(m ^ 0x9E3779B97F4A7C15UL);
            _count++;
        }

        public long Value { get { long v = (long)(Flagsig.Mix(_sum + (ulong)_count) ^ _xor); return v == 0 ? 1 : v; } }
    }

    /// <summary>Remembers the last signature seen; Changed is true the first time and whenever it differs.</summary>
    public struct FlagsigWatch
    {
        long _last;
        bool _seen;

        public bool Changed(long signature)
        {
            if (_seen && signature == _last) return false;
            _seen = true;
            _last = signature;
            return true;
        }

        /// <summary>Forget the last value (a new save was loaded): the next Changed is true.</summary>
        public void Reset() { _seen = false; }
    }
}
