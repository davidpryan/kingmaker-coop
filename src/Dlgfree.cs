using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Switch "scenetalk" (client): a host conversation that began with "speakers not required" begins the same way here.
    /// Free of game types.
    /// 2.1.7b IL: BlueprintCue.CanShow is false for a cue whose speaker names a unit blueprint (DialogSpeaker.NeedsEntity:
    /// Blueprint != null) when no such unit is found, unless the static DialogController.IgnoreRequiredSpeakers is on
    /// (DialogController.MakeSpeakersNotRequired() sets it, the token's Dispose clears it). The game itself sets it only
    /// for its headless kingdom conversations (HeadlessDialog.RunDialog); the test bot's "dialog-open" sets it on the host
    /// to open a conversation out of its story place (2026-12-11). Before this, only the host had it on: a joined copy
    /// played the host's start without it, found no cue it could show (the speaker does not stand in the area) and ended
    /// the conversation at once, or later at the first cue spoken by a missing unit, while the host went on (PC nightly
    /// 2026-12-14: expect-same cue host 'Cue_0001', client 'none' in ch7-storyteller, ch7-word-battle, ch6-pludok-fate,
    /// dlc2-centaur-check, and host 'Cue_0002' in ch7-prize-choice). Cue choice must follow the host's, so the setting is
    /// mirrored exactly: the host marks its start when the setting is on; a joined copy turns it on before it plays that
    /// start and keeps it on until its conversation has been seen and has ended (the static is read at every cue), or
    /// <see cref="UnseenSeconds"/> passed without the conversation, or a save is loaded. A start without the mark turns it
    /// off. Each joined copy keeps its own state from the host's messages (up to four players). Not run in the game.
    /// </summary>
    public sealed class DialogSpeakerFree
    {
        /// <summary>The key in the host's "dialog.start" message; "1" when its conversation began with speakers not required.</summary>
        public const string Key = "nospk";
        /// <summary>How long a joined copy keeps the setting for a start that never showed a conversation here.</summary>
        public const double UnseenSeconds = 30;

        public enum Act { None, Take, Release }

        bool _held, _seen;
        double _since;

        /// <summary>Starts played here with the setting on, and times it was given back.</summary>
        public int Taken, Released;

        public bool Held { get { return _held; } }

        /// <summary>Host: marks its start message when the game's setting is on as the conversation begins.</summary>
        public static void Mark(Dictionary<string, string> start, bool speakersNotRequiredHere)
        {
            if (start != null && speakersNotRequiredHere) start[Key] = "1";
        }

        /// <summary>Did the host's conversation begin with speakers not required?</summary>
        public static bool Wanted(Dictionary<string, string> start)
        {
            string s;
            return start != null && start.TryGetValue(Key, out s) && s == "1";
        }

        /// <summary>A joined copy is about to play the host's start (a first play or a replay). Take: turn the setting on now.</summary>
        public Act Playing(Dictionary<string, string> start, double now)
        {
            if (!Wanted(start)) return Drop();
            _seen = false;
            _since = now;
            if (_held) return Act.None;
            _held = true;
            Taken++;
            return Act.Take;
        }

        /// <summary>Every frame on a joined copy. <paramref name="openHere"/>: a conversation is open here.</summary>
        public Act Tick(bool openHere, double now)
        {
            if (!_held) return Act.None;
            if (openHere) { _seen = true; return Act.None; }
            if (_seen || now - _since > UnseenSeconds) return Drop();
            return Act.None;
        }

        /// <summary>A save is loaded here, or the session ends: give the setting back.</summary>
        public Act Reset() { return Drop(); }

        Act Drop()
        {
            if (!_held) return Act.None;
            _held = false;
            _seen = false;
            Released++;
            return Act.Release;
        }
    }
}
