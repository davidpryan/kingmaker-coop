using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    static class FixturecheckTest
    {
        static int _bad;
        static void Check(bool c, string what) { Console.WriteLine((c ? "ok   " : "FAIL ") + "[fixturecheck] " + what); if (!c) _bad++; }
        static List<Fixturecheck.Expect> P(string line, out string err) { return Fixturecheck.Parse(line.Split(' '), out err); }

        static Fixturecheck.Facts Ch5()
        {
            var f = new Fixturecheck.Facts { Chapter = 51, Area = "PitaxTown", Dlc = "None", Kingdom = true, KingdomDay = 940 };
            f.Party.AddRange(new[] { "ValerieCompanionLevel10", "LinziCompanionLevel10", "AmiriPregenLevel10" });
            f.Quests["WarStart_Quest"] = "started";
            f.Objectives["Objective_FinalFight"] = "started";
            f.Objectives["Coronation_quest/Objective_0001"] = "completed";
            f.Flags["PitaxRegionBlock_Unlock"] = 1;
            f.Flags["IrovettiRevivedOnce"] = null;
            return f;
        }

        public static int Run()
        {
            string e;
            var all = P("fixture-check chapter 5 area Pitax dlc none kingdom yes kingdom-day 900+ party 3 companion Linzi quest WarStart_Quest started objective Objective_FinalFight started objective Coronation_quest/Objective_0001 completed flag PitaxRegionBlock_Unlock 1 flag IrovettiRevivedOnce unset", out e);
            Check(all != null && e == null && all.Count == 12, "a full line reads into 12 checks (" + e + ")");
            Check(Fixturecheck.Mismatches(all, Ch5()) == null, "every check holds on the matching facts");
            Check(Fixturecheck.Answer(all, Ch5()).StartsWith("ok: fixture holds all 12 checks", StringComparison.Ordinal), "the answer is ok and counts");

            Check(Fixturecheck.ChapterHolds(51, 5) && Fixturecheck.ChapterHolds(52, 5) && !Fixturecheck.ChapterHolds(41, 5) && Fixturecheck.ChapterHolds(51, 51) && !Fixturecheck.ChapterHolds(52, 51), "chapter 5 is any part; 51 is exact");
            var f = Ch5(); f.Chapter = 41;
            string bad = Fixturecheck.Mismatches(all, f);
            Check(bad != null && bad.Contains("chapter 5") && bad.Contains("has chapter 41") && !bad.Contains("area"), "a wrong chapter is named with what the copy has (" + bad + ")");

            f = Ch5(); f.Area = "CapitalThroneRoom"; f.Dlc = "Varnhold"; f.Kingdom = false;
            bad = Fixturecheck.Mismatches(all, f);
            Check(bad.Contains("area Pitax") && bad.Contains("dlc none") && bad.Contains("kingdom yes") && bad.Contains("kingdom-day 900+ (has no kingdom)"), "area, dlc, kingdom and its day fail together (" + bad + ")");

            f = Ch5(); f.KingdomDay = 899; f.Party.RemoveAt(1);
            bad = Fixturecheck.Mismatches(all, f);
            Check(bad.Contains("kingdom-day 900+") && bad.Contains("party 3 (has party 2)") && bad.Contains("companion Linzi"), "at-least numbers and the companion (" + bad + ")");

            f = Ch5(); f.Quests["WarStart_Quest"] = "completed"; f.Objectives.Remove("Objective_FinalFight"); f.Flags["PitaxRegionBlock_Unlock"] = 2; f.Flags["IrovettiRevivedOnce"] = 1;
            bad = Fixturecheck.Mismatches(all, f);
            Check(bad.Contains("quest WarStart_Quest started (has completed)") && bad.Contains("objective Objective_FinalFight started (has not read)") && bad.Contains("flag PitaxRegionBlock_Unlock 1 (has value 2)") && bad.Contains("flag IrovettiRevivedOnce unset (has value 1)"), "quest, unread objective, flag value and unset (" + bad + ")");

            f = Ch5(); f.Unread["WarStart_Quest"] = "no name holds 'WarStart_Quest'";
            bad = Fixturecheck.Mismatches(all, f);
            Check(bad != null && bad.Contains("no name holds"), "a name the game could not resolve fails the check");
            Check(Fixturecheck.Answer(all, f).StartsWith("fail: ", StringComparison.Ordinal) && Fixturecheck.Answer(all, f).Contains("chapter 51"), "a failing answer names where the copy is");

            var set = P("fixture-check flag X_Flag set dlc Varnhold party 0+", out e);
            f = new Fixturecheck.Facts { Dlc = "Varnhold" }; f.Flags["X_Flag"] = 0;
            Check(set != null && Fixturecheck.Mismatches(set, f) == null, "flag set holds for value 0; dlc any case; party 0+");
            f.Flags["X_Flag"] = null;
            Check(Fixturecheck.Mismatches(set, f) != null, "flag set fails when not unlocked");

            Check(P("fixture-check", out e) == null && P("fixture-check chapter", out e) == null && P("fixture-check kingdom yes chapter", out e) == null && e.Contains("needs a value"), "empty and missing values are refused");
            Check(P("fixture-check chapter 10", out e) == null && P("fixture-check chapter 0", out e) == null && P("fixture-check chapter 5+", out e) == null && P("fixture-check chapter 100", out e) == null, "chapter 10, 0, 5+ and 100 are refused");
            Check(P("fixture-check quest Q1 done", out e) == null && P("fixture-check quest Q1", out e) == null && P("fixture-check objective a/b/c started", out e) == null, "bad quest states and names refused");
            Check(P("fixture-check objective Quest_1/Obj_1 failed", out e) != null && P("fixture-check quest Quest_1/Obj_1 started", out e) == null, "Quest/Objective only for objectives");
            Check(P("fixture-check flag F1 maybe", out e) == null && P("fixture-check flag F1 -2", out e)[0].Number == -2, "flag values: number, set, unset");
            Check(P("fixture-check dlc Tieflings", out e) == null && P("fixture-check kingdom maybe", out e) == null && P("fixture-check weather rain", out e) == null && e.Contains("unknown check"), "dlc, kingdom and unknown words");
            Check(P("fixture-check party 4+", out e)[0].AtLeast && !P("fixture-check party 4", out e)[0].AtLeast && P("fixture-check party x", out e) == null, "N and N+");
            var names = Fixturecheck.NamesOf(all, Fixturecheck.What.Objective).ToList();
            Check(names.Count == 2 && names.Contains("Coronation_quest/Objective_0001"), "names to read, by kind");
            Check(all[0].ToString() == "chapter 5" && all[4].ToString() == "kingdom-day 900+" && all[11].ToString() == "flag IrovettiRevivedOnce unset", "expectations print as written");

            Console.WriteLine("fixturecheck: " + (_bad == 0 ? "all passed" : _bad + " FAILED"));
            return _bad;
        }
    }
}
