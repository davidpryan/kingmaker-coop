using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "statehash", joined copy: the host's "begin" of a round that comes while this copy still hashes an earlier
    /// round waits here and starts when that one is done, instead of replacing it. Run 906b (q906b009 "reports",
    /// 2026-12-09): "statehash-now" began rounds 1, 2 and 3 on the host within 0.4 s (the host hashes faster); the joined
    /// copy dropped round 1 ("was not finished here before the next began ... dropped"), so "player" never had a result
    /// and "statehash-expect-same" waited 90 s in vain. At most <see cref="Max"/> wait: a copy that is always slower drops
    /// the oldest (counted), never piles them up. Game-free (tests/ShbeginsTest.cs); the game part is
    /// GameBridge.StateHash.cs.
    /// </summary>
    public sealed class Shbegins
    {
        public const int Max = 4;
        readonly Queue<Dictionary<string, string>> _q = new Queue<Dictionary<string, string>>();

        public int Count { get { return _q.Count; } }
        public int Dropped { get; private set; }

        /// <summary>True: start this round now (nothing runs here). False: it waits (busy).</summary>
        public bool Offer(Dictionary<string, string> begin, bool busy)
        {
            if (!busy) return true;
            if (_q.Count >= Max) { _q.Dequeue(); Dropped++; }
            _q.Enqueue(new Dictionary<string, string>(begin, StringComparer.Ordinal));
            return false;
        }

        /// <summary>The next waiting round, or null.</summary>
        public Dictionary<string, string> Next() { return _q.Count > 0 ? _q.Dequeue() : null; }

        /// <summary>The host stopped round <paramref name="round"/>: a waiting one of it is taken out. True if one was.</summary>
        public bool Cancel(int round)
        {
            string r = round.ToString(CultureInfo.InvariantCulture);
            int before = _q.Count;
            var keep = new List<Dictionary<string, string>>();
            foreach (var b in _q) { string v; if (!(b.TryGetValue("round", out v) && v == r)) keep.Add(b); }
            if (keep.Count == before) return false;
            _q.Clear();
            foreach (var b in keep) _q.Enqueue(b);
            return true;
        }

        public void Clear() { _q.Clear(); }
    }
}
