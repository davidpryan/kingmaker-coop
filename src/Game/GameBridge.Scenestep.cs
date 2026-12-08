using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
#if !COOP_STUBS
using Harmony12;
using Kingmaker;
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.AreaLogic.Cutscenes.Commands;
using Kingmaker.GameModes;
#endif
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "scenestep" part (game-data scan row 2; switch "scenesteps"; rule and reasons in
    // src/Scenestep.cs). Checked in the 2.1.7b IL (Assembly-CSharp of the test copy, read with Mono.Cecil 2026-12-07):
    // - CutscenePlayerData.TrackData.Tick(player): while IsPlaying it adds TimeController.DeltaTime to PlayTime, calls
    //   the command's SetTime, and when IsFinished stops it (IsPlaying = false); then, still in the same Tick, when not
    //   playing it calls the private StartNextCommand(); when the track IsFinished after that and is not a repeating
    //   one, it signals EndGate once (SignalSent). A repeating track sets CommandIndex = -1 instead.
    // - StartNextCommand(): CommandIndex++; past the last command returns (the track is finished); else the command's
    //   EntryCondition is checked (OnFail: RemoveTrack takes it out of StartGate.StartedTracks, FinishTrack calls
    //   ForceStop, SkipCommand returns with IsPlaying false so the next Tick moves on) and StartCommand() runs it:
    //   StartGate.Player.m_CommandData[command] = null, command.Run(player) (OnRun, then OnTurnOn), PlayTime = 0,
    //   IsPlaying = IsContinuous || !IsFinished(player).
    // - CommandDelay.OnRun: Data.Time = Random ? Random.Range(Time, MaxTime) : Time (Data is a private nested class
    //   with public fields); SetTime sets Data.Finished = time >= Data.Time.
    //   CommandUnitPlayCutsceneAnimation.OnRun: with m_FiniteLoopRandomDuration, Data.FiniteLoopDuration =
    //   Random.Range(m_FiniteLoopDuration, m_FiniteLoorDurationMax); SetTime compares with it.
    // - GateData.Activate(): marks it activated, ForceStops every IncomingTracks track (an Or gate stops the others),
    //   then sets CommandIndex = -1 on each StartedTracks track (they start again from the top on their next Tick).
    //   CutscenePlayerData.ActivateGate(gate) calls Activate, then StopExtraTracksOnStart() unless the gate's
    //   ActivationMode is AllTracks (0).
    // - GateData.StopExtraTracksOnStart(): the candidates are the started tracks with commands whose first command's
    //   EntryCondition holds; one is kept (FirstTrack: the first; RandomTrack: Random.Range(0, n)); every other started
    //   track gets CommandIndex = Commands.Count and IsPlaying = false, and signals its EndGate when the gate's
    //   WhenTrackIsSkipped is SignalGate (0), the EndGate is set and the track is not continuous.
    // - TrackData: public fields PlayTime, IsPlaying, StartGate, EndGate, TrackIndex, CommandIndex, SignalSent;
    //   properties Track, Command, IsFinished, IsRepeat. GateData: public Gate, IncomingTracks, StartedTracks, Player.
    //   CutscenePlayerData is an entity: UniqueId, kept in saves.
    // What this part does with it:
    // - Both roles, prefix on GateData.Activate: counts the activation of each started track (Scenestep.Activated).
    // - Host, postfix on StartNextCommand: sends the track's new CommandIndex ("scene.step") with the random value the
    //   command just took; postfix on Activate: sends the end of the incoming tracks it force-stopped; postfix on
    //   StopExtraTracksOnStart: sends each track it stopped as skipped.
    // - Joined copy, prefix on StartNextCommand: asks Scenestep.Next; Hold returns false (the track waits a frame;
    //   nothing moved), Skip stops the track as StopExtraTracksOnStart would, Free lets it run; postfix: writes the
    //   host's random value into the command's data. Prefix on StopExtraTracksOnStart: while the cutscene is driven by
    //   the host the pick is not made here (each track waits for the host's: kept ones go, stopped ones are skipped);
    //   if the cutscene is let go before any of the gate's tracks started, the game's own pick is made then.
    // Background cutscenes and repeating tracks are left alone. None of this has run in the game.
    public partial class GameBridge
    {
        readonly Scenestep _scenestep = new Scenestep();
        sealed class SceneTrackMemo { public int LastSent = int.MinValue; }
        readonly ConditionalWeakTable<object, SceneTrackMemo> _sceneMemos = new ConditionalWeakTable<object, SceneTrackMemo>();
        object _sceneCurrent;              // joined copy: the TrackData whose next command was let go in this StartNextCommand
        int _sceneCurrentNext = -2;
        readonly List<object> _sceneDeferred = new List<object>();   // joined copy: GateData whose pick waits for the host's
        bool _scenePickBypass;
        double _sceneTickAt;
        static FieldInfo _sceneCommandDataField, _sceneAnimRandomField;
        static bool _sceneLookupsTried;

        static bool SceneStepsOn { get { return FeatureSwitches.On(FeatureSwitches.SceneSteps); } }
        static double SceneNow { get { return Time.realtimeSinceStartup; } }

        void SceneSay()
        {
            List<string> lines = _scenestep.TakeSaid();
            foreach (string l in lines) Log(l);
        }

        /// <summary>Every frame from GapsTick: housekeeping once a second.</summary>
        void ScenestepTick()
        {
            double now = SceneNow;
            if (now < _sceneTickAt) return;
            _sceneTickAt = now + 1;
            if (!Mirroring) { if (_scenestep.HostScenes + _scenestep.LocalScenes > 0) _scenestep.Reset(); _sceneDeferred.Clear(); return; }
            _scenestep.Tick(now);
            if (_sceneDeferred.Count > 64) _sceneDeferred.Clear();
            SceneSay();
        }

        /// <summary>Section C: the host's "cutscene.start" values for this part (added to the message).</summary>
        static void SceneStartValues(Dictionary<string, string> v, string uniqueId)
        {
            v["id"] = uniqueId ?? "";
            if (SceneStepsOn) v["steps"] = "1";
        }

        /// <summary>Section C: the host's cutscene messages, on a joined copy.</summary>
        void SceneHeard(string topic, Dictionary<string, string> v)
        {
            if (Session == null || Session.Mode != SessionMode.Client) return;
            string id = Value(v, "id");
            if (topic == "cutscene.start") _scenestep.HostStarted(id, Value(v, "guid"), Value(v, "name"), Value(v, "steps") == "1", SceneNow);
            else if (topic == "cutscene.end") _scenestep.HostEnded(id, SceneNow);
            else if (topic == Scenestep.Topic) _scenestep.HostStep(v, SceneNow);
        }

        /// <summary>Bot "cutscene-steps [synced|reset]" (see Scenestep.BotAnswer; reset: the counters only, between rounds).</summary>
        string ScenestepBot(string[] w)
        {
            if (w.Length > 1 && w[1] == "reset") { _scenestep.ResetCounters(); return "ok: cutscene step counters reset"; }
            bool synced = w.Length > 1 && w[1] == "synced";
            return _scenestep.BotAnswer(synced, SceneStepsOn, Session != null && Session.Mode == SessionMode.Client);
        }

#if !COOP_STUBS
        static void SceneLookups()
        {
            if (_sceneLookupsTried) return;
            _sceneLookupsTried = true;
            _sceneCommandDataField = AccessTools.Field(typeof(CutscenePlayerData), "m_CommandData");
            _sceneAnimRandomField = AccessTools.Field(typeof(CommandUnitPlayCutsceneAnimation), "m_FiniteLoopRandomDuration");
        }

        /// <summary>The cutscene of a track, when this part looks at it: a foreground cutscene, a track that does not repeat.</summary>
        static CutscenePlayerData SceneOf(CutscenePlayerData.TrackData t)
        {
            if (t == null || t.StartGate == null || t.StartGate.Gate == null) return null;
            CutscenePlayerData p = t.StartGate.Player;
            if (!Foreground(p) || t.Track == null || t.Track.Repeat || t.Track.Commands == null) return null;
            return p;
        }

        static string SceneGate(CutscenePlayerData.TrackData t) { return t.StartGate.Gate.AssetGuid; }

        static bool SceneDialogOpen { get { return Game.Instance != null && Game.Instance.CurrentMode == GameModeType.Dialog; } }

        static object SceneCommandData(CutscenePlayerData p, CommandBase c)
        {
            SceneLookups();
            if (_sceneCommandDataField == null || p == null || c == null) return null;
            var d = _sceneCommandDataField.GetValue(p) as IDictionary;
            return d != null && d.Contains(c) ? d[c] : null;
        }

        /// <summary>The random value the command at the track's index took, as sent; null when it took none.</summary>
        static string SceneRandomValue(CutscenePlayerData.TrackData t, CutscenePlayerData p)
        {
            int i = t.CommandIndex;
            if (i < 0 || i >= t.Track.Commands.Count) return null;
            CommandBase c = t.Track.Commands[i];
            string kind = SceneRandomKind(c);
            if (kind == null) return null;
            object data = SceneCommandData(p, c);
            FieldInfo f = data == null ? null : data.GetType().GetField(kind == "d" ? "Time" : "FiniteLoopDuration", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f == null || f.FieldType != typeof(float)) return null;
            return Scenestep.Value(kind, (float)f.GetValue(data));
        }

        /// <summary>"d" for a CommandDelay with a random wait, "a" for an animation with a random loop time, else null.</summary>
        static string SceneRandomKind(CommandBase c)
        {
            var delay = c as CommandDelay;
            if (delay != null) return delay.Random ? "d" : null;
            var anim = c as CommandUnitPlayCutsceneAnimation;
            if (anim == null) return null;
            SceneLookups();
            return _sceneAnimRandomField != null && _sceneAnimRandomField.GetValue(anim) is bool && (bool)_sceneAnimRandomField.GetValue(anim) ? "a" : null;
        }

        /// <summary>Joined copy: writes the host's random value into the command this copy just started.</summary>
        void SceneApplyValue(CutscenePlayerData.TrackData t, CutscenePlayerData p, string value)
        {
            CommandBase c = t.Command;
            string kind = SceneRandomKind(c);
            float number;
            if (kind == null || !Scenestep.ParseValue(value, kind, out number)) return;
            object data = SceneCommandData(p, c);
            FieldInfo f = data == null ? null : data.GetType().GetField(kind == "d" ? "Time" : "FiniteLoopDuration", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f == null || f.FieldType != typeof(float)) { Once("scenestep-value", "Co-op: cutscene steps: the host's random value could not be written here (" + c.GetType().Name + " data not found)"); return; }
            f.SetValue(data, number);
        }

        // ---------------------------------------------------------------- host

        void SceneHostReport(CutscenePlayerData.TrackData t, bool skipped)
        {
            CutscenePlayerData p = SceneOf(t);
            if (p == null) return;
            SceneTrackMemo memo = _sceneMemos.GetOrCreateValue(t);
            int idx = t.CommandIndex;
            if (idx < 0 || (idx == memo.LastSent && !skipped)) return;
            memo.LastSent = idx;
            string gate = SceneGate(t);
            int pass = _scenestep.Pass(p.UniqueId, p.Cutscene.AssetGuid, gate, t.TrackIndex, SceneNow);
            Session.SendGame("scene.step", Scenestep.Step(p.UniqueId, gate, t.TrackIndex, pass, idx, skipped, skipped ? null : SceneRandomValue(t, p)));
            _scenestep.StepsSent++;
        }

        bool SceneHosting { get { return Session != null && Session.Mode == SessionMode.Host && SceneStepsOn; } }
        bool SceneJoined { get { return Session != null && Session.Mode == SessionMode.Client && SceneStepsOn; } }

        // ---------------------------------------------------------------- hooks (via Hooks in Main.cs)

        /// <summary>Prefix on TrackData.StartNextCommand(). False: the track waits this frame (joined copy only).</summary>
        public bool SceneNextBefore(CutscenePlayerData.TrackData t)
        {
            _sceneCurrent = null;
            if (!SceneJoined) return true;
            CutscenePlayerData p = SceneOf(t);
            if (p == null) return true;
            int count = t.Track.Commands.Count;
            int next = t.CommandIndex + 1;
            if (t.CommandIndex >= count) return true;
            string gate = SceneGate(t);
            Scenestep.Verdict verdict = _scenestep.Next(p.UniqueId, p.Cutscene.AssetGuid, gate, t.TrackIndex, next, count, SceneDialogOpen, SceneNow);
            SceneSay();
            switch (verdict)
            {
                case Scenestep.Verdict.Hold: return false;
                case Scenestep.Verdict.Skip: SceneSkipTrack(t); return false;
                case Scenestep.Verdict.Go: _sceneCurrent = t; _sceneCurrentNext = next; return true;
                default: SceneLetGo(p); return true;
            }
        }

        /// <summary>Postfix on TrackData.StartNextCommand(): the host sends; a joined copy takes the host's random value.</summary>
        public void SceneNextAfter(CutscenePlayerData.TrackData t)
        {
            if (SceneHosting) { SceneHostReport(t, false); return; }
            if (_sceneCurrent == null || !ReferenceEquals(_sceneCurrent, t)) return;
            _sceneCurrent = null;
            CutscenePlayerData p = SceneOf(t);
            if (p == null || t.CommandIndex != _sceneCurrentNext || t.CommandIndex >= t.Track.Commands.Count) return;
            string value = _scenestep.HostValue(p.UniqueId, SceneGate(t), t.TrackIndex, t.CommandIndex, SceneNow);
            if (value != null) SceneApplyValue(t, p, value);
        }

        /// <summary>Prefix on GateData.Activate(): one more activation of each of its tracks (both roles).</summary>
        public void SceneGateActivating(CutscenePlayerData.GateData g)
        {
            if (!Mirroring || !SceneStepsOn || g == null || g.Gate == null || !Foreground(g.Player) || g.StartedTracks == null) return;
            var tracks = new int[g.StartedTracks.Count];
            for (int i = 0; i < tracks.Length; i++)
            {
                CutscenePlayerData.TrackData t = g.StartedTracks[i];
                tracks[i] = t != null ? t.TrackIndex : -1;
                if (t != null) _sceneMemos.GetOrCreateValue(t).LastSent = int.MinValue;   // a new pass: its first index is news
            }
            _scenestep.Activated(g.Player.UniqueId, g.Player.Cutscene.AssetGuid, g.Gate.AssetGuid, tracks, SceneNow);
        }

        /// <summary>Postfix on GateData.Activate(): the host sends the end of the incoming tracks it force-stopped.</summary>
        public void SceneGateActivated(CutscenePlayerData.GateData g)
        {
            if (!SceneHosting || g == null || g.IncomingTracks == null) return;
            foreach (CutscenePlayerData.TrackData t in g.IncomingTracks)
                if (t != null && t.Track != null && t.Track.Commands != null && t.CommandIndex >= t.Track.Commands.Count) SceneHostReport(t, false);
        }

        /// <summary>Prefix on GateData.StopExtraTracksOnStart(). False on a joined copy while the host drives the cutscene: the host's tracks decide.</summary>
        public bool ScenePickBefore(CutscenePlayerData.GateData g)
        {
            if (_scenePickBypass || !SceneJoined || g == null || !Foreground(g.Player)) return true;
            if (!_scenestep.Driven(g.Player.UniqueId, g.Player.Cutscene.AssetGuid, SceneNow)) return true;
            if (!_sceneDeferred.Contains(g)) _sceneDeferred.Add(g);
            return false;
        }

        /// <summary>Postfix on GateData.StopExtraTracksOnStart(): the host sends each track its pick stopped.</summary>
        public void ScenePickAfter(CutscenePlayerData.GateData g)
        {
            if (!SceneHosting || g == null || g.StartedTracks == null) return;
            foreach (CutscenePlayerData.TrackData t in g.StartedTracks)
                if (t != null && t.Track != null && t.Track.Commands != null && t.CommandIndex >= t.Track.Commands.Count) SceneHostReport(t, true);
        }

        /// <summary>Joined copy: the host's gate stopped this track; stop it as StopExtraTracksOnStart does (we are inside its Tick).</summary>
        void SceneSkipTrack(CutscenePlayerData.TrackData t)
        {
            t.CommandIndex = t.Track.Commands.Count;
            t.IsPlaying = false;
            bool signal = t.StartGate.Gate.WhenTrackIsSkipped == Gate.SkipTracksModeType.SignalGate && t.EndGate != null && !t.Track.IsContinuous;
            t.SignalSent = true;   // Tick would signal a finished track once more after this returns; the game's own skip signals only by the rule above
            if (signal) t.EndGate.Signal();
        }

        /// <summary>Joined copy: the cutscene plays on by itself; a gate whose pick waited and whose tracks have not started picks now, as the game would have.</summary>
        void SceneLetGo(CutscenePlayerData p)
        {
            for (int i = _sceneDeferred.Count - 1; i >= 0; i--)
            {
                var g = _sceneDeferred[i] as CutscenePlayerData.GateData;
                if (g == null || g.Player == null || g.Player.Destroyed) { _sceneDeferred.RemoveAt(i); continue; }
                if (!ReferenceEquals(g.Player, p)) continue;
                _sceneDeferred.RemoveAt(i);
                bool untouched = true;
                foreach (CutscenePlayerData.TrackData t in g.StartedTracks) if (t != null && t.CommandIndex >= 0) untouched = false;
                if (!untouched) continue;
                _scenePickBypass = true;
                try { g.StopExtraTracksOnStart(); }
                catch (Exception ex) { Once("scenestep-pick", "Co-op: cutscene steps: the game's own track pick failed after letting go: " + ex.Message); }
                finally { _scenePickBypass = false; }
            }
        }
#endif
    }
}
