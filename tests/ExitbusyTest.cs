using System;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>n-edge E7: an exit request while another player is levelling up or trading is refused once, by name.</summary>
static class ExitbusyTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[exitbusy] " + what); if (!ok) failed++; }

    static List<KeyValuePair<int, KeyValuePair<string, string>>> P(params object[] idNameCode)
    {
        var l = new List<KeyValuePair<int, KeyValuePair<string, string>>>();
        for (int i = 0; i + 2 < idNameCode.Length; i += 3)
            l.Add(new KeyValuePair<int, KeyValuePair<string, string>>((int)idNameCode[i], new KeyValuePair<string, string>((string)idNameCode[i + 1], (string)idNameCode[i + 2])));
        return l;
    }

    public static int Run()
    {
        failed = 0;
        var e = new Exitbusy();
        Check(e.Refuse(1, P(0, "Host", "", 2, "P3", "inventory", 3, "P4", ""), 10) == null, "nobody in level-up or trading: the exit is taken");
        Check(e.Refuse(1, P(0, "Host", "esc", 2, "P3", "character", 3, "P4", "away"), 10) == null, "the Esc menu, character sheet and alt-tab do not hold the exit");
        string line = e.Refuse(1, P(0, "Host", "", 2, "P3", "", 3, "P4", "levelup"), 10);
        Check(line != null && line.StartsWith("P4 is levelling up") && line.Contains("click the exit again"), "P4 in level-up (one of three others): P2's exit is refused once, naming P4: " + line);
        Check(e.Refuse(1, P(0, "Host", "", 2, "P3", "", 3, "P4", "levelup"), 14) == null, "P2 clicks again 4 s later: the exit is taken");
        Check(e.Refuse(1, P(3, "P4", "levelup"), 15) != null, "the next request after a forced one warns again");
        Check(e.Refuse(2, P(3, "P4", "levelup"), 16) != null, "another asker's click is not P2's repeat");
        Check(e.Refuse(1, P(3, "P4", "levelup"), 17) == null, "P3's warning does not disarm P2's: P2's click 2 s after its own warning is taken");
        Check(e.Refuse(2, P(3, "P4", "levelup"), 18) == null, "P3's own repeat is taken too");
        Check(e.Refuse(1, P(3, "P4", "levelup"), 19) != null, "P2 asks again after its forced exit: warned again");
        Check(e.Refuse(1, P(3, "P4", "levelup"), 19 + Exitbusy.RepeatSeconds + 1) != null, "a click long after the warning warns again");
        var alt = new Exitbusy();
        alt.Refuse(1, P(0, "Host", "levelup"), 10); alt.Refuse(3, P(0, "Host", "levelup"), 11);
        Check(alt.Refuse(1, P(0, "Host", "levelup"), 12) == null && alt.Refuse(3, P(0, "Host", "levelup"), 13) == null,
            "host levelling up, P2 and P4 alternate: each one's second click leaves (one shared warning kept both refused)");
        var old = new Exitbusy();
        old.Refuse(1, P(0, "Host", "vendor"), 0); old.Refuse(2, P(0, "Host", "vendor"), 30);
        Check(old.Refuse(1, P(0, "Host", "vendor"), 31) != null, "an expired warning is dropped when another asker is warned");
        string host = new Exitbusy().Refuse(2, P(0, "Host", "vendor", 1, "P2", ""), 5);
        Check(host != null && host.StartsWith("Host is trading with a vendor"), "the host trading counts too: " + host);
        Check(new Exitbusy().Refuse(3, P(3, "P4", "levelup"), 5) == null, "the asker's own activity does not hold its own exit");
        string two = new Exitbusy().Refuse(1, P(0, "", "levelup", 3, "P4", "vendor"), 5);
        Check(two != null && two.StartsWith("another player is levelling up and P4 is trading with a vendor"), "two busy players are both named: " + two);
        var c = new Exitbusy();
        c.Refuse(1, P(3, "P4", "levelup"), 5); c.Clear();
        Check(c.Refuse(1, P(3, "P4", "levelup"), 6) != null, "after Clear the repeat is not armed");
        Check(Exitbusy.Blocks("levelup") && Exitbusy.Blocks("vendor") && !Exitbusy.Blocks("inventory") && !Exitbusy.Blocks("") && !Exitbusy.Blocks(null), "only level-up and vendor hold an exit");
        Console.WriteLine(failed == 0 ? "EXITBUSY PASSED" : "EXITBUSY " + failed + " FAILED");
        return failed;
    }
}
