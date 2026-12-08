// Link loss with several players (issue: "no scripted test cuts the link mid-fight or mid-dialogue, and nothing exercises
// three or more joined players" outside the fuzzer). Game-free: a host and three joined players, each a real Session on
// a RecoverFakeGame, over PartyHub (in-memory, no ports, no threads). In a fight or a conversation the game refuses to
// save (CanSave false, as in StuckPlayer and the lag tests); orders, pauses, joins and cuts are played in that state.
//   fight      an order of a player is on its way when their link is cut: it runs once on the host and on the others,
//              their character returns to the host, the others play on, the player's own reconnect gets it back
//   dialogue   a newcomer waits for a save the host cannot make; their link is cut while they wait; nobody is left
//              waiting, and after the conversation the returning player is brought in with one load
//   attack     an Attack order is in flight when the link is cut: it ran at most once, nothing is left pending
//   answer     a conversation answer (game message) is in flight when the link is cut: at most one copy reaches the host,
//              the host is not left waiting for anything, and the returning player's next answer is carried as normal
//   two cuts   two of three players lose their link in the same frame; each returns, in the other order, and gets
//              their own character, not the other's
//   pause      the player who paused the game is cut: the game is not left paused with nobody able to say so, and
//              another player's unpause reaches everyone
//   all gone   every player is cut together; the host keeps all characters; all three come back
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class LinklossTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[linkloss] " + what); if (!ok) failed++; }

    sealed class P
    {
        public string Name; public RecoverFakeGame G; public Session S; public PartyHubEnd End;
    }

    sealed class Rig
    {
        public readonly RecoverFakeGame HG = new RecoverFakeGame("ll-host");
        public readonly Session H;
        public readonly PartyHub Hub = new PartyHub();
        public readonly List<P> Players = new List<P>();
        public Rig()
        {
            HG.Digest["area"] = "Oleg";
            H = new Session(HG) { ReadySaveMinutes = 0 };
            H.StartHost(Hub, "Host", "hosting");
        }
        public P Join(string name, bool atMenu = false, string key = null)
        {
            var p = new P { Name = name, G = new RecoverFakeGame("ll-" + name) };
            p.G.Digest["area"] = "Oleg";
            if (atMenu) { p.G.InGame = false; RecoverFakeGame g = p.G; g.OnLoad = () => g.InGame = true; }
            // RejoinHoldSeconds 0: these cases look at the gap itself (the host holds the characters, the player plays alone),
            // which is the path after a hold runs out; the hold that usually closes the gap within a second is RejoinholdTest's.
            p.S = new Session(p.G) { PlayerKey = key ?? "key-" + name, RejoinHoldSeconds = 0 };
            P me = p;
            Func<ITransport> connect = () => { me.End = Hub.Connect(); return me.End; };
            p.S.Join(connect(), name, "joining", connect, "mem:" + name);
            Players.Add(p);
            return p;
        }
        public IEnumerable<Session> All { get { return new[] { H }.Concat(Players.Select(p => p.S)); } }
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) foreach (Session s in All.ToList()) s.Update(0.05f); }
        public bool Until(Func<bool> done, double seconds) { for (double e = 0; e < seconds && !done(); e += 0.25) Step(0.25); return done(); }
        public void Cut(P p) { p.End.Disconnect(0); }
        public void Stop() { foreach (Session s in All) s.Stop(); }
    }

    static CommandMsg Move(string unit) { return new CommandMsg { UnitId = unit, Kind = CommandKind.Move, HasPoint = true, X = 3 }; }
    static int Ran(RecoverFakeGame g, string unit) { return g.Executed.Count(c => c.UnitId == unit && c.Kind == CommandKind.Move); }

    /// <summary>Host and three players in step, the host's save kept ready, each player owning one character.</summary>
    static Rig Three(out P a, out P b, out P c)
    {
        var r = new Rig();
        a = r.Join("Ann"); b = r.Join("Bo"); c = r.Join("Cy");
        r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(2);
        r.H.Assign("u-amiri", a.S.LocalId); r.H.Assign("u-linzi", b.S.LocalId); r.H.Assign("u-main", c.S.LocalId);
        r.Step(2);
        return r;
    }

    public static int Run()
    {
        failed = 0;
        try { Fight(); AttackInFlight(); AnswerInFlight(); Dialogue(); NewcomerGone(); TwoCuts(); Pause(); AllGone(); OneAccount(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "LINKLOSS PASSED" : "LINKLOSS " + failed + " FAILED");
        return failed;
    }

    /// <summary>Audit 2026-12-08 F3: a test table where Ann and Bo run on one account (one key). Both links go; each comes back
    /// to their own character, not the other's (before, both were one "person" and the first back got both).</summary>
    static void OneAccount()
    {
        var r = new Rig();
        P a = r.Join("Ann", false, "key-table"), b = r.Join("Bo", false, "key-table"), c = r.Join("Cy");
        r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(2);
        r.H.Assign("u-amiri", a.S.LocalId); r.H.Assign("u-linzi", b.S.LocalId); r.H.Assign("u-main", c.S.LocalId);
        r.Step(2);
        Check(r.HG.Logs.Any(l => l.Contains("Ann and Bo joined on one account")), "F3: the host notes two players on one account");
        r.HG.CanSave = false; r.HG.Fighting = true; foreach (P p in r.Players) p.G.Fighting = true;   // no save: the reconnects need none
        r.Cut(a); r.Cut(b); r.Step(1);
        bool back = r.Until(() => a.S.Welcomed && b.S.Welcomed && r.H.Players.Count == 4, 90);
        r.Step(2);
        Check(back && r.H.OwnerOf("u-amiri") == a.S.LocalId && r.H.OwnerOf("u-linzi") == b.S.LocalId,
            "F3: both come back, each to their own character (Amiri: " + r.H.OwnerOf("u-amiri") + " Ann " + a.S.LocalId + "; Linzi: " + r.H.OwnerOf("u-linzi") + " Bo " + b.S.LocalId + ")");
        r.Stop();
    }

    static void Fight()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.HG.CanSave = false; r.HG.Fighting = true;   // a fight: no save can be made
        foreach (P p in r.Players) p.G.Fighting = true;
        r.Step(1);
        int hostRan = Ran(r.HG, "u-amiri"), bRan = Ran(b.G, "u-amiri"), cRan = Ran(c.G, "u-amiri");
        Check(a.S.OnLocalCommand("u-amiri", Move("u-amiri")), "fight: Ann orders her own character");
        r.Cut(a);   // the order is on the wire, the link goes
        r.Step(1);
        Check(r.H.Players.Count == 3 && r.H.OwnerOf("u-amiri") == Session.HostId, "fight: the host drops Ann and takes Amiri back (" + r.H.Players.Count + " players, owner " + r.H.OwnerOf("u-amiri") + ")");
        Check(Ran(r.HG, "u-amiri") <= hostRan + 1 && Ran(b.G, "u-amiri") <= bRan + 1 && Ran(c.G, "u-amiri") <= cRan + 1, "fight: the order that was on its way runs at most once anywhere");
        Check(Ran(r.HG, "u-amiri") == Ran(b.G, "u-amiri") - bRan + hostRan && Ran(b.G, "u-amiri") - bRan == Ran(c.G, "u-amiri") - cRan, "fight: the host, Bo and Cy agree whether it ran (" + (Ran(r.HG, "u-amiri") - hostRan) + ", " + (Ran(b.G, "u-amiri") - bRan) + ", " + (Ran(c.G, "u-amiri") - cRan) + ")");
        // the others play on
        int before = Ran(c.G, "u-linzi");
        Check(b.S.OnLocalCommand("u-linzi", Move("u-linzi")), "fight: Bo orders Linzi");
        r.Step(1);
        Check(b.S.Welcomed && c.S.Welcomed && Ran(c.G, "u-linzi") == before + 1, "fight: Bo's order still reaches Cy and nobody else was disturbed (" + (Ran(c.G, "u-linzi") - before) + ")");
        // the host cannot make a save in the fight; Ann's reconnect needs none
        bool back = r.Until(() => a.S.Welcomed && r.H.Players.Count == 4, 90);
        Check(back && r.H.OwnerOf("u-amiri") == a.S.LocalId && a.S.OwnerOf("u-amiri") == a.S.LocalId, "fight: Ann reconnects by herself in the fight and gets Amiri back (" + back + ", " + r.H.LeaveNotice + ")");
        int amiriBefore = Ran(r.HG, "u-amiri");
        a.S.OnLocalCommand("u-amiri", Move("u-amiri")); r.Step(1);
        Check(Ran(r.HG, "u-amiri") == amiriBefore + 1 && Ran(b.G, "u-amiri") > 0, "fight: her next order runs on the host and reaches Bo");
        // the fight ends: nothing is left waiting
        r.HG.CanSave = true; r.HG.Fighting = false; foreach (P p in r.Players) p.G.Fighting = false;
        r.Step(20);
        Check(!r.H.HandoffPending && r.Players.All(p => p.S.Welcomed), "fight: when it ends no save is owed and all three are in (" + r.H.SaveNotice + ")");
        r.Stop();
    }

    /// <summary>An attack order is on its way when the link is cut: at most once anywhere, nothing owed afterwards.</summary>
    static void AttackInFlight()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.HG.CanSave = false; r.HG.Fighting = true;
        foreach (P p in r.Players) p.G.Fighting = true;
        r.Step(1);
        Func<RecoverFakeGame, int> hits = g => g.Executed.Count(x => x.UnitId == "u-amiri" && x.Kind == CommandKind.Attack);
        int h0 = hits(r.HG), b0 = hits(b.G), c0 = hits(c.G);
        a.S.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Attack, TargetUnitId = "enemy-1" });
        r.Cut(a); r.Step(1);
        int dh = hits(r.HG) - h0, db = hits(b.G) - b0, dc = hits(c.G) - c0;
        Check(dh <= 1 && db <= 1 && dc <= 1 && dh == db && db == dc, "attack: the attack in flight ran at most once and the host, Bo and Cy agree (" + dh + ", " + db + ", " + dc + ")");
        Check(r.H.OwnerOf("u-amiri") == Session.HostId && !r.H.HandoffPending, "attack: the host holds Amiri and owes nobody a save (" + r.H.SaveNotice + ")");
        bool back = r.Until(() => a.S.Welcomed && r.H.Players.Count == 4, 90);
        Check(back && a.S.Phase != SessionPhase.Reconnecting && !a.S.Rejoining, "attack: Ann is back and no longer rejoining (" + a.S.Phase + ")");
        int again = hits(r.HG);
        a.S.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Attack, TargetUnitId = "enemy-1" }); r.Step(1);
        Check(hits(r.HG) == again + 1, "attack: her next attack after the return runs once on the host (" + (hits(r.HG) - again) + ")");
        r.HG.CanSave = true; r.HG.Fighting = false; foreach (P p in r.Players) p.G.Fighting = false;
        r.Step(20);
        Check(!r.H.HandoffPending, "attack: when the fight ends nothing is owed (" + r.H.SaveNotice + ")");
        r.Stop();
    }

    /// <summary>A conversation answer (a game message) is on its way when the link is cut.</summary>
    static void AnswerInFlight()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.HG.CanSave = false; r.HG.StoryBusy = true;
        foreach (P p in r.Players) p.G.StoryBusy = true;
        r.Step(1);
        Func<int> got = () => r.HG.GameMessages.Count(x => x.Contains(":dialog.ask:"));
        int g0 = got();
        a.S.SendGame("dialog.ask", new Dictionary<string, string> { { "answer", "a1" }, { "cue", "c1" } });
        r.Cut(a); r.Step(1);
        Check(got() - g0 <= 1, "answer: the answer in flight reaches the host at most once (" + (got() - g0) + ")");
        Check(r.H.Players.Count == 3 && !r.H.HandoffPending && b.S.Welcomed && c.S.Welcomed, "answer: Ann is dropped, nobody is waited for, Bo and Cy stay (" + r.H.Players.Count + ")");
        // a send from the cut copy while it has no link is dropped quietly (no exception, no queue)
        a.S.SendGame("dialog.ask", new Dictionary<string, string> { { "answer", "a2" } });
        r.Step(1);
        Check(got() - g0 <= 1, "answer: a send during the gap does not arrive twice (" + (got() - g0) + ")");
        r.HG.CanSave = true; r.HG.StoryBusy = false; foreach (P p in r.Players) p.G.StoryBusy = false;
        bool back = r.Until(() => a.S.Welcomed && r.H.Players.Count == 4, 120); r.Step(5);
        int g1 = got();
        a.S.SendGame("dialog.ask", new Dictionary<string, string> { { "answer", "a3" } }); r.Step(1);
        Check(back && got() == g1 + 1 && !r.H.HandoffPending, "answer: after the return her answer arrives once and nothing is pending (" + back + ", " + (got() - g1) + ")");
        r.Stop();
    }

    static void Dialogue()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.H.MakeReadySaveNow(); r.Until(() => r.H.ReadySaveAt >= 0, 10); r.Step(2);   // a save kept ready, as in a long session
        r.HG.CanSave = false; r.HG.StoryBusy = true;   // a conversation: the game refuses to save
        P d = r.Join("Di", true);                      // a fourth player joins from the menu meanwhile
        r.Step(5);
        int saves = r.HG.SavesStarted, la = a.G.Loads, lb = b.G.Loads, lc = c.G.Loads;
        r.Cut(d);   // and loses the link while the host waits for a quiet moment
        r.Step(2);
        Check(r.H.Players.Count == 4 && r.H.LeaveNotice.Contains("Di"), "dialogue: the host notes that Di is gone (" + r.H.Players.Count + " players, " + r.H.LeaveNotice + ")");
        r.HG.CanSave = true; r.HG.StoryBusy = false;   // the conversation ends
        r.Until(() => d.S.Welcomed && d.G.Loads > 0, 120); r.Step(5);
        Check(d.S.Welcomed && d.G.Loads >= 1, "dialogue: Di comes back after the conversation and is brought in by a load (loads " + d.G.Loads + ")");
        Check(a.G.Loads - la <= 1 && b.G.Loads - lb <= 1 && c.G.Loads - lc <= 1, "dialogue: the three in step load at most once, as for a join that was never cut (" + (a.G.Loads - la) + ", " + (b.G.Loads - lb) + ", " + (c.G.Loads - lc) + ")");
        r.Step(15);
        Check(!r.H.HandoffPending && r.HG.SavesStarted <= saves + 1, "dialogue: nobody is left waited for, and one save serves the return (" + (r.HG.SavesStarted - saves) + " saves)");
        r.Stop();
    }

    /// <summary>A newcomer waits for the host's save during a conversation and is gone before it: the host owes nobody a
    /// save, so the players in step are not made to load one when the conversation ends.</summary>
    static void NewcomerGone()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.HG.CanSave = false; r.HG.StoryBusy = true;
        P d = r.Join("Di", true);
        r.Step(5);
        int la = a.G.Loads, lb = b.G.Loads, lc = c.G.Loads, saves = r.HG.SavesStarted;
        r.Cut(d); r.Step(0.3); d.S.StopRejoining();
        r.Step(2);
        r.HG.CanSave = true; r.HG.StoryBusy = false;
        r.Step(30);
        Check(r.H.Players.Count == 4 && !r.H.HandoffPending, "newcomer gone: the host is not left waiting to save for Di (" + r.H.SaveNotice + ")");
        Check(r.HG.SavesStarted == saves && a.G.Loads == la && b.G.Loads == lb && c.G.Loads == lc,
            "newcomer gone: no save is made for nobody and the three in step load nothing (" + (r.HG.SavesStarted - saves) + " saves, loads " + (a.G.Loads - la) + "/" + (b.G.Loads - lb) + "/" + (c.G.Loads - lc) + ")");
        r.Stop();
    }

    static void TwoCuts()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.Cut(a); r.Cut(b);   // the same frame
        r.Step(1);
        Check(r.H.Players.Count == 2 && r.H.OwnerOf("u-amiri") == Session.HostId && r.H.OwnerOf("u-linzi") == Session.HostId && r.H.OwnerOf("u-main") == c.S.LocalId, "two cuts: the host holds Amiri and Linzi, Cy keeps Main (" + r.H.Players.Count + " players)");
        Check(c.S.Welcomed, "two cuts: Cy is still in");
        bool back = r.Until(() => a.S.Welcomed && b.S.Welcomed && r.H.Players.Count == 4, 120); r.Step(5);
        Check(back, "two cuts: both come back by themselves (" + r.H.LeaveNotice + ")");
        Check(r.H.OwnerOf("u-amiri") == a.S.LocalId && r.H.OwnerOf("u-linzi") == b.S.LocalId && r.H.OwnerOf("u-main") == c.S.LocalId,
            "two cuts: each has their own character back, not the other's (" + r.H.OwnerOf("u-amiri") + "/" + r.H.OwnerOf("u-linzi") + "/" + r.H.OwnerOf("u-main") + ")");
        r.Stop();
    }

    static void Pause()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        a.G.Paused = true; r.Step(1);
        Check(r.HG.Paused && b.G.Paused && c.G.Paused, "pause: Ann's pause reaches everyone");
        r.Cut(a); r.Step(2);
        Check(r.H.Players.Count == 3, "pause: Ann is dropped");
        b.G.Paused = false; r.Step(1);
        Check(!r.HG.Paused && !b.G.Paused && !c.G.Paused, "pause: Bo's unpause reaches the host and Cy although Ann paused and is gone (" + r.HG.Paused + ", " + c.G.Paused + ")");
        r.Until(() => a.S.Welcomed, 90); r.Step(3);
        Check(a.S.Welcomed && !a.G.Paused, "pause: Ann returns to an unpaused game (" + a.G.Paused + ")");
        r.Stop();
    }

    static void AllGone()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.Cut(a); r.Cut(b); r.Cut(c); r.Step(1);
        Check(r.H.Players.Count == 1 && r.H.OwnerOf("u-amiri") == Session.HostId && r.H.OwnerOf("u-linzi") == Session.HostId && r.H.OwnerOf("u-main") == Session.HostId, "all gone: the host has every character");
        r.Step(5);
        Check(!r.H.HandoffPending, "all gone: nothing is owed to nobody (" + r.H.SaveNotice + ")");
        bool back = r.Until(() => r.Players.All(p => p.S.Welcomed) && r.H.Players.Count == 4, 150); r.Step(5);
        Check(back && r.H.OwnerOf("u-amiri") == a.S.LocalId && r.H.OwnerOf("u-linzi") == b.S.LocalId && r.H.OwnerOf("u-main") == c.S.LocalId, "all gone: all three return and each gets their own character");
        r.Stop();
    }
}
