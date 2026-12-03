using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #211: the "camp.units" wire format and the list a client keeps through a loading screen. No ports.</summary>
static class CampwireTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[campwire] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Wire(); Pending(); Switch(); Script(); ScriptSwitch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "CAMPWIRE PASSED" : "CAMPWIRE: " + failed + " FAILED");
        return failed;
    }

    const string A = "0123456789abcdef0123456789abcdef", B = "ABCDEF0123456789abcdef0123456789";

    static Dictionary<string, string> Msg(string area, string n, string units)
    {
        var v = new Dictionary<string, string>();
        if (area != null) v["area"] = area;
        if (n != null) v["n"] = n;
        if (units != null) v["units"] = units;
        return v;
    }

    static void Wire()
    {
        var sent = new List<CampUnit> { new CampUnit("6f1c-22", A, 1.5f, -0.25f, 1234.125f), new CampUnit("unit_2", B, 0.1f, 0f, -3e-5f) };
        Dictionary<string, string> v = Campwire.Encode("Thorn_Ford", sent);
        string area, why; List<CampUnit> got;
        bool ok = Campwire.TryDecode(v, out area, out got, out why);
        Check(ok && area == "Thorn_Ford" && got.Count == 2 && got[0].Id == "6f1c-22" && got[0].Blueprint == A && got[0].X == 1.5f && got[0].Y == -0.25f && got[0].Z == 1234.125f
            && got[1].Id == "unit_2" && got[1].X == 0.1f && got[1].Z == -3e-5f, "two units come back as sent, positions exact (" + v["units"] + ")");
        Check(got.Count == 2 && got[1].Blueprint == B.ToLowerInvariant(), "a blueprint guid is read in lower case");
        Check(v["n"] == "2", "the count is sent");

        string one = "u1," + A + ",1,2,3";
        Check(Campwire.TryDecode(Msg("X", "1", one), out area, out got, out why) && got.Count == 1, "one well-formed unit is read");
        Check(!Campwire.TryDecode(null, out area, out got, out why) && got.Count == 0, "no values: refused");
        Check(!Campwire.TryDecode(Msg(null, "1", one), out area, out got, out why) && why.Contains("area"), "no area: refused (" + why + ")");
        Check(!Campwire.TryDecode(Msg("X", "1", ""), out area, out got, out why) && why.Contains("no unit"), "an empty list: refused (" + why + ")");
        Check(!Campwire.TryDecode(Msg("X", "2", one), out area, out got, out why) && why.Contains("count"), "a count that does not match: refused (" + why + ")");
        Check(!Campwire.TryDecode(Msg("X", null, one), out area, out got, out why), "no count: refused");
        Check(!Campwire.TryDecode(Msg("X", "1", "u1," + A + ",1,2"), out area, out got, out why) && why.Contains("parts"), "four parts: refused (" + why + ")");
        Check(!Campwire.TryDecode(Msg("X", "1", "u 1," + A + ",1,2,3"), out area, out got, out why) && why.Contains("unit id"), "an id with a space: refused (" + why + ")");
        Check(!Campwire.TryDecode(Msg("X", "1", "," + A + ",1,2,3"), out area, out got, out why), "an empty id: refused");
        Check(!Campwire.TryDecode(Msg("X", "1", "u1,nothex,1,2,3"), out area, out got, out why) && why.Contains("blueprint"), "a blueprint that is no guid: refused (" + why + ")");
        Check(!Campwire.TryDecode(Msg("X", "1", "u1," + A + ",1,NaN,3"), out area, out got, out why) && why.Contains("position"), "NaN as a position: refused (" + why + ")");
        Check(!Campwire.TryDecode(Msg("X", "1", "u1," + A + ",1,x,3"), out area, out got, out why), "a word as a position: refused");
        Check(!Campwire.TryDecode(Msg("X", "1", "u1," + A + ",1,1e9,3"), out area, out got, out why), "a position a million metres away: refused");
        Check(!Campwire.TryDecode(Msg("X", "2", one + ";" + one), out area, out got, out why) && why.Contains("twice") && got.Count == 0, "the same id twice: refused whole, nothing kept (" + why + ")");
        var many = new List<CampUnit>();
        for (int i = 0; i <= Campwire.MaxUnits; i++) many.Add(new CampUnit("u" + i, A, i, 0, 0));
        Check(!Campwire.TryDecode(Campwire.Encode("X", many), out area, out got, out why) && why.Contains("at most"), (Campwire.MaxUnits + 1) + " units: refused (" + why + ")");
        many.RemoveAt(0);
        Check(Campwire.TryDecode(Campwire.Encode("X", many), out area, out got, out why) && got.Count == Campwire.MaxUnits, Campwire.MaxUnits + " units: read");
        Check(Campwire.Topic == "camp.units", "the topic is camp.units");
    }

    static void Pending()
    {
        var two = new List<CampUnit> { new CampUnit("a", A, 1, 2, 3), new CampUnit("b", A, 4, 5, 6) };
        string dropped;
        var p = new CampPending();
        Check(p.Count == 0 && p.Take(true, "Camp", 0, out dropped).Count == 0 && dropped == null, "nothing kept: nothing to make, no line");

        p.Hold("Camp", two, 10);
        List<CampUnit> now = p.Take(true, "Camp", 10, out dropped);
        Check(now.Count == 2 && now[0].Id == "a" && now[1].Id == "b" && dropped == null && p.Count == 0, "in the game in the same area: both are made at once, and once only");
        Check(p.Take(true, "Camp", 11, out dropped).Count == 0 && dropped == null, "a second look makes nothing");

        p.Hold("Camp", two, 20);
        Check(p.Take(false, null, 25, out dropped).Count == 0 && dropped == null && p.Count == 2, "while loading: kept, nothing made");
        now = p.Take(true, "Camp", 40, out dropped);
        Check(now.Count == 2 && dropped == null && p.Count == 0, "back from the loading screen in the camp's area: made then");

        p.Hold("Camp", two, 50);
        now = p.Take(true, "Elsewhere", 51, out dropped);
        Check(now.Count == 0 && p.Count == 0 && dropped != null && dropped.Contains("Camp") && dropped.Contains("Elsewhere") && dropped.Contains("2 camp attacker"), "in another area: none made, one line: " + dropped);
        Check(p.Take(true, "Camp", 52, out dropped).Count == 0 && dropped == null, "dropped units are not made later");

        p.Hold("Camp", two, 100);
        Check(p.Take(false, null, 100 + CampPending.KeepSeconds - 1, out dropped).Count == 0 && dropped == null && p.Count == 2, "still loading just before the limit: kept");
        now = p.Take(true, "Camp", 100 + CampPending.KeepSeconds + 1, out dropped);
        Check(now.Count == 0 && p.Count == 0 && dropped != null && dropped.Contains("save"), "after " + (int)CampPending.KeepSeconds + " s: given up, one line: " + dropped);

        p.Hold("Camp", two, 300);
        p.Hold("Camp", new List<CampUnit> { new CampUnit("b", A, 0, 0, 0), new CampUnit("c", A, 7, 8, 9) }, 301);
        Check(p.Count == 3, "a second announcement for the same area adds new ids only");
        p.Hold("Other", new List<CampUnit> { new CampUnit("z", A, 0, 0, 0) }, 302);
        Check(p.Count == 1 && p.Area == "Other", "an announcement for another area replaces what was kept");
    }

    static void Switch()
    {
        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.CampUnits);
        Check(f != null && FeatureSwitches.CampUnits == "campunits" && !f.OptIn, "the switch 'campunits' exists and is on by default");
    }
    // Issue #389: units made by level scripts are paired with this copy's own, made from the host's list, or hidden as twins.
    static List<ScriptStep> Steps(ScriptMatch m, double now, Func<string, bool> known = null, bool ready = true, string area = "Area")
    {
        string dropped;
        return m.Step(ready, ready ? area : null, known ?? (id => false), now, out dropped);
    }

    static void Script()
    {
        Check(ScriptMatch.Topic == "script.units" && ScriptMatch.Topic != Campwire.Topic, "the topic is script.units");
        var one = new List<CampUnit> { new CampUnit("h1", A, 10, 0, 10) };

        // the copy's own script made its unit first, the host's list comes after: paired
        var m = new ScriptMatch();
        m.LocalMade("Area", "l1", A.ToUpperInvariant(), 12, 0, 10, 0);
        m.HostSaid("Area", one, "Spawn", true, 0.5);
        List<ScriptStep> s = Steps(m, 0.5);
        Check(s.Count == 1 && s[0].Kind == ScriptMatch.Pair && s[0].HostId == "h1" && s[0].LocalId == "l1" && s[0].Via == "Spawn" && m.Paired == 1, "own unit first, then the host's list: paired at once (blueprint case ignored)");
        Check(Steps(m, 10).Count == 0 && m.Waiting == 0 && m.LocalWaiting == 0, "nothing left after a pair");

        // the host's list first, own unit inside the grace time: paired, not made
        m = new ScriptMatch();
        m.HostSaid("Area", one, "Summon", true, 0);
        Check(Steps(m, 1).Count == 0 && m.Waiting == 1, "within the grace time nothing is made");
        m.LocalMade("Area", "l1", A, 9, 0, 9, 2);
        s = Steps(m, 2);
        Check(s.Count == 1 && s[0].Kind == ScriptMatch.Pair && m.Made == 0, "own unit within the grace time: paired, not made");

        // no own unit: made after the grace time
        m = new ScriptMatch();
        m.HostSaid("Area", one, "Spawn", true, 0);
        s = Steps(m, ScriptMatch.GraceSeconds);
        Check(s.Count == 1 && s[0].Kind == ScriptMatch.Make && s[0].HostId == "h1" && s[0].X == 10 && s[0].Blueprint == A, "no own unit after " + ScriptMatch.GraceSeconds + " s: made from the host's list at the host's position");
        m.MadeForHost("h1", A, 10, 0, 10, 3);
        // the own script runs later: its unit is a twin and is hidden
        m.LocalMade("Area", "late", A, 15, 0, 10, 5);
        s = Steps(m, 5);
        Check(s.Count == 1 && s[0].Kind == ScriptMatch.Hide && s[0].LocalId == "late" && s[0].HostId == "h1" && m.Hidden == 1, "a later own unit next to the one made for the host is a twin: hidden");
        m.LocalMade("Area", "late2", A, 15, 0, 10, 6);
        Check(Steps(m, 6).Count == 0, "one made unit hides one twin only");

        // pair only (RecruitInactive): never made
        m = new ScriptMatch();
        m.HostSaid("Area", one, "RecruitInactive", false, 0);
        Check(Steps(m, 10).Count == 0 && m.NotMade == 1 && m.Waiting == 0, "a pair-only unit with no own twin is not made");

        // too far, other blueprint
        m = new ScriptMatch();
        m.LocalMade("Area", "far", A, 10 + ScriptMatch.PairRadius + 1, 0, 10, 0);
        m.LocalMade("Area", "other", B, 10, 0, 10, 0);
        m.HostSaid("Area", one, "Spawn", true, 0);
        s = Steps(m, 0);
        Check(s.Count == 0, "an own unit further than " + ScriptMatch.PairRadius + " m or of another blueprint is not paired");
        s = Steps(m, 4);
        Check(s.Count == 1 && s[0].Kind == ScriptMatch.Make, "so the host's unit is made after the grace time");

        // nearest of two
        m = new ScriptMatch();
        m.LocalMade("Area", "near", A, 11, 0, 10, 0);
        m.LocalMade("Area", "less", A, 30, 0, 10, 0);
        m.HostSaid("Area", one, "Spawn", true, 0);
        s = Steps(m, 0);
        Check(s.Count == 1 && s[0].LocalId == "near", "the nearest own unit is paired");

        // known already
        m = new ScriptMatch();
        m.HostSaid("Area", one, "Spawn", true, 0);
        Check(Steps(m, 4, id => id == "h1").Count == 0 && m.Known == 1, "a host id this copy has already (a summon, a pair): nothing done");

        // loading, other area, time limit
        m = new ScriptMatch();
        m.HostSaid("Area", one, "Spawn", true, 0);
        Check(Steps(m, 10, null, false).Count == 0 && m.Waiting == 1, "while loading: kept");
        s = Steps(m, 11);
        Check(s.Count == 1 && s[0].Kind == ScriptMatch.Make, "back in the game in the area: made");
        m = new ScriptMatch();
        m.HostSaid("Area", one, "Spawn", true, 0);
        string dropped;
        s = m.Step(true, "Elsewhere", id => false, 1, out dropped);
        Check(s.Count == 0 && m.Waiting == 0 && dropped != null && dropped.Contains("Elsewhere"), "in another area: given up with a line: " + dropped);
        m = new ScriptMatch();
        m.HostSaid("Area", one, "Spawn", true, 0);
        s = m.Step(false, null, id => false, ScriptMatch.KeepSeconds + 1, out dropped);
        Check(s.Count == 0 && m.Waiting == 0 && dropped != null && m.HostDropped == 1, "not back in the game within " + ScriptMatch.KeepSeconds + " s: given up");
        m = new ScriptMatch();
        m.LocalMade("Area", "alone", A, 0, 0, 0, 0);
        Steps(m, ScriptMatch.KeepSeconds + 1);
        Check(m.LocalWaiting == 0 && m.LocalAlone == 1, "an own unit the host never named is forgotten after " + ScriptMatch.KeepSeconds + " s (left to the one-sided repair)");

        // paced (switch "spawnpace" on a joined copy): at most maxMakes units made per call, the rest in later calls
        m = new ScriptMatch();
        var ten = new List<CampUnit>();
        for (int k = 0; k < 10; k++) ten.Add(new CampUnit("p" + k, A, 10 + k * 5, 0, 10));
        m.HostSaid("Area", ten, "Spawn", true, 0);
        var made = new List<int>();
        for (int f = 0; f < 5; f++) { s = m.Step(true, "Area", id => false, ScriptMatch.GraceSeconds + 1 + f * 0.02, out dropped, 4); made.Add(s.Count(x => x.Kind == ScriptMatch.Make)); }
        Check(string.Join(",", made.Select(x => x.ToString()).ToArray()) == "4,4,2,0,0" && m.Waiting == 0 && m.PacedFrames == 2 && m.Stats().Contains("frames that left units for later 2"),
            "paced: ten units due at once are made 4, 4, 2 over three frames (" + string.Join(",", made.Select(x => x.ToString()).ToArray()) + ")");
        m = new ScriptMatch();
        m.HostSaid("Area", ten, "Spawn", true, 0);
        s = m.Step(true, "Area", id => false, ScriptMatch.GraceSeconds + 1, out dropped, 4);
        m.LocalMade("Area", "mine9", A, 55, 0, 10, ScriptMatch.GraceSeconds + 1.01);
        s = m.Step(true, "Area", id => false, ScriptMatch.GraceSeconds + 1.02, out dropped, 4);
        Check(s.Any(x => x.Kind == ScriptMatch.Pair && x.LocalId == "mine9") && s.Count(x => x.Kind == ScriptMatch.Make) == 4,
            "paced: a unit left for a later frame is still paired when this copy's own script makes its twin meanwhile");

        // a list for a new area replaces the old
        m = new ScriptMatch();
        m.LocalMade("Area", "l1", A, 10, 0, 10, 0);
        m.HostSaid("Other", one, "Spawn", true, 1);
        Check(m.Area == "Other" && m.LocalWaiting == 0 && m.Waiting == 1, "a list for another area forgets what was kept for the old one");
        m.HostSaid("Other", one, "Spawn", true, 2);
        Check(m.Waiting == 1, "the same host id twice is kept once");
        Check(m.Stats().Contains("paired 0") && m.Stats().Contains("waiting 1/0"), "stats: " + m.Stats());
    }

    static void ScriptSwitch()
    {
        FeatureInfo f = FeatureSwitches.Find(FeatureSwitches.ScriptUnits);
        Check(f != null && FeatureSwitches.ScriptUnits == "scriptunits" && f.OptIn && !f.On, "the switch 'scriptunits' exists and is opt-in (off by default)");
    }
}
