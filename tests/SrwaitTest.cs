using System;
using System.Collections.Generic;
using System.IO;
using KingmakerCoop;

/// <summary>
/// Switch "srwait" (src/Srwait.cs): a joined copy's spell effect on a target with spell resistance waits for the host's
/// result. The rule, the order per subject, the pause, and the flow over the decision channel: player 2's own spell
/// reaches the check one round trip before the host's result; without the wait it rolls its own (the bug), with it it
/// takes the host's. Also three joined copies at once (4 players). Game-free, no ports.
/// </summary>
static class SrwaitTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[srwait] " + what); if (!ok) failed++; }

    public static int Run()
    {
        try { Rule(); Holds(); Order(); Pause(); Full(); Flow(false); Flow(true); FourPlayers(); Extra(false); Extra(true); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "SRWAIT PASSED" : "SRWAIT: " + failed + " FAILED");
        return failed;
    }

    static Func<string, bool> Set(HashSet<string> ready) { return s => ready.Contains(s); }

    static void Holds()
    {
        Check(SrWait.Holds(false, true, false) && SrWait.Holds(true, false, false), "held: a target with spell resistance here, and a dispel");
        Check(SrWait.Holds(false, false, true), "fourth review pass O3: a spell that allows spell resistance waits even when the target has none here yet (the host's buff may not have reached this copy)");
        Check(!SrWait.Holds(false, false, false), "a spell that allows no spell resistance on a target without it is not held");
    }

    static void Rule()
    {
        var w = new SrWait();
        Check(!w.Defer("a", true, new object(), 0) && w.Immediate == 1 && w.Waiting == 0, "the host's result already there: the effect runs at once");
        Check(!w.Defer(null, false, new object(), 0) && !w.Defer("a", false, null, 0), "no subject or nothing to run: never held");
        object x = new object();
        Check(w.Defer("a", false, x, 1.0) && w.Waiting == 1 && w.Held == 1, "no result: the effect waits");
        var ready = new HashSet<string>();
        Check(w.Due(Set(ready), 1.1).Count == 0 && w.Due(Set(ready), 1.3).Count == 0, "still no result: still waiting");
        ready.Add("a");
        var due = w.Due(Set(ready), 1.4);
        Check(due.Count == 1 && due[0].Payload == x && !due[0].TimedOut && w.Released == 1 && w.Waiting == 0, "the result comes: the effect is given back to run");
        Check(Math.Abs(w.LongestSeconds - 0.4) < 1e-9, "the wait is counted (0.4 s)");
        ready.Clear();
        w.Defer("b", false, new object(), 5.0);
        bool none = true;
        for (double t = 5.0; t < 5.0 + SrWait.MaxSeconds - 0.05; t += 0.1) if (w.Due(Set(ready), t).Count > 0) none = false;
        due = w.Due(Set(ready), 5.0 + SrWait.MaxSeconds + 0.01);
        Check(none && due.Count == 1 && due[0].TimedOut && w.TimedOut == 1, "no result for " + SrWait.MaxSeconds + " s: the effect runs anyway (its own roll, counted)");
        w.Limit = 3.0; w.Defer("c", false, new object(), 10.0);
        bool held = true; for (double t = 10.1; t < 12.9; t += 0.1) if (w.Due(Set(ready), t).Count > 0) held = false;
        Check(held && w.Due(Set(ready), 13.05).Count == 1, "a longer limit (slow link) holds longer, then lets go");
        w.Defer("d", false, new object(), 14.0);
        var gone = w.TakeAll(true);
        Check(gone.Count == 1 && w.Waiting == 0 && w.Dropped == 1, "a load drops what waits (counted)");
        Check(w.Report().Contains("held 4") && w.Report().Contains("timed out 2"), "report line (" + w.Report() + ")");
        var m = new Dictionary<string, double>(); w.Metrics(m);
        Check(m.ContainsKey("srwait.held") && m.ContainsKey("srwait.longest_ms"), "metrics keys");
    }

    static void Order()
    {
        var w = new SrWait();
        object a1 = "a1", a2 = "a2", b1 = "b1";
        w.Defer("a", false, a1, 0);
        Check(w.Defer("a", true, a2, 0.1), "a second effect of the same subject waits behind the first even when a result is there (it is the first one's)");
        w.Defer("b", false, b1, 0.1);
        var ready = new HashSet<string> { "a", "b" };
        var due = w.Due(Set(ready), 0.2);
        Check(due.Count == 2 && due[0].Payload == a1 && due[1].Payload == b1, "one per subject per frame, oldest first");
        due = w.Due(Set(ready), 0.21);
        Check(due.Count == 1 && due[0].Payload == a2 && w.Waiting == 0, "the next of the subject on the next frame");
    }

    /// <summary>Frames every 0.05 s from <paramref name="from"/> to <paramref name="to"/>; how many effects came back.</summary>
    static int Frames(SrWait w, HashSet<string> ready, double from, double to)
    {
        int n = 0;
        for (double t = from; t <= to + 1e-9; t += 0.05) n += w.Due(Set(ready), t).Count;
        return n;
    }

    static void Pause()
    {
        var w = new SrWait();
        var ready = new HashSet<string>();
        w.Defer("a", false, new object(), 0);
        Check(Frames(w, ready, 0.05, 0.5) == 0, "waiting half a second");
        // the game was paused for 10 s: no frames reached the queue
        Check(Frames(w, ready, 10.5, 11.4) == 0, "a pause does not count towards the wait");
        Check(Frames(w, ready, 11.45, 11.7) == 1, "the wait goes on after the pause and ends (1.5 s of frames in all)");
        w.Defer("b", false, new object(), 20);
        Check(w.Due(Set(ready), 19).Count == 0 && w.Waiting == 1 && Frames(w, ready, 19.05, 20.3) == 0 && Frames(w, ready, 20.35, 20.6) == 1,
            "a clock that went back starts the wait afresh");
    }

    static void Full()
    {
        var w = new SrWait();
        for (int i = 0; i < SrWait.MaxQueued; i++) w.Defer("s" + i, false, new object(), 0);
        Check(!w.Defer("x", false, new object(), 0) && w.Full == 1 && w.Waiting == SrWait.MaxQueued, "a full queue lets the next effect run at once (counted)");
    }

    /// <summary>
    /// Player 2's character casts three times at an enemy with spell resistance; its copy reaches each check one round trip
    /// (0.3 s) before the host's result arrives. Without the wait every check is the copy's own and every host result is
    /// late; with it every check uses the host's result.
    /// </summary>
    static void Flow(bool wait)
    {
        string tag = wait ? "with the wait: " : "without the wait: ";
        var host = new DecisionHost(); var store = new DecisionStore();
        var w = new SrWait();
        string subj = Spellres.Subject("p2char", "dryad", "ray");
        bool[] hostOvercame = { true, false, true };
        int used = 0, own = 0, matched = 0;
        var pending = new List<int>();
        double t = 0;
        var arriveAt = new SortedDictionary<double, int>();
        for (int cast = 0; cast < 3; cast++)
        {
            double castAt = cast * 2.0;
            arriveAt[castAt + 0.3] = cast;   // host runs the order and its result reaches this copy one round trip later
        }
        int nextCast = 0;
        for (t = 0; t < 8.0; t += 0.05)
        {
            t = Math.Round(t, 2);
            foreach (var kv in new List<KeyValuePair<double, int>>(arriveAt))
            {
                if (kv.Key > t + 1e-9) continue;
                arriveAt.Remove(kv.Key);
                host.Decide(Spellres.Domain, subj, Areadecide.Value(hostOvercame[kv.Value]), t);
                long e; List<DecisionItem> got;
                foreach (var msg in host.Flush(t, int.MaxValue)) { Decisions.Decode(msg, out e, out got); store.Arrive(e, got); }
            }
            // this copy's own cast reaches the target
            if (nextCast < 3 && t >= nextCast * 2.0 - 1e-9)
            {
                int c = nextCast++;
                bool held = wait && w.Defer(subj, store.Ready(Spellres.Domain, subj), c, t);
                if (!held) pending.Add(c);
            }
            if (wait) foreach (var en in w.Due(s => store.Ready(Spellres.Domain, s), t)) pending.Add((int)en.Payload);
            foreach (int c in pending)
            {
                var a = store.Ask(Spellres.Domain, subj, false, 0, t);
                if (a.Verdict == DecisionVerdict.Use) { used++; if (Areadecide.Parse(a.Value) == hostOvercame[c]) matched++; }
                else { own++; store.Own(Spellres.Domain, subj, a.Occ, Areadecide.Value(true)); }
            }
            pending.Clear();
        }
        if (wait) Check(used == 3 && matched == 3 && own == 0 && w.TimedOut == 0 && w.Held == 3, tag + "every check took the host's result for its own cast (used " + used + ", matched " + matched + ", own " + own + ")");
        else Check(own == 3 && used == 0, tag + "every check rolled its own: the host's result came late (the bug; own " + own + ")");
    }

    /// <summary>Four players: three joined copies each hold their own effect and each takes the host's result, in step.</summary>
    static void FourPlayers()
    {
        var host = new DecisionHost();
        var stores = new[] { new DecisionStore(), new DecisionStore(), new DecisionStore() };
        var waits = new[] { new SrWait(), new SrWait(), new SrWait() };
        string subj = Spellres.Subject("p3char", "golem", "ray");
        for (int i = 0; i < 3; i++) Check(waits[i].Defer(subj, stores[i].Ready(Spellres.Domain, subj), i, 0), "copy " + (i + 2) + " holds its effect");
        host.Decide(Spellres.Domain, subj, Areadecide.Value(false), 0.2);
        var msgs = host.Flush(0.2, int.MaxValue);
        foreach (var st in stores) { long e; List<DecisionItem> got; foreach (var msg in msgs) { Decisions.Decode(msg, out e, out got); st.Arrive(e, got); } }
        int agree = 0;
        for (int i = 0; i < 3; i++)
        {
            DecisionStore st = stores[i];
            var due = waits[i].Due(s => st.Ready(Spellres.Domain, s), 0.3);
            if (due.Count != 1) continue;
            var a = st.Ask(Spellres.Domain, subj, false, 0, 0.3);
            if (a.Verdict == DecisionVerdict.Use && Areadecide.Parse(a.Value) == false) agree++;
        }
        Check(agree == 3, "all three joined copies resisted the spell as the host did (" + agree + " of 3)");
    }

    /// <summary>
    /// Second PC run (2026-12-09): the joined copy made one spell resistance check the host never made (a ray that hit
    /// here and missed there), then both make the same checks, the host a trip later. Without the "sr" domain's drift rule
    /// every later effect waits the full time and rolls its own; with it (Session.DecideReset) the waiting effect takes
    /// the host's result after <see cref="AttackWait.DriftRun"/> such checks and the pair is in step from then on.
    /// </summary>
    static void Extra(bool rule)
    {
        string tag = rule ? "one extra check, drift rule on: " : "one extra check, drift rule off: ";
        var host = new DecisionHost(); var store = new DecisionStore();
        if (rule) store.SetDrift(Spellres.Domain, AttackWait.DriftRun, true);
        var w = new SrWait();
        string S = Spellres.Subject("p2char", "dryad", "missile");
        const int N = 10; const double Every = 3, Trip = 0.15, Dt = 1.0 / 60;
        var inflight = new List<KeyValuePair<double, DecisionItem>>();
        int right = 0, wrong = 0, own = 0; bool lastRight = true;
        for (int i = 0; i < N; i++)
        {
            double start = i * Every; object token = i; bool asked = false, acted = false, hostRan = i == 0;   // check 0: the host never makes it
            for (double t = start; t < start + Every - 1e-9; t += Dt)
            {
                if (!hostRan && t >= start + Trip) { host.Decide(Spellres.Domain, S, Areadecide.Value(i % 2 == 0), t); hostRan = true; }
                long e; List<DecisionItem> got;
                foreach (var m in host.Flush(t, int.MaxValue)) { Decisions.Decode(m, out e, out got); foreach (var x in got) inflight.Add(new KeyValuePair<double, DecisionItem>(t + Trip, x)); }
                for (int k = 0; k < inflight.Count; k++) if (inflight[k].Key <= t) { store.Arrive(inflight[k].Value); inflight.RemoveAt(k); k--; }
                bool go = false;
                if (!asked) { asked = true; go = !w.Defer(S, store.Ready(Spellres.Domain, S), token, t); }
                else if (!acted) foreach (var en in w.Due(x => store.Ready(Spellres.Domain, x), t)) if (en.Payload.Equals(token)) go = true;
                if (!go || acted) continue;
                acted = true;
                DecisionAnswer a = store.Ask(Spellres.Domain, S, false, 0, t);
                // this copy's own result differs from the host's result that the shifted count pairs it with (the drift rule
                // counts only late results that differ; with "1"/"0" values a run can be broken by a chance agreement)
                if (a.Verdict != DecisionVerdict.Use) { own++; store.Own(Spellres.Domain, S, a.Occ, Areadecide.Value(i % 2 == 0)); if (i == N - 1) lastRight = false; }
                else if (Areadecide.Parse(a.Value) == (i % 2 == 0)) right++;
                else { wrong++; if (i == N - 1) lastRight = false; }
            }
        }
        if (!rule) Check(right == 0 && own == N, tag + "the bug: every later check times out and rolls its own (right " + right + ", own " + own + ")");
        else Check(right >= N - AttackWait.DriftRun - 1 && lastRight && store.Counters(Spellres.Domain).Rebased == 1,
            tag + "after a few checks the waiting effect takes the host's result and the pair stays in step (right " + right + ", wrong " + wrong + ", own " + own + ")");
    }

    static void Wiring()
    {
        string dir = FindRoot();
        if (dir == null) { Console.WriteLine("info [srwait] source not found; wiring not checked"); return; }
        string g = File.ReadAllText(Path.Combine(dir, "src", "Game", "GameBridge.Srwait.cs"));
        string sp = File.ReadAllText(Path.Combine(dir, "src", "Game", "GameBridge.Spellres.cs"));
        string m = File.ReadAllText(Path.Combine(dir, "src", "Main.cs"));
        string b = File.ReadAllText(Path.Combine(dir, "src", "Game", "GameBridge.cs"));
        Check(m.Contains("typeof(Kingmaker.Controllers.AbilityExecutionProcess), \"DoApplyEffect\"") && m.Contains("\"SrWaitPrefix\""), "wiring: the hook on DoApplyEffect names its patch");
        Check(m.Contains("static bool SrWaitPrefix(Kingmaker.UnitLogic.Abilities.AbilityExecutionContext context, Kingmaker.Utility.TargetWrapper target, Kingmaker.UnitLogic.Abilities.Components.Base.AbilityApplyEffect applyEffect)")
            && m.Contains("!GameBridge.SrWaitHolds(context, target, applyEffect)"), "wiring: the patch takes the game's parameter names and never throws into the game");
        Check(g.Contains("FeatureSwitches.On(FeatureSwitches.SrHost)") && g.Contains("FeatureSwitches.On(FeatureSwitches.SrWait)") && g.Contains("SessionMode.Client"), "wiring: the hold needs both switches and a joined copy");
        Check(g.Contains("store.Ready(Spellres.Domain") && g.Contains("store.ReadySubjects(Dispelres.Domain") && !g.Contains("DecideStore.Ask("), "wiring: the hold only peeks (Ready); the rule alone takes the result");
        Check(g.Contains("UnitPartSpellResistance") && g.Contains("StickyTouch") && g.Contains("unit == caster"), "wiring: held only where the game makes a check with a possible roll");
        Check(g.Contains("context.SourceAbility") && sp.Contains("rule.Ability != null ? rule.Ability.AssetGuid"), "wiring: the hold and the rule name the same subject (the rule's Ability is the context's SourceAbility)");
        Check(g.Contains("_srWaitReplaying = true") && g.Contains("if (_srWaitReplaying"), "wiring: an effect run again is not held again");
        Check(b.Contains("SrWaitTick();") && b.Contains("SrWaitForget();"), "wiring: the queue is ticked every frame and emptied on a load");
        Check(sp.Contains("Spellres.IsNoRoll(a.Value) ? true"), "wiring: the host's NoRoll counts as overcome on a joined copy");
    }

    static string FindRoot()
    {
        string d = AppDomain.CurrentDomain.BaseDirectory;
        for (int i = 0; i < 6 && d != null; i++) { if (File.Exists(Path.Combine(d, "src", "Srwait.cs"))) return d; d = Path.GetDirectoryName(d); }
        d = Directory.GetCurrentDirectory();
        for (int i = 0; i < 6 && d != null; i++) { if (File.Exists(Path.Combine(d, "src", "Srwait.cs"))) return d; d = Path.GetDirectoryName(d); }
        return null;
    }
}
