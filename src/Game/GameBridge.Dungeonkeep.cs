using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Blueprints.Area;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Items;
using Kingmaker.View.MapObjects;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "dungeonkeep" part (COVERAGE row R9, Beneath the Stolen Lands). The rule and the
    // fingerprint are game-free in src/Dungeonkeep.cs; research in docs/research/dungeon-random.md.
    //
    // No hook of its own. FollowHost (GameBridge.Travelsave.cs) asks DungeonkeepRefuses before it loads the host's
    // area by this copy's own area change: into a dungeon stage this copy has not made, that load would run
    // DungeonStageInitializer.Initialize here with this copy's random numbers, so with the switch on it does not follow
    // and waits for the host's save (the session already says "you stay here until the host's save comes").
    //
    // Game members used (2.1.7b, read with Cecil; nothing here has run in the game):
    //   Player.DungeonState (public field, [Json]); PlayerDungeonState.Stage, StageArea (public get), Seed (public get:
    //   makes m_Seed from Guid.NewGuid().GetHashCode() when it is 0, so it is read only when StageArea is the loaded
    //   area, where Initialize has read it already); BlueprintDungeonArea (public, : BlueprintArea);
    //   Kingmaker.Dungeon.Actions.ActionGoDeeperIntoDungeon (public, no fields; RunAction: experience, the current
    //   area's saved state dropped, NextStage (Stage+1, StageArea null), LoadAreaForce(GetCurrentStageEnterPoint())).
    //   Its RunAction returns at once (UberDebug.LogError) when CurrentlyLoadedArea is no BlueprintDungeonArea, as in the
    //   hub (IL, read 2026-12-15). ActionEnterToDungeon (FirstStage, 1 on the hub's exit EnterTheGungeon in the areas dump):
    //   Stage = FirstStage when lower, then IGroupChangerHandler.HandleCall whose confirm runs
    //   Game.LoadArea(GetCurrentStageEnterPoint(), AutoSaveMode.AfterEntry (2)). PlayerDungeonState.Stage has a public
    //   setter, GetCurrentStageEnterPoint() is public (IL). The hub entry below has not run in the game.
    //   Game.State.Units / MapObjects, EntityDataBase.UniqueId / IsInGame, UnitEntityData.Blueprint / IsPlayerFaction,
    //   MapObjectEntityData.View, StaticEntityData.PerceptionCheckDC (int?), TrapObjectView.Data
    //   (TrapObjectData: Blueprint, DisableDC), LootComponent.Loot (ItemsCollection of ItemEntity: Blueprint, Count).
    //   Not usable: UnitPartEndlessDungeon (internal), so every non-party unit of the stage is listed.
    //
    // Bot: "dungeon-fingerprint" (read-only; any copy): stage, area, seed and a hash of the stage's units, map objects,
    // traps (with their DCs) and loot; "skip:" outside a dungeon stage. "dungeon-deeper" (any copy): runs the game's own
    // go-deeper action here, as a conversation would on every copy; on a joined copy the scripttravel prefix leaves it to
    // the host. Changes the story (a stage deeper, experience): for a test copy's dungeon save only.
    public partial class GameBridge : Dungeonkeep.IDungeonStageGame
    {
        /// <summary>The host's stage from the travel note (set by the session before FollowHost), -1 when none came.</summary>
        public int HostDungeonStage { get; set; } = -1;

#if !COOP_STUBS
        int _dungeonFollowsRefused, _dungeonOwnStages;

        /// <summary>FollowHost asks: true when this copy must not load <paramref name="enter"/> by itself (a dungeon stage it
        /// has not made, switch on); <paramref name="why"/> is then the reason the session shows.</summary>
        bool DungeonkeepRefuses(BlueprintAreaEnterPoint enter, out string why)
        {
            why = null;
            var stage = enter != null ? enter.Area as Kingmaker.Dungeon.Blueprints.BlueprintDungeonArea : null;
            if (stage == null) return false;
            Game game = Game.Instance;
            var state = game != null && game.Player != null ? game.Player.DungeonState : null;
            // Review 2026-12-08: the DLC uses one area for several stages, so the stage number must be the host's too.
            bool made = state != null && Dungeonkeep.MadeHere(state.StageArea == stage, state.Stage, HostDungeonStage);
            Dungeonkeep.Decision d = Dungeonkeep.Follow(true, made, FeatureSwitches.On(FeatureSwitches.DungeonKeep));
            string line = Dungeonkeep.Line(d, stage.name);
            if (line != null) Log("Co-op: " + line);
            if (d == Dungeonkeep.Decision.FollowOwnStage) _dungeonOwnStages++;
            if (d != Dungeonkeep.Decision.Refuse) return false;
            _dungeonFollowsRefused++;
            why = "it is a dungeon stage this copy has not made; the host's save brings the host's";
            return true;
        }

        /// <summary>This copy's stage while it is in a dungeon stage area, else -1 (sent by the host with the travel note).</summary>
        public int DungeonStage
        {
            get
            {
                Game game = Game.Instance;
                if (game == null || game.Player == null || game.Player.DungeonState == null) return -1;
                return game.CurrentlyLoadedArea is Kingmaker.Dungeon.Blueprints.BlueprintDungeonArea ? game.Player.DungeonState.Stage : -1;
            }
        }

        string DungeonkeepBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "dungeon-fingerprint" && w[0] != "dungeon-deeper")) return null;
            Game game = Game.Instance;
            if (!InGame || game == null || game.Player == null) return "fail: not in a game";
            if (LoadingProcess.Instance != null && LoadingProcess.Instance.IsLoadingInProcess) return "fail: still loading";
            var area = game.CurrentlyLoadedArea as Kingmaker.Dungeon.Blueprints.BlueprintDungeonArea;
            string stats = "follows refused " + _dungeonFollowsRefused + ", own stages followed into " + _dungeonOwnStages;
            // build-dungeon-stage: "dungeon-deeper" also runs in the dungeon's hub (DungeonStartHub, DungeonStartHub_Roguelike),
            // whose "Deeper" exit runs the same action, so a fixture can be taken into its first stage.
            bool inHub = area == null && game.CurrentlyLoadedArea != null && game.CurrentlyLoadedArea.name.StartsWith("DungeonStartHub", StringComparison.Ordinal);
            if (area == null && !(inHub && w[0] == "dungeon-deeper")) return Dungeonkeep.NotInStage(false, inHub, game.CurrentlyLoadedArea != null ? game.CurrentlyLoadedArea.name : null);
            var state = game.Player.DungeonState;
            if (state == null) return "fail: no dungeon state";
            if (w[0] == "dungeon-deeper")
            {
                if (session != null && session.Mode == SessionMode.Client && !ScripttravelHooked) return "fail: the story-travel hooks are not installed (this copy would make the next stage itself)";
                string here = game.CurrentlyLoadedArea.name;
                if (inHub)
                {
                    // PC fixture job 2026-12-15: ActionGoDeeperIntoDungeon does nothing outside a BlueprintDungeonArea (the
                    // hub is none); the hub's exit runs ActionEnterToDungeon, done here without its party window.
                    bool joined = session != null && session.Mode == SessionMode.Client;
                    int stageWas = state.Stage;
                    if (!joined) state.Stage = Dungeonkeep.HubEnterStage(stageWas);
                    BlueprintAreaEnterPoint enter = joined ? null : state.GetCurrentStageEnterPoint();
                    string refused = Dungeonkeep.HubEnterRefusal(joined, enter != null, here);
                    if (refused != null) { if (!joined) state.Stage = stageWas; return refused; }
                    game.LoadArea(enter, AutoSaveMode.AfterEntry);
                    return "ok: enter the dungeon from " + here + ": stage " + stageWas + " -> " + state.Stage + ", loading " + enter.name + " (as the hub's exit, ActionEnterToDungeon, without its party window)";
                }
                int left = _scriptTravelLeft, stageBefore = state.Stage;
                var action = UnityEngine.ScriptableObject.CreateInstance<Kingmaker.Dungeon.Actions.ActionGoDeeperIntoDungeon>();
                action.RunAction();   // the scripttravel prefix decides on a joined copy, as for a conversation's
                return Dungeonkeep.DeeperAnswer(here, _scriptTravelLeft > left, stageBefore, state.Stage);
            }
            bool made = state.StageArea == area;
            int? seed = made ? (int?)state.Seed : null;   // Seed makes a new one when none was made: read it only for a made stage
            var party = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
            var units = new List<string>();
            foreach (UnitEntityData u in game.State.Units)
            {
                if (u == null || !u.IsInGame || u.IsPlayerFaction || party.Contains(u)) continue;
                units.Add(Dungeonkeep.UnitLine(u.UniqueId, u.Blueprint != null ? u.Blueprint.name : ""));
            }
            var objects = new List<string>(); var traps = new List<string>(); var loot = new List<string>();
            foreach (MapObjectEntityData d in game.State.MapObjects)
            {
                if (d == null || string.IsNullOrEmpty(d.UniqueId)) continue;
                objects.Add(Dungeonkeep.ObjectLine(d.UniqueId, d.IsInGame));
                MapObjectView view = d.View;
                if (view == null) continue;
                var trap = view as TrapObjectView;
                if (trap != null && trap.Data != null)
                    traps.Add(Dungeonkeep.TrapLine(d.UniqueId, trap.Data.Blueprint != null ? trap.Data.Blueprint.name : "", trap.Data.DisableDC, d.PerceptionCheckDC));
                if (view.Interactions == null) continue;
                foreach (InteractionComponent ic in view.Interactions)
                {
                    var lc = ic as LootComponent;
                    ItemsCollection c = null;
                    try { c = lc != null ? lc.Loot : null; } catch (Exception) { }
                    if (c == null || c == game.Player.SharedStash || c == game.Player.Inventory) continue;
                    var items = new List<KeyValuePair<string, int>>();
                    foreach (ItemEntity item in c)
                        if (item != null && item.Blueprint != null) items.Add(new KeyValuePair<string, int>(item.Blueprint.name, item.Count));
                    loot.Add(Dungeonkeep.LootLine(d.UniqueId, items));
                }
            }
            return "ok: " + Dungeonkeep.Fingerprint(state.Stage, area.name, seed, units, objects, traps, loot) + " made-here " + (made ? "yes" : "no") + "; " + stats;
        }
#else
        public int DungeonStage { get { return -1; } }
        string DungeonkeepBotAction(string[] w, Session session) { return null; }
#endif
    }
}
