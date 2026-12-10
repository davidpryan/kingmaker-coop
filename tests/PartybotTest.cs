using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>Issue #354 A: the rule of the bot's "recruit" shortcut (src/Partybot.cs: which companion a list of
/// alternatives and a kind mean), its line texts, and the shape of the scenario files that recruit. No network.</summary>
static class PartybotTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[partybot] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rules(); Lines(); Files(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "PARTYBOT PASSED" : "PARTYBOT: " + failed + " FAILED");
        return failed;
    }

    static Partybot.Candidate C(string name, string bp, string where, bool prepared = false, bool spontaneous = false, bool scribe = false, bool main = false)
    {
        return new Partybot.Candidate { Name = name, Blueprint = bp, Where = where, Prepared = prepared, Spontaneous = spontaneous, Scribe = scribe, Main = main };
    }

    static void Rules()
    {
        var list = new List<Partybot.Candidate> {
            C("Hero", "CustomCompanion", Partybot.InParty, prepared: true, main: true),
            C("Linzi", "Linzi_Companion", Partybot.InParty, spontaneous: true),
            C("Tartuccio", "Tartuccio_Companion", Partybot.InParty, spontaneous: true),
            C("Harrim", "Harrim_Companion", Partybot.NotMade, prepared: true),
            C("Tristian", "Tristian_Companion", Partybot.Lost, prepared: true),
            C("Octavia", "Octavia_Companion", Partybot.NotMade, prepared: true, scribe: true),
            C("Amiri", "Amiri_Companion", Partybot.InReserve),
            null,
        };
        string why;
        Check(Partybot.Choose(list, "Tristian|Harrim", "prepared", out why) == 4, "alternatives are tried in order: the first that exists and fits wins, wherever it is");
        Check(Partybot.Choose(list, "Linzi|Harrim", "prepared", out why) == 3, "a companion that does not fit the kind is passed over for the next alternative");
        Check(Partybot.Choose(list, "Linzi|Tartuccio", "spontaneous", out why) == 1, "a fitting companion already in the party is chosen (nothing to recruit)");
        Check(Partybot.Choose(list, "any", "prepared", out why) == 4 && Partybot.Choose(list, "any", "scribe", out why) == 5,
            "'any': the party first, then the reserve, the lost list, then companions not made yet");
        Check(Partybot.Choose(list, "any", "any", out why) == 1, "'any any' takes a party member that is not the main character");
        Check(Partybot.Choose(list, "Hero", "any", out why) == -1 && why.Contains("Hero"), "the main character is never chosen; the answer names what was like the name");
        Check(Partybot.Choose(list, "harrim_comp", "prepared", out why) == 3, "the blueprint name counts too, case ignored, by containment");
        Check(Partybot.Choose(list, "Amiri", "spontaneous", out why) == -1 && why.Contains("Amiri") && why.Contains("spontaneous"), "nobody fitting: -1 and a reason that names the kind and the near misses");
        Check(Partybot.Choose(list, "Amiri", "wizard", out why) == -1 && why.Contains("not one of"), "an unknown kind is refused with the list of kinds");
        Check(Partybot.Choose(list, "", "any", out why) == -1 && Partybot.Choose(null, "a", "any", out why) == -1, "no names or no list: -1");
        var exact = new List<Partybot.Candidate> { C("Valerian", "V2", Partybot.NotMade), C("Valerie", "V1", Partybot.NotMade) };
        Check(Partybot.Choose(exact, "valerie", "any", out why) == 1, "an exact name beats one that only contains it");
        Check(Partybot.KindWhy("scribe") == null && Partybot.KindWhy("Scribe") != null, "kinds are spelled exactly");
    }

    static void Lines()
    {
        Check(Partybot.PartyLine(new[] { "Linzi", "Hero", "Jaethal Darkwood" }, new string[0]) == "party Hero,Jaethal_Darkwood,Linzi reserve -",
            "the party line is sorted, one word per name, '-' for an empty list");
        Check(Partybot.PartyLine(null, new[] { "Amiri", null, "" }) == "party - reserve Amiri", "null and empty names are left out");
        Check(Partybot.LevelLine(3, 3000) == "level 3 xp 3000", "the level line");
        string m = Partybot.MercenaryLine(400, 1200, 6, "CustomCompanion");
        Check(m.StartsWith("mercenary cost 400 of 1200 gold (enough)") && m.Contains("full") && m.EndsWith("blueprint CustomCompanion"), "the mercenary line: cost, money, full party, blueprint");
        Check(Partybot.MercenaryLine(400, 10, 3, null).Contains("not enough") && Partybot.MercenaryLine(400, 10, 3, null).Contains("(none)"), "not enough money, no blueprint");
    }

    /// <summary>Scenario files that recruit: backup first, the same alternatives in recruit and pick, put back by "always".</summary>
    static void Files()
    {
        string dir = Path.Combine(Repo(), "tests/scenarios");
        int recruiting = 0;
        var bad = new List<string>();
        foreach (string f in Directory.GetFiles(dir, "*.txt").OrderBy(x => x, StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(f);
            if (name.StartsWith("build-")) continue;   // fixture builders change the party on purpose and keep it (an undo would write a newer sync save without it)
            string[] lines = File.ReadAllLines(f).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")).ToArray();
            var recruits = lines.Where(l => l.StartsWith("H recruit ")).ToList();
            bool screen = lines.Any(l => l.StartsWith("H party-screen open") || l.StartsWith("C party-screen open"));
            foreach (string side in new[] { "H", "C" })
                if (lines.Any(l => l.StartsWith(side + " party-screen open")) && !lines.Any(l => l == "always " + side + " party-screen close"))
                    bad.Add(name + ": " + side + " opens the party screen without 'always " + side + " party-screen close'");
            bool changes = recruits.Count > 0 || lines.Any(l => l.StartsWith("H dismiss ") || l.StartsWith("H give-xp ") || (l.StartsWith("H level-up ") || l.StartsWith("C level-up ")) && !l.EndsWith(" xp"));
            if (!changes && !screen) continue;
            if (recruits.Count > 0) recruiting++;
            if (changes)
            {
                int backup = Array.FindIndex(lines, l => l.StartsWith("H backup-save "));
                int first = Array.FindIndex(lines, l => l.StartsWith("H recruit ") || l.StartsWith("H dismiss ") || l.StartsWith("H give-xp ") || l.StartsWith("H level-up ") || System.Text.RegularExpressions.Regex.IsMatch(l, @"^C[1-3*]? level-up "));
                if (backup < 0 || backup > first) bad.Add(name + ": changes the party or levels without 'H backup-save <name>' before");
            }
            if (recruits.Count > 0 && !lines.Contains("always H recruit-undo")) bad.Add(name + ": recruits without 'always H recruit-undo'");
            foreach (string r in recruits)
            {
                string[] w = r.Split(' ');
                if (w.Length < 3 || (w.Length > 3 && Partybot.KindWhy(w[3]) != null)) { bad.Add(name + ": '" + r + "' (recruit <names> [kind])"); continue; }
                // the pick that follows names the same alternatives first (an index may follow as the last resort)
                string picked = lines.Where(l => l.StartsWith("H pick ")).Select(l => l.Split(' ')).Where(p => p.Length > 3).Select(p => p[3]).FirstOrDefault(p => p == w[2] || p.StartsWith(w[2] + "|"));
                if (picked == null) bad.Add(name + ": no 'H pick <var> " + w[2] + "[|...]' line after '" + r + "'");
                // any joined copy counts (C, C1-C3, C*): a table of four checks each of its copies (4-player ports, 2026-12-10)
                if (!lines.Any(l => l.StartsWith("retry ") && System.Text.RegularExpressions.Regex.IsMatch(l, @" C[1-3*]? party-has " + System.Text.RegularExpressions.Regex.Escape(w[2]) + "$"))) bad.Add(name + ": no 'retry <s> C|C1-C3 party-has " + w[2] + "' after '" + r + "' (the client gets the companion with the host's save)");
            }
        }
        Check(bad.Count == 0, "#354 scenarios that recruit, dismiss or level: backup first, recruit-undo and party-screen close as 'always', pick and party-has name the recruit's alternatives"
            + (bad.Count > 0 ? "; found: " + string.Join("; ", bad.ToArray()) : ""));
        Check(recruiting >= 6, "the caster scenarios and party-change recruit their own companions (" + recruiting + " files)");
    }

    static string Repo()
    {
        string d = Directory.GetCurrentDirectory();
        while (d != null && !File.Exists(Path.Combine(d, "AGENTS.md"))) d = Path.GetDirectoryName(d);
        return d ?? Directory.GetCurrentDirectory();
    }
}
