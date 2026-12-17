using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #1115: the joined copies kept about 0.9 MB per load of the host's save (the host's own loads about 0.05 MB).
    /// The client-only "autonomy" log counted each top-level action list in a table keyed by the list object. A scene's
    /// action lists are made again with every load, so each load added new keys and every key held on to a list of the
    /// area as it was before the load, with all it reaches, until the table's cap of 600 per area (about 45 loads of one
    /// area in the soak). Now the stats are kept by the list's signature (starter and action names: text only), and the
    /// list objects are only a cache that is emptied whenever a load starts (<see cref="ForgetObjects"/>), so nothing of an
    /// old area is kept. Game-free: the game layer (GameBridge.Autonomy.cs) uses it with ActionList keys.
    /// </summary>
    public sealed class ListTally<TKey, TStat> where TKey : class where TStat : class
    {
        readonly Dictionary<TKey, TStat> _seen = new Dictionary<TKey, TStat>();
        readonly Dictionary<string, TStat> _bySignature = new Dictionary<string, TStat>(StringComparer.Ordinal);

        /// <summary>Signatures kept at most (the old per-area cap); runs of further ones are only counted by the caller.</summary>
        public readonly int Max;
        /// <summary>The object cache is emptied when it reaches this many (a long stay in one area without a load).</summary>
        public readonly int SeenMax;

        public ListTally(int max, int seenMax = 0) { Max = max; SeenMax = seenMax > 0 ? seenMax : max * 2; }

        /// <summary>Signatures kept.</summary>
        public int Count { get { return _bySignature.Count; } }
        /// <summary>Objects in the cache now (for tests and the log).</summary>
        public int Cached { get { return _seen.Count; } }
        public IEnumerable<TStat> Values { get { return _bySignature.Values; } }

        /// <summary>True for an object seen since the last load; its stat (null: it was over the cap). Else call <see cref="Take"/>.</summary>
        public bool TryFind(TKey key, out TStat stat)
        {
            stat = null;
            return key != null && _seen.TryGetValue(key, out stat);
        }

        /// <summary>
        /// The stat for this object by its signature: the one kept for an equal signature, else a new one from
        /// <paramref name="make"/>; null when <see cref="Max"/> signatures are kept already (the caller counts the run).
        /// The object is cached either way, so its signature is worked out once per load.
        /// </summary>
        public TStat Take(TKey key, string signature, Func<TStat> make)
        {
            if (key == null) return null;
            TStat s;
            if (!_bySignature.TryGetValue(signature ?? "", out s))
            {
                if (_bySignature.Count < Max) { s = make(); _bySignature[signature ?? ""] = s; }
            }
            if (_seen.Count >= SeenMax) _seen.Clear();
            _seen[key] = s;
            return s;
        }

        /// <summary>A load starts: let go of every object (the stats by signature stay).</summary>
        public void ForgetObjects() { _seen.Clear(); }
    }
}
