// Game data scan row 11 (switch "itemtrig"): item triggers decided by the host (src/Itemtrig.cs) on the health
// triggers' channel and lines (src/Healthtrig.cs, kinds itemadd / itemrem). No sockets.
using System;
using System.Collections.Generic;
using KingmakerCoop;

static class ItemtrigTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[itemtrig] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        Check(Itemtrig.Fires(true, true) && !Itemtrig.Fires(false, true) && !Itemtrig.Fires(true, false), "fires only for the trigger's item in the party's inventory (the game's own test)");
        Check(Itemtrig.SkipHere(true, true) && !Itemtrig.SkipHere(true, false) && !Itemtrig.SkipHere(false, true), "a joined copy skips its own firing only with the switch on and the host deciding");
        Check(Itemtrig.SendFromHere(true, 2, true) && !Itemtrig.SendFromHere(true, 1, true) && !Itemtrig.SendFromHere(false, 2, true) && !Itemtrig.SendFromHere(true, 2, false),
            "the host names a firing only with someone joined and only when the list runs");
        Check(Itemtrig.Kind(true) == Healthtrig.ItemAdd && Itemtrig.Kind(false) == Healthtrig.ItemRemove, "add and remove are two kinds");

        // The channel: an item firing survives the subject/value round trip and is told apart from health triggers.
        var f = new Healthtrig.Fired { Kind = Healthtrig.ItemAdd, FactGuid = "abc123", FactName = "AreaFoo", Index = 4, ComponentName = "$ItemTrigger$42" };
        Healthtrig.Fired back;
        Check(Healthtrig.FromDecision(Healthtrig.Subject(f), Healthtrig.Value(f), out back) && back.Kind == Healthtrig.ItemAdd && back.FactGuid == "abc123" && back.Index == 4 && back.OwnerId == null && back.ComponentName == "$ItemTrigger$42",
            "an item firing reads back from the decision channel");
        Check(Healthtrig.IsItem(back.Kind) && !Healthtrig.IsItem(Healthtrig.Unit) && Healthtrig.KnownKind(Healthtrig.ItemRemove), "item kinds are known kinds, and only they are items");
        Check(Healthtrig.Subject(f) != Healthtrig.Subject(new Healthtrig.Fired { Kind = Healthtrig.ItemRemove, FactGuid = "abc123", Index = 4 }), "the add and the remove of one trigger are different subjects");
        Healthtrig.Fired dec;
        Check(Healthtrig.Decode(Healthtrig.Encode(f), out dec) && dec.Kind == Healthtrig.ItemAdd, "the old message form reads an item firing too");
        Check(Healthtrig.Describe(f).StartsWith("ItemTrigger (item added) #4"), "the log names it: " + Healthtrig.Describe(f));
        Check(Healthtrig.Matches(f, Healthtrig.ItemAdd, "abc123", 4, "$ItemTrigger$42", null) && !Healthtrig.Matches(f, Healthtrig.ItemAdd, "abc123", 5, null, null),
            "a local trigger matches by fact and index");
        Check(Itemtrig.SkippedLine("StoryKey", true, "AreaFoo").Contains("StoryKey entered") && Itemtrig.SkippedLine(null, false, null).Contains("an item left"), "the skip line");

        Check(FeatureSwitches.Find(FeatureSwitches.ItemTrig) != null && FeatureSwitches.On(FeatureSwitches.ItemTrig), "the switch itemtrig exists and is on by default");
        return failed;
    }
}
