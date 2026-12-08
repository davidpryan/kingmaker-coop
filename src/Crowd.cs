using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free rules of the test bot's crowd stress test (the game part is src/Game/GameBridge.BotCrowd.cs; scenarios
    /// crowd-40, crowd-100, crowd-aoe). Test bot only; nothing here runs for players.
    ///
    /// Where the units stand (Ring, Cluster), the reinforcement-wave timer (Waves), the words of crowd-spawn and
    /// crowd-waves (Parse), and crowd-report: a Sample of this copy's counters (Session, Framecost) at the start of the
    /// scenario and one now, and the line that compares them (Report).
    /// </summary>
    public static class Crowd
    {
        /// <summary>Spell Fireball (BlueprintAbility; Call of the Wild loads it with library.Get, "//fireball").</summary>
        public const string Fireball = "2d81362af43aeac4387a3d4fced489c3";
        /// <summary>Spell Stinking Cloud, a lingering area (BlueprintAbility; Call of the Wild CopyAndAdd and spell lists, "//stinking cloud").</summary>
        public const string StinkingCloud = "68a9e6d7256f1354289a39003a46d826";

        /// <summary>At most this many units in one crowd-spawn or one wave.</summary>
        public const int MaxUnits = 200;

        /// <summary>
        /// Encoded snapshot bytes one unit in a fight may cost (id, position, damage, blueprint, side, attack factions,
        /// three buffs, velocity: the shape tests/CrowdTest.cs builds; it measured 277 bytes per unit on 2026-12-01).
        /// The fake-game test holds a 100-unit snapshot to 100 times this, so a format change that adds more than about
        /// 15% fails there; crowd-report names a snapshot over it per unit ("crowd-report strict" fails on it). Real
        /// enemies may carry more buffs than the test's three: the first game run says how close they come.
        /// </summary>
        public const int BytesPerUnitBudget = 320;

        /// <summary>
        /// Offsets (x, z) in metres for n units in rings around a centre: the first ring at <paramref name="radius"/>,
        /// each further ring <paramref name="gap"/> farther out, each ring holding as many as fit with about gap metres
        /// between neighbours. Every second ring is turned by half a step so the rings do not line up. The same on
        /// every copy and run.
        /// </summary>
        public static List<float[]> Ring(int n, float radius, float gap)
        {
            var result = new List<float[]>();
            if (n <= 0) return result;
            if (gap < 0.5f) gap = 0.5f;
            if (radius < gap) radius = gap;
            for (int ring = 0; result.Count < n; ring++)
            {
                float r = radius + ring * gap;
                int fits = Math.Max(1, (int)Math.Floor(2 * Math.PI * r / gap));
                int take = Math.Min(fits, n - result.Count);
                double turn = ring % 2 == 1 ? Math.PI / fits : 0;
                for (int i = 0; i < take; i++)
                {
                    double a = turn + 2 * Math.PI * i / fits;
                    result.Add(new[] { (float)(r * Math.Cos(a)), (float)(r * Math.Sin(a)) });
                }
            }
            return result;
        }

        /// <summary>Offsets for n units packed around one point (one in the middle, rings gap metres apart): a group an area spell can hit.</summary>
        public static List<float[]> Cluster(int n, float gap)
        {
            var result = new List<float[]>();
            if (n <= 0) return result;
            result.Add(new[] { 0f, 0f });
            result.AddRange(Ring(n - 1, gap, gap));
            return result;
        }

        /// <summary>The widest offset in a list (metres from the centre).</summary>
        public static float Extent(List<float[]> offsets)
        {
            float m = 0;
            foreach (float[] o in offsets) m = Math.Max(m, (float)Math.Sqrt(o[0] * o[0] + o[1] * o[1]));
            return m;
        }

        /// <summary>The words of crowd-spawn after the count (and of crowd-waves after "every s").</summary>
        public sealed class Options
        {
            public string Blueprint = "enemy", Near = "0", Side;
            public bool Cluster;
            public float Dist = 6f, Gap = 2.5f;
            public int Hp;

            /// <summary>The side the spawn takes: the one given, else as "spawn" decides from the blueprint word.</summary>
            public string SideOrDefault { get { return Side ?? (Blueprint == "enemy" ? "enemy" : Blueprint == "vendor" ? "neutral" : "asis"); } }

            public string Describe()
            {
                return (Cluster ? "cluster" : "rings") + " of " + Blueprint + " near " + Near + " dist " + Dist.ToString("0.#", CultureInfo.InvariantCulture)
                    + " gap " + Gap.ToString("0.#", CultureInfo.InvariantCulture) + " side " + SideOrDefault + (Hp > 0 ? " hp " + Hp : "");
            }
        }

        /// <summary>Reads options from w[from..]; null when they are fine, else the "fail: ..." answer.</summary>
        public static string Parse(string[] w, int from, Options o)
        {
            var inv = CultureInfo.InvariantCulture;
            for (int i = from; i < w.Length; i++)
            {
                string x = w[i];
                bool more = i + 1 < w.Length;
                if (x == "bp" && more) o.Blueprint = w[++i];
                else if (x == "near" && more) o.Near = w[++i];
                else if (x == "dist" && more) { if (!float.TryParse(w[++i], NumberStyles.Float, inv, out o.Dist) || o.Dist < 1f || o.Dist > 40f) return "fail: dist must be 1 to 40 (metres)"; }
                else if (x == "gap" && more) { if (!float.TryParse(w[++i], NumberStyles.Float, inv, out o.Gap) || o.Gap < 0.5f || o.Gap > 10f) return "fail: gap must be 0.5 to 10 (metres)"; }
                else if (x == "hp" && more) { if (!int.TryParse(w[++i], NumberStyles.Integer, inv, out o.Hp) || o.Hp < 1) return "fail: hp must be 1 or more"; }
                else if (x == "rings") o.Cluster = false;
                else if (x == "cluster") o.Cluster = true;
                else if (x == "enemy" || x == "neutral" || x == "asis" || x == "friend") o.Side = x;
                else return "fail: crowd does not know '" + x + "' (bp <blueprint>, rings|cluster, near <member>, dist <m>, gap <m>, hp <n>, enemy|neutral|asis|friend)";
            }
            return null;
        }

        /// <summary>A unit count word: 1 to MaxUnits; -1 when it is not one.</summary>
        public static int Count(string word)
        {
            int n;
            return int.TryParse(word, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n >= 1 && n <= MaxUnits ? n : -1;
        }

        /// <summary>
        /// Reinforcement waves on a timer: <see cref="Total"/> waves of <see cref="Size"/> units, the first
        /// <see cref="Every"/> seconds after Start, then one every Every seconds. Due(now) says whether the next wave
        /// is due (and counts it as out); at most one wave per call, so a late poll does not drop several at once.
        /// </summary>
        public sealed class Waves
        {
            public int Total, Size, Out;
            public double Every, NextAt;
            public bool Active { get { return Total > 0 && Out < Total; } }

            public void Start(double now, int total, int size, double every)
            {
                Total = total; Size = size; Every = every; Out = 0; NextAt = now + every;
            }

            public void Stop() { Total = 0; Out = 0; }

            public bool Due(double now)
            {
                if (!Active || now < NextAt) return false;
                Out++;
                NextAt = Math.Max(NextAt + Every, now + Every * 0.5);   // a late poll does not bunch the next waves together
                return true;
            }

            public string Describe(double now)
            {
                if (Total == 0) return "no waves";
                if (!Active) return "all " + Total + " wave(s) of " + Size + " out";
                return Out + " of " + Total + " wave(s) of " + Size + " out; the next in " + Math.Max(0, NextAt - now).ToString("0", CultureInfo.InvariantCulture) + " s";
            }
        }

        /// <summary>This copy's counters at one moment (crowd-mark / crowd-report).</summary>
        public sealed class Sample
        {
            public double At;
            public bool Host;
            public readonly Dictionary<int, long> BytesTo = new Dictionary<int, long>();
            public readonly Dictionary<int, int> SnapsTo = new Dictionary<int, int>();
            public long BytesIn; public int SnapsIn;
            public int LastBytes, LastUnits, MaxBytes, MaxUnits, Held;
            public int Checks, ChecksDiffering;
            public int CatchUpsAsked, CatchUpsApplied, CatchUpsFixed, CatchUpFallbacks;
            public int RepairsAsked, RepairsApplied, StoryResyncs, SavesLoaded, OneSidedSaves;
            public long Frames, FramesOver4, FramesOver16, WorstFrameTicks, SnapCalls, SnapTicks;
            public double FrameMsTotal;
            public long TicksPerSecond = 1;
            /// <summary>#26: the snapshot-delta counters of this copy (switch "snapdelta"), "" when none were sent or received.</summary>
            public string Deltas = "";

            public static Sample Take(Session s, double now)
            {
                var x = new Sample { At = now };
                if (s != null)
                {
                    x.Host = s.Mode == SessionMode.Host;
                    foreach (var kv in s.SnapshotBytesTo) x.BytesTo[kv.Key] = kv.Value;
                    foreach (var kv in s.SnapshotsSentTo) x.SnapsTo[kv.Key] = kv.Value;
                    x.BytesIn = s.SnapshotBytesReceived; x.SnapsIn = s.SnapshotsReceived;
                    x.LastBytes = s.LastSnapshotBytes; x.LastUnits = s.LastSnapshotUnits; x.MaxBytes = s.MaxSnapshotBytes; x.MaxUnits = s.MaxSnapshotUnits;
                    x.Held = s.SnapshotsHeldTotal;
                    x.Checks = s.StateChecksDone; x.ChecksDiffering = s.StateChecksDiffering;
                    x.CatchUpsAsked = s.CatchUpsAsked; x.CatchUpsApplied = s.CatchUpsApplied; x.CatchUpsFixed = s.CatchUpsFixed; x.CatchUpFallbacks = s.CatchUpFallbacks;
                    x.RepairsAsked = s.StoryRepairsAsked; x.RepairsApplied = s.StoryRepairsApplied; x.StoryResyncs = s.StoryResyncs;
                    x.SavesLoaded = s.SavesLoaded; x.OneSidedSaves = s.OneSidedSaves;
                    if (x.Host ? s.SnapHost.Acks > 0 : s.SnapClient.Keys + s.SnapClient.Deltas > 0) x.Deltas = x.Host ? s.SnapHost.Stats() : s.SnapClient.Stats();
                }
                x.Frames = Framecost.Frames; x.FrameMsTotal = Framecost.AverageFrameMs * Framecost.Frames;
                x.FramesOver4 = Framecost.FramesOver(4); x.FramesOver16 = Framecost.FramesOver(16); x.WorstFrameTicks = Framecost.WorstFrameTicks;
                int slot = x.Host ? Framecost.Snapshot : Framecost.Apply;   // the host makes snapshots, a client applies them
                x.SnapCalls = Framecost.Calls(slot); x.SnapTicks = Framecost.TotalTicks(slot);
                x.TicksPerSecond = Math.Max(1, Framecost.TicksPerSecond);
                return x;
            }
        }

        static string Kb(double bytes) { return (bytes / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " KB"; }
        static string F(double v, string f) { return v.ToString(f, CultureInfo.InvariantCulture); }

        /// <summary>
        /// The crowd-report line: what changed between two samples of the same copy. Counters that went down (the
        /// session was restarted in between) count from zero.
        /// </summary>
        public static string Report(Sample a, Sample b, int unitsHere)
        {
            var sb = new StringBuilder();
            double secs = Math.Max(0.001, b.At - a.At);
            sb.Append("crowd ").Append(F(secs, "0.0")).Append(" s on the ").Append(b.Host ? "host" : "client").Append(": ")
              .Append(unitsHere).Append(" unit(s) in the area here; newest snapshot ").Append(Kb(b.LastBytes)).Append(" for ").Append(b.LastUnits).Append(" unit(s)");
            if (b.LastUnits > 0)
            {
                double per = (double)b.LastBytes / b.LastUnits;
                sb.Append(" (").Append(F(per, "0")).Append(" B/unit").Append(per > BytesPerUnitBudget ? ", OVER the budget of " + BytesPerUnitBudget : "").Append(')');
            }
            sb.Append(", largest ").Append(Kb(b.MaxBytes)).Append(" for ").Append(b.MaxUnits);
            if (b.Host)
            {
                sb.Append("; snapshots sent per player:");
                if (b.BytesTo.Count == 0) sb.Append(" none");
                var ids = new List<int>(b.BytesTo.Keys); ids.Sort();
                foreach (int id in ids)
                {
                    long bytes = Delta(a.BytesTo, b.BytesTo, id); long n = Delta(a.SnapsTo, b.SnapsTo, id);
                    sb.Append(" player ").Append(id).Append(' ').Append(Kb(bytes / secs)).Append("/s (").Append(F(n / secs, "0.0")).Append("/s, ").Append(Kb(bytes)).Append(')');
                }
                sb.Append("; held back ").Append(Up(a.Held, b.Held));
            }
            else
            {
                long bytes = Up(a.BytesIn, b.BytesIn), n = Up(a.SnapsIn, b.SnapsIn);
                sb.Append("; snapshots received ").Append(Kb(bytes / secs)).Append("/s (").Append(F(n / secs, "0.0")).Append("/s, ").Append(Kb(bytes)).Append(')');
            }
            long frames = Up(a.Frames, b.Frames);
            double ms = frames == b.Frames ? b.FrameMsTotal : b.FrameMsTotal - a.FrameMsTotal;
            sb.Append("; mod frame cost ").Append(frames).Append(" frames avg ").Append(frames > 0 ? F(ms / frames, "0.00") : "-").Append(" ms, over 4/16 ms ")
              .Append(Up(a.FramesOver4, b.FramesOver4)).Append('/').Append(Up(a.FramesOver16, b.FramesOver16))
              .Append(", worst since start ").Append(F(b.WorstFrameTicks * 1000.0 / b.TicksPerSecond, "0.0")).Append(" ms");
            long calls = Up(a.SnapCalls, b.SnapCalls), ticks = calls == b.SnapCalls ? b.SnapTicks : b.SnapTicks - a.SnapTicks;
            if (calls > 0) sb.Append(b.Host ? ", snapshot build avg " : ", snapshot apply avg ").Append(F(ticks * 1000.0 / b.TicksPerSecond / calls, "0.00")).Append(" ms");
            sb.Append("; state checks ").Append(Up(a.Checks, b.Checks)).Append(" (").Append(Up(a.ChecksDiffering, b.ChecksDiffering)).Append(" differing)");
            sb.Append("; catch-ups asked ").Append(Up(a.CatchUpsAsked, b.CatchUpsAsked)).Append(" applied ").Append(Up(a.CatchUpsApplied, b.CatchUpsApplied))
              .Append(" fixed ").Append(Up(a.CatchUpsFixed, b.CatchUpsFixed)).Append(" fell back ").Append(Up(a.CatchUpFallbacks, b.CatchUpFallbacks));
            sb.Append("; save repairs: in place ").Append(Up(a.RepairsApplied, b.RepairsApplied)).Append('/').Append(Up(a.RepairsAsked, b.RepairsAsked))
              .Append(", story saves ").Append(Up(a.StoryResyncs, b.StoryResyncs)).Append(", saves loaded ").Append(Up(a.SavesLoaded, b.SavesLoaded))
              .Append(", one-sided saves ").Append(Up(a.OneSidedSaves, b.OneSidedSaves));
            if (b.Deltas != "") sb.Append("; snapshot deltas since the start: ").Append(b.Deltas);   // #26
            return sb.ToString();
        }

        /// <summary>The growth of a counter; when it went down (a new session), its value now.</summary>
        public static long Up(long before, long now) { return now >= before ? now - before : now; }

        static long Delta<T>(Dictionary<int, T> a, Dictionary<int, T> b, int id) where T : struct, IConvertible
        {
            T x, y;
            long before = a.TryGetValue(id, out x) ? x.ToInt64(CultureInfo.InvariantCulture) : 0;
            long now = b.TryGetValue(id, out y) ? y.ToInt64(CultureInfo.InvariantCulture) : 0;
            return Up(before, now);
        }

        /// <summary>Whether a report's numbers say something went wrong that the scenario should fail on: a snapshot over the wire limit, or one per unit over budget.</summary>
        public static string Verdict(Sample b)
        {
            if (b.MaxBytes > Protocol.MaxMessageBytes) return "fail: a snapshot of " + b.MaxBytes + " bytes is over the wire limit of " + Protocol.MaxMessageBytes;
            if (b.LastUnits >= 10 && b.LastBytes > (long)BytesPerUnitBudget * b.LastUnits) return "fail: the newest snapshot costs " + (b.LastBytes / b.LastUnits) + " bytes per unit, over the budget of " + BytesPerUnitBudget;
            return null;
        }
    }
}
