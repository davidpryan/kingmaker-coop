// The test bot's "area-immortal <unit> [damage] [off]" words (src/Immortalpick.cs): which protection, and the errors.
using System;
using KingmakerCoop;

static class ImmortalpickTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[immortalpick] " + what); if (!ok) failed++; }
    static Immortalpick.Pick R(string line) { return Immortalpick.Read(line.Split(' ')); }

    public static int Run()
    {
        failed = 0;
        Check(R("area-immortal spawned").Kind == Immortalpick.Kind.Cheat && !R("area-immortal spawned").Off, "the plain word is the cheat buff, as before (gaze-random-pick)");
        Check(R("area-immortal spawned damage").Kind == Immortalpick.Kind.DamageOnly, "damage: the damage-only buff (PC rerun 2026-12-14 buffparams: Hold Person never lands under the cheat)");
        Check(R("area-immortal spawned off").Off && R("area-immortal spawned damage off").Off && R("area-immortal spawned off damage").Off, "off in any order");
        Check(R("area-immortal spawned of").Error != null && R("area-immortal spawned of").Error.StartsWith("fail:"), "an unknown word fails and names it");
        Check(R("area-immortal spawned").Error == null && Immortalpick.Read(null).Error == null, "no error without extra words");
        Check(Immortalpick.DamageOnlyBuff.Length == 32 && Immortalpick.Describe(Immortalpick.Kind.DamageOnly).Contains("spells still land"), "the damage-only buff is a full guid and the answer says spells land");
        string gone = "no unit 'spawned' here (id x: not in this area's units, destroyed or never made)";
        Check(Immortalpick.Missing(R("area-immortal spawned off"), "spawned", true, gone).StartsWith("ok: nothing to take off"), "off on a recorded spawn that is gone passes (PC rerun 2026-12-15 pit: the always line after kill-enemy)");
        Check(Immortalpick.Missing(R("area-immortal spawned-prev damage off"), "spawned-prev", true, gone).StartsWith("ok:"), "the same for spawned-prev and with damage");
        Check(Immortalpick.Missing(R("area-immortal spawned damage"), "spawned", true, gone) == "fail: " + gone, "putting protection on a gone spawn still fails");
        Check(Immortalpick.Missing(R("area-immortal spawned off"), "spawned", false, "no unit 'spawned' (this copy has no such spawn on record)").StartsWith("fail:"), "off with no spawn on record fails (the scenario never spawned)");
        Check(Immortalpick.Missing(R("area-immortal Valrie off"), "Valrie", false, "no party member 'Valrie' here").StartsWith("fail:"), "off on a member word naming nobody fails (a typo)");
        Console.WriteLine("[immortalpick] " + (failed == 0 ? "all passed" : failed + " failed"));
        return failed;
    }
}
