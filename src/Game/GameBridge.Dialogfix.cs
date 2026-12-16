using System;
using System.Collections.Generic;
using System.Linq;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.DialogSystem.Blueprints;
using Kingmaker.DialogSystem.State;
using UnityEngine;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: switch "dialogfix" (rule and reasons in src/Dialogfix.cs). Game members used (2.1.7b, read in the
    // cloud from the project's Assembly-CSharp.dll with monodis on 2026-12-15; nothing here has run in the game):
    // Player.Dialog (DialogState): public readonly fields HashSet<BlueprintCueBase> ShownCues, HashSet<BlueprintAnswer>
    // SelectedAnswers, HashSet<BlueprintDialog> ShownDialogs, Dictionary<BlueprintAnswer, CheckResult> AnswerChecks (the
    // fields are readonly, the sets are not: they are changed in place); ResourcesLibrary.TryGetBlueprint<T>(guid).
    // The entries are written exactly as the state check hashes them (GameBridge.Dialoghist.cs), so the host's list and
    // this copy's compare one to one.
    public partial class GameBridge
    {
        readonly Dialogfix _dialogfix = new Dialogfix();
        int _dialogfixChecksSeen = -1;
        object _dialogfixOwner;
        readonly int[] _botMarkReplace = new int[2], _botMarkFix = new int[4];   // test bot: counters at the last "mark"

#if !COOP_STUBS
        static DialogState DialogfixState()
        {
            Game game = Game.Instance;
            return game != null && game.Player != null ? game.Player.Dialog : null;
        }

        /// <summary>A part's entries on this copy, as the state check hashes them.</summary>
        static IEnumerable<string> DialogfixEntries(string part)
        {
            DialogState s = DialogfixState();
            if (s == null) return new string[0];
            switch (part)
            {
                case "cues": return DialoghistGuids(s.ShownCues).ToList();
                case "answers": return DialoghistGuids(s.SelectedAnswers).ToList();
                case "dialogs": return DialoghistGuids(s.ShownDialogs).ToList();
                case "checks": return DialoghistChecks(s.AnswerChecks, false).ToList();
            }
            return new string[0];
        }

        bool DialogfixOn { get { return FeatureSwitches.On(FeatureSwitches.DialogFix) && FeatureSwitches.On(FeatureSwitches.DialogHist); } }

        /// <summary>Joined copy: a conversation is open here, the host's steps are still being played, or this copy is elsewhere.</summary>
        bool DialogfixBusyHere()
        {
            return !InGame || Session == null || Session.AreaMismatch || Dialogs.Dialog != null || _dialogSteps.Count > 0
                   || Game.Instance.CurrentMode == Kingmaker.GameModes.GameModeType.Dialog || Game.Instance.CurrentMode == Kingmaker.GameModes.GameModeType.Cutscene;
        }

        /// <summary>Every frame: a joined copy asks after each new state check that keeps noting a dialog history key.</summary>
        void DialogfixTick(Session session)
        {
            if (session == null || session.Mode != SessionMode.Client || !DialogfixOn) return;
            DialogState s = DialogfixState();
            if (!ReferenceEquals(s, _dialogfixOwner)) { _dialogfixOwner = s; _dialogfix.Reset(); }   // a save was loaded: start again
            if (session.StateChecksDone == _dialogfixChecksSeen) return;
            _dialogfixChecksSeen = session.StateChecksDone;
            Dictionary<string, string> ask = _dialogfix.AfterCheck(session.LastStateNotes, DialogfixBusyHere(), Time.realtimeSinceStartup, session.LocalId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            foreach (string l in _dialogfix.TakeSaid()) Log(l);
            if (ask != null) session.SendGame("dialoghist.ask", ask);   // Dialogfix.AskTopic
        }

        /// <summary>The ask (host) and the answer (joined copy). True when the topic was this part's.</summary>
        bool DialogfixMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "dialoghist.ask" && topic != "dialoghist.list") return false;   // Dialogfix.AskTopic, Dialogfix.ListTopic
            if (Session == null) return true;
            if (topic == "dialoghist.ask")
            {
                if (Session.Mode != SessionMode.Host || !DialogfixOn) return true;   // switch off on the host: the ask times out there
                bool busy = !InGame || Dialogs.Dialog != null;
                Dictionary<string, string> answer = Dialogfix.Answer(v, busy, DialogfixEntries);
                if (!Session.SendGameBulk("dialoghist.list", answer, fromPlayer)) Log("Co-op: the dialog history for " + Session.PlayerName(fromPlayer) + " could not be sent");
                else Log("Co-op: sent the dialog history (" + Value(v, "parts") + ") to " + Session.PlayerName(fromPlayer) + (busy ? ": busy, asked again later" : ""));
                return true;
            }
            if (Session.Mode != SessionMode.Client || !DialogfixOn) return true;
            Dialogfix.Change change = _dialogfix.OnList(v, DialogfixEntries, DialogfixBusyHere());
            if (change != null) DialogfixApply(change);
            foreach (string l in _dialogfix.TakeSaid()) Log(l);
            return true;
        }

        /// <summary>Joined copy: the host's entries this copy lacks are added, the ones the host has not are removed.</summary>
        void DialogfixApply(Dialogfix.Change change)
        {
            DialogState s = DialogfixState();
            if (s == null) return;
            int added = 0, removed = 0, unknown = 0;
            List<string> list;
            if (change.Remove.TryGetValue("cues", out list)) removed += DialogfixRemove(s.ShownCues, list);
            if (change.Remove.TryGetValue("answers", out list)) removed += DialogfixRemove(s.SelectedAnswers, list);
            if (change.Remove.TryGetValue("dialogs", out list)) removed += DialogfixRemove(s.ShownDialogs, list);
            if (change.Remove.TryGetValue("checks", out list) && s.AnswerChecks != null)
            {
                var gone = new HashSet<string>(list, StringComparer.Ordinal);
                var drop = new List<BlueprintAnswer>();   // a loop, not a lambda over the pairs: coretypes (CheckResult is not a core type)
                foreach (KeyValuePair<BlueprintAnswer, CheckResult> kv in s.AnswerChecks)
                    if (kv.Key != null && gone.Contains(kv.Key.AssetGuid + "=" + kv.Value)) drop.Add(kv.Key);
                foreach (BlueprintAnswer a in drop) if (s.AnswerChecks.Remove(a)) removed++;
            }
            if (change.Add.TryGetValue("cues", out list)) DialogfixAdd(s.ShownCues, list, ref added, ref unknown);
            if (change.Add.TryGetValue("answers", out list)) DialogfixAdd(s.SelectedAnswers, list, ref added, ref unknown);
            if (change.Add.TryGetValue("dialogs", out list)) DialogfixAdd(s.ShownDialogs, list, ref added, ref unknown);
            if (change.Add.TryGetValue("checks", out list) && s.AnswerChecks != null)
                foreach (string entry in list)
                {
                    KeyValuePair<string, string> e = Dialogfix.CheckEntry(entry);
                    var answer = ResourcesLibrary.TryGetBlueprint<BlueprintAnswer>(e.Key);
                    CheckResult result;
                    if (answer == null || e.Value == null || !DialogfixParse(e.Value, out result)) { unknown++; continue; }
                    s.AnswerChecks[answer] = result;
                    added++;
                }
            _dialoghist.Forget();   // the next state check hashes the lists again (a count may be unchanged)
            _dialogfix.Applied(change, added, removed, unknown);
        }

        static bool DialogfixParse(string text, out CheckResult result)
        {
            result = default(CheckResult);
            try { result = (CheckResult)Enum.Parse(typeof(CheckResult), text); return true; }
            catch (Exception) { return false; }
        }

        static int DialogfixRemove<T>(HashSet<T> set, List<string> guids) where T : BlueprintScriptableObject
        {
            if (set == null) return 0;
            var gone = new HashSet<string>(guids, StringComparer.Ordinal);
            return set.RemoveWhere(b => b != null && gone.Contains(b.AssetGuid));
        }

        static void DialogfixAdd<T>(HashSet<T> set, List<string> guids, ref int added, ref int unknown) where T : BlueprintScriptableObject
        {
            if (set == null) return;
            foreach (string g in guids)
            {
                T b = g == "?" ? null : ResourcesLibrary.TryGetBlueprint<T>(g);
                if (b == null) { unknown++; continue; }
                if (set.Add(b)) added++;
            }
        }

        /// <summary>
        /// Test bot (switches dialogfix and dlgreplace). "dialogfix-state [mark]": the switch and the counters of this copy's fixing
        /// (asked, fixed, added, removed since the mark; gave up, busy). "dlgreplace-state [mark]": the switch, the replacements the host
        /// sent and the ones played here (since the mark). "dialoghist-drift cues|answers|dialogs [filter]": a joined copy only, takes one entry
        /// (the first by name, containing the filter) out of its own dialog history, so that the next state checks note a
        /// difference and the fix has something to put back; the host's history is never touched. A history without such an
        /// entry answers "skip:". The mod's own sync does not mistake it for a game action: the history is changed by no
        /// live message, only by the dialogfix answer.
        /// </summary>
        string DialogfixBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "dlgreplace-state")
            {
                if (w.Length > 1 && w[1] == "mark") { _botMarkReplace[0] = DlgReplaceSent; _botMarkReplace[1] = DlgReplacePlayed; }
                return "ok: switch " + (FeatureSwitches.On(FeatureSwitches.DlgReplace) ? "on" : "off") + ", sent " + (DlgReplaceSent - _botMarkReplace[0]) + ", played " + (DlgReplacePlayed - _botMarkReplace[1]) + " (since the last mark)";
            }
            if (w[0] == "dialogfix-state")
            {
                if (w.Length > 1 && w[1] == "mark") { _botMarkFix[0] = _dialogfix.Asked; _botMarkFix[1] = _dialogfix.Fixed; _botMarkFix[2] = _dialogfix.Added; _botMarkFix[3] = _dialogfix.Removed; }
                return "ok: switch " + (DialogfixOn ? "on" : "off") + ", asked " + (_dialogfix.Asked - _botMarkFix[0]) + ", fixed " + (_dialogfix.Fixed - _botMarkFix[1])
                    + ", added " + (_dialogfix.Added - _botMarkFix[2]) + ", removed " + (_dialogfix.Removed - _botMarkFix[3]) + ", gaveup " + _dialogfix.GaveUp + ", busy " + _dialogfix.Busy + " (since the last mark)";
            }
            if (w[0] != "dialoghist-drift") return null;
            if (session == null || session.Mode != SessionMode.Client) return "fail: dialoghist-drift is for a joined copy only";
            if (!InGame) return "fail: not in a game";
            DialogState s = DialogfixState();
            if (s == null) return "fail: no dialog history (Player.Dialog is null)";
            string part = w.Length > 1 ? w[1] : "";
            string filter = w.Length > 2 ? w[2] : "";
            int before, after;
            string name;
            switch (part)
            {
                case "cues": before = s.ShownCues.Count; name = DialogfixTakeFirst(s.ShownCues, filter); after = s.ShownCues.Count; break;
                case "answers": before = s.SelectedAnswers.Count; name = DialogfixTakeFirst(s.SelectedAnswers, filter); after = s.SelectedAnswers.Count; break;
                case "dialogs": before = s.ShownDialogs.Count; name = DialogfixTakeFirst(s.ShownDialogs, filter); after = s.ShownDialogs.Count; break;
                default: return "fail: dialoghist-drift cues|answers|dialogs [filter]";
            }
            if (name == null) return "skip: this copy's dialog history has no " + part + " entry" + (filter == "" ? "" : " containing '" + filter + "'") + " to take out";
            _dialoghist.Forget();   // the next state check hashes the lists again
            Log("Co-op: test bot took " + part + " entry '" + name + "' out of this copy's dialog history only (" + before + " -> " + after + ")");
            return "ok: " + part + " " + before + " -> " + after + " on this copy only (took out '" + name + "')";
        }

        static string DialogfixTakeFirst<T>(HashSet<T> set, string filter) where T : BlueprintScriptableObject
        {
            if (set == null) return null;
            T pick = null;
            foreach (T b in set)
            {
                if (b == null || (filter != "" && b.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)) continue;
                if (pick == null || string.CompareOrdinal(b.name, pick.name) < 0) pick = b;
            }
            if (pick == null) return null;
            set.Remove(pick);
            return pick.name;
        }
#else
        void DialogfixTick(Session session) { }
        bool DialogfixMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return false; }
        string DialogfixBotAction(string[] w, Session session) { return null; }
#endif
    }
}
