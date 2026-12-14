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
        try { Rule(); Pause(); Delay(); MarkSince(); Ready(); Extra(false); Extra(true); Lag(); Q930005(false); Q930005(true); Q940x002(); Q20261213(); Round2Retarget(); foreach (NetProfile p in NetProfile.All) { Swings(p, false); Swings(p, true); } Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "ATTACKWAIT PASSED" : "ATTACKWAIT: " + failed + " FAILED");
        return failed;
    }

    /// <summary>
    /// Replay of PC run q930005's attack-wait (2026-12-10, logs in the project's rerun886/triage2/logs, client clock in
    /// seconds after 23:58:00): 47 host results; most of the host's characters' swings found the host's dice already here
    /// or got them within 1.4 s; Dog's first swing waited from 19.38 and the dice came at 22.19; the joined player's own
    /// Vyleen swung at 23.99, 32.36 and 40.42 and the host's dice came at 27.62, 35.43 and 43.50. The run's wait (1.5 s,
    /// grown by the 90th percentile of every result's delay) timed all four out ("5 host results came after this copy
    /// rolled its own", "timedOut 4"); the fixed wait (3 s, 4 s for this player's own character, grown by the late results'
    /// delay) takes every one of the host's results. Each swing is driven through AttackWait.Hold and the store as the game
    /// part does it, one frame every 1/60 s.
    /// </summary>
    static void Q930005(bool fixedWait)
    {
        double t = 0;
        var st = new DecisionStore { Clock = () => t };
        // (ask time, arrival time, subject, own character)
        var ev = new List<Tuple<double, double, string, bool>>();
        var rnd = new Random(930005);
        for (int i = 0; i < 30; i++) { double at = 18.7 + i * 0.9; ev.Add(Tuple.Create(at, at - 0.4, "H" + (i % 6) + ">E", false)); }   // here before the ask
        double[] held = { 0.3, 0.5, 0.6, 0.8, 0.9, 1.1, 1.2, 1.37, 0.4, 0.7 };
        for (int i = 0; i < held.Length; i++) { double at = 19.0 + i * 2.6; ev.Add(Tuple.Create(at, at + held[i], "G" + i + ">E", false)); }   // held, released
        ev.Add(Tuple.Create(19.384, 22.188, "Dog>K", false));
        ev.Add(Tuple.Create(23.987, 27.616, "Vyleen>E", true));
        ev.Add(Tuple.Create(32.360, 35.433, "Vyleen>E", true));
        ev.Add(Tuple.Create(40.415, 43.502, "Vyleen>E", true));
        var occ = new Dictionary<string, long>();
        var items = new List<Tuple<double, DecisionItem>>();
        long seq = 0;
        foreach (var e in ev.OrderBy(x => x.Item2))
        {
            long o; occ.TryGetValue(e.Item3, out o); occ[e.Item3] = o + 1;
            items.Add(Tuple.Create(e.Item2, new DecisionItem { Domain = Attackroll.Domain, Subject = e.Item3, Value = "20=" + (o + 5) + "|hit", Occ = o, Seq = seq++, Epoch = 0 }));
        }
        var w = new AttackWait();
        var swings = ev.Select(e => new { Ask = e.Item1, Subject = e.Item3, Own = e.Item4, Key = new object() }).OrderBy(x => x.Ask).ToList();
        var open = new List<int>();
        int next = 0, arrived = 0, timedOutOwn = 0;
        for (int frame = 0; frame <= 60 * 60; frame++)
        {
            t = 15 + frame / 60.0;
            while (arrived < items.Count && items[arrived].Item1 <= t) st.Arrive(items[arrived++].Item2);
            while (next < swings.Count && swings[next].Ask <= t) open.Add(next++);
            for (int k = 0; k < open.Count; k++)
            {
                var sw = swings[open[k]];
                double b = fixedWait ? AttackWait.BaseFor(sw.Own) : AttackWait.MaxSeconds;
                w.Limit = fixedWait ? AttackWait.LimitOf(Math.Max(b, st.Lag.WaitFor(Attackroll.Domain, b, HostLag.MaxWaitSeconds)), st.Lag, b)
                    : Math.Max(b, st.Lag.WaitFor(Attackroll.Domain, b, HostLag.MaxWaitSeconds));
                bool ready = st.Ready(Attackroll.Domain, sw.Subject);
                int before = w.TimedOut;
                if (w.Hold(sw.Key, ready, t)) continue;
                DecisionAnswer a = st.Ask(Attackroll.Domain, sw.Subject, false, 0, t);
                if (a.Verdict == DecisionVerdict.RollOwn) st.Own(Attackroll.Domain, sw.Subject, a.Occ, "20=1|miss");
                if (w.TimedOut != before && sw.Subject != "Dog>K" && !sw.Own) timedOutOwn += 100;   // a swing of the early kind timed out: the replay is wrong
                open.RemoveAt(k--);
            }
        }
        DecisionCounters c = st.Counters(Attackroll.Domain);
        int late = c.LateDiffers + c.LateSame + c.LateUnseen;
        string tag = "q930005 replay (" + (fixedWait ? "3 s / own 4 s, grown by the late results" : "the run's 1.5 s, grown by all results") + "): ";
        Check(c.Received == 44 && timedOutOwn < 100, tag + "44 results arrived, the early kind never timed out (received " + c.Received + ")");
        if (fixedWait) Check(w.TimedOut == 0 && late == 0 && c.Own == 0 && c.Used == 44, tag + "every swing takes the host's dice (timedOut " + w.TimedOut + ", late " + late + ", own " + c.Own + ", used " + c.Used + ")");
        else Check(w.TimedOut == 4 && late == 4, tag + "the run's failure: 4 swings time out and their host results come late (timedOut " + w.TimedOut + ", late " + late + ")");
    }

    static void Rule()
    {
        var w = new AttackWait();
        var a = new object(); var b = new object();
        Check(!w.Hold(a, true, 0) && w.Swings == 0, "result already there: the swing acts at once, nothing counted");
        Check(w.Hold(a, false, 1.0) && w.Hold(a, false, 1.2) && w.Waiting == 1 && w.Swings == 1 && w.Frames == 2, "no result: held frame after frame, one swing counted once");
        Check(!w.Hold(a, true, 1.4) && w.Released == 1 && w.Waiting == 0 && Math.Abs(w.LongestSeconds - 0.4) < 1e-9, "the result comes: the swing acts, the wait is counted (0.4 s)");
        Check(HeldUntil(w, b, 5.0, 6.4) && !w.Hold(b, false, 6.5) && w.TimedOut == 1 && w.Waiting == 0, "no result for 1.5 s: the swing acts anyway (timed out, counted)");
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

    /// <summary>Asks every 0.05 s (frames) from <paramref name="from"/> to <paramref name="to"/>: true when every ask held.</summary>
    static bool HeldUntil(AttackWait w, object x, double from, double to)
    {
        bool all = true;
        for (double t = from; t <= to + 1e-9; t += 0.05) all &= w.Hold(x, false, t);
        return all;
    }

    /// <summary>Third review pass: a pause (no asks: the game does not tick the command) does not count towards the wait.</summary>
    static void Pause()
    {
        var w = new AttackWait(); var x = new object();
        Check(HeldUntil(w, x, 0, 0.5), "pause: held before the pause");
        Check(w.Hold(x, false, 3.5) && HeldUntil(w, x, 3.55, 4.45), "pause: a 3 s pause after 0.5 s of waiting does not time the swing out");
        Check(!w.Hold(x, false, 4.55) && w.TimedOut == 1, "pause: the wait ends 1.5 s of running time after it began");
        var y = new object();
        Check(HeldUntil(w, y, 10, 10.5) && !w.Hold(y, true, 14) && w.Released == 1 && w.LongestSeconds < 1.0, "pause: the host's result after the pause releases the swing; the pause is not counted as waiting");
    }

    /// <summary>The delay counter (mod-lag run, 2026-12-08, could not report the wait): every swing that asked, the seconds waited, the means.</summary>
    static void Delay()
    {
        var w = new AttackWait();
        object a = new object(), b = new object(), c = new object();
        var m0 = new Dictionary<string, double>(); w.Metrics(m0);
        Check(m0["atkwait.swings"] == 0 && m0["atkwait.mean_ms"] == 0 && m0["atkwait.meanheld_ms"] == 0, "delay: no swing, every counter 0 and no division by zero");
        w.Hold(a, true, 0.0);                                         // result already there: no delay
        HeldUntil(w, b, 1.0, 1.25); w.Hold(b, true, 1.3);              // held 0.3 s, released
        HeldUntil(w, c, 2.0, 3.45); w.Hold(c, false, 3.5);             // asked each frame until the wait ran out (1.5 s; gaps over PauseGap would be a pause)
        Check(w.Immediate == 1 && w.Asked == 3 && w.Swings == 2 && w.Released == 1 && w.TimedOut == 1, "delay: one swing at once, one released, one timed out (" + w.Report() + ")");
        Check(Math.Abs(w.HeldSeconds - 1.8) < 1e-9, "delay: the waits add up, timed-out ones included (" + w.HeldSeconds + " s)");
        var m = new Dictionary<string, double>(); w.Metrics(m);
        Check(m["atkwait.swings"] == 3 && m["atkwait.held"] == 2 && m["atkwait.timedout"] == 1 && Math.Abs(m["atkwait.wait_s"] - 1.8) < 1e-9, "delay: METRICS counters");
        Check(m["atkwait.mean_ms"] == 600 && m["atkwait.meanheld_ms"] == 900 && Math.Abs(m["atkwait.longest_ms"] - 300) < 1e-6, "delay: METRICS levels (mean per swing 600 ms, per held swing 900 ms, longest released 300 ms)");
        Check(SoakReport.IsLevel("atkwait.mean_ms") && SoakReport.IsLevel("atkwait.longest_ms") && !SoakReport.IsLevel("atkwait.wait_s") && !SoakReport.IsLevel("atkwait.swings"), "delay: the _ms keys are levels, the rest per-minute counters");
        Check(w.Report().Contains("delay mean 600 ms per swing"), "delay: the bot's attack-state line shows the mean");
    }

    /// <summary>PC run q886: "attack-wait expect" counts from "attack-log reset", not the earlier scenarios' late results.</summary>
    static void MarkSince()
    {
        var w = new AttackWait();
        int held, late;
        HeldUntil(w, new object(), 0, 0.5);                           // an earlier scenario: one swing held
        Check(w.ExpectSinceMark(0, 0, out held, out late) && held == 1 && late == 0, "mark: none set yet, the whole session counts");
        w.Mark(4);                                                     // attack-log reset; the store had 4 late results
        Check(!w.ExpectSinceMark(4, 0, out held, out late) && held == 0 && late == 0, "mark: no swing held since the mark: fails (nothing tested)");
        HeldUntil(w, new object(), 10, 10.3);
        Check(w.ExpectSinceMark(4, 0, out held, out late) && held == 1 && late == 0, "mark: the 4 late results before the mark do not count");
        Check(!w.ExpectSinceMark(5, 0, out held, out late) && late == 1, "mark: a late result after the mark counts");
        Check(w.ExpectSinceMark(2, 2, out held, out late) && late == 2, "mark: a store counter below the mark (new epoch) counts whole");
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
        if (wait) Check(r.C.DecideStore.DriftThresholdOf(Attackroll.Domain) == AttackWait.DriftRun && r.C.DecideStore.DriftThresholdOf("script") == 0, tag + "a joined copy's store has the drift rule on for the attack domain only");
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

    /// <summary>
    /// Review M5: the joined copy made one swing the host never ran (its order was cancelled there), then both make the
    /// same swings. The host runs each a trip later and its dice arrive a trip after that. Without the attack domain's
    /// drift rule every later swing waits the full time, rolls its own, and the host's dice are dropped as late; with it,
    /// after <see cref="AttackWait.DriftRun"/> such swings the waiting swing takes the host's dice and the pair stays in step.
    /// </summary>
    static void Extra(bool rule)
    {
        string tag = rule ? "one extra swing, drift rule on: " : "one extra swing, drift rule off: ";
        var host = new DecisionHost(); var store = new DecisionStore();
        if (rule) store.SetDrift(Attackroll.Domain, AttackWait.DriftRun, true);
        var gate = new AttackWait();
        string S = Attackroll.Subject("u-amiri", "u-kobold");
        const int N = 12; const double Every = 3, Trip = 0.15, Dt = 1.0 / 60;
        var inflight = new List<KeyValuePair<double, DecisionItem>>();
        int right = 0, wrong = 0, own = 0; bool lastRight = true;
        for (int i = 0; i < N; i++)
        {
            double start = i * Every; var token = new object(); bool acted = false, hostRan = i == 0;   // swing 0: the host never runs it
            for (double t = start; t < start + Every - 1e-9; t += Dt)
            {
                if (!hostRan && t >= start + Trip) { host.Decide(Attackroll.Domain, S, "h" + i, t); hostRan = true; }
                long e; List<DecisionItem> got;
                foreach (var m in host.Flush(t, int.MaxValue)) { Decisions.Decode(m, out e, out got); foreach (var x in got) inflight.Add(new KeyValuePair<double, DecisionItem>(t + Trip, x)); }
                for (int k = 0; k < inflight.Count; k++) if (inflight[k].Key <= t) { store.Arrive(inflight[k].Value); inflight.RemoveAt(k); k--; }
                if (acted || gate.Hold(token, store.Ready(Attackroll.Domain, S), t)) continue;
                acted = true;
                DecisionAnswer a = store.Ask(Attackroll.Domain, S, false, 0, t);
                if (a.Verdict != DecisionVerdict.Use) { own++; store.Own(Attackroll.Domain, S, a.Occ, "o" + i); if (i == N - 1) lastRight = false; }
                else if (a.Value == "h" + i) right++;
                else { wrong++; if (i == N - 1) lastRight = false; }
            }
        }
        if (!rule) Check(right == 0 && own == N && gate.TimedOut == N, tag + "the bug: every later swing times out and rolls its own (right " + right + ", own " + own + ", timed out " + gate.TimedOut + ")");
        else Check(wrong == 0 && right == N - AttackWait.DriftRun && own == AttackWait.DriftRun && lastRight && store.Counters(Attackroll.Domain).Rebased == 1,
            tag + "after " + AttackWait.DriftRun + " swings the waiting swing takes the host's dice, and every later one its own (right " + right + ", wrong " + wrong + ", own " + own + ")");
    }

    /// <summary>Review M5: the wait grows with the link (Session.LagAllowance), so a slow host is not taken for a missing one.</summary>
    static void Lag()
    {
        var w = new AttackWait { Limit = 3.0 };
        var a = new object();
        Check(HeldUntil(w, a, 0, 2.95) && !w.Hold(a, false, 3.0) && w.TimedOut == 1, "a longer limit (slow link) holds past 1.5 s and lets go at the limit");
        var r = new LifeRig(seed: 5, net: NetProfile.All.Last());
        bool joined = r.Until(() => r.C.Welcomed, 30);
        r.Step(5);
        double slow = r.C.LagAllowance(AttackWait.MaxSeconds, 2, AttackWait.MaxLimitSeconds);
        Check(joined && slow > AttackWait.MaxSeconds && slow <= AttackWait.MaxLimitSeconds,
            "the wait is more than 1.5 s on " + NetProfile.All.Last().Name + " (" + slow.ToString("0.00") + " s), at most " + AttackWait.MaxLimitSeconds + " s");
        r.Stop();
    }


    /// <summary>
    /// PC round h (q940x002, attack-wait, 2026-12-10): "3 host results came after this copy rolled its own", all three the
    /// joined player's own Vyleen at the 300 hp kobold (#0, #1, #2). Each time the joined copy logged "no host result yet:
    /// this copy rolls its own" and only then its next order for Vyleen; the host's results came 2.5, 1.6 and about 2 s
    /// after that order, well inside the 4 s wait, so those swings were never held at all. [IL 2.1.7b] UnitCommand.Tick
    /// acts (m_IsAnimationActHandled, OnAction) when the command's animation has acted, OR it is a one-frame command, OR
    /// its animation finished without acting, OR it has no animation handle and its m_PretendActTime has passed, OR its
    /// HasAnimation flag is off. The hold only looked at the first ("anim == null || !anim.IsActed: not held"), so a swing
    /// that acts by any other way rolled at once. Now the hold asks AttackWait.ActsThisTick, the same five ways.
    /// </summary>
    // PC rerun 2026-12-13 (attack-wait, bad-link lag, normal frame rate): the host's Dog (owned by the host) swung 5.1 s after
    // its order; this copy's Dog was at the target first and asked from client 94.3 s (timed out at 98.5 s, "after 4.2 s"),
    // the host's result came at 100.3 s, 6.0 s after the ask: rolled its own, a late result that differed.
    static void Q20261213()
    {
        double limitThen = AttackWait.LimitOf(4.2, null, AttackWait.BaseFor(false));   // what the run's wait was
        double limitNow = AttackWait.LimitFor(null, false);
        foreach (bool now in new[] { false, true })
        {
            var w = new AttackWait();
            object swing = new object();
            bool rolledOwn = false, released = false;
            for (double t = 94.3; t <= 110; t += 1 / 60.0)
            {
                w.Limit = now ? limitNow : limitThen;
                bool ready = t >= 100.3;
                if (w.Hold(swing, ready, t)) continue;
                if (ready) released = true; else rolledOwn = true;
                break;
            }
            if (now) Check(released && !rolledOwn && w.TimedOut == 0, "rerun 2026-12-13: a swing of a character another player owns waits for the host's result 6 s after it asked (wait " + limitNow + " s)");
            else Check(rolledOwn && w.TimedOut == 1, "rerun 2026-12-13: with the run's 4.2 s wait the same swing timed out (the failure shown)");
        }
        Check(AttackWait.LimitFor(null, true) == AttackWait.OwnBaseSeconds, "rerun 2026-12-13: this player's own character keeps its own wait (" + AttackWait.LimitFor(null, true) + " s)");
        Check(AttackWait.OthersSeconds >= 8 && AttackWait.OthersSeconds <= 15, "rerun 2026-12-13: the wait for others' characters is long but finite");
    }

    // Round-2 PC rerun (2026-12-14): Vyleen's attack at the first kobold went on at the second on the joined copy
    // (UnitAttack.UpdateTarget) and was never sent; the host's Vyleen stood still and the swing timed out.
    static void Round2Retarget()
    {
        Check(AttackWait.SendRetarget(true, "c2577f7e", "e8b31c85", false), "round 2: an attack this copy decides that moved to another target is sent as a new order");
        Check(!AttackWait.SendRetarget(false, "c2577f7e", "e8b31c85", false), "round 2: not by a copy that does not decide the attacker's orders (it would answer the owner's own order)");
        Check(!AttackWait.SendRetarget(true, "c2577f7e", "c2577f7e", false), "round 2: not while the target is the same");
        Check(!AttackWait.SendRetarget(true, null, "e8b31c85", false), "round 2: not on the first look at a command (its order was sent when it started)");
        Check(!AttackWait.SendRetarget(true, "c2577f7e", "e8b31c85", true), "round 2: not at a target that is dead here");
        string d = Directory.GetCurrentDirectory(), root = null;
        for (int i = 0; i < 6 && d != null; i++) { if (File.Exists(Path.Combine(d, "src", "Attackwait.cs"))) { root = d; break; } d = Path.GetDirectoryName(d); }
        if (root == null) return;
        string g = File.ReadAllText(Path.Combine(root, "src", "Game", "GameBridge.Attackwait.cs"));
        int hold = g.IndexOf("public static bool AttackWaitHolds(", StringComparison.Ordinal), check = g.IndexOf("AttackRetargetCheck(attack);", StringComparison.Ordinal), role = g.IndexOf("AtkRole != \"client\"", StringComparison.Ordinal);
        Check(hold >= 0 && check > hold && check < role, "round 2 wiring: the Tick hook looks for a changed target on every copy, before the joined copy's hold");
        Check(g.Contains("AttackWait.SendRetarget(") && g.Contains("s.OnLocalCommand(b.HostId(from), msg, isParty)"), "round 2 wiring: the new target goes out the way a new order does");
    }

    static void Q940x002()
    {
        Check(AttackWait.ActsThisTick(true, true, true, false, false, 0f, 0f), "acts: the swing's animation reached its act (as before)");
        Check(!AttackWait.ActsThisTick(true, true, false, false, false, 0f, 0f), "waits: the animation runs and has not acted yet");
        Check(AttackWait.ActsThisTick(false, true, false, false, false, 0f, 0f), "q940x002: a command without animation (HasAnimation off) acts on its first tick, so it is held there");
        Check(AttackWait.ActsThisTick(true, false, false, false, false, 0.5f, 0.6f), "q940x002: no animation handle and the pretend act time passed: it acts now, so it is held");
        Check(!AttackWait.ActsThisTick(true, false, false, false, false, 0.5f, 0.3f), "no animation handle, pretend act time not reached: not yet");
        Check(!AttackWait.ActsThisTick(true, false, false, false, false, 0f, 3f), "no animation handle and no pretend act time: it never acts by itself");
        Check(AttackWait.ActsThisTick(true, true, false, true, false, 0f, 0f), "the animation finished without acting: the game acts anyway, so it is held");
        Check(AttackWait.ActsThisTick(true, true, false, false, true, 0f, 0f), "a one-frame command acts at once");
        string dir = FindRoot();
        if (dir == null) return;
        string g = File.ReadAllText(Path.Combine(dir, "src", "Game", "GameBridge.Attackwait.cs"));
        Check(g.Contains("AttackWait.ActsThisTick(") && !g.Contains("if (anim == null || !anim.IsActed) return false;"), "q940x002 wiring: the swing hold asks ActsThisTick, not only the animation's act");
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
        Check(g.Contains("_atkWait.Limit = AttackWait.LimitFor(b.Session, b.Session.AuthorityOf(b.HostId(from)) == b.Session.LocalId)")
            && g.Contains("_spellAtkWait.Limit = AttackWait.LimitFor(b.Session, "), "wiring: the wait is scaled with the link and the host's measured delay each frame, longer for this player's own character");
        Check(g.Contains("IsActed") && g.Contains("m_IsAnimationActHandled"), "wiring: only a swing whose animation has acted and not yet been handled is held");
        Check(a.Contains("DecideStore.Ask(Attackroll.Domain, subject, false, 0,"), "wiring: the attack roll itself still never holds");
        Check(m.Contains("typeof(Kingmaker.Controllers.AbilityExecutionProcess), \"Tick\", new Type[0], \"SpellAttackWaitPrefix\"") && m.Contains("!GameBridge.SpellAttackWaitHolds(__instance)"),
            "wiring: rays and touch spells: the hook on AbilityExecutionProcess.Tick names its patch and never throws into the game");
        Check(g.Contains("proj.NeedAttackRoll") && g.Contains("AbilityDeliverTouch") && g.Contains("m_InstantDeliver") && g.Contains("SpellAttackLetGo(p)"),
            "wiring: only a spell with an attack roll is held, never an instant (inventory) delivery, and a process let go is never held again");
        Check(g.Contains("Ready(Attackroll.Domain, subject)") && g.Contains("_spellAtkWait.Hold(p, ready, AtkNow)"), "wiring: the spell hold peeks the same subject as the attack roll");
        string sc = File.ReadAllText(Path.Combine(dir, "src", "Game", "GameBridge.Scenarios.cs"));
        Check(sc.Contains("_atkWait.Metrics(m)"), "wiring: the delay counter is in the bot's METRICS");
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
