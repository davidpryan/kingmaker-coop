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
        //   So the easing never steps the clock back: when ahead it only advances less (ClockFollow.AheadRate of a frame).
        //   A minute to an hour ahead (a TimeSkip that ran on this copy only, blueprint scan S3) is set back in one step
        //   (switch "clockback", ClockJump with back): buff ends are absolute, so buffs from before the skip get the host's
        //   time left back, and the few made while ahead are corrected by the host's buff list, "buffends" and
        //   "areafollow" (src/Clockjump.cs has the reasoning and what stays this copy's own).
        bool _clockFollowing, _clockSeenValid;
#if !COOP_STUBS
        TimeSpan _clockSeen;
#endif
        double _clockMoved;
        readonly ClockJump _clockJump = new ClockJump();   // #426
        readonly ClockJump _clockBack = new ClockJump(true);   // blueprint scan S3, switch "clockback"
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
                _clockSeenValid = false; _clockFollowing = false; _clockJump.Reset(); _clockBack.Reset(); _clockState = FeatureSwitches.On(FeatureSwitches.Clock) ? "idle" : "switched off";
                return;
            }
#if !COOP_STUBS
            var invariant = CultureInfo.InvariantCulture;
            Game game = Game.Instance;
            TimeSpan now = game.Player.GameTime;
            double advanced = _clockSeenValid ? (now - _clockSeen).TotalSeconds : 0;
            _clockSeen = now; _clockSeenValid = true;
            if (game.CurrentMode != GameModeType.Default || game.IsPaused) { _clockFollowing = false; _clockState = "not in ordinary play"; return; }   // a #426 jump waits (its hold is kept)
            if (TurnBased.Controllers.CombatController.IsInTurnBasedCombat()) { _clockFollowing = false; _clockState = "turn-based combat"; return; }
            if (!session.GameClockKnown) { _clockJump.Reset(); _clockBack.Reset(); _clockState = "measuring"; return; }
            double offset = session.GameClockOffsetSeconds;
            if (Math.Abs(offset) > ClockFollow.MaxSeconds)
            {
                _clockFollowing = false; _clockState = "too far apart";
                // #426: a minute to an hour behind is in no one's hands but this rule's (the state check's story.hours
                // allows an hour). Forward only, out of fights; the field is written as the easing writes it.
                if (offset < 0 && FeatureSwitches.On(FeatureSwitches.ClockJump))
                {
                    double jump = _clockJump.Decide(Time.realtimeSinceStartup, true, offset, !game.Player.IsInCombat);
                    if (jump > 0 && !Guard.Allow("clock.jump")) { _clockState = "jump paused (guard)"; return; }
                    if (jump > 0)
                    {
                        game.Player.GameTime = now + TimeSpan.FromSeconds(jump);
                        _clockSeen = game.Player.GameTime;
                        session.NoteGameClockStep(jump);
                        _clockMoved += jump;
                        _clockState = "jumped";
                        Log("Co-op: this copy's game clock was " + (-offset).ToString("0", invariant) + " s behind the host's; set forward to the host's in one step (buffs and effects that ended on the host end here now)");
                        return;
                    }
                    _clockState = "too far apart (jump: " + _clockJump.Why + ")";
                    if (ClockJump.Covers(offset)) return;   // the jump comes within seconds; no "left alone" line
                }
                // Blueprint scan S3: a minute to an hour ahead (a time skip on this copy only) is set back in one step.
                if (offset > 0 && FeatureSwitches.On(FeatureSwitches.ClockBack))
                {
                    double back = _clockBack.Decide(Time.realtimeSinceStartup, true, offset, !game.Player.IsInCombat);
                    if (back < 0 && !Guard.Allow("clock.back")) { _clockState = "step back paused (guard)"; return; }
                    if (back < 0)
                    {
                        game.Player.GameTime = now + TimeSpan.FromSeconds(back);
                        _clockSeen = game.Player.GameTime;
                        session.NoteGameClockStep(back);
                        _clockMoved += back;
                        _clockState = "stepped back";
                        Log("Co-op: this copy's game clock was " + offset.ToString("0", invariant) + " s ahead of the host's; set back to the host's in one step (buffs and areas made meanwhile end when the host's do)");
                        return;
                    }
                    _clockState = "too far apart (step back: " + _clockBack.Why + ")";
                    if (ClockJump.CoversAhead(offset)) return;   // the step comes within seconds; no "left alone" line
                }
                TimeSay("clock-far", "Co-op: this copy's game clock is " + offset.ToString("+0;-0", invariant) + " s from the host's, too far to ease; "
                    + (offset > ClockJump.MaxSeconds ? "left to the state check (story.hours: the host's save)"
                        : offset > 0 ? "left until the host catches up or its next save (switch \"clockback\" is off)"
                        : offset < -ClockJump.MaxSeconds ? "left to the state check (story.hours: repair or the host's save)"
                        : "left until the host's next save (switch \"clockjump\" is off)"));
                return;
            }
            _clockJump.Reset(); _clockBack.Reset();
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

        /// <summary>
        /// Bot actions. net-stats: round trip, jitter, game clock offset and values the state check left out as settling.
        /// clock-ahead &lt;seconds&gt; (#426; on a joined copy too since blueprint scan S3): move this copy's own game clock
        /// forward (1 to 3000 s) by the same field write as the easing: on the host as a slow load on the other copy leaves
        /// it, on a joined copy as a TimeSkip that ran there only (the follow rule is not told: it must find the gap itself). clock-offset [within &lt;seconds&gt; [ahead &lt;seconds&gt;]] (client): this
        /// copy's clock against the host's; with within, fail unless it is known and no further apart than that.
        /// </summary>
        string BotTime(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "net-stats" && w[0] != "clock-ahead" && w[0] != "clock-offset")) return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: not in a session";
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (w[0] == "clock-ahead")
            {
                double s;
                if (w.Length < 2 || !double.TryParse(w[1], System.Globalization.NumberStyles.Float, inv, out s) || s < 1 || s > 3000) return "fail: usage clock-ahead <1-3000 seconds>";
#if !COOP_STUBS
                if (!InGame || Game.Instance.Player.IsInCombat) return "fail: not in the game or in a fight";
                Game.Instance.Player.GameTime += TimeSpan.FromSeconds(s);
                return "ok: " + (session.Mode == SessionMode.Host ? "the host's" : "this joined copy's") + " game clock moved " + s.ToString("0", inv) + " s ahead";
#else
                return "skip: no game";
#endif
            }
            if (w[0] == "clock-offset")
            {
                if (session.Mode != SessionMode.Client) return "fail: only a joined copy has a clock offset";
                string state = " (clock-follow=" + _clockState + ", jumps " + _clockJump.Jumps + ", back " + _clockBack.Jumps + ", moved " + _clockMoved.ToString("+0.0;-0.0;0.0", inv) + " s)";
                if (!session.GameClockKnown) return (w.Length >= 3 && w[1] == "within" ? "fail" : "ok") + ": offset not known yet" + state;
                double off = session.GameClockOffsetSeconds, lim;
                string text = "offset " + off.ToString("+0.0;-0.0;0.0", inv) + " s" + state;
                if (w.Length >= 3 && w[1] == "within")
                {
                    // #450: "ahead <seconds>" lets this copy be further ahead than behind (it may start ahead after a load)
                    double ahead;
                    if (!double.TryParse(w[2], System.Globalization.NumberStyles.Float, inv, out lim)) return "fail: usage clock-offset [within <seconds> [ahead <seconds>]]";
                    if (w.Length >= 5 && w[3] == "ahead") { if (!double.TryParse(w[4], System.Globalization.NumberStyles.Float, inv, out ahead)) return "fail: usage clock-offset [within <seconds> [ahead <seconds>]]"; }
                    else ahead = lim;
                    return (ClockJump.OffsetWithin(off, lim, ahead) ? "ok: " : "fail: ") + text;
                }
                return "ok: " + text;
            }
            return "ok: " + session.NetStats() + " clock-follow=" + _clockState + " clock-moved=" + _clockMoved.ToString("+0.00;-0.00;0.00", System.Globalization.CultureInfo.InvariantCulture) + "s";
        }
        #endregion
    
    }
}
