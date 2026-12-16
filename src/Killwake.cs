using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// A source check, free of game types: every GameHelper.KillUnit in src/Game must keep the unit awake for its death
    /// (BotWakeForDeath or an AwakeTimer within the next lines), or say on the call's line why the unit is awake anyway
    /// ("// awake: &lt;reason&gt;").
    ///
    /// [IL 2.1.7b] GameHelper.KillUnit only sets UnitState.ForceKill; UnitLifeController applies it on its tick, and it ticks
    /// only Game.State.AwakeUnits. SleepingUnitsController.ShouldBeSleeping makes every unit with IsInGame false asleep,
    /// and a unit in the fog of war, out of combat and without orders asleep unless AwakeTimer &gt;= 0. So a unit killed while
    /// asleep keeps its mark and stays alive (full suite 2026-12-09: cleanup, clear-enemies, field trip). PC job
    /// 2026-12-16-rerun-round10b hour-of-rage-late: kill-pool ... with-hidden put a hidden gate defender (dd3c2896) back in
    /// the game and killed it without waking it; it was out of sight at the gate, never died, and the pool stayed at 1, so
    /// the area's "pool reaches 0" trigger never ran. kill-pool was the one bot kill that did not call BotWakeForDeath.
    /// </summary>
    public static class Killwake
    {
        public const string Call = "GameHelper.KillUnit(";
        public const string Marker = "// awake:";
        public const int Window = 3;   // lines after the call that may wake the unit

        /// <summary>"file:line: text" for each KillUnit call in these lines with no wake within Window lines and no marker.</summary>
        public static List<string> Findings(string file, string[] lines)
        {
            var found = new List<string>();
            if (lines == null) return found;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                int at = line.IndexOf(Call, StringComparison.Ordinal);
                if (at < 0) continue;
                int comment = line.IndexOf("//", StringComparison.Ordinal);
                if (comment >= 0 && comment < at) continue;   // a call named in a comment
                if (IsDefinition(line)) continue;
                if (line.IndexOf(Marker, StringComparison.Ordinal) >= 0) continue;
                bool woken = false;
                for (int j = i; j < lines.Length && j <= i + Window && !woken; j++)
                    woken = lines[j].IndexOf("BotWakeForDeath(", StringComparison.Ordinal) >= 0 || lines[j].IndexOf("AwakeTimer", StringComparison.Ordinal) >= 0;
                if (!woken) found.Add(file + ":" + (i + 1) + ": " + line.Trim());
            }
            return found;
        }

        static bool IsDefinition(string line)
        {
            string t = line.TrimStart();
            return t.StartsWith("public static void KillUnit", StringComparison.Ordinal) || t.StartsWith("static void KillUnit", StringComparison.Ordinal);
        }
    }
}
