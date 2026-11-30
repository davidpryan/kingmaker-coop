using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "door" (issue #220): the death's door mark is the host's. The list, when it is sent, the revive rule, twice in a row. No ports.</summary>
static class DoorTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[door] " + what); if (!ok) failed++; }

    public static int Run() {
        failed = 0;
        try { Lists(); Sending(); Revive(); Watch(); Switch(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "DOOR PASSED" : "DOOR: " + failed + " FAILED");
        return failed;
    }

    static void Lists() {
        Check(Door.List(null) == "" && Door.List(new string[0]) == "", "nobody marked: the empty list");
        Check(Door.List(new[] { "b", "a", "b", "", null, "x,y" }) == "a,b", "sorted, each id once, empty and broken ids left out");
        Check(Door.Parse("").Count == 0 && Door.Parse(null).Count == 0, "the empty list reads as nobody");
        var set = Door.Parse("a,b,,c");
        Check(set.Count == 3 && set.Contains("a") && set.Contains("c"), "read back as a set");
        Check(Door.List(Door.Parse("u2,u1")) == "u1,u2", "round trip");
        Check(Door.KeyValue(true) == "yes" && Door.KeyValue(false) == "no", "the state check's value");
    }

    static void Sending() {
        var s = new DoorSend();
        Check(s.Due("", 0), "the first list is sent, also when empty (a joined copy then knows the host's value)");
        Check(!s.Due("", 1) && !s.Due("", Door.ResendSeconds - 0.5), "not again while unchanged");
        Check(s.Due("", Door.ResendSeconds), "again after " + Door.ResendSeconds + " s");
        Check(s.Due("u1", Door.ResendSeconds + 1) && !s.Due("u1", Door.ResendSeconds + 2), "a change is sent at once, and once");
        Check(s.Due("", Door.ResendSeconds + 3), "the mark gone (a rest): sent at once");
        s.Forget();
        Check(s.Due("", Door.ResendSeconds + 4), "after Forget the list is sent afresh");
    }

    static void Revive() {
        Check(Door.AfterRevive(true, null), "#220: marked here, host's value not known: the mark is kept through the revive");
        Check(!Door.AfterRevive(false, null), "not marked, host's value not known: stays unmarked");
        Check(Door.AfterRevive(false, true), "the host has the mark: marked after the revive although this copy had none");
        Check(!Door.AfterRevive(true, false), "the host has no mark (a real resurrection there): none after the revive");
    }

    static void Watch() {
        var w = new DoorWatch();
        Check(!w.Look("u", false, false) && !w.Look("u", true, true), "the same on both copies: nothing to do");
        Check(!w.Look("u", false, true), "differs once: wait (the host's list may be a moment old)");
        Check(w.Look("u", false, true), "differs twice in a row: set to the host's");
        Check(!w.Look("u", false, true) && w.Look("u", false, true), "if the set did not hold, again after two more looks");
        Check(!w.Look("u", true, false) && !w.Look("u", false, false) && !w.Look("u", true, false), "a look in step in between starts the count again");
        Check(!w.Look("v", true, false) && w.Look("u", true, false) && w.Look("v", true, false), "counted per character");
        w.Forget();
        Check(!w.Look("u", true, false) && !w.Look("", true, false) && !w.Look(null, true, false), "Forget clears the counts; no id, nothing set");
    }

    static void Switch() {
        var f = FeatureSwitches.Find(FeatureSwitches.DeathDoor);
        Check(f != null && f.Side == "client" && !f.OptIn && FeatureSwitches.On(FeatureSwitches.DeathDoor), "the switch 'deathdoor' exists, is the joined player's and is on by default");
        Check(!Session.IsReportOnly("party.Valerie.door"), "party.<who>.door is a real state-check key while the switch is on");
        FeatureSwitches.Set(FeatureSwitches.DeathDoor, false);
        try { Check(Session.IsReportOnly("party.Valerie.door") && !Session.IsReportOnly("party.Valerie.dead"), "switched off: the key is report-only (and only that key)"); }
        finally { FeatureSwitches.Set(FeatureSwitches.DeathDoor, true); }
    }
}
