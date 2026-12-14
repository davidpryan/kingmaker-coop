using System;
using System.Collections.Generic;
using System.IO;
using KingmakerCoop;

/// <summary>Switch "partyxp", src/Xphold.cs (PC rerun round 2, 2026-12-14, dlc2-centaur-check: party xp RESYNCED after a
/// conversation's GainExp). No ports.</summary>
static class XpholdTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[xphold] " + what); if (!ok) failed++; }

    public static int Run() {
        failed = 0;
        try { Race(); Rules(); Wiring(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "XPHOLD PASSED" : "XPHOLD: " + failed + " FAILED");
        return failed;
    }

    // A model of the two copies in the run: a cue's OnShow GainExp gives every copy 300; the host's new figure reaches the
    // joined copy before that copy plays the cue. The state check runs every 5 s and asks for a resend after 3 differing checks.
    static int Play(bool hold, double hostLineAt, double ownGainAt, out int differingChecks) {
        var x = new Xphold();
        int host = 1000, here = 1000;
        x.Heard("valerie", "1000", 0);
        bool hostGained = false, ownGained = false;
        differingChecks = 0;
        int streak = 0;
        for (double t = 0.5; t <= 14.5; t += 0.5) {
            if (!hostGained && t >= hostLineAt) { host += 300; hostGained = true; x.Heard("valerie", Partyxp.Line(host), t); int w = Partyxp.Wanted(here, Partyxp.Line(host)); if (w >= 0) here = w; }
            if (!ownGained && t >= ownGainAt) { here += 300; ownGained = true; }
            if (hold && t % 1 == 0) { int w = x.Wanted("valerie", here, t); if (w >= 0) here = w; }   // PartyxpTick, once a second
            if (t % 5 == 0) { streak = here != host ? streak + 1 : 0; if (streak > differingChecks) differingChecks = streak; }
        }
        return here - host;
    }

    static void Race() {
        int checks;
        int ahead = Play(false, 1, 2, out checks);
        Check(ahead == 300 && checks >= 2, "before: the host's figure came first, the copy's own GainExp put it 300 ahead and it stayed (" + checks + " differing checks in a row; the 15 s resend is too late)");
        ahead = Play(true, 1, 2, out checks);
        Check(ahead == 0 && checks == 0, "now: the copy is put back to the host's figure before the next state check (ahead " + ahead + ", differing checks " + checks + ")");
        ahead = Play(true, 2, 1, out checks);
        Check(ahead == 0 && checks == 0, "the copy's own gain first, the host's line a second later: settled by the host's line, nothing put back in between");
    }

    static void Rules() {
        var x = new Xphold();
        Check(x.Wanted("amiri", 500, 1) == -1, "no figure from the host: left alone");
        x.Heard("amiri", "1000", 10);
        Check(x.Wanted("amiri", 1000, 11) == -1, "the host's figure: left alone");
        Check(x.Wanted("amiri", 1300, 11) == -1, "a new difference waits for the grace");
        Check(x.Wanted("amiri", 1300, 11 + Xphold.GraceSeconds - 0.1) == -1, "still within the grace");
        Check(x.Wanted("amiri", 1300, 11 + Xphold.GraceSeconds) == 1000 && x.PutBack == 1, "after the grace: put back to the host's figure");
        Check(x.Wanted("amiri", 700, 20) == -1 && x.Wanted("amiri", 700, 20 + Xphold.GraceSeconds) == 1000, "a copy behind comes up the same way");
        x.Heard("amiri", "1300", 30);
        Check(x.Wanted("amiri", 1300, 31) == -1, "the host's next figure is the one held");
        Check(x.Wanted("amiri", 900, 31 + Partyxp.HeardSeconds) == -1 && x.Wanted("amiri", 900, 35 + Partyxp.HeardSeconds) == -1, "the host stopped sending (older host, belongings off): nothing is held");
        x.Heard("linzi", "junk", 40);
        Check(x.Wanted("linzi", 5, 50) == -1, "an unreadable line holds nothing");
        Check(Xphold.GraceSeconds >= Partyxp.TickSeconds * 2 && Xphold.GraceSeconds * 1 < 5 * 2, "the grace covers the host's one-second look and stays under two state checks (5 s each)");
        x.Forget();
        Check(x.Count == 0 && x.Wanted("amiri", 1, 60) == -1, "forgotten when the session ends");
    }

    static void Wiring() {
        string root = Directory.GetCurrentDirectory();
        while (root != null && !File.Exists(Path.Combine(root, "AGENTS.md"))) root = Path.GetDirectoryName(root);
        if (root == null) { Check(false, "no repository folder (AGENTS.md) above the current folder"); return; }
        string part = File.ReadAllText(Path.Combine(root, "src/Game/GameBridge.Partyxp.cs"));
        Check(part.Contains("_xphold.Heard(kv.Key, kv.Value,") && part.Contains("XpholdTick(now);") && part.Contains("_xphold.Wanted(id, unit.Descriptor.Progression.Experience, now)") && part.Contains("_xphold.Forget()"),
            "the joined copy notes every host figure, checks the hold every tick and forgets it offline");
        int tick = part.IndexOf("XpholdTick(now);", StringComparison.Ordinal), off = part.IndexOf("if (!PartyxpOn) { _partyxpWanted.Clear(); return; }", StringComparison.Ordinal);
        Check(off > 0 && tick > off, "the hold runs only with switch 'partyxp' on");
    }
}
