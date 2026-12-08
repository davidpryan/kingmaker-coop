using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "prone" part (issue #266, switch "pronehost", opt-in until a game run). Game-facing code
    // lives in src/Game/ and src/Main.cs; the list rule is HostUnitList in src/Unitlist.cs (game-free, also meant for
    // #216 stealth).
    //
    // A trip (RuleCombatManeuver.OnTrigger, rolled with each copy's own dice) and a knockdown
    // (ContextActionKnockdownTarget.RunAction) write ProneState.ShouldBeActive = true; the game's UnitProneController
    // then lays the unit down (Prone.Active = true, its orders interrupted) and clears ShouldBeActive. Prone is not a
    // buff, so the host's corrections never carried it, and a character could lie on the ground on one copy only.
    // Here, with the switch on on both sides:
    //   host:   topic "prone.state" (ids = host ids of conscious units lying prone, area) every 0.5 s and at once on a
    //           change or a join (HostUnitList);
    //   client: once the host has sent, its own trip and knockdown are skipped (ProneManeuverPrefix,
    //           ProneKnockdownPrefix in src/Main.cs); a unit the host has prone and this copy not gets
    //           ShouldBeActive = true (the game lays it down, with its own animation); a unit prone here and not on
    //           the host gets Duration = 60 s so the controller stands it up at its next tick (if it can stand up).
    // Unconscious and dead units lie down by themselves on every copy (UnitProneController.ShouldBeProne) and are left
    // out on both sides.
    //
    // Bot action: prone-state [expect-host]   the conscious prone units here; expect-host (client) fails unless they are
    //                                         the host's last list (of the units this copy knows).
    //
    // Game members used (2.1.7b member lists and IL; none of this has run in the game): UnitState.Prone (public field,
    // ProneState), ProneState.Active / ShouldBeActive / Duration (public auto-properties), UnitState.IsConscious;
    // ShouldBeActive is written only by RuleCombatManeuver.OnTrigger, ContextActionKnockdownTarget.RunAction,
    // UnitInPitController.TickOnUnit and UnitProneController.Tick (which clears it). Stand-up: UnitProneController.Tick
    // adds the frame's time to Duration and stands the unit up when Duration passes a limit and UnitState.CanStandUp.
    // GUESSED: that Duration = 60 s stands it up at the next tick (out of turn-based combat), and that skipping the
    // maneuver on a client leaves nothing else wrong there (its other effects, buffs and position, come from the host).
    public partial class GameBridge
    {
        readonly HostUnitList _prone = new HostUnitList(0.5);
        static bool _proneHostSends;   // client: the host's list has arrived in this session (read by the prefixes)
        float _proneAt = -100f;
        static readonly TimeSpan ProneStandUpAfter = TimeSpan.FromSeconds(60);
        int _proneDown, _proneUp;

        /// <summary>Client: the trip/knockdown is the host's here (same rule for both prefixes).</summary>
        public static bool ProneLeftToHost()
        {
            return _proneHostSends && Main.HostDecidesOutcomes && FeatureSwitches.On(FeatureSwitches.ProneHost);
        }
        public static int ProneSkipped;
        /// <summary>Set by Main: the prefixes are installed (OutcomeLeftToHost/ActionLeftToHost ask, #33).</summary>
        public static bool ProneManeuverHooked, ProneKnockdownHooked;

        void ProneTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline || !FeatureSwitches.On(FeatureSwitches.ProneHost))
            {
                if (_prone.Known || _prone.Sent > 0) _prone.Reset();
                _proneHostSends = false;
                return;
            }
            if (session.Mode == SessionMode.Client && !session.HostDecidesOutcomes) _proneHostSends = false;
            float now = Time.realtimeSinceStartup;
            if (now - _proneAt < 0.25f) return;
            _proneAt = now;
#if !COOP_STUBS
            if (!InGame) return;
            if (session.Mode == SessionMode.Host)
            {
                var ids = new List<string>();
                foreach (UnitEntityData u in Game.Instance.State.Units) if (u.IsInGame && ProneHere(u)) ids.Add(HostId(u));
                Dictionary<string, string> msg = _prone.HostTick(now, ids, AreaId, session.PlayerCount, session.Arrivals);
                if (msg != null) session.SendGame("prone.state", msg);
                return;
            }
            if (!session.HostDecidesOutcomes || !_prone.Usable(now, AreaId)) return;
            var here = new HashSet<string>(StringComparer.Ordinal);
            var known = new HashSet<string>(StringComparer.Ordinal);
            var byId = new Dictionary<string, UnitEntityData>(StringComparer.Ordinal);
            foreach (UnitEntityData u in Game.Instance.State.Units)
            {
                if (!u.IsInGame) continue;
                string id = HostId(u);
                known.Add(id); byId[id] = u;
                if (ProneHere(u)) here.Add(id);
            }
            List<string> add, remove;
            HostUnitList.Diff(_prone.Ids, here, known, out add, out remove);
            foreach (string id in add)
            {
                UnitEntityData u = byId[id];
                if (!u.Descriptor.State.IsConscious || u.Descriptor.State.Prone.ShouldBeActive) continue;
                u.Descriptor.State.Prone.ShouldBeActive = true;   // the game lays it down at its next tick
                _proneDown++;
                Log("Co-op: " + u.CharacterName + " is prone on the host; laid down here too");
            }
            foreach (string id in remove)
            {
                UnitEntityData u = byId[id];
                if (u.Descriptor.State.Prone.Duration >= ProneStandUpAfter) continue;   // already asked; it cannot stand up yet
                u.Descriptor.State.Prone.ShouldBeActive = false;
                u.Descriptor.State.Prone.Duration = ProneStandUpAfter;   // the controller stands it up when it can
                _proneUp++;
                Log("Co-op: " + u.CharacterName + " is standing on the host; standing up here too");
            }
#endif
        }

