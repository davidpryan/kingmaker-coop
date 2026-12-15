// Thread "dualowner" (Wildcards twins Kalikke and Kanerah, src/Dualowner.cs). Game-free: a host and three joined players,
// each a real Session on a RecoverFakeGame over PartyHub (in memory), as NplayerTest does.
//   rules      Dualowner.Decide: only the host, only a real switch (out of the party, the pair in), only when the owners differ
//   follow     a twin of C2's switches: the sister who comes in is C2's on the host and on every copy; C1 and C3 keep theirs;
//              switching back keeps both sisters C2's
//   host       a twin of the host's: nothing changes hands
//   away       C3 left: the sister who comes in is C3's on the table, the host plays her, and she is C3's again when C3 is back
//   off        the switch off: the sister who comes in stays the host's (as before)
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class DualownerTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[dualowner] " + what); if (!ok) failed++; }

    /// <summary>A fake game whose party can change (the twins' switch replaces one member on every copy, as ReplaceCompanion does).</summary>
    sealed class TwinGame : RecoverFakeGame, IGame
    {
        public readonly List<string[]> Members = new List<string[]> { new[] { "u-main", "Baron" }, new[] { "u-amiri", "Amiri" }, new[] { "u-kalikke", "Kalikke" }, new[] { "u-linzi", "Linzi" } };
        public TwinGame(string name) : base(name) { }
        public new List<PartySlot> GetParty() { return Members.Select(p => new PartySlot { UnitId = p[0], Name = p[1] }).ToList(); }
        public void Replace(string outUnit, string inUnit, string inName) { int i = Members.FindIndex(m => m[0] == outUnit); if (i >= 0) Members[i] = new[] { inUnit, inName }; }
    }

    sealed class P { public string Name; public TwinGame G; public Session S; public PartyHubEnd End; }

    sealed class Rig
    {
        public readonly TwinGame HG = new TwinGame("du-host");
        public readonly Session H;
        public readonly PartyHub Hub = new PartyHub();
        public readonly List<P> Players = new List<P>();
        public Rig()
        {
            HG.Digest["area"] = "TaldorTower";
            H = new Session(HG) { ReadySaveMinutes = 0 };
            H.StartHost(Hub, "Host", "hosting");
        }
        public P Join(string name)
        {
            var p = new P { Name = name, G = new TwinGame("du-" + name) };
            p.G.Digest["area"] = "TaldorTower";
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
        /// <summary>The switch on every copy: the party changes everywhere (each copy runs the owner's order or the death).</summary>
        public void Swap(string outUnit, string inUnit, string inName) { HG.Replace(outUnit, inUnit, inName); foreach (P p in Players) p.G.Replace(outUnit, inUnit, inName); }
    }

    public static int Run()
    {
        failed = 0;
        bool was = FeatureSwitches.On(Dualowner.Switch), seats = FeatureSwitches.On(FeatureSwitches.Seats);
        try
        {
            Rules();
            Room();
            FeatureSwitches.Set(Dualowner.Switch, true);
            FeatureSwitches.Set(FeatureSwitches.Seats, true);
            Follow();
            Away();
            FeatureSwitches.Set(Dualowner.Switch, false);
            Off();
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(Dualowner.Switch, was); FeatureSwitches.Set(FeatureSwitches.Seats, seats); }
        Console.WriteLine(failed == 0 ? "DUALOWNER ALL PASSED" : "DUALOWNER " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        var A = Dualowner.Act.Assign;
        Check(Dualowner.Decide(true, true, "kal", "kan", false, true, 2, 0, true) == A, "rules: the host, a real switch, C2's twin out: the one in goes to C2");
        Check(Dualowner.Decide(true, true, "kal", "kan", false, true, 2, 0, false) == Dualowner.Act.AssignAway, "rules: C2 is away: given to C2, played by the host");
        Check(Dualowner.Decide(false, true, "kal", "kan", false, true, 2, 0, true) == Dualowner.Act.None, "rules: a joined copy never hands anything over");
        Check(Dualowner.Decide(true, false, "kal", "kan", false, true, 2, 0, true) == Dualowner.Act.None, "rules: switch off: nothing");
        Check(Dualowner.Decide(true, true, "kal", "kan", true, true, 2, 0, true) == Dualowner.Act.None, "rules: the one out is still in the party (SwitchOut refused): nothing");
        Check(Dualowner.Decide(true, true, "kal", "kan", false, false, 2, 0, true) == Dualowner.Act.None, "rules: the pair is not in the party (no party change): nothing");
        Check(Dualowner.Decide(true, true, "kal", "kan", false, true, 2, 2, true) == Dualowner.Act.None, "rules: already the same player's: nothing");
        Check(Dualowner.Decide(true, true, "kal", "kal", false, true, 2, 0, true) == Dualowner.Act.None && Dualowner.Decide(true, true, "", "kan", false, true, 2, 0, true) == Dualowner.Act.None, "rules: no unit or the same unit: nothing");
        Check(Dualowner.Line("Kanerah", "Kalikke", "Bo") == "Co-op: Kanerah took Kalikke's place and stays Bo's character", "rules: the log line (" + Dualowner.Line("Kanerah", "Kalikke", "Bo") + ")");
        FeatureInfo f = FeatureSwitches.Find(Dualowner.Switch);
        Check(f != null && f.Side == "host" && f.OptIn && !f.MustMatchOnAll, "rules: the switch 'dualowner' exists, host side, opt-in kind, not a must-match switch");
    }

    static string Owners(Rig r, string unit) { return string.Join(",", r.All.Select(s => s.OwnerOf(unit).ToString()).ToArray()); }

    static void Follow()
    {
        var r = new Rig();
        P a = r.Join("Ann"), b = r.Join("Bo"), c = r.Join("Cy");
        r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(1);
        int ann = a.S.LocalId, bo = b.S.LocalId, cy = c.S.LocalId;
        r.H.Assign("u-amiri", ann);
        r.H.Assign("u-kalikke", bo);
        r.H.Assign("u-linzi", cy);
        r.Step(2);
        Check(r.All.All(s => s.OwnerOf("u-kalikke") == bo) && r.All.All(s => s.OwnerOf("u-kanerah") == Session.HostId), "follow: before the switch Kalikke is Bo's everywhere and Kanerah nobody's (the host's) (" + Owners(r, "u-kalikke") + " / " + Owners(r, "u-kanerah") + ")");

        r.Swap("u-kalikke", "u-kanerah", "Kanerah");
        Dualowner.Act act = r.H.DualSwitched("u-kalikke", "u-kanerah", false, true, "Kalikke", "Kanerah");
        r.Step(2);
        Check(act == Dualowner.Act.Assign && r.H.DualSwitchesFollowed == 1, "follow: the host gave Kanerah to Bo (" + act + ")");
        Check(r.All.All(s => s.OwnerOf("u-kanerah") == bo), "follow: Kanerah is Bo's on the host and on all three joined copies (" + Owners(r, "u-kanerah") + ")");
        Check(r.H.OwnerOf("u-kalikke") == bo, "follow: on the host's table Kalikke (waiting, out of the party) stays Bo's for the switch back (" + Owners(r, "u-kalikke") + ")");
        Check(r.All.All(s => s.OwnerOf("u-amiri") == ann && s.OwnerOf("u-linzi") == cy), "follow: Ann's and Cy's characters did not move");
        Check(r.HG.Logs.Any(l => l.Contains("Kanerah took Kalikke's place and stays Bo's character")), "follow: the host's log says so");

        r.Swap("u-kanerah", "u-kalikke", "Kalikke");
        act = r.H.DualSwitched("u-kanerah", "u-kalikke", false, true, "Kanerah", "Kalikke");
        r.Step(2);
        Check(act == Dualowner.Act.None && r.All.All(s => s.OwnerOf("u-kalikke") == bo) && r.H.OwnerOf("u-kanerah") == bo, "follow: switching back hands nothing over: Kalikke is Bo's on every copy, Kanerah stays Bo's on the host's table (" + act + ", " + Owners(r, "u-kalikke") + ")");

        Check(a.S.DualSwitched("u-kalikke", "u-kanerah", false, true) == Dualowner.Act.None, "follow: a joined copy's own run of the switch hands nothing over");
        Check(r.H.DualSwitched("u-kalikke", "u-kanerah", true, true) == Dualowner.Act.None && r.H.DualSwitchesFollowed == 1, "follow: a refused switch (the twin still in the party) changes nothing");

        // a host's twin: nothing to hand over
        Check(r.H.DualSwitched("u-host-twin", "u-host-pair", false, true) == Dualowner.Act.None && r.H.OwnerOf("u-host-pair") == Session.HostId, "host: the host's twin: the one in stays the host's");

        // the host handed the waiting sister to someone else earlier: the switch puts her with the body's player
        r.Swap("u-kalikke", "u-kanerah", "Kanerah");
        r.Step(1);
        r.H.Assign("u-kalikke", cy);
        r.Step(1);
        r.Swap("u-kanerah", "u-kalikke", "Kalikke");
        act = r.H.DualSwitched("u-kanerah", "u-kalikke", false, true, "Kanerah", "Kalikke");
        r.Step(2);
        Check(act == Dualowner.Act.Assign && r.All.All(s => s.OwnerOf("u-kalikke") == bo), "follow: the waiting sister was Cy's; the one coming in takes the body's player, Bo (" + Owners(r, "u-kalikke") + ")");
        r.Stop();
    }

    static void Away()
    {
        var r = new Rig();
        P a = r.Join("Ann"), b = r.Join("Bo"), c = r.Join("Cy");
        r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(1);
        int cy = c.S.LocalId;
        r.H.Assign("u-kalikke", cy);
        r.Step(1);
        c.S.Stop(); r.Step(2);
        Check(r.H.Players.All(p => p.Id != cy) && r.H.HomeOf("u-kalikke") == cy && r.H.OwnerOf("u-kalikke") == Session.HostId, "away: Cy left; Kalikke is still Cy's, the host plays her (home " + r.H.HomeOf("u-kalikke") + ", control " + r.H.OwnerOf("u-kalikke") + ")");
        r.Swap("u-kalikke", "u-kanerah", "Kanerah");
        Dualowner.Act act = r.H.DualSwitched("u-kalikke", "u-kanerah", false, true, "Kalikke", "Kanerah");
        r.Step(1);
        Check(act == Dualowner.Act.AssignAway && r.H.HomeOf("u-kanerah") == cy && r.H.OwnerOf("u-kanerah") == Session.HostId, "away: Kanerah came in while Cy was away: Cy's, the host plays her (" + act + ", home " + r.H.HomeOf("u-kanerah") + ")");
        Check(r.HG.Logs.Any(l => l.Contains("they are away")), "away: the host's log says the host plays her until they are back");
        r.Rejoin(c);
        r.Until(() => c.S.Welcomed, 20); r.Step(2);
        Check(c.S.LocalId == cy && r.H.OwnerOf("u-kanerah") == cy && c.S.OwnerOf("u-kanerah") == cy, "away: Cy is back: Kanerah is Cy's again on the host and on Cy's copy (" + r.H.OwnerOf("u-kanerah") + ", " + c.S.OwnerOf("u-kanerah") + ")");
        r.Stop();
    }

    static void Off()
    {
        var r = new Rig();
        P a = r.Join("Ann"), b = r.Join("Bo");
        r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(1);
        int bo = b.S.LocalId;
        r.H.Assign("u-kalikke", bo);
        r.Step(1);
        r.Swap("u-kalikke", "u-kanerah", "Kanerah");
        Dualowner.Act act = r.H.DualSwitched("u-kalikke", "u-kanerah", false, true, "Kalikke", "Kanerah");
        r.Step(1);
        Check(act == Dualowner.Act.None && r.All.All(s => s.OwnerOf("u-kanerah") == Session.HostId), "off: the sister who comes in stays the host's, as before (" + Owners(r, "u-kanerah") + ")");
        r.Stop();
    }

    /// <summary>PC fixture job 2026-12-15 (twins-taldor-leave): twins-link makes room for Kalikke in a party of any size.</summary>
    static void Room()
    {
        Check(Dualowner.MembersToReserve(6, false) == 1 && Dualowner.MembersToReserve(5, false) == 0, "a party of six sends one member away, five has room");
        Check(Dualowner.MembersToReserve(7, false) == 2 && Dualowner.MembersToReserve(8, false) == 3, "a party above the cap sends enough away that the recruit stays in the party (Recruit: more than 6 goes to the reserve)");
        Check(Dualowner.MembersToReserve(7, true) == 0, "a twin already in the party: nobody is sent away");
    }

}
