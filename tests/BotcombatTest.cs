using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>#354 E: the rules of the bot's "botcombat" part (src/Botcombat.cs) and the shape of the scenarios for the
/// opt-in host decisions that bring their own enemy and spell. No network.</summary>
static class BotcombatTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[botcombat] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Files(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "BOTCOMBAT PASSED" : "BOTCOMBAT: " + failed + " FAILED");
        return failed;
    }

    static Botcombat.Unit U(string name, int cr, string poor = null, string guid = null)
    {
        return new Botcombat.Unit { Name = name, CR = cr, Poor = poor, Guid = guid ?? (name.ToLowerInvariant() + "00000000000000000000000000000000").Substring(0, 32) };
    }

    static void Rules()
    {
        var units = new List<Botcombat.Unit> { U("DireWolf", 3), U("Wolf", 1), U("WolfCompanion", 1, "no model"), U("Worg", 2), U("AWolfLeader", 5) };
        Check(Botcombat.Choose(units, "") == 1, "the lowest CR among the suitable ones (Wolf cr1; the poor companion is passed over)");
        Check(Botcombat.Choose(units, "worg") == 3, "a preferred name part comes before a lower CR (Worg)");
        Check(Botcombat.Choose(units, "WOLF") == 1, "the preferred part is compared without case, then the lowest CR decides");
        units.Add(U("Wolf", 1, null, "00000000000000000000000000000001"));
        Check(Botcombat.Choose(units, "") == 5, "same name and CR: the lower guid by ordinal order (the same on every copy)");
        Check(Botcombat.Choose(new List<Botcombat.Unit> { U("Wolf", 1, "poor"), U("Bear", 9, "poor") }, "") == 0, "when every one is poor, the best of them is still taken");
        Check(Botcombat.Choose(new List<Botcombat.Unit>(), "wolf") == -1 && Botcombat.Choose(new List<Botcombat.Unit> { null, new Botcombat.Unit { Name = null, Guid = "x" } }, "") == -1, "none (or none usable): -1");

        Check(Botcombat.Aim(true, false, true, false, false, true) == "unit" && Botcombat.Aim(true, false, false, false, false, true) == "point", "self: on the unit when it may target itself, else the ground under it");
        Check(Botcombat.Aim(false, true, false, true, false, false) == "unit" && Botcombat.Aim(false, true, false, false, true, true) == "point", "an enemy: on it when the ability may target enemies (a friend-only ability is not aimed at an enemy)");
        Check(Botcombat.Aim(false, false, false, true, false, false) == null && Botcombat.Aim(false, false, false, false, true, false) == "unit", "a friend: only when the ability may target friends or the ground");

        Check(Botcombat.CountOk(0, 0) && !Botcombat.CountOk(1, 0) && Botcombat.CountOk(2, 1) && !Botcombat.CountOk(0, 1), "counts: 0 means none, n means at least n");
        Check(Botcombat.IsGuid(Botcombat.TrippingBite) && Botcombat.IsGuid("ABCDEF0123456789abcdef0123456789") && !Botcombat.IsGuid("wolf") && !Botcombat.IsGuid(null)
            && !Botcombat.IsGuid("g957b4444b6fb404e84ae2a5765797bb"), "guids: 32 hex digits, either case");
        var all = new[] { Botcombat.TrippingBite, Botcombat.DireWolf, Botcombat.MirrorImage, Botcombat.CreatePit, Botcombat.Confusion, Botcombat.ConfusionBuff };
        Check(all.All(Botcombat.IsGuid) && all.Distinct().Count() == all.Length && all.All(g => g == g.ToLowerInvariant()), "the guids in src/Botcombat.cs are six different lower-case guids");
    }

    /// <summary>The scenarios of #354 E: each switches its opt-in feature on on both copies and off again with always
    /// lines, and names blueprints only by the guids src/Botcombat.cs documents.</summary>
    static void Files()
    {
        string repo = null, dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && dir != null; i++) { if (Directory.Exists(Path.Combine(dir, "tests/scenarios")) && File.Exists(Path.Combine(dir, "src/Botcombat.cs"))) { repo = dir; break; } dir = Path.GetDirectoryName(dir); }
        if (repo == null) { Check(false, "tests/scenarios was not found from " + Directory.GetCurrentDirectory() + " (run the tests from the repository)"); return; }
        var known = new HashSet<string> { Botcombat.TrippingBite, Botcombat.DireWolf, Botcombat.MirrorImage, Botcombat.CreatePit, Botcombat.Confusion, Botcombat.ConfusionBuff };
        var wants = new Dictionary<string, string> {
            { "prone", "pronehost" }, { "confusion", "confusionhost" }, { "confusion-cast", "confusionhost" }, { "mirror", "mirrorhost" }, { "pit", "pithost" }, { "stealth", "stealthhost" } };
        var wrong = new List<string>();
        foreach (var kv in wants)
        {
            string f = Path.Combine(repo, "tests/scenarios", kv.Key + ".txt");
            if (!File.Exists(f)) { wrong.Add(kv.Key + ": missing"); continue; }
            string[] lines = File.ReadAllLines(f).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
            string[] steps = lines.Where(l => !l.StartsWith("#")).ToArray();
            if (!lines.Any(l => l.StartsWith("# features:") && TestBot.HeaderList(l, "features").Contains(kv.Value))) wrong.Add(kv.Key + ": '# features:' does not name " + kv.Value);
            foreach (string side in new[] { "H", "C" })
            {
                int on = Array.IndexOf(steps, side + " feature " + kv.Value + " on");
                if (on < 0 || steps.Take(on).Any(l => !l.StartsWith("H feature") && !l.StartsWith("C feature"))) wrong.Add(kv.Key + ": '" + side + " feature " + kv.Value + " on' is not among the first steps");
                if (!steps.Contains("always " + side + " feature " + kv.Value + " off")) wrong.Add(kv.Key + ": no 'always " + side + " feature " + kv.Value + " off'");
            }
            foreach (string step in steps)
                foreach (string word in step.Split(' '))
                    if (Botcombat.IsGuid(word) && !known.Contains(word)) wrong.Add(kv.Key + ": guid " + word + " is not one src/Botcombat.cs documents");
            foreach (string step in steps)
            {
                string[] w = step.Split(' ');
                int at = w[0] == "always" ? 1 : w[0] == "retry" ? 2 : 0;
                int bp = w.Length > at + 1 && w[at + 1] == "buff" ? at + 3 : at + 2;   // spawn <bp> ..., buff <member> <bp> ...
                if (w.Length > at + 2 && (w[at + 1] == "spawn" || w[at + 1] == "buff") && w[at + 2] != "enemy" && w[at + 2] != "list" && (bp >= w.Length || !Botcombat.IsGuid(w[bp])))
                    wrong.Add(kv.Key + ": '" + step + "' names a blueprint by a guessed name");
                if (w.Length > at + 3 && w[at + 1] == "ability-add" && w[0] != "always" && !steps.Contains("always " + w[at] + " ability-add " + w[at + 2] + " " + w[at + 3] + " off"))
                    wrong.Add(kv.Key + ": '" + step + "' is not taken back with an always line");
            }
        }
        Check(wrong.Count == 0, "#354 E: prone, confusion, confusion-cast, mirror, pit and stealth switch their feature on on both copies first and off with always lines, name blueprints by documented guids only, and take given abilities back" + (wrong.Count > 0 ? "; found: " + string.Join("; ", wrong.ToArray()) : ""));
    }
}
