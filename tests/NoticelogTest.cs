// Design docs/design/N-PLAYER.md F6: the last few notice lines are kept, so with several players a newer line does not
// hide an older one. Rule checks, then a host and three joined players (RecoverFakeGame over PartyHub, in memory):
// two players leave one after the other and the host's window still has both lines.
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class NoticelogTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[noticelog] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { Rule(); Leaves(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "NOTICELOG PASSED" : "NOTICELOG: " + failed + " FAILED");
        return failed;
    }

    static void Rule()
    {
        var n = new Noticelog();
        n.Add("leave", "Ann left the session", 10);
        n.Add("pause", "Paused by Bo", 11);
        n.Add("leave", "", 12);
        List<Noticelog.Line> r = n.Recent(12);
        Check(r.Count == 2 && r[0].Text == "Paused by Bo" && r[1].Text == "Ann left the session", "two lines kept, newest first; an empty line adds nothing");
        n.Add("pause", "Paused by Bo", 13);
        r = n.Recent(13);
        Check(r.Count == 2 && r[0].Count == 2 && Noticelog.Show(r[0], 13).EndsWith("(x2)"), "the same line again is counted, not repeated (" + Noticelog.Show(r[0], 13) + ")");
        string[] names = { "Ann", "Bo", "Cy", "Dee", "Eli", "Fay", "Gus", "Hal", "Ivy", "Jo" };
        for (int i = 0; i < 10; i++) n.Add("leave", names[i] + " left", 20 + i);
        Check(n.Count == Noticelog.Keep && n.Recent(30)[0].Text == "Jo left", "only the last " + Noticelog.Keep + " are kept");
        Check(n.Recent(30 + Noticelog.ShowSeconds).Count == 0, "old lines are not shown");
        Check(Noticelog.Show(new Noticelog.Line { Text = "x", At = 0 }, 45) == "45 s ago: x" && Noticelog.Show(new Noticelog.Line { Text = "x", At = 0 }, 1) == "now: x", "the time is shown as an age");
        var c = new Noticelog();
        c.Add("leave", "Ann left the session", 1);
        for (int i = 0; i < 30; i++) c.Counter("leave", "No word from the host for " + i + " s; waiting up to 30 s", 2 + i * 0.05);
        c.Add("leave", "Bo left the session", 4);
        var cl = c.Recent(4).Select(x => x.Text).ToList();
        Check(cl.Count == 3 && cl[1] == "No word from the host for 29 s; waiting up to 30 s" && cl[2] == "Ann left the session", "a counting line updates in place and pushes no other line out (" + string.Join(" | ", cl.ToArray()) + ")");
        var d = new Noticelog();
        d.Add("leave", "Player 2 left the session (crash)", 1);
        d.Add("leave", "Player 3 left the session (crash)", 2);
        d.Add("pause", "Paused by Player 2", 3);
        d.Add("pause", "Paused by Player 4", 4);
        var dl = d.Recent(5).Select(l => l.Text).ToList();
        Check(dl.Count == 4 && dl.Contains("Player 2 left the session (crash)") && dl.Contains("Paused by Player 2"),
            "lines of different players that differ only in digits ('Player 2', 'Player 3') both stay (" + string.Join(" | ", dl.ToArray()) + ")");
        var e = new Noticelog();
        e.Add("leave", "Player 2 left the session", 1);
        e.Counter("leave", "No word from the host for 3 s", 2);
        e.Add("leave", "Player 3 left the session", 3);
        e.Counter("leave", "No word from the host for 4 s", 4);
        Check(e.Count == 4, "a counting line merges only into a counting line that is the newest line (" + e.Count + " lines)");
        n.Add("leave", new string('a', 500), 40);
        Check(n.Recent(40)[0].Text.Length == 300, "a long line is cut");
    }

    sealed class P { public string Name; public RecoverFakeGame G; public Session S; }

    static void Leaves()
    {
        var hg = new RecoverFakeGame("nl-host");
        hg.Digest["area"] = "Oleg";
        var hub = new PartyHub();
        var h = new Session(hg) { ReadySaveMinutes = 0 };
        h.StartHost(hub, "Host", "hosting");
        var ps = new List<P>();
        foreach (string name in new[] { "Ann", "Bo", "Cy" })
        {
            var p = new P { Name = name, G = new RecoverFakeGame("nl-" + name) };
            p.G.Digest["area"] = "Oleg";
            p.S = new Session(p.G) { PlayerKey = "key-" + name };
            p.S.Join(hub.Connect(), name, "joining", null, "mem:" + name);
            ps.Add(p);
        }
        Action<double> step = secs => { for (double e = 0; e < secs; e += 0.05) { h.Update(0.05f); foreach (P p in ps) p.S.Update(0.05f); } };
        for (double e = 0; e < 10 && !ps.All(p => p.S.Welcomed); e += 0.25) step(0.25);
        step(1);
        Check(ps.All(p => p.S.Welcomed) && h.Players.Count == 4, "three players joined (" + h.Players.Count + " in all)");
        ps[0].S.Stop(); step(2);
        string first = h.LeaveNotice;
        ps[1].S.Stop(); step(2);
        string second = h.LeaveNotice;
        var lines = h.Notices.Recent(h.Now).Select(l => l.Text).ToList();
        Check(first.Contains("Ann") && second.Contains("Bo") && !second.Contains("Ann"), "the leave line names only the newest leaver ('" + first + "', then '" + second + "')");
        Check(lines.Count >= 2 && lines[0] == second && lines.Contains(first), "both leave lines are in the recent list, newest first (" + string.Join(" | ", lines.ToArray()) + ")");
        h.Stop(); foreach (P p in ps) p.S.Stop();
    }
}
