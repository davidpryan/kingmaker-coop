using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #369: attack rolls on the decision channel (tape, replay, pairing, comparison) and the visible-effect hold. No ports.</summary>
static class AttackrollTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[attackroll] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Wire(); Replay(); Channel(); Late(); Compare(); Hold(); HoldExpire(); Switches(); Wiring(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "ATTACKROLL PASSED" : "ATTACKROLL: " + failed + " FAILED");
        return failed;
    }

    static List<Attackroll.Draw> T(params int[] diceValue)
    {
        var l = new List<Attackroll.Draw>();
        for (int i = 0; i + 1 < diceValue.Length; i += 2) l.Add(new Attackroll.Draw(diceValue[i], 1, diceValue[i + 1]));
        return l;
    }

    static void Wire()
    {
        var tape = T(100, 45, 100, 12, 20, 17);
        tape.Add(new Attackroll.Draw(6, 2, 7));
        string v = Attackroll.Encode(tape, Attackroll.Crit);
        Check(v == "100=45,100=12,20=17,6*2=7|crit", "encode: draws in order, several dice marked, outcome last (" + v + ")");
        List<Attackroll.Draw> back; string outcome;
        Check(Attackroll.Decode(v, out back, out outcome) && outcome == "crit" && back.Count == 4 && back[3].Rolls == 2 && back[3].Value == 7 && back[0].Dice == 100,
            "decode: the reverse");
        Check(Attackroll.Decode("|miss", out back, out outcome) && back.Count == 0 && outcome == "miss", "decode: no draws (an automatic hit or miss)");
        Check(!Attackroll.Decode("20=x|hit", out back, out outcome) && !Attackroll.Decode("20=3", out back, out outcome) && !Attackroll.Decode(null, out back, out outcome) && !Attackroll.Decode("=3|hit", out back, out outcome),
            "decode: anything unreadable is refused");
        var lots = new List<Attackroll.Draw>();
        for (int i = 0; i < 20; i++) lots.Add(new Attackroll.Draw(100, 1, 99));
        Check(Attackroll.Encode(lots, "hit") == null, "encode: a tape longer than one decision value is null (the host then sends a skip)");
        Check(Attackroll.Subject("a", "b") == "a>b" && Attackroll.Subject(new string('x', 300), "t").Length == Decisions.MaxSubject, "subject: attacker>target, cut to the channel's limit");
        Check(Attackroll.Subject("a", "b", false) == "a>b" && Attackroll.Subject("a", "b", true) == "a>b" + Attackroll.OpportunityMark
            && Attackroll.Subject(new string('x', 300), "t", true).EndsWith(Attackroll.OpportunityMark) && Attackroll.Subject(new string('x', 300), "t", true).Length == Decisions.MaxSubject,
            "subject: an attack of opportunity is counted apart from the swings, its mark survives the cut");
        // full suite 2026-12-09: an attack of opportunity only this copy made no longer shifts the pair's swings
        var aooStore = new DecisionStore();
        string swing = Attackroll.Subject("P2", "E", false), aoo = Attackroll.Subject("E", "P2", true), aooBack = Attackroll.Subject("E", "P2", false);
        aooStore.Arrive(new DecisionItem { Domain = Attackroll.Domain, Subject = aooBack, Occ = 0, Value = "20=11|hit", Seq = 0 });
        DecisionAnswer extra = aooStore.Ask(Attackroll.Domain, aoo, false, 0, 0);   // the joined copy's own AoO: nothing from the host
        DecisionAnswer next = aooStore.Ask(Attackroll.Domain, aooBack, false, 0, 0);
        Check(extra.Verdict == DecisionVerdict.RollOwn && next.Verdict == DecisionVerdict.Use && next.Value == "20=11|hit" && swing != aooBack,
            "subject: a one-sided attack of opportunity rolls its own and the enemy's next swing still takes the host's first result");
        Check(Attackroll.Agree("hit", "hit") && Attackroll.Agree("mirror", "hit") && Attackroll.Agree("crit", "mirror") && !Attackroll.Agree("hit", "miss") && !Attackroll.Agree("concealment", "hit") && !Attackroll.Agree("mirror", "miss"),
            "agree: same outcome, or a mirror image against a landed hit (the image is mirrorhost's)");
    }

    static void Replay()
    {
        var t = new AttackTape(T(100, 45, 20, 17), "hit");
        int v;
        Check(t.Next(100, 1, out v) && v == 45 && t.Next(20, 1, out v) && v == 17, "replay: each draw answered from the host's tape in order");
        Check(!t.Next(20, 1, out v) && t.Off, "replay: a draw beyond the tape is the copy's own, and the rest is off tape");
        var u = new AttackTape(T(20, 17), "hit");
        Check(!u.Next(100, 1, out v) && u.Off && !u.Next(20, 1, out v), "replay: another die kind than recorded (a concealment here only): off tape from there on");
        var w = new AttackTape(T(20, 17, 20, 3), "crit");
        w.Next(20, 1, out v);
        Check(w.Unused && !w.Off, "replay: draws the host made and this copy never did are told (unused)");
        var rec = new AttackTape();
        rec.Note(20, 1, 11); rec.Note(20, 1, 4);
        Check(Attackroll.Encode(rec.Draws, "miss") == "20=11,20=4|miss" && !rec.Next(20, 1, out v), "record: the host's tape is what the game drew; a recording tape answers nothing");
    }

    // The host decides three attacks of one pair and one of another, in one frame; the joined copy reaches them in
    // another order across the pairs: each is paired with its own occurrence.
    static void Channel()
    {
        var host = new DecisionHost();
        var store = new DecisionStore();
        string ab = Attackroll.Subject("A", "B"), ba = Attackroll.Subject("B", "A");
        host.Decide(Attackroll.Domain, ab, Attackroll.Encode(T(20, 5), "miss"), 0);
        host.Decide(Attackroll.Domain, ab, Attackroll.Encode(T(20, 20, 20, 15), "crit"), 0);
        host.Decide(Attackroll.Domain, ba, Attackroll.Encode(T(100, 10, 20, 12), "concealment"), 0);
        host.Decide(Attackroll.Domain, ab, Attackroll.Encode(T(20, 14), "hit"), 0);
        foreach (var m in host.Flush(0, Decisions.DefaultFrameBytes)) { long e; List<DecisionItem> items; Decisions.Decode(m, out e, out items); store.Arrive(e, items); }
        var got = new List<string>();
        foreach (string s in new[] { ba, ab, ab, ab })
        {
            DecisionAnswer a = store.Ask(Attackroll.Domain, s, false, 0, 1);
            List<Attackroll.Draw> tape; string outcome;
            got.Add(a.Verdict == DecisionVerdict.Use && Attackroll.Decode(a.Value, out tape, out outcome) ? outcome : "own");
        }
        Check(string.Join(",", got.ToArray()) == "concealment,miss,crit,hit", "channel: each attack gets the host's result for the same pair and occurrence (" + string.Join(",", got.ToArray()) + ")");
        Check(store.Counters(Attackroll.Domain).Used == 4 && store.Counters(Attackroll.Domain).Own == 0, "channel: used 4, own 0");
    }

    // Player 2's own attack: the joined copy swings first (cannot wait), the host's result comes after.
    static void Late()
    {
        var host = new DecisionHost();
        var store = new DecisionStore();
        string s = Attackroll.Subject("P2", "E");
        DecisionAnswer a = store.Ask(Attackroll.Domain, s, false, 0, 0);
        Check(a.Verdict == DecisionVerdict.RollOwn, "late: nothing there, cannot wait: the copy rolls its own");
        store.Own(Attackroll.Domain, s, a.Occ, Attackroll.Encode(T(20, 9), "miss"));
        DecisionAnswer b = store.Ask(Attackroll.Domain, s, false, 0, 0);
        store.Own(Attackroll.Domain, s, b.Occ, Attackroll.Encode(T(20, 12), "hit"));
        host.Decide(Attackroll.Domain, s, Attackroll.Encode(T(20, 9), "miss"), 0);
        host.Decide(Attackroll.Domain, s, Attackroll.Encode(T(20, 2), "miss"), 0);
        host.Decide(Attackroll.Domain, s, Attackroll.Encode(T(20, 18), "hit"), 0);
        foreach (var m in host.Flush(0, Decisions.DefaultFrameBytes)) { long e; List<DecisionItem> items; Decisions.Decode(m, out e, out items); store.Arrive(e, items); }
        var c = store.Counters(Attackroll.Domain);
        Check(c.LateSame == 1 && c.LateDiffers == 1, "late: both late results compared and dropped (same 1, differs 1)");
        DecisionAnswer n = store.Ask(Attackroll.Domain, s, false, 0, 0);
        List<Attackroll.Draw> tape; string outcome;
        Check(n.Verdict == DecisionVerdict.Use && Attackroll.Decode(n.Value, out tape, out outcome) && tape[0].Value == 18, "late: the third attack gets the host's third result, never a late one");
    }

    static void Compare()
    {
        var c = new AttackCompare();
        c.Own("A", "B", "hit", true); c.Own("A", "B", "miss", true); c.Host("C", "D", "crit");
        c.Host("A", "B", "hit"); c.Host("A", "B", "hit"); c.Own("C", "D", "crit", true); c.Own("A", "B", "mirror", true);
        Check(c.Compared == 3 && c.Agreed == 2 && c.Differs == 1 && c.Unpaired(false) == 1, "compare: paired per attacker/target in order on either side first (" + c.Report() + ")");
        string why;
        Check(!c.Pass(1, out why) && why.Contains("differ"), "compare: a difference in an attack from the host's dice fails the scenario check");
        c.Reset();
        Check(!c.Pass(1, out why) && c.Compared == 0, "compare: reset; nothing paired fails too");
        c.Host("A", "B", "mirror"); c.Own("A", "B", "hit", true);
        c.Own("P", "E", "miss", false); c.Host("P", "E", "hit"); c.Own("P", "E", "hit", false); c.Host("P", "E", "hit");
        Check(c.Pass(1, out why) && c.OwnCompared == 2 && c.OwnAgreed == 1, "compare: attacks rolled here are counted apart and never fail the check (" + c.Report() + ")");
        Check(c.Report().Contains("own attack results agreed with the host's 1 of 2"), "compare: the issue's report line");
        // PC run q930005 (2026-12-10): "4 of 40 differ" while every result here was the host's for its occurrence
        // (outcomeDiffers 0). The host's attacks of opportunity and its swings of the same attacker and target were paired
        // in one queue: here the swing came before the attack of opportunity, and one attack of opportunity was never
        // made here. Paired apart (the host's line marks it, Stat "aoo"), nothing differs.
        c.Reset();
        c.Host("V", "K", "hit", true); c.Host("V", "K", "miss"); c.Host("V", "K", "miss", true); c.Host("V", "K", "hit");
        c.Own("V", "K", "miss", true); c.Own("V", "K", "hit", true, true); c.Own("V", "K", "hit", true);
        Check(c.Compared == 3 && c.Differs == 0 && c.Unpaired(true) == 1, "compare: attacks of opportunity are paired apart from swings; one never made here shifts nothing (" + c.Report() + ")");
        Check(Attackroll.OpportunityStat == "aoo" && Attackroll.Subject("V", "K", true) != Attackroll.Subject("V", "K"), "compare: the mark and the key");
        for (int i = 0; i < AttackCompare.MaxWaiting + 10; i++) c.Own("X", "Y", "hit", true);
        Check(c.Unpaired(false) <= AttackCompare.MaxWaiting, "compare: unpaired results are capped");
    }

    static void Hold()
    {
        var h = new VisibleHold();
        string k = VisibleHold.KillKey("u1"), b = VisibleHold.BuffKey("u1", "g");
        Check(h.Hold(k, "u1", 10) && !h.Hold(k, "u1", 10.1) && h.Hold(b, "u1", 10) && h.Held == 2, "hold: a key is held once");
        Check(h.Host(b, false, 10.1) == VisibleHold.Verdict.None && h.IsHeld(b), "hold: a correction right after the hold may not know it yet: no revert");
        Check(h.Host(k, true, 10.1) == VisibleHold.Verdict.Confirmed && !h.IsHeld(k), "hold: the host has it: confirmed, let through at once");
        Check(h.Host(b, false, 10.7) == VisibleHold.Verdict.Reverted && !h.IsHeld(b), "hold: the host does not have it in a later correction: reverted, never shown");
        Check(h.Held == 2 && h.Released == 2 && h.Confirmed == 1 && h.Reverted == 1, "hold: counters (" + h.Report() + ")");
        Check(h.Host("nothing", true, 11) == VisibleHold.Verdict.None, "hold: a key not held is not counted");
    }

    static void HoldExpire()
    {
        var h = new VisibleHold();
        h.Hold(VisibleHold.KillKey("a"), "a", 0); h.Hold(VisibleHold.BuffKey("b", "g"), "b", 1);
        Check(h.Expire(1).Count == 0 && h.Expire(VisibleHold.MaxSeconds).Count == 1 && h.TimedOut == 1 && h.Released == 1, "expire: a hold without an answer is let through after " + VisibleHold.MaxSeconds + " s");
        Check(h.KeysOf("b").Count == 1 && h.KeysOf("a").Count == 0, "expire: the rest stay, by unit");
        for (int i = 0; i < VisibleHold.Cap + 5; i++) h.Hold("k" + i, "x", 2);
        Check(h.Count == VisibleHold.Cap && h.Refused == 6, "hold: the book is capped; beyond it effects are shown at once and counted");
        h.Clear();
        Check(h.Count == 0, "hold: cleared on a load");
    }

    static void Switches()
    {
        var a = FeatureSwitches.Find(FeatureSwitches.AttackHost);
        var v = FeatureSwitches.Find(FeatureSwitches.VisibleHold);
        Check(a != null && a.OptIn && a.On && v != null && v.OptIn && v.On, "switches: attackhost and visiblehold are opt-in, on by default (2026-12-06)");
        Check(FeatureSwitches.BothCopies.Contains(FeatureSwitches.AttackHost) && !FeatureSwitches.BothCopies.Contains(FeatureSwitches.VisibleHold), "switches: attackhost must match on both copies; visiblehold is the joined copy's own");
    }

    static string Src(string rel)
    {
        foreach (string root in new[] { ".", "..", "../.." })
        {
            string p = Path.Combine(root, rel);
            if (File.Exists(p)) return File.ReadAllText(p);
        }
        return null;
    }

    static void Wiring()
    {
        string g = Src("src/Game/GameBridge.Attackroll.cs"), m = Src("src/Main.cs"), core = Src("src/Game/GameBridge.cs");
        if (g == null || m == null || core == null) { Check(false, "wiring: sources not found here (run the suite from the repository)"); return; }
        Check(g.Contains("DecideStore.Ask(Attackroll.Domain") && g.Contains(", false, 0,"), "wiring: the joined copy never holds a swing (canWait false)");
        Check(m.Contains("\"AttackDicePrefix\"") && m.Contains("\"AttackRollPrefix\"") && m.Contains("\"VholdLifePrefix\"") && m.Contains("\"VholdBuffPrefix\""), "wiring: the four hooks are installed");
        Check(core.Contains("VholdKillAnswer(") && core.Contains("VholdBuffAnswer(") && core.Contains("VholdBuffBypass"), "wiring: the correction loop answers the held deaths and buffs, and its own buff adds are not held");
    }
}
