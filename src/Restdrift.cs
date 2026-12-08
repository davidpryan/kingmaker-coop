using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The field lookups of src/Game/GameBridge.Restdrift.cs belong to the switch "restdrift" (see OwnerPart).</summary>
        static readonly OwnerPart RestdriftOwners = new OwnerPart(FeatureSwitches.RestDrift, "src/Restdrift.cs").Files("GameBridge.Restdrift.cs");
    }

    /// <summary>
    /// Thread "restdrift" (switch "restdrift", follow-up of PR 800), free of game types. Game state that changes over
    /// rests and time skips and was compared by nothing, so it was left to the host's save that a skip of more than
    /// 3 hours loads. A short skip, a missed message or a joined copy's own game left it apart for good. Three new story
    /// keys compare it in the state check and are corrected in place from the host's repair detail (repair.ask /
    /// repair.data, the existing "patch first, reload last" path), and one report-only key shows the vendors:
    /// <list type="bullet">
    /// <item>story.encounters: Player.REManager, the random encounter timers: the last encounter time per region (the
    /// chance is lower soon after one), the run of normal encounters (the next hard-encounter chance) and the last camp
    /// encounter time. Times count as the same within an hour (each copy stamps them with its own clock).</item>
    /// <item>story.camp: Player.Camping: the extra camp encounters a story added (AddCampingEncounter), the known cooking
    /// recipes and the bark banters played with their counts (story conditions read BarkBanterPlayed).</item>
    /// <item>story.compstories: Player.CompanionStories, the companion stories unlocked.</item>
    /// <item>info.vendors (report only): the shared vendor tables (Player.SharedVendorTables). There is no timed restock
    /// in 2.1.7b (IL); goods change by deals, story actions and CleanupStoreItems when trading opens, and a joined copy
    /// takes the host's whole list each time trading opens (thread "vendor"), so this only shows drift between.</item>
    /// </list>
    /// A copy that lacks a blueprint the host's detail names (a DLC this game does not have) keeps it as "absent here"
    /// and counts it as present in its own values, so the same missing blueprint does not load the host's save again and
    /// again (as DlcsaveDigestItems does for items).
    /// </summary>
    public static class Restdrift
    {
        public const string EncountersKey = "story.encounters", CampKey = "story.camp", StoriesKey = "story.compstories", VendorsKey = "info.vendors";
        public static readonly string[] StoryKeys = { EncountersKey, CampKey, StoriesKey };
        /// <summary>Times the copies stamp with their own clocks count as the same within this many hours.</summary>
        public const double SameHours = 1.0;

        public static bool IsStoryKey(string key) { return key == EncountersKey || key == CampKey || key == StoriesKey; }

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>FNV-1a, 32 bits, as 8 hex digits: a short stable print of a sorted list (same on every machine).</summary>
        public static string Hash(IEnumerable<string> sorted)
        {
            uint h = 2166136261;
            foreach (string s in sorted ?? Enumerable.Empty<string>())
            {
                foreach (char c in s) { h ^= c; h *= 16777619; }
                h ^= '\n'; h *= 16777619;
            }
            return h.ToString("x8", Inv);
        }

        /// <summary>"n:hash" of a set (sorted, each entry once); "0" when empty.</summary>
        public static string SetPrint(IEnumerable<string> entries)
        {
            var list = (entries ?? Enumerable.Empty<string>()).Where(e => !string.IsNullOrEmpty(e)).Distinct().OrderBy(e => e, StringComparer.Ordinal).ToList();
            return list.Count == 0 ? "0" : list.Count.ToString(Inv) + ":" + Hash(list);
        }

        // ---------------------------------------------------------------- story.encounters

        public sealed class Encounters
        {
            /// <summary>m_SecuenceOfNormalEncountersLength.</summary>
            public int Seq;
            /// <summary>m_LastCampEncounterTime, game time ticks.</summary>
            public long CampTicks;
            /// <summary>m_LastEncounterInRegionTime: region (RegionId as a number) -> game time ticks.</summary>
            public SortedDictionary<int, long> Regions = new SortedDictionary<int, long>();
        }

        static string Hours(long ticks) { return (ticks / (double)TimeSpan.TicksPerHour).ToString("0.0", Inv); }

        /// <summary>The state-check value: "seq=3;camp=120.5;r=1@100.0,5@50.2" (times in game hours).</summary>
        public static string EncountersText(Encounters e)
        {
            if (e == null) return "";
            return "seq=" + e.Seq.ToString(Inv) + ";camp=" + Hours(e.CampTicks) + ";r=" + string.Join(",", e.Regions.Select(kv => kv.Key.ToString(Inv) + "@" + Hours(kv.Value)).ToArray());
        }

        /// <summary>Reads a state-check value back (times as hours); null when it is not one.</summary>
        static Dictionary<string, double> ParseText(string text, out int seq, out double camp)
        {
            seq = 0; camp = 0;
            if (string.IsNullOrEmpty(text)) return null;
            var regions = new Dictionary<string, double>(StringComparer.Ordinal);
            bool haveSeq = false, haveCamp = false;
            foreach (string part in text.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq <= 0) return null;
                string name = part.Substring(0, eq), value = part.Substring(eq + 1);
                if (name == "seq") haveSeq = int.TryParse(value, NumberStyles.Integer, Inv, out seq);
                else if (name == "camp") haveCamp = double.TryParse(value, NumberStyles.Float, Inv, out camp);
                else if (name == "r")
                {
                    if (value.Length == 0) continue;
                    foreach (string r in value.Split(','))
                    {
                        int at = r.IndexOf('@'); double h;
                        if (at <= 0 || !double.TryParse(r.Substring(at + 1), NumberStyles.Float, Inv, out h)) return null;
                        regions[r.Substring(0, at)] = h;
                    }
                }
            }
            return haveSeq && haveCamp ? regions : null;
        }

        /// <summary>
        /// Two story.encounters values are the same when the runs are equal, the same regions have a time, and every
        /// time is within <see cref="SameHours"/> (each copy stamps an encounter with its own clock, a little apart).
        /// </summary>
        public static bool SameEncounters(string a, string b)
        {
            if (a == b) return true;
            int sa, sb; double ca, cb;
            var ra = ParseText(a, out sa, out ca); var rb = ParseText(b, out sb, out cb);
            if (ra == null || rb == null) return false;
            double tolerance = SameHours;
#if COOP_MUT
            if (Mut.On("restdrift_times_exact")) tolerance = 0;   // twin: a minute between the copies' clocks is a difference
#endif
            if (sa != sb || Math.Abs(ca - cb) > tolerance + 1e-9 || ra.Count != rb.Count) return false;
            foreach (var kv in ra)
            {
                double other;
                if (!rb.TryGetValue(kv.Key, out other) || Math.Abs(kv.Value - other) > tolerance + 1e-9) return false;
            }
            return true;
        }

        /// <summary>Whether two values of this key count as the same (Session's CloseEnough for these keys).</summary>
        public static bool Same(string key, string a, string b)
        {
            if (key == EncountersKey) return SameEncounters(a, b);
            return a == b;
        }

        /// <summary>Host: the repair detail for story.encounters.</summary>
        public static void PutEncounters(Dictionary<string, string> d, Encounters e)
        {
            if (d == null || e == null) return;
            d["re"] = "1";
            d["re.seq"] = e.Seq.ToString(Inv);
            d["re.camp"] = e.CampTicks.ToString(Inv);
            d["re.r"] = string.Join(",", e.Regions.Select(kv => kv.Key.ToString(Inv) + "=" + kv.Value.ToString(Inv)).ToArray());
        }

        /// <summary>Client: the host's encounter timers from the detail, or null with why.</summary>
        public static Encounters ReadEncounters(Dictionary<string, string> v, out string why)
        {
            why = null;
            string s;
            if (v == null || !v.TryGetValue("re", out s) || s != "1") { why = "no encounter timers in the host's detail"; return null; }
            var e = new Encounters();
            if (!v.TryGetValue("re.seq", out s) || !int.TryParse(s, NumberStyles.Integer, Inv, out e.Seq)) { why = "the host's run of normal encounters cannot be read"; return null; }
            if (!v.TryGetValue("re.camp", out s) || !long.TryParse(s, NumberStyles.Integer, Inv, out e.CampTicks)) { why = "the host's last camp encounter time cannot be read"; return null; }
            if (v.TryGetValue("re.r", out s) && s.Length > 0)
                foreach (string r in s.Split(','))
                {
                    int eq = r.IndexOf('='); int region; long ticks;
                    if (eq <= 0 || !int.TryParse(r.Substring(0, eq), NumberStyles.Integer, Inv, out region) || !long.TryParse(r.Substring(eq + 1), NumberStyles.Integer, Inv, out ticks))
                    { why = "a region time of the host cannot be read (" + r + ")"; return null; }
                    e.Regions[region] = ticks;
                }
            return e;
        }

        // ---------------------------------------------------------------- story.camp

        public sealed class Camp
        {
            /// <summary>CampingState.ExtraEncounters, blueprint guids in the host's order (the rest roll tries them in order).</summary>
            public List<string> Extra = new List<string>();
            /// <summary>CampingState.KnownRecipes, guids in order.</summary>
            public List<string> Recipes = new List<string>();
            /// <summary>CampingState.PlayedBanters: banter guid -> times played.</summary>
            public SortedDictionary<string, int> Banters = new SortedDictionary<string, int>(StringComparer.Ordinal);
        }

        static IEnumerable<string> BanterEntries(IDictionary<string, int> b) { return (b ?? new Dictionary<string, int>()).Select(kv => kv.Key + "=" + kv.Value.ToString(Inv)); }

        /// <summary>The state-check value: "enc=n:hash;rec=n:hash;ban=n:hash" (each part "0" when empty).</summary>
        public static string CampText(Camp c)
        {
            if (c == null) return "";
            return "enc=" + SetPrint(c.Extra) + ";rec=" + SetPrint(c.Recipes) + ";ban=" + SetPrint(BanterEntries(c.Banters));
        }

        /// <summary>Host: the repair detail for story.camp.</summary>
        public static void PutCamp(Dictionary<string, string> d, Camp c)
        {
            if (d == null || c == null) return;
            d["camp"] = "1";
            d["camp.e"] = string.Join(",", c.Extra.ToArray());
            d["camp.r"] = string.Join(",", c.Recipes.ToArray());
            d["camp.b"] = string.Join(",", BanterEntries(c.Banters).ToArray());
        }

        static List<string> Guids(string s) { return string.IsNullOrEmpty(s) ? new List<string>() : s.Split(',').Where(x => x.Length > 0).ToList(); }

        /// <summary>Client: the host's camp state from the detail, or null with why.</summary>
        public static Camp ReadCamp(Dictionary<string, string> v, out string why)
        {
            why = null;
            string s;
            if (v == null || !v.TryGetValue("camp", out s) || s != "1") { why = "no camp state in the host's detail"; return null; }
            var c = new Camp();
            if (v.TryGetValue("camp.e", out s)) c.Extra = Guids(s);
            if (v.TryGetValue("camp.r", out s)) c.Recipes = Guids(s);
            if (v.TryGetValue("camp.b", out s))
                foreach (string b in Guids(s))
                {
                    int eq = b.IndexOf('='); int n;
                    if (eq <= 0 || !int.TryParse(b.Substring(eq + 1), NumberStyles.Integer, Inv, out n)) { why = "a played banter of the host cannot be read (" + b + ")"; return null; }
                    c.Banters[b.Substring(0, eq)] = n;
                }
            return c;
        }

        // ---------------------------------------------------------------- story.compstories

        /// <summary>The state-check value: "n:hash" of the unlocked story guids ("0" when none).</summary>
        public static string StoriesText(IEnumerable<string> stories) { return SetPrint(stories); }

        public static void PutStories(Dictionary<string, string> d, IEnumerable<string> stories)
        {
            if (d == null) return;
            d["cs"] = "1";
            d["cs.list"] = string.Join(",", (stories ?? Enumerable.Empty<string>()).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray());
        }

        public static List<string> ReadStories(Dictionary<string, string> v, out string why)
        {
            why = null;
            string s;
            if (v == null || !v.TryGetValue("cs", out s) || s != "1") { why = "no companion stories in the host's detail"; return null; }
            return v.TryGetValue("cs.list", out s) ? Guids(s) : new List<string>();
        }

        // ---------------------------------------------------------------- plans

        /// <summary>What a list here needs to become the host's: entries to add and to take away (in the host's order).</summary>
        public sealed class ListPlan
        {
            public List<string> Add = new List<string>(), Remove = new List<string>();
            public bool Nothing { get { return Add.Count == 0 && Remove.Count == 0; } }
            public override string ToString() { return "+" + Add.Count + " -" + Remove.Count; }
        }

        public static ListPlan PlanList(IEnumerable<string> host, IEnumerable<string> here)
        {
            var h = (host ?? Enumerable.Empty<string>()).ToList(); var m = (here ?? Enumerable.Empty<string>()).ToList();
            var plan = new ListPlan();
            var hs = new HashSet<string>(h, StringComparer.Ordinal); var ms = new HashSet<string>(m, StringComparer.Ordinal);
            foreach (string x in h) if (!ms.Contains(x) && !plan.Add.Contains(x)) plan.Add.Add(x);
            foreach (string x in m) if (!hs.Contains(x) && !plan.Remove.Contains(x)) plan.Remove.Add(x);
            return plan;
        }

        // ---------------------------------------------------------------- blueprints absent here

        /// <summary>
        /// Client: what the host's detail named that this game has no blueprint for, per kind ("enc", "rec", "ban",
        /// "story"). Counted as present in this copy's own values, so they compare equal to the host's. Cleared when the
        /// session ends.
        /// </summary>
        public sealed class Absent
        {
            readonly Dictionary<string, Dictionary<string, int>> _by = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
            public int Count { get { return _by.Values.Sum(d => d.Count); } }
            public void Note(string kind, string guid, int value = 0)
            {
                Dictionary<string, int> d;
                if (!_by.TryGetValue(kind, out d)) _by[kind] = d = new Dictionary<string, int>(StringComparer.Ordinal);
                d[guid] = value;
            }
            /// <summary>Forget the kind's entries (before a fresh apply notes them again).</summary>
            public void Clear(string kind) { _by.Remove(kind); }
            public void Clear() { _by.Clear(); }
            public IEnumerable<string> Of(string kind) { Dictionary<string, int> d; return _by.TryGetValue(kind, out d) ? d.Keys.ToList() : new List<string>(); }
            public IEnumerable<KeyValuePair<string, int>> ValuesOf(string kind) { Dictionary<string, int> d; return _by.TryGetValue(kind, out d) ? d.ToList() : new List<KeyValuePair<string, int>>(); }

            /// <summary>This copy's camp state with the absent entries added, for the state-check value.</summary>
            public Camp Fold(Camp here)
            {
                if (here == null) return null;
                var c = new Camp { Extra = here.Extra.Concat(Of("enc")).ToList(), Recipes = here.Recipes.Concat(Of("rec")).ToList() };
                foreach (var kv in here.Banters) c.Banters[kv.Key] = kv.Value;
#if COOP_MUT
                if (!Mut.On("restdrift_absent_unfolded"))   // twin: a banter this game lacks keeps the camp key apart for ever
#endif
                foreach (var kv in ValuesOf("ban")) if (!c.Banters.ContainsKey(kv.Key)) c.Banters[kv.Key] = kv.Value;
                return c;
            }

            public IEnumerable<string> FoldStories(IEnumerable<string> here) { return (here ?? Enumerable.Empty<string>()).Concat(Of("story")); }
        }

        // ---------------------------------------------------------------- info.vendors (report only)

        /// <summary>"tables=n;goods=m;h=hash" of the shared vendor tables (table guid -> item guid -> count).</summary>
        public static string VendorsText(IEnumerable<KeyValuePair<string, IEnumerable<KeyValuePair<string, int>>>> tables)
        {
            var lines = new List<string>(); int count = 0; long goods = 0;
            foreach (var t in tables ?? Enumerable.Empty<KeyValuePair<string, IEnumerable<KeyValuePair<string, int>>>>())
            {
                count++;
                var items = new SortedDictionary<string, int>(StringComparer.Ordinal);
                foreach (var i in t.Value ?? Enumerable.Empty<KeyValuePair<string, int>>()) { int n; items.TryGetValue(i.Key, out n); items[i.Key] = n + i.Value; }
                foreach (var i in items) { lines.Add(t.Key + "/" + i.Key + "=" + i.Value.ToString(Inv)); goods += i.Value; }
            }
            lines.Sort(StringComparer.Ordinal);
            return "tables=" + count.ToString(Inv) + ";goods=" + goods.ToString(Inv) + ";h=" + Hash(lines);
        }

        // ---------------------------------------------------------------- lines

        /// <summary>The log line of a correction in place: "story.camp corrected in place from the host's: extra encounters +1 -0, ...".</summary>
        public static string Line(string key, IEnumerable<string> parts, int absent)
        {
            var list = (parts ?? Enumerable.Empty<string>()).Where(p => !string.IsNullOrEmpty(p)).ToList();
            return "Co-op: " + key + " corrected in place from the host's: " + (list.Count == 0 ? "nothing to change" : string.Join(", ", list.ToArray()))
                + (absent > 0 ? " (" + absent + " of the host's blueprint(s) are not in this game; counted as present)" : "");
        }
    }
}
