using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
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
    // Game members used (2.1.7b member lists and IL; nothing here has run in the game): UnitEntityData.Commands
    // (UnitCommands.Move, .Raw), UnitMoveTo.Target, UnitCommand.IsRunning, .IsFinished, .TargetUnit, .ApproachPoint,
    // .ApproachRadius, .MovementType (WalkSpeedType), UnitEntityData.CurrentSpeedMps, UnitEntityView.AgentASP
    // (UnitMovementAgent.IsReallyMoving, .Path -> Pathfinding.Path.vectorPath). No hook, no reflection lookup.
    public partial class GameBridge
    {
        readonly Motion.Counters _motion = new Motion.Counters();
        readonly Dictionary<string, int> _motionIndex = new Dictionary<string, int>();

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
