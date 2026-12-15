using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;

/// <summary>"{name}" of a pick follows the member when the party is reordered (src/Pickfollow.cs; PC rerun round 4 ch5-dream-party).</summary>
static class PickfollowTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[pickfollow] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        var before = new List<string> { "u-main", "u-valerie", "u-linzi", "u-harrim" };
        var after = new List<string> { "u-main", "u-valerie", "u-harrim", "u-linzi" };   // Linzi out and back in: last
        Check(Pickfollow.Index("2", "u-linzi", before) == "2", "unchanged party: the index the pick chose");
        Check(Pickfollow.Index("2", "u-linzi", after) == "3", "the member came back last: {cut} follows it to index 3 (run q31f34fd21004 asked about index 2, Harrim)");
        Check(Pickfollow.Index("2", "u-linzi", new List<string> { "u-main", "u-valerie", "u-harrim" }) == "2", "a member out of the party keeps the picked index (as before; {name.name} finds it in the reserve)");
        var cut = new List<string> { "u-main", "u-valerie", "u-harrim" };
        Check(Pickfollow.Index("2", "u-linzi", cut, "Linzi") == "Linzi", "a member out of the party stands for its name, never the old index (PC rerun 2026-12-15 qda69da901002: toggle 2 took the next member out instead of bringing the cut one back)");
        Check(Pickfollow.Index("2", "u-linzi", after, "Linzi") == "3", "back in the party: its index again");
        Check(Pickfollow.Index("2", "u-linzi", cut, "Old Beldame") == "2" && Pickfollow.Index("2", "u-linzi", cut, "") == "2", "a name with a space (it would split the words) or none: the picked index");
        Check(Pickfollow.Index("1", null, after) == "1" && Pickfollow.Index("1", "u-x", null) == "1", "no unit id or no party: the picked index");
        Check(Pickfollow.ToggleWay("Amiri", false, "in") == null && Pickfollow.ToggleWay("Amiri", true, "out") == null && Pickfollow.ToggleWay("Amiri", true, null) == null, "toggle in/out the way it goes, or no way given: ok");
        Check(Pickfollow.ToggleWay("Linzi", true, "in").StartsWith("fail: Linzi is already in the party") && Pickfollow.ToggleWay("Amiri", false, "out").StartsWith("fail: ")
            && Pickfollow.ToggleWay("Amiri", false, "sideways").StartsWith("fail: party-screen toggle"), "toggle the wrong way (the run's Linzi) or a wrong word: fail");
        var gone = new HashSet<string> { "Valerie" };
        Check(Pickfollow.GiveBackGone("fail: no party member 'Valerie'", gone).StartsWith("ok: Valerie is out of the party"),
            "nightly 2026-12-15 (choice-unrecruit): an always give-back on a picked member the scenario took out is ok, not a FAIL");
        Check(Pickfollow.GiveBackGone("fail: no party member 'Amiri'", gone) == null && Pickfollow.GiveBackGone("fail: no party member 'Valerie'", new HashSet<string>()) == null
            && Pickfollow.GiveBackGone("fail: the party is in combat", gone) == null && Pickfollow.GiveBackGone("ok: Valerie now belongs to the host", gone) == null && Pickfollow.GiveBackGone(null, gone) == null,
            "any other answer, or a member this line did not name as out of the party: unchanged");
        GiveBackOnTheBot();
        Console.WriteLine(failed == 0 ? "PICKFOLLOW PASSED" : "PICKFOLLOW " + failed + " FAILED");
        return failed;
    }

    /// <summary>The bot end to end: a picked member leaves the party; the always give-back passes, a plain step that names
    /// the member still fails (choice-unrecruit, gate-area-needs-companion, n-twins-switch, quest-party-gate: nightly 2026-12-15).</summary>
    static void GiveBackOnTheBot()
    {
        string folder = TestTemp.New("pickgone");
        string auto = Path.Combine(folder, "autotest");
        Directory.CreateDirectory(Path.Combine(auto, "scenarios"));
        File.WriteAllText(Path.Combine(auto, "enable.txt"), "");
        File.WriteAllText(Path.Combine(auto, "host.txt"), "101");
        File.WriteAllText(Path.Combine(auto, "scenarios", "g1.txt"), "H pick member Jaethal\nH assign {member} C\nwait 1\nH dismiss {member} lost\nwait 2\nalways H assign {member} {member.owner}\n");
        File.WriteAllText(Path.Combine(auto, "scenarios", "g2.txt"), "H pick other Harrim\nH dismiss {other}\nwait 2\nH assign {other} C\n");
        var g1 = new FakeGame("pickgone-1"); var g2 = new FakeGame("pickgone-2");
        g1.BotAnswer = w => { if (w[0] == "dismiss") { g1.PartySize--; return "ok: " + w[1] + " left the party"; } return null; };
        var s1 = new Session(g1); var s2 = new Session(g2);
        s1.AutoSendSaves = false; s2.AutoSendSaves = false;
        var b1 = new TestBot(folder, null, s1, g1, 101);
        var b2 = new TestBot(folder, null, s2, g2, 202);
        Func<bool> done = () => Directory.GetFiles(auto, "result-scenarios-*.txt").Length > 0;
        float keep = TestBot.ScenarioSettleSeconds; TestBot.ScenarioSettleSeconds = 1;
        try
        {
            File.WriteAllText(Path.Combine(auto, "run.txt"), "scenarios: g1, g2\n");
            for (double t = 0; t < 200 && !done(); t += 0.25) { s2.Update(0.25f); s1.Update(0.25f); b2.Tick(0.25f); b1.Tick(0.25f); TW.Nap(2); }
        }
        finally { TestBot.ScenarioSettleSeconds = keep; }
        string[] r = done() ? File.ReadAllLines(Directory.GetFiles(auto, "result-scenarios-*.txt")[0]).Where(l => !l.StartsWith("METRICS")).ToArray() : new string[0];
        string all = string.Join(" | ", r);
        Check(r.Any(l => l.StartsWith("PASS") && l.Contains("assign Jaethal ") && l.Contains("-> ok: Jaethal is out of the party")),
            "bot: the always give-back on the member a step took out (the 1055 name) passes (" + all + ")");
        Check(r.Any(l => l.StartsWith("FAIL") && l.Contains("assign Harrim ") && l.Contains("-> fail: no party member 'Harrim'")),
            "bot: a plain (not always) step on a member out of the party still fails (" + all + ")");
        s1.Stop(); s2.Stop();
    }
}
