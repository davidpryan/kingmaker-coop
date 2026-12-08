using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Blueprint scan 2026-12-08, switch "d20chance": the host's chance draw of ModifyD20 (game-free parts).</summary>
static class D20chanceTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[d20chance] " + what); if (!ok) failed++; }
    static void Feed(DecisionHost h, DecisionStore s, double now) { long e; List<DecisionItem> got; foreach (var m in h.Flush(now, int.MaxValue)) { Decisions.Decode(m, out e, out got); s.Arrive(e, got); } }

    public static int Run() {
        try { Basics(); Channel(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "D20CHANCE PASSED" : "D20CHANCE: " + failed + " FAILED");
        return failed;
    }

    static void Basics()
    {
        Check(D20chance.Subject("u1", "LanternKingCursePartyEffectBuffStack4") == "u1|LanternKingCursePartyEffectBuffStack4", "subject: roller's host id and buff name");
        Check(D20chance.Subject(null, null) == "|" && D20chance.Subject("a", "x") != D20chance.Subject("b", "x") && D20chance.Subject("a", "x") != D20chance.Subject("a", "y"), "subjects differ by unit and by buff");
        Check(D20chance.Value(true) == "1" && D20chance.Value(false) == "0", "values");
        Check(D20chance.Parse("1") == true && D20chance.Parse("0") == false && D20chance.Parse("2") == null && D20chance.Parse(null) == null && D20chance.Parse("") == null, "parse: only 1 and 0");
        Check(D20chance.PlanFor("1") == D20chance.Plan.ForceApply, "host applied: the joined copy applies without its own draw");
        Check(D20chance.PlanFor("0") == D20chance.Plan.Skip, "host did not apply: the component is skipped");
        Check(D20chance.PlanFor(null) == D20chance.Plan.OwnDraw && D20chance.PlanFor("x") == D20chance.Plan.OwnDraw, "no usable answer: own draw");
        Check(D20chance.Report(5, 4, 1, 3, 1).Contains("sent 5") && D20chance.Report(5, 4, 1, 3, 1).Contains("own draws 1"), "report line");
        Check(D20chance.Line("Valerie", "B", true).Contains("replaced") && D20chance.Line("Valerie", "B", false).Contains("stays"), "log line");
        Check(FeatureSwitches.On(FeatureSwitches.D20Chance), "switch is on by default like the other former opt-ins");
    }

    static void Channel()
    {
        var h = new DecisionHost(); var s = new DecisionStore();
        string sub = D20chance.Subject("u1", "CurseB");
        h.Decide(Decisions.D20Chance, sub, "1", 0); h.Decide(Decisions.D20Chance, sub, "0", 0); h.Decide(Decisions.D20Chance, sub, "0", 0);
        Feed(h, s, 0.1);
        var a = s.Ask(Decisions.D20Chance, sub, false, 0, 0.2); var b = s.Ask(Decisions.D20Chance, sub, false, 0, 0.2); var c = s.Ask(Decisions.D20Chance, sub, false, 0, 0.2);
        Check(a.Verdict == DecisionVerdict.Use && a.Value == "1" && D20chance.PlanFor(a.Value) == D20chance.Plan.ForceApply, "first roll: the host's 1");
        Check(b.Verdict == DecisionVerdict.Use && D20chance.PlanFor(b.Value) == D20chance.Plan.Skip && c.Value == "0", "next rolls pair in order: 0, 0");
        var d = s.Ask(Decisions.D20Chance, sub, false, 0, 0.3);
        Check(d.Verdict != DecisionVerdict.Use && D20chance.PlanFor(d.Value) == D20chance.Plan.OwnDraw, "a run the host did not send: own draw");
        s.Own(Decisions.D20Chance, sub, d.Occ, "1");
        h.Decide(Decisions.D20Chance, sub, "1", 0.4); Feed(h, s, 0.5);
        var other = s.Ask(Decisions.D20Chance, D20chance.Subject("u2", "CurseB"), false, 0, 0.6);
        Check(other.Verdict != DecisionVerdict.Use, "another unit's rolls are counted apart");
    }
}
