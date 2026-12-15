using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Area D of #354 (#307, #314): which cutscene, book event or chapter screen the bot opens, the answers it takes, what it remembers. No ports.</summary>
static class ScenepickTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[scenepick] " + what); if (!ok) failed++; }

    public static int Run() {
        failed = 0;
        try { Commands(); Scenes(); Picking(); Kinds(); Talks(); Answers(); Weary(); Memory(); Catch(); Ambient(); LastNeed(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "SCENEPICK PASSED" : "SCENEPICK: " + failed + " FAILED");
        return failed;
    }

    static void Ambient() {
        var ambient = new HashSet<string> { "JhodTRC_Idle(a)", "AkirosLeaving(b)" };
        Check(Scenepick.WithoutAmbient(new[] { "JhodTRC_Idle(a)", "AkirosLeaving(b)" }, ambient).Count == 0, "ambient: only the idle scenes playing counts as none");
        var left = Scenepick.WithoutAmbient(new[] { "JhodTRC_Idle(a)", "PlayerGoToStatue(c)" }, ambient);
        Check(left.Count == 1 && left[0] == "PlayerGoToStatue(c)", "ambient: the bot's own scene still counts");
        Check(Scenepick.WithoutAmbient(new[] { "x(1)" }, null).Count == 1, "ambient: no baseline, everything counts");
    }

    static Scenepick.Scene S(string name, string guid, params string[] commands) {
        return new Scenepick.Scene { Name = name, Guid = guid, Commands = commands.ToList() };
    }

    static void Commands() {
        Check(Scenepick.SafeCommand("CommandDelay") && Scenepick.SafeCommand("CommandLockControls") && Scenepick.SafeCommand("CommandMoveUnit"), "waits, the controls lock and unit moves are safe");
        Check(!Scenepick.SafeCommand("CommandAction") && !Scenepick.SafeCommand("CommandStartDialog") && !Scenepick.SafeCommand("CommandSkipTime") && !Scenepick.SafeCommand("CommandTeleportParty"),
            "game actions, conversations, time skips and teleports are not");
        Check(!Scenepick.SafeCommand("CommandSomethingNew") && !Scenepick.SafeCommand(null) && !Scenepick.SafeCommand("commanddelay"), "an unknown name is unsafe (exact names only)");
    }

    static void Scenes() {
        Check(Scenepick.Why(S("a", "1", "CommandDelay", "CommandBark")) == null, "a scene of safe commands may be played");
        var bg = S("a", "1", "CommandDelay"); bg.Background = true;
        Check(Scenepick.Why(bg).Contains("background"), "#307: a background cutscene is refused");
        var rep = S("a", "1", "CommandDelay"); rep.Repeats = true;
        Check(Scenepick.Why(rep).Contains("repeats"), "a repeating track would never end: refused");
        Check(Scenepick.Why(S("a", "1")).Contains("no commands"), "an empty scene: refused");
        Check(Scenepick.Why(S("a", "1", "CommandDelay", "CommandAction")).Contains("CommandAction"), "one unsafe command refuses it and is named");
        var par = S("a", "1", "CommandDelay"); par.ParamsOk = false;
        Check(Scenepick.Why(par).Contains("parameter"), "a parameter that cannot be worked out here: refused");
        var units = S("a", "1", "CommandMoveUnit"); units.UnitsOk = false;
        Check(Scenepick.Why(units).Contains("not in this area"), "a unit of another area: refused");
        Check(Scenepick.Why((Scenepick.Scene)null) != null, "nothing: refused");
        string line = Scenepick.Line(par);
        Check(line.StartsWith("a 1 cmds=1 waits=0s") && line.Contains("[no: "), "the list line names the guid, size and why not (" + line + ")");
    }

    static void Picking() {
        string why;
        var plain = S("plain", "b", "CommandDelay", "CommandBark");
        var locks = S("locks", "c", "CommandDelay", "CommandLockControls", "CommandBark", "CommandMoveCamera"); locks.Locks = true;
        var holds = S("holds", "d", "CommandMoveUnit"); holds.HoldsParty = "Linzi";
        var bad = S("bad", "a", "CommandAction");
        var list = new List<Scenepick.Scene> { bad, plain, holds, locks };
        Check(Scenepick.Pick(list, null, out why) == 3, "#308: a scene that locks the controls comes first (its refusal can show)");
        list.Remove(locks);
        Check(Scenepick.Pick(list, null, out why) == 2, "then one that holds a party member");
        list.Remove(holds);
        Check(Scenepick.Pick(list, null, out why) == 1, "then any safe one; never the unsafe one");
        var shorter = S("short", "z", "CommandDelay");
        list.Add(shorter);
        Check(Scenepick.Pick(list, null, out why) == 2, "fewer commands first");
        var same = S("same", "0", "CommandBark");
        list.Add(same);
        Check(Scenepick.Pick(list, null, out why) == 3, "same size: the smaller guid (every copy picks the same)");
        Check(Scenepick.Pick(list, "plai", out why) == 1, "a name part narrows the choice (case ignored)");
        var seen = S("seen", "y", "CommandDelay", "CommandBark", "CommandBark"); seen.DelaySeconds = Scenepick.PickMinDelaySeconds;
        list.Add(seen);
        Check(Scenepick.Pick(list, null, out why) == 4, "one that lasts " + Scenepick.PickMinDelaySeconds + " s of waits before a smaller one (still playing when the script looks)");
        list.Remove(seen);
        Check(Scenepick.Pick(list, "nothing", out why) == -1 && why.Contains("named like 'nothing'"), "nothing of that name: why says so");
        Check(Scenepick.Pick(new List<Scenepick.Scene> { bad }, null, out why) == -1 && why.Contains("list-cutscenes all"), "only unsafe ones: points to the list");
        var slow = S("slow", "s", "CommandDelay"); slow.DelaySeconds = Scenepick.PickMaxDelaySeconds + 1;
        var big = S("big", "t", Enumerable.Repeat("CommandDelay", Scenepick.PickMaxCommands + 1).ToArray());
        Check(Scenepick.Pick(new List<Scenepick.Scene> { slow, big }, null, out why) == -1 && why.Contains("none is short"), "a long or large scene is not picked (named ones can still be played)");
        var bgOnly = S("bg", "g", "CommandDelay"); bgOnly.Background = true;
        Check(Scenepick.Pick(new List<Scenepick.Scene> { bgOnly }, null, out why) == -1 && why.StartsWith("no foreground"), "background ones do not count as candidates");
    }

    static void Kinds() {
        Check(Scenepick.DialogKind("book") == "Book" && Scenepick.DialogKind("Interchapter") == "Interchapter" && Scenepick.DialogKind("chapter") == "Interchapter", "the game's DialogType names from script words");
        Check(Scenepick.DialogKind("common") == "Common" && Scenepick.DialogKind("any") == "" && Scenepick.DialogKind("bok") == null && Scenepick.DialogKind(null) == null, "any, and nothing for a wrong word");
    }

    static Scenepick.Talk T(string name, string kind, bool start, int choices, int nodes) {
        return new Scenepick.Talk { Name = name, Kind = kind, Startable = start, Choices = choices, Nodes = nodes };
    }

    static void Talks() {
        string why;
        var closed = T("closed", "Book", false, 2, 3);
        var fight = T("fight", "Book", true, 1, 3); fight.Fight = true;
        var trade = T("trade", "Book", true, 1, 3); trade.Trade = true;
        var plain = T("plain", "Book", true, 0, 2);
        var choose = T("choose", "Book", true, 1, 9);
        var common = T("common", "Common", true, 1, 1);
        Check(Scenepick.Why(closed).Contains("conditions") && Scenepick.Why(fight).Contains("fight") && Scenepick.Why(trade).Contains("trade") && Scenepick.Why(plain) == null, "why not: conditions, a fight, a trade");
        var list = new List<Scenepick.Talk> { closed, fight, trade, plain, choose, common };
        Check(Scenepick.PickTalk(list, "Book", null, out why) == 4, "#314: a book event with a choose-character step comes first, even when larger");
        list.Remove(choose);
        Check(Scenepick.PickTalk(list, "Book", null, out why) == 3, "else the startable one without a fight");
        Check(Scenepick.PickTalk(list, "Book", "clo", out why) == -1 && why.StartsWith("none of 1 Book"), "only ones that cannot start: why says how many");
        Check(Scenepick.PickTalk(list, "Interchapter", null, out why) == -1 && why.StartsWith("no Interchapter"), "none of the kind");
        var ic1 = T("ic1", "Interchapter", true, 0, 2);
        var ic2 = T("ic2", "Interchapter", true, 0, 8); ic2.Chapter = 2;
        var ic3 = T("ic3", "Interchapter", true, 0, 5); ic3.TimeSkip = true;
        var ics = new List<Scenepick.Talk> { ic1, ic2, ic3 };
        Check(Scenepick.PickTalk(ics, "Interchapter", null, out why) == 2, "a chapter screen that skips time or switches the chapter comes first, smaller first");
        Check(Scenepick.PickTalk(ics, "", null, out why) == 0, "'any': the smallest");
        string line = Scenepick.Line(ic2);
        Check(line == "ic2 Interchapter nodes=8 chapter=2 [can start]", "the list line (" + line + ")");
        Check(Scenepick.Line(closed).Contains("choose=2") && Scenepick.Line(closed).Contains("[no: "), "the list line names the choose-character answers and why not");
    }

    static void Answers() {
        Check(Scenepick.Through(new List<Scenepick.Offer>()) == -1 && Scenepick.Through(null) == -1, "nothing on offer: the game's Continue answer");
        var risky = new Scenepick.Offer { Risky = true };
        var locked = new Scenepick.Offer { Selectable = false };
        var fine = new Scenepick.Offer();
        Check(Scenepick.Through(new List<Scenepick.Offer> { locked, risky, fine }) == 2, "through: the first selectable answer that leads to no fight or trade");
        Check(Scenepick.Through(new List<Scenepick.Offer> { locked, risky }) == 1, "else the first selectable one");
        Check(Scenepick.Through(new List<Scenepick.Offer> { locked }) == 0, "else the first");
        bool now;
        var manual = new Scenepick.Offer { Manual = true, ToChoice = 0 };
        Check(Scenepick.TowardChoice(new List<Scenepick.Offer> { fine, manual }, out now) == -1 && now, "a choose-character answer on offer: stop, the next step is the player's");
        var far = new Scenepick.Offer { ToChoice = 4 };
        var near = new Scenepick.Offer { ToChoice = 2 };
        var nearLocked = new Scenepick.Offer { ToChoice = 1, Selectable = false };
        Check(Scenepick.TowardChoice(new List<Scenepick.Offer> { fine, far, nearLocked, near }, out now) == 3 && !now, "else the selectable answer nearest to one");
        Check(Scenepick.TowardChoice(new List<Scenepick.Offer> { fine }, out now) == -1 && !now, "none reachable: -1 without 'now'");
    }

    static void Weary() {
        var hours = new List<KeyValuePair<string, float>> { new KeyValuePair<string, float>("Main Hero", 13.7f), new KeyValuePair<string, float>("Linzi", 0f) };
        Check(Scenepick.Weary(hours, new[] { 2, 0 }) == "MainHero:2:13,Linzi:0:0", "weariness token: names without spaces, stacks, whole hours, party order");
        Check(Scenepick.Weary(null, null) == "none" && Scenepick.Weary(hours, null) == "MainHero:0:13,Linzi:0:0", "no party: none; stacks missing count as 0");
    }

    static void Memory() {
        var m = new SceneMemory();
        Check(m.Last(0) == null && m.HostLine() == "host: none announced", "nothing seen: cutscene-last has nothing");
        m.Heard("cutscene.start", "g1", "Scene1", 10);
        Check(m.Last(12).StartsWith("g1 Scene1 (announced by the host 2 s ago)") && m.HostLine() == "host: Scene1 playing", "the host's start is remembered as the last and as playing");
        m.Heard("cutscene.end", "g2", "Other", 13);
        Check(m.HostLine() == "host: Scene1 playing", "the end of another cutscene does not end this one");
        m.Heard("cutscene.end", "g1", "Scene1", 14);
        Check(m.HostLine() == "host: Scene1 ended" && m.LastGuid == "g1", "the host's end is heard; the last stays");
        m.StartedHere("g3", "Mine", 20);
        Check(m.Last(20).StartsWith("g3 Mine (started here"), "a cutscene started here becomes the last");
        m.Heard("cutscene.start", "g4", "Later", 25);
        Check(m.LastGuid == "g4" && m.LastFrom == "host", "a later announcement from the host becomes the last");
        m.Heard("cutscene.start", "", "x", 30); m.StartedHere(null, "x", 31);
        Check(m.LastGuid == "g4", "a message without a guid changes nothing");
    }

    static Scenecatch.Entry E(string guid, bool finished = false, bool destroyed = false, bool background = false) {
        return new Scenecatch.Entry { Guid = guid, Finished = finished, Destroyed = destroyed, Background = background };
    }

    /// <summary>#364: the cutscene catch-up looks through every cutscene entry (Game.State.Cutscenes), by blueprint.</summary>
    static void Catch() {
        var here = new List<Scenecatch.Entry> { E("other"), E("g1"), E("g1", finished: true), E("g1", destroyed: true), E("g1", background: true), null, E("g1") };
        var stop = Scenecatch.ToStop(here, "g1");
        Check(stop.SequenceEqual(new[] { 1, 6 }), "#364: every foreground entry with the host's blueprint still playing is stopped, as the stop_cutscenes cheat matches");
        Check(Scenecatch.ToStop(here, "nope").Count == 0 && Scenecatch.ToStop(here, "").Count == 0 && Scenecatch.ToStop(null, "g1").Count == 0, "no match, no guid or no list: nothing stopped");
        Check(Scenecatch.ToStop(new List<Scenecatch.Entry> { E("g1", finished: true) }, "g1").Count == 0, "a finished entry of the same blueprint is left alone");
        Check(Scenecatch.AskHost(1) && !Scenecatch.AskHost(0), "the host is asked only when the scene was found playing here (not a save for a scene already over)");
        Check(Scenecatch.Outcome("Intro", 0, 0).Contains("not playing here") && Scenecatch.Outcome("Intro", 2, 1).Contains("stopped 1 of 2"), "the outcome says what was found and stopped");
        Check(Scenecatch.DoneAnswer(false, 0, 0, "", true, true).StartsWith("fail: catch-up is off"), "done: off is a failure that says so");
        Check(Scenecatch.DoneAnswer(true, 1, 1, "x stopped", false, false) == "ok: x stopped", "done: ok once one was found and stopped");
        Check(Scenecatch.DoneAnswer(true, 1, 0, "not playing here", false, false) == "fail: not playing here", "done: a catch-up that found nothing fails (the #364 fault)");
        Check(TestBot.IsSkip(Scenecatch.DoneAnswer(true, 0, 0, "", false, false)), "done: the scene here ended by itself first: skip (the round cannot show it)");
        Check(Scenecatch.DoneAnswer(true, 0, 0, "", true, false).StartsWith("fail: not yet") && Scenecatch.DoneAnswer(true, 0, 0, "", true, true).Contains("waiting out the lag")
            && Scenecatch.DoneAnswer(true, 0, 0, "", false, true).StartsWith("fail: not yet"), "done: still playing or the lag still running: not yet (for retry)");
    }

    /// <summary>PC fixture job 2026-12-15 (hour-of-rage-late): "cutscene-last need" fails when no cutscene came.</summary>
    static void LastNeed() {
        Check(SceneMemory.LastAnswer(null, new[] { "cutscene-last" }).StartsWith("skip:"), "cutscene-last without need: none is a skip (a print, as before)");
        Check(SceneMemory.LastAnswer(null, new[] { "cutscene-last", "need" }).StartsWith("fail:"), "cutscene-last need: none is a FAIL, never a skip that hollows the rest");
        string seen = "cdc8 EvilLebedaComes (started here 3 s ago)";
        Check(SceneMemory.LastAnswer(seen, new[] { "cutscene-last", "need", "EvilLebedaComes" }).StartsWith("ok:"), "the named cutscene is ok");
        Check(SceneMemory.LastAnswer(seen, new[] { "cutscene-last", "need", "Other" }).StartsWith("fail:"), "another cutscene than the named one fails");
        Check(SceneMemory.LastAnswer(seen, new[] { "cutscene-last" }) == "ok: " + seen, "a seen cutscene is ok with its line");
    }

}
