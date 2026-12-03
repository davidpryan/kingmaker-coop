using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Thread "combatcheck" (step 1 of #368, #324 item 1, #216 step 3): the report-only texts for area effects, party buffs and stealth. No ports, no game.</summary>
static class CombatprintTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[combatprint] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Ends(); Buffs(); Areas(); Lists(); Clock(); Keys(); Summary(); Leaves(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "COMBATPRINT PASSED" : "COMBATPRINT: " + failed + " FAILED");
        return failed;
    }

    static Combatprint.BuffEntry B(string name, double end, int rank = 1, string caster = "self") { return new Combatprint.BuffEntry { Name = name, EndSeconds = end, Rank = rank, Caster = caster }; }
    static Combatprint.AreaEntry A(string name, string caster, double end, int inside) { return new Combatprint.AreaEntry { Name = name, Caster = caster, EndSeconds = end, Inside = inside }; }

    static void Ends()
    {
        Check(Combatprint.EndRound(0) == "0" && Combatprint.EndRound(5.99) == "0" && Combatprint.EndRound(6) == "1" && Combatprint.EndRound(3600) == "600", "end rounds are whole 6 s rounds of game time");
        Check(Combatprint.EndRound(-1) == "perm" && Combatprint.EndRound(double.NaN) == "perm" && Combatprint.EndRound(double.PositiveInfinity) == "perm", "no end is \"perm\"");
    }

    static void Buffs()
    {
        var a = new List<Combatprint.BuffEntry> { B("Bless", 120), B("Poison", 90, 3, "Spider"), B("Rage", -1) };
        var b = new List<Combatprint.BuffEntry> { B("Rage", -1), B("Bless", 121), B("Poison", 95, 3, "Spider") };
        string t = Combatprint.BuffEnds(a);
        Check(t == "3 Bless@20,Poison*3@15,Rage@perm", "bufft: sorted, rank above 1, end round (" + t + ")");
        Check(Combatprint.BuffEnds(b) == t, "the order and seconds inside the same round do not matter");
        Check(Combatprint.BuffEnds(new[] { B("Bless", 126) }) != Combatprint.BuffEnds(new[] { B("Bless", 120) }), "another rolled duration: another text");
        Check(Combatprint.BuffEnds(new[] { B("Poison", 90, 2) }) != Combatprint.BuffEnds(new[] { B("Poison", 90, 3) }), "another stack: another text");
        Check(Combatprint.BuffEnds(new[] { B("Bless", 120), B("Bless", 120) }) == "2 Bless@20 x2", "two equal instances are written once with x2");
        Check(Combatprint.BuffEnds(null) == "0" && Combatprint.BuffEnds(new Combatprint.BuffEntry[0]) == "0", "no buffs is 0");
        string c = Combatprint.BuffCasters(a);
        Check(c == "3 Bless<self,Poison<Spider,Rage<self", "buffc: name and caster (" + c + ")");
        Check(Combatprint.BuffCasters(new[] { B("Bless", 1, 1, "Valerie") }) != Combatprint.BuffCasters(new[] { B("Bless", 1, 1, "self") }), "a copied buff (caster self) differs from the host's (#324 item 1)");
        Check(Combatprint.BuffCasters(new[] { B("Bless", 1, 1, null) }) == "1 Bless<none", "no caster is none");
    }

    static void Areas()
    {
        string t = Combatprint.Areas(new[] { A("WebArea", "Linzi", 66, 2), A("GreaseArea", "Goblin", -1, 0) });
        Check(t == "2 GreaseArea<Goblin@perm in0,WebArea<Linzi@11 in2", "areas: name, caster, end round, units inside (" + t + ")");
        Check(Combatprint.Areas(new[] { A("WebArea", "Linzi", 66, 1) }) != Combatprint.Areas(new[] { A("WebArea", "Linzi", 66, 2) }), "another unit inside: another text");
        Check(Combatprint.Areas(null) == "0", "no areas is 0");
        Check(Combatprint.Areas(new[] { A("A", "x", 1, -3) }) == "1 A<x@0 in0", "a negative count is written as 0");
        Check(Combatprint.Clean("a,b c@d<e;f:g#h*i") == "a_b_c_d_e_f_g_h_i" && Combatprint.Clean(null) == "?" && Combatprint.Clean(new string('x', 50)).Length == Combatprint.NameMax, "names lose the format's separators and are cut");
    }

    static void Lists()
    {
        var many = new List<string>(); for (int i = 0; i < 9; i++) many.Add("b" + i);
        string t = Combatprint.List(many);
        Check(t.StartsWith("9 #") && t.EndsWith(",+3") && t.Contains("b0") && !t.Contains("b8"), "over MaxShown: count, hash, the first ones and +rest (" + t + ")");
        var other = new List<string>(many); other[8] = "c8";
        Check(Combatprint.List(other) != t, "a difference past the shown ones still changes the hash");
        many.Reverse();
        Check(Combatprint.List(many) == t, "the hash is order-free");
    }

    static void Clock()
    {
        Check(Combatprint.ClockOnly("2 Bless@20,Haste@30", "2 Bless@21,Haste@30"), "one round apart is a clock difference");
        Check(!Combatprint.ClockOnly("2 Bless@20,Haste@30", "2 Bless@22,Haste@30"), "two rounds apart is not");
        Check(!Combatprint.ClockOnly("1 Bless@20", "2 Bless@20,Haste@30"), "another buff is not");
        Check(!Combatprint.ClockOnly("1 Bless@20", "1 Bless@perm"), "perm against a round is not");
        Check(Combatprint.ClockOnly("1 WebArea<Linzi@11 in2", "1 WebArea<Linzi@12 in2"), "areas: one round apart with the same units inside");
        Check(!Combatprint.ClockOnly("1 WebArea<Linzi@11 in2", "1 WebArea<Linzi@12 in1"), "areas: other units inside is not");
        Check(!Combatprint.ClockOnly("9 #12345678 a@1,+3", "9 #87654321 a@2,+3"), "cut lists are never called clock-only");
        Check(!Combatprint.ClockOnly("0", "0") && !Combatprint.ClockOnly(null, "0"), "equal or missing texts are not");
        Check(!Combatprint.ClockOnly("hidden", "no") && !Combatprint.ClockOnly("0", "1 Bless@20"), "stealth words and an empty list against one are not");
    }

    static void Keys()
    {
        Check(Combatprint.Kind("info.areas") == "areas" && Combatprint.Kind("info.party.Valerie.bufft") == "bufft" && Combatprint.Kind("info.party.Valerie.buffc") == "buffc"
            && Combatprint.Kind("info.party.Valerie.stealth") == "stealth" && Combatprint.Kind("info.party.Valerie.negl") == "negl", "the five kinds of key");
        Check(Combatprint.NegLevels(0) == "0" && Combatprint.NegLevels(-2) == "0" && Combatprint.NegLevels(3) == "3", "#324 item 4: negative levels as a count");
        Check(Session.IsReportOnly("info.party.x" + Combatprint.NegLevelsEnd), "negative levels are report only");
        Check(Combatprint.Kind("info.party.Valerie.res") == null && Combatprint.Kind("party.Valerie.buffs") == null && Combatprint.Kind(null) == null, "other keys are not this check's");
        Check(Combatprint.AreasKey.StartsWith(Session.ReportOnlyPrefix) && Combatprint.PartyPrefix.StartsWith(Session.ReportOnlyPrefix), "every key is report only (info.)");
        Check(Session.IsReportOnly("info.party.x" + Combatprint.BuffEndsEnd) && Session.IsReportOnly(Combatprint.AreasKey), "Session treats them as report only");
    }

    static void Summary()
    {
        string notes = "info.areas: host=1 WebArea<Linzi@11 in2 here=0; info.party.Valerie.bufft: host=1 Bless@20 here=1 Bless@21; info.party.Valerie.res: host=a=1 here=a=2; info.party.Linzi.stealth: host=hidden here=no; info.party.Linzi.negl: host=1 here=0";
        string s = Combatprint.Summary(notes);
        Check(s.StartsWith("areas 1, bufft 1 (1 clock), buffc 0, stealth 1, negl 1 | "), "the summary counts per kind and the clock-only ones (" + s + ")");
        Check(!s.Contains(".res"), "notes of other checks are left out");
        Check(Combatprint.Summary("") == "areas 0, bufft 0, buffc 0, stealth 0, negl 0" && Combatprint.Summary(null) == "areas 0, bufft 0, buffc 0, stealth 0, negl 0", "no notes: all 0");
    }

    /// <summary>#324 item 2: a joined copy leaving a fight the host is still in.</summary>
    static void Leaves()
    {
        var l = new CombatLeaves();
        Check(!l.Note("u", true, false) && l.Early == 0, "joining late (host in, here not yet) is not an early leave");
        Check(!l.Note("u", true, true), "in on both");
        Check(l.Note("u", true, false) && l.Early == 1, "then out here while the host is in: an early leave");
        Check(!l.Note("u", true, false) && l.Early == 1, "counted once until it is in on both again");
        l.Note("u", true, true);
        Check(!l.Note("u", false, true) && !l.Note("u", false, false) && !l.Note("u", true, false) && l.Early == 1, "the host leaving first is not an early leave here");
        Check(!l.Note(null, true, false) && !l.Note("", true, true), "no id: nothing");
        for (int i = 0; i < CombatLeaves.Cap + 3; i++) l.Note("x" + i, true, true);
        Check(l.Note("x" + (CombatLeaves.Cap + 2), true, false), "the list stays bounded and keeps the newest");
    }

    static void Switch()
    {
        FeatureInfo info = null;
        foreach (FeatureInfo f in FeatureSwitches.All) if (f.Name == FeatureSwitches.CombatCheck) info = f;
        Check(info != null && !info.OptIn, "combatcheck is a normal switch (report only, nothing changes in the game)");
        Check(FeatureSwitches.On(FeatureSwitches.CombatCheck), "combatcheck is on by default");
    }
}
