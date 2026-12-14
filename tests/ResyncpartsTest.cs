using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>
/// A recover fake that can single parts out (IRecoverParts), like GameBridge.CatchUpPackage: each digest key travels in
/// the part Resyncparts.PartOf names, and applying a package changes only the keys it carries.
/// </summary>
class PartsFakeGame : RecoverFakeGame, IRecoverGame, IRecoverParts {
    public PartsFakeGame(string n) : base(n) { Digest["area"] = "Oleg"; }
    public readonly List<string> PartsAsked = new List<string>();   // host: "*" for a whole package, else the parts
    public readonly List<string> PartsApplied = new List<string>(); // client: the parts of each package applied
    public bool Stubborn;
    Dictionary<string, string> Pack(ICollection<string> parts)
    {
        if (!InGame || StoryBusy) return null;
        PartsAsked.Add(parts == null ? "*" : string.Join(",", parts.OrderBy(x => x, StringComparer.Ordinal).ToArray()));
        PackagesGiven++;
        var p = new Dictionary<string, string> { { "area", Digest["area"] } };
        foreach (var kv in Digest)
        {
            string part = Resyncparts.PartOf(kv.Key);
            if (part == null) continue;
            if (parts == null || parts.Contains(part)) p["digest:" + kv.Key] = kv.Value;
        }
        if (parts == null) p["objects"] = "full list";   // the full map-object list that goes to every client
        return p;
    }
    public new Dictionary<string, string> GetCatchUp(ICollection<string> storyKeys) { return Pack(null); }
    public Dictionary<string, string> GetCatchUpParts(ICollection<string> storyKeys, ICollection<string> parts) { return Pack(parts); }
    public new bool ApplyCatchUp(Dictionary<string, string> p, out string summary)
    {
        string area; p.TryGetValue("area", out area);
        if (area != Digest["area"]) { summary = "another area"; return false; }
        PackagesApplied++;
        string parts; PartsApplied.Add(p.TryGetValue("parts", out parts) ? parts : "*");
        int n = 0;
        if (!Stubborn) foreach (var kv in p.Where(x => x.Key.StartsWith("digest:")).ToList()) { Digest[kv.Key.Substring(7)] = kv.Value; n++; }
        summary = "applied " + n + " values";
        return true;
    }
}

