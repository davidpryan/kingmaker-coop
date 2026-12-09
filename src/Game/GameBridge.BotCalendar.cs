using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kingmaker;
using Kingmaker.Kingdom;

namespace KingmakerCoop
{
    // Part of GameBridge: the "botcalendar" part. Test bot only: nothing here runs for players, sends a message or installs a
    // hook. Written 2026-12-07 for risk items G and H (docs/risks/deadline-calendar.md); rules in src/Calendar.cs and
    // src/Strand.cs. NOT built against the game's dlls (no Mac in the cloud): the members are the ones other parts of this
    // file's neighbours already use (KingdomState.Instance.CurrentDay and its plain setter, Player.Chapter, QuestBook.Quests,
    // Quest.State, Blueprint.name), so a mistake would be a compile error on the first Mac build and nothing else.
    //   calendar-print         any copy: "ok: calendar day=<n>;troll=<fired>/<rungs>;...;over=<ladders>" (no spaces, for
    //                          "expect-same calendar") and, in the log, the next rung and how far away it is
    //   calendar-jump <ladder> [<rung>|over] [before <days>] [from <day> result <n>]  ("from/result": rivers only, the war ladder
    //                          of a war begun that kingdom day after that RushlightFinalResult, Calendar.RiverWar)
    //                          host: sets the kingdom day to just before a rung of a story ladder (default: the first rung, one
    //                          day before) WITHOUT running the days in between (the kingdom day's setter is plain, GameBridge.Kingdom
    //                          writes it the same way); then `H kingdom-day 1..7` passes the rung by the game's own day step.
    //                          Forward only. Refused like the other kingdom shortcuts until a `backup-save` of this run has
    //                          finished: IT CHANGES THE KINGDOM FOR GOOD (a game-over rung ends the game).
    //   quest-print [part]     any copy: "ok: quests <name>=<state>,..." for the quests whose blueprint name holds the part
    //                          (all when none), states 0 none, 1 started, 2 completed, 3 failed (for "expect-same quests")
    //   chapter-print          any copy: "ok: chapter <n>" (for "expect-same chapter")
    //   chapter-set <n>        host: Player.Chapter = n x 10 + 1 for a chapter 1 to 9, or n itself for 10 to 99 (the game keeps
    //                          chapter x 10 + part: 11, 21, ... 71); forward only, as the story's SwitchChapter action writes it
    //                          (RepairChapter's note in GameBridge.Repair.cs); the joined copy follows by the state check.
    public partial class GameBridge
    {
        #region botcalendar
#if !COOP_STUBS
        string BotCalendarAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            try
            {
                switch (w[0])
                {
                    case "calendar-print": return BotCalendarPrint(session);
                    case "chapter-print": return "ok: chapter " + Game.Instance.Player.Chapter.ToString(CultureInfo.InvariantCulture) + " (chapter " + Fixture.ChapterOf(Game.Instance.Player.Chapter) + " part " + (Game.Instance.Player.Chapter % 10) + ")";
                    case "quest-print": return BotQuestPrint(w.Length > 1 ? string.Join(" ", w.Skip(1).ToArray()) : "");
                    case "calendar-jump": return BotCalendarJump(w, session);
                    case "chapter-set": return BotChapterSet(w, session);
                    default: return null;
                }
            }
            catch (Exception ex)
            {
                Log("Co-op: test bot: " + w[0] + " threw " + ex);
                return "fail: " + w[0] + " threw " + ex.GetType().Name + ": " + ex.Message;
            }
        }

        string BotCalendarPrint(Session session)
        {
            // A joined copy is asked after the host, whose own "skip" already ended a scenario without a kingdom: a joined copy
            // without one when the host has one is a difference, not a save that lacks something (review 2026-12-08).
            if (!KingdomState.Founded) return (session != null && session.Mode == SessionMode.Client ? "fail: no kingdom founded on this joined copy" : "skip: no kingdom founded on this copy") + " (the calendar is the kingdom's day)";
            int day = KingdomState.Instance.CurrentDay;
            Log("Co-op: test bot: " + Calendar.Line(day));
            return "ok: " + Calendar.Answer(day);   // "calendar day=..;..." (full suite 2026-12-09: the word "calendar" was missing)
        }

        string BotCalendarJump(string[] w, Session session)
        {
            Calendar.Ladder ladder; int day;
            string bad = Calendar.ParseJump(w, out ladder, out day);
            if (bad != null) return bad;
            string no = BotKingdomHostCheck(session, w[0]);
            if (no != null) return no;
            KingdomState k = KingdomState.Instance;
            int was = k.CurrentDay;
            if (day <= was) return "skip: the kingdom day is " + was + " already (the jump to " + day + " would go back)";
            k.CurrentDay = day;
            // Full suite 2026-12-09 (deadline-ladder-late "the day did not change"): KingdomTimelineManager.UpdateTimeline runs
            // a day only while CurrentDay < (int)GameTime.TotalDays - StartDay (IL), so a kingdom day set ahead of the clock
            // froze every later kingdom-day step. Keep the game's relation by moving the kingdom's first day instead (it may go
            // below 0; KingdomState.ToDate adds StartDay + day to the calendar's start, so the kingdom's date is still today's).
            k.StartDay = Fixtureedit.StartDayKeeping(Game.Instance.Player.GameTime.TotalDays, day);   // public plain setter (IL)
            Session.MarkStoryChanged();
            string line = "kingdom day " + was + " -> " + day + " (" + ladder.Title + "); " + Calendar.Line(day);
            Log("Co-op: test bot: " + line + "; no kingdom day was run in between; the kingdom's first day is now " + k.StartDay + " so later days pass");
            return "ok: " + line + " " + Calendar.Word(day);
        }

        string BotQuestPrint(string part)
        {
            var list = new List<KeyValuePair<string, int>>();
            foreach (var q in Game.Instance.Player.QuestBook.Quests)
            {
                if (q == null || q.Blueprint == null) continue;
                string name = q.Blueprint.name;
                if (part.Length > 0 && name.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) continue;
                list.Add(new KeyValuePair<string, int>(name, (int)q.State));
            }
            return "ok: " + Strand.Word(list) + " count " + list.Count.ToString(CultureInfo.InvariantCulture);
        }

        string BotChapterSet(string[] w, Session session)
        {
            if (session == null || session.Mode != SessionMode.Host) return "fail: chapter-set is for the host";
            if (_botgiveBackupWriting != null) return "fail: the backup save is still being written; wait a few seconds";
            if (_botgiveBackupName == null) return "fail: chapter-set changes the story for good; first `H backup-save <name>` in this run and wait for it";
            Player player = Game.Instance.Player;
            int chapter;
            string bad = Strand.CheckChapterSet(w, player.Chapter, out chapter);
            if (bad != null) return bad;
            int was = player.Chapter;
            player.Chapter = chapter;   // as SwitchChapter.RunAction does (Repair.cs)
            Session.MarkStoryChanged();
            Log("Co-op: test bot: chapter " + was + " -> " + chapter);
            return "ok: chapter " + was + " -> " + chapter;
        }
#else
        string BotCalendarAction(string[] w, Session session) { return null; }
#endif
        #endregion
    }
}
