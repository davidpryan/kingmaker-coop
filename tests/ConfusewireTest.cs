using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using KingmakerCoop;

/// <summary>Thread "confuse" (issue #218 step 2, switch "confusionhost"): the host's confusion rounds. TCP port 48958.</summary>
static class ConfusewireTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[confusewire] " + what); if (!ok) failed++; }
    static void Until(Func<bool> done, double seconds, params Session[] s) { for (double t = 0; t < seconds && !done(); t += 0.25) { foreach (var x in s) x.Update(0.25f); Thread.Sleep(3); } }

    public static int Run() {
        try { Wire(); Rules(); Rounds(); Switch(); Flow(48958); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.ConfusionHost, false); }
        Console.WriteLine(failed == 0 ? "CONFUSEWIRE PASSED" : "CONFUSEWIRE: " + failed + " FAILED");
        return failed;
    }

    static void Wire()
    {
        string u; int s; double at;
        var v = Confusewire.Encode("u-amiri", 3, 1234.5678);
        Check(Confusewire.Decode(v, out u, out s, out at) && u == "u-amiri" && s == 3 && Math.Abs(at - 1234.568) < 0.0005, "encode and decode: unit, state, round start (" + string.Join(",", v.Select(k => k.Key + "=" + k.Value).ToArray()) + ")");
        for (int i = 0; i <= Confusewire.MaxState; i++) Check(Confusewire.Decode(Confusewire.Encode("x", i, 0), out u, out s, out at) && s == i, "state " + i + " (" + Confusewire.StateName(i) + ") goes through");
        Check(!Confusewire.Decode(Confusewire.Encode("x", 4, 0), out u, out s, out at) && !Confusewire.Decode(Confusewire.Encode("x", -1, 0), out u, out s, out at), "a state outside 0..3 is refused");
        Check(!Confusewire.Decode(Confusewire.Encode("", 1, 0), out u, out s, out at) && !Confusewire.Decode(null, out u, out s, out at), "no unit or no message: refused");
        Check(!Confusewire.Decode(new Dictionary<string, string> { { "unit", "x" }, { "state", "two" } }, out u, out s, out at), "a state that is not a number: refused");
        Check(Confusewire.Decode(new Dictionary<string, string> { { "unit", "x" }, { "state", "1" } }, out u, out s, out at) && at == 0, "a message without its round start still sets the state");
        Check(Confusewire.StateName(9) == "?" && Confusewire.StateName(0) == "act normally", "state names");
    }

    static void Rules()
    {
        Check(Confusewire.SkipTick(true, true, true), "joined copy, switch on, confused: the controller is skipped");
        Check(!Confusewire.SkipTick(false, true, true), "switch off: the copy rolls its own as before");
        Check(!Confusewire.SkipTick(true, false, true), "the host (or a copy still joining) runs the controller");
        Check(!Confusewire.SkipTick(true, true, false), "the condition is gone: the original runs (it removes the part and releases control)");
        Check(Confusewire.Refuse(true, true, true, true) == null, "a round for a confused unit found here is applied");
        Check(Confusewire.Refuse(false, true, true, true) == "switched off", "switch off: not applied");
        Check(Confusewire.Refuse(true, false, true, true) != null, "not a joined copy in step: not applied");
        Check(Confusewire.Refuse(true, true, false, true) == "unit not here", "unknown unit (another area): not applied");
        Check(Confusewire.Refuse(true, true, true, false) != null, "not confused here yet (the buff comes with the next corrections): not applied, the next resend is");
    }

    static void Rounds()
    {
        var r = new ConfuseRounds();
        Check(r.Due("u", 3, 10, 100) && r.Rounds == 1, "a unit's first round is sent");
        Check(!r.Due("u", 3, 10, 100.1) && !r.Due("u", 3, 10, 102.9), "the same round in the next frames is not");
        Check(r.Due("u", 1, 16, 103) && r.Rounds == 2, "a new round (new start, new state) is sent at once");
        Check(r.Due("u", 1, 22, 103.1) && r.Rounds == 3, "a new round with the same state is sent too");
        Check(!r.Due("u", 1, 22, 105) && r.Due("u", 1, 22, 106.2) && r.Resends == 1, "the same round again after " + Confusewire.ResendSeconds + " s (a player who joined meanwhile catches up)");
        Check(r.Due("w", 0, 22, 106.3), "another unit is its own");
        Check(!r.Due("", 1, 0, 0) && !r.Due("u", 7, 0, 0), "no unit or a bad state: nothing");
        r.Forget();
        Check(r.Due("u", 1, 22, 106.4), "after Forget everything is new");
    }

    static void Switch()
    {
        var info = FeatureSwitches.Find(FeatureSwitches.ConfusionHost);
        Check(info != null && info.OptIn && !FeatureSwitches.On(FeatureSwitches.ConfusionHost) && info.Side == "both", "the switch 'confusionhost' exists, opt-in, off by default, both copies");
        Check(FeatureSwitches.OptIn.Any(f => f.Name == FeatureSwitches.ConfusionHost) && !FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.ConfusionHost), "it stands with the other opt-in switches");
        Check(HookOwners.Patches["ConfuseTickPrefix"] == FeatureSwitches.ConfusionHost && HookOwners.Patches["ConfuseTickPostfix"] == FeatureSwitches.ConfusionHost, "its hook belongs to it");
    }

    static void Flow(int port)
    {
        var hg = new FakeGame("cw-host"); var cg = new FakeGame("cw-c");
        var host = new Session(hg); var c = new Session(cg);
        try
        {
            host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
            Until(() => c.Welcomed, 20, host, c);
            host.SendGame(Confusewire.Topic, Confusewire.Encode("u-amiri", 2, 77.25));
            Until(() => cg.GameMessages.Any(m => m.Contains(Confusewire.Topic)), 10, host, c);
            string got = cg.GameMessages.FirstOrDefault(m => m.Contains(Confusewire.Topic));
            Check(got != null && got.Contains("unit=u-amiri") && got.Contains("state=2") && got.Contains("at=77.25"), "the host's round reaches the joined copy as a game message (" + (got ?? "none") + ")");
        }
        finally { c.Stop(); host.Stop(); }
    }
}
