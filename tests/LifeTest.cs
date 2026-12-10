// Thread "life" (issue #46): a fake game with the real game's save and loading windows (InGame false for seconds), on an
// in-memory link and a simulated clock. No ports, no threads, no sleeps: the suite needs neither the lock nor a port range.
// - MemLink: a two-ended in-memory ITransport (with ISendLanes), wrapped in LagTransport on the simulated clock;
// - LifeGame: RecoverFakeGame whose saves take SaveSeconds and loads/area changes take LoadSeconds of "not in a game";
// - LifeRig.Step: each copy updated at its own frame rate, dt capped at 1 s as Main.OnUpdate does, with host hitches;
// - flows a-e of the issue. A check that fails today because of an open bug is written Known("#N", ...): it prints
//   KNOWN and does not count as a failure; once the bug is fixed it prints "now passes" so it can become a Check.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

/// <summary>One end of an in-memory link. The host sees the client as connection 1, the client sees the host as connection 0.
/// OtherConn is the id the other end uses for this end.</summary>
class MemLink : ITransport, ISendLanes
{
    public MemLink Other; public int OtherConn; public bool Up = true;
    public readonly Queue<NetEvent> In = new Queue<NetEvent>();
    public int Sent;
    public int ConnectionCount { get { return Up ? 1 : 0; } }
    public void Poll() { }
    public bool TryDequeue(out NetEvent e) { if (In.Count > 0) { e = In.Dequeue(); return true; } e = null; return false; }
    public void Send(int conn, byte[] payload) { if (!Up) return; Sent++; Other.In.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = OtherConn, Data = (byte[])payload.Clone() }); }
    public void SendBulk(int conn, byte[] payload) { Send(conn, payload); }
    public long BulkBytesWaiting(int conn) { return 0; }
    public void Disconnect(int conn)
    {
        if (!Up) return;
        Up = false; Other.Up = false;
        Other.In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = OtherConn });
        In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = Other.OtherConn });   // this end's own id for the other
    }
    public void Dispose() { Disconnect(0); }
    /// <summary>[0] the host end, [1] the client end; each gets its Connected event.</summary>
    public static MemLink[] Pair()
    {
        var h = new MemLink(); var c = new MemLink();
        h.Other = c; c.Other = h; h.OtherConn = 0; c.OtherConn = 1;
        h.In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 1 });
        c.In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 0 });
        return new[] { h, c };
    }
}

/// <summary>Issue #48: a host-side transport with many connections, driven by hand: events go into In, sends and closes are kept.</summary>
class HubNet : ITransport
{
    public readonly Queue<NetEvent> In = new Queue<NetEvent>();
    public readonly List<KeyValuePair<int, byte[]>> SentTo = new List<KeyValuePair<int, byte[]>>();
    public readonly List<int> Closed = new List<int>();
    public int ConnectionCount { get { return 1; } }
    public void Poll() { }
    public bool TryDequeue(out NetEvent e) { if (In.Count > 0) { e = In.Dequeue(); return true; } e = null; return false; }
    public void Send(int conn, byte[] payload) { SentTo.Add(new KeyValuePair<int, byte[]>(conn, payload)); }
    public void Disconnect(int conn) { if (!Closed.Contains(conn)) Closed.Add(conn); }
    public void Dispose() { }
    public void Connect(int conn) { In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = conn, Text = "10.0.0." + conn }); }
    public void Data(int conn, byte[] data) { In.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = conn, Data = data }); }
    public List<Message> To(int conn) { return SentTo.Where(kv => kv.Key == conn).Select(kv => Protocol.Decode(kv.Value)).ToList(); }
}

/// <summary>A fake game with the real game's lifecycle: a save is a loading process (not in a game, the file written at
/// its end); a save load and an area change are a loading screen of LoadSeconds, the new area showing at the end.</summary>
class LifeGame : RecoverFakeGame, IGame, ITravelGame, IKingdomScreenGame, Dungeonkeep.IDungeonStageGame
{
    // #268: the areas that are kingdom screens (none unless a test names them)
    public readonly HashSet<string> KingdomAreas = new HashSet<string>();
    public bool IsKingdomScreenArea(string area) { return KingdomAreas.Contains(area); }
    // #187: what the game layer does for travel. ArrivalSaves: a save is written in the loading screen of an area change.
    public bool ArrivalSaves, PointKnown = true;
    /// <summary>The game layer before the load-list fix (run 906b, load-varnhold-save): a loaded save did not forget the
    /// save made in the loading screen of an earlier area change, so ArrivalSavePath gave it again once the host was back in that area.</summary>
    public bool KeepArrivalOverLoads;
    public int ArrivalSavesMade, Follows;
    /// <summary>The save ArrivalSavePath would give in its area (null when none), for a test that rewrites it.</summary>
    public string ArrivalFile { get { return _arrivalPath; } }
    string _arrivalPath, _arrivalSaveArea, _arrivalArea;
    bool _travelling;
    public string ArrivalSavePath { get { Finish(); return _arrivalPath != null && _arrivalSaveArea == base.AreaId ? _arrivalPath : null; } }
    public string ArrivalPoint { get { Finish(); return PointKnown && _arrivalArea != null && _arrivalArea == base.AreaId ? "enter-" + _arrivalArea : null; } }
    // switch "dungeonkeep" (review 2026-12-08): the host's dungeon stage rides on the travel note
    public int DungeonStageValue = -1;
    public int DungeonStage { get { return DungeonStageValue; } }
    public int HostDungeonStage { get; set; } = -1;
    public bool FollowHost(string point, out string why)
    {
        why = "";
        if (point == null || !point.StartsWith("enter-")) { why = "no such point"; return false; }
        if (Saving || Loading) { why = "loading"; return false; }
        Follows++;
        ChangeArea(point.Substring(6));
        return true;
    }

    public static double Clock;
    public double SaveSeconds = 4, LoadSeconds = 10;
    double _saveEnds = -1, _loadEnds = -1;
    string _pendingArea;
    public int PausesOn, PausesOff;
    /// <summary>Game calls the session made while this copy was not in a game, by name.</summary>
    public readonly Dictionary<string, int> CallsOut = new Dictionary<string, int>();
    public LifeGame(string n) : base(n) { }

    bool Saving { get { return _saveEnds >= 0 && Clock < _saveEnds; } }
    bool Loading { get { return _loadEnds >= 0 && Clock < _loadEnds; } }
    void Finish()
    {
        if (_saveEnds >= 0 && Clock >= _saveEnds)
        {
            _saveEnds = -1;
            File.WriteAllBytes(Path.Combine(SaveFolder, "Auto_" + SavesStarted + ".zks"), System.Text.Encoding.UTF8.GetBytes("area:" + base.AreaId));
        }
        if (_loadEnds >= 0 && Clock >= _loadEnds)
        {
            _loadEnds = -1;
            if (_pendingArea != null) base.AreaId = _pendingArea;
            if (_travelling && _pendingArea != null)
            {
                _arrivalArea = _pendingArea; _arrivalPath = null;
                if (ArrivalSaves)
                {
                    // as the game layer does it: written in the loading screen, of the new area, whatever CanSave says afterwards
                    ArrivalSavesMade++;
                    _arrivalPath = Path.Combine(SaveFolder, "Arrival_" + ArrivalSavesMade + ".zks"); _arrivalSaveArea = _pendingArea;
                    File.WriteAllBytes(_arrivalPath, System.Text.Encoding.UTF8.GetBytes("area:" + _pendingArea));
                }
            }
            else if (_pendingArea != null) { _arrivalArea = null; if (!KeepArrivalOverLoads) _arrivalPath = null; }   // a loaded save: no point to follow by
            _travelling = false; _pendingArea = null;
        }
    }
    void Note(string call) { if (!InGame) { int n; CallsOut.TryGetValue(call, out n); CallsOut[call] = n + 1; } }
    public int Out(params string[] calls) { int n = 0; foreach (string c in calls) { int k; if (CallsOut.TryGetValue(c, out k)) n += k; } return n; }

    public new bool InGame { get { Finish(); return !Saving && !Loading && base.InGame; } }
    public new string AreaId { get { Finish(); return base.AreaId; } }
    public new bool SaveInProgress { get { Finish(); return Saving; } }
    public new bool Paused { get { return base.Paused; } set { if (value != base.Paused) { if (value) PausesOn++; else PausesOff++; } base.Paused = value; } }
    public new bool BeginSave()
    {
        if (Saving || Loading || !CanSave) return false;
        SavesStarted++;
        if (SaveSeconds <= 0) { File.WriteAllBytes(Path.Combine(SaveFolder, "Auto_" + SavesStarted + ".zks"), System.Text.Encoding.UTF8.GetBytes("area:" + base.AreaId)); return true; }
        _saveEnds = Clock + SaveSeconds;
        return true;
    }
    public new bool LoadSave(string path)
    {
        if (!base.LoadSave(path)) return false;
        string text = System.Text.Encoding.UTF8.GetString(LoadedBytes ?? new byte[0]);
        _pendingArea = text.StartsWith("area:") ? text.Substring(5) : null; _travelling = false;
        _loadEnds = Clock + LoadSeconds;
        return true;
    }
    /// <summary>The player goes through an exit: a loading screen, then the new area.</summary>
    public void ChangeArea(string area) { _pendingArea = area; _travelling = true; _loadEnds = Clock + LoadSeconds; }
    /// <summary>A loading screen of its own, same area (a client reloading, a slow area load).</summary>
    public void LoadFor(double seconds) { _pendingArea = null; _loadEnds = Clock + seconds; }

    public new void Execute(CommandMsg c) { Note("Execute"); base.Execute(c); }
    public new void ApplySnapshot(List<UnitSnapshot> u) { Note("ApplySnapshot"); base.ApplySnapshot(u); }
    public new void ApplyInventory(InventoryState h, ICollection<string> keep, bool keepGold) { Note("ApplyInventory"); base.ApplyInventory(h, keep, keepGold); }
    public new int ApplyFlags(Dictionary<string, string> f) { Note("ApplyFlags"); return base.ApplyFlags(f); }
    public new void ApplyEquipment(string unit, List<string> slots) { Note("ApplyEquipment"); base.ApplyEquipment(unit, slots); }
    public new int TakeLoot(int player, string id, int count) { Note("TakeLoot"); return base.TakeLoot(player, id, count); }
}

/// <summary>#258: a LifeGame in a big fight: the snapshot lists Units units with realistic ids (36 characters), blueprint
/// guids (32), party buffs always, and enemies in combat with their buffs and attack factions (about 35 KB encoded).</summary>
class BusyLifeGame : LifeGame, IGame
{
    public int Units = 240, Enemies = 40;
    public BusyLifeGame(string n) : base(n) { }
    static string Id(string kind, int i) { return (kind + "-" + i.ToString("D4") + "-0000-0000-0000-000000000000").Substring(0, 36); }
    static string Guid(int i) { return i.ToString("x8") + "0123456789abcdef0123456789ab".Substring(0, 24); }
    public new List<UnitSnapshot> Snapshot()
    {
        var list = new List<UnitSnapshot>(Units);
        for (int i = 0; i < Units; i++)
        {
            bool party = i < 6, enemy = !party && i < 6 + Enemies;
            var u = new UnitSnapshot { UnitId = Id(party ? "party" : enemy ? "enemy" : "npc", i), X = i, Y = 0.5f, Z = -i, Damage = i % 17, BlueprintGuid = Guid(i), InCombat = party || enemy, FactionGuid = enemy ? Guid(9001) : "" };
            if (party || enemy)
            {
                u.HasBuffs = true;
                for (int b = 0; b < (party ? 8 : 4); b++) u.Buffs.Add(new BuffSnapshot { Guid = Guid(5000 + i * 10 + b), SecondsLeft = b * 6 });
            }
            if (enemy) { u.HasAttackFactions = true; u.AttackFactions.Add(Guid(9002)); u.AttackFactions.Add(Guid(9003)); }
            if (i % 3 == 0) { u.HasVelocity = true; u.VX = 1; u.VZ = -1; }
            list.Add(u);
        }
        return list;
    }
}

/// <summary>A host and one client on a MemLink with lag, stepped on the simulated clock at their own frame rates.</summary>
sealed class LifeRig
{
    public const double Tick = 1.0 / 480;
    public readonly LifeGame HG, CG;
    public readonly Session H, C;
    /// <summary>The in-memory link's two ends (under the lag): a test may put a message straight into one end's queue.</summary>
    public readonly MemLink HostEnd, ClientEnd;
    public double T;                       // seconds since the rig was made
    public double HostFps = 60, ClientFps = 60, HitchEvery, HitchSeconds;
    double _hNext, _cNext, _hLast, _cLast;
    public readonly List<string> ClientPhases = new List<string>();
    public double InStepWhileApart, LongestInStepWhileApart;
    double _apartSince = -1;
    public Action EachTick;

    public LifeRig(double lagEachWay = 0.05, double saveSeconds = 4, double loadSeconds = 10, int seed = 1, Func<string, LifeGame> make = null, NetProfile? net = null)
    {
        if (make == null) make = n => new LifeGame(n);
        HG = make("h"); HG.SaveSeconds = saveSeconds; HG.LoadSeconds = loadSeconds;
        CG = make("c"); CG.SaveSeconds = saveSeconds; CG.LoadSeconds = loadSeconds;
        H = new Session(HG); C = new Session(CG);
        MemLink[] pair = MemLink.Pair();
        HostEnd = pair[0]; ClientEnd = pair[1];
        // NetprofileTest: a named network (delay, jitter, loss per packet, upload) instead of a fixed delay
        H.StartHost(net.HasValue ? net.Value.Wrap(pair[0], () => LifeGame.Clock, seed) : new LagTransport(pair[0], lagEachWay, 0, 0, () => LifeGame.Clock, seed), "H", "hosting");
        C.Join(net.HasValue ? net.Value.Wrap(pair[1], () => LifeGame.Clock, seed + 1) : new LagTransport(pair[1], lagEachWay, 0, 0, () => LifeGame.Clock, seed + 1), "C", "joining");
    }

