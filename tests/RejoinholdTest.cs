// Switch "rejoinhold" (src/Rejoinhold.cs): a joined player whose connection drops for a moment holds (paused, orders and
// answers held), reconnects at once and picks up from the host's state with no load; the host pauses a fight for them.
// Game-free: a host and up to three joined players, each a real Session on a RecoverFakeGame, over PartyHub (in memory).
//   combat     Ann drops mid-fight: her copy pauses and refuses orders, the host pauses, she is back within a second or
//              two with Amiri, nothing loaded, the host unpauses; Bo and Cy stay in throughout
//   two        Ann and Bo drop together: the host's pause waits for both, not only the first back
//   expiry     the host cannot be reached: the hold ends after its time, the copy stays paused and plays alone on the
//              player's unpause, reconnecting goes on and gets Amiri back later; the host's pause ends at its own limit
//   unpause    the player unpauses during the hold: it ends at once (their choice)
//   story      a drop in a conversation or cutscene: no pause on either side, the answer is held, back with no load
//   loading    a drop while the joined copy is in a loading screen: paused when the load ends, back in, in the game
//   host stall the host's frames stop for 20 s: nobody drops; for 40 s: the players hold, and are back with no load
//              once the host's frames run again
//   silent     (review M7) Ann's link goes silent mid-fight (no disconnect seen anywhere, as over Steam): the host
//              pauses after a few seconds without dropping her; her word again ends it; silent for good, her copy
//              notices at 30 s, rejoins, and the host takes no second pause for the old connection at 45 s
//   rejoinfirst (review M7) Ann's copy notices the drop first and rejoins before the host notices (old connection
//              silent, she was loading): the host drops the old connection and waits for her in the fight
//   pausewish  (review L 668) a second drop after an unpause still pauses; a player's own pause during the wait stays
//   off        switch off: the old way (no hold, the host's fight runs on)
//   bot        the bot verbs answer
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class RejoinholdTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[rejoinhold] " + what); if (!ok) failed++; }

    sealed class P
    {
        public string Name; public RecoverFakeGame G; public Session S; public PartyHubEnd End; public QuietEnd Q; public bool Blocked; public QuietEnd Wire;
    }

    /// <summary>A joined end whose link can go silent (nothing either way, no disconnect seen; as a Steam link that dies)
    /// or half-open (only this side sees the disconnect).</summary>
    sealed class QuietEnd : ITransport
    {
        public readonly PartyHubEnd Inner; public bool Silent; public bool MuteSend;   // MuteSend: only what this side sends is lost (OneWay)
        public QuietEnd(PartyHubEnd inner) { Inner = inner; }
        public int ConnectionCount { get { return Inner.ConnectionCount; } }
        public void Poll() { }
        public bool TryDequeue(out NetEvent e)
        {
            while (Inner.TryDequeue(out e)) if (!Silent) return true;
            e = null; return false;
        }
        public void Send(int conn, byte[] p) { if (!Silent && !MuteSend) Inner.Send(conn, p); }
        public void Disconnect(int conn) { if (Silent) Inner.Up = false; else Inner.Disconnect(conn); }   // a dead link: the host hears nothing
        public void Dispose() { Disconnect(0); }
        /// <summary>Only this side sees the connection close; the host's side stays open and silent.</summary>
        public void HalfOpen() { Silent = true; Inner.Up = false; Silent = false; Inner.In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = 0 }); }
    }

    sealed class Rig
    {
        public readonly RecoverFakeGame HG = new RecoverFakeGame("rh-host");
        public readonly Session H;
        public readonly PartyHub Hub = new PartyHub();
        public readonly List<P> Players = new List<P>();
        public bool Fight;
        public bool HostFrozen;
        public Func<string, RecoverFakeGame> MakeGame;   // null: a plain RecoverFakeGame
        public Rig()
        {
            HG.Digest["area"] = "Oleg";
            H = new Session(HG) { ReadySaveMinutes = 0 };
            H.InCombat = () => Fight;
            H.StartHost(Hub, "Host", "hosting");
        }
        public P Join(string name) { return Join(name, "key-" + name); }
        public P Join(string name, string key)
        {
            var p = new P { Name = name, G = MakeGame != null ? MakeGame("rh-" + name) : new RecoverFakeGame("rh-" + name) };
            p.G.Digest["area"] = "Oleg";
            p.S = new Session(p.G) { PlayerKey = key };
            P me = p;
            Func<ITransport> connect = () =>
            {
                me.End = Hub.Connect();
                me.Q = new QuietEnd(me.End);
                if (me.Blocked) me.End.Disconnect(0);   // the host cannot be reached: the attempt fails at once
                me.Wire = me.Q;
                return me.Q;
            };
            p.S.Join(connect(), name, "joining", connect, "mem:" + name);
            Players.Add(p);
            return p;
        }
        public IEnumerable<Session> All { get { return (HostFrozen ? new Session[0] : new[] { H }).Concat(Players.Select(p => p.S)); } }
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) foreach (Session s in All.ToList()) s.Update(0.05f); }
        public bool Until(Func<bool> done, double seconds) { for (double e = 0; e < seconds && !done(); e += 0.05) Step(0.05); return done(); }
        public void Cut(P p) { p.End.Disconnect(0); }
        public void Stop() { foreach (Session s in new[] { H }.Concat(Players.Select(p => p.S))) s.Stop(); }
    }

    static CommandMsg Move(string unit) { return new CommandMsg { UnitId = unit, Kind = CommandKind.Move, HasPoint = true, X = 3 }; }
    static int Ran(RecoverFakeGame g, string unit) { return g.Executed.Count(c => c.UnitId == unit && c.Kind == CommandKind.Move); }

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
        bool was = FeatureSwitches.On(FeatureSwitches.RejoinHold);
        try
        {
            FeatureSwitches.Set(FeatureSwitches.RejoinHold, true);
            Rules(); Combat(); Two(); Expiry(); Unpause(); Story(); Loading(); HostStall(); OneWay(); Silent(); RejoinFirst(); PauseWish(); SharedName(); SharedNameBoth(); Block(); Off(); Bot(); WorldMap();
        }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.RejoinHold, was); }
        Console.WriteLine(failed == 0 ? "REJOINHOLD PASSED" : "REJOINHOLD " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        Check(Rejoinhold.TryAt(1) == 0.5 && Rejoinhold.TryAt(5) == 8 && Rejoinhold.TryAt(6) == 12 && Rejoinhold.TryAt(0) == 0.5, "rules: the quick tries are at 0.5, 1.5, 3, 5, 8 s, then every 4 s");
        Check(Rejoinhold.HoldWanted(true, false, true, true, 20) && !Rejoinhold.HoldWanted(true, true, true, true, 20) && !Rejoinhold.HoldWanted(true, false, false, true, 20)
            && !Rejoinhold.HoldWanted(false, false, true, true, 20) && !Rejoinhold.HoldWanted(true, false, true, false, 20) && !Rejoinhold.HoldWanted(true, false, true, true, 0),
            "rules: a hold only for a lost (not closed) connection of a joined copy that can reconnect, switch on");
        Check(Rejoinhold.PauseWanted(true, true, false, true, false, false) && !Rejoinhold.PauseWanted(true, false, false, true, false, false) && Rejoinhold.PauseWanted(true, false, true, true, false, false)
            && !Rejoinhold.PauseWanted(true, true, false, true, true, false) && !Rejoinhold.PauseWanted(true, true, false, true, false, true) && !Rejoinhold.PauseWanted(false, true, false, true, false, false),
            "rules: the host pauses in a fight (or out of one if asked), not when paused already, not in a scene, not with the switch off");
        Check(Rejoinhold.Names(new List<string> { "Ann", "Bo", "Cy" }) == "Ann, Bo and Cy" && Rejoinhold.PauseNotice(new List<string> { "Ann" }, 19.2).Contains("Ann lost the connection; waiting up to 20 s"), "rules: the lines name the players");
    }

    static void Combat()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.Fight = true; r.HG.Fighting = true; foreach (P p in r.Players) p.G.Fighting = true;
        r.Step(1);
        int loads = a.G.Loads, bLoads = b.G.Loads, saves = r.HG.SavesStarted;
        int hostRan = Ran(r.HG, "u-amiri");
        r.Cut(a);
        r.Step(0.2);
        Check(a.S.RejoinHolding && a.G.Paused, "combat: Ann's copy holds and is paused (" + a.S.RejoinHoldReport + ")");
        Check(!a.S.OnLocalCommand("u-amiri", Move("u-amiri")) && a.S.LastVerdict.StartsWith("held") && Ran(a.G, "u-amiri") == 0, "combat: Ann's order during the hold is held, not run on her copy (" + a.S.LastVerdict + ")");
        Check(r.HG.Paused && r.H.DropPauseActive && r.H.DropPausesTaken == 1, "combat: the host pauses the fight for her (" + r.H.LoadPauseNotice + ")");
        Check(r.H.LoadPauseNotice.Contains("Ann lost the connection"), "combat: the host's line names Ann (" + r.H.LoadPauseNotice + ")");
        r.Step(0.3);
        Check(b.G.Paused && c.G.Paused, "combat: Bo and Cy follow the host's pause");
        bool back = r.Until(() => a.S.Welcomed && !a.S.RejoinHolding && r.H.OwnerOf("u-amiri") == a.S.LocalId, 5);
        Check(back, "combat: Ann is back within the hold with Amiri (" + a.S.LeaveNotice + ")");
        Check(a.S.RejoinHoldsResumed == 1 && a.S.LeaveNotice.Contains("short drop"), "combat: her window says it was a short drop");
        r.Step(1);
        Check(!r.HG.Paused && !r.H.DropPauseActive && r.H.LoadPauseNotice.Contains("Ann is back; unpaused"), "combat: the host unpauses when she is back (" + r.H.LoadPauseNotice + ")");
        Check(!a.G.Paused && !b.G.Paused && !c.G.Paused, "combat: every copy runs again (Ann " + a.G.Paused + ", Bo " + b.G.Paused + ", Cy " + c.G.Paused + ")");
        r.Step(5);
        Check(a.G.Loads == loads && b.G.Loads == bLoads && r.HG.SavesStarted == saves && a.S.SoloBackupsMade == 0, "combat: nothing was saved or loaded for the drop (Ann loads " + (a.G.Loads - loads) + ", host saves " + (r.HG.SavesStarted - saves) + ")");
        Check(b.S.Welcomed && c.S.Welcomed && r.H.Players.Count == 4, "combat: Bo and Cy stayed in");
        Check(a.S.OnLocalCommand("u-amiri", Move("u-amiri")), "combat: Ann orders Amiri again");
        r.Step(1);
        Check(Ran(r.HG, "u-amiri") == hostRan + 1 && Ran(b.G, "u-amiri") >= 1, "combat: the order runs on the host once and reaches Bo");
        r.Stop();
    }

    static void Two()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.Fight = true;
        a.Blocked = true;
        r.Cut(a); r.Cut(b);
        r.Step(0.3);
        Check(r.H.DropPauseActive && r.H.DropPausesTaken == 1 && r.H.DropPauseWaitingFor.Count == 2, "two: one pause for both (" + string.Join(",", r.H.DropPauseWaitingFor.ToArray()) + ")");
        bool bBack = r.Until(() => b.S.Welcomed, 5);
        r.Step(0.5);
        Check(bBack && r.HG.Paused && r.H.DropPauseActive && r.H.DropPauseWaitingFor.SequenceEqual(new[] { "Ann" }), "two: Bo back, the host still waits for Ann (" + r.H.LoadPauseNotice + ")");
        a.Blocked = false;
        bool aBack = r.Until(() => a.S.Welcomed, 10);
        r.Step(1);
        Check(aBack && !r.HG.Paused && !r.H.DropPauseActive && r.H.OwnerOf("u-amiri") == a.S.LocalId && r.H.OwnerOf("u-linzi") == b.S.LocalId, "two: both back with their own characters, unpaused (" + r.H.LoadPauseNotice + ")");
        Check(!a.S.RejoinHolding && !b.S.RejoinHolding && a.S.RejoinHoldsResumed == 1 && b.S.RejoinHoldsResumed == 1, "two: each held on its own and came back within it");
        r.Stop();
    }

    static void Expiry()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.Fight = true;
        int loads = a.G.Loads;
        a.Blocked = true;
        r.Cut(a);
        r.Step(5);
        Check(a.S.RejoinHolding && a.G.Paused && a.S.RejoinAttempts >= 3, "expiry: Ann holds and tries quickly (" + a.S.RejoinAttempts + " attempts in 5 s)");
        r.Step(16);
        Check(!a.S.RejoinHolding && a.S.Rejoining && a.G.Paused && a.S.LeaveNotice.Contains("taking longer") && a.S.LeaveNotice.Contains("stays paused"), "expiry: after 20 s the hold ends, still paused, reconnecting goes on (" + a.S.LeaveNotice + ")");
        Check(!r.HG.Paused && !r.H.DropPauseActive && r.H.LoadPauseNotice.Contains("did not reconnect within 20 s"), "expiry: the host's pause ended at its limit (" + r.H.LoadPauseNotice + ")");
        Check(a.S.OnLocalCommand("u-amiri", Move("u-amiri")), "expiry: Ann's orders run on her copy now (she plays alone)");
        a.G.Paused = false;
        r.Step(25);
        a.Blocked = false;
        bool back = r.Until(() => a.S.Welcomed && r.H.OwnerOf("u-amiri") == a.S.LocalId, 15);
        Check(back && a.S.RejoinHoldsResumed == 0, "expiry: she is back later at the usual pace and gets Amiri (" + a.S.LeaveNotice + ")");
        Check(a.G.Loads == loads, "expiry: same area, no save loaded on the way back (" + (a.G.Loads - loads) + ")");
        r.Stop();
    }

    /// <summary>Full suite 2026-12-09 (save-rescue, solo-backup): the bot's "solo-gap" makes the next lost host unreachable for a while, so the
    /// hold runs out as after a real crash and the copy plays alone; it is used once.</summary>
    static void Block()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        a.S.RejoinBlockSeconds = 30;
        r.Cut(a);
        r.Step(5);
        Check(a.S.RejoinHolding && a.S.RejoinAttempts == 0 && !a.S.Welcomed, "block: Ann holds but tries no reconnect while the host counts as unreachable (" + a.S.RejoinAttempts + " attempts)");
        r.Step(17);
        Check(!a.S.RejoinHolding && !a.S.Welcomed && a.S.Rejoining, "block: the hold runs out after 20 s, as after a host crash; reconnecting goes on (" + a.S.LeaveNotice + ")");
        bool back = r.Until(() => a.S.Welcomed && r.H.OwnerOf("u-amiri") == a.S.LocalId, 20);
        Check(back && a.S.RejoinHoldsResumed == 0, "block: after the gap she reconnects by herself and has Amiri (" + a.S.LeaveNotice + ")");
        Check(a.S.RejoinBlockSeconds == 0, "block: the gap is used once");
        r.Step(2);
        r.Cut(a);
        r.Step(0.2);
        bool held = a.S.RejoinHolding;
        bool quick = r.Until(() => a.S.Welcomed && !a.S.RejoinHolding, 4);
        Check(held && quick && a.S.RejoinHoldsResumed == 1, "block: the next drop holds and reconnects at once again (the hold's quick tries; held " + held + ", back " + quick + ", resumed " + a.S.RejoinHoldsResumed + ")");
        r.Stop();
    }

    static void Unpause()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        a.Blocked = true;
        r.Cut(a);
        r.Step(0.5);
        Check(a.S.RejoinHolding && a.G.Paused && !r.HG.Paused, "unpause: out of a fight Ann holds, the host plays on");
        a.G.Paused = false;
        r.Step(0.2);
        Check(!a.S.RejoinHolding && a.S.LeaveNotice.Contains("you unpaused"), "unpause: her unpause ends the hold (" + a.S.LeaveNotice + ")");
        Check(a.S.OnLocalCommand("u-amiri", Move("u-amiri")), "unpause: and her orders run again");
        r.Stop();
    }

    /// <summary>
    /// PC rerun 2026-12-14 n-drop-map (table of 3): C2's link blipped on the world map and its hold ended after 0.0 s with
    /// "you unpaused": the game takes no pause over the world map ([IL] Game.DoStartMode starts Pause only over Default), so
    /// IsPaused read false right after the hold set it. A pause the game never showed is not the player's unpause: the hold
    /// goes on without it and Bo is back within it, loading nothing. A pause the game showed and lost still ends it (Unpause).
    /// </summary>
    static void WorldMap()
    {
        var r = new Rig { MakeGame = n => new MapPauseGame(n) { Refuse = true } };
        P a = r.Join("Ann"), b = r.Join("Bo"), c = r.Join("Cy");
        r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(2);
        r.H.Assign("u-amiri", a.S.LocalId); r.H.Assign("u-linzi", b.S.LocalId); r.H.Assign("u-main", c.S.LocalId);
        r.Step(2);
        int loads = b.G.Loads;
        b.S.RejoinHoldMark();
        b.Blocked = true;   // the first tries fail: the hold lasts a few seconds
        r.Cut(b);
        r.Step(0.3);
        Check(b.S.RejoinHolding && !b.G.Paused, "world map: Bo's copy holds although the game takes no pause (" + b.S.RejoinHoldReport + ")");
        r.Step(1.5);
        Check(b.S.RejoinHolding && !b.S.LeaveNotice.Contains("you unpaused"), "world map: the refused pause does not end the hold as an unpause (" + b.S.LeaveNotice + ")");
        Check(b.G.Logs.Any(l => l == Rejoinhold.RefusedLine), "world map: it says once that the game would not pause");
        Check(!b.S.OnLocalCommand("u-linzi", Move("u-linzi")) && Ran(b.G, "u-linzi") == 0, "world map: Bo's orders are still held (" + b.S.LastVerdict + ")");
        b.Blocked = false;
        bool back = r.Until(() => b.S.Welcomed && !b.S.RejoinHolding && r.H.OwnerOf("u-linzi") == b.S.LocalId, 15);
        Check(back && b.S.RejoinHoldsResumedSinceMark == 1, "world map: Bo is back within the hold (" + b.S.LeaveNotice + ")");
        r.Step(5);
        Check(b.G.Loads == loads, "world map: Bo loaded nothing (" + (b.G.Loads - loads) + ")");
        Check(Rejoinhold.WhyNotPaused(true, 0) == Rejoinhold.PauseGone.Unpaused && Rejoinhold.WhyNotPaused(false, 0.2) == Rejoinhold.PauseGone.Wait
            && Rejoinhold.WhyNotPaused(false, 1.5) == Rejoinhold.PauseGone.Refused, "rules: shown then gone = unpaused; never shown = wait, then refused");
        r.Stop();
    }

    static void Story()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.Fight = true;
        r.HG.StoryBusy = true; a.G.StoryBusy = true;
        int loads = a.G.Loads;
        a.Blocked = true;
        r.Cut(a);
        r.Step(0.5);
        Check(a.S.RejoinHolding && !a.G.Paused && a.S.LeaveNotice.Contains("scene goes on"), "story: in a scene Ann holds without a pause (" + a.S.LeaveNotice + ")");
        Check(a.S.HoldRefusesAnswer(), "story: her conversation answer is held");
        Check(!r.HG.Paused && !r.H.DropPauseActive, "story: the host does not pause a scene");
        a.G.StoryBusy = false;
        r.Step(0.2);
        Check(a.G.Paused && a.S.RejoinHolding, "story: the scene over, her copy pauses for the rest of the hold");
        r.HG.StoryBusy = false;
        r.Step(0.2);
        Check(r.HG.Paused && r.H.DropPauseActive, "story: the host's scene over, mid-fight, the host pauses for her");
        a.Blocked = false;
        bool back = r.Until(() => a.S.Welcomed && !a.S.RejoinHolding, 10);
        r.Step(1);
        Check(back && !a.S.HoldRefusesAnswer() && a.G.Loads == loads && !r.HG.Paused, "story: back with no load, answers go to the host again, unpaused");
        r.Stop();
    }

    static void Loading()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        a.Blocked = true;
        a.G.InGame = false;   // a loading screen
        r.Cut(a);
        r.Step(0.5);
        Check(a.S.RejoinHolding && !a.G.Paused, "loading: Ann holds in her loading screen (nothing to pause yet)");
        a.G.InGame = true;
        r.Step(0.2);
        Check(a.G.Paused && a.S.RejoinHolding, "loading: the load ends inside the hold: paused");
        a.Blocked = false;
        bool back = r.Until(() => a.S.Welcomed && !a.S.RejoinHolding, 10);
        r.Step(3);
        Check(back && a.G.InGame && !a.G.Paused && r.H.OwnerOf("u-amiri") == a.S.LocalId, "loading: back in the game with Amiri, unpaused (" + a.S.LeaveNotice + ")");
        r.Stop();
    }

    static void HostStall()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        int loads = a.G.Loads, bLoads = b.G.Loads;
        r.HostFrozen = true; r.Step(20); r.HostFrozen = false;
        r.H.Update(1f);   // the stalled frame: Main caps it at 1 s
        r.Step(3);
        Check(r.Players.All(p => p.S.Welcomed && p.S.RejoinHoldsTaken == 0) && r.H.Players.Count == 4, "host stall 20 s: nobody drops, nobody holds (" + a.S.LeaveNotice + ")");
        int before = Ran(r.HG, "u-amiri");
        a.S.OnLocalCommand("u-amiri", Move("u-amiri")); r.Step(1);
        Check(Ran(r.HG, "u-amiri") == before + 1, "host stall 20 s: Ann's next order runs on the host");
        r.HostFrozen = true; r.Step(36);
        Check(a.S.RejoinHolding && b.S.RejoinHolding && a.G.Paused, "host stall 36 s: the players count the host as lost and hold (" + a.S.LeaveNotice + ")");
        r.HostFrozen = false;
        r.H.Update(1f);
        bool back = r.Until(() => r.Players.All(p => p.S.Welcomed && !p.S.RejoinHolding), 15);
        r.Step(3);
        Check(back && r.Players.All(p => p.S.RejoinHoldsResumed == 1), "host stall: once the host's frames run again everyone is back within the hold (" + string.Join(" | ", r.Players.Select(p => p.S.RejoinHoldReport).ToArray()) + ")");
        Check(a.G.Loads == loads && b.G.Loads == bLoads && r.H.OwnerOf("u-amiri") == a.S.LocalId && r.H.OwnerOf("u-linzi") == b.S.LocalId, "host stall: no loads, everyone keeps their characters");
        Check(r.H.Players.Count == 4, "host stall: the host lists exactly three players (" + r.H.Players.Count + ")");
        Check(r.Players.All(p => p.S.OneWayDrops == 0), "host stall: not taken for a one-way link");
        r.Stop();
    }

    /// <summary>PC run 2026-12-07 (Old Sycamore): the host's messages arrive, nothing this copy sends reaches the host.</summary>
    static void OneWay()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        int loads = a.G.Loads;
        // A long loading screen first: the copy sends nothing in it and must not take that for a one-way link.
        a.G.InGame = false; r.Step(40); a.G.InGame = true; r.Step(5);
        Check(a.S.OneWayDrops == 0 && a.S.Welcomed, "one-way: a 40 s loading screen is not a one-way link (" + a.S.OneWayDrops + ")");
        a.Wire.MuteSend = true;
        r.Step(12);
        Check(a.S.Welcomed && a.S.OneWayDrops == 0 && r.H.Players.Count == 4, "one-way: 12 s with no echo is not enough yet");
        bool dropped = r.Until(() => a.S.OneWayDrops == 1, 15);
        Check(dropped, "one-way: Ann's copy finds the one-way link within about 20 s (the host would have waited 45 s and more)");
        bool back = r.Until(() => a.S.Welcomed && !a.S.RejoinHolding && r.H.OwnerOf("u-amiri") == a.S.LocalId, 10);
        r.Step(2);
        Check(back && a.S.RejoinHoldsResumed == 1 && a.G.Loads == loads, "one-way: she reconnects on a new link within the hold, with Amiri, no load (" + a.S.LeaveNotice + ")");
        Check(r.H.Players.Count == 4 && b.S.OneWayDrops == 0 && c.S.OneWayDrops == 0, "one-way: the host lists three players; Bo and Cy were not touched");
        int before = Ran(r.HG, "u-amiri");
        a.S.OnLocalCommand("u-amiri", Move("u-amiri")); r.Step(1);
        Check(Ran(r.HG, "u-amiri") == before + 1, "one-way: her order reaches the host again");
        r.Stop();
    }

    static void Silent()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.Fight = true; r.HG.Fighting = true;
        r.Step(1);
        a.Q.Silent = true;
        r.Step(3);
        Check(!r.HG.Paused && !r.H.DropPauseActive, "silent: 3 s of silence is not a drop yet");
        bool paused = r.Until(() => r.H.DropPauseActive, 8);
        Check(paused && r.HG.Paused && r.H.DropPauseWaitingFor.SequenceEqual(new[] { "Ann" }) && r.H.Players.Count == 4, "silent: a few seconds of silence in a fight: the host pauses for Ann without dropping her (" + r.H.LoadPauseNotice + ")");
        a.Q.Silent = false;
        bool spoke = r.Until(() => !r.H.DropPauseActive, 5);
        Check(spoke && !r.HG.Paused && r.H.LoadPauseNotice.Contains("Ann is back") && a.S.Welcomed && r.H.OwnerOf("u-amiri") == a.S.LocalId, "silent: her word again ends the wait, unpaused, nothing dropped (" + r.H.LoadPauseNotice + ")");

        int loads = a.G.Loads;
        int pauses = r.H.DropPausesTaken;
        a.Q.Silent = true;
        r.Step(8);
        Check(r.H.DropPauseActive && r.HG.Paused && r.H.DropPausesTaken == pauses + 1 && r.H.Players.Count == 4, "silent for good: paused again for Ann, still listed");
        r.Step(20);
        Check(!r.H.DropPauseActive && !r.HG.Paused, "silent for good: the host's wait ends at its limit (" + r.H.LoadPauseNotice + ")");
        bool held = r.Until(() => a.S.RejoinHolding || a.S.Welcomed && a.S.RejoinHoldsTaken > 0, 10);
        Check(held, "silent for good: her copy counts the host as lost at 30 s and holds (" + a.S.LeaveNotice + ")");
        bool back = r.Until(() => a.S.Welcomed && !a.S.RejoinHolding && r.H.OwnerOf("u-amiri") == a.S.LocalId, 10);
        r.Step(1);
        Check(back && r.H.Players.Count == 4 && a.G.Loads == loads, "silent for good: she rejoins, the old connection is replaced, Amiri is hers, no load (" + r.H.Players.Count + " players)");
        r.Step(25);
        Check(r.H.DropPausesTaken == pauses + 1 && !r.HG.Paused && r.H.Players.Count == 4 && b.S.Welcomed && c.S.Welcomed, "silent for good: no second pause later for the old connection; Bo and Cy stayed in (pauses " + (r.H.DropPausesTaken - pauses) + ")");
        r.Stop();
    }

    // Second review pass (2026-12-08), L3 of #668: two players without a key share the name "Ann" (#390). When one drops
    // in a fight, the other one still in must not count as her being back: the wait is kept by player id and ends only
    // when her copy reconnects naming its old id.
    /// <summary>Third review pass M10 (seats + rejoinhold): two key-less "Ann"s both drop in a fight; the second one
    /// reconnects first. With seats it got the first Ann's seat (by the shared name) and so ended her wait: the fight
    /// went on without her. Now a shared name is not seated by name: the copy gets back the id it names.</summary>
    static void SharedNameBoth()
    {
        bool seats = FeatureSwitches.On(FeatureSwitches.Seats);
        FeatureSwitches.Set(FeatureSwitches.Seats, true);
        var r = new Rig();
        try
        {
            P a = r.Join("Ann", ""), a2 = r.Join("Ann", ""), b = r.Join("Bo");
            r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(2);
            int aId = a.S.LocalId, a2Id = a2.S.LocalId;
            r.H.Assign("u-amiri", aId); r.H.Assign("u-linzi", a2Id); r.H.Assign("u-main", b.S.LocalId);
            r.Step(2);
            r.Fight = true; r.HG.Fighting = true;
            r.Step(1);
            a.Blocked = true; a2.Blocked = true;
            r.Cut(a); r.Cut(a2);
            r.Step(3);
            Check(r.H.DropPauseActive && r.H.DropPauseWaitingFor.Count == 2, "both Anns: the host waits for two (" + r.H.LoadPauseNotice + ")");
            a2.Blocked = false;
            r.Until(() => a2.S.Welcomed && r.H.Players.Count == 3, 15);
            r.Step(1);
            Check(a2.S.Welcomed && a2.S.LocalId != aId, "both Anns: the second Ann does not get the first one's id (" + a2.S.LocalId + ", first " + aId + ")");
            Check(r.H.DropPauseActive && r.HG.Paused, "both Anns: the first Ann's wait goes on (" + r.H.LoadPauseNotice + ")");
            a.Blocked = false;
            bool back = r.Until(() => !r.H.DropPauseActive, 20);
            Check(back && a.S.Welcomed && r.H.Players.Count == 4, "both Anns: her reconnect ends the wait");
        }
        finally { r.Stop(); FeatureSwitches.Set(FeatureSwitches.Seats, seats); }
    }

    static void SharedName()
    {
        var r = new Rig();
        P a = r.Join("Ann", ""), a2 = r.Join("Ann", ""), b = r.Join("Bo");
        r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(2);
        r.H.Assign("u-amiri", a.S.LocalId); r.H.Assign("u-linzi", a2.S.LocalId); r.H.Assign("u-main", b.S.LocalId);
        r.Step(2);
        r.Fight = true; r.HG.Fighting = true;
        r.Step(1);
        a.Blocked = true;
        r.Cut(a);
        r.Step(3);
        Check(r.H.DropPauseActive && r.HG.Paused && r.H.DropPauseWaitingFor.Count == 1, "shared name: one Ann drops in a fight: the host pauses, though another Ann is still in (" + r.H.LoadPauseNotice + ")");
        r.Step(3);
        Check(r.H.DropPauseActive && r.HG.Paused, "shared name: the other Ann does not end the wait");
        a.Blocked = false;
        bool back = r.Until(() => !r.H.DropPauseActive, 15);
        Check(back && !r.HG.Paused && a.S.Welcomed && a2.S.Welcomed && r.H.Players.Count == 4, "shared name: her copy's reconnect (naming its old id) ends the wait (" + r.H.LoadPauseNotice + ")");
        r.Stop();
    }

    static void RejoinFirst()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.Fight = true; r.HG.Fighting = true;
        a.G.InGame = false;   // a loading screen: the host makes no silence wait for a loading player
        r.Step(1);
        a.Blocked = true;
        a.Q.HalfOpen();   // only her side sees the drop
        r.Step(7);
        Check(r.H.Players.Count == 4 && !r.H.DropPauseActive, "rejoinfirst: the host has not noticed the drop (" + r.H.Players.Count + " players)");
        a.Blocked = false;
        bool rejoined = r.Until(() => a.S.Welcomed, 10);
        r.Step(0.1);
        Check(rejoined && r.H.Players.Count == 4, "rejoinfirst: her rejoin replaces the old connection (" + r.H.Players.Count + " players)");
        Check(r.H.DropPauseActive && r.HG.Paused && r.H.DropPauseWaitingFor.SequenceEqual(new[] { "Ann" }), "rejoinfirst: the old connection had gone silent: the fight waits for her (" + r.H.LoadPauseNotice + ")");
        a.G.InGame = true;
        bool done = r.Until(() => !r.H.DropPauseActive, 20);
        r.Step(1);
        Check(done && !r.HG.Paused && r.H.OwnerOf("u-amiri") == a.S.LocalId && b.S.Welcomed && c.S.Welcomed, "rejoinfirst: unpaused once she is in, with Amiri (" + r.H.LoadPauseNotice + ")");
        r.Stop();
    }

    static void PauseWish()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.Fight = true;
        a.Blocked = true;
        r.Cut(a);
        r.Step(0.3);
        Check(r.H.DropPauseActive, "pausewish: paused for Ann");
        r.HG.Paused = false;   // the host's player plays on
        r.Step(0.3);
        Check(!r.H.DropPauseActive && !r.HG.Paused, "pausewish: the unpause stands");
        b.Blocked = true;
        r.Cut(b);
        r.Step(0.3);
        Check(r.H.DropPauseActive && r.HG.Paused && r.H.DropPausesTaken == 2, "pausewish: Bo's drop after that unpause still pauses (" + r.H.DropPausesTaken + ")");
        // Cy pauses on purpose during the wait (his Pause(true) reaches the host while the game is paused for Bo).
        c.End.Send(0, Protocol.Encode(new Message { Type = MsgType.Pause, Paused = true }));
        r.Step(0.3);
        Check(!r.H.DropPauseActive && r.HG.Paused && r.H.LoadPauseNotice.Contains("Cy paused"), "pausewish: Cy's own pause takes the pause over (" + r.H.LoadPauseNotice + ")");
        b.Blocked = false;
        bool back = r.Until(() => b.S.Welcomed, 10);
        r.Step(1);
        Check(back && r.HG.Paused, "pausewish: Bo back, the game stays paused for Cy");
        r.Stop();
    }

    static void Off()
    {
        FeatureSwitches.Set(FeatureSwitches.RejoinHold, false);
        try
        {
            P a, b, c; Rig r = Three(out a, out b, out c);
            r.Fight = true;
            r.Cut(a);
            r.Step(0.5);
            Check(!a.S.RejoinHolding && !a.G.Paused && !r.HG.Paused && a.S.OnLocalCommand("u-amiri", Move("u-amiri")), "off: no hold, no pause, Ann plays alone at once");
            bool back = r.Until(() => a.S.Welcomed, 15);
            Check(back, "off: she reconnects at the usual pace");
            r.Stop();
        }
        finally { FeatureSwitches.Set(FeatureSwitches.RejoinHold, true); }
    }

    static void Bot()
    {
        P a, b, c; Rig r = Three(out a, out b, out c);
        r.Fight = true;
        Check(TestBot.PhaseAction(new[] { "rejoinhold-mark" }, a.S).StartsWith("ok") && TestBot.PhaseAction(new[] { "rejoinhold-mark" }, r.H).StartsWith("ok"), "bot: rejoinhold-mark");
        Check(TestBot.PhaseAction("rejoinhold-expect resumed".Split(' '), a.S).StartsWith("fail") && TestBot.PhaseAction("rejoinhold-expect noholds".Split(' '), a.S).StartsWith("ok"), "bot: nothing yet");
        r.Cut(a);
        r.Step(0.2);
        Check(TestBot.PhaseAction("rejoinhold-expect holding".Split(' '), a.S).StartsWith("ok"), "bot: holding");
        r.Until(() => a.S.Welcomed, 5); r.Step(1);
        Check(TestBot.PhaseAction("rejoinhold-expect resumed".Split(' '), a.S).StartsWith("ok") && TestBot.PhaseAction("rejoinhold-expect noload".Split(' '), a.S).StartsWith("ok"), "bot: resumed, no load");
        Check(TestBot.PhaseAction("rejoinhold-expect pauses 1".Split(' '), r.H).StartsWith("ok") && TestBot.PhaseAction("rejoinhold-expect pauses 2".Split(' '), r.H).StartsWith("fail"), "bot: the host's pauses");
        double stalled = 0; r.H.StallForTest = s => stalled = s;
        Check(TestBot.PhaseAction("stall 12".Split(' '), r.H).StartsWith("ok") && stalled == 12 && TestBot.PhaseAction("stall 500".Split(' '), r.H).StartsWith("fail"), "bot: stall");
        Check(TestBot.PhaseAction("rejoinhold-expect bogus".Split(' '), a.S).StartsWith("fail") && TestBot.PhaseAction(new[] { "rejoinhold" }, a.S).StartsWith("ok: switch on"), "bot: unknown words fail, the report answers");
        r.Stop();
    }
}

