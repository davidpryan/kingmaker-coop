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

        /// <summary>SplitMix64's finaliser: every input bit moves about half of the output bits.</summary>
        public static ulong Mix(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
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
