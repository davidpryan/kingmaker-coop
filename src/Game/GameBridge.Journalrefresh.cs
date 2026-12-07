using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Kingmaker;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "journalrefresh" part (issue #547, src/Journalrefresh.cs holds the rule).
    // RepairQuests (GameBridge.Repair.cs) writes the quest and objective fields in place and the game is not told. When the
    // journal is open on this copy, it is told that the journal window was shown again (IFullScreenUIHandler, the same call
    // the test bot's "fullscreen" action uses), so it reads the quest book anew.
    // GUESSED (no game run yet): that raising it again while the journal is open rebuilds the list; the enum value is looked
    // up by name ("Journal"). A wrong guess logs one line and the journal then shows the repair when it is next opened.
    //
    // Bot actions:
    //   journal-break    this copy only: the first started objective is set to "not started" (so story.quests differs and the repair has work)
    //   journalrefresh-stats   the rule's counters
    public partial class GameBridge
    {
        #region journalrefresh
#if !COOP_STUBS
        readonly Journalrefresh _journal = new Journalrefresh();

        /// <summary>RepairQuests: this many quest and objective states were corrected.</summary>
        void JournalRefreshNote(int changes)
        {
            if (!FeatureSwitches.On(FeatureSwitches.JournalRefresh)) return;
            _journal.Note(changes, UnityEngine.Time.realtimeSinceStartup);
        }

        void JournalRefreshTick()
        {
            if (!_journal.Waiting) return;
            bool open = ActivityNow() == "journal";
            bool busy = !InGame || (Session != null && Session.Mode != SessionMode.Client);
            if (!_journal.Poll(UnityEngine.Time.realtimeSinceStartup, open, busy)) return;
            try
            {
                Kingmaker.UI.FullScreenUITypes.FullScreenUIType type = (Kingmaker.UI.FullScreenUITypes.FullScreenUIType)Enum.Parse(typeof(Kingmaker.UI.FullScreenUITypes.FullScreenUIType), "Journal", true);
                Kingmaker.PubSubSystem.EventBus.RaiseEvent<Kingmaker.PubSubSystem.IFullScreenUIHandler>(h => h.HandleFullScreenUiChanged(true, type));
                Log(Journalrefresh.Say(0));
            }
            catch (Exception ex) { Once("journal-refresh", "Co-op: could not redraw the journal after a quest repair (" + ex.Message + "); it shows the repair when it is opened again (#547)"); }
        }

        string BotJournal(string[] w)
        {
            if (w.Length == 0 || (w[0] != "journal-break" && w[0] != "journalrefresh-stats")) return null;
            if (w[0] == "journalrefresh-stats") return "ok: " + _journal.Stats;
            if (QuestStateField == null || ObjectiveStateField == null) return "fail: the game's quest fields were not found";
            foreach (var q in Game.Instance.Player.QuestBook.Quests)
                foreach (var o in q.Objectives)
                    if (o.State == Kingmaker.AreaLogic.QuestSystem.QuestObjectiveState.Started)
                    {
                        ObjectiveStateField.SetValue(o, Kingmaker.AreaLogic.QuestSystem.QuestObjectiveState.None);
                        return "ok: " + o.Blueprint.name + " set to not started on this copy only";
                    }
            return "skip: no started objective in the quest book";
        }
#else
        void JournalRefreshNote(int changes) { }
        void JournalRefreshTick() { }
        string BotJournal(string[] w) { return null; }
#endif
        #endregion
    }
}
