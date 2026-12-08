using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "catch up after time skips" (2026-12-08), free of game types: switches "rearm" (client) and "readyonce"
    /// (host).
    ///
    /// Seen in the game (PC run of PR 712, scenario artisan-tier, two copies): the host arrived on the world map and a
    /// location was revealed there after its save "kept ready" had been made in the loading screen (story.map read ""
    /// then, which compares as "not comparable", so the save counted as current). The joined copy asked for a save
    /// because of that reveal three times, was sent the same out-of-date save three times, and stopped reloading
    /// ("Still out of step after 3 reloads"). Then the host skipped 30 kingdom days: game hours 12 vs 732, kingdom turn
    /// 0 vs 4, seven more quests. Those were new differences, but the stop stayed in force until a clean check, which
    /// never came, so the joined copy stayed a month behind.
    ///
    /// - rearm (client): once automatic reloads have stopped, a story key that differs now and was not among the keys
    ///   the last asks were for is a new difference: the count starts again (three more tries) and in-place repair may
    ///   try again. A key whose host value only moved (the clock, a chatty flag) is not new: the cap is for a difference
    ///   that loading does not cure, and that one still stops.
    /// - readyonce (host): the save kept ready is sent to the same player at most once. A second ask from that player
    ///   while it is still the one kept ready means it did not bring them in step, whatever the host's own comparison
    ///   says, so a fresh save is made instead.
    /// </summary>
    public static class Rearm
    {
        /// <summary>The story keys that differ now and were not among <paramref name="asked"/> (sorted).</summary>
        public static List<string> NewKeys(IEnumerable<string> asked, IEnumerable<string> differingNow)
        {
            var before = new HashSet<string>(asked ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            return (differingNow ?? Enumerable.Empty<string>()).Where(k => !string.IsNullOrEmpty(k) && !before.Contains(k))
                .Distinct(StringComparer.Ordinal).OrderBy(k => k, StringComparer.Ordinal).ToList();
        }

        /// <summary>The log and notice line when automatic reloads start again.</summary>
        public static string Line(IList<string> fresh, IEnumerable<string> asked)
        {
            return "Co-op: a new story difference (" + string.Join(", ", fresh.ToArray()) + ") since automatic reloads stopped for "
                + string.Join(", ", (asked ?? Enumerable.Empty<string>()).OrderBy(k => k, StringComparer.Ordinal).ToArray()) + "; trying again (correction in place, then the host's save)";
        }

        /// <summary>
        /// Host: which save file each player was last sent (its path and write time). <see cref="AlreadySent"/> says
        /// whether a second ask from that player would get the same save again.
        /// </summary>
        public sealed class ReadyBook
        {
            readonly Dictionary<int, string> _sent = new Dictionary<int, string>();
            public int Refused { get; private set; }

            public void Sent(int playerId, string save) { if (!string.IsNullOrEmpty(save)) _sent[playerId] = save; }

            /// <summary>A save file's identity: its path and last write time (a co-op save slot is written over again).</summary>
            public static string Identity(string path, DateTime writtenUtc) { return string.IsNullOrEmpty(path) ? "" : path + "@" + writtenUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture); }

            /// <summary>True (and counted) when the last save this player was sent is <paramref name="save"/>.</summary>
            public bool AlreadySent(int playerId, string save)
            {
                string was;
                if (string.IsNullOrEmpty(save) || !_sent.TryGetValue(playerId, out was) || was != save) return false;
                Refused++;
                return true;
            }

            public void Forget(int playerId) { _sent.Remove(playerId); }
            public void Clear() { _sent.Clear(); Refused = 0; }
        }
    }
}
