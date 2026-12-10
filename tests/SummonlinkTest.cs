using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>
/// Summons and pets follow their summoner's or master's player (src/Summonlink.cs; PC soak 2026-12-08: the game's own
/// Summon Monster I dog was never linked). A host and two joined players, so nothing assumes one "player 2". TCP port 13998.
/// </summary>
static class SummonlinkTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[summonlink] " + what); if (!ok) failed++; }

    public static int Run() {
        failed = 0;
        try { Rules(); Table(13998); HostIds(13997); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.SummonOwner, true); }
        Console.WriteLine(failed == 0 ? "SUMMONLINK PASSED" : "SUMMONLINK: " + failed + " FAILED");
        return failed;
    }

    static string P(string unit, bool part, string summoner, bool summonerPlayers, bool pet, string master, bool masterPlayers)
    {
        return Summonlink.Parent(unit, part, summoner, summonerPlayers, pet, master, masterPlayers);
    }

    static void Rules()
    {
        Check(P("dog", true, "vyleen", true, false, null, false) == "vyleen", "the soak's dog: a summon the game runs itself (not controllable) still follows its summoner");
        Check(P("dog", true, "dog", true, false, null, false) == null, "a summon not linked to its caster names itself as summoner: it follows nobody");
        Check(P("dog", true, "bandit", false, false, null, false) == null, "an enemy's summon follows nobody (its summoner is not one of the player's characters)");
        Check(P("dog", true, null, false, false, null, false) == null, "a summon with no summoner left follows nobody");
        Check(P("wolf", false, null, false, true, "ekundayo", true) == "ekundayo", "a pet follows its master");
        Check(P("wolf", false, null, false, true, "ekundayo", false) == null, "a pet whose master is not one of the player's characters follows nobody");
        Check(P("wolf", true, "wolf", true, true, "ekundayo", true) == "ekundayo", "a pet a script made with the summon part (itself as summoner) still follows its master");
        Check(P("imp", true, "wolf", true, false, null, false) == "wolf", "a summon of a pet follows the pet (and so the pet's master's player)");
        Check(P("amiri", false, null, false, false, null, false) == null, "a party member follows nobody");
        Check(P("", true, "vyleen", true, false, null, false) == null, "no id: nothing");
        Check(Summonlink.SweepSeconds > 0 && Summonlink.SweepSeconds <= 5, "the host looks for new summons and pets every few seconds");
    }

    /// <summary>
    /// PC q879 (main 40daf6a, tables of 3 and 4): on one joined copy (C1, the caster's) every host summon "got its own id
    /// here; an alias is still needed" (the soak's dog and the bot's kobolds alike) while C2 made the same dog under the
    /// host's id, and C1 then answered "linked here no, owner 0 (summoner's 1)". A copy-wide cause: that copy's switch
    /// "summonids" (the host's ids for summons) was off, and nothing made it agree with the host's, because it was not a
    /// must-match switch. Now it is: a joined copy takes the host's value for the session, whichever joined copy it is.
    /// </summary>
    static void HostIds(int port)
    {
        var info = FeatureSwitches.Find(FeatureSwitches.SummonIds);
        Check(info != null && info.MustMatchOnAll && FeatureSwitches.BothCopies.Contains(FeatureSwitches.SummonIds),
            "summonids must be the same on every copy (a joined copy with it off made the host's summons under ids of its own)");
        Check(FeatureSwitches.BothCopies.Contains(FeatureSwitches.SummonOwner), "summonowner still must match (whose a summon is must agree everywhere)");

        // Three copies: the host and C1 have every switch at its default; C2's switches.txt has summonids off (the PC's copy c).
        Func<string, Func<string>> stateWithout = off => () => {
            var on = FeatureSwitches.BothCopiesState().Split(',').Where(n => n != "" && n != "-" && n != off).ToList();
            return on.Count == 0 ? "-" : string.Join(",", on.ToArray());
        };
        var taken1 = new Dictionary<string, bool?>(); var taken2 = new Dictionary<string, bool?>();
        Func<Dictionary<string, bool?>, Func<Dictionary<string, bool?>, List<string>>> record = into => vals => { foreach (var kv in vals) into[kv.Key] = kv.Value; return vals.Keys.ToList(); };
        var hg = new FakeGame("sid-host"); var g1 = new FakeGame("sid-c1"); var g2 = new FakeGame("sid-c2");
        var host = new Session(hg) { BothSwitchesState = FeatureSwitches.BothCopiesState };
        var c1 = new Session(g1) { BothSwitchesState = FeatureSwitches.BothCopiesState, ApplyHostSwitches = record(taken1) };
        var c2 = new Session(g2) { BothSwitchesState = stateWithout(FeatureSwitches.SummonIds), ApplyHostSwitches = record(taken2) };
        try
        {
            host.StartHost(port, "Hosty"); c1.Join("127.0.0.1", port, "Cleo"); c2.Join("127.0.0.1", port, "Dara");
            Until(() => c1.Welcomed && c2.Welcomed && taken2.Count > 0, 20, host, c1, c2);
            Check(c1.Welcomed && c2.Welcomed, "a host and two joined players");
            bool? v;
            Check(taken2.TryGetValue(FeatureSwitches.SummonIds, out v) && v == true,
                "the second joined copy, with summonids off in its own file, takes the host's 'on' for the session (taken: " + string.Join(",", taken2.Select(kv => kv.Key + "=" + kv.Value).ToArray()) + ")");
            Check(!taken1.ContainsKey(FeatureSwitches.SummonIds), "the first joined copy, already the same, is left alone");
        }
        finally { host.Stop(); c1.Stop(); c2.Stop(); }
    }

    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }
    static CommandMsg Move(string unit) { return new CommandMsg { UnitId = unit, Kind = CommandKind.Move, HasPoint = true, X = 1, Y = 0, Z = 2 }; }

    static void Table(int port)
    {
        var hg = new FakeGame("sl-host"); var g1 = new FakeGame("sl-c1"); var g2 = new FakeGame("sl-c2");
        var host = new Session(hg); var c1 = new Session(g1); var c2 = new Session(g2);
        try
        {
            FeatureSwitches.Set(FeatureSwitches.SummonOwner, true);
            host.StartHost(port, "Hosty"); c1.Join("127.0.0.1", port, "Cleo"); c2.Join("127.0.0.1", port, "Dara");
            Until(() => c1.Welcomed && c2.Welcomed, 20, host, c1, c2);
            Check(c1.Welcomed && c2.Welcomed && c1.LocalId != c2.LocalId, "a host and two joined players");
            host.Assign("u-amiri", c1.LocalId);
            Until(() => c1.OwnerOf("u-amiri") == c1.LocalId && c2.OwnerOf("u-amiri") == c1.LocalId, 10, host, c1, c2);
            Check(c2.OwnerOf("u-amiri") == c1.LocalId, "Amiri is the first joined player's on every copy");

            // A pet is a party slot of its own ("u-harrim" stands in for Amiri's animal companion here). Before the link it
            // stayed the host's, so its master's player could not click it.
            Check(host.OwnerOf("u-harrim") == Session.HostId && c1.OwnerOf("u-harrim") == Session.HostId, "before: the pet is the host's although its master is not (the gap)");
            host.NoteSummoner("u-harrim", "u-amiri");   // the host's sweep (GameBridge.SummonlinkTick)
            Check(host.OwnerOf("u-harrim") == c1.LocalId, "host: the pet belongs to its master's player");
            Until(() => c1.OwnerOf("u-harrim") == c1.LocalId && c2.OwnerOf("u-harrim") == c1.LocalId, 10, host, c1, c2);
            Check(c1.OwnerOf("u-harrim") == c1.LocalId && c2.OwnerOf("u-harrim") == c1.LocalId, "every joined copy learns it at once (the party list is sent again)");
            int hb = hg.Executed.Count;
            Check(c1.OnLocalCommand("u-harrim", Move("u-harrim"), true), "the master's player clicks the pet: it runs there and is sent (" + c1.LastVerdict + ")");
            Until(() => hg.Executed.Count > hb, 10, host, c1, c2);
            Check(hg.Executed.Count == hb + 1 && hg.Executed[hg.Executed.Count - 1].UnitId == "u-harrim", "the host runs the pet's order");
            Check(!c2.OnLocalCommand("u-harrim", Move("u-harrim"), true), "another joined player's click on that pet is refused (" + c2.LastVerdict + ")");

            // The soak's dog: a summon the game's AI runs. The host links it when its rule makes it; every copy agrees.
            host.NoteSummoner("s-dog", "u-amiri");
            Until(() => c2.SummonerOf("s-dog") == "u-amiri" && c1.SummonerOf("s-dog") == "u-amiri", 10, host, c1, c2);
            Check(c1.SummonerOf("s-dog") == "u-amiri" && c2.SummonerOf("s-dog") == "u-amiri", "both joined copies know whose summon the dog is (the host's table)");
            Check(host.OwnerOf("s-dog") == c1.LocalId && c1.OwnerOf("s-dog") == c1.LocalId && c2.OwnerOf("s-dog") == c1.LocalId, "the dog belongs to its summoner's player on all three copies");
            Check(host.HomeOf("s-dog") == c1.LocalId && c2.HomeOf("s-dog") == c1.LocalId, "and is theirs (HomeOf) on the host and on the other joined copy");
            host.NoteSummoner("s-pup", "s-dog");
            Until(() => c2.OwnerOf("s-pup") == c1.LocalId, 10, host, c1, c2);
            Check(c2.OwnerOf("s-pup") == c1.LocalId, "a summon of the summon follows the chain up");
            // PC 2026-12-09 (tables of 3 and 4): a joined copy that has not got the host's link (yet) links the summon in
            // its own table from the game (its sweep), and answers the summoner's player as the host does.
            c2.NoteSummoner("s-local", "u-amiri");
            Check(c2.SummonerOf("s-local") == "u-amiri" && c2.OwnerOf("s-local") == c1.LocalId && c2.HostTableParentOf("s-local") == null,
                "a joined copy's own link (not in the host's table) gives the summoner's player (" + c2.OwnerOf("s-local") + ")");
            Check(c2.HostTableVersion >= 0 && c2.HostTableParentOf("s-dog") == "u-amiri", "the diagnostics read the host's table as received");
            host.NoteSummoner("s-bandit-dog", "bandit");   // never happens (the game part links only to the player's characters); a stranger stays the host's
            Check(host.OwnerOf("s-boar") == Session.HostId, "a summon nobody linked (an enemy's) is the host's");

            // A unit the host gave someone keeps that owner; the link does not override an assignment.
            host.Assign("u-harrim", c2.LocalId);
            Until(() => c1.OwnerOf("u-harrim") == c2.LocalId && c2.OwnerOf("u-harrim") == c2.LocalId, 10, host, c1, c2);
            host.NoteSummoner("u-harrim", "u-amiri");
            Until(() => false, 1, host, c1, c2);
            Check(host.OwnerOf("u-harrim") == c2.LocalId && c1.OwnerOf("u-harrim") == c2.LocalId, "a pet the host assigned to someone else stays theirs");
            host.Assign("u-harrim", Session.HostId);
            Until(() => c1.OwnerOf("u-harrim") == Session.HostId, 10, host, c1, c2);
            Check(host.OwnerOf("u-harrim") == Session.HostId && c1.OwnerOf("u-harrim") == Session.HostId, "assigned to the host: the host's (" + host.OwnerOf("u-harrim") + "/" + c1.OwnerOf("u-harrim") + ", host id " + Session.HostId + ")");

            // The summoner's player leaves: the host plays their characters, and so their summons.
            c1.Stop();
            Until(() => host.Players.Count == 2 && host.OwnerOf("u-amiri") == Session.HostId, 15, host, c2);
            Check(host.OwnerOf("u-amiri") == Session.HostId && host.OwnerOf("s-dog") == Session.HostId, "the summoner's player left: the host controls Amiri and her dog (" + host.OwnerOf("s-dog") + ")");
            Until(() => c2.OwnerOf("s-dog") == Session.HostId, 10, host, c2);
            Check(c2.OwnerOf("s-dog") == Session.HostId, "the other joined copy agrees");

            // Switch off: nothing is linked (the host's summons, as before #445).
            FeatureSwitches.Set(FeatureSwitches.SummonOwner, false);
            host.NoteSummoner("s-cat", "u-amiri");
            Check(host.SummonerOf("s-cat") == null, "switch off: nothing linked");
            FeatureSwitches.Set(FeatureSwitches.SummonOwner, true);
        }
        finally { FeatureSwitches.Set(FeatureSwitches.SummonOwner, true); host.Stop(); c1.Stop(); c2.Stop(); }
    }
}
