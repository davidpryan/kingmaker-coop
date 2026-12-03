using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #432 (switch "partyxp"): each character's experience is the host's figure. No ports.</summary>
static class PartyxpTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[partyxp] " + what); if (!ok) failed++; }

    public static int Run() {
        failed = 0;
        try { Lines(); Spread(); Model(); Keys(); Wiring(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "PARTYXP PASSED" : "PARTYXP: " + failed + " FAILED");
        return failed;
    }

    static void Lines() {
        int xp;
        Check(Partyxp.Line(15000) == "15000" && Partyxp.TryParse("15000", out xp) && xp == 15000, "a figure survives the round trip");
        Check(Partyxp.TryParse("0", out xp) && xp == 0, "0 is a figure");
        foreach (string bad in new[] { null, "", "-5", "+5", "1.5", "1 000", "abc", "12a", "1000000000", "100000001" })
            Check(!Partyxp.TryParse(bad, out xp) && xp == 0, "'" + (bad ?? "null") + "' is refused");
        Check(Partyxp.Wanted(21000, "15000") == 15000, "a copy ahead of the host comes down to the host's figure (the #432 case)");
        Check(Partyxp.Wanted(9000, "15000") == 15000, "a copy behind comes up");
        Check(Partyxp.Wanted(15000, "15000") == -1, "an equal figure is left alone");
        Check(Partyxp.Wanted(15000, "junk") == -1 && Partyxp.Wanted(15000, null) == -1, "an unreadable line changes nothing");
    }

    static void Spread() {
        Check(Partyxp.SpreadMainDifference(false, 5, 6), "switch off here: the main character's difference is spread as before");
        Check(Partyxp.SpreadMainDifference(true, -1, 6), "switch on but the host never sent per-character lines (older host, belongings off): spread as before");
        Check(!Partyxp.SpreadMainDifference(true, 5, 6), "switch on and the host's lines come: no spread");
        Check(!Partyxp.SpreadMainDifference(true, 5, 5 + Partyxp.HeardSeconds), "one resend lost: still no spread");
        Check(Partyxp.SpreadMainDifference(true, 5, 5.5 + Partyxp.HeardSeconds), "the host's lines stopped: spread again");
        Check(Partyxp.HeardSeconds > Abil.ResendSeconds * 2, "the 'heard' time covers two of the host's resends (AbilTable)");
        var table = new AbilTable();
        Check(table.Due("linzi", "15000", true, 0) && !table.Due("linzi", "15000", true, 1) && table.Due("linzi", "21000", true, 2), "the host sends a character's figure first, then only when it changes");
        Check(table.Due("linzi", "21000", true, 2 + Abil.ResendSeconds), "and again every resend interval");
    }

    // A small model of the two copies (no game): the host's members gain different amounts, as Player.GainPartyExperience
    // (6 x gained shared over the party) followed by AdvanceExperienceTo on one member does in the bot's level-up.
    static void Model() {
        var host = new Dictionary<string, int> { { "main", 20000 }, { "linzi", 9000 }, { "tartuccio", 9000 } };
        var oldWay = new Dictionary<string, int>(host);
        var newWay = new Dictionary<string, int>(host);
        // The host's step: the main character gets 9000 from a reward; Linzi is topped up to 15000 by herself.
        host["main"] += 9000; host["tartuccio"] += 9000; host["linzi"] = 15000;
        // Old: the joined copy adds the main character's difference to everyone.
        int diff = host["main"] - oldWay["main"];
        foreach (string k in oldWay.Keys.ToList()) oldWay[k] += diff;
        Check(oldWay["main"] == host["main"] && oldWay["linzi"] != host["linzi"] && oldWay["linzi"] - host["linzi"] == 3000,
            "the old spread leaves a member that gained less than the main character ahead on the joined copy (the bug: " + oldWay["linzi"] + " against " + host["linzi"] + ")");
        // New: each figure is written.
        foreach (var kv in host) { int w = Partyxp.Wanted(newWay[kv.Key], Partyxp.Line(kv.Value)); if (w >= 0) newWay[kv.Key] = w; }
        Check(host.All(kv => newWay[kv.Key] == kv.Value), "per-character figures leave every member as on the host");
        // Already ahead from before (the copy the game run left): comes back down.
        foreach (var kv in host) { int w = Partyxp.Wanted(oldWay[kv.Key], Partyxp.Line(kv.Value)); if (w >= 0) oldWay[kv.Key] = w; }
        Check(host.All(kv => oldWay[kv.Key] == kv.Value), "a copy left ahead by the old spread is brought back to the host's figures");
    }

    static void Keys() {
        Check(Partyxp.IsKey("party.CompanionLinzi.xp") && Partyxp.IsKey("party.Merc~1234abcd.xp"), "party.<who>.xp is the per-member key");
        Check(!Partyxp.IsKey("xp") && !Partyxp.IsKey("party.Linzi.level") && !Partyxp.IsKey("info.party.Linzi.xp"), "the main 'xp', other party keys and report keys are not");
        bool was = FeatureSwitches.On(FeatureSwitches.PartyXp);
        Check(was && !FeatureSwitches.KeyOff("party.CompanionLinzi.xp"), "with 'partyxp' on (the default) the key counts in the state check");
        var sw = FeatureSwitches.Find(FeatureSwitches.PartyXp);
        Check(sw != null && !sw.OptIn && sw.Side == "client", "'partyxp' is a default-on switch for the joined copy");
    }

    static void Wiring() {
        string root = Directory.GetCurrentDirectory();
        while (root != null && !File.Exists(Path.Combine(root, "AGENTS.md"))) root = Path.GetDirectoryName(root);
        if (root == null) { Check(false, "no repository folder (AGENTS.md) above the current folder"); return; }
        string core = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.cs"));
        string part = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.Partyxp.cs"));
        string audit = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.Audit.cs"));
        string recover = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.Recover.cs"));
        string session = File.ReadAllText(Path.Combine(root, "src/Session.cs"));
        Check(core.Contains("PartyxpTick(session)") && core.Contains("PartyxpMessage(topic, v, fromPlayer)"), "the part's tick and message handler are called");
        Check(core.Contains("host.Xp != local.Xp && local.Xp >= 0 && PartyxpSpreadMain"), "ApplyInventory spreads the main character's difference only while the host sends no per-character figures");
        Check(part.Contains("session.SendGame(\"party.xp\",") && part.Contains("topic != \"party.xp\"") && Partyxp.Topic == "party.xp" && part.Contains("_partyxpSent.Due(") && part.Contains("Partyxp.Wanted(") && part.Contains("ExperienceSetter.Invoke("), "the host sends per character; the joined copy writes the host's figure");
        Check(part.Contains("!session.SyncBelongings") && session.Contains("k.StartsWith(Partyxp.CatchUpPrefix, StringComparison.Ordinal)"), "with belongings sharing off nothing is sent, and catch-up packages lose their experience too");
        Check(audit.Contains("d[key + \"xp\"]"), "the state check has party.<who>.xp");
        Check(recover.Contains("PartyxpCatchUp(p)") && recover.IndexOf("PartyxpFromCatchUp(p)", StringComparison.Ordinal) < recover.IndexOf("p.TryGetValue(\"inv\", out text)", StringComparison.Ordinal),
            "catch-up packages carry each character's experience, set before the inventory");
        string scenario = File.ReadAllText(Path.Combine(root, "tests/scenarios/levelup-owner.txt"));
        Check(scenario.Contains("# features: partyxp") && scenario.Contains("expect-same level 3"), "levelup-owner names the switch and compares level and experience on both copies");
    }
}
