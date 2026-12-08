using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KingmakerCoop
{
    // Part of Session: automatic host-side backups (switch "autobackup", rules in src/Autobackup.cs) and the one-step
    // restore for everyone. Game-free: the game side is IAutobackupGame (src/Game/GameBridge.Autobackup.cs).
    //
    // Backup: every second the host looks at the game (chapter, area, kingdom day, conversation) and asks the planner whether
    // a risky moment has come; the save starts at the first quiet moment that does not collide with a handoff save.
    // Restore: the host loads the newest backup in its own game; when it is back in the game, the usual save handoff
    // (RequestHandoff) makes a co-op save of that state and every connected player loads it (a player who is loading
    // already or joins later gets it the same way). No new transfer path: the 4-player case is the handoff's own.
    public partial class Session
    {
        readonly Autobackup.Planner _abPlanner = new Autobackup.Planner();
        double _abClock, _abPollAt, _abStartedAt;
        bool _abActive;
        Autobackup.Kind? _abSaving;
        string _abSavingWhy = "";

        /// <summary>The rolling interval in seconds (tests make it short).</summary>
        public double BackupRollingSeconds = Autobackup.RollingSeconds;

        /// <summary>The window line about the backups ("" none): the last backup made, or why one was not.</summary>
        public string BackupNotice { get; private set; } = "";
        /// <summary>The newest backup this run made (file name) and how many were made.</summary>
        public string BackupFile { get; private set; } = "";
        public int BackupsMade { get; private set; }
        /// <summary>True while a backup is being written or a restore is waiting for the host's game to load.</summary>
        public bool BackupBusy { get { return _abSaving != null || _abRestoreName != null; } }

        // restore
        string _abRestoreName;
        bool _abRestoreSeenOut;
        double _abRestoreAt;
        /// <summary>How long a restore waits for the host's game to come back from the load before it hands the save over anyway.</summary>
        public const double RestoreWaitSeconds = 120;
        public int RestoresDone { get; private set; }

        void AutobackupTick(float dt)
        {
            var g = _game as IAutobackupGame;
            bool on = g != null && Mode == SessionMode.Host && FeatureSwitches.On(FeatureSwitches.AutoBackup);
            if (!on)
            {
                if (_abActive) { _abActive = false; _abSaving = null; _abRestoreName = null; _abPlanner.Reset(); }
                return;
            }
            if (!_abActive) { _abActive = true; _abPlanner.Reset(); _abClock = 0; _abPollAt = 0; }
            _abClock += dt;
            RestoreTick();
            if (_abSaving != null)
            {
                bool writing = true;
                try { writing = _game.SaveInProgress; } catch (Exception) { }
                if (writing && _abClock - _abStartedAt < 90) return;   // the game gives up on its own after a while (SaveGiveUpSeconds)
                string path = null;
                try { path = g.LastAutoBackupPath; } catch (Exception) { }
                Autobackup.Kind done = _abSaving.Value;
                _abSaving = null;
                OfferStale();
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) { BackupNotice = "The " + Autobackup.Label(done) + " backup did not finish (" + _abSavingWhy + ")."; _game.Log("Co-op: " + BackupNotice); return; }
                BackupFile = Path.GetFileName(path); BackupsMade++;
                BackupNotice = "Backup made: " + Autobackup.Label(done) + " (" + BackupFile + ", " + _abSavingWhy + ").";
                int removed = 0;
                try { removed = g.TidyAutoBackups(); } catch (Exception ex) { _game.Log("Co-op: could not tidy old backups: " + ex.Message); }
                _game.Log("Co-op: " + BackupNotice + (removed > 0 ? " Removed " + removed + " older." : ""));
                return;
            }
            if (_abClock < _abPollAt) return;
            _abPollAt = _abClock + 1;
            if (_abRestoreName != null) return;
            var f = new Autobackup.Frame();
            try
            {
                f.Now = _abClock; f.InGame = _game.InGame; f.StoryBusy = _game.StoryBusy; f.Area = _game.AreaId;
                f.Chapter = g.Chapter; f.KingdomDay = g.KingdomDay;
                f.Quiet = f.InGame && !f.StoryBusy && !_game.SaveInProgress && g.QuietForBackup;
            }
            catch (Exception) { return; }
            _abPlanner.ExtraBossParts = g.ExtraBossAreas; _abPlanner.RollingEvery = BackupRollingSeconds;
            Autobackup.Kind? kind = _abPlanner.Poll(f);
            foreach (string note in _abPlanner.Notes) _game.Log("Co-op: " + note);
            _abPlanner.Notes.Clear();
            if (_abPlanner.TakePinWanted())
            {
                string pinned = null;
                try { pinned = g.PinNewestAutoBackup(Autobackup.PinMaxAgeSeconds); } catch (Exception ex) { _game.Log("Co-op: could not pin a backup: " + ex.Message); }
                if (pinned != null) _game.Log("Co-op: a conversation or cutscene began; the newest backup (" + pinned + ") is kept as the state before it");
            }
            if (kind == null) return;
            if (HandoffBusyForBackup()) return;   // asked again next second
            StartBackup(g, kind.Value, "made at " + f.Area + ", chapter " + f.Chapter);
        }

        /// <summary>A backup must not overlap a save for the players: the handoff, a player loading, a save being sent or stored.</summary>
        bool HandoffBusyForBackup()
        {
            return HandoffPending || ReceivingSave || AnyPlayerBusyLoading || _joining.Count > 0 || _needSave.Count > 0 || _turnEnd != TurnEndStep.Idle;
        }

        bool StartBackup(IAutobackupGame g, Autobackup.Kind kind, string why)
        {
            bool started = false;
            try { started = g.BeginAutoBackup(Autobackup.SaveName(kind)); }
            catch (Exception ex) { _game.Log("Co-op: could not start the " + Autobackup.Label(kind) + " backup: " + ex.Message); }
            if (!started) return false;
            _abPlanner.Started(kind, _abClock);
            _abSaving = kind; _abStartedAt = _abClock; _abSavingWhy = why;
            _game.Log("Co-op: backing up (" + Autobackup.Label(kind) + "): " + why);
            return true;
        }

        /// <summary>Bot and window: make a backup of this kind now ("rolling", "chapter", "boss", "kingdom"). "ok: ..." or "fail: ...".</summary>
        public string BackupNow(string word)
        {
            var g = _game as IAutobackupGame;
            if (Mode != SessionMode.Host) return "fail: only the host makes backups (its game is the one the others load)";
            if (g == null) return "fail: this game cannot make backups";
            if (!FeatureSwitches.On(FeatureSwitches.AutoBackup)) return "fail: the switch 'autobackup' is off";
            Autobackup.Kind kind = Autobackup.Kind.Rolling;
            if (!string.IsNullOrEmpty(word))
            {
                string w = word.ToLowerInvariant();
                if (w.StartsWith("chap")) kind = Autobackup.Kind.Chapter;
                else if (w.StartsWith("boss")) kind = Autobackup.Kind.Boss;
                else if (w.StartsWith("king")) kind = Autobackup.Kind.Kingdom;
                else if (!w.StartsWith("roll")) return "fail: backup-now [rolling|chapter|boss|kingdom]";
            }
            if (_abSaving != null || _abRestoreName != null) return "fail: a backup or a restore is under way";
            bool quiet = false;
            try { quiet = _game.InGame && !_game.StoryBusy && !_game.SaveInProgress && g.QuietForBackup; } catch (Exception) { }
            if (!quiet) return "fail: the game cannot be saved now (combat, a conversation, a cutscene or a load)";
            if (HandoffBusyForBackup()) return "fail: a save for the players is being made or sent; try again in a few seconds";
            return StartBackup(g, kind, "asked for by hand") ? "ok: writing the '" + Autobackup.SaveName(kind) + "' save" : "fail: the game would not start the save";
        }

        /// <summary>Session's Update, when AutobackupTick throws: say what was dropped instead of losing it silently (L 660).</summary>
        void AutobackupFailed(Exception ex)
        {
            string restoring = _abRestoreName;
            _abSaving = null; _abRestoreName = null; OfferStale();
            _game.Log("Co-op: backup step failed: " + ex.Message);
            if (restoring != null)
            {
                BackupNotice = "Restoring '" + restoring + "' failed before the other players were sent it; use Sync to Host or send a save by hand.";
                _game.Log("Co-op: " + BackupNotice + " " + ex);
            }
        }

        /// <summary>The newest backup, or null.</summary>
        public CoopSaveRules.Entry NewestBackup()
        {
            var g = _game as IAutobackupGame;
            if (g == null) return null;
            try
            {
                var list = g.AutoBackups().Where(e => e != null && File.Exists(e.Path)).ToList();
                string folder = _game.SaveFolder;
                return Autobackup.Newest(list, folder);
            }
            catch (Exception) { return null; }
        }

        /// <summary>How long the restore button's line is kept before the saves are listed again (review M10).</summary>
        public const double OfferRefreshSeconds = 5;
        /// <summary>How many times the restore line listed the saves (tests: the window asks on every GUI event).</summary>
        public int RestoreOfferListings { get; private set; }
        string _abOffer;
        double _abOfferAt;

        /// <summary>The window line for the restore button: which backup it would load. Second review pass (M10): the window
        /// asks on every GUI event, and listing the saves touches the disk, so the line is kept for OfferRefreshSeconds,
        /// or until a backup, tidy-up or restore changes what it would say.</summary>
        public string RestoreOffer()
        {
            if (_abOffer != null && _now >= _abOfferAt && _now - _abOfferAt < OfferRefreshSeconds) return _abOffer;
            CoopSaveRules.Entry e = NewestBackup();
            RestoreOfferListings++;
            _abOfferAt = _now;
            _abOffer = e == null ? "No backup yet." : "Newest backup: " + Autobackup.Describe(e, DateTime.Now);
            return _abOffer;
        }

        /// <summary>The backups changed (made, tidied, restored): the restore line is listed afresh next time.</summary>
        void OfferStale() { _abOffer = null; }

        /// <summary>
        /// Host: load the newest backup in the host's game and, once it is back in the game, hand that state to every connected
        /// player through the usual save handoff (each loads it). "ok: ..." or "fail: ...". Nothing is changed when it fails.
        /// </summary>
        public string RestoreLastBackup()
        {
            var g = _game as IAutobackupGame;
            if (Mode != SessionMode.Host) return "fail: only the host restores (its game is the one the others load)";
            if (g == null) return "fail: this game cannot make or load backups";
            if (_abRestoreName != null) return "fail: a restore is already under way";
            if (_abSaving != null) return "fail: a backup is being written; try again in a few seconds";
            if (ReceivingSave || _game.SaveInProgress) return "fail: a save is being written or stored; try again in a few seconds";
            // Second review pass (2026-12-08): with automatic saves off, RequestHandoff does nothing, so the host would roll
            // back alone while the window says everyone is being sent it.
            if (!AutoSendSaves && _connToPlayer.Count > 0) return "fail: 'send my save automatically' is off, so the other players would not get the restored state; turn it on first";
            CoopSaveRules.Entry e = NewestBackup();
            if (e == null) return "fail: no backup found in " + _game.SaveFolder;
            string what = Autobackup.Describe(e, DateTime.Now);
            bool started = false;
            try { started = _game.LoadSave(e.Path); } catch (Exception ex) { _game.Log("Co-op: could not load the backup: " + ex.Message); }
            if (!started) { BackupNotice = "The game would not load the backup " + what + "."; _game.Log("Co-op: " + BackupNotice); return "fail: the game would not load " + what; }
            _abRestoreName = e.Name; _abRestoreSeenOut = false; _abRestoreAt = _abClock;
            OfferStale();
            _abPlanner.Reset();
            _abPollAt = _abClock + 5;
            BackupNotice = "Restoring " + what + "; the other players get it as soon as your game is back in.";
            _game.Log("Co-op: " + BackupNotice + " Players connected: " + _connToPlayer.Count);
            return "ok: loading " + what + "; every connected player gets it from the host's next co-op save";
        }

        void RestoreTick()
        {
            if (_abRestoreName == null) return;
            bool inGame = false;
            try { inGame = _game.InGame; } catch (Exception) { }
            if (!inGame) { _abRestoreSeenOut = true; return; }
            bool waited = _abClock - _abRestoreAt > RestoreWaitSeconds;
            // Second review pass (L 660): the state is handed over only once the game was seen out of the game screen for
            // the load (or after RestoreWaitSeconds), so a load that starts late does not send the state before the restore.
            if (!_abRestoreSeenOut && !waited) return;
            if (!_abRestoreSeenOut) _game.Log("Co-op: the restore's load was never seen to leave the game screen in " + (int)RestoreWaitSeconds + " s; handing the current state over anyway");
            string name = _abRestoreName;
            _abRestoreName = null; RestoresDone++; OfferStale();
            if (_connToPlayer.Count == 0) { BackupNotice = "Restored '" + name + "'. Nobody else is connected."; _game.Log("Co-op: " + BackupNotice); return; }
            RequestHandoff("restored the backup '" + name + "'");
            if (_handoff == Handoff.Idle)
                BackupNotice = "Restored '" + name + "', but no save could be started for the other players now (automatic saves off or a turn end under way); use Sync to Host or send a save by hand.";
            else
                BackupNotice = "Restored '" + name + "'; every player is being sent that state (" + _connToPlayer.Count + " connected).";
            _game.Log("Co-op: " + BackupNotice);
        }
    }
}
