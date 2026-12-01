using System;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>A fake game with stealth: who is hidden here, and the "stealth" part's rules (as GameBridge.StealthTick and StealthApply).</summary>
class StealthFakeGame : FakeGame, IGame {
    public StealthFakeGame(string n) : base(n) { }
    public readonly HostIdSet Set = new HostIdSet();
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
        bool hostDecides = s.HostDecidesOutcomes && FeatureSwitches.On(FeatureSwitches.StealthHost) && Set.Live(now);
        if (!hostDecides) { if (ownRoll != null) { OwnRolls++; Hidden.Add(ownRoll); } return; }
        if (ownRoll != null) Skipped++;
        if (Set.HostArea != Area) return;
        List<string> enter, leave;
        HostIdSet.Diff(Set.HostIds, Hidden.ToList(), Set.HostCut, out enter, out leave);
        foreach (string id in enter) if (Here.Contains(id)) { Hidden.Add(id); Set.Entered++; }
        foreach (string id in leave) { Hidden.Remove(id); Set.Left++; }
    }
}

/// <summary>Issue #216 (switch "stealthhost") and the shared "host sends a list of unit ids" helper (src/Hostset.cs). TCP port 48941.</summary>
static class HostsetTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[hostset] " + what); if (!ok) failed++; }

    public static int Run() {
        bool was = FeatureSwitches.On(FeatureSwitches.StealthHost);
        try { Rules(); FeatureSwitches.Set(FeatureSwitches.StealthHost, true); Flow(48941); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.StealthHost, was); }
        Console.WriteLine(failed == 0 ? "HOSTSET PASSED" : "HOSTSET: " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        Check(HostIdSet.Encode(new[] { "b", "a", "", "b", "x,y", null }) == "a,b" && HostIdSet.Encode(new string[0]) == "" && HostIdSet.Encode(null) == "", "encode: distinct, sorted, no empty ids or ids holding ','");
        Check(HostIdSet.Decode("c,a,,b").SequenceEqual(new[] { "a", "b", "c" }) && HostIdSet.Decode("").Count == 0 && HostIdSet.Decode(null).Count == 0, "decode: the same list back; empty text is an empty set");
        bool more;
        var many = Enumerable.Range(0, 100).Select(i => "u" + i.ToString("000")).ToList();
        Check(HostIdSet.Clean(many, out more).Count == HostIdSet.Cap && more && HostIdSet.Clean(many.Take(HostIdSet.Cap), out more).Count == HostIdSet.Cap && !more, "at most " + HostIdSet.Cap + " ids; 'more' says the list was cut");

        List<string> enter, leave;
        HostIdSet.Diff(new[] { "a", "b" }, new[] { "b", "c" }, false, out enter, out leave);
        Check(enter.SequenceEqual(new[] { "a" }) && leave.SequenceEqual(new[] { "c" }), "diff: enter what the host has and this copy has not, leave the other way round");
        HostIdSet.Diff(new[] { "a", "b" }, new[] { "b", "a" }, false, out enter, out leave);
        Check(enter.Count == 0 && leave.Count == 0, "diff: the same set gives no change");
        HostIdSet.Diff(new string[0], new[] { "c" }, true, out enter, out leave);
        Check(enter.Count == 0 && leave.Count == 0, "diff: a list cut at the cap takes nobody out");
        HostIdSet.Diff(null, null, false, out enter, out leave);
        Check(enter.Count == 0 && leave.Count == 0, "diff: no sets, no change");

        var h = new HostIdSet();
        var m = h.HostTick(0, new[] { "b", "a" }, "Post", 2);
        Check(m != null && m["ids"] == "a,b" && m["area"] == "Post" && !m.ContainsKey("more"), "host: the first look sends the set and the area");
        Check(h.HostTick(1, new[] { "a", "b" }, "Post", 2) == null && h.HostTick(4.5, new[] { "b", "a" }, "Post", 2) == null, "host: nothing while nothing changes (order does not matter)");
        Check(h.HostTick(5.5, new[] { "a", "b" }, "Post", 2) != null, "host: sent again after " + HostIdSet.ResendSeconds + " s, so a joined copy knows the host still decides");
        Check(h.HostTick(6, new[] { "a" }, "Post", 2) != null && h.HostTick(7, new[] { "a" }, "Camp", 2) != null && h.HostTick(8, new[] { "a" }, "Camp", 3) != null && h.Sent == 5, "host: sent at once when the set, the area or the number of players changes");
        var cut = h.HostTick(9, many, "Camp", 3);
        Check(cut != null && cut["more"] == "1" && cut["ids"].Split(',').Length == HostIdSet.Cap, "host: a set over the cap is cut and says so");

        var c = new HostIdSet();
        Check(!c.Live(0) && !c.OnMessage(null, 0) && !c.OnMessage(new Dictionary<string, string> { { "area", "Post" } }, 0) && c.Received == 0, "client: nothing known before the first message; a message without ids is not read");
        Check(c.OnMessage(m, 10) && c.HostIds.SequenceEqual(new[] { "a", "b" }) && c.HostArea == "Post" && !c.HostCut && c.Live(10) && c.Live(24.9), "client: the host's set is read and counts for " + HostIdSet.StaleSeconds + " s");
        Check(!c.Live(25.1), "client: a set older than that counts as gone (the host's switch is off, or the host was lost): this copy decides again");
        Check(c.OnMessage(cut, 30) && c.HostCut, "client: a cut list is marked");
        c.Reset();
        Check(!c.Live(30) && c.Received == 0 && c.HostIds.Count == 0, "a new session starts without the host's set");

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
        Check(c.Welcomed && cg.Set.Live(now) && cg.Hidden.SetEquals(new[] { "scout", "bandit2" }), "the joined copy shows the host's hidden units within two seconds (" + string.Join(",", cg.Hidden.ToArray()) + ")");

        run(3, "bard");
        Check(cg.OwnRolls == 0 && cg.Skipped == 3 && !cg.Hidden.Contains("bard"), "while the host decides, the joined copy rolls no stealth of its own");

        hg.Hidden.Remove("scout");
        run(2, null);
        Check(cg.Hidden.SetEquals(new[] { "bandit2" }) && cg.Set.Left == 1, "the host's enemies spot the scout: it leaves stealth on the joined copy too");

        cg.Area = "Camp";
        hg.Hidden.Add("bard");
        run(2, null);
        Check(!cg.Hidden.Contains("bard"), "a joined copy still in another area changes nothing");
        cg.Area = "Post";
        run(1, null);
        Check(cg.Hidden.Contains("bard"), "back in the host's area it follows again");

        FeatureSwitches.Set(FeatureSwitches.StealthHost, false);
        hg.Hidden.Clear();
        run((int)HostIdSet.StaleSeconds + 2, "scout");
        Check(cg.OwnRolls > 0 && cg.Hidden.Contains("scout"), "switch off: no set comes, and after " + HostIdSet.StaleSeconds + " s the joined copy rolls its own again (" + cg.OwnRolls + " roll(s))");
        FeatureSwitches.Set(FeatureSwitches.StealthHost, true);
        run(2, null);
        Check(cg.Hidden.Count == 0, "switch on again: the host's set (nobody hidden) is back");
        Check(!hg.Bad && !cg.Bad && hg.Set.Received == 0, "every message could be read; the host follows nobody");
        c.Stop(); host.Stop();
    }
}
