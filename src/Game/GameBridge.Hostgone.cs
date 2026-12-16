using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "hostgone" part (full suite 2026-12-09, boss-leaves). Rule in src/Hostgone.cs.
    //
    // Client, from ApplySnapshot (a whole snapshot of the host's in-game units, same area): a living non-party unit this
    // copy once matched to a host unit, that the host's snapshots have left out for four snapshots and 1.5 s, is taken
    // out of this copy's game (UnitEntityData.IsInGame = false, as the HideUnit script action and onesided's #744 path
    // do); when the host lists it again it is put back (IsInGame = true; the next snapshot corrects where it stands).
    // Switch "onesided" (client). Game members (2.1.7b, already used by GameBridge.Onesided.cs and Botmid.cs):
    // UnitEntityData.IsInGame (public get/set), Player.AllCharacters, State.Units (in-game units only) and State.Units.All.
    // No hook, no reflection, no message. Nothing here has run in the game.
    public partial class GameBridge
    {
        readonly Hostgone _hostgone = new Hostgone();
        string _hostgoneArea = "";
        readonly Dictionary<string, UnitEntityData> _hostgoneOut = new Dictionary<string, UnitEntityData>(StringComparer.Ordinal);
        /// <summary>Units taken out / put back by this part this session (bot reports).</summary>
        public int HostgoneTaken { get { return _hostgoneTaken; } }
        int _hostgoneTaken, _hostgoneBack;

        /// <summary>
        /// Client, from GameBridge.Scriptunits.cs: this copy made `unit` under the host's id because the host said its script made
        /// it. Counted as the host's, so a unit the host's script destroyed before any snapshot listed it (hour-of-rage-late: the
        /// gate trigger's Spawn Nilak ... Destroy Nilak, PC job 2026-12-16-rerun-round11) leaves this copy too (src/Hostgone.cs).
        /// </summary>
        void HostgoneHostSaid(UnitEntityData unit)
        {
            if (unit == null || Session == null || Session.Mode != SessionMode.Client || !FeatureSwitches.On(FeatureSwitches.Onesided)) return;
            string area = AreaId;
            if (area != _hostgoneArea) { _hostgone.Reset(); _hostgoneOut.Clear(); _hostgoneArea = area; }
            _hostgone.HostSaid(unit.UniqueId);
        }

        /// <summary>Client, from ApplySnapshot (after PairSummons): `local` is this copy's in-game units by id.</summary>
        void HostgoneLook(List<UnitSnapshot> units, Dictionary<string, UnitEntityData> local)
        {
            if (Session == null || Session.Mode != SessionMode.Client) return;
            if (!FeatureSwitches.On(FeatureSwitches.Onesided)) { _hostgone.Reset(); _hostgoneOut.Clear(); return; }
            string area = AreaId;
            if (area != _hostgoneArea) { _hostgone.Reset(); _hostgoneOut.Clear(); _hostgoneArea = area; }

            // Back first: a unit taken out that the host lists again.
            foreach (string id in _hostgone.BackOnHost(units.Select(s => s.UnitId)))
            {
                UnitEntityData unit;
                if (!_hostgoneOut.TryGetValue(id, out unit)) continue;
                _hostgoneOut.Remove(id);
                if (unit == null || unit.Destroyed || unit.IsInGame) continue;
                try { unit.IsInGame = true; _hostgoneBack++; Log("Co-op: put " + AuditBlueprintName(unit) + " (" + id + ") back in the game here: the host's game has it again"); }
                catch (Exception ex) { Once("hostgone-back-" + id, "Co-op: could not put back " + id + ": " + ex.Message); }
            }

            var matched = new List<string>();
            foreach (UnitSnapshot s in units)
            {
                UnitEntityData m;
                if (s != null && (_aliasToLocal.TryGetValue(s.UnitId, out m) || local.TryGetValue(s.UnitId, out m)) && m != null) matched.Add(m.UniqueId);
            }
            var party = new HashSet<UnitEntityData>(Game.Instance.Player.AllCharacters);
            var alive = new List<string>();
            foreach (UnitEntityData u in local.Values)
                if (u != null && u.IsInGame && u.Descriptor != null && !u.Descriptor.State.IsDead && !party.Contains(u)) alive.Add(u.UniqueId);

            foreach (string id in _hostgone.Look(Time.realtimeSinceStartup, matched, alive))
            {
                UnitEntityData unit;
                if (!local.TryGetValue(id, out unit) || unit == null || !unit.IsInGame) continue;
                string name = AuditBlueprintName(unit);
                try { unit.IsInGame = false; }
                catch (Exception ex) { Once("hostgone-fail-" + id, "Co-op: could not take out " + name + " (" + id + "), which the host's game no longer has: " + ex.Message); continue; }
                _hostgone.TookOut(id, HostId(unit));
                _hostgoneOut[id] = unit;
                _hostgoneTaken++;
                Log("Co-op: took " + name + " (" + id + ") out of the game here: the host's game no longer lists it (a script took it out or it was removed there; " + _hostgoneTaken + " this session)");
            }
        }
    }
}
