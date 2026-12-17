using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "obstacleguard" (switch "obstacleguard"): the game's TryConnectUnits is skipped only for a unit a load already took down.</summary>
static class ObstacleguardTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[obstacleguard] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Classify(); Skip(); GameModel(); Guard(); Report(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "OBSTACLEGUARD PASSED" : "OBSTACLEGUARD: " + failed + " FAILED");
        return failed;
    }

    static readonly Obstacleguard.Side[] All = (Obstacleguard.Side[])Enum.GetValues(typeof(Obstacleguard.Side));

    static void Classify()
    {
        Check(Obstacleguard.Classify(false, true, true, true) == Obstacleguard.Side.NoAgent, "no agent first (the game's own null test comes first)");
        Check(Obstacleguard.Classify(true, false, true, true) == Obstacleguard.Side.NoView, "an agent without its view");
        Check(Obstacleguard.Classify(true, true, false, true) == Obstacleguard.Side.NoData, "a view whose data a load disposed");
        Check(Obstacleguard.Classify(true, true, true, false) == Obstacleguard.Side.NoDescriptor, "data without a descriptor");
        Check(Obstacleguard.Classify(true, true, true, true) == Obstacleguard.Side.Whole, "everything there: a unit in play");
    }

    static void Skip()
    {
        var W = Obstacleguard.Side.Whole;
        Check(!Obstacleguard.Skip(W, W), "two units in play: never skipped (the game groups them as before)");
        Check(Obstacleguard.Skip(Obstacleguard.Side.NoData, W) && Obstacleguard.Skip(W, Obstacleguard.Side.NoData), "a unit without data on either side: skipped (the soak's throw at IL_0051 and its twin at IL_006d)");
        Check(Obstacleguard.Skip(Obstacleguard.Side.NoDescriptor, W) && Obstacleguard.Skip(W, Obstacleguard.Side.NoDescriptor), "a unit without a descriptor on either side: skipped");
        Check(!Obstacleguard.Skip(Obstacleguard.Side.NoAgent, W) && !Obstacleguard.Skip(W, Obstacleguard.Side.NoView) && !Obstacleguard.Skip(Obstacleguard.Side.NoAgent, Obstacleguard.Side.NoView),
            "no agent or no view: left to the game, which returns there by itself");
    }

    // The game's TryConnectUnits (2.1.7b IL) on the same sides: "returns" before the faction read, "throws" at it, or
    // "groups" (reaches the distance test). The guard must skip exactly the calls that throw.
    static string Game(Obstacleguard.Side a, Obstacleguard.Side b)
    {
        if (a == Obstacleguard.Side.NoAgent || b == Obstacleguard.Side.NoAgent) return "returns";   // o1 == null || o2 == null
        if (a == Obstacleguard.Side.NoView || b == Obstacleguard.Side.NoView) return "returns";     // GroupingForbidden: Unit == null
        if (Obstacleguard.Torn(a)) return "throws";   // IL_0051: o1.Unit.EntityData.Descriptor
        if (Obstacleguard.Torn(b)) return "throws";   // IL_006d: o2's
        return "groups";
    }

    static void GameModel()
    {
        int pairs = 0, wrong = 0;
        foreach (var a in All) foreach (var b in All)
        {
            pairs++;
            string game = Game(a, b);
            bool skip = Obstacleguard.Skip(a, b);
            if (game == "throws" && !skip) { wrong++; Check(false, "the game throws but the guard lets it run: " + a + ", " + b); }
            if (game == "groups" && skip) { wrong++; Check(false, "the guard skips a call that would group two units: " + a + ", " + b); }
        }
        Check(wrong == 0 && pairs == 25, "over all " + pairs + " pairs of sides every call the game would throw on is skipped, and a call that would group units never is (a skipped call that the game returns from anyway changes nothing)");
    }

    static void Guard()
    {
        var g = new Obstacleguard.Guard();
        string line;
        Check(!g.Note(Obstacleguard.Side.Whole, Obstacleguard.Side.Whole, out line) && line == null && g.Calls == 1 && g.Skipped == 0, "a call between units in play: counted as a call, not skipped, nothing said");
        Check(g.Note(Obstacleguard.Side.NoData, Obstacleguard.Side.Whole, out line) && line != null && line.Contains("skipped 1 time") && line.Contains("first unit"), "the first skip is said in the log: " + line);
        Check(g.Note(Obstacleguard.Side.Whole, Obstacleguard.Side.NoDescriptor, out line) && line == null && g.NoData == 1 && g.NoDescriptor == 1, "the next skips are counted by kind, not said");
        for (int i = 0; i < Obstacleguard.Guard.SayEvery - 3; i++) g.Note(Obstacleguard.Side.NoData, Obstacleguard.Side.NoData, out line);
        Check(line == null && g.Skipped == Obstacleguard.Guard.SayEvery - 1, "quiet up to the next round number");
        g.Note(Obstacleguard.Side.NoData, Obstacleguard.Side.Whole, out line);
        Check(line != null && line.Contains("skipped " + Obstacleguard.Guard.SayEvery + " time"), "then one line per " + Obstacleguard.Guard.SayEvery + " skips: " + line);
        var m = new Dictionary<string, double>();
        g.Metrics(m);
        Check(m["guard.obstacles"] == g.Skipped && m["guard.obstacles.nodata"] + m["guard.obstacles.nodescriptor"] == g.Skipped, "the counters for the soak and the bot: " + m["guard.obstacles"]);
        g.Metrics(null);
    }

    static string Min(string side, int m, string rest) { return "SOAK-MIN side=" + side + " m=" + m + " t=" + (m * 60) + " " + rest; }

    static void Report()
    {
        var l = new List<string> { "SOAK-START id=soak-o pid=5 started=x plan=minutes=10" };
        for (int m = 0; m <= 10; m++)
        {
            l.Add(Min("host", m, "statecheck.done=" + m + " guard.obstacles=0"));
            l.Add(Min("C2", m, "statecheck.done=" + m + " guard.obstacles=" + (m >= 5 ? 6 : 0)));
        }
        l.Add("SOAK-END reason=time_is_up_(10_minutes)");
        List<string> r = SoakReport.Build(l);
        Check(r.Any(x => x.StartsWith("SOAK C2 game errors skipped: obstacles=6 ")) && r.Any(x => x.StartsWith("SOAK host game errors skipped: obstacles=0 ")), "the soak report says how many game errors each copy skipped: "
            + string.Join(" | ", r.Where(x => x.Contains("game errors skipped")).ToArray()));
        Check(!r.Any(x => x.StartsWith("FLAG") && x.Contains("obstacle")), "a skip is not flagged (it is the game's error averted, not a mod fault)");
    }

    static void Switch()
    {
        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.ObstacleGuard);
        Check(f != null && f.On && f.Default && !f.OptIn, "switch \"obstacleguard\" exists, plain, on by default");
        Check(f != null && !FeatureSwitches.BothCopies.Contains(f.Name), "it need not match on every copy (it only replaces the game's throw with the game's own no-op)");
        Check(HookOwners.Patches.ContainsKey("ObstacleguardPrefix") && HookOwners.Patches["ObstacleguardPrefix"] == FeatureSwitches.ObstacleGuard, "its prefix belongs to it (OwnerPart in src/Obstacleguard.cs)");
    }
}