    /// <summary>No host frames for this long from now (a hitch: a long frame, a window dragged, a slow save).</summary>
    public void Hitch(double seconds) { _hNext = T + seconds; }

    public void Step(double seconds)
    {
        double end = T + seconds;
        while (T < end)
        {
            T += Tick; LifeGame.Clock += Tick;
            if (T >= _hNext)
            {
                H.SaveWorker.WaitIdle(10000);   // design stage 5: the simulated clock has no real time; the save worker counts as done within a host frame
                H.Update((float)Math.Min(T - _hLast, 1.0)); _hLast = T; _hNext = T + 1 / HostFps;
                if (HitchEvery > 0 && Math.Floor(T / HitchEvery) != Math.Floor((T - 1 / HostFps) / HitchEvery)) _hNext = T + HitchSeconds;
            }
            if (T >= _cNext) { C.SaveWorker.WaitIdle(10000); C.Update((float)Math.Min(T - _cLast, 1.0)); _cLast = T; _cNext = T + 1 / ClientFps; }
            string p = C.Phase.ToString();
            if (ClientPhases.Count == 0 || ClientPhases[ClientPhases.Count - 1] != p) ClientPhases.Add(p);
            bool apart = C.Phase == SessionPhase.InStep && HG.AreaId != CG.AreaId;
            if (apart) { InStepWhileApart += Tick; if (_apartSince < 0) _apartSince = T; LongestInStepWhileApart = Math.Max(LongestInStepWhileApart, T - _apartSince); }
            else _apartSince = -1;
            if (EachTick != null) EachTick();
        }
    }

    public bool Until(Func<bool> done, double seconds) { double end = T + seconds; while (!done() && T < end) Step(0.05); return done(); }

    public IEnumerable<string> Logs { get { return HG.Logs.Concat(CG.Logs); } }
    public int LostLines { get { return Logs.Count(l => l.Contains("no word from the host") || l.Contains("lost the connection") || l.Contains(" is lost") || l.Contains("counts as lost")); } }
    public void Stop() { H.Stop(); C.Stop(); }
}

static class LifeTest
{
    static int failed, known;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[life] " + what); if (!ok) failed++; }
    /// <summary>A check that an open bug makes fail today: KNOWN, not a failure. When it passes it says so, to be made a Check.</summary>
    static void Known(string issue, bool ok, string what)
    {
        if (ok) Console.WriteLine("ok   [life] " + what + " (" + issue + " now passes: make this a Check)");
        else { Console.WriteLine("KNOWN [life] " + issue + ": " + what); known++; }
    }

    struct Profile { public string Name; public double HostFps, ClientFps, HitchEvery, HitchSeconds; }
    static readonly Profile[] Profiles =
    {
        new Profile { Name = "60/60", HostFps = 60, ClientFps = 60 },
        new Profile { Name = "60/5", HostFps = 60, ClientFps = 5 },
        new Profile { Name = "5/5", HostFps = 5, ClientFps = 5 },
        new Profile { Name = "60/60 hitch 3s/20s", HostFps = 60, ClientFps = 60, HitchEvery = 20, HitchSeconds = 3 },
    };
    static LifeRig Rig(Profile p, double saveSeconds = 4)
    {
        var r = new LifeRig(saveSeconds: saveSeconds) { HostFps = p.HostFps, ClientFps = p.ClientFps, HitchEvery = p.HitchEvery, HitchSeconds = p.HitchSeconds };
        return r;
    }

