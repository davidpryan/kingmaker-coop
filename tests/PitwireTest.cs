using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using KingmakerCoop;

/// <summary>Thread "pit" (issue #262, switch "pithost"): the host's pit saves and climbs. TCP port 12959.</summary>
static class PitwireTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[pit] " + what); if (!ok) failed++; }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); Thread.Sleep(3); } }

    public static int Run() {
        try { Wire(); HostSteps(); Results(); Hold(); Issue450(); Switch(); Flow(12959); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.PitHost, false); }
        Console.WriteLine(failed == 0 ? "PIT PASSED" : "PIT: " + failed + " FAILED");
        return failed;
    }

    const string D = Decisions.Pit;
    static string Ev(string unit) { return Pitwire.Subject(unit, Pitwire.Evade); }
    static string Cl(string unit) { return Pitwire.Subject(unit, Pitwire.Climb); }
    static void Feed(DecisionHost h, DecisionStore s, double now) { long e; List<DecisionItem> got; foreach (var m in h.Flush(now, int.MaxValue)) { Decisions.Decode(m, out e, out got); s.Arrive(e, got); } }

    static void Wire()
    {
        Check(Pitwire.Subject("wolf", Pitwire.Evade) == "wolf|evade" && Ev("wolf") != Cl("wolf") && Ev("wolf") != Ev("bear"), "a pit subject: the host's unit id and the kind");
    }

    static void HostSteps()
    {
        string k; bool ok;
        Check(Pitwire.HostResult(0, 1, out k, out ok) && k == Pitwire.Evade && ok, "ReadyToEvade -> Evading: the save was made");
        Check(Pitwire.HostResult(0, 3, out k, out ok) && k == Pitwire.Evade && ok, "ReadyToEvade -> OnEdge in one tick: made");
        Check(Pitwire.HostResult(0, 4, out k, out ok) && k == Pitwire.Evade && !ok, "ReadyToEvade -> ReadyToFallInto: failed");
        Check(Pitwire.HostResult(0, 7, out k, out ok) && !ok, "ReadyToEvade -> OnFloor in one tick: failed");
        Check(Pitwire.HostResult(7, 8, out k, out ok) && k == Pitwire.Climb && ok && Pitwire.HostResult(7, 9, out k, out ok) && ok, "OnFloor -> ReadyToClimbOut / ClimbingOut: climbed out");
        Check(!Pitwire.HostResult(7, 7, out k, out ok), "OnFloor and still OnFloor: nothing sent (a failed climb changes nothing on the joined copy, which never climbs on its own)");
        Check(!Pitwire.HostResult(0, 0, out k, out ok) && !Pitwire.HostResult(1, 3, out k, out ok) && !Pitwire.HostResult(4, 7, out k, out ok) && !Pitwire.HostResult(8, 9, out k, out ok), "steps without a roll: nothing sent");
        Check(!Pitwire.HostResult(7, -1, out k, out ok), "the part gone (left the pit): nothing sent");
    }

    static void Results()
    {
        var h = new DecisionHost(); var r = new DecisionStore();
        var none = r.Ask(D, Ev("wolf"), false, 0, 10);
        Check(none.Verdict == DecisionVerdict.RollOwn, "nothing received and no wait: this copy rolls");
        h.Count(D, Ev("wolf"));   // the host's run of that save (counted, as when its result is lost)
        h.Decide(D, Ev("wolf"), "1", 11); h.Decide(D, Ev("wolf"), "0", 11); h.Decide(D, Cl("wolf"), "1", 11);
        Feed(h, r, 11);
        Check(r.ReadyFor(D, Ev("wolf")) == 2 && r.ReadyFor(D, Cl("wolf")) == 1 && r.ReadyFor(D, Ev("bear")) == 0, "kept per unit and kind, and two saves of one creature are two results (the one slot that was overwritten is gone)");
        var a = r.Ask(D, Ev("wolf"), true, Pitwire.WaitSeconds, 12); var b = r.Ask(D, Ev("wolf"), true, Pitwire.WaitSeconds, 12);
        Check(a.Value == "1" && b.Value == "0" && r.Counters(D).Used == 2, "each save takes its own result, used once");
        var c = r.Ask(D, Cl("wolf"), false, 0, 12);
        Check(c.Verdict == DecisionVerdict.Use && c.Value == "1" && r.ReadyFor(D, Cl("wolf")) == 0, "a climb is taken once when it is there");
    }

    static void Hold()
    {
        var h = new DecisionHost(); var r = new DecisionStore();
        bool held = true;
        for (double t = 100; t < 100 + Pitwire.WaitSeconds - 0.05; t += 0.05) held &= r.Ask(D, Ev("wolf"), true, Pitwire.WaitSeconds, t).Verdict == DecisionVerdict.Hold;
        Check(held, "no host result yet: the creature waits at the pit's edge for up to " + Pitwire.WaitSeconds + " s");
        var after = r.Ask(D, Ev("wolf"), true, Pitwire.WaitSeconds, 100 + Pitwire.WaitSeconds + 0.01);
        Check(after.Verdict == DecisionVerdict.RollOwn && after.Why == "waited" && r.Counters(D).TimedOut == 1, "after the wait it is let go once (this copy rolls) and counted");
        r.Own(D, Ev("wolf"), after.Occ, "0");
        h.Decide(D, Ev("wolf"), "1", 140); Feed(h, r, 140);
        Check(r.Counters(D).LateDiffers == 1 && r.ReadyFor(D, Ev("wolf")) == 0, "the host's result after that is compared and dropped, never kept for the creature's next save");
        Check(r.Ask(D, Ev("wolf"), true, Pitwire.WaitSeconds, 200).Verdict == DecisionVerdict.Hold, "the next save of that creature waits again");
        Check(r.Ask(D, Ev("bear"), true, Pitwire.WaitSeconds, 300).Verdict == DecisionVerdict.Hold && r.Ask(D, Ev("bear"), true, Pitwire.WaitSeconds, 300 + Pitwire.WaitSeconds + 5).Verdict == DecisionVerdict.Hold,
            "a creature that left the edge and came back after longer than the wait waits afresh (no old timer)");
    }

    /// <summary>
    /// #450 item 1 (game run 2026-12-02, 0.8.9): three creatures reached the pit's edge on the joined copy before the
    /// host's Reflex results came; the old 3 s wait ran out, the joined copy rolled its own three times and put a
    /// character in the pit that the host did not ("received 3, used 2, held past the wait 3, own Reflex rolls 3").
    /// Required: a result that comes late must not let the joined copy decide by itself.
    /// </summary>
    static void Issue450()
    {
        string[] units = { "este", "kobold-1", "kobold-2" };
        double[] hostAt = { 4.0, 5.5, 8.0 };   // the host's creatures reach the edge 4 to 8 s after the joined copy's
        foreach (double wait in new[] { 3.0, Pitwire.WaitSeconds })
        {
            var h = new DecisionHost(); var r = new DecisionStore();
            var hostSays = new Dictionary<string, string> { { "este", "1" }, { "kobold-1", "0" }, { "kobold-2", "0" } };
            var decided = new Dictionary<string, string>(); int own = 0;
            for (double t = 0; t < 40; t += 0.05)
            {
                for (int i = 0; i < units.Length; i++) if (Math.Abs(t - hostAt[i]) < 0.025) h.Decide(D, Ev(units[i]), hostSays[units[i]], t);
                Feed(h, r, t + 0.1);   // a link of 0.1 s
                foreach (string u in units)
                {
                    if (decided.ContainsKey(u)) continue;
                    var a = r.Ask(D, Ev(u), true, wait, t);
                    if (a.Verdict == DecisionVerdict.Hold) continue;
                    if (a.Verdict == DecisionVerdict.Use) decided[u] = a.Value;
                    else { own++; decided[u] = "1"; r.Own(D, Ev(u), a.Occ, "own"); }   // the own roll: this copy decided by itself
                }
            }
            for (double t = 40; t < 41; t += 0.05) Feed(h, r, t);
            bool same = units.All(u => decided.ContainsKey(u) && decided[u] == hostSays[u]);
            if (wait < 4) Check(own == 3 && !same && r.Counters(D).LateSame + r.Counters(D).LateDiffers == 3, "#450 reproduced with the old 3 s wait: all three roll their own and the host's results come late (own " + own + ", " + r.Counters(D).Report() + ")");
            else Check(own == 0 && same && r.Counters(D).Used == 3 && r.Counters(D).LateSame + r.Counters(D).LateDiffers == 0, "#450: with a " + Pitwire.WaitSeconds + " s wait the late results are used for their own saves; the joined copy decides none by itself (own " + own + ", used " + r.Counters(D).Used + ")");
        }
    }

    static void Switch()
    {
        var info = FeatureSwitches.Find(FeatureSwitches.PitHost);
        Check(info != null && info.OptIn && info.Side == "both" && !FeatureSwitches.On(FeatureSwitches.PitHost), "the switch 'pithost' exists, opt-in, off by default, both copies");
        Check(FeatureSwitches.OptIn.Any(f => f.Name == FeatureSwitches.PitHost) && !FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.PitHost), "it stands with the other opt-in switches");
        Check(new[] { "PitTickPrefix", "PitTickPostfix", "PitReflexPrefix", "PitClimbPrefix" }.All(p => HookOwners.Patches[p] == FeatureSwitches.PitHost), "its four patches belong to it");
    }

    static void Flow(int port)
    {
        var hg = new FakeGame("pit-host"); var cg = new FakeGame("pit-c");
        var host = new Session(hg); var c = new Session(cg);
        try
        {
            host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
            Until(() => c.Welcomed, 20, host, c);
            host.DecideHost.Decide(D, Ev("wolf"), "0", 0);
            Until(() => c.DecideStore.Waiting(D) == 1, 10, host, c);
            var got = c.DecideStore.Ask(D, Ev("wolf"), true, Pitwire.WaitSeconds, 0);
            Check(got.Verdict == DecisionVerdict.Use && got.Value == "0", "the host's Reflex result reaches the joined copy on the decision channel and answers its creature's save");
        }
        finally { c.Stop(); host.Stop(); }
    }
}
