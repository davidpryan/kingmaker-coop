using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: "click feel" (#472). The tracker is game-free (src/Clickfeel.cs).
    //
    // Measured on every copy, always: each order this copy runs and sends for one of its own party members (the verdict
    // "run and sent" in OnLocalRun) is watched until it starts here (UnitCommand.IsStarted, or the walk-up of an order
    // that approaches its target: the movement agent starts moving), and for a window of 1 s + two round trips for a
    // correction from the host (a refusal naming the unit, or a position correction of it). The numbers go to the
    // frame-cost report, the five-minute line, net-stats and the bot action "click-delay".
    //
    // Opt-in switch "clickfeel" (joined copy only; the host's own characters are the truth): after this player's own
    // orders the copy corrects only where the host disagrees, and gently:
    //   - while the host reports the character still walking (its velocity in the snapshot), the own-moving allowance
    //     applies even when the character has already arrived here (the host is a round trip behind on the same walk);
    //   - a difference beyond the allowance on an own character that stands here glides (FeedbackSmooth) instead of
    //     jumping; while it walks here, the jump stays as before (a glide would fight its own walk);
    //   - a refused move is stopped here with the existing feedback cancel (FeedbackCancel).
    // Attacks, abilities, item use and interactions are unchanged.
    public partial class GameBridge
    {
        readonly Clickfeel _clicks = NewClickfeel();

        static Clickfeel NewClickfeel() { var c = new Clickfeel(); Clickfeel.Current = c; return c; }

        /// <summary>What the tracker needs to see an order start (kept as object in the tracker).</summary>
        sealed class ClickTag { public UnitCommand Cmd; public UnitEntityData Unit; public bool WasMoving; }

        bool ClickfeelOn(Session session)
        {
            return session != null && session.Mode == SessionMode.Client && FeatureSwitches.On(FeatureSwitches.ClickFeel);
        }

        /// <summary>From OnLocalRun, after the session's verdict: this copy ran and sent an order for its own unit.</summary>
        void ClickfeelBegin(Session session, UnitEntityData unit, UnitCommand cmd, CommandMsg described, bool isParty, bool allowed)
        {
            try
            {
                if (!allowed || !isParty || described == null || session.LastVerdict != "run and sent") return;
                string id = HostId(unit);
                bool moving = false;
#if !COOP_STUBS
                try { moving = unit.View != null && unit.View.AgentASP != null && unit.View.AgentASP.IsReallyMoving; } catch (Exception) { }
#endif
                _clicks.Begin(id, described.Kind.ToString(), new ClickTag { Cmd = cmd, Unit = unit, WasMoving = moving }, Paused);
                if (ClickfeelOn(session) && _glides.Remove(id)) _glidesDropped++;   // the player's new order supersedes a glide under way
            }
            catch (Exception ex) { Once("clickfeel-begin", "Co-op: click-to-start measurement skipped an order: " + ex.Message); }
        }

        /// <summary>0 not started, 1 started, 2 gone without starting.</summary>
        static int ClickfeelState(object tag)
        {
            var t = tag as ClickTag;
            if (t == null || t.Cmd == null || t.Unit == null || !t.Unit.IsInGame) return 2;
            bool movingNow = false;
#if !COOP_STUBS
            try { movingNow = t.Unit.View != null && t.Unit.View.AgentASP != null && t.Unit.View.AgentASP.IsReallyMoving; } catch (Exception) { }
#endif
            return Clickfeel.StateOf(t.Cmd.IsStarted, t.Cmd.IsFinished, t.WasMoving, movingNow);   // a walk counts for move orders too (run A)
        }

        static readonly Func<object, int> _clickfeelState = ClickfeelState;

        /// <summary>Every frame (Tick).</summary>
        void ClickfeelTick(Session session)
        {
            if (_clicks.Open == 0) return;
            _clicks.Poll(_clickfeelState);
            _clicks.Tick(Clickfeel.WindowFor(session != null ? session.RoundTripSeconds : 0));
        }

        /// <summary>
        /// ApplySnapshot, own units on a joined copy: remember the host's position, and with the switch on widen the
        /// tolerance while the host still walks the character.
        /// </summary>
        float ClickfeelTolerance(UnitEntityData unit, UnitSnapshot s, float tolerance)
        {
            if (Session == null || Session.Mode != SessionMode.Client || Session.OwnerOf(s.UnitId) != Session.LocalId) return tolerance;
            _clicks.NoteHost(s.UnitId, s.X, s.Z);
            if (!FeatureSwitches.On(FeatureSwitches.ClickFeel) || !s.HasVelocity) return tolerance;
#if !COOP_STUBS
            float speed = (float)Math.Sqrt(s.VX * s.VX + s.VZ * s.VZ);
            double rtt = Session.RoundTripSeconds;
            float allowance = Math.Min(OwnMovingCap, PositionTolerance + speed * (float)Math.Max(OwnMovingLeadSeconds, rtt + SnapshotSeconds));
            if (allowance > tolerance) { _clickfeelWidened++; return allowance; }
#endif
            return tolerance;
        }
        int _clickfeelWidened;

        /// <summary>ApplySnapshot: the host's position was put on one of this player's own units here (a jump).</summary>
        void ClickfeelJumped(string hostUnitId)
        {
            if (Session != null && Session.Mode == SessionMode.Client && Session.OwnerOf(hostUnitId) == Session.LocalId) _clicks.PositionCorrected(hostUnitId, false);
        }

        /// <summary>FeedbackSmooth: may this player's own unit glide? Only with the switch on and while it stands here.</summary>
        bool ClickfeelMayGlide(UnitEntityData unit)
        {
            if (!ClickfeelOn(Session)) return false;
#if !COOP_STUBS
            try { return unit.View != null && (unit.View.AgentASP == null || !unit.View.AgentASP.IsReallyMoving); } catch (Exception) { return false; }
#else
            return false;
#endif
        }

        /// <summary>FeedbackOnRefused: the host refused an order for this unit.</summary>
        void ClickfeelRefused(string unitId) { _clicks.Refused(unitId); }

        /// <summary>FeedbackOnRefused / FeedbackCancel: with the switch on, a refused move is stopped here too (a refused
        /// stop or hold has nothing left to stop; the host's position settles it).</summary>
        static bool ClickfeelCancels(string kind)
        {
            return kind == CommandKind.Move.ToString() && FeatureSwitches.On(FeatureSwitches.ClickFeel);
        }

        /// <summary>
        /// click-delay [n]              this copy's own orders: median and worst start delay of the newest n (default 20), counters
        /// click-delay max &lt;ms&gt; [n]     fail when the median of the newest n is above ms (or none started)
        /// click-delay pos &lt;unit&gt; [m]    joined copy: the unit here against the host's newest position; fail beyond m metres (default 2)
        /// </summary>
        string BotClickfeel(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "click-delay") return null;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (w.Length > 1 && w[1] == "pos")
            {
                if (session == null || session.Mode != SessionMode.Client) return "skip: positions are compared on a joined copy";
                if (w.Length < 3) return "fail: click-delay pos needs a party member";
                UnitEntityData unit = BotUnit(w[2]);
                if (unit == null) return "fail: no party member '" + w[2] + "'";
                float max = 2f;
                if (w.Length > 3 && !float.TryParse(w[3], System.Globalization.NumberStyles.Float, inv, out max)) return "fail: metres must be a number";
                float hx, hz;
                if (!_clicks.HostPosition(HostId(unit), out hx, out hz)) return "fail: no host position of " + unit.CharacterName + " yet (not this player's, or no snapshot)";
                float dx = unit.Position.x - hx, dz = unit.Position.z - hz;
                float d = (float)Math.Sqrt(dx * dx + dz * dz);
                string text = unit.CharacterName + " is " + d.ToString("0.00", inv) + " m from the host's newest position (allowed " + max.ToString("0.0", inv) + "); widened " + _clickfeelWidened + ", switch " + (FeatureSwitches.On(FeatureSwitches.ClickFeel) ? "on" : "off");
                return (d <= max ? "ok: " : "fail: ") + text;
            }
            if (w.Length > 2 && w[1] == "max")
            {
                double ms;
                if (!double.TryParse(w[2], System.Globalization.NumberStyles.Float, inv, out ms)) return "fail: click-delay max needs milliseconds";
                int n = 20;
                if (w.Length > 3) int.TryParse(w[3], out n);
                double median, worst; int used;
                if (!_clicks.Delays(n, null, out median, out worst, out used)) return "fail: no own order has started on this copy yet; " + _clicks.Counters();
                return (median * 1000 <= ms ? "ok: " : "fail: ") + _clicks.BotAnswer(n).Substring(4) + " (median allowed " + ms.ToString("0", inv) + " ms)";
            }
            int count = 20;
            if (w.Length > 1 && !int.TryParse(w[1], out count)) return "fail: click-delay [n] | max <ms> [n] | pos <unit> [m]";
            return _clicks.BotAnswer(count);
        }
    }
}