    public static int Run() { return NoHold.Around(RunWithoutHold); }   // switch "rejoinhold" off: these look at the path after a hold (tests/RejoinholdTest.cs)
    static int RunWithoutHold()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        double simulated = 0;
        try
        {
            simulated += Link();
            foreach (Profile p in Profiles) simulated += SaveWhileOrdering(p, 4);
            simulated += SaveWhileOrdering(Profiles[0], 0);
            foreach (Profile p in Profiles) simulated += Travel(p);
            foreach (Profile p in Profiles) simulated += TravelIntoFight(p, false);
            simulated += TravelIntoFight(Profiles[0], true);
            simulated += TravelIntoFight(Profiles[3], true);
            simulated += TravelIntoFightNoWay();
            foreach (Profile p in Profiles) simulated += ClientLoads(p);
            simulated += LongPause();
            simulated += Strangers();
            simulated += LeaveUnderLag(true);
            simulated += LeaveUnderLag(false);
            simulated += SlowRejoin(true);
            simulated += SlowRejoin(false);
            simulated += HostAtMenu();
            simulated += SlowLinkFight();                           // #258
            simulated += SlowLinkSave(125 * 1024, 5, 100);          // #258: the researcher's limits (today: never)
            simulated += SlowLinkSave(375 * 1024, 20, 65);          // #258 (today: 86 s)
            simulated += QuickReconnectTest.Run(Check);
            simulated += ArrivalBeforeWelcomeTest.Run(Check);   // #68 candidate 1
            simulated += ReadySpacingTest.Run(Check);
            simulated += SavestreamTest.Run(Check);
            simulated += KingdomscreenTest.Run(Check);   // #268
            simulated += StoryStreakTest.Run(Check);   // #342
        }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine((failed == 0 ? "LIFE PASSED" : "LIFE: " + failed + " FAILED") + (known > 0 ? ", " + known + " KNOWN" : "")
            + " (" + (int)simulated + " simulated s in " + watch.ElapsedMilliseconds + " ms, no ports)");
        return failed;
    }

    static double Link()
    {
        MemLink[] p = MemLink.Pair();
        NetEvent e;
        bool hc = p[0].TryDequeue(out e) && e.Kind == NetEventKind.Connected && e.ConnId == 1;
        bool cc = p[1].TryDequeue(out e) && e.Kind == NetEventKind.Connected && e.ConnId == 0;
        p[1].Send(0, new byte[] { 1, 2 });
        bool data = p[0].TryDequeue(out e) && e.Kind == NetEventKind.Data && e.ConnId == 1 && e.Data.Length == 2;
        p[0].Disconnect(1);
        bool gone = p[1].TryDequeue(out e) && e.Kind == NetEventKind.Disconnected && p[1].ConnectionCount == 0;
        Check(hc && cc && data && gone, "the in-memory link: Connected on both ends, data to the other end, Disconnect reaches the other end");
        return 0;
    }

    /// <summary>Issue #65: a goodbye under simulated lag (LagTransport over the in-memory link) reaches the other side;
    /// a host that left is not chased. hostLeaves false: the client leaves.</summary>
    static double LeaveUnderLag(bool hostLeaves)
    {
        string tag = "f leave under 150 ms lag (" + (hostLeaves ? "host" : "client") + " leaves): ";
        var hg = new LifeGame("h") { SaveSeconds = 0, LoadSeconds = 0 }; var cg = new LifeGame("c") { SaveSeconds = 0, LoadSeconds = 0 };
        var h = new Session(hg) { AutoSendSaves = false }; var c = new Session(cg);
        MemLink[] pair = MemLink.Pair();
        Func<ITransport> dead = () => { var l = new MemLink { Up = false }; l.Other = new MemLink(); l.In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = 0 }); return l; };
        h.StartHost(new LagTransport(pair[0], 0.15, 0, 0, () => LifeGame.Clock, 7), "H", "hosting");
        c.Join(new LagTransport(pair[1], 0.15, 0, 0, () => LifeGame.Clock, 8), "Cleo", "joining", dead, "mem");
        double t = 0;
        Action<double, Func<bool>> step = (secs, done) => { for (double e = 0; e < secs && (done == null || !done()); e += 0.05) { LifeGame.Clock += 0.05; t += 0.05; h.Update(0.05f); c.Update(0.05f); } };
        step(15, () => c.Welcomed); step(2, null);
        Check(c.Welcomed, tag + "joined");
        if (hostLeaves)
        {
            h.Leave("done for tonight");
            step(5, () => c.Mode == SessionMode.Offline);
            Check((c.LeaveNotice ?? "").StartsWith("The host left the session"), tag + "the client got the host's goodbye (" + c.LeaveNotice + ")");
            Check(!c.Rejoining, tag + "the client does not chase a host that said goodbye");
        }
        else
        {
            c.Leave("bedtime");
            step(5, () => h.Players.Count == 1);
            Check(hg.Logs.Any(l => l.Contains("Cleo left") && l.Contains("said goodbye")), tag + "the host got the client's goodbye (" + (hg.Logs.LastOrDefault(l => l.Contains("Cleo left")) ?? "no line") + ")");
        }
        h.Stop(); c.Stop();
        return t;
    }

    /// <summary>Issue #31: the host's game is gone (no goodbye) and a restarted host is back after 6 minutes: the client,
    /// still trying at the slower rate, gets back in without input. comesBack false: it gives up after RejoinSlowForSeconds.</summary>
    static double SlowRejoin(bool comesBack)
    {
        string tag = "g host back after 6 min (" + (comesBack ? "comes back" : "never comes back") + "): ";
        var hg = new LifeGame("h") { SaveSeconds = 0, LoadSeconds = 0 }; var cg = new LifeGame("c") { SaveSeconds = 0, LoadSeconds = 0 };
        var h = new Session(hg) { AutoSendSaves = false }; var c = new Session(cg);
        var sessions = new List<Session> { h, c };
        Session h2 = null; double t = 0; int attempts = 0;
        MemLink[] pair = MemLink.Pair();
        Func<ITransport> reconnect = () =>
        {
            attempts++;
            if (comesBack && t >= 360)
            {
                MemLink[] p2 = MemLink.Pair();
                if (h2 == null) { h2 = new Session(new LifeGame("h2") { SaveSeconds = 0, LoadSeconds = 0 }) { AutoSendSaves = false }; h2.StartHost(p2[0], "H", "hosting again"); sessions.Add(h2); }
                return p2[1];
            }
            var l = new MemLink { Up = false }; l.Other = new MemLink(); l.In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = 0 }); return l;
        };
        h.StartHost(pair[0], "H", "hosting");
        c.Join(pair[1], "Cleo", "joining", reconnect, "mem");
        Action<double, Func<bool>> step = (secs, done) => { for (double e = 0; e < secs && (done == null || !done()); e += 0.05) { LifeGame.Clock += 0.05; t += 0.05; foreach (Session x in sessions.ToList()) x.Update(0.05f); } };
        step(10, () => c.Welcomed); step(1, null);
        Check(c.Welcomed, tag + "joined");
        sessions.Remove(h); pair[0].Up = false; pair[0].Other.Up = false; pair[1].In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = 0 });   // the host's game crashed
        step(1, null);
        Check(c.Rejoining, tag + "the client tries to get back");
        step(240 - t, null);
        Check(c.Rejoining && c.RejoiningSlowly && (c.LeaveNotice ?? "").StartsWith("Waiting for the host to come back"), tag + "past 3 min it still tries, at the slower rate, and says so (" + c.LeaveNotice + ")");
        if (comesBack)
        {
            step(420 - t, () => c.Welcomed);
            Check(c.Welcomed && h2 != null && h2.Players.Count == 2, tag + "the client is back in without input (" + (int)t + " s, " + attempts + " attempts)");
        }
        else
        {
            step(1000 - t, () => !c.Rejoining);
            Check(!c.Rejoining && t <= 905 && t >= 895 && (c.LeaveNotice ?? "").StartsWith("Could not reach the host again"), tag + "it gives up after 15 min (" + (int)t + " s, " + attempts + " attempts: " + c.LeaveNotice + ")");
            Check(attempts <= 18 + 25 + 2, tag + "the slow tries are every 30 s (" + attempts + " attempts in all)");
        }
        foreach (Session x in sessions) x.Stop();
        return t;
    }

    /// <summary>Issue #71: a host that goes to the main menu and stays there (keep-alives with ingame=0) lets the client play on
    /// alone after HostAwaySeconds; a shorter spell at the menu (a save being picked) changes nothing.</summary>
    static double HostAtMenu()
    {
        string tag = "h host at the main menu: ";
        var hg = new LifeGame("h") { SaveSeconds = 0, LoadSeconds = 0 }; var cg = new LifeGame("c") { SaveSeconds = 0, LoadSeconds = 0 };
        var h = new Session(hg) { AutoSendSaves = false }; var c = new Session(cg);
        MemLink[] pair = MemLink.Pair();
        Func<ITransport> reconnect = () => { var l = new MemLink { Up = false }; l.Other = new MemLink(); l.In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = 0 }); return l; };
        h.StartHost(pair[0], "H", "hosting");
        c.Join(pair[1], "Cleo", "joining", reconnect, "mem");
        double t = 0;
        Action<double, Func<bool>> step = (secs, done) => { for (double e = 0; e < secs && (done == null || !done()); e += 0.05) { LifeGame.Clock += 0.05; t += 0.05; h.Update(0.05f); c.Update(0.05f); } };
        step(10, () => c.Welcomed); step(1, null);
        Check(c.Welcomed, tag + "joined");
        ((FakeGame)hg).InGame = false; step(120, null); ((FakeGame)hg).InGame = true; step(5, null);
        Check(c.Mode == SessionMode.Client && c.Welcomed, tag + "two minutes at the menu, then back: the client stays in the session");
        ((FakeGame)hg).InGame = false;
        double from = t;
        step(590, null);
        Check(c.Mode == SessionMode.Client && c.HostDecidesOutcomes, tag + "before the limit the client stays tied to the host");
        step(30, () => c.Mode == SessionMode.Offline);
        Check(c.Mode == SessionMode.Offline && !c.HostDecidesOutcomes && !c.Rejoining && (c.LeaveNotice ?? "").Contains("main menu"),
            tag + "past " + (int)c.HostAwaySeconds + " s the client plays on alone and does not chase the host (" + (int)(t - from) + " s; " + c.LeaveNotice + ")");
        step(1, null);
        Check(hg.Logs.Any(l => l.Contains("Cleo left") && l.Contains("said goodbye")) && cg.Logs.Count(l => l.Contains("main menu")) == 1, tag + "the host is told with a goodbye; one line in the client's log");
        h.Stop(); c.Stop();
        return t;
    }

    /// <summary>Issue #48: connections that never say Hello, say something else first or send a huge "Hello" are closed,
    /// at most MaxStrangers wait at once, and a Hello past MaxPlayers is refused as "full".</summary>
    static double Strangers()
    {
        string tag = "i strangers: ";
        var hg = new LifeGame("h") { SaveSeconds = 0, LoadSeconds = 0 };
        var h = new Session(hg) { AutoSendSaves = false };
        var net = new HubNet();
        h.StartHost(net, "H", "hosting");
        double t = 0;
        Action<double> step = secs => { for (double e = 0; e < secs; e += 0.05) { LifeGame.Clock += 0.05; t += 0.05; h.Update(0.05f); } };
        for (int c = 1; c <= 10; c++) net.Connect(c);
        step(1);
        Check(net.Closed.Count == 2 && net.Closed.Contains(1) && net.Closed.Contains(2), tag + "at most " + h.MaxStrangers + " connections wait to be let in; the oldest go (" + string.Join(",", net.Closed.Select(c => c.ToString()).ToArray()) + ")");
        net.Connect(20); net.Data(20, Protocol.Encode(new Message { Type = MsgType.Command, Command = new CommandMsg { Kind = CommandKind.Move, UnitId = "u-amiri" } }));
        var big = new byte[20 * 1024]; big[0] = (byte)MsgType.Hello; net.Connect(21); net.Data(21, big);
        step(0.5);
        Check(net.Closed.Contains(20) && net.Closed.Contains(21) && !hg.Executed.Any(), tag + "a first message that is not a Hello, or a Hello of 20 KB, closes the connection without being decoded or run");
        step(15);
        Check(Enumerable.Range(3, 8).All(c => net.Closed.Contains(c)), tag + "connections that said nothing are closed after " + (int)h.HelloDeadlineSeconds + " s");
        int before = net.Closed.Count;
        for (int c = 30; c < 30 + h.MaxPlayers + 1; c++)
        {
            net.Connect(c);
            net.Data(c, Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "P" + c, GameVersion = hg.GameVersion, Mods = hg.OtherMods, Area = "", ModVersion = hg.ModVersion ?? "", Dlcs = hg.Dlcs ?? new List<string>(), HasFingerprint = true, PlayerKey = "k" + c }));
        }
        step(1);
        int welcomed = Enumerable.Range(30, h.MaxPlayers).Count(c => net.To(c).Any(m => m.Type == MsgType.Welcome));
        var last = net.To(30 + h.MaxPlayers);
        Check(welcomed == h.MaxPlayers && h.Players.Count == h.MaxPlayers + 1 && last.Any(m => m.Type == MsgType.Reject && m.Text.Contains("full")) && !last.Any(m => m.Type == MsgType.Welcome),
            tag + h.MaxPlayers + " players are let in; the next Hello gets \"full\" (" + welcomed + " welcomed; " + string.Join(" ", last.Select(m => m.Type + ":" + m.Text).ToArray()) + ")");
        step(20);
        Check(net.Closed.Contains(30 + h.MaxPlayers) && Enumerable.Range(30, h.MaxPlayers).All(c => !net.Closed.Contains(c)) && h.Players.Count == h.MaxPlayers + 1, tag + "the refused one is closed after the deadline; the players stay (" + (net.Closed.Count - before) + " closed)");
        int lines = hg.Logs.Count(l => l.StartsWith("Co-op: dropped connection") || l.StartsWith("Co-op: refused"));
        Check(lines >= 3 && lines <= 8, tag + "refusals are logged, at most one line every 5 s (" + lines + " lines for 14 refusals)");
        h.Stop();
        return t;
    }

    /// <summary>Flow a (and d): a ready save every 30 s while the client orders its character every 0.5 s.</summary>
    static double SaveWhileOrdering(Profile p, double saveSeconds)
    {
        string tag = "a " + p.Name + (saveSeconds <= 0 ? " instant saves" : "") + ": ";
        LifeRig r = Rig(p, saveSeconds);
        r.H.AutoSendSaves = false; r.H.ReadySaveMinutes = 0.5; r.H.ReadySaveKeepMinutes = 0;   // a save every interval, story changed or not
        bool welcomed = r.Until(() => r.C.Welcomed, 10);
        r.H.Assign("u-amiri", r.C.LocalId);
        r.Step(3);
        int sent = 0, cancelled = 0, notMine = 0; string firstCancel = null;
        double next = 0;
        r.EachTick = () =>
        {
            if (r.C.OwnerOf("u-amiri") != r.C.LocalId) notMine++;
            if (r.T < next) return;
            next = r.T + 0.5; sent++;
            if (!r.C.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = (float)r.T }))
            { cancelled++; if (firstCancel == null) firstCancel = "t=" + r.T.ToString("0.0") + " " + r.C.LastVerdict; }
        };
        r.Step(120);
        r.EachTick = null;
        r.Step(3);
        int ran = r.HG.Executed.Count(c => c.UnitId == "u-amiri"), dropped = sent - cancelled - ran;
        Check(welcomed && r.HG.SavesStarted >= (saveSeconds > 0 ? 3 : 3), tag + "joined, and the host made its ready saves (" + r.HG.SavesStarted + ")");
        Check(cancelled == 0, tag + "none of the client's orders cancelled on the client during the host's saves (#42): " + cancelled + " of " + sent + (firstCancel != null ? ", first " + firstCancel : ""));
        Check(notMine == 0, tag + "the client owns its character throughout (#42): " + (notMine * LifeRig.Tick).ToString("0.0") + " s not");
        if (saveSeconds > 0) Check(dropped == 0, tag + "no order dropped on the host while it saves (#23): " + dropped + " of " + sent + " dropped");
        else Check(dropped == 0, tag + "with saves that take no time, no order is dropped (" + dropped + " of " + sent + "): the #23 count depends on the save window");
        Check(r.C.Phase == SessionPhase.InStep && r.LostLines == 0, tag + "in step at the end, and nobody counted as lost (" + r.C.Phase + ", " + r.LostLines + " lost lines)");
        r.Stop();
        return r.T;
    }

    /// <summary>Flow b (and d, e): the host travels; the client follows through the host's save.</summary>
    static double Travel(Profile p)
    {
        string tag = "b " + p.Name + ": ";
        LifeRig r = Rig(p);
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 15);
        r.Step(5);
        int pausesOn = r.HG.PausesOn, pausesOff = r.HG.PausesOff;
        r.ClientPhases.Clear(); r.ClientPhases.Add(r.C.Phase.ToString());
        // The client keeps ordering its character; the ones given while the host is already in the new area are marked.
        r.H.Assign("u-amiri", r.C.LocalId);
        double next = 0; int apartOrders = 0;
        r.EachTick = () =>
        {
            if (r.T < next) return;
            next = r.T + 0.5;
            bool apart = r.HG.AreaId == "Camp" && r.CG.AreaId != "Camp" && r.CG.InGame;
            if (apart) apartOrders++;
            r.C.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = apart ? 9999 : 1 });
        };
        r.HG.ChangeArea("Camp");
        r.Step(100);
        r.EachTick = null;
        int crossed = r.HG.Executed.Count(c => c.UnitId == "u-amiri" && c.X == 9999);
        var seq = r.ClientPhases;
        string shown = string.Join(" -> ", seq.ToArray());
        int iOther = seq.IndexOf("OtherArea");
        int iLoad = seq.FindIndex(Math.Max(0, iOther), x => x == "ReceivingSave" || x == "LoadingHostSave");
        int iSettle = iLoad < 0 ? -1 : seq.IndexOf("Settling", iLoad);
        int iStep = iSettle < 0 ? -1 : seq.IndexOf("InStep", iSettle);
        Check(joined && iOther > 0 && iLoad > iOther && iSettle > iLoad && iStep > iSettle && seq.Last() == "InStep" && r.CG.AreaId == "Camp" && r.CG.Loads == 1,
            tag + "the client goes OtherArea -> ReceivingSave/LoadingHostSave -> Settling -> InStep and loads once (" + shown + "; " + r.CG.Loads + " load, area " + r.CG.AreaId + ")");
        Check(!seq.Skip(Math.Max(0, iOther)).Take(Math.Max(0, iStep - iOther)).Contains("InStep"), tag + "never in step between leaving the area and settling in the new one (#42's second symptom)");
        Check(r.LongestInStepWhileApart < 2.0, tag + "never InStep while the areas differ for longer than a report takes (2 s): longest " + r.LongestInStepWhileApart.ToString("0.00") + " s");
        Check(crossed == 0, tag + "no order the client gave in the old area runs on the host in the new one (#36): " + crossed + " of " + apartOrders + " ran");
        int settled = 0;
        for (int i = 1; i < seq.Count; i++) if (seq[i] == "InStep" && seq[i - 1] == "Settling") settled++;
        Check(settled == 1, tag + "settling ends once for the one arrival (" + settled + ")");
        Check(r.HG.PausesOn - pausesOn == 1 && r.HG.PausesOff - pausesOff == 1 && !r.HG.Paused, tag + "the host pauses once while the client loads and unpauses once (" + (r.HG.PausesOn - pausesOn) + " on, " + (r.HG.PausesOff - pausesOff) + " off)");
        Check(r.LostLines == 0 && r.H.PlayerCount == 2, tag + "nobody counted as lost (" + r.LostLines + " lines, " + r.H.PlayerCount + " players)");
        r.Stop();
        return r.T;
    }

    /// <summary>
    /// Issue #187: the host travels into a fight; its game refuses to save for 60 s after arriving. With a save made in
    /// the loading screen (arrivalSave) the client loads that; without, it is told to follow after TravelWaitSeconds and
    /// changes area by itself, and the real save comes when the game allows it. Either way it arrives within a bound.
    /// </summary>
    static double TravelIntoFight(Profile p, bool arrivalSave)
    {
        string tag = "#187 " + (arrivalSave ? "save in the loading screen" : "no save possible") + " " + p.Name + ": ";
        LifeRig r = Rig(p);
        r.H.ReadySaveMinutes = 0;
        r.HG.ArrivalSaves = arrivalSave;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 15);
        r.Step(25);   // past the gap after the join's save
        int savesBefore = r.HG.SavesStarted, loadsBefore = r.CG.Loads;
        double hostArrived = -1, clientArrived = -1, next = 0;
        int enemyOrders = 0, enemyRunElsewhere = 0, enemyRunTogether = 0, executedSeen = r.CG.Executed.Count;
        string hostLineWhileWaiting = "", clientLineWhileWaiting = "";
        bool savedTooEarly = false;
        r.HG.DungeonStageValue = 3;   // as if "Camp" were a dungeon stage: its number goes with the travel note
        r.HG.ChangeArea("Camp");
        r.HG.CanSave = false;   // the party arrives in a fight
        r.EachTick = () =>
        {
            if (hostArrived < 0 && r.HG.InGame && r.HG.AreaId == "Camp") hostArrived = r.T;
            if (clientArrived < 0 && r.CG.InGame && r.CG.AreaId == "Camp") clientArrived = r.T;
            if (hostArrived >= 0 && r.T - hostArrived < 60 && r.HG.SavesStarted != savesBefore) savedTooEarly = true;
            if (hostArrived >= 0 && r.T - hostArrived >= 60) r.HG.CanSave = true;   // the fight is over
            if (hostArrived >= 0 && clientArrived < 0)
            {
                if (r.H.TravelNotice != "" && !hostLineWhileWaiting.Contains(r.H.TravelNotice)) hostLineWhileWaiting += (hostLineWhileWaiting == "" ? "" : " / ") + r.H.TravelNotice;
                if (r.C.TravelNotice != "" && !clientLineWhileWaiting.Contains(r.C.TravelNotice)) clientLineWhileWaiting += (clientLineWhileWaiting == "" ? "" : " / ") + r.C.TravelNotice;
            }
            for (int i = executedSeen; i < r.CG.Executed.Count; i++)
                if (r.CG.Executed[i].UnitId == "enemy-1") { if (r.CG.AreaId == r.HG.AreaId) enemyRunTogether++; else enemyRunElsewhere++; }
            executedSeen = r.CG.Executed.Count;
            if (r.T < next || hostArrived < 0) return;
            next = r.T + 0.25;
            enemyOrders++;
            r.H.OnLocalCommand("enemy-1", new CommandMsg { UnitId = "enemy-1", Kind = CommandKind.Move, HasPoint = true, X = 5 }, false);   // the fight: the host's enemies act
        };
        r.Step(130);
        r.EachTick = null;
        double took = clientArrived < 0 || hostArrived < 0 ? -1 : clientArrived - hostArrived;
        double bound = arrivalSave ? 3 + r.CG.LoadSeconds + 4 + p.HitchSeconds : r.H.TravelWaitSeconds + 3 + r.CG.LoadSeconds + 4 + 2 * p.HitchSeconds;
        Check(joined && took >= 0 && took <= bound, tag + "the client is in the host's area " + took.ToString("0.0") + " s after the host arrived (bound " + bound.ToString("0") + " s), while the game refuses to save for 60 s");
        Check(!savedTooEarly, tag + "the fake game made no save while it refused to");
        if (arrivalSave)
        {
            Check(r.H.ArrivalSavesSent == 1 && r.HG.ArrivalSavesMade == 1 && r.HG.SavesStarted == savesBefore && r.CG.Loads - loadsBefore == 1 && r.CG.Follows == 0 && r.H.TravelFollowsAsked == 0,
                tag + "the save made in the loading screen is sent, no second save is made and the client loads once (" + r.H.ArrivalSavesSent + " sent, " + (r.HG.SavesStarted - savesBefore) + " made after, " + (r.CG.Loads - loadsBefore) + " load, " + r.CG.Follows + " follows)");
            Check(r.HG.Logs.Any(l => l.Contains("sending the save made in the loading screen on arrival")), tag + "the host's log says which save was sent");
        }
        else
        {
            Check(r.CG.HostDungeonStage == 3, tag + "the host's dungeon stage came with the travel note and was handed to the client's game before it followed (" + r.CG.HostDungeonStage + "; switch dungeonkeep, a stage area used twice)");
            Check(r.H.TravelFollowsAsked == 1 && r.C.TravelFollowsDone == 1 && r.CG.Follows == 1, tag + "the client is told to follow once and changes area by itself once (" + r.H.TravelFollowsAsked + " asked, " + r.C.TravelFollowsDone + " done)");
            Check(hostLineWhileWaiting.Contains("C is still in the previous area") && hostLineWhileWaiting.Contains("C follows into Camp") && clientLineWhileWaiting.Contains("you stay here for a moment") && clientLineWhileWaiting.Contains("Following the host into Camp"),
                tag + "both sides had a line while waiting (host: '" + hostLineWhileWaiting + "'; client: '" + clientLineWhileWaiting + "')");
            Check(r.H.TravelSerial >= 2 && r.C.TravelSerial >= 2, tag + "the lines count up for the screen (waiting, then following): host " + r.H.TravelSerial + ", client " + r.C.TravelSerial);
            Check(r.HG.SavesStarted == savesBefore + 1 && r.CG.Loads - loadsBefore == 1, tag + "the real save is made once the game allows it and the client loads it (" + (r.HG.SavesStarted - savesBefore) + " save, " + (r.CG.Loads - loadsBefore) + " load)");
        }
        Check(r.C.Phase == SessionPhase.InStep && r.CG.AreaId == "Camp" && r.H.TravelNotice == "" && r.C.TravelNotice == "", tag + "in the end the client is in step in the host's area and no line is left (" + r.C.Phase + ", " + r.CG.AreaId + ", '" + r.H.TravelNotice + "', '" + r.C.TravelNotice + "')");
        Check(enemyOrders > 20 && enemyRunElsewhere == 0 && r.H.OrdersKeptFromOtherArea > 0 && enemyRunTogether > 0,
            tag + "the host's enemy orders are not sent to the client while it is elsewhere and are sent again once it is there (" + enemyOrders + " given, " + r.H.OrdersKeptFromOtherArea + " kept back, " + enemyRunElsewhere + " run elsewhere, " + enemyRunTogether + " run together)");
        int keptLines = r.HG.Logs.Count(l => l.Contains("are not sent to players in another area"));
        Check(keptLines >= 1 && keptLines <= 4 && !r.CG.Logs.Any(l => l.Contains("unknown unit")), tag + "one log line per 10 s about it on the host, none per order (" + keptLines + ")");
        Check(r.LostLines == 0 && r.H.PlayerCount == 2, tag + "nobody counted as lost (" + r.LostLines + " lines)");
        r.Stop();
        return r.T;
    }

    /// <summary>#187: no save in the loading screen and no known point (the host loaded... or an older game layer): as before, with a line on both sides.</summary>
    static double TravelIntoFightNoWay()
    {
        string tag = "#187 neither save nor point: ";
        LifeRig r = Rig(Profiles[0]);
        r.H.ReadySaveMinutes = 0;
        r.HG.PointKnown = false;
        r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 15);
        r.Step(25);
        int loads = r.CG.Loads;
        r.HG.ChangeArea("Camp"); r.HG.CanSave = false;
        r.Step(40);
        Check(r.CG.AreaId == "Oleg" && r.CG.Follows == 0 && r.H.TravelFollowsAsked == 0 && r.H.TravelNotice.Contains("stays in the previous area until the game lets the host save") && r.C.TravelNotice.Contains("You stay in this area"),
            tag + "the client stays, and both sides say why (host: '" + r.H.TravelNotice + "'; client: '" + r.C.TravelNotice + "')");
        r.HG.CanSave = true;
        r.Step(40);
        Check(r.CG.AreaId == "Camp" && r.CG.Loads == loads + 1 && r.C.Phase == SessionPhase.InStep && r.H.TravelNotice == "" && r.C.TravelNotice == "", tag + "the save comes when the game allows it, and the lines go (" + r.CG.AreaId + ", " + r.C.Phase + ")");
        // The follow switched off on the client: told, not done.
        FeatureSwitches.Set(FeatureSwitches.TravelFollow, false);
        try
        {
            r.HG.PointKnown = true;
            r.Step(25);
            r.HG.ChangeArea("Cave"); r.HG.CanSave = false;
            r.Step(40);
            Check(r.H.TravelFollowsAsked == 1 && r.CG.Follows == 0 && r.CG.AreaId == "Camp" && r.C.TravelNotice.Contains("switched off"), tag + "with 'follow the host' switched off the client stays and says so ('" + r.C.TravelNotice + "')");
        }
        finally { FeatureSwitches.Set(FeatureSwitches.TravelFollow, true); }
        r.Stop();
        return r.T;
    }

    /// <summary>Flow c (and d): the client is on a loading screen for 10 s while the host keeps playing.</summary>
    static double ClientLoads(Profile p)
    {
        string tag = "c " + p.Name + ": ";
        LifeRig r = Rig(p);
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 15);
        r.Step(5);
        double next = 0;
        r.EachTick = () => { if (r.T >= next) { next = r.T + 0.5; r.H.OnLocalCommand("u-main", new CommandMsg { UnitId = "u-main", Kind = CommandKind.Move, HasPoint = true, X = (float)r.T }); r.HG.Flags["f-" + (int)r.T] = "1"; } };
        r.CG.LoadFor(10);
        r.Step(10);
        int during = r.CG.Out("Execute", "ApplySnapshot", "ApplyFlags", "ApplyInventory", "ApplyEquipment", "TakeLoot");
        string calls = string.Join(", ", r.CG.CallsOut.Select(k => k.Key + "=" + k.Value).ToArray());
        r.Step(30);
        r.EachTick = null;
        r.Step(10);
        Check(joined && during == 0, tag + "no game call on the loading client (" + (calls == "" ? "none" : calls) + ")");
        Check(r.C.Phase == SessionPhase.InStep && r.LostLines == 0, tag + "in step afterwards, nobody lost (" + r.C.Phase + ", " + r.LostLines + " lost lines)");
        r.Stop();
        return r.T;
    }

    // ---------------------------------------------------------------- #258: a link slower than the snapshot stream

    /// <summary>A rig in a big fight whose host uploads at bytesPerSecond; snapshots handed to the link are counted.</summary>
    static LifeRig SlowRig(double bytesPerSecond, out LagTransport hostLink, out Func<int> snapshotsSent)
    {
        var r = new LifeRig(lagEachWay: 0.03, make: n => new BusyLifeGame(n));
        r.H.ReadySaveMinutes = 0; r.H.AutoSendSaves = false;
        hostLink = (LagTransport)r.H.Net;
        hostLink.BytesPerSecond = bytesPerSecond;
        int sent = 0;
        hostLink.Unreliable = payload => { if (payload.Length > 0 && payload[0] == (byte)MsgType.Snapshot) sent++; return false; };
        snapshotsSent = () => sent;
        return r;
    }

    /// <summary>
    /// At 125 KB/s up, a big fight's snapshots (about 140 KB/s) are more than the link carries. The host's priority queue
    /// to the client must stay bounded (snapshots are skipped while it is behind), a pause still arrives quickly, a
    /// client that is loading or in another area gets no snapshots, and the host says so in its log.
    /// </summary>
    static double SlowLinkFight()
    {
        // 2026-12-07: measures whole snapshots over a slow link; with "snapdelta" on (on by default since 2026-12-06)
        // most snapshots are small deltas, the link is never behind and the counter below (whole snapshots) sees few.
        bool delta = FeatureSwitches.On(FeatureSwitches.SnapDelta);
        FeatureSwitches.Set(FeatureSwitches.SnapDelta, false);
        try { return SlowLinkFightWhole(); }
        finally { FeatureSwitches.Set(FeatureSwitches.SnapDelta, delta); }
    }

    static double SlowLinkFightWhole()
    {
        string tag = "h slow link (#258): ";
        LagTransport link; Func<int> snaps;
        LifeRig r = SlowRig(125 * 1024, out link, out snaps);
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 30);
        int size = Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = r.HG.AreaId, Units = ((BusyLifeGame)r.HG).Snapshot(), HasClock = true }).Length;
        long most = 0;
        r.EachTick = () => most = Math.Max(most, link.PriorityBytesWaiting(1));
        r.Step(60);
        r.EachTick = null;
        Check(joined && size > 25 * 1024, tag + "joined; one snapshot is " + (size / 1024) + " KB, four a second are more than the 125 KB/s link");
        Check(most <= 2 * size + 16 * 1024, tag + "the priority queue to the client stays under two snapshots in a minute of fight (most " + (most / 1024) + " KB; it grew without end before)");
        int behind; r.H.SnapshotsHeld.TryGetValue("behind", out behind);
        Check(behind > 0 && r.HG.Logs.Any(l => l.Contains("snapshots not sent") && l.Contains("KB waiting")), tag + "snapshots are skipped while the link is behind (" + behind + "), and the log says so");
        double sentAt = r.T;
        r.HG.Paused = true;
        bool paused = r.Until(() => r.CG.Paused, 10);
        double delay = r.T - sentAt;
        Check(paused && delay < 1.0, tag + "a pause sent in the middle of the fight reaches the client in " + delay.ToString("0.00") + " s");
        r.HG.Paused = false; r.Until(() => !r.CG.Paused, 10);
        Check(r.LostLines == 0 && r.C.Phase == SessionPhase.InStep, tag + "nobody is lost and the client is in step (" + r.C.Phase + ")");

        // loading: none from the keep-alive that says so until it says it is back
        r.CG.LoadFor(10);
        r.Step(2.5);
        int before = snaps();
        r.Step(7);
        int whileLoading = snaps() - before;
        int loading; r.H.SnapshotsHeld.TryGetValue("loading", out loading);
        r.Step(5);
        Check(whileLoading == 0 && loading > 0, tag + "a client in a loading screen gets no snapshots (" + whileLoading + " sent, " + loading + " held back)");
        // another area: none while its keep-alive names another area; they start again once it is back
        ((FakeGame)r.CG).AreaId = "Elsewhere";
        r.Step(2.5);
        before = snaps();
        r.Step(5);
        int whileAway = snaps() - before;
        int away; r.H.SnapshotsHeld.TryGetValue("elsewhere", out away);
        ((FakeGame)r.CG).AreaId = r.HG.AreaId;
        r.Step(2.5);
        before = snaps();
        r.Step(5);
        int back = snaps() - before;
        Check(whileAway == 0 && away > 0 && back > 5, tag + "a client in another area gets none (" + whileAway + " sent, " + away + " held back), and they come again once it is back (" + back + " in 5 s)");
        r.Stop();
        return r.T;
    }

    /// <summary>
    /// The researcher's measurement on #258: a save handed out in a big fight over a slow upload. Before, at 125 KB/s
    /// not one save byte left in an hour (the priority lane was never empty); at 375 KB/s a 20 MB save took 86 s.
    /// </summary>
    static double SlowLinkSave(double bytesPerSecond, int megabytes, double limitSeconds)
    {
        string tag = "h slow link (#258), " + (int)(bytesPerSecond / 1024) + " KB/s, " + megabytes + " MB save in a big fight: ";
        LagTransport link; Func<int> snaps;
        LifeRig r = SlowRig(bytesPerSecond, out link, out snaps);
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 30);
        r.Step(10);
        var bytes = new byte[megabytes * 1024 * 1024]; new Random(megabytes).NextBytes(bytes);
        File.WriteAllBytes(Path.Combine(r.HG.SaveFolder, "Camp.zks"), bytes);
        bytes = null;
        int loadsBefore = r.CG.Loads;
        double started = r.T;
        r.H.SendLatestSave();
        bool loaded = r.Until(() => r.CG.Loads > loadsBefore, limitSeconds + 5);
        double took = r.T - started;
        int held; r.H.SnapshotsHeld.TryGetValue("save", out held);
        Check(joined && loaded && took <= limitSeconds, tag + "the client starts loading it within " + limitSeconds + " s (" + (loaded ? took.ToString("0.0") + " s" : "not within " + (limitSeconds + 5) + " s") + "; " + held + " snapshots held back for the save)");
        r.Until(() => r.C.Phase == SessionPhase.InStep && r.CG.InGame, 60);
        Check(r.LostLines == 0, tag + "nobody is lost (" + r.LostLines + " lost lines)");
        r.Stop();
        return r.T;
    }

    /// <summary>Flow e: a long pause. The session's timers run on real time, so checks go on while the game stands still
    /// (the "timers on game time" fault of 2026-11-27), and the unpause reaches the other copy.</summary>
    static double LongPause()
    {
        string tag = "e pause: ";
        LifeRig r = new LifeRig();
        r.H.ReadySaveMinutes = 0;
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 15);
        r.Step(5);
        r.CG.Paused = true;
        bool hostPaused = r.Until(() => r.HG.Paused, 3);
        r.Step(60);
        bool stillInStep = r.C.Phase == SessionPhase.InStep && r.HG.Paused && r.CG.Paused;
        r.HG.Paused = false;
        bool clientUnpaused = r.Until(() => !r.CG.Paused, 3);
        r.Step(5);
        Check(joined && hostPaused && stillInStep && clientUnpaused && r.LostLines == 0,
            tag + "the client's pause reaches the host, a minute paused stays in step with nobody lost, the host's unpause reaches the client (" + hostPaused + ", " + stillInStep + ", " + clientUnpaused + ", " + r.LostLines + " lost lines)");
        r.Stop();
        return r.T;
    }
}

