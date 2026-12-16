using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>
/// dlc2-hire-4 (PC runs 2026-12-15 and 2026-12-16): a hired character the host has in play and the joined copies have not
/// (story.party differs) also shows in its party.&lt;who&gt;.* keys and as "host only" in units.oneSided; three checks in a
/// row started a units resend that cannot put a member in play (src/Partyheld.cs). Host and three joined players on the
/// in-memory hub (lesson 8).
/// </summary>
static class PartyheldTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[partyheld] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { Rule(); Flow(true); Flow(false); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "PARTYHELD PASSED" : "PARTYHELD: " + failed + " FAILED");
        return failed;
    }

    const string M = "party.CustomCompanion~741c2f18.";

    static void Rule()
    {
        var host = new Dictionary<string, string> { { "story.party", "h" }, { M + "dead", "False" }, { M + "pos", "1,2" }, { "party.Baron.dead", "False" }, { "party.Baron.pos", "0,0" } };
        var mine = new Dictionary<string, string> { { "story.party", "c" }, { "party.Baron.dead", "False" }, { "party.Baron.pos", "5,5" }, { "info.units.oneSidedIds", "host:741c2f18-aaaa" } };
        var lasting = new List<string> { M + "dead", M + "pos", "party.Baron.pos", "units.oneSided", "gold" };
        var c = Partyheld.Covered(lasting, host, mine);
        Check(c.Contains(M + "dead") && c.Contains(M + "pos") && c.Contains("units.oneSided"), "the missing member's keys and its host-only unit are story.party's (" + string.Join(",", c.ToArray()) + ")");
        Check(!c.Contains("party.Baron.pos") && !c.Contains("gold"), "a member in play on both, and other keys, still count");
        mine["story.party"] = "h";
        Check(Partyheld.Covered(lasting, host, mine).Count == 0, "story.party agrees: nothing is held");
        mine["story.party"] = "c"; mine["info.units.oneSidedIds"] = "host:741c2f18-aaaa,host:bandit-1";
        Check(!Partyheld.Covered(lasting, host, mine).Contains("units.oneSided"), "more host-only units than missing members: units.oneSided still counts");
        mine["info.units.oneSidedIds"] = "here:wolf";
        Check(!Partyheld.Covered(lasting, host, mine).Contains("units.oneSided"), "a unit only this copy has: units.oneSided still counts");
        Check(Partyheld.Who("party.A~1.pos") == "A~1" && Partyheld.Who("party.x") == null && Partyheld.Who("units.dead") == null, "party key names");
        var h = new PartyHold();
        Check(!h.Holds(false, 0) && h.Holds(true, 10) && h.Holds(true, 10 + Partyheld.MaxHoldSeconds - 1) && !h.Holds(true, 10 + Partyheld.MaxHoldSeconds + 1), "the hold is bounded");
    }

    /// <param name="repaired">The story repair brings the member after 25 s (as at 19:27:42 in the run); else never.</param>
    static void Flow(bool repaired)
    {
        string tag = repaired ? "repaired" : "never repaired";
        var hg = new PartsFakeGame("ph-host" + repaired);
        var host = new Session(hg) { ReadySaveMinutes = 0, AutoSendSaves = false };
        var hub = new PartyHub();
        host.StartHost(hub, "H", "hosting");
        var all = new List<Session> { host };
        var gs = new List<PartsFakeGame>();
        var cs = new List<Session>();
        for (int i = 0; i < 3; i++)
        {
            var g = new PartsFakeGame("ph-c" + i + repaired);
            var s = new Session(g) { AutoLoadSaves = false };
            s.Join(hub.Connect(), "P" + (i + 2), "joining");
            all.Add(s); cs.Add(s); gs.Add(g);
        }
        Action<double> step = sec => { for (double e = 0; e < sec; e += 0.05) foreach (Session s in all) s.Update(0.05f); };
        for (double e = 0; e < 20 && !cs.All(s => s.Welcomed); e += 0.25) step(0.25);
        step(12);
        Check(cs.All(s => s.Welcomed), tag + ": three joined");

        // The host's party-add: a hired character in play on the host; each joined copy's load of the host's save leaves it out.
        hg.Digest["story.party"] = "with-merc";
        foreach (var kv in new[] { "dead=False", "level=1", "xp=3000", "pos=10,4", "damage=0" }) { var p = kv.Split('='); hg.Digest[M + p[0]] = p[1]; }
        foreach (var g in gs) { g.Digest["story.party"] = "without"; g.Digest["units.oneSided"] = "1 (host only: CustomCompanion)"; g.Digest["info.units.oneSidedIds"] = "host:741c2f18-0000"; }
        hg.Digest["units.oneSided"] = "0";
        step(25);
        if (repaired)
        {
            Check(cs.All(s => s.AutoResyncs == 0), tag + ", 4 copies: no units resend for a member missing from play here (" + string.Join(", ", cs.Select(s => s.AutoResyncs + " resends").ToArray()) + ")");
            Check(gs.All(g => g.Logs.Any(l => l.Contains("left to the story repair"))), tag + ": each says once why");
            foreach (var g in gs) { g.Digest["story.party"] = "with-merc"; foreach (var k in hg.Digest.Keys.Where(k => k.StartsWith(M))) g.Digest[k] = hg.Digest[k]; g.Digest["units.oneSided"] = "0"; g.Digest.Remove("info.units.oneSidedIds"); }
            step(20);
            Check(cs.All(s => s.AutoResyncs == 0 && s.LastStateCheck != null && s.LastStateCheck.StartsWith("State check: in step")), tag + ": in step after the story repair, still no resend (" + string.Join(" | ", cs.Select(s => s.LastStateCheck ?? "none").ToArray()) + ")");
        }
        else
        {
            bool resent = false;
            for (double e = 0; e < Partyheld.MaxHoldSeconds + 30 && !resent; e += 0.25) { step(0.25); resent = cs.All(s => s.AutoResyncs >= 1); }
            Check(resent, tag + ": a story repair that never comes: the resend comes after the hold (" + string.Join(", ", cs.Select(s => s.AutoResyncs.ToString()).ToArray()) + ")");
        }
        foreach (Session s in all) s.Stop();
    }
}
