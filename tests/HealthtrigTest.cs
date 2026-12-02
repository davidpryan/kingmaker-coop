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
        try { Wire(); Match(); Switch(); Flow(12983); }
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
        Check(s != null && s.OptIn && !s.On && s.Side == "client", "switch 'healthtrig' exists, opt-in and off by default, on the joined copy's side");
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
            host.SendGame(Healthtrig.Topic, Healthtrig.Encode(Boss()));
            Until(() => cg.GameMessages.Any(m => m.Contains(Healthtrig.Topic)), 10, host, c);
            string got = cg.GameMessages.FirstOrDefault(m => m.Contains(Healthtrig.Topic));
            Check(got != null && got.Contains("kind=unit") && got.Contains("fact=area-guid") && got.Contains("index=3"), "the host's firing reaches the joined copy as a game message (" + (got ?? "none") + ")");
            Check(cg.GameMessages.Count(m => m.Contains(Healthtrig.Topic)) == 1, "one firing, one message (the joined copy runs the list once)");
        }
        finally { c.Stop(); host.Stop(); }
    }
}
