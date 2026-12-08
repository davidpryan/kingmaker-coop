using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The save guard hooks (src/Game/GameBridge.Savekeep.cs) belong to the switch "savekeep".</summary>
        static readonly OwnerPart SavekeepOwners = new OwnerPart(FeatureSwitches.SaveKeep, "src/Savekeep.cs")
            .Patches("SavekeepTurnOffPostfix", "SavekeepTurnOnPrefix", "SavekeepExceptionPrefix");
    }

    /// <summary>
    /// Thread "savekeep" (switch "savekeep"), free of game types. The PC's kingdom-weeks run (PR 749, 2026-12-08) dropped
    /// the host to the main menu during the game's own monthly kingdom autosave (KingdomTimelineManager.UpdateTimelineOneDay
    /// saves on the first day of a month in kingdom mode): a NullReferenceException in SaveManager.SaveRoutine at IL 0x06c9,
    /// <c>Game.Instance.Player.CrossSceneState</c> read right after "Finished wait for threaded save".
    /// Read in the IL of 2.1.7b: the save thread's first job (SerializeAndSaveThread's b__0) sets
    /// <c>Player.CrossSceneState = null</c>, writes player.json, and only then puts the party state back, with no finally.
    /// When writing player.json throws (a file the system holds, a collection changed while it is written, ...), or when
    /// another job of the save fails first and the routine stops waiting, the party state is still null when SaveRoutine
    /// turns the state back on, and the game treats that as a broken load and goes to the main menu.
    /// The guard: the copy remembers the player and its party state when the save turns the player off (Player.TurnOff,
    /// called only by SaveRoutine), and when the save turns it back on (Player.TurnOn) puts the remembered party state back
    /// if the same player has none. The save that failed stays failed (the game logs it); the game goes on instead of
    /// dropping to the menu. Errors the game reports while the save runs are kept and named in the mod's log, since the
    /// game writes them only to its own GameLogFull.txt, which every copy on one PC shares.
    /// </summary>
    public static class Savekeep
    {
        /// <summary>How many stack lines of the save's error the log line keeps.</summary>
        public const int StackLines = 4;

        /// <summary>
        /// True when the remembered party state goes back: the switch is on, a save was being watched, the player turned
        /// back on is the one that was turned off, it has no party state now, and there is one to put back.
        /// </summary>
        public static bool ShouldRestore(bool switchOn, bool watching, bool samePlayer, bool partyGone, bool haveRemembered)
        {
#if COOP_MUT
            if (Mut.On("savekeep_restore_any_player")) return switchOn && watching && partyGone && haveRemembered;
#endif
            return switchOn && watching && samePlayer && partyGone && haveRemembered;
        }

        /// <summary>One line for an error: type, message and the first <see cref="StackLines"/> frames ("at" dropped).</summary>
        public static string ErrorSummary(string type, string message, string stack)
        {
            string head = (string.IsNullOrEmpty(type) ? "an error" : type) + (string.IsNullOrEmpty(message) ? "" : ": " + OneLine(message));
            if (string.IsNullOrEmpty(stack)) return head;
            List<string> frames = stack.Replace("\r", "").Split('\n')
                .Select(l => l.Trim()).Where(l => l.Length > 0)
                .Select(l => l.StartsWith("at ", StringComparison.Ordinal) ? l.Substring(3) : l)
                .Select(l => { int at = l.IndexOf(" in ", StringComparison.Ordinal); return at > 0 ? l.Substring(0, at) : l; })
                .Take(StackLines).ToList();
            return frames.Count == 0 ? head : head + " (at " + string.Join(" < ", frames.ToArray()) + ")";
        }

        static string OneLine(string s) { return s.Replace("\r", " ").Replace("\n", " ").Trim(); }

        /// <summary>The log line when the party state was put back.</summary>
        public static string RestoredLine(string error, int times)
        {
            return "Co-op: the game's save lost the party's state (its save thread stopped before putting it back); put back, so the game goes on instead of dropping to the main menu; this save failed and the game's last good save stands (" + times + " time(s) this session)"
                + (error == null ? "; the game reported no error to say why" : "; the save's first error: " + error);
        }

        /// <summary>
        /// One copy's watch over the game's saves (the game part holds one). Game types are passed as objects. TurnedOff and
        /// TurnedOn run on the game's main thread; Reported can run on the save thread.
        /// </summary>
        public sealed class Guard
        {
            object _player, _party;
            volatile bool _watching;
            Exception _error;
            /// <summary>How many times this session the party state was put back.</summary>
            public int Restored { get; private set; }
            /// <summary>Saves seen (turned off and on again).</summary>
            public int Saves { get; private set; }
            /// <summary>The last line said, or "" (for the bot and the report).</summary>
            public string Last = "";
            public bool Watching { get { return _watching; } }

            /// <summary>The save turned the player off: remember it and its party state, forget older errors.</summary>
            public void TurnedOff(object player, object party)
            {
                _player = player; _party = party; Interlocked.Exchange(ref _error, null); _watching = true;
            }

            /// <summary>The game reported an error (any thread). Kept only while a save runs; the first one counts.</summary>
            public void Reported(Exception ex)
            {
                if (!_watching || ex == null) return;
                Interlocked.CompareExchange(ref _error, ex, null);
            }

            /// <summary>
            /// The save (or a load) turns a player back on. Returns the party state to put back (null: leave it), and the
            /// line to log (null: nothing to say). Ends the watch.
            /// </summary>
            public object TurnedOn(object player, bool partyGone, bool switchOn, out string line)
            {
                line = null;
                bool watching = _watching;
                _watching = false;
                object was = _player, party = _party;
                Exception ex = Interlocked.Exchange(ref _error, null);
                _player = null; _party = null;
                if (!watching) return null;
                bool same = player != null && ReferenceEquals(player, was);
                if (same) Saves++;
                string error = ex == null ? null : ErrorSummary(ex.GetType().FullName, ex.Message, ex.StackTrace)
                    + (ex.InnerException == null ? "" : "; inner: " + ErrorSummary(ex.InnerException.GetType().FullName, ex.InnerException.Message, ex.InnerException.StackTrace));
                if (ShouldRestore(switchOn, watching, same, partyGone, party != null))
                {
                    Restored++;
                    line = RestoredLine(error, Restored);
                    Last = line;
                    return party;
                }
                if (same && error != null) { line = FailedLine(error); Last = line; }
                return null;
            }
        }

        /// <summary>The log line when the save reported an error but the party state was there.</summary>
        public static string FailedLine(string error)
        {
            return "Co-op: the game's save reported an error while it ran: " + error;
        }
    }
}
