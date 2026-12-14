using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
using Kingmaker.Blueprints.Area;
using Kingmaker.Blueprints.Root;
using Kingmaker.Controllers.Rest;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using CultureInfo = System.Globalization.CultureInfo;
#if !COOP_STUBS
using Kingmaker.Controllers.Rest.State;
using Kingmaker.Globalmap;
using Kingmaker.Globalmap.Blueprints;
using Kingmaker.Globalmap.State;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the test bot's shortcuts to the world map and to a camp (#354 section B), so the world-map and
    // camping scenarios run from the early save at the trading post. Bot actions only: no hooks, no reflection lookups,
    // no messages. The rules (which road, which area, the job lines) are game-free in src/Botmap.cs.
    //
    //   to-map [direct]          host: leave the area for the world map: through the area's own exit to it when there
    //                            is one and it is open (AreaTransitionGroupCommand.ExecuteTransition, the step a walk to
    //                            an exit ends in), otherwise (or "direct") the game's own tp2globalmap cheat route,
    //                            GameHelper.EnterToArea(BlueprintRoot.GlobalMap.GlobalMapEnterPoint, AutoSaveMode.None)
    //   map-road [name|any]      host, on the world map: when no revealed location has a known road (the map-go rule),
    //                            open one: the location first reached from the party's (or the one named) and the roads
    //                            on the way, with the steps of the game's RevealReachableLocations cheat; "far": always
    //                            opens the road to the location the most roads away (at most BotMap.FarHops), for a
    //                            journey long enough to watch ("map-go far" then takes it)
    //   map-enter [name]         host, on the world map: enter the location the party stands at (GlobalMapRules.EnterLocation,
    //                            the "enter" button), or first move the party to the named revealed location the way the
    //                            game's GlobalMapTeleport action does (TeleportParty, then PartyPosition)
    //   map-ready [road [name]]  host, staged for "retry": leave the area for the world map (fail: on the way ...), then
    //                            ok once on the map and not travelling; with "road" also map-road
    //   camp-area [ambush]       host, staged for "retry": ok when the area allows camping (ambush: and names camp
    //                            encounters); otherwise to the world map, then into the first fitting area of a
    //                            world-map location (BotMap.PickCampArea), each step answering "fail: on the way ..."
    //   camp-start               host: a camp fire next to the leader (RestController.SpawnCampPlace) and the leader
    //                            walks to it (as the camp marker click does); the camp screen opens on the host.
    //                            The walk is the game's own click: RestInteraction.Interact(leader) (a Direct
    //                            interaction; a UnitInteractWithObject order for it is left without its target and
    //                            threw in Init, PC 2026-12-08). If the fire has no map object data yet the walk is kept
    //                            and "camp-go" starts it on a later try (BotmapWalkToFire)
    //   camp-go [hours] [spells|nospells]
    //                            host: confirm the camp screen as its "rest" button does (CampingState.UseSpells,
    //                            RestController.StartCamp(time)); default time CampingState.GetMinimumRestTime(true)
    //   camp-continue [hours]    host: the camp results window's "rest" button (RestCampController.ContinueRest ->
    //                            RestController.ContinueRest(time)): after the Camp phase (hunting, cooking, building
    //                            rolled; CampCoroutine raises HandleCampPhaseFinished) the game waits for that button and
    //                            stays in phase Camp for ever without it (PC run 2026-12-08: 300 s). Once per camp;
    //                            "ok" when the camp is past phase Camp. Default time CampingState.GetMinimumRestTime(true).
    //                            Hours below that minimum are raised to it (BotMap.RestHours): the game skips the night's
    //                            encounter roll and the rest for a shorter one (q886 rerun 2026-12-10). "short" keeps them;
    //                            camp-jobs over and camp-leave press it with camp-go's hours and "short", as before
    //   camp-end                 host: end a camp as the camp window's close does (BotCloseCamp: IRestCampUIHandler.
    //                            HandleCloseRestCamp, then Game.StopMode(Rest) if still on); "ok" when none is open (safe
    //                            as an always line). RestController.Stop() alone left Rest mode and the window on (PC 2026-12-08)
    //   camp-leave               host, staged for "retry" (and safe as "always retry"): ok once the game is out of Rest
    //                            mode. Camp screen (phase Manage): BotCloseCamp (the window's close); still on it
    //                            10 s later: camp-go. Phase Camp: camp-continue. Sleep and the rest: wait. So a scenario
    //                            that camped leaves the next one outside the camp (PC 2026-12-08: camp-ask left the host
    //                            in mode Rest, and cutscene, lootwin and held-switch could not start)
    //   camp-jobs [over]         any copy: who has which camp job, guard watch, spell slots left, UseSpells, phase;
    //                            "jobs <print>" and "slots <n>" for expect-same. "over": fail while a camp is open;
    //                            on the host it also presses camp-continue once, 8 s after camp-go, if still in phase Camp
    //   camp-chance always|restore
    //                            host: the camp's encounter chance (RandomEncountersRoot.ChanceOnCamp and
    //                            ChanceOnCampSecondTime, read by RandomEncounterManager.CampEncounterChance) set so the
    //                            sleep's roll always hits, and back; also clears CampingState.DisableRandomEncountersOnce
    //   map-encounters off|restore
    //                            any copy: RandomEncountersRoot.EncountersEnabled false (no world-map travel encounter, random
    //                            or custom, is rolled: RandomEncountersController.Tick returns before RollTravelEncounter), and
    //                            back to what it was (src/Mapencounters.cs; PC rerun round 4 n-drop-map)
    //
    // Game members used (2.1.7b, read from the member lists and IL on the cloud machine; none of this has run in the game):
    //   BlueprintRoot.GlobalMap (GlobalMapRoot.GlobalMapEnterPoint), CheatsTransfer.Tp2GlobalMap -> Tp2Loc
    //   ("tp2loc GlobalMapEnterPoint") -> GameHelper.EnterToArea(BlueprintAreaEnterPoint, AutoSaveMode) -> Game.LoadArea;
    //   AreaTransition.AreaEnterPoint/CheckRestrictions(UnitEntityData), AreaTransitionController.CanNotMove(exit, bool),
    //   AreaTransitionGroupCommand.ExecuteTransition(AreaTransition) (all used by GameBridge.cs already);
    //   GlobalMapRules: Instance, State, AllLocations, AllEdges, PartyInTravel, GetLocationObject, RevealLocation(loc, bool),
    //   TeleportParty(BlueprintLocation), UpdatePawnPosition(), PreviewLocationEntryType(BlueprintLocation), EnterLocation();
    //   GlobalMapLocation.Data/Blueprint, GlobalMapEdge.IsLocked/Location1/Location2/Blueprint/UpdateRenderers(),
    //   GlobalMapState.PartyLocation/PartyPosition (set)/Locations/GetEdgeData, MapPosition(BlueprintLocation),
    //   LocationData.EdgesOpened (field)/IsRevealed/Reveal()/AreaEntrance, MapEdgeData.UpdateExplored(1f, 1) (the cheat's
    //   arguments), BlueprintLocation.PossibleToRevealCondition.Check(null) (as the cheat calls it);
    //   BlueprintArea.CampingSettings (CampingAllowed, IsDungeon), BlueprintArea.RandomEncounterSettings.Tags;
    //   RestController.SpawnCampPlace(Vector3) (static), RestInteraction.Interact(UnitEntityData) (as ApplyCampAsk),
    //   RestController.StartCamp(TimeSpan) (called by RestCampController after it sets CampingState.UseSpells and
    //   RestUntilHealed), RestController.CurrentPhase, RestController.Stop(); Player.Camping: IsHunter/IsCooker/IsBuilder/
    //   IsSpecial(UnitEntityData, RestStatus) (null status: IsHunter's IL skips the WasHunting test), GuardSlots,
    //   GetGuards(int) (List<UnitReference>; an empty list out of range), UseSpells,
    //   RestUntilHealed, GetMinimumRestTime(bool), DisableRandomEncountersOnce; UnitReference from UnitEntityData (implicit);
    //   BlueprintRoot.RE (RandomEncountersRoot.ChanceOnCamp, ChanceOnCampSecondTime, EncountersEnabled); the chance read by
    //   RestController.TryRollRandomEncounter is round(chance * 100) against Random.Range(1, 101), the chance being
    //   ChanceOnCamp times at least 0.5 without a kingdom, so 2 always hits; Spellbook slot counts as GameBridge.Castcheck.
    public partial class GameBridge
    {
        string BotmapBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            switch (w[0])
            {
                case "to-map": case "map-road": case "map-enter": case "map-ready": case "camp-area": case "camp-start":
                case "camp-go": case "camp-continue": case "camp-end": case "camp-leave": case "camp-jobs": case "camp-chance": case "map-encounters": break;
                default: return null;
            }
#if COOP_STUBS
            return "fail: not in the stand-in game";
#else
            if (session == null) return "fail: no session";
            if (!InGame) return "fail: not in a game (loading?)";
            if (w[0] == "camp-jobs") return BotmapCampJobs(w, session);
            if (w[0] == "map-encounters") return BotmapEncounters(w);   // any copy: loaded game data, only the host's travel rolls them
            if (session.Mode == SessionMode.Client) return "fail: only the host does '" + w[0] + "' (the others load its save)";
            switch (w[0])
            {
                case "to-map": return BotmapToMap(w.Length > 1 && w[1] == "direct");
                case "map-road": return BotmapRoad(w.Length > 1 ? w[1] : null);
                case "map-enter": return BotmapEnter(w.Length > 1 ? w[1] : null);
                case "map-ready": return BotmapReady(w);
                case "camp-area": return BotmapCampArea(w.Contains("ambush"));
                case "camp-start": return BotmapCampStart();
                case "camp-go": return BotmapCampGo(w);
                case "camp-continue": return BotmapCampContinue(w);
                case "camp-end": return BotmapCampEnd();
                case "camp-leave": return BotmapCampLeave();
                default: return BotmapCampChance(w);
            }
#endif
        }

