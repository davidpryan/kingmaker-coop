using System;
using System.Collections.Generic;
using System.IO;
using KingmakerCoop;

/// <summary>
/// Fixtures made from game-run logs (tools/runlog/places.py): the state-check differences of PC run q886 against the
/// state-hash rules of today. Game-free. A place the rules should hide must not differ; the places left open are named
/// here, so closing one (or opening a new one) shows as a changed expectation, not as silence.
/// </summary>
static class RunlogTest
{
    static int _bad;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[runlog] " + what); if (!ok) _bad++; }

    static string Dir()
    {
        string d = Directory.GetCurrentDirectory();
        for (int i = 0; i < 6; i++)
        {
            string c = System.IO.Path.Combine(d, "tests/fixtures/runlogs");
            if (Directory.Exists(c)) return c;
            d = System.IO.Path.GetDirectoryName(d);
            if (d == null) break;
        }
        return null;
    }

    public static int Run()
    {
        // the reader and the JSON it makes
        var p = Runlog.ParsePlace("#shared.#ref:bp:990d604ea6e5854438302a90b7a021a1.Buffs.m_Facts[2].RoundNumber: host=65 here=64");
        Check(p != null && p.HostJson == "65" && p.HereJson == "64" && p.Path.EndsWith("RoundNumber"), "a value place is read");
        var q = Runlog.ParsePlace("#shared.#ref:Kingmaker.Items.ItemEntityWeapon[0].m_Enchantments.m_Facts[Blueprint=6b38844e2bffbac48b63036b66e735be].m_CurrentContext.Direction.$type: only on the host (\"UnityEngine.Vector3\")");
        Check(q != null && q.HereJson == null && q.HostJson == "\"UnityEngine.Vector3\"" && q.ToString().Contains("only on the host"), "an only-on-the-host place is read");
        Check(Runlog.ParsePlace("... and 190 more") == null && Runlog.ParsePlace(null) == null, "other text is not a place");
        var rules = StateHashRules.Default();
        Check(Runlog.StillDiffers(Runlog.ParsePlace("#shared.#ref:bp:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.Buffs.m_Facts[1].Rank: host=1 here=2"), rules), "an ordinary member that differs still differs");
        Check(!Runlog.StillDiffers(Runlog.ParsePlace("#shared.#ref:bp:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.State.DeathTime: host=\"ts:5\" here=\"ts:9\""), rules), "a member the rules drop under its owner does not differ (State.DeathTime)");

        string dir = Dir();
        if (dir == null) { Check(false, "tests/fixtures/runlogs not found from " + Directory.GetCurrentDirectory()); return _bad; }
        var open = new List<string>(); int n = 0, vec = 0;
        foreach (string file in Directory.GetFiles(dir, "*-places.txt"))
            foreach (string line in File.ReadAllLines(file))
            {
                if (line.StartsWith("## ", StringComparison.Ordinal) || line.Trim().Length == 0) continue;
                var pl = Runlog.ParsePlace(line);
                if (pl == null) { Check(false, "unreadable place in " + System.IO.Path.GetFileName(file) + ": " + line); continue; }
                n++;
                bool differs = Runlog.StillDiffers(pl, rules);
                if (pl.Path.EndsWith("Direction.$type")) { vec++; Check(!differs, "q886: a Vector3 type tag is not compared (" + pl.Path.Substring(0, Math.Min(60, pl.Path.Length)) + "...)"); }
                else if (differs) open.Add(pl.Path.Substring(pl.Path.LastIndexOf('.') + 1));
                // without the q886 rule the same place does differ: the fixture can tell the rule from nothing
                var without = rules.Clone(); without.DropTypeTagOf.Clear();
                if (pl.Path.EndsWith("Direction.$type")) Check(Runlog.StillDiffers(pl, without), "q886: and without the rule the place does differ");
            }
        Check(n >= 10 && vec >= 6, "fixture holds the q886 places (" + n + " places, " + vec + " Vector3 tags)");
        open.Sort();
        // Left open in docs/progress/2026-12-10-q886-combat.md: Kaessi's buff NextTickTime / RoundNumber, one round apart.
        Check(string.Join(",", open.ToArray()) == "NextTickTime,RoundNumber", "q886: the places still open are only the buff's NextTickTime and RoundNumber (got " + string.Join(",", open.ToArray()) + ")");
        return _bad;
    }
}
