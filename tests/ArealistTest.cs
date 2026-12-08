using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #368 (switch "areafollow"): who is inside lingering areas, strays and missing areas follow the host. No ports, no game.</summary>
static class ArealistTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[arealist] " + what); if (!ok) failed++; }

    const string Web = "web-area-guid", Grease = "grease-area-guid";

    static AreaInfo A(string id, string bp, string caster, double x, double z, params string[] inside)
    {
        return new AreaInfo { Id = id, Blueprint = bp, Caster = caster, X = x, Z = z, Inside = inside.ToList() };
    }

    public static int Run() {
        try { Wire(); Matching(); Deciding(); Sending(); Following(); StrayAndMissing(); Stale(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "AREALIST PASSED" : "AREALIST: " + failed + " FAILED");
        return failed;
    }

    static void Wire()
    {
        var a = A(null, Web, "h-1", 10.04, -3.66, "u2", "u1", "u1", "bad;id", "");
        a.OnUnit = true;
        string s = Arealist.EncodeArea(a);
        Check(s == "web-area-guid;h-1;10.0;-3.7;u;f;u1,u2", "one area: blueprint, caster, position to 0.1 m, on a unit, sorted ids without bad or doubled ones (" + s + ")");
        AreaInfo b = Arealist.DecodeArea(s);
        Check(b != null && b.Blueprint == Web && b.Caster == "h-1" && Math.Abs(b.X - 10.0) < 1e-9 && Math.Abs(b.Z + 3.7) < 1e-9 && b.OnUnit && !b.Cut && b.Inside.SequenceEqual(new[] { "u1", "u2" }), "and back");
        Check(Arealist.DecodeArea("x;y") == null && Arealist.DecodeArea(null) == null && Arealist.DecodeArea(";c;0;0;p;f;") == null && Arealist.DecodeArea("g;c;nan?;0;p;f;") == null, "a broken entry is null");
        var many = A(null, Web, "c", 0, 0, Enumerable.Range(0, Arealist.MaxIds + 5).Select(i => "u" + i.ToString("000")).ToArray());
        AreaInfo cut = Arealist.DecodeArea(Arealist.EncodeArea(many));
        Check(cut.Cut && cut.Inside.Count == Arealist.MaxIds, "more than MaxIds units: the area is sent cut");
        var lots = Enumerable.Range(0, Arealist.MaxAreas + 3).Select(i => A(null, "bp" + i.ToString("00"), "c", i, 0)).Reverse().ToList();
        Dictionary<string, string> msg = Arealist.Encode(lots, "map-a");
        string map; List<AreaInfo> back;
        Check(Arealist.Decode(msg, out map, out back) && map == "map-a" && back.Count == Arealist.MaxAreas && back[0].Blueprint == "bp00", "a list: at most MaxAreas, in a fixed order, the map area kept");
        Check(!Arealist.Decode(new Dictionary<string, string> { { "x", "1" } }, out map, out back) && !Arealist.Decode(null, out map, out back), "a message without a count is refused");
        msg["a0"] = "garbage";
        Check(Arealist.Decode(msg, out map, out back) && back.Count == Arealist.MaxAreas - 1, "an unreadable area is left out, the rest kept");
    }

    static void Matching()
    {
        var host = new List<AreaInfo> { A(null, Web, "c1", 10, 10), A(null, Web, "c1", 30, 10), A(null, Grease, "c1", 10, 10), A(null, Web, "c2", 50, 50) };
        var here = new List<AreaInfo> { A("l1", Web, "c1", 30.5, 10.5), A("l2", Web, "c1", 10.3, 9.8), A("l3", Grease, "c2", 10, 10), A("l4", Web, "c2", 53, 50), A("l5", Web, "c1", 10.1, 10) };
        int[] m = Arealist.Match(host, here);
        Check(m[0] == 1 && m[1] == -1 && m[4] == 0, "same blueprint and caster pair with the nearest; a second area near a taken host area is left unpaired (" + string.Join(",", m.Select(i => i.ToString()).ToArray()) + ")");
        Check(m[2] == -1, "another caster does not pair");
        Check(m[3] == -1, "further than MatchMeters does not pair");
        Check(Arealist.Match(null, null).Length == 0 && Arealist.Match(host, new List<AreaInfo>()).Length == 0, "empty lists");
    }

    static void Deciding()
    {
        Check(Arealist.Decide(true, null, true) && !Arealist.Decide(false, null, true), "no host answer: the game's own");
        Check(!Arealist.Decide(true, false, true), "inside here, not on the host: kept out");
        Check(Arealist.Decide(false, true, true), "inside on the host, not here, could be: put in");
        Check(!Arealist.Decide(false, true, false), "inside on the host, not here, and could not be (dead, out of the game, asleep): left out");
        Check(Arealist.Decide(true, true, false), "inside on both: stays");
    }

    static void Sending()
    {
        var s = new AreaSender();
        var areas = new List<AreaInfo> { A(null, Web, "c", 1, 1, "u1") };
        Check(s.HostTick(0, areas, "m", 1) == null, "nothing while alone");
        Check(s.HostTick(0.1, areas, "m", 2) != null, "at once when a player joins");
        Check(s.HostTick(0.2, areas, "m", 2) == null, "unchanged: not before Every");
        areas[0].Inside.Add("u2");
        Check(s.HostTick(0.3, areas, "m", 2) == null, "changed: not within MinGap of the last");
        Check(s.HostTick(0.36, areas, "m", 2) != null, "changed: sent after MinGap");
        Check(s.HostTick(1.0, areas, "m", 2) == null && s.HostTick(1.37, areas, "m", 2) != null, "unchanged: sent every Every s");
        {   // N players: a leave and a join between two ticks keep the count
            var n = new AreaSender();
            n.HostTick(0, areas, "m", 3, 2);
            Check(n.HostTick(0.1, areas, "m", 3, 2) == null && n.HostTick(0.2, areas, "m", 3, 3) != null, "N players: a newcomer at the same count is sent the list at once");
        }
        Check(s.Sent == 3, "three sent (" + s.Sent + ")");
    }

    static Dictionary<string, string> Msg(string map, params AreaInfo[] areas) { return Arealist.Encode(areas, map); }

    static void Following()
    {
        var f = new AreaFollow();
        Check(f.Inside("l1", "u1") == null, "before any list: the game decides");
        f.OnMessage(Msg("m", A(null, Web, "c", 10, 10, "u1", "u2")), 0);
        AreaPlan p = f.Plan(new List<AreaInfo> { A("l1", Web, "c", 10.4, 10, "u1", "u3") }, 0.1, "m");
        Check(p.Follow.SequenceEqual(new[] { "l1" }) && p.End.Count == 0 && p.Missing.Count == 0, "paired area: followed");
        Check(f.Inside("l1", "u1") == true && f.Inside("l1", "u2") == true && f.Inside("l1", "u3") == false && f.Inside("l1", null) == false, "membership is the host's list");
        Check(f.Inside("l-new", "u1") == false, "an area newer than the last plan keeps everybody out until it is paired");
        var cutArea = A(null, Grease, "c", 0, 0, "u1"); cutArea.Cut = true;
        f.OnMessage(Msg("m", A(null, Web, "c", 10, 10, "u1"), cutArea), 0.5);
        f.Plan(new List<AreaInfo> { A("l1", Web, "c", 10, 10), A("l2", Grease, "c", 0, 0) }, 0.5, "m");
        Check(f.Inside("l2", "u9") == null, "a cut host entry: the game decides");
        Check(f.PairedWith("l1") != null && f.VerdictOf("l1") == AreaVerdict.Follow && f.PairedWith("nope") == null, "the pairing is kept for the bot");
    }

    static void StrayAndMissing()
    {
        var f = new AreaFollow();
        var here = new List<AreaInfo> { A("stray", Web, "c", 40, 40, "u1") };
        f.OnMessage(Msg("m"), 0);
        AreaPlan p = f.Plan(here, 0, "m");
        Check(p.Wait.SequenceEqual(new[] { "stray" }) && p.End.Count == 0 && f.Inside("stray", "u1") == false, "unpaired: waits, nobody inside");
        f.OnMessage(Msg("m"), 1); p = f.Plan(here, 1, "m");
        f.OnMessage(Msg("m"), 2); p = f.Plan(here, 2.9, "m");
        Check(p.End.Count == 0, "not ended before StraySeconds");
        p = f.Plan(here, 3.1, "m");
        Check(p.End.SequenceEqual(new[] { "stray" }) && f.Ended == 1, "unpaired past StraySeconds over two host lists: ended once");
        p = f.Plan(here, 3.4, "m");
        Check(p.End.Count == 0 && f.Ended == 1 && f.VerdictOf("stray") == AreaVerdict.End && f.Inside("stray", "u1") == false, "not ended twice; still nobody inside while it goes");

        // a late own cast: the area here comes first, the host's list names it within the grace -> followed, never ended
        var g = new AreaFollow();
        var mine = new List<AreaInfo> { A("l1", Web, "c", 5, 5) };
        g.OnMessage(Msg("m"), 0); g.Plan(mine, 0, "m");
        g.OnMessage(Msg("m"), 1); g.Plan(mine, 1, "m");
        g.OnMessage(Msg("m", A(null, Web, "c", 5.2, 5, "u1")), 2.5); p = g.Plan(mine, 2.6, "m");
        g.OnMessage(Msg("m", A(null, Web, "c", 5.2, 5, "u1")), 3.5); p = g.Plan(mine, 4, "m");
        Check(p.Follow.Contains("l1") && g.Ended == 0 && g.Inside("l1", "u1") == true, "an area the host names within the grace is followed");

        // a lone host-list blip: StrayLists keeps a long gap with one list from ending it
        var h = new AreaFollow();
        h.OnMessage(Msg("m"), 0); h.Plan(mine, 0, "m");
        p = h.Plan(mine, 3.5, "m");
        Check(p.End.Count == 0 && p.Wait.Contains("l1"), "one host list alone does not end an area (needs StrayLists lists)");

        // missing: the host has an area this copy lacks
        var k = new AreaFollow();
        k.OnMessage(Msg("m", A(null, Grease, "c", 1, 1, "u1")), 0); p = k.Plan(new List<AreaInfo>(), 0, "m");
        Check(p.Missing.Count == 0, "missing only after the grace");
        k.OnMessage(Msg("m", A(null, Grease, "c", 1, 1, "u1")), 1); k.Plan(new List<AreaInfo>(), 1, "m");
        k.OnMessage(Msg("m", A(null, Grease, "c", 1, 1, "u1")), 3); p = k.Plan(new List<AreaInfo>(), 3.2, "m");
        Check(p.Missing.Count == 1 && p.NewlyMissing.Count == 1 && k.MissingSeen == 1, "missing past the grace: reported once");
        p = k.Plan(new List<AreaInfo>(), 3.5, "m");
        Check(p.Missing.Count == 1 && p.NewlyMissing.Count == 0 && k.MissingSeen == 1, "still missing: shown, not reported again");
        p = k.Plan(new List<AreaInfo> { A("late", Grease, "c", 1.5, 1) }, 3.6, "m");
        Check(p.Missing.Count == 0 && p.Follow.Contains("late"), "an area made here later pairs, and is no longer missing");
        k.OnMessage(Msg("m"), 4); p = k.Plan(new List<AreaInfo>(), 4, "m");
        Check(p.Missing.Count == 0, "the host's area ended: no longer missing");
    }

    static void Stale()
    {
        var f = new AreaFollow();
        f.OnMessage(Msg("m"), 0);
        var here = new List<AreaInfo> { A("l1", Web, "c", 0, 0, "u1") };
        f.Plan(here, 0, "m");
        AreaPlan p = f.Plan(here, Arealist.StaleSeconds + 1, "m");
        Check(p.End.Count == 0 && p.Wait.Count == 0 && f.Inside("l1", "u1") == null, "a stale host list: nothing ended, the game decides");
        f.OnMessage(Msg("other-map"), 10);
        p = f.Plan(here, 10, "m");
        Check(p.End.Count == 0 && f.Inside("l1", "u1") == null, "a list for another map area is not used");
        f.Reset();
        Check(!f.Known && f.Inside("l1", "u1") == null && f.Received == 0, "reset forgets everything");
        Check(f.Report().Contains("strays ended 0"), "report line");
    }

    static void Switch()
    {
        FeatureInfo s = FeatureSwitches.Find(FeatureSwitches.AreaFollow);
        Check(s != null && s.OptIn && s.On && s.MustMatchOnAll, "switch areafollow: opt-in, on by default, must match on both copies");
        Check(HookOwners.Patches.ContainsKey("AreaInsidePostfix") && HookOwners.Patches["AreaInsidePostfix"] == FeatureSwitches.AreaFollow, "the hook belongs to areafollow");
        Check(FeatureSwitches.Find(FeatureSwitches.SaveBuffHost) != null && FeatureSwitches.Find(FeatureSwitches.RoundsaveHost) != null && FeatureSwitches.Find(FeatureSwitches.AreaHost) != null,
            "saves, round saves and spell resistance inside areas stay with savebuffhost, roundsavehost and areahost");
    }
}
