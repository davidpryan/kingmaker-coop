// n-edge C2: each recipient's own place in the save being sent. Game-free; the flow test is NedgeTest's C2.
using System;
using System.Collections.Generic;
using KingmakerCoop;

static class SavecursorsTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savecursors] " + what); if (!ok) failed++; }

    static Savecursors.Step Send(Savecursors c, int id, List<long> offsets = null)
    {
        long at; int n;
        Savecursors.Step s = c.Next(id, out at, out n);
        if (s == Savecursors.Step.Piece && offsets != null) offsets.Add(at);
        c.Sent(id, s, n);
        return s;
    }

    public static int Run()
    {
        failed = 0;
        var c = new Savecursors(100);
        c.Start(new[] { 2, 3, 4 }, 250);
        long at; int n;
        Check(c.Next(2, out at, out n) == Savecursors.Step.Begin && c.Going(2) && !c.Begun(2), "each recipient starts with SaveBegin due");
        var got = new List<long>();
        var steps = new List<Savecursors.Step>();
        for (int i = 0; i < 6; i++) steps.Add(Send(c, 2, got));
        Check(string.Join(",", steps.ConvertAll(s => s.ToString()).ToArray()) == "Begin,Piece,Piece,Piece,End,None" && string.Join(",", got.ConvertAll(x => x.ToString()).ToArray()) == "0,100,200",
            "one recipient runs through the whole save on its own: Begin, pieces at 0/100/200, End (" + string.Join(",", steps.ConvertAll(s => s.ToString()).ToArray()) + ")");
        Check(c.Ended(2) && !c.Going(2) && c.Going(3) && c.Offset(3) == 0 && !c.Begun(3), "the others have not moved: their places are their own");
        Check(!c.SourceDone, "the source stays open while anyone still needs a piece");
        Send(c, 3); Send(c, 3);
        Check(c.Next(3, out at, out n) == Savecursors.Step.Piece && at == 100 && n == 100, "a second recipient reads from its own offset (" + at + ", " + n + ")");
        c.Next(2, out at, out n);
        Check(c.Next(2, out at, out n) == Savecursors.Step.None, "nothing more goes to one who has had SaveEnd");
        Send(c, 3); Send(c, 3);
        Check(c.Next(3, out at, out n) == Savecursors.Step.End && !c.SourceDone, "the last piece is 50 bytes and then SaveEnd; player 4 still needs the source");
        c.Forget(4);
        Check(c.SourceDone && !c.Has(4) && !c.Going(4), "a recipient who left is forgotten; nobody needs the source any more");

        c.Start(new[] { 5, 6 }, 0);
        Send(c, 5);
        Check(c.Next(5, out at, out n) == Savecursors.Step.End, "an empty save: SaveBegin then SaveEnd");

        c.Start(new[] { 7, 8 }, 1000);
        c.SetSize(300);
        Send(c, 7); Send(c, 7);
        c.SetSize(900);
        Check(c.Size == 300, "the size made off the main thread is taken only before anyone began (" + c.Size + ")");
        c.Cut = true;
        Check(c.Next(7, out at, out n) == Savecursors.Step.End && c.Next(8, out at, out n) == Savecursors.Step.Begin && c.SourceDone,
            "a source that could not be read: SaveEnd next for whoever has begun (a recipient not yet begun still gets SaveBegin first)");

        c.Clear();
        Check(!c.Has(7) && c.Size == 0 && !c.Cut, "Clear forgets everything");
        Console.WriteLine(failed == 0 ? "SAVECURSORS PASSED" : "SAVECURSORS " + failed + " FAILED");
        return failed;
    }
}