/// <summary>Issue #107: a host-side in-memory transport that takes several connections. ManyClient.Drop() is a drop only
/// the client notices (its network went away): the host hears nothing more from that connection, and no Disconnected.</summary>
class ManyHost : ITransport
{
    public readonly Queue<NetEvent> In = new Queue<NetEvent>();
    public readonly Dictionary<int, ManyClient> Clients = new Dictionary<int, ManyClient>();
    int _next = 1;
    public int ConnectionCount { get { return Clients.Values.Count(c => c.Up); } }
    public void Poll() { }
    public bool TryDequeue(out NetEvent e) { if (In.Count > 0) { e = In.Dequeue(); return true; } e = null; return false; }
    public void Send(int conn, byte[] p) { ManyClient c; if (Clients.TryGetValue(conn, out c) && c.Up) c.In.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = 0, Data = (byte[])p.Clone() }); }
    public void Disconnect(int conn)
    {
        ManyClient c;
        if (!Clients.TryGetValue(conn, out c) || c.HostClosed) return;
        c.HostClosed = true;
        if (!c.Up) return;   // the client end is gone already: nobody to tell
        c.Up = false;
        c.In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = 0 });
        In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = conn });
    }
    public void Dispose() { }
    public ManyClient Connect()
    {
        var c = new ManyClient { Host = this, Conn = _next++ };
        Clients[c.Conn] = c;
        In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = c.Conn });
        c.In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 0 });
        return c;
    }
}

