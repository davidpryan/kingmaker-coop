// Weak spots item 17, part 2: a joined player drops while the host holds a pause, or while a save is on its way to
// several players. Game-free: a host and two or three joined players, each a real Session on a RecoverFakeGame, over
// an in-memory hub whose bulk lanes can look busy. Fake game only: not a run in the game.
//   loadfight  the host holds the loading pause for Ann in a fight; Ann drops: the pause becomes the drop wait without
//              a gap (Bo and Cy never see an unpause), she rejoins, everyone runs again
//   loadcalm   the same out of a fight: the loading pause ends (nobody to wait for), and its line does not say she is back
//   second     a drop wait for Ann; Bo drops during it; Ann is back, the game stays paused for Bo; Bo never comes back:
//              unpaused at Bo's own limit, every copy (Ann's rejoined one too) runs again
//   handover   Ann is back into a long loading screen (she is sent a save) that outlasts the drop wait: the loading
//              pause takes over; she drops again in it: waited for again with no gap, and nobody is left paused once
//              the waits run out
//   playerpause Cy paused on purpose and leaves with a goodbye: the game stays paused (a player's pause), Ann's unpause
//              reaches every copy
//   hostwindow the host is in a window (joined copies paused with it); Ann drops and is back: her hold is not ended by
//              the window's pause being let go, and her copy unpauses when the host closes the window
//   silentpause Ann goes silent while the loading pause is held for Bo: Bo back, the game stays paused for Ann's silence
//              only as long as its own limit
//   savecut    a travel save to Ann, Bo and Cy; Bo's link closes mid-transfer: Ann and Cy get the whole save and load
//              it, the host is not left waiting for Bo, Bo's rejoin gets a fresh save of his own
//   savesilent the same with Bo silent (no closed connection): Ann and Cy load; the next save is not held for Bo for ever
//   joinpair   a save for two newcomers; one of them leaves mid-transfer: the other still gets it whole
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class DropholdTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[drophold] " + what); if (!ok) failed++; }

    /// <summary>A joined end whose link can go silent (nothing either way, no disconnect seen), or be cut with the host
    /// unreachable for a while (Blocked: reconnect attempts fail at once).</summary>
    sealed class End : ITransport
    {
        public readonly PartyHubEnd Inner; public bool Silent;
        public End(PartyHubEnd inner) { Inner = inner; }
        public int ConnectionCount { get { return Inner.ConnectionCount; } }
        public void Poll() { }
        public bool TryDequeue(out NetEvent e) { while (Inner.TryDequeue(out e)) if (!Silent) return true; e = null; return false; }
        public void Send(int conn, byte[] p) { if (!Silent) Inner.Send(conn, p); }
        public void Disconnect(int conn) { if (Silent) Inner.Up = false; else Inner.Disconnect(conn); }
        public void Dispose() { Disconnect(0); }
    }

    sealed class P
    {
        public string Name; public RecoverFakeGame G; public Session S; public PartyHubEnd Hub; public End E; public bool Blocked;
        public int Loads { get { return G.Loads; } }
    }

    sealed class Rig
    {
        public readonly RecoverFakeGame HG;
        public readonly Session H;
        public readonly NedgeLanesHub Hub = new NedgeLanesHub();
        public readonly List<P> Players = new List<P>();
        public bool Fight;
        public readonly HashSet<Session> Frozen = new HashSet<Session>();
        readonly string _tag;
        public Rig(string tag)
        {
            _tag = tag;
            HG = new RecoverFakeGame("dh-" + tag + "-host");
            HG.Digest["area"] = "Oleg";
            H = new Session(HG) { ReadySaveMinutes = 0 };
            H.InCombat = () => Fight;
            H.StartHost(Hub, "Host", "hosting");
        }
        public P Join(string name, bool atMenu = false)
        {
            var p = new P { Name = name, G = new RecoverFakeGame("dh-" + _tag + "-" + name) };
            p.G.Digest["area"] = "Oleg";
            P me = p;
            // Loading the host's save puts this copy where the host is (as the game would).
            p.G.OnLoad = () => { me.G.InGame = true; me.G.AreaId = HG.AreaId; me.G.Digest = new Dictionary<string, string>(HG.Digest); };
            if (atMenu) p.G.InGame = false;
            p.S = new Session(p.G) { PlayerKey = "key-" + name };
            Func<ITransport> connect = () =>
            {
                me.Hub = Hub.Connect();
                me.E = new End(me.Hub);
                if (me.Blocked) me.Hub.Disconnect(0);
                return me.E;
            };
            p.S.Join(connect(), name, "joining", connect, "mem:" + name);
            Players.Add(p);
            return p;
        }
        public IEnumerable<Session> All { get { return new[] { H }.Concat(Players.Select(p => p.S)); } }
        /// <summary>Called after every frame of every copy (to watch for a pause gap).</summary>
        public Action Watch;
        public void Step(double seconds)
        {
            for (double e = 0; e < seconds; e += 0.05)
            {
                foreach (Session s in All.ToList()) if (!Frozen.Contains(s)) s.Update(0.05f);
                if (Watch != null) Watch();
            }
        }
        public bool Until(Func<bool> done, double seconds) { for (double e = 0; e < seconds && !done(); e += 0.05) Step(0.05); return done(); }
        public void Cut(P p) { p.Blocked = true; p.Hub.Disconnect(0); }
        public void Stop() { foreach (Session s in All) s.Stop(); }
    }

    static Rig Party(string tag, int joined, out P a, out P b, out P c)
    {
        var r = new Rig(tag);
        a = r.Join("Ann"); b = r.Join("Bo"); c = joined >= 3 ? r.Join("Cy") : null;
        r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(2);
        r.H.Assign("u-amiri", a.S.LocalId); r.H.Assign("u-linzi", b.S.LocalId);
        if (c != null) r.H.Assign("u-valerie", c.S.LocalId);
        r.Step(2);
        return r;
    }

    public static int Run()
    {
        failed = 0;
        bool hold = FeatureSwitches.On(FeatureSwitches.RejoinHold), load = FeatureSwitches.On(FeatureSwitches.PauseLoad);
        bool win = FeatureSwitches.On(FeatureSwitches.HostWindows), menu = FeatureSwitches.On(FeatureSwitches.MenuPause);
        try
        {
            FeatureSwitches.Set(FeatureSwitches.RejoinHold, true);
            FeatureSwitches.Set(FeatureSwitches.PauseLoad, true);
            Run("loadfight", LoadPauseFight);
            Run("loadcalm", LoadPauseCalm);
            Run("second", SecondDrop);
            Run("handover", HandOverThenDrop);
            Run("playerpause", PlayerPauseLeaves);
            Run("hostwindow", HostWindow);
            Run("silentpause", SilentDuringLoadPause);
            Run("savecut", () => SaveRecipientDrops(false));
            Run("savesilent", () => SaveRecipientDrops(true));
            Run("joinpair", JoinPairOneLeaves);
        }
        finally
        {
            FeatureSwitches.Set(FeatureSwitches.RejoinHold, hold); FeatureSwitches.Set(FeatureSwitches.PauseLoad, load);
            FeatureSwitches.Set(FeatureSwitches.HostWindows, win); FeatureSwitches.Set(FeatureSwitches.MenuPause, menu);
        }
        Console.WriteLine(failed == 0 ? "DROPHOLD PASSED" : "DROPHOLD " + failed + " FAILED");
        return failed;
    }

    static void Run(string what, Action a) { try { a(); } catch (Exception ex) { Check(false, what + ": no exception " + ex); } }

    static bool NobodyPaused(Rig r) { return !r.HG.Paused && r.Players.All(p => !p.G.Paused); }
    static string Pauses(Rig r) { return "host " + r.HG.Paused + ", " + string.Join(", ", r.Players.Select(p => p.Name + " " + p.G.Paused).ToArray()); }

    // ---------------------------------------------------------------- pauses

    static void LoadPauseFight()
    {
        P a, b, c; Rig r = Party("lf", 3, out a, out b, out c);
        try
        {
            r.Fight = true; r.HG.Fighting = true;
            a.G.InGame = false;   // an area change on her copy: a loading screen
            bool paused = r.Until(() => r.H.LoadPauseActive && b.G.Paused && c.G.Paused, 5);
            Check(paused && r.HG.Paused, "loadfight: the host pauses while Ann loads, Bo and Cy follow (" + r.H.LoadPauseNotice + ")");
            bool gap = false;
            r.Watch = () => { if (!r.HG.Paused || !b.G.Paused || !c.G.Paused) gap = true; };
            r.Cut(a);
            r.Step(1);
            Check(!gap, "loadfight: Ann drops in her loading screen: the game stays paused throughout (" + Pauses(r) + ")");
            Check(r.H.DropPauseActive && r.H.DropPauseWaitingFor.SequenceEqual(new[] { "Ann" }) && r.H.LoadPauseNotice.Contains("Ann lost the connection"), "loadfight: the pause is now the wait for Ann (" + r.H.LoadPauseNotice + ")");
            Check(!r.H.LoadPauseNotice.Contains("back"), "loadfight: no line says Ann is back (" + r.H.LoadPauseNotice + ")");
            r.Watch = null;
            a.G.InGame = true; a.Blocked = false;
            bool back = r.Until(() => a.S.Welcomed && !r.H.DropPauseActive, 15);
            r.Step(1);
            Check(back && r.H.OwnerOf("u-amiri") == a.S.LocalId && NobodyPaused(r), "loadfight: she is back with Amiri, every copy runs again (" + Pauses(r) + "; " + r.H.LoadPauseNotice + ")");
        }
        finally { r.Stop(); }
    }

    static void LoadPauseCalm()
    {
        P a, b, c; Rig r = Party("lc", 3, out a, out b, out c);
        try
        {
            a.G.InGame = false;
            bool paused = r.Until(() => r.H.LoadPauseActive && b.G.Paused && c.G.Paused, 5);
            Check(paused, "loadcalm: out of a fight, the host pauses while Ann loads (" + r.H.LoadPauseNotice + ")");
            r.Cut(a);
            r.Step(1);
            Check(!r.H.LoadPauseActive && !r.H.DropPauseActive && !r.HG.Paused && !b.G.Paused && !c.G.Paused, "loadcalm: Ann drops out of a fight: nothing is waited for, Bo and Cy run on (" + Pauses(r) + ")");
            Check(!r.H.LoadPauseNotice.Contains("back") && r.H.LoadPauseNotice.Contains("Ann"), "loadcalm: the line says Ann left, not that she is back (" + r.H.LoadPauseNotice + ")");
            a.G.InGame = true; a.Blocked = false;
            bool back = r.Until(() => a.S.Welcomed && !a.S.RejoinHolding, 30);
            r.Step(2);
            Check(back && NobodyPaused(r), "loadcalm: she rejoins and nobody stays paused (" + Pauses(r) + ")");
        }
        finally { r.Stop(); }
    }

    static void SecondDrop()
    {
        P a, b, c; Rig r = Party("sd", 3, out a, out b, out c);
        try
        {
            r.Fight = true; r.HG.Fighting = true;
            r.Cut(a);
            r.Step(0.5);
            Check(r.H.DropPauseActive && r.HG.Paused, "second: paused for Ann (" + r.H.LoadPauseNotice + ")");
            r.Step(5);
            r.Cut(b);
            r.Step(0.5);
            Check(r.H.DropPausesTaken == 1 && r.H.DropPauseWaitingFor.SequenceEqual(new[] { "Ann", "Bo" }), "second: Bo drops during the wait: one pause, waiting for both (" + string.Join(",", r.H.DropPauseWaitingFor.ToArray()) + ")");
            a.Blocked = false;
            bool aBack = r.Until(() => a.S.Welcomed && r.H.DropPauseWaitingFor.SequenceEqual(new[] { "Bo" }), 10);
            r.Step(0.5);
            Check(aBack && r.HG.Paused && a.G.Paused && c.G.Paused, "second: Ann back, the game stays paused for Bo on every copy (" + Pauses(r) + ")");
            // Bo stays away: Ann's limit has passed (20 s from her drop), Bo's has not.
            r.Step(13);
            Check(r.H.DropPauseActive && r.HG.Paused && r.H.DropPauseWaitingFor.SequenceEqual(new[] { "Bo" }), "second: 20 s after Ann's drop, still waiting for Bo (his own limit) (" + r.H.LoadPauseNotice + ")");
            bool over = r.Until(() => !r.H.DropPauseActive, 10);
            r.Step(1);
            Check(over && r.H.LoadPauseNotice.Contains("Bo did not reconnect"), "second: the wait ends at Bo's limit (" + r.H.LoadPauseNotice + ")");
            Check(!r.HG.Paused && !a.G.Paused && !c.G.Paused, "second: Ann's rejoined copy and Cy's run again (" + Pauses(r) + ")");
            b.Blocked = false;
            b.G.Paused = false;   // Bo, alone, plays on until he is back
            bool bBack = r.Until(() => b.S.Welcomed && r.H.OwnerOf("u-linzi") == b.S.LocalId, 30);
            r.Step(2);
            Check(bBack && NobodyPaused(r) && r.H.DropPausesTaken == 1, "second: Bo's late rejoin takes no new pause (" + Pauses(r) + ")");
        }
        finally { r.Stop(); }
    }

    static void HandOverThenDrop()
    {
        P a, b, c; Rig r = Party("ho", 3, out a, out b, out c);
        try
        {
            r.Fight = true; r.HG.Fighting = true;
            r.Cut(a);
            r.Step(0.5);
            Check(r.H.DropPauseActive, "handover: paused for Ann");
            a.G.InGame = false;   // she comes back into a loading screen, a long one (the save she is sent does not end it)
            a.G.OnLoad = () => { };
            a.Blocked = false;
            bool welcomed = r.Until(() => a.S.Welcomed, 10);
            r.Step(2);
            Check(welcomed && (r.H.DropPauseActive || r.H.LoadPauseActive) && r.HG.Paused && b.G.Paused && c.G.Paused, "handover: back into a loading screen: the game stays paused for her (" + r.H.LoadPauseNotice + ")");
            r.Step(20);   // her loading screen outlasts the drop wait
            Check(!r.H.DropPauseActive && r.H.LoadPauseActive && r.HG.Paused && b.G.Paused && c.G.Paused, "handover: the drop wait runs out while she still loads: the loading pause takes over (" + r.H.LoadPauseNotice + "; her loads " + a.Loads + ", in game " + a.G.InGame + ")");
            bool gap = false;
            r.Watch = () => { if (!r.HG.Paused || !b.G.Paused || !c.G.Paused) gap = true; };
            r.Cut(a);   // the player both waits are about drops again
            r.Step(1);
            Check(!gap && r.H.DropPauseActive && r.H.DropPauseWaitingFor.SequenceEqual(new[] { "Ann" }), "handover: Ann drops in that loading screen: waited for again, no gap (" + Pauses(r) + "; " + r.H.LoadPauseNotice + ")");
            r.Watch = null;
            bool over = r.Until(() => !r.H.DropPauseActive && !r.H.LoadPauseActive, 25);
            r.Step(1);
            Check(over && !r.HG.Paused && !b.G.Paused && !c.G.Paused, "handover: she stays away: the wait ends at its limit, Bo and Cy run again (" + Pauses(r) + "; " + r.H.LoadPauseNotice + ")");
            a.G.InGame = true; a.Blocked = false; a.G.Paused = false;
            bool back = r.Until(() => a.S.Welcomed && r.H.OwnerOf("u-amiri") == a.S.LocalId, 30);
            r.Step(2);
            Check(back && NobodyPaused(r), "handover: her later rejoin leaves nobody paused (" + Pauses(r) + ")");
        }
        finally { r.Stop(); }
    }

    static void PlayerPauseLeaves()
    {
        P a, b, c; Rig r = Party("pp", 3, out a, out b, out c);
        try
        {
            r.Fight = true; r.HG.Fighting = true;
            c.G.Paused = true;   // Cy pauses on purpose
            bool paused = r.Until(() => r.HG.Paused && a.G.Paused && b.G.Paused, 5);
            Check(paused, "playerpause: Cy's pause reaches everyone (" + Pauses(r) + ")");
            c.S.Stop();   // he leaves with a goodbye
            r.Step(2);
            Check(r.H.Players.Count == 3 && !r.H.DropPauseActive && r.HG.Paused && a.G.Paused && b.G.Paused, "playerpause: a goodbye is not a drop: no wait, his pause stays until someone lifts it (" + Pauses(r) + ")");
            a.G.Paused = false;   // Ann unpauses
            bool un = r.Until(() => !r.HG.Paused && !b.G.Paused, 5);
            Check(un && !a.G.Paused, "playerpause: Ann's unpause reaches the host and Bo (" + Pauses(r) + ")");
        }
        finally { r.Stop(); }
    }

    static void HostWindow()
    {
        FeatureSwitches.Set(FeatureSwitches.HostWindows, true);
        FeatureSwitches.Set(FeatureSwitches.MenuPause, true);
        P a, b, c; Rig r = Party("hw", 3, out a, out b, out c);
        try
        {
            r.H.LocalActivity = "inventory";
            bool paused = r.Until(() => a.G.Paused && b.G.Paused && c.G.Paused, 5);
            Check(paused && a.S.MenuPauseActive && !r.HG.Paused, "hostwindow: the host's inventory pauses the joined copies (" + Pauses(r) + ")");
            a.Blocked = true;
            r.Cut(a);
            r.Step(1);
            Check(a.S.RejoinHolding && a.G.Paused, "hostwindow: Ann drops: her copy holds, still paused (" + a.S.RejoinHoldReport + "; " + a.S.LeaveNotice + ")");
            a.Blocked = false;
            bool back = r.Until(() => a.S.Welcomed && !a.S.RejoinHolding, 10);
            // Back, she takes the host's pause state (not paused), then the host's window from its next keep-alive, which
            // the host now sends at once to a player it lets in; her copy pauses after MenuPauseAfter (0.5 s), not 2.5 s.
            double unpausedFor = 0;
            r.Watch = () => { if (!a.G.Paused) unpausedFor += 0.05; };
            r.Step(2);
            r.Watch = null;
            Check(unpausedFor <= 1.0, "hostwindow: back while the host is in its window, her copy is paused again within a second (unpaused for " + unpausedFor.ToString("0.00") + " s)");
            Check(back && a.S.RejoinHoldsResumed == 1, "hostwindow: she is back within the hold (" + a.S.LeaveNotice + ")");
            Check(a.G.Paused && b.G.Paused, "hostwindow: the host still in its window: Ann's copy is paused like Bo's (" + Pauses(r) + ")");
            r.H.LocalActivity = "";
            bool un = r.Until(() => !a.G.Paused && !b.G.Paused && !c.G.Paused, 5);
            r.Step(1);
            Check(un && NobodyPaused(r), "hostwindow: the host closes its window: every copy runs again (" + Pauses(r) + ")");
        }
        finally { r.Stop(); r.H.LocalActivity = ""; }
    }

    static void SilentDuringLoadPause()
    {
        P a, b, c; Rig r = Party("sl", 3, out a, out b, out c);
        try
        {
            r.Fight = true; r.HG.Fighting = true;
            b.G.InGame = false;
            bool paused = r.Until(() => r.H.LoadPauseActive, 5);
            Check(paused && r.HG.Paused, "silentpause: paused while Bo loads");
            a.E.Silent = true;   // Ann's link dies without a word (as over Steam)
            r.Step(8);
            b.G.InGame = true;
            r.Step(1);
            Check(r.HG.Paused && c.G.Paused && b.G.Paused, "silentpause: Bo is back, the game stays paused for Ann's silence (" + Pauses(r) + "; " + r.H.LoadPauseNotice + ")");
            bool over = r.Until(() => !r.HG.Paused, 25);
            r.Step(1);
            Check(over && !b.G.Paused && !c.G.Paused, "silentpause: not for ever: the wait for Ann ends at its limit, Bo and Cy run again (" + Pauses(r) + "; " + r.H.LoadPauseNotice + ")");
            a.E.Silent = false;
        }
        finally { r.Stop(); }
    }

    // ---------------------------------------------------------------- a save recipient drops

    static void SaveRecipientDrops(bool silent)
    {
        string tag = silent ? "savesilent" : "savecut";
        P a, b, c; Rig r = Party(silent ? "ss" : "sc", 3, out a, out b, out c);
        try
        {
            r.Step(30);
            int la = a.Loads, lb = b.Loads, lc = c.Loads;
            var big = new byte[1536 * 1024]; new Random(17).NextBytes(big);
            r.HG.NextSave = big;   // the travel save is large: it takes a while
            r.Hub.Hold[b.Hub.Conn] = 300 * 1024;   // Bo's lane is busy: the save stops after its first pieces
            r.HG.AreaId = "Trading Post"; r.HG.Digest["area"] = "Trading Post";
            bool begun = r.Until(() => a.Hub.Got(MsgType.SaveBegin) > 0 && b.Hub.Got(MsgType.SaveBegin) > 0, 30);
            r.Step(1);
            // Each recipient has its own place in the save (n-edge C2, #774): Ann's free lane may have the whole save by now,
            // only Bo's busy lane holds his part back.
            Check(begun && b.Hub.Got(MsgType.SaveEnd) == 0, tag + ": the travel save to Ann, Bo and Cy is under way, Bo's part held by his busy lane (Ann's ends " + a.Hub.Got(MsgType.SaveEnd) + "; " + r.H.SaveNotice + ")");
            if (silent) b.E.Silent = true; else r.Cut(b);
            r.Hub.Hold.Clear();
            bool loaded = r.Until(() => a.Loads > la && c.Loads > lc, 30);
            Check(loaded && a.G.AreaId == "Trading Post" && c.G.AreaId == "Trading Post", tag + ": Ann and Cy get the whole save and load it (Ann " + (a.Loads - la) + ", Cy " + (c.Loads - lc) + "; " + r.H.SaveNotice + ")");
            // Ann and Cy may have loaded before Bo's cut (their lanes were free, #774): give Bo's copy its moment to see it.
            if (!silent) r.Until(() => !b.S.ReceivingSave, 10);
            Check(b.Loads == lb && (silent || !b.S.ReceivingSave), tag + ": Bo loads nothing half-sent and keeps no open part file (" + b.Loads + ", receiving " + b.S.ReceivingSave + ")");
            if (!silent)
            {
                bool idle = r.Until(() => !r.H.HandoffPending, 10);
                Check(idle, tag + ": the host is not left waiting for Bo (handoff pending " + r.H.HandoffPending + ", '" + r.H.SaveNotice + "')");
            }
            else
            {
                r.Step(5);
                Check(r.H.Players.Count == 4, "savesilent: Bo is still listed (no closed connection yet)");
            }
            // A camp now: its save must not be held for Bo for ever.
            int la2 = a.Loads, lc2 = c.Loads;
            r.HG.NextSave = null;
            r.H.RequestHandoff("the party camped");
            bool camp = r.Until(() => a.Loads > la2 && c.Loads > lc2, silent ? 150 : 30);
            Check(camp, tag + ": the next save (a camp) reaches Ann and Cy without waiting for Bo for ever (" + r.H.SaveNotice + ")");
            r.Step(5);
            int la3 = a.Loads, lc3 = c.Loads;
            if (silent) { b.E.Silent = false; b.S.Stop(); r.Step(2); b.Blocked = false; r.Join("Bo2"); r.Players.Remove(b); }
            P bo = silent ? r.Players.Last() : b;
            int lbo = bo.Loads;
            bo.Blocked = false;
            bool fresh = r.Until(() => bo.S.Welcomed && bo.Loads > lbo, 60);
            r.Step(5);
            Check(fresh && bo.G.AreaId == "Trading Post", tag + ": Bo's rejoin gets a fresh save of the new area (" + bo.Loads + ", area " + bo.G.AreaId + ")");
            Check(a.Loads == la3 && c.Loads == lc3, tag + ": Ann and Cy, in step, do not load his save (Ann +" + (a.Loads - la3) + ", Cy +" + (c.Loads - lc3) + ")");
            r.Step(5);
            Check(!r.H.HandoffPending && NobodyPaused(r), tag + ": afterwards nothing is pending and nobody is paused (" + Pauses(r) + "; '" + r.H.SaveNotice + "')");
        }
        finally { r.Stop(); }
    }

    static void JoinPairOneLeaves()
    {
        var r = new Rig("jp");
        try
        {
            P a = r.Join("Ann");
            r.Until(() => a.S.Welcomed, 10); r.Step(25);
            r.HG.CanSave = false;   // no fresh save: the newest existing one goes to the newcomers
            var big = new byte[1536 * 1024]; new Random(23).NextBytes(big);
            string path = System.IO.Path.Combine(r.HG.SaveFolder, "Big.zks");
            System.IO.File.WriteAllBytes(path, big);
            P d = r.Join("Dee", true);
            r.Hub.Hold[d.Hub.Conn] = 300 * 1024;   // Dee's lane is busy: the save stops after its first pieces
            P e = r.Join("Eve", true);
            bool both = r.Until(() => d.S.Welcomed && e.S.Welcomed && d.Hub.Got(MsgType.SaveBegin) > 0 && e.Hub.Got(MsgType.SaveBegin) > 0, 40);
            r.Step(0.5);
            // Eve's lane is free, so her copy may be whole already (n-edge C2, #774); Dee's busy lane holds hers.
            Check(both && d.Hub.Got(MsgType.SaveEnd) == 0, "joinpair: one save on its way to Dee and Eve, Dee's held by her busy lane (Eve's ends " + e.Hub.Got(MsgType.SaveEnd) + "; " + r.H.SaveNotice + ")");
            int la = a.Loads;
            d.S.Stop();
            r.Hub.Hold.Clear();
            bool got = r.Until(() => e.Loads > 0, 30);
            r.Step(5);
            Check(got && e.G.LoadedBytes != null && e.G.LoadedBytes.Length == big.Length, "joinpair: Dee leaves mid-transfer: Eve still gets the whole save (" + (e.G.LoadedBytes == null ? -1 : e.G.LoadedBytes.Length) + " bytes)");
            Check(a.Loads == la && !r.H.HandoffPending, "joinpair: Ann loads nothing and the host is not left waiting (" + r.H.SaveNotice + ")");
        }
        finally { r.Stop(); }
    }
}
