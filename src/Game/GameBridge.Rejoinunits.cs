using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "rejoinunits" part (switch "rejoinunits", host, on by default). The list is game-free in
    // src/Rejoinunits.cs. The host notes each unit it announces (a summon, the bot's spawn and crowd, a camp attacker,
    // a unit from a level script), and when Session.JoinedInArea says a player came back while already in this area,
    // sends that player again the messages of the units still standing here, with today's positions:
    //   "summon" and "botspawn": the message as it was (x, y, z replaced); the joined copy's own handler makes the unit
    //   under the host's id, or does nothing when that id is already there.
    //   camp attackers and script units: one "script.units" list (Campwire, via "rejoin", make 1); ScriptMatch on the
    //   joined copy pairs each with a unit of its kind standing nearby, or makes it after its grace time.
    // Game members used (2.1.7b, compiled against, not run): UnitEntityData.UniqueId, IsInGame, Position, Blueprint,
    // Descriptor.State.IsDead.
    public partial class GameBridge
    {
        readonly Rejoinunits _rejoinunits = new Rejoinunits();
        Session _rejoinSession;
        int _rejoinResent;   // sent again this session (in the log line)

        /// <summary>Host: unit <paramref name="unit"/> was announced with this message (summon, botspawn).</summary>
        void RejoinunitsNote(UnitEntityData unit, string topic, Dictionary<string, string> values)
        {
            if (unit == null || Session == null || Session.Mode != SessionMode.Host) return;
            RejoinunitsHook();
            _rejoinunits.Note(unit.UniqueId, AreaId, topic, values);
        }

        /// <summary>Host: these units were announced in a Campwire list (camp attackers, script units).</summary>
        void RejoinunitsNoteList(IEnumerable<UnitEntityData> units)
        {
            if (units == null || Session == null || Session.Mode != SessionMode.Host) return;
            RejoinunitsHook();
            foreach (UnitEntityData u in units)
                if (u != null && !string.IsNullOrEmpty(u.UniqueId) && u.Blueprint != null)
                    _rejoinunits.Note(u.UniqueId, AreaId, ScriptMatch.Topic, new Dictionary<string, string> { { "bp", u.Blueprint.AssetGuid } });
        }

        void RejoinunitsHook()
        {
            if (ReferenceEquals(_rejoinSession, Session)) return;
            if (_rejoinSession != null) _rejoinSession.JoinedInArea -= RejoinunitsJoined;
            _rejoinSession = Session;
            _rejoinSession.JoinedInArea += RejoinunitsJoined;
        }

        static bool RejoinunitsStanding(UnitEntityData u) { return u != null && u.IsInGame && !u.Descriptor.State.IsDead; }

        /// <summary>Host: player <paramref name="playerId"/> came back while already in this area.</summary>
        void RejoinunitsJoined(int playerId)
        {
            if (!FeatureSwitches.On(FeatureSwitches.RejoinUnits) || Session == null || Session.Mode != SessionMode.Host || !InGame) return;
            var units = new Dictionary<string, UnitEntityData>(StringComparer.Ordinal);
            foreach (UnitEntityData u in Game.Instance.State.Units) if (u != null && !string.IsNullOrEmpty(u.UniqueId)) units[u.UniqueId] = u;
            int gone;
            UnitEntityData found;
            List<Rejoinunits.Resend> resend = _rejoinunits.For(AreaId, id => units.TryGetValue(id, out found) && RejoinunitsStanding(found), out gone);
            if (resend.Count == 0) return;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var listed = new List<CampUnit>();
            int sent = 0;
            foreach (Rejoinunits.Resend r in resend)
            {
                UnitEntityData u = units[r.Id];
                Vector3 p = u.Position;
                if (r.Topic == ScriptMatch.Topic) { listed.Add(new CampUnit(r.Id, u.Blueprint.AssetGuid, p.x, p.y, p.z)); continue; }
                Dictionary<string, string> v = r.Values;
                v["x"] = p.x.ToString("R", inv); v["y"] = p.y.ToString("R", inv); v["z"] = p.z.ToString("R", inv);
                v["area"] = AreaId;
                bool ok = r.Topic == "summon" ? Session.SendGameTo(playerId, "summon", v) : r.Topic == "botspawn" && Session.SendGameTo(playerId, "botspawn", v);
                if (ok) sent++;
            }
            for (int start = 0; start < listed.Count; start += Campwire.MaxUnits)
            {
                List<CampUnit> part = listed.GetRange(start, Math.Min(Campwire.MaxUnits, listed.Count - start));
                Dictionary<string, string> v = Campwire.Encode(AreaId, part);
                v["via"] = "rejoin";
                v["make"] = "1";
                if (Session.SendGameTo(playerId, "script.units", v)) sent += part.Count;   // ScriptMatch.Topic
            }
            _rejoinResent += sent;
            Log("Co-op: a player came back while in this area; sent them again " + sent + " unit(s) made here while they were away or before (their copy makes any it lacks; " + gone + " no longer standing were forgotten)");
        }
    }
}