class ManyClient : ITransport
{
    public ManyHost Host; public int Conn; public bool Up = true, HostClosed;
    public readonly Queue<NetEvent> In = new Queue<NetEvent>();
    public int ConnectionCount { get { return Up ? 1 : 0; } }
    public void Poll() { }
    public bool TryDequeue(out NetEvent e) { if (In.Count > 0) { e = In.Dequeue(); return true; } e = null; return false; }
    public void Send(int conn, byte[] p) { if (Up) Host.In.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = Conn, Data = (byte[])p.Clone() }); }
    public void Disconnect(int conn)
    {
        if (!Up) return;
        Up = false;
        if (!HostClosed) Host.In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = Conn });
        In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = 0 });
    }
    public void Dispose() { Disconnect(0); }
    /// <summary>A cable pull on the client's side: the client notices at once, the host hears nothing.</summary>
    public void Drop() { if (!Up) return; Up = false; In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = 0 }); }
}

/// <summary>Issue #107 (and candidate 2 of #114): a reconnect that reaches the host before the host has noticed the drop.</summary>
static class QuickReconnectTest
{
    sealed class Rig
    {
        public readonly LifeGame HG = new LifeGame("qr-h") { SaveSeconds = 6, LoadSeconds = 5 };
        public readonly Session H;
        public readonly ManyHost Hub = new ManyHost();
        public readonly List<Session> All = new List<Session>();
        public readonly Dictionary<Session, LifeGame> Games = new Dictionary<Session, LifeGame>();
        public double T;
        public Rig() { H = new Session(HG) { AutoSendSaves = false, ReadySaveMinutes = 0 }; H.StartHost(Hub, "H", "hosting"); All.Add(H); }
        public Session Client(string game, string name, string key, bool reconnects, out Func<ManyClient> link)
        {
            var g = new LifeGame(game) { SaveSeconds = 6, LoadSeconds = 5 };
            var s = new Session(g) { PlayerKey = key };
            Games[s] = g;
            ManyClient cur = Hub.Connect();
            Func<ITransport> again = () => { cur = Hub.Connect(); return cur; };
            s.Join(cur, name, "joining", reconnects ? again : null, "mem");
            link = () => cur;
            All.Add(s);
            return s;
        }
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.02) { LifeGame.Clock += 0.02; T += 0.02; foreach (Session s in All) s.Update(0.02f); } }
        public bool Until(Func<bool> done, double seconds) { double end = T + seconds; while (!done() && T < end) Step(0.1); return done(); }
        public string Names { get { return string.Join(",", H.Players.Select(p => p.Id + "=" + p.Name).ToArray()); } }
    }

    public static double Run(Action<bool, string> Check)
    {
        double simulated = 0;
        var hello = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Ann", Area = "Oleg", PlayerKey = "k", HasFingerprint = true, RejoinOf = 7 }));
        var first = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Ann", Area = "Oleg", PlayerKey = "k", HasFingerprint = true }));
        var bare = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Ann", RejoinOf = 3 }));
        Check(hello.RejoinOf == 7 && hello.PlayerKey == "k" && first.RejoinOf == 0 && first.PlayerKey == "k" && bare.RejoinOf == 3 && bare.PlayerKey == "",
            "#107 Hello: the old player id of a reconnect travels last, a first join sends none (" + hello.RejoinOf + ", " + first.RejoinOf + ", " + bare.RejoinOf + ")");

        foreach (bool duringSave in new[] { false, true })
        {
            // The client's side drops; it reconnects 2 s later, long before the host's 6 s / 45 s / 300 s limits.
            string tag = "#107 quick reconnect" + (duringSave ? " during a host save: " : ": ");
            var r = new Rig(); Func<ManyClient> link;
            Session c = r.Client("qr-c", "Cleo", "steam-9", true, out link);
            bool joined = r.Until(() => c.Welcomed, 10);
            r.H.Assign("u-amiri", c.LocalId); r.Step(2);
            int firstId = c.LocalId;
            bool had = c.OwnerOf("u-amiri") == firstId;
            bool heldOrder = false;
            int sameAreaBefore = r.HG.Logs.Count(l => l.Contains("joined, already in this area")), loadsBefore = r.Games[c].Loads, savesBefore = r.HG.SavesStarted + (duringSave ? 1 : 0);
            if (duringSave)
            {
                r.HG.BeginSave(); r.Step(0.5);
                // #162: an order given during the save is held on the host for the connection that is about to be replaced
                heldOrder = c.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = 77 });
                r.Step(0.3);
                heldOrder &= r.H.HeldWhileSavingCount == 1;
            }
            var inArea = new List<int>();
            r.H.JoinedInArea += id => inArea.Add(id);   // switch "rejoinunits": the game layer sends the units made meanwhile
            int wc = c.WelcomeCount;
            link().Drop();
            r.Step(1);
            bool noticed = c.Rejoining && r.H.Players.Count == 2;
            bool back = r.Until(() => c.Welcomed && c.WelcomeCount > wc, 10);
            r.Step(3);
            Check(joined && had && noticed && back, tag + "only the client notices the drop, and it is back in within seconds (" + joined + ", " + had + ", " + noticed + ", " + back + ")");
            Check(r.H.Players.Count == 2 && r.H.Players.Count(p => p.Name == "Cleo") == 1 && !r.H.Players.Any(p => p.Name == "Cleo 2"),
                tag + "the host lists the player once, under the same name (" + r.Names + ")");
            Check(r.H.OwnerOf("u-amiri") == c.LocalId && c.OwnerOf("u-amiri") == c.LocalId, tag + "their character is theirs again at once (owner " + r.H.OwnerOf("u-amiri") + ", player " + c.LocalId + ")");
            if (duringSave)
            {
                bool ran = r.Until(() => r.HG.Executed.Any(x => x.UnitId == "u-amiri" && x.X == 77), 12);
                Check(heldOrder && ran && r.H.HeldWhileSavingCount == 0 && r.H.HeldDropped == 0 && r.H.HeldReplayed == 1,
                    tag + "#162: the order held for the replaced connection is carried out for the same player on the new one (held " + heldOrder + ", ran " + ran + ", replayed " + r.H.HeldReplayed + ", dropped " + r.H.HeldDropped + ")");
                Check(r.HG.Logs.Any(l => l.StartsWith("Co-op: held 1 order(s) from Cleo while the host saved; replayed 1")) && !r.HG.Logs.Any(l => l.Contains("order(s) from Player ")),
                    tag + "#162: and the log counts it once, under the player's name");
            }
            Check(r.Games[c].Loads == loadsBefore && r.HG.SavesStarted == savesBefore && r.HG.Logs.Count(l => l.Contains("joined, already in this area")) == sameAreaBefore + 1 && !r.H.HandoffPending,
                tag + "#162: back from the same area, the player is sent no save and loads nothing (" + (r.Games[c].Loads - loadsBefore) + " loads, " + (r.HG.SavesStarted - savesBefore) + " extra saves, save asked for: " + r.H.HandoffPending + "; rescue saves on the client " + c.RescueSavesMade + (c.RescueBusy ? " and one being written" : "") + ")");
            Check(inArea.Count == 1 && inArea[0] == c.LocalId, tag + "the host's game layer is told once that this player came back in its area (" + string.Join(",", inArea.Select(x => x.ToString()).ToArray()) + ", player " + c.LocalId + ")");
            r.HG.Executed.Clear();
            bool ordered = c.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = 99 });
            r.Step(8);
            Check(ordered && r.HG.Executed.Any(x => x.UnitId == "u-amiri" && x.X == 99), tag + "and an order for it runs on the host (" + ordered + ", " + r.HG.Executed.Count + " executed)");
            Check(!c.LeaveNotice.Contains("as before"), tag + "the client's notice promises nothing the host has not done (" + c.LeaveNotice + ")");
            r.Step(60);
            Check(r.H.Players.Count == 2 && r.H.OwnerOf("u-amiri") == c.LocalId && c.Welcomed, tag + "a minute later nothing has changed (" + r.Names + ")");
            foreach (Session s in r.All) s.Stop();
            simulated += r.T;
        }

        {
            // An older build's reconnect names no old player: it is first taken for a second copy, and adopted as the same
            // player once the old connection is dropped without ever having spoken again.
            string tag = "#107 quick reconnect by a build that does not say so: ";
            var r = new Rig(); Func<ManyClient> link, link2;
            Session c = r.Client("qr-old", "Cleo", "steam-9", false, out link);
            r.Until(() => c.Welcomed, 10);
            r.H.Assign("u-amiri", c.LocalId); r.Step(2);
            link().Drop(); r.Step(0.1); r.All.Remove(c);
            Session c2 = r.Client("qr-old2", "Cleo", "steam-9", false, out link2);
            r.Until(() => c2.Welcomed, 10); r.Step(2);
            Check(c2.Welcomed && r.H.Players.Count == 3 && r.H.OwnerOf("u-amiri") != c2.LocalId, tag + "taken for a second copy at first, as before (" + r.Names + ")");
            r.Step(50);
            Check(r.H.Players.Count == 2 && r.H.Players.Any(p => p.Id == c2.LocalId && p.Name == "Cleo"), tag + "when the silent old connection is dropped, one player is left, under the old name (" + r.Names + ")");
            Check(r.H.OwnerOf("u-amiri") == c2.LocalId && c2.OwnerOf("u-amiri") == c2.LocalId, tag + "and the characters go to them, not to the host (owner " + r.H.OwnerOf("u-amiri") + ", player " + c2.LocalId + ")");
            foreach (Session s in r.All) s.Stop();
            simulated += r.T;
        }

        {
            // Two live copies with the same name and key (two test copies on one account) stay two players.
            string tag = "#107 two live copies: ";
            var r = new Rig(); Func<ManyClient> la, lb;
            Session a = r.Client("qr-a", "Eli", "k1", true, out la);
            r.Until(() => a.Welcomed, 10);
            r.H.Assign("u-amiri", a.LocalId); r.Step(1);
            Session b = r.Client("qr-b", "Eli", "k1", true, out lb);
            r.Until(() => b.Welcomed, 10); r.Step(20);
            Check(r.H.Players.Count == 3 && r.H.OwnerOf("u-amiri") == a.LocalId && r.H.Players.Any(p => p.Name == "Eli 2"), tag + "the second does not push the first out (" + r.Names + ")");
            int aId = a.LocalId, aWc = a.WelcomeCount;
            r.All.Remove(a); la().Drop();   // the first copy freezes for good: silent, no goodbye
            r.Step(50);
            Check(r.H.Players.Count == 2 && r.H.OwnerOf("u-amiri") == Session.HostId && r.H.Players.Any(p => p.Name == "Eli 2"),
                tag + "when the first later goes silent, its character returns to the host, not to the other copy (" + r.Names + ", owner " + r.H.OwnerOf("u-amiri") + ")");
            // the first wakes up and reconnects; then the second copy's own quick reconnect replaces only itself
            r.All.Add(a); r.Until(() => a.Welcomed && a.WelcomeCount > aWc, 10); r.Step(2);   // it wakes up, sees the dead link, reconnects
            bool aBack = a.Welcomed && r.H.OwnerOf("u-amiri") == a.LocalId && a.WelcomeCount > aWc;
            int bWc = b.WelcomeCount;
            lb().Drop(); r.Until(() => b.Welcomed && b.WelcomeCount > bWc, 10); r.Step(3);
            Check(aBack && r.H.Players.Count == 3 && r.H.Players.Any(p => p.Id == a.LocalId) && r.H.Players.Any(p => p.Id == b.LocalId) && r.H.OwnerOf("u-amiri") == a.LocalId,
                tag + "the first copy rejoins and gets it back; the second's quick reconnect replaces only its own old connection (" + aBack + ", " + r.Names + ")");
            foreach (Session s in r.All) s.Stop();
            simulated += r.T;
        }

        {
            // #114 candidate 2: with the session full, the quick reconnect is not refused "session full" (which ends reconnecting for good).
            string tag = "#114.2 full session: ";
            var r = new Rig(); r.H.MaxPlayers = 1; Func<ManyClient> link, l2;
            Session c = r.Client("qr-full", "Cleo", "steam-9", true, out link);
            r.Until(() => c.Welcomed, 10);
            r.H.Assign("u-linzi", c.LocalId); r.Step(2);
            int wc = c.WelcomeCount;
            link().Drop();
            bool back = r.Until(() => c.Welcomed && c.WelcomeCount > wc, 10); r.Step(2);
            Check(back && r.H.Players.Count == 2 && r.H.OwnerOf("u-linzi") == c.LocalId && !r.HG.Logs.Any(l => l.Contains("session is full")),
                tag + "a quick reconnect takes its own old place (" + back + ", " + r.Names + ")");
            Session extra = r.Client("qr-extra", "Dana", "steam-10", false, out l2);
            r.Step(3);
            Check(!extra.Welcomed && r.H.Players.Count == 2, tag + "and a stranger is still refused (" + r.Names + ")");
            foreach (Session s in r.All) s.Stop();
            simulated += r.T;
        }
        return simulated;
    }
}

