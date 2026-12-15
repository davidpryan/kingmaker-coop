using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.AreaLogic.Cutscenes.Commands;
using Kingmaker.GameModes;
#endif
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "scenetalk" part (switch "scenetalk"; rule and reasons in src/Scenetalk.cs). Checked in the
    // 2.1.7b IL (Assembly-CSharp of the test copy, read with Mono.Cecil 2026-12-09):
    // - CommandStartDialog.OnRun(player) starts the conversation (StartDialogWithUnit or StartDialogWithoutTarget, both
    //   through the private DialogController.StartDialog our prefix cancels on a joined copy), THEN takes its private
    //   nested Finisher from player.GetCommandData and calls Subscribe(dialog, cutscene), which sets Finished = false and
    //   subscribes it to the EventBus. IsFinished(player) is that Finisher's Finished.
    // - Finisher implements the public Kingmaker.PubSubSystem.IDialogFinishHandler: HandleDialogFinished(success) sets
    //   Finished = true (logs an error when success is false) and unsubscribes. The only other implementer is
    //   GlobalMapRules (clears a world-map encounter), so this part never raises the event on the bus: it calls the one
    //   Finisher waiting for the conversation, found in CutscenePlayerData.m_CommandData (as scenestep reads it).
    // What this part does, joined copy only, switch on:
    // - OnDialogStart's cancel notes the ask (SceneTalk.LocalAsked).
    // - The host's dialog.start / dialog.end are noted on arrival (before they wait in _dialogSteps).
    // - DialogTick lets the host's start run while a cutscene is on screen when this copy's cutscene asked for it.
    // - Every frame (from DialogTick) the asks SceneTalk.Due names are released: the waiting Finisher is told
    //   HandleDialogFinished(true), next frame or later (never inside OnRun, whose Subscribe would undo it).
    // Never run in the game when written.
    public partial class GameBridge
    {
        readonly SceneTalk _sceneTalk = new SceneTalk();
        static FieldInfo _talkFinisherDialog;
        static bool _talkLookupsTried;

        bool SceneTalkOn { get { return FeatureSwitches.On(FeatureSwitches.SceneTalk) && Session != null && Session.Mode == SessionMode.Client; } }

        /// <summary>From OnDialogStart, a joined copy's cancel: this copy's game asked for the conversation.</summary>
        void SceneTalkAsked(string guid, string name)
        {
            if (!SceneTalkOn) return;
            _sceneTalk.LocalAsked(guid, name, Time.realtimeSinceStartup);
        }

        /// <summary>From OnGameMessage, a joined copy: the host's dialog.start / dialog.end as they arrive.</summary>
        void SceneTalkHeard(string topic, Dictionary<string, string> v)
        {
            if (Session == null || Session.Mode != SessionMode.Client) return;
            if (topic == "dialog.start") _sceneTalk.HostStarted(Value(v, "dialog"), Time.realtimeSinceStartup);
            else if (topic == "dialog.end") _sceneTalk.HostEnded(Time.realtimeSinceStartup);
            else if (topic == "dialog.replaced") _sceneTalk.HostRefused(Value(v, "dialog"), Time.realtimeSinceStartup);   // switch "dlgreplace": the host's game let its own waiting command go
        }

        /// <summary>DialogTick: may the host's start for this conversation run while a cutscene is on screen here?</summary>
        bool SceneTalkMayStart(string guid)
        {
            if (!SceneTalkOn || !_sceneTalk.MayStartInCutscene(guid)) return false;
            Log("Co-op: scene talk: the host's conversation starts here inside the cutscene that asked for it");
            return true;
        }

        /// <summary>DialogTick: may the host's start, past its usual patience, go on waiting for the cutscene on screen here?</summary>
        bool SceneTalkKeepWaiting(string guid, string name, float waited)
        {
            if (!SceneTalkOn || !_sceneTalk.KeepWaitingInCutscene(guid, waited)) return false;
            if (!_sceneTalkLongWaitSaid.Contains(guid))
            {
                _sceneTalkLongWaitSaid.Add(guid);
                Log("Co-op: scene talk: the host's '" + name + "' waits for the cutscene here (up to " + SceneTalk.CutsceneStartPatience + " s): the host's conversation is still open");
            }
            return true;
        }
        readonly HashSet<string> _sceneTalkLongWaitSaid = new HashSet<string>();

        /// <summary>DialogTick: the host's start for this conversation was played here.</summary>
        void SceneTalkStartedHere(string guid) { _sceneTalk.StartedHere(guid); }

        bool SceneTalkStartQueued(string guid)
        {
            foreach (DialogStep s in _dialogSteps) if (s.Kind == "dialog.start" && Value(s.Values, "dialog") == guid) return true;
            return false;
        }

        /// <summary>Every frame on a joined copy (from DialogTick), in game: release the asks whose host conversation is over.</summary>
        void SceneTalkTick()
        {
            if (!SceneTalkOn) { if (_sceneTalk.WaitingCount > 0) _sceneTalk.Reset(); return; }
            if (_sceneTalk.WaitingCount == 0) return;
            string open = Dialogs.Dialog != null ? Dialogs.Dialog.AssetGuid : "";
            foreach (SceneTalk.Release r in _sceneTalk.Due(SceneTalkStartQueued, open, Time.realtimeSinceStartup))
            {
                int n = SceneTalkFinish(r.Guid);
                Log("Co-op: scene talk: '" + r.Name + "': " + r.Why + "; " + (n > 0 ? "the cutscene waiting for it goes on (" + n + " command(s))" : "no cutscene here waits for it"));
            }
            foreach (string l in _sceneTalk.TakeSaid()) Log(l);
        }

        // ---- the host's start played here: did it begin? (rule and reasons in src/Dlgbegin.cs)
        readonly DialogBeginCheck _dlgBegin = new DialogBeginCheck();
        Dictionary<string, string> _dlgBeginValues;

        /// <summary>DialogTick, a joined copy has just played the host's start.</summary>
        void DialogBeginPlayed(string guid, string name, Dictionary<string, string> values)
        {
            if (!SceneTalkOn) return;
            _dlgBegin.Played(guid, name, Time.realtimeSinceStartup);
            _dlgBeginValues = values;
        }

        /// <summary>From OnGameMessage, a joined copy: the host's dialog.start / dialog.end as they arrive.</summary>
        void DialogBeginHeard(string topic, Dictionary<string, string> v)
        {
            if (topic == "dialog.end") _dlgBegin.HostMovedOn(null);
            else if (topic == "dialog.start") _dlgBegin.HostMovedOn(Value(v, "dialog"));
        }

        /// <summary>Every frame on a joined copy in game (from DialogTick): play a start again that the game did not begin.</summary>
        void DialogBeginTick()
        {
            if (!SceneTalkOn || _dlgBegin.Watching == "" || SceneTalkStartQueued(_dlgBegin.Watching)) return;
            var d = Dialogs;
            DialogBeginCheck.Verdict verdict = _dlgBegin.Tick(d.Dialog != null ? d.Dialog.AssetGuid : "", Time.realtimeSinceStartup);
            if (verdict == DialogBeginCheck.Verdict.Again && _dlgBeginValues != null)
            {
                Log(_dlgBegin.LastSaid);
                _dialogSteps.Insert(0, new DialogStep { Kind = "dialog.start", Values = _dlgBeginValues, Due = 0f });
            }
            else if (verdict == DialogBeginCheck.Verdict.Began && _dlgBegin.LastSaid != "") Log(_dlgBegin.LastSaid);
            else if (verdict == DialogBeginCheck.Verdict.GiveUp) OutOfStep(_dlgBegin.LastSaid);
        }

        // ---- the host's conversation begun with speakers not required (rule and reasons in src/Dlgfree.cs)
        readonly DialogSpeakerFree _dlgFree = new DialogSpeakerFree();
        IDisposable _dlgFreeToken;

        /// <summary>Host, AfterDialogBegan: mark the start when the game's DialogController.IgnoreRequiredSpeakers is on.</summary>
        void DialogSpeakerFreeMark(Dictionary<string, string> v)
        {
            if (FeatureSwitches.On(FeatureSwitches.SceneTalk)) DialogSpeakerFree.Mark(v, Kingmaker.Controllers.Dialog.DialogController.IgnoreRequiredSpeakers);
        }

        /// <summary>DialogTick, a joined copy about to play the host's start.</summary>
        void DialogSpeakerFreePlaying(Dictionary<string, string> v)
        {
            if (!SceneTalkOn) return;
            DialogSpeakerFreeApply(_dlgFree.Playing(v, Time.realtimeSinceStartup), Value(v, "name"));
        }

        /// <summary>Every frame on a joined copy (from DialogTick): give the setting back once the conversation is over here.</summary>
        void DialogSpeakerFreeTick()
        {
            if (!_dlgFree.Held) return;
            DialogSpeakerFreeApply(_dlgFree.Tick(Dialogs.Dialog != null, Time.realtimeSinceStartup), null);
        }

        /// <summary>A load, or this copy is no longer a joined one: give a held setting back (whatever the switch says now).</summary>
        void DialogSpeakerFreeReset()
        {
            if (_dlgFree.Held) DialogSpeakerFreeApply(_dlgFree.Reset(), null);
        }

        void DialogSpeakerFreeApply(DialogSpeakerFree.Act act, string name)
        {
            if (act == DialogSpeakerFree.Act.Take)
            {
                if (_dlgFreeToken == null) _dlgFreeToken = Kingmaker.Controllers.Dialog.DialogController.MakeSpeakersNotRequired();
                Log("Co-op: the host began '" + name + "' with speakers not required; the same here until it is over");
            }
            else if (act == DialogSpeakerFree.Act.Release)
            {
                var token = _dlgFreeToken;
                _dlgFreeToken = null;
                if (token != null) token.Dispose();
                Log("Co-op: speakers required again here (the host's conversation begun without them is over)");
            }
        }

        /// <summary>Bot "scene-talk [released|settled]".</summary>
        string SceneTalkBot(string[] w)
        {
            return _sceneTalk.BotAnswer(w.Length > 1 ? w[1] : "", FeatureSwitches.On(FeatureSwitches.SceneTalk), Session != null && Session.Mode == SessionMode.Client);
        }

#if !COOP_STUBS
        /// <summary>Tells every cutscene command here that waits for this conversation that it is over. Returns how many.</summary>
        int SceneTalkFinish(string guid)
        {
            SceneLookups();
            if (_sceneCommandDataField == null) { Once("scenetalk-field", "Co-op: scene talk: CutscenePlayerData.m_CommandData not found; a cutscene here may keep waiting"); return 0; }
            int finished = 0;
            var players = new List<CutscenePlayerData>();
            foreach (CutscenePlayerData p in Game.Instance.State.Cutscenes) players.Add(p);
            foreach (CutscenePlayerData p in players)
            {
                if (p == null || p.IsFinished) continue;
                var data = _sceneCommandDataField.GetValue(p) as IDictionary;
                if (data == null) continue;
                var waiting = new List<Kingmaker.PubSubSystem.IDialogFinishHandler>();
                foreach (DictionaryEntry e in data)
                {
                    var command = e.Key as CommandStartDialog;
                    var finisher = e.Value as Kingmaker.PubSubSystem.IDialogFinishHandler;
                    if (command == null || finisher == null || TalkFinished(finisher)) continue;
                    if (TalkDialogGuid(finisher, command) != guid) continue;
                    waiting.Add(finisher);
                }
                foreach (var f in waiting) { f.HandleDialogFinished(true); finished++; }
            }
            return finished;
        }

        static bool TalkFinished(object finisher)
        {
            PropertyInfo p = finisher.GetType().GetProperty("Finished", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return p != null && p.GetValue(finisher, null) is bool && (bool)p.GetValue(finisher, null);
        }

        /// <summary>The conversation a Finisher waits for (its m_Dialog, set by Subscribe), else the command's own Dialog.</summary>
        static string TalkDialogGuid(object finisher, CommandStartDialog command)
        {
            if (!_talkLookupsTried)
            {
                _talkLookupsTried = true;
                _talkFinisherDialog = finisher.GetType().GetField("m_Dialog", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            }
            var d = _talkFinisherDialog != null ? _talkFinisherDialog.GetValue(finisher) as Kingmaker.Blueprints.BlueprintScriptableObject : null;
            if (d == null) d = command.Dialog;
            return d != null ? d.AssetGuid : "";
        }
#else
        int SceneTalkFinish(string guid) { return 0; }
#endif
    }
}
