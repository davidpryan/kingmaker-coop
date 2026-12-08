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
        try { Wire(); Matching(); Fallback(); Watch(); CrowdBuffWiring(); Deciding(); Sending(); Following(); StrayAndMissing(); Stale(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "AREALIST PASSED" : "AREALIST: " + failed + " FAILED");
        return failed;
    }

    static void Wire()
    {
        var a = A(null, Web, "h-1", 10.04, -3.66, "u2", "u1", "u1", "bad;id", "");
        a.OnUnit = true;
        string s = Arealist.EncodeArea(a);
        Check(s == "web-area-guid;h-1;10.04;-3.66;u;f;u1,u2", "one area: blueprint, caster, position to 0.01 m, on a unit, sorted ids without bad or doubled ones (" + s + ")");
        AreaInfo b = Arealist.DecodeArea(s);
        Check(b != null && b.Blueprint == Web && b.Caster == "h-1" && Math.Abs(b.X - 10.04) < 1e-9 && Math.Abs(b.Z + 3.66) < 1e-9 && b.OnUnit && !b.Cut && b.Inside.SequenceEqual(new[] { "u1", "u2" }), "and back");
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
        Check(m[3] == 3, "further than MatchMeters, but the only unpaired pair of that blueprint and caster on the ground: paired by the second pass");
        Check(Arealist.Match(null, null).Length == 0 && Arealist.Match(host, new List<AreaInfo>()).Length == 0, "empty lists");
    }

    /// <summary>
    /// The PC soak, 2026-12-08: Valerie's Stinking Cloud at a charging kobold stood metres apart on the two copies (each
    /// places it where the target stands when the cast lands). Host "in6", joined "in0", then ended as a stray.
    /// </summary>
    static void Fallback()
    {
        const string Cloud = "stinking-cloud-area";
        var host = new List<AreaInfo> { A(null, Cloud, "valerie", 20, 20, "k1", "k2", "k3", "k4", "k5", "k6") };
        var here = new List<AreaInfo> { A("l1", Cloud, "valerie", 23.5, 21.0) };
        int[] m = Arealist.Match(host, here);
        Check(m[0] == 0, "a cloud 3.6 m off pairs with the host's (second pass)");
        Check(Arealist.Match(host, new List<AreaInfo> { A("far", Cloud, "valerie", 20 + Arealist.FallbackMeters + 1, 20) })[0] == -1, "beyond FallbackMeters: not paired (a stray stays a stray)");
        Check(Arealist.Match(host, new List<AreaInfo> { A("o", Cloud, "someone-else", 21, 20) })[0] == -1, "the second pass still needs the same caster");
        var onUnitHost = A(null, Cloud, "valerie", 20, 20); onUnitHost.OnUnit = true;
        var onUnitHere = A("u", Cloud, "valerie", 24, 20); onUnitHere.OnUnit = true;
        Check(Arealist.Match(new List<AreaInfo> { onUnitHost }, new List<AreaInfo> { onUnitHere })[0] == -1, "areas on a unit are left to the first pass (they move with the unit)");
        // two clouds by the same caster: the close pair keeps its partner; the far ones pair with each other
        var host2 = new List<AreaInfo> { A(null, Cloud, "valerie", 0, 0), A(null, Cloud, "valerie", 30, 0) };
        var here2 = new List<AreaInfo> { A("near", Cloud, "valerie", 1, 0), A("off", Cloud, "valerie", 35, 0) };
        int[] m2 = Arealist.Match(host2, here2);
        Check(m2[0] == 0 && m2[1] == 1, "the second pass never takes a host area the first pass paired (" + m2[0] + "," + m2[1] + ")");
        // a stray made 6 m east of a paired area (the bot's area-stray) is still a stray: its only candidate is taken
        int[] m3 = Arealist.Match(new List<AreaInfo> { A(null, Cloud, "valerie", 0, 0) }, new List<AreaInfo> { A("own", Cloud, "valerie", 0.2, 0), A("stray", Cloud, "valerie", 6.2, 0) });
        Check(m3[0] == 0 && m3[1] == -1, "a stray next to a paired area stays unpaired");

        // the follow: paired, membership the host's, moved onto the host's point
        var f = new AreaFollow();
        f.OnMessage(Msg("m", host[0]), 0);
        AreaPlan p = f.Plan(here, 0.1, "m");
        Check(p.Follow.SequenceEqual(new[] { "l1" }) && p.End.Count == 0 && p.Missing.Count == 0, "the cloud is followed, not ended, not missing");
        Check(f.Inside("l1", "k1") == true && f.Inside("l1", "k6") == true && f.Inside("l1", "party") == false, "all six kobolds inside here as on the host (was in0)");
        Check(p.Move.Count == 1 && p.Move[0].Id == "l1" && p.Move[0].X == 20 && p.Move[0].Z == 20 && Math.Abs(p.Move[0].From - Math.Sqrt(3.5 * 3.5 + 1)) < 1e-9 && f.Moved == 1,
            "and moved onto the host's point, so the game asks the units at the host's spot");
        p = f.Plan(here, 0.3, "m");
        Check(p.Move.Count == 1 && f.Moved == 1, "asked again while still off (each plan), counted once");
        p = f.Plan(new List<AreaInfo> { A("l1", Cloud, "valerie", 20.1, 20) }, 0.5, "m");
        Check(p.Move.Count == 0, "within MoveMeters: left where it is");
        var g = new AreaFollow();
        var onUnitList = A(null, Cloud, "valerie", 0, 0, "k1"); onUnitList.OnUnit = true;
        var onUnitMine = A("a", Cloud, "valerie", 1.5, 0); onUnitMine.OnUnit = true;
        g.OnMessage(Msg("m", onUnitList), 0);
        p = g.Plan(new List<AreaInfo> { onUnitMine }, 0.1, "m");
        Check(p.Follow.Contains("a") && p.Move.Count == 0, "an area on a unit is never moved (it follows its unit)");
        Check(f.Report().Contains("moved 1"), "the report counts moves");
        f.Reset(); Check(f.Moved == 1 && f.Plan(here, 0, "m").Move.Count == 0, "reset: nothing planned without a list");
    }

    static void Watch()
    {
        var w = new AreaInsideWatch();
        Check(!w.Note("a", 6, 0, 0) && !w.Note("a", 6, 0, 2.9), "a difference shorter than 3 s is not told");
        Check(w.Note("a", 6, 0, 3.0) && w.Differing == 1, "6 inside on the host, 0 here for 3 s: told once");
        Check(!w.Note("a", 6, 0, 10), "and not again for that area");
        Check(!w.Note("b", 2, 2, 0) && !w.Note("b", 2, 2, 10), "the same count is never told");
        w.Note("c", 3, 0, 0); w.Note("c", 3, 3, 2); Check(!w.Note("c", 3, 0, 4), "a difference that went away starts its clock again");
        for (int i = 0; i < 20; i++) { w.Note("x" + i, 1, 0, 0); w.Note("x" + i, 1, 0, 5); }
        Check(w.Logged == AreaInsideWatch.MaxLogs && w.Differing == 21, "at most MaxLogs log lines a session, every one counted (" + w.Logged + ", " + w.Differing + ")");
        var q = new AreaInsideWatch();
        Check(!q.Note("p", 6, 0, 0, true) && !q.Note("p", 6, 0, 30, true), "#745: a difference while the game is paused here is never told (no area ticks in a pause)");
        Check(!q.Note("p", 6, 0, 31) && !q.Note("p", 6, 0, 33.9) && q.Note("p", 6, 0, 34), "the 3 s start when the game runs again");
        q.Note("r", 2, 0, 0); q.Note("r", 2, 0, 2, true);
        Check(!q.Note("r", 2, 0, 3.5) && !q.Note("r", 2, 0, 5.5) && q.Note("r", 2, 0, 6.5), "a pause starts the clock again");
        w.Keep(new List<string>()); w.Reset();
        Check(!w.Note("a", 6, 0, 20), "reset: starts afresh");
    }

    /// <summary>The soak's "expect-same with-buff": a buff copied from the host has no source ability, so crowd-count also counts the ability's own buff blueprints.</summary>
    static void CrowdBuffWiring()
    {
        string d = AppDomain.CurrentDomain.BaseDirectory, root = null;
        for (int i = 0; i < 6 && d != null && root == null; i++) { if (System.IO.File.Exists(System.IO.Path.Combine(d, "src", "Arealist.cs"))) root = d; d = System.IO.Path.GetDirectoryName(d); }
        d = System.IO.Directory.GetCurrentDirectory();
        for (int i = 0; i < 6 && d != null && root == null; i++) { if (System.IO.File.Exists(System.IO.Path.Combine(d, "src", "Arealist.cs"))) root = d; d = System.IO.Path.GetDirectoryName(d); }
        if (root == null) { Console.WriteLine("info [arealist] source not found; crowd wiring not checked"); return; }
        string g = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "src", "Game", "GameBridge.BotCrowd.cs"));
        Check(g.Contains("BotcrowdHasBuffFrom(u, from, BotcrowdBuffsOf(from))") && g.Contains("applied.Contains(buff.Blueprint)"), "crowd-count with-buff also counts a buff copied from the host (by the buffs the ability applies)");
        Check(g.Contains("as BlueprintAbilityAreaEffect") && g.Contains("if (o is BlueprintScriptableObject) return;"), "the walk follows the ability's area effect, and no other blueprint");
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
