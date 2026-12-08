using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "stealth" part (issue #216, step 1; switch "stealthhost", opt-in until a game run).
    // Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // Every copy rolled its own stealth: UnitStealthController.TickUnit(unit) rolls RuleEnterStealth when a unit
    // starts sneaking and RuleCachedPerceptionCheck for each spotter, then writes UnitState.IsInStealth and the
    // spotted-by list, which the copy's own combat-join controller reads. So player 2 could see their scout hidden
    // while the host's enemies had spotted it, and the client's copy could start and stop fights by itself.
    // With the switch on: the host sends the host ids of the units in its area that are in stealth (topic
    // "stealth.state", HostUnitList in src/Unitlist.cs, shared with #266: on a change, a new player, and every second);
    // a joined copy that has a fresh list (HostUnitList.StaleSeconds) skips TickUnit (no rolls, no spotting here: the host's MatchCombat
    // starts the fights) and puts its units into stealth or takes them out as the host's set says. Without a fresh
    // set (the host's switch is off, an older host, the host lost) the client rolls its own as before.
    // The stealth button is unchanged: players.stealth sets WantEnterStealth on the host, whose TickUnit then rolls;
    // player 2 sees the character go hidden about one round trip later.
    //
    // Game members used (2.1.7b member lists and IL; nothing here has run in the game):
    //   UnitStealthController.TickUnit(UnitEntityData unit) (public, not virtual; called from Tick() for each of
    //   Game.State.AwakeUnits and EnterStealthUnits; the only place that rolls), Game.State.AwakeUnits (public field,
    //   List<UnitEntityData>), UnitState.IsInStealth (public get and set), UnitEntityData.Stealth (public field,
    //   UnitStealth.Clear()), UnitEntityData.ForceExitStealth() (public: WantEnterStealth = false, Clear, IsInStealth =
    //   false, raises IUnitStealthHandler), IUnitStealthHandler.HandleUnitSwitchStealthCondition(UnitEntityData unit,
    //   bool inStealth) (its only receiver is the sound state: stealth music). The look (UnitEntityView.UpdateStealthMarks)
    //   reads IsInStealth by itself.
    public partial class GameBridge
    {
        public const string StealthTopic = "stealth.state";
        readonly HostUnitList _stealth = new HostUnitList(1.0);
        int _stealthEntered, _stealthLeft;
        float _stealthAt = -100f, _stealthLoggedAt = -100f;
        int _stealthQuiet;
        /// <summary>The TickUnit prefix is in place / how often it skipped this copy's own stealth rolls.</summary>
        public static bool StealthHooked;
        public static int StealthSkipped;

        /// <summary>The prefix on UnitStealthController.TickUnit asks this: true = skip this copy's own stealth rolls.</summary>
        public static bool StealthLeftToHost()
        {
            GameBridge bridge = Main.Bridge;
            return bridge != null && Main.HostDecidesOutcomes && FeatureSwitches.On(FeatureSwitches.StealthHost) && bridge.StealthLive(Time.realtimeSinceStartup);
        }

        /// <summary>Client: a list from the host arrived lately (in any area): the host decides who is hidden.</summary>
        bool StealthLive(double now) { return _stealth.Known && now >= _stealth.ReceivedAt && now - _stealth.ReceivedAt <= HostUnitList.StaleSeconds; }

        void StealthTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline) { if (_stealth.Sent > 0 || _stealth.Received > 0) { _stealth.Reset(); _stealthEntered = 0; _stealthLeft = 0; } return; }
            float now = Time.realtimeSinceStartup;
            if (now - _stealthAt < 1f) return;
            _stealthAt = now;
#if !COOP_STUBS
            if (!InGame || !FeatureSwitches.On(FeatureSwitches.StealthHost)) return;
            if (session.Mode == SessionMode.Host)
            {
                if (session.PlayerCount < 2) return;
                List<string> hidden = Game.Instance.State.AwakeUnits.Where(u => u != null && u.Descriptor.State.IsInStealth).Select(u => HostId(u)).ToList();
                Dictionary<string, string> msg = _stealth.HostTick(now, hidden, AreaId, session.PlayerCount, session.Arrivals);
                if (msg != null) session.SendGame(StealthTopic, msg);
                return;
            }
            StealthApply(session, now);
#endif
        }

        bool StealthMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != StealthTopic) return false;
            if (Session == null || Session.Mode != SessionMode.Client) return true;
            float now = Time.realtimeSinceStartup;
            if (!_stealth.OnMessage(v, now)) { Once("stealth-bad", "Co-op: the host's stealth message could not be read; this copy's stealth is left alone"); return true; }
#if !COOP_STUBS
            try { StealthApply(Session, now); } catch (Exception ex) { Once("stealth-apply", "Co-op: the host's stealth could not be set here: " + ex.Message); }
#endif
            return true;
        }

#if !COOP_STUBS
        /// <summary>Client: this copy's units into and out of stealth as the host's newest set says (same area only).</summary>
        void StealthApply(Session session, float now)
        {
            if (session == null || session.Mode != SessionMode.Client || !session.Welcomed || !InGame) return;
            if (!FeatureSwitches.On(FeatureSwitches.StealthHost) || !_stealth.Usable(now, AreaId)) return;
            List<UnitEntityData> awake = Game.Instance.State.AwakeUnits.Where(u => u != null).ToList();
            List<string> localHidden = awake.Where(u => u.Descriptor.State.IsInStealth).Select(u => HostId(u)).ToList();
            List<string> enter, leave;
            HostUnitList.Diff(_stealth.Ids, localHidden, awake.Select(u => HostId(u)).ToList(), out enter, out leave);
            if (enter.Count == 0 && leave.Count == 0) return;
            var names = new List<string>();
            foreach (string id in enter)
            {
                UnitEntityData unit = FindUnit(id);
                if (unit == null || !awake.Contains(unit)) continue;   // a unit this copy does not have (yet): the next set tries again
                unit.Descriptor.State.IsInStealth = true;
                unit.Stealth.Clear();
                UnitEntityData entered = unit;
                Kingmaker.PubSubSystem.EventBus.RaiseEvent<Kingmaker.PubSubSystem.IUnitStealthHandler>(h => h.HandleUnitSwitchStealthCondition(entered, true));
                _stealthEntered++;
                names.Add("+" + unit.CharacterName);
            }
            foreach (string id in leave)
            {
                UnitEntityData unit = FindUnit(id);
                if (unit == null || !unit.Descriptor.State.IsInStealth) continue;
                unit.ForceExitStealth();
                _stealthLeft++;
                names.Add("-" + unit.CharacterName);
            }
            if (names.Count == 0) return;
            if (now - _stealthLoggedAt >= 10f)
            {
                _stealthLoggedAt = now;
                Log("Co-op: stealth set to the host's: " + string.Join(", ", names.ToArray()) + (_stealthQuiet > 0 ? " (" + _stealthQuiet + " more change(s) since the last line)" : "")
                    + "; " + _stealthEntered + " in, " + _stealthLeft + " out, own rolls skipped " + StealthSkipped + " this session");
                _stealthQuiet = 0;
            }
            else _stealthQuiet++;
        }
#endif
    }
}
