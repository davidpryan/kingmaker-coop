using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
#if !COOP_STUBS
using Kingmaker.Blueprints.Classes;
using Kingmaker.Blueprints.Classes.Selection;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Stats;
using Kingmaker.UnitLogic.Class.LevelUp;
#endif
using Kingmaker.Blueprints.Items;
using Kingmaker.Blueprints.Root;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.Items;
using Kingmaker.Items.Slots;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.GameModes;
using Kingmaker.UnitLogic;
using Kingmaker.UnitLogic.Abilities;
using Kingmaker.UnitLogic.Buffs;
using Kingmaker.UnitLogic.Buffs.Blueprints;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using Kingmaker.Utility;
using Kingmaker.View.MapObjects;
using KingmakerCoop.Net;
using UnityEngine;
using UnityModManagerNet;
#if !COOP_STUBS
using Kingmaker.AreaLogic.Cutscenes;
using Kingmaker.Controllers.Rest;
using Kingmaker.UnitLogic.Abilities.Blueprints;
using CultureInfo = System.Globalization.CultureInfo;
using NumberStyles = System.Globalization.NumberStyles;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "repair" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
        #region repair
        // ---------------------------------------------------------------- story repair in place
        //
        // When a story.* key of the state check differs, the client's Session first asks the host for the detail
        // behind it (repair.ask / repair.data, handled in Session) and this code applies it in place. Anything not
        // listed in PatchableStoryKeys, and anything refused below, is left to loading the host's save as before.
        // Checked against Assembly-CSharp 2.1.7b (IL read with the dis tool; see the repair REPORT):
        // - quests: QuestObjective.Start/Complete/Fail run the objective's and the quest's components (Experience gives
        //   experience, ObjectiveStatusTrigger and QuestObjectiveCallback run action lists, GiveUnlockOnObjectiveTrigger
        //   sets flags) and Quest.OnObjectiveFinished opens next objectives. The host has already run all of that and
        //   its results reach clients by other ways (flags, inventory, experience), so here the state fields are written
        //   directly (Quest.m_State, QuestObjective.m_State / m_IsVisible / m_ObjectiveStartTime, Order), and the
        //   objective fact is activated or deactivated as Start / Complete / Fail / Reset do, so its trigger components
        //   listen exactly when the host's do. No action, no reward, no event (the journal updates when reopened).
        // - hours: Game.AdvanceGameTime(TimeSpan delta) adds to Player.GameTime and raises IGameTimeAdvancedHandler,
        //   which only the battle log implements. Forward only, at most RepairMaxHours, not on the world map, not in a
        //   fight, and not across a kingdom day (KingdomTimelineManager would run the kingdom's day here).
        // - chapter: Player.Chapter is a plain field; the game's own SwitchChapter action writes Max(current, new). Same here.
        // - flags: the existing ApplyFlags with the host's set.
        // Opt-in, one switch each (src/Storyfix.cs has the rules, the detail's encoding and the counters):
        // - party (repairparty): the host's Player.PartyCharacters put here with Player.ReInitPartyCharacters, the call
        //   the party screen's confirm makes (GroupManager.SetGroup) and #425's partyundo / #430's partyask already
        //   make on a joined copy (party-change 30/30 in the game on 0.8.9). IL: RemoveCompanionInternal for each one
        //   not wanted (PartyCharacters -> RemoteCompanions), AddCompanion for each wanted (RemoteCompanions ->
        //   PartyCharacters, InvalidateCharacterLists, an event). No story action. Only when this copy has every unit.
        // - roster (repairroster): a companion the host has (Player.AllCharacters) and this copy has on its lost list
        //   (ExCompanions) under the same id and blueprint is recruited with the game's own Recruit action, with empty
        //   OnRecruit / OnRecruitImmediate lists and AddToParty false (the party repair places it). IL:
        //   Recruit.SwitchToCompanion -> GameHelper.RecruitNPC -> EntityCreationController.RecruitNPC takes the single
        //   ExCompanions unit of that blueprint (SingleOrDefault), keeps its id, sets IsInGame, moves it to
        //   PartyCharacters; then RestController.ApplyRest and, with AddToParty false, Player.RemoveCompanion (reserve).
        //   Only when RecruitNPC finds no such unit does it make a new one (ChangeUnitBlueprint, Guid.NewGuid): a new
        //   id never matches the host's, so that case is refused before anything runs. A companion that left on the
        //   host (Unrecruit, death, a story removal) is refused too: those run story actions.
        // - levels (repairlevels): a level-up this copy missed is replayed from the host's own plan (LevelPlanData,
        //   kept by the host for the level-ups of this session, Storyfix.PlanBook) with ApplyLevelPlan, the replay the
        //   levelup.done relay already uses (as LevelUpController.Commit does). Never lowers a level; refused when a
        //   plan is missing (a level-up before this session, or the game's AutoCommit), when a level-up made here
        //   still waits for the host, or when the level-up window is open for that character.

        const int RepairMaxQuestChanges = 12;   // more than this many quest or objective states apart: load the save instead
        const double RepairMaxHours = 3;

