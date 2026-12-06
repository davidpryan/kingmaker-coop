using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using KingmakerCoop;

/// <summary>Issue #386 (switch "healthtrig", opt-in): the host's health and damage triggers run on a joined copy. TCP port 12973.</summary>
static class HealthtrigTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[healthtrig] " + what); if (!ok) failed++; }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); Thread.Sleep(3); } }

    public static int Run() {
        try { Wire(); Channel(); Match(); Switch(); Flow(12983); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "HEALTHTRIG PASSED" : "HEALTHTRIG: " + failed + " FAILED");
        return failed;
    }

    static Healthtrig.Fired Boss() { return new Healthtrig.Fired { Kind = Healthtrig.Unit, FactGuid = "area-guid", FactName = "BossArena", Index = 3, ComponentName = "$UnitHealthTrigger$x", OwnerId = null, TargetId = "boss-1" }; }

    static void Wire()
    {
        Healthtrig.Fired f;
        Check(Healthtrig.Decode(Healthtrig.Encode(Boss()), out f) && f.Kind == Healthtrig.Unit && f.FactGuid == "area-guid" && f.FactName == "BossArena" && f.Index == 3 && f.ComponentName == "$UnitHealthTrigger$x" && f.OwnerId == null && f.TargetId == "boss-1", "a firing goes through with every field (no owner stays no owner)");
        Healthtrig.Fired owned = Boss(); owned.Kind = Healthtrig.DamageType; owned.OwnerId = "u-7";
        Check(Healthtrig.Decode(Healthtrig.Encode(owned), out f) && f.Kind == Healthtrig.DamageType && f.OwnerId == "u-7", "a trigger on a unit's fact keeps its owner");
        var v = Healthtrig.Encode(Boss()); v["kind"] = "heal";
        Check(!Healthtrig.Decode(v, out f), "an unknown kind: refused");
        v = Healthtrig.Encode(Boss()); v["fact"] = "";
        Check(!Healthtrig.Decode(v, out f), "no fact blueprint: refused");
        v = Healthtrig.Encode(Boss()); v["index"] = "-1";
        Check(!Healthtrig.Decode(v, out f) && !Healthtrig.Decode(null, out f), "a negative index or no message: refused");
        Check(Healthtrig.KnownKind(Healthtrig.MapObject) && Healthtrig.KnownKind(Healthtrig.EvaluatedUnit) && Healthtrig.ClassOf(Healthtrig.MapObject) == "DamageToMapObjectTrigger", "all four game classes have a kind");
        Check(Healthtrig.Describe(Boss()).Contains("UnitHealthTrigger #3") && Healthtrig.Describe(owned).Contains("on unit u-7"), "the log line names the class, the index and the owner (" + Healthtrig.Describe(owned) + ")");
        Check(Healthtrig.Key(Boss()) != Healthtrig.Key(owned), "two components have two keys (each is logged once)");
    }

    static void Channel()
    {
        // #433 step 6: a firing on the host decision channel (domain "trigger").
        Healthtrig.Fired f, owned = Boss(); owned.OwnerId = "u-7"; owned.Kind = Healthtrig.DamageType;
        Check(Healthtrig.FromDecision(Healthtrig.Subject(Boss()), Healthtrig.Value(Boss()), out f) && f.Kind == Healthtrig.Unit && f.FactGuid == "area-guid" && f.Index == 3 && f.OwnerId == null && f.ComponentName == "$UnitHealthTrigger$x",
            "subject and value carry what the joined copy needs to find the component (" + Healthtrig.Subject(Boss()) + " = " + Healthtrig.Value(Boss()) + ")");
        Check(Healthtrig.FromDecision(Healthtrig.Subject(owned), Healthtrig.Value(owned), out f) && f.OwnerId == "u-7" && f.Kind == Healthtrig.DamageType, "the owner goes in the subject");
        var longName = Boss(); longName.ComponentName = new string('n', Decisions.MaxValue + 1);
        Check(Healthtrig.Value(longName) == "-" && Healthtrig.FromDecision(Healthtrig.Subject(longName), "-", out f) && f.ComponentName == "" && Healthtrig.Matches(f, Healthtrig.Unit, "area-guid", 3, "$Any$", null),
            "a name too long for a value is not sent and then not compared");
        var noName = Boss(); noName.ComponentName = null;
        Check(Healthtrig.Value(noName) == "-", "no name: '-' (never an empty value)");
        Check(Healthtrig.Subject(Boss()).Length <= Decisions.MaxSubject, "the subject fits the channel");
        Check(!Healthtrig.FromDecision("unit|g|x|", "", out f) && !Healthtrig.FromDecision("nokind|g|1|", "", out f) && !Healthtrig.FromDecision("unit||1|", "", out f) && !Healthtrig.FromDecision(null, "", out f) && !Healthtrig.FromDecision("unit|g|1", "", out f),
            "a subject that is not a firing is refused");
        Check(Healthtrig.Key(Boss()) != Healthtrig.Key(owned), "two components, two subjects");
    }

    static void Match()
    {
        Healthtrig.Fired f = Boss();
        Check(Healthtrig.Matches(f, Healthtrig.Unit, "area-guid", 3, "$UnitHealthTrigger$x", null), "the same component of the same fact matches");
        Check(Healthtrig.Matches(f, Healthtrig.Unit, "area-guid", 3, "", "anyone"), "no name here, and the host named no owner: still matches");
        Check(!Healthtrig.Matches(f, Healthtrig.Unit, "area-guid", 2, "$UnitHealthTrigger$x", null), "another index: no match");
        Check(!Healthtrig.Matches(f, Healthtrig.Unit, "other", 3, "$UnitHealthTrigger$x", null), "another fact: no match");
        Check(!Healthtrig.Matches(f, Healthtrig.DamageType, "area-guid", 3, "$UnitHealthTrigger$x", null), "another kind: no match");
        Check(!Healthtrig.Matches(f, Healthtrig.Unit, "area-guid", 3, "$Other$", null), "another name: no match");
        f.OwnerId = "u-7";
        Check(Healthtrig.Matches(f, Healthtrig.Unit, "area-guid", 3, "$UnitHealthTrigger$x", "u-7") && !Healthtrig.Matches(f, Healthtrig.Unit, "area-guid", 3, "$UnitHealthTrigger$x", "u-8") && !Healthtrig.Matches(f, Healthtrig.Unit, "area-guid", 3, "$UnitHealthTrigger$x", null),
            "a fact on a unit: only the same unit's copy matches (the same blueprint can sit on several units)");
    }

    static void Switch()
    {
        FeatureInfo s = FeatureSwitches.Find(FeatureSwitches.HealthTrig);
        Check(s != null && s.OptIn && s.On && s.Side == "client", "switch 'healthtrig' exists, opt-in and on by default, on the joined copy's side");
        Check(HookOwners.Patches.ContainsKey("HealthtrigPrefix") && HookOwners.Patches["HealthtrigListPrefix"] == FeatureSwitches.HealthTrig, "its patches belong to the switch");
    }

    static void Flow(int port)
    {
        var hg = new FakeGame("ht-host"); var cg = new FakeGame("ht-c");
        var host = new Session(hg); var c = new Session(cg);
        try
        {
            host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
            Until(() => c.Welcomed, 20, host, c);
            // #433 step 6: the host decides each firing on the channel; the joined copy drains it once, in order.
            string subject = Healthtrig.Subject(Boss());
            host.DecideHost.Decide(Decisions.Trigger, subject, Healthtrig.Value(Boss()), 0);
            host.DecideHost.Decide(Decisions.Trigger, subject, Healthtrig.Value(Boss()), 0);
            Until(() => c.DecideStore.ReadyFor(Decisions.Trigger, subject) >= 2, 10, host, c);
            var ran = new List<string>();
            for (int frame = 0; frame < 4; frame++)
                foreach (string s in c.DecideStore.ReadySubjects(Decisions.Trigger))
                {
                    DecisionAnswer a = c.DecideStore.Ask(Decisions.Trigger, s, false, 0, 0);
                    Healthtrig.Fired f;
                    if (a.Verdict == DecisionVerdict.Use && Healthtrig.FromDecision(s, a.Value, out f)) ran.Add(Healthtrig.Describe(f));
                }
            Check(ran.Count == 2 && ran.All(x => x.Contains("UnitHealthTrigger #3")), "two firings of one trigger run twice, each once (" + ran.Count + ")");
            Check(c.DecideStore.ReadySubjects(Decisions.Trigger).Count == 0 && c.DecideStore.Counters(Decisions.Trigger).Used == 2, "nothing left to drain; the store counted both as used");
            Check(!cg.GameMessages.Any(m => m.Contains(Healthtrig.Topic)), "the old topic is not sent any more");
        }
        finally { c.Stop(); host.Stop(); }
    }
}
