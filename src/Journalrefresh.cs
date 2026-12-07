using System;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #547 (switch "journalrefresh"), free of game types. After the joined copy corrects quests in place from the
    /// host's detail (story.quests), the game was never told, so an open journal kept showing the old states until it was
    /// closed and opened again. This is the rule for when to ask the game to redraw it: once per repair that changed
    /// something, only when the journal is open (a closed journal reads the quest book when it is opened), never while
    /// the copy is loading or paused behind a menu, and not at the same moment as the repair (one second later, so the
    /// quest fields are all written and the game's own handlers have run). A repair that comes while one is waiting joins it.
    /// </summary>
    public sealed class Journalrefresh
    {
        public const double DelaySeconds = 1.0;
        /// <summary>A refresh that finds the journal closed for this long is dropped (the journal builds itself when opened).</summary>
        public const double GiveUpSeconds = 30.0;

        double _dueAt = -1, _since;
        int _pendingChanges;
        public int Noted, Refreshed, Dropped;

        public bool Waiting { get { return _dueAt >= 0; } }

        /// <summary>A quest repair changed this many quests and objectives (0: nothing to do).</summary>
        public void Note(int changes, double now)
        {
            if (changes <= 0) return;
            Noted++;
            _pendingChanges += changes;
            if (_dueAt < 0) { _since = now; _dueAt = now + DelaySeconds; }
        }

        /// <summary>
        /// Called every tick. True once, when the game is to redraw the journal now. journalOpen: the journal is the open
        /// full-screen window; busy: the copy is loading, in a save/load screen or otherwise not to be touched.
        /// </summary>
        public bool Poll(double now, bool journalOpen, bool busy)
        {
            if (_dueAt < 0 || now < _dueAt) return false;
            if (busy) return false;
            if (!journalOpen)
            {
                if (now - _since > GiveUpSeconds) { Dropped++; Reset(); }
                return false;
            }
            Refreshed++;
            Reset();
            return true;
        }

        void Reset() { _dueAt = -1; _pendingChanges = 0; }

        public string Stats { get { return "repairs noted " + Noted + ", journal redraws " + Refreshed + ", dropped (journal closed) " + Dropped + (Waiting ? ", one waiting" : ""); } }

        public static string Say(int changes) { return "Co-op: the journal was redrawn after a quest repair (#547)" + (changes > 0 ? " of " + changes + " change(s)" : ""); }
    }
}
