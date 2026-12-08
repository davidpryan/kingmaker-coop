using System;
using System.Collections.Generic;
using System.Globalization;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.View.MapObjects.SriptZones;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "zonecheck" part (blueprint scan S4, switch "zonecheck", report only). The text is made by
    // the game-free src/Zonecheck.cs (format there). Game members used (2.1.7b, read in the cloud with reflection over
    // the project's copy of Assembly-CSharp.dll on 2026-12-08; nothing here has run in the game):
    // Game.State.MapObjects (MapObjectEntityData), ScriptZone.ScriptZoneData : MapObjectEntityData with the public field
    // bool IsActive and the property View (ScriptZone); EntityDataBase.IsInGame, .UniqueId; ScriptZone.IsActive {get; set}
    // (the setter is what ScriptZoneActivate/Deactivate use [guess]; it also raises ActiveChanged, read by
    // ScriptZoneController.Tick, see GameBridge.Zonesync.cs).
    // Cost: one pass over the area's map objects per state check (every 5 s).
    public partial class GameBridge
    {
        string _zonecheckToggled;   // test bot: the id of the zone "zone-active" last switched (a string, not a game type)

#if !COOP_STUBS
        List<Zonecheck.Zone> ZonecheckZones()
        {
            var list = new List<Zonecheck.Zone>();
            Game game = Game.Instance;
            if (game == null || game.State == null) return list;
            foreach (MapObjectEntityData m in game.State.MapObjects)
            {
                var data = m as ScriptZone.ScriptZoneData;
                if (data == null) continue;
                ScriptZone view = data.View;
                list.Add(new Zonecheck.Zone
                {
                    Id = data.UniqueId,
                    Name = view != null ? view.name : "?",
                    Active = data.IsActive,
                    InGame = data.IsInGame,
                });
            }
            return list;
        }

        /// <summary>The state summary's info.zones.off key (see src/Zonecheck.cs). Nothing when the switch is off.</summary>
        void ZonecheckDigestKeys(Dictionary<string, string> d)
        {
            if (!FeatureSwitches.On(FeatureSwitches.ZoneCheck)) return;
            try { d[Zonecheck.OffKey] = Zonecheck.Off(ZonecheckZones()); }
            catch (Exception ex) { Once("zonecheck", "Co-op: script zones' on/off state could not be read for the state check: " + ex.Message); }
        }

        /// <summary>
        /// Test bot: "zones-print" (ok: "zones n offsum c#h off list", for "expect-same offsum"); "zones-noted yes|no"
        /// (fails unless the newest state check's report-only notes do / do not name info.zones.off: read it on a joined
        /// copy); "zone-active first|last|&lt;id prefix&gt; on|off" (switches one zone of this copy on or off, as a
        /// ScriptZoneActivate/Deactivate that ran on this copy only would: "first" is the active zone with the lowest id,
        /// "last" the one this word switched before).
        /// </summary>
        string ZonecheckBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            switch (w[0])
            {
                case "zones-print":
                    if (!InGame) return "fail: not in a game";
                    return "ok: " + Zonecheck.Line(ZonecheckZones());
                case "zones-noted":
                {
                    if (w.Length < 2 || (w[1] != "yes" && w[1] != "no")) return "fail: zones-noted yes|no";
                    if (session == null) return "fail: no session";
                    if (session.Mode != SessionMode.Client) return "skip: read on a joined copy (the host makes no state check notes)";
                    bool noted = Zonecheck.Noted(session.LastStateNotes);
                    string text = "notes '" + (session.LastStateNotes ?? "") + "'";
                    return noted == (w[1] == "yes") ? "ok: " + (noted ? "noted" : "not noted") + "; " + text : "fail: expected " + (w[1] == "yes" ? "a note" : "no note") + " on " + Zonecheck.OffKey + "; " + text;
                }
                case "zone-active":
                {
                    if (w.Length < 3 || (w[2] != "on" && w[2] != "off")) return "fail: zone-active first|last|<id prefix> on|off";
                    if (!InGame) return "fail: not in a game";
                    ScriptZone pick = null; string pickId = null;
                    foreach (MapObjectEntityData m in Game.Instance.State.MapObjects)
                    {
                        var data = m as ScriptZone.ScriptZoneData;
                        if (data == null || data.View == null || !data.IsInGame || string.IsNullOrEmpty(data.UniqueId)) continue;
                        string id = data.UniqueId;
                        bool match = w[1] == "first" ? data.IsActive && (pickId == null || string.CompareOrdinal(id, pickId) < 0)
                            : w[1] == "last" ? id == _zonecheckToggled
                            : id.StartsWith(w[1], StringComparison.Ordinal) && pickId == null;
                        if (match) { pick = data.View; pickId = id; }
                    }
                    if (pick == null && w[1] == "first") return "skip: no active script zone in this area";
                    if (pick == null) return "fail: no zone '" + w[1] + "' here" + (w[1] == "last" ? " (none switched yet)" : "");
                    bool on = w[2] == "on";
                    bool was = pick.IsActive;
                    pick.IsActive = on;
                    _zonecheckToggled = pickId;
                    return "ok: zone " + pickId + " " + pick.name + " " + (was ? "on" : "off") + " -> " + (pick.IsActive ? "on" : "off");
                }
            }
            return null;
        }
#else
        void ZonecheckDigestKeys(Dictionary<string, string> d) { }
        string ZonecheckBotAction(string[] w, Session session) { return null; }
#endif
    }
}
