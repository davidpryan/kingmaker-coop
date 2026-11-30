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
    // Part of GameBridge: the "time" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        #region time
        // ---------------------------------------------------------------- time: the client's game clock follows the host's; allowances that grow with the network
        //
        // Checked against Assembly-CSharp 2.1.7b (IL read with the dis tool):
        // - TimeController.Tick adds DeltaTime (Time.deltaTime, at most PlayerTimeScale x DebugTimeScale / 12 per frame)
        //   to Player.GameTime, a public field, with a plain field write, and only in GameModeType.Default and Cutscene.
        //   TimeController.GameTime only reads Player.GameTime. So a client in its own slow motion, at under 12 frames a
        //   second, or a beat behind on a pause, drifts from the host; nothing in the game brings it back.
        // - In turn-based combat (CombatController.IsInTurnBasedCombat()) CombatController.TickTime overwrites
        //   Player.GameTime with m_StartTime + TimeSinceStart: a write there would be lost or fight the turn timer. Left alone.
        // - Game.AdvanceGameTime adds to the same field and raises IGameTimeAdvancedHandler; the small steps here write the
        //   field the way TimeController.Tick does every frame instead (no event, as for ordinary time passing).
        // - Buff.TimeLeft is EndTime - GameTime, and buffs, area effects, enchantments and negative levels end when GameTime
        //   reaches their EndTime: a step back would make them last longer and give "time since" readers negative spans.
        //   So the clock is never stepped back: when ahead it only advances less (ClockFollow.AheadRate of a frame).
        bool _clockFollowing, _clockSeenValid;
#if !COOP_STUBS
        TimeSpan _clockSeen;
#endif
        double _clockMoved;
        string _clockState = "idle";
        readonly Dictionary<string, float> _timeSaid = new Dictionary<string, float>();
        const float SnapshotSeconds = 0.25f;   // Session's snapshot interval

        void TimeSay(string key, string text)
        {
            float last;
            float now = Time.realtimeSinceStartup;
            if (_timeSaid.TryGetValue(key, out last) && now - last < 60f) return;
            _timeSaid[key] = now;
            Log(text);
        }

        /// <summary>Every frame: a joined client's game clock eases towards the host's (see above).</summary>
        void TimeTick(Session session)
        {
            if (session == null || session.Mode != SessionMode.Client || !session.Welcomed || !InGame || !FeatureSwitches.On(FeatureSwitches.Clock))
            {
                _clockSeenValid = false; _clockFollowing = false; _clockState = FeatureSwitches.On(FeatureSwitches.Clock) ? "idle" : "switched off";
                return;
            }
#if !COOP_STUBS
            var invariant = CultureInfo.InvariantCulture;
            Game game = Game.Instance;
            TimeSpan now = game.Player.GameTime;
            double advanced = _clockSeenValid ? (now - _clockSeen).TotalSeconds : 0;
            _clockSeen = now; _clockSeenValid = true;
            if (game.CurrentMode != GameModeType.Default || game.IsPaused) { _clockFollowing = false; _clockState = "not in ordinary play"; return; }
            if (TurnBased.Controllers.CombatController.IsInTurnBasedCombat()) { _clockFollowing = false; _clockState = "turn-based combat"; return; }
            if (!session.GameClockKnown) { _clockState = "measuring"; return; }
            double offset = session.GameClockOffsetSeconds;
            if (Math.Abs(offset) > ClockFollow.MaxSeconds)
            {
                _clockFollowing = false; _clockState = "too far apart";
                TimeSay("clock-far", "Co-op: this copy's game clock is " + offset.ToString("+0;-0", invariant) + " s from the host's, too far to ease; left to the state check (repair or the host's save)");
                return;
            }
            bool was = _clockFollowing;
            double step = ClockFollow.Step(offset, advanced, ref _clockFollowing);
            if (_clockFollowing && !was && !Guard.Allow("clock.follow")) { _clockFollowing = false; _clockState = "easing paused (guard)"; return; }
            if (_clockFollowing && !was)
                TimeSay("clock-start", "Co-op: this copy's game clock is " + Math.Abs(offset).ToString("0.0", invariant) + " s " + (offset > 0 ? "ahead of" : "behind") + " the host's; easing it " + (offset > 0 ? "(running it slower, never backwards)" : "forward"));
            if (!_clockFollowing && was)
                TimeSay("clock-done", "Co-op: game clock in step with the host's again (moved " + _clockMoved.ToString("+0.00;-0.00", invariant) + " s in all so far)");
            _clockState = _clockFollowing ? "following" : "in step";
            if (step == 0) return;
            game.Player.GameTime = now + TimeSpan.FromSeconds(step);
            _clockSeen = game.Player.GameTime;
            session.NoteGameClockStep(step);
            _clockMoved += step;
#endif
        }

#if !COOP_STUBS
        /// <summary>
        /// Client, for a unit that is really moving here: the host's position is half a round trip plus up to one
        /// snapshot interval old when it arrives (a player's own character runs ahead by the whole round trip).
        /// </summary>
        float MovingTolerance(UnitEntityData unit, bool own)
        {
            double rtt = Session != null ? Session.RoundTripSeconds : 0;
            double lead = own ? Math.Max(OwnMovingLeadSeconds, rtt + SnapshotSeconds) : rtt / 2 + SnapshotSeconds;
            return Math.Min(OwnMovingCap, PositionTolerance + Math.Max(0f, unit.CurrentSpeedMps) * (float)lead);
        }
#endif

        /// <summary>The wait for the host's "dialog.answered" marker, longer on a slow network.</summary>
        float AnsweredPatienceNow { get { return Session == null ? AnsweredPatience : (float)Session.LagAllowance(AnsweredPatience, 2, 6); } }

        /// <summary>Bot action net-stats: round trip, jitter, game clock offset and values the state check left out as settling.</summary>
        string BotTime(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "net-stats") return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: not in a session";
            return "ok: " + session.NetStats() + " clock-follow=" + _clockState + " clock-moved=" + _clockMoved.ToString("+0.00;-0.00;0.00", System.Globalization.CultureInfo.InvariantCulture) + "s";
        }
        #endregion
    
    }
}