/// <summary>
/// Thread "resyncparts" (owner's list 2026-12-10, item 2): when a joined copy drifts, the host resends only the parts
/// behind the values that differ, to that player only, and the session goes on; every such resend is logged as a
/// DESYNC and fails the bot's next state check. Host and three joined players on the in-memory hub (no ports).
/// </summary>
static class ResyncpartsTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[resyncparts] " + what); if (!ok) failed++; }

    sealed class Rig
    {
        public readonly PartsFakeGame HG = new PartsFakeGame("rp-host");
        public readonly Session H;
        public readonly PartyHub Hub = new PartyHub();
        public readonly List<Session> All = new List<Session>();
        public readonly List<Session> C = new List<Session>();
        public readonly Dictionary<Session, PartsFakeGame> G = new Dictionary<Session, PartsFakeGame>();
        public Rig(int players)
        {
            H = new Session(HG) { ReadySaveMinutes = 0, AutoSendSaves = false };
            H.StartHost(Hub, "H", "hosting"); All.Add(H);
            for (int i = 0; i < players; i++)
            {
                var g = new PartsFakeGame("rp-c" + i);
                var s = new Session(g) { AutoLoadSaves = false };
                s.Join(Hub.Connect(), "P" + (i + 2), "joining");
                All.Add(s); C.Add(s); G[s] = g;
            }
            Until(() => C.All(s => s.Welcomed), 20); Step(12);
        }
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) foreach (Session s in All) s.Update(0.05f); }
        public bool Until(Func<bool> done, double seconds) { for (double e = 0; e < seconds && !done(); e += 0.25) Step(0.25); return done(); }
        public void Stop() { foreach (Session s in All) s.Stop(); }
    }

    public static int Run()
    {
        failed = 0;
        try { Rules(); Targeted(); GoldDriftHold(); InAFight(); Ladder(); Unknown(); SameMoment(); SwitchOff(); BotFlag(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.ResyncParts, true); }
        Console.WriteLine(failed == 0 ? "RESYNCPARTS PASSED" : "RESYNCPARTS " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        Check(Resyncparts.PartOf("gold") == "inv" && Resyncparts.PartOf("items.print") == "inv" && Resyncparts.PartOf("xp") == "inv", "gold, experience total and items: the inventory");
        Check(Resyncparts.PartOf("units.dead") == "units" && Resyncparts.PartOf("party.Amiri.pos") == "units" && Resyncparts.PartOf("party.Amiri.buffs") == "units" && Resyncparts.PartOf("party.Amiri~1234abcd.damage") == "units", "unit counts and a party member's place, damage, buffs: the units");
        Check(Resyncparts.PartOf("party.Amiri.equip") == "eq" && Resyncparts.PartOf("party.Amiri.level") == "xp", "a party member's equipment and level: their own parts");
        Check(Resyncparts.PartOf("story.flags") == "flags" && Resyncparts.PartOf("story.kingdom") == "story", "story flags and other story keys");
        Check(Resyncparts.PartOf("area") == null && Resyncparts.PartOf("paused") == null && Resyncparts.PartOf("info.weather") == null, "the area, the pause and report-only values: nothing a resend mends");
        Check(Resyncparts.PartOf("weird.new") == "all" && Resyncparts.PartOf("party.Amiri.newfield") == "all", "a key not known here: everything");
        List<string> un;
        var plan = Resyncparts.Plan(new[] { "party.Amiri.equip", "gold", "units.dead", "paused" }, out un);
        Check(string.Join(",", plan.ToArray()) == "units,inv,eq" && un.SequenceEqual(new[] { "paused" }), "a plan: the parts in a fixed order, unmendable keys apart (" + string.Join(",", plan.ToArray()) + ")");
        Check(Resyncparts.Plan(new[] { "gold", "weird.new" }, out un).SequenceEqual(new[] { "all" }), "an unknown key among them: everything");
        Check(Resyncparts.Encode(new[] { "eq", "inv" }) == "inv,eq" && Resyncparts.Encode(new[] { "all" }) == "" && Resyncparts.Encode(null) == "", "the ask's value: known order; everything is no value");
        Check(Resyncparts.Decode("inv,eq").SetEquals(new[] { "inv", "eq" }) && Resyncparts.Decode("") == null && Resyncparts.Decode("all") == null && Resyncparts.Decode("inv,future") == null, "the host reads it; a part it does not know gets everything");
        Check(Resyncparts.MayResendNow(new[] { "inv" }, true) && !Resyncparts.MayResendNow(new[] { "units", "inv" }, true) && !Resyncparts.MayResendNow(new[] { "all" }, true) && Resyncparts.MayResendNow(new[] { "units" }, false), "in a fight: everything but the units");
        Check(Resyncparts.Ladder(new List<string> { "inv" }, new[] { "gold" }, new HashSet<string> { "gold" }).SequenceEqual(new[] { "all" })
            && Resyncparts.Ladder(new List<string> { "inv" }, new[] { "gold", "items.total" }, new HashSet<string> { "gold" }).SequenceEqual(new[] { "inv" }), "keys a targeted resend failed to mend get everything; a new key gets its part again");
        Check(Resyncparts.DeliberateDrift(new[] { "expect-instep 30", "C drift-resource 0" }) && Resyncparts.DeliberateDrift(new[] { "H spawn-hide" }) && Resyncparts.DeliberateDrift(new[] { "C recover-catchup" })
            && Resyncparts.DeliberateDrift(new[] { "resync-expected" }) && !Resyncparts.DeliberateDrift(new[] { "expect-instep 30", "# C drift-resource in a comment", "H spawn enemy" }), "scenarios that drift on purpose are told apart from the rest");
        string line = Resyncparts.DesyncLine(new[] { "inv" }, new[] { "gold: host=100 here=90" }, 3);
        Check(line.StartsWith("Co-op: DESYNC") && line.Contains("gold: host=100 here=90") && line.Contains("resend only inv"), "the log line says DESYNC, the values and the parts (" + line + ")");
    }

    /// <summary>One player's gold drifts: only the inventory comes back, only to that player, no save, in step again.</summary>
    static void Targeted()
    {
        var r = new Rig(3);
        Session p2 = r.C[1];
        PartsFakeGame g = r.G[p2];
        g.Digest["gold"] = "90";
        bool fixedIt = r.Until(() => p2.TargetedResyncsFixed == 1, 60);
        Check(fixedIt && g.Digest["gold"] == "100", "4 players: a joined copy whose gold drifted is in step again without a save (" + p2.LastStateCheck + ")");
        Check(r.HG.PartsAsked.SequenceEqual(new[] { "inv" }) && g.PartsApplied.SequenceEqual(new[] { "inv" }), "the host collected and sent the inventory only (" + string.Join(" | ", r.HG.PartsAsked.ToArray()) + ")");
        Check(r.C.Where(s => s != p2).All(s => r.G[s].PackagesApplied == 0) && r.C.All(s => s.CatchUpsAsked == (s == p2 ? 1 : 0)), "the other two players got nothing and asked nothing");
        Check(g.Loads == 0 && r.HG.SavesStarted == 0, "no save was made or loaded");
        Check(p2.AutoResyncs == 1 && p2.TargetedResyncs == 1 && p2.LastAutoResync.StartsWith("inv for gold"), "counted as an automatic resend (" + p2.LastAutoResync + ")");
        Check(g.Logs.Any(l => l.StartsWith("Co-op: DESYNC (a sync bug") && l.Contains("gold: host=100 here=90")) && g.Logs.Any(l => l.StartsWith("Co-op: DESYNC recovered") && l.Contains("gold")), "the client logs the DESYNC with both values, and that it recovered");
        Check(r.HG.Logs.Any(l => l.Contains("P3 asked for its current inv only")), "the host logs what was asked for");
        Check(g.Reports.Count >= 1, "a difference report was written for the drift (" + g.Reports.Count + ")");
        r.Stop();
    }

    /// <summary>
    /// Nightly 2026-12-13 resync-gold: gold the bot added on one joined copy was a pick-up for the live sync (asked of the
    /// host, none found there, taken back within the loot grace), so the state check never saw a drift and no targeted
    /// resend came in 90 s. "drift-gold" now holds the surplus out of the live sync (Session.DriftGoldForTest); the other
    /// joined copy's same gain is still a pick-up and taken back.
    /// </summary>
    static void GoldDriftHold()
    {
        var r = new Rig(2);
        Session held = r.C[0], plain = r.C[1];
        long hostGold = r.HG.Inv.Gold;
        held.DriftGoldForTest(120);
        r.G[held].Inv.Gold += 37;
        r.G[plain].Inv.Gold += 37;
        r.Step(15);
        Check(r.G[held].Inv.Gold == hostGold + 37, "drift-gold: the held copy keeps its own 37 gold for the state check to find (" + r.G[held].Inv.Gold + ", host " + hostGold + ")");
        Check(r.HG.Inv.Gold == hostGold && !r.G[held].Logs.Any(l => l.StartsWith("Picked up here, asking the host") && l.Contains("gold 37")), "drift-gold: nothing is asked of the host for it and the host's gold is unchanged (" + r.HG.Inv.Gold + ")");
        Check(r.G[plain].Inv.Gold == hostGold && r.G[plain].Logs.Any(l => l.StartsWith("Picked up here, asking the host") && l.Contains("gold 37")), "without the hold the same gain is a pick-up, and the host, finding no gold, has it taken back (" + r.G[plain].Inv.Gold + ")");
        r.Stop();
    }

    /// <summary>In a fight the inventory is still resent; the units wait for the fight to end.</summary>
    static void InAFight()
    {
        var r = new Rig(2);
        Session p = r.C[0]; PartsFakeGame g = r.G[p];
        g.Fighting = true;
        g.Digest["gold"] = "50";
        Check(r.Until(() => p.TargetedResyncsFixed == 1, 60) && g.Digest["gold"] == "100", "during a fight a drifted inventory is resent (" + p.LastStateCheck + ")");
        r.HG.Digest["units.dead"] = "3"; g.Digest["units.dead"] = "5"; r.G[r.C[1]].Digest["units.dead"] = "3";
        r.Step(40);
        Check(p.CatchUpsAsked == 1 && g.Digest["units.dead"] == "5", "the units are not resent during a fight");
        g.Fighting = false;
        Check(r.Until(() => p.TargetedResyncsFixed == 2, 60) && g.Digest["units.dead"] == "3" && g.PartsApplied.Last() == "units", "after the fight the units alone are resent (" + string.Join(" | ", g.PartsApplied.ToArray()) + ")");
        r.Stop();
    }

    /// <summary>A targeted resend that does not mend its keys is followed by the whole package for them.</summary>
    static void Ladder()
    {
        var r = new Rig(1);
        Session p = r.C[0]; PartsFakeGame g = r.G[p];
        g.Stubborn = true;
        g.Digest["party.Amiri.equip"] = "0=Dagger";
        Check(r.Until(() => g.Logs.Any(l => l.StartsWith("Co-op: DESYNC not mended by resending eq")), 80), "a resend of the equipment that did not take is said");
        g.Stubborn = false;
        Check(r.Until(() => g.Digest["party.Amiri.equip"] == "0=Greatsword", 120) && r.HG.PartsAsked.Last() == "*" && g.PartsApplied.Last() == "*", "the next time the host's whole state is asked for (" + string.Join(" | ", r.HG.PartsAsked.ToArray()) + ")");
        r.Until(() => p.CatchUpState == "idle", 30);
        Check(p.TargetedResyncs >= 1 && p.AutoResyncs >= 2 && g.Loads == 0, "both counted, no save loaded");
        r.Stop();
    }

    /// <summary>A key no part is known for gets the whole state, as before.</summary>
    static void Unknown()
    {
        var r = new Rig(1);
        Session p = r.C[0]; PartsFakeGame g = r.G[p];
        r.HG.Digest["weird.new"] = "a"; g.Digest["weird.new"] = "b";
        Check(r.Until(() => p.CatchUpsFixed == 1, 60) && r.HG.PartsAsked.SequenceEqual(new[] { "*" }) && g.Digest["weird.new"] == "a" && p.TargetedResyncs == 0 && p.AutoResyncs == 1, "an unknown key: the whole package (" + string.Join(" | ", r.HG.PartsAsked.ToArray()) + ")");
        r.Stop();
    }

    /// <summary>Two players drift the same way at the same moment: the host collects the package once.</summary>
    static void SameMoment()
    {
        var r = new Rig(3);
        foreach (Session s in r.C.Take(2)) r.G[s].Digest["gold"] = "70";
        Check(r.Until(() => r.C.Take(2).All(s => s.TargetedResyncsFixed == 1), 60), "two players in step again");
        Check(r.HG.PartsAsked.Count <= 2 && r.C.Take(2).All(s => r.G[s].PartsApplied.SequenceEqual(new[] { "inv" })) && r.G[r.C[2]].PackagesApplied == 0, "each got the inventory only; the third got nothing (host collected " + r.HG.PartsAsked.Count + " time(s))");
        r.Stop();
    }

    /// <summary>With the switch off: the whole state, as before.</summary>
    static void SwitchOff()
    {
        FeatureSwitches.Set(FeatureSwitches.ResyncParts, false);
        try
        {
            var r = new Rig(1);
            Session p = r.C[0]; PartsFakeGame g = r.G[p];
            g.Digest["gold"] = "90";
            Check(r.Until(() => p.CatchUpsFixed == 1, 60) && r.HG.PartsAsked.SequenceEqual(new[] { "*" }) && p.TargetedResyncs == 0, "switch off: the whole package, as before");
            g.Fighting = true; g.Digest["gold"] = "80"; r.Step(140);
            Check(p.CatchUpsAsked == 1, "switch off: nothing during a fight, as before");
            r.Stop();
        }
        finally { FeatureSwitches.Set(FeatureSwitches.ResyncParts, true); }
    }

    /// <summary>The bot's check: a resend since the last check fails it, unless the scenario drifts on purpose.</summary>
    static void BotFlag()
    {
        var r = new Rig(1);
        Session p = r.C[0]; PartsFakeGame g = r.G[p];
        g.Digest["gold"] = "60";
        r.Until(() => p.TargetedResyncsFixed == 1, 60);
        Check(p.AutoResyncs == 1 && p.LastAutoResync != "", "the session tells the bot how many resends there were and the last one (" + p.LastAutoResync + ")");
        r.Stop();
    }
}
