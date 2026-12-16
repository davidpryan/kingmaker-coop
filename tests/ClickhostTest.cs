// Thread "clickhost" (game-data scan row 3, switch "clickhost"): a joined player's click on a Direct map object that
// does not roll is run by the host (src/Clickhost.cs, src/Game/GameBridge.Clickhost.cs). Game-free: the rule table,
// the request, the wiring in the sources, then a host and two players on RecoverFakeGame over PartyHub (as VerbsTest)
// carrying the request to the host's game.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class ClickhostTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[clickhost] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        bool gateWas = FeatureSwitches.On(FeatureSwitches.VerbGate), tableWas = FeatureSwitches.On(FeatureSwitches.Entitytable);
        try { Rules(); Request(); Switch(); Wiring(); Copies(); Fallback(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.VerbGate, gateWas); FeatureSwitches.Set(FeatureSwitches.Entitytable, tableWas); }
        Console.WriteLine(failed == 0 ? "CLICKHOST PASSED" : "CLICKHOST " + failed + " FAILED");
        return failed;
    }

    // featureOn, joined, applyingRemote, fromClick, direct, rolls, party, mine, type
    static Clickhost.Route D(string type, bool mine = true, bool on = true, bool joined = true, bool remote = false, bool click = true, bool direct = true, bool rolls = false, bool party = true)
    {
        return Clickhost.Decide(on, joined, remote, click, direct, rolls, party, mine, type);
    }

    static void Rules()
    {
        Check(D("StandardDevice") == Clickhost.Route.Host && D("StandardButton") == Clickhost.Route.Host && D("ShowDialog") == Clickhost.Route.Host
            && D("StandardDoor") == Clickhost.Route.Host && D("BuffingArea") == Clickhost.Route.Host && D("AggroButton") == Clickhost.Route.Host,
            "a joined player's own click on a Direct lever, button, door, dialog object, buffing area or aggro button goes to the host");
        Check(Clickhost.KeyChecksFirst(new[] { "KeyRestriction", "DisableDeviceRestriction" }) && Clickhost.KeyChecksFirst(new[] { "KeyRestriction" })
            && !Clickhost.KeyChecksFirst(new[] { "DisableDeviceRestriction", "KeyRestriction" }) && !Clickhost.KeyChecksFirst(new string[0]) && !Clickhost.KeyChecksFirst(null),
            "keychest pick: a container whose first restriction is its key unlocks without a roll when the key is in the bag; one that rolls first does not count");
        Check(D("LootComponent") == Clickhost.Route.HostTriggers && D("StandardChest") == Clickhost.Route.HostTriggers,
            "a loot container opens here (the window is the player's); only its story triggers go to the host");
        Check(D("RestInteraction") == Clickhost.Route.Local, "the camp fire keeps the camp part's own request");
        Check(D("StandardDevice", mine: false) == Clickhost.Route.Refuse && D("LootComponent", mine: false) == Clickhost.Route.Refuse,
            "another player's character: not used here at all");
        Check(D("StandardDevice", on: false) == Clickhost.Route.Local, "switch off: used here alone, as before");
        Check(D("StandardDevice", joined: false) == Clickhost.Route.Local, "the host (or a copy alone) uses it as the game does");
        Check(D("StandardDevice", remote: true) == Clickhost.Route.Local, "the mod running the host's change is never sent back");
        Check(D("StandardDevice", click: false) == Clickhost.Route.Local, "not a click (proximity, a script, a relayed order, the bot's direct use): unchanged");
        Check(D("StandardDevice", direct: false) == Clickhost.Route.Local, "an Approach object: its relayed order already runs on the host");
        Check(D("StandardDevice", rolls: true) == Clickhost.Route.Local, "a use that rolls keeps the older path (it is sent already)");
        Check(D("StandardDevice", party: false, mine: false) == Clickhost.Route.Local, "a user outside the controllable party (a script's unit): unchanged");
        Check(Clickhost.IsLoot("LootComponent") && !Clickhost.IsLoot("lootcomponent") && !Clickhost.IsLoot(null) && Clickhost.HasOwnPath("RestInteraction") && !Clickhost.HasOwnPath(null),
            "type names are matched exactly (the game's class names)");
        Check(D(null) == Clickhost.Route.Host, "an unknown component type is a whole use on the host");
        Arrival();
    }

    // featureOn, joined, applyingRemote, inOrder, approach, rolls, party, mine, type
    static Clickhost.Route A(string type, bool mine = true, bool on = true, bool joined = true, bool remote = false, bool order = true, bool approach = true, bool rolls = false, bool party = true)
    {
        return Clickhost.DecideArrival(on, joined, remote, order, approach, rolls, party, mine, type);
    }

    /// <summary>Walk-up objects (2026-12-08): the use at the end of a relayed UnitInteractWithObject order.</summary>
    static void Arrival()
    {
        Check(A("LootComponent") == Clickhost.Route.HoldTriggers && A("StandardChest") == Clickhost.Route.HoldTriggers,
            "arrival: this player's walk-up chest opens here, its story triggers held (the host's arrival runs them once)");
        Check(A("StandardDevice") == Clickhost.Route.HostOrder && A("StandardDoor") == Clickhost.Route.HostOrder && A(null) == Clickhost.Route.HostOrder,
            "arrival: a walk-up lever, door or unknown object is left to the host's arrival");
        Check(A("LootComponent", mine: false) == Clickhost.Route.HostOrder && A("StandardDevice", mine: false) == Clickhost.Route.HostOrder,
            "arrival: another player's character is left to the host (not refused: it is not this player's click)");
        Check(A("RestInteraction") == Clickhost.Route.Local, "arrival: the camp fire keeps the camp part's own request");
        Check(A("LootComponent", on: false) == Clickhost.Route.Local && A("LootComponent", joined: false) == Clickhost.Route.Local
            && A("LootComponent", remote: true) == Clickhost.Route.Local && A("LootComponent", order: false) == Clickhost.Route.Local
            && A("LootComponent", approach: false) == Clickhost.Route.Local && A("LootComponent", rolls: true) == Clickhost.Route.Local
            && A("LootComponent", party: false, mine: false) == Clickhost.Route.Local,
            "arrival: switch off, the host, the mod's own change, not an order's arrival, a Direct object, a rolling use, a unit outside the party: unchanged");
        Check(D("LootComponent", direct: false) == Clickhost.Route.Local, "a click on a walk-up object itself still changes nothing (its order's arrival decides)");
        Check(Clickhost.SayClient(Clickhost.Route.HoldTriggers, "Chest", "Amiri") != "" && Clickhost.SayClient(Clickhost.Route.HostOrder, "Lever", "Amiri") != "",
            "arrival: both routes have a line for the player");
    }

    static void Request()
    {
        var all = Clickhost.Request("mo:abc#0#StandardDevice", "u-amiri", Clickhost.Route.Host, false);
        Check(all["tag"] == "mo:abc#0#StandardDevice" && all["user"] == "u-amiri" && Clickhost.ModeOf(all) == Clickhost.ModeAll && !all.ContainsKey(Clickhost.RestrictedField),
            "a whole use names the component, the user's host id and mode all");
        var trig = Clickhost.Request("mo:abc#1#LootComponent", "u-amiri", Clickhost.Route.HostTriggers, true);
        Check(Clickhost.ModeOf(trig) == Clickhost.ModeTriggers && trig[Clickhost.RestrictedField] == "1", "a loot container's triggers say mode triggers and whether a restriction refused it here");
        Check(Clickhost.Request("t", "u", Clickhost.Route.HostTriggers, false)[Clickhost.RestrictedField] == "0", "not restricted: 0");
        Check(Clickhost.ModeOf(new Dictionary<string, string> { { "tag", "t" } }) == Clickhost.ModeAll && Clickhost.ModeOf(null) == Clickhost.ModeAll
            && Clickhost.ModeOf(new Dictionary<string, string> { { Clickhost.ModeField, "Triggers" } }) == Clickhost.ModeAll,
            "no mode (the older rolling path) or an unknown one is a whole use, as before");
        Check(Clickhost.Key("mo:x", Clickhost.Route.Host) == "local:mo:x" && Clickhost.Key("mo:x", Clickhost.Route.HostTriggers) != Clickhost.Key("mo:x", Clickhost.Route.Host),
            "the wait key is the rolling path's for a whole use, its own for triggers");
        Check(Clickhost.HostMayRunTriggers("LootComponent") && !Clickhost.HostMayRunTriggers("StandardDevice"), "the host raises triggers alone only for a loot container");
        Check(Clickhost.HostRefusesUser(false, true, "Amiri") == null, "a living, conscious user: the host runs the use");
        Check(Clickhost.HostRefusesUser(true, false, "Amiri") != null && Clickhost.HostRefusesUser(true, false, "Amiri").Contains("dead")
            && Clickhost.HostRefusesUser(true, true, null).Contains("dead"), "a user dead on the host: not run (the asker's copy has not seen the death yet)");
        Check(Clickhost.HostRefusesUser(false, false, "Amiri") != null && Clickhost.HostRefusesUser(false, false, "Amiri").Contains("unconscious"),
            "a user unconscious on the host: not run");
        Check(Clickhost.Topic == "local.interact" && Verbs.Find(Clickhost.Topic) != null && Verbs.UnitIn(Verbs.Find(Clickhost.Topic), all) == "u-amiri",
            "the request is the existing use-an-object verb, so the host's gate checks the user");
        Check(Clickhost.SayClient(Clickhost.Route.Host, "Lever", "Amiri").Contains("host") && Clickhost.SayClient(Clickhost.Route.Refuse, "Lever", "Amiri").Contains("another player")
            && Clickhost.SayClient(Clickhost.Route.Local, "Lever", "Amiri") == "", "log lines");
    }

    static void Switch()
    {
        FeatureInfo f = FeatureSwitches.All.Concat(FeatureSwitches.OptIn).FirstOrDefault(x => x.Name == FeatureSwitches.ClickHost);
        Check(f != null && f.Default && f.Side == "client", "switch 'clickhost' exists, on by default, client side");
        Check(!FeatureSwitches.BothCopies.Contains(FeatureSwitches.ClickHost), "it need not match: the host runs a request whatever its own switch says");
        Check(HookOwners.Patches.ContainsKey("ClickhostClickPrefix") && HookOwners.Patches["ClickhostClickPrefix"] == FeatureSwitches.ClickHost
            && HookOwners.Patches["ClickhostTriggerPrefix"] == FeatureSwitches.ClickHost && HookOwners.Patches["ClickhostRestrictedPrefix"] == FeatureSwitches.ClickHost
            && HookOwners.Patches["ClickhostClickPostfix"] == FeatureSwitches.ClickHost, "its hooks belong to the switch (a failed hook takes it off)");
    }

    static string Root()
    {
        string root = Directory.GetCurrentDirectory();
        while (root != null && !File.Exists(Path.Combine(root, "AGENTS.md"))) root = Path.GetDirectoryName(root);
        return root;
    }

    static void Wiring()
    {
        string root = Root();
        if (root == null) { Check(false, "no repository folder (AGENTS.md) above the current folder"); return; }
        string local = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.Local.cs"));
        string part = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.Clickhost.cs"));
        string main = File.ReadAllText(Path.Combine(root, "src/Main.cs"));
        int roll = local.IndexOf("if (mine) LocalRefuseRoll(roll);", StringComparison.Ordinal), ask = local.IndexOf("ClickhostOnInteract(c, user, party, mine)", StringComparison.Ordinal);
        Check(roll > 0 && ask > roll, "OnInteract asks clickhost after its rolling check (a rolling use keeps the older path)");
        int trig = local.IndexOf("Clickhost.ModeOf(v) == Clickhost.ModeTriggers", StringComparison.Ordinal), can = local.IndexOf("if (!c.CanInteract())", StringComparison.Ordinal),
            owner = local.IndexOf("Session.OwnerOf(user.UniqueId) != fromPlayer", StringComparison.Ordinal);
        Check(owner > 0 && trig > owner && can > trig, "the host checks the owner before a triggers request, and a triggers request never runs the whole use");
        int fit = local.IndexOf("Clickhost.HostRefusesUser(user.Descriptor.State.IsDead, user.Descriptor.State.IsConscious", StringComparison.Ordinal);
        Check(fit > owner && fit < trig, "the host refuses a use (whole or triggers) by a character dead or unconscious in its game, before either runs");
        Check(part.Contains("SendRequest(\"local.interact\"") && part.Contains("return false;") && part.Contains("EventBus.RaiseEvent<IInteractionHandler>"),
            "the game part sends the tracked request, skips the use here, and the host raises the interaction event");
        Check(main.Contains("Safely(\"InstallClickhostHooks\"") && main.Contains("\"TryInteract\"") && main.Contains("\"OnClick\"")
            && main.Contains("ClickhostRestrictedPrefix") && main.Contains("GenericInteractionTrigger") && main.Contains("DeviceInteractionTrigger") && main.Contains("DoorInteractionViewTrigger"),
            "Main installs the click hooks and the three trigger hooks");
        Check(File.Exists(Path.Combine(root, "tests/scenarios/p2-lever.txt")) && File.ReadAllText(Path.Combine(root, "tests/scenarios/p2-lever.txt")).Contains("# features: clickhost"),
            "the in-game scenario p2-lever exists and names the switch");
    }

    sealed class P { public RecoverFakeGame G; public Session S; public PartyHubEnd End; }

    /// <summary>The request travels from a joined copy to the host's game unchanged (mode and restricted kept); the
    /// host's gate refuses one for another player's character.</summary>
    static void Copies()
    {
        FeatureSwitches.Set(FeatureSwitches.VerbGate, true);
        FeatureSwitches.Set(FeatureSwitches.Entitytable, true);
        var hg = new RecoverFakeGame("ch-host"); hg.Digest["area"] = "Oleg";
        var host = new Session(hg) { ReadySaveMinutes = 0 };
        var hub = new PartyHub();
        host.StartHost(hub, "Host", "hosting");
        var players = new List<P>();
        Func<string, P> join = name =>
        {
            var p = new P { G = new RecoverFakeGame("ch-" + name) };
            p.G.Digest["area"] = "Oleg";
            p.S = new Session(p.G) { PlayerKey = "key-" + name };
            P me = p;
            Func<ITransport> connect = () => { me.End = hub.Connect(); return me.End; };
            p.S.Join(connect(), name, "joining", connect, "mem:" + name);
            players.Add(p);
            return p;
        };
        Action<double> step = seconds => { for (double e = 0; e < seconds; e += 0.05) { host.Update(0.05f); foreach (P p in players.ToList()) p.S.Update(0.05f); } };
        try
        {
            P a = join("Ann"), b = join("Bo");
            for (double e = 0; e < 10 && !players.All(p => p.S.Welcomed); e += 0.25) step(0.25);
            step(2);
            host.Assign("u-amiri", a.S.LocalId);
            step(2);
            Func<string, IEnumerable<string>> got = topic => hg.GameMessages.Where(x => x.Contains(":" + topic + ":"));

            int before = got(Clickhost.Topic).Count();
            a.S.SendGame(Clickhost.Topic, Clickhost.Request("mo:lever#0#StandardDevice", "u-amiri", Clickhost.Route.Host, false));
            step(1);
            var whole = got(Clickhost.Topic).Skip(before).ToList();
            Check(whole.Count == 1 && whole[0].Contains("mode=all") && whole[0].Contains("tag=mo:lever#0#StandardDevice"), "Ann's click on a lever reaches the host's game once, as a whole use (" + string.Join(" | ", whole.ToArray()) + ")");

            before = got(Clickhost.Topic).Count();
            a.S.SendGame(Clickhost.Topic, Clickhost.Request("mo:chest#0#LootComponent", "u-amiri", Clickhost.Route.HostTriggers, true));
            step(1);
            var trig = got(Clickhost.Topic).Skip(before).ToList();
            Check(trig.Count == 1 && trig[0].Contains("mode=triggers") && trig[0].Contains("restricted=1"), "a loot container's triggers arrive with their mode and restriction (" + string.Join(" | ", trig.ToArray()) + ")");

            before = got(Clickhost.Topic).Count();
            b.S.SendGame(Clickhost.Topic, Clickhost.Request("mo:lever#0#StandardDevice", "u-amiri", Clickhost.Route.Host, false));
            step(1);
            Check(got(Clickhost.Topic).Count() == before && b.S.LastRefusal != "", "Bo's click with Ann's Amiri is stopped at the host's gate and Bo is told (" + b.S.LastRefusal + ")");
        }
        finally { host.Stop(); foreach (P p in players) p.S.Stop(); }
    }

    // Review M9 (2026-12-08): a walk-up use left to the host's copy of the order ran nowhere when that order was cut short.
    static void Fallback()
    {
        var w = new Clickhost.ArrivalWatch();
        Func<string, string> same = tag => "p;0=c0";
        Check(w.Start("lever", "u1", "Lever", Clickhost.Route.HostOrder, 10, "p;0=c0"), "a walk-up lever left to the host is watched");
        Check(w.Start("chest", "u1", "Chest", Clickhost.Route.HoldTriggers, 10, null, true), "a walk-up chest's held triggers are watched");
        Check(!w.Start("door", "u1", "Door", Clickhost.Route.Host, 10, null), "a click sent to the host is not (its request is the use)");
        Check(w.Due(10 + Clickhost.FallbackSeconds - 0.1, Clickhost.FallbackSeconds, same).Count == 0, "nothing asked before the wait is up");
        var due = w.Due(10 + Clickhost.FallbackSeconds, Clickhost.FallbackSeconds, same);
        Check(due.Count == 2 && w.FellBack == 2 && w.Count == 0, "the host's arrival did not come: both are asked for, once (" + due.Count + ")");
        Check(w.Due(100, Clickhost.FallbackSeconds, same).Count == 0, "and never again");
        var lever = due.Find(x => x.Tag == "lever");
        var chest = due.Find(x => x.Tag == "chest");
        var rl = Clickhost.FallbackRequest(lever.Tag, lever.User, lever.Route, lever.Restricted);
        var rc = Clickhost.FallbackRequest(chest.Tag, chest.User, chest.Route, chest.Restricted);
        Check(Clickhost.ModeOf(rl) == Clickhost.ModeAll && rl[Clickhost.FallbackField] == "1" && rl["user"] == "u1", "the lever's fallback asks for the whole use");
        Check(Clickhost.ModeOf(rc) == Clickhost.ModeTriggers && rc[Clickhost.RestrictedField] == "1", "the chest's fallback asks for its triggers (restricted as here)");

        var a = new Clickhost.ArrivalWatch();
        a.Start("lever", "u1", "Lever", Clickhost.Route.HostOrder, 0, "p;0=c0");
        a.Start("chest", "u1", "Chest", Clickhost.Route.HoldTriggers, 0, null);
        Check(a.Arrived("chest", "u1") && !a.Arrived("chest", "u2"), "the host's arrival message ends that watch only");
        Check(a.Due(1, Clickhost.FallbackSeconds, tag => "p;0=c1").Count == 0 && a.Count == 0 && a.Arrivals == 2, "the lever's state changed here (the host's objects came): no fallback");

        // Host ledger: one use per walk-up, by count.
        var h = new Clickhost.HostLedger();
        Check(!h.Fallback("lever", "u1", 0) && h.Arrival("lever", "u1") && !h.Arrival("lever", "u1"),
            "host: a fallback, then its own late arrival: one use; a later arrival is a new use");
        var h2 = new Clickhost.HostLedger();
        Check(!h2.Arrival("door", "u1") && h2.Fallback("door", "u1", 0) && !h2.Fallback("door", "u1", 1),
            "host: an arrival still on the wire covers the fallback; once heard, the next fallback is a new use");

        // Sync review O2: Ann's and Bo's characters walk up to the same statue (its state never changes). The host runs
        // Ann's arrival; Bo's comes within the one-use window and is refused, but still counted and announced, so Bo's
        // watch ends; a fallback that crossed the announcement is a double, not a second use.
        {
            var host = new Clickhost.HostLedger(); var bo = new Clickhost.ArrivalWatch();
            bo.Start("statue", "u-bo", "Statue", Clickhost.Route.HostOrder, 0, "p;0=s");
            Check(!host.Arrival("statue", "u-ann"), "statue: Ann's arrival uses it");
            bool counts = Clickhost.RefusedArrivalCounts(true, true, 3, Session.HostId);
            if (counts) { host.Arrival("statue", "u-bo"); bo.Arrived("statue", "u-bo"); }
            var boDue = bo.Due(Clickhost.FallbackMaxSeconds + 1, Clickhost.FallbackSeconds, tag => "p;0=s");
            Check(boDue.Count == 0, "statue: Bo's refused arrival is announced, so his watch ends without a fallback (mutation twin clickhost_refused_arrival_silent)");
            Check(counts && host.Fallback("statue", "u-bo", 0), "statue: a fallback sent before the announcement came is skipped on the host (the arrival was counted)");
            Check(!Clickhost.RefusedArrivalCounts(true, false, 3, Session.HostId) && !Clickhost.RefusedArrivalCounts(true, true, Session.HostId, Session.HostId) && !Clickhost.RefusedArrivalCounts(false, true, 3, Session.HostId),
                "statue: only a joined player's relayed walk-up counts, and only with the switch on");
        }

        // Third review pass M1, use lost: arrival opens the door; the player uses it again 10 s later and the host's copy of
        // that order is cut short; the fallback 6 s on must run (it was skipped by the 30 s window).
        var hl = new Clickhost.HostLedger(); var jl = new Clickhost.ArrivalWatch();
        jl.Start("door", "u1", "Door", Clickhost.Route.HostOrder, 0, null);
        Check(!hl.Arrival("door", "u1") && jl.Arrived("door", "u1"), "lost: first use by the host's arrival");
        jl.Start("door", "u1", "Door", Clickhost.Route.HostOrder, 10, null);
        var lost = jl.Due(16, Clickhost.FallbackSeconds, null);
        Check(lost.Count == 1 && lost[0].Heard == 1 && !hl.Fallback("door", "u1", lost[0].Heard), "lost: the second use's fallback runs on the host");

        // Third review pass M1, used twice: the host's unit arrives first (its message comes before this copy's unit gets
        // there), the game is paused 40 s, then this copy's unit arrives: no watch, no fallback, no second use.
        var j2 = new Clickhost.ArrivalWatch();
        Check(!j2.Arrived("chest", "u1"), "twice: the host's arrival before this copy's unit gets there ends no watch");
        Check(!j2.Start("chest", "u1", "Chest", Clickhost.Route.HoldTriggers, 40, null) && j2.Count == 0 && j2.Due(100, Clickhost.FallbackSeconds, null).Count == 0,
            "twice: this copy's arrival after it is not watched (already used on the host)");

        // A fallback, its late (skipped, announced) arrival, then a fallback for a new use sent before that was heard: runs.
        var h3 = new Clickhost.HostLedger();
        Check(!h3.Fallback("lever", "u1", 0) && h3.Arrival("lever", "u1") && !h3.Fallback("lever", "u1", 0),
            "host: a new use's fallback is not taken for the arrival a run fallback already stood for");

        // A fallback whose host arrival comes later: that arrival matches the fallback, not the next use.
        var j3 = new Clickhost.ArrivalWatch();
        j3.Start("lever", "u1", "Lever", Clickhost.Route.HostOrder, 0, null);
        Check(j3.Due(7, Clickhost.FallbackSeconds, null).Count == 1 && !j3.Arrived("lever", "u1"), "late: the arrival after a fallback ends nothing");
        Check(j3.Start("lever", "u1", "Lever", Clickhost.Route.HostOrder, 20, null) && j3.Count == 1, "late: the next use is watched as usual");

        // Paused: the wait stands still.
        var j4 = new Clickhost.ArrivalWatch();
        j4.Start("lever", "u1", "Lever", Clickhost.Route.HostOrder, 0, null);
        j4.Stand(30);
        Check(j4.Due(10, Clickhost.FallbackSeconds, null).Count == 0 && j4.Due(37, Clickhost.FallbackSeconds, null).Count == 1, "pause: time paused is not counted towards the fallback wait");
    }
}
