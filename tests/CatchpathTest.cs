// Thread "catchpath": every game method that calls a catch rule's target is hooked with the rule's prefix (src/Catchpath.cs).
// No ports. The real check reads hooks/hooks-<version>.txt and hooks/callers-<version>.txt (both made by tools/hook-inventory).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

static class CatchpathTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[catchpath] " + what); if (!ok) failed++; }

    static string Repo()
    {
        string dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && dir != null; i++) { if (Directory.Exists(Path.Combine(dir, "hooks")) && File.Exists(Path.Combine(dir, "src/Catchpath.cs"))) return dir; dir = Path.GetDirectoryName(dir); }
        return Directory.GetCurrentDirectory();
    }

    static HookManifest Hooks(params string[] lines)
    {
        var m = new HookManifest();
        foreach (string l in lines) { string[] f = l.Split('|'); m.Entries.Add(new HookEntry { Kind = "H", Owner = "core", Key = f[0], Src = "hook " + f[0] + " " + f[1] }); }
        return m;
    }

    public static int Run()
    {
        failed = 0;
        const string Camp = "Game.Rest::Roll()", Hunt = "Game.Rest::Hunt(System.Boolean)";
        var rule = new CatchRule("camp", "Game.Selector", "Spawn", "CampEncounterPrefix");
        var callers = Catchpaths.Parse(Catchpaths.ToText("1.0", "today", new Dictionary<string, List<string>> { { "Game.Selector::Spawn", new List<string> { Hunt, Camp, Hunt } } }));
        Check(callers.Count == 1 && callers["Game.Selector::Spawn"].Count == 2, "the callers file reads back what was written (a caller once)");

        // The mistake of q886/q906b: the hunting path is hooked, the night's own roll (which spawns too) is not.
        var p = Catchpaths.Check(new[] { rule }, callers, Hooks(Hunt + "|CampEncounterPrefix/CampEncounterPostfix", Camp + "|RngGenCampPrefix/RngGenPostfix"));
        Check(p.Count == 1 && p[0].Contains(Camp) && p[0].Contains("not hooked with CampEncounterPrefix"), "a caller hooked only by another patch fails, naming it: " + string.Join("; ", p.ToArray()));
        p = Catchpaths.Check(new[] { rule }, callers, Hooks(Hunt + "|CampEncounterPrefix/CampEncounterPostfix", Camp + "|RngGenCampPrefix/RngGenPostfix", Camp + "|CampEncounterPrefix/CampEncounterPostfix"));
        Check(p.Count == 0, "every caller hooked with the prefix (a second hook on the same method is fine): no problem " + string.Join("; ", p.ToArray()));
        var excepted = new CatchRule("camp", "Game.Selector", "Spawn", "CampEncounterPrefix").Unhooked(Camp, "test");
        p = Catchpaths.Check(new[] { excepted }, callers, Hooks(Hunt + "|CampEncounterPrefix/CampEncounterPostfix"));
        Check(p.Count == 0, "a caller listed as on purpose unhooked passes");
        p = Catchpaths.Check(new[] { new CatchRule("camp", "Game.Selector", "Spawn", "CampEncounterPrefix").Unhooked("Game.Old::Gone()", "test") }, callers, Hooks(Hunt + "|CampEncounterPrefix", Camp + "|CampEncounterPrefix"));
        Check(p.Count == 1 && p[0].Contains("no longer calls"), "an exception that no longer calls the target fails");
        p = Catchpaths.Check(new[] { new CatchRule("x", "Game.Other", "Make", "P") }, callers, Hooks());
        Check(p.Count == 1 && p[0].Contains("regen"), "a rule whose target the callers file does not list fails (run tools/regen.sh)");
        var none = Catchpaths.Parse("T\tGame.Selector::Spawn\t0\n");
        p = Catchpaths.Check(new[] { rule }, none, Hooks());
        Check(p.Count == 1 && p[0].Contains("no caller"), "a target the game no longer calls fails (the rule is out of date)");

        // The real game: hooks/callers-<version>.txt from the game's IL, against the shipped hook list.
        string repo = Repo();
        string[] lists = Directory.Exists(Path.Combine(repo, "hooks")) ? Directory.GetFiles(Path.Combine(repo, "hooks"), "hooks-*.txt") : new string[0];
        string[] callerFiles = Directory.Exists(Path.Combine(repo, "hooks")) ? Directory.GetFiles(Path.Combine(repo, "hooks"), "callers-*.txt") : new string[0];
        Check(lists.Length == 1 && callerFiles.Length == 1, "one hook list and one callers list in hooks/ (else run tools/regen.sh <Managed>)");
        if (lists.Length == 1 && callerFiles.Length == 1)
        {
            Check(Path.GetFileName(callerFiles[0]).Substring("callers-".Length) == Path.GetFileName(lists[0]).Substring("hooks-".Length), "the callers list is of the hook list's game version");
            var real = Catchpaths.Parse(File.ReadAllText(callerFiles[0]));
            HookManifest m = HookManifest.Parse(File.ReadAllText(lists[0]));
            p = Catchpaths.Check(Catchpaths.Rules, real, m);
            Check(p.Count == 0, "every game method that calls a catch rule's target is hooked with its prefix: " + string.Join("; ", p.ToArray()));
            List<string> camp;
            Check(real.TryGetValue("Kingmaker.Controllers.GlobalMap.RandomEncounterUnitSelector::SpawnCampRandomEncounter", out camp)
                && camp.Contains("Kingmaker.Controllers.Rest.RestController::TryRollRandomEncounter()"),
                "the night's own roll (RestController.TryRollRandomEncounter) is a caller of SpawnCampRandomEncounter [IL 2.1.7b]");
        }
        Check(Catchpaths.Rules.Select(r => r.Target).Distinct().Count() == Catchpaths.Rules.Count, "no catch rule target is given twice");
        return failed;
    }
}
