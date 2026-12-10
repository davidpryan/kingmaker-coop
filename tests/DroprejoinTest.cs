// Drops and rejoins with three and four players, in each place a player can be when the link goes (owner's list,
// 2026-12-10: mid-fight, mid-dialog, on the world map, during a rest, in the kingdom screens, and two players at once).
// Game-free: a host and two or three joined players, each a real Session on a LifeGame (loading screens and saves take
// time), over ManyHost (in memory, no ports), with the usual defaults (rejoinhold, seats, entitytable on). Fake game
// only: not a run in the game. LinklossTest, DropholdTest, DropasksTest and RejoinholdTest cover the gap itself (link
// cut while an order, answer, save or pause is in flight); this suite checks what each place leaves behind:
//   - whose characters are whose while the player is gone, and after they are back (the right seat, not another's);
//   - nothing left waiting for the gone player (the drop pause, a save owed, a held exit, activity rows);
//   - the others are not made to load, and the one coming back is in step again;
//   - two players gone at once, back in either order.
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class DroprejoinTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[droprejoin] " + what); if (!ok) failed++; }

    sealed class Copy
    {
        public string Name, Key; public LifeGame G; public Session S; public ManyClient Link;
        public int Seat;   // the player id at the first join (seats keep it)
    }

    sealed class Rig
    {
        public readonly LifeGame HG = new LifeGame("dr-h") { SaveSeconds = 3, LoadSeconds = 3 };
        public readonly Session H;
        public readonly ManyHost Hub = new ManyHost();
        public readonly List<Copy> C = new List<Copy>();
        public bool Fight;
        public double T;
        public static readonly string[] Units = { "u-amiri", "u-linzi", "u-valerie" };
        public Rig(int joined)
        {
            HG.Digest["area"] = "Oleg";
            H = new Session(HG) { AutoSendSaves = true, ReadySaveMinutes = 0, MaxPlayers = 4 };
            H.InCombat = () => Fight;
            H.StartHost(Hub, "Hosty", "hosting");
            string[] names = { "Ann", "Bo", "Cy" };
            for (int i = 0; i < joined; i++) C.Add(Join(names[i]));
        }
        Copy Join(string name)
        {
            var c = new Copy { Name = name, Key = "steam-" + name, G = new LifeGame("dr-" + name) { SaveSeconds = 3, LoadSeconds = 3 } };
            c.G.Digest["area"] = "Oleg";
            c.S = new Session(c.G) { PlayerKey = c.Key };
            Copy me = c;
            Func<ITransport> again = () => { me.Link = Hub.Connect(); return me.Link; };
            c.S.Join(again(), name, "joining", again, "mem:" + name);
            return c;
        }
        public IEnumerable<Session> All { get { yield return H; foreach (Copy c in C) yield return c.S; } }
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) { LifeGame.Clock += 0.05; T += 0.05; foreach (Session s in All.ToList()) s.Update(0.05f); } }
        public bool Until(Func<bool> done, double seconds) { double end = T + seconds; while (!done() && T < end) Step(0.25); return done(); }
        public void Stop() { foreach (Session s in All.ToList()) { try { s.Stop(); } catch (Exception) { } } }
        public bool In(Copy c) { return c.S.Welcomed && H.Players.Any(p => p.Id == c.S.LocalId); }
        public bool AllIn { get { return C.All(In) && H.Players.Count == C.Count + 1; } }
        public string Owners { get { return string.Join(",", Units.Take(C.Count).Select(u => u + "=" + H.OwnerOf(u)).ToArray()); } }
        /// <summary>Every joined copy welcomed, its characters handed out (one each, in order), and settled.</summary>
        public bool Ready()
        {
            bool ok = Until(() => C.All(c => c.S.Welcomed && c.S.Phase == SessionPhase.InStep), 60);
            Step(2);
            for (int i = 0; i < C.Count; i++) { C[i].Seat = C[i].S.LocalId; H.Assign(Units[i], C[i].Seat); }
            Step(2);
            return ok;
        }
        public bool OwnersBack() { for (int i = 0; i < C.Count; i++) if (H.OwnerOf(Units[i]) != C[i].Seat) return false; return true; }
        public int[] Loads() { return C.Select(c => c.G.Loads).ToArray(); }
    }

    /// <summary>The link closes (the other side noticed: a goodbye-less close) or only goes silent.</summary>
    static void Cut(Copy c, bool closed) { if (closed) c.Link.Disconnect(0); else c.Link.Drop(); }

    public static int Run()
    {
        failed = 0;
        try
        {
            FeatureSwitches.ResetToDefaults();
            foreach (int joined in new[] { 2, 3 })
            {
                Fight(joined, false);
                Fight(joined, true);
                Dialog(joined);
                Kingdom(joined);
                OwnKingdom(joined);
                Rest(joined);
                WorldMap(joined);
            }
            Activity3();
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.ResetToDefaults(); }
        Console.WriteLine(failed == 0 ? "DROPREJOIN PASSED" : "DROPREJOIN " + failed + " FAILED");
        return failed;
    }

    /// <summary>Mid-fight: one player (or two at once) drops; the host plays their characters, the game waits for them,
    /// they are back with the same seat and characters, nobody loads.</summary>
    static void Fight(int joined, bool two)
    {
        string tag = (joined + 1) + " players, fight, " + (two ? "two drop at once: " : "one drops: ");
        var r = new Rig(joined);
        try
        {
            Check(r.Ready(), tag + "set up");
            r.Fight = true; r.Step(1);
            int[] loads = r.Loads();
            List<Copy> gone = r.C.Take(two ? 2 : 1).ToList();
            foreach (Copy g in gone) Cut(g, true);
            r.Step(0.2);
            foreach (Copy g in gone) g.S.StopRejoining();   // gone for a few seconds, longer than a quick reconnect
            r.Step(4);
            Check(gone.All(g => r.H.OwnerOf(Rig.Units[r.C.IndexOf(g)]) == Session.HostId) && r.H.DropPauseActive && r.HG.Paused,
                tag + "the host plays the gone players' characters and the fight waits for them (" + r.Owners + ", pause " + r.H.DropPauseActive + ")");
            Copy other = r.C.Last();
            other.S.OnLocalCommand(Rig.Units[r.C.Count - 1], new CommandMsg { UnitId = Rig.Units[r.C.Count - 1], Kind = CommandKind.Move, HasPoint = true, X = 5 });
            r.Step(1);
            Check(r.HG.Executed.Any(c => c.UnitId == Rig.Units[r.C.Count - 1] && c.X == 5) || r.HG.Paused, tag + "the player still in may give orders (run, or held by the drop pause)");
            for (int i = gone.Count - 1; i >= 0; i--) { gone[i].S.Rejoin(); r.Step(1); }   // back in the other order
            bool back = r.Until(() => r.AllIn, 30); r.Step(3);
            Check(back, tag + "every gone player is back by themselves (" + string.Join(",", r.H.Players.Select(p => p.Id + "=" + p.Name).ToArray()) + ")");
            Check(gone.All(g => g.S.LocalId == g.Seat) && r.OwnersBack(), tag + "each is back on their own seat with their own character (" + r.Owners + ")");
            Check(!r.H.DropPauseActive && !r.HG.Paused && r.C.All(c => !c.G.Paused), tag + "nobody is left paused");
            Check(r.Loads().SequenceEqual(loads), tag + "nobody loaded a save (" + string.Join(",", r.Loads().Select((l, i) => (l - loads[i]).ToString()).ToArray()) + ")");
        }
        finally { r.Stop(); }
    }

    /// <summary>Mid-conversation (the game will not save): a player drops past the hold and comes back while it still runs.</summary>
    static void Dialog(int joined)
    {
        string tag = (joined + 1) + " players, conversation, drop past the hold: ";
        var r = new Rig(joined);
        try
        {
            Check(r.Ready(), tag + "set up");
            r.HG.StoryBusy = true; r.HG.CanSave = false;
            foreach (Copy c in r.C) { c.G.StoryBusy = true; c.G.CanSave = false; }
            int[] loads = r.Loads();
            Copy a = r.C[0];
            Cut(a, true); r.Step(0.5); a.S.StopRejoining();   // gone for longer than a hold
            r.Step(30);
            Check(!r.In(a) && r.H.OwnerOf(Rig.Units[0]) == Session.HostId, tag + "Ann is gone and the host plays her character (" + r.Owners + ")");
            a.S.Rejoin();
            bool back = r.Until(() => r.In(a) && (a.S.Phase == SessionPhase.InStep || a.S.Phase == SessionPhase.StoryBusy), 60); r.Step(3);
            Check(back && r.OwnersBack(), tag + "Ann is back (in step, or in the conversation with the others) with her character while it still runs (" + a.S.Phase + ", " + r.Owners + ")");
            Check(r.C.Skip(1).All(c => c.G.Loads == loads[r.C.IndexOf(c)]), tag + "the others loaded nothing");
            r.HG.StoryBusy = false; r.HG.CanSave = true; foreach (Copy c in r.C) { c.G.StoryBusy = false; c.G.CanSave = true; }
            r.Step(20);
            Check(!r.H.HandoffPending && r.C.All(c => c.S.Phase == SessionPhase.InStep), tag + "after the conversation nothing is owed and everyone is in step");
        }
        finally { r.Stop(); }
    }

    /// <summary>In the kingdom screens: the host manages the kingdom (an area of its own); a player drops and comes back
    /// meanwhile. They stay in the area the host left from, as everyone else does, and nobody loads.</summary>
    static void Kingdom(int joined)
    {
        foreach (bool pastHold in new[] { false, true })
        {
            string tag = (joined + 1) + " players, kingdom screens, " + (pastHold ? "drop past the hold: " : "short drop: ");
            var r = new Rig(joined);
            try
            {
                r.HG.KingdomAreas.Add("Kingdom"); foreach (Copy c in r.C) c.G.KingdomAreas.Add("Kingdom");
                Check(r.Ready(), tag + "set up");
                string home = r.HG.AreaId;
                r.HG.ChangeArea("Kingdom"); r.H.LocalActivity = Activity.Kingdom;
                r.Step(10);
                Check(r.H.InKingdomScreens, tag + "the host is in the kingdom screens");
                int[] loads = r.Loads(); int saves = r.HG.SavesStarted;
                Copy a = r.C[0];
                Cut(a, true);
                if (pastHold) { r.Step(0.5); a.S.StopRejoining(); r.Step(30); a.S.Rejoin(); }
                Copy b = r.C[1];
                bool back = r.Until(() => r.In(a) && a.S.Phase == b.S.Phase, 60); r.Step(5);
                Check(back && a.S.Phase == b.S.Phase && r.OwnersBack(), tag + "Ann is back with her character, in the same phase as Bo, who never left (" + a.S.Phase + " / " + b.S.Phase + ", " + r.Owners + ")");
                Check(a.G.AreaId == home && a.G.Loads == loads[0], tag + "Ann stays in " + home + " and loads nothing while the host is in the kingdom (in " + a.G.AreaId + ", loads " + (a.G.Loads - loads[0]) + ")");
                r.HG.ChangeArea(home); r.H.LocalActivity = "";
                r.Step(25);
                Check(r.H.KingdomQuietReturns == 1 && r.Loads().SequenceEqual(loads) && r.HG.SavesStarted == saves,
                    tag + "the host back home: a quiet return, no save for anyone (quiet " + r.H.KingdomQuietReturns + ", saves " + (r.HG.SavesStarted - saves) + ", loads " + string.Join(",", r.Loads().Select((l, i) => (l - loads[i]).ToString()).ToArray()) + ")");
                Check(r.C.All(c => c.G.AreaId == home && c.S.Phase == SessionPhase.InStep), tag + "everyone in " + home + ", in step");
            }
            finally { r.Stop(); }
        }
    }

    /// <summary>A joined player looks at the kingdom on their own copy (its screens are areas of their own; nothing they
    /// change there counts) and drops there. They come back, still in the screen or back home, without costing the
    /// others a load, and end in step in the party's area.</summary>
    static void OwnKingdom(int joined)
    {
        foreach (bool pastHold in new[] { false, true })
        {
            string tag = (joined + 1) + " players, a joined player in their kingdom screen, " + (pastHold ? "drop past the hold: " : "short drop: ");
            var r = new Rig(joined);
            try
            {
                r.HG.KingdomAreas.Add("Kingdom"); foreach (Copy c in r.C) c.G.KingdomAreas.Add("Kingdom");
                Check(r.Ready(), tag + "set up");
                string home = r.HG.AreaId;
                Copy a = r.C[0];
                int[] before = r.Loads(); int savesBefore = r.HG.SavesStarted;
                a.G.ChangeArea("Kingdom"); a.S.LocalActivity = Activity.Kingdom;
                r.Step(15);
                Check(a.G.AreaId == "Kingdom" && a.G.Loads == before[0] && r.HG.SavesStarted == savesBefore,
                    tag + "Ann in her kingdom screen is sent no save (in " + a.G.AreaId + ", loads " + (a.G.Loads - before[0]) + ", saves " + (r.HG.SavesStarted - savesBefore) + ")");
                int[] loads = r.Loads(); int saves = r.HG.SavesStarted;
                Cut(a, true);
                if (pastHold) { r.Step(0.5); a.S.StopRejoining(); r.Step(30); a.S.Rejoin(); }
                bool back = r.Until(() => r.In(a), 60); r.Step(10);
                Check(back && r.OwnersBack(), tag + "Ann is back with her character (" + r.Owners + ")");
                if (pastHold)
                    Check(a.G.Logs.Any(l => l.Contains("making a backup save before the host's save")) && !a.G.Logs.Any(l => l.Contains("impossible change")),
                        tag + "Ann's solo play is backed up before the host's save loads, and her phases stay possible (the save waits as received, #550)");
                a.G.ChangeArea(home); a.S.LocalActivity = "";
                bool inStep = r.Until(() => a.G.AreaId == home && a.G.InGame && a.S.Phase == SessionPhase.InStep, 60); r.Step(10);
                Check(inStep, tag + "Ann back in " + home + " is in step (" + a.S.Phase + ")");
                Check(r.C.Skip(1).All(c => c.G.Loads == loads[r.C.IndexOf(c)]), tag + "the others loaded nothing (" + string.Join(",", r.Loads().Select((l, i) => (l - loads[i]).ToString()).ToArray()) + ")");
                Check(a.G.Loads - loads[0] <= 1, tag + "Ann loaded at most once (" + (a.G.Loads - loads[0]) + ", host saves " + (r.HG.SavesStarted - saves) + ")");
            }
            finally { r.Stop(); }
        }
    }

    /// <summary>During the host's rest (the game will not save while the camp runs, and the clock moves 8 hours): a player
    /// drops past the hold and comes back while the camp still runs. They are given their character back at once, and the
    /// host's later clock reaches them by one save once the camp is over; the others load nothing.</summary>
    static void Rest(int joined)
    {
        string tag = (joined + 1) + " players, rest, drop past the hold: ";
        var r = new Rig(joined);
        try
        {
            Check(r.Ready(), tag + "set up");
            Copy a = r.C[0];
            int[] loads = r.Loads();
            r.HG.CanSave = false;   // the camp
            Cut(a, true); r.Step(0.5); a.S.StopRejoining();
            r.HG.GameHours += 8; foreach (Copy c in r.C.Skip(1)) c.G.GameHours += 8;   // everyone in rests with the host
            r.Step(20);
            a.S.Rejoin();
            bool back = r.Until(() => r.In(a), 30); r.Step(15);
            Check(back && r.OwnersBack(), tag + "Ann is back with her character while the camp runs (" + r.Owners + ")");
            Check(r.C.Skip(1).All(c => c.G.Loads == loads[r.C.IndexOf(c)] && c.S.Phase == SessionPhase.InStep), tag + "the others stay in step and load nothing");
            r.HG.CanSave = true;   // the camp is over
            bool caught = r.Until(() => a.G.GameHours == r.HG.GameHours && a.S.Phase == SessionPhase.InStep, 90); r.Step(10);
            Check(caught && a.G.Loads - loads[0] <= 1, tag + "after the camp Ann has the host's clock, in place or by one save (hours " + a.G.GameHours + " vs " + r.HG.GameHours + ", loads " + (a.G.Loads - loads[0]) + ", " + a.S.Phase + ")");
            Check(r.C.Skip(1).All(c => c.G.Loads == loads[r.C.IndexOf(c)]), tag + "the others still loaded nothing (" + string.Join(",", r.Loads().Select((l, i) => (l - loads[i]).ToString()).ToArray()) + ")");
            Check(!r.H.HandoffPending, tag + "nothing is owed afterwards");
        }
        finally { r.Stop(); }
    }

    /// <summary>On the world map: the host's party travels on while a player is gone (past the hold). They come back on the
    /// map, take the host's place on it by one save, and the others load nothing.</summary>
    static void WorldMap(int joined)
    {
        string tag = (joined + 1) + " players, world map, drop past the hold: ";
        var r = new Rig(joined);
        try
        {
            r.HG.Digest["story.map"] = "at:oleg";
            foreach (Copy c in r.C) { LifeGame g = c.G; g.Digest["story.map"] = "at:oleg"; g.OnLoad = () => { g.Digest["story.map"] = r.HG.Digest["story.map"]; g.GameHours = r.HG.GameHours; }; }   // a load brings the host's map
            Check(r.Ready(), tag + "set up");
            r.HG.ChangeArea("GlobalMap"); foreach (Copy c in r.C) c.G.ChangeArea("GlobalMap");
            bool onMap = r.Until(() => r.C.All(c => c.G.AreaId == "GlobalMap" && c.G.InGame && c.S.Phase == SessionPhase.InStep), 60); r.Step(5);
            Check(onMap, tag + "everyone on the world map, in step");
            Copy a = r.C[0];
            int[] loads = r.Loads();
            Cut(a, true); r.Step(0.5); a.S.StopRejoining();
            r.HG.Digest["story.map"] = "at:road"; r.HG.GameHours += 5;
            foreach (Copy c in r.C.Skip(1)) { c.G.Digest["story.map"] = "at:road"; c.G.GameHours += 5; }   // they travelled with the host
            r.Step(20);
            a.S.Rejoin();
            bool caught = r.Until(() => r.In(a) && a.G.Digest["story.map"] == "at:road" && a.S.Phase == SessionPhase.InStep, 90); r.Step(10);
            Check(caught && r.OwnersBack(), tag + "Ann is back with her character, where the host's party is (" + a.G.Digest["story.map"] + ", " + a.S.Phase + ", " + r.Owners + ")");
            Check(a.G.Loads - loads[0] == 1, tag + "by one save (" + (a.G.Loads - loads[0]) + ")");
            Check(r.C.Skip(1).All(c => c.G.Loads == loads[r.C.IndexOf(c)]), tag + "the others loaded nothing (" + string.Join(",", r.Loads().Select((l, i) => (l - loads[i]).ToString()).ToArray()) + ")");
        }
        finally { r.Stop(); }
    }

    /// <summary>What a gone player was doing (levelling up, a menu) is not shown to the others, nor holds an exit, once they are gone.</summary>
    static void Activity3()
    {
        string tag = "4 players, activity: ";
        bool was = FeatureSwitches.On(FeatureSwitches.HostWindows);
        FeatureSwitches.Set(FeatureSwitches.HostWindows, true);
        var r = new Rig(3);
        try
        {
            Check(r.Ready(), tag + "set up");
            Copy a = r.C[0], b = r.C[1];
            a.S.LocalActivity = "levelup";
            r.Step(3);
            Check(r.H.PlayerActivity(a.Seat) == "levelup" && b.S.PlayerActivity(a.Seat) == "levelup", tag + "Ann levelling up is known to the host and Bo (" + r.H.PlayerActivity(a.Seat) + ", " + b.S.PlayerActivity(a.Seat) + ")");
            Cut(a, true); r.Step(0.3); a.S.StopRejoining();
            r.Step(5);
            Check(r.H.PlayerActivity(a.Seat) == "" && b.S.PlayerActivity(a.Seat) == "", tag + "Ann gone: nobody still sees her levelling up (host '" + r.H.PlayerActivity(a.Seat) + "', Bo '" + b.S.PlayerActivity(a.Seat) + "')");
            a.S.LocalActivity = "";
            a.S.Rejoin();
            r.Until(() => r.In(a), 30); r.Step(3);
            Check(r.H.PlayerActivity(a.Seat) == "" && b.S.PlayerActivity(a.Seat) == "", tag + "Ann back, in the game: no activity shown for her");
        }
        finally { r.Stop(); FeatureSwitches.Set(FeatureSwitches.HostWindows, was); }
    }
}
