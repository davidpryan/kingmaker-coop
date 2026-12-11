using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "hostfreeze" (PC full suite 2026-12-09 on 9b326b9): reload-state froze the host's game for good right after
    /// "negl-apply" (as on ce3c63d3 the day before). The joined copy did what it should (counted the host as lost after
    /// 30 s of silence, wrote its rescue save, kept reconnecting), but the run left no result file, so the runner blamed
    /// the first scenario of each chunk (rejoin-dialogue, rejoin-fight, rejoin-in-dungeon, reload-buffs) and ran the
    /// chunk again into the same freeze. Three rules for the test bot; none touches play:
    /// - a host whose game finished no frame for ResultSeconds gets its run's result file written from the stall watch's
    ///   thread (the main thread cannot), with the freeze charged to the scenario it happened in;
    /// - the joined copy's bot says how long it really waited and why its session stopped reconnecting;
    /// - a busy hold (a player loading, a save on its way) is capped from when it began: the host's own save or load
    ///   during the hold pauses its clock and never starts it again (n-join-menu held one step for 15 min).
    /// </summary>
    public static class Hostfreeze
    {
        /// <summary>No frame for this long: the host's run is written as stopped. The joined copies' bots give up on a
        /// silent host at 300 s too (TestBot, HoldLimit(300)), so both ends of a frozen table stop at about the same time.</summary>
        public const double ResultSeconds = 300;

        /// <summary>Joined copy's bot, when it stops waiting for a lost host: whether the wait ran out (the session still
        /// reconnecting in the background) or the session itself stopped reconnecting, and after how long.</summary>
        public static string LostHostEnd(double lostFor, double limit, bool stillRejoining, string notice)
        {
            var inv = CultureInfo.InvariantCulture;
            if (stillRejoining)
                return "the session ended for this run: no reconnect within " + limit.ToString("0", inv) + " s (the session is still trying in the background;"
                    + " a host silent for this long is most likely frozen: see the host's 'stall watch' line)";
            return "the session ended after " + Math.Max(0, lostFor).ToString("0", inv) + " s without the host: the session stopped trying to reconnect ("
                + (string.IsNullOrEmpty(notice) ? "no reason given" : notice) + ")";
        }

        /// <summary>Host bot: the start of the busy hold after the host itself was out of the game from
        /// <paramref name="hostOutSince"/> until <paramref name="now"/>. With a hold under way the host's own time out only
        /// moves the start on by that time; with none, the hold clock starts now (the old rule: players load after the host).</summary>
        public static float BusySinceAfterHostBack(bool holding, float busySince, float hostOutSince, float now)
        {
#if COOP_MUT
            if (Mut.On("busyhold_restarts")) return now;   // twin: the host's own save restarts the hold (n-join-menu, 2026-12-09)
#endif
            return holding ? busySince + Math.Max(0f, now - hostOutSince) : now;
        }

        /// <summary>Host bot (q886 rerun, 2026-12-09, n-join-menu): what keeps a busy hold going, as one comparable text: each
        /// player who is joining, getting a save or loading with that phase ("id:phase", by id), and "save" while a save for
        /// the others is due or on its way. Empty when nothing is busy. A hold that ran out for one such state is not taken
        /// again for the same state (<see cref="HoldSpent"/>): a player parked at the main menu on purpose ("menu-hold on")
        /// stays PlayerLoading for good, and every later step was held the full BusyHoldSeconds again (240 s a step, so the
        /// scenario ran past the runner's 17 min and was counted as hung).</summary>
        public static string BusyKey(IDictionary<int, SessionPhase> playerPhases, bool handoffPending)
        {
            var parts = new List<string>();
            if (playerPhases != null)
                foreach (KeyValuePair<int, SessionPhase> kv in playerPhases.OrderBy(k => k.Key))
                    if (PhaseRules.IsPlayerBusyLoading(kv.Value)) parts.Add(kv.Key.ToString(CultureInfo.InvariantCulture) + ":" + kv.Value);
            if (handoffPending) parts.Add("save");
            return string.Join(",", parts.ToArray());
        }

        /// <summary>Host bot: true when the busy state <paramref name="busyKey"/> is the one whose hold already ran out
        /// (<paramref name="spentKey"/>), so the steps go on without holding again. Any change (another player starts
        /// loading, the parked one gets a save and moves to another phase, a new save falls due) or a quiet moment in between
        /// (the bot clears the spent key) brings the hold back.</summary>
        public static bool HoldSpent(string busyKey, string spentKey)
        {
#if COOP_MUT
            if (Mut.On("busyhold_every_step")) return false;   // twin: a spent hold is forgotten and starts again for the same state (n-join-menu, q886)
#endif
            return !string.IsNullOrEmpty(busyKey) && busyKey == spentKey;
        }

        /// <summary>The result file of a run whose host froze: the run line with the freeze counted as one failure, a
        /// SCENARIO line per scenario seen (the freeze charged to <paramref name="scenario"/>; "main" left out as Finish
        /// does), the steps recorded so far, and a FAIL line with the stall watch's reason.</summary>
        public static List<string> FrozenResult(string runId, int passed, int failed, int skipped, int step, string scenario, string why,
            IEnumerable<KeyValuePair<string, int[]>> scenarios, IEnumerable<string> results)
        {
            var lines = new List<string>();
            lines.Add("run " + runId + " stopped early: " + passed + " passed, " + (failed + 1) + " failed" + (skipped > 0 ? ", " + skipped + " skipped" : ""));
            bool seen = false;
            foreach (KeyValuePair<string, int[]> kv in scenarios ?? Enumerable.Empty<KeyValuePair<string, int[]>>())
            {
                if (kv.Key == "main") continue;
                int[] c = kv.Value != null && kv.Value.Length >= 3 ? kv.Value : new int[3];
                bool here = kv.Key == scenario; seen |= here;
                lines.Add("SCENARIO " + kv.Key + ": " + c[0] + " passed, " + (c[1] + (here ? 1 : 0)) + " failed" + (c[2] > 0 ? ", " + c[2] + " skipped" : ""));
            }
            if (!seen && !string.IsNullOrEmpty(scenario) && scenario != "main") lines.Add("SCENARIO " + scenario + ": 0 passed, 1 failed");
            if (results != null) lines.AddRange(results);
            lines.Add("FAIL step " + step + " [" + (scenario ?? "main") + ":-1]: the host's game froze: " + (why ?? "") + " (written by the stall watch; the run cannot go on)");
            return lines;
        }

        /// <summary>Joined copy's bot (PC run q940g001, host-stall): true when a step for this copy is the "rejoin [s]"
        /// verb (leave, then come back). The first word must be exactly "rejoin": a prefix match took "rejoinhold-mark" and
        /// "rejoinhold-expect ..." for it, so the copy left and rejoined on each and the scenario checked nothing.</summary>
        public static bool IsRejoinStep(string doText)
        {
#if COOP_MUT
            if (Mut.On("rejoin_prefix")) return (doText ?? "").StartsWith("rejoin");   // twin: the old prefix match (q940g001)
#endif
            string[] w = (doText ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            return w.Length > 0 && w[0] == "rejoin";
        }

        /// <summary>The joined copies count a silent host as lost after this long (Session.HostLostSeconds' default).</summary>
        public const double HostLostSeconds = 30;
        /// <summary>After a stall that drops them, the joined copies get this long to come back by themselves (the rejoin
        /// hold's attempts, or a plain rejoin with a save) before the host's bot counts a missing copy as gone.</summary>
        public const double AwayAfterStallSeconds = 180;

        /// <summary>Host bot (PC run q940g001, host-stall): how long after its own "stall N" step the joined copies may be
        /// out of the session (0: not at all). A stall near or past the joined copies' lost-host time drops them on
        /// purpose; the host's bot failed the run at once with "the client left before step 62" while the copy was
        /// reconnecting by itself. A short stall drops nobody, so a copy gone after it is still a failure.</summary>
        public static double ClientAwayAfterStall(double stallSeconds)
        {
#if COOP_MUT
            if (Mut.On("stall_no_away")) return 0;   // twin: no allowance (q940g001 failed the run on the expected drop)
#endif
            return stallSeconds >= HostLostSeconds - 5 ? AwayAfterStallSeconds : 0;
        }
    }
}