/// <summary>#68 candidate 1: a client whose loading screen ends while it is not let in (between Connected and Welcome).
/// SyncPause does not count that as an arrival; this shows it costs nothing: losing the host (StopFor) already forgot the
/// save being loaded, so the client does not stay "loading the host's save" and the host waits for no Ready.</summary>
static class ArrivalBeforeWelcomeTest
{
    public static double Run(Action<bool, string> check)
    {
        string tag = "#68.1 a load that ends between a reconnect and its Welcome: ";
        var hg = new LifeGame("aw-h") { SaveSeconds = 0, LoadSeconds = 5 };
        var cg = new LifeGame("aw-c") { SaveSeconds = 0, LoadSeconds = 5 };
        var hub = new ManyHost();
        var h = new Session(hg) { AutoSendSaves = false, ReadySaveMinutes = 0 };
        h.StartHost(hub, "H", "hosting");
        ManyClient cur = hub.Connect();
        Func<ITransport> again = () => { cur = hub.Connect(); return cur; };
        var c = new Session(cg) { PlayerKey = "steam-5" };
        c.Join(cur, "Cleo", "joining", again, "mem");
        double t = 0;
        Action<double, bool> step = (secs, hostToo) => { for (double e = 0; e < secs; e += 0.02) { LifeGame.Clock += 0.02; t += 0.02; if (hostToo) h.Update(0.02f); c.Update(0.02f); } };
        Func<Func<bool>, double, bool> until = (done, secs) => { for (double e = 0; e < secs && !done(); e += 0.1) step(0.1, true); return done(); };
        bool joined = until(() => c.Welcomed, 10); step(2, true);
        hg.BeginSave(); h.SendLatestSave();
        bool loading = until(() => c.Phase == SessionPhase.LoadingHostSave && !cg.InGame, 10);
        int wc = c.WelcomeCount;
        cur.Drop();                    // the client's link goes while its game is in the loading screen of the host's save
        step(8, false);                // the host is held up (a hitch, a slow link): the load ends before the reconnect's Welcome
        bool outBeforeWelcome = cg.InGame && c.Rejoining && !c.Welcomed;
        bool back = until(() => c.Welcomed && c.WelcomeCount > wc, 10);
        step(30, true);
        check(joined && loading && outBeforeWelcome && back, tag + "set up: joined, loading the host's save, back in the game before the Welcome, then let in again ("
            + joined + ", " + loading + ", " + outBeforeWelcome + ", " + back + ")");
        check(c.Phase == SessionPhase.InStep, tag + "30 s after the Welcome the client is in step, not still loading the host's save (phase " + c.Phase + ")");
        check(!h.HandoffPending, tag + "the host waits for no Ready from the old connection (handoff pending: " + h.HandoffPending + ")");
        h.Stop(); c.Stop();
        return t;
    }
}

/// <summary>Issue #1: the save kept ready is not replaced while it is still current, and a slow save spaces the next one out.</summary>
static class ReadySpacingTest
{
    sealed class Rig
    {
        public readonly LifeGame HG = new LifeGame("rs-h") { SaveSeconds = 0.2, LoadSeconds = 1 }, CG = new LifeGame("rs-c") { SaveSeconds = 0.2, LoadSeconds = 1 };
        public readonly Session H, C;
        public double T;
        public Rig(double minutes, double keepMinutes, double costFactor)
        {
            H = new Session(HG) { AutoSendSaves = false, ReadySaveMinutes = minutes, ReadySaveKeepMinutes = keepMinutes, ReadySaveCostFactor = costFactor, ReadySaveClock = () => LifeGame.Clock };
            C = new Session(CG);
            var hub = new ManyHost();
            H.StartHost(hub, "H", "hosting");
            C.Join(hub.Connect(), "Cleo", "joining", null, "mem");
            Until(() => C.Welcomed, 10); Step(1);
        }
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) { LifeGame.Clock += 0.05; T += 0.05; H.Update(0.05f); C.Update(0.05f); } }
        public bool Until(Func<bool> done, double seconds) { double end = T + seconds; while (!done() && T < end) Step(0.1); return done(); }
        public void Stop() { C.Stop(); H.Stop(); }
    }

    public static double Run(Action<bool, string> Check)
    {
        double simulated = 0;
        Check(Session.ReadySaveGap(600, 4, 150) == 600 && Session.ReadySaveGap(600, 8, 150) == 1200 && Session.ReadySaveGap(600, 60, 150) == 1800 && Session.ReadySaveGap(600, 0, 150) == 600 && Session.ReadySaveGap(600, 8, 0) == 600 && Session.ReadySaveGap(0, 8, 150) == 0,
            "#1 spacing rule: the interval; longer after a slow save (150 x what it took); at most three intervals");

        {
            // every minute, kept up to 4 minutes while the story stands still
            var r = new Rig(1, 4, 150);
            int atJoin = r.HG.SavesStarted;
            bool first = r.Until(() => r.H.ReadySavesMade == 1, 90); r.Step(1);
            double firstAt = r.T;
            r.Step(150);
            Check(first && atJoin == 0 && r.HG.SavesStarted == 1 && r.H.ReadySavesSkipped >= 3 && r.HG.Logs.Count(l => l.Contains("the save kept ready is still current")) == 1,
                "#1: with the story unchanged the save kept ready is not made again every interval (" + r.HG.SavesStarted + " save(s) in " + (int)r.T + " s, " + r.H.ReadySavesSkipped + " skipped, said once)");
            Check(r.HG.Logs.Any(l => l.Contains("a co-op save is kept ready") && l.Contains("saving took 0.2 s")) && Math.Abs(r.H.LastReadySaveSeconds - 0.2) < 0.11, "#1: the log says how long the save took (" + r.H.LastReadySaveSeconds.ToString("0.00") + " s)");
            r.HG.Digest["units.dead"] = "wolf"; r.CG.Digest["units.dead"] = "wolf";   // the story moves on, on both copies
            double changedAt = r.T;
            bool second = r.Until(() => r.H.ReadySavesMade == 2, 45);
            Check(second && r.T - changedAt <= 35, "#1: once the story has moved on a fresh one is made at the next look (" + (r.T - changedAt).ToString("0") + " s later)");
            double secondAt = r.T;
            bool third = r.Until(() => r.H.ReadySavesMade == 3, 400);
            Check(third && r.T - secondAt >= 235 && r.T - secondAt <= 275, "#1: a save kept ready is replaced when it is 4 min old even with the story unchanged (" + (r.T - secondAt).ToString("0") + " s)");
            int before = r.HG.SavesStarted;
            bool asked = r.H.MakeReadySaveNow() && r.Until(() => r.HG.SavesStarted == before + 1, 10);
            Check(asked, "#1: a ready save that is asked for (bot, window) is made even when the one kept is current");
            Check(r.CG.Loads == 0 && r.C.Phase == SessionPhase.InStep, "#1: the client loaded nothing and is in step throughout (" + r.CG.Loads + ", " + r.C.Phase + ")");
            r.Stop(); simulated += r.T;
        }
        {
            // a slow save (1 s at a 1 min interval): the next comes 150 s later, not 60
            var r = new Rig(1, 0, 150);
            r.HG.SaveSeconds = 1;
            r.Until(() => r.H.ReadySavesMade == 1, 90);
            double firstAt = r.T;
            bool second = r.Until(() => r.H.ReadySavesMade == 2, 400);
            Check(second && r.T - firstAt >= 148 && r.T - firstAt <= 160 && r.HG.Logs.Any(l => l.Contains("saving took 1.0 s, so the next one is due in 2.5 min instead of 1")),
                "#1: after a save that took 1 s the next ready save comes 150 s later instead of 60 (" + (r.T - firstAt).ToString("0") + " s)");
            r.Stop(); simulated += r.T;
        }
        {
            // both rules off: one every interval, as before
            var r = new Rig(1, 0, 0);
            r.HG.SaveSeconds = 1;
            r.Until(() => r.H.ReadySavesMade == 1, 90);
            double firstAt = r.T;
            bool second = r.Until(() => r.H.ReadySavesMade == 2, 400);
            Check(second && r.T - firstAt >= 58 && r.T - firstAt <= 66, "#1: with both rules off a ready save is made every interval, as before (" + (r.T - firstAt).ToString("0") + " s)");
            r.Stop(); simulated += r.T;
        }
        return simulated;
    }
}

/// <summary>An in-memory link whose bulk lane carries only BulkPerPoll bytes per frame and reports what waits (#154),
/// so the host's pacing against MaxBulkQueuedBytes is exercised. Payloads are handed over without a copy.</summary>
class PacedLink : ITransport, ISendLanes
{
    public PacedLink Other; public int OtherConn; public bool Up = true; public long BulkPerPoll = 512 * 1024;
    public readonly Queue<NetEvent> In = new Queue<NetEvent>();
    readonly Queue<byte[]> _bulk = new Queue<byte[]>(); long _bulkBytes;
    public int ConnectionCount { get { return Up ? 1 : 0; } }
    public void Poll()
    {
        long budget = BulkPerPoll;
        while (Up && _bulk.Count > 0 && budget > 0) { byte[] p = _bulk.Dequeue(); _bulkBytes -= p.Length; budget -= p.Length; Deliver(p); }
    }
    void Deliver(byte[] payload) { Other.In.Enqueue(new NetEvent { Kind = NetEventKind.Data, ConnId = OtherConn, Data = payload }); }
    public bool TryDequeue(out NetEvent e) { if (In.Count > 0) { e = In.Dequeue(); return true; } e = null; return false; }
    public void Send(int conn, byte[] payload) { if (Up) Deliver(payload); }
    public void SendBulk(int conn, byte[] payload) { if (!Up) return; _bulk.Enqueue(payload); _bulkBytes += payload.Length; }
    public long BulkBytesWaiting(int conn) { return _bulkBytes; }
    public void Disconnect(int conn)
    {
        if (!Up) return;
        Up = false; Other.Up = false; _bulk.Clear(); _bulkBytes = 0;
        Other.In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = OtherConn });
        In.Enqueue(new NetEvent { Kind = NetEventKind.Disconnected, ConnId = Other.OtherConn });
    }
    public void Dispose() { Disconnect(0); }
    public static PacedLink[] Pair()
    {
        var h = new PacedLink(); var c = new PacedLink();
        h.Other = c; c.Other = h; h.OtherConn = 0; c.OtherConn = 1;
        h.In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 1 });
        c.In.Enqueue(new NetEvent { Kind = NetEventKind.Connected, ConnId = 0 });
        return new[] { h, c };
    }
}

/// <summary>Issue #154: the save handoff streams the file (the host reads a piece when the lane has room, the client
/// writes each piece to the .part file) instead of holding the save several times in memory. No ports.</summary>
static class SavestreamTest
{
    static Action<bool, string> Check;
    static readonly System.Reflection.MethodInfo AllocatedBytes = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
    static long Allocated() { return AllocatedBytes != null ? (long)AllocatedBytes.Invoke(null, null) : 0; }

