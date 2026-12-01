using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using KingmakerCoop;

/// <summary>Thread "pit" (issue #262, switch "pithost"): the host's pit saves and climbs. TCP port 48959.</summary>
static class PitwireTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[pit] " + what); if (!ok) failed++; }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); Thread.Sleep(3); } }

    public static int Run() {
        try { Wire(); HostSteps(); Results(); Hold(); Switch(); Flow(48959); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.PitHost, false); }
        Console.WriteLine(failed == 0 ? "PIT PASSED" : "PIT: " + failed + " FAILED");
        return failed;
    }

    static void Wire()
    {
        string u, k; bool ok;
        Check(Pitwire.Decode(Pitwire.Encode("wolf", Pitwire.Evade, true), out u, out k, out ok) && u == "wolf" && k == Pitwire.Evade && ok, "a made Reflex save goes through");
        Check(Pitwire.Decode(Pitwire.Encode("wolf", Pitwire.Climb, false), out u, out k, out ok) && k == Pitwire.Climb && !ok, "a failed climb goes through");
        Check(!Pitwire.Decode(Pitwire.Encode("", Pitwire.Evade, true), out u, out k, out ok) && !Pitwire.Decode(null, out u, out k, out ok), "no unit or no message: refused");
        Check(!Pitwire.Decode(Pitwire.Encode("wolf", "jump", true), out u, out k, out ok), "an unknown kind: refused");
        Check(!Pitwire.Decode(new Dictionary<string, string> { { "unit", "wolf" }, { "kind", "evade" }, { "ok", "yes" } }, out u, out k, out ok), "an 'ok' that is not 0 or 1: refused");
    }

    static void HostSteps()
    {
        string k; bool ok;
        Check(Pitwire.HostResult(0, 1, out k, out ok) && k == Pitwire.Evade && ok, "ReadyToEvade -> Evading: the save was made");
        Check(Pitwire.HostResult(0, 3, out k, out ok) && k == Pitwire.Evade && ok, "ReadyToEvade -> OnEdge in one tick: made");
        Check(Pitwire.HostResult(0, 4, out k, out ok) && k == Pitwire.Evade && !ok, "ReadyToEvade -> ReadyToFallInto: failed");
        Check(Pitwire.HostResult(0, 7, out k, out ok) && !ok, "ReadyToEvade -> OnFloor in one tick: failed");
        Check(Pitwire.HostResult(7, 8, out k, out ok) && k == Pitwire.Climb && ok && Pitwire.HostResult(7, 9, out k, out ok) && ok, "OnFloor -> ReadyToClimbOut / ClimbingOut: climbed out");
        Check(!Pitwire.HostResult(7, 7, out k, out ok), "OnFloor and still OnFloor: nothing sent (a failed climb changes nothing on the joined copy, which never climbs on its own)");
        Check(!Pitwire.HostResult(0, 0, out k, out ok) && !Pitwire.HostResult(1, 3, out k, out ok) && !Pitwire.HostResult(4, 7, out k, out ok) && !Pitwire.HostResult(8, 9, out k, out ok), "steps without a roll: nothing sent");
        Check(!Pitwire.HostResult(7, -1, out k, out ok), "the part gone (left the pit): nothing sent");
    }

    static void Results()
    {
        var r = new PitResults();
        Check(r.Take("wolf", Pitwire.Evade, 10) == null, "nothing received: no answer (this copy rolls)");
        r.Put("wolf", Pitwire.Evade, false, 10);
        Check(r.Has("wolf", Pitwire.Evade, 10.5) && !r.Has("wolf", Pitwire.Climb, 10.5) && !r.Has("bear", Pitwire.Evade, 10.5), "kept per unit and kind");
        Check(r.Take("wolf", Pitwire.Evade, 11) == false && r.Take("wolf", Pitwire.Evade, 11) == null && r.Used == 1, "the host's answer is used once");
        r.Put("wolf", Pitwire.Climb, true, 20);
        Check(r.Take("wolf", Pitwire.Climb, 20 + Pitwire.KeepSeconds + 1) == null && r.Expired == 1, "an answer nobody asked for within " + Pitwire.KeepSeconds + " s is dropped (old news)");
        r.Put("", Pitwire.Evade, true, 30); r.Put("x", null, true, 30);
        Check(r.Received == 2, "no unit or no kind: not kept");
        r.Put("bear", Pitwire.Evade, true, 40); r.Forget();
        Check(!r.Has("bear", Pitwire.Evade, 40), "Forget drops everything");
    }

    static void Hold()
    {
        var r = new PitResults();
        Check(r.HoldEvade("wolf", 100) && r.HoldEvade("wolf", 101) && r.HoldEvade("wolf", 100 + Pitwire.WaitSeconds - 0.1), "no host result yet: the creature waits at the pit's edge");
        Check(!r.HoldEvade("wolf", 100 + Pitwire.WaitSeconds + 0.1) && r.TimedOut == 1, "after " + Pitwire.WaitSeconds + " s it is let go once (this copy rolls) and counted");
        Check(r.HoldEvade("wolf", 200), "a later entry waits again");
        r.Put("wolf", Pitwire.Evade, true, 200.4);
        Check(!r.HoldEvade("wolf", 200.5) && r.Take("wolf", Pitwire.Evade, 200.5) == true && r.TimedOut == 1, "the host's result came: let go, and the save answers with it");
        r.Put("bear", Pitwire.Evade, false, 300);
        Check(!r.HoldEvade("bear", 300.1), "a result that came before the creature reached the step: not held at all");
        Check(!r.HoldEvade("", 1) && !r.HoldEvade(null, 1), "no id: never held");
    }

    static void Switch()
    {
        var info = FeatureSwitches.Find(FeatureSwitches.PitHost);
        Check(info != null && info.OptIn && info.Side == "both" && !FeatureSwitches.On(FeatureSwitches.PitHost), "the switch 'pithost' exists, opt-in, off by default, both copies");
        Check(FeatureSwitches.OptIn.Any(f => f.Name == FeatureSwitches.PitHost) && !FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.PitHost), "it stands with the other opt-in switches");
        Check(new[] { "PitTickPrefix", "PitTickPostfix", "PitReflexPrefix", "PitClimbPrefix" }.All(p => HookOwners.Patches[p] == FeatureSwitches.PitHost), "its four patches belong to it");
    }

    static void Flow(int port)
    {
        var hg = new FakeGame("pit-host"); var cg = new FakeGame("pit-c");
        var host = new Session(hg); var c = new Session(cg);
        try
        {
            host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
            Until(() => c.Welcomed, 20, host, c);
            host.SendGame(Pitwire.Topic, Pitwire.Encode("wolf", Pitwire.Evade, false));
            Until(() => cg.GameMessages.Any(m => m.Contains(Pitwire.Topic)), 10, host, c);
            string got = cg.GameMessages.FirstOrDefault(m => m.Contains(Pitwire.Topic));
            Check(got != null && got.Contains("unit=wolf") && got.Contains("kind=evade") && got.Contains("ok=0"), "the host's roll reaches the joined copy as a game message (" + (got ?? "none") + ")");
        }
        finally { c.Stop(); host.Stop(); }
    }
}
