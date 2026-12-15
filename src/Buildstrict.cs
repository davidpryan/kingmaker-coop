using System;

namespace KingmakerCoop
{
    /// <summary>
    /// PC fixture job 2026-12-15 (build-dungeon-stage): a fixture recipe whose step answered "skip:" (it never reached
    /// the point it builds: the dungeon stage) had the rest of its steps skipped and still PASSED, so the runner only
    /// learnt afterwards that no save was written. A build recipe ("build-*") tests nothing and exists to reach one
    /// point, so a step that skips in it is a FAIL, and the rest of the recipe (its fixture-save above all) is not run;
    /// its "always" lines still run. Game-free; TestBot.RecordSkip asks it.
    /// </summary>
    public static class Buildstrict
    {
        /// <summary>A fixture recipe: the scenario name starts with "build-".</summary>
        public static bool IsBuild(string scenario)
        {
            return scenario != null && scenario.StartsWith("build-", StringComparison.Ordinal);
        }

        /// <summary>Null when a skip stays a skip; else the FAIL text for a step's own "skip:" answer in a build recipe.
        /// <paramref name="ownSkip"/> is false for the "not run" lines of steps after an earlier skip or fail.</summary>
        public static string SkipAsFail(string scenario, string text, bool ownSkip)
        {
#if COOP_MUT
            if (Mut.On("buildstrict_skip_passes")) return null;
#endif
            if (!ownSkip || !IsBuild(scenario)) return null;
            return (text ?? "") + " -- a build recipe must reach its point: a skip here is a FAIL (the rest of the recipe is not run, so no fixture is written)";
        }

        /// <summary>Why the rest of a build recipe is not run after <see cref="SkipAsFail"/>.</summary>
        public static string RestWhy(string reason)
        {
            return "the build did not reach its point (" + (reason ?? "a step skipped") + ")";
        }
    }
}
