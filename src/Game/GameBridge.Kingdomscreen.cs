using System;
using System.Collections.Generic;
using Kingmaker;
using KingmakerCoop.Net;
#if !COOP_STUBS
using Kingmaker.Blueprints.Area;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.GameModes;
using Kingmaker.Kingdom;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "kingdomscreen" part (#268). Game-facing code lives in src/Game/ and src/Main.cs; the
    // rules (no save for the host's kingdom screens, the client's hold) are game-free in src/Session.cs.
    //
    // What the game does (2.1.7b, member lists and IL; nothing of this part has run in the game):
    // - GameHelper.EnterKingdomArea(BlueprintAreaEnterPoint returnPoint) sets KingdomState.ReturnPoint (the world map's
    //   enter point when none is given) and loads BlueprintRoot.Kingdom.EntryPoint with Game.LoadArea(point,
    //   AutoSaveMode.None); GameHelper.LeaveKingdomArea() loads KingdomState.ReturnPoint (or the world map's).
    // - A settlement screen is another area: the region's BlueprintRegion.SettlementBuildArea or
    //   SettlementBuildAreaWithWater (KingdomUISettlementWindow.OnEnterClick loads it).
    // - KingdomStarter.OnAreaDidLoad starts GameModeType.Kingdom; the settlement areas run KingdomSettlement.
    // So the kingdom-screen areas are the area of BlueprintRoot.Kingdom.EntryPoint and of each region's two settlement
    // build points, collected from the blueprints each time they are asked for (only at an area change and when a
    // client's state check finds only kingdom differences). The area this copy is in counts too while a kingdom mode
    // is on, in case a region is missing from KingdomState.Regions.
    public partial class GameBridge : IKingdomScreenGame
    {
#if !COOP_STUBS
        /// <summary>True when the area (its name, as AreaId) is the kingdom screen or a settlement screen.</summary>
        public bool IsKingdomScreenArea(string area)
        {
            if (string.IsNullOrEmpty(area)) return false;
            Game game = Game.Instance;
            if (game == null) return false;
            if (game.CurrentlyLoadedArea != null && game.CurrentlyLoadedArea.name == area
                && (game.IsModeActive(GameModeType.Kingdom) || game.IsModeActive(GameModeType.KingdomSettlement))) return true;
            return KingdomScreenAreaNames().Contains(area);
        }

        static HashSet<string> KingdomScreenAreaNames()
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                var root = Game.Instance.BlueprintRoot;
                if (root != null && root.Kingdom != null) KingdomScreenAdd(names, root.Kingdom.EntryPoint);
            }
            catch (Exception) { }
            try
            {
                KingdomState k = KingdomState.Instance;
                if (k != null && k.Regions != null)
                    foreach (RegionState r in k.Regions)
                    {
                        if (r == null || r.Blueprint == null) continue;
                        KingdomScreenAdd(names, r.Blueprint.SettlementBuildArea);
                        KingdomScreenAdd(names, r.Blueprint.SettlementBuildAreaWithWater);
                    }
            }
            catch (Exception) { }
            return names;
        }

        static void KingdomScreenAdd(HashSet<string> names, BlueprintAreaEnterPoint point)
        {
            if (point != null && point.Area != null && !string.IsNullOrEmpty(point.Area.name)) names.Add(point.Area.name);
        }

        /// <summary>TravelsaveOnLoadArea: true when this area change needs no save in its loading screen: into a kingdom
        /// screen or between them, or back to the area the host left for them.</summary>
        bool KingdomScreenNoTravelSave(string from, string to, Session session)
        {
            if (!FeatureSwitches.On(FeatureSwitches.KingdomHold)) return false;
            if (IsKingdomScreenArea(to)) return true;
            return IsKingdomScreenArea(from) && session != null && session.KingdomLeftFrom == to;
        }

        int _kingdomLoadsMark = -1;

        /// <summary>
        /// Test-bot actions (#268): kingdom-enter and kingdom-leave (host: the game's own calls of the world-map button
        /// and the screen's exit; "kingdom-leave if-open": not in the screens is ok, for a closing step), kingdom-loads [mark|at-most N] (client: the host's saves loaded and the kingdom holds;
        /// host: visits and returns without a save).
        /// </summary>
        string KingdomscreenBotAction(string[] w, Session session)
        {
            if (w[0] != "kingdom-enter" && w[0] != "kingdom-leave" && w[0] != "kingdom-loads") return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            Game game = Game.Instance;
            bool inScreens = KingdomScreenOpen;
            if (w[0] == "kingdom-loads")
            {
                if (session.Mode == SessionMode.Host)
                    return "ok: kingdom visits " + session.KingdomVisits + ", back without a save " + session.KingdomQuietReturns + ", in the kingdom screens " + (session.InKingdomScreens ? "yes" : "no") + " (mode " + game.CurrentMode + ")";
                string state = "saves loaded " + session.SavesLoaded + ", kingdom holds " + session.KingdomHolds + ", the host in the kingdom screens " + (session.HostInKingdomScreens ? "yes" : "no");
                if (w.Length > 1 && w[1] == "mark") { _kingdomLoadsMark = session.SavesLoaded; return "ok: marked; " + state; }
                if (w.Length > 2 && w[1] == "at-most")
                {
                    int most;
                    if (!int.TryParse(w[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out most)) return "fail: kingdom-loads at-most <n>";
                    if (_kingdomLoadsMark < 0) return "fail: no 'kingdom-loads mark' before";
                    int since = session.SavesLoaded - _kingdomLoadsMark;
                    return (since <= most ? "ok: " : "fail: more than " + most + " save load(s) since the mark; ") + since + " since the mark; " + state;
                }
                return "ok: " + state;
            }
            string who = Kingdomsteps.ScreenWho(w, session.Mode == SessionMode.Host);
            if (who != null) return who;
            if (LoadingProcess.Instance != null && LoadingProcess.Instance.IsLoadingInProcess) return "fail: still loading";
            if (session.Mode != SessionMode.Host)
            {
                // hollow rerun 2026-12-16 (kingdom-view): a joined copy's own view-only kingdom screen, by the calls the host's
                // steps make (the world map's kingdom button and the screen's exit), as its player would open it (#269)
                if (w[0] == "kingdom-leave")
                {
                    if (!inScreens) return "ok: nothing to leave: not in the kingdom screens (mode " + game.CurrentMode + ")";
                    GameHelper.LeaveKingdomArea();
                    return "ok: leaving this joined copy's kingdom view";
                }
                if (inScreens) return "ok: in the kingdom screens already (" + AreaId + ")";
                if (!KingdomState.Founded) return "skip: no kingdom founded on this copy";
                if (game.Player.IsInCombat || game.CurrentMode != GameModeType.Default && game.CurrentMode != GameModeType.Pause && game.CurrentMode != GameModeType.GlobalMap)
                    return "fail: not now (combat, a conversation, a cutscene or a window; mode " + game.CurrentMode + ")";
                string here = AreaId;
                GameHelper.EnterKingdomArea(KingdomscreenReturnPoint(game));
                return "ok: entering this joined copy's kingdom screen (view only) from " + here;
            }
            if (w[0] == "kingdom-leave")
            {
                if (!inScreens) return (w.Length > 1 && w[1] == "if-open" ? "ok: nothing to leave: " : "fail: ") + "not in the kingdom screens (mode " + game.CurrentMode + ")";
                KingdomState k = KingdomState.Instance;
                BlueprintAreaEnterPoint back = k != null ? k.ReturnPoint : null;
                GameHelper.LeaveKingdomArea();
                return "ok: leaving the kingdom screens for " + (back != null && back.Area != null ? back.Area.name : "the world map");
            }
            // kingdom-enter
            if (inScreens) return "ok: in the kingdom screens already (" + AreaId + ")";
            if (!KingdomState.Founded) return "fail: no kingdom founded (run `H kingdom-found` first, after `H backup-save <name>`)";
            if (_botgiveBackupName == null) return "fail: the kingdom screen runs the kingdom's timeline on the host; first `H backup-save <name>` in this run and wait for it";
            if (game.Player.IsInCombat || game.CurrentMode != GameModeType.Default && game.CurrentMode != GameModeType.Pause && game.CurrentMode != GameModeType.GlobalMap)
                return "fail: not now (combat, a conversation, a cutscene or a window; mode " + game.CurrentMode + ")";
            BlueprintAreaEnterPoint ret = KingdomscreenReturnPoint(game);
            bool map = game.CurrentMode == GameModeType.GlobalMap;
            string from = AreaId;
            GameHelper.EnterKingdomArea(ret);
            return "ok: entering the kingdom screen from " + from + "; it returns "
                + (ret != null ? "to " + from + " at " + ret.name : map ? "to the world map" : "to the world map (no enter point of " + from + " was found: the return is travel, one save)");
        }

        /// <summary>Where kingdom-leave brings the host back: the point this copy entered its area by, else any enter
        /// point of the area on the scene (AreaEnterPoint.Instances); null on the world map or when none is found.</summary>
        BlueprintAreaEnterPoint KingdomscreenReturnPoint(Game game)
        {
            if (game.CurrentMode == GameModeType.GlobalMap || game.CurrentlyLoadedArea == null) return null;
            try
            {
                if (_travelPoint != null && _travelArea == game.CurrentlyLoadedArea.name)
                {
                    BlueprintAreaEnterPoint p = Kingmaker.Blueprints.ResourcesLibrary.TryGetBlueprint<BlueprintAreaEnterPoint>(_travelPoint);
                    if (p != null && p.Area == game.CurrentlyLoadedArea) return p;
                }
                if (Kingmaker.View.AreaEnterPoint.Instances != null)
                    foreach (Kingmaker.View.AreaEnterPoint e in Kingmaker.View.AreaEnterPoint.Instances)
                        if (e != null && e.Blueprint != null && e.Blueprint.Area == game.CurrentlyLoadedArea) return e.Blueprint;
            }
            catch (Exception ex) { Log("Co-op: test bot: no enter point of this area found (" + ex.Message + ")"); }
            return null;
        }
#else
        public bool IsKingdomScreenArea(string area) { return false; }
        bool KingdomScreenNoTravelSave(string from, string to, Session session) { return false; }
        string KingdomscreenBotAction(string[] w, Session session) { return null; }
#endif
    }
}