    class Rig
    {
        public FakeGame HG = new FakeGame("h"), CG = new FakeGame("c");
        public Session H, C; public PacedLink[] Pair = PacedLink.Pair();
        public long HostPeak, ClientPeak, HostTotal, ClientTotal; public double HostWorstMs, ClientWorstMs; public int Frames;
        public Rig()
        {
            FeatureSwitches.FilePath = null; FeatureSwitches.SetAll(true);
            H = new Session(HG) { AutoSendSaves = false }; C = new Session(CG);
            H.StartHost(Pair[0], "H", "hosting"); C.Join(Pair[1], "Cleo", "joining");
            Step(20, () => C.Welcomed); Step(2, null);
        }
        public void Step(double seconds, Func<bool> done)
        {
            var w = new System.Diagnostics.Stopwatch();
            for (double t = 0; t < seconds && (done == null || !done()); t += 1 / 60.0)
            {
                long a = Allocated(); w.Restart(); H.Update(1 / 60f); double hms = w.Elapsed.TotalMilliseconds;
                long b = Allocated(); w.Restart(); C.Update(1 / 60f); double cms = w.Elapsed.TotalMilliseconds;
                long c = Allocated();
                HostPeak = Math.Max(HostPeak, b - a); ClientPeak = Math.Max(ClientPeak, c - b); HostTotal += b - a; ClientTotal += c - b;
                HostWorstMs = Math.Max(HostWorstMs, hms); ClientWorstMs = Math.Max(ClientWorstMs, cms); Frames++;
            }
        }
        public void Measure() { HostPeak = ClientPeak = HostTotal = ClientTotal = 0; HostWorstMs = ClientWorstMs = 0; Frames = 0; }
        public string Got { get { return Path.Combine(CG.SaveFolder, Session.ReceivedSaveFile); } }
        public bool PartLeft { get { return Directory.GetFiles(CG.SaveFolder).Any(f => f.EndsWith(".part")); } }
        public string WriteSave(string name, int bytes, int seed)
        {
            var data = new byte[bytes]; new Random(seed).NextBytes(data);
            string path = Path.Combine(HG.SaveFolder, name); File.WriteAllBytes(path, data); return path;
        }
        public void Stop() { C.Stop(); H.Stop(); }
    }

    static string Sha(string path)
    {
        using (var sha = System.Security.Cryptography.SHA1.Create()) using (var f = File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(f));
    }

    public static double Run(Action<bool, string> check)
    {
        Check = (ok, what) => check(ok, "savestream: " + what);
        // 2026-12-07: these measure the streamed whole-file path (#258). With "savedelta" on (on by default since
        // 2026-12-06) the host reads the save into memory in one frame instead (see PartsPlan): not what is measured here.
        bool parts = FeatureSwitches.On(FeatureSwitches.SaveParts);
        FeatureSwitches.Set(FeatureSwitches.SaveParts, false);
        try { Wire(); Big(); HostGoes(); Replaced(); RecipientGoes(); FileChanges(); }
        finally { FeatureSwitches.Set(FeatureSwitches.SaveParts, parts); }
        return 0;
    }

    static void Wire()
    {
        bool same = true;
        foreach (int n in new[] { 0, 1, 1000, Protocol.SaveChunkBytes })
        {
            var data = new byte[n]; new Random(n).NextBytes(data);
            byte[] a = Protocol.Encode(new Message { Type = MsgType.SaveChunk, Bytes = data });
            byte[] b = Protocol.EncodeSaveChunk(new MemoryStream(data), n);
            same &= a.SequenceEqual(b) && b.Length == n + Protocol.SaveChunkHeaderBytes && Protocol.Decode(b).Bytes.SequenceEqual(data);
        }
        Check(same, "a piece read straight from the file is byte for byte the SaveChunk message as before");
        {
            bool view = true; string why = "";
            foreach (int n in new[] { 0, 1, 1000, Protocol.SaveChunkBytes })
            {
                byte[] data = new byte[n]; new Random(n + 3).NextBytes(data);
                byte[] packet = Protocol.Encode(new Message { Type = MsgType.SaveChunk, Bytes = data });
                Message v = Protocol.DecodeSaveChunkView(packet), c = Protocol.Decode(packet);
                bool ok = v.Type == MsgType.SaveChunk && ReferenceEquals(v.Bytes, packet) && v.PieceLength == n && c.PieceLength == n && c.BytesCount == -1
                    && v.Bytes.Skip(v.BytesOffset).Take(v.PieceLength).SequenceEqual(c.Bytes);
                if (!ok) { view = false; why += " n=" + n; }
            }
            Check(view, "a received SaveChunk can be read in place (no copy of the piece): same piece as Decode gives" + why);
            byte[] good = Protocol.Encode(new Message { Type = MsgType.SaveChunk, Bytes = new byte[100] });
            Func<byte[], bool> refused = d => { try { Protocol.DecodeSaveChunkView(d); return false; } catch (System.IO.InvalidDataException) { return true; } };
            byte[] cut = good.Take(good.Length - 1).ToArray();
            byte[] huge = (byte[])good.Clone(); huge[4] = 0x7f;
            byte[] negative = (byte[])good.Clone(); negative[4] = 0x80;
            Check(refused(cut) && refused(huge) && refused(negative) && refused(new byte[] { (byte)MsgType.SaveChunk }) && refused(new byte[] { (byte)MsgType.Ready, 0, 0, 0, 0 }), "the in-place read refuses what Decode refuses: a cut piece, a count out of range, a short packet, another type");
        }
        bool threw = false;
        try { Protocol.EncodeSaveChunk(new MemoryStream(new byte[10]), 11); } catch (EndOfStreamException) { threw = true; }
        Check(threw, "a file that ends early is an error, not a short piece");
    }

    /// <summary>A 20 MB save: intact on the client, and neither copy allocates more than a few pieces in any one frame.</summary>
    static void Big()
    {
        const int size = 20 * 1024 * 1024 + 12345;
        var r = new Rig();
        try
        {
            r.C.AutoLoadSaves = false;   // the stand-in game's load reads the whole file into memory; the real load is the game's own
            string path = r.WriteSave("Big.zks", size, 7);
            File.WriteAllBytes(r.Got, new byte[] { 9 });   // a stale earlier transfer gets replaced
            r.Step(1, null); r.Measure();
            long gcBefore = GC.CollectionCount(2);
            {   // the call that starts the handoff counts as a host frame (before #154 it read and encoded the whole save)
                long a0 = Allocated(); var w0 = System.Diagnostics.Stopwatch.StartNew();
                r.H.SendLatestSave();
                r.HostWorstMs = w0.Elapsed.TotalMilliseconds; r.HostPeak = r.HostTotal = Allocated() - a0;
            }
            r.Step(60, () => r.C.SaveNotice.StartsWith("Received"));
            r.Step(1, null);
            Check(File.Exists(r.Got) && new FileInfo(r.Got).Length == size && Sha(r.Got) == Sha(path), "a 20 MB save arrives intact (" + r.C.SaveNotice + ")");
            Check(!r.PartLeft && Directory.GetFiles(r.CG.SaveFolder).Length == 1, "no partial file is left on the client");
            Check(r.H.SaveNotice.StartsWith("Sent") && !r.H.HandoffPending, "the host ends at 'Sent' and waits for nothing (" + r.H.SaveNotice + ")");
            Console.WriteLine("info [savestream] 20 MB save over " + r.Frames + " frames: host allocated " + (r.HostTotal / 1048576.0).ToString("0.0") + " MB in all, at most " + (r.HostPeak / 1024) + " KB in one frame, longest frame " + r.HostWorstMs.ToString("0.0")
                + " ms; client " + (r.ClientTotal / 1048576.0).ToString("0.0") + " MB in all, at most " + (r.ClientPeak / 1024) + " KB in one frame, longest frame " + r.ClientWorstMs.ToString("0.0") + " ms; gen-2 collections " + (GC.CollectionCount(2) - gcBefore));
            if (AllocatedBytes != null)
            {
                // Before #154: about 80 MB on the host in the one frame the save was ready, and 20 MB or more in the client's last frame.
                Check(r.HostPeak < 1024 * 1024, "the host allocates under 1 MB in any one frame (" + (r.HostPeak / 1024) + " KB; it was four times the save)");
                Check(r.ClientPeak < 1024 * 1024, "the client allocates under 1 MB in any one frame (" + (r.ClientPeak / 1024) + " KB; its last frame held the whole save)");
                Check(r.HostTotal < size * 3L / 2 && r.ClientTotal < size * 3L / 2, "in all, each copy allocates under 1.5 times the save (host " + (r.HostTotal / 1048576) + " MB, client " + (r.ClientTotal / 1048576) + " MB; it was 4 and 5 times)");
            }
            Check(r.HostWorstMs < 100 && r.ClientWorstMs < 100, "no frame of the handoff takes 100 ms in the session code (host " + r.HostWorstMs.ToString("0.0") + " ms, client " + r.ClientWorstMs.ToString("0.0") + " ms)");
            // and with the automatic load, a small one
            r.C.AutoLoadSaves = true;
            string small = r.WriteSave("Small.zks", 700 * 1024, 8);
            r.H.SendLatestSave(); r.Step(20, () => r.CG.Loads > 0); r.Step(1, null);
            Check(r.CG.Loads == 1 && r.CG.LoadedBytes != null && r.CG.LoadedBytes.SequenceEqual(File.ReadAllBytes(small)), "a following save is stored over it and loaded");
        }
        finally { r.Stop(); }
    }

    static void HostGoes()
    {
        var r = new Rig();
        try
        {
            r.Pair[0].BulkPerPoll = 300 * 1024;
            r.WriteSave("Big.zks", 6 * 1024 * 1024, 9);
            r.H.SendLatestSave();
            r.Step(5, () => r.C.SaveNotice.Contains("%"));
            bool partThere = r.PartLeft;
            r.Pair[0].Disconnect(1);
            r.Step(1, null);
            Check(partThere && !r.PartLeft && !File.Exists(r.Got), "the connection ends mid-transfer: the client's partial file is removed (was there: " + partThere + ")");
            Check(!r.H.HandoffPending, "the host forgets the save it was sending when its only recipient is gone");
        }
        finally { r.Stop(); }
    }

    static void Replaced()
    {
        var r = new Rig();
        try
        {
            r.Pair[0].BulkPerPoll = 300 * 1024;
            r.WriteSave("First.zks", 6 * 1024 * 1024, 10);
            r.H.SendLatestSave();
            r.Step(5, () => r.C.SaveNotice.Contains("%"));
            string second = r.WriteSave("Second.zks", 3 * 1024 * 1024 + 5, 11);
            File.SetLastWriteTimeUtc(second, DateTime.UtcNow.AddSeconds(5));
            // every caller in the session waits for the save in transit; the method itself must still cope
            typeof(Session).GetMethod("SendSaveFile", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(r.H, new object[] { new FileInfo(second), null, false });
            r.Step(30, () => r.CG.Loads > 0); r.Step(1, null);
            Check(r.CG.Loads == 1 && File.Exists(r.Got) && Sha(r.Got) == Sha(second), "a second save started before the first was sent: the client ends with the second, intact (" + r.C.SaveNotice + ")");
            Check(!r.PartLeft, "and no partial file");
        }
        finally { r.Stop(); }
    }

    static void RecipientGoes()
    {
        var r = new Rig();
        try
        {
            r.Pair[0].BulkPerPoll = 300 * 1024;
            string path = r.WriteSave("Big.zks", 6 * 1024 * 1024, 12);
            r.H.SendLatestSave();
            r.Step(5, () => r.C.SaveNotice.Contains("%"));
            r.C.Stop();
            r.Step(2, null);
            Check(!r.PartLeft, "the client stops mid-transfer: its partial file is removed");
            bool free;
            try { using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) free = true; } catch (IOException) { free = false; }
            Check(free && !r.H.HandoffPending, "the host closes the save file once nobody is left to receive it");
        }
        finally { r.Stop(); }
    }

    static void FileChanges()
    {
        var r = new Rig();
        try
        {
            r.Pair[0].BulkPerPoll = 300 * 1024;
            r.C.AutoLoadSaves = false;
            string path = r.WriteSave("Big.zks", 6 * 1024 * 1024, 13);
            r.H.SendLatestSave();
            r.Step(5, () => r.C.SaveNotice.Contains("%"));
            bool writable = true;
            try { File.WriteAllBytes(path, new byte[1000]); File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(30)); } catch (IOException) { writable = false; }
            Check(writable, "the game can still write a save the mod is sending (the file is not locked)");
            r.Step(10, () => r.C.SaveNotice.Contains("incomplete"));
            Check(r.C.SaveNotice.Contains("incomplete") && !r.PartLeft && !File.Exists(r.Got), "a save written over while it is sent is rejected by the client's size check, nothing stored (" + r.C.SaveNotice + ")");
            Check(r.HG.Logs.Count(l => l.StartsWith("Co-op: the save could not be read to the end while sending")) == 1 && r.H.SaveNotice.StartsWith("Could not send save"), "the host says so once (" + r.H.SaveNotice + ")");
            r.Step(2, null);
            r.H.SendLatestSave(); r.Step(10, () => r.C.SaveNotice.StartsWith("Received"));
            Check(File.Exists(r.Got) && new FileInfo(r.Got).Length == 1000, "sending again afterwards works");
        }
        finally { r.Stop(); }
    }
}

/// <summary>Issue #152: a quiet session (nobody orders anything, nothing changes) must not allocate on every frame.
/// A host and a client on MemLink (no ports), 600 warm-up updates, then 600 quiet frames at 60 a second; the median
/// allocation of one Session.Update must stay under the budget. The median, not the mean: the once-a-second and
/// four-times-a-second work (keep-alive, snapshot, state check) is allowed to allocate.</summary>
static class QuietAllocTest
{
    public const long HostBudget = 64, ClientBudget = 64;   // the issue asked 256 and 128; both medians are 0 since the fix
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[quietalloc] " + what); if (!ok) failed++; }

    public static int Run()
    {
        try { Quiet(); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "QUIETALLOC PASSED" : "QUIETALLOC: " + failed + " FAILED");
        return failed;
    }

