using System;
using KingmakerCoop;

/// <summary>"pick ... caster" and the cast-blocked answer (src/Castready.cs; PC rerun round 4 2026-12-14 buffparams, roundsave, timed-buff-clock).</summary>
static class CastreadyTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[castready] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        Check(Castready.Why(false, false, null, null) == null, "nothing in the way: no reason");
        string rage = Castready.Why(true, false, new[] { "StandartRageBuff" }, new[] { "StandartRageActivateableAbility" });
        Check(rage != null && rage.Contains("forbidden now (by StandartRageBuff)") && rage.Contains("toggle that forbids spells (StandartRageActivateableAbility)"),
            "raging: the buff and the toggle are named (run round 4: 'Amiri cannot use HoldPerson now' said neither)");
        Check(Castready.Why(false, false, new string[0], new[] { "StandartRageActivateableAbility" }) != null, "a barbarian not raging yet is still passed over (rage starts with the fight)");
        Check(Castready.Why(false, true, null, null) == "polymorphed", "polymorphed");
        Check(Castready.Blocked(Castready.Answer("Amiri", rage)) && !Castready.Blocked(Castready.Answer("Linzi", null)) && !Castready.Blocked(null) && !Castready.Blocked("fail: no party member '9'"),
            "answers: 'yes' blocks; 'no', no answer and a failure do not");
        Console.WriteLine(failed == 0 ? "CASTREADY PASSED" : "CASTREADY " + failed + " FAILED");
        return failed;
    }
}
