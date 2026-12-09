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
        readonly Func<string, RecoverFakeGame> _make;
        public Rig(string tag, PartyHub hub = null, double readyMinutes = 0, Func<string, RecoverFakeGame> make = null)
        {
            Hub = hub ?? new PartyHub();
            _make = make ?? (n => new RecoverFakeGame(n));
            HG = _make("ne-" + tag + "-host");
            HG.Digest["area"] = "Oleg";
            H = new Session(HG) { ReadySaveMinutes = readyMinutes };
            H.StartHost(Hub, "Host", "hosting");
        }
        public P Join(string name, bool atMenu = false)
        {
            var p = new P { Name = name, G = _make("ne-" + name) };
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
        public readonly HashSet<Session> Frozen = new HashSet<Session>();   // a copy in one long loading screen: no frames
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) foreach (Session s in All.ToList()) if (!Frozen.Contains(s)) s.Update(0.05f); }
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
        Run("C4 newcomer and a loader", NewcomerNotHeldByOtherLoader);
        Run("C3 travel and a loader", TravelWhileOneLoads);
        Run("F7 travel lines per player", TravelLinesReachLateJoiner);
        Run("C6 bot menu-hold", MenuHoldKeepsCopyOut);
        Run("A7 same item", TwoTakeTheLastItem);
        Run("E2 two buyers", TwoBuyersAtOnce);
        Run("B1 resync while saving", ResyncWhileJoinSaveIsWritten);
        Run("C2 slow recipient, savedelta off", () => SlowRecipientDoesNotPaceOthers(false));
        Run("C2 slow recipient, savedelta on", () => SlowRecipientDoesNotPaceOthers(true));
        Run("C5 own load limit", OwnLoadLimit);
        Run("B8 newcomer mid-transfer", () => NewcomerNotInRunningSave(false));
        Run("B8 recipients drop", () => NewcomerNotInRunningSave(true));
        Run("C6 one slow loader of three", LoadPauseFloorWithOthersInGame);
        Run("C6 newcomer at the menu", MenuNewcomerDoesNotPause);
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

    // B8: a save to everyone is half sent when Dee connects. She is not one of its recipients: no SaveChunk or SaveEnd
    // of it reaches her (only pieces after her own SaveBegin). With <paramref name="othersDrop"/>, Ann and Bo leave
    // mid-transfer; the rest of their save must not stream to Dee instead.
    static void NewcomerNotInRunningSave(bool othersDrop)
    {
        var hub = new NedgeLanesHub();
        var r = new Rig(othersDrop ? "b8d" : "b8", hub);
        try
        {
            P ann = r.Join("Ann"), bo = r.Join("Bo");
            r.Until(() => ann.S.Welcomed && bo.S.Welcomed, 10); r.Step(30);
            var big = new byte[1536 * 1024]; new Random(8).NextBytes(big);
            string path = System.IO.Path.Combine(r.HG.SaveFolder, "Big.zks");
            System.IO.File.WriteAllBytes(path, big);
            System.IO.File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(5));
            hub.Hold[ann.End.Conn] = 300 * 1024;   // Ann's lane is busy: the save stops after its first pieces
            r.H.SendLatestSave(); r.Step(2);
            Check(ann.End.Got(MsgType.SaveBegin) > 0 && ann.End.Got(MsgType.SaveEnd) == 0, "B8: the save to Ann and Bo is under way (begin " + ann.End.Got(MsgType.SaveBegin) + ", chunks " + ann.End.Got(MsgType.SaveChunk) + ", end " + ann.End.Got(MsgType.SaveEnd) + "; " + r.H.SaveNotice + ")");
            P dee = r.Join("Dee", true);
            r.Until(() => dee.S.Welcomed, 10); r.Step(1);
            if (othersDrop) { ann.S.Stop(); bo.S.Stop(); }
            hub.Hold.Clear();
            r.Step(20);
            List<byte> got = dee.End.Received;
            int begin = got.IndexOf((byte)MsgType.SaveBegin);
            int stray = (begin < 0 ? got : got.Take(begin)).Count(b => b == (byte)MsgType.SaveChunk || b == (byte)MsgType.SaveEnd);
            Check(stray == 0, "B8: Dee gets no piece of the save that began before she came (" + stray + " pieces before her own SaveBegin" + (othersDrop ? ", Ann and Bo gone" : "") + ")");
            if (!othersDrop) Check(ann.End.Got(MsgType.SaveEnd) > 0 && bo.End.Got(MsgType.SaveEnd) > 0, "B8: Ann and Bo still get the whole save");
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

    // C4: Bo sits in a long loading screen of a save; Dee joins from the main menu with no ready save. Dee's save is for
    // her alone, so it does not wait for Bo's load.
    static void NewcomerNotHeldByOtherLoader()
    {
        var r = new Rig("c4");
        try
        {
            P a = r.Join("Ann"), b = r.Join("Bo");
            r.Until(() => a.S.Welcomed && b.S.Welcomed, 10); r.Step(25);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(r.HG.SaveFolder, "First.zks"), new byte[] { 1, 2, 3, 4 });
            b.G.OnLoad = () => r.Frozen.Add(b.S);
            r.H.SendLatestSave();
            r.Until(() => b.G.Loads > 0 && a.G.Loads > 0, 10); r.Step(25);
            Check(r.Frozen.Contains(b.S), "C4: Bo is in a long loading screen");
            P d = r.Join("Dee", true);
            bool loaded = r.Until(() => d.G.Loads > 0, 40);
            Check(loaded, "C4: Dee, from the menu, gets her save within 40 s although Bo still loads (host notice '" + r.H.SaveNotice + "')");
            r.Frozen.Clear();
        }
        finally { r.Stop(); }
    }

    // C3: Dee sits in a long loading screen; the host travels. Ann and Bo, in game in the old area, are told why the
    // save waits instead of hearing nothing for the whole wait.
    static void TravelWhileOneLoads()
    {
        var r = new Rig("c3");
        try
        {
            P a = r.Join("Ann"), b = r.Join("Bo"), d = r.Join("Dee");
            r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(25);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(r.HG.SaveFolder, "First.zks"), new byte[] { 1, 2, 3, 4 });
            d.G.OnLoad = () => r.Frozen.Add(d.S);
            r.H.SendLatestSave();
            r.Until(() => d.G.Loads > 0 && a.G.Loads > 0 && b.G.Loads > 0, 15); r.Step(25);
            int la = a.G.Loads;
            r.HG.AreaId = "Trading Post"; r.HG.Digest["area"] = "Trading Post";
            r.Step(20);
            Check(a.G.Loads == la, "C3: the travel save still waits for Dee's load (Ann loads " + (a.G.Loads - la) + ")");
            Check(a.S.TravelNotice.Contains("loading") && b.S.TravelNotice.Contains("loading"), "C3: Ann and Bo are told why they stay behind (Ann '" + a.S.TravelNotice + "', Bo '" + b.S.TravelNotice + "')");
            r.Frozen.Clear();
        }
        finally { r.Stop(); }
    }

    /// <summary>A fake game that can follow the host by an arrival point ("enter-Camp" moves it to Camp).</summary>
    sealed class TravelGame : RecoverFakeGame, ITravelGame
    {
        public int Follows;
        public TravelGame(string n) : base(n) { }
        public string ArrivalSavePath { get { return null; } }
        public string ArrivalPoint { get { return "enter-" + AreaId; } }
        public bool FollowHost(string point, out string why)
        {
            why = "";
            Follows++;
            AreaId = point.Substring("enter-".Length); Digest["area"] = AreaId;
            return true;
        }
    }

    // F7 (design N-PLAYER): the host travels into a fight (no save possible). Ann and Bo are told to stay, then to
    // follow. Dee joins after the follow point went out: she is elsewhere too and gets the same lines (before: the two
    // lines went once, to those elsewhere at that moment, so Dee waited for the save with no word). Ann and Bo are not
    // asked again.
    static void TravelLinesReachLateJoiner()
    {
        var r = new Rig("f7", make: n => new TravelGame(n));
        try
        {
            P a = r.Join("Ann"), b = r.Join("Bo");
            r.Until(() => a.S.Welcomed && b.S.Welcomed, 10); r.Step(25);
            r.HG.CanSave = false;
            r.HG.AreaId = "Camp"; r.HG.Digest["area"] = "Camp";
            r.Step(r.H.TravelWaitSeconds + 4);
            var ag = (TravelGame)a.G; var bg = (TravelGame)b.G;
            Check(ag.Follows == 1 && bg.Follows == 1 && a.G.AreaId == "Camp" && b.G.AreaId == "Camp" && r.H.TravelFollowsAsked == 1,
                "F7: Ann and Bo follow the host into Camp (follows " + ag.Follows + "/" + bg.Follows + ", asked " + r.H.TravelFollowsAsked + ")");
            P d = r.Join("Dee");
            var dg = (TravelGame)d.G;
            r.Until(() => d.S.Welcomed, 10); r.Step(6);
            Check(dg.Follows == 1 && d.G.AreaId == "Camp", "F7: Dee, who joined after the follow point went out, follows too (follows " + dg.Follows + ", area " + d.G.AreaId + ", host line '" + r.H.TravelNotice + "')");
            Check(ag.Follows == 1 && bg.Follows == 1, "F7: Ann and Bo are not asked to follow a second time");
            r.HG.CanSave = true;
        }
        finally { r.Stop(); }
    }

    // The bot's "menu-hold" (for the game check of C5/C6 on a table of 4): Dee's copy holds the host's save instead of
    // loading it, so it stays out like a long loader, the host's load pause ends at 240 s while Ann and Bo are in the
    // game, and "menu-hold off" loads the save that waited.
    static void MenuHoldKeepsCopyOut()
    {
        var r = new Rig("hold");
        try
        {
            P a = r.Join("Ann"), b = r.Join("Bo"), d = r.Join("Dee");
            r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(25);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(r.HG.SaveFolder, "First.zks"), new byte[] { 1, 2, 3, 4 });
            Check(BotSwitches.Action(new[] { "menu-hold", "on" }, d.S).StartsWith("ok") && d.S.BotHoldLoad, "hold: menu-hold on");
            int dl = d.G.Loads;
            d.G.InGame = false;   // "to-menu"
            r.H.SendLatestSave();
            r.Until(() => d.S.BotHeldSave != null, 15);
            Check(d.S.BotHeldSave != null && d.G.Loads == dl, "hold: the host's save waits on Dee's copy instead of loading (loads " + (d.G.Loads - dl) + ")");
            r.Step(250);
            Check(!r.HG.Paused && r.H.LoadPauseNotice.Contains("after 240 s"), "hold: with Ann and Bo in the game the host plays on after 240 s (" + r.H.LoadPauseNotice + ")");
            string off = BotSwitches.Action(new[] { "menu-hold", "off" }, d.S);
            Check(off.Contains("waited") && d.G.Loads == dl + 1 && d.S.BotHeldSave == null, "hold: menu-hold off loads the save that waited (" + off + ")");
            // PC run 2026-12-09: no save was sent while C3 sat at the menu, so "menu-hold off" had nothing to load and
            // the copy stayed out for good. Now it asks the host for its save.
            r.Until(() => d.G.InGame, 20); r.Step(40);
            BotSwitches.Action(new[] { "menu-hold", "on" }, d.S);
            d.G.InGame = false;
            r.Step(30);
            int dl2 = d.G.Loads;
            Check(d.S.BotHeldSave == null, "hold: no save was sent while Dee sat at the menu this time");
            d.G.OnLoad = () => d.G.InGame = true;
            BotSwitches.Action(new[] { "menu-hold", "off" }, d.S);
            bool back = r.Until(() => d.G.Loads > dl2 && d.G.InGame, 60);
            Check(back, "hold: menu-hold off at the menu with no save waiting asks the host for one, and Dee is back in the game (loads " + (d.G.Loads - dl2) + ", save notice '" + d.S.SaveNotice + "')");
        }
        finally { r.Stop(); }
    }

    // A7: Ann and Bo both take the chest's one potion on their copies. The host gives it to the first; the second is
    // told why it leaves her inventory.
    static void TwoTakeTheLastItem()
    {
        var r = new Rig("a7");
        try
        {
            P a = r.Join("Ann"), b = r.Join("Bo");
            r.Until(() => a.S.Welcomed && b.S.Welcomed, 10); r.Step(5);
            r.HG.Chest["potion"] = 1;
            r.Step(3);
            int ra = a.S.RefusalsReceived, rb = b.S.RefusalsReceived;
            a.G.Inv.Items["potion"] = a.G.Inv.Items["potion"] + 1;
            b.G.Inv.Items["potion"] = b.G.Inv.Items["potion"] + 1;
            r.Step(4);
            Check(r.HG.Chest["potion"] == 0, "A7: the host's chest gives its one potion once (" + r.HG.Chest["potion"] + ")");
            int refused = (a.S.RefusalsReceived - ra) + (b.S.RefusalsReceived - rb);
            Check(refused == 1, "A7: exactly one of the two is told the potion was already gone (" + refused + ": Ann '" + a.S.LastRefusal + "', Bo '" + b.S.LastRefusal + "')");
        }
        finally { r.Stop(); }
    }

    // E2: Ann (22 gold) and Bo (32 gold) buy in the same second. The host makes both deals (622 -> 568); neither copy's
    // own figure ever equals the host's. With the host's "vendor.done" each copy takes the host's figures at the next
    // copy of its belongings instead of holding its own for the whole time limit.
    static void TwoBuyersAtOnce()
    {
        var r = new Rig("e2");
        try
        {
            r.HG.Inv.Gold = 622;
            P a = r.Join("Ann"), b = r.Join("Bo");
            a.G.Inv.Gold = b.G.Inv.Gold = 622;
            r.Until(() => a.S.Welcomed && b.S.Welcomed, 10); r.Step(3);
            a.S.NoteLocalTrade(new[] { "scroll" }); a.G.Inv.Gold = 600; a.G.Inv.Items["scroll"] = 1;
            b.S.NoteLocalTrade(new[] { "potion" }); b.G.Inv.Gold = 590; b.G.Inv.Items["potion"] = b.G.Inv.Items["potion"] + 1;
            r.Step(0.3);
            r.HG.Inv.Gold = 568; r.HG.Inv.Items["scroll"] = 1; r.HG.Inv.Items["potion"] = r.HG.Inv.Items["potion"] + 1;   // both deals made on the host
            a.S.ConfirmLocalTrade(); b.S.ConfirmLocalTrade();   // "vendor.done" to each trader (the game part routes it here)
            r.Step(3);
            Check(a.G.Inv.Gold == 568 && b.G.Inv.Gold == 568, "E2: both traders show the host's gold within 3 s (Ann " + a.G.Inv.Gold + ", Bo " + b.G.Inv.Gold + ")");
            Check(a.G.Inv.Items["scroll"] == 1, "E2: Ann keeps her scroll (" + a.G.Inv.Items["scroll"] + ")");
            // a copy whose host sends no "vendor.done" (an older build) still holds its own figures for a while
            a.S.NoteLocalTrade(new[] { "scroll" }); a.G.Inv.Gold = 540; a.G.Inv.Items["scroll"] = 2;
            r.Step(3);
            Check(a.G.Inv.Gold == 540, "E2: without a confirmation the deal made here is held as before (" + a.G.Inv.Gold + ")");
        }
        finally { r.Stop(); }
    }

    // B1 with audit F1: Cy rejoins from another area and the host writes a save for her alone. While it is being written,
    // Ann asks for a resync. Ann must get that save too (before the fix her ask was dropped while saving, and the save
    // went to Cy only).
    static void ResyncWhileJoinSaveIsWritten()
    {
        var r = new Rig("b1s");
        try
        {
            P a = r.Join("Ann"), b = r.Join("Bo"), c = r.Join("Cy");
            r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(30);
            int la = a.G.Loads, lc = c.G.Loads;
            c.S.Stop(); r.Step(2);
            c.G.AreaId = "Tavern"; c.G.Digest["area"] = "Tavern";
            r.HG.SaveInProgress = true;   // the save the host is about to start takes a while to write
            r.Rejoin(c);
            bool saving = r.Until(() => r.H.SaveNotice.StartsWith("Saving for the others"), 60);
            Check(saving, "B1s: the host starts the save for Cy (" + r.H.SaveNotice + ")");
            r.Step(0.5);
            a.S.SendResync();   // an ask for the host's save (no catch-up first)
            r.Step(2);
            r.HG.SaveInProgress = false;
            bool cy = r.Until(() => c.G.Loads > lc, 30), ann = r.Until(() => a.G.Loads > la, 30);
            Check(cy, "B1s: Cy loads the save (" + c.G.Loads + ")");
            Check(ann, "B1s: Ann, who asked while it was being written, loads it too (" + la + "->" + a.G.Loads + ")");
        }
        finally { r.Stop(); }
    }

    // C2: a save to three players. Dee's bulk lane is held (a slow link); Ann and Bo get every piece and load at
    // their own lanes' speed while Dee still waits, and Dee gets the whole save once her lane drains.
    static void SlowRecipientDoesNotPaceOthers(bool parts)
    {
        bool wasParts = FeatureSwitches.On(FeatureSwitches.SaveParts);
        FeatureSwitches.Set(FeatureSwitches.SaveParts, parts);
        var hub = new NedgeLanesHub();
        var r = new Rig("c2" + (parts ? "p" : ""), hub);
        r.H.SaveWorker.Inline = true;   // the parts are made in the frame: the test steps faster than a thread
        string tag = parts ? "C2 (savedelta on): " : "C2 (savedelta off): ";
        try
        {
            P ann = r.Join("Ann"), bo = r.Join("Bo"), dee = r.Join("Dee");
            r.Until(() => r.Players.All(p => p.S.Welcomed), 10);
            r.Until(() => !r.H.HandoffPending, 60); r.Step(2);
            var bytes = new byte[3 * 1024 * 1024 + 333]; new Random(parts ? 22 : 2).NextBytes(bytes);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(r.HG.SaveFolder, "Big.zks"), bytes);
            System.IO.File.SetLastWriteTimeUtc(System.IO.Path.Combine(r.HG.SaveFolder, "Big.zks"), DateTime.UtcNow.AddMinutes(1));
            int la = ann.G.Loads, lb = bo.G.Loads, ld = dee.G.Loads;
            hub.Hold[dee.End.Conn] = 300 * 1024;   // Dee's lane: 300 KB still waiting, so no 256 KB piece fits under 512 KB
            r.H.SendLatestSave();
            bool fast = r.Until(() => ann.G.Loads > la && bo.G.Loads > lb, 20);
            bool intact = ann.G.LoadedBytes != null && ann.G.LoadedBytes.SequenceEqual(bytes) && bo.G.LoadedBytes != null && bo.G.LoadedBytes.SequenceEqual(bytes);
            Check(fast && intact && dee.G.Loads == ld, tag + "with Dee's lane held, Ann and Bo get the whole save and load it (Ann " + la + "->" + ann.G.Loads + ", Bo " + lb + "->" + bo.G.Loads + ", Dee " + ld + "->" + dee.G.Loads + (intact ? "" : ", bytes differ") + ", notice '" + r.H.SaveNotice + "')");
            Check(r.HG.Logs.Any(l => l.StartsWith("Co-op: save sent to player " + ann.S.LocalId + ":")) && !r.HG.Logs.Any(l => l.StartsWith("Co-op: save sent to player " + dee.S.LocalId + ":")),
                tag + "the host times Ann's save as sent while Dee's is still on its way");
            hub.Hold.Clear();
            bool slow = r.Until(() => dee.G.Loads > ld, 30);
            Check(slow && dee.G.LoadedBytes != null && dee.G.LoadedBytes.SequenceEqual(bytes), tag + "once her lane drains, Dee gets the whole save and loads it (Dee " + dee.G.Loads + ")");
            Check(r.Until(() => !r.H.HandoffPending, 30), tag + "the host is not left with a save in hand (pending " + r.H.HandoffPending + ", notice '" + r.H.SaveNotice + "')");
        }
        finally { hub.Hold.Clear(); r.Stop(); FeatureSwitches.Set(FeatureSwitches.SaveParts, wasParts); }
    }

    // C5: one slow loader (Bo, 600 s loads) does not stretch another player's lost-while-loading limit: Ann, whose
    // loads are short, is given up after the fixed 300 s, not after twice Bo's load (1200 s).
    static void OwnLoadLimit()
    {
        var r = new Rig("c5");
        try
        {
            P ann = r.Join("Ann"), bo = r.Join("Bo"), cy = r.Join("Cy");
            r.Until(() => r.Players.All(p => p.S.Welcomed) && r.H.PlayerCount == 4, 10); r.Step(2);
            r.H.Loads.NotePeer(30, ann.S.LocalId); r.H.Loads.NotePeer(600, bo.S.LocalId);
            Check(r.H.Loads.Scale(r.H.PlayerLostLoadingSeconds) == 1200, "C5: the slowest player's loads give 1200 s table-wide");
            ann.G.InGame = false; r.Step(1);
            r.Frozen.Add(ann.S);   // one long loading screen: no frames, no keep-alives
            Action<double> run = secs => { for (double t = 0; t < secs; t += 0.25) foreach (Session x in r.All) if (!r.Frozen.Contains(x)) x.Update(0.25f); };
            run(250);
            Check(r.H.PlayerCount == 4, "C5: Ann is still waited for after 250 s of silence while loading (players " + r.H.PlayerCount + ")");
            run(150);
            Check(r.H.PlayerCount == 3 && !r.H.Players.Any(p => p.Id == ann.S.LocalId), "C5: Ann (30 s loads) silent while loading is given up by her own limit (~300 s), not Bo's 1200 s (players " + r.H.PlayerCount + ")");
        }
        finally { r.Stop(); }
    }

    // C6: Ann, Bo and Dee in the game; Dee goes into a long loading screen while the slowest load measured is 600 s
    // (scaled limit 1200 s). With Ann and Bo in the game the pause is let go at the floor, 240 s.
    static void LoadPauseFloorWithOthersInGame()
    {
        var r = new Rig("c6a");
        try
        {
            P a = r.Join("Ann"), b = r.Join("Bo"), d = r.Join("Dee");
            r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(5);
            r.H.Loads.NotePeer(600, 99);
            Check(r.H.Loads.Scale(r.H.MaxLoadPauseSeconds) == 1200, "C6: the scaled limit is 1200 s (" + r.H.Loads.Scale(r.H.MaxLoadPauseSeconds) + ")");
            d.G.InGame = false;
            r.Step(3);
            Check(r.HG.Paused && r.H.LoadPauseActive, "C6: Dee loading pauses the host (" + r.H.LoadPauseNotice + ")");
            r.Step(230);
            Check(r.H.LoadPauseActive, "C6: still paused after 230 s (" + r.H.LoadPauseNotice + ")");
            r.Step(15);
            Check(!r.HG.Paused && !r.H.LoadPauseActive && r.H.LoadPauseNotice.Contains("after 240 s"), "C6: with Ann and Bo in the game the pause ends at 240 s, not 1200 s (" + r.H.LoadPauseNotice + ")");
            d.G.InGame = true;
        }
        finally { r.Stop(); }
    }

    // C6: Ann in the game; Dee joins from the main menu while the host cannot save and has no save to fall back on, so
    // no save is sent to her. Her "not in a game" keep-alives do not pause Ann and the host.
    static void MenuNewcomerDoesNotPause()
    {
        var r = new Rig("c6b");
        try
        {
            P a = r.Join("Ann");
            r.Until(() => a.S.Welcomed, 10); r.Step(5);
            r.HG.CanSave = false;
            P d = r.Join("Dee", true);
            r.Until(() => d.S.Welcomed, 10); r.Step(20);
            Check(d.G.Loads == 0 && !d.G.InGame, "C6: Dee is at the menu and has been sent no save (" + r.H.SaveNotice + ")");
            Check(!r.HG.Paused && !r.H.LoadPauseActive && r.H.LoadPausesTaken == 0, "C6: no loading pause for a newcomer at the menu with no save sent (" + r.H.LoadPauseNotice + ")");
        }
        finally { r.Stop(); }
    }
}
