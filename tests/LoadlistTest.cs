// The host loads a save from the game's load list (run 906b, scenario load-varnhold-save): the area changes, but it is
// a load, not travel. The save made in the loading screen of an earlier area change (ITravelGame.ArrivalSavePath) must
// not be sent for it: it holds the game as it was before the load. Every joined player gets a fresh save made after
// the load instead, and a real area change afterwards still sends the save made in its loading screen.
// Game-free: a host and one to three joined copies, real Sessions on LifeGame over ManyHost (no ports, simulated clock).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KingmakerCoop;
using KingmakerCoop.Net;

static class LoadlistTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[loadlist] " + what); if (!ok) failed++; }

    sealed class Rig
    {
        public readonly LifeGame HG;
        public readonly Session H;
        public readonly ManyHost Hub = new ManyHost();
        public readonly List<LifeGame> CG = new List<LifeGame>();
        public readonly List<Session> C = new List<Session>();
        public double T;
        bool _loadPending, _loadSawLoading;
        /// <summary>The game layer's "the host loaded a save" comes before the session's own look at the area in that frame.</summary>
        public bool LoadDoneFirst;
        public Rig(int joined, bool oldLayer)
        {
            HG = new LifeGame("ll-h" + joined) { SaveSeconds = 2, LoadSeconds = 3, ArrivalSaves = true, KeepArrivalOverLoads = oldLayer };
            H = new Session(HG) { ReadySaveMinutes = 0 };
            H.StartHost(Hub, "H", "hosting");
            for (int i = 0; i < joined; i++)
            {
                var g = new LifeGame("ll-c" + joined + "-" + i) { SaveSeconds = 2, LoadSeconds = 3 };
                var s = new Session(g) { PlayerKey = "key-" + i };
                s.Join(Hub.Connect(), "P" + (i + 1), "joining", null, "mem");
                CG.Add(g); C.Add(s);
            }
        }
        IEnumerable<Session> All { get { yield return H; foreach (Session s in C) yield return s; } }
        public void Step(double seconds)
        {
            for (double e = 0; e < seconds; e += 0.02)
            {
                LifeGame.Clock += 0.02; T += 0.02;
                if (LoadDoneFirst) LoadTick();
                foreach (Session s in All.ToList()) { s.SaveWorker.WaitIdle(10000); s.Update(0.02f); }
                if (!LoadDoneFirst) LoadTick();
            }
        }
        // what GameBridge.PlayersTick does for a load the host made: once the game is back in an area after it
        void LoadTick() { if (_loadPending) { if (!HG.InGame) _loadSawLoading = true; else if (_loadSawLoading) { _loadPending = false; H.HostLoadedSave("the host loaded a save"); } } }
        public bool Until(Func<bool> done, double seconds) { double end = T + seconds; while (!done() && T < end) Step(0.1); return done(); }
        /// <summary>The host loads a save from the load list: GameBridge.OnGameLoad (prefix on Game.LoadGame), then the game's loading screen.</summary>
        public void HostLoads(string area, string name)
        {
            string path = Path.Combine(HG.SaveFolder, "Manual_" + name + ".zks");
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes("area:" + area));
            H.HostLoadStarted();
            HG.LoadSave(path);
            _loadPending = true; _loadSawLoading = false;
        }
        public bool AllIn(string area) { return HG.InGame && HG.AreaId == area && C.All(s => s.Welcomed && s.Phase == SessionPhase.InStep) && CG.All(g => g.InGame && g.AreaId == area); }
        public string Where { get { return "host " + HG.AreaId + "; " + string.Join(", ", C.Select((s, i) => "P" + (i + 1) + " " + CG[i].AreaId + " " + s.Phase).ToArray()); } }
        public void Stop() { foreach (Session s in All.ToList()) { try { s.Stop(); } catch (Exception) { } } }
    }

    public static int Run()
    {
        failed = 0;
        try
        {
            foreach (int joined in new[] { 1, 2, 3 }) LoadIntoEarlierArea(joined, true, false);
            LoadIntoEarlierArea(3, true, true);
            LoadIntoEarlierArea(2, false, false);
            LoadSameAreaThenTravel(2);
        }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "LOADLIST PASSED" : "LOADLIST: " + failed + " FAILED");
        return failed;
    }

    /// <summary>Run 906b: travel Oleg -> Varn (a save made in that loading screen), a load back to Oleg, then a load of a
    /// Varn save from the load list. The game layer still knew the Varn arrival save, and its file now held the Oleg game
    /// (the real game layer looked it up by name, and the newest "Coop sync" save was the Oleg one).</summary>
    static void LoadIntoEarlierArea(int joined, bool oldLayer, bool loadDoneFirst)
    {
        string tag = (joined + 1) + " players" + (oldLayer ? ", game layer keeps the old arrival save" : "") + (loadDoneFirst ? ", load noticed before the area" : "") + ": ";
        var r = new Rig(joined, oldLayer) { LoadDoneFirst = loadDoneFirst };
        try
        {
            bool welcomed = r.Until(() => r.AllIn("Oleg"), 30); r.Step(25);
            r.HG.ChangeArea("Varn");
            bool travelled = r.Until(() => r.AllIn("Varn"), 60); r.Step(25);
            Check(welcomed && travelled && r.H.ArrivalSavesSent == 1, tag + "set up: everyone travelled to Varn on the save made in the loading screen (" + r.Where + ", " + r.H.ArrivalSavesSent + " sent)");
            r.HostLoads("Oleg", "oleg");
            bool back = r.Until(() => r.AllIn("Oleg"), 60); r.Step(25);
            Check(back, tag + "set up: a load of an Oleg save brings everyone to Oleg (" + r.Where + ")");
            if (r.HG.ArrivalFile != null) File.WriteAllBytes(r.HG.ArrivalFile, Encoding.UTF8.GetBytes("area:Oleg"));   // the stale file holds the game before the load
            int saves = r.HG.SavesStarted, sent = r.H.ArrivalSavesSent;
            var loads = r.CG.Select(g => g.Loads).ToList();
            r.HostLoads("Varn", "varnholdplain");
            bool arrived = r.Until(() => r.AllIn("Varn"), 90);
            Check(arrived, tag + "after the host loads a Varn save from the load list, every joined player is in Varn and in step (" + r.Where + ")");
            Check(r.H.ArrivalSavesSent == sent && r.HG.SavesStarted > saves, tag + "the host sends a fresh save made after the load, not the one from an earlier loading screen (" + (r.H.ArrivalSavesSent - sent) + " arrival saves sent, " + (r.HG.SavesStarted - saves) + " saves made)");
            Check(r.CG.Select((g, i) => g.Loads - loads[i]).All(n => n == 1), tag + "every joined player loads once (" + string.Join(",", r.CG.Select((g, i) => (g.Loads - loads[i]).ToString()).ToArray()) + ")");
            r.Step(25);
            sent = r.H.ArrivalSavesSent;
            r.HG.ChangeArea("Camp");
            bool camp = r.Until(() => r.AllIn("Camp"), 60);
            Check(camp && r.H.ArrivalSavesSent == sent + 1, tag + "a real area change after the load still sends the save made in its loading screen (" + r.Where + ", " + (r.H.ArrivalSavesSent - sent) + " sent)");
        }
        finally { r.Stop(); }
    }

    /// <summary>A load that stays in the same area is not travel either; the mark it leaves must not cost the next real
    /// area change its save from the loading screen.</summary>
    static void LoadSameAreaThenTravel(int joined)
    {
        string tag = (joined + 1) + " players, a load in the same area: ";
        var r = new Rig(joined, true);
        try
        {
            r.Until(() => r.AllIn("Oleg"), 30); r.Step(25);
            int saves = r.HG.SavesStarted;
            r.HostLoads("Oleg", "olegagain");
            bool ok = r.Until(() => r.AllIn("Oleg") && r.HG.SavesStarted > saves, 60); r.Step(25);
            Check(ok, tag + "a fresh save is made and everyone is in step (" + r.Where + ", " + (r.HG.SavesStarted - saves) + " saves)");
            int sent = r.H.ArrivalSavesSent;
            r.HG.ChangeArea("Varn");
            bool varn = r.Until(() => r.AllIn("Varn"), 60);
            Check(varn && r.H.ArrivalSavesSent == sent + 1, tag + "the next area change sends the save made in its loading screen (" + r.Where + ", " + (r.H.ArrivalSavesSent - sent) + " sent)");
        }
        finally { r.Stop(); }
    }
}