#if !COOP_STUBS
        static readonly string[] RepairPatchable = { "story.chapter", "story.flags", "story.hours", "story.kingdom", "story.quests" };
        const System.Reflection.BindingFlags RepairFieldFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        static readonly System.Reflection.FieldInfo QuestStateField = typeof(Kingmaker.AreaLogic.QuestSystem.Quest).GetField("m_State", RepairFieldFlags);
        static readonly System.Reflection.FieldInfo QuestNextOrderField = typeof(Kingmaker.AreaLogic.QuestSystem.Quest).GetField("m_NextObjectiveOrder", RepairFieldFlags);
        static readonly System.Reflection.FieldInfo ObjectiveStateField = typeof(Kingmaker.AreaLogic.QuestSystem.QuestObjective).GetField("m_State", RepairFieldFlags);
        static readonly System.Reflection.FieldInfo ObjectiveVisibleField = typeof(Kingmaker.AreaLogic.QuestSystem.QuestObjective).GetField("m_IsVisible", RepairFieldFlags);
        static readonly System.Reflection.FieldInfo ObjectiveStartField = typeof(Kingmaker.AreaLogic.QuestSystem.QuestObjective).GetField("m_ObjectiveStartTime", RepairFieldFlags);
#else
        static readonly string[] RepairPatchable = new string[0];
