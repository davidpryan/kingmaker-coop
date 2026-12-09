using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Risk list item G ("the game-over calendar", docs/risks/wiki-systems.md, PR 613), free of game types: the story's
    /// fixed-day warning ladders and their game-over days, read as a table, and what two copies must agree on.
    /// The ladders come from the wiki's "Throne room events" page [web, read, unverified: none of it has been checked in the
    /// game]; the day is the kingdom day (KingdomState.CurrentDay), which only the host advances (GameBridge.Local blocks
    /// KingdomTimelineManager.UpdateTimeline on a welcomed joined copy), so a rung fires on the host and reaches the joined
    /// copy through the state check, and the game over through "hostgameover" / "showgameover".
    /// What is here is for the bot and the tests, not a behaviour change: the table, where a day stands on each ladder, the
    /// days a scenario jumps to ("just before a rung"), and a verdict on two copies' positions (a joined copy that is AHEAD
    /// of the host on a ladder is the bug; one BEHIND is only the state check not having run yet).
    /// </summary>
    public static class Calendar
    {
        public sealed class Rung
        {
            public readonly int Day; public readonly string Name; public readonly bool GameOver;
            public Rung(int day, string name, bool over) { Day = day; Name = name; GameOver = over; }
        }

        public sealed class Ladder
        {
            public readonly string Key, Title; public readonly Rung[] Rungs;
            public Ladder(string key, string title, params Rung[] rungs) { Key = key; Title = title; Rungs = rungs; }
            public Rung Over { get { return Rungs.FirstOrDefault(r => r.GameOver); } }
        }

        static Rung W(int day, string name) { return new Rung(day, name, false); }
        static Rung O(int day, string name) { return new Rung(day, name, true); }

        /// <summary>
        /// The ladders with a day the wiki prints. Only Troll Trouble has every warning day; the others have their first and
        /// last warning and the end (the wiki gives a range). "War of the River Kings" is placed from the Throne room page's
        /// default-timeline days (start 1085, warning 1189, "Pitax Emerged Victorious" 1249, "X+60 after unknown trigger"), but its
        /// real limit moves: the quest page gives 150, 210 or 240 days after the war starts, by how the Rushlight Tournament went
        /// (2026-12-08, fifth pass, [web], the two pages do not agree and nothing was run). So a scenario that jumps on this ladder
        /// must read the host's own deadline first; the days here are the wiki's, not a rule.
        /// </summary>
        public static readonly Ladder[] Ladders =
        {
            new Ladder("troll", "Troll Trouble", W(218, "warning 1"), W(248, "warning 2"), W(257, "warning 3"), W(264, "warning 4"), W(271, "warning 5"), O(278, "Massive Troll Attack")),
            new Ladder("bloom", "Season of Bloom", W(427, "first warning"), W(480, "last warning"), O(486, "Capital Lies in Ruins"), O(487, "Barony Consumed by the Bloom")),
            // Varnhold: every rung from the game's own Kingdom Event Timeline (bpdump kingdom.jsonl, C31-OculusWarning2Month 630,
            // 1Month 660, 3Weeks 669, 2Weeks 676, 1Week 683, C31-OculusDestroyedYourKingdom 690) [data, 2026-12-08]; it had the
            // wiki's first and last warning only, so a joined copy on 669 and a host on 661 compared Same (ch3-kingdom-queue).
            new Ladder("varnhold", "The Varnhold Vanishing", W(630, "Magical Energy (two months)"), W(660, "Magical Energy (one month)"), W(669, "Magical Energy (three weeks)"),
                W(676, "Magical Energy (two weeks)"), W(683, "Magical Energy (one week)"), O(690, "Call of Abaddon")),
            // Warlord: every rung from the same timeline (C41-BarbariansWarning2Months 880, 1Month 910, 3Weeks 919, 2Weeks 926,
            // 1Week 933; game over 940) [data, 2026-12-08]; it had the first and last warning only, the gap fixed for Varnhold above.
            new Ladder("warlord", "The Twice-Born Warlord", W(880, "Barbarians (two months)"), W(910, "Barbarians (one month)"), W(919, "Barbarians (three weeks)"),
                W(926, "Barbarians (two weeks)"), W(933, "Barbarians (one week)"), O(940, "Barbarians Overrun the Barony")),
            new Ladder("rivers", "War of the River Kings", W(1085, "Linzi Brought Bad News (war begins)"), W(1189, "warning"), O(1249, "Pitax Emerged Victorious")),
            new Ladder("odds", "Against All Odds", W(1540, "first warning"), W(1594, "last warning"), O(1600, "the final stat loss")),
        };

        /// <summary>
        /// The War of the River Kings as the game data writes it (blueprint dump bpdump-out2, 2026-12-08, [dump], not run in the
        /// game): Linzi's war-start conversation (BlueprintDialog ktc51-Linzi_WarStart) shows one of three cues by the flag
        /// RushlightFinalResult, and each cue's actions start the kingdom events of the ladder with a delay in kingdom days counted
        /// from that conversation: Cue_0032 (result 3) ends with C51-PitaxWonAndDestroyedYourKingdom (a GameOver action) after
        /// 240 days, Cue_0033 (result 2) after 210, Cue_0036 (no condition: any other result, 4 is what KTC51-WarStart writes
        /// when the tournament was never finished) after 150. Warnings stand 60, 30, 21, 14 and 7 days before the end
        /// (C51-PitaxWarning2Months, 1Month, 3Weeks, 2Weeks, 1Week). The 2-months warning also gives the objective
        /// DoomCounter_WarStart (AutoFailDays 60, StartOnKingdomTime), the same end by the quest clock. The same cues set
        /// PitaxWarCoreValue to 2, 4 or 8, the step by which the "Pitaxian Influence" events raise PitaxWarCurrentValue.
        /// So the war's ladder is not on fixed days: the static "rivers" ladder above is the wiki's default timeline only.
        /// </summary>
        public static int RiverWarDays(int rushlightResult) { return rushlightResult == 3 ? 240 : rushlightResult == 2 ? 210 : 150; }

        /// <summary>PitaxWarCoreValue as the war-start cue for that Rushlight result sets it (2, 4 or 8).</summary>
        public static int RiverWarCore(int rushlightResult) { return rushlightResult == 3 ? 2 : rushlightResult == 2 ? 4 : 8; }

        /// <summary>The war's ladder for a war that began on kingdom day <paramref name="warStartDay"/> after that Rushlight result.</summary>
        public static Ladder RiverWar(int warStartDay, int rushlightResult)
        {
            int end = warStartDay + RiverWarDays(rushlightResult);
            return new Ladder("rivers", "War of the River Kings (began day " + warStartDay.ToString(CultureInfo.InvariantCulture) + ", Rushlight result " + rushlightResult.ToString(CultureInfo.InvariantCulture) + ")",
                W(end - 60, "C51-PitaxWarning2Months"), W(end - 30, "C51-PitaxWarning1Month"), W(end - 21, "C51-PitaxWarning3Weeks"),
                W(end - 14, "C51-PitaxWarning2Weeks"), W(end - 7, "C51-PitaxWarning1Week"), O(end, "C51-PitaxWonAndDestroyedYourKingdom"));
        }

        /// <summary>The ladder named by a key, a prefix of it or a part of its title (case does not matter); null when none or several.</summary>
        public static Ladder Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            string n = name.Trim().ToLowerInvariant();
            var hit = Ladders.Where(l => l.Key == n).ToList();
            if (hit.Count == 0) hit = Ladders.Where(l => l.Key.StartsWith(n, StringComparison.Ordinal) || l.Title.ToLowerInvariant().IndexOf(n, StringComparison.Ordinal) >= 0).ToList();
            return hit.Count == 1 ? hit[0] : null;
        }

        /// <summary>How many rungs of the ladder the day has reached (a rung fires on its own day).</summary>
        public static int Passed(Ladder l, int day) { return l.Rungs.Count(r => r.Day <= day); }

        /// <summary>The next rung after the day, or null at the end of the ladder.</summary>
        public static Rung Next(Ladder l, int day) { return l.Rungs.FirstOrDefault(r => r.Day > day); }

        /// <summary>True when the day is on or past the ladder's game-over day.</summary>
        public static bool IsOver(Ladder l, int day) { Rung o = l.Over; return o != null && day >= o.Day; }

        /// <summary>
        /// The kingdom day a scenario jumps to for a ladder: <paramref name="rung"/> (0-based; -1 = the game-over rung) minus
        /// <paramref name="before"/> days, at least 1. A scenario jumps to "just before" a rung, passes it with the host's
        /// own day step, and compares the copies.
        /// </summary>
        public static int JumpDay(Ladder l, int rung, int before)
        {
            Rung r = rung < 0 ? l.Over : (rung < l.Rungs.Length ? l.Rungs[rung] : null);
            if (r == null) return -1;
            return Math.Max(1, r.Day - Math.Max(0, before));
        }

        /// <summary>
        /// One word for "expect-same calendar": "calendar day=&lt;n&gt;;troll=2/6;bloom=0/4;...;over=troll,bloom" with no spaces.
        /// Equal on two copies that stand on the same day and have fired the same rungs. "over" lists ladders whose game-over
        /// day the day has reached ("-" when none).
        /// </summary>
        public static string Word(int day)
        {
            var inv = CultureInfo.InvariantCulture;
            var parts = new List<string> { "day=" + day.ToString(inv) };
            foreach (Ladder l in Ladders) parts.Add(l.Key + "=" + Passed(l, day).ToString(inv) + "/" + l.Rungs.Length.ToString(inv));
            string over = string.Join(",", Ladders.Where(l => IsOver(l, day)).Select(l => l.Key).ToArray());
            parts.Add("over=" + (over.Length == 0 ? "-" : over));
            return string.Join(";", parts.ToArray());
        }

        /// <summary>
        /// The bot's calendar-print answer after "ok: ": the word "calendar" and then Word, so "expect-same calendar" finds
        /// it. Full suite 2026-12-09: the answer was Word alone ("day=..;troll=.."), so every "expect-same calendar" read
        /// "(no 'calendar')" on both copies (ch5-war-clock, deadline-ladder, deadline-ladder-ch3).
        /// </summary>
        public static string Answer(int day) { return "calendar " + Word(day); }

        /// <summary>A readable line for the log: where the day stands on the ladder nearest ahead.</summary>
        public static string Line(int day)
        {
            Ladder best = null; Rung bestRung = null;
            foreach (Ladder l in Ladders) { Rung n = Next(l, day); if (n != null && (bestRung == null || n.Day < bestRung.Day)) { best = l; bestRung = n; } }
            if (bestRung == null) return "kingdom day " + day + ": every ladder is behind";
            return "kingdom day " + day + ": next " + best.Title + " " + bestRung.Name + (bestRung.GameOver ? " (GAME OVER)" : "") + " on day " + bestRung.Day + ", " + (bestRung.Day - day) + " day(s) away";
        }

        public enum Verdict { Same, JoinedBehind, JoinedAhead }

        /// <summary>
        /// What two copies' days mean for the ladders. Same: the same rungs fired on every ladder. JoinedBehind: the host is
        /// past a rung this copy has not reached (the state check brings it; not a fault unless it stays). JoinedAhead: this
        /// copy has reached a rung the host has not: it ran a day or an event of its own (the bug item G names).
        /// </summary>
        public static Verdict Compare(int hostDay, int joinedDay)
        {
            bool ahead = false, behind = false;
            foreach (Ladder l in Ladders)
            {
                int h = Passed(l, hostDay), j = Passed(l, joinedDay);
                if (j > h) ahead = true; else if (j < h) behind = true;
            }
            return ahead ? Verdict.JoinedAhead : behind ? Verdict.JoinedBehind : Verdict.Same;
        }

        /// <summary>
        /// The bot's "calendar-jump &lt;ladder&gt; [rung|over] [before &lt;days&gt;]": the ladder, the day to jump to, or a "fail:"
        /// answer. The rung is a 0-based number or "over" (default: the first rung); "before" defaults to 1.
        /// </summary>
        public static string ParseJump(string[] w, out Ladder ladder, out int day)
        {
            ladder = null; day = -1;
            const string use = "fail: calendar-jump <ladder> [<rung number>|over] [before <days>] (ladders: troll, bloom, varnhold, warlord, rivers, odds; rivers also takes 'from <war start day> result <RushlightFinalResult>')";
            if (w == null || w.Length < 2) return use;
            ladder = Find(w[1]);
            if (ladder == null) return "fail: no single ladder named '" + w[1] + "' (" + string.Join(", ", Ladders.Select(l => l.Key).ToArray()) + ")";
            int rung = 0, before = 1, from = -1, result = -1;
            string rungWord = null;
            for (int i = 2; i < w.Length; i++)
            {
                if (w[i] == "from" || w[i] == "result")
                {
                    int v;
                    if (ladder.Key != "rivers") return "fail: '" + w[i] + "' is for the rivers ladder only";
                    if (i + 1 >= w.Length || !int.TryParse(w[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out v) || v < 0 || v > 5000) return use;
                    if (w[i] == "from") from = v; else result = v;
                    i++;
                }
                else if (w[i] == "over") { rung = -1; rungWord = null; }
                else if (w[i] == "before") { if (i + 1 >= w.Length || !int.TryParse(w[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out before) || before < 0 || before > 400) return use; }
                else if (!int.TryParse(w[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out rung) || rung < 0) return "fail: rung " + w[i] + " is not a rung number";
                else rungWord = w[i];
            }
            if ((from < 0) != (result < 0)) return "fail: the rivers ladder needs both 'from <day>' and 'result <n>', or neither";
            if (from >= 0) ladder = RiverWar(from, result);
            if (rung >= ladder.Rungs.Length) return "fail: rung " + rungWord + " is not on the " + ladder.Key + " ladder (0 to " + (ladder.Rungs.Length - 1) + ")";
            day = JumpDay(ladder, rung, before);
            return day < 0 ? "fail: that ladder has no such rung" : null;
        }
    }
}
