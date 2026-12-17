using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// The test bot's "answer &lt;pick&gt; until-quiet": walks a cutscene that opens several conversations one after another
    /// (a new game's opening) by the game's own answers, and is met only once the game can be saved and has stayed so.
    ///
    /// PC fixtures job 2026-12-17-fixtures-r18 (q992b99881001, build-prologue-start step 22): after a new game from
    /// JamandisMansionThroneroom_StartGame_Preset, "fixture-save prologue-start" failed 15 times on "game mode Dialog ...
    /// cutscene mode True, dialog mode True". The area's StartGame_cutscene (blueprint dump bpdump-out2) holds the controls
    /// (CommandLockControls, Continuous: Game.SetCutsceneLock(true) until the command stops [IL 2.1.7b]) and opens
    /// Dialogue_FirstDialog_startPrologue, then, gates later, Dialogue_JamandisDialog_Start and Dialogue_LinziDialog_Start
    /// (CommandStartDialog), with moves and delays between. "fixture-dialog-close" stops one conversation; the cutscene goes
    /// on and opens the next, and "answer ... until-closed" is met in the first gap between two of them.
    ///
    /// So, per try: a conversation open -> answer it (the caller picks, as "answer fresh") and say "fail: not yet"; none open
    /// and the game not quiet (a cutscene between its conversations, a load) -> "fail: not yet" with why; none open and quiet
    /// -> met only after <see cref="Hold"/> seconds of quiet in a row, so a try made before the opening cutscene starts (or in
    /// a quiet frame between two of its commands) is not taken as its end. Game-free; game part in src/Game/GameBridge.cs
    /// ("answer"). Use with "retry N".
    /// </summary>
    public sealed class Untilquiet
    {
        /// <summary>The last word of the step that asks for this.</summary>
        public const string Word = "until-quiet";

        /// <summary>Seconds of quiet in a row (no conversation, the game's save allowed) before the step is met.</summary>
        public const double Hold = 10;

        public enum Act { Answer, Wait, Done }

        double _quietSince = -1;
        int _answers;
        readonly List<string> _dialogs = new List<string>();

        /// <summary>True when the step's last word is <see cref="Word"/>.</summary>
        public static bool Asked(string[] w) { return w != null && w.Length > 1 && w[w.Length - 1] == Word; }

        /// <summary>What this try does: answer the open conversation, wait, or report the step met.</summary>
        public Act Next(bool dialogOpen, bool quiet, double now)
        {
            if (dialogOpen || !quiet) { _quietSince = -1; return dialogOpen ? Act.Answer : Act.Wait; }
            if (_quietSince < 0 || now < _quietSince) _quietSince = now;
            return now - _quietSince >= Hold ? Act.Done : Act.Wait;
        }

        /// <summary>This try answered in <paramref name="dialog"/>; the answer of the try ("fail: not yet", so "retry" goes on).</summary>
        public string Answered(string dialog, string chosen, int offered, bool stillOpen)
        {
            _answers++;
            string d = string.IsNullOrEmpty(dialog) ? "?" : dialog;
            if (!_dialogs.Contains(d)) _dialogs.Add(d);
            return "fail: not yet: chose '" + chosen + "' (" + offered + " offered) in '" + d + "'" + (stillOpen ? "" : "; it has closed") + "; waiting until no conversation or cutscene holds the game";
        }

        /// <summary>The answer of a try with no conversation open: "fail: not yet" while the game is not quiet (with
        /// <paramref name="why"/>) or quiet for less than <see cref="Hold"/> s; "ok" once met, which also starts the count afresh.</summary>
        public string NoneOpen(Act act, string why, double now)
        {
            if (act == Act.Done)
            {
                string got = "ok: the game is quiet (no conversation, no cutscene, saving allowed) for " + Hold.ToString("0", CultureInfo.InvariantCulture) + " s after "
                    + _answers + " answer(s) in " + (_dialogs.Count == 0 ? "no conversation" : string.Join(", ", _dialogs.ToArray()));
                Reset();
                return got;
            }
            if (_quietSince >= 0) return "fail: not yet: quiet for " + (now - _quietSince).ToString("0", CultureInfo.InvariantCulture) + " of " + Hold.ToString("0", CultureInfo.InvariantCulture) + " s (a cutscene may still open a conversation)";
            return "fail: not yet: no conversation is open but the game cannot be saved (" + (why ?? "?") + "); a cutscene between its conversations, or a load";
        }

        /// <summary>Forget the counts (the step was met, or a scenario begins).</summary>
        public void Reset() { _quietSince = -1; _answers = 0; _dialogs.Clear(); }
    }
}
