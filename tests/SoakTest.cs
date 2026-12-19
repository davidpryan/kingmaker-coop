// Thread "soak": the game-free parts of the soak mode (src/Soak.cs) and a short soak of the test bot itself against
// two fake games. Not part of the mod. Build together with LoopbackTest.cs. TCP ports 12680-12699.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

static class SoakTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) failed++; }

    public static int Run() { return NoHold.Around(RunWithoutHold); }   // switch "rejoinhold" off: these look at the path after a hold (tests/RejoinholdTest.cs)
    static int RunWithoutHold()
    {
        failed = 0;
        // Names other suites taught the log scrubber (one is "a") would turn the reason lines checked below into aliases.
        // A Reset alone was not enough (CI, PR 775, shard 3/7: "client: Pc40bf6cc conversation is open"): a session an
        // earlier suite left running can teach the name again while this suite runs. Nothing here checks the scrubber
        // (BlackboxTest does), so it is off for this suite and put back afterwards, as FieldtripTest does.
        bool savedScrub = LogScrub.Enabled;
        LogScrub.Reset(); LogScrub.Enabled = false;
        try { return RunScrubOff(); }
        finally { LogScrub.Reset(); LogScrub.Enabled = savedScrub; }
    }

    static int RunScrubOff()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        RandomAndMenu();
        Plans();
        Generator();
        Tables();
        Cycles();
        Fuzz();
        LogTap();
        Report();
        Recovery();
        Saves();
        LagProfile();
        Console.WriteLine("(soak: game-free parts took " + watch.Elapsed.TotalSeconds.ToString("0.0") + " s)");
        Drop();
        Console.WriteLine("(soak: drop test done at " + watch.Elapsed.TotalSeconds.ToString("0.0") + " s)");
        BotSoak();
        Console.WriteLine("(soak: bot soak done at " + watch.Elapsed.TotalSeconds.ToString("0.0") + " s)");
        Console.WriteLine(failed == 0 ? "SOAK ALL PASSED" : "SOAK " + failed + " FAILED");
        return failed;
    }

    static void RandomAndMenu()
    {
        var a = new SoakRandom(7); var b = new SoakRandom(7); var c = new SoakRandom(8);
        var sa = Enumerable.Range(0, 50).Select(i => a.NextULong()).ToList();
        var sb = Enumerable.Range(0, 50).Select(i => b.NextULong()).ToList();
        var sc = Enumerable.Range(0, 50).Select(i => c.NextULong()).ToList();
        Check(sa.SequenceEqual(sb) && !sa.SequenceEqual(sc), "the seeded generator repeats for one seed and differs for another");
        // a fixed value: the sequence must not depend on the runtime (System.Random's is not promised to stay the same)
        Check(new SoakRandom(1).NextULong() == new SoakRandom(1).NextULong() && new SoakRandom(1).NextULong().ToString() == GoldenFirst, "seed 1 gives the same first number on every runtime (" + new SoakRandom(1).NextULong() + ")");
        var r = new SoakRandom(3);
        bool inRange = Enumerable.Range(0, 2000).All(i => { double d = r.NextDouble(); int n = r.Next(5); return d >= 0 && d < 1 && n >= 0 && n < 5; });
        Check(inRange && new SoakRandom(3).Next(0) == 0, "numbers stay in range");

        var menu = new SoakMenu(new[] { new KeyValuePair<string, double>("a", 1), new KeyValuePair<string, double>("b", 3), new KeyValuePair<string, double>("z", 0) });
        var rnd = new SoakRandom(11);
        var counts = new Dictionary<string, int> { { "a", 0 }, { "b", 0 }, { "z", 0 } };
        for (int i = 0; i < 8000; i++) counts[menu.Pick(rnd)]++;
        Check(counts["z"] == 0 && counts["b"] > 2.6 * counts["a"] && counts["b"] < 3.4 * counts["a"], "picks follow the weights; weight 0 is never picked (a=" + counts["a"] + " b=" + counts["b"] + ")");
        var p1 = Enumerable.Range(0, 30).Select(i => menu.Pick(new SoakRandom(5 + i))).ToList();
        var p2 = Enumerable.Range(0, 30).Select(i => menu.Pick(new SoakRandom(5 + i))).ToList();
        Check(p1.SequenceEqual(p2), "the weighted pick is deterministic for a seed");
        Check(menu.Pick(new SoakRandom(1), k => k == "a") == "a" && menu.Pick(new SoakRandom(1), k => false) == null, "a filter limits the kinds; none left gives null");
    }

    const string GoldenFirst = "5424204624148110235";

    static void Plans()
    {
        string err;
        SoakPlan p = SoakPlan.Parse("soak: 480 seed 7 lag-every 20 profiles 0/0/0,150/50/5 disconnect-every 45 radius 8 parts walk.client=30 rest=0", null, out err);
        Check(p != null && p.Minutes == 480 && p.Seed == 7 && p.LagEveryMinutes == 20 && p.Profiles.Count == 2 && p.Profiles[1].LatencyMs == 150 && p.Profiles[1].LossPercent == 5
            && p.DisconnectEveryMinutes == 45 && p.Radius == 8 && p.Parts && p.Weights["walk.client"] == 30 && p.Weights["rest"] == 0, "a full soak line is read (" + (err ?? (p != null ? p.Describe() : "")) + ")");
        SoakPlan q = SoakPlan.Parse("soak: 10", null, out err);
        Check(q != null && q.Minutes == 10 && q.LagEveryMinutes == 0 && q.DisconnectEveryMinutes == 0 && !q.Parts && q.Seed == 1, "a bare 'soak: 10' runs ten minutes with no chaos");
        Check(!q.Packets && !q.Describe().Contains("packets"), "#329 item 8: by default the soak loses whole messages, as earlier runs did");
        SoakPlan pk = SoakPlan.Parse("soak: 10 lag-every 1 packets", null, out err);
        Check(pk != null && pk.Packets && pk.Describe().Contains("packets"), "#329 item 8: 'packets' makes the soak's loss hit each Steam-sized packet (" + (err ?? pk.Describe()) + ")");
        Check(SoakPlan.Parse("soak: lots", null, out err) == null && err.Contains("minutes"), "minutes are required (" + err + ")");
        Check(SoakPlan.Parse("soak: 5 colour red", null, out err) == null && err.Contains("unknown soak option"), "an unknown option is refused (" + err + ")");
        Check(SoakPlan.Parse("soak: 5 profiles 100/x", null, out err) == null && err.Contains("profiles"), "a bad profile is refused (" + err + ")");
        Check(SoakPlan.Parse("soak: 5 dance=3", null, out err) == null && err.Contains("no action kind"), "a weight for an unknown kind is refused (" + err + ")");
        Check(SoakPlan.Parse("soak: 5 lag-every 0.5", null, out err) == null && SoakPlan.Parse("soak: 9999", null, out err) == null, "lag changes at most every minute; at most a day");
        string lag = "150 50 5\n# soak: lag-every 15 disconnect-every 30\n";
        SoakPlan l = SoakPlan.Parse("soak: 60 disconnect-every 20", lag, out err);
        Check(l != null && l.LagEveryMinutes == 15 && l.DisconnectEveryMinutes == 20 && l.Profiles.Count == SoakPlan.DefaultProfiles.Length, "lag.txt's '# soak:' options apply, the soak line wins, default profiles fill in (" + (l != null ? l.Describe() : err) + ")");
        double lat, jit, loss;
        Check(LagTransport.TryParseSettings(lag, out lat, out jit, out loss) && lat == 150 && loss == 5, "a lag.txt with soak options after '#' still sets the lag");
        Check(SoakPlan.IsSoakLine("  soak: 5") && !SoakPlan.IsSoakLine("scenarios: a") && !SoakPlan.IsSoakLine("t1"), "soak lines are told apart from other run.txt first lines");
    }

    static void Generator()
    {
        string err;
        SoakPlan plan = SoakPlan.Parse("soak: 60 seed 42 lag-every 10 profiles 0/0/0,200/50/5 disconnect-every 25 radius 5", null, out err);
        var host = new List<int> { 1, 2 }; var client = new List<int> { 0 };
        Func<List<string>> make = () =>
        {
            var g = new SoakGenerator(plan); var all = new List<string>();
            for (int i = 0; i < 400; i++) foreach (SoakLine l in g.Next(i * 0.15, host, client)) all.Add(l.Kind + "|" + l.Line);
            return all;
        };
        List<string> a = make(), b = make();
        Check(a.SequenceEqual(b), "the same plan and seed make the same script (" + a.Count + " lines)");
        SoakPlan other = SoakPlan.Parse("soak: 60 seed 43 lag-every 10 profiles 0/0/0,200/50/5 disconnect-every 25 radius 5", null, out err);
        var g2 = new SoakGenerator(other); var c = new List<string>();
        for (int i = 0; i < 400; i++) foreach (SoakLine l in g2.Next(i * 0.15, host, client)) c.Add(l.Kind + "|" + l.Line);
        Check(!a.SequenceEqual(c), "another seed makes another script");
        Check(a[0] == "chaos.lag|H soak-lag 0 0 0" && a[1] == "chaos.lag|C soak-lag 0 0 0" && a.Count(x => x.StartsWith("chaos.lag|H soak-lag")) == 6 && a.Any(x => x == "chaos.lag|C soak-lag 200 50 5"),
            "lag profiles change on both copies at the start and every 10 minutes, in turn (" + a.Count(x => x.StartsWith("chaos.lag|H")) + " changes)");
        Check(a.Count(x => x == "chaos.drop|C soak-drop") == 2, "a forced disconnect every 25 minutes (" + a.Count(x => x == "chaos.drop|C soak-drop") + ")");
        var walks = a.Where(x => x.Contains(" soak-walk ")).Select(x => x.Split('|')[1].Split(' ')).ToList();
        Check(walks.Count > 50 && walks.All(w => Math.Sqrt(Math.Pow(double.Parse(w[3], System.Globalization.CultureInfo.InvariantCulture), 2) + Math.Pow(double.Parse(w[4], System.Globalization.CultureInfo.InvariantCulture), 2)) <= 5.1)
            && walks.All(w => (w[0] == "H" && (w[2] == "1" || w[2] == "2")) || (w[0] == "C" && w[2] == "0")), "walks stay within the radius and each side walks only its own characters");
        Check(a.Count(x => x.EndsWith("|expect-instep 30")) > 40 && a.Any(x => x.StartsWith("loot.client|C loot-chest 0")) && a.Any(x => x == "stash.host|H soak-stash-take") && a.Any(x => x == "pause.client|C unpause"), "state checks, loot, stash and pauses are in the mix");
        // Soak 2026-12-14: 418 loot steps found no container with anything in it; each loot step now fills the container
        // nearest that member on every copy first (fill-container, as the loot-chest scenario), then loots it.
        var lootAt = Enumerable.Range(0, a.Count).Where(i => a[i].Contains(" loot-chest ")).ToList();
        Check(lootAt.Count > 3 && lootAt.All(i => i >= 3 && a[i - 3] == a[i].Split('|')[0] + "|H fill-container near " + a[i].Split(' ').Last() + " cheapest 1"
            && a[i - 2] == a[i].Split('|')[0] + "|wait 3"
            && a[i - 1] == a[i].Split('|')[0] + "|C fill-container near " + a[i].Split(' ').Last() + " cheapest 1"),
            "every loot step fills the container near the same member on the host, waits 3 s (a bag the host makes when no container stands near reaches the joined copies), then fills on the joined copy (" + lootAt.Count + " loot steps; e.g. " + (lootAt.Count > 0 && lootAt[0] >= 3 ? a[lootAt[0] - 3] + " / " + a[lootAt[0] - 2] + " / " + a[lootAt[0] - 1] + " / " + a[lootAt[0]] : "-") + ")");
        Check(!a.Any(x => x.Contains("answer") || x.Contains("sell") || x.Contains("start-dialog") || x.Contains("to-menu") || x.Contains("goto-area") || x.Contains("travel")), "nothing with story effects (answers, selling, conversations, area changes) is ever made");
        var noClient = new SoakGenerator(SoakPlan.Parse("soak: 60", null, out err)); var nc = new List<string>();
        for (int i = 0; i < 200; i++) foreach (SoakLine l in noClient.Next(i, host, new List<int>())) nc.Add(l.Line);
        Check(!nc.Any(x => x.Contains("soak-walk 0") || x.StartsWith("C loot") || x.StartsWith("C soak-stash")) && nc.Any(x => x.StartsWith("C pause")), "without client characters there are no client walks, loot or stash steps (pauses still)");
        var parts = new SoakGenerator(SoakPlan.Parse("soak: 60 parts", null, out err)); var pl = new List<string>();
        for (int i = 0; i < 300; i++) foreach (SoakLine l in parts.Next(i, host, client)) pl.Add(l.Line);
        Check(pl.Any(x => x.StartsWith("H soak-part ")) && !nc.Any(x => x.StartsWith("H soak-part")), "area-part moves only with 'parts'");
        // #1115: the host-load control is off unless asked for; asked for, the host writes its own manual save and loads it
        var hl = new SoakGenerator(SoakPlan.Parse("soak: 60 hostload=5 loadprobe", null, out err)); var hll = new List<string>();
        for (int i = 0; i < 300; i++) foreach (SoakLine l in hl.Next(i, host, client)) hll.Add(l.Kind + "|" + l.Line);
        int hlAt = hll.IndexOf("hostload|H own-save " + SoakGenerator.HostLoadSave);
        Check(string.IsNullOrEmpty(err) && hlAt >= 0 && hll[hlAt + 1] == "hostload|wait 10" && hll[hlAt + 2] == "hostload|H load-save manual name " + SoakGenerator.HostLoadSave
            && hll[hlAt + 3] == "hostload|wait 45" && hll[hlAt + 4] == "hostload|expect-instep 60" && !a.Any(x => x.StartsWith("hostload|")) && !pl.Any(x => x.Contains("load-save")),
            "#1115: 'hostload=N' makes the host save and load its own manual save (the control for the joined copies' heap per load); off by default (" + (err ?? "") + ")");
        Check(SoakGenerator.Preamble().Select(l => l.Line).SequenceEqual(new[] { "H soak-begin", "C soak-begin", "H assign 0 C", "wait 3", "expect-instep 30" }), "the preamble notes start points and gives the first character to the client");
    }

    // The overnight table soak (2026-12-08): three or four copies, a joined copy picked per step.
    static void Tables()
    {
        string err;
        SoakPlan plan = SoakPlan.Parse("soak: 120 seed 8 disconnect-every 20", null, out err);
        var host = new List<int> { 3 };
        var byLetter = new List<IList<int>> { new List<int> { 0 }, new List<int> { 1 }, new List<int> { 2 } };
        var g = new SoakGenerator(plan); var all = new List<string>();
        for (int i = 0; i < 600; i++) foreach (SoakLine l in g.Next(i * 0.2, host, byLetter)) all.Add(l.Line);
        var clientLines = all.Where(x => x.StartsWith("C")).ToList();
        Check(clientLines.Count > 50 && !clientLines.Any(x => x.StartsWith("C ")), "on a table every joined-copy line names its copy (C1, C2, C3), never the bare C (" + clientLines.Count + " lines)");
        Check(new[] { "C1 ", "C2 ", "C3 " }.All(c => all.Any(x => x.StartsWith(c + "soak-walk"))), "every joined copy walks");
        Check(all.Any(x => x.StartsWith("C* fill-container near ")) && !all.Any(x => x.StartsWith("C1 fill-container") || x.StartsWith("C2 fill-container")), "on a table the container is filled on every joined copy (C*)");
        var walks = all.Where(x => x.Contains(" soak-walk ") && x.StartsWith("C")).Select(x => x.Split(' ')).ToList();
        Check(walks.All(w => w[2] == (int.Parse(w[0].Substring(1)) - 1).ToString()), "each joined copy walks only its own character");
        Check(all.Any(x => x.StartsWith("C2 rejoin") || x.StartsWith("C3 rejoin") || x.StartsWith("C1 rejoin")) && all.Count(x => x.EndsWith(" soak-drop")) >= 4, "rejoins and forced drops go to a joined copy of the table (" + all.Count(x => x.EndsWith(" soak-drop")) + " drops)");
        var half = new List<IList<int>> { new List<int> { 0 }, new List<int>(), new List<int>() };
        var g2 = new SoakGenerator(plan); var hl = new List<string>();
        for (int i = 0; i < 300; i++) foreach (SoakLine l in g2.Next(i * 0.2, host, half)) hl.Add(l.Line);
        Check(!hl.Any(x => x.StartsWith("C2 soak-walk") || x.StartsWith("C3 soak-walk") || x.StartsWith("C2 loot") || x.StartsWith("C3 soak-stash")) && hl.Any(x => x.StartsWith("C1 soak-walk")), "a joined copy with no character of its own gets no walk, loot or stash steps");
        SoakPlan lag = SoakPlan.Parse("soak: 30 lag-every 5", null, out err);
        var lg = new SoakGenerator(lag).Next(0, host, byLetter).Select(l => l.Line).ToList();
        Check(lg.Count > 1 && lg[1] == "C* soak-lag 0 0 0", "a lag change goes to every joined copy of a table (" + string.Join(" | ", lg.ToArray()) + ")");
        // a table of two through the new call makes exactly the lines it always made
        SoakPlan two = SoakPlan.Parse("soak: 60 seed 42 lag-every 10 disconnect-every 25", null, out err);
        var ga = new SoakGenerator(two); var gb = new SoakGenerator(two); var la = new List<string>(); var lb = new List<string>();
        for (int i = 0; i < 300; i++)
        {
            foreach (SoakLine l in ga.Next(i * 0.15, new List<int> { 1, 2 }, new List<int> { 0 })) la.Add(l.Line);
            foreach (SoakLine l in gb.Next(i * 0.15, new List<int> { 1, 2 }, new List<IList<int>> { new List<int> { 0 } })) lb.Add(l.Line);
        }
        Check(la.SequenceEqual(lb) && la.Any(x => x.StartsWith("C ")), "a table of two picks exactly as before (same lines for one joined copy)");
        Check(SoakGenerator.Preamble(2).Select(l => l.Line).SequenceEqual(SoakGenerator.Preamble().Select(l => l.Line)), "the preamble for two is the old one");
        Check(SoakGenerator.Preamble(4).Select(l => l.Line).SequenceEqual(new[] { "H soak-begin", "C* soak-begin", "H assign 0 C1", "H assign 1 C2", "H assign 2 C3", "wait 3", "expect-instep 30" }), "a table of four: every copy begins, C1-C3 get members 0-2");
        Check(SoakGenerator.Preamble(3).Count(l => l.Line.StartsWith("H assign")) == 2, "a table of three gives two members away");
    }

    static void Cycles()
    {
        string err;
        SoakPlan p = SoakPlan.Parse("soak: 600 cycle soak-fight,n-dialog,soak_travel cycle-every 5 check-every 3", null, out err);
        Check(p != null && p.Cycle.SequenceEqual(new[] { "soak-fight", "n-dialog", "soak_travel" }) && p.CycleEveryMinutes == 5 && p.CheckEveryMinutes == 3
            && p.Describe().Contains("cycle=soak-fight,n-dialog,soak_travel cycle-every=5") && p.Describe().Contains("check-every=3"), "cycle, cycle-every and check-every are read (" + (err ?? p.Describe()) + ")");
        Check(SoakPlan.Parse("soak: 60 cycle ../evil", null, out err) == null && err.Contains("scenario names"), "a cycle name with a path in it is refused (" + err + ")");
        Check(SoakPlan.Parse("soak: 60 cycle-every 0", null, out err) == null && SoakPlan.Parse("soak: 60 check-every 0.5", null, out err) == null, "cycles are at least a minute apart, checks too");
        SoakPlan gp = SoakPlan.Parse("soak: 60 guard go-on", null, out err);
        Check(gp != null && !gp.GuardStops && gp.Describe().Contains("guard=go-on") && SoakPlan.Parse("soak: 60", null, out err).GuardStops && SoakPlan.Parse("soak: 60 guard maybe", null, out err) == null,
            "'guard go-on' keeps a soak going after a guard trip; by default a trip ends it");
        SoakPlan q = SoakPlan.Parse("soak: 60", null, out err);
        Check(q.Cycle.Count == 0 && q.CheckEveryMinutes == 0 && !q.Describe().Contains("cycle"), "no cycles and no timed checks unless asked");

        var host = new List<int> { 1 }; var client = new List<int> { 0 };
        var g = new SoakGenerator(p);
        var first = g.Next(0, host, client);
        Check(!first.Any(l => l.Line.StartsWith("include")), "no cycle at minute 0");
        var at3 = g.Next(3, host, client);
        Check(at3.Count == 1 && at3[0].Line == "expect-instep 45" && at3[0].Kind == "check", "a timed state check comes when it is due (" + string.Join(" | ", at3.Select(l => l.Line).ToArray()) + ")");
        var c1 = g.Next(3.1, host, client);
        Check(c1.Count == 1 && c1[0].Line == "include soak-fight" && c1[0].Kind == "cycle.soak-fight", "the first cycle comes early, by itself (" + string.Join(" | ", c1.Select(l => l.Line).ToArray()) + ")");
        // the cycle took 6 minutes: the next is counted from its end, not from its start
        var after = g.Next(9.1, host, client);
        Check(!after.Any(l => l.Line.StartsWith("include")), "after a cycle the next waits its interval again");
        var seen = new List<string>();
        for (double m = 9.2; m < 40; m += 0.25) foreach (SoakLine l in g.Next(m, host, client)) if (l.Line.StartsWith("include")) seen.Add(l.Line.Substring(8));
        Check(seen.Take(3).SequenceEqual(new[] { "n-dialog", "soak_travel", "soak-fight" }), "cycles run in turn and start again at the first (" + string.Join(",", seen.ToArray()) + ")");
        var gt = new SoakGenerator(SoakPlan.Parse("soak: 60 check-every 2", null, out err)); int timed = 0;
        for (double m = 0; m < 20; m += 0.1) foreach (SoakLine l in gt.Next(m, host, client)) if (l.Line == "expect-instep 45") timed++;
        Check(timed >= 9 && timed <= 10, "check-every 2 gives a state check every two minutes (" + timed + " in 20 minutes)");

        Check(TestBot.SoakKindOf("soak:cycle.soak-fight#3") == "cycle.soak-fight" && TestBot.SoakKindOf("soak:cycle.field-camp-go#12") == "cycle.field-camp-go"
            && TestBot.SoakKindOf("soak:walk.host") == "walk.host" && TestBot.SoakKindOf("main") == "main", "a cycle's steps count under cycle.<name>, whichever run of it");
    }

    /// <summary>Random play ("fuzz") and fixtures: options, the picks, the files they fill, the desync report.</summary>
    static void Fuzz()
    {
        string err;
        SoakPlan p = SoakPlan.Parse("soak: 120 seed 3 fuzz fixtures irovetti-synth,nyrissa-synth", null, out err);
        Check(p != null && p.Fuzz && p.Fixtures.SequenceEqual(new[] { "irovetti-synth", "nyrissa-synth" }) && p.FixtureMinutes == 60 && p.Describe().Contains("fuzz") && p.Describe().Contains("fixtures=irovetti-synth,nyrissa-synth fixture-every=60"),
            "fuzz: 'fuzz' and 'fixtures a,b' are read; two fixtures share the minutes (" + (p != null ? p.Describe() : err) + ")");
        Check(SoakPlan.Parse("soak: 60 fixtures ../evil", null, out err) == null && err.Contains("fixture tags"), "fuzz: a fixture tag with a path in it is refused (" + err + ")");
        Check(SoakPlan.Parse("soak: 60 fixtures a,b fixture-every 2", null, out err) == null && err.Contains("fixture-every"), "fuzz: fixtures change at most every five minutes");
        SoakPlan one = SoakPlan.Parse("soak: 90 fixture ch1-thornford fixture-every 30", null, out err);
        Check(one != null && one.Fixtures.Count == 1 && one.FixtureMinutes == 30 && !one.Describe().Contains("fixture-every"), "fuzz: 'fixture <tag>' is one fixture, kept for the whole soak");
        SoakPlan plain = SoakPlan.Parse("soak: 60", null, out err);
        Check(!plain.Fuzz && plain.Fixtures.Count == 0 && SoakMenu.For(plain).Total == SoakMenu.For(SoakPlan.Parse("soak: 60 fight=0", null, out err)).Total, "fuzz: off by default, its kinds weigh nothing");

        // the picks: every kind, each a whole scenario with its arguments, repeatable by seed; nothing of it without "fuzz"
        var host = new List<int> { 2, 3 };
        var byLetter = new List<IList<int>> { new List<int> { 0 }, new List<int> { 1 }, new List<int>() };
        Func<SoakPlan, List<SoakLine>> make = plan =>
        {
            var g = new SoakGenerator(plan); var all = new List<SoakLine>();
            for (int i = 0; i < 600; i++) all.AddRange(g.Next(i * 0.2, host, byLetter));
            return all;
        };
        List<SoakLine> a = make(p), b = make(SoakPlan.Parse("soak: 120 seed 3 fuzz fixtures irovetti-synth,nyrissa-synth", null, out err));
        Check(a.Select(l => l.Line).SequenceEqual(b.Select(l => l.Line)), "fuzz: the same seed makes the same random play (" + a.Count + " lines)");
        var inc = a.Where(l => l.Line.StartsWith("include fuzz-")).ToList();
        Check(SoakMenu.FuzzDefaults.Keys.All(k => inc.Any(l => l.Line.StartsWith("include fuzz-" + k + " ") && l.Kind == "fuzz." + k)), "fuzz: fights, conversations, trips, levels and kingdom days are all in the mix (" + inc.Count + " of " + a.Count + " lines)");
        Check(inc.All(l => l.Line.Contains(" who=") && l.Line.Contains(" unit=")), "fuzz: every random-play step names the copy that acts and one of its characters");
        var whoUnit = inc.Select(l => FuzzPlay.Args(l.Line.Split(' ').Skip(2))).ToList();
        Check(whoUnit.All(d => (d["who"] == "H" && (d["unit"] == "2" || d["unit"] == "3")) || (d["who"] == "C1" && d["unit"] == "0") || (d["who"] == "C2" && d["unit"] == "1")) && !whoUnit.Any(d => d["who"] == "C3"),
            "fuzz: a copy acts only with its own character; a copy with none never acts");
        Check(make(SoakPlan.Parse("soak: 120 seed 3", null, out err)).All(l => !l.Line.StartsWith("include")), "fuzz: without 'fuzz' the soak never runs a random-play scenario");
        Check(make(SoakPlan.Parse("soak: 120 seed 3 fixtures x,y", null, out err)).Select(l => l.Line).Where(l => !l.StartsWith("H fixture-load") && l != "wait 45" && !l.Contains("expect-with-host")).Take(200)
            .SequenceEqual(make(SoakPlan.Parse("soak: 120 seed 3", null, out err)).Select(l => l.Line).Take(200)),
            "fuzz: fixtures alone change no pick before the first fixture change");

        // the fixture change: at its time, the host loads the next one, every copy follows, the preamble again
        int at = a.FindIndex(l => l.Line == "H fixture-load nyrissa-synth");
        Check(at > 0 && a[at + 1].Line == "wait 45" && a[at + 2].Line == "retry 120 C* expect-with-host" && a[at + 3].Line == "expect-instep 90" && a[at + 4].Line == "H soak-begin" && a[at + 5].Line == "C* soak-begin" && a[at + 6].Line == "H assign 0 C1"
            && a.Count(l => l.Line.StartsWith("H fixture-load")) == 1 && a.Where(l => l.Kind == "fixture").All(l => l.Kind == "fixture"),
            "fuzz: after 60 minutes the host loads the next fixture, the others follow, every copy begins again");
        var g2 = new SoakGenerator(p);
        Check(g2.CurrentFixture == "irovetti-synth", "fuzz: the soak starts on the first fixture");

        // the files: one per kind, and every $name in it is a pick the generator gives
        string dir = Directory.GetCurrentDirectory(), repo = null;
        for (int i = 0; i < 4 && dir != null; i++) { if (Directory.Exists(Path.Combine(dir, "tests/scenarios"))) { repo = dir; break; } dir = Path.GetDirectoryName(dir); }
        var unfilled = new List<string>();
        foreach (string k in SoakMenu.FuzzDefaults.Keys)
        {
            string f = repo == null ? null : Path.Combine(repo, "tests/scenarios", SoakGenerator.FuzzScenario(k) + ".txt");
            if (f == null || !File.Exists(f)) { unfilled.Add(k + ": no file"); continue; }
            var args = FuzzPlay.Args(inc.First(l => l.Kind == "fuzz." + k).Line.Split(' ').Skip(2));
            foreach (string line in File.ReadAllLines(f).Where(l => !l.StartsWith("#")))
                if (FuzzPlay.Fill(line, args).Contains("$")) unfilled.Add(k + ": '" + line + "'");
        }
        Check(unfilled.Count == 0, "fuzz: each kind has its tests/scenarios/fuzz-<kind>.txt and the generator fills every $name in it" + (unfilled.Count > 0 ? "; not: " + string.Join(", ", unfilled.ToArray()) : ""));
        Check(FuzzPlay.Fill("$who talk $unit; $u", new Dictionary<string, string> { { "who", "C2" }, { "unit", "1" }, { "u", "x" } }) == "C2 talk 1; x", "fuzz: longer names are filled first ($unit is not $u + 'nit')");

        // the desync report
        Check(FuzzPlay.IsCompare("expect-instep 45") && FuzzPlay.IsCompare("expect-same living 1") && FuzzPlay.IsCompare("retry 120 C* expect-with-host") && FuzzPlay.IsCompare("always expect-instep 90") && !FuzzPlay.IsCompare("H crowd-count") && !FuzzPlay.IsCompare("C1 talk 0"),
            "fuzz: the steps that compare copies are told from the actions");
        var rep = FuzzPlay.Report("soak-x", 3, "minutes=60 seed=9 fuzz", 9, "nyrissa-synth", 41, "fuzz.fight", "expect-same living 1", "differs: host 2, C1 3", new[] { "m=40 fuzz.fight ok | H crowd-spawn 3 -> ok" });
        Check(rep[0] == "DESYNC 3 in soak soak-x at minute 41" && rep.Any(l => l.Contains("seed 9") && l.Contains("Coop fixture nyrissa-synth")) && rep.Any(l => l == "result: differs: host 2, C1 3") && rep.Last().StartsWith("m=40 fuzz.fight ok"),
            "fuzz: a desync report says what differed, how to make the same picks again, and the steps before it");
        Check(Path.GetFileName(FuzzPlay.ReportFile("a", "soak-x", 3)) == "desync-soak-x-03.txt", "fuzz: desync reports are numbered files beside the result");
        Check(SoakSaves.Allowed("Coop fixture nyrissa-synth", "x.zks") && SoakSaves.Allowed(null, "Manual_3_Coop_fixture_nyrissa-synth.zks") && !SoakSaves.Allowed("My game", "Manual_3_My_game.zks"), "fuzz: a soak may play on fixture saves, still not on the player's own");
        Check(SoakStats.IsBenign("skip: no other area to go to from X") && SoakStats.IsBenign("fail: no kingdom founded (run ...)") && SoakStats.IsBenign("fail: nobody in this area has a conversation to offer A ()"), "fuzz: 'nothing of that kind here' answers count as skipped");
    }

    static void LogTap()
    {
        SoakLog.Stop();
        SoakLog.Note("Co-op: snapshot failed: NullReferenceException");
        Check(SoakLog.Exceptions == 0, "nothing is counted before a soak starts");
        SoakLog.Start();
        SoakLog.Note("Co-op: snapshot failed: NullReferenceException at 12");
        SoakLog.Note("Co-op: snapshot failed: NullReferenceException at 13");
        SoakLog.Note("Hook failed - unit orders: x");
        SoakLog.Note("Co-op: corrections ok");
        SoakLog.Note("BOT FAIL step 3 [soak:walk.client:0]: C soak-walk 0 1 1 -> fail: failed: x");
        SoakLog.Note("BOT run failed: System.InvalidOperationException");
        SoakLog.Keep("unity exception (game): boom");
        List<string> fresh = SoakLog.TakeFresh();
        Check(SoakLog.Exceptions == 3 && SoakLog.Failures == 1, "exceptions and failure lines are counted; ordinary lines and the bot's step lines are not (" + SoakLog.Exceptions + "/" + SoakLog.Failures + ")");
        Check(fresh.Count == 4 && fresh[0].StartsWith("exception Co-op: snapshot failed") && fresh.Any(f => f.StartsWith("failure Hook failed")) && fresh.Contains("unity exception (game): boom"), "the same line with other numbers is kept once (" + string.Join(" | ", fresh.ToArray()) + ")");
        Check(SoakLog.TakeFresh().Count == 0, "each kept line is handed out once");
        SoakLog.Stop();
    }

    static string Min(string side, int m, double t, string rest) { return "SOAK-MIN side=" + side + " m=" + m + " t=" + t.ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + rest; }

    // Soak 2026-12-14: 24.5 s on the host, 6-7.6 s on three joined copies, each named by a different part and no log came
    // back. The report now lists every in-play stall of a second or more with the part inside the part, the minute's
    // slowest message and the wall-clock time, and says when copies of one machine stalled together.
    static void StallReport()
    {
        const double t0 = 1797264000;
        var l = new List<string> { "SOAK-START id=soak-s pid=5 started=x plan=minutes=10" };
        for (int m = 0; m <= 10; m++)
        {
            string hostWorst = m == 5 ? "mod.worst_play_ms=24537.6 mod.worst_play_part.session.messages=1 mod.worst_play_sub.session.messages.game=1 mod.msg_slowest_ms=24500 mod.msg_slowest.Game_soak.loot=1 mod.worst_play_utc=" + (t0 + 300) : "mod.worst_play_ms=2";
            string c2Worst = m == 5 ? "mod.worst_play_ms=5867.7 mod.worst_play_part.session.digest=1 mod.worst_play_sub.session.digest.read=1 mod.worst_play_utc=" + (t0 + 310) : m == 8 ? "mod.worst_play_ms=1500 mod.worst_play_part.bridge.autonomy=1 mod.worst_play_utc=" + (t0 + 480) : "mod.worst_play_ms=1";
            l.Add(Min("host", m, m * 60, "statecheck.done=" + m + " mod.frames=3600 mod.avg_ms=0.2 " + hostWorst));
            l.Add(Min("C2", m, m * 60, "statecheck.done=" + m + " mod.frames=3600 mod.avg_ms=0.2 " + c2Worst));
        }
        l.Add("SOAK-END reason=time_is_up_(10_minutes)");
        List<string> r = SoakReport.Build(l);
        Check(r.Contains("SOAK host mod_ms avg=0.2 first=0.2 last=0.2 worst_in_play=24537.6 (session.messages > session.messages.game, slowest message Game_soak.loot 24500 ms, at 5 min, 16:05:00Z) worst_around_loads=0"),
            "the worst frame names the part inside, the slowest message and the time: " + r.FirstOrDefault(x => x.StartsWith("SOAK host mod_ms")));
        Check(r.Count(x => x.StartsWith("SOAK stall ")) == 3 && r.Contains("SOAK stall C2 1500 ms (bridge.autonomy, at 8 min, 16:08:00Z)"),
            "every in-play stall of a second or more is listed: " + string.Join(" | ", r.Where(x => x.StartsWith("SOAK stall")).ToArray()));
        Check(r.Any(x => x.StartsWith("NOTE stalls on 2 copies within 30 s of each other (host 24538 ms at 16:05:00Z, C2 5868 ms at 16:05:10Z)")) && r.Count(x => x.StartsWith("NOTE stalls on")) == 1,
            "two copies stalled within 30 s: a note says the machine is the likelier cause: " + string.Join(" | ", r.Where(x => x.StartsWith("NOTE")).ToArray()));
        Check(r.Any(x => x.StartsWith("FLAG host: worst in-play mod frame above 100 ms: 24538 ms (session.messages > session.messages.game")), "the flag stays (a note is not a pass)");
        // An older progress file (no wall clock, no sub part): listed as before, nothing compared.
        List<string> old = SoakReport.Build(l.Select(x => System.Text.RegularExpressions.Regex.Replace(x, @" mod\.(worst_play_utc|worst_play_sub\.[^ =]+|msg_slowest[^ =]*)=[0-9.]+", "")).ToList());
        Check(old.Count(x => x.StartsWith("SOAK stall ")) == 3 && !old.Any(x => x.StartsWith("NOTE stalls on")) && old.Contains("SOAK stall host 24538 ms (session.messages, at 5 min)"),
            "an older file's stalls are listed without times and not compared: " + string.Join(" | ", old.Where(x => x.StartsWith("SOAK stall")).ToArray()));
    }

    // Owner 2026-12-19: a collection-sized frame (100 ms to 1 s) and the game's own save failing on the network are warnings, not red.
    static void WarnOnly()
    {
        Func<string, string, List<string>> run = (worst, exc) =>
        {
            var l = new List<string> { "SOAK-START id=soak-w pid=5 started=x plan=minutes=10" };
            for (int m = 0; m <= 10; m++)
                l.Add(Min("host", m, m * 60, "statecheck.done=" + m + " mod.frames=3600 mod.avg_ms=0.2 mod.worst_play_ms=" + (m == 5 ? worst : "20") + " mod.worst_play_part.bridge.leave=1 log.exceptions=" + (exc != null && m >= 5 ? 1 : 0)));
            if (exc != null) { l.Add("SOAK-EXC side=host " + exc); }
            l.Add("SOAK-END reason=time_is_up_(10_minutes)");
            return SoakReport.Build(l);
        };
        List<string> a = run("695.4", null);
        Check(!a.Any(x => x.StartsWith("FLAG")) && a.Any(x => x.StartsWith("WARN host: worst in-play mod frame above 100 ms: 695 ms")), "a 695 ms frame is a warning, not a flag: " + string.Join(" | ", a.Where(x => x.StartsWith("FLAG") || x.StartsWith("WARN")).ToArray()));
        List<string> b = run("1500", null);
        Check(b.Any(x => x.StartsWith("FLAG host: worst in-play mod frame above 100 ms: 1500 ms")), "a stall above one second stays red");
        string save = "exception Co-op: the game's save reported an error while it ran: System.Net.WebException: Error: ConnectFailure";
        List<string> c = run("20", save);
        Check(!c.Any(x => x.StartsWith("FLAG")) && c.Any(x => x.StartsWith("WARN host: ") && x.Contains("exception(s) in the log")), "the game's save failing on the network is a warning: " + string.Join(" | ", c.Where(x => x.StartsWith("FLAG") || x.StartsWith("WARN")).ToArray()));
        List<string> d = run("20", "exception Co-op: snapshot failed: NullReferenceException");
        Check(d.Any(x => x.StartsWith("FLAG host: ") && x.Contains("exception(s) in the log")), "any other exception stays red");
    }

    // Soak 2026-12-14: the joined copies' tables grew 473 -> 2000 and their live heap 13 MB/hour; the samples had only
    // the sum of the tables and no probe per load. The largest tables are named in each sample and the report, and the
    // soak option "loadprobe" switches the heap probe per load on on every copy.
    static void TablesAndProbe()
    {
        var l = new List<string> { "SOAK-START id=soak-t pid=5 started=x plan=minutes=30" };
        for (int m = 0; m <= 30; m++)
            l.Add(Min("C2", m, m * 60, "mod.table_entries=" + (400 + m * 50) + " mod.table.session._keyChangedAt=" + Math.Min(2000, 100 + m * 60) + " mod.table.bridge._saidOnce=" + (300 - m)
                + (m < 10 ? " mod.table.bridge._early=500" : "")));
        l.Add("SOAK-END reason=time_is_up_(30_minutes)");
        List<string> r = SoakReport.Build(l);
        Check(r.Contains("SOAK C2 tables largest session._keyChangedAt last=1900 first=100 max=1900, bridge._early last=500 first=500 max=500, bridge._saidOnce last=270 first=300 max=300"),
            "the report names the largest tables with first, last and largest readings: " + r.FirstOrDefault(x => x.Contains("tables largest")));
        string err;
        SoakPlan p = SoakPlan.Parse("soak: 60 loadprobe", null, out err);
        Check(p != null && p.LoadProbe && p.Describe().Contains("loadprobe") && !SoakPlan.Parse("soak: 60", null, out err).LoadProbe, "the soak option loadprobe is read and described (" + err + ")");
        var two = SoakGenerator.Preamble(2, true).Select(x => x.Line).ToList();
        var four = SoakGenerator.Preamble(4, true).Select(x => x.Line).ToList();
        Check(two.Take(2).SequenceEqual(new[] { "H feature loadprobe on", "C feature loadprobe on" }) && four.Take(2).SequenceEqual(new[] { "H feature loadprobe on", "C* feature loadprobe on" })
            && SoakGenerator.Preamble(2, false).Select(x => x.Line).SequenceEqual(SoakGenerator.Preamble().Select(x => x.Line)), "with loadprobe the preamble switches the probe on on every copy first; without it the preamble is as before");
    }

    // #156: the heap's floor against the saw-tooth, the meter's keys, collections, tables.
    static List<string> ModSoak(int minutes, Func<int, string> host)
    {
        var l = new List<string> { "SOAK-START id=soak-m pid=5 started=x plan=minutes=" + minutes };
        for (int m = 0; m <= minutes; m++) l.Add(Min("host", m, m * 60, "statecheck.done=" + m + " " + host(m)));
        l.Add("SOAK-END reason=time_is_up_(" + minutes + "_minutes)");
        return SoakReport.Build(l);
    }

    static void ModReport()
    {
        // A collector's saw-tooth: the one reading a minute swings 300..700 MB and happens to end high; the floor stays ~300.
        List<string> saw = ModSoak(12, m => "mem.gc_mb=" + (300 + (m * 137) % 400 + (m >= 10 ? 300 : 0)) + " mem.gc_floor_mb=" + (300 + m % 3)
            + " mod.frames=3600 mod.avg_ms=0.4 mod.worst_play_ms=" + (m == 7 ? 38 : 3) + " mod.worst_play_gc=" + (m == 7 ? 1 : 0) + (m == 7 ? " mod.worst_play_part.session.digest=1" : " mod.worst_play_part.bridge.loot=1")
            + " mod.worst_load_ms=" + (m == 3 ? 610 : 0) + " mod.alloc_kb=6400 gc.count=" + (m * 4) + " net.sent_kb=" + (m * 50) + " net.recv_kb=" + (m * 5) + " rec.kb=" + (m * 100) + " log.lines=" + (m * 30) + " mod.table_entries=" + (200 + m));
        string flags = string.Join(" | ", saw.Where(l => l.StartsWith("FLAG")).ToArray());
        Check(!saw.Any(l => l.StartsWith("FLAG")), "a saw-tooth with a flat floor is not flagged (" + flags + ")");
        Check(saw.Any(l => l.StartsWith("SOAK host mem.gc_floor_mb first=300 last=30") && l.Contains("slope_per_hour=")) && saw.Any(l => l.StartsWith("SOAK host mem.gc_mb ") && l.Contains("judged on mem.gc_floor_mb") && !l.Contains("slope_per_hour")),
            "the slope is the floor's; the one-reading-a-minute line gives none: " + saw.FirstOrDefault(l => l.Contains("gc_floor")));
        Check(saw.Contains("SOAK host mod_ms avg=0.4 first=0.4 last=0.4 worst_in_play=38 (session.digest, collector ran, at 7 min) worst_around_loads=610"),
            "the mod's frame cost: average, the worst frame in play with its part and the collector's mark, the worst around loads: " + saw.FirstOrDefault(l => l.Contains(" mod_ms ")));
        Check(saw.Contains("SOAK host collections total=48 per_min first=4 last=4") && saw.Any(l => l.StartsWith("SOAK host alloc_kb per sample first=6400 last=6400"))
            && saw.Contains("SOAK host traffic sent_kb=600 recv_kb=60 recording_kb=1200 log_lines=360") && saw.Contains("SOAK host tables entries first=200 last=212 max=212"),
            "collections, heap growth, traffic and table sizes: " + string.Join(" | ", saw.Where(l => l.Contains(" collections ") || l.Contains(" alloc_kb ") || l.Contains(" traffic ") || l.Contains(" tables ")).ToArray()));

        List<string> rising = ModSoak(12, m => "mem.gc_mb=" + (300 + (m * 137) % 400) + " mem.gc_floor_mb=" + (300 + m * 10));
        Check(rising.Any(l => l.StartsWith("FLAG host: the heap's floor grew 300 -> 420 MB")), "a rising floor is flagged from ten minutes on: " + string.Join(" | ", rising.Where(l => l.StartsWith("FLAG")).ToArray()));
        List<string> shortRun = ModSoak(9, m => "mem.gc_mb=" + (300 + m * 50) + " mem.gc_floor_mb=" + (300 + m * 50));
        Check(shortRun.Any(l => l.StartsWith("SOAK host mem.gc_floor_mb first=300 last=750 max=750 too short to tell (9 min")) && !shortRun.Any(l => l.StartsWith("FLAG") && l.Contains("floor")) && !shortRun.Any(l => l.Contains("gc_floor") && l.Contains("slope_per_hour")),
            "nine minutes say 'too short to tell' instead of a slope: " + shortRun.FirstOrDefault(l => l.Contains("gc_floor")));
        // Run D: the floor swung 555..1055 MB and its last reading happened to be higher than the first. With the
        // post-collection reading the live heap is flat and nothing is flagged; a live heap that really rises is.
        List<string> swing = ModSoak(60, m => "mem.gc_mb=900 mem.gc_floor_mb=" + (m % 2 == 0 ? 550 : 1000) + " mem.live_mb=" + (550 + m % 3));
        Check(!swing.Any(l => l.StartsWith("FLAG")) && swing.Any(l => l.StartsWith("SOAK host mem.live_mb first=") && l.Contains("slope_per_hour=")) && swing.Any(l => l.StartsWith("SOAK host mem.gc_floor_mb") && l.Contains("judged on mem.live_mb")),
            "a swinging floor is not a leak when the live heap is flat: " + string.Join(" | ", swing.Where(l => l.StartsWith("FLAG") || l.Contains("mem.")).ToArray()));
        List<string> leak = ModSoak(60, m => "mem.gc_mb=900 mem.gc_floor_mb=" + (m % 2 == 0 ? 550 : 1000) + " mem.live_mb=" + (550 + m * 2));
        Check(leak.Any(l => l.StartsWith("FLAG host: the live heap (after a collection) grew 5")), "a rising live heap is flagged: " + string.Join(" | ", leak.Where(l => l.StartsWith("FLAG")).ToArray()));
        Check(Math.Abs(SoakReport.TheilSenPerHour(new List<double> { 0, 60, 120, 180, 240 }, new List<double> { 0, 1, 2, 300, 4 }) - 60) < 1e-6, "Theil-Sen ignores one wild reading (1 MB per minute = 60 per hour)");
        List<string> old = ModSoak(40, m => "mem.gc_mb=" + (300 + m * 10));
        Check(old.Any(l => l.StartsWith("SOAK host mem.gc_mb first=") && l.Contains("slope_per_hour=")) && old.Any(l => l.StartsWith("FLAG host: mem.gc_mb grew")) && !old.Any(l => l.Contains(" mod_ms ") || l.Contains(" tables ") || l.Contains(" collections ")),
            "a progress file from before the floor existed is judged as before, and has no meter lines");

        List<string> bad = ModSoak(30, m => "mod.frames=3600 mod.avg_ms=" + (m < 15 ? 1.5 : 3.5) + " mod.worst_play_ms=" + (m == 20 ? 240 : 5) + " mod.worst_play_gc=0" + (m == 20 ? " mod.worst_play_part.bridge.turns=1" : "")
            + " mod.worst_load_ms=900 gc.count=" + (m < 15 ? m * 2 : 30 + (m - 15) * 9) + " mod.table_entries=" + (m <= 10 ? 300 : 300 + (m - 10) * 40));
        Func<string, bool> flag = s => bad.Any(l => l.StartsWith("FLAG") && l.Contains(s));
        Check(flag("mod avg above 2 ms/frame (2.53 ms)"), "an average mod frame above 2 ms is flagged: " + bad.FirstOrDefault(l => l.Contains("mod avg")));
        Check(bad.Any(l => l.StartsWith("WARN") && l.Contains("worst in-play mod frame above 100 ms: 240 ms (bridge.turns, at 20 min)")), "a worst in-play frame above 100 ms is warned about (2026-12-19: not red) with its part; 900 ms around a load is not: " + string.Join(" | ", bad.Where(l => l.StartsWith("FLAG") && l.Contains("worst")).ToArray()));
        Check(flag("collections per minute at the end more than twice the start (2 -> 9)"), "collections rising to more than twice the start are flagged: " + bad.FirstOrDefault(l => l.Contains("collections per")));
        Check(flag("the mod's tables more than doubled after minute 10 (300 -> 1100 entries)"), "tables that more than double after minute 10 are flagged: " + bad.FirstOrDefault(l => l.Contains("tables more")));
    }

    static void Report()
    {
        // a clean, finished soak: no flags
        var clean = new List<string> { "SOAK-START id=soak-1 pid=5 started=x plan=minutes=60 seed=1" };
        for (int m = 0; m <= 60; m++)
        {
            clean.Add(Min("host", m, m * 60, "statecheck.done=" + (m * 6) + " statecheck.differing=0 rtt_ms=" + (20 + m % 3) + " mem.gc_mb=" + (300 + m % 5) + " frame.avg_ms=16 frame.max_ms=40 guard.trips=0 log.exceptions=0 act.walk.host.ok=" + (m * 4) + " act.walk.host.skipped=0 act.walk.host.failed=0 act.loot.client.ok=" + m + " act.loot.client.skipped=" + (m / 10) + " act.loot.client.failed=0"));
            clean.Add(Min("client", m, m * 60 + 3, "statecheck.done=" + (m * 6) + " statecheck.differing=0 rtt_ms=25 mem.gc_mb=280 frame.avg_ms=17 frame.max_ms=60 guard.trips=0 log.exceptions=0 glides.teleported=" + m));
        }
        clean.Add("SOAK-END reason=time_is_up_(60_minutes)");
        List<string> r = SoakReport.Build(clean);
        Check(r.Contains("SOAK end time is up (60 minutes)") && r.Contains("SOAK no red flags") && !r.Any(l => l.StartsWith("FLAG")), "a clean finished soak has no red flags (" + string.Join(" | ", r.Where(l => l.StartsWith("FLAG")).ToArray()) + ")");
        Check(!r.Any(x => x.Contains("SETUP-ERROR")), "a kind that was done sometimes is no set-up fault");
        var never = new List<string> { "SOAK-START id=soak-n pid=5 started=x plan=minutes=60" };
        for (int m = 0; m <= 60; m++) never.Add(Min("host", m, m * 60, "statecheck.done=" + m + " act.walk.host.ok=" + (m * 4) + " act.walk.host.skipped=0 act.walk.host.failed=0 act.loot.client.ok=0 act.loot.client.skipped=" + (m * 4) + " act.loot.client.failed=0 act.rest.ok=0 act.rest.skipped=3 act.rest.failed=0"));
        never.Add("SOAK-END reason=time_is_up_(60_minutes)");
        List<string> nr = SoakReport.Build(never);
        Check(nr.Any(x => x.StartsWith("FLAG SETUP-ERROR loot.client was skipped every time (240 steps")) && !nr.Any(x => x.Contains("SETUP-ERROR rest")) && !nr.Any(x => x.Contains("SETUP-ERROR walk")),
            "a kind skipped every time (soak 2026-12-14: loot 418 skips, 0 done) is flagged as a set-up fault; a few skips are not: " + string.Join(" | ", nr.Where(x => x.StartsWith("FLAG")).ToArray()));
        Check(r.Contains("SOAK action walk.host ok=240 skipped=0 failed=0") && r.Contains("SOAK action loot.client ok=60 skipped=6 failed=0") && r.Contains("SOAK steps ok=300 skipped=6 failed=0"), "actions per kind from the last host sample");
        Check(r.Any(l => l.StartsWith("SOAK host statechecks done=360 differing=0")) && r.Any(l => l == "SOAK host rtt_ms max=22 avg=21") && r.Any(l => l.StartsWith("SOAK client glides started=0 teleported=60")), "state checks, round trips and glide teleports per side (" + string.Join(" | ", r.Where(l => l.Contains("rtt") || l.Contains("glides")).ToArray()) + ")");
        Check(r.Any(l => l.StartsWith("SOAK host mem.gc_mb first=") && l.Contains("slope_per_hour=")) && r.Any(l => l.StartsWith("SOAK client frame_ms first=17 last=17 worst=60")), "memory and frame time trends per side");

        // a soak with trouble: counters restart (mod reload), memory grows, mismatches rise, a guard trip, exceptions, stopped early
        var bad = new List<string> { "SOAK-START id=soak-2 pid=5 started=x plan=minutes=120" };
        for (int m = 0; m <= 90; m++)
        {
            int checks = m < 45 ? m * 10 : (m - 45) * 10;           // starts again from zero at minute 45
            int differ = m < 45 ? 0 : (m - 45) * 3;
            bad.Add(Min("host", m, m * 60, "statecheck.done=" + checks + " statecheck.differing=" + differ + " mem.mono_mb=" + (400 + m * 4) + " frame.avg_ms=" + (m < 80 ? 16 : 40) + " guard.trips=" + (m > 70 ? 1 : 0) + " log.exceptions=" + (m > 60 ? 2 : 0) + " act.walk.host.ok=" + m + " act.walk.host.failed=" + m));
        }
        bad.Add("SOAK-EXC side=host exception Co-op: snapshot failed: NullReferenceException");
        bad.Add("SOAK-FAIL m=50 kind=walk.host C soak-walk 0 1 1 -> fail: no path");
        bad.Add("SOAK-END reason=client:_a_conversation_is_open");
        List<string> rb = SoakReport.Build(bad);
        Func<string, bool> flag = s => rb.Any(l => l.StartsWith("FLAG") && l.Contains(s));
        Check(flag("stopped early: client: a conversation is open"), "a soak that stopped early is flagged with the reason");
        Check(flag("mismatch rate rising"), "a rising state-check mismatch rate is flagged (" + rb.FirstOrDefault(l => l.Contains("statechecks")) + ")");
        Check(rb.Any(l => l.StartsWith("SOAK host statechecks done=" + (440 + 450) + " differing=" + 135)), "counters that started again from zero are still summed (" + rb.FirstOrDefault(l => l.Contains("statechecks")) + ")");
        Check(flag("mem.mono_mb grew"), "memory growth is flagged");
        Check(flag("guard tripped") && flag("exception(s) in the log") && flag("frames slower") && flag("many failed steps"), "a guard trip, exceptions, slower frames and many failed steps are flagged (" + string.Join(" | ", rb.Where(l => l.StartsWith("FLAG")).ToArray()) + ")");
        Check(rb.Contains("EXC side=host exception Co-op: snapshot failed: NullReferenceException"), "problem log lines are listed");
        Check(rb.Any(l => l.StartsWith("FAILED m=50 kind=walk.host")), "failed steps are listed");
        ModReport();
        StallReport();
        WarnOnly();
        TablesAndProbe();
        // frames: a load is kept out of the frame average; "slower at the end" compares like with like under lag-every
        var fr = new SoakFrames();
        for (int i = 0; i < 100; i++) fr.Add(0.01f, true);
        fr.Add(5f, false); fr.Add(3f, false); fr.Add(0f, true);
        var fs = new Dictionary<string, double>(); fr.TakeInto(fs);
        Check(fs["frame.avg_ms"] == 10 && fs["frame.count"] == 100 && fs["frame.max_ms"] == 10 && fs["frame.loading_s"] == 8, "frames outside a game (a loading screen) are counted apart, not as slow frames (" + fs["frame.avg_ms"] + " ms, " + fs["frame.loading_s"] + " s)");
        Func<Func<int, string>, Func<int, int>, List<string>> lagSoak = (lag, ms) =>
        {
            var l = new List<string> { "SOAK-START id=soak-3 pid=5 started=x plan=minutes=12" };
            for (int m = 0; m <= 12; m++) l.Add(Min("host", m, m * 60, "statecheck.done=" + (m * 6) + " frame.avg_ms=" + ms(m) + " frame.max_ms=120 frame.loading_s=" + (m == 5 ? 20 : 0) + " " + lag(m)));
            l.Add("SOAK-END reason=time_is_up_(12_minutes)");
            return SoakReport.Build(l);
        };
        // the run seen in the game: four profiles of three minutes, 11 ms at the start, 99 ms under 300/100/10 at the end
        List<string> rl = lagSoak(m => "lag.latency_ms=" + new[] { 0, 80, 150, 300 }[Math.Min(3, m / 3)] + " lag.loss_pct=" + new[] { 0, 1, 5, 10 }[Math.Min(3, m / 3)], m => m < 9 ? 11 : 99);
        Check(!rl.Any(l => l.StartsWith("FLAG") && l.Contains("frames slower")) && rl.Any(l => l.StartsWith("NOTE host: frames 11 -> 99 ms, not flagged: simulated network 0 ms/0 % at the start, 300 ms/10 % at the end")),
            "slower frames under another simulated network than at the start are a note, not a red flag (" + string.Join(" | ", rl.Where(l => l.Contains("frames") || l.Contains("frame_ms")).ToArray()) + ")");
        Check(rl.Any(l => l == "SOAK host frame_ms under 300 ms/10 % first=99 last=99 samples=4") && rl.Any(l => l.StartsWith("SOAK host loading_s=20 ")), "the report gives the frame times under the last simulated network alone, and the seconds spent loading");
        // the same network all the way and frames slower: still flagged, as without lag
        List<string> rs = lagSoak(m => "lag.latency_ms=80 lag.loss_pct=1", m => m < 9 ? 11 : 99);
        Check(rs.Any(l => l.StartsWith("FLAG host: frames slower at the end (11 -> 99 ms)")), "slower frames under one unchanged simulated network are still flagged (" + string.Join(" | ", rs.Where(l => l.StartsWith("FLAG")).ToArray()) + ")");
        // profiles that come round again: slower within the last profile's own samples is flagged
        var cyc = new List<string> { "SOAK-START id=soak-4 pid=5 started=x plan=minutes=80" };
        for (int m = 0; m <= 80; m++) cyc.Add(Min("host", m, m * 60, "frame.avg_ms=" + (m < 60 ? 12 : 90) + " frame.max_ms=100 lag.latency_ms=" + (m / 10 % 2 == 0 ? 300 : 0) + " lag.loss_pct=0"));
        cyc.Add("SOAK-END reason=time_is_up_(80_minutes)");
        List<string> rc = SoakReport.Build(cyc);
        Check(rc.Any(l => l == "FLAG host: frames slower at the end under the same simulated network 300 ms/0 % (12 -> 90 ms)"), "with profiles that come round again, a slowdown within the last profile's own samples is flagged (" + string.Join(" | ", rc.Where(l => l.StartsWith("FLAG") || l.StartsWith("NOTE")).ToArray()) + ")");
        Check(SoakStats.IsBenign("C loot-chest 0 -> skip: no container with anything in it within 40 m of X") && SoakStats.IsBenign("H foo -> skip: whatever") && !SoakStats.IsBenign("H foo -> fail: whatever"), "a step the action itself skipped counts as skipped in a soak, not failed");
        Check(SoakFiles.Decode(SoakFiles.Encode(new Dictionary<string, double> { { "a b", 1.5 }, { "c", -2 } })).SequenceEqual(new Dictionary<string, double> { { "a_b", 1.5 }, { "c", -2 } }), "samples survive encoding");
    }

    static void Recovery()
    {
        string folder = TestTemp.New("soakrec");
        Directory.CreateDirectory(folder);
        string old = SoakFiles.ProgressFile(folder, "soak-old"), fresh = SoakFiles.ProgressFile(folder, "soak-fresh"), ended = SoakFiles.ProgressFile(folder, "soak-ended");
        File.WriteAllLines(old, new[] { "SOAK-START id=soak-old pid=9 started=x plan=minutes=480", Min("host", 0, 0, "statecheck.done=0"), Min("host", 1, 60, "statecheck.done=6") });
        File.WriteAllLines(fresh, new[] { "SOAK-START id=soak-fresh pid=9 started=x plan=minutes=480" });
        File.WriteAllLines(ended, new[] { "SOAK-START id=soak-ended pid=9 started=x plan=minutes=480", "SOAK-END reason=time_is_up" });
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddMinutes(-30)); File.SetLastWriteTimeUtc(ended, DateTime.UtcNow.AddMinutes(-30));
        List<string> done = SoakFiles.RecoverAll(folder, 10, null);
        string[] res = File.Exists(SoakFiles.ResultFile(folder, "soak-old")) ? File.ReadAllLines(SoakFiles.ResultFile(folder, "soak-old")) : new string[0];
        Check(done.SequenceEqual(new[] { "soak-old" }) && res.Length > 0 && res[0].StartsWith("run soak-old stopped early: no clean end") && res.Any(l => l.StartsWith("FLAG stopped early")) && res.Any(l => l == "SOAK end no clean end: the game stopped, crashed or was closed during the soak; recovered from the progress file at the next start [recovered]"),
            "a soak whose progress went quiet without an end gets a result at the next start (" + (res.Length > 0 ? res[0] : "none") + ")");
        Check(!File.Exists(SoakFiles.ResultFile(folder, "soak-fresh")) && !File.Exists(SoakFiles.ResultFile(folder, "soak-ended")), "a soak still writing, or one that ended, is left alone");
        Check(SoakFiles.RecoverAll(folder, 10, null).Count == 0, "and a recovered one is not recovered twice");
    }

    static void Saves()
    {
        Check(SoakSaves.Allowed("Coop soak Oleg", null) && SoakSaves.Allowed("Coop sync", null) && SoakSaves.Allowed(null, "/s/Manual_12_Coop_soak_1.zks") && SoakSaves.Allowed("x", "/s/Coop_sync_3.zks"),
            "saves named 'Coop soak...' and the mod's co-op saves are allowed");
        Check(!SoakSaves.Allowed("My real game", "/s/Manual_3_My_real_game.zks") && !SoakSaves.Allowed(null, null) && !SoakSaves.Allowed("Quicksave", "/Coop_sync/Quick_1.zks"), "anything else is not (a folder named like it does not count)");
        Check(SoakSaves.IsSoakSave(null, "Manual_1_Coop_soak.zks") && !SoakSaves.IsSoakSave("Coop sync", "Coop_sync.zks"), "a soak save is told apart from a co-op save");
    }

    class NullNet : ITransport
    {
        public int ConnectionCount { get { return 1; } }
        public readonly List<byte[]> Out = new List<byte[]>();
        public void Poll() { }
        public bool TryDequeue(out NetEvent e) { e = null; return false; }
        public void Send(int connId, byte[] payload) { Out.Add(payload); }
        public void Disconnect(int connId) { }
        public void Dispose() { }
    }

    static void LagProfile()
    {
        double now = 0;
        var inner = new NullNet();
        var lag = new LagTransport(inner, 0.05, 0, 0, () => now, 1);
        lag.Send(1, new byte[] { 1 }); now = 0.06; lag.Poll();
        Check(inner.Out.Count == 1, "before: 50 ms");
        lag.SetProfile(0.5, 0.9, 0.2);
        Check(lag.LatencySeconds == 0.5 && lag.JitterSeconds == 0.5 && lag.LossFraction == 0.2 && lag.RetransmitSeconds == 1.0 && lag.Describe().StartsWith("500 ms +/- 500 ms one way, 20%"), "a new profile applies its limits as the constructor does (" + lag.Describe() + ")");
        lag.SetProfile(0.3, 0, 0);
        lag.Send(1, new byte[] { 2 }); now = 0.2; lag.Poll();
        bool held = inner.Out.Count == 1;
        now = 0.37; lag.Poll();
        Check(held && inner.Out.Count == 2, "messages sent after the change get the new delay");
    }

    static void Drop()
    {
        const int port = 12680;
        var hg = new FakeGame("soak-drop-h"); var cg = new FakeGame("soak-drop-c");
        var host = new Session(hg); host.AutoSendSaves = false; host.StartHost(port, "Hosty");
        var c = new Session(cg);
        c.Join("127.0.0.1", port, "Cleo");
        Action<double> fast = s => { for (double t = 0; t < s; t += 0.25) { host.Update(0.25f); c.Update(0.25f); TW.Nap(6); } };
        for (int i = 0; i < 80 && !c.Welcomed; i++) fast(0.25);
        Check(c.Welcomed && host.PlayerCount == 2, "joined");
        Check(!new Session(new FakeGame("soak-off")).DropConnectionForTest(), "an offline session has nothing to drop");
        Check(c.DropConnectionForTest(), "the client closes its connection without a goodbye");
        fast(1.5);
        Check(c.Rejoining || (c.Welcomed && c.RejoinAttempts >= 1), "the client counts the host as lost and reconnects by itself (rejoining " + c.Rejoining + ", " + c.LeaveNotice + ")");
        for (int i = 0; i < 120 && !(c.Welcomed && host.PlayerCount == 2); i++) fast(0.25);
        Check(c.Welcomed && c.RejoinAttempts >= 1 && host.PlayerCount == 2, "and is back in the session (" + c.RejoinAttempts + " attempt(s), host sees " + host.PlayerCount + " players)");
        Check(host.DropConnectionForTest(), "the host can drop its players too");
        fast(1.5);
        Check(host.PlayerCount == 1, "and then has none left");
        host.Stop(); c.Stop();
    }

    /// <summary>A short soak of the bot itself on two fake games: hosting, random steps, lag changes, a forced disconnect, samples, the result.</summary>
    static void BotSoak()
    {
        string folder = TestTemp.New("soakbot");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(auto);
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "601");
        int savedPort = TestBot.Port; float savedSample = TestBot.SoakSampleSeconds, savedSettle = TestBot.SoakLoadSettleSeconds;
        TestBot.Port = 12681; TestBot.SoakSampleSeconds = 10; TestBot.SoakLoadSettleSeconds = 1;
        var g1 = new FakeGame("soak-1"); var g2 = new FakeGame("soak-2");
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 601);
        var b2 = new TestBot(folder, null, s2, g2, 602);
        int lagSeen1 = 0, lagSeen2 = 0;   // ticks during which each session ran over the simulated network
        int packetLoss = 0;   // #329 item 8: ticks with per-packet loss (none without "packets")
        Func<string> resultOf = () => Directory.GetFiles(auto, "result-soak-*.txt").FirstOrDefault();
        Action<double, Func<bool>> runUntil = (seconds, stop) =>
        {
            for (double t = 0; t < seconds && !stop(); t += 0.25)
            {
                s1.Update(0.25f); s2.Update(0.25f); b1.Tick(0.25f); b2.Tick(0.25f); TW.Nap(4);
                if (s1.Net is LagTransport) { lagSeen1++; if (((LagTransport)s1.Net).PacketBytes != 0) packetLoss++; }
                if (s2.Net is LagTransport) lagSeen2++;
            }
        };
        try
        {
            // (a) a 2.5-minute soak with lag changes every minute and a forced disconnect after two
            // (the simulated network keeps real time while these sessions run 60 times faster: keep its delays tiny)
            File.WriteAllText(Path.Combine(auto, "run.txt"), "soak: 3 seed 5 lag-every 1 profiles 0/0/0,4/1/0 disconnect-every 2 handoff=0 save=0 rest=0 rejoin=0\nH pause\nH unpause\nH fightnow\nH nothing\n");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Func<bool> bothDone = () => Directory.GetFiles(auto, "done-soak-*-601.txt").Length > 0 && Directory.GetFiles(auto, "done-soak-*-602.txt").Length > 0;
            runUntil(600, bothDone);
            Console.WriteLine("(soak (a) took " + watch.Elapsed.TotalSeconds.ToString("0") + " s)");
            string minuteLine = g1.Logs.Concat(g2.Logs).LastOrDefault(l => l.Contains("SOAK minute ")) ?? "(no SOAK minute line)";
            Check(minuteLine.Contains(", tables ") && minuteLine.Contains("largest of the session's: ") && !minuteLine.Contains("largest of the session's: none"),
                "the minute line counts the mod's tables and names the session's largest (soak 2026-12-14: 473 -> 2000 entries, no name to go on) (" + minuteLine + ")");
            string file = resultOf();
            string[] r = file != null ? File.ReadAllLines(file) : new string[0];
            string id = file != null ? Path.GetFileNameWithoutExtension(file).Substring(7) : "?";
            string[] prog = File.Exists(SoakFiles.ProgressFile(auto, id)) ? File.ReadAllLines(SoakFiles.ProgressFile(auto, id)) : new string[0];
            Check(r.Length > 0 && r[0].StartsWith("run soak-") && r[0].Contains("finished:") && r.Contains("SOAK end time is up (3 minutes)"), "a soak runs for its minutes and ends with a result (" + (r.Length > 0 ? r[0] : "no result; " + b1.Status + " / " + b2.Status) + ")");
            // #159: the run line and the soak section count the same steps the same way, also for a harmless "fail:" answer
            string stepsLine = r.FirstOrDefault(l => l.StartsWith("SOAK steps ok=")) ?? "(no SOAK steps line)";
            var runCounts = System.Text.RegularExpressions.Regex.Match(r.Length > 0 ? r[0] : "", @": (\d+) passed, (\d+) failed(?:, (\d+) skipped)?$");
            string asSoak = runCounts.Success ? "SOAK steps ok=" + runCounts.Groups[1].Value + " skipped=" + (runCounts.Groups[3].Success ? runCounts.Groups[3].Value : "0") + " failed=" + runCounts.Groups[2].Value : "(run line not read)";
            string doneLine = Directory.GetFiles(auto, "done-soak-*-601.txt").Select(f => File.ReadAllText(f)).FirstOrDefault() ?? "";
            Check(g1.BotDid.Contains("fightnow") && asSoak == stepsLine && runCounts.Success && runCounts.Groups[3].Success && int.Parse(runCounts.Groups[3].Value) >= 2,
                "a soak's run line counts harmless answers ('fail: the party is in combat', 'skip: ...') as skipped, the same as its soak section (" + (r.Length > 0 ? r[0] : "no result") + " | " + stepsLine + ")");
            Check(doneLine == (r.Length > 0 ? r[0] : "?") && !r.Any(l => l.StartsWith("FAILED") && l.Contains("the party is in combat")), "the done file carries the same line, and the harmless answer is not listed as a failure");
            Check(g1.BotDid.Take(2).SequenceEqual(new[] { "soak-load", "soak-safe" }) && g1.BotDid.Contains("soak-begin") && g2.BotDid.Contains("soak-begin") && g1.BotDid.Contains("pause") && g1.BotDid.Contains("soak-end") && g2.BotDid.Contains("soak-end"),
                "the host loads and checks the save first, the lines after the soak line run, both copies begin and end (" + string.Join(",", g1.BotDid.Take(6).ToArray()) + " ... " + string.Join(",", g1.BotDid.Skip(Math.Max(0, g1.BotDid.Count - 3)).ToArray()) + " / client ... " + string.Join(",", g2.BotDid.Skip(Math.Max(0, g2.BotDid.Count - 3)).ToArray()) + "; " + b1.Status + " / " + b2.Status + ")");
            Check(g2.BotDid.Any(x => x.StartsWith("soak-walk 0 ")) && g1.BotDid.Any(x => x.StartsWith("soak-walk 1 ") || x.StartsWith("soak-walk 2 ")) && !g2.BotDid.Any(x => x.StartsWith("soak-walk 1") || x.StartsWith("soak-walk 2")), "random walks run on the copy that owns each character");
            Check(prog.Count(l => l.StartsWith("SOAK-MIN side=host")) >= 10 && prog.Count(l => l.StartsWith("SOAK-MIN side=client")) >= 8, "both copies send a sample every interval (" + prog.Count(l => l.StartsWith("SOAK-MIN side=host")) + " host, " + prog.Count(l => l.StartsWith("SOAK-MIN side=client")) + " client)");
            Check(prog.Any(l => l.StartsWith("SOAK-NOTE") && l.Contains("chaos.lag soak-lag 4 1 0")) && prog.Any(l => l.StartsWith("SOAK-NOTE") && l.Contains("chaos.drop soak-drop")), "lag changes and the forced disconnect are noted");
            Check(r.Any(l => l.StartsWith("SOAK action chaos.lag ok=") && !l.Contains("ok=0 ")) && r.Any(l => l.StartsWith("SOAK action chaos.drop ok=") && !l.Contains("ok=0 ") && l.EndsWith("failed=0")) && r.Any(l => l.StartsWith("SOAK action walk.client ok=")), "lag changes worked on both copies, the client came back after the drop, actions are counted per kind (" + string.Join(" | ", r.Where(l => l.StartsWith("SOAK action")).ToArray()) + ")");
            Check(lagSeen1 > 0 && lagSeen2 > 0, "the soak put a simulated network under both sessions while it ran (" + lagSeen1 + " / " + lagSeen2 + " ticks)");
            Check(packetLoss == 0, "#329 item 8: without 'packets' the soak's network loses whole messages (comparable with earlier runs)");
            Check(r.Any(l => l.StartsWith("SOAK host rtt_ms")) && r.Any(l => l.StartsWith("SOAK client mem.gc_mb first=")) && r.Any(l => l.StartsWith("SOAK host frame_ms")) && r.Any(l => l.StartsWith("METRICS run host")), "the result has round trips, memory, frames and the usual metrics");
            Check(r.Any(l => l.StartsWith("SOAK host mem.gc_floor_mb first=")) && r.Any(l => l.StartsWith("SOAK host mod_ms avg=")) && r.Any(l => l.StartsWith("SOAK client mod_ms avg=")) && r.Any(l => l.StartsWith("SOAK host collections total="))
                && r.Any(l => l.StartsWith("SOAK host traffic sent_kb=") && !l.Contains("sent_kb=0 ")) && r.Any(l => l.StartsWith("SOAK host tables entries first=")),
                "#156: a soak's result has the heap floor, the meter's keys, collections, traffic and table sizes from both copies: " + string.Join(" | ", r.Where(l => l.Contains("gc_floor") || l.Contains(" mod_ms ") || l.Contains(" collections ") || l.Contains(" traffic ") || l.Contains(" tables ")).ToArray()));
            Check(r.Count(l => l.StartsWith("FLAG")) == 0, "no red flags on fake games, not even many failed steps (" + string.Join(" | ", r.Where(l => l.StartsWith("FLAG")).ToArray()) + ")");
            Check(s1.WrapTransport == null && s2.WrapTransport == null, "the session's network wrapper is put back afterwards");

            Console.WriteLine("(soak bot (b) at " + watch.Elapsed.TotalSeconds.ToString("0") + " s)");
            // (b) a conversation opening on the client stops the soak cleanly, with the reason
            var clientGame = s1.Mode == SessionMode.Client ? g1 : g2;
            foreach (string f in Directory.GetFiles(auto, "result-soak-*.txt")) File.Delete(f);
            File.WriteAllText(Path.Combine(auto, "run.txt"), "soak: 30 seed 9\n");
            File.SetLastWriteTimeUtc(Path.Combine(auto, "run.txt"), DateTime.UtcNow.AddSeconds(5));
            runUntil(120, () => g1.BotDid.Count(x => x == "soak-begin") >= 2 && g2.BotDid.Count(x => x == "soak-begin") >= 2);
            clientGame.Counters["soak.dialog"] = 1;
            runUntil(120, () => Directory.GetFiles(auto, "done-soak-*-601.txt").Length > 1 && Directory.GetFiles(auto, "done-soak-*-602.txt").Length > 1);
            clientGame.Counters["soak.dialog"] = 0;
            string[] rs = resultOf() != null ? File.ReadAllLines(resultOf()) : new string[0];
            Check(rs.Length > 0 && rs[0].Contains("stopped early") && rs.Any(l => l == "FLAG stopped early: client: a conversation is open (the soak does not choose answers)"), "a conversation on the client stops the soak and says why (" + (rs.Length > 0 ? rs[0] : "no result; " + b1.Status + " / " + b2.Status) + ")");

            Console.WriteLine("(soak bot (b2) at " + watch.Elapsed.TotalSeconds.ToString("0") + " s)");
            // (b2) a soak with lag changes started while both copies are still in a session made before it (as the
            // copies are between runs in the game): both leave and come back over the simulated network, so the
            // first soak-lag works on both (seen in the game: every soak-lag failed until the first rejoin)
            foreach (string f in Directory.GetFiles(auto, "result-soak-*.txt")) File.Delete(f);
            s1.Stop(); s2.Stop();
            runUntil(5, () => false);
            File.WriteAllText(Path.Combine(auto, "run.txt"), "prelag\nH pause\nH unpause\n");
            runUntil(150, () => File.Exists(Path.Combine(auto, "done-prelag-601.txt")) && File.Exists(Path.Combine(auto, "done-prelag-602.txt")));
            bool plainBefore = s1.Mode != SessionMode.Offline && s2.Mode != SessionMode.Offline && !(s1.Net is LagTransport) && !(s2.Net is LagTransport);
            int donesBefore = Directory.GetFiles(auto, "done-soak-*-601.txt").Length;
            File.WriteAllText(Path.Combine(auto, "run.txt"), "soak: 1 seed 4 lag-every 1 profiles 4/1/0 handoff=0 save=0 rest=0 rejoin=0\n");
            File.SetLastWriteTimeUtc(Path.Combine(auto, "run.txt"), DateTime.UtcNow.AddSeconds(7));
            runUntil(400, () => Directory.GetFiles(auto, "done-soak-*-601.txt").Length > donesBefore && Directory.GetFiles(auto, "done-soak-*-602.txt").Length > donesBefore);
            string[] rl = resultOf() != null ? File.ReadAllLines(resultOf()) : new string[0];
            string lagLine = rl.FirstOrDefault(l => l.StartsWith("SOAK action chaos.lag ")) ?? "(no chaos.lag line)";
            Check(plainBefore, "before the soak both copies are in a session without a simulated network");
            Check(rl.Length > 0 && rl[0].Contains("finished:") && lagLine.Contains("ok=3 ") && lagLine.EndsWith("failed=0"), "a soak started inside an older session restarts it: the first soak-lag works on both copies and the check after it passes (" + (rl.Length > 0 ? rl[0] : "no result; " + b1.Status + " / " + b2.Status) + " | " + lagLine + ")");
            Check(g1.Logs.Concat(g2.Logs).Count(l => l.Contains("has no simulated network; hosting again") || l.Contains("has no simulated network; joining again")) == 2, "both copies say that they leave the older session for the soak");
            Check(!rl.Any(l => l.StartsWith("FAILED") && l.Contains("no simulated network")), "no soak-lag fails for want of a simulated network");

            Console.WriteLine("(soak bot (b3) at " + watch.Elapsed.TotalSeconds.ToString("0") + " s)");
            // (b3) cycles: a scenario file runs in the soak twice; a "skip:" answer skips the rest of that run of it only,
            // its "always" line still runs, and its steps count under cycle.<name>
            foreach (string f in Directory.GetFiles(auto, "result-soak-*.txt")) File.Delete(f);
            Directory.CreateDirectory(Path.Combine(auto, "scenarios"));
            File.WriteAllText(Path.Combine(auto, "scenarios", "soakcyc.txt"), "# a cycle for the soak test\nH cyc-a\nC cyc-b\nH nothing\nH cyc-after-skip\nalways H cyc-always\n");
            int donesB3 = Directory.GetFiles(auto, "done-soak-*-601.txt").Length;
            int cycA = g1.BotDid.Count(x => x == "cyc-a");
            File.WriteAllText(Path.Combine(auto, "run.txt"), "soak: 2.5 seed 3 cycle soakcyc cycle-every 1 check-every 1 handoff=0 save=0 rest=0 rejoin=0\n");
            File.SetLastWriteTimeUtc(Path.Combine(auto, "run.txt"), DateTime.UtcNow.AddSeconds(9));
            runUntil(500, () => Directory.GetFiles(auto, "done-soak-*-601.txt").Length > donesB3 && Directory.GetFiles(auto, "done-soak-*-602.txt").Length > donesB3);
            string[] rc = resultOf() != null ? File.ReadAllLines(resultOf()) : new string[0];
            int ranA = g1.BotDid.Count(x => x == "cyc-a") - cycA;
            string cycLine = rc.FirstOrDefault(l => l.StartsWith("SOAK action cycle.soakcyc ")) ?? "(no cycle line)";
            Check(rc.Length > 0 && rc[0].Contains("finished:") && ranA >= 2 && g2.BotDid.Count(x => x == "cyc-b") >= 2, "a cycle scenario runs again and again in a soak, on both copies (" + ranA + " times; " + (rc.Length > 0 ? rc[0] : "no result; " + b1.Status + " / " + b2.Status) + ")");
            Check(!g1.BotDid.Contains("cyc-after-skip") && g1.BotDid.Count(x => x == "cyc-always") - 0 >= ranA, "a skip skips the rest of that run of the cycle only, and its always line runs every time");
            Check(cycLine.Contains("skipped=") && !cycLine.Contains("ok=0 ") && cycLine.EndsWith("failed=0"), "the cycle's steps are counted under its name (" + cycLine + ")");
            Directory.Delete(Path.Combine(auto, "scenarios"), true);

            Console.WriteLine("(soak bot (b4) at " + watch.Elapsed.TotalSeconds.ToString("0") + " s)");
            // (b4) random play: a fuzz scenario runs with the generator's picks filled in, on the copy it names
            foreach (string f in Directory.GetFiles(auto, "result-soak-*.txt")) File.Delete(f);
            Directory.CreateDirectory(Path.Combine(auto, "scenarios"));
            File.WriteAllText(Path.Combine(auto, "scenarios", "fuzz-talk.txt"), "# a stand-in for the soak test\n$who fz-talk $unit $a1\nH fz-host $a2\n");
            int donesB4 = Directory.GetFiles(auto, "done-soak-*-601.txt").Length;
            int fzBefore = g1.BotDid.Count(x => x.StartsWith("fz-")) + g2.BotDid.Count(x => x.StartsWith("fz-"));
            File.WriteAllText(Path.Combine(auto, "run.txt"), "soak: 2 seed 8 fuzz talk=40 fight=0 travel=0 levelup=0 kingdom=0 handoff=0 save=0 rest=0 rejoin=0\n");
            File.SetLastWriteTimeUtc(Path.Combine(auto, "run.txt"), DateTime.UtcNow.AddSeconds(11));
            runUntil(500, () => Directory.GetFiles(auto, "done-soak-*-601.txt").Length > donesB4 && Directory.GetFiles(auto, "done-soak-*-602.txt").Length > donesB4);
            var fz = g1.BotDid.Concat(g2.BotDid).Where(x => x.StartsWith("fz-")).Skip(0).ToList();
            string[] rf = resultOf() != null ? File.ReadAllLines(resultOf()) : new string[0];
            string fid = resultOf() != null ? Path.GetFileNameWithoutExtension(resultOf()).Substring(7) : "?";
            string[] pf = File.Exists(SoakFiles.ProgressFile(auto, fid)) ? File.ReadAllLines(SoakFiles.ProgressFile(auto, fid)) : new string[0];
            Check(rf.Length > 0 && rf[0].Contains("finished:") && fz.Count - fzBefore >= 2 && fz.All(x => !x.Contains("$")) && g1.BotDid.Concat(g2.BotDid).Any(x => System.Text.RegularExpressions.Regex.IsMatch(x, @"^fz-host [0-3]$")),
                "fuzz: a random-play scenario runs in the soak with its picks filled in (" + string.Join(", ", fz.Take(4).ToArray()) + "; " + (rf.Length > 0 ? rf[0] : "no result") + ")");
            Check(g2.BotDid.Where(x => x.StartsWith("fz-talk")).All(x => x.StartsWith("fz-talk 0 ")) && g1.BotDid.Where(x => x.StartsWith("fz-talk")).All(x => !x.StartsWith("fz-talk 0 ")),
                "fuzz: the copy named by the picks acts, with its own character");
            Check(pf.Any(l => l.StartsWith("SOAK-NOTE") && l.Contains(" fuzz fuzz-talk who=")) && rf.Any(l => l.StartsWith("SOAK action cycle.fuzz-talk ")), "fuzz: each random-play step is noted with its picks and counted under its name");
            Directory.Delete(Path.Combine(auto, "scenarios"), true);

            Console.WriteLine("(soak bot (c) at " + watch.Elapsed.TotalSeconds.ToString("0") + " s)");
            // (c) a soak line that cannot be read is refused without starting anything
            foreach (string f in Directory.GetFiles(auto, "result-soak-*.txt")) File.Delete(f);
            s1.Stop(); s2.Stop();
            int did = g1.BotDid.Count + g2.BotDid.Count;
            File.WriteAllText(Path.Combine(auto, "run.txt"), "soak: 10 colour red\n");
            File.SetLastWriteTimeUtc(Path.Combine(auto, "run.txt"), DateTime.UtcNow.AddSeconds(10));
            runUntil(20, () => resultOf() != null);
            string[] rr = resultOf() != null ? File.ReadAllLines(resultOf()) : new string[0];
            Check(rr.Length > 0 && rr[0].Contains("refused: soak line not understood") && g1.BotDid.Count + g2.BotDid.Count == did && s1.Mode == SessionMode.Offline && s2.Mode == SessionMode.Offline, "a bad soak line is refused and nothing runs (" + (rr.Length > 0 ? rr[0] : "no result") + ")");

            Console.WriteLine("(soak bot (d) at " + watch.Elapsed.TotalSeconds.ToString("0") + " s)");
            // (d) a stale soak line (older than 30 minutes) is not started
            foreach (string f in Directory.GetFiles(auto, "result-soak-*.txt")) File.Delete(f);
            File.WriteAllText(Path.Combine(auto, "run.txt"), "soak: 10\n");
            File.SetLastWriteTimeUtc(Path.Combine(auto, "run.txt"), DateTime.UtcNow.AddMinutes(-31));
            runUntil(10, () => false);
            Check(resultOf() == null && s1.Mode == SessionMode.Offline && Directory.GetFiles(auto, "done-soak-*-60?.txt").Any(f => File.ReadAllText(f).Contains("older than")), "a soak line older than 30 minutes is skipped, as scenarios are");

            Console.WriteLine("(soak bot (e) at " + watch.Elapsed.TotalSeconds.ToString("0") + " s)");
            // (e) without enable.txt nothing starts
            File.Delete(Path.Combine(auto, "enable.txt"));
            File.WriteAllText(Path.Combine(auto, "run.txt"), "soak: 10 seed 2\n");
            runUntil(10, () => false);
            Check(resultOf() == null && s1.Mode == SessionMode.Offline && !b1.Enabled, "without enable.txt a soak line does nothing");
        }
        finally
        {
            s1.Stop(); s2.Stop();
            TestBot.Port = savedPort; TestBot.SoakSampleSeconds = savedSample; TestBot.SoakLoadSettleSeconds = savedSettle;
        }
    }
}