#endif

        /// <summary>
        /// On the lost list (Player.ExCompanions), or a pet whose master is: Player.AllCharacters keeps such a unit, while
        /// ControllableCharacters (story.party, story.levels) leaves it out (2.1.7b IL, Player.AddCharacterToLists).
        /// </summary>
        static bool OnLostList(Player player, UnitEntityData u)
        {
            if (u == null) return false;
            UnitEntityData who = u.Descriptor.IsPet && u.Descriptor.Master.Value != null ? u.Descriptor.Master.Value : u;
            foreach (var r in player.ExCompanions) if (r.Value == who) return true;
            return false;
        }

        public ICollection<string> PatchableStoryKeys
        {
            get
            {
                var keys = (FeatureSwitches.On(FeatureSwitches.Kingdom) ? RepairPatchable : RepairPatchable.Where(k => k != "story.kingdom")).ToList();   // switches
#if !COOP_STUBS
                keys.AddRange(Storyfix.KeysOn());   // repairparty, repairlevels, repairroster
                if (FeatureSwitches.On(FeatureSwitches.MapCatch)) keys.Add(Mapkey.Key);   // the world map's places (GameBridge.Mapcatch.cs)
                if (FeatureSwitches.On(FeatureSwitches.RestDrift)) keys.AddRange(Restdrift.StoryKeys);   // encounter timers, camp, companion stories (GameBridge.Restdrift.cs)
#endif
                return keys;
            }
        }

        /// <summary>Host: the level plans applied in this session (its own level-ups and the ones it took), for story.levels.</summary>
        readonly Storyfix.PlanBook _planBook = new Storyfix.PlanBook();

        public Dictionary<string, string> GetStoryDetail(ICollection<string> keys)
        {
            var d = new Dictionary<string, string>();
#if !COOP_STUBS
            Game game = Game.Instance;
            Player player = game.Player;
            var invariant = CultureInfo.InvariantCulture;
            if (keys.Contains("story.chapter")) d["chapter"] = player.Chapter.ToString(invariant);
            if (keys.Contains("story.hours"))
            {
                d["ticks"] = player.GameTime.Ticks.ToString(invariant);
                d["mode"] = game.CurrentMode.ToString();
                d["combat"] = player.IsInCombat ? "1" : "0";
            }
            if (keys.Contains("story.flags"))
            {
                foreach (var kv in GetFlags()) d["f:" + kv.Key] = kv.Value;
                d["flags"] = "1";   // present even when the host has no flag set at all
            }
            if (keys.Contains("story.kingdom")) KingdomDetail(d);   // GameBridge.Kingdom.cs
            if (keys.Contains(Mapkey.Key)) MapcatchDetail(d);   // GameBridge.Mapcatch.cs
            RestdriftDetail(keys, d);   // GameBridge.Restdrift.cs
            if (keys.Contains(Storyfix.PartyKey)) Storyfix.PutParty(d, player.PartyCharacters.Select(r => r.UniqueId));
            if (keys.Contains(Storyfix.PartyKey) || keys.Contains(Storyfix.LevelsKey))
                Storyfix.PutControllable(d, RealControllable(player).Where(u => u != null).Select(u => u.UniqueId));   // what story.party is made of (#483)
            if (keys.Contains(Storyfix.RosterKey)) Storyfix.PutRoster(d, RosterHere(player));
            if (keys.Contains(Storyfix.LevelsKey))
            {
                var units = RealControllable(player).Where(u => u != null).ToList();
                Storyfix.PutLevels(d, units.Select(u => new KeyValuePair<string, int>(u.UniqueId, u.Descriptor.Progression.CharacterLevel)));
                _planBook.PutPlans(d, units.Select(u => u.UniqueId));
            }
            if (keys.Contains("story.quests"))
            {
                d["quests"] = "1";
                foreach (var quest in player.QuestBook.Quests)   // State != None, as in the state check
                {
                    d["q:" + quest.Blueprint.AssetGuid] = ((int)quest.State).ToString(invariant);
                    foreach (var o in quest.Objectives)
                    {
                        object start = ObjectiveStartField != null ? ObjectiveStartField.GetValue(o) : null;
                        d["o:" + o.Blueprint.AssetGuid] = ((int)o.State).ToString(invariant) + "|" + (o.IsVisible ? "1" : "0") + "|" + o.Order.ToString(invariant)
                            + "|" + (start is TimeSpan ? ((TimeSpan)start).Ticks.ToString(invariant) : "");
                    }
                }
            }
#endif
            return d;
        }

        public ICollection<string> ApplyStoryDetail(ICollection<string> keys, Dictionary<string, string> v)
        {
            var refused = new List<string>();
#if !COOP_STUBS
            if (Session == null || !Session.HostDecidesOutcomes || !InGame) { refused.AddRange(keys); return refused; }
            foreach (string key in Storyfix.ApplyOrder(keys))   // the roster before the party, the party before levels
            {
                string why;
                try
                {
                    switch (key)
                    {
                        case "story.chapter": why = RepairChapter(v); break;
                        case "story.hours": why = RepairHours(v); break;
                        case "story.flags": why = RepairFlags(v); break;
                        case "story.quests": why = RepairQuests(v); break;
                        case "story.kingdom": why = FeatureSwitches.On(FeatureSwitches.Kingdom) ? RepairKingdom(v) : "kingdom repair switched off"; break;   // GameBridge.Kingdom.cs
                        case Mapkey.Key: why = RepairMap(v); break;   // GameBridge.Mapcatch.cs
                        case Restdrift.EncountersKey: case Restdrift.CampKey: case Restdrift.StoriesKey: why = RepairRestdrift(key, v); break;   // GameBridge.Restdrift.cs
                        case Storyfix.PartyKey: why = FeatureSwitches.On(FeatureSwitches.RepairParty) ? RepairParty(v) : "party repair switched off"; break;
                        case Storyfix.RosterKey: why = FeatureSwitches.On(FeatureSwitches.RepairRoster) ? RepairRoster(v) : "roster repair switched off"; break;
                        case Storyfix.LevelsKey: why = FeatureSwitches.On(FeatureSwitches.RepairLevels) ? RepairLevels(v) : "levels repair switched off"; break;
                        default: why = "not correctable in place"; break;
                    }
                }
                catch (Exception ex) { why = "failed: " + ex.Message; }
                if (why != null) { refused.Add(key); Log("Co-op: " + key + " not corrected in place: " + why); }
            }
#else
            refused.AddRange(keys);
#endif
            return refused;
        }

