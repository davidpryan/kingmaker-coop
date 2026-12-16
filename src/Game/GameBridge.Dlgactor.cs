using System;
using System.Collections.Generic;
using Kingmaker.EntitySystem.Entities;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.DialogSystem;
using Kingmaker.DialogSystem.Blueprints;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "dlgactor" part (risk docs/risks/walkthrough-middle.md item 7, the raven: refuse the name and
    // a random party member speaks up; switch "dlgactor", both copies). The rule and the IL it rests on are in
    // src/Dlgactor.cs. Game members used (2.1.7b, read with Cecil; nothing here has run in the game):
    // CharacterSelection.SelectUnit(BlueprintAnswer answer, UnitEntityData manualSelection, bool forceManual) (public),
    // CharacterSelection.SelectionType (public field, enum CharacterSelection.Type), Player.ControllableCharacters
    // (List<UnitEntityData>, what SelectUnit draws from), BlueprintAnswer.CharacterSelection (public field).
    // SelectUnit is also called by BlueprintAnswer.get_SkillChecksDC (the answer list's display): the host records only
    // between its own SelectAnswer prefix (OnDialogAnswer) and postfix (AfterDialogAnswer), and a joined copy forces only
    // while it plays the host's answer.
    public partial class GameBridge
    {
        bool _dlgactorInAnswer;          // host: inside its own SelectAnswer
        string _dlgactorDrawn;           // host: the unit (host id) SelectUnit drew for a Random answer in this SelectAnswer
        string _dlgactorForce;           // joined copy: the host's unit for the answer being played; null when none came
        bool _dlgactorPlaying;           // joined copy: playing the host's answer now
        int _dlgactorSent, _dlgactorTaken, _dlgactorOwn;
        string _dlgactorLast;

        static bool DlgactorOn { get { return FeatureSwitches.On(FeatureSwitches.DialogActor); } }

        /// <summary>Host, from OnDialogAnswer: its own SelectAnswer is about to run.</summary>
        void DlgactorAnswerBegins() { _dlgactorInAnswer = true; _dlgactorDrawn = null; }

        /// <summary>Host, from AfterDialogAnswer: the fields its "dialog.answered" marker carries.</summary>
        void DlgactorMarker(Dictionary<string, string> marker)
        {
            Dlgactor.AddTo(marker, _dlgactorDrawn);
            if (_dlgactorDrawn != null) { _dlgactorSent++; _dlgactorLast = _dlgactorDrawn; }
            _dlgactorInAnswer = false; _dlgactorDrawn = null;
        }

        /// <summary>Joined copy: about to play the host's answer; <paramref name="hostDrawn"/> is the marker's speaker (null: none).</summary>
        void DlgactorPlayBegins(string hostDrawn) { _dlgactorPlaying = true; _dlgactorForce = hostDrawn; }

        void DlgactorPlayEnds() { _dlgactorPlaying = false; _dlgactorForce = null; }

        /// <summary>Joined copy: the speaker the host's "dialog.answered" marker for this answer carries, if it is waiting.</summary>
        static string DlgactorFromMarkers(IEnumerable<Dictionary<string, string>> markers, string answerGuid)
        {
            foreach (var m in markers)
            {
                string g, a;
                if (m != null && m.TryGetValue("answer", out g) && g == answerGuid && m.TryGetValue(Dlgactor.Field, out a)) return a;
            }
            return null;
        }

#if !COOP_STUBS
        /// <summary>Hook, prefix on CharacterSelection.SelectUnit: a joined copy playing the host's Random answer returns the host's unit.</summary>
        public static bool DlgactorBefore(CharacterSelection selection, BlueprintAnswer answer, ref UnitEntityData result)
        {
            GameBridge bridge = Main.Bridge;
            if (bridge == null || bridge.Session == null || selection == null) return true;
            string hostId = bridge._dlgactorForce;
            UnitEntityData unit = null;
            bool candidate = false;
            if (bridge._dlgactorPlaying && hostId != null)
            {
                unit = bridge.FindUnit(hostId);
                candidate = unit != null && Game.Instance.Player.ControllableCharacters.Contains(unit);
            }
            bool joined = bridge.Session.Mode == SessionMode.Client && Main.HostDecidesOutcomes;
            string what = Dlgactor.ClientDecides(joined, bridge._dlgactorPlaying, (int)selection.SelectionType, DlgactorOn, hostId, candidate);
            if (what == "game") return true;
            string name = answer != null ? answer.name : null;
            if (what == "own")
            {
                bridge._dlgactorOwn++;
                bridge._dlgactorLast = "own for " + name;
                bridge.Once("dlgactor-own|" + name, Dlgactor.OwnLine(name, hostId, candidate));
                return true;
            }
            bridge._dlgactorTaken++;
            bridge._dlgactorLast = unit.CharacterName + " for " + name;
            result = unit;
            return false;
        }

        /// <summary>Hook, postfix on CharacterSelection.SelectUnit: the host notes the unit its game drew for a Random answer.</summary>
        public static void DlgactorAfter(CharacterSelection selection, UnitEntityData result)
        {
            GameBridge bridge = Main.Bridge;
            if (bridge == null || bridge.Session == null || selection == null || result == null) return;
            if (!Dlgactor.HostRecords(bridge.Session.Mode == SessionMode.Host, bridge._dlgactorInAnswer, (int)selection.SelectionType, DlgactorOn)) return;
            bridge._dlgactorDrawn = Dlgactor.KeepDrawn(bridge._dlgactorDrawn, bridge.HostId(result));   // the first draw of the answer (review L 681)
        }

        /// <summary>
        /// Bot words of this part (test bot only):
        ///   dlgactor                       this copy's counters; fails on a joined copy that drew its own speaker
        ///   dialog-open &lt;name&gt; &lt;backup&gt;  host: opens the conversation of that exact blueprint name without a speaker
        ///                                  (StartDialogWithoutTarget, as book-start does, for any conversation type); refused
        ///                                  unless "backup-save &lt;backup&gt;" finished in this run (it changes the story)
        ///   dlgactor-seek                  host: takes the first answer on offer whose speaker is a random party member ("ok");
        ///                                  else takes answer 0 and answers "fail: not yet" (for retry); "skip:" with no conversation
        ///   npc-fate &lt;part&gt;                any copy: units of the area whose blueprint name holds the part, as
        ///                                  "fate name:alive|dead|out;..." (for expect-same fate)
        /// </summary>
        string BotDlgactor(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            switch (w[0])
            {
                case "dlgactor":
                    if (session == null) return "fail: no session";
                    return Dlgactor.Report(session.Mode == SessionMode.Host, _dlgactorSent, _dlgactorTaken, _dlgactorOwn, _dlgactorLast);
                case "dialog-open": return BotDialogOpen(w, session);
                case "dlgactor-seek": return BotDlgactorSeek(session);
                case "npc-fate": return BotNpcFate(w);
            }
            return null;
        }

        string BotDialogOpen(string[] w, Session session)
        {
            if (w.Length != 3 || !BotgiveLib.NameOk(w[2])) return "fail: dialog-open <conversation blueprint name> <backup name>";
            if (session == null || session.Mode != SessionMode.Host) return "fail: only the host opens it (the others follow the host's conversation)";
            Game game = Game.Instance;
            if (Kingmaker.EntitySystem.Persistence.LoadingProcess.Instance.IsLoadingInProcess) return "skip: still loading";
            if (Dialogs.Dialog != null) return "fail: a conversation is open already ('" + Dialogs.Dialog.name + "')";
            BotDialogOpenRelease();
            if (_botgiveBackupWriting != null) return "fail: the backup save is still being written; wait a few seconds";
            if (_botgiveBackupName != w[2]) return "fail: this changes the story for good; first `H backup-save " + w[2] + "` in this run and wait for it";
            BlueprintDialog dialog = BotsceneLib.FindDialog(w[1]);
            if (dialog == null) return "skip: no conversation named '" + w[1] + "'";
            // 2026-12-11 (dlc2-centaur-check: "no conversation opened", PC run 2026-12-10-fix-threads-pairs-1): BlueprintCue.CanShow
            //   is false for a cue whose speaker is a unit blueprint when no such unit stands in the area (2.1.7b IL; a dialog
            //   with only NoSpeaker cues, like Dialogue_StrenghtCheck, does not care), so the first cue was never selected and the
            //   conversation ended before it began. DialogController.MakeSpeakersNotRequired() sets the static IgnoreRequiredSpeakers
            //   (Dispose clears it); the start runs on the game's next tick (Game.ScheduleAction), so it stays on until the
            //   conversation has been seen and has ended (BotDialogOpenRelease from dialog-state) or 30 s have passed.
            BotSpeakersNotRequired();
            try { Dialogs.StartDialogWithoutTarget(dialog, null, game.Player.MainCharacter.Value); }
            catch (Exception ex) { BotDialogOpenRelease(); return "fail: the game's StartDialogWithoutTarget threw " + ex.GetType().Name + ": " + ex.Message + " (go back: H backup-load " + w[2] + ")"; }
            _dlgactorSeekTaken = 0;
            Log("Co-op: test bot: opened conversation " + dialog.name + " (" + dialog.Type + ") out of its story place (backup '" + w[2] + "')");
            return "ok: opening " + dialog.name + " (" + dialog.Type + "); chapter " + game.Player.Chapter;
        }

        IDisposable _botDlgOpenToken;
        float _botDlgOpenAt;
        bool _botDlgOpenSeen;

        /// <summary>
        /// Speakers not required until the conversation the bot starts next has been seen and has ended, or 30 s have passed
        /// (dialog-open; start-dialog since the hollow-pass round of 2026-12-16). A token still held is given back first.
        /// </summary>
        void BotSpeakersNotRequired()
        {
            BotDialogOpenRelease();
            _botDlgOpenAt = UnityEngine.Time.realtimeSinceStartup;
            _botDlgOpenSeen = false;
            _botDlgOpenToken = Kingmaker.Controllers.Dialog.DialogController.MakeSpeakersNotRequired();
        }

        /// <summary>Gives the "speakers not required" setting of the last dialog-open back (see there).</summary>
        void BotDialogOpenRelease()
        {
            var token = _botDlgOpenToken;
            _botDlgOpenToken = null;
            if (token != null) token.Dispose();
        }

        /// <summary>Called by dialog-state: releases once the opened conversation has ended, or after 30 s.</summary>
        void BotDialogOpenTick()
        {
            if (_botDlgOpenToken == null) return;
            if (Dialogs.Dialog != null) _botDlgOpenSeen = true;
            else if (_botDlgOpenSeen || UnityEngine.Time.realtimeSinceStartup - _botDlgOpenAt > 30f) BotDialogOpenRelease();
        }

        const int MaxSeekAnswers = 8;
        int _dlgactorSeekTaken;

        string BotDlgactorSeek(Session session)
        {
            if (session == null || session.Mode != SessionMode.Host) return "fail: dlgactor-seek is for the host";
            var d = Dialogs;
            if (d.Dialog == null) return "skip: no conversation is open here";
            BlueprintAnswer first = null;
            foreach (BlueprintAnswer a in d.Answers)
            {
                if (a == null) continue;
                if (first == null) first = a;
                if (a.CharacterSelection != null && Dlgactor.IsRandom((int)a.CharacterSelection.SelectionType))
                {
                    d.SelectAnswer(a, null);   // through the hooks, as a click
                    return "ok: took '" + a.name + "' (a random party member speaks); acting " + (d.ActingUnit != null ? d.ActingUnit.CharacterName.Replace(" ", "") : "none");
                }
            }
            if (first == null) return "fail: not yet (no answer on offer)";
            // Full suite 2026-12-09 (raven-refuse-name): the walk took answer 0 every 2 s for the whole retry window and
            // ended on "fail: not yet". The scenario says a conversation with no random-member answer is a SKIP, so stop
            // walking after a few answers (the conversation is left open for the scenario's own answer/end-dialog steps).
            if (_dlgactorSeekTaken >= MaxSeekAnswers) return "skip: no answer with a random party member as speaker in the first " + _dlgactorSeekTaken + " answers (last on offer '" + first.name + "'); the conversation is not a case for this check";
            _dlgactorSeekTaken++;
            d.SelectAnswer(first, null);
            return "fail: not yet (took '" + first.name + "' on the way, " + _dlgactorSeekTaken + " of " + MaxSeekAnswers + ")";
        }

        string BotNpcFate(string[] w)
        {
            if (w.Length != 2 || w[1].Length < 3) return "fail: npc-fate <part of a unit blueprint name, 3+ characters>";
            var found = new List<string>();
            foreach (UnitEntityData u in Game.Instance.State.Units)
            {
                if (u == null || u.Blueprint == null || u.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) < 0) continue;
                found.Add(u.Blueprint.name + ":" + (u.Descriptor.State.IsDead ? "dead" : u.IsInGame ? "alive" : "out"));
            }
            found.Sort(StringComparer.Ordinal);
            return "ok: fate " + (found.Count == 0 ? "none" : string.Join(";", found.ToArray()));
        }
#else
        string BotDlgactor(string[] w, Session session) { return null; }
#endif
    }
}
