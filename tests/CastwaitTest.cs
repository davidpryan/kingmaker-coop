using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Switch "castwait" (src/Castwait.cs; gap "cast.fizzle" of docs/sync-lessons.md): a joined player's own cast waits for the host's verdict.</summary>
static class CastwaitTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[castwait] " + what); if (!ok) failed++; }

    const string D = CastWait.Domain;
    static void Feed(DecisionHost h, DecisionStore s, double now) { long e; List<DecisionItem> got; foreach (var m in h.Flush(now, int.MaxValue)) { Decisions.Decode(m, out e, out got); s.Arrive(e, got); } }
    static List<object> Settle(CastWait w, DecisionStore s, double now)
    {
        return w.Settle(sub => s.Ready(D, sub), sub => { var a = s.Ask(D, sub, false, 0, now); return a.Verdict == DecisionVerdict.Use ? a.Value : null; }, now);
    }

    public static int Run() {
        try { Roles(); Flow(); Order(); Timeout(); LostHereAndLoad(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CASTWAIT PASSED" : "CASTWAIT: " + failed + " FAILED");
        return failed;
    }

    static void Roles()
    {
        Check(CastWait.Subject("u-val", "g-bolt") == "u-val|g-bolt" && CastWait.Subject(null, "g") == null, "a subject is caster|ability");
        Check(CastWait.HostAnswers(true, true, 4, 2, 0, false) && CastWait.HostAnswers(true, true, 4, 3, 0, false), "the host answers for every joined player's casters (players 2 and 3 of four)");
        Check(!CastWait.HostAnswers(true, true, 4, 0, 0, false), "not for its own (no joined copy runs those early)");
        Check(!CastWait.HostAnswers(true, true, 1, 2, 0, false) && !CastWait.HostAnswers(false, true, 3, 2, 0, false) && !CastWait.HostAnswers(true, true, 3, 2, 0, true), "not alone, not switched off, not in a cutscene");
        Check(CastWait.JoinedHolds(true, true, 2, 2, false) && !CastWait.JoinedHolds(true, true, 3, 2, false), "a joined copy holds only its own player's casters, not another joined player's");
        Check(CastWait.JoinedPasses(true, true, 3, 2, 0, false) && !CastWait.JoinedPasses(true, true, 2, 2, 0, false) && !CastWait.JoinedPasses(true, true, 0, 2, 0, false)
            && !CastWait.JoinedPasses(false, true, 3, 2, 0, false) && !CastWait.JoinedPasses(true, true, 3, 2, 0, true),
            "sync review: a joined copy passes (counts without waiting) another joined player's casts, not its own, not the host's, not switched off or in a cutscene");
        {
            // four players: Ann's wizard casts five times, then the wizard goes to Bo. Bo's copy passed each of Ann's casts,
            // so his first own cast takes the host's sixth answer, not Ann's first (mutation twin castwait_others_not_counted).
            var host = new DecisionHost(); var bo = new DecisionStore();
            const string subj = "u-wiz|fireball";
            for (int i = 0; i < 5; i++)
            {
                host.Decide(CastWait.Domain, subj, i == 0 ? CastWait.Lost : CastWait.Went, 0);
                if (CastWait.JoinedPasses(true, true, 2, 3, 0, false)) bo.Pass(CastWait.Domain, subj);   // Ann (player 2) owns it; Bo is player 3
            }
            host.Decide(CastWait.Domain, subj, CastWait.Lost, 0);   // after the hand-over: Bo's first own cast, lost on the host
            foreach (var m in host.Flush(0, int.MaxValue)) { long epoch; List<DecisionItem> items; if (Decisions.Decode(m, out epoch, out items)) bo.Arrive(epoch, items); }
            DecisionAnswer a = bo.Ask(CastWait.Domain, subj, false, 0, 0);
            Check(a.Verdict == DecisionVerdict.Use && a.Occ == 5 && a.Value == CastWait.Lost, "four players: after a hand-over the new owner's first cast takes the host's answer for it, not the old owner's first (" + a.Verdict + " #" + a.Occ + " " + a.Value + ")");
        }
        Check(CastWait.Answer(true) == CastWait.Went && CastWait.Answer(false) == CastWait.Lost, "the host's answer follows RuleCastSpell.Success");
    }

    static void Flow()
    {
        var host = new DecisionHost(); var store = new DecisionStore(); var w = new CastWait();
        object castA = new object(), castB = new object();
        string sub = CastWait.Subject("u-val", "g-bolt");
        w.Started(sub, castA, 0);
        Check(w.Holds(castA, "fx1") && w.Holds(castA, "fx2") && w.HeldEffects == 2, "the effects of a cast with no verdict wait");
        Check(!w.Holds(new object(), "fx") , "an effect of a cast that is not ours goes on");
        Check(Settle(w, store, 0.1).Count == 0 && w.VerdictOf(castA) == null, "no answer yet: still waiting");
        host.Decide(D, sub, CastWait.Lost, 0.2); Feed(host, store, 0.2);
        var run = Settle(w, store, 0.3);
        Check(run.Count == 0 && w.VerdictOf(castA) == CastWait.Lost && w.EffectsDropped == 2, "the host lost the spell: its held effects are dropped, nothing lands here");
        Check(w.Holds(castA, "late-projectile") && w.EffectsDropped == 3, "a late effect of the lost cast is dropped too");
        w.Started(sub, castB, 1);
        w.Holds(castB, "fxB");
        host.Decide(D, sub, CastWait.Went, 1.1); Feed(host, store, 1.1);
        run = Settle(w, store, 1.2);
        Check(run.Count == 1 && (string)run[0] == "fxB" && w.VerdictOf(castB) == CastWait.Went, "the next cast went through on the host: its effect runs");
        Check(!w.Holds(castB, "fxB2"), "and its later effects go on at once");
    }

    static void Order()
    {
        var host = new DecisionHost(); var store = new DecisionStore(); var w = new CastWait();
        object c1 = new object(), c2 = new object(), other = new object();
        string sub = CastWait.Subject("u-val", "g-bolt"), sub2 = CastWait.Subject("u-amiri", "g-rage");
        w.Started(sub, c1, 0); w.Started(sub, c2, 0.1); w.Started(sub2, other, 0.1);
        host.Decide(D, sub, CastWait.Went, 0.2); host.Decide(D, sub, CastWait.Lost, 0.2); host.Decide(D, sub2, CastWait.Lost, 0.2); Feed(host, store, 0.2);
        Settle(w, store, 0.3);
        Check(w.VerdictOf(c1) == CastWait.Went && w.VerdictOf(c2) == null && w.VerdictOf(other) == CastWait.Lost, "one cast per subject and frame, in order; other subjects at the same time");
        Settle(w, store, 0.31);
        Check(w.VerdictOf(c2) == CastWait.Lost, "the second cast of the subject takes the second answer");
    }

    static void Timeout()
    {
        var host = new DecisionHost(); var store = new DecisionStore(); var w = new CastWait();
        object c1 = new object(), c2 = new object();
        string sub = CastWait.Subject("u-val", "g-bolt");
        w.Started(sub, c1, 0); w.Holds(c1, "fx");
        bool heldBefore = true; var run = new List<object>();
        for (int i = 1; i <= 16; i++) { var r = Settle(w, store, i * 0.1); if (i < 14 && r.Count > 0) heldBefore = false; run.AddRange(r); }
        Check(heldBefore, "within the wait (frames every 0.1 s): held");
        Check(run.Count == 1 && w.VerdictOf(c1) == "own" && w.TimedOut == 1, "no answer after the wait: this copy's own outcome stands (the effect runs)");
        host.Decide(D, sub, CastWait.Lost, 2); Feed(host, store, 2);   // the late answer of the first cast
        host.Decide(D, sub, CastWait.Went, 2.1); Feed(host, store, 2.1);
        w.Started(sub, c2, 2.2);
        Settle(w, store, 2.3);
        Check(w.VerdictOf(c2) == CastWait.Went, "a late answer does not shift the next cast's: it takes its own answer (counts stay with the host's)");
        var w2 = new CastWait(); object p = new object();
        w2.Started(sub, p, 10);
        Settle(w2, new DecisionStore(), 10.1);
        Settle(w2, new DecisionStore(), 20);   // a pause of ten seconds (no frames)
        Check(w2.VerdictOf(p) == null, "time the game did not run (a pause) does not count towards the wait");
    }

    static void LostHereAndLoad()
    {
        var host = new DecisionHost(); var store = new DecisionStore(); var w = new CastWait();
        string sub = CastWait.Subject("u-val", "g-bolt");
        w.LostHere(sub, 0);
        object c2 = new object();
        w.Started(sub, c2, 0.1);
        host.Decide(D, sub, CastWait.Lost, 0.2); host.Decide(D, sub, CastWait.Went, 0.2); Feed(host, store, 0.2);
        Settle(w, store, 0.3); Settle(w, store, 0.31);
        Check(w.VerdictOf(c2) == CastWait.Went, "a cast lost here through cast.fizzle takes the host's 'lost', so the next cast gets its own answer");
        object c3 = new object();
        w.Started(sub, c3, 1); w.Holds(c3, "fx");
        Check(w.TakeAll(true).Count == 0 && w.Waiting == 0 && w.HeldEffects == 0, "a load drops what waits");
        object c4 = new object();
        w.Started(sub, c4, 2); w.Holds(c4, "fx4");
        var left = w.TakeAll(false);
        Check(left.Count == 1 && (string)left[0] == "fx4", "the session ended: held effects run here");
        for (int i = 0; i < CastWait.MaxCasts + 1; i++) w.Started(sub, new object(), 3);
        Check(w.Full == 1 && w.Waiting == CastWait.MaxCasts, "at most MaxCasts wait; one more is not held");
        Check(w.Report().Contains("castwait casts"), "the report line");
    }
}
