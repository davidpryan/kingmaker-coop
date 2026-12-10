using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kingmaker;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "questclock" part (issue #372). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // Quest deadlines ran on each copy's own clock, and the story's GameOver action ended a joined copy's game by
    // itself. The rules are game-free in src/Questclock.cs. Here:
    // - prefix on TimedQuestController.Tick(): on a welcomed joined copy with switch "questclock" (opt-in) the tick is
    //   skipped, so no objective fails and no timed trigger runs there; the host's states come by story.quests and
    //   its save. Prefix and postfix also mark "inside the deadline tick" for the line below;
    // - postfix on QuestObjective.Fail(): a fail inside the deadline tick is logged on every copy ("deadline passed
    //   here"); on the host it makes the next state check urgent (Session.MarkStoryChanged), so a joined copy gets
    //   the host's quest state, and with it the fail's actions through the save, soon;
    // - prefix on GameOver.RunAction() (Kingmaker.Designers.EventConditionActionSystem.Actions): on a welcomed joined
    //   copy with switch "hostgameover" (on by default) the action does nothing unless the host's copy is on its
    //   game-over screen (Session.HostActivity), with a line on screen.
    // Timed triggers (TimedObjectiveTrigger.DidTrigger, an auto-property setter) are not hooked: a tiny setter may be
    // inlined, and the host's state check finds their results anyway.
    //
    // Game members used (2.1.7b member lists and IL; nothing here has run in the game):
    //   TimedQuestController.Tick() (public; for each Player.QuestBook.Quests, each Quest.Objectives:
    //   QuestObjective.HandleTimePassed()); QuestObjective.HandleTimePassed() (Fail() when TimeToFail <= 0, then each
    //   TimedObjectiveTrigger with !DidTrigger and DaysTillTrigger days since m_ObjectiveStartTime: DidTrigger = true,
    //   Action.Run()); QuestObjective.Fail() (public), State (QuestObjectiveState None/Started/Completed/Failed),
    //   Blueprint (BlueprintQuestObjective: AutoFailDays public int), Quest (Blueprint), TimeToFail (TimeSpan?: null
    //   when AutoFailDays is 0, else m_ObjectiveStartTime + AutoFailDays days - Player.GameTime),
    //   AddObjectiveStartTime(TimeSpan) (adds to m_ObjectiveStartTime); GameOver.RunAction() (public override; calls
    //   Player.GameOver(Reason)), GameOver.Reason (public field, Player.GameOverReasonType); the other callers of
    //   Player.GameOver are GameOverController.Tick (already skipped on a joined copy) and
    //   KingdomTimelineManager.UpdateTimelineOneDay (reached from UpdateTimeline, skipped on a joined copy).
    //
    // Bot actions:
    //   quest-clock [expect-fails <n>]   this copy's counters: deadline ticks skipped, deadline fails and GameOver
    //                                    actions refused here; expect-fails: fail unless at most n fails ran here
    //   objective-deadline <seconds>     host or client: the first started objective with a deadline (AutoFailDays > 0,
    //                                    by quest and objective name) gets a start time that leaves it <seconds> of
    //                                    game time; skip when there is none. Run it on one copy only to make the
    //                                    copies disagree. Host: refused until a `backup-save` of this run (the
    //                                    objective really fails there, with its actions)
    //   objective-start [part|any]       host: starts an objective blueprint with a deadline that the quest book does
    //                                    not hold (Questclock.PickToStart), with the game's GiveObjective action;
    //                                    refused until a `backup-save` of this run (run B on 0.9.4)
    //   gameover-run [reason]            host only, after a backup-save: runs a GameOver action (default PartyIsDefeated;
    //                                    Won is the Epilogues book's) on the host; the joined copies must follow
    //   gameover-try [reason]            client only: runs a GameOver action made in code on this copy; "ok" when it
    //                                    was refused, "fail" when it ended this copy's game
    public partial class GameBridge
    {
        public int QuestTicksSkipped, DeadlineFailsHere, GameOverActionsRefused;
        static bool _inQuestTick;

#if !COOP_STUBS
        /// <summary>Hook, prefix on TimedQuestController.Tick(): false skips it (a welcomed joined copy, switch "questclock").</summary>
        public bool QuestTickBegin()
        {
            _inQuestTick = true;
            if (!Questclock.SkipTimedTick(IsWelcomedClient, FeatureSwitches.On(FeatureSwitches.QuestClock))) return true;
            _inQuestTick = false;
            if (QuestTicksSkipped++ == 0) Log("Co-op: quest deadlines are the host's on this copy (switch 'questclock'): this copy's deadline tick is skipped");
            return false;
        }

        /// <summary>Hook, postfix on TimedQuestController.Tick() (runs whether or not the tick ran).</summary>
        public static void QuestTickEnd() { _inQuestTick = false; }

        /// <summary>Hook, postfix on QuestObjective.Fail(): a fail inside the deadline tick is logged; the host makes its state check urgent.</summary>
        public void AfterObjectiveFail(Kingmaker.AreaLogic.QuestSystem.QuestObjective objective)
        {
            if (!_inQuestTick || objective == null || Session == null || Session.Mode == SessionMode.Offline) return;
            DeadlineFailsHere++;
            bool host = Session.Mode == SessionMode.Host;
            string name = objective.Blueprint != null ? objective.Blueprint.name : "?";
            string quest = objective.Quest != null && objective.Quest.Blueprint != null ? objective.Quest.Blueprint.name : "";
            Log(Questclock.DeadlineLine(host, true, name, quest));
            if (host) Session.MarkStoryChanged();
        }

        /// <summary>Hook, prefix on GameOver.RunAction(): false keeps a welcomed joined copy's game going unless the host's is over.</summary>
        public bool AllowGameOverAction(Kingmaker.Designers.EventConditionActionSystem.Actions.GameOver action)
        {
            if (Session == null) return true;
            string why = Questclock.GameOverActionRefusal(IsWelcomedClient, FeatureSwitches.On(FeatureSwitches.HostGameOver), Session.HostActivity);
            if (why == null)
            {
                if (action != null && action.Reason == Kingmaker.Player.GameOverReasonType.Won) NoteStoryEnd("the story's game-over action");   // q906b019
                return true;
            }
            GameOverActionsRefused++;
            string reason = action != null ? action.Reason.ToString() : "?";
            Log("Co-op: game-over action (" + reason + ") not run here: " + why);
            FeedbackShow("Co-op: " + why);
            return false;
        }

        string QuestclockBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "quest-clock")
            {
                string state = "deadline ticks skipped " + QuestTicksSkipped + ", deadline fails here " + DeadlineFailsHere + ", game-over actions refused " + GameOverActionsRefused
                    + "; questclock " + (FeatureSwitches.On(FeatureSwitches.QuestClock) ? "on" : "off") + ", hostgameover " + (FeatureSwitches.On(FeatureSwitches.HostGameOver) ? "on" : "off");
                if (w.Length >= 3 && w[1] == "expect-fails")
                {
                    int most;
                    if (!int.TryParse(w[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out most)) return "fail: quest-clock expect-fails <n>";
                    return (DeadlineFailsHere <= most ? "ok: " : "fail: more than " + most + " deadline fail(s) ran here; ") + state;
                }
                return "ok: " + state;
            }
            if (w[0] == "objective-deadline")
            {
                if (!InGame) return "fail: not in a game";
                double seconds;
                string bad = Questclock.ParseSeconds(w, out seconds);
                if (bad != null) return bad;
                if (session != null && session.Mode == SessionMode.Host && _botgiveBackupName == null)
                    return "fail: objective-deadline makes an objective fail for good on the host; first `H backup-save <name>` in this run and wait for it";
                // The first by quest and objective name, so both copies pick the same one (no lambdas: their delegate caches
                // would name a feature-only game type at class level, tools/coretypes).
                Kingmaker.AreaLogic.QuestSystem.QuestObjective pick = null;
                string pickKey = null;
                foreach (Kingmaker.AreaLogic.QuestSystem.Quest q in Game.Instance.Player.QuestBook.Quests)
                    foreach (Kingmaker.AreaLogic.QuestSystem.QuestObjective o in q.Objectives)
                    {
                        if (o == null || o.Blueprint == null || o.State != Kingmaker.AreaLogic.QuestSystem.QuestObjectiveState.Started || o.Blueprint.AutoFailDays <= 0) continue;
                        string key = (q.Blueprint != null ? q.Blueprint.name : "") + "\n" + o.Blueprint.name;
                        if (pickKey == null || string.CompareOrdinal(key, pickKey) < 0) { pick = o; pickKey = key; }
                    }
                if (pick == null) return "skip: no started objective with a deadline (AutoFailDays) on this copy";
                TimeSpan? left = pick.TimeToFail;
                if (!left.HasValue) return "skip: the objective has no deadline";
                // TimeToFail = start + days - now; the wanted start differs from the present one by (wanted - left).
                pick.AddObjectiveStartTime(TimeSpan.FromSeconds(seconds) - left.Value);
                TimeSpan? now = pick.TimeToFail;
                return "ok: objective " + pick.Blueprint.name + " (" + (pick.Quest != null && pick.Quest.Blueprint != null ? pick.Quest.Blueprint.name : "?") + ", " + pick.Blueprint.AutoFailDays
                    + " day(s)) fails in " + (now.HasValue ? now.Value.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) : "?") + " game seconds here";
            }
            if (w[0] == "objective-start")
            {
                // Run B on 0.9.4: quest-deadline skipped for want of a started objective with a deadline. The host starts
                // one with the game's own GiveObjective action (GUESSED members: GiveObjective.Objective,
                // BlueprintQuestObjective; not in the member lists yet, the real build checks them). A story change:
                // refused until a backup-save of this run; the joined copy gets it by the story repair or the host's save.
                if (!InGame) return "fail: not in a game";
                if (session == null || session.Mode != SessionMode.Host) return "fail: objective-start is a host action (the others follow the host's quest book)";
                if (_botgiveBackupName == null) return "fail: objective-start changes the story; first `H backup-save <name>` in this run and wait for it";
                var known = new HashSet<Kingmaker.Blueprints.Quests.BlueprintQuestObjective>();
                foreach (Kingmaker.AreaLogic.QuestSystem.Quest q in Game.Instance.Player.QuestBook.Quests)
                    foreach (Kingmaker.AreaLogic.QuestSystem.QuestObjective o in q.Objectives)
                        if (o != null && o.Blueprint != null && o.State != Kingmaker.AreaLogic.QuestSystem.QuestObjectiveState.None) known.Add(o.Blueprint);
                var bps = new List<Kingmaker.Blueprints.Quests.BlueprintQuestObjective>();
                var names = new List<string>(); var days = new List<int>(); var inBook = new List<bool>();
                foreach (Kingmaker.Blueprints.Quests.BlueprintQuestObjective bp in Kingmaker.Blueprints.ResourcesLibrary.GetBlueprints<Kingmaker.Blueprints.Quests.BlueprintQuestObjective>())
                {
                    if (bp == null) continue;
                    bps.Add(bp); names.Add(bp.name); days.Add(bp.AutoFailDays); inBook.Add(known.Contains(bp));
                }
                int at = Questclock.PickToStart(names, days, inBook, w.Length > 1 ? w[1] : "any");
                if (at < 0) return "skip: no objective blueprint with a deadline that the quest book does not hold" + (w.Length > 1 ? " (named like '" + w[1] + "')" : "") + "; " + bps.Count + " objective blueprint(s)";
                var give = UnityEngine.ScriptableObject.CreateInstance<Kingmaker.Designers.EventConditionActionSystem.Actions.GiveObjective>();
                give.Objective = bps[at];
                give.RunAction();
                Session.MarkStoryChanged();
                foreach (Kingmaker.AreaLogic.QuestSystem.Quest q in Game.Instance.Player.QuestBook.Quests)
                    foreach (Kingmaker.AreaLogic.QuestSystem.QuestObjective o in q.Objectives)
                        if (o != null && o.Blueprint == bps[at] && o.State == Kingmaker.AreaLogic.QuestSystem.QuestObjectiveState.Started)
                            return "ok: started objective " + bps[at].name + " (" + bps[at].AutoFailDays + " day(s)); go back with `H backup-load " + _botgiveBackupName + "`";
                return "fail: the game's GiveObjective did not start " + bps[at].name + " (go back with `H backup-load " + _botgiveBackupName + "`)";
            }
            if (w[0] == "gameover-run")
            {
                // Chapter 7 thread: the story's own GameOver action on the HOST (the Epilogues book ends with Won), for
                // the scenarios that cannot reach the story's real place; every joined copy must follow (showgameover).
                if (!InGame) return "fail: not in a game";
                if (session == null || session.Mode != SessionMode.Host) return "fail: gameover-run is for the host (a joined copy: gameover-try)";
                if (_botgiveBackupName == null) return "fail: gameover-run ends the game; first `H backup-save <name>` in this run and wait for it";
                if (Game.Instance.CurrentMode == Kingmaker.GameModes.GameModeType.GameOver) return "skip: this copy's game is over already (" + ActivityNow() + ")";
                Kingmaker.Player.GameOverReasonType why;
                string bad = BotGameOverReason(w, out why);
                if (bad != null) return bad;
                var action = UnityEngine.ScriptableObject.CreateInstance<Kingmaker.Designers.EventConditionActionSystem.Actions.GameOver>();
                action.Reason = why;
                action.RunAction();
                // q906b019: Won goes to the main menu (Player.GameOver: Game.ResetToMainMenu), never into the GameOver mode
                if (why == Kingmaker.Player.GameOverReasonType.Won) return "ok: GameOver(Won) run on the host; the game goes to the main menu (Won has no game-over screen); activity " + ActivityNow();
                return "ok: GameOver(" + why + ") run on the host; mode " + Game.Instance.CurrentMode + ", activity " + ActivityNow();
            }
            if (w[0] == "gameover-try")
            {
                if (!InGame) return "fail: not in a game";
                if (session == null || session.Mode != SessionMode.Client) return "fail: gameover-try is for a joined copy (on the host it ends the game)";
                // run C: the objective's fail (a doom counter) had ended the host's game; then the action rightly runs here
                // too (Questclock.GameOverActionRefusal), and the check means nothing: say so instead of ending this game.
                if (Activity.IsGameOver(session.HostActivity ?? "")) return "skip: the host's game is over (" + session.HostActivity + "), so a game-over action is not refused here; not run";
                int before = GameOverActionsRefused;
                var action = UnityEngine.ScriptableObject.CreateInstance<Kingmaker.Designers.EventConditionActionSystem.Actions.GameOver>();
                Kingmaker.Player.GameOverReasonType why;
                string bad = BotGameOverReason(w, out why);
                if (bad != null) return bad;
                action.Reason = why;
                action.RunAction();
                if (GameOverActionsRefused > before) return "ok: the game-over action was refused here (host: " + (session.HostActivity == "" ? "none" : session.HostActivity) + ")";
                return Game.Instance.CurrentMode == Kingmaker.GameModes.GameModeType.GameOver
                    ? "fail: the game-over action ended this copy's game (load a save by hand)"
                    : "fail: the game-over action was not refused (switch hostgameover " + (FeatureSwitches.On(FeatureSwitches.HostGameOver) ? "on" : "off") + ")";
            }
            return null;
        }

        /// <summary>The reason word of gameover-try / gameover-run (default PartyIsDefeated), or a "fail:" line.</summary>
        static string BotGameOverReason(string[] w, out Kingmaker.Player.GameOverReasonType why)
        {
            why = Kingmaker.Player.GameOverReasonType.PartyIsDefeated;
            if (w.Length < 2) return null;
            try { why = (Kingmaker.Player.GameOverReasonType)Enum.Parse(typeof(Kingmaker.Player.GameOverReasonType), w[1], true); return null; }
            catch (Exception) { return "fail: no game-over reason '" + w[1] + "' (PartyIsDefeated, EssentialUnitIsDead, KingdomIsDestroyed, Won, QuestFailed)"; }
        }
#endif
    }
}
