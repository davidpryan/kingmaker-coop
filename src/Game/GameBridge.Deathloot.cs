using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.Items;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "deathloot" part (under switch "lootlists"); the rules and the run that found the problem are in
    // src/Deathloot.cs.
    //   Host: every 0.5 s the non-party units dead in the area are listed; a body due (Deathloot.Look) is sent to every
    //   joined copy as "loot.body" (area, id, i:<guid> = count), the same counts the loot window's ask sends (StashCounts).
    //   Joined copy: the message waits until that unit is dead here too (at most Deathloot.WaitSeconds), then goes the way
    //   every container's host contents go (StashOnContents -> StashMatch, an open loot window refreshed or applied on close).
    //   Bags (thread "lootwin"): the host's bag message says "ud" = 1 when the unit it came from is gone on the host (its
    //   death effect took the body apart); the joined copy then empties that body (its items are in the bag) and destroys it,
    //   as UnitEntityView.PlayDeathEffect does after DropLootToGround(true) [IL 2.1.7b].
    public partial class GameBridge
    {
#if !COOP_STUBS
        const float DeathlootScanInterval = 0.5f;
        readonly Deathloot _deathloot = new Deathloot();
        string _deathlootArea;
        float _deathlootTimer;
        sealed class DeathlootWaiting { public Dictionary<string, string> V; public float Since; public bool Body; }
        readonly Dictionary<string, DeathlootWaiting> _deathlootWaiting = new Dictionary<string, DeathlootWaiting>(StringComparer.Ordinal);
        public int DeathlootApplied, DeathlootDropped, DeathlootBodiesRemoved;

        /// <summary>From LootwinTick: the host's scan, or the joined copy's waiting messages.</summary>
        void DeathlootTick(float dt)
        {
            if (Session == null || !InGame) return;
            if (Session.Mode == SessionMode.Host)
            {
                _deathlootWaiting.Clear();
                if (Session.PlayerCount <= 1) { _deathlootArea = null; return; }
                _deathlootTimer += dt;
                string area = AreaId;
                if (area != _deathlootArea) { _deathlootArea = area; _deathloot.Baseline(DeathlootDeadHere().Select(u => u.UniqueId)); _deathlootTimer = 0; return; }
                if (_deathlootTimer < DeathlootScanInterval) return;
                _deathlootTimer = 0;
                List<UnitEntityData> dead = DeathlootDeadHere();
                foreach (string id in _deathloot.Look(Time.realtimeSinceStartup, dead.Select(u => u.UniqueId)))
                {
                    UnitEntityData unit = dead.FirstOrDefault(u => u.UniqueId == id);
                    if (unit == null || unit.Descriptor.Inventory == null) continue;
                    Dictionary<string, string> v = Deathloot.Encode(area, id, StashCounts(unit.Descriptor.Inventory));
                    if (v == null) continue;
                    Session.SendGame("loot.body", v);   // Deathloot.Topic
                }
                return;
            }
            _deathlootArea = null;
            if (_deathlootWaiting.Count == 0 || Session.Mode != SessionMode.Client || !FeatureSwitches.On(FeatureSwitches.LootLists)) return;
            float now = Time.realtimeSinceStartup;
            foreach (string key in _deathlootWaiting.Keys.ToList()) DeathlootTry(key, _deathlootWaiting[key], now);
        }

        /// <summary>Host: dead, in-game, non-party units of the area (whose body a player may loot).</summary>
        List<UnitEntityData> DeathlootDeadHere()
        {
            var party = new HashSet<UnitEntityData>(Game.Instance.Player.ControllableCharacters);
            var list = new List<UnitEntityData>();
            foreach (UnitEntityData u in Game.Instance.State.Units)
                if (u != null && u.IsInGame && !u.Destroyed && u.Descriptor != null && u.Descriptor.State.IsDead && !party.Contains(u) && u.Descriptor.Inventory != Game.Instance.Player.Inventory) list.Add(u);
            return list;
        }

        /// <summary>Joined copy: a body's contents from the host ("loot.body").</summary>
        void DeathlootOnBody(Dictionary<string, string> v)
        {
            string id = Value(v, "id");
            if (id == "") return;
            var w = new DeathlootWaiting { V = v, Since = Time.realtimeSinceStartup };
            _deathlootWaiting["c:" + id] = w;
            DeathlootTry("c:" + id, w, w.Since);
        }

        /// <summary>Joined copy: the host's bag says the unit it came from is gone on the host (thread "lootwin", "ud" = 1).</summary>
        void DeathlootOnBagGone(string unitId, string area)
        {
            if (string.IsNullOrEmpty(unitId)) return;
            var w = new DeathlootWaiting { V = new Dictionary<string, string> { { "id", unitId }, { "area", area } }, Since = Time.realtimeSinceStartup, Body = true };
            _deathlootWaiting["b:" + unitId] = w;
            DeathlootTry("b:" + unitId, w, w.Since);
        }

        void DeathlootTry(string key, DeathlootWaiting w, float now)
        {
            string id = Value(w.V, "id"), area = Value(w.V, "area");
            UnitEntityData unit = FindUnit(id);
            bool found = unit != null && unit.Descriptor != null;
            bool dead = found && unit.Descriptor.State.IsDead;
            Deathloot.Act act = w.Body
                ? Deathloot.BodyStep(true, found, found && (unit.Destroyed || !unit.IsInGame), dead, now - w.Since)
                : Deathloot.Step(area == AreaId, found, dead, now - w.Since);
            if (w.Body && area != AreaId) act = Deathloot.Act.Drop;
            if (act == Deathloot.Act.Wait) return;
            _deathlootWaiting.Remove(key);
            if (act == Deathloot.Act.Drop) { DeathlootDropped++; return; }
            try
            {
                string stashId = "unit:" + id;
                if (!w.Body)
                {
                    // As every container's contents from the host: matched now, or once the loot window on it closes.
                    StashOnContents(LootAsStashContents(stashId, area, Deathloot.Counts(w.V)));
                    DeathlootApplied++;
                    LootwinSay("deathloot", "the body of " + unit.CharacterName + " was matched to the host's after its death (said at most every 5 s)");
                    return;
                }
                // The host's death effect moved every lootable item into the bag (made here under the host's id) and destroyed
                // the unit: the same here, so the items are not here twice.
                ItemsCollection inv = unit.Descriptor.Inventory;
                if (inv != null && inv != Game.Instance.Player.Inventory) StashMatch(stashId, inv, LootAsStashContents(stashId, area, new Dictionary<string, int>()));
                unit.Destroy();
                DeathlootBodiesRemoved++;
                LootwinSay("deathloot-body", "the host's game took " + unit.CharacterName + "'s body apart and dropped its items in a bag; the body here is removed too (counted; said at most every 5 s)");
            }
            catch (Exception ex) { LootwinSay("deathloot-fail", "could not match a body to the host's: " + ex.Message); }
        }
#else
        void DeathlootTick(float dt) { }
        void DeathlootOnBody(Dictionary<string, string> v) { }
        void DeathlootOnBagGone(string unitId, string area) { }
#endif
    }
}
