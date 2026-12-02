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
    /// A joined copy uses a result that is waiting for that element (it keeps one for <see cref="KeepSeconds"/>);
    /// when none is there it rolls its own, says so in the log, and compares when the host's result comes later.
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
        /// <summary>The host sends at most this many results a second (a script that rolls every frame must not flood the link).</summary>
        public const int MaxPerSecond = 30;
        public const int MaxKey = 200, MaxValue = 64;

        public static bool IsKind(string kind) { return kind == Check || kind == Party || kind == Pick || kind == Unit; }

        public static Dictionary<string, string> Encode(string key, string kind, string value)
        {
            return new Dictionary<string, string> { { "key", key ?? "" }, { "kind", kind ?? "" }, { "value", value ?? "" } };
        }

        public static bool Decode(Dictionary<string, string> v, out string key, out string kind, out string value)
        {
            key = null; kind = null; value = null;
            if (v == null) return false;
            string k, t, x;
            if (!v.TryGetValue("key", out k) || string.IsNullOrEmpty(k) || k.Length > MaxKey) return false;
            if (!v.TryGetValue("kind", out t) || !IsKind(t)) return false;
            if (!v.TryGetValue("value", out x) || !ValueFits(t, x)) return false;
            key = k; kind = t; value = x;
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
    public enum ScriptRollArrival { Queued, LateSame, LateDiffers, Dropped }

    /// <summary>A joined copy's host results per element, and its own rolls made before the host's result came.</summary>
    public sealed class ScriptRolls
    {
        sealed class Entry { public string Value; public double At; }
        readonly Dictionary<string, Queue<Entry>> _host = new Dictionary<string, Queue<Entry>>();
        readonly Dictionary<string, Queue<Entry>> _own = new Dictionary<string, Queue<Entry>>();
        int _count;
        public int Received, Used, OwnRolls, LateSame, LateDiffers, Expired;
        public const int MaxEntries = 512, MaxPerKey = 16;

        /// <summary>
        /// The host's result for an element. When this copy already rolled its own for the same element (within
        /// <see cref="Scriptroll.KeepSeconds"/>), the result answers that roll (compared; not kept for a later one), so
        /// the next run of the element waits for the host's next result. <paramref name="own"/> is that own value.
        /// </summary>
        public ScriptRollArrival Put(string key, string value, double now, out string own)
        {
            own = null;
            if (string.IsNullOrEmpty(key) || value == null) return ScriptRollArrival.Dropped;
            Received++;
            Entry mine = TakeFresh(_own, key, now, false);
            if (mine != null)
            {
                own = mine.Value;
                if (mine.Value == value) { LateSame++; return ScriptRollArrival.LateSame; }
                LateDiffers++;
                return ScriptRollArrival.LateDiffers;
            }
            if (_count >= MaxEntries) { _host.Clear(); _own.Clear(); _count = 0; }
            Add(_host, key, value, now);
            return ScriptRollArrival.Queued;
        }

        /// <summary>The oldest host result waiting for this element (used once), or null: this copy rolls its own and calls <see cref="Own"/>.</summary>
        public string Take(string key, double now)
        {
            if (string.IsNullOrEmpty(key)) return null;
            Entry e = TakeFresh(_host, key, now, true);
            if (e == null) return null;
            Used++;
            return e.Value;
        }

        /// <summary>This copy rolled its own for the element (no host result waiting): kept so the host's later result is compared with it.</summary>
        public void Own(string key, string value, double now)
        {
            OwnRolls++;
            if (string.IsNullOrEmpty(key) || value == null) return;
            if (_count >= MaxEntries) { _host.Clear(); _own.Clear(); _count = 0; }
            Add(_own, key, value, now);
        }

        /// <summary>Host results waiting (fresh or not yet dropped).</summary>
        public int Waiting { get { int n = 0; foreach (var q in _host.Values) n += q.Count; return n; } }

        public void Forget() { _host.Clear(); _own.Clear(); _count = 0; }

        void Add(Dictionary<string, Queue<Entry>> into, string key, string value, double now)
        {
            Queue<Entry> q;
            if (!into.TryGetValue(key, out q)) into[key] = q = new Queue<Entry>();
            if (q.Count >= MaxPerKey) { q.Dequeue(); _count--; }   // an element run every frame keeps only its newest results
            q.Enqueue(new Entry { Value = value, At = now });
            _count++;
        }

        Entry TakeFresh(Dictionary<string, Queue<Entry>> from, string key, double now, bool countExpired)
        {
            Queue<Entry> q;
            if (!from.TryGetValue(key, out q)) return null;
            Entry found = null;
            while (q.Count > 0)
            {
                Entry e = q.Dequeue();
                _count--;
#if COOP_MUT
                if (Mut.On("scriptrolls_never_expire")) { found = e; break; }
#endif
                if (now - e.At > Scriptroll.KeepSeconds || now < e.At) { if (countExpired) Expired++; continue; }
                found = e;
                break;
            }
            if (q.Count == 0) from.Remove(key);
            return found;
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
