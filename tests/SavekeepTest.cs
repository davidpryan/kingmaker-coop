using System;
using System.Linq;
using System.Threading;
using KingmakerCoop;

/// <summary>Thread "savekeep" (switch "savekeep"): a game save whose thread failed does not leave the party's state gone.</summary>
static class SavekeepTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[savekeep] " + what); if (!ok) failed++; }

    public static int Run() {
        try { Rule(); Summary(); Lost(); Kept(); OtherPlayer(); Threads(); SwitchOff(); Switch(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "SAVEKEEP PASSED" : "SAVEKEEP: " + failed + " FAILED");
        return failed;
    }

    static Exception Thrown(Exception ex) { try { throw ex; } catch (Exception e) { return e; } }

    static void Rule()
    {
        Check(Savekeep.ShouldRestore(true, true, true, true, true), "the same player lost its party state during a watched save: put back");
        Check(!Savekeep.ShouldRestore(true, true, false, true, true), "another player (a load's new one) is never given the old party state");
        Check(!Savekeep.ShouldRestore(true, true, true, false, true), "the party state is there: nothing put back");
        Check(!Savekeep.ShouldRestore(true, false, true, true, true) && !Savekeep.ShouldRestore(true, true, true, true, false), "no save watched, or nothing remembered: nothing put back");
        Check(!Savekeep.ShouldRestore(false, true, true, true, true), "switch off: the game's own behaviour");
    }

    static void Summary()
    {
        string stack = "  at A.B () [0x00010] in <abc>:0 \r\n  at C.D (System.Int32 x) [0x00001] in <abc>:0\n\n  at E.F ()\n  at G.H ()\n  at I.J ()";
        string s = Savekeep.ErrorSummary("System.IO.IOException", "Sharing violation\non path x", stack);
        Check(s == "System.IO.IOException: Sharing violation on path x (at A.B () [0x00010] < C.D (System.Int32 x) [0x00001] < E.F () < G.H ())", "an error in one line: type, message, the first four frames: " + s);
        Check(Savekeep.ErrorSummary(null, null, null) == "an error" && Savekeep.ErrorSummary("T", "", "") == "T", "an error with no message or stack");
    }

    // The PC's crash: the save thread threw after setting the party state aside, so it was null at the end of the save.
    static void Lost()
    {
        var g = new Savekeep.Guard();
        object player = new object(), party = new object();
        g.TurnedOff(player, party);
        Check(g.Watching, "the save turned the player off: watched");
        g.Reported(Thrown(new InvalidOperationException("Collection was modified")));
        string line;
        object back = g.TurnedOn(player, true, true, out line);
        Check(ReferenceEquals(back, party), "the save ended with the party state gone: the remembered one goes back");
        Check(line != null && line.Contains("put back") && line.Contains("System.InvalidOperationException: Collection was modified") && line.Contains("1 time(s)"), "the log line names the save's first error: " + line);
        Check(!g.Watching && g.Restored == 1 && g.Saves == 1, "the watch ends; counted once");
        back = g.TurnedOn(player, true, true, out line);
        Check(back == null && line == null, "a second turn-on without a save: nothing put back, nothing said");
        g.TurnedOff(player, party);
        back = g.TurnedOn(player, true, true, out line);
        Check(ReferenceEquals(back, party) && line.Contains("reported no error") && line.Contains("2 time(s)"), "lost with no error reported: still put back, and said so");
    }

    static void Kept()
    {
        var g = new Savekeep.Guard();
        object player = new object(), party = new object();
        string line;
        g.TurnedOff(player, party);
        object back = g.TurnedOn(player, false, true, out line);
        Check(back == null && line == null && g.Saves == 1 && g.Restored == 0, "a good save: nothing put back, nothing said");
        g.Reported(Thrown(new Exception("after the save")));
        g.TurnedOff(player, party);
        back = g.TurnedOn(player, false, true, out line);
        Check(back == null && line == null, "an error reported outside a save is not kept for the next one");
        g.TurnedOff(player, party);
        g.Reported(Thrown(new System.IO.IOException("first")));
        g.Reported(Thrown(new Exception("second")));
        back = g.TurnedOn(player, false, true, out line);
        Check(back == null && line != null && line.Contains("reported an error") && line.Contains("first") && !line.Contains("second"), "the party state is there but the save failed: the first error is logged: " + line);
        g.TurnedOff(player, party);
        g.Reported(Thrown(new Exception("outer", new ArgumentException("inner one"))));
        g.TurnedOn(player, false, true, out line);
        Check(line != null && line.Contains("inner: System.ArgumentException: inner one"), "an inner error is named too");
    }

    static void OtherPlayer()
    {
        var g = new Savekeep.Guard();
        object player = new object(), party = new object(), loaded = new object();
        string line;
        g.TurnedOff(player, party);
        object back = g.TurnedOn(loaded, true, true, out line);
        Check(back == null && line == null && !g.Watching, "a load's new player with no party state yet: left alone, the watch ends");
    }

    static void Threads()
    {
        var g = new Savekeep.Guard();
        object player = new object(), party = new object();
        g.TurnedOff(player, party);
        var t = new Thread(() => g.Reported(Thrown(new NullReferenceException("on the save thread"))));
        t.Start(); t.Join();
        string line;
        object back = g.TurnedOn(player, true, true, out line);
        Check(ReferenceEquals(back, party) && line.Contains("on the save thread"), "an error reported on the save thread reaches the main thread's line");
    }

    static void SwitchOff()
    {
        var g = new Savekeep.Guard();
        object player = new object(), party = new object();
        string line;
        g.TurnedOff(player, party);
        object back = g.TurnedOn(player, true, false, out line);
        Check(back == null && line == null, "switch off at the end of the save: the game's own behaviour");
    }

    static void Switch()
    {
        var f = FeatureSwitches.All.Concat(FeatureSwitches.OptIn).FirstOrDefault(x => x.Name == FeatureSwitches.SaveKeep);
        Check(f != null && f.On && !f.MustMatchOnAll, "switch \"savekeep\": on by default, each copy on its own");
    }
}
