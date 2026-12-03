using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
#if !COOP_STUBS
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.Class.LevelUp;
#endif
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using UnityModManagerNet;
#if !COOP_STUBS
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Controllers.Rest;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "feedback" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        #region feedback
        // ================================================================ feedback: refusals the asking player sees; smooth corrections
        //
        // 1. A click that no longer makes sense on the host (the target died there, nothing is left to use, the
        //    conversation moved on, the trade cannot be made) is answered to the player who asked: Session.Refuse sends
        //    "feedback.refused" with a plain reason to that player only (rate-limited there). The client shows it in the
        //    mod window (Session.LastRefusal), on screen and in the combat log (the game's own warning line:
        //    EventBus IWarningNotificationUIHandler.HandleWarning(text, addToLog: true), the call the game makes for
        //    "cannot move there" at area exits), and stops its own copy of the refused order. The host's behaviour is
        //    unchanged: it runs or drops each order exactly as before; the refusal is only an extra message.
        // 2. Small position corrections on a client glide instead of jumping: a unit that is off by more than its
        //    tolerance but less than SmoothFactor times it is moved toward the host's position over 0.25-0.5 s, the
        //    way the game itself moves units (UnitMoveController: the movement agent's Move while it walks along a
        //    path, then Position = the view's position; UnitForceMoveController: Position stepped along the navmesh
        //    with ObstacleAnalyzer.TraceAlongNavmesh while it stands). The host measures each moving unit's velocity
        //    between two snapshots and sends it (optional trailing block, Protocol.WriteVelocities); the glide aims
        //    at where the unit is by now. Larger differences still teleport; this player's own characters are never
        //    glided (PositionToleranceFor and the teleport keep handling them as before).

        // ---------------------------------------------------------------- 1. refusals

        /// <summary>Host, from Execute: tell the owner of the ordered unit why their order came to nothing.</summary>
        void FeedbackRefuse(CommandMsg msg, string reason, bool cancel)
        {
            if (Session == null || Session.Mode != SessionMode.Host || msg == null) return;
            int player = Session.OwnerOf(msg.UnitId);
            if (player == Session.HostId) return;   // an order for one of the host's characters (relayed by a client): nobody to tell
            var detail = new Dictionary<string, string> { { "unit", msg.UnitId ?? "" }, { "kind", msg.Kind.ToString() }, { "target", msg.TargetUnitId ?? "" } };
            if (cancel) detail["cancel"] = "1";
            Session.Refuse(player, reason, detail);
        }

        static string FeedbackWhyNotRebuilt(CommandMsg msg, UnitEntityData target)
        {
            if (!string.IsNullOrEmpty(msg.TargetUnitId) && target == null) return "the target is not there on the host (gone, or not the same creature there)";
            if (msg.Kind == CommandKind.ActivateAbility) return "that ability cannot be switched on the host (not known there)";
            return "the host could not repeat that order (" + msg.Kind + ")";
        }

        /// <summary>Host, from Execute just before the order runs: orders the game will let come to nothing.</summary>
        void FeedbackCheckOrder(CommandMsg msg, UnitEntityData unit, UnitEntityData target, UnitCommand cmd)
        {
            if (Session == null || Session.Mode != SessionMode.Host) return;
            if (unit.Descriptor.State.IsDead) { FeedbackRefuse(msg, unit.CharacterName + " is down on the host and cannot act", true); return; }
            if (msg.Kind == CommandKind.Attack && target != null && target.Descriptor.State.IsDead)
            {
                FeedbackRefuse(msg, "the target is already dead" + (string.IsNullOrEmpty(target.CharacterName) ? "" : " (" + target.CharacterName + ")") + " on the host", true);
                return;
            }
#if !COOP_STUBS
            // A container that someone has opened on the host and that is empty there now. Only after it has been
            // viewed: a container that was never opened may fill itself from its loot tables when it is.
            var use = cmd as UnitInteractWithObject;
            var loot = use != null ? use.Interaction as Kingmaker.View.MapObjects.LootComponent : null;
            if (loot != null && loot.Loot != null && loot.LootViewed && !loot.Loot.Items.Any(i => i != null))
                FeedbackRefuse(msg, "already taken: that container is empty on the host", true);
#endif
        }

        /// <summary>Host, from ApplyTrade.</summary>
        void FeedbackTrade(int fromPlayer, string reason)
        {
            if (Session != null) Session.Refuse(fromPlayer, reason, new Dictionary<string, string> { { "kind", "trade" } });
        }

        /// <summary>Host, from the exit and world-map requests: a "fail: ..." answer also goes to the asker as a refusal.</summary>
        void FeedbackAnswerFailed(int fromPlayer, string what, string result)
        {
            if (Session == null || result == null || !result.StartsWith("fail")) return;
            string why = result.StartsWith("fail: ") ? result.Substring(6) : result;
            Session.Refuse(fromPlayer, what + " not taken: " + why, new Dictionary<string, string> { { "kind", what } });
        }

        bool FeedbackMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != Session.RefusedTopic) return false;
            if (Session.Mode == SessionMode.Client && InGame) FeedbackOnRefused(v);
            return true;
        }

        readonly Dictionary<string, float> _feedbackSaidAt = new Dictionary<string, float>();
        readonly ScreenLines _feedbackLines = new ScreenLines();
        int _feedbackShown, _feedbackCancelled;

        /// <summary>One log line per key at most every ten seconds.</summary>
        void FeedbackSay(string key, string text)
        {
            float now = Time.realtimeSinceStartup, at;
            if (_feedbackSaidAt.TryGetValue(key, out at) && now - at < 10f) return;
            _feedbackSaidAt[key] = now;
            Log(text);
        }

        /// <summary>Client: the host refused something this player asked for.</summary>
        void FeedbackOnRefused(Dictionary<string, string> v)
        {
            string reason = Value(v, "reason");
            if (reason == "" || !FeatureSwitches.On(FeatureSwitches.Refusals)) return;   // switches: off = only in the mod window
            FeedbackShow("Co-op: not done on the host - " + reason, ScreenLines.HostRefusal);
            ClickfeelRefused(Value(v, "unit"));   // #472: counted against the unit's newest own order
            if (Value(v, "cancel") == "1" || ClickfeelCancels(Value(v, "kind"))) FeedbackCancel(Value(v, "unit"), Value(v, "kind"), Value(v, "target"));   // #472: a refused move stops here (switch clickfeel)
        }

        /// <summary>
        /// A short line on screen and in the combat log, the game's own way. At most one every 1.5 s, and the same text
        /// not again within 5 s; a line that finds the screen busy waits for it, the most important first; notices and
        /// host refusals are not dropped for waiting (#225)
        /// (#160; the rule is ScreenLines in src/Localrefuse.cs). The mod window keeps the newest refusal either way.
        /// </summary>
        void FeedbackShow(string text, int rank = ScreenLines.Notice, string slot = null)
        {
            string show = _feedbackLines.Offer(text, Time.realtimeSinceStartup, rank, slot);
            if (show != null) FeedbackPut(show);
            FeedbackDropped();
        }

        /// <summary>#225: a line the queue dropped was never on screen: a refusal made here may be said again at the next click.</summary>
        void FeedbackDropped()
        {
            List<string> dropped = _feedbackLines.TakeDropped();
            if (dropped == null) return;
            foreach (string text in dropped)
            {
                bool local = _localRefusals.NotShown(text);
                FeedbackSay("dropped", "Co-op: a line could not be shown on screen (too many at once): " + text + (local ? " (it is said again at the next try)" : ""));
            }
        }

        /// <summary>Every frame: a line that waited for the screen's warning line to be free.</summary>
        void FeedbackLinesTick()
        {
            if (_feedbackLines.Waiting == 0) return;
            string show = _feedbackLines.Tick(Time.realtimeSinceStartup);
            if (show != null) FeedbackPut(show);
            FeedbackDropped();
        }

        void FeedbackPut(string text)
        {
#if !COOP_STUBS
            try
            {
                Kingmaker.PubSubSystem.EventBus.RaiseEvent<Kingmaker.PubSubSystem.IWarningNotificationUIHandler>(h => h.HandleWarning(text, true));
                if (_feedbackShown++ == 0) Log("Co-op: the mod's short lines (refusals, notices) are shown on screen and in the combat log (first: " + text + ")");
            }
            catch (Exception ex) { FeedbackSay("show", "Co-op: could not show a line on screen (" + ex.Message + "); refusals are in the mod window"); }
#endif
        }

        /// <summary>Client: stop this copy's own order that the host refused (e.g. walking up to a target that is dead there).</summary>
        void FeedbackCancel(string unitId, string kind, string targetId)
        {
#if !COOP_STUBS
            if (unitId == "" || Session.OwnerOf(unitId) != Session.LocalId) return;   // only this player's own characters ran it here
            UnitEntityData unit = FindUnit(unitId);
            if (unit == null || unit.Commands == null) return;
            UnitEntityData target = targetId == "" ? null : FindUnit(targetId);
            Func<UnitCommand, bool> refused = null;
            if (kind == CommandKind.Attack.ToString()) refused = c => c is UnitAttack && (target == null || c.TargetUnit == target);
            else if (kind == CommandKind.Ability.ToString()) refused = c => c is UnitUseAbility && (target == null || c.TargetUnit == target);
            else if (kind == CommandKind.Interact.ToString()) refused = c => c is UnitInteractWithObject;
            else if (kind == CommandKind.LootUnit.ToString()) refused = c => c is UnitLootUnit && (target == null || c.TargetUnit == target);
            else if (kind == CommandKind.InteractUnit.ToString()) refused = c => c is UnitInteractWithUnit;
            else if (kind == CommandKind.ActivateAbility.ToString()) refused = null;   // a toggle: the host's buffs settle it
            else if (ClickfeelCancels(kind)) refused = c => c is UnitMoveTo;   // #472: the host did not walk it (switch clickfeel)
            if (refused == null) return;
            bool had = false;
            Func<UnitCommand, bool> matchAndNote = c => { bool hit = c != null && !c.IsFinished && refused(c); had |= hit; return hit; };
            try { unit.Commands.InterruptAll(matchAndNote); }
            catch (Exception ex) { FeedbackSay("cancel", "Co-op: could not stop " + unit.CharacterName + "'s refused order here: " + ex.Message); return; }
            if (had) { _feedbackCancelled++; FeedbackSay("cancel-" + unitId, "Co-op: stopped " + unit.CharacterName + "'s " + kind + " here too (the host refused it)"); }
#endif
        }

        // ---------------------------------------------------------------- 2. smooth corrections

        /// <summary>Glide when off by more than the tolerance and less than this many times it; teleport beyond.</summary>
        const float SmoothFactor = 2f;
        const float SmoothMinSeconds = 0.25f, SmoothMaxSeconds = 0.5f, SmoothMetresPerSecond = 12f;
        /// <summary>The host-reported velocity is followed for at most this long after a snapshot arrived.</summary>
        const float ExtrapolateMaxSeconds = 0.5f;
        /// <summary>
        /// A unit the host reports as moving is glided once it is this far off, even inside the tolerance: units that
        /// only move by corrections here (enemies, whose orders only run on the host) then follow the host's track
        /// instead of standing still until they are a whole tolerance behind and jumping.
        /// </summary>
        const float FollowMinMetres = 0.75f;
        /// <summary>Host: velocities above this (m/s) are a teleport or a load, not walking.</summary>
        const float VelocityMax = 20f, VelocityMin = 0.3f;

        class Glide { public UnitEntityData Unit; public Vector3 HostPos; public float VX, VZ; public float ArrivedAt, EndsAt, FollowUntil; }
        readonly Dictionary<string, Glide> _glides = new Dictionary<string, Glide>();
        readonly List<string> _glideIds = new List<string>();   // FeedbackTick's reused list (#152)
        int _glidesStarted, _glidesFinished, _glidesDropped, _glidesTeleported;
        int _glidesStartedSaid, _glidesSaidAtCount;
        /// <summary>Switch snapage: glides started with a lead (velocity x age), snapshots that refreshed a unit still
        /// following its velocity, and frames in which a unit was moved on by its velocity after its glide.</summary>
        int _glidesExtrapolated, _glidesRefreshed, _glideFollowFrames;

        /// <summary>
        /// How old the snapshot being applied is, in seconds (0..1): the session works it out from the host's clock in
        /// each snapshot and delta and the round trip (src/Snapage.cs). 0 with switch "snapage" off (as before) and
        /// whenever the estimate is not good; the glide then aims at hostPos + velocity * age.
        /// </summary>
        float FeedbackSnapshotAge()
        {
            if (Session == null || !FeatureSwitches.On(FeatureSwitches.SnapAge)) return 0f;
            double age = Session.LatestSnapshotAge;
            return double.IsNaN(age) || age <= 0 ? 0f : (float)Math.Min(age, Snapage.MaxAge);
        }

        // Host: the last snapshot's positions, to measure velocity by.
        Dictionary<string, Vector3> _velPrevPos = new Dictionary<string, Vector3>();
        float _velPrevAt = -1f;

        /// <summary>Host, at the end of Snapshot: each unit's velocity from its position in the previous snapshot.</summary>
        void FeedbackAddVelocities(List<UnitSnapshot> units)
        {
            float now = Time.realtimeSinceStartup, dt = now - _velPrevAt;
            var current = new Dictionary<string, Vector3>();
            bool usable = _velPrevAt >= 0 && dt >= 0.1f && dt <= 1.5f;
            foreach (UnitSnapshot s in units)
            {
                var p = new Vector3(s.X, s.Y, s.Z);
                current[s.UnitId] = p;
                Vector3 before;
                if (!usable || s.Dead || !_velPrevPos.TryGetValue(s.UnitId, out before)) continue;
                float vx = (p.x - before.x) / dt, vz = (p.z - before.z) / dt;
                float speed = (float)Math.Sqrt(vx * vx + vz * vz);
                if (speed < VelocityMin || speed > VelocityMax) continue;
                s.HasVelocity = true; s.VX = vx; s.VZ = vz;
            }
            _velPrevPos = current; _velPrevAt = now;
        }

        /// <summary>
        /// Client, from ApplySnapshot for each living unit. True when the glide takes care of the difference (the caller
        /// then does not teleport); false leaves the old behaviour (teleport when beyond the tolerance).
        /// </summary>
        readonly Dictionary<string, int> _glideFails = new Dictionary<string, int>();
        int _glidesStuck;
        const int GlideTriesBeforeTeleport = 2;

        bool FeedbackSmooth(UnitEntityData unit, UnitSnapshot s, Vector3 hostPos, float tolerance)
        {
#if !COOP_STUBS
            try
            {
                bool own = Session != null && Session.OwnerOf(s.UnitId) == Session.LocalId;
                if (!FeatureSwitches.On(FeatureSwitches.Glide) || Session == null || Session.Mode != SessionMode.Client || Paused || unit.View == null || (own && !ClickfeelMayGlide(unit)))   // switches: off = teleport as before; own units only with clickfeel, standing (#472)
                {
                    if (_glides.Remove(s.UnitId)) _glidesDropped++;
                    return false;
                }
                bool walked = MotionFollowing(s.UnitId);   // #452: walked here by its own order: no lead, the rule as before
                bool lead = FeatureSwitches.On(FeatureSwitches.SnapAge) && !own && !walked;
                float age = lead ? Snapage.LeadSeconds(FeedbackSnapshotAge(), 0f, ExtrapolateMaxSeconds) : 0f;
                Vector3 aim = hostPos;
                if (s.HasVelocity) { aim.x = Snapage.Aim(hostPos.x, s.VX, age, 0f, ExtrapolateMaxSeconds); aim.z = Snapage.Aim(hostPos.z, s.VZ, age, 0f, ExtrapolateMaxSeconds); }
                Vector3 off = aim - unit.Position; off.y = 0f;
                float distance = off.magnitude;
                Glide glide;
                bool gliding = _glides.TryGetValue(s.UnitId, out glide);
                if (distance >= tolerance * SmoothFactor)
                {
                    if (gliding) { _glides.Remove(s.UnitId); _glidesDropped++; }
                    _glidesTeleported++;
                    MotionNoteCorrection(s.UnitId, true);   // #452
                    return false;   // far off: the teleport as before
                }
                float now = Time.realtimeSinceStartup;
                if (Guard.IsPaused("pos.glide.stuck", s.UnitId)) { if (gliding) _glides.Remove(s.UnitId); return false; }   // guard: teleport as before
                // Seen in the game (2026-11-29): a glide along the navmesh can be blocked (a chest, a wall corner), so it
                // "finishes" without arriving and starts again, endlessly; the unit stayed 5 m off for minutes and the
                // catch-up could not fix it. A unit still beyond the tolerance when a new glide would start, twice in a
                // row, is teleported as before.
                int fails;
                _glideFails.TryGetValue(s.UnitId, out fails);
                if (distance <= tolerance) { if (fails > 0) _glideFails.Remove(s.UnitId); }
                else if (!gliding || now >= glide.EndsAt)
                {
                    if (++fails >= GlideTriesBeforeTeleport)
                    {
                        _glideFails.Remove(s.UnitId);
                        if (gliding) _glides.Remove(s.UnitId);
                        _glidesStuck++;
                        Guard.Allow("pos.glide.stuck", s.UnitId);   // counted; a trip stops this unit's glides for a while
                        if (_glidesStuck == 1 || _glidesStuck % 20 == 0) Log("Co-op: " + unit.CharacterName + " could not glide to the host's position (" + distance.ToString("0.0") + " m off, path blocked?); moved there directly (" + _glidesStuck + " so far)");
                        return false;
                    }
                    _glideFails[s.UnitId] = fails;
                }
                bool due = own ? distance > tolerance : Motion.CorrectionDue(distance, tolerance, s.HasVelocity, FollowMinMetres, walked);   // #472: an own unit is not pulled toward a host still walking it; #452: a unit a relayed order is walking is not glided for being 0.75 m behind
                // snapage: a unit still moving on by its velocity after its glide takes this snapshot's position and
                // velocity without a new glide (no stop until the next correction); one the host reports standing
                // settles on the host's position in a short glide (no overshoot).
                bool trailing = lead && gliding && now >= glide.EndsAt && now < glide.FollowUntil;
                if (due || (gliding && now < glide.EndsAt) || trailing)
                {
                    bool fresh = !gliding || now >= glide.EndsAt;
                    if (trailing && !due) fresh = false;
                    if (fresh && !Guard.Allow("pos.glide", s.UnitId)) { if (gliding) _glides.Remove(s.UnitId); return false; }
                    if (!gliding) { glide = new Glide { Unit = unit }; _glides[s.UnitId] = glide; }
                    if (trailing && !due)
                    {
                        _glidesRefreshed++;
                        if (!s.HasVelocity) glide.EndsAt = now + Math.Max(SmoothMinSeconds, Math.Min(SmoothMaxSeconds, distance / SmoothMetresPerSecond));
                    }
                    // A new correction moves the aim; a glide already under way keeps its end (no endless chasing).
                    if (fresh)
                    {
                        if (lead && s.HasVelocity && age > 0f) _glidesExtrapolated++;
                        glide.EndsAt = now + Math.Max(SmoothMinSeconds, Math.Min(SmoothMaxSeconds, distance / SmoothMetresPerSecond));
                        _glidesStarted++;
                        if (own) _clicks.PositionCorrected(s.UnitId, true);   // #472
                        MotionNoteCorrection(s.UnitId, false);   // #452
                        if (_glidesStartedSaid++ == 0) Log("Co-op: small position corrections now glide instead of jumping (first: " + unit.CharacterName + ", " + distance.ToString("0.0") + " m)");
                    }
                    glide.Unit = unit;
                    glide.HostPos = hostPos; glide.VX = s.HasVelocity ? s.VX : 0f; glide.VZ = s.HasVelocity ? s.VZ : 0f;
                    glide.ArrivedAt = now - age;
                    glide.FollowUntil = lead && s.HasVelocity ? glide.ArrivedAt + ExtrapolateMaxSeconds : 0f;   // snapage: keep moving on by the velocity until then
                    return true;
                }
            }
            catch (Exception ex) { FeedbackSay("smooth", "Co-op: position smoothing skipped (" + ex.Message + "); corrections jump as before"); _glides.Remove(s.UnitId); }
#endif
            return false;
        }

        /// <summary>Client, every frame: move each gliding unit a share of its remaining difference.</summary>
        void FeedbackTick(float dt, Session session)
        {
            if (_glides.Count == 0) return;
#if !COOP_STUBS
            if (session.Mode != SessionMode.Client || !InGame || Paused || dt <= 0f || !FeatureSwitches.On(FeatureSwitches.Glide))
            {
                _glidesDropped += _glides.Count; _glides.Clear();
                return;
            }
            float now = Time.realtimeSinceStartup;
            // #152: the ids go into a reused list (entries are removed while walking), not a new list every frame.
            _glideIds.Clear();
            foreach (KeyValuePair<string, Glide> kv in _glides) _glideIds.Add(kv.Key);
            for (int gi = 0; gi < _glideIds.Count; gi++)
            {
                string id = _glideIds[gi];
                Glide g;
                if (!_glides.TryGetValue(id, out g)) continue;
                UnitEntityData unit = g.Unit;
                if (unit == null || !unit.IsInGame || unit.View == null || unit.Descriptor.State.IsDead || (Session.OwnerOf(id) == Session.LocalId && !ClickfeelMayGlide(unit)))   // #472
                { _glides.Remove(id); _glidesDropped++; continue; }
                float left = g.EndsAt - now;
                // snapage: after the glide, a unit the host reports moving keeps moving by its velocity until the next
                // snapshot (at most ExtrapolateMaxSeconds after the host's position was true), unless something here
                // walks it (a relayed order or a motion order: its own walk moves it, #452).
                bool follow = left <= 0f && now < g.FollowUntil && (g.VX != 0f || g.VZ != 0f) && FeatureSwitches.On(FeatureSwitches.SnapAge)
                    && !MotionFollowing(id) && !(unit.View.MovementAgent != null && unit.View.MovementAgent.IsReallyMoving);
                if (left <= 0f && !follow) { _glides.Remove(id); _glidesFinished++; continue; }
                // ArrivedAt is "arrival minus the snapshot's age", so this is age + time since arrival, capped
                Vector3 aim = g.HostPos;
                aim.x = Snapage.Aim(g.HostPos.x, g.VX, 0f, now - g.ArrivedAt, ExtrapolateMaxSeconds); aim.z = Snapage.Aim(g.HostPos.z, g.VZ, 0f, now - g.ArrivedAt, ExtrapolateMaxSeconds);
                Vector3 off = aim - unit.Position; off.y = 0f;
                Vector3 step = follow ? off : off * Math.Min(1f, dt / left);
                if (follow) _glideFollowFrames++;
                if (step.sqrMagnitude < 1e-6f) continue;
                if (step.magnitude > 1f) step = step.normalized * 0.9f;   // the game treats a jump of 1 m or more as a teleport

                var agent = unit.View.MovementAgent;
                if (agent != null && agent.IsReallyMoving && unit.Descriptor.State.CanMove)
                {
                    // Walking (a relayed order): the agent's own transform is the truth while it moves, and
                    // UnitMoveController copies it into Position after each step. Shift it the same way its step does.
                    if (agent.MoveChecked(step)) unit.Position = unit.View.transform.position;
                }
                else
                {
                    // Standing: UnitMoveController places the view at Position; step it along the navmesh like a push.
                    Vector3 from = unit.Position;
                    unit.Position = Kingmaker.View.ObstacleAnalyzer.TraceAlongNavmesh(from, from + step);
                }
                unit.CombatState.PreventAttacksOfOpporunityNextFrame = true;   // as the game's own teleports do
            }
            if (_glidesStarted - _glidesSaidAtCount >= 50)
            {
                _glidesSaidAtCount = _glidesStarted;
                FeedbackSay("glide-stats", "Co-op: position glides so far: " + _glidesStarted + " started, " + _glidesFinished + " finished, " + _glidesDropped + " dropped; " + _glidesTeleported + " differences too large (teleported)" + FeedbackLeadText());
            }
#endif
        }

        /// <summary>snapage counters for the glide lines: "" with the switch off and nothing counted.</summary>
        string FeedbackLeadText()
        {
            bool on = FeatureSwitches.On(FeatureSwitches.SnapAge);
            if (!on && _glidesExtrapolated == 0 && _glidesRefreshed == 0) return "";
            return "; snapage " + (on ? "on" : "off") + ": " + _glidesExtrapolated + " led by the snapshot's age, " + _glidesRefreshed + " refreshed while moving on, " + _glideFollowFrames + " frames moved on by velocity, "
                + (Session != null ? Session.SnapAges.Counters() : "no session");
        }

        // ---------------------------------------------------------------- bot actions

        int _botGlidesAt, _botTeleportsAt, _botExtrapAt;

        /// <summary>
        /// attack-dead [who]         this player's character attacks the nearest dead creature (on a client: the host refuses)
        /// refused [words...]        ok if the host's newest refusal (within 20 s) contains the words
        /// nudge who metres          host: shift a unit sideways by that many metres (its copies then glide or jump)
        /// glides [smoothed|teleported|led]  client: glides and teleports since the last call; with a word, fail if none of that kind
        ///                           (led: glides that led by velocity x the snapshot's age, switch snapage)
        /// </summary>
        string BotFeedback(string[] w, Session session)
        {
#if !COOP_STUBS
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            Game game = Game.Instance;
            if (w[0] == "attack-dead")
            {
                UnitEntityData me = w.Length > 1 ? BotUnit(w[1])
                    : game.Player.ControllableCharacters.FirstOrDefault(u => session.Mode == SessionMode.Offline || session.OwnerOf(HostId(u)) == session.LocalId);
                if (me == null) return "fail: no character of this player" + (w.Length > 1 ? " named '" + w[1] + "'" : "");
                var party = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
                UnitEntityData dead = game.State.Units.Where(u => u.IsInGame && u.Descriptor.State.IsDead && !party.Contains(u))
                    .OrderBy(u => (u.Position - me.Position).magnitude).FirstOrDefault();
                if (dead == null) return "fail: nobody dead here (kill-enemy first)";
                me.Commands.Run(new UnitAttack(dead));
                return "ok: " + me.CharacterName + " ordered to attack " + dead.CharacterName + " (dead, " + (dead.Position - me.Position).magnitude.ToString("0", invariant) + " m)" + (session.Mode == SessionMode.Client ? "; the host should refuse" : "");
            }
            if (w[0] == "refused")
            {
                string want = string.Join(" ", w.Skip(1).ToArray());
                if (!session.RefusalRecent) return "fail: no refusal from the host in the last " + Session.RefusalShowSeconds + " s (received so far: " + session.RefusalsReceived + ")";
                if (want != "" && session.LastRefusal.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0) return "fail: the newest refusal is '" + session.LastRefusal + "'";
                return "ok: the host refused: " + session.LastRefusal + " (shown on screen " + _feedbackShown + " time(s), orders stopped here " + _feedbackCancelled + ")";
            }
            if (w[0] == "nudge" && w.Length > 2)
            {
                if (session.Mode == SessionMode.Client) return "fail: nudge on the host (its position is the truth)";
                UnitEntityData unit = BotUnit(w[1]) ?? game.State.Units.FirstOrDefault(u => u.IsInGame && !u.Descriptor.State.IsDead
                    && (u.CharacterName.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0 || u.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0));
                if (unit == null) return "fail: no unit named like '" + w[1] + "'";
                float metres;
                if (!float.TryParse(w[2], System.Globalization.NumberStyles.Float, invariant, out metres) || metres <= 0 || metres > 30) return "fail: metres must be between 0 and 30";
                Vector3 from = unit.Position;
                Vector3 spot = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(from + new Vector3(metres, 0f, 0f), 1.5f);
                if ((spot - from).magnitude < metres * 0.5f) spot = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(from - new Vector3(metres, 0f, 0f), 1.5f);
                unit.CombatState.PreventAttacksOfOpporunityNextFrame = true;
                unit.Position = spot;
                return "ok: moved " + unit.CharacterName + " " + (spot - from).magnitude.ToString("0.0", invariant) + " m" + (session.Mode == SessionMode.Host && session.OwnerOf(unit.UniqueId) != Session.HostId ? " (belongs to " + session.PlayerName(session.OwnerOf(unit.UniqueId)) + ": its owner keeps its own position)" : "");
            }
            if (w[0] == "glides")
            {
                int glides = _glidesStarted - _botGlidesAt, jumps = _glidesTeleported - _botTeleportsAt, led = _glidesExtrapolated - _botExtrapAt;
                _botGlidesAt = _glidesStarted; _botTeleportsAt = _glidesTeleported; _botExtrapAt = _glidesExtrapolated;
                string text = glides + " glide(s) and " + jumps + " teleport(s) since the last ask (gliding now: " + _glides.Count + "); snapage "
                    + (FeatureSwitches.On(FeatureSwitches.SnapAge) ? "on" : "off") + ": " + led + " led by the snapshot's age; " + session.SnapAges.Counters();
                if (w.Length > 1 && w[1] == "led" && led == 0) return "fail: no glide led by the snapshot's age; " + text;
                if (w.Length > 1 && w[1] == "smoothed" && glides == 0) return "fail: no glide; " + text;
                if (w.Length > 1 && w[1] == "teleported" && jumps == 0) return "fail: no teleport; " + text;
                return "ok: " + text;
            }
#endif
            return null;
        }
        #endregion

    }
}
