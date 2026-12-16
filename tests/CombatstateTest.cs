using System;
using KingmakerCoop;

/// <summary>The bot's "combat-state in|out" answer (src/Combatstate.cs; PC job 2026-12-16-rerun-round9 load-combat-save). No game.</summary>
static class CombatstateTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[combatstate] " + what); if (!ok) failed++; }

    public static int Run() {
        try {
            string a = Combatstate.Answer(new[] { "combat-state", "in" }, true, true, 2, "Area1");
            Check(a.StartsWith("ok: ") && a.Contains("in combat in Area1") && a.Contains("2 living enemies"), "in, and in combat: ok with the count (" + a + ")");
            a = Combatstate.Answer(new[] { "combat-state", "in" }, true, false, 0, "Area1");
            Check(a.StartsWith("fail: wanted in combat") && a.Contains("not in combat"), "in, but not in combat: fail, so retry waits (" + a + ")");
            Check(Combatstate.Answer(new[] { "combat-state", "out" }, true, false, 0, "A").StartsWith("ok: "), "out, and not in combat: ok");
            Check(Combatstate.Answer(new[] { "combat-state", "out" }, true, true, 1, "A").StartsWith("fail: wanted out of combat"), "out, but in combat: fail");
            Check(Combatstate.Answer(new[] { "combat-state", "in" }, true, true, 1, "A").Contains("1 living enemy in"), "one enemy: singular");
            Check(Combatstate.Answer(new[] { "combat-state" }, true, true, 1, "A") == Combatstate.Usage, "no in|out: usage");
            Check(Combatstate.Answer(new[] { "combat-state", "yes" }, true, true, 1, "A") == Combatstate.Usage, "another word: usage");
            Check(Combatstate.Answer(new[] { "combat-state", "in" }, false, false, 0, null) == "fail: not in a game", "not in a game: fail");
            Check(Combatstate.Answer(new[] { "combat-state", "out" }, true, false, 0, null).Contains("(no area)"), "no area name: said so");
        }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        Console.WriteLine(failed == 0 ? "COMBATSTATE PASSED" : "COMBATSTATE: " + failed + " FAILED");
        return failed;
    }
}
