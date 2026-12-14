// The test bot's owner guard (src/Botowner.cs): which member actions need a member this copy's player controls, and that
// tools/scenariolint/lint.py (rule not-owner) names the same actions and the same host cheats.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using KingmakerCoop;

static class BotownerTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[botowner] " + what); if (!ok) failed++; }
    static bool Needs(string line, bool host) { return Botowner.NeedsOwner(line.Split(' '), host); }

    static string RepoRoot()
    {
        string dir = Directory.GetCurrentDirectory();
        for (int i = 0; i < 4 && dir != null; i++) { if (File.Exists(Path.Combine(dir, "tools/scenariolint/lint.py")) && File.Exists(Path.Combine(dir, "src/Botowner.cs"))) return dir; dir = Path.GetDirectoryName(dir); }
        return null;
    }

    static string[] PyTuple(string text, string name)
    {
        Match m = Regex.Match(text, "^" + name + @" = \(([^)]*)\)", RegexOptions.Multiline);
        if (!m.Success) return null;
        return Regex.Matches(m.Groups[1].Value, "'([^']*)'").Cast<Match>().Select(x => x.Groups[1].Value).ToArray();
    }

    public static int Run()
    {
        failed = 0;
        try
        {
            // PC runs 2026-12-13/14 dungeon-hub-rest: "H hurt 0 5 -> fail: Valerie does not belong to this player"
            Check(!Needs("hurt 0 5", true), "the host's hurt takes any member (a cheat: damage set directly, the snapshots carry it)");
            Check(Needs("hurt 0 5", false), "a joined copy's hurt still needs its own member (its own edit would be corrected away)");
            Check(!Needs("kill-enemy 1 if-any", true) && Needs("kill-enemy 1", false), "kill-enemy: free on the host only (full suite 2026-12-09)");
            Check(!Needs("level-up 0 xp", false) && !Needs("level-up 0 window", false) && Needs("level-up 0", false) && Needs("level-up 0", true), "level-up xp/window take any member; a plain level-up needs one's own");
            Check(!Needs("stock 0", false) && !Needs("stock 0", true), "stock only looks");
            foreach (string a in new[] { "move", "talk", "cast", "travel", "down", "revive", "attack", "loot-body", "loot-chest", "unequip" })
                Check(Needs(a + " 0", true) && Needs(a + " 0", false), a + " needs a member this player controls, on every copy");
            Check(!Needs("spawn enemy", true) && !Needs("owner-is 0 C", true) && !Botowner.NeedsOwner(new string[0], true) && !Botowner.NeedsOwner(null, false), "other actions are not the guard's");

            string root = RepoRoot();
            Check(root != null, "the repository's lint.py is found");
            if (root != null)
            {
                string lint = File.ReadAllText(Path.Combine(root, "tools/scenariolint/lint.py"));
                string[] actions = PyTuple(lint, "MEMBER_ACTIONS"), free = PyTuple(lint, "NOT_OWNER_FREE");
                Check(actions != null && actions.OrderBy(x => x).SequenceEqual(Botowner.MemberActions.OrderBy(x => x)), "lint's MEMBER_ACTIONS is Botowner.MemberActions");
                string[] hostFree = Botowner.MemberActions.Where(a => a != "stock" && a != "level-up" && !Needs(a + " 0", true)).OrderBy(x => x).ToArray();
                Check(free != null && free.OrderBy(x => x).SequenceEqual(hostFree), "lint's NOT_OWNER_FREE is what the host may do with anyone's member (" + string.Join(",", hostFree) + ")");
            }
        }
        catch (Exception e) { Check(false, "threw " + e); }
        Console.WriteLine("[botowner] " + (failed == 0 ? "all passed" : failed + " failed"));
        return failed;
    }
}