#if !COOP_STUBS
        /// <summary>Null when done (or nothing to do), else why not.</summary>
        string RepairChapter(Dictionary<string, string> v)
        {
            int host;
            if (!int.TryParse(Value(v, "chapter"), NumberStyles.Integer, CultureInfo.InvariantCulture, out host)) return "no chapter in the host's detail";
            Player player = Game.Instance.Player;
            if (host == player.Chapter) return null;
            if (host < player.Chapter) return "this copy is in a later chapter (" + player.Chapter + ") than the host (" + host + ")";
            Log("Co-op: chapter set to the host's: " + player.Chapter + " -> " + host);
            player.Chapter = host;   // as SwitchChapter.RunAction does
            return null;
        }

        string RepairHours(Dictionary<string, string> v)
        {
            long hostTicks;
            if (!long.TryParse(Value(v, "ticks"), NumberStyles.Integer, CultureInfo.InvariantCulture, out hostTicks)) return "no time in the host's detail";
            Game game = Game.Instance;
            TimeSpan here = game.Player.GameTime;
            TimeSpan delta = TimeSpan.FromTicks(hostTicks - here.Ticks);
            if (Math.Abs(delta.TotalHours) <= 1.0) return null;   // the state check counts this as the same time
            if (Value(v, "mode") != GameModeType.Default.ToString() || game.CurrentMode != GameModeType.Default)
                return "not in ordinary play on both copies (host " + Value(v, "mode") + ", here " + game.CurrentMode + "); the world map needs the host's save";
            if (Value(v, "combat") == "1" || game.Player.IsInCombat) return "a fight is going on";
            if (delta < TimeSpan.Zero) return "this copy's clock is ahead of the host's by " + (-delta.TotalHours).ToString("0.0", CultureInfo.InvariantCulture) + " h";
            if (delta.TotalHours > RepairMaxHours) return "the host's clock is " + delta.TotalHours.ToString("0.0", CultureInfo.InvariantCulture) + " h ahead (more than " + RepairMaxHours + " h)";
            var kingdom = Kingmaker.Kingdom.KingdomState.Instance;
            if (Kingmaker.Kingdom.KingdomState.Founded && kingdom != null && (int)TimeSpan.FromTicks(hostTicks).TotalDays - kingdom.StartDay > kingdom.CurrentDay)
                return "the host's time is past a kingdom day this copy has not had (the kingdom's day only runs from the host's save)";
            game.AdvanceGameTime(delta);
            Log("Co-op: game time moved forward " + delta.TotalHours.ToString("0.00", CultureInfo.InvariantCulture) + " h to the host's");
            return null;
        }

        string RepairFlags(Dictionary<string, string> v)
        {
            if (Value(v, "flags") != "1") return "no flags in the host's detail";
            var flags = new Dictionary<string, string>();
            foreach (var kv in v) if (kv.Key.StartsWith("f:", StringComparison.Ordinal)) flags[kv.Key.Substring(2)] = kv.Value;
            int changed = ApplyFlags(flags);
            Log("Co-op: story flags corrected from the host's detail (" + changed + " changed)");
            return null;
        }

        /// <summary>Why the party, roster or levels may not be changed here now, or null.</summary>
        string StoryfixBusy(bool mapToo)
        {
            Game game = Game.Instance;
            if (game.Player.IsInCombat) return "a fight is going on";
            GameModeType mode = game.CurrentMode;
            if (mode != GameModeType.Default && mode != GameModeType.Pause && !(mapToo && mode == GameModeType.GlobalMap)) return "this copy is busy (" + mode + ")";
            if (GroupScreenOpen) return "the party screen is open here";
            if (_requests.IsPending("party")) return "a party pick made here still waits for the host";
            return null;
        }

        static List<Storyfix.RosterEntry> RosterHere(Player player)
        {
            return RealAll(player).Where(u => u != null && u.Blueprint != null).Select(u => new Storyfix.RosterEntry
            {
                Id = u.UniqueId, Blueprint = u.Blueprint.AssetGuid, InParty = player.PartyCharacters.Any(r => r.UniqueId == u.UniqueId),
                Lost = OnLostList(player, u), Pet = u.Descriptor.IsPet
            }).ToList();
        }

        static string NameOf(string id) { UnitEntityData u = RosterUnit(id); return u == null ? null : u.CharacterName; }

        /// <summary>#483: what is still different in play (ControllableCharacters) after a repair, or null (also when an older
        /// host sent no list).</summary>
        static string InPlayLeft(Dictionary<string, string> v)
        {
            List<string> host = Storyfix.ReadControllable(v);
            if (host == null) return null;
            return Storyfix.InPlayLeft(host, RealControllable(Game.Instance.Player).Where(u => u != null).Select(u => u.UniqueId).ToList(), NameOf);
        }

        string RepairParty(Dictionary<string, string> v)
        {
            string why;
            if (Storyfix.ReadParty(v, out why) == null) return why;
            if ((why = StoryfixBusy(true)) != null) return why;
            Player player = Game.Instance.Player;
            Partyask.Plan plan = Partyask.TargetPlan(Value(v, "party"), player.PartyCharacters.Select(r => r.UniqueId), id => RosterUnit(id) != null, "the state check");
            if (plan.Step == Partyask.Step.LeaveToCheck) return plan.Why;
            if (plan.Step == Partyask.Step.Restore)
            {
                // #483: a unit on the lost list or detached would go into PartyCharacters and stay out of play.
                why = Storyfix.PartyBlocked(plan.Ids, id => OnLostList(player, RosterUnit(id)), id => { UnitEntityData u = RosterUnit(id); return u != null && u.IsDetached; }, NameOf);
                if (why != null) return why;
                var wanted = new List<Kingmaker.EntitySystem.Entities.UnitReference>();
                foreach (string id in plan.Ids) wanted.Add(RosterUnit(id));
                ApplyingRemote = true;
                try { player.ReInitPartyCharacters(wanted); }
                finally { ApplyingRemote = false; }
                if (!player.PartyCharacters.Select(r => r.UniqueId).SequenceEqual(plan.Ids)) return "the game did not take the host's party";
            }
            // #483: a member put in the party from the reserve may be out of the game (Player.RemoveCompanion(unit, false)
            // set IsInGame false), and ReInitPartyCharacters (AddCompanion) does not bring it back. The party screen's
            // own finish does (ShowPartySelection.RunAction's callback, 2.1.7b IL): IsInGame true, placed beside the main
            // character, the player's faction, the main character's group. The same here.
            why = BringPartyIntoPlay(player);
            if (why != null) return why;
            why = InPlayLeft(v);
            if (why != null) return "after the change, still not as on the host: " + why;
            if (plan.Step == Partyask.Step.Restore) Log("Co-op: party corrected in place to the host's: " + string.Join(", ", player.Party.Select(u => u.CharacterName).ToArray()));
            return null;
        }

        /// <summary>Party members out of the game are brought in as the party screen's finish does; null, or why not.</summary>
        string BringPartyIntoPlay(Player player)
        {
            var outOfGame = player.PartyCharacters.Select(r => r.Value).Where(u => u != null && !u.IsInGame).ToList();
            if (outOfGame.Count == 0) return null;
            if (Game.Instance.CurrentMode == GameModeType.GlobalMap) return string.Join(", ", outOfGame.Select(u => u.CharacterName).ToArray()) + " out of the game here, on the world map";
            UnitEntityData main = player.MainCharacter.Value;
            if (main == null) return "no main character here";
            var names = new List<string>();
            ApplyingRemote = true;
            try
            {
                foreach (UnitEntityData u in outOfGame)
                {
                    u.IsInGame = true;
                    Vector3 at = main.Position;
                    if (AstarPath.active)
                    {
                        Kingmaker.View.FreePlaceSelector.PlaceSpawnPlaces(2, u.View != null ? u.View.Corpulence : 0.5f, at);
                        at = Kingmaker.View.FreePlaceSelector.GetRelaxedPosition(1, true);
                    }
                    u.Position = at;
                    if (!u.Faction.IsDirectlyControllable) u.Descriptor.SwitchFactions(BlueprintRoot.Instance.PlayerFaction, false);
                    if (u.GroupId != main.GroupId) u.GroupId = main.GroupId;
                    names.Add(u.CharacterName);
                }
            }
            finally { ApplyingRemote = false; }
            Log("Co-op: brought into play beside the main character, as the party screen does: " + string.Join(", ", names.ToArray()));
            return null;
        }

        string RepairRoster(Dictionary<string, string> v)
        {
            string why;
            List<Storyfix.RosterEntry> host = Storyfix.ReadRoster(v, out why);
            if (host == null) return why;
            if ((why = StoryfixBusy(false)) != null) return why;
            Player player = Game.Instance.Player;
            var lost = player.ExCompanions.Select(r => r.Value).Where(u => u != null && u.Blueprint != null).ToList();
            Storyfix.RosterPlan plan = Storyfix.PlanRoster(host, RosterHere(player), bp => lost.Count(x => x.Blueprint.AssetGuid == bp));
            if (plan.Why != null) return plan.Why;
            if (plan.Mark.Count > 0)
            {
                // src/Lostmark.cs: in the host's party and on its lost list; the host's save cannot carry that (Player.PostLoad
                // takes party members off ExCompanions, 2.1.7b IL), so the mark is put back here as the host has it.
                var marked = new List<string>();
                foreach (string id in plan.Mark)
                {
                    UnitEntityData u = RosterUnit(id);
                    if (u == null) return "the host's lost party member " + id + " is not here";
                    if (!OnLostList(player, u)) player.ExCompanions.Add(u);
                    marked.Add(u.CharacterName);
                }
                player.InvalidateCharacterLists();
                Log(Lostmark.Line(marked));
            }
            var names = new List<string>();
            foreach (Storyfix.RosterEntry e in plan.Recruit)
            {
                var bp = ResourcesLibrary.TryGetBlueprint<BlueprintUnit>(e.Blueprint);
                if (bp == null) return "unknown companion blueprint " + e.Blueprint;
                var recruit = ScriptableObject.CreateInstance<Kingmaker.Designers.EventConditionActionSystem.Actions.Recruit>();
                recruit.Recruited = new[] { new Kingmaker.Designers.EventConditionActionSystem.Actions.Recruit.RecruitData { CompanionBlueprint = bp } };
                recruit.AddToParty = false;            // the party repair puts the host's party here
                recruit.MatchPlayerXpExactly = false;  // experience is the host's figure (partyxp) or comes with its save
                recruit.OnRecruit = new Kingmaker.ElementsSystem.ActionList { Actions = new Kingmaker.ElementsSystem.GameAction[0] };            // the host ran the story's
                recruit.OnRecruitImmediate = new Kingmaker.ElementsSystem.ActionList { Actions = new Kingmaker.ElementsSystem.GameAction[0] };   // actions already
                ApplyingRemote = true;
                try { recruit.RunAction(); }
                finally { ApplyingRemote = false; }
                UnitEntityData now = recruit.Recruited[0].RecruitedCompanion;
                if (now == null || now.UniqueId != e.Id || OnLostList(player, now) || !player.AllCharacters.Any(u => u != null && u.UniqueId == e.Id))
                    return "the game's Recruit action did not bring the host's companion " + e.Id + (now != null ? " (it brought " + now.UniqueId + ")" : "");
                names.Add(now.CharacterName);
            }
            // #483: the roster as story.roster sees it must now be the host's (lost ones marked).
            var after = RosterHere(player);
            string left = Storyfix.InPlayLeft(host.Select(x => Storyfix.RosterToken(x.Id, x.Lost)).ToList(), after.Select(x => Storyfix.RosterToken(x.Id, x.Lost)).ToList(), null);
            if (left != null) return "after the change, the roster is still not the host's: " + left;
            if (names.Count > 0) Log("Co-op: recruits corrected in place to the host's roster (the game's Recruit action, no story actions): " + string.Join(", ", names.ToArray()));
            return null;
        }

        string RepairLevels(Dictionary<string, string> v)
        {
            string why;
            Dictionary<string, int> host = Storyfix.ReadLevels(v, out why);
            if (host == null) return why;
            if ((why = StoryfixBusy(false)) != null) return why;
            Player player = Game.Instance.Player;
            Func<Dictionary<string, int>> inPlay = () => RealControllable(player).Where(u => u != null).GroupBy(u => u.UniqueId).ToDictionary(g => g.Key, g => g.First().Descriptor.Progression.CharacterLevel);
            Dictionary<string, int> levelsHere = inPlay();
            var petsHere = new HashSet<string>(player.ControllableCharacters.Where(u => u != null && u.Descriptor.IsPet).Select(u => u.UniqueId));
            Storyfix.LevelsPlan plan = Storyfix.PlanLevels(host,
                id => { int l; return levelsHere.TryGetValue(id, out l) ? l : -1; },   // #483: the characters story.levels sums
                (id, level) => { bool drop; return Storyfix.ReadPlan(v, id, level, out drop) != null; },
                LevelUpsAwaitingHost(),
                petsHere.Contains);   // a pet grows with its master's replay (TurnOff/TurnOn in ApplyLevelPlan, as the window's Commit)
            if (plan.Why != null) return plan.Why;
            foreach (Storyfix.LevelStep step in plan.Steps)
            {
                UnitEntityData unit = RosterUnit(step.Id);
                if (unit == null) return "character " + step.Id + " not found here";
                if (LevelUpWindowOpenFor(unit)) return "the level-up window is open for " + unit.CharacterName + " here";
                for (int level = step.From + 1; level <= step.To; level++)
                {
                    bool drop;
                    Kingmaker.UnitLogic.LevelPlanData levelPlan = DeserializePlan(Storyfix.ReadPlan(v, step.Id, level, out drop));
                    if (levelPlan == null || levelPlan.Level != level) return "the host's choices for " + unit.CharacterName + " level " + level + " could not be read here";
                    int skipped = ApplyLevelPlan(unit.Descriptor, levelPlan, drop);
                    if (unit.Descriptor.Progression.CharacterLevel != level) return "the game did not take level " + level + " of " + unit.CharacterName + " (" + skipped + " choice(s) refused)";
                    if (skipped > 0) return skipped + " of the host's choices for " + unit.CharacterName + " level " + level + " were refused here (the level took; the host's save brings the rest)";
                }
                Log("Co-op: " + unit.CharacterName + " levelled in place to the host's level " + step.To + " from the host's level-up choices");
            }
            // #483: story.levels must now be the host's: every character in play at the host's level, no other in play.
            string left = Storyfix.LevelsLeft(host, inPlay(), NameOf);
            if (left != null) return "after the replay, still not as on the host: " + left;
            return null;
        }

        struct ObjectiveWant { public Kingmaker.AreaLogic.QuestSystem.QuestObjective Objective; public int State; public bool Visible; public int Order; public long StartTicks; public bool HasStart; }

        string RepairQuests(Dictionary<string, string> v)
        {
            if (Value(v, "quests") != "1") return "no quests in the host's detail";
            if (QuestStateField == null || ObjectiveStateField == null || ObjectiveVisibleField == null || QuestNextOrderField == null)
                return "the game's quest fields were not found (game version?)";
            var invariant = CultureInfo.InvariantCulture;
            var book = Game.Instance.Player.QuestBook;
            var existing = new Dictionary<string, Kingmaker.AreaLogic.QuestSystem.Quest>();
            foreach (var q in book.PersistentQuests) if (q != null && q.Blueprint != null) existing[q.Blueprint.AssetGuid] = q;

            // Plan first; apply only if every host entry can be resolved here and the change is small.
            var questWant = new Dictionary<Kingmaker.Blueprints.Quests.BlueprintQuest, int>();
            var objectiveHost = new Dictionary<string, string>();
            foreach (var kv in v)
            {
                if (kv.Key.StartsWith("q:", StringComparison.Ordinal))
                {
                    var bp = ResourcesLibrary.TryGetBlueprint<Kingmaker.Blueprints.Quests.BlueprintQuest>(kv.Key.Substring(2));
                    int state;
                    if (bp == null || !int.TryParse(kv.Value, NumberStyles.Integer, invariant, out state) || state < 0 || state > 3) return "unknown quest " + kv.Key.Substring(2);
                    questWant[bp] = state;
                }
                else if (kv.Key.StartsWith("o:", StringComparison.Ordinal)) objectiveHost[kv.Key.Substring(2)] = kv.Value;
            }
            int changes = 0;
            var toCreate = new List<Kingmaker.Blueprints.Quests.BlueprintQuest>();
            foreach (var kv in questWant)
            {
                Kingmaker.AreaLogic.QuestSystem.Quest q;
                if (!existing.TryGetValue(kv.Key.AssetGuid, out q)) { toCreate.Add(kv.Key); changes++; }
                else if ((int)q.State != kv.Value) changes++;
            }
            var toClear = existing.Values.Where(q => q.State != Kingmaker.AreaLogic.QuestSystem.QuestState.None && !questWant.ContainsKey(q.Blueprint)).ToList();
            changes += toClear.Count;
            if (changes > RepairMaxQuestChanges) return changes + " quests apart (more than " + RepairMaxQuestChanges + ")";

            foreach (var bp in toCreate)
            {
                // As QuestBook.EnsureObjective does when a quest's first objective is given: new Quest(blueprint), into the book.
                var list = book.PersistentQuests;
                list.Add(new Kingmaker.AreaLogic.QuestSystem.Quest(bp));
                book.PersistentQuests = list;
            }
            if (toCreate.Count > 0) { existing.Clear(); foreach (var q in book.PersistentQuests) if (q != null && q.Blueprint != null) existing[q.Blueprint.AssetGuid] = q; }

            var objectives = new List<ObjectiveWant>();
            foreach (var kv in questWant)
            {
                var q = existing[kv.Key.AssetGuid];
                foreach (var o in q.Objectives)
                {
                    string text;
                    var want = new ObjectiveWant { Objective = o };
                    if (objectiveHost.TryGetValue(o.Blueprint.AssetGuid, out text))
                    {
                        string[] parts = text.Split('|');
                        if (parts.Length < 3 || !int.TryParse(parts[0], NumberStyles.Integer, invariant, out want.State) || want.State < 0 || want.State > 3
                            || !int.TryParse(parts[2], NumberStyles.Integer, invariant, out want.Order)) return "bad objective entry " + o.Blueprint.AssetGuid;
                        want.Visible = parts[1] == "1";
                        want.HasStart = parts.Length > 3 && long.TryParse(parts[3], NumberStyles.Integer, invariant, out want.StartTicks);
                    }
                    else { want.State = 0; want.Visible = !o.Blueprint.IsAddendum; want.Order = o.Order; }   // as QuestObjective.Reset leaves it
                    if ((int)o.State != want.State || o.IsVisible != want.Visible) objectives.Add(want);
                }
            }
            foreach (var q in toClear)
                foreach (var o in q.Objectives)
                    if (o.State != Kingmaker.AreaLogic.QuestSystem.QuestObjectiveState.None) objectives.Add(new ObjectiveWant { Objective = o, State = 0, Visible = !o.Blueprint.IsAddendum, Order = o.Order });
            changes += objectives.Count(new Func<ObjectiveWant, bool>(CtObjectiveChanged));
            if (changes > RepairMaxQuestChanges) return changes + " quest and objective states apart (more than " + RepairMaxQuestChanges + ")";

            var names = new List<string>();
            foreach (var w in objectives)
            {
                var o = w.Objective;
                var to = (Kingmaker.AreaLogic.QuestSystem.QuestObjectiveState)w.State;
                if (o.State != to) names.Add(o.Blueprint.name + " " + o.State + "->" + to);
                ObjectiveStateField.SetValue(o, to);
                ObjectiveVisibleField.SetValue(o, w.Visible);
                o.Order = w.Order;
                if (w.HasStart && ObjectiveStartField != null) ObjectiveStartField.SetValue(o, TimeSpan.FromTicks(w.StartTicks));
                if (to != Kingmaker.AreaLogic.QuestSystem.QuestObjectiveState.None) o.NeedToAttention = true;
                // Start activates the objective's fact, Complete/Fail/Reset deactivate it; Activate/Deactivate log an error when already so.
                bool active = to == Kingmaker.AreaLogic.QuestSystem.QuestObjectiveState.Started;
                if (active && !o.Active) o.Activate();
                else if (!active && o.Active) o.Deactivate();
            }
            foreach (var kv in questWant)
            {
                var q = existing[kv.Key.AssetGuid];
                var to = (Kingmaker.AreaLogic.QuestSystem.QuestState)kv.Value;
                if (q.State != to) { names.Add(q.Blueprint.name + " " + q.State + "->" + to); QuestStateField.SetValue(q, to); }
                int next = q.Objectives.Select(new Func<Kingmaker.AreaLogic.QuestSystem.QuestObjective, int>(CtObjectiveOrder)).DefaultIfEmpty(0).Max() + 1;
                if (next > (int)QuestNextOrderField.GetValue(q)) QuestNextOrderField.SetValue(q, next);
            }
            foreach (var q in toClear) { names.Add(q.Blueprint.name + " " + q.State + "->None"); QuestStateField.SetValue(q, Kingmaker.AreaLogic.QuestSystem.QuestState.None); }
            JournalRefreshNote(names.Count);   // #547: an open journal is redrawn
            Log("Co-op: quests corrected in place to the host's (" + names.Count + " changes, no rewards or actions run): " + string.Join("; ", names.Take(12).ToArray()) + (names.Count > 12 ? "; ..." : ""));
            return null;
        }
#endif
        #endregion
    }
}
