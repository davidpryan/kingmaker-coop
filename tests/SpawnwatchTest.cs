using System;
using System.Linq;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Issue #179: where a unit spawned by the bot is on each copy, and which vendor blueprint the bot takes. No ports.</summary>
static class SpawnwatchTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[spawnwatch] " + what); if (!ok) failed++; }

    public static int Run() {
        try { States(); Checks(); Blueprints(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "SPAWNWATCH PASSED" : "SPAWNWATCH: " + failed + " FAILED");
        return failed;
    }

    static KeyValuePair<string, string>[] O(params string[] s)
    {
        var list = new List<KeyValuePair<string, string>>();
        for (int i = 0; i + 1 < s.Length; i += 2) list.Add(new KeyValuePair<string, string>(s[i], s[i + 1]));
        return list.ToArray();
    }

    static void States()
    {
        Check(Spawnwatch.State(false, false, false, false, false) == "none", "nothing spawned: none");
        Check(Spawnwatch.State(true, true, false, true, false) == "waiting", "made while paused: on the game's list, not in the area yet: waiting");
        Check(Spawnwatch.State(true, false, true, true, false) == "here", "in the area and in the game: here");
        Check(Spawnwatch.State(true, false, true, false, false) == "hidden", "in the area with IsInGame false: hidden");
        Check(Spawnwatch.State(true, false, false, true, false) == "gone" && Spawnwatch.State(true, false, true, true, true) == "gone" && Spawnwatch.State(true, true, false, true, true) == "gone", "neither in the area nor waiting, or marked destroyed: gone");
        Check(Spawnwatch.State(true, true, true, true, false) == "here" && Spawnwatch.State(true, true, true, false, false) == "hidden", "still on the game's list but already in the area: here or hidden, not waiting (mutation twin spawnwatch_waiting_in_area)");
        string w = Spawnwatch.Explain("waiting", "Peddler", true, "Pause", false);
        Check(w.Contains("has not entered the area") && w.Contains("the game is paused (mode Pause)") && w.Contains("unpause"), "a waiting unit explains itself: paused, enters when unpaused (" + w + ")");
        Check(Spawnwatch.Explain("hidden", "Peddler", false, "Default", false).Contains("IsInGame is false") && Spawnwatch.Explain("gone", "Peddler", false, "Default", true).Contains("destroyed by the game")
            && Spawnwatch.Explain("gone", "Peddler", false, "Default", false).Contains("neither in the area nor waiting"), "hidden and gone say which it is");
        Check(Spawnwatch.Change("", "waiting", "id1", "why", 0) == null && Spawnwatch.Change("here", "here", "id1", "why", 3) == null, "no line for a new waiting unit or no change");
        string gone = Spawnwatch.Change("here", "gone", "id1", "it was destroyed", 4.2f);
        Check(gone != null && gone.Contains("disappeared on this copy 4 s after it was made") && gone.Contains("was here, now gone") && gone.Contains("it was destroyed"), "a unit that goes is one log line with the time and the reason (" + gone + ")");
        Check((Spawnwatch.Change("waiting", "here", "id1", "", 9) ?? "").Contains("entered the area 9 s after"), "entering the area after a pause is logged");
    }

    static void Checks()
    {
        string a = Spawnwatch.Check("the host", "here", "x is in the area", O("player 2", "here"));
        Check(a == "ok: state here: here on the host, here on player 2", "on every copy: ok (" + a + ")");
        // what #179's run looked like if the host had lost it while the client kept it
        string b = Spawnwatch.Check("the host", "gone", "x was destroyed", O("player 2", "here"));
        Check(b.StartsWith("fail: state gone: the spawned unit is on one copy only (gone on the host, here on player 2)") && b.Contains("x was destroyed"), "missing on the host, present on the client: fail, 'on one copy only' (" + b + ")");
        string c = Spawnwatch.Check("this client", "here", "x is here", O("the host", "hidden"));
        Check(c.StartsWith("fail: state here: the spawned unit is on one copy only (here on this client, hidden on the host)"), "the client's own check names it too (" + c + ")");
        Check(Spawnwatch.Check("the host", "gone", "why", O("player 2", "gone")).StartsWith("fail: state gone: the spawned unit is gone on every copy"), "gone everywhere: fail, not 'one copy only'");
        // what the client's log of that run shows: made while paused
        string d = Spawnwatch.Check("the host", "waiting", "paused", O("player 2", "waiting"));
        Check(d.StartsWith("skip: state waiting: the spawned unit has not entered the area on any copy") && d.Contains("paused"), "every copy still waits (paused): skip with the reason, not a fail (" + d + ")");
        Check(Spawnwatch.Check("the host", "here", "why", O("player 2", "waiting")).StartsWith("fail: state here: the spawned unit entered the area on one copy and still waits on another"), "in the area on one copy, waiting on the other: fail");
        // #235: the wording no longer claims the copies' pause states differ (in the run both were paused)
        Check(Spawnwatch.Check("the host", "here", "why", O("player 2", "waiting")).Contains("a pause reached the waiting copy before its game had added the unit"), "#235: 'here' on one copy and 'waiting' on another is explained by a pause that arrived with the spawn");
        // #235, part "enternow": when a joined copy adds the units made for the host itself
        Check(Spawnwatch.EnterNowDue(1, true, false, true), "#235: a unit made for the host waits and this copy is paused: add it now");
        Check(!Spawnwatch.EnterNowDue(1, false, false, true), "#235: not paused: the game's own next tick adds it, nothing to do");
        Check(!Spawnwatch.EnterNowDue(0, true, false, true) && !Spawnwatch.EnterNowDue(2, true, true, true) && !Spawnwatch.EnterNowDue(2, true, false, false), "#235: nothing waiting, a loading screen, or the switch off: left to the game");
        Check(FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.EnterNow && f.Side == "client" && !f.OptIn) && FeatureSwitches.On(FeatureSwitches.EnterNow), "#235: the switch 'enternow' exists, is a joined copy's, and is on by default");
        string l1 = Spawnwatch.EnterNowLine(new List<string> { "FirstKobold" }, 0, "Pause");
        Check(l1.StartsWith("the host's FirstKobold added to the area while this game is paused (mode Pause)"), "#235: the log line names the unit and the pause (" + l1 + ")");
        Check(Spawnwatch.EnterNowLine(new List<string> { "a", "b", "c", "d", "e", "f" }, 0, "Pause").Contains("a, b, c, d and 2 more"), "#235: many units are named up to four");
        Check(Spawnwatch.EnterNowLine(new List<string> { "a" }, 2, "Pause").Contains("2 other unit(s) made for the host still wait"), "#235: units left waiting are counted in the line");
        Check(Spawnwatch.EnterNowLine(new List<string>(), 1, "Pause").StartsWith("1 unit(s) made for the host could not be added while this game is paused"), "#235: a failed attempt is said plainly, with what happens next");
        string e = Spawnwatch.Check("the host", "here", "x is here", null);
        Check(e.StartsWith("ok: state here") && Spawnwatch.Check("the host", "waiting", "paused", O()).Contains("no report from another copy yet"), "without a report from another copy the own state decides, and the answer says so");
        Check(Spawnwatch.Check("this client", "none", "nothing was spawned on this copy in this area", null).StartsWith("fail: state none"), "nothing spawned here: fail");
        Check(Spawnwatch.Check("the host", "here", "x", O("player 2", "none")).Contains("on one copy only"), "a copy that never made it counts as missing");
        Check(TestBot.WordsAfter(a, "state", 1) == "here" && TestBot.WordsAfter(b, "state", 1) == "gone", "expect-same state reads the state word");
    }

    static void Blueprints()
    {
        string[] plain = { "AddVendorItems" };
        Check(Spawnwatch.Unsuitable(plain, new[] { "BlueprintAiAttack" }, true) == null, "a plain merchant: nothing against it");
        Check((Spawnwatch.Unsuitable(new[] { "AddVendorItems", "DropLootAndDestroyOnDeactivate" }, null, true) ?? "").Contains("DropLootAndDestroyOnDeactivate"), "a component that destroys the unit: unsuitable, named");
        Check((Spawnwatch.Unsuitable(plain, new[] { "BlueprintAiRunAway" }, true) ?? "").Contains("runs to an exit"), "a run-away brain: unsuitable");
        Check((Spawnwatch.Unsuitable(plain, null, false) ?? "").Contains("no model"), "no model: unsuitable");
        Check(Spawnwatch.Extras(new[] { "AddVendorItems", "ChangeVendorPrices", "AddSharedVendor" }) == 0 && Spawnwatch.Extras(new[] { "AddVendorItems", "Experience", "AddTags" }) == 2 && Spawnwatch.Extras(null) == 0, "extras counts the components beyond the vendor ones");
        // the order spawn vendor uses: suitable first, then fewest extras, then name, then guid
        Check(Spawnwatch.Compare(true, 5, "Zed", "1", false, 0, "Abe", "0") < 0, "a suitable blueprint comes before an unsuitable one whatever the name");
        Check(Spawnwatch.Compare(true, 1, "Zed", "1", true, 3, "Book_Peddler", "0") < 0, "fewer other components first: not simply the first by name");
        Check(Spawnwatch.Compare(true, 1, "Abe", "2", true, 1, "Zed", "1") < 0 && Spawnwatch.Compare(true, 1, "Abe", "2", true, 1, "Abe", "1") > 0 && Spawnwatch.Compare(true, 1, "Abe", "1", true, 1, "Abe", "1") == 0, "then by name, then by guid: the same choice on every copy");
    }
}
