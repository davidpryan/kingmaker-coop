using System;
using System.Linq;
using KingmakerCoop;

/// <summary>Switch "hpgap" (src/Hpgap.cs): a joined copy never kills a creature the host has alive by copying the host's damage. Game-free; no ports.</summary>
static class HpgapTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[hpgap] " + what); if (!ok) failed++; }

    public static int Run() {
        // The 2026-12-08 PC runs: the host's test enemy had 2000 hit points, the joined copy's the blueprint's 6.
        Check(Hpgap.DamageHere(true, 30, false, false, 6) == 5, "host alive with 30 damage, 6 hit points here: kept at 1 hit point (damage 5)");
        Check(Hpgap.Held(true, 30, false, false, 6), "... and counted as held");
        Check(Hpgap.DamageHere(true, 6, false, false, 6) == 5, "damage exactly this copy's hit points (0 left would kill it here): held at 1");
        Check(Hpgap.DamageHere(true, 5, false, false, 6) == 5, "damage below this copy's hit points: the host's, unchanged");
        Check(!Hpgap.Held(true, 5, false, false, 6), "... and not counted");
        Check(Hpgap.DamageHere(true, 0, false, false, 6) == 0, "no damage: unchanged");
        // The host's death comes through: a correction that says dead copies the full damage.
        Check(Hpgap.DamageHere(true, 30, true, false, 6) == 30, "dead on the host: the host's full damage (the death reaches this copy as before)");
        // Party members fall unconscious at 0 and die below minus Constitution: never touched.
        Check(Hpgap.DamageHere(true, 30, false, true, 6) == 30, "a unit that falls unconscious here (player's side, AllowDyingCondition, regenerating): the host's damage");
        Check(Hpgap.DamageHere(false, 30, false, false, 6) == 30, "switch off: the host's damage, as before");
        Check(Hpgap.DamageHere(true, 30, false, false, 1) == 30, "1 hit point here: nothing to hold it at");
        Check(Hpgap.DamageHere(true, 30, false, false, 0) == 30, "no hit points known here: unchanged");
        // Every combination: the result never kills here a non-party unit the host has alive (when it can be held),
        // and never differs from the host's damage otherwise.
        bool all = true;
        foreach (bool on in new[] { true, false }) foreach (bool dead in new[] { true, false }) foreach (bool party in new[] { true, false })
            for (int hp = 0; hp <= 12; hp++) for (int dmg = 0; dmg <= 15; dmg++) {
                int d = Hpgap.DamageHere(on, dmg, dead, party, hp);
                bool shouldHold = on && !dead && !party && hp >= 2 && dmg >= hp;
                if (shouldHold ? d != hp - 1 : d != dmg) all = false;
            }
        Check(all, "every combination: held at hit points - 1 exactly when on, alive on the host, outside the party, and lethal here");

        // The bot's "spawn ... hp n": the raise both copies make.
        Check(Hpgap.BaseRaise(2000, 6) == 1994, "hp 2000 on a 6-hit-point blueprint: base raised by 1994 on every copy");
        Check(Hpgap.BaseRaise(6, 6) == 0, "hp equal to the blueprint's: no raise");
        Check(Hpgap.BaseRaise(3, 6) == 0, "hp below the blueprint's: no raise (damage lowers them, and damage is copied)");

        Check(FeatureSwitches.All.Any(f => f.Name == FeatureSwitches.HpGap && f.On), "switch hpgap is there and on by default");
        Console.WriteLine(failed == 0 ? "HPGAP PASSED" : "HPGAP: " + failed + " FAILED");
        return failed;
    }
}
