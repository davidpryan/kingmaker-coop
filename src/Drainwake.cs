using System;
using System.Collections.Generic;
using System.Text;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The wake-up guard (src/Game/GameBridge.Drainwake.cs) belongs to the switch "drainwake" (see OwnerPart).</summary>
        static readonly OwnerPart DrainwakeOwners = new OwnerPart(FeatureSwitches.DrainWake, "src/Drainwake.cs")
            .Patches("DrainwakePrefix")
            .Files("GameBridge.Drainwake.cs");
    }

    /// <summary>
    /// Thread "drainwake" (switch "drainwake"), free of game types. The game's own endless loop (2.1.7b IL,
    /// docs/progress/2026-12-10-negl-freeze.md): a unit whose negative levels reach its character level dies
    /// (UnitLifeController.TickOnUnit), and once no fight is on UnitReturnToConsciousController.MakeUnitConscious stands
    /// it up again. Before that it takes the levels down with
    /// <code>while (part &amp;&amp; part.Count &gt;= CharacterLevel) { c = part.Count; if (part.RemoveTemporary(false) != c) continue;
    ///     if (part.RemovePermanent(false) != c) continue; LogError(...); break; }</code>
    /// RemoveTemporary(false) and RemovePermanent(false) return how many levels they took (0 or 1). RemoveTemporary takes
    /// one non-permanent level (Temporary or SaveOrBecamePermanent) when there is one, else nothing; RemovePermanent takes
    /// one level, a permanent one first, any other when there is none. With only permanent levels left, RemoveTemporary
    /// returns 0, which is never c, so the loop goes round again for ever and the game hangs (any copy, any player: a
    /// character killed by permanent energy drain). RemovePermanent is never reached.
    /// The guard runs first (a prefix) and does what the loop means to do: one temporary level at a time while there are
    /// any, then permanent ones, until the count is below the character level (or nothing is left), at most
    /// <see cref="Cap"/> steps; the game's loop then finds its condition false. It only acts where the game would hang
    /// (or would take the same temporary levels itself), so the outcome is the game's intended one, the same on every
    /// copy that runs it; no host decision is needed and nothing is sent.
    /// </summary>
    public static class Drainwake
    {
        /// <summary>The most removals in one call (a unit has far fewer negative levels than this in play).</summary>
        public const int Cap = 64;

        /// <summary>What one call did.</summary>
        public sealed class Result
        {
            public int Level, Before, After, Temporary, Permanent;
            /// <summary>The cap ran out with the count still at or above the level.</summary>
            public bool Capped;
            /// <summary>A removal took nothing, or the count did not fall: stopped there (the game's loop may still hang).</summary>
            public bool Stuck;
            /// <summary>The removals in order: 'T' a temporary level, 'P' a permanent one.</summary>
            public string Steps = "";
            public bool Acted { get { return Temporary + Permanent > 0 || Capped || Stuck; } }
        }

        /// <summary>
        /// Whether the game's loop would run at all: the unit has the part and its count is at or above the character
        /// level (the loop's own condition, IL_013f..IL_015d).
        /// </summary>
        public static bool Needed(bool hasPart, int count, int level) { return hasPart && count >= level; }

        /// <summary>
        /// Takes levels the way the game's loop means to: while count &gt;= level and there is a level, one temporary
        /// (removeTemporary returned more than 0) or else one permanent (removePermanent); at most <paramref name="cap"/>
        /// steps. Stops when a step takes nothing or the count does not fall.
        /// </summary>
        public static Result Run(int level, Func<int> count, Func<int> removeTemporary, Func<int> removePermanent, int cap = Cap)
        {
            var r = new Result { Level = level };
            int c = count();
            r.Before = c;
            var steps = new StringBuilder();
            int i = 0;
            while (c >= level && c > 0)
            {
                if (i >= cap) { r.Capped = true; break; }
                i++;
                char step;
                if (removeTemporary() > 0) { r.Temporary++; step = 'T'; }
                else if (removePermanent() > 0) { r.Permanent++; step = 'P'; }
                else { r.Stuck = true; break; }
                steps.Append(step);
                int now = count();
                if (now >= c) { c = now; r.Stuck = true; break; }
                c = now;
            }
            r.After = c;
            r.Steps = steps.ToString();
            return r;
        }

        /// <summary>
        /// The removals for a unit with these levels, against a model of the game's two calls (RemoveTemporary takes a
        /// non-permanent level while there is one; RemovePermanent takes a permanent one first, else any): for the tests
        /// and the log.
        /// </summary>
        public static Result Plan(int temporary, int permanent, int level, int cap = Cap)
        {
            int t = Math.Max(0, temporary), p = Math.Max(0, permanent);
            return Run(level, () => t + p,
                () => { if (t > 0) { t--; return 1; } return 0; },
                () => { if (p > 0) { p--; return 1; } if (t > 0) { t--; return 1; } return 0; },
                cap);
        }

        /// <summary>The log line for one call; null when nothing was done.</summary>
        public static string Line(string name, Result r)
        {
            if (r == null || !r.Acted) return null;
            string s = "Co-op: drainwake: " + (name ?? "a unit") + " (level " + r.Level + ") was made conscious with " + r.Before
                + " negative level(s); the game's MakeUnitConscious would loop for ever on them, so " + r.Temporary + " temporary and "
                + r.Permanent + " permanent level(s) were taken first, " + r.After + " left";
            if (r.Capped) s += "; stopped at the cap of " + Cap + " steps with the count still at or above the level (the game's loop may still hang)";
            else if (r.Stuck) s += "; stopped: a removal took nothing (the game's loop may still hang)";
            return s;
        }

        /// <summary>Says each unit's first wake-up in the log, counts the rest.</summary>
        public sealed class Guard
        {
            readonly HashSet<string> _said = new HashSet<string>();
            public int Calls, Acted, Temporary, Permanent, Stuck;

            /// <summary>Counts a call's result; returns the line to log the first time a unit needed the guard, else null.</summary>
            public string Note(string unitId, string name, Result r)
            {
                Calls++;
                if (r == null || !r.Acted) return null;
                Acted++; Temporary += r.Temporary; Permanent += r.Permanent;
                if (r.Capped || r.Stuck) Stuck++;
                if (!_said.Add(unitId ?? name ?? "")) return null;
                return Line(name, r);
            }
        }
    }
}
