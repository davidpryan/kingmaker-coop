using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.GameModes;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "maptravel" part (issue #149). Game-facing code lives in src/Game/ and src/Main.cs; the
    // rules and the wording are game-free in src/Maptravel.cs.
    //
    // Travel on the world map is the host's (see "the world map, clicked on a client" in GameBridge.cs). A joined
    // player saw nothing of it: the marker stood still for the whole journey, then a loading screen came; and a map
    // click of theirs was carried out on the host even while its party was already on the way, turning it round.
    // Now, behind the switch "maptravel":
    // - the host, on the world map with players joined, sends "map.state" when its party starts or stops travelling
    //   or changes destination, and twice a second while it travels: travel 1/0, the destination (blueprint guid and
    //   name) and where the marker is (the travel edge and the place on it, or the location it stands at);
    // - a joined copy says it once on screen ("The host is travelling to <place>: ...") and on its light while it
    //   lasts; a journey not heard of for 10 s is taken as over;
    // - a click that starts a journey (location, direction, road marker, point) while the host's party is travelling
    //   is refused with a line on the asker's copy and, should one still arrive, by the host ("fail: the party is
    //   already travelling to X; stop the journey first"). Stop, pause/resume, enter and the rest go through as before;
    // - an answer of the host to this player's own request that nothing else shows ("travel paused") is a screen line.
    // Behind the switch "mappawn" (a joined copy only, display only): this copy's marker is put where the host's is.
    // Only the marker's transform is set (what GlobalMapRules.UpdatePawnPosition does with it); this copy's own
    // map state (GlobalMapState.PartyPosition, TravelData, MilesTravelled) is not touched, and the host's save on
    // arrival puts everything in its place. The marker's position is also what the game's LocationRevealController
    // reads for its reveal rolls; on a joined copy that controller is skipped (#263, LocalMapRevealPrefix in the
    // "local rolls" hooks), so the moved marker reveals nothing here.
    // Members read (2.1.7b, from the member lists and IL; nothing of this part has run in the game):
    // GlobalMapRules.Instance / .State (static) / .PartyInTravel / .Pawn (public field, GlobalMapPawn) /
    // .GetEdgeObject(BlueprintMapEdge) (throws for an unknown edge) / .GetLocationObject(BlueprintLocation);
    // GlobalMapState.TravelData / .CurrentPosition; MapTravelData.Walking / .To / .CurrentEdge / .EdgePosition;
    // TravelEdge.Blueprint; MapPosition.Location / .Edge / .EdgePosition; GlobalMapPawn.Position (sets the transform);
    // GlobalMapEdge.SplinePosition(float, float); BlueprintLocation.GetName(bool fake).
    public partial class GameBridge
    {
        readonly MapTravelNotes _mapTravel = new MapTravelNotes();
        int _mapPawnMoves;
        string _mapAnswerShown = "";

        static bool MaptravelOn { get { return FeatureSwitches.On(FeatureSwitches.MapTravel); } }

        /// <summary>Every frame: the light's words, a journey no longer heard of, and on the host the journey's state.</summary>
        void MaptravelTick(Session session)
        {
            if (session == null) return;
            double now = Time.realtimeSinceStartup;
            if (session.Mode == SessionMode.Client && session.Welcomed)
            {
                if (_mapTravel.Tick(now)) Log("Co-op: " + MapTravelNotes.StaleLine + " (map clicks are sent again)");
                session.SetHostDoing("map", MaptravelOn ? _mapTravel.LightNote : "");
            }
            else
            {
                if (_mapTravel.Travelling) _mapTravel.Forget();
                session.SetHostDoing("map", "");
            }
#if !COOP_STUBS
            if (session.Mode == SessionMode.Host && session.PlayerCount >= 2 && MaptravelOn) MaptravelHostTick(session, now);
            else _mapTravel.LeftMap();
#endif
        }

#if !COOP_STUBS
        static string MaptravelPlaceName(Kingmaker.Globalmap.Blueprints.BlueprintLocation location)
        {
            if (location == null) return "";
            string name = "";
            try { name = location.GetName(false); } catch (Exception) { }
            return string.IsNullOrEmpty(name) ? location.name : name;
        }

        /// <summary>Host: the destination of the journey under way ("" none or a point on a road).</summary>
        static Kingmaker.Globalmap.Blueprints.BlueprintLocation MaptravelDestination(Kingmaker.Globalmap.State.GlobalMapState state)
        {
            var travel = state != null ? state.TravelData : null;
            return travel != null && travel.Walking && travel.To != null ? travel.To.Location : null;
        }

        void MaptravelHostTick(Session session, double now)
        {
            bool onMap = InGame && Game.Instance.IsModeActive(GameModeType.GlobalMap);
            var rules = onMap ? Kingmaker.Globalmap.GlobalMapRules.Instance : null;
            if (rules == null)
            {
                if (_mapTravel.LeftMap()) session.SendGame("map.state", new Dictionary<string, string> { { "travel", "0" }, { "why", "left the map" } });
                return;
            }
            var state = Kingmaker.Globalmap.GlobalMapRules.State;
            var travel = state != null ? state.TravelData : null;
            bool walking = travel != null && travel.Walking;
            var to = MaptravelDestination(state);
            if (!_mapTravel.SendDue(walking, GuidOf(to), now)) return;
            var v = new Dictionary<string, string> { { "travel", walking ? "1" : "0" }, { "to", GuidOf(to) }, { "toName", to != null ? to.name : "" } };
            if (walking && travel.CurrentEdge != null && travel.CurrentEdge.Blueprint != null)
            {
                v["edge"] = GuidOf(travel.CurrentEdge.Blueprint);
                v["edgePos"] = travel.EdgePosition.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            }
            else if (state != null) MapPositionText(state.CurrentPosition, v);
            session.SendGame("map.state", v);
        }

        /// <summary>Host: a joined player's request that would turn the travelling party round is refused ("fail: ..."), else null.</summary>
        static string MaptravelHostRefusal(Kingmaker.Globalmap.GlobalMapRules rules, string kind)
        {
            if (rules == null) return null;
            return MapTravelNotes.HostRefusal(MaptravelOn, kind, rules.PartyInTravel, MaptravelPlaceName(MaptravelDestination(Kingmaker.Globalmap.GlobalMapRules.State)));
        }

        /// <summary>Client, from AskHostOnMap: true when the click is not sent because the host's party is already travelling.</summary>
        bool MaptravelRefuseClick(Dictionary<string, string> v, string what)
        {
            string refuse = _mapTravel.RefuseClick(MaptravelOn, Value(v, "kind"));
            if (refuse == null) return false;
            Log("Co-op: world map: " + what + " clicked here was not sent - " + refuse);
            LocalRefuseShow("map-travelling", refuse, 5f);
            return true;
        }

        /// <summary>Client: "map.state" from the host.</summary>
        void MaptravelHeard(Dictionary<string, string> v)
        {
            bool travel = Value(v, "travel") == "1";
            string to = "";
            if (travel)
            {
                var place = ResourcesLibrary.TryGetBlueprint<Kingmaker.Globalmap.Blueprints.BlueprintLocation>(Value(v, "to"));
                to = place != null ? MaptravelPlaceName(place) : Value(v, "toName");
            }
            bool onMap = false;
            try { onMap = InGame && Game.Instance.IsModeActive(GameModeType.GlobalMap) && Kingmaker.Globalmap.GlobalMapRules.Instance != null; } catch (Exception) { }
            bool pawn = onMap && FeatureSwitches.On(FeatureSwitches.MapPawn);
            string line = _mapTravel.OnState(travel, to, pawn, Time.realtimeSinceStartup);
            if (line != null)
            {
                Log("Co-op: " + line);
                if (MaptravelOn) FeedbackShow("Co-op: " + line);
            }
            if (pawn) MaptravelMovePawn(v);
        }

        /// <summary>Client, display only: put this copy's marker where the host's is (on the travel edge, or at a location).</summary>
        void MaptravelMovePawn(Dictionary<string, string> v)
        {
            try
            {
                var rules = Kingmaker.Globalmap.GlobalMapRules.Instance;
                if (rules == null || rules.Pawn == null) return;
                Vector3 old = rules.Pawn.Position, at = old;
                bool known = false;
                float edgePos;
                var edgeBlueprint = ResourcesLibrary.TryGetBlueprint<Kingmaker.Globalmap.Blueprints.BlueprintMapEdge>(Value(v, "edge"));
                var location = ResourcesLibrary.TryGetBlueprint<Kingmaker.Globalmap.Blueprints.BlueprintLocation>(Value(v, "loc"));
                if (edgeBlueprint != null && float.TryParse(Value(v, "edgePos"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out edgePos))
                {
                    var edge = rules.GetEdgeObject(edgeBlueprint);
                    if (edge != null && edge.Spline != null) { at = edge.Spline.EvaluatePosition(edgePos); known = true; }
                }
                else if (location != null)
                {
                    var spot = rules.GetLocationObject(location);
                    if (spot != null) { at = spot.transform.position; known = true; }
                }
                if (!known || (at - old).sqrMagnitude < 1e-8f) return;
                if ((at - old).sqrMagnitude > 1e-4f) rules.Pawn.transform.LookAt(at);
                rules.Pawn.Position = at;
                if (_mapPawnMoves++ == 0) Log("Co-op: this copy's world-map marker follows the host's while the host travels (display only; the host's save follows on arrival)");
            }
            catch (Exception ex) { Once("maptravel-pawn", "Co-op: could not move this copy's world-map marker to the host's: " + ex.Message); }
        }

        /// <summary>Client: "map.answer". The asker sees an answer that nothing else puts on screen.</summary>
        void MaptravelAnswer(Dictionary<string, string> v)
        {
            int by;
            bool mine = int.TryParse(Value(v, "by"), out by) && Session != null && by == Session.LocalId;
            string line = MapTravelNotes.AnswerLine(Value(v, "result"), mine, MaptravelOn);
            if (line == "" || !MaptravelOn) return;
            _mapAnswerShown = line;
            FeedbackShow("Co-op: " + line);
        }
#endif

        /// <summary>Bot: "map-note [expect &lt;text&gt;]": what this copy knows of the host's journey, its newest line, the
        /// clicks refused here and how often the marker was moved; with expect: that report contains the text.</summary>
        string MaptravelBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "map-note") return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            string state = "host travelling " + (_mapTravel.Travelling ? "yes" : "no") + (_mapTravel.To != "" ? " to " + _mapTravel.To : "") + ", states heard " + _mapTravel.Heard
                + ", journeys heard " + _mapTravel.Journeys + ", clicks refused here " + _mapTravel.ClicksRefused + ", marker moved " + _mapPawnMoves + (_mapTravel.Last != "" ? ", line '" + _mapTravel.Last + "'" : "")
                + (_mapAnswerShown != "" ? ", answer shown '" + _mapAnswerShown + "'" : "") + ", light '" + session.SyncLight.Text + "'";
            if (w.Length < 3 || w[1] != "expect") return "ok: " + state;
            string want = string.Join(" ", w, 2, w.Length - 2);
            return (state.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0 ? "ok: " : "fail: '" + want + "' is not in: ") + state;
        }
    }
}
