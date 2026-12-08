// Edge cases with three or four players found by the 2026-12-08 sweeps (docs/risks/n-player-edge-cases.md), each a
// check that failed before its fix. Fake game only: not a run in the game.
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>A PartyHub whose bulk lanes can be made to look busy, per connection.</summary>
class NedgeLanesHub : PartyHub, ISendLanes
{
    public readonly Dictionary<int, long> Hold = new Dictionary<int, long>();
    public void SendBulk(int conn, byte[] p) { Send(conn, p); }
    public long BulkBytesWaiting(int conn) { long h; return Hold.TryGetValue(conn, out h) ? h : 0; }
}

static class NedgeTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[nedge] " + what); if (!ok) failed++; }

    sealed class P { public string Name; public RecoverFakeGame G; public Session S; public PartyHubEnd End; }

    sealed class Rig
    {
        public readonly RecoverFakeGame HG;
        public readonly Session H;
        public readonly PartyHub Hub;
        public readonly List<P> Players = new List<P>();
        public Rig(string tag, PartyHub hub = null, double readyMinutes = 0)
        {
            Hub = hub ?? new PartyHub();
            HG = new RecoverFakeGame("ne-" + tag + "-host");
            HG.Digest["area"] = "Oleg";
            H = new Session(HG) { ReadySaveMinutes = readyMinutes };
            H.StartHost(Hub, "Host", "hosting");
        }
        public P Join(string name, bool atMenu = false)
        {
            var p = new P { Name = name, G = new RecoverFakeGame("ne-" + name) };
            p.G.Digest["area"] = "Oleg";
            if (atMenu) { p.G.InGame = false; p.G.OnLoad = () => p.G.InGame = true; }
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
        Run("E1 stale pick-ups", () => StaleAreaPickups(12801));
        Run("A2 hold cap", HoldCapPerPlayer);
        Run("C1 save pacing", NonRecipientLaneDoesNotHoldSave);
        Run("B1 join save", JoinSaveOnlyToNewcomer);
        Run("B2 owed save", FallbackKeepsOwedSave);
        Console.WriteLine(failed == 0 ? "NEDGE PASSED" : "NEDGE " + failed + " FAILED");
        return failed;
    }

    static void Run(string what, Action a) { try { a(); } catch (Exception ex) { Check(false, what + ": no exception " + ex); } }

    static void Fast(double seconds, params Session[] s) { for (double t = 0; t < seconds; t += 0.25) { foreach (var x in s) x.Update(0.25f); TW.Nap(3); } }

    // E1: a copy in another area than the host picks things up there, then comes back to the host's area without a
    // save (the follow path). Those pick-ups must not be taken out of the host's area.
    static void StaleAreaPickups(int port)
    {
        var hg = new FakeGame("ne-e1-h"); var cg = new FakeGame("ne-e1-c");
        var host = new Session(hg); var c = new Session(cg);
        try
        {
            host.StartHost(port, "H"); c.Join("127.0.0.1", port, "C");
            Fast(8, host, c);
            Check(c.Welcomed, "E1: joined");
            hg.Chest["potion"] = 5; hg.ChestGold = 100;
            cg.AreaId = "OldArea";
            Fast(3, host, c);
            Check(c.AreaMismatch, "E1: the joined copy is in another area than the host");
            cg.Inv.Items["potion"] = cg.Inv.Items["potion"] + 2; cg.Inv.Gold += 50;   // looted there, on this copy only
            Fast(3, host, c);
            int loads = cg.Loads;
            cg.AreaId = "Oleg";   // follows the host by its own area change
            Fast(4, host, c);
            Check(cg.Loads == loads, "E1: no save was loaded on the way back (the follow path)");
            Check(hg.Chest["potion"] == 5 && hg.ChestGold == 100,
                "E1: what was picked up in another area is not taken from the host's area (host chest potion " + hg.Chest["potion"] + ", gold " + hg.ChestGold + ")");
        }
        finally { host.Stop(); c.Stop(); }
    }

    // A2: the cap on orders held while the host saves counts per player: Ann's full allowance leaves Cy's order held.
    static void HoldCapPerPlayer()
    {
        var r = new Rig("a2");
        try
        {
            P ann = r.Join("Ann"), bo = r.Join("Bo"), cy = r.Join("Cy");
            r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(2);
            r.H.Assign("u-amiri", ann.S.LocalId); r.H.Assign("u-main", cy.S.LocalId);
            r.Step(2);
            r.HG.InGame = false; r.HG.SaveInProgress = true;
            for (int i = 0; i < Session.HoldWhileSavingMax; i++)
                ann.S.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = i });
            r.Step(0.5);
            int dropped = r.H.HeldDropped;
            Check(r.H.HeldWhileSavingCount == Session.HoldWhileSavingMax, "A2: Ann's " + Session.HoldWhileSavingMax + " orders are held (" + r.H.HeldWhileSavingCount + ")");
            cy.S.OnLocalCommand("u-main", new CommandMsg { UnitId = "u-main", Kind = CommandKind.Move, HasPoint = true, X = 99 });
            r.Step(0.5);
            Check(r.H.HeldDropped == dropped, "A2: Cy's one order is held too, not refused (dropped " + (r.H.HeldDropped - dropped) + ")");
            ann.S.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = 500 });
            r.Step(0.5);
            Check(r.H.HeldDropped == dropped + 1, "A2: Ann's order past her own cap is still refused (dropped " + (r.H.HeldDropped - dropped) + ")");
            r.HG.SaveInProgress = false; r.HG.InGame = true;
            r.Step(1);
        }
        finally { r.Stop(); }
    }

    // C1: a newcomer's save is paced by its own recipients' lanes, not by another player's busy bulk lane.
    static void NonRecipientLaneDoesNotHoldSave()
    {
        var hub = new NedgeLanesHub();
        var r = new Rig("c1", hub, 10);
        try
        {
            P ann = r.Join("Ann"), bo = r.Join("Bo");
            r.Until(() => ann.S.Welcomed && bo.S.Welcomed, 10); r.Step(3);
            r.H.MakeReadySaveNow(); r.Until(() => r.H.ReadySaveAt >= 0, 10); r.Step(2);
            hub.Hold[bo.End.Conn] = 600 * 1024;   // Bo's bulk lane is busy (a state-check dump, Steam's own queue)
            P dee = r.Join("Dee", true);
            bool loaded = r.Until(() => dee.G.Loads > 0, 30);
            Check(loaded, "C1: with Bo's bulk lane at 600 KB, the newcomer Dee still gets her save (loads " + dee.G.Loads + ", notice '" + r.H.SaveNotice + "')");
            hub.Hold.Clear();
        }
        finally { r.Stop(); }
    }

    // B1: a player who comes back from another area gets a fresh save; the two who are in step do not load it.
    static void JoinSaveOnlyToNewcomer()
    {
        var r = new Rig("b1");
        try
        {
            P a = r.Join("Ann"), b = r.Join("Bo"), c = r.Join("Cy");
            r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(30);
            int la = a.G.Loads, lb = b.G.Loads, lc = c.G.Loads;
            c.S.Stop(); r.Step(2);
            c.G.AreaId = "Tavern"; c.G.Digest["area"] = "Tavern";
            r.Rejoin(c);
            bool got = r.Until(() => c.G.Loads > lc, 120); r.Step(10);
            Check(got, "B1: Cy (from another area) loads a save (" + c.G.Loads + ")");
            Check(a.G.Loads == la && b.G.Loads == lb, "B1: Ann and Bo, in step, do not load it (Ann " + la + "->" + a.G.Loads + ", Bo " + lb + "->" + b.G.Loads + ")");
        }
        finally { r.Stop(); }
    }

    // B2: a save for everyone is owed while the host cannot save; a player rejoins and gets the 10 s fallback save.
    // The save for everyone must still be owed, and go out once the host can save.
    static void FallbackKeepsOwedSave()
    {
        var r = new Rig("b2");
        try
        {
            P a = r.Join("Ann"), b = r.Join("Bo"), c = r.Join("Cy");
            r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(30);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(r.HG.SaveFolder, "Older.zks"), new byte[] { 1, 2, 3 });
            r.HG.CanSave = false;
            r.H.RequestHandoff("the party camped");
            r.Step(5);
            Check(r.H.HandoffPending, "B2: the camp save is due while the host cannot save");
            c.S.Stop(); r.Step(1);
            c.G.AreaId = "Tavern"; c.G.Digest["area"] = "Tavern";
            r.Rejoin(c);
            r.Until(() => c.G.Loads > 0, 30); r.Step(2);
            Check(c.G.Loads > 0, "B2: Cy gets the fallback save (" + c.G.Loads + ")");
            Check(r.H.HandoffPending, "B2: the camp save is still owed to Ann and Bo (" + r.H.SaveNotice + ")");
            r.HG.CanSave = true; r.Step(60);
            Check(a.G.Loads > 0 && b.G.Loads > 0, "B2: once the host can save, Ann and Bo get the camp save (Ann " + a.G.Loads + ", Bo " + b.G.Loads + ")");
        }
        finally { r.Stop(); }
    }
}
