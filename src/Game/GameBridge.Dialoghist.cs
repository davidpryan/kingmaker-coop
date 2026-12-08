using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.DialogSystem.Blueprints;
using Kingmaker.DialogSystem.State;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "dialoghist" part (blueprint scan S5, switch "dialoghist", report only). The values are made
    // by the game-free src/Dialoghist.cs (formats there). Game members used (2.1.7b, read in the cloud with reflection
    // over the project's copy of Assembly-CSharp.dll on 2026-12-08; nothing here has run in the game):
    // Player.Dialog (DialogState, saved as m_Dialog), DialogState's public fields HashSet<BlueprintCueBase> ShownCues,
    // HashSet<BlueprintAnswer> SelectedAnswers, HashSet<BlueprintDialog> ShownDialogs and
    // Dictionary<BlueprintAnswer, CheckResult> AnswerChecks; BlueprintScriptableObject.AssetGuid and .name.
    // Cost: four count compares per state check; a list is hashed again only when its count changed or a save was
    // loaded (a new DialogState), see Dialoghist.Cache.
    public partial class GameBridge
    {
        readonly Dialoghist.Cache _dialoghist = new Dialoghist.Cache();

#if !COOP_STUBS
        static IEnumerable<string> DialoghistGuids<T>(IEnumerable<T> set) where T : Kingmaker.Blueprints.BlueprintScriptableObject
        {
            if (set == null) yield break;
            foreach (T b in set) yield return b != null ? b.AssetGuid : "?";
        }

        static IEnumerable<string> DialoghistNames<T>(IEnumerable<T> set) where T : Kingmaker.Blueprints.BlueprintScriptableObject
        {
            if (set == null) yield break;
            foreach (T b in set) yield return b != null ? b.name : "?";
        }

        static IEnumerable<string> DialoghistChecks(Dictionary<BlueprintAnswer, CheckResult> checks, bool names)
        {
            if (checks == null) yield break;
            foreach (KeyValuePair<BlueprintAnswer, CheckResult> kv in checks)
                yield return (kv.Key == null ? "?" : names ? kv.Key.name : kv.Key.AssetGuid) + "=" + kv.Value;
        }

        /// <summary>The four values (key -> "count#hash"), from the cache when no list's count changed.</summary>
        Dictionary<string, string> DialoghistValues()
        {
            var d = new Dictionary<string, string>();
            Game game = Game.Instance;
            DialogState s = game != null && game.Player != null ? game.Player.Dialog : null;
            if (s == null) return d;
            int n;
            n = s.ShownCues != null ? s.ShownCues.Count : 0;
            d[Dialoghist.CuesKey] = _dialoghist.Stale(s, 0, n) ? _dialoghist.Set(0, n, Dialoghist.Fold(DialoghistGuids(s.ShownCues))) : _dialoghist.Value(0);
            n = s.SelectedAnswers != null ? s.SelectedAnswers.Count : 0;
            d[Dialoghist.AnswersKey] = _dialoghist.Stale(s, 1, n) ? _dialoghist.Set(1, n, Dialoghist.Fold(DialoghistGuids(s.SelectedAnswers))) : _dialoghist.Value(1);
            n = s.ShownDialogs != null ? s.ShownDialogs.Count : 0;
            d[Dialoghist.DialogsKey] = _dialoghist.Stale(s, 2, n) ? _dialoghist.Set(2, n, Dialoghist.Fold(DialoghistGuids(s.ShownDialogs))) : _dialoghist.Value(2);
            n = s.AnswerChecks != null ? s.AnswerChecks.Count : 0;
            d[Dialoghist.ChecksKey] = _dialoghist.Stale(s, 3, n) ? _dialoghist.Set(3, n, Dialoghist.Fold(DialoghistChecks(s.AnswerChecks, false))) : _dialoghist.Value(3);
            return d;
        }

        /// <summary>The state summary's info.dialog.* keys (see src/Dialoghist.cs). Nothing when the switch is off.</summary>
        void DialoghistDigestKeys(Dictionary<string, string> d)
        {
            if (!FeatureSwitches.On(FeatureSwitches.DialogHist)) return;
            try { foreach (KeyValuePair<string, string> kv in DialoghistValues()) d[kv.Key] = kv.Value; }
            catch (Exception ex) { Once("dialoghist", "Co-op: the dialog history (cues seen, answers chosen) could not be read for the state check: " + ex.Message); }
        }

        /// <summary>
        /// Test bot: "dialoghist-print" (ok: "cues c#h answers c#h dialogs c#h checks c#h", for "expect-same cues" and so
        /// on; read straight from the game, not from the cache); "dialoghist-print names cues|answers|dialogs|checks
        /// [filter]" (the names, sorted, at most 40, to find the entry that differs); "dialoghist-noted yes|no" (fails
        /// unless the newest state check's report-only notes do / do not name an info.dialog key: read it on a joined copy).
        /// </summary>
        string DialoghistBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "dialoghist-noted")
            {
                if (w.Length < 2 || (w[1] != "yes" && w[1] != "no")) return "fail: dialoghist-noted yes|no";
                if (session == null) return "fail: no session";
                if (session.Mode != SessionMode.Client) return "skip: read on a joined copy (the host makes no state check notes)";
                bool noted = Dialoghist.Noted(session.LastStateNotes);
                string text = "notes '" + (session.LastStateNotes ?? "") + "'";
                return noted == (w[1] == "yes") ? "ok: " + (noted ? "noted" : "not noted") + "; " + text : "fail: expected " + (w[1] == "yes" ? "a note" : "no note") + " on " + Dialoghist.Prefix + "*; " + text;
            }
            if (w[0] != "dialoghist-print") return null;
            if (!InGame) return "fail: not in a game";
            DialogState s = Game.Instance.Player != null ? Game.Instance.Player.Dialog : null;
            if (s == null) return "fail: no dialog history (Player.Dialog is null)";
            if (w.Length > 1 && w[1] == "names")
            {
                string part = w.Length > 2 ? w[2] : "";
                string filter = w.Length > 3 ? w[3] : "";
                IEnumerable<string> names = part == "cues" ? DialoghistNames(s.ShownCues)
                    : part == "answers" ? DialoghistNames(s.SelectedAnswers)
                    : part == "dialogs" ? DialoghistNames(s.ShownDialogs)
                    : part == "checks" ? DialoghistChecks(s.AnswerChecks, true) : null;
                if (names == null) return "fail: dialoghist-print names cues|answers|dialogs|checks [filter]";
                return "ok: " + part + " " + Dialoghist.Names(names, filter);
            }
            var v = new Dictionary<string, string>
            {
                { Dialoghist.CuesKey, Dialoghist.Fold(DialoghistGuids(s.ShownCues)) },
                { Dialoghist.AnswersKey, Dialoghist.Fold(DialoghistGuids(s.SelectedAnswers)) },
                { Dialoghist.DialogsKey, Dialoghist.Fold(DialoghistGuids(s.ShownDialogs)) },
                { Dialoghist.ChecksKey, Dialoghist.Fold(DialoghistChecks(s.AnswerChecks, false)) },
            };
            return "ok: " + Dialoghist.Line(v);
        }
#else
        void DialoghistDigestKeys(Dictionary<string, string> d) { }
        string DialoghistBotAction(string[] w, Session session) { return null; }
#endif
    }
}
