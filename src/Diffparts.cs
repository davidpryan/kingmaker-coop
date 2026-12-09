using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Full suite 2026-12-09 (kingdom-long, kingdom-table: "1 of 89 values differ in story.kingdom: host=founded=True;turn=30;
    /// bp=1220;..."): a state-check difference of a long compound value was cut in the run's summaries before the part that
    /// differed, so nobody could tell which part it was without the full result file. The difference line now names the
    /// differing parts first ("story.kingdom: differs in kecon; host=... here=..."). Game-free; the parts are read the way
    /// KingdomPatch reads them (';'-separated, "name=value" or "name#hash").
    /// </summary>
    public static class Diffparts
    {
        /// <summary>The state-check keys whose value is made of named parts.</summary>
        public static readonly string[] Compound = { "story.kingdom" };

        /// <summary>"differs in a, b; " for a compound key whose values differ part by part, else "".</summary>
        public static string Lead(string key, string host, string here)
        {
            if (Array.IndexOf(Compound, key) < 0 || host == null || here == null || host == here) return "";
            List<string> parts = KingdomPatch.Differing(host, here);
            return parts.Count == 0 ? "" : "differs in " + string.Join(", ", parts.ToArray()) + "; ";
        }
    }
}
