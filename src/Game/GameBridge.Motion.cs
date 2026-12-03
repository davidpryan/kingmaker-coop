using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "motion" part (#452, docs/design/motion.md). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // Host (switch "motion" on): at the end of Snapshot(), each living unit that is not the party's gets its movement
    // intent (MotionIntent): moving to a point, engaging a unit, or standing. The wire block and the rules are game-free
    // in src/Motion.cs.
    //
    // Joined copy (switch "motion" on): from ApplySnapshot, before the position correction, each living unit this copy
    // runs no orders for (not the party, not owned here) gets a local UnitMoveTo toward the host's destination (with the
    // host's walk type and speed), run under ApplyingRemote and MotionApplying: OnLocalRun lets it through at its first
    // line and sends nothing (order-origin "remote"). Motion.Decide says start, replace, stop, face or nothing; nothing
    // else is ever run (no attack, ability or interaction: MotionTest checks this file). A unit that an order the host
    // relayed is already walking or engaging here (Execute) gets no order from this part. While either runs,
    // FeedbackSmooth corrects only beyond the tolerance (Motion.CorrectionDue). Not in turn-based combat, not while
    // paused, not outside the normal mode. Guard rule "motion.order" caps starts and replacements per unit.
    //
    // Bot action: motion [reset | need <started> | drift <max metres>] (counters since the last reset; drift: client,
    // the farthest followed unit from the host's last reported position, moved on by its velocity).
    //
    // Game members used (2.1.7b member lists and IL; nothing here has run in the game): UnitEntityData.Commands
    // (UnitCommands.Move, .Raw), UnitMoveTo.Target, UnitCommand.IsRunning, .IsFinished, .TargetUnit, .ApproachPoint,
    // .ApproachRadius, .MovementType (WalkSpeedType), UnitEntityData.CurrentSpeedMps, UnitEntityView.AgentASP
    // (UnitMovementAgent.IsReallyMoving, .Path -> Pathfinding.Path.vectorPath). No hook, no reflection lookup.
    public partial class GameBridge
    {
        readonly Motion.Counters _motion = new Motion.Counters();
        readonly Dictionary<string, int> _motionIndex = new Dictionary<string, int>();
        Motion.Counters _motionAtReset = new Motion.Counters();
        /// <summary>True while the motion part runs its own local move order (with ApplyingRemote; for an order-origin classifier).</summary>
        public static bool MotionApplying;

        /// <summary>One followed unit on the joined copy. A nested class, so the game types stay out of GameBridge's fields.</summary>
        sealed class MotionState
        {
            public UnitEntityData Unit;
            public UnitCommand Cmd;
            /// <summary>A command this part did not make (an order the host relayed) that walks or engages the unit here.</summary>
            public UnitCommand Other;
            public MotionIntent Applied;
            public bool Finished;
            public float HostX, HostZ, VX, VZ, At;
        }
        readonly Dictionary<string, MotionState> _motionFollow = new Dictionary<string, MotionState>();
        readonly List<string> _motionIds = new List<string>();

        /// <summary>Host, at the end of Snapshot(): the intent of every host-run unit, when the switch is on.</summary>
        void MotionAddIntents(List<UnitSnapshot> units, HashSet<UnitEntityData> party)
        {
#if !COOP_STUBS
            if (!FeatureSwitches.On(FeatureSwitches.MotionFollow) || Session == null || Session.Mode != SessionMode.Host || units == null) return;
            try
            {
                _motionIndex.Clear();
                for (int i = 0; i < units.Count; i++) _motionIndex[units[i].UnitId] = i;
                int moving = 0, engaged = 0;
                foreach (UnitEntityData unit in Game.Instance.State.Units)
                {
                    int index;
                    if (!unit.IsInGame || party.Contains(unit) || !_motionIndex.TryGetValue(unit.UniqueId, out index)) continue;
                    UnitSnapshot s = units[index];
                    if (s.Dead) { s.Motion = MotionIntent.Standing; continue; }
                    MotionIntent m = MotionRead(unit);
                    if (m.Kind == MotionKind.Engage)
                    {
                        int t;
                        if (string.IsNullOrEmpty(m.TargetId) || !_motionIndex.TryGetValue(m.TargetId, out t) || t == index) m = MotionIntent.Standing;
                        else { m.TargetIndex = t; engaged++; }
                    }
                    else if (m.Kind == MotionKind.Move) moving++;
                    s.Motion = m;
                }
                _motion.Sent++; _motion.SentMoving += moving; _motion.SentEngaged += engaged;
            }
            catch (Exception ex) { Once("motion-host", "Co-op: movement intent not sent (" + ex.Message + "); the joined copies glide as before"); }
#endif
        }

        /// <summary>Client, from ApplySnapshot for each living unit, before the position correction.</summary>
        void MotionApply(UnitEntityData unit, UnitSnapshot s, Dictionary<string, UnitEntityData> local)
        {
#if !COOP_STUBS
            if (s.Motion == null && _motionFollow.Count == 0) return;
            try
            {
                if (!FeatureSwitches.On(FeatureSwitches.MotionFollow) || Session == null || Session.Mode != SessionMode.Client) { if (_motionFollow.Count > 0) MotionStopAll(); return; }
                MotionState st;
                _motionFollow.TryGetValue(s.UnitId, out st);
                if (st != null && !ReferenceEquals(st.Unit, unit)) { _motionFollow.Remove(s.UnitId); st = null; }   // another area or a remade unit
                if (s.Motion == null && st == null) return;
                if (Session.OwnerOf(s.UnitId) == Session.LocalId || Game.Instance.Player.ControllableCharacters.Contains(unit)) { if (st != null) { MotionStop(st); _motionFollow.Remove(s.UnitId); } return; }
                if (st == null) { st = new MotionState { Unit = unit }; _motionFollow[s.UnitId] = st; }
                st.HostX = s.X; st.HostZ = s.Z; st.VX = s.HasVelocity ? s.VX : 0f; st.VZ = s.HasVelocity ? s.VZ : 0f; st.At = Time.realtimeSinceStartup;

                // What became of our last order: the game ended it (arrived, or something else stopped it).
                if (st.Cmd != null && st.Cmd.IsFinished)
                {
                    if (st.Cmd.Result == UnitCommand.ResultType.Success) { _motion.Arrived++; st.Finished = true; } else { _motion.Lost++; st.Finished = false; }
                    st.Cmd = null;
                }
                else if (st.Cmd != null && !ReferenceEquals(unit.Commands.Move, st.Cmd)) { _motion.Lost++; st.Cmd = null; st.Finished = false; }
                bool running = st.Cmd != null;
                // A relayed order (Execute) already walks or engages the unit with the game's own pathing: leave it alone.
                st.Other = running ? null : MotionOtherCommand(unit);
                if (st.Other != null && s.Motion != null && s.Motion.Kind != MotionKind.Stand) _motion.Relayed++;

                GameModeType mode = Game.Instance.CurrentMode;
                bool allowed = mode == GameModeType.Default && !Paused && unit.View != null && unit.Descriptor.State.CanMove
                    && !InTurnBasedCombat() && !Guard.IsPaused("motion.order", s.UnitId);
                Vector3 here = unit.Position;
                MotionStep step = Motion.Decide(s.Motion, st.Applied, running, st.Finished, allowed, here.x, here.z, st.Other != null);
                switch (step)
                {
                    case MotionStep.Start:
                    case MotionStep.Replace:
                        if (!Guard.Allow("motion.order", s.UnitId)) { _motion.Refused++; return; }
                        MotionIntent m = s.Motion;
                        var cmd = new UnitMoveTo(new Vector3(m.X, m.Y, m.Z), m.Approach);
                        cmd.MovementType = (Kingmaker.Visual.Animation.Kingmaker.Actions.UnitAnimationActionLocoMotion.WalkSpeedType)m.Walk;
                        if (m.Speed > 0f) cmd.OverrideSpeed = m.Speed;
                        MotionRun(unit, cmd);
                        st.Cmd = cmd; st.Applied = m; st.Finished = false;
                        if (step == MotionStep.Start) _motion.Started++; else _motion.Replaced++;
                        if (_motion.Started == 1 && step == MotionStep.Start) Log("Co-op: host-run units now walk here by their own move orders (first: " + unit.CharacterName + ", " + m + ")");
                        break;
                    case MotionStep.Stop:
                        MotionStop(st);
                        st.Applied = s.Motion; st.Finished = false;
                        break;
                    case MotionStep.Face:
                        UnitEntityData target;
                        if (!_aliasToLocal.TryGetValue(s.Motion.TargetId, out target) && !local.TryGetValue(s.Motion.TargetId, out target)) target = null;
                        if (target != null) { unit.DesiredOrientation = unit.GetLookAtAngle(target.Position); _motion.Faced++; }
                        st.Applied = s.Motion; st.Finished = false;
                        break;
                }
                if (st.Cmd == null && st.Other == null && (s.Motion == null || s.Motion.Kind == MotionKind.Stand)) _motionFollow.Remove(s.UnitId);
            }
            catch (Exception ex) { _motion.Failed++; Once("motion-client", "Co-op: walking a host-run unit here failed (" + ex.Message + "); it glides as before"); }
#endif
        }

#if !COOP_STUBS
        /// <summary>The one place the motion part runs an order: a UnitMoveTo, under ApplyingRemote (nothing is sent).</summary>
        void MotionRun(UnitEntityData unit, UnitMoveTo cmd)
        {
            bool was = ApplyingRemote, wasMotion = MotionApplying;
            ApplyingRemote = true; MotionApplying = true;
            try { unit.Commands.Run(cmd); }
            finally { ApplyingRemote = was; MotionApplying = wasMotion; }
        }

        /// <summary>A running command on the unit that is not this part's: the relayed move, or an order with a target.</summary>
        static UnitCommand MotionOtherCommand(UnitEntityData unit)
        {
            UnitMoveTo move = unit.Commands.Move;
            if (move != null && move.IsRunning && !move.IsFinished) return move;
            foreach (UnitCommand cmd in unit.Commands.Raw)
                if (cmd != null && cmd.IsRunning && !cmd.IsFinished && cmd.TargetUnit != null) return cmd;
            return null;
        }

        void MotionStop(MotionState st)
        {
            if (st.Cmd == null) return;
            try
            {
                if (st.Unit != null && ReferenceEquals(st.Unit.Commands.Move, st.Cmd)) st.Unit.Commands.InterruptMove();
                else if (!st.Cmd.IsFinished) st.Cmd.Interrupt(false);
            }
            catch (Exception) { }
            st.Cmd = null;
            _motion.Stopped++;
        }
#endif

        /// <summary>Stops every local move order of this part (switch off, session over).</summary>
        void MotionStopAll()
        {
#if !COOP_STUBS
            foreach (MotionState st in _motionFollow.Values) MotionStop(st);
#endif
            _motionFollow.Clear();
        }

        /// <summary>FeedbackSmooth: this copy is walking the unit by the host's intent, or a relayed order is, right now.</summary>
        bool MotionFollowing(string unitId)
        {
            if (_motionFollow.Count == 0) return false;
            MotionState st;
#if !COOP_STUBS
            if (!_motionFollow.TryGetValue(unitId, out st)) return false;
            // #455/#452: a unit walked by our order or by a relayed one is followed: no 0.75 m glides, only beyond the tolerance.
            return (st.Cmd != null && !st.Cmd.IsFinished) || (st.Other != null && !st.Other.IsFinished);
#else
            return _motionFollow.TryGetValue(unitId, out st) && st.Cmd != null;
#endif
        }

        /// <summary>FeedbackSmooth: a glide (or teleport) started for a unit; counted when this copy was walking it.</summary>
        void MotionNoteCorrection(string unitId, bool teleport)
        {
            if (!MotionFollowing(unitId)) return;
            if (teleport) _motion.Teleports++; else _motion.DriftGlides++;
        }

        /// <summary>Bot action: motion [reset | need &lt;started&gt; | drift &lt;max metres&gt;].</summary>
        string BotMotion(string[] w, Session session)
        {
            if (w[0] != "motion") return null;
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            string sw = "switch motion " + (FeatureSwitches.On(FeatureSwitches.MotionFollow) ? "on" : "off");
            if (w.Length > 1 && w[1] == "reset") { _motionAtReset = _motion.Copy(); return "ok: motion counters reset (" + sw + ", following " + _motionFollow.Count + ")"; }
            Motion.Counters c = _motion.Since(_motionAtReset);
            string text = c + "; following now " + _motionFollow.Count + "; " + sw;
            if (w.Length > 2 && w[1] == "need")
            {
                int need;
                if (!int.TryParse(w[2], out need)) return "fail: need a number";
                return (c.Started >= need ? "ok: " : "fail: fewer moves started than " + need + "; ") + text;
            }
            if (w.Length > 2 && w[1] == "drift")
            {
#if !COOP_STUBS
                float max;
                if (!float.TryParse(w[2], System.Globalization.NumberStyles.Float, invariant, out max)) return "fail: need metres";
                if (session.Mode != SessionMode.Client) return "skip: drift is measured on a joined copy";
                float worst = 0f, sum = 0f; int n = 0; string who = "";
                float now = Time.realtimeSinceStartup;
                foreach (MotionState st in _motionFollow.Values)
                {
                    if (st.Unit == null || !st.Unit.IsInGame || st.Unit.Descriptor.State.IsDead) continue;
                    float age = Math.Min(0.5f, now - st.At);
                    float dx = st.HostX + st.VX * age - st.Unit.Position.x, dz = st.HostZ + st.VZ * age - st.Unit.Position.z;
                    float d = (float)Math.Sqrt(dx * dx + dz * dz);
                    sum += d; n++;
                    if (d > worst) { worst = d; who = st.Unit.CharacterName; }
                }
                string line = n + " followed unit(s), mean " + (n > 0 ? (sum / n).ToString("0.0", invariant) : "-") + " m, max " + worst.ToString("0.0", invariant) + " m" + (who != "" ? " (" + who + ")" : "") + "; " + text;
                if (n == 0) return "skip: no unit followed right now; " + text;
                return (worst <= max ? "ok: " : "fail: farther than " + w[2] + " m; ") + line;
#endif
            }
            return "ok: " + text;
        }

#if !COOP_STUBS
        /// <summary>Host: what one unit is doing with its feet (design note, section 3).</summary>
        static MotionIntent MotionRead(UnitEntityData unit)
        {
            var agent = unit.View != null ? unit.View.AgentASP : null;
            bool walking = agent != null && agent.IsReallyMoving;
            UnitMoveTo move = unit.Commands.Move;
            if (move != null && move.IsRunning && !move.IsFinished) return MotionMove(unit, move, move.Target, move.ApproachRadius);
            UnitCommand engaging = null;
            foreach (UnitCommand cmd in unit.Commands.Raw)
                if (cmd != null && cmd.IsRunning && !cmd.IsFinished && cmd.TargetUnit != null) { engaging = cmd; break; }
            if (engaging != null && walking) return MotionMove(unit, engaging, engaging.ApproachPoint, engaging.ApproachRadius);
            if (walking && agent.Path != null && agent.Path.vectorPath != null && agent.Path.vectorPath.Count > 0)
                return MotionMove(unit, null, agent.Path.vectorPath[agent.Path.vectorPath.Count - 1], 0.3f);
            if (engaging != null) return new MotionIntent { Kind = MotionKind.Engage, TargetId = engaging.TargetUnit.UniqueId };
            return MotionIntent.Standing;
        }

        static MotionIntent MotionMove(UnitEntityData unit, UnitCommand cmd, Vector3 to, float approach)
        {
            float speed = 0f;
            try { speed = unit.CurrentSpeedMps; } catch (Exception) { }
            return new MotionIntent
            {
                Kind = MotionKind.Move, X = to.x, Y = to.y, Z = to.z,
                Walk = cmd != null ? (int)cmd.MovementType & 3 : 1,
                Speed = speed > 0.05f && speed < 25f ? speed : 0f,
                Approach = Math.Max(0f, approach),
            };
        }
#endif
    }
}
