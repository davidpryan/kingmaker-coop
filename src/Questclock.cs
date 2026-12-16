using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #372, free of game types: quest deadlines and the story's GameOver action on a joined copy.
    ///
    /// The game runs quest deadlines on each copy's own clock: every frame TimedQuestController.Tick calls
    /// QuestObjective.HandleTimePassed for every objective, which fails an objective whose AutoFailDays have run out
    /// (QuestObjective.Fail, with the objective's fail components) and runs each TimedObjectiveTrigger's actions once
    /// its DaysTillTrigger have passed since the objective started. Player 2's copy did that by itself, so a deadline
    /// could fail on player 2's copy only (a clock a little ahead, a kingdom-time start a day early) and run its fail
    /// actions there, up to the GameOver action. The rules here:
    /// - switch "questclock" (opt-in): a welcomed joined copy skips TimedQuestController.Tick; the host's quest
    ///   states reach it through the state check (story.quests, repaired in place) and its actions through the
    ///   host's save, which a host-side deadline makes urgent (the host marks the story changed);
    /// - switch "hostgameover" (on by default): the GameOver game action (story timers, conversation answers,
    ///   cutscenes) does not end the game on a welcomed joined copy unless the host's own copy is on its game-over
    ///   screen. The game's own party-defeated check is already off there (GameBridge.AllowGameOverCheck); the
    ///   kingdom's game over comes from the kingdom day, which a joined copy does not run.
    /// Every deadline a copy runs itself is logged ("deadline passed here"), on the host and on a joined copy.
    /// </summary>
    public static class Questclock
    {
        /// <summary>A joined copy skips the game's quest-deadline tick (switch "questclock").</summary>
        public static bool SkipTimedTick(bool welcomedClient, bool switchOn)
        {
#if COOP_MUT
            if (Mut.On("questclock_tick_ignores_switch")) return welcomedClient;
#endif
            return welcomedClient && switchOn;
        }

        /// <summary>
        /// The GameOver action on this copy: null lets it run; otherwise the reason it does not. Runs on the host, on a
        /// copy that is not a welcomed joined copy, with the switch off, and when the host's copy is on its game-over
        /// screen already (its activity code, Activity.IsGameOver), so both copies end together.
        /// </summary>
        public static string GameOverActionRefusal(bool welcomedClient, bool switchOn, string hostActivity)
        {
            if (!welcomedClient || !switchOn) return null;
#if COOP_MUT
            if (!Mut.On("questclock_gameover_ignores_host"))
#endif
            if (Activity.IsGameOver(hostActivity ?? "")) return null;
            return "the story ended the game on this copy, but the host's game is not over; the host decides (your copy follows its save)";
        }

        /// <summary>The log line for a deadline this copy ran itself. <paramref name="failed"/>: the objective failed (else a timed trigger ran).</summary>
        public static string DeadlineLine(bool host, bool failed, string objective, string quest)
        {
            string what = failed ? "objective failed by its deadline" : "a timed trigger of an objective ran";
            string name = string.IsNullOrEmpty(objective) ? "?" : objective;
            if (!string.IsNullOrEmpty(quest)) name = quest + " / " + name;
            return "Co-op: deadline passed here: " + what + " (" + name + ")"
                + (host ? "; the others follow this copy (state check made urgent)" : "; this joined copy ran it by itself (switch 'questclock' off)");
        }

        /// <summary>The start time that gives a TimeToFail of <paramref name="seconds"/>: start + days - now = seconds (bot "objective-deadline").</summary>
        public static long StartTicksFor(long nowTicks, int autoFailDays, double seconds)
        {
            return nowTicks + (long)(seconds * TimeSpan.TicksPerSecond) - autoFailDays * TimeSpan.TicksPerDay;
        }

        /// <summary>
        /// Bot "objective-start [part|any]" (run B on 0.9.4: quest-deadline skipped, no started objective with a deadline
        /// on the test save). Which objective blueprint to start: one with a deadline (days &gt; 0) that the quest book does
        /// not hold yet, whose name contains <paramref name="wanted"/> (letters compared case-blind; "any" or empty: all),
        /// the first by ordinal name so every run picks the same. -1 when none fits. A whole name (case-blind) is taken without a deadline too.
        /// </summary>
        public static int PickToStart(IList<string> names, IList<int> days, IList<bool> inBook, string wanted)
        {
            string part = string.IsNullOrEmpty(wanted) || wanted == "any" ? null : wanted.ToLowerInvariant();
            // PC job 2026-12-16 hollow68 (quest-fails-event): Amiri_Q1_TimeFail has AutoFailDays 0 (its fail is a kingdom event's,
            // not a deadline), so "objective-start Amiri_Q1_TimeFail" always skipped. The whole name, given on purpose, is taken
            // without a deadline too (still not one the book holds).
            for (int i = 0; part != null && names != null && i < names.Count; i++)
                if (names[i] != null && !inBook[i] && string.Equals(names[i], wanted, StringComparison.OrdinalIgnoreCase)) return i;
            int pick = -1;
            for (int i = 0; names != null && i < names.Count; i++)
            {
                if (names[i] == null || days[i] <= 0 || inBook[i]) continue;
                if (part != null && names[i].ToLowerInvariant().IndexOf(part, StringComparison.Ordinal) < 0) continue;
                if (pick < 0 || Better(names[i], names[pick], part == null)) pick = i;
            }
            return pick;
        }

        /// <summary>
        /// Run C (2026-12-07): "any" picked 05_DoomCounter_long, a doom counter whose fail ends the game, so the host's game
        /// ended and the joined copy's game-over check could no longer be shown. With "any", an objective whose name says
        /// "doom" comes last; named on purpose, it is taken like any other.
        /// </summary>
        public static bool IsDoom(string name) { return name != null && name.IndexOf("doom", StringComparison.OrdinalIgnoreCase) >= 0; }

        static bool Better(string a, string b, bool avoidDoom)
        {
            if (avoidDoom && IsDoom(a) != IsDoom(b)) return !IsDoom(a);
            return string.CompareOrdinal(a, b) < 0;
        }

        /// <summary>"objective-deadline &lt;seconds&gt;": 1 to 3600. Null when fine, else a "fail: ..." answer.</summary>
        public static string ParseSeconds(string[] w, out double seconds)
        {
            seconds = 0;
            if (w.Length < 2 || !double.TryParse(w[1], NumberStyles.Float, CultureInfo.InvariantCulture, out seconds) || seconds < 1 || seconds > 3600)
                return "fail: objective-deadline <seconds> (1 to 3600 game seconds until the objective fails)";
            return null;
        }
    }
}
