using System;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>A fake game with stealth: who is hidden here, and the "stealth" part's rules (as GameBridge.StealthTick and StealthApply).</summary>
class StealthFakeGame : FakeGame, IGame {
    public StealthFakeGame(string n) : base(n) { }
    public readonly HostUnitList Set = new HostUnitList(1.0);
    public int Entered, Left;
    public readonly HashSet<string> Hidden = new HashSet<string>(), Here = new HashSet<string>();
    public string Area = "Post";
    public int OwnRolls, Skipped; public bool Bad;
    void IGame.OnGameMessage(string topic, Dictionary<string, string> v, int from)
    {
        if (topic == "stealth.state") { if (!Set.OnMessage(v, Now)) Bad = true; }
        else OnGameMessage(topic, v, from);
    }
    public double Now;
    /// <summary>One second: the host sends its set; a client with a fresh set skips its own roll and follows; without one it rolls its own.</summary>
    public void Second(Session s, double now, string ownRoll = null)
    {
        Now = now;
        if (s.Mode == SessionMode.Host)
        {
            if (!FeatureSwitches.On(FeatureSwitches.StealthHost) || s.PlayerCount < 2) return;
            var m = Set.HostTick(now, Hidden, Area, s.PlayerCount);
            if (m != null) s.SendGame("stealth.state", m);
            return;
        }
        bool hostDecides = s.HostDecidesOutcomes && FeatureSwitches.On(FeatureSwitches.StealthHost) && Set.Known && now - Set.ReceivedAt <= HostUnitList.StaleSeconds;
        if (!hostDecides) { if (ownRoll != null) { OwnRolls++; Hidden.Add(ownRoll); } return; }
        if (ownRoll != null) Skipped++;
        if (!Set.Usable(now, Area)) return;
        List<string> enter, leave;
        HostUnitList.Diff(Set.Ids, Hidden.ToList(), Here, out enter, out leave);
        foreach (string id in enter) { Hidden.Add(id); Entered++; }
        foreach (string id in leave) { Hidden.Remove(id); Left++; }
    }
}

/// <summary>Issue #216 (switch "stealthhost") on the shared "host sends a list of unit ids" helper (src/Unitlist.cs, #266). TCP port 12941.</summary>
static class StealthTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[stealth] " + what); if (!ok) failed++; }

    public static int Run() {
        bool was = FeatureSwitches.On(FeatureSwitches.StealthHost);
        try { Rules(); FeatureSwitches.Set(FeatureSwitches.StealthHost, true); Flow(12941); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.StealthHost, was); }
        Console.WriteLine(failed == 0 ? "STEALTH PASSED" : "STEALTH: " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        var info = FeatureSwitches.Find(FeatureSwitches.StealthHost);
        Check(info != null && info.OptIn && info.Side == "both" && FeatureSwitches.OptIn.Last().Name == FeatureSwitches.Rng, "the switch 'stealthhost' exists, opt-in, both copies, among the opt-in lines");
        Check(HookOwners.Patches.ContainsKey("StealthTickUnitPrefix") && HookOwners.Patches["StealthTickUnitPrefix"] == FeatureSwitches.StealthHost, "the stealth prefix belongs to the switch 'stealthhost'");
    }

    static void Flow(int port)
    {
        var hg = new StealthFakeGame("st-host"); var cg = new StealthFakeGame("st-c");
        foreach (var g in new[] { hg, cg }) foreach (var id in new[] { "scout", "bard", "bandit1", "bandit2" }) g.Here.Add(id);
        var host = new Session(hg); var c = new Session(cg);
        host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
        double now = 0;
        Action<int, string> run = (seconds, roll) => { for (int i = 0; i < seconds; i++) { now += 1; hg.Second(host, now); cg.Second(c, now, roll); for (int k = 0; k < 4; k++) { host.Update(0.25f); c.Update(0.25f); Thread.Sleep(3); } } };
        for (int i = 0; i < 40 && !c.Welcomed; i++) { host.Update(0.25f); c.Update(0.25f); Thread.Sleep(3); }

        hg.Hidden.Add("scout"); hg.Hidden.Add("bandit2");
        run(2, null);
        Check(c.Welcomed && cg.Set.Usable(now, cg.Area) && cg.Hidden.SetEquals(new[] { "scout", "bandit2" }), "the joined copy shows the host's hidden units within two seconds (" + string.Join(",", cg.Hidden.ToArray()) + ")");

        run(3, "bard");
        Check(cg.OwnRolls == 0 && cg.Skipped == 3 && !cg.Hidden.Contains("bard"), "while the host decides, the joined copy rolls no stealth of its own");

        hg.Hidden.Remove("scout");
        run(2, null);
        Check(cg.Hidden.SetEquals(new[] { "bandit2" }) && cg.Left == 1, "the host's enemies spot the scout: it leaves stealth on the joined copy too");

        cg.Area = "Camp";
        hg.Hidden.Add("bard");
        run(2, null);
        Check(!cg.Hidden.Contains("bard"), "a joined copy still in another area changes nothing");
        cg.Area = "Post";
        run(1, null);
        Check(cg.Hidden.Contains("bard"), "back in the host's area it follows again");

        FeatureSwitches.Set(FeatureSwitches.StealthHost, false);
        hg.Hidden.Clear();
        run((int)HostUnitList.StaleSeconds + 2, "scout");
        Check(cg.OwnRolls > 0 && cg.Hidden.Contains("scout"), "switch off: no set comes, and after " + HostUnitList.StaleSeconds + " s the joined copy rolls its own again (" + cg.OwnRolls + " roll(s))");
        FeatureSwitches.Set(FeatureSwitches.StealthHost, true);
        run(2, null);
        Check(cg.Hidden.Count == 0, "switch on again: the host's set (nobody hidden) is back");
        Check(!hg.Bad && !cg.Bad && hg.Set.Received == 0, "every message could be read; the host follows nobody");
        c.Stop(); host.Stop();
    }
}
