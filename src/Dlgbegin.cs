using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Switch "scenetalk" (client): did the host's conversation really begin here? Free of game types.
    /// A joined copy plays the host's "dialog.start" by calling DialogController.StartDialog*, which only schedules the
    /// conversation; StartScheduledDialogImmediately runs before the next game tick and may refuse it without a word to
    /// the caller (2.1.7b IL: "Trying to start dialog twice" while the Dialog mode is still active, the first speaker
    /// busy in a cutscene that forbids dialogs, no first cue; or a mode change in the same frame that clears it).
    /// Seen on the PC (verify round 1, q930005 guard-detect, 2026-12-10): the client's welcome cutscene was let go by
    /// scenetalk 29 ms before the host's Dialogue_IrovettiGuards start was played; the client logged "starting it here",
    /// then stayed in mode Default with no conversation for the rest of the scenario while the host sat in Dialog (no
    /// state check could run, the scenario's expect-instep failed). The same start played 67 s later began at once.
    /// Before, nothing looked again: DialogsMirrored counted it and the conversation was simply missing here.
    /// The rule: after playing a start, look again <see cref="ConfirmSeconds"/> later. Open here: done. Not open and the
    /// host's conversation is still open there: play the start again, up to <see cref="MaxTries"/> times in all; then give
    /// up (out of step: the state check fetches the host's save when the story differs). The host's end, or its next
    /// start, stops the watch. Each joined copy keeps its own watch from the host's messages, so it holds for every
    /// joined player of a table of up to four. Not run in the game when written.
    /// </summary>
    public sealed class DialogBeginCheck
    {
        /// <summary>How long after playing a start this copy looks whether it began.</summary>
        public const double ConfirmSeconds = 1.5;
        /// <summary>Starts played for one host start, the first included.</summary>
        public const int MaxTries = 3;

        public enum Verdict { None, Began, Again, GiveUp }

        string _guid = "", _name = "";
        double _playedAt;
        int _tries;

        public int Began, Replayed, GaveUp;
        public string LastSaid = "";

        /// <summary>The conversation being watched (guid), "" when none.</summary>
        public string Watching { get { return _guid; } }
        public int Tries { get { return _tries; } }

        /// <summary>This copy has just played the host's start for this conversation (a first play or a replay).</summary>
        public void Played(string guid, string name, double now)
        {
            if (string.IsNullOrEmpty(guid)) return;
            if (guid != _guid) { _guid = guid; _name = name ?? ""; _tries = 0; }
            _tries++;
            _playedAt = now;
        }

        /// <summary>The host's "dialog.end" or a later "dialog.start", as it arrives: the watched start is no longer wanted.</summary>
        public void HostMovedOn(string startedGuid)
        {
            if (_guid == "") return;
            if (!string.IsNullOrEmpty(startedGuid) && startedGuid == _guid) return;   // the same conversation again: keep the watch
            Clear();
        }

        /// <summary>Every frame on a joined copy in game. <paramref name="openHere"/>: the conversation open here ("" when none).</summary>
        public Verdict Tick(string openHere, double now)
        {
            if (_guid == "") return Verdict.None;
            if (openHere == _guid)
            {
                if (_tries > 1) LastSaid = "Co-op: the host's conversation '" + _name + "' began here on try " + _tries;
                else LastSaid = "";
                Began++;
                Clear();
                return Verdict.Began;
            }
            if (!string.IsNullOrEmpty(openHere)) return Verdict.None;   // another conversation is open here: DialogTick ends it first
            if (now - _playedAt < ConfirmSeconds) return Verdict.None;
            if (_tries < MaxTries)
            {
                Replayed++;
                LastSaid = "Co-op: the host's conversation '" + _name + "' did not begin here " + ConfirmSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                           + " s after its start was played (try " + _tries + " of " + MaxTries + "); playing the start again";
                return Verdict.Again;
            }
            GaveUp++;
            LastSaid = "the host's conversation '" + _name + "' did not begin here after " + _tries + " tries";
            Clear();
            return Verdict.GiveUp;
        }

        void Clear() { _guid = ""; _name = ""; _tries = 0; }

        /// <summary>Bot "dialog-state" tail: how many host starts needed another try or were given up.</summary>
        public string Summary() { return "starts replayed " + Replayed + ", given up " + GaveUp; }
    }
}
