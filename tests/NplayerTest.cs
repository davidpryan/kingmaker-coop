// Co-op for up to four players (docs/design/N-PLAYER.md, phase P0). Game-free: a host and three joined players, each a
// real Session on a RecoverFakeGame over PartyHub (in memory).
//   seats      every person keeps their player id for the session: ids 1-3 for three players, the same id after a
//              cut and reconnect and after leaving and joining again, a new person gets an id nobody had; off: new ids
//   twins      a second live copy of one person gets its own id, and that id is never a new person's (sweep B5)
//   full       a fourth joined player is refused as full (four in all), and let in once someone has left
//   loads      the load-time limits keep one number per player: a slow player who left no longer stretches the waits
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class NplayerTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[nplayer] " + what); if (!ok) failed++; }

    sealed class P { public string Name; public RecoverFakeGame G; public Session S; public PartyHubEnd End; }

    sealed class Rig
    {
        public readonly RecoverFakeGame HG = new RecoverFakeGame("np-host");
        public readonly Session H;
        public readonly PartyHub Hub = new PartyHub();
        public readonly List<P> Players = new List<P>();
        public Rig()
        {
            HG.Digest["area"] = "Oleg";
            H = new Session(HG) { ReadySaveMinutes = 0 };
            H.StartHost(Hub, "Host", "hosting");
        }
        public P Join(string name)
        {
            var p = new P { Name = name, G = new RecoverFakeGame("np-" + name) };
            p.G.Digest["area"] = "Oleg";
            p.S = new Session(p.G) { PlayerKey = "key-" + name };
            Players.Add(p);
            Rejoin(p);
            return p;
        }
        public void Rejoin(P p)
        {
            P me = p;
            Func<ITransport> connect = () => { me.End = Hub.Connect(); return me.End; };
            p.S.Join(connect(), p.Name, "joining", connect, "mem:" + p.Name);
        }
        public IEnumerable<Session> All { get { return new[] { H }.Concat(Players.Select(p => p.S)); } }
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) foreach (Session s in All.ToList()) s.Update(0.05f); }
        public bool Until(Func<bool> done, double seconds) { for (double e = 0; e < seconds && !done(); e += 0.25) Step(0.25); return done(); }
        public void Stop() { foreach (Session s in All) s.Stop(); }
    }

    public static int Run()
    {
        failed = 0;
        bool was = FeatureSwitches.On(FeatureSwitches.Seats);
        try
        {
            FeatureSwitches.Set(FeatureSwitches.Seats, true);
            Seats();
            Full();
            Twins();
            FeatureSwitches.Set(FeatureSwitches.Seats, false);
            SeatsOff();
        }
        finally { FeatureSwitches.Set(FeatureSwitches.Seats, was); }
        Loads();
        Console.WriteLine(failed == 0 ? "NPLAYER ALL PASSED" : "NPLAYER " + failed + " FAILED");
        return failed;
    }

    static string Ids(Rig r) { return string.Join(",", r.Players.Select(p => p.Name + "=" + p.S.LocalId).ToArray()); }

    static void Seats()
    {
        var r = new Rig();
        P a = r.Join("Ann"), b = r.Join("Bo"), c = r.Join("Cy");
        r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(1);
        Check(new HashSet<int>(r.Players.Select(p => p.S.LocalId)).SetEquals(new[] { 1, 2, 3 }), "seats: three players get ids 1 to 3 (" + Ids(r) + ")");
        int bo = b.S.LocalId;
        r.H.Assign("u-linzi", bo);
        r.Step(1);

        // a cut link: Bo's copy reconnects by itself and is the same player
        b.End.Disconnect(0);
        r.Step(1);
        r.Until(() => b.S.Welcomed && r.H.Players.Any(p => p.Id == bo), 40); r.Step(2);
        Check(b.S.Welcomed && b.S.LocalId == bo, "seats: after a cut and its reconnect Bo has the same id (" + bo + " -> " + b.S.LocalId + ")");
        Check(r.H.OwnerOf("u-linzi") == bo, "seats: and their character is theirs again (owner " + r.H.OwnerOf("u-linzi") + ")");

        // leaving and joining again
        c.S.Stop(); r.Step(2);
        int cy = 0; foreach (PlayerInfo pl in r.H.Players) if (pl.Name == "Cy") cy = pl.Id;
        Check(cy == 0, "seats: Cy has left (" + string.Join(",", r.H.Players.Select(p => p.Name).ToArray()) + ")");
        r.Rejoin(c);
        r.Until(() => c.S.Welcomed, 20); r.Step(1);
        Check(c.S.LocalId != 0 && new HashSet<int>(r.Players.Select(p => p.S.LocalId)).SetEquals(new[] { 1, 2, 3 }), "seats: Cy joins again with their old id; the ids are still 1 to 3 (" + Ids(r) + ")");

        // a new person after someone left gets an id nobody had this session
        a.S.Stop(); r.Step(2);
        P d = r.Join("Dee");
        r.Until(() => d.S.Welcomed, 20); r.Step(1);
        Check(d.S.Welcomed && d.S.LocalId == 4, "seats: a new person gets an id nobody had this session, not Ann's (" + d.S.LocalId + ")");
        r.Stop();
    }

    /// <summary>Edge-case sweep B5: an id a second live copy of one person had is never given to a new person.</summary>
    static void Twins()
    {
        var r = new Rig();
        P a = r.Join("Ann");
        r.Until(() => a.S.Welcomed, 10); r.Step(1);
        var twin = new P { Name = "Ann", G = new RecoverFakeGame("np-Ann-twin") };
        twin.G.Digest["area"] = "Oleg";
        twin.S = new Session(twin.G) { PlayerKey = "key-Ann" };
        r.Players.Add(twin); r.Rejoin(twin);
        r.Until(() => twin.S.Welcomed, 10); r.Step(1);
        int twinId = twin.S.LocalId;
        Check(twin.S.Welcomed && a.S.Welcomed && twinId != a.S.LocalId && r.H.Players.Count == 3, "twins: a second live copy of Ann gets its own id (" + Ids(r) + ")");
        twin.S.Stop(); r.Players.Remove(twin); r.Step(2);
        P b = r.Join("Bo");
        r.Until(() => b.S.Welcomed, 10); r.Step(1);
        Check(b.S.Welcomed && b.S.LocalId != twinId && b.S.LocalId != a.S.LocalId, "twins: a new person after the second copy left does not get its id (" + twinId + "; Bo " + b.S.LocalId + ")");
        r.Stop();
    }

    static void Full()
    {
        var r = new Rig();
        P a = r.Join("Ann"); r.Join("Bo"); r.Join("Cy");
        r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(1);
        P d = r.Join("Dee");
        r.Step(3);
        Check(r.H.MaxPlayers == 3 && !d.S.Welcomed && r.H.Players.Count == 4, "full: four in all; a fourth joined player is refused (" + r.H.Players.Count + " players, Dee welcomed " + d.S.Welcomed + ", " + d.S.Status + ")");
        Check((d.S.Status + " " + d.S.LastProblem).Contains("full"), "full: and is told the session is full (" + d.S.Status + " / " + d.S.LastProblem + ")");
        Check((d.S.Status + " " + d.S.LastProblem).Contains("once someone has left"), "full: and what to do about it (" + d.S.LastProblem + ")");
        Check(r.H.Notices.Recent(r.H.Now).Any(l => l.Text.Contains("tried to join, but the session is full")), "full: the host's window says someone was turned away");
        a.S.Stop(); r.Step(2);
        d.S.Stop(); r.Rejoin(d);
        r.Until(() => d.S.Welcomed, 20);
        Check(d.S.Welcomed, "full: once someone left, the fourth person is let in (" + d.S.Status + ")");
        r.Stop();
    }

    static void SeatsOff()
    {
        var r = new Rig();
        P a = r.Join("Ann"); r.Join("Bo");
        r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(1);
        int before = a.S.LocalId;
        a.S.Stop(); r.Step(2);
        r.Rejoin(a);
        r.Until(() => a.S.Welcomed, 20);
        Check(a.S.Welcomed && a.S.LocalId != before, "seats off: a player who joins again gets a new id, as before (" + before + " -> " + a.S.LocalId + ")");
        r.Stop();
    }

    static void Loads()
    {
        var l = new Loadlimit();
        l.NotePeer(200, 1); l.NotePeer(90, 2); l.NotePeer(120, 2);
        Check(l.PeerLongest == 200, "loads: the slowest player's longest load counts (" + l.PeerLongest + ")");
        l.ForgetPeer(1);
        Check(l.PeerLongest == 120, "loads: once that player left, the others' longest counts (" + l.PeerLongest + ")");
        l.ForgetPeer();
        Check(l.PeerLongest == 0, "loads: a new session forgets them all");
    }
}
