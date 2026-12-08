using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>
/// Switch "attackwait" (src/Attackwait.cs): the hold rule, the store's Ready, and the swings of a joined copy over the
/// simulated networks (good-wifi, bad-link): without the wait the joined copy rolls before the host's dice arrive and
/// every host result is late ("host 20=17|hit, here 20=9|hit: dropped", the first Windows run, 2026-12-08); with it each
/// swing uses the host's dice. Game-free, no ports.
/// </summary>
static class AttackwaitTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[attackwait] " + what); if (!ok) failed++; }

    public static int Run()
    {
        try { Rule(); Ready(); foreach (NetProfile p in NetProfile.All) { Swings(p, false); Swings(p, true); } Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "ATTACKWAIT PASSED" : "ATTACKWAIT: " + failed + " FAILED");
        return failed;
    }

    static void Rule()
    {
        var w = new AttackWait();
        var a = new object(); var b = new object();
        Check(!w.Hold(a, true, 0) && w.Swings == 0, "result already there: the swing acts at once, nothing counted");
        Check(w.Hold(a, false, 1.0) && w.Hold(a, false, 1.2) && w.Waiting == 1 && w.Swings == 1 && w.Frames == 2, "no result: held frame after frame, one swing counted once");
        Check(!w.Hold(a, true, 1.4) && w.Released == 1 && w.Waiting == 0 && Math.Abs(w.LongestSeconds - 0.4) < 1e-9, "the result comes: the swing acts, the wait is counted (0.4 s)");
        Check(w.Hold(b, false, 5.0) && w.Hold(b, false, 6.4) && !w.Hold(b, false, 6.5) && w.TimedOut == 1 && w.Waiting == 0, "no result for 1.5 s: the swing acts anyway (timed out, counted)");
        Check(w.Hold(b, false, 7.0) && w.Swings == 3, "the same command asked again after its wait starts a new wait");
        Check(!w.Hold(null, false, 0), "no command: never held");
        w.Clear(); Check(w.Waiting == 0, "clear");
        // a swing that stopped asking leaves an entry; many such entries never grow without bound and never hold a live swing for longer than the wait
        var many = new AttackWait();
        for (int i = 0; i < 200; i++) many.Hold(new object(), false, i * 0.001);
        Check(many.Waiting <= 64, "left-over entries are bounded (" + many.Waiting + ")");
        var late = new AttackWait(); var c = new object();
        late.Hold(c, false, 10);
        Check(!late.Hold(c, false, 10 + AttackWait.MaxSeconds * 5) || late.Waiting == 1, "an entry that is far older than the wait starts afresh instead of timing out at once");
    }

    static void Ready()
    {
        var host = new DecisionHost(); var store = new DecisionStore();
        const string D = Attackroll.Domain, S = "a>t";
        Check(!store.Ready(D, S), "ready: nothing from the host yet");
        long occ = host.Decide(D, S, "20=17|hit", 0);
        var items = new List<DecisionItem> { new DecisionItem { Domain = D, Subject = S, Occ = occ, Value = "20=17|hit", Seq = 0, Epoch = host.Epoch } };
        store.Arrive(host.Epoch, items);
        Check(store.Ready(D, S) && store.Ready(D, S), "ready: the host's result is there, and asking again takes nothing");
        DecisionAnswer ans = store.Ask(D, S, false, 0, 0);
        Check(ans.Verdict == DecisionVerdict.Use && ans.Value == "20=17|hit" && !store.Ready(D, S), "the roll then uses it, and the next occurrence is not ready");
        Check(!store.Ready(D, "other>pair"), "another pair is not ready");
    }

    /// <summary>
    /// One joined copy, one host, the profile's network between them. Each swing: the joined copy's animation lands at the
    /// same moment it sends its order; the host swings when the order arrives and sends its dice. With the wait on the
    /// joined copy acts only when the dice are there (or 1.5 s are over); with it off it acts at once, as before.
    /// </summary>
    static void Swings(NetProfile p, bool wait)
    {
        string tag = p.Name + (wait ? " wait on: " : " wait off: ");
        var r = new LifeRig(seed: 11, net: p);
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 30);
        r.H.Assign("u-amiri", r.C.LocalId);
        r.Step(2);
        const int N = 12;
        var gate = new AttackWait();
        int used = 0, own = 0, hostSeen = 0, held = 0;
        double longest = 0;
        string subject = Attackroll.Subject("u-amiri", "u-kobold");
        for (int i = 0; i < N; i++)
        {
            string key = "swing" + i;
            int before = r.HG.GameMessages.Count;
            r.C.SendGame("net.swing", new Dictionary<string, string> { { "k", key } });
            double landed = r.T;
            bool acted = false, hostRolled = false;
            var token = new object();
            for (int guard = 0; guard < 600 && !(acted && hostRolled); guard++)
            {
                r.Step(1.0 / 60);
                if (!hostRolled && r.HG.GameMessages.Skip(before).Any(m => m.Contains(":net.swing:") && m.Contains(key)))
                {
                    r.H.DecideHost.Decide(Attackroll.Domain, subject, "20=" + (10 + i) + "|hit", r.T);
                    hostRolled = true;
                    hostSeen++;
                }
                if (!acted)
                {
                    bool hold = wait && gate.Hold(token, r.C.DecideStore.Ready(Attackroll.Domain, subject), r.T);
                    if (hold) { held++; continue; }
                    acted = true;
                    DecisionAnswer a = r.C.DecideStore.Ask(Attackroll.Domain, subject, false, 0, r.T);
                    if (a.Verdict == DecisionVerdict.Use) used++; else { own++; r.C.DecideStore.Own(Attackroll.Domain, subject, a.Occ, "20=" + (50 + i) + "|miss"); }
                    longest = Math.Max(longest, r.T - landed);
                }
            }
            r.Step(0.3);
        }
        r.Step(3);
        DecisionCounters c = r.C.DecideStore.Counters(Attackroll.Domain);
        int late = c.LateDiffers + c.LateSame + c.LateUnseen;
        if (!wait)
            Check(joined && hostSeen == N && own == N && late == N && used == 0, tag + "the bug: the joined copy rolls its own for all " + N + " swings and every host result comes late (own " + own + ", late " + late + ")");
        else
        {
            Check(joined && hostSeen == N && used + own == N && own == gate.TimedOut && late == own, tag + "every swing uses the host's dice unless its wait ran out, and only those come late (used " + used + ", own " + own + ", late " + late + ", timed out " + gate.TimedOut + ")");
            Check(gate.TimedOut == 0 ? used == N && late == 0 : own > 0, tag + "no late result when no wait ran out (" + gate.Report() + ")");
            Check(longest <= AttackWait.MaxSeconds + 0.1, tag + "no swing waited longer than " + AttackWait.MaxSeconds + " s (longest " + longest.ToString("0.00") + " s)");
            if (p.Name == "good-wifi") Check(gate.TimedOut == 0 && used == N, tag + "on the good link no wait runs out");
        }
        r.Stop();
    }

    static void Wiring()
    {
        string dir = FindRoot();
        if (dir == null) { Console.WriteLine("info [attackwait] source not found; wiring not checked"); return; }
        string g = File.ReadAllText(Path.Combine(dir, "src", "Game", "GameBridge.Attackwait.cs"));
        string m = File.ReadAllText(Path.Combine(dir, "src", "Main.cs"));
        string a = File.ReadAllText(Path.Combine(dir, "src", "Game", "GameBridge.Attackroll.cs"));
        Check(m.Contains("\"UnitCommand\"") || m.Contains("typeof(Kingmaker.UnitLogic.Commands.Base.UnitCommand), \"Tick\", new Type[0], \"AttackWaitPrefix\""), "wiring: the hook on UnitCommand.Tick names its patch");
        Check(m.Contains("static bool AttackWaitPrefix") && m.Contains("GameBridge.AttackWaitHolds"), "wiring: the patch calls the bridge and never throws into the game");
        Check(g.Contains("FeatureSwitches.On(FeatureSwitches.AttackWait)") && g.Contains("FeatureSwitches.On(FeatureSwitches.AttackHost)") && g.Contains("AtkRole != \"client\""), "wiring: the hold needs both switches and a joined copy");
        Check(g.Contains("DecideStore.Ready(Attackroll.Domain") && !g.Contains("DecideStore.Ask("), "wiring: the hold only peeks (Ready); the attack roll alone takes the result");
        Check(g.Contains("IsActed") && g.Contains("m_IsAnimationActHandled"), "wiring: only a swing whose animation has acted and not yet been handled is held");
        Check(a.Contains("DecideStore.Ask(Attackroll.Domain, subject, false, 0,"), "wiring: the attack roll itself still never holds");
    }

    static string FindRoot()
    {
        string d = AppDomain.CurrentDomain.BaseDirectory;
        for (int i = 0; i < 6 && d != null; i++) { if (File.Exists(Path.Combine(d, "src", "Attackwait.cs"))) return d; d = Path.GetDirectoryName(d); }
        d = Directory.GetCurrentDirectory();
        for (int i = 0; i < 6 && d != null; i++) { if (File.Exists(Path.Combine(d, "src", "Attackwait.cs"))) return d; d = Path.GetDirectoryName(d); }
        return null;
    }
}
