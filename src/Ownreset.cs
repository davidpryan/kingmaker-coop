using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Test bot "assign all H" (src/TestBot.cs): every party member back to the host, so a scenario starts from a known owner
    /// state (scenario rule 1: assume nothing about the scenario before it). PC rerun round 4 2026-12-14 (q31f34fd21003, table of
    /// 3): ch1-end-chapter-switch-4 and ch1-oleg-defence-4 passed hollow on "H pick c 3|any owned H not-main -> skip: no party
    /// member like '3|any' controlled by the host (party: Vyleen=C, Valerie=C, Amiri=C2, Linzi=C, Harrim=C2, Ekundayo=C2,
    /// Dog=C2)": before the scenario's first step Valerie and Linzi were C1's and Harrim, Ekundayo and the dog C2's. [guess] the
    /// campaign's party memory (Session.PartyMemoryTick, switch "partymemory") gave them back at join from an earlier chunk.
    /// </summary>
    public static class Ownreset
    {
        /// <summary>The units to hand back: every party member (unit id, controller) not controlled by the host, in party order.</summary>
        public static List<string> Back(IEnumerable<KeyValuePair<string, int>> owners, int hostId)
        {
            return (owners ?? Enumerable.Empty<KeyValuePair<string, int>>()).Where(kv => !string.IsNullOrEmpty(kv.Key) && kv.Value != hostId).Select(kv => kv.Key).Distinct().ToList();
        }

        public static string Answer(List<string> names, int partyCount)
        {
            return "ok: all " + partyCount + " party member(s) are the host's" + (names.Count == 0 ? " (they were already)" : "; handed back: " + string.Join(", ", names.ToArray()));
        }
    }
}
