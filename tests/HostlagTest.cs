using System;
using System.Collections.Generic;
using KingmakerCoop;

// src/Hostlag.cs: the host's measured delay per domain, and the waits that follow it (DecisionStore.Lag).
public static class HostlagTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[hostlag] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { Quantile(); Clamp(); Window(); Store(); Lagging(); Paused(); Late(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        return failed;
    }

    static void Quantile()
    {
        var l = new HostLag();
        Check(l.Delay("attack") < 0 && l.WaitFor("attack", 1.5) == 1.5, "no samples: the base wait");
        for (int i = 0; i < HostLag.MinSamples - 1; i++) l.Record("attack", 3);
        Check(l.Delay("attack") < 0, "fewer than MinSamples: no delay yet");
        l.Clear();
        for (int i = 1; i <= 10; i++) l.Record("attack", i * 0.1);   // 0.1 .. 1.0
        Check(Math.Abs(l.Delay("attack") - 0.9) < 1e-9, "p90 of 0.1..1.0 is 0.9 (" + l.Delay("attack") + ")");
        Check(l.Delay("sr") < 0, "domains are apart");
        l.Record("x", -2); l.Record("x", double.NaN); l.Record("x", 0); l.Record("x", 0); l.Record("x", 0);
        Check(l.Samples("x") == 4 && l.Delay("x") == 0, "below 0 counts 0, NaN is ignored");
        Check(l.Report().Contains("attack p90 0.90 s of 10") && l.Report().Contains("x p90 0.00 s of 4"), "report: " + l.Report());
        l.Record("y", 1);
        Check(l.Report().Contains("y p90 - of 1"), "report: too few samples shows - (" + l.Report() + ")");
    }

    static void Clamp()
    {
        var l = new HostLag();
        for (int i = 0; i < 10; i++) l.Record("sr", 0.2);
        Check(l.WaitFor("sr", 1.5) == 1.5, "a quick host: never below the base wait");
        l.Clear();
        for (int i = 0; i < 10; i++) l.Record("sr", 2.5);
        Check(Math.Abs(l.WaitFor("sr", 1.5) - (2.5 + HostLag.Margin)) < 1e-9, "a slow host: its delay plus the margin (" + l.WaitFor("sr", 1.5) + ")");
        l.Clear();
        for (int i = 0; i < 10; i++) l.Record("sr", 30);
        Check(l.WaitFor("sr", 1.5) == HostLag.MaxWaitSeconds, "never above the cap (" + l.WaitFor("sr", 1.5) + ")");
        Check(l.WaitFor("sr", 7, 5) == 7, "a base above the cap stays the base");
        l.Clear();
        for (int i = 0; i < 20; i++) l.Record("attack", 2.0);
        l.Record("sr", 0.1);
        Check(Math.Abs(l.WaitFor("sr", 1.5) - (2.0 + HostLag.Margin)) < 1e-9, "a domain with too few delays borrows the others' (" + l.WaitFor("sr", 1.5) + ")");
        for (int i = 0; i < 5; i++) l.Record("sr", 0.1);
        Check(l.WaitFor("sr", 1.5) == 1.5, "once it has its own, its own count");
    }

    static void Window()
    {
        var l = new HostLag();
        for (int i = 0; i < HostLag.Window; i++) l.Record("a", 4);
        for (int i = 0; i < HostLag.Window; i++) l.Record("a", 0.5);
        Check(l.Samples("a") == HostLag.Window && l.Delay("a") == 0.5, "only the last Window delays count (the host got quicker)");
    }

    static DecisionItem Item(string subj, long occ, long seq) { return new DecisionItem { Domain = Attackroll.Domain, Subject = subj, Value = "20=" + (occ + 2) + "|hit", Occ = occ, Seq = seq, Epoch = 0 }; }

    // The store measures: first ask to arrival; here before the ask counts 0 (once); late after an own roll counts too.
    static void Store()
    {
        double t = 0;
        var st = new DecisionStore { Clock = () => t };
        string s = Attackroll.Subject("P2", "E");
        long seq = 0;
        // occ 0: asked at 0, comes at 2 (Keep, then Ask uses it): one sample of 2, not a second of 0
        st.Ready(Attackroll.Domain, s); t = 1; st.Ready(Attackroll.Domain, s);
        t = 2; st.Arrive(Item(s, 0, seq++));
        st.Ask(Attackroll.Domain, s, false, 0, t);
        Check(st.Lag.Samples(Attackroll.Domain) == 1, "a waited-for result is measured once (" + st.Lag.Samples(Attackroll.Domain) + ")");
        // occ 1: here before any ask: 0
        st.Arrive(Item(s, 1, seq++)); t = 3; st.Ask(Attackroll.Domain, s, false, 0, t);
        // occ 2: asked at 3, rolled own, host's comes at 6.5
        st.Ready(Attackroll.Domain, s); st.Ask(Attackroll.Domain, s, false, 0, t);
        t = 6.5; st.Arrive(Item(s, 2, seq++));
        Check(st.Lag.Samples(Attackroll.Domain) == 3, "three results, three samples (" + st.Lag.Samples(Attackroll.Domain) + ")");
        st.Arrive(Item(s, 3, seq++)); t = 7; st.Arrive(new DecisionItem { Domain = Attackroll.Domain, Subject = s, Occ = 4, Seq = seq++, Skip = true });
        Check(st.Lag.Samples(Attackroll.Domain) == 3, "an unasked result and a skip add nothing yet");
        var none = new DecisionStore();
        none.Ready(Attackroll.Domain, s); none.Arrive(Item(s, 0, 0)); none.Ask(Attackroll.Domain, s, false, 0, 0);
        Check(none.Lag.Samples(Attackroll.Domain) == 0, "no clock: nothing measured");
    }

