using System.Collections.Generic;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The conversation speaker hooks (src/Game/GameBridge.Dlgactor.cs) belong to the switch "dlgactor" (see OwnerPart).</summary>
        static readonly OwnerPart DlgactorOwners = new OwnerPart(FeatureSwitches.DialogActor, "src/Dlgactor.cs")
            .Patches("DlgactorSelectPrefix", "DlgactorSelectPostfix");
    }

    /// <summary>
    /// Conversation answers whose speaker is a random party member (switch "dlgactor"), free of game types. Risk
    /// docs/risks/walkthrough-middle.md item 7 and its addendum: refuse the raven's demand and "a random party member blurts
    /// out a name", and that character later fights one-on-one.
    /// Checked in the 2.1.7b IL (none of it has run in the game): DialogController.SelectAnswer(answer, manualUnitSelection)
    /// calls answer.CharacterSelection.SelectUnit(answer, manualUnitSelection, true), sets ActingUnit to the result, then
    /// runs answer.OnSelect and picks the next cue. CharacterSelection.Type is Clear 0, Keep 1, Random 2, Player 3, Manual 4,
    /// Companion 5; for Random, SelectUnit returns ControllableCharacters[UnityEngine.Random.Range(0, count)] and ignores the
    /// manual unit. So the unit the mod already sends with an answer ("unit", the manual pick) does not reach a Random
    /// answer: each copy drew its own speaker, and the answer's actions and the next cues ran for that speaker.
    /// With the switch on, the host sends the unit its game drew in its "dialog.answered" marker (field
    /// <see cref="Field"/>), and a joined copy playing that answer returns the host's unit from SelectUnit instead of
    /// drawing. When the host's unit is not there (an older host, the marker late, the unit not one this copy could pick)
    /// the joined copy draws its own and says so once. Picks made by the evaluator RandomPartyUnit inside an answer's
    /// actions are the "scriptrolls" switch's (src/Scriptroll.cs). Random cue picks (CueSelection Strategy Random) are not
    /// covered here.
    /// </summary>
    public static class Dlgactor
    {
        /// <summary>The field of "dialog.answered" that carries the host's unit id of the drawn speaker.</summary>
        public const string Field = "acting";
        /// <summary>CharacterSelection.Type.Random in 2.1.7b.</summary>
        public const int RandomType = 2;

        public static bool IsRandom(int selectionType) { return selectionType == RandomType; }

        /// <summary>Host: whether the unit its SelectUnit returned is the one to send (a Random speaker, inside an answer being run).</summary>
        public static bool HostRecords(bool host, bool insideAnswer, int selectionType, bool switchOn)
        {
            return host && insideAnswer && switchOn && IsRandom(selectionType);
        }

        /// <summary>
        /// Host: the unit to keep when SelectUnit draws again during the same answer (review L 681): the first draw is
        /// the one the answer's speaker came from; a later call (a condition or cue that selects again) does not replace it.
        /// </summary>
        public static string KeepDrawn(string drawnSoFar, string drawnNow) { return drawnSoFar ?? drawnNow; }

        /// <summary>Host: the fields to add to its "dialog.answered" marker (none when nothing was drawn).</summary>
        public static void AddTo(Dictionary<string, string> marker, string drawnHostId)
        {
            if (marker != null && !string.IsNullOrEmpty(drawnHostId)) marker[Field] = drawnHostId;
        }

        /// <summary>
        /// Joined copy: what to do in SelectUnit. "host": return the host's unit; "own": draw this copy's own (and say so);
        /// "game": not this feature's case (let the game's method run without a word).
        /// </summary>
        public static string ClientDecides(bool joinedAndHostDecides, bool playingHostAnswer, int selectionType, bool switchOn, string hostId, bool hostUnitIsCandidate)
        {
            if (!joinedAndHostDecides || !playingHostAnswer || !IsRandom(selectionType) || !switchOn) return "game";
            if (string.IsNullOrEmpty(hostId)) return "own";
            return hostUnitIsCandidate ? "host" : "own";
        }

        /// <summary>The line a joined copy logs once per answer when it draws its own speaker.</summary>
        public static string OwnLine(string answerName, string hostId, bool candidate)
        {
            string what = string.IsNullOrEmpty(hostId) ? "the host's speaker did not come with its answer" : (candidate ? "" : "the host's speaker (" + hostId + ") is not a character this copy could pick");
            return "Co-op: conversation speaker: answer '" + (answerName ?? "?") + "' picks a random party member; " + what + "; this copy picked its own (the answer's actions may differ; the state check will compare)";
        }

        /// <summary>The bot's answer (word "dlgactor"): counters of this copy. Fails on a joined copy that drew its own.</summary>
        public static string Report(bool host, int recorded, int taken, int own, string last)
        {
            string body = (host ? "host: " + recorded + " random speaker(s) sent" : "joined: " + taken + " from the host, " + own + " drawn here") + "; last " + (string.IsNullOrEmpty(last) ? "none" : last);
            return (!host && own > 0 ? "fail: " : "ok: ") + body;
        }
    }
}