/// <summary>Runs a suite with the switch "rejoinhold" off and puts it back afterwards: for suites written before the hold,
/// which look at the gap a hold now usually closes (the host holding a dropped player's characters, solo play, the
/// rescue and solo-backup saves); that path still runs when a hold runs out or the switch is off.</summary>
static class NoHold
{
    public static int Around(Func<int> run)
    {
        bool was = FeatureSwitches.On(FeatureSwitches.RejoinHold);
        FeatureSwitches.Set(FeatureSwitches.RejoinHold, false);
        try { return run(); }
        finally { FeatureSwitches.Set(FeatureSwitches.RejoinHold, was); }
    }
}

/// <summary>A joined copy's end of the link whose sends can be lost while what the host sends still arrives.</summary>
sealed class OneWayEnd : ITransport
{
    readonly PartyHubEnd _end;
    public bool MuteSend;
    public OneWayEnd(PartyHubEnd end) { _end = end; }
    public int ConnectionCount { get { return _end.ConnectionCount; } }
    public void Poll() { _end.Poll(); }
    public bool TryDequeue(out NetEvent e) { return _end.TryDequeue(out e); }
    public void Send(int conn, byte[] p) { if (!MuteSend) _end.Send(conn, p); }
    public void Disconnect(int conn) { _end.Disconnect(conn); }
    public void Dispose() { _end.Dispose(); }
}

/// <summary>A fake whose game refuses the pause, as the game does on the world map ([IL] Game.DoStartMode: Pause only over Default).</summary>
class MapPauseGame : RecoverFakeGame, IGame {
    public MapPauseGame(string n) : base(n) { }
    public bool Refuse;
    public new bool Paused { get { return base.Paused; } set { if (value && Refuse) return; base.Paused = value; } }
}