#if !COOP_STUBS
        static bool ProneHere(UnitEntityData u)
        {
            var s = u.Descriptor.State;
            return s.IsConscious && (s.Prone.Active || s.Prone.ShouldBeActive);
        }
#endif

        bool ProneMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "prone.state") return false;
            if (Session == null || Session.Mode != SessionMode.Client || !FeatureSwitches.On(FeatureSwitches.ProneHost)) return true;
            if (!_prone.OnMessage(v, Time.realtimeSinceStartup)) { Once("prone-bad", "Co-op: the host's prone list could not be read; ignored"); return true; }
            if (!_proneHostSends) Log("Co-op: the host decides who is knocked prone; this copy rolls no trips of its own from now on");
            _proneHostSends = true;
            return true;
        }

        string ProneBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "prone-state") return null;
#if COOP_STUBS
            return "skip: no game";
#else
            if (!InGame) return "fail: not in the game";
            var here = new List<string>();
            var known = new HashSet<string>(StringComparer.Ordinal);
            var hereIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (UnitEntityData u in Game.Instance.State.Units)
            {
                if (!u.IsInGame) continue;
                string id = HostId(u);
                known.Add(id);
                if (ProneHere(u)) { here.Add(u.CharacterName); hereIds.Add(id); }
            }
            string text = "prone here: " + (here.Count == 0 ? "none" : string.Join(", ", here.ToArray())) + "; switch " + (FeatureSwitches.On(FeatureSwitches.ProneHost) ? "on" : "off")
                + (session != null && session.Mode == SessionMode.Host ? "; sent " + _prone.Sent + " list(s)" : "")
                + (session != null && session.Mode == SessionMode.Client ? "; host's list " + (_prone.Known ? _prone.Ids.Count + " unit(s), " + _prone.Received + " received" : "not received") + "; laid down " + _proneDown + ", stood up " + _proneUp + ", trips skipped " + ProneSkipped : "");
            if (w.Length > 1 && w[1] == "expect-host")
            {
                if (session == null || session.Mode != SessionMode.Client) return "fail: expect-host is for a joined copy; " + text;
                if (!_prone.Known) return "fail: nothing from the host yet; " + text;
                List<string> add, remove;
                HostUnitList.Diff(_prone.Ids, hereIds, known, out add, out remove);
                return (add.Count == 0 && remove.Count == 0 ? "ok: " : "fail: not the host's (" + add.Count + " to lay down, " + remove.Count + " to stand up); ") + text;
            }
            return "ok: " + text;
#endif
        }
    }
}
