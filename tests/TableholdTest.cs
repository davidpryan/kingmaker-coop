using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>A parts fake whose sell table can hold items (src/Tablehold.cs).</summary>
class TableFakeGame : PartsFakeGame, ISellTableGame {
    public TableFakeGame(string n) : base(n) { }
    public int OnTable;
    public int SellTableItems { get { return OnTable; } }
}

/// <summary>
/// PC rerun 2026-12-14, sell-table-worn: the joined player's copy on its own sell table, after the host sold its own copy,
/// made items.total/items.print differ for as long as the table stayed open; three checks in a row brought an automatic
/// resend (RESYNCED) although the belongings sync leaves that copy alone on purpose until the deal or the cancel (#111).
/// Host and two joined players on the in-memory hub.
/// </summary>
static class TableholdTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[tablehold] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { Rules(); WhileOnTable(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "TABLEHOLD PASSED" : "TABLEHOLD " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        var keys = new List<string> { "items.total", "items.print", "gold", "party.Amiri.pos" };
        Check(Tablehold.Counted(keys, 0).SequenceEqual(keys), "nothing on the table: every key counts");
        Check(Tablehold.Counted(keys, 1).SequenceEqual(new[] { "gold", "party.Amiri.pos" }), "items on the table: the item keys do not count, gold and the rest do");
        Check(Tablehold.Covers("items.kinds") && !Tablehold.Covers("gold") && !Tablehold.Covers(null), "the covered keys are the item counts");
    }

    static void WhileOnTable()
    {
        var hg = new TableFakeGame("th-host");
        var host = new Session(hg) { ReadySaveMinutes = 0, AutoSendSaves = false };
        var hub = new PartyHub();
        host.StartHost(hub, "H", "hosting");
        var all = new List<Session> { host };
        var gs = new List<TableFakeGame>();
        var cs = new List<Session>();
        for (int i = 0; i < 2; i++)
        {
            var g = new TableFakeGame("th-c" + i);
            var s = new Session(g) { AutoLoadSaves = false };
            s.Join(hub.Connect(), "P" + (i + 2), "joining");
            all.Add(s); cs.Add(s); gs.Add(g);
        }
        Action<double> step = sec => { for (double e = 0; e < sec; e += 0.05) foreach (Session s in all) s.Update(0.05f); };
        for (double e = 0; e < 20 && !cs.All(s => s.Welcomed); e += 0.25) step(0.25);
        step(12);
        Check(cs.All(s => s.Welcomed), "both joined");

        // The host sold its copy (29 items); the joined player's copy lies on its own table (30 here).
        hg.Digest["items.total"] = "29"; hg.Digest["items.print"] = "host";
        foreach (TableFakeGame g in gs) { g.Digest["items.total"] = "30"; g.Digest["items.print"] = "here"; }
        gs[0].OnTable = 1;
        step(30);   // six state checks
        Check(cs[0].AutoResyncs == 0 && gs[0].Digest["items.total"] == "30", "3 copies: the copy on the sell table is not resent while the table is open (" + cs[0].AutoResyncs + " resends, " + cs[0].LastStateCheck + ")");
        Check(gs[0].Logs.Any(l => l.Contains("lie on this copy's sell table")), "it says once why the item keys are not counted");
        Check(cs[1].AutoResyncs >= 1 && gs[1].Digest["items.total"] == "29", "the other joined copy, with nothing on its table, gets its resend as before (" + cs[1].AutoResyncs + ")");

        // The table empties (deal or cancel) but the difference stays: three checks later it is resent.
        gs[0].OnTable = 0;
        bool resent = false;
        for (double e = 0; e < 40 && !resent; e += 0.25) { step(0.25); resent = cs[0].AutoResyncs >= 1; }
        Check(resent && gs[0].Digest["items.total"] == "29", "once the table is empty a difference that outlasts it is resent (" + cs[0].AutoResyncs + ")");
        foreach (Session s in all) s.Stop();
    }
}
