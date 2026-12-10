#if !COOP_STUBS
using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.AreaLogic.Cutscenes.Commands;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Root;
using Kingmaker.DialogSystem.Blueprints;
using Kingmaker.ElementsSystem;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic.Parts;
using KingmakerCoop.Net;
using UnityEngine;
using CultureInfo = System.Globalization.CultureInfo;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botscene" part (area D of #354: story scenes; issues #307, #308, #314).
    // Test bot only; nothing here runs for players, sends a message or installs a hook. Rules: src/Scenepick.cs.
    //
    // Cutscenes (#307):
    //   list-cutscenes [name part] [all]   the foreground cutscene blueprints, those the bot may play here first (only
    //                                 commands that move, animate, wait, bark, lock the controls or move the camera;
    //                                 parameters and units found in this area; no repeating track), with "all" also the
    //                                 others and why not. Any copy; a report.
    //   play-cutscene pick [name part] | last | <guid|name> [here] [force] [rest]
    //                                 plays it with the game's CutscenePlayerView.Play, as the PlayCutscene action does
    //                                 (not queued). The host by default; a joined copy only with "here". "pick": the
    //                                 one Scenepick.Pick takes (prefers one that locks the controls, then holds a party
    //                                 member, then short). "last": what cutscene-last names. A named one that is not
    //                                 safe here answers "skip:" unless "force". "skip:" also when the game mode is not
    //                                 Default/Pause.
    //   cutscene-state [playing|none|locked]
    //                                 the foreground cutscenes playing on this copy (from Game.State.Cutscenes, not
    //                                 CutscenePlayerData.Queue, which holds only queued ones), Game.CutsceneLock, the
    //                                 mode, party members a cutscene holds (CutsceneControlledUnit.GetControllingPlayer),
    //                                 the catch-up switch, and (joined copy) the host's last announcement. With a word it
    //                                 is a check for "retry": "playing" ok while one plays here, "none" ok once none
    //                                 does and the lock is off, "locked" ok while the lock is on or a member is held
    //                                 ("skip:" when the bot's cutscene plays here and does neither: #308 cannot show).
    //   cutscene-last                 the guid and name of the newest foreground cutscene started here or announced by
    //                                 the host ("skip:" none yet).
    //   cutscene-stop [all]           stops the cutscene the bot started on this copy (all: every foreground one, as
    //                                 the game's own "stop_cutscenes" cheat does) and clears a lock left behind with
    //                                 Game.CheatResetCutsceneLock. For "always" lines; never fails.
    //   cutscene-steps [synced|reset] part "scenestep": what following the host's cutscene steps did on this copy
    //                                 (matched, held, skipped, host values used, let go, steps heard and sent); "synced"
    //                                 is a check for "retry" on a joined copy: ok once a cutscene here was matched to the
    //                                 host's and took a step at the host's word with none let go (Scenestep.BotAnswer); "reset" clears the counters.
    //   scene-talk [released|settled|reset] part "scenetalk": conversations this joined copy's cutscenes asked for, the host's
    //                                 starts played inside a cutscene, asks released because the host had ended the
    //                                 conversation, asks still waiting. "released": ok once one was released or started
    //                                 in a cutscene; "settled": ok while none waits; "reset" clears the counters; "skip:" on the host (SceneTalk.BotAnswer).
    //   cutscene-catchup on|off|done  (#364) switches CutsceneCatchUp on this copy (off by default; for one round, with
    //                                 "always ... off"); "done" is a check for "retry": ok once a catch-up since "on"
    //                                 found the host's finished cutscene still playing here, fail if it ran and found
    //                                 none, "skip:" when the scene here ended by itself first. Rule: Scenecatch.
    // Book events and chapter screens (#314):
    //   list-dialogs <book|interchapter|common|any> [name part]
    //                                 conversations of that DialogType, those that can start now first, with how many
    //                                 choose-character answers, a TimeSkip, the chapter a SwitchChapter moves to.
    //   book-start <book|interchapter> <pick|name> <backup name>
    //                                 host: opens it without a speaker (StartDialogWithoutTarget, as the story's book
    //                                 events start). Refused unless "backup-save <backup name>" finished in this run:
    //                                 these change story flags, the clock and the chapter. "pick": Scenepick.PickTalk.
    //   book-state                    the open conversation's type, cue, answers (M = choose-character), the acting
    //                                 unit (DialogController.ActingUnit), and on every copy: chapter, day, weary (per
    //                                 party member stacks:fatigue hours). For expect-same: type, cue, acting, chapter,
    //                                 day, weary.
    //   book-answer <n|choose> [member]
    //                                 takes answer n, or the first choose-character answer, through the game's
    //                                 SelectAnswer(answer, unit) as BookEventChooseCharacter.Confirm calls it: the
    //                                 member acts (party index or name; default the main character). On a joined copy
    //                                 the mod sends it to the host with the unit.
    //   book-to-choose                host: one answer toward the nearest choose-character answer; "ok" once one is on
    //                                 offer, "fail: not yet" otherwise (for "retry"), "skip:" when none is reachable.
    //   book-through [member]         host: one answer on the way through (the first selectable one not leading to a
    //                                 fight or trade); "ok" once the conversation has closed, "fail: still open" (retry).
    //   book-undo                     host: loads the backup named at book-start if a book event or chapter screen was
    //                                 opened in this run (the others follow with the host's next co-op save); "ok:
    //                                 nothing to undo" otherwise. For "always" lines.
    //
    // Game members used (2.1.7b, member lists and IL; none of this has run in the game):
    //   ResourcesLibrary.GetBlueprints<T>(), TryGetBlueprint<T>(string); Cutscene : Gate (IsBackground,
    //   DefaultParameters.Parameters[].GetValue()); Gate.StartedTracks (returns m_Tracks), Track.Commands, .EndGate,
    //   .Repeat; CommandBase.GetControlledUnit(); CommandDelay.Time/MaxTime/Random; CommandLockControls.Lock;
    //   CutscenePlayerView.Play(Cutscene, ParametrizedContextSetter, bool queued, SceneEntitiesState) (what
    //   PlayCutscene.RunAction calls; Play(Cutscene) passes null, false, null), .PlayerData; CutscenePlayerData
    //   .Cutscene, .IsFinished, .Stop(), .Destroyed; Game.State.Cutscenes (EntityPool<CutscenePlayerData>, what the
    //   stop_cutscenes cheat walks); Game.CutsceneLock, Game.CheatResetCutsceneLock(); CutsceneControlledUnit
    //   .GetControllingPlayer(unit). BlueprintDialog.Type (DialogType Common/Book/Interchapter), .Conditions,
    //   .FirstCue, .StartActions, .FinishActions; BlueprintCue/BookPage/CueSequence(.Exit)/Check/AnswersList/Answer
    //   graph fields; BlueprintAnswer.CharacterSelection.SelectionType (Manual: the choose-character step),
    //   CanShow(), CanSelect(); TimeSkip, SwitchChapter.Chapter (GameActions); DialogController.StartDialogWithoutTarget,
    //   .SelectAnswer(answer, unit), .Answers, .CurrentCue, .ActingUnit, .StopDialog(); Player.Chapter, Player.GameTime,
    //   UnitEntityData.Get<UnitPartWeariness>() (.WearinessStacks, .FatigueHours).
    public partial class GameBridge
    {
#if !COOP_STUBS
        readonly SceneMemory _botsceneMemory = new SceneMemory();
        object _botsceneView;          // CutscenePlayerView the bot started on this copy (object: tools/coretypes)
        string _botsceneOpened;        // book event or chapter screen opened by book-start in this run
        string _botsceneBackup;        // the backup named at book-start
        HashSet<string> _botsceneAmbient;   // "name(guid)" of the foreground cutscenes already playing when the bot first looked in this area (run D: idle scenes that never end)
        string _botsceneAmbientArea;

        /// <summary>Run F: the baseline is taken at the first cutscene action of the bot in an area (before it plays anything), not at the first
        /// "cutscene-state", which comes after "play-cutscene" and made the bot's own scene "ambient".</summary>
        void BotsceneAmbientNote(List<string> playingNow)
        {
            string area = AreaId;
            if (_botsceneAmbient == null || _botsceneAmbientArea != area) { _botsceneAmbient = new HashSet<string>(playingNow); _botsceneAmbientArea = area; }
        }

        /// <summary>Bot actions of this part; null when the words are not one of them.</summary>
        string BotsceneAction(string[] w, Session session)
        {
            switch (w[0])
            {
                case "list-cutscenes": case "play-cutscene": case "cutscene-state": case "cutscene-last": case "cutscene-stop":
                    if (!LoadingProcess.Instance.IsLoadingInProcess) BotsceneAmbientNote(BotsceneLib.PlayingHere());
                    break;
            }
            switch (w[0])
            {
                case "list-cutscenes": return BotsceneList(w);
                case "play-cutscene": return BotscenePlay(w, session);
                case "cutscene-state": return BotsceneState(w, session);
                case "cutscene-last": { string last = _botsceneMemory.Last(Time.realtimeSinceStartup); return last == null ? "skip: no foreground cutscene started here or announced by the host yet" : "ok: " + last; }
                case "cutscene-stop": return BotsceneStop(w);
                case "cutscene-catchup": return BotsceneCatchUp(w);
                case "cutscene-steps": return ScenestepBot(w);   // part "scenestep"
                case "scene-talk": return SceneTalkBot(w);   // part "scenetalk"
                case "list-dialogs": return BotsceneListDialogs(w);
                case "book-start": return BotsceneBookStart(w, session);
                case "book-state": return BotsceneBookState();
                case "book-answer": return BotsceneBookAnswer(w, session);
                case "book-to-choose": return BotsceneToChoose(session);
                case "book-through": return BotsceneThrough(w, session);
                case "book-undo": return BotsceneUndo(session);
                case "book-chain": return BotsceneChain(w);   // part "bookchain" (GameBridge.Bookchain.cs)
            }
            return null;
        }

        CutscenePlayerView BotsceneView { get { var v = _botsceneView as CutscenePlayerView; return v != null ? v : null; } }   // Unity's != also catches a destroyed view

        /// <summary>The bot's cutscene, while it plays on this copy.</summary>
        CutscenePlayerData BotscenePlaying
        {
            get
            {
                CutscenePlayerView view = BotsceneView;
                if (view == null) return null;
                CutscenePlayerData data = null;
                try { data = view.PlayerData; } catch (Exception) { }
                return data != null && !data.Destroyed && !data.IsFinished ? data : null;
            }
        }

        string BotsceneList(string[] w)
        {
            bool all = w.Contains("all");
            string filter = w.Length > 1 && w[1] != "all" ? w[1] : null;
            List<Scenepick.Scene> scenes = BotsceneLib.Scenes(filter);
            int playable = 0;
            var lines = new List<string>();
            foreach (Scenepick.Scene s in scenes) if (!s.Background && Scenepick.Why(s) == null) { playable++; if (lines.Count < 12) lines.Add(Scenepick.Line(s)); }
            if (all) foreach (Scenepick.Scene s in scenes) if (!s.Background && Scenepick.Why(s) != null && lines.Count < 20) lines.Add(Scenepick.Line(s));
            string why;
            int pick = Scenepick.Pick(scenes, filter, out why);
            return "ok: " + scenes.Count + " cutscene(s)" + (filter == null ? "" : " named like '" + filter + "'") + ", " + scenes.Count(new Func<Scenepick.Scene, bool>(BotsceneForeground)) + " foreground, "
                + playable + " playable here; pick: " + (pick >= 0 ? scenes[pick].Name + " " + scenes[pick].Guid : "none (" + why + ")") + (lines.Count == 0 ? "" : "; " + string.Join("; ", lines.ToArray()));
        }

        static bool BotsceneForeground(Scenepick.Scene s) { return !s.Background; }

        string BotscenePlay(string[] w, Session session)
        {
            if (w.Length < 2) return "fail: play-cutscene pick [name part] | last | <guid|name> [here] [force] [rest]";
            bool here = w.Contains("here"), force = w.Contains("force"), rest = w.Contains("rest");
            if (session.Mode == SessionMode.Client && !here) return "fail: the host plays it; on a joined copy add 'here'";
            Game game = Game.Instance;
            if (LoadingProcess.Instance.IsLoadingInProcess) return "skip: still loading";
            // "rest" (hollow-setups 2026-12-10, camp-cutscene-interrupt): the camp runs in mode Rest, and the game's own rest scenes (CampRest,
            // camping encounters) play there, so a scenario that tests a cutscene during the camp asks for it; without the word Rest still skips.
            bool modeOk = game.CurrentMode == GameModeType.Default || game.CurrentMode == GameModeType.Pause || (rest && game.CurrentMode == GameModeType.Rest);
            if (!modeOk) return "skip: the game mode is " + game.CurrentMode + " (cutscenes are played from Default or Pause" + (rest ? " or Rest" : "; add 'rest' to play one during a camp") + ")";
            if (BotscenePlaying != null) return "fail: the bot's cutscene " + BotscenePlaying.Cutscene.name + " still plays here (cutscene-stop)";
            Cutscene cutscene;
            Scenepick.Scene scene;
            if (w[1] == "pick")
            {
                string filter = w.Length > 2 && w[2] != "here" && w[2] != "force" && w[2] != "rest" ? w[2] : null;
                List<Scenepick.Scene> scenes = BotsceneLib.Scenes(filter);
                string why;
                int index = Scenepick.Pick(scenes, filter, out why);
                if (index < 0) return "skip: " + why;
                scene = scenes[index];
                cutscene = ResourcesLibrary.TryGetBlueprint<Cutscene>(scene.Guid);
            }
            else
            {
                string id = w[1];
                if (id == "last")
                {
                    if (_botsceneMemory.LastGuid == "") return "skip: no foreground cutscene started here or announced by the host yet";
                    id = _botsceneMemory.LastGuid;
                }
                cutscene = BotsceneLib.Find(id);
                if (cutscene == null) return "skip: no cutscene with the guid or name '" + id + "'";
                scene = BotsceneLib.Describe(cutscene);
            }
            if (cutscene == null) return "fail: the blueprint went away";
            if (cutscene.IsBackground) return "skip: " + cutscene.name + " is a background cutscene";
            string unsafeWhy = Scenepick.Why(scene);
            if (unsafeWhy != null && !force) return "skip: " + cutscene.name + ": " + unsafeWhy + " (add 'force' to play it all the same)";
            CutscenePlayerView view;
            try { view = CutscenePlayerView.Play(cutscene, null, false, null); }
            catch (Exception ex) { Log("Co-op: test bot: playing cutscene " + cutscene.name + " threw " + ex); return "fail: the game's Play threw " + ex.GetType().Name + ": " + ex.Message; }
            _botsceneView = view;
            Log("Co-op: test bot: playing cutscene " + cutscene.name + " (" + cutscene.AssetGuid + ") on this copy (" + session.Mode + ")" + (unsafeWhy != null ? ", forced: " + unsafeWhy : ""));
            return "ok: playing " + cutscene.name + " " + cutscene.AssetGuid + " on the " + session.Mode.ToString().ToLowerInvariant() + " (" + Scenepick.Line(scene) + "); lock " + game.CutsceneLock + ", held " + BotsceneLib.Held();
        }

        string BotsceneState(string[] w, Session session)
        {
            Game game = Game.Instance;
            List<string> all = BotsceneLib.PlayingHere();
            // Run D: two ambient scenes (JhodTRC_Idle, AkirosLeaving) play on both copies for as long as the area is loaded, so
            // "none" never came. What was playing when the bot first looked in this area is not the bot's business.
            BotsceneAmbientNote(all);
            List<string> playing = Scenepick.WithoutAmbient(all, _botsceneAmbient);
            string held = BotsceneLib.Held();
            string text = "playing here: " + (playing.Count == 0 ? "none" : string.Join(", ", playing.ToArray())) + (all.Count > playing.Count ? " (and " + (all.Count - playing.Count) + " ambient: " + string.Join(", ", all.Where(a => !playing.Contains(a)).ToArray()) + ")" : "") + "; lock " + game.CutsceneLock + "; mode " + game.CurrentMode
                + "; held " + held + "; catch-up " + (CutsceneCatchUp ? "on" : "off") + "; bot's " + (BotscenePlaying != null ? BotscenePlaying.Cutscene.name + " playing" : "none playing")
                + (session.Mode == SessionMode.Client ? "; " + _botsceneMemory.HostLine() + (_botsceneMemory.HostGuid != "" ? (_localCutscenes.ContainsKey(_botsceneMemory.HostGuid) ? " (playing here too)" : " (not playing here)") : "") : "");
            string want = w.Length > 1 ? w[1] : "";
            if (want == "playing") return (playing.Count > 0 ? "ok: " : "fail: none yet; ") + text;
            if (want == "none") return (playing.Count == 0 && !game.CutsceneLock ? "ok: " : "fail: not over yet; ") + text;
            if (want == "locked")
            {
                if (game.CutsceneLock || held != "none") return "ok: " + text;
                if (BotscenePlaying != null && !BotsceneLib.Describe(BotscenePlaying.Cutscene).Locks) return "skip: the bot's cutscene neither locks the controls nor holds a party member, so #308's refusal cannot show; " + text;
                return "fail: not locked; " + text;
            }
            if (want != "") return "fail: cutscene-state [playing|none|locked]";
            return "ok: " + text;
        }

        string BotsceneStop(string[] w)
        {
            var stopped = new List<string>();
            CutscenePlayerData mine = BotscenePlaying;
            if (mine != null) { try { mine.Stop(); stopped.Add(mine.Cutscene.name); } catch (Exception ex) { stopped.Add(mine.Cutscene.name + " (threw " + ex.GetType().Name + ")"); } }
            _botsceneView = null;
            if (w.Contains("all")) stopped.AddRange(BotsceneLib.StopAll());
            bool reset = false;
            if (Game.Instance.CutsceneLock && BotsceneLib.PlayingHere().Count == 0) { Game.Instance.CheatResetCutsceneLock(); reset = true; }
            return "ok: " + (stopped.Count == 0 ? "nothing to stop" : "stopped " + string.Join(", ", stopped.ToArray())) + (reset ? "; a lock left behind was cleared" : "") + "; lock " + Game.Instance.CutsceneLock;
        }

        /// <summary>"cutscene-catchup on|off|done" (#364): switches CutsceneCatchUp on this copy for one round, or checks it.</summary>
        string BotsceneCatchUp(string[] w)
        {
            string word = w.Length > 1 ? w[1] : "";
            if (word == "on" || word == "off")
            {
                bool was = CutsceneCatchUp;
                CutsceneCatchUp = word == "on";
                if (CutsceneCatchUp) { _scenecatchTries = 0; _scenecatchFound = 0; _scenecatchLast = ""; }
                Log("Co-op: test bot: cutscene catch-up " + word + " on this copy (was " + (was ? "on" : "off") + ")");
                return "ok: cutscene catch-up " + word + " (was " + (was ? "on" : "off") + ")";
            }
            if (word == "done")
            {
                string host = _botsceneMemory.HostGuid;
                bool playing = host != "" ? _localCutscenes.ContainsKey(host) : _localCutscenes.Count > 0;
                return Scenecatch.DoneAnswer(CutsceneCatchUp, _scenecatchTries, _scenecatchFound, _scenecatchLast, playing, _hostEndedAt.Count > 0);
            }
            return "fail: cutscene-catchup on|off|done";
        }

        string BotsceneListDialogs(string[] w)
        {
            string kind = w.Length > 1 ? Scenepick.DialogKind(w[1]) : null;
            if (kind == null) return "fail: list-dialogs <book|interchapter|common|any> [name part]";
            string filter = w.Length > 2 ? w[2] : null;
            List<Scenepick.Talk> talks = BotsceneLib.Talks(kind, filter);
            string why;
            int pick = Scenepick.PickTalk(talks, kind, filter, out why);
            int can = 0;
            var lines = new List<string>();
            foreach (Scenepick.Talk t in talks) if (Scenepick.Why(t) == null) { can++; if (lines.Count < 12) lines.Add(Scenepick.Line(t)); }
            foreach (Scenepick.Talk t in talks) if (Scenepick.Why(t) != null && lines.Count < 18) lines.Add(Scenepick.Line(t));
            return "ok: " + talks.Count + " " + (kind == "" ? "" : kind + " ") + "conversation(s), " + can + " can start now; pick: " + (pick >= 0 ? talks[pick].Name : "none (" + why + ")")
                + (lines.Count == 0 ? "" : "; " + string.Join("; ", lines.ToArray()));
        }

        string BotsceneBookStart(string[] w, Session session)
        {
            string kind = w.Length > 1 ? Scenepick.DialogKind(w[1]) : null;
            if (w.Length != 4 || (kind != "Book" && kind != "Interchapter") || !BotgiveLib.NameOk(w[3])) return "fail: book-start <book|interchapter> <pick|name> <backup name>";
            if (session.Mode != SessionMode.Host) return "fail: only the host opens it (the others follow the host's conversation)";
            Game game = Game.Instance;
            if (LoadingProcess.Instance.IsLoadingInProcess) return "skip: still loading";
            if (Dialogs.Dialog != null) return "fail: a conversation is open already ('" + Dialogs.Dialog.name + "')";
            if (game.CurrentMode != GameModeType.Default && game.CurrentMode != GameModeType.Pause) return "skip: the game mode is " + game.CurrentMode;
            if (_botgiveBackupWriting != null) return "fail: the backup save is still being written; wait a few seconds";
            if (_botgiveBackupName != w[3]) return "fail: this changes the story for good; first `H backup-save " + w[3] + "` in this run and wait for it (book-undo then goes back)";
            BlueprintDialog dialog;
            Scenepick.Talk talk;
            if (w[2] == "pick")
            {
                List<Scenepick.Talk> talks = BotsceneLib.Talks(kind, null);
                string why;
                int index = Scenepick.PickTalk(talks, kind, null, out why);
                if (index < 0) return "skip: " + why;
                talk = talks[index];
                dialog = BotsceneLib.FindDialog(talk.Name);
            }
            else
            {
                dialog = BotsceneLib.FindDialog(w[2]);
                if (dialog == null) return "skip: no conversation named '" + w[2] + "'";
                if (dialog.Type.ToString() != kind) return "fail: '" + dialog.name + "' is a " + dialog.Type + " conversation, not " + kind;
                talk = BotsceneLib.DescribeTalk(dialog);
                string why = Scenepick.Why(talk);
                if (why != null) return "skip: '" + dialog.name + "': " + why;
            }
            if (dialog == null) return "fail: the blueprint went away";
            _botsceneOpened = dialog.name; _botsceneBackup = w[3];
            try { Dialogs.StartDialogWithoutTarget(dialog, null, game.Player.MainCharacter.Value); }
            catch (Exception ex) { Log("Co-op: test bot: opening " + dialog.name + " threw " + ex); return "fail: the game's StartDialogWithoutTarget threw " + ex.GetType().Name + ": " + ex.Message + " (go back: H book-undo)"; }
            Log("Co-op: test bot: opened " + kind + " conversation " + dialog.name + " out of its story place (backup '" + w[3] + "')");
            return "ok: opening " + Scenepick.Line(talk) + "; chapter " + game.Player.Chapter + ", day " + Math.Floor(game.Player.GameTime.TotalDays).ToString("0", CultureInfo.InvariantCulture) + ". To go back: H book-undo";
        }

        string BotsceneBookState()
        {
            Game game = Game.Instance;
            var d = Dialogs;
            var inv = CultureInfo.InvariantCulture;
            var names = new List<KeyValuePair<string, float>>();
            var stacks = new List<int>();
            foreach (UnitEntityData u in game.Player.Party)
            {
                if (u == null) continue;
                UnitPartWeariness part = u.Get<UnitPartWeariness>();
                names.Add(new KeyValuePair<string, float>(u.CharacterName, part != null ? part.FatigueHours : 0f));
                stacks.Add(part != null ? part.WearinessStacks : 0);
            }
            string clock = "chapter " + game.Player.Chapter + " day " + Math.Floor(game.Player.GameTime.TotalDays).ToString("0", inv) + " hours " + game.Player.GameTime.TotalHours.ToString("0.0", inv)
                + " weary " + Scenepick.Weary(names, stacks);
            if (d.Dialog == null) return "ok: no conversation (mode " + game.CurrentMode + ") type none cue none acting none " + clock;
            var answers = new List<string>();
            int n = 0;
            foreach (BlueprintAnswer a in d.Answers) { answers.Add(n + (BotsceneLib.Manual(a) ? "M" : "")); n++; }
            UnitEntityData acting = d.ActingUnit;
            return "ok: in '" + d.Dialog.name + "' type " + d.Dialog.Type + " cue " + (d.CurrentCue != null ? d.CurrentCue.name : "(none)") + " answers " + (answers.Count == 0 ? "-" : string.Join(",", answers.ToArray()))
                + " acting " + (acting != null ? acting.CharacterName.Replace(" ", "") : "none") + " " + clock;
        }

        string BotsceneBookAnswer(string[] w, Session session)
        {
            if (w.Length < 2) return "fail: book-answer <n|choose> [member]";
            var d = Dialogs;
            if (d.Dialog == null) return "fail: no conversation is open here";
            List<BlueprintAnswer> answers = d.Answers.ToList();
            int pick = -1;
            if (w[1] == "choose")
            {
                for (int i = 0; i < answers.Count && pick < 0; i++) if (BotsceneLib.Manual(answers[i])) pick = i;
                if (pick < 0) return "skip: no choose-character answer on offer in '" + d.Dialog.name + "' (" + answers.Count + " answer(s))";
            }
            else if (!int.TryParse(w[1], out pick) || pick < 0) return "fail: book-answer <n|choose> [member]";
            BlueprintAnswer chosen = answers.Count == 0 ? BlueprintRoot.Instance.Dialog.ContinueAnswer : answers[Math.Min(pick, answers.Count - 1)];
            UnitEntityData unit = null;
            if (BotsceneLib.Manual(chosen))
            {
                unit = w.Length > 2 ? BotUnit(w[2]) : Game.Instance.Player.MainCharacter.Value;
                if (unit == null) return "fail: no party member '" + w[2] + "'";
            }
            string inDialog = d.Dialog.name;
            d.SelectAnswer(chosen, unit);   // through the hook: a joined copy's choice goes to the host with the unit
            return "ok: chose '" + chosen.name + "'" + (unit != null ? " with " + unit.CharacterName + " acting" : "") + " (" + answers.Count + " offered) in '" + inDialog + "'"
                + (session.Mode == SessionMode.Client ? "; sent to the host" : "");
        }

        string BotsceneToChoose(Session session)
        {
            if (session.Mode != SessionMode.Host) return "fail: book-to-choose runs on the host";
            var d = Dialogs;
            if (d.Dialog == null) return "skip: the conversation ended without a choose-character step";
            List<BlueprintAnswer> answers = d.Answers.ToList();
            List<Scenepick.Offer> offers = BotsceneLib.Offers(answers);
            bool now;
            int index = Scenepick.TowardChoice(offers, out now);
            if (now) return "ok: a choose-character answer is on offer in '" + d.Dialog.name + "' at cue " + (d.CurrentCue != null ? d.CurrentCue.name : "(none)");
            if (index < 0 && answers.Count > 0) return "skip: no choose-character answer can be reached from cue " + (d.CurrentCue != null ? d.CurrentCue.name : "(none)") + " of '" + d.Dialog.name + "'";
            BlueprintAnswer chosen = answers.Count == 0 ? BlueprintRoot.Instance.Dialog.ContinueAnswer : answers[index];
            d.SelectAnswer(chosen, null);
            return "fail: not yet; chose '" + chosen.name + "' toward one";
        }

        string BotsceneThrough(string[] w, Session session)
        {
            if (session.Mode != SessionMode.Host) return "fail: book-through runs on the host";
            var d = Dialogs;
            if (d.Dialog == null) return "ok: the conversation has closed; mode " + Game.Instance.CurrentMode + ", chapter " + Game.Instance.Player.Chapter;
            List<BlueprintAnswer> answers = d.Answers.ToList();
            int index = Scenepick.Through(BotsceneLib.Offers(answers));
            BlueprintAnswer chosen = index < 0 ? BlueprintRoot.Instance.Dialog.ContinueAnswer : answers[index];
            UnitEntityData unit = null;
            if (BotsceneLib.Manual(chosen))
            {
                unit = w.Length > 1 ? BotUnit(w[1]) : Game.Instance.Player.MainCharacter.Value;
                if (unit == null) return "fail: no party member '" + w[1] + "'";
            }
            string inDialog = d.Dialog.name;
            d.SelectAnswer(chosen, unit);
            return "fail: still open; chose '" + chosen.name + "'" + (unit != null ? " with " + unit.CharacterName : "") + " in '" + inDialog + "'";
        }

        string BotsceneUndo(Session session)
        {
            if (_botsceneOpened == null) return "ok: nothing to undo (no book event or chapter screen was opened in this run)";
            if (session.Mode != SessionMode.Host) return "fail: only the host loads the backup";
            if (Dialogs.Dialog != null) { try { Dialogs.StopDialog(); } catch (Exception) { } }
            string result = BotgiveBackupLoad(new[] { "backup-load", _botsceneBackup }, session);
            if (result.StartsWith("ok", StringComparison.Ordinal)) _botsceneOpened = null;
            return result;
        }

        /// <summary>Joined copy: the host's cutscene messages (section C of GameBridge.cs), for cutscene-last and cutscene-state.</summary>
        void BotsceneHeard(string topic, Dictionary<string, string> v)
        {
            _botsceneMemory.Heard(topic, Value(v, "guid"), Value(v, "name"), Time.realtimeSinceStartup);
        }

        // In a nested class: its lambdas over game types must not become delegate caches of GameBridge itself (tools/coretypes).
        static class BotsceneLib
        {
            static readonly string[] FightMarks = { "StartCombat", "SwitchFaction", "Attack", "Hostile", "SwitchToEnemy", "JoinCombat" };

            internal static Cutscene Find(string id)
            {
                Cutscene byGuid = null;
                try { byGuid = ResourcesLibrary.TryGetBlueprint<Cutscene>(id); } catch (Exception) { }
                if (byGuid != null) return byGuid;
                return ResourcesLibrary.GetBlueprints<Cutscene>().FirstOrDefault(c => c != null && string.Equals(c.name, id, StringComparison.OrdinalIgnoreCase));
            }

            internal static List<Scenepick.Scene> Scenes(string filter)
            {
                var result = new List<Scenepick.Scene>();
                foreach (Cutscene c in ResourcesLibrary.GetBlueprints<Cutscene>())
                {
                    if (c == null || (!string.IsNullOrEmpty(filter) && c.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)) continue;
                    if (c.IsBackground) { result.Add(new Scenepick.Scene { Name = c.name, Guid = c.AssetGuid, Background = true }); continue; }
                    result.Add(Describe(c));
                }
                result.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
                return result;
            }

            /// <summary>What a cutscene does, worked out in the loaded area (Scenepick.Scene).</summary>
            internal static Scenepick.Scene Describe(Cutscene c)
            {
                var s = new Scenepick.Scene { Name = c.name, Guid = c.AssetGuid, Background = c.IsBackground };
                if (c.DefaultParameters != null && c.DefaultParameters.Parameters != null)
                    foreach (var p in c.DefaultParameters.Parameters)
                    {
                        try { if (p != null) p.GetValue(); } catch (Exception) { s.ParamsOk = false; }
                    }
                var party = new HashSet<UnitEntityData>(Game.Instance.Player.Party);
                var visited = new HashSet<Gate>();
                var open = new Queue<KeyValuePair<Gate, float>>();
                open.Enqueue(new KeyValuePair<Gate, float>(c, 0f));
                while (open.Count > 0 && visited.Count < 100)
                {
                    var at = open.Dequeue();
                    if (at.Key == null || !visited.Add(at.Key)) continue;
                    s.DelaySeconds = Math.Max(s.DelaySeconds, at.Value);
                    if (at.Key.StartedTracks == null) continue;
                    foreach (Track track in at.Key.StartedTracks)
                    {
                        if (track == null) continue;
                        if (track.Repeat) s.Repeats = true;
                        float wait = 0f;
                        if (track.Commands != null)
                            foreach (CommandBase cmd in track.Commands)
                            {
                                if (cmd == null) continue;
                                s.Commands.Add(cmd.GetType().Name);
                                var delay = cmd as CommandDelay;
                                if (delay != null) wait += delay.Random ? Math.Max(delay.Time, delay.MaxTime) : delay.Time;
                                var locks = cmd as CommandLockControls;
                                if (locks != null && locks.Lock) s.Locks = true;
                                try
                                {
                                    UnitEntityData unit = cmd.GetControlledUnit();
                                    if (unit != null && party.Contains(unit) && s.HoldsParty == "") s.HoldsParty = unit.CharacterName.Replace(" ", "");
                                }
                                catch (Exception) { s.UnitsOk = false; }
                            }
                        s.DelaySeconds = Math.Max(s.DelaySeconds, at.Value + wait);
                        if (track.EndGate != null) open.Enqueue(new KeyValuePair<Gate, float>(track.EndGate, at.Value + wait));
                    }
                }
                return s;
            }

            /// <summary>Foreground cutscenes playing on this copy, "name(guid)".</summary>
            internal static List<string> PlayingHere()
            {
                var result = new List<string>();
                foreach (CutscenePlayerData data in Game.Instance.State.Cutscenes)
                    if (data != null && !data.Destroyed && !data.IsFinished && data.Cutscene != null && !data.Cutscene.IsBackground)
                        result.Add(data.Cutscene.name + "(" + data.Cutscene.AssetGuid + ")");
                return result;
            }

            internal static List<string> StopAll()
            {
                var stopped = new List<string>();
                foreach (CutscenePlayerData data in Game.Instance.State.Cutscenes.ToList())
                    if (data != null && !data.Destroyed && !data.IsFinished && data.Cutscene != null && !data.Cutscene.IsBackground)
                    {
                        try { data.Stop(); stopped.Add(data.Cutscene.name); } catch (Exception ex) { stopped.Add(data.Cutscene.name + " (threw " + ex.GetType().Name + ")"); }
                    }
                return stopped;
            }

            /// <summary>Party members a cutscene holds on this copy, or "none".</summary>
            internal static string Held()
            {
                var held = new List<string>();
                foreach (UnitEntityData u in Game.Instance.Player.Party)
                    if (u != null && CutsceneControlledUnit.GetControllingPlayer(u) != null) held.Add(u.CharacterName.Replace(" ", ""));
                return held.Count == 0 ? "none" : string.Join(",", held.ToArray());
            }

            internal static BlueprintDialog FindDialog(string name)
            {
                return ResourcesLibrary.GetBlueprints<BlueprintDialog>().FirstOrDefault(x => x != null && string.Equals(x.name, name, StringComparison.OrdinalIgnoreCase));
            }

            internal static List<Scenepick.Talk> Talks(string kind, string filter)
            {
                var result = new List<Scenepick.Talk>();
                foreach (BlueprintDialog d in ResourcesLibrary.GetBlueprints<BlueprintDialog>())
                {
                    if (d == null || (kind != "" && d.Type.ToString() != kind)) continue;
                    if (!string.IsNullOrEmpty(filter) && d.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    result.Add(DescribeTalk(d));
                }
                result.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
                return result;
            }

            internal static bool Manual(BlueprintAnswer a)
            {
                return a != null && a.CharacterSelection != null && a.CharacterSelection.SelectionType == Kingmaker.DialogSystem.CharacterSelection.Type.Manual;
            }

            /// <summary>A walk of the conversation's cues and answers (Scenepick.Talk).</summary>
            internal static Scenepick.Talk DescribeTalk(BlueprintDialog d)
            {
                var t = new Scenepick.Talk { Name = d.name, Kind = d.Type.ToString() };
                try { t.Startable = (d.Conditions == null || d.Conditions.Check(null)) && d.FirstCue != null && d.FirstCue.Cues != null && d.FirstCue.Cues.Any(c => c != null && c.CanShow()); }
                catch (Exception) { t.Startable = false; }
                Scan(d.StartActions, t, 0); Scan(d.FinishActions, t, 0);
                var visited = new HashSet<BlueprintScriptableObject>();
                var open = new Queue<BlueprintScriptableObject>();
                if (d.FirstCue != null && d.FirstCue.Cues != null) foreach (var c in d.FirstCue.Cues) open.Enqueue(c);
                while (open.Count > 0 && visited.Count < 600)
                {
                    BlueprintScriptableObject node = open.Dequeue();
                    if (node == null || !visited.Add(node)) continue;
                    foreach (BlueprintScriptableObject next in Next(node, t)) open.Enqueue(next);
                }
                t.Nodes = visited.Count;
                return t;
            }

            /// <summary>The nodes after this one; with a Talk, also notes what the node's actions do.</summary>
            internal static List<BlueprintScriptableObject> Next(BlueprintScriptableObject node, Scenepick.Talk t)
            {
                var next = new List<BlueprintScriptableObject>();
                var cue = node as BlueprintCue;
                var page = node as BlueprintBookPage;
                var answer = node as BlueprintAnswer;
                var list = node as BlueprintAnswersList;
                var sequence = node as BlueprintCueSequence;
                var check = node as BlueprintCheck;
                if (cue != null)
                {
                    if (t != null) { Scan(cue.OnShow, t, 0); Scan(cue.OnStop, t, 0); }
                    if (cue.Answers != null) next.AddRange(cue.Answers.Cast<BlueprintScriptableObject>());
                    if (cue.Continue != null && cue.Continue.Cues != null) next.AddRange(cue.Continue.Cues.Cast<BlueprintScriptableObject>());
                }
                if (page != null)
                {
                    if (t != null) Scan(page.OnShow, t, 0);
                    if (page.Cues != null) next.AddRange(page.Cues.Cast<BlueprintScriptableObject>());
                    if (page.Answers != null) next.AddRange(page.Answers.Cast<BlueprintScriptableObject>());
                }
                if (answer != null)
                {
                    if (t != null) { Scan(answer.OnSelect, t, 0); if (Manual(answer)) t.Choices++; }
                    if (answer.NextCue != null && answer.NextCue.Cues != null) next.AddRange(answer.NextCue.Cues.Cast<BlueprintScriptableObject>());
                }
                if (list != null && list.Answers != null) next.AddRange(list.Answers.Cast<BlueprintScriptableObject>());
                if (sequence != null)
                {
                    if (sequence.Cues != null) next.AddRange(sequence.Cues.Cast<BlueprintScriptableObject>());
                    if (sequence.Exit != null)
                    {
                        if (sequence.Exit.Answers != null) next.AddRange(sequence.Exit.Answers.Cast<BlueprintScriptableObject>());
                        if (sequence.Exit.Continue != null && sequence.Exit.Continue.Cues != null) next.AddRange(sequence.Exit.Continue.Cues.Cast<BlueprintScriptableObject>());
                    }
                }
                if (check != null) { next.Add(check.Success); next.Add(check.Fail); }
                return next;
            }

            /// <summary>Notes a TimeSkip, a SwitchChapter, a fight or a trade among the actions (and the action lists inside them, three deep).</summary>
            static void Scan(ActionList actions, Scenepick.Talk t, int depth)
            {
                if (actions == null || actions.Actions == null || depth > 3) return;
                foreach (GameAction a in actions.Actions)
                {
                    if (a == null) continue;
                    string name = a.GetType().Name;
                    if (a is Kingmaker.Designers.EventConditionActionSystem.Actions.TimeSkip) t.TimeSkip = true;
                    var chapter = a as Kingmaker.Designers.EventConditionActionSystem.Actions.SwitchChapter;
                    if (chapter != null) t.Chapter = Math.Max(t.Chapter, chapter.Chapter);
                    if (name.IndexOf("StartTrade", StringComparison.Ordinal) >= 0) t.Trade = true;
                    foreach (string mark in FightMarks) if (name.IndexOf(mark, StringComparison.Ordinal) >= 0) t.Fight = true;
                    foreach (System.Reflection.FieldInfo f in a.GetType().GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
                        if (f.FieldType == typeof(ActionList)) Scan(f.GetValue(a) as ActionList, t, depth + 1);
                }
            }

            /// <summary>The answers on offer as Scenepick sees them.</summary>
            internal static List<Scenepick.Offer> Offers(List<BlueprintAnswer> answers)
            {
                var result = new List<Scenepick.Offer>();
                foreach (BlueprintAnswer a in answers)
                {
                    var o = new Scenepick.Offer { Manual = Manual(a) };
                    try { o.Selectable = a.CanSelect(); } catch (Exception) { o.Selectable = false; }
                    string found;
                    o.Risky = DialogDistance(a, "fight", true, out found) <= 2 || DialogDistance(a, "trade", true, out found) <= 2;
                    o.ToChoice = ToChoice(a);
                    result.Add(o);
                }
                return result;
            }

            /// <summary>Steps from an answer to the nearest choose-character answer through what can show now (int.MaxValue none).</summary>
            static int ToChoice(BlueprintAnswer start)
            {
                var visited = new HashSet<BlueprintScriptableObject>();
                var open = new Queue<KeyValuePair<BlueprintScriptableObject, int>>();
                open.Enqueue(new KeyValuePair<BlueprintScriptableObject, int>(start, 0));
                while (open.Count > 0 && visited.Count < 400)
                {
                    var at = open.Dequeue();
                    if (at.Key == null || !visited.Add(at.Key)) continue;
                    var answer = at.Key as BlueprintAnswer;
                    var cueBase = at.Key as BlueprintCueBase;
                    try
                    {
                        if (cueBase != null && !cueBase.CanShow()) continue;
                        if (answer != null && !answer.CanShow()) continue;
                    }
                    catch (Exception) { continue; }
                    if (answer != null && Manual(answer)) return at.Value;
                    foreach (BlueprintScriptableObject next in Next(at.Key, null)) open.Enqueue(new KeyValuePair<BlueprintScriptableObject, int>(next, at.Value + 1));
                }
                return int.MaxValue;
            }
        }
#endif
    }
}