    static void Quiet()
    {
        var getBytes = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes);
        if (getBytes == null) { Console.WriteLine("info [quietalloc] this runtime has no GC.GetAllocatedBytesForCurrentThread: allocation budget not checked"); return; }
        var read = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), getBytes);
        var hg = new LifeGame("quiet-h"); var cg = new LifeGame("quiet-c");
        var H = new Session(hg) { AutoSendSaves = false, ReadySaveMinutes = 0 }; var C = new Session(cg);
        MemLink[] pair = MemLink.Pair();
        H.StartHost(pair[0], "H", "hosting"); C.Join(pair[1], "C", "joining");
        const float dt = 1f / 60;
        for (int i = 0; i < 600; i++) { LifeGame.Clock += dt; H.Update(dt); C.Update(dt); }
        Check(C.Welcomed && H.PlayerCount == 2, "a host and a joined client after the warm-up (" + H.Status + " / " + C.Status + ")");
        const int frames = 600;
        var host = new long[frames]; var client = new long[frames];
        for (int i = 0; i < frames; i++)
        {
            LifeGame.Clock += dt;
            long a0 = read(); H.Update(dt);
            long a1 = read(); C.Update(dt);
            long a2 = read();
            host[i] = a1 - a0; client[i] = a2 - a1;
        }
        if (host.All(x => x == 0) && client.All(x => x == 0)) { Console.WriteLine("info [quietalloc] the runtime's allocation counter stayed at 0: allocation budget not checked"); return; }
        Array.Sort(host); Array.Sort(client);
        string h = "min " + host[0] + ", median " + host[frames / 2] + ", p90 " + host[frames * 9 / 10] + ", max " + host[frames - 1];
        string c = "min " + client[0] + ", median " + client[frames / 2] + ", p90 " + client[frames * 9 / 10] + ", max " + client[frames - 1];
        Console.WriteLine("info [quietalloc] bytes allocated per Session.Update over " + frames + " quiet frames: host " + h + "; client " + c);
        Check(host[frames / 2] <= HostBudget, "host: the median quiet frame allocates at most " + HostBudget + " bytes (" + h + ")");
        Check(client[frames / 2] <= ClientBudget, "client: the median quiet frame allocates at most " + ClientBudget + " bytes (" + c + ")");
        H.Stop(); C.Stop();
    }
}

/// <summary>#268: the host's kingdom and settlement screens are not followed; kingdom-only differences wait until it is back.</summary>
/// <summary>#342: a story difference seen in one state check only (values come and go) asks for nothing: no save, no
/// repair. Only one that lasts into the next check does.</summary>
static class StoryStreakTest
{
    public static double Run(Action<bool, string> Check)
    {
        var r = new LifeRig();
        r.H.ReadySaveMinutes = 0;
        r.HG.Digest["story.quests"] = "q1"; r.CG.Digest["story.quests"] = "q1";
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 20);
        r.Step(20);   // past the client's settling time after arriving
        int checks = r.C.StateChecksDone, differing = r.C.StateChecksDiffering, asks = r.C.StoryResyncs, repairs = r.C.StoryRepairsAsked, loads = r.CG.Loads, saves = r.HG.SavesStarted;
        r.CG.Digest["story.quests"] = "q0";
        bool seen = r.Until(() => r.C.StateChecksDone > checks, 30);
        bool once = r.C.StateChecksDiffering == differing + 1;
        r.CG.Digest["story.quests"] = "q1";   // agrees again before the next check
        r.Step(30);
        Check(joined && seen && once, "#342: a story value differs in one state check (" + joined + ", " + seen + ", " + once + ")");
        Check(r.C.StoryResyncs == asks && r.C.StoryRepairsAsked == repairs && r.CG.Loads == loads && r.HG.SavesStarted == saves,
            "#342: a story difference seen in one check only asks for no save and no repair (asks " + (r.C.StoryResyncs - asks) + ", repairs " + (r.C.StoryRepairsAsked - repairs) + ", loads " + (r.CG.Loads - loads) + ", saves " + (r.HG.SavesStarted - saves) + ")");
        r.CG.Digest["story.quests"] = "q0";   // and one that lasts does
        bool asked = r.Until(() => r.C.StoryResyncs > asks || r.C.StoryRepairsAsked > repairs, 60);
        Check(asked, "#342: one that lasts into the next check is acted on (asks " + (r.C.StoryResyncs - asks) + ", repairs " + (r.C.StoryRepairsAsked - repairs) + ")");
        r.H.Stop(); r.C.Stop();
        return r.T;
    }
}

static class KingdomscreenTest
{
    static Action<bool, string> Check;

    public static double Run(Action<bool, string> check)
    {
        Check = check;
        double t = 0;
        FeatureSwitches.Set(FeatureSwitches.KingdomHold, true);
        try
        {
            t += Visit();
            t += ThroneRoom();
            t += BackElsewhere();
            t += SwitchedOff();
        }
        finally { FeatureSwitches.Set(FeatureSwitches.KingdomHold, true); }
        return t;
    }

    static LifeRig Rig()
    {
        var r = new LifeRig();
        r.H.ReadySaveMinutes = 0;
        foreach (LifeGame g in new[] { r.HG, r.CG }) { g.KingdomAreas.Add("Kingdom"); g.KingdomAreas.Add("Settle1"); }
        // as the game layer does it: the code "kingdom" while in those areas
        r.EachTick = () => { r.H.LocalActivity = r.HG.InGame && r.HG.KingdomAreas.Contains(r.HG.AreaId) ? Activity.Kingdom : ""; r.C.LocalActivity = ""; };
        r.CG.OnLoad = () => { string k; if (r.HG.Digest.TryGetValue("story.kingdom", out k)) r.CG.Digest["story.kingdom"] = k; };
        r.HG.Digest["story.kingdom"] = "k1"; r.CG.Digest["story.kingdom"] = "k1";
        bool joined = r.Until(() => r.C.Welcomed && r.C.Phase == SessionPhase.InStep, 20);
        r.Step(3);
        Check(joined, "#268: the client joined (" + r.C.Phase + ")");
        return r;
    }

    /// <summary>The host goes from its area into the kingdom, a settlement, back to the kingdom and home again, changing the kingdom.</summary>
    static double Visit()
    {
        LifeRig r = Rig();
        string home = r.HG.AreaId;
        int loads = r.CG.Loads, saves = r.HG.SavesStarted, asks = r.C.StoryResyncs;
        r.HG.ChangeArea("Kingdom");
        r.Step(25);
        Check(r.H.InKingdomScreens && r.H.KingdomVisits == 1 && r.H.KingdomLeftFrom == home, "#268: the host in the kingdom screen counts as a visit from " + home + " (visits " + r.H.KingdomVisits + ")");
        Check(r.CG.Loads == loads && r.HG.SavesStarted == saves && r.CG.AreaId == home, "#268: going into the kingdom screen sends no save and the client stays in " + home + " (loads " + (r.CG.Loads - loads) + ", saves " + (r.HG.SavesStarted - saves) + ", client in " + r.CG.AreaId + ")");
        Check(r.C.HostActivity == Activity.Kingdom && r.C.HostInKingdomScreens, "#268: the client knows the host is managing the kingdom (" + r.C.HostActivity + ")");
        Check(r.C.SyncLight.Text.Contains("managing the kingdom"), "#268: the light says it: " + r.C.SyncLight.Text);
        Check(r.C.MenuPauseActive && r.CG.Paused && !r.HG.Paused && r.C.MenuPauseNotice.Contains("unpauses when they are back"), "#268 with #251: player 2's game pauses while the host manages the kingdom (" + r.C.MenuPauseNotice + ")");
        // kingdom clicks: nothing urgent, nothing sent
        r.HG.Digest["story.kingdom"] = "k2"; r.H.MarkStoryChanged(); r.HG.GameHours += 24;
        r.Step(12);
        r.HG.ChangeArea("Settle1"); r.Step(20);
        r.HG.Digest["story.kingdom"] = "k3"; r.H.MarkStoryChanged();
        r.HG.ChangeArea("Kingdom"); r.Step(20);
        Check(r.CG.Loads == loads && r.HG.SavesStarted == saves && r.C.StoryResyncs == asks && r.H.KingdomVisits == 1,
            "#268: settlement and back, and kingdom clicks: still no save (loads " + (r.CG.Loads - loads) + ", saves " + (r.HG.SavesStarted - saves) + ", asks " + (r.C.StoryResyncs - asks) + ", visits " + r.H.KingdomVisits + ")");
        // home: one urgent check, the kingdom differs and cannot be corrected in place here: one save
        r.HG.ChangeArea(home);
        bool back = r.Until(() => r.CG.Loads > loads && r.C.Phase == SessionPhase.InStep, 90);
        r.Step(15);
        Check(!r.H.InKingdomScreens && r.H.KingdomQuietReturns == 1, "#268: back in " + home + " without travel (quiet returns " + r.H.KingdomQuietReturns + ")");
        Check(back && r.CG.Loads == loads + 1 && r.C.StoryResyncs == asks + 1 && r.CG.Digest["story.kingdom"] == "k3", "#268: back home: one state check, one save for the kingdom's changes (loads " + (r.CG.Loads - loads) + ", asks " + (r.C.StoryResyncs - asks) + ", phase " + r.C.Phase + ")");
        Check(r.C.HostActivity == "" && !r.C.HostInKingdomScreens && !r.C.MenuPauseActive && !r.CG.Paused, "#268: the client sees the host back in the game, and its game is not paused");
        // nothing different: a later visit with no change costs nothing at all
        loads = r.CG.Loads; saves = r.HG.SavesStarted;
        r.HG.ChangeArea("Kingdom"); r.Step(20); r.HG.ChangeArea(home); r.Step(30);
        Check(r.CG.Loads == loads && r.HG.SavesStarted == saves && r.H.KingdomVisits == 2 && r.H.KingdomQuietReturns == 2, "#268: a visit that changed nothing: no save at all (loads " + (r.CG.Loads - loads) + ", saves " + (r.HG.SavesStarted - saves) + ")");
        r.Stop();
        return r.T;
    }

    /// <summary>Both copies in the kingdom area (a throne-room conversation runs on both): kingdom and clock differences are held,
    /// a quest difference is not; when the host leaves, the client still there gets a save as for travel.</summary>
    static double ThroneRoom()
    {
        LifeRig r = Rig();
        string home = r.HG.AreaId;
        r.HG.ChangeArea("Kingdom"); r.CG.ChangeArea("Kingdom");
        bool there = r.Until(() => r.CG.InGame && r.CG.AreaId == "Kingdom" && r.HG.InGame && r.HG.AreaId == "Kingdom" && !r.C.AreaMismatch, 30);
        r.Step(5);
        int loads = r.CG.Loads, asks = r.C.StoryResyncs;
        r.HG.Digest["story.kingdom"] = "k2"; r.HG.GameHours += 24;
        r.Step(30);
        Check(there && r.C.KingdomHolds == 1 && r.C.StoryResyncs == asks && r.CG.Loads == loads, "#268: both in the kingdom area: story.kingdom and story.hours differ, held (holds " + r.C.KingdomHolds + ", asks " + (r.C.StoryResyncs - asks) + ", loads " + (r.CG.Loads - loads) + ")");
        Check(r.CG.Logs.Any(l => l.Contains("while the host is in the kingdom screens; no save now")), "#268: the hold is said in the client's log, once");
        r.HG.Digest["story.quests"] = "q2";
        bool asked = r.Until(() => r.C.StoryResyncs > asks, 30);
        Check(asked, "#268: story.kingdom and a quest differing: the save is asked for as before");
        r.Until(() => r.CG.Loads > loads && r.C.Phase == SessionPhase.InStep, 60);
        r.CG.Digest["story.quests"] = "q2"; r.CG.GameHours = r.HG.GameHours;
        r.Step(10);
        // the host leaves; the client is still in the kingdom area: travel, one save
        loads = r.CG.Loads;
        r.HG.ChangeArea(home);
        bool followed = r.Until(() => r.CG.AreaId == home && r.CG.InGame && r.C.Phase == SessionPhase.InStep, 90);
        Check(followed && r.CG.Loads == loads + 1 && r.H.KingdomQuietReturns == 0, "#268: the host back home while the client is still in the kingdom area: a save as for travel (client in " + r.CG.AreaId + ", loads " + (r.CG.Loads - loads) + ")");
        r.Stop();
        return r.T;
    }

    /// <summary>Leaving the kingdom for another area than the one left from is travel.</summary>
    static double BackElsewhere()
    {
        LifeRig r = Rig();
        int loads = r.CG.Loads;
        r.HG.ChangeArea("Kingdom"); r.Step(20);
        r.HG.ChangeArea("WorldMap");
        bool followed = r.Until(() => r.CG.AreaId == "WorldMap" && r.CG.InGame && r.C.Phase == SessionPhase.InStep, 90);
        Check(followed && r.CG.Loads == loads + 1 && r.H.KingdomQuietReturns == 0 && !r.H.InKingdomScreens, "#268: out of the kingdom to another area: travel, one save (client in " + r.CG.AreaId + ", loads " + (r.CG.Loads - loads) + ")");
        r.Stop();
        return r.T;
    }

    /// <summary>Switch "kingdomhold" off: the kingdom screen is travel as before.</summary>
    static double SwitchedOff()
    {
        FeatureSwitches.Set(FeatureSwitches.KingdomHold, false);
        LifeRig r = Rig();
        int loads = r.CG.Loads;
        r.HG.ChangeArea("Kingdom");
        bool followed = r.Until(() => r.CG.AreaId == "Kingdom" && r.CG.InGame, 90);
        Check(followed && r.CG.Loads == loads + 1 && r.H.KingdomVisits == 0, "#268: switched off: the kingdom screen loads the host's save as before (loads " + (r.CG.Loads - loads) + ")");
        r.Stop();
        FeatureSwitches.Set(FeatureSwitches.KingdomHold, true);
        return r.T;
    }
}
