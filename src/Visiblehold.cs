using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// "Hold the visible effect until the host decides" (switch "visiblehold"), game-free part. A joined copy that
    /// still rolls a result itself (a death effect's save, an on-hit save, an attack whose host result has not come)
    /// would show the death or the added buff at once and take it back half a second later when the host's correction
    /// says otherwise. With the switch on, the game layer holds such an effect instead (the unit is not killed yet, the
    /// buff is not added yet) and asks this book what to do when the host's correction for that unit comes:
    /// the host has it too: let it happen now (confirmed); the host does not have it, in a correction sent after the hold
    /// began: drop it, it was never shown (reverted); no answer within <see cref="MaxSeconds"/>: let it happen (timed
    /// out; the normal corrections then decide as before). Keys: "&lt;unit&gt;|kill", "&lt;unit&gt;|+&lt;buff guid&gt;".
    /// </summary>
    public sealed class VisibleHold
    {
        public enum Verdict { None, Confirmed, Reverted }

        /// <summary>Longest hold: about three corrections.</summary>
        public const double MaxSeconds = 1.5;
        /// <summary>A correction taken in within this time after the hold began may have left the host before the host decided the same thing (about one correction and a round trip): it only confirms, never reverts.</summary>
        public const double GraceSeconds = 0.6;
        public const int Cap = 256;

        sealed class Entry { public double Since; public string Unit; }
        readonly Dictionary<string, Entry> _held = new Dictionary<string, Entry>();
        public int Held, Released, Confirmed, Reverted, TimedOut, Refused;

        public static string KillKey(string unit) { return unit + "|kill"; }
        public static string BuffKey(string unit, string guid) { return unit + "|+" + guid; }

        public int Count { get { return _held.Count; } }
        public bool IsHeld(string key) { return key != null && _held.ContainsKey(key); }

        /// <summary>Start holding; false when it already is held, or the book is full (then the effect is shown at once).</summary>
        public bool Hold(string key, string unit, double now)
        {
            if (key == null || _held.ContainsKey(key)) return false;
            if (_held.Count >= Cap) { Refused++; return false; }
            _held[key] = new Entry { Since = now, Unit = unit };
            Held++;
            return true;
        }

        /// <summary>
        /// The host's correction for a unit: does the host have this effect? <paramref name="now"/> is when the
        /// correction was taken in here; a correction younger than the hold plus <see cref="GraceSeconds"/> only confirms.
        /// </summary>
        public Verdict Host(string key, bool hostHas, double now)
        {
            Entry e;
            if (key == null || !_held.TryGetValue(key, out e)) return Verdict.None;
            if (hostHas) { _held.Remove(key); Confirmed++; Released++; return Verdict.Confirmed; }
            if (now - e.Since < GraceSeconds) return Verdict.None;
            _held.Remove(key); Reverted++; Released++;
            return Verdict.Reverted;
        }

        /// <summary>Holds older than <see cref="MaxSeconds"/>: released without an answer (the caller lets them happen).</summary>
        public List<string> Expire(double now)
        {
            List<string> gone = null;
            foreach (var kv in _held) if (now - kv.Value.Since >= MaxSeconds) (gone ?? (gone = new List<string>())).Add(kv.Key);
            if (gone == null) return new List<string>();
            foreach (string k in gone) { _held.Remove(k); TimedOut++; Released++; }
            return gone;
        }

        /// <summary>The held keys of one unit (for the correction loop).</summary>
        public List<string> KeysOf(string unit)
        {
            var list = new List<string>();
            foreach (var kv in _held) if (kv.Value.Unit == unit) list.Add(kv.Key);
            return list;
        }

        /// <summary>A load, a new session: nothing held is let through or counted.</summary>
        public void Clear() { _held.Clear(); }

        public string Report()
        {
            return "held " + Held + " released " + Released + " confirmed " + Confirmed + " reverted " + Reverted + " timedOut " + TimedOut + " refused " + Refused + " holding " + _held.Count;
        }
    }
}
