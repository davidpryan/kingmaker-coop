using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>
/// PC nightly 2026-12-15, dlc2-hire-4 (table of 4): three "party-add" of hired characters on the host, each asking for a save
/// for everyone; the save waited (20 s between two hand-over saves, the joined copies still loading the hire's save), and
/// meanwhile the state checks saw the new party member on the host only (units.oneSided, party.CustomCompanion~*.pos, xp,
/// level, dead, damage) three checks in a row, so every joined copy asked for an automatic resend (RESYNCED) of what the
/// save on its way carries (src/Savedue.cs). Host and three joined players on the in-memory hub (lesson 8).
/// </summary>
static class SavedueTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savedue] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { Rules(); WhileSaveDue(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "SAVEDUE PASSED" : "SAVEDUE " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        Check(Savedue.HostValue(false, null) == null && Savedue.HostValue(true, null) == "all" && Savedue.HostValue(true, new HashSet<int> { 4, 2 }) == "2,4",
            "the host's word: none when no save is due, 'all' for everyone, else the players it is for");
        Check(Savedue.For("all", 3) && Savedue.For("2,4", 4) && !Savedue.For("2,4", 3) && !Savedue.For(null, 2) && !Savedue.For("", 2) && !Savedue.For("x", 2),
            "a joined copy reads whether the save is for it");
        Check(Savedue.IsReportOnlyKey(), "the key is report-only (info.*): it never counts as a difference itself");
        var h = new SaveDueHold();
        Check(!h.Holds(false, 0) && h.Holds(true, 10) && h.Holds(true, 10 + Savedue.MaxHoldSeconds - 1) && !h.Holds(true, 10 + Savedue.MaxHoldSeconds + 1),
            "the hold lasts at most MaxHoldSeconds from the first check that said a save is due");
        Check(!h.Holds(false, 100) && h.Holds(true, 101), "a check with no save due ends the hold; the next due save holds afresh");
    }

    static void WhileSaveDue()
    {
        var hg = new PartsFakeGame("sd-host");
        var host = new Session(hg) { ReadySaveMinutes = 0, AutoSendSaves = false };
        var hub = new PartyHub();
        host.StartHost(hub, "H", "hosting");
        var all = new List<Session> { host };
        var gs = new List<PartsFakeGame>();
        var cs = new List<Session>();
        for (int i = 0; i < 3; i++)
        {
            var g = new PartsFakeGame("sd-c" + i);
            var s = new Session(g) { AutoLoadSaves = false };
            s.Join(hub.Connect(), "P" + (i + 2), "joining");
            all.Add(s); cs.Add(s); gs.Add(g);
        }
        Action<double> step = sec => { for (double e = 0; e < sec; e += 0.05) foreach (Session s in all) s.Update(0.05f); };
        for (double e = 0; e < 20 && !cs.All(s => s.Welcomed); e += 0.25) step(0.25);
        step(12);
        Check(cs.All(s => s.Welcomed), "three joined");

        // The host added a hired character to the party and asked for a save for everyone; the save cannot be made yet.
        hg.CanSave = false; host.AutoSendSaves = true;
        hg.Digest["party.CustomCompanion~6bb755d6.pos"] = "10,0,4";
        host.RequestHandoff("the test bot added Dlc2c3 to the party");
        step(30);   // six state checks
        Check(cs.All(s => s.AutoResyncs == 0), "4 copies: no joined copy asks for a resend of what the save on its way carries (" + string.Join(", ", cs.Select(s => s.AutoResyncs + " resends, " + s.LastStateCheck).ToArray()) + ")");
        Check(gs.All(g => g.Logs.Any(l => l.Contains("a save for this copy is due"))), "each says once why the differences wait");

        // The save stays refused past the hold: the difference is resent as before.
        bool resent = false;
        for (double e = 0; e < Savedue.MaxHoldSeconds + 30 && !resent; e += 0.25) { step(0.25); resent = cs.All(s => s.AutoResyncs >= 1); }
        Check(resent, "a save refused for longer than the hold: every joined copy gets its resend (" + string.Join(", ", cs.Select(s => s.AutoResyncs.ToString()).ToArray()) + ")");
        foreach (Session s in all) s.Stop();
    }
}
