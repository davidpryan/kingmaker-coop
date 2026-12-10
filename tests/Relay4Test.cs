// Four players (a host and three joined copies) over the in-memory PartyHub: the relays the two-player tests cannot
// show, because there is always exactly one "other" copy there. Game-free; each copy is a real Session.
//   orders     every order kind a player can give goes host -> the other two joined copies and not back to its sender;
//              a copy never runs or relays an order for a character that is not theirs; forced actions (host-decided)
//              from a joined copy are refused; the host's own and host-decided orders reach all three
//   hold       the hold-to-play key (#380) of one, two, then three players is counted on every other copy and on no
//              copy's own count; a holder that is cut off stops slowing the others by itself
//   autopause  one player's auto-pause (#217) is named on the host and on the other two copies, not on the sender's
//   pause      a pause or unpause by any of three joined players reaches all four copies
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class Relay4Test
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[relay4] " + what); if (!ok) failed++; }

    sealed class P { public string Name; public RecoverFakeGame G; public Session S; public PartyHubEnd End; }

    sealed class Rig
    {
        public readonly RecoverFakeGame HG = new RecoverFakeGame("r4-host");
        public readonly Session H;
        public readonly PartyHub Hub = new PartyHub();
        public readonly List<P> Players = new List<P>();
        public P A, B, C;
        readonly Func<string, Func<string>> _states;
        public Rig(Func<string, Func<string>> switchStates = null)
        {
            _states = switchStates;
            HG.Digest["area"] = "Oleg";
            H = new Session(HG) { ReadySaveMinutes = 0 };
            if (_states != null) { H.BothSwitchesState = _states("Host"); H.ApplyHostSwitches = null; }
            H.StartHost(Hub, "Host", "hosting");
            A = Join("Ann"); B = Join("Bo"); C = Join("Cy");
            Until(() => Players.All(p => p.S.Welcomed), 20);
            foreach (P p in Players) H.Assign(Unit(p), p.S.LocalId);
            Step(2);
        }
        P Join(string name)
        {
            var p = new P { Name = name, G = new RecoverFakeGame("r4-" + name) };
            p.G.Digest["area"] = "Oleg";
            p.S = new Session(p.G) { PlayerKey = "key-" + name };
            if (_states != null) { p.S.BothSwitchesState = _states(name); p.S.ApplyHostSwitches = null; }
            Players.Add(p);
            P me = p;
            Func<ITransport> connect = () => { me.End = Hub.Connect(); return me.End; };
            p.S.Join(connect(), name, "joining", connect, "mem:" + name);
            return p;
        }
        public IEnumerable<Session> All { get { return new[] { H }.Concat(Players.Select(p => p.S)); } }
        public Action EachTick = () => { };
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) { EachTick(); foreach (Session s in All.ToList()) s.Update(0.05f); } }
        public bool Until(Func<bool> done, double seconds) { for (double e = 0; e < seconds && !done(); e += 0.25) Step(0.25); return done(); }
        public void Stop() { foreach (Session s in All) s.Stop(); }
        public IEnumerable<RecoverFakeGame> Games { get { return new[] { HG }.Concat(Players.Select(p => p.G)); } }
    }

    public static int Run()
    {
        failed = 0;
        bool seats = FeatureSwitches.On(FeatureSwitches.Seats), hold = FeatureSwitches.On(FeatureSwitches.HoldSlow), who = FeatureSwitches.On(FeatureSwitches.WhoPaused);
        try
        {
            FeatureSwitches.Set(FeatureSwitches.Seats, true);
            FeatureSwitches.Set(FeatureSwitches.HoldSlow, true);
            FeatureSwitches.Set(FeatureSwitches.WhoPaused, true);
            Orders();
            Hold();
            AutoPause();
            Pauses();
            Switches();
        }
        finally { FeatureSwitches.Set(FeatureSwitches.Seats, seats); FeatureSwitches.Set(FeatureSwitches.HoldSlow, hold); FeatureSwitches.Set(FeatureSwitches.WhoPaused, who); }
        Console.WriteLine(failed == 0 ? "RELAY4 ALL PASSED" : "RELAY4 " + failed + " FAILED");
        return failed;
    }

    static string Unit(P p) { return p.Name == "Ann" ? "u-amiri" : p.Name == "Bo" ? "u-linzi" : "u-valerie"; }
    static int Count(RecoverFakeGame g, string unit, CommandKind k) { return g.Executed.Count(c => c.UnitId == unit && c.Kind == k); }

    static void Orders()
    {
        var r = new Rig();
        Check(r.Players.All(p => p.S.Welcomed) && r.Players.Select(p => p.S.LocalId).Distinct().Count() == 3, "orders: three joined players with their own ids");
        // every order a player can give, from each of the three owners
        CommandKind[] given = { CommandKind.Move, CommandKind.Attack, CommandKind.Ability, CommandKind.Interact, CommandKind.LootUnit, CommandKind.ActivateAbility,
            CommandKind.SwitchWeaponSet, CommandKind.InteractUnit, CommandKind.Stop, CommandKind.Hold };
        foreach (P p in r.Players)
        {
            string unit = Unit(p);
            foreach (CommandKind k in given)
            {
                bool ran = p.S.OnLocalCommand(unit, new CommandMsg { UnitId = unit, Kind = k, HasPoint = true, X = 1, Y = 2 });
                if (!ran) Check(false, "orders: " + p.Name + "'s own " + k + " order is allowed to run here (" + p.S.LastVerdict + ")");
            }
            r.Step(1);
        }
        foreach (P p in r.Players)
        {
            string unit = Unit(p);
            var seen = new List<string>();
            foreach (CommandKind k in given)
            {
                int onHost = Count(r.HG, unit, k);
                int others = r.Players.Where(q => q != p).Sum(q => Count(q.G, unit, k));
                int own = Count(p.G, unit, k);
                if (onHost != 1 || others != 2 || own != 0) seen.Add(k + " host " + onHost + " others " + others + " sender " + own);
            }
            Check(seen.Count == 0, "orders: all " + given.Length + " kinds from " + p.Name + " run once on the host and once on each of the other two joined copies, never echoed to the sender" + (seen.Count == 0 ? "" : " (" + string.Join("; ", seen.ToArray()) + ")"));
        }

        // an order for someone else's character: not run anywhere, not relayed
        int before = r.Games.Sum(g => g.Executed.Count);
        bool bRan = r.B.S.OnLocalCommand("u-amiri", new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = 9 });
        r.Step(1);
        Check(!bRan && r.Games.Sum(g => g.Executed.Count) == before, "orders: Bo may not order Ann's character: refused on Bo's copy, nothing runs on any copy (" + r.B.S.LastVerdict + ")");

        // a forged order for someone else's character sent past the local check: the host ignores and does not relay it
        r.B.End.Send(0, Protocol.Encode(new Message { Type = MsgType.Command, Command = new CommandMsg { UnitId = "u-amiri", Kind = CommandKind.Move, HasPoint = true, X = 10 } }));
        r.Step(1);
        Check(r.Games.Sum(g => g.Executed.Count) == before, "orders: a forged order for Ann's character from Bo is ignored by the host and not relayed");
        r.B.End.Send(0, Protocol.Encode(new Message { Type = MsgType.Command, Command = new CommandMsg { UnitId = "u-linzi", Kind = CommandKind.AttackOfOpportunity, HasPoint = true, X = 11 } }));
        r.Step(1);
        Check(r.Games.Sum(g => g.Executed.Count) == before, "orders: a forced action (host-decided kind) sent by a joined copy for its own character is refused");

        // the host's orders and the rules' forced actions reach all three
        foreach (CommandKind k in new[] { CommandKind.AttackOfOpportunity, CommandKind.RunAway, CommandKind.SelfHarm, CommandKind.DoNothing })
        {
            r.H.OnLocalCommand("u-valerie", new CommandMsg { UnitId = "u-valerie", Kind = k });
            r.Step(0.5);
        }
        Check(new[] { CommandKind.AttackOfOpportunity, CommandKind.RunAway, CommandKind.SelfHarm, CommandKind.DoNothing }.All(k => r.Players.All(p => Count(p.G, "u-valerie", k) == 1)),
            "orders: the four host-decided kinds for Cy's character run once on each of the three joined copies");
        r.H.OnLocalCommand("u-main", new CommandMsg { UnitId = "u-main", Kind = CommandKind.Move, HasPoint = true, X = 5 });
        r.Step(0.5);
        Check(r.Players.All(p => Count(p.G, "u-main", CommandKind.Move) == 1), "orders: the host's own order reaches all three joined copies");
        r.Stop();
    }

    static void Hold()
    {
        var r = new Rig();
        bool a = false, b = false, c = false;
        r.EachTick = () => { r.A.S.NoteOwnHold(a); r.B.S.NoteOwnHold(b); r.C.S.NoteOwnHold(c); };
        r.Step(1);
        Check(r.Players.All(p => p.S.HoldScale == 0f) && r.H.HoldScale == 0f, "hold: nobody holds: every copy at the game's own speed");
        a = true; r.Step(1.5);
        Check(r.H.HoldersNow == 1 && r.B.S.HoldersNow == 1 && r.C.S.HoldersNow == 1 && r.A.S.HoldersNow == 0, "hold: Ann holds: the host, Bo and Cy count one holder, Ann none (" + r.H.HoldersNow + "," + r.B.S.HoldersNow + "," + r.C.S.HoldersNow + "," + r.A.S.HoldersNow + ")");
        Check(r.H.HoldScale == HoldSlow.Scale && r.B.S.HoldScale == HoldSlow.Scale && r.C.S.HoldScale == HoldSlow.Scale && r.A.S.HoldScale == 0f, "hold: and they run at the slowed speed while Ann's own game sets hers");
        b = true; r.Step(1.5);
        Check(r.H.HoldersNow == 2 && r.C.S.HoldersNow == 2 && r.A.S.HoldersNow == 1 && r.B.S.HoldersNow == 1, "hold: Ann and Bo hold: the host and Cy count two, each of them counts the other (" + r.H.HoldersNow + "," + r.C.S.HoldersNow + "," + r.A.S.HoldersNow + "," + r.B.S.HoldersNow + ")");
        a = false; r.Step(1.5);
        Check(r.H.HoldersNow == 1 && r.C.S.HoldersNow == 1 && r.A.S.HoldersNow == 1 && r.B.S.HoldersNow == 0 && r.B.S.HoldScale == 0f, "hold: Ann lets go: Bo's copy is back at the game's own speed, the others still see Bo");
        b = false; r.Step(1);
        Check(r.Players.All(p => p.S.HoldersNow == 0) && r.H.HoldersNow == 0, "hold: nobody holds again: all counts zero");
        // a holder cut off for good: the others stop slowing within the expiry
        c = true; r.Step(1.5);
        Check(r.A.S.HoldersNow == 1 && r.H.HoldScale == HoldSlow.Scale, "hold: Cy holds");
        r.C.End.Disconnect(0); c = false;
        r.Step(HoldSlow.ExpireSeconds + 2);
        Check(r.H.HoldScale == 0f && r.A.S.HoldScale == 0f && r.B.S.HoldScale == 0f, "hold: Cy is cut off while holding: the others are back at the game's own speed within " + HoldSlow.ExpireSeconds + " s (host " + r.H.HoldScale + ", Ann " + r.A.S.HoldScale + ", Bo " + r.B.S.HoldScale + ")");
        r.Stop();
    }

    static void AutoPause()
    {
        var r = new Rig();
        r.Step(1);
        r.B.S.NoteOwnAutoPause("Valerie"); r.B.G.Paused = true;
        r.Step(2);
        Check(r.HG.Paused && r.A.G.Paused && r.C.G.Paused, "autopause: Bo's pause reached the host and the other two copies");
        string want = "Paused by Bo's auto-pause (Valerie)";
        Check(r.H.PauseByNotice == want && r.A.S.PauseByNotice == want && r.C.S.PauseByNotice == want, "autopause: the host and both other copies name Bo's auto-pause (" + r.H.PauseByNotice + " / " + r.A.S.PauseByNotice + " / " + r.C.S.PauseByNotice + ")");
        Check(r.B.S.PauseByNotice.IndexOf("auto-pause", StringComparison.Ordinal) < 0, "autopause: Bo is not told about his own (" + r.B.S.PauseByNotice + ")");
        r.Stop();
    }

    static void Switches()
    {
        string host = "pithost", ann = "pithost", bo = "-", cy = "mirrorhost,pithost";
        var r = new Rig(n => n == "Host" ? (Func<string>)(() => host) : n == "Ann" ? (Func<string>)(() => ann) : n == "Bo" ? (Func<string>)(() => bo) : (Func<string>)(() => cy));
        r.Step(4);
        Func<Session, string, bool> warnsAbout = (s, who) => s.Warnings.Any(w => w.StartsWith("Switches that need both copies differ from " + who + ":"));
        Check(!warnsAbout(r.H, "Ann") && warnsAbout(r.H, "Bo") && warnsAbout(r.H, "Cy"), "switches: the host warns about Bo and Cy, whose switches differ, and not about Ann, whose match (" + string.Join(" | ", r.H.Warnings.ToArray()) + ")");
        Check(r.H.SwitchesDiffering == 2 && r.A.S.SwitchesDiffering == 0 && r.B.S.SwitchesDiffering == 1 && r.C.S.SwitchesDiffering == 1, "switches: differing counts: host 2, Ann 0, Bo 1, Cy 1 (" + r.H.SwitchesDiffering + "," + r.A.S.SwitchesDiffering + "," + r.B.S.SwitchesDiffering + "," + r.C.S.SwitchesDiffering + ")");
        Check(r.A.S.Warnings.All(w => !w.StartsWith("Switches that need both")) && r.B.S.Warnings.Any(w => w.StartsWith("Switches that need both copies differ from the host:")) && !r.B.S.Warnings.Any(w => w.Contains("Cy") && w.StartsWith("Switches that need both")),
            "switches: joined copies compare with the host only: Bo warns about the host, never about Cy");
        bo = "pithost"; cy = "pithost"; r.Step(4);
        Check(r.H.SwitchesDiffering == 0 && !r.H.Warnings.Any(w => w.StartsWith("Switches that need both")), "switches: Bo and Cy switch to match: the host's warnings go");
        host = "-"; r.Step(4);
        Check(r.H.SwitchesDiffering == 3 && r.A.S.SwitchesDiffering == 1 && r.B.S.SwitchesDiffering == 1 && r.C.S.SwitchesDiffering == 1, "switches: the host switches one off during the session: all three joined copies and the host see the difference (" + r.H.SwitchesDiffering + ")");
        r.C.S.Stop(); r.Step(3);
        Check(r.H.SwitchesDiffering == 2 && !warnsAbout(r.H, "Cy"), "switches: Cy leaves: the host's count and warning for Cy go (" + r.H.SwitchesDiffering + ")");
        r.Stop();
    }

    static void Pauses()
    {
        var r = new Rig();
        r.Step(1);
        foreach (P p in r.Players)
        {
            p.G.Paused = true; r.Step(1.5);
            bool all = r.HG.Paused && r.Players.All(q => q.G.Paused);
            Check(all, "pause: " + p.Name + " pauses: all four copies are paused");
            Check(r.H.PauseByNotice.IndexOf(p.Name, StringComparison.Ordinal) >= 0, "pause: the host's notice names " + p.Name + " (" + r.H.PauseByNotice + ")");
            P other = r.Players.First(q => q != p);
            other.G.Paused = false; r.Step(1.5);
            Check(!r.HG.Paused && r.Players.All(q => !q.G.Paused), "pause: " + other.Name + " unpauses: all four copies run again");
        }
        r.Stop();
    }
}
