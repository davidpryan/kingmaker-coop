using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "mapkey" part (issue #214). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // Only the game clock told a joined copy that the host had moved on the world map (story.hours, equal within
    // one hour). After a hop of under an hour, a stop right after setting out, or a teleport, the copies were "in
    // step" with the party marker in different places and locations revealed on the host only. Here the state
    // check gets story.map (Mapkey.Text, game-free): where the party stands and fingerprints of the revealed
    // locations and of the locations with opened roads. "" off the world map and "travelling" while the party
    // moves are not compared (Session.CloseEnough). A difference is a story difference and takes the existing
    // path: it is not patchable, so the host's world-map save is loaded. No message, no hook, no lookup.
    // Switch "mapcheck" (client): off makes the key report-only.
    //
    // Bot action: map-key   this copy's value, as "key <value>" (H map-key, C map-key, expect-same key).
    //
    // Game members used (2.1.7b member lists; nothing here has run in the game): GlobalMapRules.Instance (null off
    // the map), GlobalMapRules.PartyInTravel, Player.GlobalMap (GlobalMapState), GlobalMapState.PartyPosition
    // (MapPosition: public fields Location, Edge, EdgePosition; null between departure and arrival, #271),
    // GlobalMapState.TravelData (MapTravelData: public fields CurrentEdge (TravelEdge, public field Blueprint),
    // EdgePosition, To; public getter From), GlobalMapState.Locations (public field,
    // Dictionary<BlueprintLocation, LocationData>), LocationData.IsRevealed (public getter), .EdgesOpened and
    // .Blueprint (public fields).
    public partial class GameBridge
    {
        /// <summary>story.map for this copy now: "" off the world map, "travelling" while the party moves.</summary>
        string MapkeyText()
        {
#if COOP_STUBS
            return "";
#else
            Game game = Game.Instance;
            var rules = Kingmaker.Globalmap.GlobalMapRules.Instance;
            if (game == null || rules == null || game.Player == null || game.Player.GlobalMap == null) return "";
            if (rules.PartyInTravel) return Mapkey.Travelling;
            Kingmaker.Globalmap.State.GlobalMapState state = game.Player.GlobalMap;
            // #271: PartyPosition is null from the start of a journey (TravelToMapPosition: SetCurrentPosition(null)) until
            // arrival; a stop (MapTravelData.Stop, also the mod's own "stop" request) only clears Walking. A party stopped
            // part-way stands on TravelData's road, which is what GlobalMapState.CurrentPosition reports then. Read here
            // from TravelData's fields directly: CurrentPosition and new MapPosition(TravelData) write an error line to the
            // game's log when there is no position, and this runs with every state check.
            Kingmaker.Globalmap.State.MapPosition pos = state.PartyPosition;
            Kingmaker.Globalmap.Blueprints.BlueprintMapEdge roadEdge = null;
            float roadAt = 0f;
            if (pos == null && state.TravelData != null)
            {
                Kingmaker.Globalmap.State.MapTravelData travel = state.TravelData;
                if (travel.CurrentEdge != null && travel.CurrentEdge.Blueprint != null) { roadEdge = travel.CurrentEdge.Blueprint; roadAt = travel.EdgePosition; }
                else if (travel.From != null && travel.To != null && travel.From.Location != null && travel.From.Location == travel.To.Location) pos = travel.From;
            }
            var revealed = new List<string>(); var opened = new List<string>();
            if (state.Locations != null)
                foreach (Kingmaker.Globalmap.State.LocationData l in state.Locations.Values)
                {
                    if (l == null || l.Blueprint == null) continue;
                    if (l.IsRevealed) revealed.Add(l.Blueprint.AssetGuid);
                    if (l.EdgesOpened) opened.Add(l.Blueprint.AssetGuid);
                }
            if (roadEdge != null) return Mapkey.Text("", "", roadEdge.name, GuidOf(roadEdge), roadAt, revealed, opened);
            return Mapkey.Text(pos != null && pos.Location != null ? pos.Location.name : "", pos != null ? GuidOf(pos.Location) : "",
                pos != null && pos.Edge != null ? pos.Edge.name : "", pos != null ? GuidOf(pos.Edge) : "", pos != null ? pos.EdgePosition : 0f, revealed, opened);
#endif
        }

        /// <summary>The state summary's world-map value. A failure leaves it out as not comparable and says so once.</summary>
        void MapkeyDigest(Dictionary<string, string> d)
        {
            try { d[Mapkey.Key] = MapkeyText(); }
            catch (Exception ex) { d[Mapkey.Key] = ""; Once("mapkey", "Co-op: the world map is not part of the state check: " + ex.Message); }
        }

        string MapkeyBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "map-key") return null;
            string text;
            try { text = MapkeyText(); } catch (Exception ex) { return "fail: " + ex.Message; }
            if (text == "") return "skip: not on the world map";
            return "ok: key " + text + " ; switch " + (FeatureSwitches.On(FeatureSwitches.MapCheck) ? "on" : "off");
        }
    }
}
