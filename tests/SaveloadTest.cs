using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>Thread "saveload": which existing save a scenario loads (src/Saveload.cs). No game, no network.</summary>
static class SaveloadTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[saveload] " + what); if (!ok) failed++; }
    static readonly DateTime T0 = new DateTime(2026, 12, 8, 12, 0, 0);
    static Saveload.Row R(string name, int type, int minutesAgo, string campaign = "", string path = null)
    { return new Saveload.Row { Name = name, Type = type, Time = T0.AddMinutes(-minutesAgo), Campaign = campaign, Path = path ?? ("/saves/" + name.Replace(' ', '_') + ".zks") }; }

    public static int Run() {
        failed = 0;
        Kinds();
        PickRules();
        Describing();
        Verdicts();
        return failed;
    }

    static void Kinds() {
        Check(Saveload.KindOf("quick") == Saveload.Quick && Saveload.KindOf("Autosave") == Saveload.Auto && Saveload.KindOf("plain") == Saveload.Manual && Saveload.KindOf("import") == Saveload.ForImport, "kind words map to the game's save types");
        Check(Saveload.KindOf("coop") == -1 && Saveload.KindOf(null) == -1 && Saveload.KindOf("") == -1, "an unknown word is refused");
        Check(Saveload.KindWord(Saveload.IronMan) == "ironman" && Saveload.KindWord(99) == "type99", "kind words back, and a type this version does not know has a name");
    }

    static void PickRules() {
        string why;
        var rows = new List<Saveload.Row> {
            R("Coop sync 4", Saveload.Manual, 1), R("Coop auto backup chapter", Saveload.Manual, 2), R("Coop fixture ch2", Saveload.Manual, 3),
            R("Oleg's Trading Post", Saveload.Manual, 500), R("Before the fort", Saveload.Manual, 900),
            R("Quicksave 3", Saveload.Quick, 20), R("Quicksave 2", Saveload.Quick, 60),
            R("Autosave", Saveload.Auto, 10), R("Varnhold start", Saveload.Manual, 5, "Varnhold"),
        };
        Saveload.Row p = Saveload.Pick(rows, Saveload.Manual, false, "", out why);
        Check(p != null && p.Name == "Oleg's Trading Post", "the newest plain manual save skips the mod's three newer saves and the DLC campaign save (got " + (p == null ? why : p.Name) + ")");
        p = Saveload.Pick(rows, Saveload.Manual, true, "", out why);
        Check(p != null && p.Name == "Before the fort", "older: the second newest of the player's own (got " + (p == null ? why : p.Name) + ")");
        Check(Saveload.Pick(rows, Saveload.Quick, false, "", out why).Name == "Quicksave 3" && Saveload.Pick(rows, Saveload.Quick, true, "", out why).Name == "Quicksave 2", "quicksaves: newest and older");
        p = Saveload.Pick(rows, Saveload.Auto, true, "", out why);
        Check(p == null && why != null && why.Contains("second newest auto") && why.Contains("1 found"), "one autosave only: older says so, with the count (" + why + ")");
        p = Saveload.Pick(rows, Saveload.Manual, false, "Varnhold", out why);
        Check(p != null && p.Name == "Varnhold start", "a DLC campaign is picked only when asked for by name");
        Check(Saveload.Pick(rows, Saveload.IronMan, false, "", out why) == null && why.Contains("ironman"), "no save of a kind: null with the reason");
        Check(Saveload.Pick(null, Saveload.Quick, false, "", out why) == null && why != null, "no list: null with a reason");
        var oddly = new List<Saveload.Row> { R("coop sync", Saveload.Manual, 1), R("  Coop soak", Saveload.Manual, 2), new Saveload.Row { Name = "No path", Type = Saveload.Manual, Time = T0 }, null };
        Check(Saveload.Pick(oddly, Saveload.Manual, false, "", out why) == null, "the mod's names in any case or with leading spaces, rows without a path and null rows are never picked");
        Check(Saveload.IsModSave("Coop handed over 2026-12-08") && Saveload.IsModSave("Coop solo backup") && !Saveload.IsModSave("Cooperative trial") && !Saveload.IsModSave(null), "the mod's own names are those starting with 'Coop ' (a player's 'Cooperative trial' is theirs)");
    }

    static void Describing() {
        var rows = new List<Saveload.Row> {
            R("Coop sync", Saveload.Manual, 1), R("Quicksave 1", Saveload.Quick, 30),
            R("Old game", Saveload.Manual, 60 * 24 * 3), R("Varnhold start", Saveload.Manual, 5, "Varnhold"),
        };
        rows[2].Compat = 3; rows[2].CurrentCompat = 5;
        string d = Saveload.Describe(rows, T0);
        Check(d.StartsWith("ok: 4 save(s)") && d.Contains("quick=1") && d.Contains("manual=2") && d.Contains("the mod's own 1") && d.Contains("DLC campaign saves 1"), "the report counts kinds, the mod's own and DLC saves (" + d + ")");
        Check(d.Contains("older-format") || d.Contains("5 min old"), "a save of an older format is marked (" + d + ")");
        Check(Saveload.Describe(null, T0).Contains("none of the player's own") && Saveload.Describe(new List<Saveload.Row> { R("Coop sync", 0, 1) }, T0).Contains("none of the player's own"), "an empty list or only the mod's saves says none");
        Check(!Saveload.Describe(new List<Saveload.Row> { R("a;b\nc", 0, 1) }, T0).Contains("\n"), "a name with a line break or a semicolon cannot split the answer line");
    }

    static void Verdicts() {
        Check(Saveload.Verdict("quick", "Quicksave 3", Saveload.Quick, "/s/q.zks", "q.zks").StartsWith("ok:"), "the quicksave is in play");
        Check(Saveload.Verdict("quick", "Autosave", Saveload.Auto, "/s/a.zks", "a.zks").Contains("not a quick save"), "another kind is in play: a fail naming both");
        Check(Saveload.Verdict("manual", "Coop sync 2", Saveload.Manual, "/s/c.zks", "c.zks").Contains("the mod's own"), "the mod's save in play is not the existing save");
        Check(Saveload.Verdict("manual", "x", 0, null, null).StartsWith("fail: no save is known"), "nothing known: a fail");
        Check(Saveload.Verdict("coop", "x", 0, "/p", "p").StartsWith("fail: loaded-save"), "a wrong word: usage");
    }
}
