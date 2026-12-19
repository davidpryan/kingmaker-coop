using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    // Thread "soak": long unattended stress runs of the test bot. Game-free (no game or Steam types), tested in
    // tests/SoakTest.cs. TestBot drives a soak with these pieces:
    //   SoakPlan       the run.txt line "soak: <minutes> [seed <n>] [options]" (plus options in lag.txt after a '#')
    //   SoakRandom     a seeded generator that gives the same numbers on every machine and runtime
    //   SoakMenu       the weighted menu of safe actions
    //   SoakGenerator  turns picks into script lines (H/C actions, waits, state checks, chaos events)
    //   SoakStats      counts of the steps' results per kind
    //   SoakFrames     frame times per minute
    //   SoakLog        counts problem lines ("... failed: ...", exceptions) in this copy's Co-op log
    //   SoakReport     builds the result file from the progress file (also after a crash)
    //   SoakFiles      progress file names, recovery of runs that never ended

    /// <summary>xorshift64*: the same sequence for a seed everywhere (System.Random's sequence is not promised across runtimes).</summary>
    public sealed class SoakRandom
    {
        ulong _s;
        public SoakRandom(long seed)
        {
            // splitmix64 of the seed, so small seeds (1, 2, 3) start far apart; never zero
            ulong z = unchecked((ulong)seed + 0x9E3779B97F4A7C15UL);
            z = unchecked((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL);
            z = unchecked((z ^ (z >> 27)) * 0x94D049BB133111EBUL);
            z ^= z >> 31;
            _s = z == 0 ? 0x2545F4914F6CDD1DUL : z;
        }
        public ulong NextULong()
        {
            _s ^= _s >> 12; _s ^= _s << 25; _s ^= _s >> 27;
            return unchecked(_s * 0x2545F4914F6CDD1DUL);
        }
        /// <summary>0 &lt;= result &lt; n (0 when n &lt;= 0).</summary>
        public int Next(int n) { return n <= 0 ? 0 : (int)(NextULong() % (ulong)n); }
        /// <summary>0 &lt;= result &lt; 1.</summary>
        public double NextDouble() { return (NextULong() >> 11) * (1.0 / 9007199254740992.0); }
        public double Range(double a, double b) { return a + (b - a) * NextDouble(); }
    }

    /// <summary>One network profile for the lag chaos: one-way latency and jitter in ms, loss in percent.</summary>
    public struct SoakProfile
    {
        public double LatencyMs, JitterMs, LossPercent;
        public SoakProfile(double latency, double jitter, double loss) { LatencyMs = latency; JitterMs = jitter; LossPercent = loss; }
        public override string ToString()
        {
            return Num(LatencyMs) + "/" + Num(JitterMs) + "/" + Num(LossPercent);
        }
        internal static string Num(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }
    }

    /// <summary>
    /// What a soak does. run.txt: "soak: &lt;minutes&gt; [seed &lt;n&gt;] [lag-every &lt;min&gt;] [profiles a/b/c,a/b/c...]
    /// [disconnect-every &lt;min&gt;] [radius &lt;m&gt;] [parts] [packets] [&lt;kind&gt;=&lt;weight&gt; ...]". The same options may follow a '#'
    /// in autotest/lag.txt as "# soak: lag-every 20 profiles ..." (the soak line wins where both say something).
    /// </summary>
    public sealed class SoakPlan
    {
        public double Minutes = 60;
        public long Seed = 1;
        public bool SeedGiven;
        public double LagEveryMinutes;          // 0 = no lag changes
        public List<SoakProfile> Profiles = new List<SoakProfile>();
        public double DisconnectEveryMinutes;   // 0 = no forced disconnects
        public double Radius = 6;               // metres a walk goes from where the soak started
        public bool Parts;                      // area-part moves (same-area teleports between enter points)
        /// <summary>#329 item 8: "packets": the soak's simulated loss hits each Steam-sized packet
        /// (LagTransport.SteamPacketBytes) instead of whole messages. Off by default, so runs stay comparable with earlier ones.</summary>
        public bool Packets;
        /// <summary>Soak 2026-12-14 (joined copies' live heap +13 MB/hour, 30 loads each): "loadprobe" switches the
        /// "loadprobe" feature on on every copy in the preamble, so the samples carry heap.load_delta_mb (the settled heap's
        /// step per load). Off by default: each load then costs a hitch of up to a second.</summary>
        public bool LoadProbe;
        public Dictionary<string, double> Weights = new Dictionary<string, double>(StringComparer.Ordinal);
        /// <summary>"cycle a,b,c": scenario files run in turn between the random actions (fights, travel, conversations,
        /// camp, saves and loads that the random menu never does), one every CycleEveryMinutes. Empty: none.</summary>
        public List<string> Cycle = new List<string>();
        public double CycleEveryMinutes = DefaultCycleEvery;
        public const double DefaultCycleEvery = 8;
        /// <summary>"check-every &lt;min&gt;": a state check across every copy at least this often, on top of every fifth action. 0 = off.</summary>
        public double CheckEveryMinutes;
        /// <summary>"guard go-on": a guard trip is noted and flagged but does not end the soak (default: it ends it).</summary>
        public bool GuardStops = true;
        /// <summary>"fuzz": random play beyond the safe menu: fights, conversations with whoever is near (random answers),
        /// trips through an area exit and back, experience for a level, kingdom days (SoakMenu.FuzzDefaults). Each is a
        /// short scenario file (tests/scenarios/fuzz-*.txt) given the generator's random picks. Off by default.</summary>
        public bool Fuzz;
        /// <summary>"fixtures a,b,c": the soak starts from the fixture save "Coop fixture a" (src/Fixture.cs) instead of a
        /// "Coop soak" save, and the host loads the next one every FixtureEveryMinutes (default: the minutes shared out).</summary>
        public List<string> Fixtures = new List<string>();
        public double FixtureEveryMinutes;

        public const double MaxMinutes = 24 * 60;
        public static readonly SoakProfile[] DefaultProfiles = { new SoakProfile(0, 0, 0), new SoakProfile(80, 20, 1), new SoakProfile(150, 50, 5), new SoakProfile(300, 100, 10) };

        public static bool IsSoakLine(string line)
        {
            return line != null && line.TrimStart().StartsWith("soak:", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Reads the soak line and (optionally) lag.txt's "# soak: ..." options. Null with a reason when it cannot.</summary>
        public static SoakPlan Parse(string line, string lagText, out string error)
        {
            error = null;
            var plan = new SoakPlan();
            if (!IsSoakLine(line)) { error = "not a soak line"; return null; }
            string extra = LagOptions(lagText);
            if (extra != null && !plan.Read(extra, false, out error)) { error = "lag.txt: " + error; return null; }
            if (!plan.Read(line.TrimStart().Substring(5), true, out error)) return null;
            if (plan.LagEveryMinutes > 0 && plan.Profiles.Count == 0) plan.Profiles.AddRange(DefaultProfiles);
            return plan;
        }

        /// <summary>The text after "soak:" in a '#' comment of lag.txt, or null.</summary>
        static string LagOptions(string lagText)
        {
            if (string.IsNullOrEmpty(lagText)) return null;
            foreach (string raw in lagText.Split('\n'))
            {
                int hash = raw.IndexOf('#');
                if (hash < 0) continue;
                string rest = raw.Substring(hash + 1).Trim();
                if (rest.StartsWith("soak:", StringComparison.OrdinalIgnoreCase)) return rest.Substring(5);
            }
            return null;
        }

        bool Read(string text, bool main, out string error)
        {
            error = null;
            string[] w = text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            int i = 0;
            if (main)
            {
                double minutes;
                if (w.Length == 0 || !TryNum(w[0], out minutes) || minutes <= 0 || minutes > MaxMinutes) { error = "soak: needs the minutes first (1 to " + MaxMinutes + "), e.g. 'soak: 480 seed 7'"; return false; }
                Minutes = minutes; i = 1;
            }
            for (; i < w.Length; i++)
            {
                string k = w[i].ToLowerInvariant();
                double v;
                if (k == "parts") { Parts = true; continue; }
                if (k == "packets") { Packets = true; continue; }
                if (k == "loadprobe") { LoadProbe = true; continue; }
                if (k == "fuzz") { Fuzz = true; continue; }
                if (k == "guard")
                {
                    string g = i + 1 < w.Length ? w[++i].ToLowerInvariant() : "";
                    if (g != "go-on" && g != "stop") { error = "guard takes go-on or stop"; return false; }
                    GuardStops = g == "stop"; continue;
                }
                if (k.Contains("="))
                {
                    string kind = k.Substring(0, k.IndexOf('='));
                    if (!TryNum(k.Substring(k.IndexOf('=') + 1), out v) || v < 0) { error = "weight for '" + kind + "' must be a number of 0 or more"; return false; }
                    if (!SoakMenu.Kinds.Contains(kind)) { error = "no action kind '" + kind + "' (kinds: " + string.Join(", ", SoakMenu.Kinds.ToArray()) + ")"; return false; }
                    Weights[kind] = v; continue;
                }
                if (Array.IndexOf(ValueOptions, k) < 0) { error = "unknown soak option '" + w[i] + "' (" + OptionList + ")"; return false; }
                if (i + 1 >= w.Length) { error = "'" + w[i] + "' needs a value after it"; return false; }
                string val = w[++i];
                if (k == "cycle")
                {
                    var names = val.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
                    string bad = names.FirstOrDefault(n => !IsScenarioName(n));
                    if (names.Count == 0 || bad != null) { error = "cycle takes scenario names, comma separated with no spaces (e.g. soak-fight,soak-talk), not '" + (bad ?? val) + "'"; return false; }
                    Cycle = names; continue;
                }
                if (k == "fixtures" || k == "fixture")
                {
                    var tags = val.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(n => n.Trim()).Where(n => n.Length > 0).ToList();
                    string bad = tags.FirstOrDefault(n => !Fixture.TagOk(n));
                    if (tags.Count == 0 || bad != null) { error = "fixtures takes fixture tags (letters, digits, '-'), comma separated with no spaces (e.g. irovetti-synth,nyrissa-synth), not '" + (bad ?? val) + "'"; return false; }
                    Fixtures = tags; continue;
                }
                if (k == "profiles")
                {
                    var list = new List<SoakProfile>();
                    foreach (string p in val.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string[] n = p.Split('/');
                        double a = 0, b = 0, c = 0;
                        if (n.Length < 1 || n.Length > 3 || !TryNum(n[0], out a) || (n.Length > 1 && !TryNum(n[1], out b)) || (n.Length > 2 && !TryNum(n[2], out c)) || a < 0 || b < 0 || c < 0 || c > 90)
                        { error = "profiles are latency/jitter/loss in ms, ms and percent, comma separated (e.g. 0/0/0,150/50/5), not '" + p + "'"; return false; }
                        list.Add(new SoakProfile(a, Math.Min(b, a), c));
                    }
                    if (list.Count == 0) { error = "profiles needs at least one latency/jitter/loss"; return false; }
                    Profiles = list; continue;
                }
                if (!TryNum(val, out v)) { error = "'" + w[i - 1] + "' needs a number, not '" + val + "'"; return false; }
                switch (k)
                {
                    case "seed": Seed = (long)v; SeedGiven = true; break;
                    case "lag-every": if (v < 1 && v != 0) { error = "lag-every is at least 1 minute (0 = off)"; return false; } LagEveryMinutes = v; break;
                    case "disconnect-every": if (v < 2 && v != 0) { error = "disconnect-every is at least 2 minutes (0 = off)"; return false; } DisconnectEveryMinutes = v; break;
                    case "radius": if (v < 1 || v > 30) { error = "radius is 1 to 30 metres"; return false; } Radius = v; break;
                    case "cycle-every": if (v < 1) { error = "cycle-every is at least 1 minute"; return false; } CycleEveryMinutes = v; break;
                    case "check-every": if (v < 1 && v != 0) { error = "check-every is at least 1 minute (0 = off)"; return false; } CheckEveryMinutes = v; break;
                    case "fixture-every": if (v < 5) { error = "fixture-every is at least 5 minutes"; return false; } FixtureEveryMinutes = v; break;
                    default: error = "unknown soak option '" + w[i - 1] + "' (" + OptionList + ")"; return false;
                }
            }
            return true;
        }

        static readonly string[] ValueOptions = { "seed", "lag-every", "profiles", "disconnect-every", "radius", "cycle", "cycle-every", "check-every", "fixtures", "fixture", "fixture-every" };
        const string OptionList = "seed, lag-every, profiles, disconnect-every, radius, cycle, cycle-every, check-every, fixtures, fixture-every, guard go-on|stop, parts, packets, loadprobe, fuzz, <kind>=<weight>";

        /// <summary>Minutes on each fixture: fixture-every, or the soak's minutes shared out evenly (one fixture: all of them).</summary>
        public double FixtureMinutes { get { return Fixtures.Count == 0 ? 0 : FixtureEveryMinutes > 0 ? FixtureEveryMinutes : Minutes / Fixtures.Count; } }

        /// <summary>A scenario file's name as "include" takes it: letters, digits, '-' and '_'.</summary>
        public static bool IsScenarioName(string n)
        {
            return !string.IsNullOrEmpty(n) && n.All(c => char.IsLetterOrDigit(c) || c == '-' || c == '_');
        }

        static bool TryNum(string s, out double v)
        {
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
        }

        public string Describe()
        {
            var parts = new List<string> { "minutes=" + SoakProfile.Num(Minutes), "seed=" + Seed, "radius=" + SoakProfile.Num(Radius) };
            if (LagEveryMinutes > 0) parts.Add("lag-every=" + SoakProfile.Num(LagEveryMinutes) + " profiles=" + string.Join(",", Profiles.Select(p => p.ToString()).ToArray()));
            if (DisconnectEveryMinutes > 0) parts.Add("disconnect-every=" + SoakProfile.Num(DisconnectEveryMinutes));
            if (Parts) parts.Add("parts");
            if (Packets) parts.Add("packets");
            if (LoadProbe) parts.Add("loadprobe");
            if (Cycle.Count > 0) parts.Add("cycle=" + string.Join(",", Cycle.ToArray()) + " cycle-every=" + SoakProfile.Num(CycleEveryMinutes));
            if (CheckEveryMinutes > 0) parts.Add("check-every=" + SoakProfile.Num(CheckEveryMinutes));
            if (!GuardStops) parts.Add("guard=go-on");
            if (Fuzz) parts.Add("fuzz");
            if (Fixtures.Count > 0) parts.Add("fixtures=" + string.Join(",", Fixtures.ToArray()) + (Fixtures.Count > 1 ? " fixture-every=" + SoakProfile.Num(FixtureMinutes) : ""));
            foreach (var kv in Weights.OrderBy(k => k.Key, StringComparer.Ordinal)) parts.Add(kv.Key + "=" + SoakProfile.Num(kv.Value));
            return string.Join(" ", parts.ToArray());
        }
    }

    /// <summary>The weighted menu of safe actions. Every kind maps to bot actions that already exist (see SoakGenerator).</summary>
    public sealed class SoakMenu
    {
        /// <summary>Default weights. "parts" is 0 unless the plan says "parts".</summary>
        public static readonly KeyValuePair<string, double>[] Defaults =
        {
            new KeyValuePair<string, double>("walk.host", 20),
            new KeyValuePair<string, double>("walk.client", 20),
            new KeyValuePair<string, double>("check", 8),
            new KeyValuePair<string, double>("pause.host", 4),
            new KeyValuePair<string, double>("pause.client", 4),
            new KeyValuePair<string, double>("loot.host", 3),
            new KeyValuePair<string, double>("loot.client", 5),
            new KeyValuePair<string, double>("stash.host", 3),
            new KeyValuePair<string, double>("stash.client", 5),
            new KeyValuePair<string, double>("save", 2),
            new KeyValuePair<string, double>("handoff", 1),
            new KeyValuePair<string, double>("rest", 2),
            new KeyValuePair<string, double>("rejoin", 1),
            new KeyValuePair<string, double>("parts", 0),
            // #1115 control: the host loads a save of its own as the joined copies load the host's (0 unless the plan
            // says "hostload=N"); with "loadprobe" the host's heap per load says whether the game or the join path keeps it
            new KeyValuePair<string, double>("hostload", 0),
            // "fuzz" only (0 otherwise): each runs a tests/scenarios/fuzz-<kind>.txt with the generator's picks
            new KeyValuePair<string, double>("fight", 0),
            new KeyValuePair<string, double>("talk", 0),
            new KeyValuePair<string, double>("travel", 0),
            new KeyValuePair<string, double>("levelup", 0),
            new KeyValuePair<string, double>("kingdom", 0),
        };
        /// <summary>Weights of the random-play kinds with "fuzz" (each is a whole short scenario, so a few per hour each).</summary>
        public static readonly Dictionary<string, double> FuzzDefaults = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            { "fight", 3 }, { "talk", 3 }, { "travel", 2 }, { "levelup", 1 }, { "kingdom", 1 },
        };
        public static readonly List<string> Kinds = Defaults.Select(d => d.Key).ToList();

        readonly List<KeyValuePair<string, double>> _entries = new List<KeyValuePair<string, double>>();
        public double Total { get; private set; }

        public SoakMenu(IEnumerable<KeyValuePair<string, double>> entries)
        {
            foreach (var e in entries) if (e.Value > 0) { _entries.Add(e); Total += e.Value; }
        }

        public static SoakMenu For(SoakPlan plan)
        {
            return new SoakMenu(Defaults.Select(d =>
            {
                double w;
                if (plan.Weights.TryGetValue(d.Key, out w)) return new KeyValuePair<string, double>(d.Key, w);
                if (d.Key == "parts" && plan.Parts) return new KeyValuePair<string, double>(d.Key, 3);
                if (plan.Fuzz && FuzzDefaults.TryGetValue(d.Key, out w)) return new KeyValuePair<string, double>(d.Key, w);
                return d;
            }));
        }

        /// <summary>A kind by weight; only kinds <paramref name="allowed"/> accepts (null = all). Null if none is left.</summary>
        public string Pick(SoakRandom random, Func<string, bool> allowed = null)
        {
            var usable = allowed == null ? _entries : _entries.Where(e => allowed(e.Key)).ToList();
            double total = usable.Sum(e => e.Value);
            if (usable.Count == 0 || total <= 0) return null;
            double r = random.NextDouble() * total;
            foreach (var e in usable) { if (r < e.Value) return e.Key; r -= e.Value; }
            return usable[usable.Count - 1].Key;
        }
    }

    /// <summary>One script line and the kind of action it belongs to.</summary>
    public struct SoakLine
    {
        public string Line, Kind;
        public SoakLine(string line, string kind) { Line = line; Kind = kind; }
        public override string ToString() { return Line; }
    }

    /// <summary>
    /// Makes the soak's script lines, a few at a time. Each action is followed by a short wait; every fifth action
    /// (and every "check") by a state check. Chaos events come first when due, then a timed state check
    /// (check-every), then the next cycle scenario (cycle-every). Party members are given by their number in the party
    /// list, split by who owns them: the host's, and per joined copy (C1, C2, C3 on a table of three or four; a table of
    /// two has one joined copy, written "C" as before, so two-copy soaks pick exactly as they always did).
    /// </summary>
    public sealed class SoakGenerator
    {
        /// <summary>#1115: the plain manual save the "hostload" action writes and loads on the host (not a "Coop" name, so load-save picks it).</summary>
        public const string HostLoadSave = "SoakHostLoad";
        public readonly SoakPlan Plan;
        readonly SoakRandom _random;
        readonly SoakMenu _menu;
        int _actions, _profile, _cycle, _fixture;
        double _nextLagAt, _nextDropAt, _nextCheckAt, _nextCycleAt, _nextFixtureAt;
        bool _cycleOut;   // the last lines handed out were a cycle scenario; the next call is after it ended
        public SoakProfile? CurrentProfile { get; private set; }

        /// <summary>The line that asks the bot to put a scenario's lines in (the bot expands it; kind "cycle.&lt;name&gt;").</summary>
        public const string IncludeWord = "include";

        /// <summary>Soak 2026-12-14: one stack of the party's cheapest loose item into the container nearest party member `unit` (bot action fill-container).</summary>
        public static string FillLine(int unit) { return "fill-container near " + unit.ToString(CultureInfo.InvariantCulture) + " cheapest 1"; }

        public SoakGenerator(SoakPlan plan)
        {
            Plan = plan;
            _random = new SoakRandom(plan.Seed);
            _menu = SoakMenu.For(plan);
            _nextLagAt = plan.LagEveryMinutes > 0 ? 0 : double.MaxValue;   // the first profile at once
            _nextDropAt = plan.DisconnectEveryMinutes > 0 ? plan.DisconnectEveryMinutes : double.MaxValue;
            _nextCheckAt = plan.CheckEveryMinutes > 0 ? plan.CheckEveryMinutes : double.MaxValue;
            // the first cycle early (half the interval, at most 3 minutes in), so a broken scenario shows in the first minutes
            _nextCycleAt = plan.Cycle.Count > 0 ? Math.Min(3, plan.CycleEveryMinutes / 2) : double.MaxValue;
            // the first fixture is loaded before the soak starts (soak-load fixture); the next ones when their time comes
            _nextFixtureAt = plan.Fixtures.Count > 1 ? plan.FixtureMinutes : double.MaxValue;
        }

        /// <summary>The fixture the soak is on now (null without "fixtures").</summary>
        public string CurrentFixture { get { return Plan.Fixtures.Count == 0 ? null : Plan.Fixtures[_fixture % Plan.Fixtures.Count]; } }

        /// <summary>The scenario file a random-play kind runs ("fuzz-fight" for "fight"), or null for the other kinds.</summary>
        public static string FuzzScenario(string kind) { return SoakMenu.FuzzDefaults.ContainsKey(kind ?? "") ? "fuzz-" + kind : null; }

        /// <summary>Lines run once before the random actions (after any lines run.txt has after the soak line).</summary>
        public static List<SoakLine> Preamble() { return Preamble(2); }

        /// <summary>
        /// The preamble for a table of <paramref name="tableSize"/> copies: every copy notes its start points, and the
        /// joined copies get a character each (party member 0 to C1, 1 to C2, 2 to C3; the host keeps the rest).
        /// </summary>
        public static List<SoakLine> Preamble(int tableSize) { return Preamble(tableSize, false); }

        /// <summary>As above; <paramref name="loadProbe"/> (soak option "loadprobe") first switches the heap probe per load on on every copy.</summary>
        public static List<SoakLine> Preamble(int tableSize, bool loadProbe)
        {
            var probe = new List<SoakLine>();
            if (loadProbe) { probe.Add(new SoakLine("H feature " + FeatureSwitches.LoadProbe + " on", "setup")); probe.Add(new SoakLine((tableSize <= 2 ? "C" : "C*") + " feature " + FeatureSwitches.LoadProbe + " on", "setup")); }
            if (tableSize <= 2)
                return probe.Concat(new List<SoakLine>
                {
                    new SoakLine("H soak-begin", "setup"), new SoakLine("C soak-begin", "setup"),
                    new SoakLine("H assign 0 C", "setup"), new SoakLine("wait 3", "setup"), new SoakLine("expect-instep 30", "setup"),
                }).ToList();
            var lines = new List<SoakLine>(probe) { new SoakLine("H soak-begin", "setup"), new SoakLine("C* soak-begin", "setup") };
            for (int letter = 1; letter < Math.Min(tableSize, 4); letter++) lines.Add(new SoakLine("H assign " + (letter - 1) + " C" + letter, "setup"));
            lines.Add(new SoakLine("wait 3", "setup"));
            lines.Add(new SoakLine("expect-instep 30", "setup"));
            return lines;
        }

        /// <summary>The next lines at <paramref name="minute"/> of the soak (a table of two: one joined copy).</summary>
        public List<SoakLine> Next(double minute, IList<int> hostUnits, IList<int> clientUnits)
        {
            return Next(minute, hostUnits, new List<IList<int>> { clientUnits });
        }

        /// <summary>The next lines at <paramref name="minute"/>; <paramref name="byLetter"/>[0] is C1's party members, [1] C2's, ...</summary>
        public List<SoakLine> Next(double minute, IList<int> hostUnits, IList<IList<int>> byLetter)
        {
            var lines = new List<SoakLine>();
            var inv = CultureInfo.InvariantCulture;
            if (byLetter == null || byLetter.Count == 0) byLetter = new List<IList<int>> { new List<int>() };
            bool table = byLetter.Count > 1;
            if (_cycleOut) { _cycleOut = false; _nextCycleAt = minute + Plan.CycleEveryMinutes; }   // counted from the end of the last one
            if (minute >= _nextFixtureAt)
            {
                // the next fixture: the host loads it, every copy follows with the host's save, then the preamble again
                // (start points for walks, a character for each joined copy)
                _fixture++;
                _nextFixtureAt = minute + Plan.FixtureMinutes;
                string tag = CurrentFixture;
                lines.Add(new SoakLine("H fixture-load " + tag, "fixture"));
                lines.Add(new SoakLine("wait 45", "fixture"));
                lines.Add(new SoakLine("retry 120 " + (table ? "C*" : "C") + " expect-with-host", "fixture"));
                lines.Add(new SoakLine("expect-instep 90", "fixture"));
                foreach (SoakLine l in Preamble(byLetter.Count + 1)) lines.Add(new SoakLine(l.Line, "fixture"));
                return lines;
            }
            if (minute >= _nextLagAt && Plan.Profiles.Count > 0)
            {
                SoakProfile p = Plan.Profiles[_profile % Plan.Profiles.Count];
                _profile++;
                _nextLagAt = minute + Plan.LagEveryMinutes;
                CurrentProfile = p;
                string args = SoakProfile.Num(p.LatencyMs) + " " + SoakProfile.Num(p.JitterMs) + " " + SoakProfile.Num(p.LossPercent);
                lines.Add(new SoakLine("H soak-lag " + args, "chaos.lag"));
                lines.Add(new SoakLine((table ? "C* " : "C ") + "soak-lag " + args, "chaos.lag"));
                lines.Add(new SoakLine("wait 5", "chaos.lag"));
                lines.Add(new SoakLine("expect-instep 60", "chaos.lag"));
                return lines;
            }
            if (minute >= _nextDropAt)
            {
                _nextDropAt = minute + Plan.DisconnectEveryMinutes;
                lines.Add(new SoakLine(Letter(table ? 1 + _random.Next(byLetter.Count) : 0) + " soak-drop", "chaos.drop"));
                lines.Add(new SoakLine("wait 5", "chaos.drop"));
                lines.Add(new SoakLine("expect-instep 90", "chaos.drop"));
                return lines;
            }
            if (minute >= _nextCheckAt)
            {
                _nextCheckAt = minute + Plan.CheckEveryMinutes;
                lines.Add(new SoakLine("expect-instep 45", "check"));
                return lines;
            }
            if (minute >= _nextCycleAt && Plan.Cycle.Count > 0)
            {
                string name = Plan.Cycle[_cycle % Plan.Cycle.Count];
                _cycle++;
                _cycleOut = true;
                lines.Add(new SoakLine(IncludeWord + " " + name, "cycle." + name));
                return lines;
            }

            Func<string, bool> allowed = k =>
                (!k.EndsWith(".host") || hostUnits.Count > 0) && (!k.EndsWith(".client") || byLetter.Any(u => u.Count > 0)) || k.StartsWith("pause.");
            string kind = _menu.Pick(_random, allowed) ?? "check";
            string fuzz = FuzzScenario(kind);
            if (fuzz != null)
            {
                lines.Add(new SoakLine(IncludeWord + " " + fuzz + " " + FuzzArgs(kind, hostUnits, byLetter, table), "fuzz." + kind));
                _actions++;
                return lines;
            }
            bool host = kind.EndsWith(".host");
            string side = "H";
            IList<int> units = hostUnits;
            if (!host)
            {
                // a table: one joined copy at random among those that have a character (any copy for a pause or a rejoin)
                int letter = 0;
                if (table)
                {
                    bool needUnits = kind.EndsWith(".client") && !kind.StartsWith("pause.");
                    var usable = Enumerable.Range(0, byLetter.Count).Where(i => !needUnits || byLetter[i].Count > 0).ToList();
                    letter = 1 + usable[_random.Next(usable.Count)];
                }
                side = Letter(letter);
                units = byLetter[Math.Max(0, letter - 1)];
            }
            int unit = units.Count > 0 ? units[_random.Next(units.Count)] : 0;
            switch (kind)
            {
                case "walk.host":
                case "walk.client":
                {
                    // a point in a disc around where the soak started (soak-walk adds the start position)
                    double angle = _random.NextDouble() * Math.PI * 2, dist = Math.Sqrt(_random.NextDouble()) * Plan.Radius;
                    lines.Add(new SoakLine(side + " soak-walk " + unit + " " + (Math.Cos(angle) * dist).ToString("0.0", inv) + " " + (Math.Sin(angle) * dist).ToString("0.0", inv), kind));
                    break;
                }
                case "pause.host":
                case "pause.client":
                    lines.Add(new SoakLine(side + " pause", kind));
                    lines.Add(new SoakLine("wait " + (1 + _random.Next(4)), kind));
                    lines.Add(new SoakLine(side + " unpause", kind));
                    break;
                case "loot.host":
                case "loot.client":
                    // Soak 2026-12-14: 418 loot steps, every one "no container with anything in it" (the fixture's area
                    // has none left, and a looted chest stays empty through every handoff). fill-container (#142) puts one
                    // stack of the party's cheapest loose item into the container nearest that member on every copy first,
                    // as the loot-chest scenario does; it skips only when no container at all stands within 40 m.
                    // Soak 2026-12-17: the fixture has no container at all, so the host's fill-container makes a loot bag at the
                    // member (the way a dropped item does) and announces it; the wait lets it reach the joined copies, whose own
                    // fill-container then adds nothing to a host bag (the host's contents are the truth) or skips.
                    lines.Add(new SoakLine("H " + FillLine(unit), kind));
                    lines.Add(new SoakLine("wait 3", kind));
                    lines.Add(new SoakLine((table ? "C* " : "C ") + FillLine(unit), kind));
                    lines.Add(new SoakLine(side + " loot-chest " + unit, kind));
                    lines.Add(new SoakLine("wait 6", kind));
                    lines.Add(new SoakLine(side + " take-all", kind));
                    break;
                case "stash.host":
                case "stash.client":
                    lines.Add(new SoakLine(side + " soak-stash-put", kind));
                    lines.Add(new SoakLine("wait 3", kind));
                    lines.Add(new SoakLine("expect-instep 30", kind));
                    lines.Add(new SoakLine(side + " soak-stash-take", kind));
                    break;
                case "save": lines.Add(new SoakLine("H recover-ready-save", kind)); break;
                case "handoff":
                    lines.Add(new SoakLine("H handoff", kind));
                    lines.Add(new SoakLine("wait 45", kind));
                    lines.Add(new SoakLine("expect-instep 60", kind));
                    break;
                case "rest": lines.Add(new SoakLine("H rest", kind)); break;
                case "rejoin":
                    lines.Add(new SoakLine(side + " rejoin " + (3 + _random.Next(8)), kind));
                    lines.Add(new SoakLine("expect-instep 60", kind));
                    break;
                case "hostload":   // #1115: the host's own load, through the game's load path and not the join path
                    lines.Add(new SoakLine("H own-save " + HostLoadSave, kind));
                    lines.Add(new SoakLine("wait 10", kind));
                    lines.Add(new SoakLine("H load-save manual name " + HostLoadSave, kind));
                    lines.Add(new SoakLine("wait 45", kind));
                    lines.Add(new SoakLine("expect-instep 60", kind));
                    break;
                case "parts":
                    lines.Add(new SoakLine("H soak-part " + _random.Next(1000), kind));
                    lines.Add(new SoakLine("wait 8", kind));
                    lines.Add(new SoakLine("expect-instep 45", kind));
                    break;
                default:   // "check"
                    lines.Add(new SoakLine("expect-instep 30", "check"));
                    return lines;
            }
            _actions++;
            lines.Add(new SoakLine("wait " + (2 + _random.Next(5)), kind));
            if (_actions % 5 == 0 && !lines.Any(l => l.Line.StartsWith("expect-instep", StringComparison.Ordinal))) lines.Add(new SoakLine("expect-instep 30", "check"));
            return lines;
        }

        /// <summary>
        /// The picks a random-play scenario gets, as "name=value" words (SoakInclude puts each value where the file says
        /// $name): who = the copy that acts (H, C or C1..C3) and unit = one of that copy's own party members; for the
        /// rest see the files' headers. Every number comes from the soak's seeded generator, so a seed repeats them.
        /// </summary>
        string FuzzArgs(string kind, IList<int> hostUnits, IList<IList<int>> byLetter, bool table)
        {
            var sides = new List<KeyValuePair<string, IList<int>>>();
            if (hostUnits.Count > 0) sides.Add(new KeyValuePair<string, IList<int>>("H", hostUnits));
            for (int i = 0; i < byLetter.Count; i++) if (byLetter[i].Count > 0) sides.Add(new KeyValuePair<string, IList<int>>(Letter(table ? i + 1 : 0), byLetter[i]));
            if (sides.Count == 0) sides.Add(new KeyValuePair<string, IList<int>>("H", new List<int> { 0 }));
            var side = sides[_random.Next(sides.Count)];
            int unit = side.Value[_random.Next(side.Value.Count)];
            var all = hostUnits.Concat(byLetter.SelectMany(u => u)).Distinct().OrderBy(u => u).ToList();
            int any = all.Count > 0 ? all[_random.Next(all.Count)] : 0;
            string a = "who=" + side.Key + " unit=" + unit;
            switch (kind)
            {
                case "fight": return a + " n=" + (2 + _random.Next(5)) + " near=" + any + " dist=" + (8 + _random.Next(7)) + " secs=" + (10 + _random.Next(31));
                case "talk": return a + " a1=" + _random.Next(4) + " a2=" + _random.Next(4) + " a3=" + _random.Next(4);
                case "travel": return a + " n=" + _random.Next(1000) + " stay=" + (5 + _random.Next(16));
                case "levelup": return a + " any=" + any;
                case "kingdom": return a + " days=" + (1 + _random.Next(3));
                default: return a;
            }
        }

        /// <summary>"C" on a table of two (letter 0), "C1".."C3" on a bigger one.</summary>
        static string Letter(int letter) { return letter <= 0 ? "C" : "C" + letter; }
    }

    /// <summary>
    /// Random play on top of the soak ("fuzz", docs/soak.md): the picks a fuzz-*.txt scenario gets, and the trail of the
    /// latest steps that a desync report carries. Game-free.
    /// </summary>
    public static class FuzzPlay
    {
        /// <summary>Steps kept for a desync report.</summary>
        public const int TrailSize = 40;
        /// <summary>Desync reports written at most per soak (a copy that stays apart would otherwise write one per check).</summary>
        public const int MaxReports = 25;

        /// <summary>"a=1 who=C2" as a map; words without '=' or with an empty name are ignored.</summary>
        public static Dictionary<string, string> Args(IEnumerable<string> words)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string w in words ?? new string[0])
            {
                int eq = w == null ? -1 : w.IndexOf('=');
                if (eq <= 0) continue;
                d[w.Substring(0, eq)] = w.Substring(eq + 1);
            }
            return d;
        }

        /// <summary>The line with every $name of <paramref name="args"/> replaced, longest names first ($unit before $u).</summary>
        public static string Fill(string line, Dictionary<string, string> args)
        {
            if (string.IsNullOrEmpty(line) || line.IndexOf('$') < 0 || args == null) return line;
            foreach (var kv in args.OrderByDescending(k => k.Key.Length).ThenBy(k => k.Key, StringComparer.Ordinal))
                line = line.Replace("$" + kv.Key, kv.Value);
            return line;
        }

        /// <summary>A step for the trail: "m=12 fuzz.talk ok | C2 answer 1 if-open -> ok: chose ...".</summary>
        public static string TrailLine(int minute, string kind, string verdict, string line, string text)
        {
            text = text ?? "";
            if (text.Length > 300) text = text.Substring(0, 300) + "...";
            return "m=" + minute + " " + (kind ?? "?") + " " + verdict + " | " + (line ?? "") + " -> " + text;
        }

        /// <summary>A step that compares the copies (its failure is a desync, not an action that found nothing to do).</summary>
        public static bool IsCompare(string line)
        {
            string l = (line ?? "").Trim();
            if (l.StartsWith("always ", StringComparison.Ordinal)) l = l.Substring(7);
            if (l.StartsWith("retry ", StringComparison.Ordinal)) { string[] w = l.Split(new[] { ' ' }, 3); l = w.Length > 2 ? w[2] : ""; }
            return l.StartsWith("expect-instep", StringComparison.Ordinal) || l.StartsWith("expect-same", StringComparison.Ordinal)
                || l.EndsWith(" expect-with-host", StringComparison.Ordinal);
        }

        /// <summary>The desync report: what differed, how to start the same run again, and the steps before it.</summary>
        public static List<string> Report(string runId, int number, string plan, long seed, string fixture, int minute, string kind, string line, string text, IEnumerable<string> trail)
        {
            var r = new List<string>
            {
                "DESYNC " + number + " in soak " + runId + " at minute " + minute,
                "plan: " + plan,
                "fixture: " + (fixture ?? "(none: a Coop soak or co-op save)"),
                "same picks again: the same build, save" + (fixture != null ? " (Coop fixture " + fixture + ")" : "") + " and soak line with seed " + seed + " (the game's own answers may still differ)",
                "failed step (" + (kind ?? "?") + "): " + line,
                "result: " + (text ?? ""),
                "",
                "the last steps before it, oldest first:",
            };
            r.AddRange(trail ?? new string[0]);
            return r;
        }

        public static string ReportFile(string folder, string runId, int number)
        {
            return System.IO.Path.Combine(folder, "desync-" + runId + "-" + number.ToString("00", CultureInfo.InvariantCulture) + ".txt");
        }
    }

    /// <summary>Results of the soak's steps per kind: ok, skipped (nothing to do there now) or failed.</summary>
    public sealed class SoakStats
    {
        public sealed class Count { public int Ok, Skipped, Failed; }
        public readonly SortedDictionary<string, Count> Kinds = new SortedDictionary<string, Count>(StringComparer.Ordinal);
        public int Steps, Ok, Skipped, Failed, CheckSteps, CheckFailed;

        /// <summary>Failures that only mean "nothing to do here now" (an empty area, a refusal the game gives by design).</summary>
        static readonly string[] Benign =
        {
            "no container with anything in it", "nothing was opened to take from", "no loose item", "nothing in the shared stash",
            "nothing the soak put", "the party is in combat", "no other enter point", "is not in a game yet", "cannot rest in mode",
            "only the host keeps a save ready", "no body with anything",
            // random play (fuzz): nothing of that kind here now
            "no kingdom founded", "no usable area exit", "has a conversation to offer", "no living enemy within", "no other area to go to",
        };

        public static bool IsBenign(string result)
        {
            if (result == null) return false;
            if (result.IndexOf("-> skip:", StringComparison.Ordinal) >= 0 || result.StartsWith("skip:", StringComparison.Ordinal)) return true;   // the action itself said so
            foreach (string b in Benign) if (result.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>Notes one step. Returns "ok", "skipped" or "failed".</summary>
        public string Note(string kind, bool ok, string text, bool isCheck) { return Note(kind, ok, text, isCheck, false); }

        /// <summary>As above; <paramref name="skipped"/>: the bot already counted it as skipped (a step a skip left out).</summary>
        public string Note(string kind, bool ok, string text, bool isCheck, bool skipped)
        {
            Count c;
            if (!Kinds.TryGetValue(kind ?? "?", out c)) Kinds[kind ?? "?"] = c = new Count();
            Steps++;
            string verdict = ok ? "ok" : skipped || IsBenign(text) ? "skipped" : "failed";
            if (verdict == "ok") { c.Ok++; Ok++; } else if (verdict == "skipped") { c.Skipped++; Skipped++; } else { c.Failed++; Failed++; }
            if (isCheck) { CheckSteps++; if (!ok) CheckFailed++; }
            return verdict;
        }

        /// <summary>The counts as sample keys (act.&lt;kind&gt;.ok / .skipped / .failed), cumulative.</summary>
        public void AddTo(Dictionary<string, double> sample)
        {
            foreach (var kv in Kinds)
            {
                sample["act." + kv.Key + ".ok"] = kv.Value.Ok;
                sample["act." + kv.Key + ".skipped"] = kv.Value.Skipped;
                sample["act." + kv.Key + ".failed"] = kv.Value.Failed;
            }
            sample["steps.checks"] = CheckSteps;
            sample["steps.checks.failed"] = CheckFailed;
        }
    }

    /// <summary>Frame times of one minute: average and worst.</summary>
    public sealed class SoakFrames
    {
        double _sum, _max, _out; int _n;
        public void Add(float dt) { Add(dt, true); }
        /// <summary>
        /// One frame. Frames outside a game (a loading screen after a handoff, a load or a rejoin: few and long) are
        /// kept apart as frame.loading_s, so a minute with a load in it does not read as a minute of slow frames.
        /// </summary>
        public void Add(float dt, bool inGame)
        {
            if (dt <= 0) return;
            if (!inGame) { _out += dt; return; }
            _sum += dt; _n++; if (dt > _max) _max = dt;
        }
        /// <summary>frame.avg_ms, frame.max_ms, frame.count and frame.loading_s for the time since the last call; then starts again.</summary>
        public void TakeInto(Dictionary<string, double> sample)
        {
            sample["frame.avg_ms"] = _n > 0 ? Math.Round(_sum / _n * 1000, 2) : 0;
            sample["frame.max_ms"] = Math.Round(_max * 1000, 1);
            sample["frame.count"] = _n;
            sample["frame.loading_s"] = Math.Round(_out, 1);
            _sum = 0; _max = 0; _n = 0; _out = 0;
        }
    }

    /// <summary>
    /// Counts problem lines in this copy's Co-op log while a soak runs (GameBridge.Log calls Note). A line counts as an
    /// exception when it holds "Exception", as a failure when it holds " failed: " or " failed - ". The first
    /// distinct lines (numbers blanked) are kept, with how often each came.
    /// </summary>
    public static class SoakLog
    {
        static readonly object Lock = new object();
        public static bool Active;
        public static int Exceptions, Failures;
        /// <summary>Every line this copy's Co-op log got while the soak ran (#156: log.lines).</summary>
        public static int Lines;
        public const int KeepDistinct = 40;
        static readonly Dictionary<string, int> _seen = new Dictionary<string, int>(StringComparer.Ordinal);
        static readonly List<string> _order = new List<string>();
        static readonly Queue<string> _fresh = new Queue<string>();

        public static void Start() { lock (Lock) { Active = true; Exceptions = 0; Failures = 0; Lines = 0; _seen.Clear(); _order.Clear(); _fresh.Clear(); } }
        public static void Stop() { lock (Lock) Active = false; }

        const string StateCheckPrefix = "State check: ";
        /// <summary>A joined copy's state check that found values different from the host's (Session's report line).</summary>
        public static bool IsDifferingCheck(string line) { return line != null && line.StartsWith(StateCheckPrefix, StringComparison.Ordinal) && line.IndexOf(" values differ", StringComparison.Ordinal) >= 0; }

        public static bool IsException(string line) { return line != null && line.IndexOf("Exception", StringComparison.Ordinal) >= 0; }
        public static bool IsFailure(string line) { return line != null && (line.IndexOf(" failed: ", StringComparison.Ordinal) >= 0 || line.IndexOf(" failed - ", StringComparison.Ordinal) >= 0); }

        public static void Note(string line)
        {
            if (!Active || line == null) return;
            Lines++;
            // The bot's own step lines quote results ("fail: ..."); its "run failed:" and "poll failed:" still count.
            if (line.StartsWith("BOT PASS", StringComparison.Ordinal) || line.StartsWith("BOT FAIL", StringComparison.Ordinal) || line.StartsWith("BOT SKIP", StringComparison.Ordinal) || line.StartsWith("BOT step", StringComparison.Ordinal)) return;
            // Soak 2026-12-17: two state checks differed on a joined copy and the report could not say what; the line itself
            // (which values, host's and here) is kept, not counted as a problem (the counters already count it).
            if (IsDifferingCheck(line)) { Keep("state check: " + line.Substring(StateCheckPrefix.Length)); return; }
            bool ex = IsException(line), fail = !ex && IsFailure(line);
            if (!ex && !fail) return;
            lock (Lock)
            {
                if (ex) Exceptions++; else Failures++;
                string first = line.Split('\n')[0];
                if (first.Length > 240) first = first.Substring(0, 240);
                string key = Blank(first);
                int n;
                if (_seen.TryGetValue(key, out n)) { _seen[key] = n + 1; return; }
                if (_order.Count >= KeepDistinct) return;
                _seen[key] = 1; _order.Add(key);
                _fresh.Enqueue((ex ? "exception " : "failure ") + first);
            }
        }

        /// <summary>Keeps a distinct line for the report without counting it (the caller counts it elsewhere).</summary>
        public static void Keep(string text)
        {
            if (!Active || text == null) return;
            lock (Lock)
            {
                string first = text.Split('\n')[0];
                if (first.Length > 240) first = first.Substring(0, 240);
                string key = Blank(first);
                int n;
                if (_seen.TryGetValue(key, out n)) { _seen[key] = n + 1; return; }
                if (_order.Count >= KeepDistinct) return;
                _seen[key] = 1; _order.Add(key);
                _fresh.Enqueue(first);
            }
        }

        /// <summary>Distinct lines not taken before (each is handed out once).</summary>
        public static List<string> TakeFresh()
        {
            lock (Lock) { var l = _fresh.ToList(); _fresh.Clear(); return l; }
        }

        static string Blank(string s)
        {
            var b = new StringBuilder(s.Length);
            bool digits = false;
            foreach (char c in s)
            {
                if (char.IsDigit(c)) { if (!digits) b.Append('#'); digits = true; }
                else { b.Append(c); digits = false; }
            }
            return b.ToString();
        }
    }

    /// <summary>Which saves a soak may run on: ones named "Coop soak..." (made for it) or the mod's own co-op saves.</summary>
    public static class SoakSaves
    {
        public const string SoakName = "Coop soak", SyncName = "Coop sync";

        public static bool IsSoakSave(string name, string file)
        {
            return Starts(name, SoakName) || Has(file, "Coop_soak") || Has(file, "Coop soak");
        }

        public static bool Allowed(string name, string file)
        {
            return IsSoakSave(name, file) || IsFixture(name, file) || Starts(name, SyncName) || Has(file, "Coop_sync") || Has(file, "Coop sync");
        }

        /// <summary>A bot-built or hand-made chapter fixture ("Coop fixture &lt;tag&gt;", src/Fixture.cs): test saves, so a soak may play on them.</summary>
        public static bool IsFixture(string name, string file)
        {
            return Starts(name, Fixture.Prefix.TrimEnd()) || Has(file, Fixture.Prefix.TrimEnd().Replace(' ', '_')) || Has(file, Fixture.Prefix.TrimEnd());
        }

        static bool Starts(string s, string what) { return s != null && s.TrimStart().StartsWith(what, StringComparison.OrdinalIgnoreCase); }
        static bool Has(string s, string what) { return s != null && Path.GetFileName(s).IndexOf(what, StringComparison.OrdinalIgnoreCase) >= 0; }
    }

    /// <summary>Progress file lines: "KEY k=v k=v ..." and the sample encoding.</summary>
    public static class SoakFiles
    {
        public static string ProgressFile(string folder, string runId) { return Path.Combine(folder, "soak-progress-" + runId + ".txt"); }
        public static string ResultFile(string folder, string runId) { return Path.Combine(folder, "result-" + runId + ".txt"); }

        public static void Append(string file, string line)
        {
            try { File.AppendAllText(file, line + Environment.NewLine); } catch (Exception) { }
        }

        /// <summary>"k=v k=v" with invariant numbers, keys sorted. Spaces and '=' in keys become '_'.</summary>
        public static string Encode(Dictionary<string, double> sample)
        {
            return string.Join(" ", sample.OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => kv.Key.Replace(' ', '_').Replace('=', '_') + "=" + kv.Value.ToString("R", CultureInfo.InvariantCulture)).ToArray());
        }

        public static Dictionary<string, double> Decode(string text)
        {
            var m = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (string part in (text ?? "").Split(new[] { ' ', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = part.IndexOf('=');
                double v;
                if (eq > 0 && double.TryParse(part.Substring(eq + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) m[part.Substring(0, eq)] = v;
            }
            return m;
        }

        /// <summary>The value of "key=..." in a line of words, or null.</summary>
        public static string Word(string line, string key)
        {
            foreach (string w in line.Split(' ')) if (w.StartsWith(key + "=", StringComparison.Ordinal)) return w.Substring(key.Length + 1);
            return null;
        }

        /// <summary>The run id in a progress file's SOAK-START line, and the process that wrote it.</summary>
        public static bool ReadStart(string[] lines, out string runId, out string pid)
        {
            runId = null; pid = null;
            string start = lines.FirstOrDefault(l => l.StartsWith("SOAK-START ", StringComparison.Ordinal));
            if (start == null) return false;
            runId = Word(start, "id"); pid = Word(start, "pid");
            return runId != null;
        }

        /// <summary>
        /// Soaks that never ended (no SOAK-END, no result file) and whose progress file has been quiet for
        /// <paramref name="quietMinutes"/>: their result is written from the progress file. Returns the run ids.
        /// </summary>
        public static List<string> RecoverAll(string folder, double quietMinutes, string skipRunId)
        {
            var done = new List<string>();
            if (!Directory.Exists(folder)) return done;
            foreach (string file in Directory.GetFiles(folder, "soak-progress-*.txt"))
            {
                try
                {
                    if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(file)).TotalMinutes < quietMinutes) continue;
                    string[] lines = File.ReadAllLines(file);
                    string id, pid;
                    if (!ReadStart(lines, out id, out pid) || id == skipRunId) continue;
                    if (lines.Any(l => l.StartsWith("SOAK-END ", StringComparison.Ordinal)) || File.Exists(ResultFile(folder, id))) continue;
                    Recover(folder, file, lines, id);
                    done.Add(id);
                }
                catch (Exception) { }
            }
            return done;
        }

        /// <summary>Ends a progress file that never ended and writes its result.</summary>
        public static void Recover(string folder, string file, string[] lines, string id)
        {
            const string why = "no clean end: the game stopped, crashed or was closed during the soak; recovered from the progress file at the next start";
            Append(file, "SOAK-END recovered=1 reason=" + why.Replace(' ', '_'));
            var all = lines.Concat(new[] { "SOAK-END recovered=1 reason=" + why.Replace(' ', '_') }).ToArray();
            var report = SoakReport.Build(all);
            File.WriteAllLines(ResultFile(folder, id), LogScrub.CleanLines(new[] { "run " + id + " stopped early: " + why }.Concat(report)));   // #325
        }
    }

    /// <summary>
    /// Turns a progress file into the result's SOAK lines. Progress lines:
    ///   SOAK-START id=.. pid=.. started=.. plan=..           (plan words follow)
    ///   SOAK-MIN side=host|client m=&lt;minute&gt; t=&lt;seconds&gt; k=v ...   cumulative counters and levels
    ///   SOAK-FAIL m=.. kind=.. &lt;text&gt;                           a failed step
    ///   SOAK-EXC side=.. &lt;text&gt;                                a distinct problem line from a Co-op log
    ///   SOAK-NOTE &lt;text&gt;                                       anything else worth keeping (chaos, stop checks)
    ///   SOAK-END reason=&lt;words_with_underscores&gt; [recovered=1]
    /// Counters (keys not listed in Levels and not frame.*) are summed over rises, so a copy whose counters started
    /// again from zero (a mod reload) is still counted right.
    /// </summary>
    public static class SoakReport
    {
        /// <summary>Keys that are levels (a value now), not counters.</summary>
        public static bool IsLevel(string key)
        {
            return key.StartsWith("mem.", StringComparison.Ordinal) || key.StartsWith("frame.", StringComparison.Ordinal) || key.EndsWith("_ms", StringComparison.Ordinal)
                || key.StartsWith("mod.", StringComparison.Ordinal)
                || key.StartsWith("soak.", StringComparison.Ordinal) || key.StartsWith("lag.", StringComparison.Ordinal) || key == "players";
        }

        sealed class Sample { public double T; public Dictionary<string, double> V; }

        static double Rise(List<Sample> s, string key)
        {
            double total = 0, last = double.NaN;
            foreach (Sample x in s)
            {
                double v;
                if (!x.V.TryGetValue(key, out v)) continue;
                if (!double.IsNaN(last)) total += v >= last ? v - last : v;   // went down: counting started again
                last = v;
            }
            return total;
        }

        /// <summary>Rise of a counter between the samples at index a and b (inclusive range of samples).</summary>
        static double RiseBetween(List<Sample> s, int a, int b, string key) { return a >= b ? 0 : Rise(s.GetRange(a, b - a + 1), key); }

        static List<double> Levels(List<Sample> s, string key, out List<double> times)
        {
            var l = new List<double>(); times = new List<double>();
            foreach (Sample x in s) { double v; if (x.V.TryGetValue(key, out v)) { l.Add(v); times.Add(x.T); } }
            return l;
        }

        /// <summary>Least-squares slope of v over t (per hour), 0 with fewer than 3 points.</summary>
        public static double SlopePerHour(IList<double> t, IList<double> v)
        {
            int n = Math.Min(t.Count, v.Count);
            if (n < 3) return 0;
            double mt = 0, mv = 0;
            for (int i = 0; i < n; i++) { mt += t[i]; mv += v[i]; }
            mt /= n; mv /= n;
            double num = 0, den = 0;
            for (int i = 0; i < n; i++) { num += (t[i] - mt) * (v[i] - mv); den += (t[i] - mt) * (t[i] - mt); }
            return den <= 0 ? 0 : num / den * 3600;
        }

        /// <summary>Median of the slopes between every pair of points (per hour): a few readings taken at a bad moment
        /// do not move it. 0 with fewer than 3 points.</summary>
        public static double TheilSenPerHour(IList<double> t, IList<double> v)
        {
            int n = Math.Min(t.Count, v.Count);
            if (n < 3) return 0;
            var slopes = new List<double>();
            for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) if (t[j] > t[i]) slopes.Add((v[j] - v[i]) / (t[j] - t[i]));
            if (slopes.Count == 0) return 0;
            slopes.Sort();
            int m = slopes.Count;
            return (m % 2 == 1 ? slopes[m / 2] : (slopes[m / 2 - 1] + slopes[m / 2]) / 2) * 3600;
        }

        /// <summary>The simulated network a sample was taken under ("300 ms/10 %"), "" without one.</summary>
        static string LagOf(Sample x)
        {
            double ms, loss;
            if (!x.V.TryGetValue("lag.latency_ms", out ms)) return "";
            x.V.TryGetValue("lag.loss_pct", out loss);
            return F(ms, "0") + " ms/" + F(loss, "0.#") + " %";
        }

        static string F(double v, string fmt = "0.##") { return v.ToString(fmt, CultureInfo.InvariantCulture); }

        static double AvgOfTail(List<double> v, bool first)
        {
            if (v.Count == 0) return 0;
            int n = Math.Max(1, v.Count / 10);
            return (first ? v.Take(n) : v.Skip(v.Count - n)).Average();
        }

        /// <summary>Minutes of samples the heap floor's slope and growth flag need (#156).</summary>
        public const double FloorMinutes = 10;

        /// <summary>#156: the mod's own frame cost (the frame-cost meter's per-minute keys), collections, heap growth
        /// while the mod ran, traffic, and the size of the mod's tables; with their flags.</summary>
        static void ModLines(string side, List<Sample> s, List<string> outp, List<string> flags)
        {
            List<double> t, avg = Levels(s, "mod.avg_ms", out t);
            if (avg.Count > 0)
            {
                double frames = 0, cost = 0, worstPlay = 0, worstLoad = 0;
                Sample worstAt = null;
                foreach (Sample x in s)
                {
                    double a, n, w;
                    if (x.V.TryGetValue("mod.avg_ms", out a) && x.V.TryGetValue("mod.frames", out n)) { frames += n; cost += a * n; }
                    if (x.V.TryGetValue("mod.worst_play_ms", out w) && w > worstPlay) { worstPlay = w; worstAt = x; }
                    if (x.V.TryGetValue("mod.worst_load_ms", out w) && w > worstLoad) worstLoad = w;
                }
                double overall = frames > 0 ? cost / frames : avg.Average();
                string why = "";
                if (worstAt != null)
                {
                    why = " (" + WorstFrameWhy(worstAt) + ")";
                }
                outp.Add("SOAK " + side + " mod_ms avg=" + F(overall, "0.###") + " first=" + F(AvgOfTail(avg, true), "0.###") + " last=" + F(AvgOfTail(avg, false), "0.###")
                    + " worst_in_play=" + F(worstPlay, "0.#") + why + " worst_around_loads=" + F(worstLoad, "0.#"));
                if (overall > 2) flags.Add(side + ": mod avg above 2 ms/frame (" + F(overall, "0.##") + " ms)");
                if (worstPlay > 100) flags.Add(side + ": worst in-play mod frame above 100 ms: " + F(worstPlay, "0") + " ms" + why);
            }
            // Collections per minute, from the rises of the runtime's count between samples.
            var perMin = new List<double>();
            Sample prev = null;
            foreach (Sample x in s)
            {
                double v, pv;
                if (!x.V.TryGetValue("gc.count", out v)) continue;
                if (prev != null && prev.V.TryGetValue("gc.count", out pv) && x.T > prev.T && v >= pv) perMin.Add((v - pv) * 60.0 / (x.T - prev.T));
                prev = x;
            }
            if (perMin.Count > 0)
            {
                double c1 = AvgOfTail(perMin, true), c2 = AvgOfTail(perMin, false);
                outp.Add("SOAK " + side + " collections total=" + F(Rise(s, "gc.count"), "0") + " per_min first=" + F(c1, "0.#") + " last=" + F(c2, "0.#"));
                double gcSpan = (s[s.Count - 1].T - s[0].T) / 60.0;   // a rate over seconds says nothing: ten minutes of samples at least
                if (perMin.Count >= 10 && gcSpan >= FloorMinutes && c2 >= 2 && c2 > 2 * c1) flags.Add(side + ": collections per minute at the end more than twice the start (" + F(c1, "0.#") + " -> " + F(c2, "0.#") + ")");
            }
            List<double> at, alloc = Levels(s, "mod.alloc_kb", out at);
            if (alloc.Count > 0 && alloc.Any(v => v > 0))
                outp.Add("SOAK " + side + " alloc_kb per sample first=" + F(AvgOfTail(alloc, true), "0") + " last=" + F(AvgOfTail(alloc, false), "0") + " total=" + F(alloc.Sum(), "0") + " (heap growth while the mod ran, frames without a collection)");
            if (s.Any(x => x.V.ContainsKey("net.sent_kb") || x.V.ContainsKey("log.lines")))
                outp.Add("SOAK " + side + " traffic sent_kb=" + F(Rise(s, "net.sent_kb"), "0") + " recv_kb=" + F(Rise(s, "net.recv_kb"), "0") + " recording_kb=" + F(Rise(s, "rec.kb"), "0") + " log_lines=" + F(Rise(s, "log.lines"), "0"));
            List<double> tt, tables = Levels(s, "mod.table_entries", out tt);
            if (tables.Count > 0)
            {
                outp.Add("SOAK " + side + " tables entries first=" + F(tables[0], "0") + " last=" + F(tables[tables.Count - 1], "0") + " max=" + F(tables.Max(), "0"));
                int ten = -1;
                for (int i = 0; i < tt.Count; i++) if (tt[i] - tt[0] >= FloorMinutes * 60) { ten = i; break; }
                double lastT = tables[tables.Count - 1];
                if (ten >= 0 && ten < tables.Count - 1 && lastT >= 500 && lastT > 2 * tables[ten])
                    flags.Add(side + ": the mod's tables more than doubled after minute " + F(FloorMinutes, "0") + " (" + F(tables[ten], "0") + " -> " + F(lastT, "0") + " entries)");
                string largest = LargestTables(s);
                if (largest != null) outp.Add("SOAK " + side + " tables largest " + largest);
            }
        }

        /// <summary>"session.messages > session.messages.game, slowest message Game_loot.all 24000 ms, at 105 min, 16:10:05Z":
        /// the worst in-play frame of a sample with what the copy knew about it (soak 2026-12-14: the sub-part, the
        /// minute's slowest message and the wall-clock time are newer keys; older files give what they have).</summary>
        static string WorstFrameWhy(Sample x)
        {
            string part = x.V.Keys.Where(k => k.StartsWith("mod.worst_play_part.", StringComparison.Ordinal)).Select(k => k.Substring(20)).FirstOrDefault();
            string sub = x.V.Keys.Where(k => k.StartsWith("mod.worst_play_sub.", StringComparison.Ordinal)).Select(k => k.Substring(19)).FirstOrDefault();
            string msg = x.V.Keys.Where(k => k.StartsWith("mod.msg_slowest.", StringComparison.Ordinal)).Select(k => k.Substring(16)).FirstOrDefault();
            double gc, msgMs, utc;
            bool collected = x.V.TryGetValue("mod.worst_play_gc", out gc) && gc > 0;
            string why = (part ?? "no part timed") + (sub != null ? " > " + sub : "") + (collected ? ", collector ran" : "");
            if (msg != null && x.V.TryGetValue("mod.msg_slowest_ms", out msgMs) && msgMs >= 1) why += ", slowest message " + msg + " " + F(msgMs, "0") + " ms";
            why += ", at " + F(x.T / 60.0, "0") + " min";
            if (x.V.TryGetValue("mod.worst_play_utc", out utc) && utc > 0) why += ", " + UtcClock(utc);
            return why;
        }

        static string UtcClock(double unixSeconds)
        {
            try { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(unixSeconds).ToString("HH:mm:ss", CultureInfo.InvariantCulture) + "Z"; }
            catch (ArgumentOutOfRangeException) { return "?"; }
        }

        /// <summary>An in-play mod frame at least this long is a stall the report lists across the copies.</summary>
        public const double StallMs = 1000;
        /// <summary>Two copies' stalls whose ends are this close on the wall clock count as one moment.</summary>
        public const double StallTogetherSeconds = 30;

        /// <summary>
        /// Soak 2026-12-14: the four copies of a PC soak run on one machine, so their stalls can be laid side by side on the
        /// wall clock. Lists every in-play mod frame of StallMs or more (side, ms, part, slowest message, minute, time);
        /// when stalls of two or more copies end within StallTogetherSeconds, in different parts, a note says the machine
        /// (disk, OS, another program) more likely stalled than one mod step. Samples without the wall-clock key are listed
        /// but not compared.
        /// </summary>
        static void StallLines(Dictionary<string, List<Sample>> sides, List<string> outp, List<string> notes)
        {
            var stalls = new List<Tuple<string, Sample, double>>();
            foreach (var kv in sides)
                foreach (Sample x in kv.Value)
                {
                    double w;
                    if (x.V.TryGetValue("mod.worst_play_ms", out w) && w >= StallMs) stalls.Add(Tuple.Create(kv.Key, x, w));
                }
            if (stalls.Count == 0) return;
            Func<Sample, double> utcOf = x => { double u; return x.V.TryGetValue("mod.worst_play_utc", out u) ? u : 0; };
            stalls.Sort((a, b) => a.Item2.T.CompareTo(b.Item2.T));
            foreach (var st in stalls.Take(30)) outp.Add("SOAK stall " + st.Item1 + " " + F(st.Item3, "0") + " ms (" + WorstFrameWhy(st.Item2) + ")");
            if (stalls.Count > 30) outp.Add("SOAK stall ... and " + (stalls.Count - 30) + " more");
            var timed = stalls.Where(st => utcOf(st.Item2) > 0).OrderBy(st => utcOf(st.Item2)).ToList();
            for (int i = 0; i < timed.Count; i++)
            {
                var group = new List<Tuple<string, Sample, double>> { timed[i] };
                for (int j = i + 1; j < timed.Count && utcOf(timed[j].Item2) - utcOf(timed[i].Item2) <= StallTogetherSeconds; j++) group.Add(timed[j]);
                var copies = group.Select(g => g.Item1).Distinct().ToList();
                if (copies.Count < 2) continue;
                notes.Add("stalls on " + copies.Count + " copies within " + F(StallTogetherSeconds, "0") + " s of each other (" + string.Join(", ", group.Select(g => g.Item1 + " " + F(g.Item3, "0") + " ms at " + UtcClock(utcOf(g.Item2))).ToArray())
                    + "): copies on one machine stalled together, so the machine (disk, OS, another program) is the likelier cause than one mod step");
                i += group.Count - 1;
            }
        }
        /// <summary>Soak 2026-12-14: a kind skipped this often and never done is a set-up fault (loot: 418 skips, 0 done).</summary>
        public const int NeverRanSkips = 10;
        /// <summary>
        /// Soak 2026-12-14 (joined copies' tables 473 -> 2000, nobody could say which): the tables the copy named largest
        /// (mod.table.session.* and mod.table.bridge.*, the ModTables.TopShown largest of each in every sample), by their last
        /// reading, each with its first and largest reading: "session._keyChangedAt last=1990 first=120 max=2001, ...".
        /// Null when the samples name none.
        /// </summary>
        static string LargestTables(IList<Sample> s)
        {
            var first = new Dictionary<string, double>(StringComparer.Ordinal);
            var last = new Dictionary<string, double>(StringComparer.Ordinal);
            var max = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (Sample x in s)
                foreach (var kv in x.V)
                {
                    if (!kv.Key.StartsWith("mod.table.", StringComparison.Ordinal)) continue;
                    string name = kv.Key.Substring(10);
                    if (!first.ContainsKey(name)) first[name] = kv.Value;
                    last[name] = kv.Value;
                    double m;
                    if (!max.TryGetValue(name, out m) || kv.Value > m) max[name] = kv.Value;
                }
            if (last.Count == 0) return null;
            return string.Join(", ", last.OrderByDescending(kv => max[kv.Key]).ThenBy(kv => kv.Key, StringComparer.Ordinal).Take(6)
                .Select(kv => kv.Key + " last=" + F(kv.Value, "0") + " first=" + F(first[kv.Key], "0") + " max=" + F(max[kv.Key], "0")).ToArray());
        }

        public static List<string> Build(IEnumerable<string> progress)
        {
            var lines = progress.ToList();
            var outp = new List<string>();
            var flags = new List<string>();
            var notes = new List<string>();
            string start = lines.FirstOrDefault(l => l.StartsWith("SOAK-START ", StringComparison.Ordinal)) ?? "SOAK-START";
            string end = lines.LastOrDefault(l => l.StartsWith("SOAK-END ", StringComparison.Ordinal));
            string reason = end == null ? "(no end line)" : (SoakFiles.Word(end, "reason") ?? "?").Replace('_', ' ');
            bool timeUp = reason.StartsWith("time is up", StringComparison.Ordinal);
            int planAt = start.IndexOf(" plan=", StringComparison.Ordinal);
            outp.Add("SOAK plan " + (planAt >= 0 ? start.Substring(planAt + 6) : "(unknown)"));
            outp.Add("SOAK end " + reason + (end != null && end.Contains("recovered=1") ? " [recovered]" : ""));
            if (!timeUp) flags.Add("stopped early: " + reason);

            var sides = new Dictionary<string, List<Sample>>(StringComparer.Ordinal) { { "host", new List<Sample>() }, { "client", new List<Sample>() } };
            foreach (string l in lines.Where(x => x.StartsWith("SOAK-MIN ", StringComparison.Ordinal)))
            {
                string side = SoakFiles.Word(l, "side") ?? "host";
                double t;
                if (!double.TryParse(SoakFiles.Word(l, "t") ?? "", NumberStyles.Float, CultureInfo.InvariantCulture, out t)) continue;
                List<Sample> list;
                if (!sides.TryGetValue(side, out list)) sides[side] = list = new List<Sample>();
                Dictionary<string, double> v = SoakFiles.Decode(l.Substring(9));
                list.Add(new Sample { T = t, V = v });
            }
            List<Sample> host = sides["host"];
            double minutes = host.Count > 0 ? (host[host.Count - 1].T - host[0].T) / 60.0 : 0;
            outp.Add("SOAK minutes=" + F(minutes, "0.0") + " samples host=" + host.Count + " client=" + sides["client"].Count);

            // actions per kind (the host counts both sides' steps); cumulative, so the last sample has the totals
            Sample last = host.Count > 0 ? host[host.Count - 1] : null;
            int ok = 0, skipped = 0, failed = 0;
            if (last != null)
            {
                var kinds = last.V.Keys.Where(k => k.StartsWith("act.", StringComparison.Ordinal) && k.EndsWith(".ok", StringComparison.Ordinal))
                    .Select(k => k.Substring(4, k.Length - 7)).OrderBy(k => k, StringComparer.Ordinal).ToList();
                foreach (string k in kinds)
                {
                    double o, s, f;
                    last.V.TryGetValue("act." + k + ".ok", out o); last.V.TryGetValue("act." + k + ".skipped", out s); last.V.TryGetValue("act." + k + ".failed", out f);
                    ok += (int)o; skipped += (int)s; failed += (int)f;
                    outp.Add("SOAK action " + k + " ok=" + F(o, "0") + " skipped=" + F(s, "0") + " failed=" + F(f, "0"));
                    if (o == 0 && f == 0 && s >= NeverRanSkips)
                        flags.Add("SETUP-ERROR " + k + " was skipped every time (" + F(s, "0") + " steps, nothing to do there): the soak's save or area gives it nothing, so it was never tested (a set-up fault, not a pass; see its first skip note)");
                }
            }
            outp.Add("SOAK steps ok=" + ok + " skipped=" + skipped + " failed=" + failed);
            if (ok + failed >= 20 && failed > 0.1 * (ok + failed)) flags.Add("many failed steps: " + failed + " of " + (ok + failed) + " (skipped ones not counted)");

            foreach (var kv in sides)
            {
                string side = kv.Key;
                List<Sample> s = kv.Value;
                if (s.Count == 0) { outp.Add("SOAK " + side + " no samples"); continue; }
                double checks = Rise(s, "statecheck.done"), differ = Rise(s, "statecheck.differing");
                int mid = s.Count / 2;
                double c1 = RiseBetween(s, 0, mid, "statecheck.done"), d1 = RiseBetween(s, 0, mid, "statecheck.differing");
                double c2 = RiseBetween(s, mid, s.Count - 1, "statecheck.done"), d2 = RiseBetween(s, mid, s.Count - 1, "statecheck.differing");
                double r1 = c1 > 0 ? d1 / c1 : 0, r2 = c2 > 0 ? d2 / c2 : 0;
                outp.Add("SOAK " + side + " statechecks done=" + F(checks, "0") + " differing=" + F(differ, "0") + " rate first-half=" + F(r1, "0.###") + " second-half=" + F(r2, "0.###"));
                if (c2 >= 20 && r2 > 0.05 && r2 > 2 * r1) flags.Add(side + ": state-check mismatch rate rising (" + F(r1, "0.###") + " -> " + F(r2, "0.###") + ")");
                outp.Add("SOAK " + side + " repairs asked=" + F(Rise(s, "story.repairs.asked"), "0") + " applied=" + F(Rise(s, "story.repairs.applied"), "0")
                    + " resyncs=" + F(Rise(s, "story.resyncs"), "0") + " saves-loaded=" + F(Rise(s, "saves.loaded"), "0"));
                outp.Add("SOAK " + side + " catchups asked=" + F(Rise(s, "catchup.asked"), "0") + " applied=" + F(Rise(s, "catchup.applied"), "0") + " fell-back=" + F(Rise(s, "catchup.fallback"), "0")
                    + " refusals sent=" + F(Rise(s, "refusals.sent"), "0") + " received=" + F(Rise(s, "refusals.received"), "0"));
                outp.Add("SOAK " + side + " glides started=" + F(Rise(s, "glides.started"), "0") + " teleported=" + F(Rise(s, "glides.teleported"), "0")
                    + " corrections moved=" + F(Rise(s, "corr.moved"), "0") + " hp=" + F(Rise(s, "corr.hp"), "0") + " buffs=" + F(Rise(s, "corr.buffs"), "0"));
                double trips = Rise(s, "guard.trips");
                outp.Add("SOAK " + side + " guard trips=" + F(trips, "0"));
                if (trips > 0) flags.Add(side + ": the guard tripped " + F(trips, "0") + " time(s)");
                outp.Add("SOAK " + side + " game errors skipped: obstacles=" + F(Rise(s, "guard.obstacles"), "0") + " party-lists=" + F(Rise(s, "guard.charlists"), "0"));   // "obstacleguard": the game's TryConnectUnits on torn-down units (not a mod fault)
                double exc = Rise(s, "log.exceptions"), fails = Rise(s, "log.failures"), uex = Rise(s, "unity.exceptions"), uexMod = Rise(s, "unity.exceptions.coop");
                outp.Add("SOAK " + side + " log exceptions=" + F(exc, "0") + " failures=" + F(fails, "0") + " unity-exceptions=" + F(uex, "0") + " (from the mod: " + F(uexMod, "0") + ")");
                if (exc > 0 || uexMod > 0) flags.Add(side + ": " + F(exc + uexMod, "0") + " exception(s) in the log");

                List<double> times, rtt = Levels(s, "rtt_ms", out times);
                var rttUsed = rtt.Where(v => v > 0).ToList();
                outp.Add("SOAK " + side + " rtt_ms max=" + F(rttUsed.Count > 0 ? rttUsed.Max() : 0, "0") + " avg=" + F(rttUsed.Count > 0 ? rttUsed.Average() : 0, "0"));

                bool hasFloor = s.Any(x => x.V.ContainsKey("mem.gc_floor_mb"));
                bool hasLive = s.Any(x => x.V.ContainsKey("mem.live_mb"));
                foreach (string mem in new[] { "mem.gc_mb", "mem.gc_floor_mb", "mem.live_mb", "mem.mono_mb", "mem.unity_mb" })
                {
                    List<double> mt, mv = Levels(s, mem, out mt);
                    if (mv.Count == 0 || mv.All(v => v <= 0)) continue;
                    double first = AvgOfTail(mv, true), lastV = AvgOfTail(mv, false), slope = SlopePerHour(mt, mv);
                    double span = mt.Count > 1 ? (mt[mt.Count - 1] - mt[0]) / 60.0 : 0;
                    string head = "SOAK " + side + " " + mem + " first=" + F(first, "0") + " last=" + F(lastV, "0") + " max=" + F(mv.Max(), "0");
                    if (mem == "mem.live_mb")
                    {
                        // The heap one second after a collection: what the game and the mod keep alive. The slope is the
                        // median of pairwise slopes, and the flag compares the lowest tenth of the run's start and end.
                        double lslope = TheilSenPerHour(mt, mv);
                        if (span < FloorMinutes) { outp.Add(head + " too short to tell (" + F(span, "0.#") + " min of samples)"); continue; }
                                                double lowFirst = mv.Take(Math.Max(1, mv.Count / 4)).Min(), lowLast = mv.Skip(mv.Count - Math.Max(1, mv.Count / 4)).Min();
                        outp.Add(head + " slope_per_hour=" + F(lslope, "0.#") + " (median of pairwise slopes; lowest of first quarter " + F(lowFirst, "0") + ", of last quarter " + F(lowLast, "0") + ")");
                        if (lowLast - lowFirst > Math.Max(50, 0.15 * lowFirst)) flags.Add(side + ": the live heap (after a collection) grew " + F(lowFirst, "0") + " -> " + F(lowLast, "0") + " MB (" + F(lslope, "0") + " MB/hour)");
                        continue;
                    }
                    if (mem == "mem.gc_floor_mb" && hasLive) { outp.Add(head + " (lowest reading of each minute; a collection may not fall in a minute, so growth is judged on mem.live_mb)"); continue; }
                    if (mem == "mem.gc_floor_mb")
                    {
                        // #156: the lowest heap reading of each minute (read every second). A collector's saw-tooth
                        // leaves the floor flat; a leak lifts it. Under ten minutes a slope says nothing.
                        if (span < FloorMinutes) { outp.Add(head + " too short to tell (" + F(span, "0.#") + " min of samples; the floor's slope needs " + F(FloorMinutes, "0") + ")"); continue; }
                        outp.Add(head + " slope_per_hour=" + F(slope, "0.#"));
                        if (lastV - first > Math.Max(50, 0.15 * first)) flags.Add(side + ": the heap's floor grew " + F(first, "0") + " -> " + F(lastV, "0") + " MB (" + F(slope, "0") + " MB/hour; lowest reading of each minute)");
                        continue;
                    }
                    if (mem == "mem.gc_mb" && hasFloor) { outp.Add(head + " (one reading a minute, saw-tooth: growth is judged on " + (hasLive ? "mem.live_mb" : "mem.gc_floor_mb") + ")"); continue; }
                    outp.Add(head + " slope_per_hour=" + F(slope, "0.#"));
                    if (span >= 30 && lastV - first > Math.Max(100, 0.25 * first)) flags.Add(side + ": " + mem + " grew " + F(first, "0") + " -> " + F(lastV, "0") + " MB (" + F(slope, "0") + " MB/hour)");
                }
                List<double> pt, probed = Levels(s, "heap.loads_probed", out pt), dsum = Levels(s, "heap.load_delta_mb", out pt);
                if (probed.Count > 0 && dsum.Count > 0 && probed[probed.Count - 1] > 0)
                    outp.Add("SOAK " + side + " load probe: " + F(probed[probed.Count - 1], "0") + " load(s) probed, the settled heap changed " + F(dsum[dsum.Count - 1], "+0.0;-0.0") + " MB over them (" + F(dsum[dsum.Count - 1] / probed[probed.Count - 1], "+0.00;-0.00") + " MB per load)");
                ModLines(side, s, outp, flags);
                // Frame times, each with the simulated network it was taken under ("" without one).
                var frames = new List<KeyValuePair<string, double>>();
                foreach (Sample x in s)
                {
                    double v;
                    if (x.V.TryGetValue("frame.avg_ms", out v) && v > 0) frames.Add(new KeyValuePair<string, double>(LagOf(x), v));
                }
                List<double> fv = frames.Select(f => f.Value).ToList();
                if (fv.Count > 0)
                {
                    List<double> xt, fmax = Levels(s, "frame.max_ms", out xt);
                    double f1 = AvgOfTail(fv, true), f2 = AvgOfTail(fv, false);
                    outp.Add("SOAK " + side + " frame_ms first=" + F(f1, "0.#") + " last=" + F(f2, "0.#") + " worst=" + F(fmax.Count > 0 ? fmax.Max() : 0, "0"));
                    // "Slower at the end" means slower over time. Under lag-every the first and the last samples can
                    // be under different simulated networks, which says nothing about time: compare the last samples
                    // with the first ones taken under the same network, and say so when the plain figures differ.
                    int n = Math.Max(1, fv.Count / 10);
                    string lagFirst = frames[0].Key, lagLast = frames[frames.Count - 1].Key;
                    bool sameLag = frames.Take(n).All(f => f.Key == lagLast) && frames.Skip(frames.Count - n).All(f => f.Key == lagLast);
                    if (sameLag)
                    {
                        if (fv.Count >= 10 && f2 > 25 && f2 > 1.5 * f1) flags.Add(side + ": frames slower at the end (" + F(f1, "0.#") + " -> " + F(f2, "0.#") + " ms)");
                    }
                    else
                    {
                        List<double> like = frames.Where(f => f.Key == lagLast).Select(f => f.Value).ToList();
                        double l1 = AvgOfTail(like, true), l2 = AvgOfTail(like, false);
                        string lagText = "simulated network " + (lagFirst == "" ? "none" : lagFirst) + " at the start, " + (lagLast == "" ? "none" : lagLast) + " at the end";
                        outp.Add("SOAK " + side + " frame_ms under " + (lagLast == "" ? "no simulated network" : lagLast) + " first=" + F(l1, "0.#") + " last=" + F(l2, "0.#") + " samples=" + like.Count);
                        if (like.Count >= 10 && l2 > 25 && l2 > 1.5 * l1) flags.Add(side + ": frames slower at the end under the same simulated network " + lagLast + " (" + F(l1, "0.#") + " -> " + F(l2, "0.#") + " ms)");
                        else if (f2 > 25 && f2 > 1.5 * f1)
                            notes.Add(side + ": frames " + F(f1, "0.#") + " -> " + F(f2, "0.#") + " ms, not flagged: " + lagText
                                + (like.Count >= 10 ? "; under the last one alone " + F(l1, "0.#") + " -> " + F(l2, "0.#") + " ms" : "; only " + like.Count + " sample(s) under the last one, too few to tell time from lag") + " (run without lag-every to check frame times over time)");
                    }
                    if (s.Any(x => x.V.ContainsKey("frame.loading_s"))) outp.Add("SOAK " + side + " loading_s=" + F(s.Sum(x => { double v; return x.V.TryGetValue("frame.loading_s", out v) ? v : 0; }), "0") + " (frames outside a game, not in frame_ms)");
                }
            }

            StallLines(sides, outp, notes);
            // Owner 2026-12-19: a soak whose steps all passed and that saw no sync problem is only WARNED about a collection-sized
            // frame (above 100 ms, up to 1 s) or about the game's own save failing on the network (WebException in its save):
            // both are the game's or the machine's, not the mod's sync. A longer stall, any other exception, a heap that grows
            // and everything else stay red.
            var warns = new List<string>();
            foreach (string f in flags.ToList())
            {
                var fm = System.Text.RegularExpressions.Regex.Match(f, @"^(.+?): worst in-play mod frame above 100 ms: (\d+) ms");
                var em = System.Text.RegularExpressions.Regex.Match(f, @"^(.+?): \d+ exception\(s\) in the log$");
                bool warn = false;
                if (fm.Success) warn = double.Parse(fm.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture) <= 1000;
                else if (em.Success)
                {
                    string pre = "SOAK-EXC side=" + em.Groups[1].Value + " ";
                    var mine = lines.Where(x => x.StartsWith(pre, StringComparison.Ordinal)).ToList();
                    warn = mine.Count > 0 && mine.All(x => x.Contains("the game's save reported an error while it ran") && x.Contains("WebException"));
                }
                if (warn) { flags.Remove(f); warns.Add(f); }
            }
            foreach (string f in flags) outp.Add("FLAG " + f);
            foreach (string f in warns) outp.Add("WARN " + f);
            foreach (string f in notes) outp.Add("NOTE " + f);
            if (flags.Count == 0) outp.Add("SOAK no red flags");
            foreach (string l in lines.Where(x => x.StartsWith("SOAK-EXC ", StringComparison.Ordinal)).Take(40)) outp.Add("EXC " + l.Substring(9));
            foreach (string l in lines.Where(x => x.StartsWith("SOAK-NOTE ", StringComparison.Ordinal)).Take(60)) outp.Add("NOTE " + l.Substring(10));
            var fl = lines.Where(x => x.StartsWith("SOAK-FAIL ", StringComparison.Ordinal)).ToList();
            foreach (string l in fl.Take(100)) outp.Add("FAILED " + l.Substring(10));
            if (fl.Count > 100) outp.Add("FAILED ... and " + (fl.Count - 100) + " more in the progress file");
            return outp;
        }
    }

    /// <summary>
    /// The test bot's soak mode (thread "soak"). run.txt's first line "soak: &lt;minutes&gt; [seed &lt;n&gt;] [options]" (see
    /// SoakPlan); lines after it run first, as a normal script. The host loads a safe save (soak-load: a save named
    /// "Coop soak..." or the bot's own co-op save), checks it (soak-safe), hosts, and then keeps adding random safe
    /// actions (SoakGenerator) until the minutes are up or a stop check fires. Every minute each copy takes a sample
    /// (counters, memory, frame times, problem log lines); the host writes them to autotest/soak-progress-&lt;id&gt;.txt
    /// and at the end autotest/result-&lt;id&gt;.txt (SoakReport). A progress file that never ended is turned into a result
    /// at the next start of either copy.
    /// </summary>
    public partial class TestBot
    {
        SoakPlan _soakPlan;
        SoakGenerator _soakGen;
        SoakStats _soakStats;
        readonly SoakFrames _soakFrames = new SoakFrames();
        string _soakFile, _soakStop;
        float _soakStartedAt = -1, _soakNextSample, _soakNextCheck, _soakDialogSince = -1, _soakCombatSince = -1, _soakLoadAt;
        int _soakMinute, _soakTripsAt, _soakSampleNo, _soakCycleNo;
        float _soakStopSentAt = -1000, _soakCycleEndedAt = -1000;
        /// <summary>Prefix of the scenario label of a cycle scenario's lines ("soak:cycle.&lt;name&gt;#&lt;n&gt;").</summary>
        public const string CycleLabel = "soak:cycle.";
        bool _soakReady, _soakLoadAsked, _soakStaying, _soakStopSent, _soakRecoverDone, _soakWrapped, _soakBegun;
        Func<Net.ITransport, Net.ITransport> _soakPrevWrap;
        SoakProfile? _soakProfile;

        /// <summary>Minutes a progress file must have been quiet before another start counts its soak as ended.</summary>
        public static double SoakRecoverQuietMinutes = 10;
        /// <summary>Seconds between samples (tests make it shorter).</summary>
        public static float SoakSampleSeconds = 60f;
        /// <summary>Seconds the host waits after asking for the soak save before checking it.</summary>
        public static float SoakLoadSettleSeconds = 15f;

        bool SoakHost { get { return _soakPlan != null && _role == Role.Host; } }

        void SoakFrame(float dt)
        {
            if (_soakPlan == null || _soakStartedAt < 0) return;
            _soakFrames.Add(dt, _game.InGame);
            // #156: the heap once a second; the minute's lowest reading is its floor (what is left after a collection).
            _soakHeapTimer += dt;
            if (_soakHeapTimer < SoakHeapSeconds) return;
            _soakHeapTimer = 0;
            double mb = (SoakHeap != null ? SoakHeap() : GC.GetTotalMemory(false)) / 1048576.0;
            if (_soakHeapFloor < 0 || mb < _soakHeapFloor) _soakHeapFloor = mb;
            // The minute's lowest reading is only near the live set if a collection fell in that minute (the joined
            // copy's run D had a floor that swung 555..1055 MB). A reading taken the second after a collection is.
            int collections = SoakCollections != null ? SoakCollections() : GC.CollectionCount(0);
            if (_soakCollectionsSeen >= 0 && collections != _soakCollectionsSeen) _soakLive = mb;
            _soakCollectionsSeen = collections;
        }
        float _soakHeapTimer;
        double _soakHeapFloor = -1;
        /// <summary>The heap one second after the latest collection seen (MB), -1 before the first; carried from minute to minute.</summary>
        double _soakLive = -1;
        int _soakCollectionsSeen = -1;
        /// <summary>Tests: the collection count (null: GC.CollectionCount(0)).</summary>
        public static Func<int> SoakCollections;
        /// <summary>Seconds between heap readings for the floor (tests make it shorter).</summary>
        public static float SoakHeapSeconds = 1f;
        /// <summary>Tests: the managed heap in bytes (null: GC.GetTotalMemory(false)).</summary>
        public static Func<long> SoakHeap;

        /// <summary>
        /// A soak with lag changes, started while this copy is already hosting or joined (the copies stay in their
        /// session between runs): that session's connection was made before SoakSetup put the simulated network in,
        /// so every soak-lag failed until the first rejoin. Leave it now; the bot's usual boot hosts or joins again,
        /// this time over the simulated network, so the lag profiles apply from minute 0.
        /// </summary>
        bool SoakRestartSession()
        {
            if (_soakPlan == null || !_soakWrapped || _session.Mode == SessionMode.Offline || _session.Net is Net.LagTransport) return false;
            Say("soak: this copy's session was started before the soak and has no simulated network; " + (_role == Role.Host ? "hosting" : "joining") + " again");
            _session.Stop();
            return true;
        }

        void SoakRecoverOnce()
        {
            if (_soakRecoverDone) return;
            _soakRecoverDone = true;
            foreach (string id in SoakFiles.RecoverAll(_folder, SoakRecoverQuietMinutes, _runId))
                Say("soak " + id + " never ended (the game stopped or crashed); its result was written from the progress file");
        }

        string SoakFolderLag()
        {
            try { string f = Path.Combine(_folder, "lag.txt"); return File.Exists(f) ? File.ReadAllText(f) : null; } catch (Exception) { return null; }
        }

        /// <summary>Reads the soak line. False (and the run is marked done for this copy) when it cannot be read.</summary>
        bool SoakSetup(string id, string[] lines)
        {
            SoakClear();
            string error;
            SoakPlan plan = SoakPlan.Parse(lines[0], SoakFolderLag(), out error);
            if (plan == null)
            {
                string why = "soak line not understood: " + error;
                Say("run " + id + " refused: " + why);
                try
                {
                    File.WriteAllText(Path.Combine(_folder, "done-" + id + "-" + _pid + ".txt"), LogScrub.Clean("refused: " + why));
                    File.WriteAllLines(SoakFiles.ResultFile(_folder, id), LogScrub.CleanLines(new[] { "run " + id + " refused: " + why, "FLAG refused: " + why }));
                }
                catch (Exception) { }
                return false;
            }
            _soakPlan = plan;
            _soakGen = new SoakGenerator(plan);
            _soakStats = new SoakStats(); _soakSkipNoted.Clear();
            if (plan.LagEveryMinutes > 0 && plan.Profiles.Count > 0)
            {
                // Lag changes need a simulated network under this copy's session: put one under every session started
                // from now on (on top of lag.txt's, if any).
                _soakPrevWrap = _session.WrapTransport; _soakWrapped = true;
                _session.WrapTransport = SoakWrap;
            }
            return true;
        }

        Net.ITransport SoakWrap(Net.ITransport t)
        {
            Net.ITransport inner = _soakPrevWrap != null ? (_soakPrevWrap(t) ?? t) : t;
            var lag = inner as Net.LagTransport;
            if (lag == null)
            {
                lag = new Net.LagTransport(inner, 0, 0, 0);
                // #329 item 8: whole messages are lost unless the plan says "packets" (lag.txt's own wrapper keeps its setting).
                if (_soakPlan != null && _soakPlan.Packets) lag.PacketBytes = Net.LagTransport.SteamPacketBytes;
            }
            if (_soakProfile.HasValue) lag.SetProfile(_soakProfile.Value.LatencyMs / 1000, _soakProfile.Value.JitterMs / 1000, _soakProfile.Value.LossPercent / 100);
            return lag;
        }

        void SoakClear()
        {
            if (_soakWrapped) { _session.WrapTransport = _soakPrevWrap; _soakWrapped = false; }
            _soakPlan = null; _soakGen = null; _soakStats = null; _soakFile = null; _soakStop = null; _soakPrevWrap = null; _soakProfile = null;
            _soakStartedAt = -1; _soakLoadAt = 0; _soakDialogSince = -1; _soakCombatSince = -1; _soakMinute = 0; _soakSampleNo = 0; _soakCycleNo = 0; _soakStopSentAt = -1000; _soakCycleEndedAt = -1000;
            _soakReady = false; _soakLoadAsked = false; _soakStaying = false; _soakStopSent = false; _soakBegun = false;
            _soakTrail.Clear(); _soakDesyncs = 0;
        }

        /// <summary>Host: the progress file. False when this soak id already ran in an earlier process (crashed): not run twice.</summary>
        bool SoakClaim()
        {
            _soakFile = SoakFiles.ProgressFile(_folder, _runId);
            if (File.Exists(_soakFile))
            {
                string[] old = File.ReadAllLines(_soakFile);
                string id, pid;
                SoakFiles.ReadStart(old, out id, out pid);
                if (pid != _pid.ToString())
                {
                    bool ended = old.Any(l => l.StartsWith("SOAK-END ", StringComparison.Ordinal));
                    bool live = !ended && (DateTime.UtcNow - File.GetLastWriteTimeUtc(_soakFile)).TotalMinutes < SoakRecoverQuietMinutes;
                    if (!ended && !live) SoakFiles.Recover(_folder, _soakFile, old, _runId);
                    string why = live ? "another copy (" + pid + ") is hosting this soak" : "this soak already ran in an earlier start of the game (see its result); write run.txt again for a new one";
                    try { File.WriteAllText(Path.Combine(_folder, "done-" + _runId + "-" + _pid + ".txt"), "skipped: " + why); } catch (Exception) { }
                    Say("run " + _runId + " skipped: " + why);
                    return false;
                }
            }
            SoakFiles.Append(_soakFile, "SOAK-START id=" + _runId + " pid=" + _pid + " started=" + DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture) + " plan=" + _soakPlan.Describe());
            return true;
        }

        void SoakAppend(IEnumerable<SoakLine> lines)
        {
            int n = 0;
            foreach (SoakLine l in lines) Add(l.Line, "soak:" + l.Kind, n++);
        }

        string SoakBot(string action)
        {
            try { return _game.BotAction(action.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries), _session) ?? "fail: no answer"; }
            catch (Exception ex) { return "fail: " + ex.GetType().Name + ": " + ex.Message; }
        }

        /// <summary>Host, phase boot: load the soak save (once), then check it. True once the soak may host.</summary>
        bool SoakBootReady(float inPhase)
        {
            if (_soakReady) return true;
            if (!_soakLoadAsked)
            {
                if (inPhase < 3 || _clock < _soakLoadAt) return false;
                // "fixtures a,b": the first fixture save, not a "Coop soak" one
                string r = SoakBot(_soakPlan.Fixtures.Count > 0 ? "soak-load fixture " + _soakPlan.Fixtures[0] : "soak-load");
                if (r.StartsWith("wait"))
                {
                    // e.g. a loading screen: ask again in a few seconds, for at most five minutes
                    if (inPhase > 300) { SoakRefuse("fail: " + r.Substring(4).Trim(':', ' ') + " for five minutes"); return false; }
                    _soakLoadAt = _clock + 5; return false;
                }
                Say("soak: " + r);
                if (!r.StartsWith("ok")) { SoakRefuse(r); return false; }
                _soakLoadAsked = true; _soakLoadAt = _clock; _soakStaying = r.Contains("staying");
                return false;
            }
            if (!_soakStaying && _clock - _soakLoadAt < SoakLoadSettleSeconds) return false;
            if (!_game.InGame || _game.Stuck)
            {
                if (_clock - _soakLoadAt > 300) SoakRefuse("fail: not in a game five minutes after asking for the soak save");
                return false;
            }
            string s = SoakBot("soak-safe");
            if (!s.StartsWith("ok")) { SoakRefuse(s); return false; }
            Say("soak: " + s);
            if (_soakFile != null) SoakFiles.Append(_soakFile, "SOAK-NOTE save " + s);
            _soakReady = true;
            return true;
        }

        void SoakRefuse(string why)
        {
            _soakStop = "refused: " + why;
            Finish(false);
        }

        /// <summary>Host, every tick of the steps phase: start, samples, stop checks. False when the soak just ended.</summary>
        bool SoakHostTick()
        {
            if (_soakStartedAt < 0) SoakBegin();
            if (_clock >= _soakNextCheck)
            {
                _soakNextCheck = _clock + 2f;
                string stop = SoakStopCheck();
                if (stop != null && _soakStop == null) _soakStop = stop;
            }
            if (_clock >= _soakNextSample)
            {
                _soakNextSample = _clock + SoakSampleSeconds;
                Dictionary<string, double> d = SoakSample();
                SoakFiles.Append(_soakFile, "SOAK-MIN side=host m=" + _soakMinute + " t=" + (_clock - _soakStartedAt).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " " + SoakFiles.Encode(d));
                foreach (string x in SoakLog.TakeFresh()) SoakFiles.Append(_soakFile, "SOAK-EXC side=host " + x);
                SoakProgressLine(d);
                _soakMinute++;
            }
            if (_soakStop != null)
            {
                Say("soak stopping: " + _soakStop);
                Finish(false);
                return false;
            }
            return true;
        }

        void SoakBegin()
        {
            _soakStartedAt = _clock; _soakNextSample = _clock; _soakNextCheck = _clock + 2f;
            _soakTripsAt = Guard.Book.TripsTotal;
            SoakLog.Start(); _soakBegun = true;
            _soakFrames.TakeInto(new Dictionary<string, double>());   // forget the frames before the start
            Framecost.TakeMinute(new Dictionary<string, double>()); _session.TakeMessageMinute(new Dictionary<string, double>()); _soakHeapFloor = -1; _soakHeapTimer = 0; _soakLive = -1; _soakCollectionsSeen = -1;
            Say("soak " + _runId + " under way: " + _soakPlan.Describe());
        }

        /// <summary>Counters now, plus memory, frames, guard trips, problem log lines and (host) step counts.</summary>
        Dictionary<string, double> SoakSample()
        {
            Dictionary<string, double> d = Counters();
            double heapNow = (SoakHeap != null ? SoakHeap() : GC.GetTotalMemory(false)) / 1048576.0;
            d["mem.gc_mb"] = Math.Round(heapNow, 1);
            d["mem.gc_floor_mb"] = Math.Round(_soakHeapFloor >= 0 && _soakHeapFloor < heapNow ? _soakHeapFloor : heapNow, 1);
            _soakHeapFloor = -1;
            if (_soakLive >= 0) d["mem.live_mb"] = Math.Round(_soakLive, 1);
            // #156: the mod's own cost (frame-cost meter), collections, traffic, recording, log lines, table sizes.
            try
            {
                Framecost.TakeMinute(d);
                _session.TakeMessageMinute(d);   // soak 2026-12-14: which message was slowest this minute
                d["gc.count"] = GC.CollectionCount(0);
                BlackboxRecorder rec = _session.Recorder;
                if (rec != null) d["rec.kb"] = Math.Round(rec.BytesWritten / 1024.0, 1);
                d["log.lines"] = SoakLog.Lines;
                if (_session.Probe.Loads > 0) { d["heap.loads_probed"] = _session.Probe.Loads; d["heap.load_delta_mb"] = Math.Round(_session.Probe.TotalMb, 1); }
                double bridgeTables;
                d.TryGetValue("mod.table_entries.bridge", out bridgeTables);
                string largest;
                d["mod.table_entries"] = ModTables.Entries(_session, out largest) + bridgeTables;
                _soakTablesLargest = largest;   // soak 2026-12-14: a joined copy's tables went 473 -> 2000 with no name to go on
                foreach (KeyValuePair<string, int> t in ModTables.Top(_session, ModTables.TopShown)) d["mod.table.session." + t.Key] = t.Value;   // soak 2026-12-14: which tables grew
            }
            catch (Exception) { }
            _soakFrames.TakeInto(d);
            d["guard.trips"] = Guard.Book.TripsTotal;
            d["log.exceptions"] = SoakLog.Exceptions;
            d["log.failures"] = SoakLog.Failures;
            d["players"] = _session.PlayerCount;
            if (_soakProfile.HasValue) { d["lag.latency_ms"] = _soakProfile.Value.LatencyMs; d["lag.loss_pct"] = _soakProfile.Value.LossPercent; }
            if (_soakStats != null && _role == Role.Host) _soakStats.AddTo(d);
            _soakSampleNo++;
            return d;
        }

        /// <summary>The session's biggest table at the last sample ("_name=123"), for the minute line.</summary>
        string _soakTablesLargest = "";

        void SoakProgressLine(Dictionary<string, double> d)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            Func<string, string> v = k => { double x; return d.TryGetValue(k, out x) ? x.ToString("0.#", inv) : "?"; };
            string steps = _soakStats == null || _role != Role.Host ? "" : _soakStats.Steps + " steps (" + _soakStats.Failed + " failed, " + _soakStats.Skipped + " skipped), ";
            Say("SOAK minute " + _soakMinute + " of " + _soakPlan.Minutes.ToString("0", inv) + ": " + steps + "state checks " + v("statecheck.done") + " (" + v("statecheck.differing") + " differing), rtt " + v("rtt_ms")
                + " ms, gc " + v("mem.gc_mb") + " MB, mono " + v("mem.mono_mb") + " MB, frames " + v("frame.avg_ms") + " ms avg / " + v("frame.max_ms") + " worst, guard trips " + v("guard.trips") + ", problem log lines " + (SoakLog.Exceptions + SoakLog.Failures)
                + ", tables " + v("mod.table_entries") + " (game part " + v("mod.table_entries.bridge") + "; largest of the session's: " + (_soakTablesLargest == "" ? "none" : _soakTablesLargest) + ")");
        }

        /// <summary>A reason to stop now, or null: game over, a conversation, a long fight, a guard trip.</summary>
        string SoakStopCheck()
        {
            if (_game.Stuck) return "the game-over screen is up";
            Dictionary<string, double> m = null;
            try { m = _game.Metrics(); } catch (Exception) { }
            double v;
            if (m != null && m.TryGetValue("soak.dialog", out v) && v > 0 && !SoakCycleRecent())
            {
                if (_soakDialogSince < 0) _soakDialogSince = _clock;
                else if (_clock - _soakDialogSince >= 4) return "a conversation is open (the soak does not choose answers)";
            }
            else _soakDialogSince = -1;
            if (m != null && m.TryGetValue("soak.combat", out v) && v > 0 && !SoakInCycle())
            {
                if (_soakCombatSince < 0) _soakCombatSince = _clock;
                else if (_clock - _soakCombatSince >= 300) return "in combat for five minutes (the soak does not fight)";
            }
            else _soakCombatSince = -1;
            if (Guard.Book.TripsTotal > _soakTripsAt)
            {
                var trips = Guard.Book.Trips;
                string what = "the guard paused an automatic action" + (trips.Count > 0 ? ": " + trips[trips.Count - 1].Text : "");
                if (_soakPlan == null || _soakPlan.GuardStops) return what;
                // "guard go-on" (PC soak 2026-12-08: one trip on C3 ended a 10-hour run at 147 minutes): noted, counted
                // (the report flags every trip), and the soak goes on with that action paused on that copy
                _soakTripsAt = Guard.Book.TripsTotal;
                Say("soak: " + what + " (going on: guard go-on)");
                if (_role == Role.Host && _soakFile != null) SoakFiles.Append(_soakFile, "SOAK-NOTE m=" + _soakMinute + " guard " + what);
                else if (_session.Mode == SessionMode.Client) _session.SendBot("soakx|0|guard (going on): " + what);
            }
            return null;
        }

        /// <summary>Host: more lines when the script has run out. False when the soak's time is up (or this is no soak).</summary>
        bool SoakRefill()
        {
            if (_soakPlan == null || _role != Role.Host || _soakStop != null) return false;
            double minute = (_clock - _soakStartedAt) / 60.0;
            if (minute >= _soakPlan.Minutes) { _soakStop = null; Say("soak: time is up (" + _soakPlan.Minutes.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " minutes)"); return false; }
            var hostUnits = new List<int>();
            int joined = Math.Max(1, Math.Min(_tableSize, MaxTable) - 1);
            var byLetter = new List<IList<int>>();
            for (int l = 0; l < joined; l++) byLetter.Add(new List<int>());
            var letterOfPlayer = new Dictionary<int, int>();
            if (joined > 1) for (int l = 1; l <= joined; l++) { int id = PlayerOfLetter(l); if (id != Session.HostId && !letterOfPlayer.ContainsKey(id)) letterOfPlayer[id] = l; }
            for (int i = 0; i < _session.Party.Count; i++)
            {
                int owner = _session.OwnerOf(_session.Party[i].UnitId), letter;
                if (owner == Session.HostId) hostUnits.Add(i);
                else if (joined == 1) byLetter[0].Add(i);   // a table of two: every member not the host's, as before
                else if (letterOfPlayer.TryGetValue(owner, out letter)) byLetter[letter - 1].Add(i);
            }
            List<SoakLine> next = _soakGen.Next(minute, hostUnits, byLetter);
            foreach (SoakLine l in next.Where(l => l.Kind.StartsWith("chaos.", StringComparison.Ordinal) && (l.Line.StartsWith("H ") || l.Line.Contains(" soak-drop"))))
                SoakFiles.Append(_soakFile, "SOAK-NOTE m=" + _soakMinute + " " + l.Kind + " " + l.Line.Substring(l.Line.IndexOf(' ') + 1) + (l.Line.StartsWith("H ") ? "" : " (" + l.Line.Substring(0, l.Line.IndexOf(' ')) + ")"));
            foreach (SoakLine l in next)
            {
                if (l.Line.StartsWith(SoakGenerator.IncludeWord + " ", StringComparison.Ordinal)) SoakInclude(l.Line.Substring(SoakGenerator.IncludeWord.Length + 1).Trim());
                else SoakAppend(new[] { l });
            }
            return true;
        }

        /// <summary>Host: one step's result. Counted per kind; a real failure (not "nothing to do here") also goes to the progress file.</summary>
        void SoakRecord(bool ok, string scenario, string text, string line, bool skipped = false)
        {
            if (_soakStats == null) return;
            string kind = SoakKindOf(scenario);
            bool check = _step < _script.Count && _script[_step].StartsWith("expect-instep", StringComparison.Ordinal);
            string verdict = _soakStats.Note(kind, ok, text, check, skipped);
            if (verdict == "skipped" && _soakFile != null && _soakSkipNoted.Add(kind))   // soak 2026-12-14: why a kind did nothing, once per kind
                SoakFiles.Append(_soakFile, "SOAK-NOTE m=" + _soakMinute + " first skip of " + kind + ": " + (text.Length > 300 ? text.Substring(0, 300) : text));
            if (verdict == "failed" && _soakFile != null) SoakFiles.Append(_soakFile, "SOAK-FAIL m=" + _soakMinute + " kind=" + kind + " " + (text.Length > 400 ? text.Substring(0, 400) : text));
            string stepLine = _step < _script.Count ? _script[_step] : line;
            if (verdict == "failed" && FuzzPlay.IsCompare(stepLine)) SoakDesync(kind, stepLine, text);
            _soakTrail.Enqueue(FuzzPlay.TrailLine(_soakMinute, kind, verdict, stepLine, text));
            while (_soakTrail.Count > FuzzPlay.TrailSize) _soakTrail.Dequeue();
        }

        readonly Queue<string> _soakTrail = new Queue<string>();
        readonly HashSet<string> _soakSkipNoted = new HashSet<string>(StringComparer.Ordinal);
        int _soakDesyncs;

        /// <summary>Host: a check that found the copies apart writes autotest/desync-&lt;id&gt;-&lt;n&gt;.txt (at most FuzzPlay.MaxReports a soak).</summary>
        void SoakDesync(string kind, string line, string text)
        {
            if (_soakDesyncs >= FuzzPlay.MaxReports || _soakPlan == null) return;
            int n = ++_soakDesyncs;
            string file = FuzzPlay.ReportFile(_folder, _runId, n);
            try
            {
                File.WriteAllLines(file, LogScrub.CleanLines(FuzzPlay.Report(_runId, n, _soakPlan.Describe(), _soakPlan.Seed, _soakGen != null ? _soakGen.CurrentFixture : null, _soakMinute, kind, line, text, _soakTrail).ToArray()));
                if (_soakFile != null) SoakFiles.Append(_soakFile, "SOAK-NOTE m=" + _soakMinute + " desync report " + Path.GetFileName(file));
                Say("soak: the copies differ; desync report " + Path.GetFileName(file));
            }
            catch (Exception ex) { Say("soak: could not write the desync report: " + ex.Message); }
        }

        /// <summary>Bot actions the bot does itself (either copy): soak-lag &lt;latency ms&gt; &lt;jitter ms&gt; &lt;loss %&gt;. Null otherwise.</summary>
        string SoakAction(string[] w)
        {
            if (w == null || w.Length == 0) return null;
            if (w[0] == "soak-drop") return "fail: soak-drop is a client step (C soak-drop)";
            if (w[0] != "soak-lag") return null;
            double a, b = 0, c = 0;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (w.Length < 2 || !double.TryParse(w[1], System.Globalization.NumberStyles.Float, inv, out a)
                || (w.Length > 2 && !double.TryParse(w[2], System.Globalization.NumberStyles.Float, inv, out b))
                || (w.Length > 3 && !double.TryParse(w[3], System.Globalization.NumberStyles.Float, inv, out c)) || a < 0 || b < 0 || c < 0)
                return "fail: soak-lag <latency ms> [jitter ms] [loss %]";
            _soakProfile = new SoakProfile(a, Math.Min(a, b), Math.Min(c, 90));
            var lag = _session.Net as Net.LagTransport;
            if (lag == null) return "fail: this copy's connection has no simulated network (the session was started before the soak, or the soak has no lag-every); it applies at the next join";
            lag.SetProfile(a / 1000, Math.Min(a, b) / 1000, Math.Min(c, 90) / 100);
            _game.Log("Co-op: soak: simulated network now " + lag.Describe());
            return "ok: simulated network now " + lag.Describe();
        }

        /// <summary>Host: a soak message from the client (sample, problem line, stop). True when it was one.</summary>
        bool SoakInbox(int from, string text)
        {
            if (text == null || !text.StartsWith("soak", StringComparison.Ordinal) || !SoakHost) return false;
            string[] p = text.Split(new[] { '|' }, 3);
            if (p.Length < 3) return false;
            string side = SoakSideOf(from);
            if (p[0] == "soakm") { if (_soakFile != null) SoakFiles.Append(_soakFile, "SOAK-MIN side=" + side + " m=" + p[1] + " " + p[2]); return true; }
            if (p[0] == "soakx") { if (_soakFile != null) SoakFiles.Append(_soakFile, "SOAK-EXC side=" + side + " " + p[2]); return true; }
            if (p[0] == "soakstop")
            {
                // a conversation or a fight on a joined copy while a cycle scenario runs (or just after) is that scenario's own
                bool cycleOwn = (SoakInCycle() || SoakCycleRecent()) && (p[2].Contains("conversation") || p[2].Contains("in combat"));
                if (cycleOwn) Say("soak: " + side + " would stop (" + p[2] + "); not now: a cycle scenario is running or just ended");
                else if (_soakStop == null && _soakStartedAt >= 0) _soakStop = side + ": " + p[2];
                return true;
            }
            return false;
        }

        /// <summary>Host: "client" for the only joined copy of a table of two (and for C1), "C2"/"C3" for the others.</summary>
        string SoakSideOf(int from)
        {
            if (_tableSize <= 2) return "client";
            for (int l = 2; l < Math.Min(_tableSize, MaxTable); l++) if (PlayerOfLetter(l) == from) return "C" + l;
            return "client";
        }

        /// <summary>The kind a step of this scenario label counts under: "walk.host" for "soak:walk.host", "cycle.soak-fight"
        /// for every line of a cycle scenario (also the files it includes), the label itself otherwise.</summary>
        public static string SoakKindOf(string scenario)
        {
            if (scenario == null) return "?";
            if (scenario.StartsWith(CycleLabel, StringComparison.Ordinal))
            {
                string rest = scenario.Substring(CycleLabel.Length);
                int hash = rest.IndexOf('#');
                return "cycle." + (hash >= 0 ? rest.Substring(0, hash) : rest);
            }
            return scenario.StartsWith("soak:", StringComparison.Ordinal) ? scenario.Substring(5) : scenario;
        }

        /// <summary>Host: the step now running belongs to a cycle scenario.</summary>
        bool SoakInCycle()
        {
            return _soakPlan != null && _step < _script.Count && ScenarioOf(_step).StartsWith(CycleLabel, StringComparison.Ordinal);
        }

        /// <summary>A cycle scenario ended less than 20 s ago (its "always" lines may still be closing a conversation).</summary>
        bool SoakCycleRecent() { return SoakInCycle() || _clock - _soakCycleEndedAt < 20; }

        /// <summary>
        /// Host: puts a cycle scenario's lines at the end of the script, under its own label ("soak:cycle.&lt;name&gt;#&lt;n&gt;",
        /// the files it includes too), so a "skip:" answer skips the rest of this run of it only, and a {name} it picks
        /// holds only there. A mode check first (both copies out of windows and conversations), a state check after.
        /// </summary>
        void SoakInclude(string nameAndArgs)
        {
            string[] words = nameAndArgs.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            string name = words.Length > 0 ? words[0] : "";
            int n = ++_soakCycleNo;
            string label = CycleLabel + name + "#" + n;
            if (words.Length <= 1) SoakFiles.Append(_soakFile, "SOAK-NOTE m=" + _soakMinute + " cycle " + name + " (" + n + ")");
            int from = _script.Count;
            string[] text = SoakPlan.IsScenarioName(name) ? ScenarioText(name) : null;
            Add("soak-cycle-start " + name, label, -1);
            if (text == null) { Add("missing-scenario " + name, label, 0); return; }
            if (words.Length > 1)
            {
                // random play: the generator's picks go where the file says $name (header lines too, e.g. "# players:")
                var args = FuzzPlay.Args(words.Skip(1));
                text = text.Select(l => FuzzPlay.Fill(l, args)).ToArray();
                SoakFiles.Append(_soakFile, "SOAK-NOTE m=" + _soakMinute + " fuzz " + nameAndArgs);
            }
            Add("mode-check " + name + " " + StartModesOf(text), label, -1);
            Expand(text, label, 1);
            for (int i = from; i < _lineScenario.Count; i++)
                if (!_lineScenario[i].StartsWith(CycleLabel, StringComparison.Ordinal)) _lineScenario[i] = CycleLabel + _lineScenario[i] + "#" + n;
            Add("soak-cycle-end " + name, label, -1);
            Add("expect-instep 60", "soak:check", -1);
        }

        /// <summary>Client: samples for the host every minute, problem lines, and its own stop checks.</summary>
        void SoakClientTick()
        {
            if (_phase != "serve" || !_clientAnnounced) return;
            if (_soakStartedAt < 0) SoakBegin();
            bool joined = _session.Mode == SessionMode.Client && _session.Welcomed;
            if (_clock >= _soakNextCheck)
            {
                _soakNextCheck = _clock + 2f;
                string stop = SoakStopCheck();
                // asked again after a minute: the host lets a conversation or a fight pass while a cycle scenario runs
                if (stop != null && (!_soakStopSent || _clock - _soakStopSentAt > 60) && joined) { _soakStopSent = true; _soakStopSentAt = _clock; Say("soak: asking the host to stop: " + stop); _session.SendBot("soakstop|0|" + stop); }
            }
            if (_clock >= _soakNextSample && joined)
            {
                _soakNextSample = _clock + SoakSampleSeconds;
                Dictionary<string, double> d = SoakSample();
                _session.SendBot("soakm|" + _soakMinute + "|t=" + (_clock - _soakStartedAt).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " " + SoakFiles.Encode(d));
                foreach (string x in SoakLog.TakeFresh()) _session.SendBot("soakx|0|" + x);
                SoakProgressLine(d);
                _soakMinute++;
            }
        }

        /// <summary>Host: the end line and the result file.</summary>
        void SoakWriteResult(bool completed, string summary, List<string> metrics)
        {
            if (_soakFile == null) _soakFile = SoakFiles.ProgressFile(_folder, _runId);
            if (_soakStartedAt >= 0)
            {
                Dictionary<string, double> d = SoakSample();   // the last sample, so the totals include the last minute
                SoakFiles.Append(_soakFile, "SOAK-MIN side=host m=" + _soakMinute + " t=" + (_clock - _soakStartedAt).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " " + SoakFiles.Encode(d));
                foreach (string x in SoakLog.TakeFresh()) SoakFiles.Append(_soakFile, "SOAK-EXC side=host " + x);
            }
            string reason = _soakStop ?? (completed ? "time is up (" + _soakPlan.Minutes.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " minutes)" : "stopped early: " + (Status ?? "?"));
            if (!completed && reason.StartsWith("time is up", StringComparison.Ordinal)) reason = "stopped early: " + reason;
            SoakFiles.Append(_soakFile, "SOAK-END reason=" + reason.Replace(' ', '_').Replace('=', ':'));
            string[] progress = File.Exists(_soakFile) ? File.ReadAllLines(_soakFile) : new string[0];
            List<string> report = SoakReport.Build(progress);
            string head = completed ? summary : summary + " (" + reason + ")";
            File.WriteAllLines(SoakFiles.ResultFile(_folder, _runId), LogScrub.CleanLines(new[] { head }.Concat(report).Concat(metrics)));   // #325
            Say("soak result: " + SoakFiles.ResultFile(_folder, _runId));
        }

        /// <summary>Either copy, at the end: the game side stops its log tap.</summary>
        void SoakEnd()
        {
            if (_soakBegun) { SoakLog.Stop(); SoakBot("soak-end"); }
        }
    }
}
