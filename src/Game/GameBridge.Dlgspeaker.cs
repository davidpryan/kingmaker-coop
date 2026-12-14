using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "dlgspeaker" part (docs/design/N-PLAYER.md section 5.1, the owner's decision D1 on
    // 2026-12-08). Game-facing code lives in src/Game/ and src/Main.cs; the rule is game-free in src/Dlgspeaker.cs.
    //
    // The player who started a conversation picks the answers; the others suggest. The host decides who that is when
    // the conversation begins (AfterDialogBegan): the controller of DialogController.Initiator when it is a party member
    // (a joined player's "talk" order is run by the host's copy of that player's character, GameBridge.cs
    // CommandKind.InteractUnit, so the initiator is theirs), else the host. Every click on an answer already reaches
    // the host (a joined copy's as dialog.ask, the host's own through the OnDialogAnswer hook): one that is not the
    // speaker's and is a real answer (not continue/exit) is not run; the host sends dialog.suggested to everyone, and
    // each copy shows "X suggests 'answer'" on screen. [IL, 2.1.7b] DialogController.SelectAnswer is called only from
    // the dialogue UI (AnswerVM, DialogueSystemButton, TempOptionUI, DialogSystemButtonVM), the book-event character
    // pick (BookEventChooseCharacter, BookEventChooseCharacterVM, CharacterSelectorVM) and HeadlessDialog.RunDialog
    // (the kingdom's AI); the rule acts only while the conversation it announced is open, so HeadlessDialog is not
    // touched. "Away" is Standin.Away: the Esc menu, a window, the kingdom screens; not the game in the background
    // (test copies on one machine are always there). Not marked in the answer list itself: the suggestion is a screen line and a mod window line.
    // Nothing of this part has run in the game.
    public partial class GameBridge
    {
        readonly DialogSpeaker _dlgspeaker = new DialogSpeaker();
        readonly DialogSpeakerView _dlgspeakerView = new DialogSpeakerView();
        bool _dlgspeakerRunning;   // host: an answer the rule allowed is being run (dialog.ask): the hook lets it through

        bool DlgspeakerOn { get { return FeatureSwitches.On(FeatureSwitches.DlgSpeaker) && Session != null && Session.Mode != SessionMode.Offline; } }

        /// <summary>Host, from AfterDialogBegan: who answers in the conversation that has just begun; tells everyone.</summary>
        void DlgspeakerBegin(Kingmaker.Controllers.Dialog.DialogController d)
        {
            if (!DlgspeakerOn || Session.Mode != SessionMode.Host || d == null || d.Dialog == null) return;
            int controller = -1;
            if (d.Initiator != null)
            {
                string id = HostId(d.Initiator);
                if (Session.Party.Any(s => s.UnitId == id)) controller = Session.OwnerOf(id);
            }
            if (controller >= 0 && !DlgspeakerPresent(controller)) controller = -1;   // loading, elsewhere or in the menu: the host answers
            int speaker = _dlgspeaker.Begin(d.Dialog.AssetGuid, controller, Session.HostId, Time.realtimeSinceStartup, DlgspeakerPresent);
            DlgspeakerTell(speaker);
        }

        /// <summary>again: the same speaker told once more for a player who arrived (n-edge B7); copies that knew it show nothing.</summary>
        void DlgspeakerTell(int speaker, bool again = false)
        {
            string name = Session.PlayerName(speaker);
            Log("Conversation: " + name + " picks the answers (" + _dlgspeaker.LastWhy + ")" + (again ? ", told again for a player who arrived" : ""));
            var v = DialogSpeaker.SpeakerMessage(speaker, name, _dlgspeaker.LastWhy, _dlgspeaker.Dialog);
            if (again) v["again"] = "1";
            Session.SendGame("dialog.speaker", v);
            if (_dlgspeakerView.OnSpeaker(v) || (!again && _dlgspeaker.LastWhy != DialogSpeaker.WhyStarted))
                FeedbackShow(DialogSpeaker.SpeakerLine(speaker, name, _dlgspeaker.LastWhy, Session.LocalId), ScreenLines.Notice, "dlgspeaker");
        }

        /// <summary>From OnDialogStop (every copy; dialog: the conversation closing here) and when the rule is off.</summary>
        void DlgspeakerEnd(string dialog)
        {
            if (_dlgspeaker.Open)
            {
                string ended = _dlgspeaker.Dialog;
                _dlgspeaker.End(Time.realtimeSinceStartup);
                // fourth review pass: say the conversation is over, so a copy without it open (told again on arrival) forgets the speaker
                if (Session != null && Session.Mode == SessionMode.Host) Session.SendGame("dialog.speaker", DialogSpeakerView.EndMessage(ended));
            }
            if (Session != null && Session.Mode == SessionMode.Client) _dlgspeakerView.Closed(dialog);
            else _dlgspeakerView.End();
        }

        /// <summary>The mod window's filter for the hand-on buttons (Handpick): on the host, whether the player could take the conversation now; a joined copy does not know, so everyone counts.</summary>
        public bool DlgspeakerCanTake(int player) { return Session == null || Session.Mode != SessionMode.Host || DlgspeakerPresent(player); }

        /// <summary>
        /// Host: can this player answer now? The host always; a joined player who is connected, not loading, in the
        /// host's area and not in the Esc menu or the kingdom screens (Standin.Away).
        /// </summary>
        bool DlgspeakerPresent(int player)
        {
            if (player == Session.HostId) return true;
            if (!Session.Players.Any(p => p.Id == player)) return false;
            if (Standin.Away(Session.PlayerActivity(player))) return false;
            if (PhaseRules.IsPlayerBusyLoading(Session.PlayerPhase(player))) return false;
            return Session.PlayerInHostArea(player);
        }

        /// <summary>
        /// Host, from OnDialogAnswer for its own click: false when the click is the host's suggestion (the speaker is
        /// someone else) and must not run. An answer run for a joined speaker's dialog.ask passes. Every answer that
        /// passes here runs at its line: that line's suggestions are spent (D8).
        /// </summary>
        bool DlgspeakerHostMayRun(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer answer, Dictionary<string, string> v)
        {
            if (!DlgspeakerHostDecides(answer, v)) return false;
            if (_dlgspeaker.Open && Dialogs.Dialog != null && Dialogs.Dialog.AssetGuid == _dlgspeaker.Dialog) { _dlgspeaker.Answered(Value(v, "cue")); _dlgspeakerView.Answered(Value(v, "cue")); }
            return true;
        }

        bool DlgspeakerHostDecides(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer answer, Dictionary<string, string> v)
        {
            if (_dlgspeakerRunning || !DlgspeakerOn || Session.Mode != SessionMode.Host || !_dlgspeaker.Open) return true;
            bool system = IsSystemAnswer(answer);   // D11: an answer not of the conversation on screen (HeadlessDialog's) runs
            if (!DialogScope.Judged(Dialogs.Dialog != null ? Dialogs.Dialog.AssetGuid : "", _dlgspeaker.Dialog, system, !system && Dialogs.Answers.Contains(answer))) return true;
            if (_dlgspeaker.Ask(Session.HostId, system) == DialogSpeaker.Verdict.Run) return true;
            DlgspeakerSuggest(Session.HostId, answer, v);
            return false;
        }

        /// <summary>
        /// Host: true when this player's real answers in the open conversation are only suggestions (the rule is on and
        /// another player picks). Used by "dlgcross" to drop a suggestion that crossed the speaker's pick quietly (D9).
        /// </summary>
        bool DlgspeakerIsSuggester(int player)
        {
            if (!DlgspeakerOn || Session.Mode != SessionMode.Host || !_dlgspeaker.Open) return false;
            if (Dialogs.Dialog == null || Dialogs.Dialog.AssetGuid != _dlgspeaker.Dialog) return false;
            return player != _dlgspeaker.Speaker;
        }

        /// <summary>
        /// Host, from the dialog.ask handler after the answer was found offered at the current line: true when it was a
        /// suggestion (shown, not run). Otherwise the caller runs it inside DlgspeakerRun.
        /// </summary>
        bool DlgspeakerAskIsSuggestion(int fromPlayer, Kingmaker.DialogSystem.Blueprints.BlueprintAnswer answer, Dictionary<string, string> v)
        {
            if (!DlgspeakerOn || !_dlgspeaker.Open || Dialogs.Dialog == null || Dialogs.Dialog.AssetGuid != _dlgspeaker.Dialog) return false;
            if (_dlgspeaker.Ask(fromPlayer, IsSystemAnswer(answer)) == DialogSpeaker.Verdict.Run) return false;
            DlgspeakerSuggest(fromPlayer, answer, v);
            return true;
        }

        /// <summary>Host: run an answer the rule allowed (its own hook must not take it for the host's suggestion).</summary>
        void DlgspeakerRun(Action run)
        {
            _dlgspeakerRunning = true;
            try { run(); }
            finally { _dlgspeakerRunning = false; }
        }

        void DlgspeakerSuggest(int by, Kingmaker.DialogSystem.Blueprints.BlueprintAnswer answer, Dictionary<string, string> v)
        {
            string cue = Value(v, "cue"), text = DlgspeakerAnswerText(answer), unit = Value(v, "unit");
            var noted = _dlgspeaker.Note(by, cue, answer.AssetGuid, unit);   // D13: by answer and character
            if (noted == DialogSpeaker.NoteResult.Repeat) { Log("Conversation: " + Session.PlayerName(by) + " suggested '" + answer.name + "' again; not shown again"); return; }
            if (noted == DialogSpeaker.NoteResult.Full) { Log("Conversation: " + Session.PlayerName(by) + "'s suggestion '" + answer.name + "' not shown: " + DialogSpeaker.MaxSuggestions + " players already suggested at this line"); return; }   // D14
            string name = Session.PlayerName(by), unitName = "";
            if (unit != "") { var u = FindUnit(unit); if (u != null) unitName = u.CharacterName; }   // a book event's character pick
            Log("Conversation: " + name + " suggests '" + answer.name + "' (" + text + ")" + (unitName != "" ? " with " + unitName : "") + "; " + Session.PlayerName(_dlgspeaker.Speaker) + " picks the answers");
            Session.SendGame("dialog.suggested", DialogSpeaker.SuggestMessage(by, name, answer.AssetGuid, text, cue, unit, unitName));
            string line = DialogSpeaker.SuggestLine(name, text, by == Session.LocalId, unitName);
            _dlgspeakerView.OnSuggested(line, cue);
            FeedbackShow(line, ScreenLines.Notice, "dlgspeaker-suggest");
        }

        /// <summary>The answer's text as the player reads it (its localized text, cut short), else its blueprint name.</summary>
        static string DlgspeakerAnswerText(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer answer)
        {
            string text = "";
            try { text = answer.DisplayText ?? ""; } catch (Exception) { }
            text = text.Replace('\n', ' ').Trim();
            if (text.Length > 60) text = text.Substring(0, 57) + "...";
            return text != "" ? text : answer.name;
        }

        /// <summary>
        /// dialog.speaker, dialog.suggested (client) and dialog.hand (host). True when the topic was one of them.
        /// dialog.answer is only looked at (a joined copy's suggestion line for that line goes) and returns false.
        /// </summary>
        /// <summary>A dialog step kind of this file only: the host's "conversation over", queued (sync review O1).</summary>
        const string SpeakerEndStep = "dialog.speakerend";

        /// <summary>Client: applies the queued "conversation over" of steps that are being dropped (a load, a guard pause),
        /// so the view does not keep a speaker of a conversation that is over.</summary>
        void DlgspeakerEndsBeforeClear()
        {
            foreach (DialogStep st in _dialogSteps) if (st.Kind == SpeakerEndStep) _dlgspeakerView.OnSpeaker(st.Values);
        }

        bool DlgspeakerEndStepKind(DialogStep step) { return step.Kind == SpeakerEndStep; }

        /// <summary>Client, from DialogTick: the queued "conversation over" at the head of the steps. True when it was one.</summary>
        bool DlgspeakerEndStep(DialogStep step)
        {
            if (step.Kind != SpeakerEndStep) return false;
            _dialogSteps.RemoveAt(0);
            if (_dlgspeakerView.OnSpeaker(step.Values)) Log("Conversation over on the host; no speaker any more");
            return true;
        }

        bool DlgspeakerMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic == "dialog.speaker")   // DialogSpeaker.SpeakerTopic
            {
                if (Session.Mode != SessionMode.Client) return true;
                if (DialogSpeakerView.IsEnd(v))
                {
                    // sync review O1: in order behind the steps still to play (an answer that raises a story box)
                    if (DialogSpeakerView.EndWaitsForSteps(_dialogSteps.Count)) { _dialogSteps.Add(new DialogStep { Kind = SpeakerEndStep, Values = v, Due = 0f }); return true; }
                    if (_dlgspeakerView.OnSpeaker(v)) Log("Conversation over on the host; no speaker any more");
                    return true;
                }
                bool changed = _dlgspeakerView.OnSpeaker(v);
                Log("Conversation: " + _dlgspeakerView.SpeakerName + " picks the answers (" + _dlgspeakerView.Why + ")");
                if (changed || (_dlgspeakerView.Why != DialogSpeaker.WhyStarted && Value(v, "again") != "1"))
                    FeedbackShow(DialogSpeaker.SpeakerLine(_dlgspeakerView.Speaker, _dlgspeakerView.SpeakerName, _dlgspeakerView.Why, Session.LocalId), ScreenLines.Notice, "dlgspeaker");
                return true;
            }
            if (topic == "dialog.suggested")   // DialogSpeaker.SuggestTopic
            {
                if (Session.Mode != SessionMode.Client) return true;
                int by = DialogSpeaker.Id(v, "by");
                string line = DialogSpeaker.SuggestLine(Value(v, "n"), Value(v, "text"), by == Session.LocalId, Value(v, "un"));
                _dlgspeakerView.OnSuggested(line, Value(v, "cue"));
                Log(line);
                FeedbackShow(line, ScreenLines.Notice, "dlgspeaker-suggest");
                return true;
            }
            if (topic == "dialog.answer")   // not ours: only noted on arrival, then played as a step
            {
                if (Session.Mode == SessionMode.Client) _dlgspeakerView.Answered(Value(v, "cue"));   // D8: that line's suggestion is spent
                return false;
            }
            if (topic == "dialog.hand")   // DialogSpeaker.HandTopic
            {
                if (Session.Mode == SessionMode.Host) DlgspeakerHand(fromPlayer, DialogSpeaker.Id(v, "to"));
                return true;
            }
            return false;
        }

        /// <summary>Host: hand the conversation from player "from" to player "to". Refuses a joined player in plain words.</summary>
        string DlgspeakerHand(int from, int to)
        {
            string why = _dlgspeaker.HandTo(from, to, DlgspeakerPresent(to), Session.HostId);
            if (why != null)
            {
                Log("Conversation: " + Session.PlayerName(from) + " could not hand it to " + Session.PlayerName(to) + ": " + why);
                if (from != Session.HostId) Session.Refuse(from, "conversation not handed on: " + why);
                return why;
            }
            DlgspeakerTell(_dlgspeaker.Speaker);
            return null;
        }

        /// <summary>
        /// Host, every frame: a speaker away or gone for 10 s hands the conversation to the first present player, host
        /// first (D7), and gets it back when present again before an answer was picked (n-edge D4); a player who arrived
        /// during it is told who answers once present (n-edge B7: with "seats" a reconnecting speaker keeps its id).
        /// </summary>
        void DlgspeakerTick()
        {
            if (Session == null || Session.Mode != SessionMode.Host) return;
            if (Session.Arrivals != _dlgspeaker.ArrivalsSeen) _dlgspeaker.Arrived(Session.Arrivals, Session.Players.Select(p => p.Id).ToList());   // Players: newest last
            if (!_dlgspeaker.Open) return;
            if (!DlgspeakerOn || Dialogs.Dialog == null) { DlgspeakerEnd(""); return; }
            int s = _dlgspeaker.Speaker;
            bool connected = s == Session.HostId || Session.Players.Any(p => p.Id == s);
            bool away = connected && !DlgspeakerCanAnswer(s);   // the menu, loading, another area; not the game in the background
            if (_dlgspeaker.Tick(Time.realtimeSinceStartup, connected, away, Session.HostId, DlgspeakerCanAnswer, Session.Players.Select(p => p.Id))) DlgspeakerTell(_dlgspeaker.Speaker);
            else if (_dlgspeaker.TakenFrom >= 0 && _dlgspeaker.GiveBack(DlgspeakerCanAnswer(_dlgspeaker.TakenFrom))) DlgspeakerTell(_dlgspeaker.Speaker);
            if (_dlgspeaker.RetellDue(DlgspeakerPresent)) DlgspeakerTell(_dlgspeaker.Speaker, true);
        }

        /// <summary>Host: DlgspeakerPresent, and for the host itself not in the Esc menu or the kingdom screens (D7).</summary>
        bool DlgspeakerCanAnswer(int player)
        {
            return DlgspeakerPresent(player) && (player != Session.HostId || !Standin.Away(Session.LocalActivity));
        }

        // ------------------------------------------------------------ mod window and bot

        /// <summary>The mod window's line about the open conversation ("" none).</summary>
        public string DlgspeakerWindowLine()
        {
            if (Session == null || !DlgspeakerOn) return "";
            return _dlgspeakerView.WindowLine(Session.LocalId);
        }

        /// <summary>The player who answers now as this copy knows it (-1 none).</summary>
        public int DlgspeakerNow { get { return Session != null && Session.Mode == SessionMode.Host ? _dlgspeaker.Speaker : _dlgspeakerView.Speaker; } }

        /// <summary>Mod window and bot: hand the open conversation to player "to". Null when done or sent.</summary>
        public string DlgspeakerHandTo(int to)
        {
            if (Session == null || !DlgspeakerOn) return "the switch dlgspeaker is off";
            if (Session.Mode == SessionMode.Host) return DlgspeakerHand(Session.HostId, to);
            if (_dlgspeakerView.Speaker < 0) return "no conversation is open";
            Session.SendGame("dialog.hand", new Dictionary<string, string> { { "to", to.ToString(System.Globalization.CultureInfo.InvariantCulture) } });
            return null;
        }

        /// <summary>
        /// Bot: "dlgspeaker" reports who answers and the counts; "dlgspeaker hand host|id|name" hands the conversation on
        /// (the speaker or the host); "dlgspeaker expect me|other|none" passes when this copy answers / another / nobody;
        /// "dlgspeaker suggested n" passes when at least n suggestions were made (host) or heard (joined copy).
        /// </summary>
        string BotDlgspeaker(string[] w)
        {
            int now = DlgspeakerNow;
            string who = now < 0 ? "none" : now == Session.LocalId ? "me" : "other";
            string report = "speaker " + (now < 0 ? "none" : Session.PlayerName(now) + " (" + who + ")")
                + (Session.Mode == SessionMode.Host ? "; " + _dlgspeaker.Summary() : "; suggestions heard " + _dlgspeakerView.SuggestionsHeard + (_dlgspeakerView.LastSuggestion != "" ? ", last: " + _dlgspeakerView.LastSuggestion : ""));
            if (w.Length > 2 && w[1] == "hand")
            {
                int to = BotSwitches.FindPlayer(Session, string.Join(" ", w, 2, w.Length - 2));
                if (to == -2) return "fail: no player like '" + string.Join(" ", w, 2, w.Length - 2) + "'";
                if (to < 0) to = Session.HostId;
                string why = DlgspeakerHandTo(to);
                if (why == "no conversation is open") return "skip: no conversation is open to hand on; " + report;   // a scenario's open-or-note/if-open path
                return why == null ? "ok: handed (or asked the host to hand) the conversation to " + Session.PlayerName(to) + "; " + report : "fail: " + why + "; " + report;
            }
            if (w.Length > 2 && w[1] == "expect") return (w[2] == who ? "ok: " : "fail: expected " + w[2] + "; ") + report;
            if (w.Length > 2 && w[1] == "suggested")
            {
                int heard = Session.Mode == SessionMode.Host ? _dlgspeaker.Suggestions : _dlgspeakerView.SuggestionsHeard, want;
                int.TryParse(w[2], out want);
                return (heard >= want ? "ok: " : "fail: fewer than " + want + " suggestions; ") + report;
            }
            return "ok: " + report;
        }
    }
}