    // The 4-copy PC run: the host's game runs every swing 2.5 s after this copy's. A fixed 1.5 s wait rolls its own every
    // time; the measured wait rolls its own only while it learns, then takes every host result.
    static void Lagging()
    {
        int ownFixed = Simulate(false), ownMeasured = Simulate(true);
        Check(ownFixed == 20, "fixed 1.5 s wait, host 2.5 s behind: all 20 roll their own (" + ownFixed + ")");
        Check(ownMeasured <= HostLag.MinSamples, "measured wait: at most " + HostLag.MinSamples + " own rolls while it learns (" + ownMeasured + ")");
    }

    static int Simulate(bool measured)
    {
        double t = 0;
        var st = new DecisionStore { Clock = () => t };
        string s = Attackroll.Subject("P2", "E");
        var pending = new List<KeyValuePair<double, DecisionItem>>();
        long seq = 0;
        int ev = -1; double start = 0, limit = 0; bool waiting = false;
        for (int step = 0; step <= 20 * 120; step++)   // one event every 6 s, frames of 0.05 s
        {
            t = step * 0.05;
            if (step % 120 == 0 && ev < 19)
            {
                ev++; start = t; waiting = true;
                pending.Add(new KeyValuePair<double, DecisionItem>(start + 2.5 + (ev % 3) * 0.1, Item(s, ev, seq++)));
                limit = measured ? Math.Max(1.5, st.Lag.WaitFor(Attackroll.Domain, 1.5)) : 1.5;
            }
            for (int i = 0; i < pending.Count; i++) if (pending[i].Key <= t + 1e-9) { st.Arrive(pending[i].Value); pending.RemoveAt(i--); }
            if (waiting && (st.Ready(Attackroll.Domain, s) || t - start >= limit - 1e-9)) { st.Ask(Attackroll.Domain, s, false, 0, t); waiting = false; }
        }
        return st.Counters(Attackroll.Domain).Own;
    }

    // PC run q930005 (2026-12-10): most results come before the ask (0), a few come seconds late; the quantile over all of
    // them stays 0, the quantile over the late ones does not.
    static void Late()
    {
        var l = new HostLag();
        Check(l.DelayLate("attack") < 0 && l.WaitForLate("attack", 3) == 3, "late: no samples, the base wait");
        for (int i = 0; i < 36; i++) l.Record("attack", 0);
        l.Record("attack", 3.6); l.Record("attack", 3.1);
        Check(l.WaitFor("attack", 1.5) == 1.5, "late: 36 early and 2 late results keep the all-results wait at its base (" + l.WaitFor("attack", 1.5) + ")");
        Check(Math.Abs(l.DelayLate("attack") - 3.6) < 1e-9 && Math.Abs(l.WaitForLate("attack", 1.5) - (3.6 + HostLag.Margin)) < 1e-9, "late: the late results' p90 plus the margin (" + l.WaitForLate("attack", 1.5) + ")");
        l.Record("attack", 30);
        Check(l.WaitForLate("attack", 1.5) == HostLag.MaxWaitSeconds && l.WaitForLate("attack", 7, 5) == 7, "late: capped; a base above the cap stays");
        var one = new HostLag(); one.Record("sr", 2);
        Check(one.DelayLate("sr") < 0, "late: fewer than MinLateSamples late results: no delay yet");
    }

    // Session's clock for the store leaves out paused time (Session._runNow): checked in the source, as the session needs the game.
    static void Paused()
    {
        string src = System.IO.File.ReadAllText(System.IO.Path.Combine("src", "Session.cs"));
        Check(src.Contains("Clock = () => _runNow") && src.Contains("if (!_lastPaused) _runNow += dt;"), "the store's clock stands still while the game is paused");
        foreach (string f in new[] { "GameBridge.Attackwait.cs", "GameBridge.Srwait.cs", "GameBridge.Castwait.cs" })
        {
            string g = System.IO.File.ReadAllText(System.IO.Path.Combine("src", System.IO.Path.Combine("Game", f)));
            Check((g.Contains("Session.HostWait(") || g.Contains("AttackWait.LimitFor(b.Session")) && !g.Contains("Limit = b.Session.LagAllowance(") && !g.Contains("Limit = Session.LagAllowance("), f + ": its wait follows the host's measured delay");
        }
    }
}
