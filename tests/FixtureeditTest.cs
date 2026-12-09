using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    static class FixtureeditTest
    {
        static int _bad;
        static void Check(bool c, string what) { Console.WriteLine((c ? "ok   " : "FAIL ") + "[fixtureedit] " + what); if (!c) _bad++; }
        static Fixtureedit.Edit P(string line, out string err) { return Fixtureedit.Parse(line.Split(' '), out err); }

        public static int Run()
        {
            string e;
            var c = P("fixture-set chapter 3", out e);
            Check(c != null && c.Kind == Fixtureedit.Kind.Chapter && c.Number == 31 && e == null && P("fixture-set chapter 61", out e).Number == 61, "chapter 3 is the code 31; a raw code is kept");
            Check(P("fixture-set chapter 0", out e) == null && e != null && P("fixture-set chapter 10", out e) == null && P("fixture-set chapter 100", out e) == null && P("fixture-set chapter x", out e) == null && P("fixture-set chapter -1", out e) == null, "chapter out of range or not a number is refused");
            var d = P("fixture-set day 1100", out e);
            Check(d != null && d.Kind == Fixtureedit.Kind.Day && d.Number == 1100, "day reads");
            Check(P("fixture-set day 0", out e) == null && P("fixture-set day 99999", out e) == null && P("fixture-set day", out e) == null, "day out of range is refused");
            Check(P("fixture-set kingdom-day 0", out e) != null && P("fixture-set kingdom-day 400", out e).Number == 400 && P("fixture-set kingdom-day -1", out e) == null, "kingdom-day 0..max");
            Check(P("fixture-set kingdom-age 500", out e).Kind == Fixtureedit.Kind.KingdomAge && P("fixture-set kingdom-age 500", out e).Number == 500 && P("fixture-set kingdom-age", out e) == null && P("fixture-set kingdom-age -3", out e) == null, "kingdom-age reads a number");
            Check(Fixtureedit.StartDayFor(500.4, 500) == 0 && Fixtureedit.StartDayFor(1000.9, 300) == 700 && Fixtureedit.KingdomDayFor(1000.9, Fixtureedit.StartDayFor(1000.9, 300)) == 300 && Fixtureedit.StartDayFor(10, 50) == 0,
                "kingdom-age keeps the game's relation: day n with start day = clock day - n (not below 0)");
            Check(Fixtureedit.StartDayKeeping(1000.9, 300) == 700 && Fixtureedit.StartDayKeeping(100.2, 723) == -623 && 100 - Fixtureedit.StartDayKeeping(100.2, 723) == 723,
                "full suite 2026-12-09: kingdom-day and calendar-jump keep the relation (clock day - start day = the day), below 0 when the day is past the clock");
            Check(P("fixture-set kingdom-sync-day", out e).Kind == Fixtureedit.Kind.KingdomSyncDay && P("fixture-set kingdom-sync-day 3", out e) == null, "kingdom-sync-day takes no number");
            var f = P("fixture-set flag Some_Flag", out e);
            Check(f != null && f.Name == "Some_Flag" && f.Number == 1, "flag defaults to 1");
            Check(P("fixture-set flag Some_Flag 7", out e).Number == 7 && P("fixture-set flag Some_Flag -2", out e).Number == -2 && P("fixture-set flag Some_Flag x", out e) == null, "flag value");
            Check(P("fixture-set flag a", out e) == null && P("fixture-set flag ../x", out e) == null && P("fixture-set flag", out e) == null && P("fixture-set unflag a/b", out e) == null, "bad names refused");
            Check(P("fixture-set unflag Some_Flag", out e).Kind == Fixtureedit.Kind.Unflag, "unflag");
            var o = P("fixture-set objective Obj_One complete", out e);
            Check(o != null && o.Kind == Fixtureedit.Kind.Objective && o.Verb == "complete" && P("fixture-set objective Obj_One finish", out e) == null && P("fixture-set objective Obj_One", out e) == null, "objective verbs");
            Check(P("fixture-set nonsense", out e) == null && e.Contains("usage") && Fixtureedit.Parse(new string[0], out e) == null && Fixtureedit.Parse(null, out e) == null, "unknown edit and empty lines");

            var names = new[] { "ChapterThreeStarted", "Ch3_Tomb_Exit", "Ch3_Tomb_Entered", "Ch4_Throne", "ch3_tomb_exit_dlc" };
            Check(Fixtureedit.Resolve(names, "ch4_throne", out e) == "Ch4_Throne" && e == null, "exact name, any case");
            Check(Fixtureedit.Resolve(names, "Ch3_Tomb_Exit", out e) == "Ch3_Tomb_Exit", "exact wins over a longer name holding it");
            Check(Fixtureedit.Resolve(names, "Throne", out e) == "Ch4_Throne", "a unique part resolves");
            Check(Fixtureedit.Resolve(names, "Tomb", out e) == null && e.Contains("matches 3") && e.Contains("Ch3_Tomb_Entered"), "an ambiguous part names its candidates (" + e + ")");
            Check(Fixtureedit.Resolve(names, "Nyrissa", out e) == null && e.Contains("fixture-find"), "no match points to fixture-find");
            Check(Fixtureedit.Resolve(new[] { "AbC", "abc" }, "ABC", out e) == null && e.Contains("case"), "names differing only in case are ambiguous");
            Check(Fixtureedit.Resolve(null, "x1", out e) == null && Fixtureedit.Resolve(new string[] { null, "" }, "x1", out e) == null, "empty lists");
            var many = Enumerable.Range(0, 20).Select(i => "Name" + i.ToString("00")).ToList();
            Check(Fixtureedit.Resolve(many, "Name", out e) == null && e.Contains("20 in all") && !e.Contains("Name19"), "long candidate lists are cut");

            Check(Fixtureedit.ChapterAfter(2, 4) == 4 && Fixtureedit.ChapterAfter(5, 3) == 5, "chapter only rises, like SwitchChapter");
            var add = Fixtureedit.DaysToAdd(12.5, 1000, out e);
            Check(add.HasValue && Math.Abs(add.Value.TotalDays - 987.5) < 1e-9 && e == null, "days to add reach the start of the wanted day");
            Check(Fixtureedit.DaysToAdd(1000.2, 1000, out e) == null && e.Contains("forward") && Fixtureedit.DaysToAdd(5, 5, out e) == null, "no move backwards or to the same day");
            Check(Fixtureedit.KingdomDayFor(1000.9, 700) == 300 && Fixtureedit.KingdomDayFor(10, 700) == 0, "kingdom day = clock day - start day, not below 0");

            string a = Fixtureedit.FindAnswer("flag", "tomb", names);
            Check(a.StartsWith("ok: 3 flags hold 'tomb': Ch3_Tomb_Entered, Ch3_Tomb_Exit, ch3_tomb_exit_dlc"), "find lists matches in order (" + a + ")");
            Check(Fixtureedit.FindAnswer("area", "zzz", names).StartsWith("ok: no area name holds") && Fixtureedit.FindAnswer("flag", "throne", names).StartsWith("ok: 1 flag holds"), "find: none and singular");
            var many30 = Enumerable.Range(0, 30).Select(i => "Name" + i.ToString("00")).ToList();
            Check(Fixtureedit.FindAnswer("flag", "Name", many30).Contains("5 more") && !Fixtureedit.FindAnswer("flag", "Name", many30).Contains("Name29"), "find: cut at 25");

            // Objective names repeat across quests (Objective_0001 is in Coronation_quest, BlindedByRage and more in 2.1.7b).
            var objs = new[] { "Coronation_quest/Objective_0001", "BlindedByRage/Objective_0001", "VarnholdVanished/04_ExploreVordakaiLair", "/Loose_Obj", "WarStart_Quest/Objective_FinalFight" };
            Check(Fixtureedit.ResolveObjective(objs, "Objective_0001", out e) == null && e.Contains("2 quests") && e.Contains("Quest/Objective"), "a bare name two quests use is ambiguous (" + e + ")");
            Check(Fixtureedit.ResolveObjective(objs, "blindedbyrage/objective_0001", out e) == "BlindedByRage/Objective_0001", "Quest/Objective picks one, any case");
            Check(Fixtureedit.ResolveObjective(objs, "04_ExploreVordakaiLair", out e) == "VarnholdVanished/04_ExploreVordakaiLair" && Fixtureedit.ResolveObjective(objs, "FinalFight", out e) == "WarStart_Quest/Objective_FinalFight", "a unique bare name or part resolves to its key");
            Check(Fixtureedit.ResolveObjective(objs, "Loose_Obj", out e) == "/Loose_Obj" && Fixtureedit.ResolveObjective(objs, "Nope/Objective_0001", out e) == null && e.Contains("no objective"), "an objective without a quest; a wrong quest fails");
            Check(Fixtureedit.ResolveObjective(objs, "Obj", out e) == null && e.Contains("say which"), "an ambiguous part names candidates");
            Check(Fixtureedit.NameOk("Q/O", true) && !Fixtureedit.NameOk("Q/O") && !Fixtureedit.NameOk("/O", true) && !Fixtureedit.NameOk("Q/", true) && !Fixtureedit.NameOk("a/b/c", true) && !Fixtureedit.NameOk("Q/../x", true), "one slash, only for objectives");
            Check(P("fixture-set objective BlindedByRage/Objective_0001 complete", out e) != null && P("fixture-set flag A/B", out e) == null, "fixture-set objective takes Quest/Objective, flags do not");

            Check(Fixtureedit.PresetRefusal("VarnholdDLC2_Enter_Preset", "Varnhold", false).Contains("Varnhold's Lot") && Fixtureedit.PresetRefusal("VarnholdDLC2_Enter_Preset", "Varnhold", true) == null, "a DLC campaign preset needs the DLC on this copy");
            Check(Fixtureedit.PresetRefusal("CapitalThroneRoom_Default_Preset", "None", false) == null && Fixtureedit.PresetRefusal("", "None", true) != null, "a main-campaign preset needs no DLC");
            Check(Fixtureedit.FindKinds.Contains("preset"), "fixture-find lists presets");

            Console.WriteLine(_bad == 0 ? "FIXTUREEDIT PASSED" : "FIXTUREEDIT: " + _bad + " FAILED");
            return _bad;
        }
    }
}
