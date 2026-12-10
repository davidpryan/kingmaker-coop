using System;
using System.Collections.Generic;
using System.Linq;
using KingmakerCoop;

/// <summary>Thread "settings guard": the rules of the bot's settings-guard action, game-free.</summary>
static class SettingsGuardTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[settings guard] " + what); if (!ok) failed++; }
    static SettingsGuard.Entry E(string n, bool cur, bool def) { return new SettingsGuard.Entry(n, cur, def); }

    public static int Run() {
        var tbOn = new[] { E("tb", true, false), E("autoend", false, false), E("aoo", true, true) };
        var none = new Dictionary<string, bool>();
        Check(SettingsGuard.Diff(tbOn, none).SequenceEqual(new[] { "tb is on, wanted off" }), "the game's default is the wanted value: turn-based on is a drift (the q886 fault)");
        Check(SettingsGuard.Diff(tbOn, SettingsGuard.ParseBaseline("tb=on\n")).Count == 0, "a baseline line overrides the default");
        var b = SettingsGuard.ParseBaseline("# c\n\ntb = Off\nbad\nx=maybe\naoo=on\n=on\n");
        Check(b.Count == 2 && b["tb"] == false && b["aoo"], "baseline parsing: comments, blanks, nonsense and non on/off values are ignored (" + b.Count + ")");
        Check(SettingsGuard.ParseBaseline(null).Count == 0, "no baseline text is an empty baseline");
        Check(SettingsGuard.Answer(tbOn, null, none, 3).StartsWith("fail: settings drift: tb is on, wanted off"), "a check names the drift and fails");
        Check(SettingsGuard.Answer(new[] { E("tb", false, false) }, null, none, 1) == "ok: settings agree with the baseline (1 options)", "a check with no drift is ok");
        Check(SettingsGuard.Answer(tbOn, new[] { E("tb", false, false), E("autoend", false, false), E("aoo", true, true) }, none, 3) == "ok: settings drift reset: tb is on, wanted off", "a reset that took is ok and says what it reset");
        string stuck = SettingsGuard.Answer(tbOn, new[] { E("tb", true, false) }, none, 3);
        Check(stuck.StartsWith("fail: settings drift, reset did not take: tb is on, wanted off"), "a reset that does not take fails loudly and names the option (" + stuck + ")");
        string text = SettingsGuard.FormatBaseline(tbOn);
        var back = SettingsGuard.ParseBaseline(text);
        Check(back.Count == 3 && back["tb"] && !back["autoend"], "learn writes what parse reads back");
        Console.WriteLine(failed == 0 ? "SETTINGS GUARD PASSED" : "SETTINGS GUARD: " + failed + " FAILED");
        return failed;
    }
}
