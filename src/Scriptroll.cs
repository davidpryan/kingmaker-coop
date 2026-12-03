using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "scriptroll" (issues #376, #387, #370 script side; switch "scriptrolls", opt-in), free of game types.
    /// Scripted dice outside conversations are rolled on each copy: the game actions RollSkillCheck and
    /// RollPartySkillCheck (a RuleSkillCheck / RulePartySkillCheck, then OnSuccess or OnFailure), RandomAction (a
    /// weighted pick of one ActionList) and the evaluator RandomPartyUnit (a random party member). With the switch on,
    /// the host sends each result as "script.roll" {key, kind, value}; the key is the element's own name (the game names
    /// its elements "$Type$guid"), so a joined copy can match the result to the same element of its own scripts.
    /// Each result also carries the host's run number of the element ("seq", #429), so the joined copy uses a result only
    /// for the run of the element it was made for (it keeps one for <see cref="KeepSeconds"/>); when none is there it
    /// rolls its own, says so in the log, and compares when the host's result comes later (and then drops it).
    /// Conversations keep their own path ("dialog.check").
    /// </summary>
    public static class Scriptroll
    {
        public const string Topic = "script.roll";
        /// <summary>RollSkillCheck (value "1" passed, "0" failed).</summary>
        public const string Check = "check";
        /// <summary>RollPartySkillCheck (value "1" passed, "0" failed).</summary>
        public const string Party = "party";
        /// <summary>RandomAction (value: the index into the action's own Actions array).</summary>
        public const string Pick = "pick";
        /// <summary>RandomPartyUnit (value: the host's unit id).</summary>
        public const string Unit = "unit";

        /// <summary>
        /// How long a host result waits for this copy to reach the same element. The joined copy usually follows the
        /// host (its units, conversations and area changes come from the host), so the host's result is usually first.
        /// </summary>
        public const double KeepSeconds = 30;
        /// <summary>
        /// #429: when this copy ran an element before any host result for it came, the first host result to come answers
        /// this copy's first own roll only if that roll is at most this old. An older own roll is one whose host result
        /// never came (the gate, the switch off on the host); pairing the next host results with it shifted every later
        /// pick (client[1..] == host[5..]).
        /// </summary>
        public const double AlignSeconds = 5;
        /// <summary>The host sends at most this many results a second (a script that rolls every frame must not flood the link).</summary>
        public const int MaxPerSecond = 30;
        public const int MaxKey = 200, MaxValue = 64;

        public static bool IsKind(string kind) { return kind == Check || kind == Party || kind == Pick || kind == Unit; }

        /// <summary>A result: <paramref name="seq"/> is the host's run number of the element (<see cref="ScriptRollSeq"/>, #429).</summary>
        public static Dictionary<string, string> Encode(string key, string kind, string value, long seq)
        {
            return new Dictionary<string, string> { { "key", key ?? "" }, { "kind", kind ?? "" }, { "value", value ?? "" }, { "seq", seq.ToString(CultureInfo.InvariantCulture) } };
        }

        public static bool Decode(Dictionary<string, string> v, out string key, out string kind, out string value, out long seq)
        {
            key = null; kind = null; value = null; seq = -1;
            if (v == null) return false;
            string k, t, x, n;
            if (!v.TryGetValue("key", out k) || string.IsNullOrEmpty(k) || k.Length > MaxKey) return false;
            if (!v.TryGetValue("kind", out t) || !IsKind(t)) return false;
            if (!v.TryGetValue("value", out x) || !ValueFits(t, x)) return false;
            long q;
            if (!v.TryGetValue("seq", out n) || !long.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out q)) return false;
            key = k; kind = t; value = x; seq = q;
            return true;
        }

        static bool ValueFits(string kind, string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > MaxValue) return false;
            if (kind == Check || kind == Party) return value == "0" || value == "1";
            if (kind == Pick) { int i; return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out i) && i >= 0; }
            return true;
        }

        public static string Passed(bool passed) { return passed ? "1" : "0"; }
        public static string Index(int i) { return i.ToString(CultureInfo.InvariantCulture); }

        /// <summary>The index in a pick value, or -1.</summary>
        public static int ParseIndex(string value)
        {
            int i;
            return value != null && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out i) ? i : -1;
        }

        /// <summary>The queue key: an element's name plus the kind (one element name never mixes kinds, but a mod's might).</summary>
        public static string Key(string elementName, string kind) { return kind + "|" + (elementName ?? ""); }

        /// <summary>RandomAction (2.1.7b IL): the sum of the weights of the branches whose conditions hold.</summary>
        public static int WeightSum(int[] weights, bool[] allowed)
        {
            int sum = 0;
            if (weights == null) return 0;
            for (int i = 0; i < weights.Length; i++) if (allowed == null || (i < allowed.Length && allowed[i])) sum += weights[i];
            return sum;
        }

        /// <summary>
        /// RandomAction.RunAction (2.1.7b IL), given its one draw roll = Random.Range(0, WeightSum): walk the allowed
        /// branches in order, adding weights; the branch with start &lt;= roll &lt; start + weight runs. Returns the index into
        /// the full Actions array, or -1 when none runs (no allowed branch, or weights that never cover the roll).
        /// </summary>
        public static int PickWeighted(int[] weights, bool[] allowed, int roll)
        {
            if (weights == null) return -1;
            int start = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                if (allowed != null && (i >= allowed.Length || !allowed[i])) continue;
                int end = start + weights[i];
#if COOP_MUT
                if (Mut.On("scriptroll_pick_inclusive")) { if (start <= roll && roll <= end) return i; start = end; continue; }
#endif
                if (start <= roll && roll < end) return i;
                start = end;
            }
            return -1;
        }
    }

    /// <summary>What happened when a host result arrived (for the log).</summary>
    public enum ScriptRollArrival { Queued, LateSame, LateDiffers, Dropped, Stale, Full }

    /// <summary>
    /// Host (#429): the run number of each element, counted per key (kind and element name) from the host's start. Every
    /// run of a scripted roll counts, also one whose result the gate drops or that runs no branch, so a joined copy that
    /// counts its own runs the same way can tell which run a result is for.
    /// </summary>
    public sealed class ScriptRollSeq
    {
        readonly Dictionary<string, long> _next = new Dictionary<string, long>();
        public const int MaxKeys = 20000;
        public long Next(string key)
        {
            key = key ?? "";
            long n;
            _next.TryGetValue(key, out n);
            if (!_next.ContainsKey(key) && _next.Count >= MaxKeys) return n;   // never reset: a joined copy would take run 0 again for a run long past
            _next[key] = n + 1;
            return n;
        }
        public int Keys { get { return _next.Count; } }
    }

    /// <summary>
    /// A joined copy's host results per element, and its own rolls made before the host's result came. Since #429 each
    /// result carries the host's run number of the element ("seq"); this copy counts its own runs of the element and
    /// pairs run r with host run r + offset. The offset is set once per element (after joining or loading a save): by
    /// the oldest host result waiting when this copy first runs the element, or, when this copy ran it first, by the
    /// first host result that comes within <see cref="Scriptroll.AlignSeconds"/> of its oldest own roll still kept. From then on a result is used only for
    /// its own run: a result for a run this copy already rolled by itself is compared and dropped, never used for the
    /// next run (the shift of #429: client[1..] == host[5..]).
    /// </summary>
    public sealed class ScriptRolls
    {
        sealed class Entry { public string Value; public double At; }
        sealed class Element
        {
            public bool Aligned;
            public long Offset;        // host seq = run + Offset
            public long Runs;          // this copy's runs of the element since the last alignment reset
            public long Open = -1;     // the newest run that took no host result (its own roll is noted by Own)
            public readonly SortedDictionary<long, Entry> Host = new SortedDictionary<long, Entry>();   // by host seq
            public readonly SortedDictionary<long, Entry> Own = new SortedDictionary<long, Entry>();    // by this copy's run
        }
        readonly Dictionary<string, Element> _el = new Dictionary<string, Element>();
        int _count;
        public int Received, Used, OwnRolls, LateSame, LateDiffers, Expired, Stale, Full;
        /// <summary>
        /// Limits. Before #429 a full element dropped its OLDEST result: 20 results for 20 picks kept the last 16, and the
        /// joined copy's picks were host[4..] (the game run's used 32, own 8). Now a full element refuses the NEWEST
        /// (counted in <see cref="Full"/>, said in the log): those runs roll their own, and no run takes another run's
        /// result. 128 per element covers the bot's 100 runs in a frame; the gate sends at most 30 a second.
        /// </summary>
        public const int MaxEntries = 2048, MaxPerKey = 128;

        Element Get(string key)
        {
            Element e;
            if (!_el.TryGetValue(key, out e)) _el[key] = e = new Element();
            return e;
        }

        /// <summary>
        /// The host's result for run <paramref name="seq"/> of an element. When this copy already rolled its own for
        /// that run (within <see cref="Scriptroll.KeepSeconds"/>), the result is compared with it and dropped.
        /// <paramref name="own"/> is that own value. A result for a run this copy already passed without a note of its
        /// own is dropped as stale.
        /// </summary>
        public ScriptRollArrival Put(string key, long seq, string value, double now, out string own)
        {
            own = null;
            if (string.IsNullOrEmpty(key) || value == null || seq < 0) return ScriptRollArrival.Dropped;
            Received++;
            Element e = Get(key);
            DropOld(e.Own, now, false);
            if (!e.Aligned)
            {
                // This copy ran the element first: its oldest recent own roll answers the first host result to come.
                // Own rolls too old for that are no one's: dropped, so they never take a host result meant for a later run.
                List<long> old = null;
                foreach (var kv in e.Own) if (now - kv.Value.At > Scriptroll.AlignSeconds) (old ?? (old = new List<long>())).Add(kv.Key);
                if (old != null) foreach (long k in old) { e.Own.Remove(k); _count--; }
                if (e.Own.Count > 0)
                {
                    long firstRun = First(e.Own);
                    e.Aligned = true; e.Offset = seq - firstRun;
                    DropBefore(e, e.Offset);
                }
            }
            if (e.Aligned)
            {
                long run = seq - e.Offset;
                if (run < e.Runs)
                {
                    Entry mine;
                    if (e.Own.TryGetValue(run, out mine))
                    {
                        e.Own.Remove(run); _count--;
                        own = mine.Value;
                        if (mine.Value == value) { LateSame++; return ScriptRollArrival.LateSame; }
                        LateDiffers++;
                        return ScriptRollArrival.LateDiffers;
                    }
                    Stale++;
                    return ScriptRollArrival.Stale;
                }
            }
            if (e.Host.ContainsKey(seq)) { e.Host.Remove(seq); _count--; }
            if (e.Host.Count >= MaxPerKey || _count >= MaxEntries) { Full++; return ScriptRollArrival.Full; }   // never the oldest: that shifted every later run (#429)
            e.Host[seq] = new Entry { Value = value, At = now };
            _count++;
            return ScriptRollArrival.Queued;
        }

        /// <summary>
        /// This copy runs the element once more: the host's result for this run (used once), or null: this copy rolls
        /// its own and calls <see cref="Own"/>.
        /// </summary>
        public string Take(string key, double now)
        {
            if (string.IsNullOrEmpty(key)) return null;
            Element e = Get(key);
            long run = e.Runs++;
            e.Open = run;
            DropOld(e.Host, now, true);
            if (!e.Aligned)
            {
                if (e.Host.Count == 0) return null;
                e.Aligned = true; e.Offset = First(e.Host) - run;   // the oldest waiting result is for this run
            }
            long seq = run + e.Offset;
            DropBefore(e, seq);
            Entry found;
            if (!e.Host.TryGetValue(seq, out found)) return null;
            e.Host.Remove(seq); _count--;
            e.Open = -1;
            Used++;
            return found.Value;
        }

        /// <summary>This copy rolled its own for its newest run of the element (no host result for it): kept so the host's later result is compared with it.</summary>
        public void Own(string key, string value, double now)
        {
            OwnRolls++;
            if (string.IsNullOrEmpty(key) || value == null) return;
            Element e;
            if (!_el.TryGetValue(key, out e) || e.Open < 0) return;
            if (e.Own.Count >= MaxPerKey || _count >= MaxEntries) { e.Open = -1; return; }   // not kept: the host's result for it is then dropped as stale
            if (!e.Own.ContainsKey(e.Open)) _count++;
            e.Own[e.Open] = new Entry { Value = value, At = now };
            e.Open = -1;
        }

        /// <summary>Host results waiting (fresh or not yet dropped).</summary>
        public int Waiting { get { int n = 0; foreach (var e in _el.Values) n += e.Host.Count; return n; } }

        /// <summary>
        /// How many of the next runs of an element have their host result waiting, in a row (for the bot's wait before it
        /// runs an element many times in one frame). Unaligned: every fresh result waiting counts.
        /// </summary>
        public int ReadyFor(string key, double now)
        {
            Element e;
            if (string.IsNullOrEmpty(key) || !_el.TryGetValue(key, out e)) return 0;
            int n = 0;
            if (!e.Aligned) { foreach (var x in e.Host.Values) if (Fresh(x, now)) n++; return n; }
            Entry found;
            for (long seq = e.Runs + e.Offset; e.Host.TryGetValue(seq, out found) && Fresh(found, now); seq++) n++;
            return n;
        }

        /// <summary>Session stopped: everything goes.</summary>
        public void Forget() { _el.Clear(); _count = 0; }

        /// <summary>
        /// This copy loaded a save (#429): its run counts no longer follow the host's, and a host result waiting from
        /// before cannot be told from one for a run after the save, so everything goes: each element is paired again
        /// with the first host result that comes for it. A run after the load whose result came during the load rolls
        /// its own (said in the log), which never shifts later runs.
        /// </summary>
        public void Realign() { Forget(); }

        static bool Fresh(Entry x, double now)
        {
#if COOP_MUT
            if (Mut.On("scriptrolls_never_expire")) return true;
#endif
            return !(now - x.At > Scriptroll.KeepSeconds || now < x.At);
        }

        static long First(SortedDictionary<long, Entry> d) { foreach (var k in d.Keys) return k; return -1; }

        void DropOld(SortedDictionary<long, Entry> d, double now, bool countExpired)
        {
            List<long> old = null;
            foreach (var kv in d) if (!Fresh(kv.Value, now)) (old ?? (old = new List<long>())).Add(kv.Key);
            if (old == null) return;
            foreach (long k in old) { d.Remove(k); _count--; if (countExpired) Expired++; }
        }

        /// <summary>Host results for runs before <paramref name="seq"/>: this copy is past them (results it never saw in time).</summary>
        void DropBefore(Element e, long seq)
        {
            List<long> old = null;
            foreach (long k in e.Host.Keys) { if (k >= seq) break; (old ?? (old = new List<long>())).Add(k); }
            if (old == null) return;
            foreach (long k in old) { e.Host.Remove(k); _count--; Stale++; }
        }
    }

    /// <summary>Host: at most <see cref="Scriptroll.MaxPerSecond"/> results a second.</summary>
    public sealed class ScriptRollGate
    {
        double _second = double.MinValue;
        int _inSecond;
        public int Dropped;

        public bool Allow(double now)
        {
            if (now - _second >= 1 || now < _second) { _second = now; _inSecond = 0; }
            if (_inSecond >= Scriptroll.MaxPerSecond) { Dropped++; return false; }
            _inSecond++;
            return true;
        }
    }
}
