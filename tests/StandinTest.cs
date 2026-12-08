// Thread "standin" (docs/design/N-PLAYER.md section 2.3, D3): a joined player names who plays their characters while
// they are away or gone. Game-free: the rule (src/Standin.cs), then a host and three joined players on RecoverFakeGame
// over PartyHub (in memory, as EntitiesTest), with the host granting and taking back control in its entity table.
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class StandinTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[standin] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        bool tableWas = FeatureSwitches.On(FeatureSwitches.Entitytable), standinWas = FeatureSwitches.On(FeatureSwitches.Standin), windowsWas = FeatureSwitches.On(FeatureSwitches.HostWindows);
        try { Rule(); Book(); FeatureSwitches.Set(FeatureSwitches.Entitytable, true); FeatureSwitches.Set(FeatureSwitches.Standin, true); FeatureSwitches.Set(FeatureSwitches.HostWindows, true); Copies(); NextSession(); Off(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.Entitytable, tableWas); FeatureSwitches.Set(FeatureSwitches.Standin, standinWas); FeatureSwitches.Set(FeatureSwitches.HostWindows, windowsWas); }
        Console.WriteLine(failed == 0 ? "STANDIN PASSED" : "STANDIN " + failed + " FAILED");
        return failed;
    }

    const int H = Session.HostId;

    static void Rule()
    {
        Check(Standin.Who(2, true, 3, true, H) == 2, "rule: a present owner plays their own");
        Check(Standin.Who(2, false, 3, true, H) == 3, "rule: away, the named player who is present plays them");
        Check(Standin.Who(2, false, 3, false, H) == H, "rule: the named player is away or gone too: the host");
        Check(Standin.Who(2, false, -1, false, H) == H, "rule: nobody named: the host (D3 default)");
        Check(Standin.Who(2, false, 2, true, H) == H, "rule: naming yourself counts as nobody");
        Check(Standin.Who(2, false, H, true, H) == H, "rule: naming the host is the host");
        Check(Standin.Away(Activity.Esc) && Standin.Away(Activity.Kingdom) && Standin.Away("saveload") && Standin.Away("settings"), "away: the Esc menu (and its save/load and settings windows), the kingdom screens");
        Check(!Standin.Away(Activity.Window) && !Standin.Away("inventory") && !Standin.Away("levelup") && !Standin.Away("spellbook") && !Standin.Away("vendor"), "away: not the windows a player manages their own characters in");
        Check(!Standin.Away(Activity.Away), "away: not the game in the background (test copies on one machine always are; a player looking elsewhere is still there)");
        string desc = FeatureSwitches.All.First(f => f.Name == FeatureSwitches.Standin).Description;
        Check(desc.Contains("the game in the background, do not count as away") && !desc.Contains("or gone (not"), "A11: the switch text says the game in the background does not count as away (as Standin.Away)");
        Check(!Standin.Away("") && !Standin.Away(Activity.GameOver), "away: not nothing, not the game-over screen");
        Check(Standin.Line("Ann", "Bo", false, false).Contains("Bo plays") && Standin.Line("Ann", "", false, true).Contains("the host plays") && Standin.Line("Ann", "Bo", true, false).Contains("Ann is back"), "lines name who plays");
    }

    static void Book()
    {
        var b = new StandinBook();
        Func<int, bool> inSession = id => id == 2 || id == 3;
        Check(b.NamedFor(2) == -1, "book: nobody named at first");
        Check(b.Name(2, 3, H, inSession) == null && b.NamedFor(2) == 3, "book: Ann (2) names Bo (3)");
        Check(b.Name(2, 2, H, inSession) != null && b.NamedFor(2) == 3, "book: naming yourself is refused and changes nothing");
        Check(b.Name(2, 9, H, inSession) != null && b.NamedFor(2) == 3, "book: a player not in the session is refused");
        Check(b.Name(2, -1, H, inSession) == null && b.NamedFor(2) == -1, "book: -1 goes back to the host");
        Check(b.Name(2, H, H, inSession) == null && b.NamedFor(2) == -1, "book: the host's id is the same as -1");
        b.Name(2, 3, H, inSession);
        Check(!b.AwayLongEnough(2, true, 100), "book: away just now is not long enough");
        Check(!b.AwayLongEnough(2, true, 100 + Standin.AfterSeconds - 0.1), "book: not before " + Standin.AfterSeconds + " s");
        Check(b.AwayLongEnough(2, true, 100 + Standin.AfterSeconds), "book: after " + Standin.AfterSeconds + " s away");
        Check(!b.AwayLongEnough(2, false, 106) && !b.AwayLongEnough(2, true, 107), "book: back in between starts the clock again");
        Check(b.Summary() == "2->3", "book: summary (" + b.Summary() + ")");
        b.Forget(3);
        Check(b.NamedFor(2) == -1 && b.Count == 0, "book: forgetting Bo forgets him as anyone's stand-in");
    }

    // ------------------------------------------------------------ sessions

    sealed class P { public string Name; public RecoverFakeGame G; public Session S; public PartyHubEnd End; }

    sealed class Rig
    {
        public readonly RecoverFakeGame HG = new RecoverFakeGame("si-host");
        public readonly Session Host;
        public readonly PartyHub Hub = new PartyHub();
        public readonly List<P> Players = new List<P>();
        public Rig()
        {
            HG.Digest["area"] = "Oleg";
            Host = new Session(HG) { ReadySaveMinutes = 0 };
            Host.StartHost(Hub, "Host", "hosting");
        }
        public P Join(string name)
        {
            var p = new P { Name = name, G = new RecoverFakeGame("si-" + name) };
            p.G.Digest["area"] = "Oleg";
            p.S = new Session(p.G) { PlayerKey = "key-" + name };
            P me = p;
            Func<ITransport> connect = () => { me.End = Hub.Connect(); return me.End; };
            p.S.Join(connect(), name, "joining", connect, "mem:" + name);
            Players.Add(p);
            return p;
        }
        public IEnumerable<Session> All { get { return new[] { Host }.Concat(Players.Select(p => p.S)); } }
        public void Step(double seconds) { for (double e = 0; e < seconds; e += 0.05) foreach (Session s in All.ToList()) s.Update(0.05f); }
        public bool Until(Func<bool> done, double seconds) { for (double e = 0; e < seconds && !done(); e += 0.25) Step(0.25); return done(); }
        public void Stop() { foreach (Session s in All) s.Stop(); }
    }

    static CommandMsg Move(string unit) { return new CommandMsg { UnitId = unit, Kind = CommandKind.Move, HasPoint = true, X = 3 }; }
    static int Ran(RecoverFakeGame g, string unit) { return g.Executed.Count(c => c.UnitId == unit && c.Kind == CommandKind.Move); }

    static Rig Three(out P ann, out P bo, out P cy)
    {
        var r = new Rig();
        ann = r.Join("Ann"); bo = r.Join("Bo"); cy = r.Join("Cy");
        r.Until(() => r.Players.All(p => p.S.Welcomed), 10); r.Step(2);
        r.Host.Assign("u-amiri", ann.S.LocalId); r.Host.Assign("u-linzi", bo.S.LocalId);
        r.Step(2);
        return r;
    }

    static void Copies()
    {
        P ann, bo, cy;
        Rig r = Three(out ann, out bo, out cy);
        try
        {
            Check(r.Players.All(p => p.S.Welcomed) && r.Host.OwnerOf("u-amiri") == ann.S.LocalId, "copies: three joined, Amiri is Ann's");
            Check(ann.S.NameStandin(bo.S.LocalId) == null, "copies: Ann names Bo");
            r.Step(1);
            Check(r.Host.StandinOf(ann.S.LocalId) == bo.S.LocalId, "copies: the host knows Ann named Bo (" + r.Host.StandinSummary() + ")");
            Check(r.Host.OwnerOf("u-amiri") == ann.S.LocalId, "copies: nothing moves while Ann is present");

            // Ann opens the Esc menu: after 5 s Bo controls Amiri on every copy; she is still Ann's.
            ann.S.LocalActivity = Activity.Esc;
            r.Step(3);
            Check(r.Host.OwnerOf("u-amiri") == ann.S.LocalId, "away 3 s: still Ann's (a quick look does not move control)");
            r.Step(4);
            Check(r.Host.OwnerOf("u-amiri") == bo.S.LocalId && r.Host.HomeOf("u-amiri") == ann.S.LocalId && r.Host.GrantReasonOf("u-amiri") == Standin.AwayReason,
                "away 7 s: Bo controls Amiri on the host, Ann still owns her (" + r.Host.EntityRow("u-amiri") + ")");
            r.Until(() => r.Players.All(p => p.S.OwnerOf("u-amiri") == bo.S.LocalId), 5);
            Check(r.Players.All(p => p.S.OwnerOf("u-amiri") == bo.S.LocalId), "away: every copy hears Bo controls Amiri");
            int ran = Ran(r.HG, "u-amiri");
            Check(bo.S.OnLocalCommand("u-amiri", Move("u-amiri")), "away: Bo orders Amiri (" + bo.S.LastVerdict + ")");
            r.Step(1);
            Check(Ran(r.HG, "u-amiri") == ran + 1, "away: the host runs Bo's order for Amiri");
            Check(!cy.S.OnLocalCommand("u-amiri", Move("u-amiri")), "away: Cy may not (" + cy.S.LastVerdict + ")");
            Check(!ann.S.OnLocalCommand("u-amiri", Move("u-amiri")), "away: Ann's own copy leaves her to Bo meanwhile (" + ann.S.LastVerdict + ")");
            Check(r.Players.All(p => p.S.StandinNotice.Contains("Bo plays")), "away: every copy has the line (" + cy.S.StandinNotice + ")");

            // Ann is back: control returns at once.
            ann.S.LocalActivity = "";
            r.Until(() => r.Host.OwnerOf("u-amiri") == ann.S.LocalId, 3);
            Check(r.Host.OwnerOf("u-amiri") == ann.S.LocalId && r.Host.GrantReasonOf("u-amiri") == null, "back: Amiri is Ann's again on the host, no grant left");
            r.Until(() => ann.S.OwnerOf("u-amiri") == ann.S.LocalId, 5);
            Check(ann.S.OnLocalCommand("u-amiri", Move("u-amiri")), "back: Ann orders Amiri again (" + ann.S.LastVerdict + ")");
            Check(ann.S.StandinNotice.Contains("Ann is back"), "back: the line says so (" + ann.S.StandinNotice + ")");

            // The game in the background is not away for this rule.
            ann.S.LocalActivity = Activity.Away;
            r.Step(8);
            Check(r.Host.OwnerOf("u-amiri") == ann.S.LocalId, "background: Ann alt-tabbed for 8 s keeps Amiri");
            ann.S.LocalActivity = "inventory";
            r.Step(8);
            Check(r.Host.OwnerOf("u-amiri") == ann.S.LocalId, "own window: Ann 8 s in her inventory keeps Amiri (her gear changes stay hers)");
            ann.S.LocalActivity = "";

            // Bo is away too: nobody named is present, so the host's own rule (owneraway) covers Ann; no grant to Bo.
            bo.S.LocalActivity = Activity.Esc;
            ann.S.LocalActivity = Activity.Esc;
            r.Step(7);
            Check(r.Host.OwnerOf("u-amiri") == ann.S.LocalId && r.Host.GrantReasonOf("u-amiri") == null, "both away: no stand-in grant; the host plays Amiri by the away rule (" + r.Host.EntityRow("u-amiri") + ")");
            bo.S.LocalActivity = "";
            r.Step(1.5);
            Check(r.Host.OwnerOf("u-amiri") == bo.S.LocalId, "Bo back while Ann is still away: Bo takes Amiri");
            bo.S.LocalActivity = Activity.Esc;
            r.Step(2);
            Check(r.Host.OwnerOf("u-amiri") == bo.S.LocalId, "Bo opens the menu for 2 s: Amiri stays with him (the same 5 s grace, no flapping)");
            r.Step(4.5);
            Check(r.Host.OwnerOf("u-amiri") == ann.S.LocalId && r.Host.GrantReasonOf("u-amiri") == null, "Bo in the menu past 5 s: the grant is taken back (the host's away rule again)");
            bo.S.LocalActivity = ""; ann.S.LocalActivity = "";
            r.Step(1.5);

            // Ann drops: the host takes Amiri ("left"), then Bo, who is present; Ann comes back and has her again.
            ann.S.RejoinFirstSeconds = 20;   // stays gone long enough to see the stand-in take over (rejoinhold, #668, rejoins in 2 s)
            ann.End.Disconnect(0);
            r.Until(() => r.Host.GrantReasonOf("u-amiri") == Standin.LeftReason && r.Host.OwnerOf("u-amiri") == bo.S.LocalId, 15);
            Check(r.Host.OwnerOf("u-amiri") == bo.S.LocalId && r.Host.GrantReasonOf("u-amiri") == Standin.LeftReason, "gone: Bo plays Amiri while Ann is gone (" + r.Host.EntityRow("u-amiri") + ")");
            bool back = r.Until(() => ann.S.Welcomed && r.Host.Players.Count == 4 && r.Host.OwnerOf("u-amiri") == ann.S.LocalId, 90);
            r.Step(2);
            Check(back && r.Host.GrantReasonOf("u-amiri") == null, "rejoin: Ann has Amiri again, from Bo (" + r.Host.EntityRow("u-amiri") + ", " + r.Host.LeaveNotice + ")");
            Check(r.Host.StandinOf(ann.S.LocalId) == bo.S.LocalId, "rejoin: her choice is named again in the new session (" + r.Host.StandinSummary() + ")");

            // Bo leaves while he plays for Ann: the host takes Amiri back from him.
            ann.S.LocalActivity = Activity.Esc;
            r.Step(7);
            Check(r.Host.OwnerOf("u-amiri") == bo.S.LocalId, "Ann away again: Bo has Amiri");
            bo.End.Disconnect(0);
            bo.S.Stop();
            r.Players.Remove(bo);
            r.Step(1.5);
            Check(r.Host.OwnerOf("u-amiri") == ann.S.LocalId && r.Host.GrantReasonOf("u-amiri") == null, "Bo leaves: Amiri goes back from him (the host's away rule for Ann)");
            ann.S.LocalActivity = "";

            // Refusals.
            Check(ann.S.NameStandin(ann.S.LocalId) != null, "refused: Ann cannot name herself");
            Check(r.Host.NameStandin(cy.S.LocalId, cy.S.LocalId) != null, "refused (host side): Cy cannot stand in for Cy");
            Check(r.Host.NameStandin(99, ann.S.LocalId) != null, "refused (host side): a player who is not in the session");
        }
        finally { r.Stop(); }
    }

    /// <summary>Third review pass (700): Ann named Bo yesterday; today Cy joins before Bo and gets Bo's old id. Ann's
    /// choice must find Bo by name, not hand her characters to Cy.</summary>
    static void NextSession()
    {
        P ann, bo, cy;
        Rig r = Three(out ann, out bo, out cy);
        int boOld = bo.S.LocalId;
        try
        {
            ann.S.NameStandin(bo.S.LocalId);
            r.Step(1);
            Check(r.Host.StandinOf(ann.S.LocalId) == bo.S.LocalId, "next session: Ann named Bo");
        }
        finally { r.Stop(); }
        var r2 = new Rig();
        try
        {
            var ann2 = new P { Name = "Ann", G = ann.G, S = ann.S };
            Func<ITransport> connect = () => { ann2.End = r2.Hub.Connect(); return ann2.End; };
            ann2.S.Join(connect(), "Ann", "joining", connect, "mem:Ann");
            r2.Players.Add(ann2);
            r2.Until(() => ann2.S.Welcomed, 10);
            P cy2 = r2.Join("Cy");
            r2.Until(() => cy2.S.Welcomed, 10);
            P bo2 = r2.Join("Bo");
            r2.Until(() => bo2.S.Welcomed, 10); r2.Step(2);
            Check(cy2.S.LocalId == boOld || bo2.S.LocalId != boOld, "next session: Cy now has an id that was Bo's (" + boOld + "), or ids moved");
            Check(r2.Host.StandinOf(ann2.S.LocalId) != cy2.S.LocalId, "next session: Cy is not Ann's stand-in (" + r2.Host.StandinSummary() + ")");
            Check(r2.Host.StandinOf(ann2.S.LocalId) == bo2.S.LocalId, "next session: Bo is found by name (" + r2.Host.StandinSummary() + ")");
        }
        finally { r2.Stop(); }
    }

    static void Off()
    {
        P ann, bo, cy;
        Rig r = Three(out ann, out bo, out cy);
        try
        {
            ann.S.NameStandin(bo.S.LocalId);
            ann.S.LocalActivity = Activity.Esc;
            r.Step(7);
            Check(r.Host.OwnerOf("u-amiri") == bo.S.LocalId, "off: (on first) Bo has Amiri");
            FeatureSwitches.Set(FeatureSwitches.Standin, false);
            r.Step(1.5);
            Check(r.Host.OwnerOf("u-amiri") == ann.S.LocalId && r.Host.GrantReasonOf("u-amiri") == null, "off: switching it off gives Amiri back at once");
            r.Step(5);
            Check(r.Host.OwnerOf("u-amiri") == ann.S.LocalId, "off: nothing is granted while it is off, Ann still away");
        }
        finally { r.Stop(); FeatureSwitches.Set(FeatureSwitches.Standin, true); }
    }
}
