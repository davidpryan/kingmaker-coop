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
    // Part of GameBridge: the "door" part (issue #220, switch "deathdoor"). With the difficulty option on, a party
    // member's first death in a fight leaves UnitCondition.DeathDoor on them (the cracked portrait); the next death
    // before a rest is final. The mod's own revive (ApplySnapshot: UnitDescriptor.Resurrect) wipes that mark on a
    // joined copy, so its player saw a clean portrait on a character whose next death is final on the host.
    // - Joined copy: the mark is read before the revive and put back after it (the host's value when known, else
    //   what this copy had: Door.AfterRevive), with the game's own call UnitState.AddCondition(DeathDoor, null).
    // - Host: sends "life.door" (the marked party members' ids) when the list changes and every Door.ResendSeconds.
    // - Joined copy: once a second each party member's mark is compared with the host's list; a difference seen
    //   twice in a row is set to the host's (AddCondition / RemoveConditionAll), one log line.
    // - State check: party.<who>.door = yes/no (report-only while the switch is off, FeatureSwitches.KeyOff).
    // No hook. The host sends whatever its own switch says (the switch is the joined player's).
    public partial class GameBridge
    {
        readonly DoorSend _doorSend = new DoorSend();
        readonly DoorWatch _doorWatch = new DoorWatch();
        HashSet<string> _doorHost;   // joined copy: the host's marked party members; null until its first list came
        float _doorAt = -100f;
        int _doorKept, _doorSet, _doorMessages;

        static bool DoorOn { get { return FeatureSwitches.On(FeatureSwitches.DeathDoor); } }

#if !COOP_STUBS
        static bool DoorHas(UnitEntityData unit)
        {
            return unit != null && unit.Descriptor != null && unit.Descriptor.State.HasCondition(UnitCondition.DeathDoor);
        }

        static void DoorPut(UnitEntityData unit, bool marked)
        {
            UnitState state = unit.Descriptor.State;
            if (marked) { if (!state.HasCondition(UnitCondition.DeathDoor)) state.AddCondition(UnitCondition.DeathDoor, null); }
            else state.RemoveConditionAll(UnitCondition.DeathDoor);
        }

        /// <summary>State check: party.<who>.door.</summary>
        static string DoorKey(UnitEntityData unit)
        {
            try { return Door.KeyValue(DoorHas(unit)); } catch (Exception) { return "unreadable"; }
        }

        /// <summary>ApplySnapshot, before the mod's revive: this copy's mark (false with the switch off: nothing is put back).</summary>
        bool DoorBeforeRevive(UnitEntityData unit)
        {
            try { return DoorOn && DoorHas(unit); } catch (Exception) { return false; }
        }

        /// <summary>ApplySnapshot, after the mod's revive (either path): the revive call wipes the mark; put back what it must be.</summary>
        void DoorAfterRevive(UnitEntityData unit, string hostId, bool before)
        {
            if (!DoorOn || unit == null || unit.Descriptor == null) return;
            try
            {
                bool? hosts = _doorHost == null ? (bool?)null : _doorHost.Contains(hostId);
                bool want = Door.AfterRevive(before, hosts), have = DoorHas(unit);
                if (want == have) return;
                DoorPut(unit, want);
                _doorKept++;
                FeedbackSay("door-revive-" + hostId, "Co-op: " + unit.CharacterName + "'s death's door mark " + (want ? "kept" : "taken off") + " after the stand-up to match the host ("
                    + (hosts == null ? "as it was here; the host's value is not known yet" : "the host's value") + ")");
            }
            catch (Exception ex) { Once("door-revive", "Co-op: the death's door mark could not be kept through a stand-up: " + ex.Message); }
        }

        void DoorTick(Session session)
        {
            if (session == null) return;
            float now = Time.realtimeSinceStartup;
            if (session.Mode == SessionMode.Client)
            {
                if (!session.HostDecidesOutcomes) { _doorHost = null; _doorWatch.Forget(); return; }
                if (now - _doorAt < (float)Door.TickSeconds || !InGame || !DoorOn || _doorHost == null) return;
                _doorAt = now;
                foreach (UnitEntityData unit in Game.Instance.Player.ControllableCharacters)
                {
                    if (unit == null || unit.Descriptor == null) continue;
                    string id = HostId(unit);
                    bool mine = DoorHas(unit), hosts = _doorHost.Contains(id);
                    if (!_doorWatch.Look(id, mine, hosts)) continue;
                    DoorPut(unit, hosts);
                    _doorSet++;
                    Log("Co-op: " + unit.CharacterName + "'s death's door mark set to the host's (" + (hosts ? "on: their next death before a rest is final" : "off") + ")");
                }
                return;
            }
            _doorHost = null;
            if (session.Mode != SessionMode.Host) { _doorSend.Forget(); return; }
            if (!InGame || now - _doorAt < (float)Door.TickSeconds) return;
            _doorAt = now;
            var marked = new List<string>();
            foreach (UnitEntityData unit in Game.Instance.Player.ControllableCharacters)
                if (DoorHas(unit)) marked.Add(unit.UniqueId);
            string list = Door.List(marked);
            if (!_doorSend.Due(list, now)) return;
            Session.SendGame("life.door", new Dictionary<string, string> { { "ids", list } });
            if (_doorMessages++ == 0) Log("Co-op: the party's death's door marks are sent to the other players (first: " + marked.Count + " marked)");
        }

        bool DoorMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "life.door") return false;
            if (Session.Mode != SessionMode.Client || v == null) return true;
            _doorHost = Door.Parse(Value(v, "ids"));
            _doorMessages++;
            return true;
        }

        /// <summary>Test bot: "life <unit> [expect <state>]" (life state, dead for good, death's door mark, damage on this copy, and the part's counters).</summary>
        string DoorBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "life") return null;
            if (w.Length < 2) return "fail: life <unit>";
            if (!InGame) return "fail: not in a game";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            UnitState state = unit.Descriptor.State;
            bool client = session != null && session.Mode == SessionMode.Client;
            // PC run 2026-12-08: the line had no word "life", so raise-after-death's "expect-same life 8" read nothing on either
            // copy. "life <state>" is now in it; "life <unit> expect <state>" fails while the state is another one (use retry).
            bool want = w.Length > 3 && w[2] == "expect";
            bool match = !want || string.Equals(state.LifeState.ToString(), w[3], StringComparison.OrdinalIgnoreCase);
            return (match ? "ok: " : "fail: wanted " + w[3] + ": ") + unit.CharacterName + " life " + state.LifeState + ", dead for good " + (state.IsFinallyDead ? "yes" : "no") + ", death's door " + Door.KeyValue(DoorHas(unit))
                + ", damage " + unit.Damage + " of " + unit.MaxHP
                + (client ? "; the host's mark " + (_doorHost == null ? "not known yet" : Door.KeyValue(_doorHost.Contains(HostId(unit)))) : "")
                + "; lists " + _doorMessages + ", kept through a stand-up " + _doorKept + ", set to the host's " + _doorSet;
        }
#else
        bool DoorBeforeRevive(UnitEntityData unit) { return false; }
        void DoorAfterRevive(UnitEntityData unit, string hostId, bool before) { }
        void DoorTick(Session session) { }
        bool DoorMessage(string topic, Dictionary<string, string> v, int fromPlayer) { return topic == "life.door"; }
        string DoorBotAction(string[] w, Session session) { return null; }
#endif
    }
}
