using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// What the bot's "pit-count" adds when it finds fewer units in a pit than wanted. Game-free.
    ///
    /// Nightly 2026-12-15 (main a7d7d9ee, q3f531f0b1010): pit ran its cast for the first time (the runs before skipped it: "Amiri
    /// cannot use CreatePit now") and `retry 10 H pit-count 1` failed with "0 in a pit here" on the host itself, so not a sync
    /// fault, and the line could not tell a cast that never ran (a fight's auto-pause, the caster given an attack) from a pit
    /// that came but held nobody (the target not under it, or dead) or one that had ended (Create Pit lasts 1 + caster level
    /// rounds; the bot's ability-add casts at caster level 1, so about 12 s).
    /// </summary>
    public static class Pitwhy
    {
        /// <param name="pitAreas">live area effects here whose blueprint has AreaEffectPit</param>
        /// <param name="inside">units inside those areas (AreaEffectEntityData.UnitsInside)</param>
        /// <param name="spawned">the bot's spawned unit: null none, else e.g. "Kobold alive 2.1 m from the nearest pit"</param>
        public static string Line(bool paused, string mode, bool inCombat, int pitAreas, int inside, string spawned)
        {
            string verdict;
            if (pitAreas == 0) verdict = paused ? "no pit here and the game is paused: the cast may be waiting (auto-pause at the fight's start?)"
                : "no pit here: the cast never ran (the caster given another order, an auto-pause) or the pit already ended";
            else if (inside == 0) verdict = "a pit is here but nobody stands in it: the target was not under it (moved, dead) or climbed out";
            else verdict = "units stand in a pit area but none is in a pit state (fell and climbed out, or not yet fallen)";
            return "here: game " + (paused ? "paused" : "running") + ", mode " + (mode ?? "?") + ", " + (inCombat ? "in combat" : "out of combat")
                + "; pit areas here " + pitAreas.ToString(CultureInfo.InvariantCulture) + " (" + inside.ToString(CultureInfo.InvariantCulture) + " unit(s) inside)"
                + "; spawned: " + (spawned ?? "none") + "; " + verdict;
        }
    }
}
