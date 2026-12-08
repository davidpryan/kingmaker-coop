using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "mapcatch" part (switch "mapcatch", thread "catch up after time skips"). The rules and the
    // plan are game-free in src/Mapkey.cs (tested in tests/MapkeyTest.cs); this file reads and writes the game.
    //
    // - story.map off the world map: the places (revealed, opened, closed) of Player.GlobalMap, with where = "offmap".
    // - The story repair part (GameBridge.Repair.cs) lists story.map as correctable in place: the host's detail is the
    //   three lists; a joined copy that lacks some of them takes them here. A reveal sets LocationData.IsRevealed through
    //   its private setter and then lets GlobalMapRules.RevealLocation draw it: LocationData.Reveal (which RevealLocation
    //   calls) returns at once for a revealed location, so the location's LocationRevealedTrigger actions, which the
    //   host already ran (their effects come with the flags and quests), do not run a second time here.
    //
    // Game members used (2.1.7b IL, read in the cloud 2026-12-08; nothing here has run in the game): Player.GlobalMap
    // (GlobalMapState), GlobalMapState.Locations (Dictionary<BlueprintLocation, LocationData>), GetLocationData
    // (BlueprintLocation: adds an entry when there is none), LocationData.Blueprint, IsRevealed (public getter, private
    // setter, serialized), EdgesOpened and IsClosed (public serialized fields), GlobalMapRules.Instance (null off the
    // map), PartyInTravel, GetLocationObject(BlueprintLocation), RevealLocation(GlobalMapLocation, bool raiseEvent),
    // ResourcesLibrary.TryGetBlueprint<BlueprintLocation>(guid).
    public partial class GameBridge
    {
#if !COOP_STUBS
        static System.Reflection.MethodInfo _mapRevealedSetter;
        static bool _mapRevealedLooked;

        /// <summary>The guids of the revealed, opened and closed locations of this copy's world-map state.</summary>
        static void MapPlaces(Kingmaker.Globalmap.State.GlobalMapState state, out List<string> revealed, out List<string> opened, out List<string> closed)
        {
            revealed = new List<string>(); opened = new List<string>(); closed = new List<string>();
            if (state == null || state.Locations == null) return;
            foreach (Kingmaker.Globalmap.State.LocationData l in state.Locations.Values)
            {
                if (l == null || l.Blueprint == null) continue;
                if (l.IsRevealed) revealed.Add(l.Blueprint.AssetGuid);
                if (l.EdgesOpened) opened.Add(l.Blueprint.AssetGuid);
                if (l.IsClosed) closed.Add(l.Blueprint.AssetGuid);
            }
        }

        /// <summary>story.map off the world map: "offmap|..." with the switch on, "" (not compared) with it off.</summary>
        static string MapcatchOffMap(Kingmaker.Globalmap.State.GlobalMapState state)
        {
            if (!FeatureSwitches.On(FeatureSwitches.MapCatch) || state == null) return "";
            List<string> revealed, opened, closed;
            MapPlaces(state, out revealed, out opened, out closed);
            return Mapkey.OffMapText(revealed, opened, closed);
        }

        /// <summary>Host: the repair detail for story.map.</summary>
        void MapcatchDetail(Dictionary<string, string> d)
        {
            Game game = Game.Instance;
            if (game == null || game.Player == null || game.Player.GlobalMap == null) return;
            List<string> revealed, opened, closed;
            MapPlaces(game.Player.GlobalMap, out revealed, out opened, out closed);
            Mapkey.PutDetail(d, MapkeyText(), revealed, opened, closed);
        }

        /// <summary>Client: take the host's world-map places in place. Null when done (or nothing to do), else why not.</summary>
        string RepairMap(Dictionary<string, string> v)
        {
            if (!FeatureSwitches.On(FeatureSwitches.MapCatch)) return "world-map correction switched off (mapcatch)";
            Game game = Game.Instance;
            Kingmaker.Globalmap.State.GlobalMapState state = game.Player.GlobalMap;
            if (state == null || state.Locations == null) return "no world map here";
            var rules = Kingmaker.Globalmap.GlobalMapRules.Instance;
            if (rules != null && rules.PartyInTravel) return "the party is travelling here";
            List<string> revealed, opened, closed;
            MapPlaces(state, out revealed, out opened, out closed);
            Mapkey.Plan plan = Mapkey.MakePlan(v, MapkeyText(), revealed, opened, closed);
            if (plan.Refused != null) return plan.Refused;
            if (plan.Nothing) return null;
            if (!_mapRevealedLooked)
            {
                _mapRevealedLooked = true;
                try
                {
                    System.Reflection.PropertyInfo MapcatchRevealedProp = typeof(Kingmaker.Globalmap.State.LocationData).GetProperty("IsRevealed");
                    _mapRevealedSetter = MapcatchRevealedProp == null ? null : MapcatchRevealedProp.GetSetMethod(true);
                }
                catch (Exception) { _mapRevealedSetter = null; }
            }
            if (plan.Reveal.Count > 0 && _mapRevealedSetter == null) return "LocationData.IsRevealed cannot be set in this game version";

            var byGuid = new Dictionary<string, Kingmaker.Globalmap.State.LocationData>(StringComparer.Ordinal);
            foreach (Kingmaker.Globalmap.State.LocationData l in state.Locations.Values)
                if (l != null && l.Blueprint != null) byGuid[l.Blueprint.AssetGuid] = l;
            var missing = new List<string>();
            var all = new List<string>(plan.Reveal); all.AddRange(plan.Open); all.AddRange(plan.Close); all.AddRange(plan.Unclose);
            foreach (string g in all)
            {
                if (byGuid.ContainsKey(g)) continue;
                var bp = ResourcesLibrary.TryGetBlueprint<Kingmaker.Globalmap.Blueprints.BlueprintLocation>(g);
                if (bp == null) { missing.Add(g); continue; }
                Kingmaker.Globalmap.State.LocationData added = state.GetLocationData(bp);
                if (added != null) byGuid[g] = added; else missing.Add(g);
            }
            if (missing.Count > 0) return missing.Count + " of the host's world-map location(s) unknown here (first " + missing[0] + ")";

            int drawn = 0;
            foreach (string g in plan.Reveal)
            {
                Kingmaker.Globalmap.State.LocationData data = byGuid[g];
                _mapRevealedSetter.Invoke(data, new object[] { true });
                if (rules == null) continue;
                try
                {
                    var obj = rules.GetLocationObject(data.Blueprint);
                    if (obj != null) { rules.RevealLocation(obj, false); drawn++; }
                }
                catch (Exception ex) { Once("mapcatch-draw", "Co-op: a location revealed from the host's game could not be drawn on the map now (it is on the next visit): " + ex.Message); }
            }
            foreach (string g in plan.Open) byGuid[g].EdgesOpened = true;
            foreach (string g in plan.Close) byGuid[g].IsClosed = true;
            foreach (string g in plan.Unclose) byGuid[g].IsClosed = false;
            Log("Co-op: world map corrected in place to the host's (" + plan.Summary() + (plan.Reveal.Count > 0 ? ", " + drawn + " drawn now" : "") + "; no reveal actions run here)");
            return null;
        }
#endif
    }
}
