using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>
/// src/Pauseback.cs (review 2026-12-14, pattern E): a pause the game refuses on one copy (a conversation, a cutscene, the
/// world map) is not sent as that player's unpause. Rules, then a host and three joined players on the in-memory hub with
/// one copy that takes no pause (MapPauseGame, tests/RejoinholdTest.cs).
/// </summary>
static class PausebackTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[pauseback] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { Rules(); Table(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "PAUSEBACK PASSED" : "PAUSEBACK " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        var p = new Pauseback();
        bool retry, say;
        Check(!p.Holds(false, 0, out retry, out say), "nothing written: the game's state is the player's");
        p.Wrote(true, 0);
        Check(p.Holds(false, 0.1, out retry, out say) && !retry && !say, "a pause written and not shown yet: held, too early to retry or say");
        Check(p.Holds(false, 1.2, out retry, out say) && retry && say && p.Refusals == 1, "after a second: retried and said once");
        Check(p.Holds(false, 1.5, out retry, out say) && !retry && !say, "not said twice, retried once a second");
        Check(!p.Holds(true, 2, out retry, out say) && !p.Pending(true), "shown: the want ends");
        Check(!p.Holds(false, 3, out retry, out say), "an unpause after that is the player's");
        p.Wrote(true, 4); p.Wrote(false, 4.1);
        Check(!p.Holds(false, 5, out retry, out say), "an unpause written by the mod ends the want");
    }

    static void Table()
    {
        var hg = new MapPauseGame("pb-host");
        var host = new Session(hg) { ReadySaveMinutes = 0, AutoSendSaves = false };
        var hub = new PartyHub();
        host.StartHost(hub, "H", "hosting");
        var all = new List<Session> { host };
        var gs = new List<MapPauseGame>();
        var cs = new List<Session>();
        for (int i = 0; i < 3; i++)
        {
            var g = new MapPauseGame("pb-c" + i);
            var s = new Session(g) { AutoLoadSaves = false };
            s.Join(hub.Connect(), "P" + (i + 2), "joining");
            all.Add(s); cs.Add(s); gs.Add(g);
        }
        Action<double> step = sec => { for (double e = 0; e < sec; e += 0.05) foreach (Session s in all) s.Update(0.05f); };
        for (double e = 0; e < 20 && !cs.All(s => s.Welcomed); e += 0.25) step(0.25);
        step(3);
        Check(cs.All(s => s.Welcomed) && !hg.Paused && gs.All(g => !g.Paused), "host and three joined players, nobody paused");

        // P3's copy is in a conversation: its game takes no pause. The host pauses.
        gs[1].Refuse = true;
        hg.Paused = true;
        step(3);
        Check(hg.Paused && gs[0].Paused && gs[2].Paused, "the host's pause holds on the host and the other copies (host " + hg.Paused + ", P2 " + gs[0].Paused + ", P4 " + gs[2].Paused + ")");
        Check(!gs[1].Paused && cs[1].PauseRefusals == 1 && gs[1].Logs.Count(l => l == Pauseback.RefusedLine) == 1, "P3's copy could not pause, and says so once (" + cs[1].PauseRefusals + ")");

        // The conversation ends: the pause takes there too.
        gs[1].Refuse = false;
        step(1.5);
        Check(gs[1].Paused && hg.Paused, "P3's conversation over: its copy pauses (tried again)");

        // A real unpause by P3's player still reaches everyone.
        gs[1].Paused = false;
        step(2);
        Check(!hg.Paused && gs.All(g => !g.Paused), "P3's own unpause afterwards reaches every copy");

        // A joined player's pause, refused on the host's copy (the host on the world map).
        hg.Refuse = true;
        gs[0].Paused = true;
        step(3);
        Check(gs[0].Paused && gs[1].Paused && gs[2].Paused && !hg.Paused, "P2's pause holds on every joined copy although the host's game took none (P2 " + gs[0].Paused + ", P3 " + gs[1].Paused + ", P4 " + gs[2].Paused + ")");
        hg.Refuse = false;
        step(1.5);
        Check(hg.Paused && gs.All(g => g.Paused), "the host's map left: the host pauses too");
        foreach (Session s in all) s.Stop();
    }
}
