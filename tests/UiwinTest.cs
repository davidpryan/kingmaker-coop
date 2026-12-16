using System;
using KingmakerCoop;

/// <summary>The answers of the test bot's "ui-*" words (src/Uiwin.cs, issue #1114).</summary>
static class UiwinTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[uiwin] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        string a = Uiwin.DropVerdict("equip", "Ring", "Ring", true, true, false);
        Check(a.StartsWith("ok:") && !a.Contains("redrew"), "equip: worn afterwards, slot unchanged: ok");
        a = Uiwin.DropVerdict("equip", "Ring", "Cloak", true, true, false);
        Check(a.StartsWith("ok:") && a.Contains("showed Cloak"), "equip: worn, but the slot showed another item at the drop: ok with the note");
        a = Uiwin.DropVerdict("unequip", "Ring", "Ring", true, false, false);
        Check(a.StartsWith("ok:"), "unequip: in the stash afterwards: ok");
        a = Uiwin.DropVerdict("equip", "Ring", "Ring", false, false, false);
        Check(a.StartsWith("fail:") && a.Contains("gone"), "an item neither in the party inventory nor worn is lost: fail (a correction or the drop ate it)");
        a = Uiwin.DropVerdict("equip", "Ring", "Ring", true, false, true);
        Check(a.StartsWith("skip:"), "the game's own refusal is a skip, not a sync fault");
        a = Uiwin.DropVerdict("equip", "Ring", "Ring", true, false, false);
        Check(a.StartsWith("fail:") && a.Contains("not worn"), "no refusal, yet not worn: fail");
        a = Uiwin.DropVerdict("unequip", "Ring", "", true, true, false);
        Check(a.StartsWith("fail:") && a.Contains("still worn") && a.Contains("nothing"), "unequip: still worn, slot empty at the drop: fail naming both");
        a = Uiwin.DropVerdict("unequip", "Ring", "Ring", true, true, true);
        Check(a.StartsWith("skip:") && a.Contains("cannot be taken off"), "unequip refused by the game: skip");

        Check(Uiwin.HoldVerdict("Ring", "Ring", true, false, "in the party inventory").StartsWith("ok:"), "held: slot still shows the item: ok");
        string h = Uiwin.HoldVerdict("Ring", "Cloak", true, false, "x");
        Check(h.StartsWith("fail:") && h.Contains("Cloak") && h.Contains("redraw"), "held: the slot shows another item after a redraw: fail");
        Check(Uiwin.HoldVerdict("Ring", "", true, false, "x").Contains("nothing"), "held: an emptied slot is named");
        Check(Uiwin.HoldVerdict("Ring", "Ring", false, false, "x").StartsWith("fail:"), "held: item gone from the party inventory: fail");
        Check(Uiwin.HoldVerdict("Ring", "Ring", false, true, "worn").StartsWith("ok:"), "held: a worn item is not lost");
        Check(Uiwin.HoldVerdict(null, null, true, false, "x").StartsWith("ok:"), "held: null names do not throw");

        Check(Uiwin.LevelOpenVerdict(true, true, 0, "Linzi").StartsWith("ok:"), "level window open for the unit: ok");
        Check(Uiwin.LevelOpenVerdict(false, false, 1, "Linzi").StartsWith("skip:"), "the mod's check refused the window: skip");
        Check(Uiwin.LevelOpenVerdict(false, false, 0, "Linzi").StartsWith("fail:"), "no window and no refusal: fail");
        Check(Uiwin.LevelOpenVerdict(true, false, 0, "Linzi").Contains("another character"), "a window for another character is named");
        Check(Uiwin.LevelDoneVerdict(2, 3, false, "Linzi").StartsWith("ok:"), "level done: +1 and closed: ok");
        Check(Uiwin.LevelDoneVerdict(2, 2, false, "Linzi").StartsWith("fail:"), "level done: no rise: fail");
        Check(Uiwin.LevelDoneVerdict(2, 3, true, "Linzi").StartsWith("fail:"), "level done: window left open: fail");
        Console.WriteLine(failed == 0 ? "UIWIN PASSED" : "UIWIN " + failed + " FAILED");
        return failed;
    }
}
