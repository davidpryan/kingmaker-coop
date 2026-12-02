using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints.Area;
using KingmakerCoop.Net;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "scripttravel" part (issue #371). The rule and the lines are game-free in ScriptTravel
    // (src/Maptravel.cs).
    //
    // Story scripts that take the party to another area run on every copy that runs their conversation, cutscene or
    // trigger, and nothing stopped them on a joined copy: it loaded the area by itself, on its own timing, and then
    // loaded once more from the host's arrival save (travelsave, #187). Clicked exits are relayed to the host
    // (RelayExit); teleports inside an area are left alone (the floors part follows them).
    //
    // Hooked (prefixes on public overrides of GameAction.RunAction(), 2.1.7b, read from the IL; nothing here has run
    // in the game):
    //   TeleportParty.RunAction      exitPositon.Area == Game.CurrentlyLoadedArea -> Game.Teleport (same area, runs);
    //                                otherwise GameHelper.EnterToArea(exitPositon, AutoSaveMode) -> Game.LoadArea(2),
    //                                then AfterTeleport in a loading-process step
    //   EnterKingdomArea.RunAction   GameHelper.EnterKingdomArea(ReturnPoint) -> Game.LoadArea(KingdomRoot.EntryPoint),
    //                                with a message box first in one kingdom difficulty (its button spends kingdom time)
    //   CapitalExit.RunAction        CapitalCompanionLogic.ExitCapital(Destination, AutoSaveMode) (the party-choice
    //                                window, then Game.LoadArea(destination)); without that logic as TeleportParty
    //   ActionEnterToDungeon.RunAction      sets PlayerDungeonState.Stage, the party-choice window, then
    //                                       Game.LoadArea(GetCurrentStageEnterPoint())
    //   ActionGoDeeperIntoDungeon.RunAction experience, drops the stage's saved area state, NextStage, Game.LoadAreaForce
    // With the switch "scripttravel" (opt-in, joined copy) the prefix returns false for an area change to another
    // area: this copy keeps its area, says so, and loads the host's save from its loading screen when it comes (or,
    // when the host's game refuses that save, follows by the host's enter point: travelfollow). What the skipped
    // action would have done after loading (AfterTeleport, the kingdom time, the dungeon stage, the experience) is in
    // the host's save. Switch off: report only, the area change runs here as before and the line says so.
    //
    // Bot: "script-teleport <enter point>" (builds a TeleportParty, AutoSaveMode.None, and runs it here, as a
    // conversation would on every copy), "script-travel-stats".
    public partial class GameBridge
    {
#if !COOP_STUBS
        /// <summary>Set by Main: the prefixes are installed (ActionLeftToHost asks).</summary>
        public static bool ScripttravelHooked;
        int _scriptTravelLeft, _scriptTravelOwn;
        string _scriptTravelLast = "";

        /// <summary>Where this scripted action takes the party, and whether that is another area than this copy's.
        /// False for an action that is not one of the area changes above.</summary>
        bool ScripttravelDestination(Kingmaker.ElementsSystem.GameAction act, out string to)
        {
            to = "";
            Game game = Game.Instance;
            if (act == null || game == null || game.CurrentlyLoadedArea == null) return false;
            var teleport = act as Kingmaker.Designers.EventConditionActionSystem.Actions.TeleportParty;
            if (teleport != null) return ScripttravelOtherArea(teleport.exitPositon, game, out to);
            var capital = act as Kingmaker.Designers.TempMapCode.Capital.CapitalExit;
            if (capital != null) return ScripttravelOtherArea(capital.Destination, game, out to);
            if (act is Kingmaker.Designers.EventConditionActionSystem.Actions.EnterKingdomArea) { to = "the kingdom"; return true; }
            if (act is Kingmaker.Dungeon.Actions.ActionEnterToDungeon || act is Kingmaker.Dungeon.Actions.ActionGoDeeperIntoDungeon) { to = "the dungeon"; return true; }
            return false;
        }

        static bool ScripttravelOtherArea(BlueprintAreaEnterPoint point, Game game, out string to)
        {
            to = "";
            if (point == null || point.Area == null) return false;   // the game's own run fails on it; nothing to leave to the host
            to = point.Area.name;
            return point.Area != game.CurrentlyLoadedArea;
        }

        bool ScripttravelJoined() { return Session != null && Session.HostDecidesOutcomes; }

        /// <summary>Hook, prefix on the actions above: false when a joined copy leaves this area change to the host.</summary>
        public bool ScripttravelAllow(Kingmaker.ElementsSystem.GameAction act)
        {
            string to;
            bool other = ScripttravelDestination(act, out to);
            bool joined = ScripttravelJoined(), on = FeatureSwitches.On(FeatureSwitches.ScriptTravel);
            string line = ScriptTravel.Line(act != null ? act.GetType().Name : "", to, joined, on, other);
            if (line == null) return true;
            bool left = ScriptTravel.LeftToHost(joined, on, other);
            if (left) { _scriptTravelLeft++; FeedbackShow("Co-op: " + ScriptTravel.Screen(to)); }
            else _scriptTravelOwn++;
            _scriptTravelLast = line;
            Log("Co-op: " + line);
            return !left;
        }

        /// <summary>For ActionLeftToHost: true when ScripttravelAllow would skip this action here (no side effects).</summary>
        bool ScripttravelLeftToHost(Kingmaker.ElementsSystem.GameAction act)
        {
            if (!ScripttravelHooked) return false;
            string to;
            bool other = ScripttravelDestination(act, out to);
            return ScriptTravel.LeftToHost(ScripttravelJoined(), FeatureSwitches.On(FeatureSwitches.ScriptTravel), other);
        }

        /// <summary>Bot: "script-teleport <enter point>" and "script-travel-stats".</summary>
        string ScripttravelBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "script-teleport" && w[0] != "script-travel-stats")) return null;
            string stats = "left to the host " + _scriptTravelLeft + ", own area changes " + _scriptTravelOwn + ", last: '" + _scriptTravelLast + "'";
            if (w[0] == "script-travel-stats") return "ok: " + stats;
            if (!InGame) return "fail: not in a game";
            if (w.Length < 2) return "fail: script-teleport needs the name of an area enter point";
            if (!ScripttravelHooked) return "fail: the story-travel hooks are not installed";
            var blueprints = new List<BlueprintAreaEnterPoint>();
            var points = new List<KeyValuePair<string, string>>();   // no lambda over the blueprint type (coretypes, #93)
            foreach (BlueprintAreaEnterPoint point in Kingmaker.Blueprints.ResourcesLibrary.GetBlueprints<BlueprintAreaEnterPoint>())
            {
                if (point == null || point.Area == null) continue;
                blueprints.Add(point);
                points.Add(new KeyValuePair<string, string>(point.name, point.Area.name));
            }
            bool ambiguous; string why;
            int pick = Fieldtrip.Pick(points, w[1], true, out ambiguous, out why);
            if (pick < 0) return "fail: " + why;
            var action = UnityEngine.ScriptableObject.CreateInstance<Kingmaker.Designers.EventConditionActionSystem.Actions.TeleportParty>();
            action.exitPositon = blueprints[pick];
            action.AutoSaveMode = Kingmaker.EntitySystem.Persistence.AutoSaveMode.None;
            // Seen in the game 2026-12-02: without an action list here TeleportParty's loading step threw
            // (NullReferenceException in RunActions, then LoadGameException) and the host never left the loading screen.
            action.AfterTeleport = new Kingmaker.ElementsSystem.ActionList { Actions = new Kingmaker.ElementsSystem.GameAction[0] };
            int left = _scriptTravelLeft, own = _scriptTravelOwn;
            string from = AreaId;
            action.RunAction();   // the prefix decides, as for a conversation's or a cutscene's TeleportParty
            string what = _scriptTravelLeft > left ? "left to the host (this copy stays in " + from + ")" : _scriptTravelOwn > own ? "this copy changes area by itself" : "a teleport inside " + from;
            return "ok: TeleportParty to " + blueprints[pick].name + " (" + blueprints[pick].Area.name + "): " + what + "; " + stats;
        }
#else
        string ScripttravelBotAction(string[] w, Session session) { return null; }
#endif
    }
}