#if !COOP_STUBS
        static float _botmapWaitUntil = -1f;          // realtime until which a load this file started counts as under way
        static float _botmapChanceCamp = -1f, _botmapChanceCamp2 = -1f;   // the camp chances before "camp-chance always"
        static bool _botmapFirePending;               // camp-start placed a fire the leader could not walk to yet
        static bool _botmapContinued;                 // camp-continue already pressed "rest" in this camp
        static float _botmapCampGoAt = -1f;           // realtime of the last camp-go that started a camp
        static double _botmapCampHours = 8;           // its hours, for the rest that follows the Camp phase
        static Vector3 _botmapFireAt;                 // where camp-start placed it

        static bool BotmapWaiting { get { return Time.realtimeSinceStartup < _botmapWaitUntil; } }
        static void BotmapStartedLoad() { _botmapWaitUntil = Time.realtimeSinceStartup + 20f; }

        static string BotmapHere()
        {
            Game game = Game.Instance;
            return game.CurrentlyLoadedArea != null ? game.CurrentlyLoadedArea.name : "(no area)";
        }

        static string BotmapWhere()
        {
            GlobalMapRules rules = GlobalMapRules.Instance;
            if (rules == null) return "in " + BotmapHere();
            BlueprintLocation at = GlobalMapRules.State.PartyLocation;
            return "on the world map at " + (at != null ? at.name : "(between places)") + (rules.PartyInTravel ? ", travelling" : "");
        }

        string BotmapToMap(bool direct)
        {
            Game game = Game.Instance;
            if (GlobalMapRules.Instance != null) return "ok: already " + BotmapWhere();
            if (BotmapWaiting) return "fail: on the way: a load started by the bot is under way";
            if (game.Player.IsInCombat) return "fail: the party is in combat in " + BotmapHere();
            BlueprintRoot root = BlueprintRoot.Instance;
            BlueprintAreaEnterPoint enter = root != null && root.GlobalMap != null ? root.GlobalMap.GlobalMapEnterPoint : null;
            if (enter == null) return "fail: the game's data names no world-map enter point (BlueprintRoot.GlobalMap.GlobalMapEnterPoint)";
            string here = BotmapHere(), note = null;
            if (!direct)
            {
                UnitEntityData main = game.Player.MainCharacter.Value;
                AreaTransition exit = null;
                float best = float.MaxValue;
                foreach (AreaTransition t in UnityEngine.Object.FindObjectsOfType<AreaTransition>())
                {
                    if (t == null || !t.isActiveAndEnabled || t.MapObject == null || !t.MapObject.IsInGame || t.AreaEnterPoint == null) continue;
                    if (t.AreaEnterPoint != enter && t.AreaEnterPoint.Area != enter.Area) continue;
                    float d = main != null ? Vector3.Distance(t.transform.position, main.Position) : 0f;
                    if (d < best) { exit = t; best = d; }
                }
                if (exit == null) note = "no exit of " + here + " leads to the world map";
                else
                {
                    bool open = true;
                    try { open = main == null || exit.CheckRestrictions(main); } catch (Exception) { open = false; }
                    bool heavy = Kingmaker.UI.MapObjectOvertip.AreaTransitionController.CanNotMove(exit, false);
                    if (open && !heavy)
                    {
                        BotmapStartedLoad();
                        AreaTransitionGroupCommand.ExecuteTransition(exit);
                        return "ok: leaving " + here + " for the world map through its exit '" + exit.name + "' (" + best.ToString("0", CultureInfo.InvariantCulture) + " m from the leader)";
                    }
                    note = "its exit '" + exit.name + "' is " + (heavy ? "refused: the party is too heavily loaded" : "closed for now (restrictions)");
                }
            }
            BotmapStartedLoad();
            GameHelper.EnterToArea(enter, AutoSaveMode.None);
            return "ok: loading the world map from " + here + " by the game's tp2globalmap route (" + enter.name + ")" + (note != null ? "; " + note : "");
        }

        /// <summary>The revealed locations other than the party's, as map-go sees them (MapGo.Place).</summary>
        static List<MapGo.Place> BotmapPlaces(GlobalMapRules rules)
        {
            GlobalMapState state = GlobalMapRules.State;
            var places = new List<MapGo.Place>();
            Vector3 from = rules.Pawn != null ? rules.Pawn.Position : Vector3.zero;
            foreach (LocationData l in state.Locations.Values)
            {
                if (l == null || !l.IsRevealed || l.Blueprint == null || l.Blueprint == state.PartyLocation) continue;
                GlobalMapLocation target = null;
                try { target = rules.GetLocationObject(l.Blueprint); } catch (Exception) { }
                if (target == null) continue;
                places.Add(new MapGo.Place(l.Blueprint.name, l.EdgesOpened, rules.Pawn != null ? Vector3.Distance(target.transform.position, from) : 0f));
            }
            return places;
        }

        string BotmapRoad(string wanted)
        {
            GlobalMapRules rules = GlobalMapRules.Instance;
            if (rules == null) return "fail: not on the world map (" + BotmapWhere() + "; to-map first)";
            if (rules.PartyInTravel) return "fail: the party is travelling";
            GlobalMapState state = GlobalMapRules.State;
            string why;
            List<MapGo.Place> places = BotmapPlaces(rules);
            int known = MapGo.Pick(places, wanted, out why);
            if (known >= 0 && wanted != "far") return "ok: a road is known already to " + places[known].Name + " (nothing opened)";   // "far" opens a long road anyway (BotMap.RoadTo)

            var locations = new List<GlobalMapLocation>();
            var index = new Dictionary<GlobalMapLocation, int>();
            foreach (GlobalMapLocation l in rules.AllLocations)
                if (l != null && l.Blueprint != null && l.Data != null && !index.ContainsKey(l)) { index[l] = locations.Count; locations.Add(l); }
            GlobalMapLocation startObject = state.PartyLocation != null ? rules.GetLocationObject(state.PartyLocation) : null;
            int start;
            if (startObject == null || !index.TryGetValue(startObject, out start)) return "skip: the party is not at a world-map location (" + BotmapWhere() + ")";
            var edges = new List<KeyValuePair<int, int>>();
            var edgeObjects = new List<GlobalMapEdge>();
            bool forced = false;
            retryForced:
            edges.Clear(); edgeObjects.Clear();
            foreach (GlobalMapEdge e in rules.AllEdges)
            {
                int a, b;
                if (e == null || (e.IsLocked && !forced) || e.Location1 == null || e.Location2 == null || !index.TryGetValue(e.Location1, out a) || !index.TryGetValue(e.Location2, out b)) continue;
                edges.Add(new KeyValuePair<int, int>(a, b)); edgeObjects.Add(e);
            }
            var revealable = new List<bool>(); var names = new List<string>();
            foreach (GlobalMapLocation l in locations)
            {
                bool may = true;
                try { may = l.Blueprint.PossibleToRevealCondition == null || l.Blueprint.PossibleToRevealCondition.Check(null); } catch (Exception) { may = false; }
                revealable.Add(may || forced); names.Add(l.Blueprint.name);
            }
            List<int> used;
            List<int> path = BotMap.RoadTo(locations.Count, edges, revealable, names, start, wanted, out used, out why);
            if (path == null && !forced) { forced = true; revealable.Clear(); names.Clear(); goto retryForced; }   // early in the story every road may be locked: a fixture opens it anyway
            if (path == null) return "skip: " + why + " (even with locked roads and reveal conditions ignored)";
            foreach (int i in path)
            {
                LocationData data = locations[i].Data;
                data.EdgesOpened = true;
                data.Reveal();
                rules.RevealLocation(locations[i], true);
            }
            // Run 906b (ch2-map-travel): roads explored from one end only made the game stop the journey at the first
            // waypoint (GlobalMapLocation.OpenOutgoingEdges); BotMap.RoadExplore says which ends to explore so it runs on.
            float exploreDistance = 0f;
            try { exploreDistance = Kingmaker.Blueprints.Root.BlueprintRoot.Instance.GlobalMap.ExploreDistance; } catch (Exception) { }
            int ends = 0;
            foreach (BotMap.Explore x in BotMap.RoadExplore(start, path, used, edges))
            {
                GlobalMapEdge edge = edgeObjects[x.Edge];
                MapEdgeData data = state.GetEdgeData(edge.Blueprint);
                if (data == null) continue;
                float part = 1f;
                if (!x.Full)
                {
                    float length = 0f;
                    try { length = edge.Spline.WorldLength; } catch (Exception) { }
                    part = length > 0f && exploreDistance > 0f ? Math.Min(1f, exploreDistance / length) : 1f;
                }
                if (data.UpdateExplored(part, x.Dir)) ends++;
                edge.UpdateRenderers();
            }
            var way = new List<string>();
            foreach (int i in path) way.Add(names[i]);
            return "ok: opened the road from " + names[start] + " to " + way[way.Count - 1] + (way.Count > 1 ? " (via " + string.Join(", ", way.Take(way.Count - 1).ToArray()) + ")" : "")
                + ", " + used.Count + " road(s) explored, " + ends + " road end(s) marked so the journey does not stop on the way";
        }

        string BotmapEnter(string wanted)
        {
            GlobalMapRules rules = GlobalMapRules.Instance;
            if (rules == null) return "fail: not on the world map (" + BotmapWhere() + ")";
            if (rules.PartyInTravel) return "fail: the party is travelling";
            if (BotmapWaiting) return "fail: on the way: a load started by the bot is under way";
            GlobalMapState state = GlobalMapRules.State;
            BlueprintLocation target = state.PartyLocation;
            if (!string.IsNullOrEmpty(wanted))
            {
                LocationData found = null;
                foreach (LocationData l in state.Locations.Values)
                {
                    if (l == null || l.Blueprint == null || !l.IsRevealed || l.Blueprint.name.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (found == null || string.CompareOrdinal(l.Blueprint.name, found.Blueprint.name) < 0) found = l;
                }
                if (found == null) return "fail: no revealed location named like '" + wanted + "'";
                target = found.Blueprint;
            }
            return BotmapEnterLocation(rules, target);
        }

        string BotmapEnterLocation(GlobalMapRules rules, BlueprintLocation target)
        {
            GlobalMapState state = GlobalMapRules.State;
            if (target == null) return "fail: the party is between places on the world map";
            string moved = "";
            if (target != state.PartyLocation)
            {
                // What the game's GlobalMapTeleport action does: TeleportParty, then the party's position.
                rules.TeleportParty(target);
                state.PartyPosition = new MapPosition(target);
                rules.UpdatePawnPosition();
                moved = " (moved there on the map first)";
            }
            GlobalMapRules.LocationEntranceType type = rules.PreviewLocationEntryType(target);
            BotmapStartedLoad();
            rules.EnterLocation();
            return "ok: entering " + target.name + moved + ", entry " + type;
        }

        string BotmapReady(string[] w)
        {
            GlobalMapRules rules = GlobalMapRules.Instance;
            bool road = w.Length > 1 && w[1] == "road";
            string stage = BotMap.Stage(false, rules != null, rules != null && rules.PartyInTravel, Game.Instance.Player.IsInCombat, BotmapWaiting && rules == null);
            if (stage == "wait") return "fail: on the way: a load started by the bot is under way";
            if (stage == "combat") return "fail: the party is in combat in " + BotmapHere();
            if (stage == "to-map") { string r = BotmapToMap(false); return r.StartsWith("ok: ") ? "fail: on the way: " + r.Substring(4) : r; }
            if (stage == "stopped") return "fail: the party is travelling on the world map";
            string opened = road ? BotmapRoad(w.Length > 2 ? w[2] : null) : null;
            if (opened != null && !opened.StartsWith("ok: ")) return opened;
            return "ok: " + BotmapWhere() + (opened != null ? "; " + opened.Substring(4) : "");
        }

        static BotMap.CampArea BotmapCampAreaOf(BlueprintArea area, bool revealed)
        {
            CampingSettings camp = area.CampingSettings;
            RandomEncounterSettings re = area.RandomEncounterSettings;
            return new BotMap.CampArea(area.name, camp != null && camp.CampingAllowed, camp != null && camp.IsDungeon, re != null && re.Tags != null && re.Tags.Length > 0, revealed);
        }

        string BotmapCampArea(bool ambush)
        {
            Game game = Game.Instance;
            GlobalMapRules rules = GlobalMapRules.Instance;
            bool hereFits = rules == null && game.CurrentlyLoadedArea != null && BotMap.Fits(BotmapCampAreaOf(game.CurrentlyLoadedArea, true), ambush);
            string stage = BotMap.Stage(hereFits, rules != null, rules != null && rules.PartyInTravel, game.Player.IsInCombat, BotmapWaiting);
            switch (stage)
            {
                case "here":
                    if (game.Player.IsInCombat) return "fail: camping is allowed in " + BotmapHere() + " but the party is in combat";
                    return "ok: camping is allowed here in " + BotmapHere() + (ambush ? " and its data names camp encounters" : "");
                case "wait": return "fail: on the way: a load started by the bot is under way";
                case "combat": return "fail: the party is in combat in " + BotmapHere();
                case "stopped": return "fail: the party is travelling on the world map";
                case "to-map": { string r = BotmapToMap(false); return r.StartsWith("ok: ") ? "fail: on the way (camping is not allowed in " + BotmapHere() + "): " + r.Substring(4) : r; }
            }
            // On the world map: the locations whose own area may be camped in.
            GlobalMapState state = GlobalMapRules.State;
            var areas = new List<BotMap.CampArea>();
            var locations = new List<BlueprintLocation>();
            foreach (LocationData l in state.Locations.Values)
            {
                if (l == null || l.Blueprint == null) continue;
                BlueprintAreaEnterPoint entrance = null;
                try { entrance = l.AreaEntrance; } catch (Exception) { }
                if (entrance == null || entrance.Area == null) continue;
                BotMap.CampArea a = BotmapCampAreaOf(entrance.Area, l.IsRevealed);
                if (BotMap.Fits(a, ambush))
                {
                    try { if (rules.PreviewLocationEntryType(l.Blueprint) != GlobalMapRules.LocationEntranceType.Area) a.Allowed = false; }
                    catch (Exception) { a.Allowed = false; }
                }
                areas.Add(a); locations.Add(l.Blueprint);
            }
            string why;
            int pick = BotMap.PickCampArea(areas, ambush, null, out why);
            if (pick < 0) return "skip: " + why;
            string entered = BotmapEnterLocation(rules, locations[pick]);
            return entered.StartsWith("ok: ") ? "fail: on the way: " + entered.Substring(4) + " for its area " + areas[pick].Name + (areas[pick].Revealed ? "" : " (a location not revealed yet)") : entered;
        }

        string BotmapCampStart()
        {
            Game game = Game.Instance;
            if (game.IsModeActive(GameModeType.Rest)) { _botmapFirePending = false; return "ok: the host is camping already (phase " + game.RestController.CurrentPhase + ")"; }
            if (game.Player == null || game.Player.MainCharacter == null) return "fail: no party yet (Game.Player or its main character is missing)";
            if (GlobalMapRules.Instance != null) return "fail: on the world map (camp-area first: the bot camps in an area)";
            if (CampnoteAreaForbids(game)) return "skip: camping is not allowed in " + BotmapHere();
            if (game.Player.IsInCombat) return "fail: the party is in combat";
            UnitEntityData leader = game.Player.MainCharacter.Value;
            if (leader == null) return "fail: no main character";
            if (game.CurrentlyLoadedArea == null) return "fail: no area is loaded, so there is nowhere to put a camp fire";
            Vector3 p = leader.Position + new Vector3(1.5f, 0f, 0f);
            try { RestController.SpawnCampPlace(p); }   // moves the fire when the player's one exists already
            catch (Exception ex) { return "fail: the game could not place a camp fire in " + BotmapHere() + " (RestController.SpawnCampPlace threw " + ex.GetType().Name + ": " + ex.Message + ")"; }
            _botmapFireAt = p; _botmapFirePending = true;
            string walk = BotmapWalkToFire();
            if (walk == null) return "ok: camp fire placed in " + BotmapHere() + "; " + leader.CharacterName + " walks to it (the camp screen opens on the host)";
            if (walk.StartsWith("fail: no camp fire")) { _botmapFirePending = false; return walk + " in " + BotmapHere(); }
            return "ok: camp fire placed in " + BotmapHere() + ", but " + walk.Substring(6) + "; camp-go starts the walk on a later try";
        }

        /// <summary>
        /// The leader walks to the fire camp-start placed (the nearest RestInteraction within 5 m). Null when the walk
        /// started; otherwise "fail: ..." with why, and the walk stays pending. Interact reads MapObject.Data (IL), which
        /// would be null until the game has added the fire's entity.
        /// </summary>
        string BotmapWalkToFire()
        {
            Game game = Game.Instance;
            UnitEntityData leader = game.Player.MainCharacter.Value;
            if (leader == null) return "fail: no main character";
            RestInteraction best = null;
            float bestDistance = 5f;
            foreach (RestInteraction fire in UnityEngine.Object.FindObjectsOfType<RestInteraction>())
            {
                if (fire == null || !fire.isActiveAndEnabled) continue;
                float d = Vector3.Distance(fire.transform.position, _botmapFireAt);
                if (d < bestDistance) { best = fire; bestDistance = d; }
            }
            if (best == null) return "fail: no camp fire appeared next to " + leader.CharacterName;
            string paused = game.IsPaused ? " (the game is paused: unpause)" : "";
            if (leader.Commands == null) return "fail: " + leader.CharacterName + " has no command queue yet";
            MapObjectView view = best.MapObject;
            if (view == null || view.Data == null) return "fail: the game has not added the fire yet" + paused;
            // RestInteraction is a Direct interaction: UnitInteractWithObject's constructor logs "map object doesn't support
            // Approach interaction" and leaves Interaction null for it, so Init threw (PC runs 2026-12-08, IL). The game's
            // click calls Interact(user); RestInteraction.OnInteract then orders the party's UnitApproachCamp itself.
            try { best.Interact(leader); }
            catch (Exception ex) { Log("Bot camp-start: the walk to the fire threw " + ex); return "fail: the walk to the fire threw " + ex.GetType().Name + paused; }
            _botmapFirePending = false;
            Log("Bot camp-start: " + leader.CharacterName + " walks to the camp fire");
            return null;
        }

        string BotmapCampGo(string[] w)
        {
            Game game = Game.Instance;
            if (!game.IsModeActive(GameModeType.Rest))
            {
                if (!_botmapFirePending) return "fail: no camp open yet (camp-start first, then wait for the walk)";
                string walk = BotmapWalkToFire();
                return "fail: no camp open yet; " + (walk == null ? "the leader walks to the camp fire now" : "camp-start's fire: " + walk.Substring(6));
            }
            _botmapFirePending = false;
            RestController rest = game.RestController;
            if (rest.CurrentPhase != RestPhase.Manage) return "ok: the camp is past its camp screen (phase " + rest.CurrentPhase + ")";
            CampingState camping = game.Player.Camping;
            TimeSpan time = camping.GetMinimumRestTime(true);
            double hours;
            if (w.Length > 1 && double.TryParse(w[1], System.Globalization.NumberStyles.Float, CultureInfo.InvariantCulture, out hours) && hours > 0 && hours <= 72) time = TimeSpan.FromHours(hours);
            if (w.Contains("spells")) camping.UseSpells = true;
            if (w.Contains("nospells")) camping.UseSpells = false;
            _botmapContinued = false;
            bool started = rest.StartCamp(time);
            if (started) { _botmapCampGoAt = Time.realtimeSinceStartup; _botmapCampHours = time.TotalHours; }
            return (started ? "ok: camp started for " : "fail: the game did not start the camp (StartCamp returned false) for ") + time.TotalHours.ToString("0.0", CultureInfo.InvariantCulture)
                + " h, spells used for healing " + (camping.UseSpells ? "yes" : "no") + ", phase now " + rest.CurrentPhase + "; the camp window may stay open on the host";
        }

        string BotmapCampContinue(string[] w)
        {
            Game game = Game.Instance;
            if (!game.IsModeActive(GameModeType.Rest)) return "fail: no camp open (camp-start, camp-go first)";
            RestController rest = game.RestController;
            if (rest.CurrentPhase == RestPhase.Manage) return "fail: the camp is still on its camp screen (camp-go first)";
            if (rest.CurrentPhase != RestPhase.Camp) return "ok: the camp is past its Camp phase (phase " + rest.CurrentPhase + ")";
            if (_botmapContinued) return "fail: rest already asked for; still in phase Camp";
            if (rest.Status == null) return "fail: the Camp phase has not rolled yet (no RestStatus)";
            // Below the game's minimum the sleep phase skips the night's roll and the rest (BotMap.RestHours); the minimum
            // is read now, after the Camp phase moved the clock, as StartSleepPhase reads it on the next ticks.
            double minimum = game.Player.Camping.GetMinimumRestTime(true).TotalHours;
            double hours;
            if (w.Length < 2 || !double.TryParse(w[1], System.Globalization.NumberStyles.Float, CultureInfo.InvariantCulture, out hours) || hours <= 0 || hours > 72) hours = 0;
            string note;
            TimeSpan time = TimeSpan.FromHours(BotMap.RestHours(hours, minimum, w.Contains("short"), out note));
            rest.ContinueRest(time);
            _botmapContinued = true;
            Log("Bot camp-continue: rest " + note);
            return "ok: rest asked for " + time.TotalHours.ToString("0.0", CultureInfo.InvariantCulture) + " h after the Camp phase (phase now " + rest.CurrentPhase + "; " + note + ")";
        }

        string BotmapCampEnd()
        {
            _botmapContinued = false; _botmapCampGoAt = -1f;
            _botmapFirePending = false;   // a fire camp-start placed but never reached is not walked to later
            Game game = Game.Instance;
            if (!game.IsModeActive(GameModeType.Rest)) return "ok: no camp open";
            string was = game.RestController.CurrentPhase.ToString();
            return "ok: " + BotCloseCamp() + " (phase was " + was + ")";
        }

        /// <summary>
        /// Ends the host's camp as the camp window's close does (IL, RestCampController.HandleCloseRestCamp: hides the
        /// window and Game.StopMode(Rest); the mode's end runs RestController.Stop as its controller). Calling
        /// RestController.Stop() alone (as camp-end and camp-stop did) left the Rest mode and the camp window on (PC runs
        /// 2026-12-08), so the host could not save, the joined copy stayed paused with the window and the next scenario
        /// could not start. The mode is stopped directly if the window was not there to do it.
        /// </summary>
        string BotCloseCamp()
        {
            Game game = Game.Instance;
            Kingmaker.PubSubSystem.EventBus.RaiseEvent(new Action<Kingmaker.PubSubSystem.IRestCampUIHandler>(BotCloseCampWindow));
            if (!game.IsModeActive(GameModeType.Rest)) return "closed the camp window (Rest mode off)";
            game.StopMode(GameModeType.Rest);
            return game.IsModeActive(GameModeType.Rest) ? "asked the game to end the camp, but Rest mode is still on" : "stopped the Rest mode (no camp window closed it)";
        }

        static void BotCloseCampWindow(Kingmaker.PubSubSystem.IRestCampUIHandler h) { h.HandleCloseRestCamp(); }

        static float _botmapLeaveStopAt = -1f;        // realtime of camp-leave's close on the camp screen

        string BotmapCampLeave()
        {
            Game game = Game.Instance;
            if (!game.IsModeActive(GameModeType.Rest))
            {
                bool had = _botmapLeaveStopAt > 0f; _botmapLeaveStopAt = -1f;
                _botmapContinued = false; _botmapCampGoAt = -1f; _botmapFirePending = false;
                return "ok: no camp open" + (had ? " (left it)" : "");
            }
            RestController rest = game.RestController;
            if (rest == null) return "fail: in Rest mode without a rest controller";
            RestPhase phase = rest.CurrentPhase;
            if (phase == RestPhase.Manage)
            {
                if (_botmapLeaveStopAt < 0f)
                {
                    _botmapLeaveStopAt = Time.realtimeSinceStartup;
                    string closed = BotCloseCamp();   // as the window's close: RestController.Stop() alone kept Rest mode on
                    return game.IsModeActive(GameModeType.Rest) ? "fail: on the way: " + closed : "ok: " + closed;
                }
                if (Time.realtimeSinceStartup - _botmapLeaveStopAt < 10f) return "fail: on the way: the camp screen is still open";
                return "fail: on the way: the camp screen stayed open after Stop, so the camp goes on (" + BotmapCampGo(new[] { "camp-go" }) + ")";
            }
            if (phase == RestPhase.Camp)
            {
                if (_botmapContinued) return "fail: on the way: rest asked for, still in phase Camp";
                return "fail: on the way: " + BotmapCampContinue(new[] { "camp-continue", _botmapCampHours.ToString("R", CultureInfo.InvariantCulture), "short" });
            }
            return "fail: on the way: the camp is in phase " + phase;
        }

        static bool? _botmapEncSaved;                 // EncountersEnabled before "map-encounters off" (src/Mapencounters.cs)

        /// <summary>"map-encounters off|restore": RandomEncountersRoot.EncountersEnabled, which RandomEncountersController.Tick
        /// reads before every travel roll (2.1.7b IL); the rule and its reasons are in src/Mapencounters.cs.</summary>
        string BotmapEncounters(string[] w)
        {
            BlueprintRoot root = BlueprintRoot.Instance;
            RandomEncountersRoot re = root != null ? root.RE : null;
            if (re == null) return "fail: the game's data has no random encounter settings (BlueprintRoot.RE)";
            string answer;
            bool? set = Mapencounters.Apply(w, re.EncountersEnabled, ref _botmapEncSaved, out answer);
            if (set.HasValue) re.EncountersEnabled = set.Value;
            return answer;
        }

        string BotmapCampChance(string[] w)
        {
            BlueprintRoot root = BlueprintRoot.Instance;
            RandomEncountersRoot re = root != null ? root.RE : null;
            if (re == null) return "fail: the game's data has no random encounter settings (BlueprintRoot.RE)";
            if (w.Length > 1 && w[1] == "restore")
            {
                if (_botmapChanceCamp < 0) return "ok: nothing to restore (camp chance " + re.ChanceOnCamp.ToString("0.###", CultureInfo.InvariantCulture) + ")";
                re.ChanceOnCamp = _botmapChanceCamp; re.ChanceOnCampSecondTime = _botmapChanceCamp2;
                _botmapChanceCamp = -1f; _botmapChanceCamp2 = -1f;
                return "ok: camp encounter chance back to " + re.ChanceOnCamp.ToString("0.###", CultureInfo.InvariantCulture);
            }
            if (w.Length < 2 || w[1] != "always") return "fail: camp-chance always|restore";
            if (_botmapChanceCamp < 0) { _botmapChanceCamp = re.ChanceOnCamp; _botmapChanceCamp2 = re.ChanceOnCampSecondTime; }
            re.ChanceOnCamp = 2f; re.ChanceOnCampSecondTime = 2f;
            CampingState camping = Game.Instance.Player.Camping;
            bool once = camping.DisableRandomEncountersOnce;
            if (once) camping.DisableRandomEncountersOnce = false;
            return "ok: camp encounter chance " + _botmapChanceCamp.ToString("0.###", CultureInfo.InvariantCulture) + " -> 2 (every sleep roll hits; camp-chance restore puts it back)"
                + (once ? "; the game's 'no encounter next camp' was set and is cleared" : "") + (re.EncountersEnabled ? "" : "; random encounters are switched off in the game's data");
        }

        string BotmapCampJobs(string[] w, Session session)
        {
            Game game = Game.Instance;
            bool open = game.IsModeActive(GameModeType.Rest);
            if (w.Length > 1 && w[1] == "over" && open)
            {
                // The game waits in phase Camp for the results window's "rest" button (see camp-continue); the scenarios
                // that wait for "over" press it here once, a few seconds after camp-go, as a player would.
                string pressed = "";
                if (session.Mode == SessionMode.Host && game.RestController.CurrentPhase == RestPhase.Camp && !_botmapContinued
                    && _botmapCampGoAt > 0 && Time.realtimeSinceStartup - _botmapCampGoAt > 8f)
                    pressed = "; " + BotmapCampContinue(new[] { "camp-continue", _botmapCampHours.ToString("R", CultureInfo.InvariantCulture), "short" });
                return "fail: the camp is still open (phase " + game.RestController.CurrentPhase + ")" + pressed;
            }
            CampingState camping = game.Player.Camping;
            if (camping == null) return "fail: no camping state";
            var lines = new List<string>(); var keys = new List<string>();
            int total = 0;
            foreach (UnitEntityData unit in game.Player.Party)
            {
                if (unit == null) continue;
                UnitReference r = unit;
                // The game's own questions (a null RestStatus skips their "was there hunting at all" part).
                bool hunts = camping.IsHunter(unit, null), cooks = camping.IsCooker(unit, null), builds = camping.IsBuilder(unit, null), special = camping.IsSpecial(unit, null);
                int watch = 0;
                for (int i = 0; i < CampingState.GuardSlots && watch == 0; i++)
                {
                    List<UnitReference> guards = camping.GetGuards(i);
                    if (guards != null && guards.Contains(r)) watch = i + 1;
                }
                int slots = BotmapSlotsLeft(unit);
                total += Math.Max(0, slots);
                string owner = "";
                if (session.Mode != SessionMode.Offline) { try { owner = session.PlayerName(session.OwnerOf(HostId(unit))); } catch (Exception) { } }
                lines.Add(BotMap.JobLine(unit.CharacterName, owner, hunts, cooks, builds, special, watch, slots));
                keys.Add(BotMap.JobLine(unit.CharacterName, null, hunts, cooks, builds, special, watch, -1));
            }
            string text = "jobs " + BotMap.JobPrint(keys) + " slots " + total + " camping " + (open ? "yes phase " + game.RestController.CurrentPhase : "no")
                + ", use spells " + (camping.UseSpells ? "yes" : "no") + ", until healed " + (camping.RestUntilHealed ? "yes" : "no") + ", guard watches " + CampingState.GuardSlots
                + " | " + string.Join("; ", lines.ToArray());
            Log("Bot camp-jobs: " + text);
            return "ok: " + text;
        }

        /// <summary>Spell slots left over all spellbooks (spontaneous casts left, prepared slots still available); -1: no spellbook.</summary>
        static int BotmapSlotsLeft(UnitEntityData unit)
        {
            int left = 0; bool any = false;
            foreach (Spellbook book in unit.Descriptor.Spellbooks)
            {
                if (book == null || book.Blueprint == null) continue;
                any = true;
                for (int level = 1; level < 10; level++)
                {
                    if (book.Blueprint.Spontaneous) { left += book.GetSpontaneousSlots(level); continue; }
                    IEnumerable<SpellSlot> list = book.GetMemorizedSpellSlots(level);
                    if (list == null) continue;
                    foreach (SpellSlot slot in list) if (slot != null && slot.Spell != null && slot.Available) left++;
                }
            }
            return any ? left : -1;
        }
#endif
    }
}
