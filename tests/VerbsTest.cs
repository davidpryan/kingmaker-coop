// Step S3 of docs/research/players-architecture.md (src/Verbs.cs, switch "verbgate"): every request a joined copy sends
// about one character is checked once on the host. Game-free: the rule, then a host and three players on
// RecoverFakeGame over PartyHub (as EntitiesTest).
using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class VerbsTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[verbs] " + what); if (!ok) failed++; }

    public static int Run() { return NoHold.Around(RunWithoutHold); }   // switch "rejoinhold" off: the away gate looks at the path after a hold (tests/RejoinholdTest.cs; alone it failed with the hold on)
    static int RunWithoutHold()
    {
        failed = 0;
        bool gateWas = FeatureSwitches.On(FeatureSwitches.VerbGate), tableWas = FeatureSwitches.On(FeatureSwitches.Entitytable);
        try { Rules(); Copies(true); Copies(false); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.VerbGate, gateWas); FeatureSwitches.Set(FeatureSwitches.Entitytable, tableWas); }
        Console.WriteLine(failed == 0 ? "VERBS PASSED" : "VERBS " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        Check(Verbs.Doubled() == null, "no topic is listed twice (" + Verbs.Doubled() + ")");
        Check(Verbs.All.All(v => !string.IsNullOrEmpty(v.Topic) && !string.IsNullOrEmpty(v.UnitField) && !string.IsNullOrEmpty(v.What)), "every verb names its topic, unit field and words");
        Verbs.Verb t = Verbs.Find("toggles.set"), lu = Verbs.Find("levelup"), cf = Verbs.Find("castfix.ask");
        Check(t != null && !t.OwnAnswer && !t.Quiet && lu != null && lu.OwnAnswer && cf != null && cf.Quiet && Verbs.Find("snap.ack") == null, "toggles answered here, level-up by its handler, castfix quietly; other topics are not verbs");
        Check(Verbs.UnitIn(t, new Dictionary<string, string> { { "unit", "u-a" } }) == "u-a" && Verbs.UnitIn(t, new Dictionary<string, string>()) == null && Verbs.UnitIn(Verbs.Find("local.interact"), new Dictionary<string, string> { { "user", "u-b" } }) == "u-b", "the unit is read from the verb's own field");
        Check(Verbs.Decide(t, "u-a", 2, 2) == Verbs.Gate.Pass && Verbs.Decide(t, "u-a", 2, 3) == Verbs.Gate.Refuse && Verbs.Decide(lu, "u-a", 2, 3) == Verbs.Gate.CountOnly, "pass for the controller, refuse or count for anyone else");
        Check(Verbs.Decide(null, "u-a", 2, 3) == Verbs.Gate.Pass && Verbs.Decide(t, null, 2, 3) == Verbs.Gate.Pass, "not a verb, or no unit named: passed on as before");
        Check(Verbs.Why(t, "Amiri", "Ann", false) == "a toggle for Amiri was not done: Amiri is Ann's character" && Verbs.Why(t, "Amiri", "the host", true).Contains("until their player is back"), "the player's line names the character and why");
    }

    sealed class P { public string Name; public RecoverFakeGame G; public Session S; public PartyHubEnd End; }

    static void Copies(bool on)
    {
        string tag = on ? "gate on: " : "gate off: ";
        FeatureSwitches.Set(FeatureSwitches.VerbGate, on);
        FeatureSwitches.Set(FeatureSwitches.Entitytable, true);
        var hg = new RecoverFakeGame("vb-host"); hg.Digest["area"] = "Oleg";
        var host = new Session(hg) { ReadySaveMinutes = 0 };
        var hub = new PartyHub();
        host.StartHost(hub, "Host", "hosting");
        var players = new List<P>();
        Func<string, P> join = name =>
        {
            var p = new P { Name = name, G = new RecoverFakeGame("vb-" + name) };
            p.G.Digest["area"] = "Oleg";
            p.S = new Session(p.G) { PlayerKey = "key-" + name };
            P me = p;
            Func<ITransport> connect = () => { me.End = hub.Connect(); return me.End; };
            p.S.Join(connect(), name, "joining", connect, "mem:" + name);
            players.Add(p);
            return p;
        };
        Action<double> step = seconds => { for (double e = 0; e < seconds; e += 0.05) { host.Update(0.05f); foreach (P p in players.ToList()) p.S.Update(0.05f); } };
        try
        {
            P a = join("Ann"), b = join("Bo"), c = join("Cy");
            for (double e = 0; e < 10 && !players.All(p => p.S.Welcomed); e += 0.25) step(0.25);
            step(2);
            host.Assign("u-amiri", a.S.LocalId); host.Assign("u-linzi", b.S.LocalId);
            step(2);
            Func<string, int> got = topic => hg.GameMessages.Count(x => x.Contains(":" + topic + ":"));

            int before = got("toggles.set");
            a.S.SendGame("toggles.set", new Dictionary<string, string> { { "unit", "u-amiri" }, { "guid", "g" }, { "on", "1" } });
            step(1);
            Check(got("toggles.set") == before + 1, tag + "Ann's toggle for her own Amiri reaches the host's game");

            before = got("toggles.set");
            b.S.SendGame("toggles.set", new Dictionary<string, string> { { "unit", "u-amiri" }, { "guid", "g" }, { "on", "1" } });
            step(1);
            Check(got("toggles.set") == before + (on ? 0 : 1), tag + "Bo's toggle for Ann's Amiri " + (on ? "is stopped at the gate" : "reaches the game (its own check decides)"));
            Check(on ? b.S.LastRefusal.Contains("Amiri") || b.S.LastRefusal.Contains("u-amiri") || b.S.LastRefusal.Contains("that character") : b.S.LastRefusal == "", tag + "Bo is told why (" + b.S.LastRefusal + ")");

            // a tracked request (Hostask fields): the refusal also ends the wait
            int acks = b.G.GameMessages.Count(x => x.Contains(":" + Hostask.AckTopic + ":") && x.Contains("ok=0"));
            b.S.SendGame("local.interact", new Dictionary<string, string> { { "user", "u-amiri" }, { "tag", "door" }, { Hostask.KeyField, "local:door" }, { Hostask.ReqField, "7" }, { Hostask.EpochField, "0" } });
            step(1);
            int acksNow = b.G.GameMessages.Count(x => x.Contains(":" + Hostask.AckTopic + ":") && x.Contains("ok=0"));
            Check(on ? acksNow == acks + 1 : acksNow == acks, tag + "a tracked request gets req.ack with ok=0 at once (" + (acksNow - acks) + ")");

            // quiet: counted, no line
            string lastLine = c.S.LastRefusal;
            c.S.SendGame("castfix.ask", new Dictionary<string, string> { { "unit", "u-amiri" } });
            step(1);
            Check(c.S.LastRefusal == lastLine && (!on || host.VerbsRefused.ContainsKey("castfix.ask")), tag + "a background ask is refused without a line on screen");

            // own answer: counted, passed on
            before = got("levelup");
            b.S.SendGame("levelup", new Dictionary<string, string> { { "unit", "u-amiri" }, { "level", "2" } });
            step(1);
            Check(got("levelup") == before + 1 && (host.VerbsCounted.ContainsKey("levelup") == on), tag + "a level-up for someone else's character still reaches its handler, which answers it (counted: " + host.VerbsCounted.ContainsKey("levelup") + ")");

            // Ann leaves: the host plays Amiri; a late request from Bo names that
            a.End.Disconnect(0); step(2);
            b.S.SendGame("players.stealth", new Dictionary<string, string> { { "unit", "u-amiri" }, { "on", "1" } });
            step(1);
            Check(!on || b.S.LastRefusal.Contains("until their player is back"), tag + "while Ann is away the line says the host plays her character (" + b.S.LastRefusal + ")");
            before = got("toggles.set");
            b.S.SendGame("toggles.set", new Dictionary<string, string> { { "unit", "u-linzi" }, { "guid", "g" }, { "on", "0" } });
            step(1);
            Check(got("toggles.set") == before + 1, tag + "Bo's own Linzi still passes");
        }
        finally { host.Stop(); foreach (P p in players) p.S.Stop(); }
    }
}
