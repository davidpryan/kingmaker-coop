using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>Story keys corrected in place (switches repairparty, repairlevels, repairroster; src/Storyfix.cs). No ports.</summary>
static class StoryfixTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[storyfix] " + what); if (!ok) failed++; }

    public static int Run() {
        failed = 0;
        try { Switches(); Order(); Party(); Roster(); InPlay(); Levels(); Book(); Counters(); Wiring(); Scenarios(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "STORYFIX PASSED" : "STORYFIX: " + failed + " FAILED");
        return failed;
    }

    static void Switches() {
        foreach (string k in new[] { Storyfix.PartyKey, Storyfix.LevelsKey, Storyfix.RosterKey }) {
            var f = FeatureSwitches.Find(Storyfix.SwitchFor(k));
            Check(f != null && f.OptIn && f.On && f.Default, k + " has its own opt-in switch, on by default (" + Storyfix.SwitchFor(k) + ")");
        }
        Check(Storyfix.SwitchFor("story.flags") == null && Storyfix.SwitchFor("story.quests") == null, "the older keys keep their own way (no new switch)");
        string[] sw = { FeatureSwitches.RepairParty, FeatureSwitches.RepairLevels, FeatureSwitches.RepairRoster };
        bool[] was = sw.Select(n => FeatureSwitches.On(n)).ToArray();
        try {
            foreach (string n in sw) FeatureSwitches.Set(n, false);
            Check(Storyfix.KeysOn().Count == 0, "with every switch off no new key is offered for repair");
            FeatureSwitches.Set(FeatureSwitches.RepairParty, true);
            Check(Storyfix.KeysOn().SequenceEqual(new[] { Storyfix.PartyKey }), "repairparty on: story.party alone is offered");
        } finally { for (int i = 0; i < sw.Length; i++) FeatureSwitches.Set(sw[i], was[i]); }
        Check(!FeatureSwitches.BothCopies.Contains(FeatureSwitches.RepairParty) && !FeatureSwitches.BothCopies.Contains(FeatureSwitches.RepairLevels) && !FeatureSwitches.BothCopies.Contains(FeatureSwitches.RepairRoster),
            "the three are joined-copy switches (the host answers the detail either way)");
    }

    static void Order() {
        var o = Storyfix.ApplyOrder(new[] { "story.flags", "story.levels", "story.party", "story.roster", "story.quests" });
        Check(o.SequenceEqual(new[] { "story.roster", "story.party", "story.levels", "story.flags", "story.quests" }), "applied roster, party, levels, then the rest in the given order (" + string.Join(",", o.ToArray()) + ")");
        Check(Storyfix.ApplyOrder(new[] { "story.flags", "story.flags" }).Count == 1 && Storyfix.ApplyOrder(null).Count == 0, "duplicates and null are harmless");
    }

    static void Party() {
        var d = new Dictionary<string, string>(); string why;
        Storyfix.PutParty(d, new[] { "main", "linzi", "val" });
        var ids = Storyfix.ReadParty(d, out why);
        Check(ids != null && ids.SequenceEqual(new[] { "main", "linzi", "val" }) && why == null, "the host's party survives the round trip in order");
        Check(Storyfix.ReadParty(new Dictionary<string, string>(), out why) == null && why.Contains("no party"), "no party in the detail: refused");
        d["partyN"] = "4";
        Check(Storyfix.ReadParty(d, out why) == null && why.Contains("does not read"), "a count that does not match: refused");
        var empty = new Dictionary<string, string>(); Storyfix.PutParty(empty, new string[0]);
        Check(Storyfix.ReadParty(empty, out why) == null && why.Contains("0 characters"), "an empty party is never put on a copy");
        var seven = new Dictionary<string, string>(); Storyfix.PutParty(seven, Enumerable.Range(0, 7).Select(i => "u" + i));
        Check(Storyfix.ReadParty(seven, out why) == null, "a party of seven is refused");
    }

    static Storyfix.RosterEntry E(string id, string bp, bool inParty = false, bool lost = false, bool pet = false) { return new Storyfix.RosterEntry { Id = id, Blueprint = bp, InParty = inParty, Lost = lost, Pet = pet }; }

    static void Roster() {
        var d = new Dictionary<string, string>(); string why;
        Storyfix.PutRoster(d, new[] { E("main", "bpMain", true), E("amiri", "bpAmiri", true), E("linzi", "bpLinzi"), E("ekun", "bpEkun", false, true), E("wolf", "bpWolf", true, false, true) });
        var host = Storyfix.ReadRoster(d, out why);
        Check(host != null && host.Count == 5 && host.Any(e => e.Id == "amiri" && e.Blueprint == "bpAmiri" && e.InParty) && host.Any(e => e.Id == "linzi" && !e.InParty && !e.Lost)
            && host.Any(e => e.Id == "ekun" && e.Lost) && host.Any(e => e.Id == "wolf" && e.Pet), "the host's roster survives the round trip, lost and pet marks too");
        Check(Storyfix.ReadRoster(new Dictionary<string, string>(), out why) == null, "no roster in the detail: refused");
        var older = Storyfix.ReadRoster(new Dictionary<string, string> { { "roster", "1" }, { "r:a", "bpA|1" } }, out why);
        Check(older != null && older.Count == 1 && !older[0].Lost && !older[0].Pet, "an entry of the older form (blueprint|party) reads as not lost, no pet");

        Check(Storyfix.RosterToken("linzi", true) != Storyfix.RosterToken("linzi", false) && Storyfix.RosterToken("linzi", false) == "linzi",
            "#483: story.roster marks a lost companion (AllCharacters keeps it, so ids alone did not change on Unrecruit)");

        host = new List<Storyfix.RosterEntry> { E("main", "bpMain", true), E("amiri", "bpAmiri", true), E("linzi", "bpLinzi") };
        Func<string, int> one = bp => 1;
        // AllCharacters keeps lost companions: amiri is here, but on the lost list
        var here = new List<Storyfix.RosterEntry> { E("main", "bpMain", true), E("amiri", "bpAmiri", false, true), E("linzi", "bpLinzi") };
        var p = Storyfix.PlanRoster(host, here, one);
        Check(p.Why == null && p.Recruit.Count == 1 && p.Recruit[0].Id == "amiri", "#483: a companion the host has and this copy has on its lost list (in AllCharacters, marked lost) is recruited here");
        p = Storyfix.PlanRoster(host, new List<Storyfix.RosterEntry> { E("main", "bpMain", true), E("linzi", "bpLinzi") }, one);
        Check(p.Why != null && p.Why.Contains("not on this copy's lost list") && p.Recruit.Count == 0, "a companion never made here (the game would make a new one with a new id): refused");
        p = Storyfix.PlanRoster(host, new List<Storyfix.RosterEntry> { E("main", "bpMain", true), E("amiri", "bpAmiri", true), E("linzi", "bpLinzi") }, one);
        Check(p.Why == null && p.Recruit.Count == 0, "the same roster: nothing to do");
        p = Storyfix.PlanRoster(host, new List<Storyfix.RosterEntry> { E("main", "bpMain", true), E("amiri", "bpOther", false, true), E("linzi", "bpLinzi") }, one);
        Check(p.Why != null && p.Why.Contains("another blueprint"), "same id, another blueprint: refused");
        p = Storyfix.PlanRoster(host, here, bp => 2);
        Check(p.Why != null && p.Why.Contains("exactly one"), "two companions of that blueprint on the lost list (the game's SingleOrDefault would throw): refused");
        p = Storyfix.PlanRoster(host, new List<Storyfix.RosterEntry> { E("main", "bpMain", true), E("amiri", "bpAmiri", true), E("linzi", "bpLinzi"), E("jaethal", "bpJ") }, one);
        Check(p.Why != null && p.Why.Contains("does not have") && p.Recruit.Count == 0, "a companion here that the host does not have: refused (leaving runs story actions)");
        var hostLost = new List<Storyfix.RosterEntry> { E("main", "bpMain", true), E("amiri", "bpAmiri", false, true) };
        p = Storyfix.PlanRoster(hostLost, new List<Storyfix.RosterEntry> { E("main", "bpMain", true), E("amiri", "bpAmiri", true) }, one);
        Check(p.Why != null && p.Why.Contains("has lost"), "a companion lost on the host but not here: refused (Unrecruit runs story actions)");
        p = Storyfix.PlanRoster(hostLost, new List<Storyfix.RosterEntry> { E("main", "bpMain", true), E("amiri", "bpAmiri", false, true) }, one);
        Check(p.Why == null && p.Recruit.Count == 0, "lost on both: nothing to do");
        p = Storyfix.PlanRoster(new List<Storyfix.RosterEntry> { E("main", "bpMain", true), E("wolf", "bpWolf", true, false, true) }, new List<Storyfix.RosterEntry> { E("main", "bpMain", true), E("wolf", "bpWolf", false, true, true) }, one);
        Check(p.Why == null && p.Recruit.Count == 0, "a pet is never recruited on its own (it follows its master)");
        var many = Enumerable.Range(0, Storyfix.MaxRecruits + 1).Select(i => E("c" + i, "bp" + i)).ToList();
        p = Storyfix.PlanRoster(many, many.Select(e => E(e.Id, e.Blueprint, false, true)).ToList(), one);
        Check(p.Why != null && p.Recruit.Count == 0, "more than " + Storyfix.MaxRecruits + " recruits at once: refused");
        Check(Storyfix.PlanRoster(null, here, one).Why != null, "no roster: refused");
    }

    static void InPlay() {
        var d = new Dictionary<string, string>();
        Storyfix.PutControllable(d, new[] { "main", "linzi" });
        var ctl = Storyfix.ReadControllable(d);
        Check(ctl != null && ctl.SequenceEqual(new[] { "main", "linzi" }), "the host's characters in play survive the round trip");
        Check(Storyfix.ReadControllable(new Dictionary<string, string>()) == null, "an older host sends none: not checked");
        Func<string, string> name = id => id == "linzi" ? "Linzi" : null;
        Check(Storyfix.InPlayLeft(ctl, new[] { "linzi", "main" }, name) == null, "the same characters in play (any order): nothing left");
        string left = Storyfix.InPlayLeft(ctl, new[] { "main", "tart" }, name);
        Check(left != null && left.Contains("not in play here: Linzi") && left.Contains("in play here only: tart"), "#483: what is still different after a party repair is named (" + left + ")");
        Check(Storyfix.InPlayLeft(null, new[] { "x" }, name) == null, "nothing from the host: not judged");
        string why = Storyfix.PartyBlocked(new[] { "main", "linzi" }, id => id == "linzi", null, name);
        Check(why != null && why.StartsWith("Linzi is on this copy's lost list"), "#483: a party member on this copy's lost list is refused before the party is changed (" + why + ")");
        Check(Storyfix.PartyBlocked(new[] { "main", "linzi" }, id => false, id => id == "main", name).Contains("detached"), "a detached member is refused too");
        Check(Storyfix.PartyBlocked(new[] { "main" }, id => false, id => false, name) == null, "nothing lost or detached: allowed");
    }

    static void Levels() {
        var d = new Dictionary<string, string>(); string why;
        Storyfix.PutLevels(d, new[] { new KeyValuePair<string, int>("main", 3), new KeyValuePair<string, int>("linzi", 2) });
        var book = new Storyfix.PlanBook();
        book.Record("main", 3, true, "{plan3}");
        book.PutPlans(d, new[] { "main", "linzi" });
        var host = Storyfix.ReadLevels(d, out why);
        Check(host != null && host["main"] == 3 && host["linzi"] == 2, "the host's levels survive the round trip");
        bool drop;
        Check(Storyfix.ReadPlan(d, "main", 3, out drop) == "{plan3}" && drop, "a kept plan comes with its 'drop plans' flag");

        var here = new Dictionary<string, int> { { "main", 2 }, { "linzi", 2 } };
        Func<string, int> lvl = id => here.ContainsKey(id) ? here[id] : -1;
        Func<string, int, bool> has = (id, l) => Storyfix.ReadPlan(d, id, l, out drop) != null;
        var p = Storyfix.PlanLevels(host, lvl, has, 0);
        Check(p.Why == null && p.Steps.Count == 1 && p.Steps[0].Id == "main" && p.Steps[0].From == 2 && p.Steps[0].To == 3, "a missed level-up with the host's plan is replayed (" + p.Why + ")");
        p = Storyfix.PlanLevels(host, lvl, has, 1);
        Check(p.Why != null && p.Steps.Count == 0, "a level-up made here that still waits for the host: refused");
        here["main"] = 1;
        p = Storyfix.PlanLevels(host, lvl, has, 0);
        Check(p.Why != null && p.Why.Contains("no record") && p.Steps.Count == 0, "a level without the host's plan (before this session): refused");
        here["main"] = 4;
        p = Storyfix.PlanLevels(host, lvl, has, 0);
        Check(p.Why != null && p.Why.Contains("cannot be taken back"), "a character higher here than on the host: refused (never lowered in place)");
        here["main"] = 3;
        p = Storyfix.PlanLevels(host, lvl, has, 0);
        Check(p.Why == null && p.Steps.Count == 0, "the same levels: nothing to do");
        p = Storyfix.PlanLevels(new Dictionary<string, int> { { "ghost", 5 } }, lvl, has, 0);
        Check(p.Why != null && p.Why.Contains("not in play here") && p.Steps.Count == 0, "#483: a character the host has in play and this copy has not is refused (it was 'done' with nothing replayed)");
        var sums = new Dictionary<string, int> { { "main", 3 }, { "linzi", 2 } };
        Check(Storyfix.LevelsLeft(sums, new Dictionary<string, int> { { "linzi", 2 }, { "main", 3 } }, null) == null, "levels in step after a replay: nothing left");
        string lleft = Storyfix.LevelsLeft(sums, new Dictionary<string, int> { { "main", 2 }, { "pet", 1 } }, id => id == "linzi" ? "Linzi" : null);
        Check(lleft != null && lleft.Contains("main level 2 here, 3 on the host") && lleft.Contains("Linzi not in play here") && lleft.Contains("pet in play here only"), "#483: what is left after a replay is named (" + lleft + ")");
        // wiki 9 (animal companions): the pet is in ControllableCharacters, so story.levels carries it; the host has no plan for it.
        var withPet = new Dictionary<string, int> { { "main", 3 }, { "linzi", 2 }, { "wolf", 4 } };
        here["main"] = 2; here["wolf"] = 3;
        Func<string, bool> pet = id => id == "wolf";
        p = Storyfix.PlanLevels(withPet, lvl, has, 0);
        Check(p.Why != null && p.Why.Contains("wolf"), "without knowing pets, a pet behind the host refuses the whole repair (" + p.Why + ")");
        p = Storyfix.PlanLevels(withPet, lvl, has, 0, pet);
        Check(p.Why == null && p.Steps.Count == 1 && p.Steps[0].Id == "main", "a pet behind the host is left to its master's replay, not planned (" + p.Why + ")");
        Check(Storyfix.LevelsLeft(withPet, new Dictionary<string, int> { { "main", 3 }, { "linzi", 2 }, { "wolf", 3 } }, null).Contains("wolf level 3 here, 4 on the host"),
            "a pet that did not grow with its master's replay is still named afterwards");
        here["wolf"] = 5;
        p = Storyfix.PlanLevels(withPet, lvl, has, 0, pet);
        Check(p.Why != null && p.Why.Contains("cannot be taken back"), "a pet higher here than on the host: still refused");
        here["wolf"] = 4; here["main"] = 3;
        p = Storyfix.PlanLevels(withPet, lvl, has, 0, pet);
        Check(p.Why == null && p.Steps.Count == 0, "pet and master as on the host: nothing to do");
        here.Remove("wolf");
        p = Storyfix.PlanLevels(withPet, lvl, has, 0, pet);
        Check(p.Why != null && p.Why.Contains("not in play here"), "a pet the host has in play and this copy has not: still refused");
        here["main"] = 3;
        var far = new Dictionary<string, int> { { "a", 1 + Storyfix.MaxLevels + 1 } };
        p = Storyfix.PlanLevels(far, id => 1, (id, l) => true, 0);
        Check(p.Why != null && p.Why.Contains("more than") && p.Steps.Count == 0, "more than " + Storyfix.MaxLevels + " levels apart: refused");
        Check(Storyfix.PlanLevels(null, lvl, has, 0).Why != null, "no levels: refused");
        var badLevel = new Dictionary<string, string> { { "levels", "1" }, { "lv:x", "abc" } };
        Check(Storyfix.ReadLevels(badLevel, out why) == null && why.Contains("does not read"), "an unreadable level: refused");
    }

    static void Book() {
        var book = new Storyfix.PlanBook(); var d = new Dictionary<string, string>(); bool drop;
        book.Record("u", 2, false, "{a2}"); book.Record("u", 3, false, "{a3}");
        book.Record("u", 3, true, "{b3}");
        book.PutPlans(d, new[] { "u" });
        Check(Storyfix.ReadPlan(d, "u", 3, out drop) == "{b3}" && drop && Storyfix.ReadPlan(d, "u", 2, out drop) == "{a2}", "a level taken again replaces the old plan for it");
        book.Record("u", 2, false, "{c2}");
        d.Clear(); book.PutPlans(d, new[] { "u" });
        Check(Storyfix.ReadPlan(d, "u", 2, out drop) == "{c2}" && Storyfix.ReadPlan(d, "u", 3, out drop) == null, "a lower level taken again (the host reloaded) drops the plans above it");
        for (int l = 1; l <= Storyfix.PlanBook.PerUnit + 3; l++) book.Record("v", l, false, "{v" + l + "}");
        d.Clear(); book.PutPlans(d, new[] { "v" });
        Check(d.Count == Storyfix.PlanBook.PerUnit && Storyfix.ReadPlan(d, "v", Storyfix.PlanBook.PerUnit + 3, out drop) != null && Storyfix.ReadPlan(d, "v", 1, out drop) == null, "the newest " + Storyfix.PlanBook.PerUnit + " plans per character are kept");
        for (int i = 0; i < Storyfix.PlanBook.MaxUnits + 5; i++) book.Record("w" + i, 1, false, "{w}");
        Check(book.Count <= Storyfix.PlanBook.PerUnit * Storyfix.PlanBook.MaxUnits, "the book stays small (" + book.Count + " plans)");
        book.Record("", 1, false, "{x}"); book.Record("z", 0, false, "{x}"); book.Record("z", 1, false, "");
        d.Clear(); book.PutPlans(d, new[] { "", "z", null });
        Check(d.Count == 0, "no id, level 0 or no plan: not kept");
        Check(Storyfix.ReadPlan(new Dictionary<string, string> { { "lp:u:2", "x" } }, "u", 2, out drop) == null, "a malformed plan entry reads as none");
    }

    static void Counters() {
        var c = new Storyfix.Counts();
        Check(c.Line() == "none" && c.Metrics().Count == 0, "nothing counted yet");
        c.Tried(new[] { "story.party", "story.levels" }); c.Done(new[] { "story.party" }); c.FellBack(new[] { "story.levels" });
        var m = c.Metrics();
        Check(m["storyfix.party.tried"] == 1 && m["storyfix.party.done"] == 1 && m["storyfix.party.fallback"] == 0 && m["storyfix.levels.fallback"] == 1, "metrics per key: tried, done, fell back");
        c.Clear();
        c.Tried(new[] { "story.party", "story.levels" }); c.Applied(new[] { "story.party", "story.levels" }); c.Done(new[] { "story.party" }); c.Unverified(new[] { "story.levels" }); c.FellBack(new[] { "story.levels" });
        m = c.Metrics();
        Check(m["storyfix.party.applied"] == 1 && m["storyfix.party.done"] == 1 && m["storyfix.levels.applied"] == 1 && m["storyfix.levels.done"] == 0 && m["storyfix.levels.unverified"] == 1,
            "#483: applied and done are counted apart; done only for a correction found in step");
        Check(c.Line() == "story.levels 1/0/1 (applied 1, still differed 1), story.party 1/1/0", "one log line, with what was applied but did not take (" + c.Line() + ")");
        c.Clear();
        Check(c.TriedOf("story.party") == 0, "cleared with the session");
        // Run A on 0.9.4 (repair-levels): an earlier scenario's repair made storyfix-done pass at once.
        c.Tried(new[] { "story.levels" }); c.Done(new[] { "story.levels" });
        Check(c.SinceMark().DoneOf("story.levels") == 1, "before any mark, since-mark is every count");
        c.Mark();
        Check(c.SinceMark().DoneOf("story.levels") == 0 && c.SinceMark().TriedOf("story.levels") == 0 && c.SinceMark().Line() == "none" && c.DoneOf("story.levels") == 1,
            "after a scenario's mark, an earlier repair does not count for it; the session's totals stay");
        c.Tried(new[] { "story.levels" }); c.Applied(new[] { "story.levels" }); c.Done(new[] { "story.levels" });
        Check(c.SinceMark().DoneOf("story.levels") == 1 && c.SinceMark().AppliedOf("story.levels") == 1 && c.DoneOf("story.levels") == 2 && c.SinceMark().Line() == "story.levels 1/1/0",
            "a repair after the mark counts once since the mark (" + c.SinceMark().Line() + ")");
        c.Clear();
        Check(c.SinceMark().Line() == "none", "a cleared session has no mark left over");
    }

    static string Root() {
        string root = Directory.GetCurrentDirectory();
        while (root != null && !File.Exists(Path.Combine(root, "AGENTS.md"))) root = Path.GetDirectoryName(root);
        return root;
    }

    static string Src(string rel) { return File.ReadAllText(Path.Combine(Root(), rel)); }

    static void Wiring() {
        string repair = Src("src/Game/GameBridge.Repair.cs");
        Check(repair.Contains("Storyfix.KeysOn()") && repair.Contains("Storyfix.ApplyOrder(keys)"), "GameBridge offers the switched-on keys and applies them roster, party, levels first");
        Check(repair.Contains("case Storyfix.PartyKey:") && repair.Contains("case Storyfix.RosterKey:") && repair.Contains("case Storyfix.LevelsKey:"), "each key has its own repair");
        Check(repair.Contains("AddToParty = false") && repair.Contains("OnRecruit = new Kingmaker.ElementsSystem.ActionList { Actions = new Kingmaker.ElementsSystem.GameAction[0] }"), "the recruit runs no story actions and does not open the party screen");
        Check(repair.Contains("ApplyingRemote = true;"), "repairs run as remote changes (no message goes back to the host)");
        string core = Src("src/Game/GameBridge.cs");
        Check(core.Split(new[] { "_planBook.Record(" }, StringSplitOptions.None).Length == 3, "the host keeps the plan of its own level-ups and of the ones it took");
        string session = Src("src/Session.cs");
        Check(session.Contains("StoryFixes.Tried(keys)") && session.Contains("StoryFixes.Applied(applied)") && session.Contains("StoryFixes.Done(inStep)") && session.Contains("StoryFixes.FellBack(storyKeys)"), "the session counts tries, corrections and fallbacks");
        Check(!session.Contains("StoryFixes.Done(applied)"), "#483: a correction is never counted done just because the game layer applied it");
        Check(core.Contains("Storyfix.RosterToken(u.UniqueId, OnLostList(player, u))"), "#483: story.roster marks lost companions");
        Check(repair.Contains("Storyfix.PartyBlocked(") && repair.Contains("BringPartyIntoPlay(player)") && repair.Contains("InPlayLeft(v)") && repair.Contains("Storyfix.LevelsLeft("),
            "#483: the party repair refuses lost members, brings members into play, and party and levels check their result");
        Check(Src("src/TestBot.cs").Contains("_session.StoryFixes.Metrics()"), "the counters reach the bot's METRICS");
    }

    static void Scenarios() {
        foreach (var name in new[] { "repair-party", "repair-roster", "repair-levels" }) {
            string path = Path.Combine(Root(), "tests/scenarios/" + name + ".txt");
            Check(File.Exists(path), "scenario " + name + " exists");
            if (!File.Exists(path)) continue;
            string text = File.ReadAllText(path);
            Check(text.Contains("log-unseen asked for a fresh save") && text.Contains("storyfix-done"), name + ": checks that no fresh save was asked for and that the key was corrected in place");
        }
    }
}
