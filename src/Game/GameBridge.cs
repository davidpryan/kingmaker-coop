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
    /// <summary>
    /// The only file that talks to Pathfinder: Kingmaker's own code. If the mod fails to compile
    /// against your game version, the fixes belong here (see "API notes" in the README).
    /// </summary>
    public class GameBridge : IGame, IBotGame, IStoryRepair, IRecoverGame
    {
        /// <summary>Clients are snapped to the host's position only when they drift further than this (metres).</summary>
        const float PositionTolerance = 4f;

        readonly Action<string> _log;

        /// <summary>True while an order received from the network is being started, so the hook lets it through.</summary>
        public static bool ApplyingRemote;

        /// <summary>Clients copy the host's buffs and conditions onto units in combat. Can be switched off in the mod window.</summary>
        public static bool SyncBuffs = true;

        readonly Dictionary<UnitCommands, UnitEntityData> _commandOwners = new Dictionary<UnitCommands, UnitEntityData>();
        string _commandOwnersArea = "";
        HashSet<string> _pendingBuffChanges = new HashSet<string>();

        /// <summary>How close an object must be to the sent point to count as "the same door or chest" (metres).</summary>
        const float InteractMatchRadius = 2f;
        /// <summary>How far apart a host summon and a local summon may be and still be paired (metres).</summary>
        const float SummonMatchRadius = 20f;

        // Units created after the save was loaded (summons) get different ids on each machine.
        // A client pairs its copy with the host's and translates ids in both directions.
        readonly Dictionary<string, UnitEntityData> _aliasToLocal = new Dictionary<string, UnitEntityData>(); // host id -> local unit
        readonly Dictionary<string, string> _aliasToHost = new Dictionary<string, string>();                 // local id -> host id
        string _aliasArea = "";

        public GameBridge(Action<string> log) { _log = log; }

        public void Log(string text)
        {
            _log(text);
            WriteOwnLog(text);
            RecoverRemember(text);
        }

        readonly HashSet<string> _saidOnce = new HashSet<string>();

        /// <summary>Logs a message the first time its key comes up, so a check that repeats every second does not flood the log.</summary>
        void Once(string key, string text) { if (_saidOnce.Add(key)) Log(text); }

        /// <summary>
        /// Folder for this mod's own log. Each running copy of the game writes its own file there
        /// (two copies on one machine share Unity Mod Manager's log, which makes one of them unreadable).
        /// </summary>
        public static string LogFolder;
        string _logFile;

        void WriteOwnLog(string text)
        {
            if (string.IsNullOrEmpty(LogFolder)) return;
            try
            {
                if (_logFile == null)
                {
                    Directory.CreateDirectory(LogFolder);
                    _logFile = Path.Combine(LogFolder, "coop-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + System.Diagnostics.Process.GetCurrentProcess().Id + ".log");
                }
                File.AppendAllText(_logFile, DateTime.Now.ToString("HH:mm:ss.fff") + " " + text + Environment.NewLine);
            }
            catch (Exception) { LogFolder = null; }   // never let logging break the game
        }

        public bool InGame
        {
            get
            {
                var game = Game.Instance;
                // A game object exists long before a save has finished loading, so ask the loader itself.
                return game != null && game.Player != null && game.CurrentlyLoadedArea != null
                    && !LoadingProcess.Instance.IsLoadingInProcess;
            }
        }

        public string AreaId { get { return Game.Instance.CurrentlyLoadedArea.name; } }

        public string SaveFolder
        {
            get
            {
                // Ask the game where it keeps saves; fall back to the usual place if it cannot say yet.
                try
                {
                    string path = Game.Instance != null && Game.Instance.SaveManager != null ? Game.Instance.SaveManager.SavePath : null;
                    if (!string.IsNullOrEmpty(path)) return path;
                }
                catch (Exception) { }
                return Path.Combine(Application.persistentDataPath, "Saved Games");
            }
        }

        public bool Paused
        {
            get { return Game.Instance.IsPaused; }
            set { Game.Instance.IsPaused = value; }
        }

        public List<PartySlot> GetParty()
        {
            var result = new List<PartySlot>();
            foreach (UnitEntityData unit in Game.Instance.Player.ControllableCharacters)
                result.Add(new PartySlot { UnitId = unit.UniqueId, Name = unit.CharacterName });
            return result;
        }

        // ---------------------------------------------------------------- outgoing orders

        /// <summary>
        /// Called from the Harmony hook on UnitCommands.Run. Returns false to cancel the order on this machine.
        /// </summary>
        public bool OnLocalRun(Session session, UnitCommands commands, UnitCommand cmd)
        {
            if (ApplyingRemote || session.Mode == SessionMode.Offline || cmd == null || !InGame) return true;
#if !COOP_STUBS
            if (session.HostDecidesOutcomes && RelayExit(cmd)) return false;
#endif

            // Leave cutscenes, dialogue, the global map and so on alone.
            GameModeType mode = Game.Instance.CurrentMode;
            if (mode != GameModeType.Default && mode != GameModeType.Pause) return true;

            UnitEntityData unit = OwnerOfCommands(commands);
            if (unit == null) return true; // not a unit we can name on the other machines

            bool isParty = false;
            foreach (UnitEntityData member in Game.Instance.Player.ControllableCharacters)
                if (ReferenceEquals(member, unit)) { isParty = true; break; }

            CommandMsg described = Describe(unit, cmd);
            bool allowed = session.OnLocalCommand(HostId(unit), described, isParty);
            TraceOrder(unit, cmd.GetType().Name, session.LastVerdict, isParty, allowed, described != null);
            return allowed;
        }

        // ---------------------------------------------------------------- diagnostics

        int _sideChanges, _combatJoins, _combatLeaves;
        int _npcRun, _npcCancelled, _remoteOrders, _remoteFailed, _snapPos, _snapHp, _snapDeaths, _snapRevives, _buffAdds, _buffRemoves, _paired;
        /// <summary>Damage and healing results skipped on this machine because the host decides them. Counted by the hook.</summary>
        public static int OutcomesSkipped;
        float _statsTimer;
        Dictionary<string, int> _flagsSeen;

        /// <summary>Logs every story flag that appears or changes, by name, so two copies' logs can be compared.</summary>
        void TraceFlags()
        {
            var now = new Dictionary<string, int>();
            foreach (var kv in Game.Instance.Player.UnlockableFlags.UnlockedFlags) if (kv.Key != null) now[kv.Key.name] = kv.Value;
            if (_flagsSeen != null)
            {
                foreach (var kv in now)
                {
                    int old;
                    if (!_flagsSeen.TryGetValue(kv.Key, out old)) Log("Story flag set: " + kv.Key + "=" + kv.Value);
                    else if (old != kv.Value) Log("Story flag changed: " + kv.Key + " " + old + " -> " + kv.Value);
                }
                foreach (var kv in _flagsSeen) if (!now.ContainsKey(kv.Key)) Log("Story flag gone: " + kv.Key);
            }
            _flagsSeen = now;
        }

        bool? _wasInGame;
        float _lastGameOverAsk = -100f;
        readonly Dictionary<string, string> _lastTrace = new Dictionary<string, string>();
        readonly Dictionary<string, float> _lastTraceAt = new Dictionary<string, float>();

        /// <summary>One line per order for party members (repeats within two seconds are folded); counts only for everyone else.</summary>
        void TraceOrder(UnitEntityData unit, string type, string verdict, bool isParty, bool allowed, bool sendable)
        {
            if (verdict == "no session") return;
            if (!isParty)
            {
                if (allowed) _npcRun++; else _npcCancelled++;
                Once("npc-" + type + "-" + verdict, "Non-party order " + type + " (first seen, on " + unit.CharacterName + "): " + verdict);
                return;
            }
            string line = type + ": " + verdict;
            string last;
            float at;
            float now = Time.realtimeSinceStartup;
            if (_lastTrace.TryGetValue(unit.UniqueId, out last) && last == line && _lastTraceAt.TryGetValue(unit.UniqueId, out at) && now - at < 2f) return;
            _lastTrace[unit.UniqueId] = line;
            _lastTraceAt[unit.UniqueId] = now;
            Log("Order for " + unit.CharacterName + " - " + line);
        }

        /// <summary>Called every frame: writes the environment once, area changes, and a summary line every five seconds when anything happened.</summary>
        public void Tick(float dt, Session session)
        {
            LeaveTick();
            try { RecoverTick(session); } catch (Exception ex) { Once("recover-tick", "Co-op: catch-up watcher failed: " + ex.Message); }
            bool inGame = InGame;
            if (inGame) TraceFlags();
            // A client that reached the game-over screen before the hook existed (or by a path it does not cover) cannot
            // play on from there: ask for the host's save, at most once a minute.
            if (inGame && session.Mode == SessionMode.Client && session.Welcomed && Game.Instance.CurrentMode == GameModeType.GameOver && Time.realtimeSinceStartup - _lastGameOverAsk > 60f)
            {
                _lastGameOverAsk = Time.realtimeSinceStartup;
                Log("This copy is on the game-over screen while the host plays on; asking for the host's save");
                session.RequestResync(true);
            }
#if !COOP_STUBS
            try { GapsTick(); } catch (Exception ex) { Log("Gap watchers failed: " + ex.Message); }
            try { PlayersTick(session); } catch (Exception ex) { PlayersSay("tick-failed", "player-action watchers failed: " + ex.Message); }
            try { LocalTick(dt); } catch (Exception ex) { LocalNote("local-tick", "Co-op: map-object and item watchers failed: " + ex.Message, 10f); }
            try { VendorTick(); } catch (Exception ex) { VendorSay("tick-failed", "vendor stock watcher failed: " + ex.Message); }
            try { PortraitsTick(session); } catch (Exception ex) { PortraitsSay("tick-failed", "portrait watchers failed: " + ex.Message); }
            try { StashTick(dt); } catch (Exception ex) { StashSay("tick", "stash and container watcher failed: " + ex.Message, false); }
            try { TurnsTick(); } catch (Exception ex) { TurnsNote("tick-failed", "Co-op: turn-based watchers failed: " + ex.Message); }
            try { TrapsTick(dt); } catch (Exception ex) { LocalNote("traps-tick", "Co-op: trap effect watchers failed: " + ex.Message, 10f); }
            try { SeenAfterSnapshot(); } catch (Exception) { }
#endif
            try { FeedbackTick(dt, session); } catch (Exception ex) { FeedbackSay("tick", "Co-op: position smoothing failed: " + ex.Message); }
            // Steps the host sent are only for a joined client: after Stop (or as host) they must not touch the game.
            if (session.Mode != SessionMode.Client) { _dialogSteps.Clear(); _hostChecks.Clear(); }
            else try { DialogTick(dt); } catch (Exception ex) { Log("Conversation step failed: " + ex); _dialogSteps.Clear(); }
            try { TimeTick(session); } catch (Exception ex) { _clockSeenValid = false; TimeSay("clock-failed", "Co-op: game clock follow failed: " + ex.Message); }
            if (_wasInGame != inGame)
            {
                _wasInGame = inGame;
                Log(inGame ? "In game: area '" + AreaId + "', paused=" + Paused + ", mode=" + Game.Instance.CurrentMode : "Not in a game (menu or loading)");
            }
            _statsTimer += dt;
            if (_statsTimer < 5f) return;
            _statsTimer = 0;
            int skipped = OutcomesSkipped; OutcomesSkipped = 0;
            if (session.Mode != SessionMode.Offline && _npcRun + _npcCancelled + _remoteOrders + _remoteFailed + skipped + _snapPos + _snapHp + _snapDeaths + _snapRevives + _buffAdds + _buffRemoves + _paired + _sideChanges + _combatJoins + _combatLeaves > 0)
                Log("Last 5s: non-party orders run=" + _npcRun + " cancelled=" + _npcCancelled + "; orders from others run=" + _remoteOrders + " failed=" + _remoteFailed +
                    "; damage/heal results left to host=" + skipped + "; corrections from host: moved=" + _snapPos + " hp=" + _snapHp + " killed=" + _snapDeaths +
                    " revived=" + _snapRevives + " buffs +" + _buffAdds + "/-" + _buffRemoves + " sides=" + _sideChanges + " into combat=" + _combatJoins + " out of combat=" + _combatLeaves + "; summons paired=" + _paired);
            _sideChanges = _combatJoins = _combatLeaves = 0;
            _npcRun = _npcCancelled = _remoteOrders = _remoteFailed = _snapPos = _snapHp = _snapDeaths = _snapRevives = _buffAdds = _buffRemoves = _paired = 0;
        }

        public void LogEnvironment(string modVersion)
        {
            Log("==== Kingmaker Co-op " + modVersion + ", protocol " + Protocol.Version + " ====");
            Log("Game " + GameVersion + ", Unity " + Application.unityVersion + ", " + SystemInfo.operatingSystem + ", process " + System.Diagnostics.Process.GetCurrentProcess().Id);
            Log("Unity Mod Manager " + UnityModManager.version + "; other mods: " + (OtherMods.Count == 0 ? "none" : string.Join(", ", OtherMods.ToArray())));
        }

        static string Fingerprint(IEnumerable<string> parts)
        {
            unchecked
            {
                uint h = 2166136261;
                foreach (string part in parts) { foreach (char c in part) { h ^= c; h *= 16777619; } h ^= 31; h *= 16777619; }
                return h.ToString("x8");
            }
        }

        public Dictionary<string, string> GetFlags()
        {
            var flags = new Dictionary<string, string>();
            foreach (var kv in Game.Instance.Player.UnlockableFlags.UnlockedFlags)
                if (kv.Key != null) flags[kv.Key.AssetGuid] = kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return flags;
        }

        public int ApplyFlags(Dictionary<string, string> wanted)
        {
            var manager = Game.Instance.Player.UnlockableFlags;
            int changed = 0;
            // Set what the host has...
            foreach (var kv in wanted)
            {
                var flag = ResourcesLibrary.TryGetBlueprint<Kingmaker.Blueprints.BlueprintUnlockableFlag>(kv.Key);
                int value;
                if (flag == null || !int.TryParse(kv.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out value)) continue;
                int have;
                bool unlocked = manager.UnlockedFlags.TryGetValue(flag, out have);
                if (unlocked && have == value) continue;
                if (!unlocked) manager.Unlock(flag);
                if (manager.GetFlagValue(flag) != value) manager.SetFlagValue(flag, value);
                Log("Story flag copied from host: " + flag.name + "=" + value + (unlocked ? " (was " + have + ")" : " (was not set)"));
                changed++;
            }
            // ...and clear what only this copy has.
            foreach (var flag in manager.UnlockedFlags.Keys.ToList())
            {
                if (flag == null || wanted.ContainsKey(flag.AssetGuid)) continue;
                manager.Lock(flag);
                Log("Story flag cleared to match host: " + flag.name);
                changed++;
            }
            return changed;
        }

        public Dictionary<string, string> GetDigest()
        {
            var d = new Dictionary<string, string>();
            Game game = Game.Instance;
            d["area"] = AreaId;
            d["paused"] = game.IsPaused.ToString();

            InventoryState inv = GetInventory();
            d["gold"] = inv.Gold.ToString();
            d["xp"] = inv.Xp.ToString();
            d["items.kinds"] = inv.Items.Count.ToString();
            d["items.total"] = inv.Items.Values.Sum().ToString();
            d["items.print"] = Fingerprint(inv.Items.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + ":" + kv.Value));

            AuditItemKeys(d);
            AuditUnitKeys(d);   // units.dead, units.inCombat, units.combatDamage, info.units.*

            // Story state: what cannot be patched piece by piece. A client that differs here asks for the host's save.
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            Player player = game.Player;
            d["story.chapter"] = player.Chapter.ToString();
            d["story.hours"] = game.TimeController.GameTime.TotalHours.ToString("0.00", invariant);
            d["story.levels"] = (PartyLevelSum - LevelUpsAwaitingHost()).ToString();
            d["story.party"] = Fingerprint(player.ControllableCharacters.Select(u => u.UniqueId).OrderBy(x => x, StringComparer.Ordinal));
            d["story.roster"] = Fingerprint(player.AllCharacters.Select(u => u.UniqueId).OrderBy(x => x, StringComparer.Ordinal));
            var quests = new List<string>();
            foreach (var quest in player.QuestBook.Quests)
            {
                quests.Add(quest.Blueprint.AssetGuid + "=" + quest.State);
                foreach (var objective in quest.Objectives) quests.Add(objective.Blueprint.AssetGuid + "=" + objective.State);
            }
            quests.Sort(StringComparer.Ordinal);
            d["story.quests"] = quests.Count + ":" + Fingerprint(quests);
            var flags = player.UnlockableFlags.UnlockedFlags.Select(kv => kv.Key.AssetGuid + "=" + kv.Value).OrderBy(x => x, StringComparer.Ordinal).ToList();
            d["story.flags"] = flags.Count + ":" + Fingerprint(flags);
#if !COOP_STUBS
            d["story.kingdom"] = KingdomPrint();
            var kingdom = Kingmaker.Kingdom.KingdomState.Instance;
            d["info.kingdom.day"] = kingdom == null ? "" : kingdom.CurrentDay.ToString();   // shown in the report, never forces a load
            StashDigestKeys(d);
#endif

            AuditPartyKeys(d);   // party.<blueprint>.dead/level/pos/damage/buffs/equip, info.party.*
            return d;
        }

        /// <summary>Finds which unit a command queue belongs to, without touching private game fields.</summary>
        UnitEntityData OwnerOfCommands(UnitCommands commands)
        {
            string area = AreaId;
            if (area != _commandOwnersArea) { _commandOwners.Clear(); _commandOwnersArea = area; }

            UnitEntityData unit;
            if (_commandOwners.TryGetValue(commands, out unit)) return unit;

            foreach (UnitEntityData candidate in Game.Instance.State.Units)
                if (candidate.Commands != null) _commandOwners[candidate.Commands] = candidate;
            return _commandOwners.TryGetValue(commands, out unit) ? unit : null;
        }

        CommandMsg Describe(UnitEntityData unit, UnitCommand cmd)
        {
            var msg = new CommandMsg { UnitId = HostId(unit) };

            if (cmd is UnitMoveTo)
            {
                msg.Kind = CommandKind.Move;
                SetPoint(msg, cmd.Target.Point);
                msg.ApproachRadius = cmd.ApproachRadius;
                return msg;
            }

            if (cmd is UnitAttack)
            {
                if (cmd.TargetUnit == null) return null;
                msg.Kind = CommandKind.Attack;
                msg.TargetUnitId = HostId(cmd.TargetUnit);
                return msg;
            }

            var use = cmd as UnitUseAbility;
            if (use != null && use.Spell != null)
            {
                msg.Kind = CommandKind.Ability;
                msg.AbilityGuid = use.Spell.Blueprint.AssetGuid;
                msg.SpellbookGuid = use.Spell.Spellbook != null ? use.Spell.Spellbook.Blueprint.AssetGuid : "";
#if !COOP_STUBS
                if (msg.SpellbookGuid == "") msg.SpellbookGuid = ItemTag(unit, use.Spell);
#endif
                if (cmd.Target != null && cmd.Target.Unit != null) msg.TargetUnitId = HostId(cmd.Target.Unit);
                else if (cmd.Target != null) SetPoint(msg, cmd.Target.Point);
                return msg;
            }

            var interact = cmd as UnitInteractWithObject;
            if (interact != null && interact.Interaction != null)
            {
                // Doors, levers, chests: named by where they stand, which is the same on every machine.
                msg.Kind = CommandKind.Interact;
                SetPoint(msg, interact.Interaction.transform.position);
#if !COOP_STUBS
                msg.AbilityGuid = InteractionTag(interact.Interaction);   // unused for this kind; lets the host pick the same component
#endif
                return msg;
            }

            var talk = cmd as UnitInteractWithUnit;
            if (talk != null && talk.Target != null)
            {
                // Talking to someone: the host's copy of the character walks up and starts the conversation for everyone.
                msg.Kind = CommandKind.InteractUnit;
                msg.TargetUnitId = HostId(talk.Target);
                return msg;
            }

            var loot = cmd as UnitLootUnit;
            if (loot != null && loot.Target != null)
            {
                msg.Kind = CommandKind.LootUnit;
                msg.TargetUnitId = HostId(loot.Target);
                return msg;
            }

            var activate = cmd as UnitActivateAbility;
            if (activate != null && activate.Ability != null)
            {
                msg.Kind = CommandKind.ActivateAbility;
                msg.AbilityGuid = activate.Ability.Blueprint.AssetGuid;
                return msg;
            }

            var switchSet = cmd as UnitSwitchHandEquipmentSet;
            if (switchSet != null)
            {
                msg.Kind = CommandKind.SwitchWeaponSet;
                msg.Index = switchSet.HandEquipmentSetIndex;
                return msg;
            }

            // Forced by the rules: only the host starts these (see CommandKind).
            var aoo = cmd as UnitAttackOfOpportunity;
            if (aoo != null && aoo.Target != null)
            {
                msg.Kind = CommandKind.AttackOfOpportunity;
                msg.TargetUnitId = HostId(aoo.Target);
                return msg;
            }
            var flee = cmd as UnitRunAway;
            if (flee != null)
            {
                msg.Kind = CommandKind.RunAway;
                SetPoint(msg, flee.Target);
                return msg;
            }
            if (cmd is UnitSelfHarm) { msg.Kind = CommandKind.SelfHarm; return msg; }
            if (cmd is UnitDoNothing) { msg.Kind = CommandKind.DoNothing; return msg; }

            // Not synced: talking to someone, following, area exits, camping, scripted paths. Host only.
            return null;
        }

        static void SetPoint(CommandMsg msg, Vector3 p)
        {
            msg.HasPoint = true;
            msg.X = p.x; msg.Y = p.y; msg.Z = p.z;
        }

        // ---------------------------------------------------------------- incoming orders

        public void Execute(CommandMsg msg)
        {
            UnitEntityData unit = FindUnit(msg.UnitId);
            if (unit == null) { _remoteFailed++; Once("unknown-unit-" + msg.UnitId, "Order " + msg.Kind + " for unknown unit " + msg.UnitId + " (are both players on the same save?)"); FeedbackRefuse(msg, "that character is not in the host's game (are you both on the same save?)", false); return; }

            var point = new Vector3(msg.X, msg.Y, msg.Z);
            UnitEntityData target = string.IsNullOrEmpty(msg.TargetUnitId) ? null : FindUnit(msg.TargetUnitId);
            UnitCommand cmd = null;

            switch (msg.Kind)
            {
                case CommandKind.Move:
                    cmd = new UnitMoveTo(point, msg.ApproachRadius);
                    break;

                case CommandKind.Attack:
                    if (target != null) cmd = new UnitAttack(target);
                    break;

                case CommandKind.Ability:
                    AbilityData ability = FindAbility(unit, msg.AbilityGuid, msg.SpellbookGuid);
                    if (ability == null) { Log(unit.CharacterName + ": could not find ability " + msg.AbilityGuid); FeedbackRefuse(msg, unit.CharacterName + " cannot do that on the host (that spell or ability is not there, or used up)", true); return; }
                    if (target != null) cmd = new UnitUseAbility(ability, new TargetWrapper(target));
                    else if (msg.HasPoint) cmd = new UnitUseAbility(ability, new TargetWrapper(point, unit.Orientation));
                    break;
            }
            switch (msg.Kind)
            {
                case CommandKind.LootUnit:
                    if (target != null) cmd = new UnitLootUnit(target);
                    break;
                case CommandKind.InteractUnit:
                    if (target != null) cmd = new UnitInteractWithUnit(target);
                    break;
                case CommandKind.ActivateAbility:
                    foreach (var toggle in unit.Descriptor.ActivatableAbilities.Enumerable)
                        if (toggle.Blueprint.AssetGuid == msg.AbilityGuid) { cmd = new UnitActivateAbility(toggle); break; }
                    if (cmd == null) Log(unit.CharacterName + ": could not find toggle " + msg.AbilityGuid);
                    break;
                case CommandKind.SwitchWeaponSet:
                    cmd = new UnitSwitchHandEquipmentSet(msg.Index);
                    break;
                case CommandKind.AttackOfOpportunity:
                    if (target != null) cmd = new UnitAttackOfOpportunity(target);
                    break;
                case CommandKind.RunAway:
                    if (msg.HasPoint) cmd = new UnitRunAway(point);
                    break;
                case CommandKind.SelfHarm:
                    cmd = new UnitSelfHarm();
                    break;
                case CommandKind.DoNothing:
                    cmd = new UnitDoNothing();
                    break;
            }

            if (msg.Kind == CommandKind.Interact && msg.HasPoint)
            {
                InteractionComponent best = null;
                float bestDistance = InteractMatchRadius;
#if !COOP_STUBS
                best = FindTaggedInteraction(msg.AbilityGuid);   // the very component, when the sender named it
                if (best != null) bestDistance = Vector3.Distance(best.transform.position, point);
#endif
                if (best == null)
                foreach (InteractionComponent candidate in UnityEngine.Object.FindObjectsOfType<InteractionComponent>())
                {
                    if (candidate == null || !candidate.isActiveAndEnabled) continue;
                    float distance = Vector3.Distance(candidate.transform.position, point);
                    if (distance <= bestDistance) { best = candidate; bestDistance = distance; }
                }
                if (best == null) { _remoteFailed++; FeedbackRefuse(msg, "nothing to use there on the host (it is gone, already used, or not in the same place)", true); Log(unit.CharacterName + ": nothing to interact with within " + InteractMatchRadius + " m of the sent position (" + msg.X.ToString("0.0") + ", " + msg.Y.ToString("0.0") + ", " + msg.Z.ToString("0.0") + ")"); return; }
                Log(unit.CharacterName + ": interacting with '" + best.name + "' (" + bestDistance.ToString("0.0") + " m from the sent position)");
                cmd = new UnitInteractWithObject(best);
            }
            if (cmd == null)
            {
                _remoteFailed++;
                Log("Could not rebuild order " + msg.Kind + " for " + unit.CharacterName + (string.IsNullOrEmpty(msg.TargetUnitId) ? "" : " (target " + msg.TargetUnitId + (target == null ? " not found here" : " found") + ")"));
                FeedbackRefuse(msg, FeedbackWhyNotRebuilt(msg, target), true);
                return;
            }

            _remoteOrders++;
            if (Game.Instance.Player.ControllableCharacters.Contains(unit))
            {
                string line = "from another player: " + msg.Kind;
                string last; float at; float now = Time.realtimeSinceStartup;
                if (!(_lastTrace.TryGetValue(unit.UniqueId, out last) && last == line && _lastTraceAt.TryGetValue(unit.UniqueId, out at) && now - at < 2f))
                {
                    _lastTrace[unit.UniqueId] = line; _lastTraceAt[unit.UniqueId] = now;
                    Log("Order for " + unit.CharacterName + " - " + line);
                }
            }

            FeedbackCheckOrder(msg, unit, target, cmd);   // tells the player when it will come to nothing; runs it all the same
            ApplyingRemote = true;
            try { unit.Commands.Run(cmd); }
            finally { ApplyingRemote = false; }
        }

        static AbilityData FindAbility(UnitEntityData unit, string abilityGuid, string spellbookGuid)
        {
#if !COOP_STUBS
            if (IsItemTag(spellbookGuid)) return FindItemAbility(unit, abilityGuid, spellbookGuid);
#endif
            if (string.IsNullOrEmpty(spellbookGuid))
            {
                foreach (Ability fact in unit.Descriptor.Abilities.Enumerable)
                    if (fact.Blueprint.AssetGuid == abilityGuid) return fact.Data;
                return null;
            }

            foreach (Spellbook book in unit.Descriptor.Spellbooks)
            {
                if (book.Blueprint.AssetGuid != spellbookGuid) continue;
                for (int level = 0; level <= 9; level++)
                    foreach (AbilityData known in book.GetKnownSpells(level))
                        if (known.Blueprint.AssetGuid == abilityGuid)
                            return new AbilityData(known.Blueprint, book);
            }
            return null;
        }

        string HostId(UnitEntityData unit)
        {
            string hostId;
            return _aliasToHost.TryGetValue(unit.UniqueId, out hostId) ? hostId : unit.UniqueId;
        }

        UnitEntityData FindUnit(string uniqueId)
        {
            UnitEntityData paired;
            if (_aliasToLocal.TryGetValue(uniqueId, out paired)) return paired;
            foreach (UnitEntityData unit in Game.Instance.State.Units)
                if (unit.UniqueId == uniqueId) return unit;
            return null;
        }

        // ---------------------------------------------------------------- host corrections

        public List<UnitSnapshot> Snapshot()
        {
            var party = new HashSet<UnitEntityData>(Game.Instance.Player.ControllableCharacters);
            TimeSpan now = Game.Instance.TimeController.GameTime;
            var result = new List<UnitSnapshot>();

            foreach (UnitEntityData unit in Game.Instance.State.Units)
            {
                if (!unit.IsInGame) continue;
                Vector3 p = unit.Position;
                var snap = new UnitSnapshot
                {
                    UnitId = unit.UniqueId, X = p.x, Y = p.y, Z = p.z,
                    Damage = unit.Damage,
                    Dead = unit.Descriptor.State.IsDead,
                    FinallyDead = unit.Descriptor.State.IsDead && unit.Descriptor.State.IsFinallyDead
                };
                if (unit.IsInCombat || unit.IsPlayerFaction) snap.BlueprintGuid = unit.Blueprint.AssetGuid;
                // Who is fighting, and on which side, is often decided by a conversation or script that only ran on
                // the host. Send it, so the others see the same fight.
                snap.InCombat = unit.IsInCombat;
                if ((snap.InCombat || _recoverFull) && unit.Descriptor.Faction != null) snap.FactionGuid = unit.Descriptor.Faction.AssetGuid;
                CaptureAttackFactions(unit, snap);

                // Buffs only for units that matter right now, to keep the message small.
                if (SyncBuffs && !snap.Dead && (unit.IsInCombat || party.Contains(unit) || _recoverFull))
                {
                    snap.HasBuffs = true;
                    foreach (Buff buff in unit.Descriptor.Buffs.Enumerable)
                    {
                        if (SkipBuff(buff.Blueprint)) continue;   // AI-only: each copy's own enemy brain keeps its own
                        float left = buff.EndTime == TimeSpan.MaxValue ? -1f : (float)(buff.EndTime - now).TotalSeconds;
                        if (snap.Buffs.Count < 200) snap.Buffs.Add(new BuffSnapshot { Guid = buff.Blueprint.AssetGuid, SecondsLeft = left });
                    }
                }
                result.Add(snap);
            }
            FeedbackAddVelocities(result);
            return result;
        }

        readonly Dictionary<string, float> _lastLifeChange = new Dictionary<string, float>();
        bool _aiNoteLogged;

        /// <summary>At most one kill or revival per unit every five seconds: the game may take a while (or a pause) to settle it.</summary>
        bool LifeChangeDue(string unitId)
        {
            float last, now = Time.realtimeSinceStartup;
            if (_lastLifeChange.TryGetValue(unitId, out last) && now - last < 5f) return false;
            _lastLifeChange[unitId] = now;
            return true;
        }

        public void ApplySnapshot(List<UnitSnapshot> units)
        {
            var local = new Dictionary<string, UnitEntityData>();
            foreach (UnitEntityData unit in Game.Instance.State.Units) local[unit.UniqueId] = unit;

            PairSummons(units, local);
            AuditNoteHostUnits(units);

            var stillPending = new HashSet<string>();

            foreach (UnitSnapshot s in units)
            {
                UnitEntityData unit;
                if (!_aliasToLocal.TryGetValue(s.UnitId, out unit) && !local.TryGetValue(s.UnitId, out unit)) continue;
                if (!unit.IsInGame) continue;

                bool localDead = unit.Descriptor.State.IsDead;
                if (localDead)
                {
                    if (s.Dead)
                    {
                        // Dead on both; a party member dead for good on the host must be so here too, or the game
                        // stands it up after the fight and the next correction knocks it down again, over and over.
                        if (s.FinallyDead && !unit.Descriptor.State.IsFinallyDead && LifeChangeDue(s.UnitId))
                        {
                            unit.GiveExperienceOnDeath = false;
                            Kingmaker.Designers.GameHelper.KillUnit(unit, null, false);
                            Log("Made " + unit.CharacterName + " dead for good to match the host");
                        }
                        continue;
                    }
                    // Dead here, alive for the host: bring it back once the difference has lasted two corrections.
                    string key = s.UnitId + "|revive";
                    if (!_pendingBuffChanges.Contains(key)) { stillPending.Add(key); continue; }
                    if (!LifeChangeDue(s.UnitId)) continue;
                    try
                    {
                        unit.Descriptor.Resurrect(0f, false);
                        unit.Damage = s.Damage;
                        // The game settles life states on its next tick, which does not run while paused (a fight
                        // pauses the game when it starts). Set it now, or the next correction finds it still dead.
                        if (unit.HPLeft > 0) unit.Descriptor.State.LifeState = UnitLifeState.Conscious;
                        _snapRevives++;
                        Log("Revived " + unit.CharacterName + " to match the host" + (unit.Descriptor.State.IsDead ? " (still dead here: will retry)" : ""));
                    }
                    catch (Exception ex)
                    {
                        // Seen when the whole party was down on a client: Resurrect touches the unit's view and can throw.
                        // Do its essential part directly.
                        try
                        {
                            var state = unit.Descriptor.State;
                            state.MarkedForDeath = false; state.ForceKill = false; state.IsFinallyDead = false;
                            unit.Damage = s.Damage;
                            if (unit.HPLeft > 0) state.LifeState = UnitLifeState.Conscious;
                            _snapRevives++;
                            Once("revive-fallback", "Revived " + unit.CharacterName + " by setting its state directly (the game's own revive failed: " + ex.Message + ")");
                        }
                        catch (Exception ex2) { Log("Could not revive " + unit.CharacterName + ": " + ex.Message + " / " + ex2.Message); }
                    }
                    continue;
                }

                var hostPos = new Vector3(s.X, s.Y, s.Z);
                float tolerance = PositionToleranceFor(unit, s.UnitId);
                if (!FeedbackSmooth(unit, s, hostPos, tolerance) && (unit.Position - hostPos).magnitude > tolerance)
                {
                    // Same two lines the game's own teleport effects use.
                    unit.CombatState.PreventAttacksOfOpporunityNextFrame = true;
                    SeenNoteOwnMoved(unit, unit.Position, hostPos);
                    unit.Position = hostPos;
                    _snapPos++;
                }

                // The host's hit points are the truth: this machine no longer applies damage or healing itself.
                if (unit.Damage != s.Damage)
                {
                    // Damage from the host can kill a unit here on the game's next tick, and the game would then give
                    // experience for it a second time. Experience comes from the host's totals instead.
                    if (!unit.IsPlayerFaction) unit.GiveExperienceOnDeath = false;
                    unit.Damage = s.Damage; _snapHp++;
                }

                if (s.Dead)
                {
                    // The host's damage total normally kills the unit on the next tick. If it is still
                    // standing one correction later (death effect, different stats), push it over.
                    string key = s.UnitId + "|dead";
                    if (_pendingBuffChanges.Contains(key) && LifeChangeDue(s.UnitId))
                    {
                        // The game's own ways, decided on its next tick: dead for good, or dead by the normal rules.
                        // Raising the damage instead cannot kill a regenerating unit, and leaves odd numbers behind.
                        // Experience was given on the host; do not give it twice.
                        unit.GiveExperienceOnDeath = false;
                        if (s.FinallyDead || !unit.IsPlayerFaction) Kingmaker.Designers.GameHelper.KillUnit(unit, null, false);
                        else unit.Descriptor.State.MarkedForDeath = true;
                        _snapDeaths++;
                        Log("Killed " + unit.CharacterName + " to match the host (dead there" + (s.FinallyDead ? " for good" : "") + ", alive here)");
                    }
                    else stillPending.Add(key);
                    continue;
                }

                MatchCombat(unit, s, stillPending);
                MatchAttackFactions(unit, s, stillPending);

                if (SyncBuffs && s.HasBuffs) MatchBuffs(unit, s, stillPending);
            }

            _pendingBuffChanges = stillPending;
        }

        /// <summary>
        /// Puts the unit on the same side and in or out of combat as on the host. Joining is immediate;
        /// leaving waits for two corrections in a row, so a unit is not pulled out of a fight by one late message.
        /// </summary>
        void MatchCombat(UnitEntityData unit, UnitSnapshot s, HashSet<string> stillPending)
        {
            try
            {
                if (s.FactionGuid != "" && (unit.Descriptor.Faction == null || unit.Descriptor.Faction.AssetGuid != s.FactionGuid))
                {
                    var faction = ResourcesLibrary.TryGetBlueprint<Kingmaker.Blueprints.BlueprintFaction>(s.FactionGuid);
                    if (faction != null)
                    {
                        Log(unit.CharacterName + ": side changed to " + faction.name + " to match the host (was " + (unit.Descriptor.Faction != null ? unit.Descriptor.Faction.name : "none") + ")");
                        unit.Descriptor.SwitchFactions(faction, false);
                        _sideChanges++;
                    }
                }

                if (s.InCombat && !unit.IsInCombat)
                {
                    unit.JoinCombat();
                    _combatJoins++;
                    Once("join-" + unit.UniqueId, unit.CharacterName + ": put into combat to match the host (first time for this unit)");
                }
                else if (!s.InCombat && unit.IsInCombat)
                {
                    string key = s.UnitId + "|leave";
                    if (!_pendingBuffChanges.Contains(key)) { stillPending.Add(key); return; }
                    unit.LeaveCombat();
                    _combatLeaves++;
                }
            }
            catch (Exception ex) { Once("combat-" + unit.UniqueId, "Could not match combat state of " + unit.CharacterName + ": " + ex); }
        }

        // ---------------------------------------------------------------- A. who attacks whom (attack factions)
        //
        // UnitEntityData.IsEnemy(other) = Group.IsEnemy(other.Group), true when either group's cached attack-faction
        // list holds a faction present in the other group's faction set (or an AlwaysEnemy faction). The cache is the
        // union of the members' Descriptor.AttackFactions; it is rebuilt on UnitGroupsController.Tick for groups
        // whose member raised IUnitChangeAttackFactionsHandler (UnitAttackFactions.Add/UnionWith/Match do that).
        // SwitchToEnemy only calls `member.AttackFactions.Add(FactionToAttack)` for every member of the target's
        // group: the unit's own Faction does not change, so copying FactionGuid alone cannot reproduce it.

        int _attackChanges;

        static List<string> SortedGuids(IEnumerable<Kingmaker.Blueprints.BlueprintFaction> factions, Kingmaker.Blueprints.BlueprintFaction except)
        {
            var list = new List<string>();
            if (factions != null)
                foreach (Kingmaker.Blueprints.BlueprintFaction f in factions)
                    if (f != null && f != except && !list.Contains(f.AssetGuid)) list.Add(f.AssetGuid);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        static bool SameList(List<string> a, List<string> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>What the unit starts with (UnitDescriptor.Initialize: BlueprintUnit.AttackFactions = faction's list plus/minus FactionOverrides).</summary>
        static List<string> DefaultAttackFactions(UnitEntityData unit)
        {
            try { return SortedGuids(unit.Blueprint.AttackFactions, unit.Descriptor.Faction); }
            catch (Exception) { return new List<string>(); }   // a blueprint without a faction or overrides
        }

        /// <summary>Host: list the unit's attack factions when it fights, or when they are not the blueprint's defaults.</summary>
        void CaptureAttackFactions(UnitEntityData unit, UnitSnapshot snap)
        {
            List<string> now = SortedGuids(unit.Descriptor.AttackFactions, unit.Descriptor.Faction);
            if (!snap.InCombat && SameList(now, DefaultAttackFactions(unit))) return;
            snap.HasAttackFactions = true;
            snap.AttackFactions = now;
        }

        /// <summary>
        /// Client: give the unit the host's attack factions (or its blueprint's defaults when the host sent none).
        /// A difference must be seen in two corrections in a row, like buffs, because the same change often happens
        /// here a moment later by itself (the conversation or the attack ran on this copy too).
        /// Call after MatchCombat: SwitchFactions there resets part of the set.
        /// </summary>
        void MatchAttackFactions(UnitEntityData unit, UnitSnapshot s, HashSet<string> stillPending)
        {
            try
            {
                Kingmaker.Blueprints.BlueprintFaction own = unit.Descriptor.Faction;
                // The game never lists a unit's own faction (SwitchToEnemy refuses it, PostLoad removes it).
                List<string> wanted = s.HasAttackFactions ? s.AttackFactions.Where(g => own == null || g != own.AssetGuid).ToList() : DefaultAttackFactions(unit);
                wanted.Sort(StringComparer.Ordinal);
                List<string> mine = SortedGuids(unit.Descriptor.AttackFactions, own);
                if (SameList(mine, wanted)) return;

                string key = s.UnitId + "|attack";
                if (!_pendingBuffChanges.Contains(key)) { stillPending.Add(key); return; }

                var factions = new List<Kingmaker.Blueprints.BlueprintFaction>();
                foreach (string guid in wanted)
                {
                    var f = ResourcesLibrary.TryGetBlueprint<Kingmaker.Blueprints.BlueprintFaction>(guid);
                    if (f == null) { Once("attack-guid-" + guid, "Host lists an attack faction this copy does not know: " + guid); return; }
                    factions.Add(f);
                }
                bool wasEnemyOfParty = unit.Descriptor.AttackFactions.IsPlayerEnemy;
                // Match = Clear + UnionWith: updates IsPlayerEnemy and raises IUnitChangeAttackFactionsHandler, so
                // UnitGroupsController rebuilds the group's cache (and IsEnemy) on its next tick.
                unit.Descriptor.AttackFactions.Match(factions);
                ConfirmRefreshGroup(unit);   // now, not on the groups tick (none while paused)
                _attackChanges++;
                Once("attack-" + unit.UniqueId + "-" + string.Join(",", wanted.ToArray()),
                    unit.CharacterName + ": attack factions set to the host's (" + wanted.Count + "), hostile to the party " + wasEnemyOfParty + " -> " + unit.Descriptor.AttackFactions.IsPlayerEnemy);
            }
            catch (Exception ex) { Once("attack-fail-" + unit.UniqueId, "Could not match attack factions of " + unit.CharacterName + ": " + ex); }
        }

#if !COOP_STUBS
        // ---------------------------------------------------------------- B. summons made by the host only
        //
        // Every summon spell ends in ContextActionSpawnMonster.RunAction -> (CountValue dice, rolled on each copy) times
        // `new RuleSummonUnit(caster, blueprint, position, duration, level)` -> RuleSummonUnit.OnTrigger ->
        // EntityCreationController.SpawnUnit, whose unit id is Guid.NewGuid(). Party orders run on every copy, so
        // each copy made its own summons, maybe a different number, under other ids; enemy orders run on the host
        // only, so an enemy's summons never existed on a client at all. Now clients skip RunAction, and the host
        // tells them about each unit its RuleSummonUnit made; the client makes the same unit through the same rule
        // and records the pair at once (PairSummons stays as the fallback for other spawns).

        /// <summary>True while this client makes a unit the host announced (lets RuleSummonUnit through, no echo).</summary>
        public static bool SpawningForHost;
        int _summonsSent, _summonsMade, _summonsSuppressed;

        /// <summary>Prefix on ContextActionSpawnMonster.RunAction: false on a joined client.</summary>
        public bool AllowSpawnMonster()
        {
            if (SpawningForHost || Session == null || !Session.HostDecidesOutcomes) return true;
            _summonsSuppressed++;
            Once("summon-skip", "A summon effect ran here; skipped, the host's summons are copied instead (first time)");
            return false;
        }

        /// <summary>Postfix on RuleSummonUnit.OnTrigger: the host announces the unit it just made.</summary>
        public void AfterSummonRule(Kingmaker.RuleSystem.Rules.RuleSummonUnit rule)
        {
            if (SpawningForHost || Session == null || Session.Mode != SessionMode.Host || rule == null) return;
            UnitEntityData made = rule.SummonedUnit;
            if (made == null || rule.Initiator == null || rule.Blueprint == null) return;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var v = new Dictionary<string, string>
            {
                { "id", made.UniqueId },
                { "bp", rule.Blueprint.AssetGuid },
                { "caster", HostId(rule.Initiator) },
                { "x", rule.Position.x.ToString("R", inv) }, { "y", rule.Position.y.ToString("R", inv) }, { "z", rule.Position.z.ToString("R", inv) },
                { "rounds", (rule.Duration + rule.BonusDuration).Value.ToString(inv) },
                { "level", rule.Level.ToString(inv) },
                { "unlinked", rule.DoNotLinkToCaster ? "1" : "0" },
                { "control", rule.IsDirectlyControllable ? "1" : "0" },
                { "area", AreaId }
            };
            if (!ConfirmFirstSummonAnnounce(made.UniqueId)) return;
            Session.SendGame("summon", v);
            _summonsSent++;
        }

        /// <summary>Client: make the unit the host's rule made, and pair the two ids at once.</summary>
        void OnHostSummon(Dictionary<string, string> v)
        {
            if (Session.Mode != SessionMode.Client || !InGame) return;
            if (Value(v, "area") != AreaId) return;   // the host is elsewhere; its save will bring the unit
            string hostId = Value(v, "id");
            if (hostId == "" || _aliasToLocal.ContainsKey(hostId) || Game.Instance.State.Units.Any(u => u.UniqueId == hostId) || !ConfirmFirstSummonSeen(hostId)) return;

            UnitEntityData caster = FindUnit(Value(v, "caster"));
            var blueprint = ResourcesLibrary.TryGetBlueprint<BlueprintUnit>(Value(v, "bp"));
            if (caster == null || blueprint == null)
            {
                Log("Host summoned " + Value(v, "bp") + " (" + hostId + ") but this copy lacks " + (caster == null ? "the caster " + Value(v, "caster") : "that blueprint"));
                return;
            }
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            float x, y, z; int rounds, level;
            float.TryParse(Value(v, "x"), System.Globalization.NumberStyles.Float, inv, out x);
            float.TryParse(Value(v, "y"), System.Globalization.NumberStyles.Float, inv, out y);
            float.TryParse(Value(v, "z"), System.Globalization.NumberStyles.Float, inv, out z);
            int.TryParse(Value(v, "rounds"), System.Globalization.NumberStyles.Integer, inv, out rounds);
            int.TryParse(Value(v, "level"), System.Globalization.NumberStyles.Integer, inv, out level);

            // The rule does what the host's did: spawn, copy the caster's attack factions and group, link the summon
            // to the caster (UnitPartSummonedMonster), give it the summoned-unit buff that ends it after `rounds`.
            // Not repeated here: the spell's AfterSpawn actions and summon-pool registration (ContextActionSpawnMonster
            // does those after the rule); buffs from AfterSpawn arrive through the corrections (MatchBuffs).
            var rule = new Kingmaker.RuleSystem.Rules.RuleSummonUnit(caster, blueprint, new Vector3(x, y, z), new Rounds(rounds), level);
            rule.DoNotLinkToCaster = Value(v, "unlinked") == "1";
            rule.IsDirectlyControllable = Value(v, "control") == "1";
            SpawningForHost = true;
            try { Kingmaker.RuleSystem.Rulebook.Trigger(rule); }
            catch (Exception ex) { Log("Could not make the host's summon " + blueprint.name + ": " + ex.Message); return; }
            finally { SpawningForHost = false; }

            UnitEntityData made = rule.SummonedUnit;
            if (made == null) { Log("The game made no unit for the host's summon " + blueprint.name); return; }
            if (AreaId != _aliasArea) { _aliasToLocal.Clear(); _aliasToHost.Clear(); _aliasArea = AreaId; }
            _aliasToLocal[hostId] = made;
            _aliasToHost[made.UniqueId] = hostId;
            _summonsMade++;
            ConfirmSummonMade(made, blueprint.name);
            Log("Made the host's summon " + blueprint.name + " for " + caster.CharacterName + " (host id " + hostId + ", here " + made.UniqueId + ")");
        }

        // ---------------------------------------------------------------- C. test bot: find a regenerating enemy
        //
        // usage: regen [name part]   (default "troll")
        // Lists units in this area that regenerate now (State.IsRegenerate), then unit blueprints named like the
        // filter whose facts carry AddEffectRegeneration, and enter points named like the filter (for goto-area).
        string BotRegen(string[] w)
        {
            string filter = w.Length > 1 ? w[1] : "troll";
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            var lines = new List<string>();
            UnitEntityData me = Game.Instance.Player.MainCharacter.Value;
            foreach (UnitEntityData u in Game.Instance.State.Units)
                if (u.IsInGame && u.Descriptor.State.IsRegenerate)
                    lines.Add("here: " + u.CharacterName + "/" + u.Blueprint.name + " " + (u.Position - me.Position).magnitude.ToString("0", invariant) + "m" + (me.IsEnemy(u) ? " ENEMY" : "") + (u.Descriptor.State.IsDead ? " dead" : ""));

            int units = 0;
            foreach (BlueprintUnit bp in ResourcesLibrary.GetBlueprints<BlueprintUnit>())
            {
                if (bp == null || bp.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!Regenerates(bp.AddFacts, 0)) continue;
                if (++units <= 15) lines.Add("blueprint: " + bp.name + " " + bp.AssetGuid);
            }
            int points = 0;
            foreach (Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint p in ResourcesLibrary.GetBlueprints<Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint>())
                if (p != null && p.Area != null && (p.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 || p.Area.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0))
                    if (++points <= 10) lines.Add("enter point: " + p.name + " (area " + p.Area.name + ")");
            return "ok: " + units + " regenerating blueprint(s), " + points + " enter point(s) like '" + filter + "': " + string.Join("; ", lines.ToArray());
        }

        /// <summary>Whether these facts (or facts they add, three levels deep) carry the regeneration buff component.</summary>
        static bool Regenerates(IEnumerable<Kingmaker.Blueprints.Facts.BlueprintUnitFact> facts, int depth)
        {
            if (facts == null || depth > 3) return false;
            foreach (Kingmaker.Blueprints.Facts.BlueprintUnitFact fact in facts)
            {
                if (fact == null || fact.ComponentsArray == null) continue;
                foreach (BlueprintComponent c in fact.ComponentsArray)
                {
                    if (c is Kingmaker.UnitLogic.Buffs.Components.AddEffectRegeneration) return true;
                    var adds = c as Kingmaker.UnitLogic.FactLogic.AddFacts;
                    if (adds != null && Regenerates(adds.Facts, depth + 1)) return true;
                }
            }
            return false;
        }
#endif
        /// <summary>
        /// Pairs units the host has but this machine does not know by id (summons) with unpaired local
        /// units of the same kind standing nearby.
        /// </summary>
        void PairSummons(List<UnitSnapshot> units, Dictionary<string, UnitEntityData> local)
        {
            string area = AreaId;
            if (area != _aliasArea) { _aliasToLocal.Clear(); _aliasToHost.Clear(); _aliasArea = area; }

            // Forget pairs whose local unit has gone.
            foreach (string hostId in _aliasToLocal.Where(kv => !local.ContainsKey(kv.Value.UniqueId) && !ConfirmWaitingToEnter(kv.Value)).Select(kv => kv.Key).ToList())
            {
                _aliasToHost.Remove(_aliasToLocal[hostId].UniqueId);
                _aliasToLocal.Remove(hostId);
            }

            List<UnitSnapshot> strangers = null;
            var hostIds = new HashSet<string>();
            foreach (UnitSnapshot s in units)
            {
                hostIds.Add(s.UnitId);
                if (s.BlueprintGuid != "" && !local.ContainsKey(s.UnitId) && !_aliasToLocal.ContainsKey(s.UnitId))
                    (strangers ?? (strangers = new List<UnitSnapshot>())).Add(s);
            }
            if (strangers == null) return;

            var candidates = new List<UnitEntityData>();
            foreach (UnitEntityData unit in local.Values)
                if (unit.IsInGame && !hostIds.Contains(unit.UniqueId) && !_aliasToHost.ContainsKey(unit.UniqueId)) candidates.Add(unit);

            foreach (UnitSnapshot s in strangers)
            {
                var hostPos = new Vector3(s.X, s.Y, s.Z);
                UnitEntityData best = null;
                float bestDistance = SummonMatchRadius;
                foreach (UnitEntityData candidate in candidates)
                {
                    if (candidate.Blueprint.AssetGuid != s.BlueprintGuid) continue;
                    float distance = (candidate.Position - hostPos).magnitude;
                    if (distance <= bestDistance) { best = candidate; bestDistance = distance; }
                }
                if (best == null) continue;
                candidates.Remove(best);
                _aliasToLocal[s.UnitId] = best;
                _aliasToHost[best.UniqueId] = s.UnitId;
                _paired++;
                Log("Paired host unit " + s.UnitId + " with local " + best.CharacterName + " (" + best.UniqueId + ")");
            }
        }

        /// <summary>
        /// Makes the unit's buffs match the host's. A difference must be seen in two corrections in a row
        /// before it is acted on, so buffs that are merely a moment late here are not added twice.
        /// </summary>

        void MatchBuffs(UnitEntityData unit, UnitSnapshot s, HashSet<string> stillPending)
        {
            var hostBuffs = new Dictionary<string, float>();
            foreach (BuffSnapshot b in s.Buffs) hostBuffs[b.Guid] = b.SecondsLeft;

            var localBuffs = new Dictionary<string, Buff>();
            foreach (Buff buff in unit.Descriptor.Buffs.Enumerable) if (!SkipBuff(buff.Blueprint)) localBuffs[buff.Blueprint.AssetGuid] = buff;
            if (AiOnlyBuffNote != null && !_aiNoteLogged) { _aiNoteLogged = true; Log(AiOnlyBuffNote); }

            foreach (var kv in hostBuffs)
            {
                if (localBuffs.ContainsKey(kv.Key)) continue;
                string key = s.UnitId + "|+" + kv.Key;
                if (!_pendingBuffChanges.Contains(key)) { stillPending.Add(key); continue; }

                BlueprintBuff blueprint = ResourcesLibrary.TryGetBlueprint<BlueprintBuff>(kv.Key);
                if (blueprint == null) { Once("buff?" + kv.Key, "Host has a buff this copy does not know (" + kv.Key + ") on " + unit.CharacterName); continue; }
                if (SkipBuff(blueprint)) continue;
                if (!AuditMayTry(key, "buff " + blueprint.name + " on " + unit.CharacterName + " does not stay when added here; the game removes or refuses it")) continue;
                TimeSpan? duration = kv.Value < 0 ? (TimeSpan?)null : TimeSpan.FromSeconds(Math.Max(1f, kv.Value));
                try { unit.Descriptor.Buffs.AddBuff(blueprint, unit, duration); _buffAdds++; Once("buff+" + blueprint.name, "Copied buff from host (first time for this buff): " + blueprint.name + " on " + unit.CharacterName); }
                catch (Exception ex) { Log("Could not add buff " + blueprint.name + " to " + unit.CharacterName + ": " + ex.Message); }
            }

            foreach (var kv in localBuffs)
            {
                if (hostBuffs.ContainsKey(kv.Key)) continue;
                string key = s.UnitId + "|-" + kv.Key;
                if (!_pendingBuffChanges.Contains(key)) { stillPending.Add(key); continue; }
                if (!AuditMayTry(key, "buff " + kv.Value.Blueprint.name + " on " + unit.CharacterName + " comes back when removed here; the game puts it back")) continue;
                try { kv.Value.Remove(); _buffRemoves++; Once("buff-" + kv.Value.Blueprint.name, "Removed buff the host does not have (first time for this buff): " + kv.Value.Blueprint.name + " on " + unit.CharacterName); }
                catch (Exception ex) { Log("Could not remove buff from " + unit.CharacterName + ": " + ex.Message); }
            }
        }

        // ---------------------------------------------------------------- shared belongings

        public InventoryState GetInventory()
        {
            Player player = Game.Instance.Player;
            var state = new InventoryState { Gold = player.Money };
            UnitEntityData main = player.MainCharacter.Value;
            if (main != null) state.Xp = main.Descriptor.Progression.Experience;
            foreach (ItemEntity item in player.Inventory.Items)
            {
                if (item == null || item.Blueprint == null) continue;
                string guid = item.Blueprint.AssetGuid;
                int n;
                state.Items.TryGetValue(guid, out n);
                state.Items[guid] = n + item.Count;
            }
            return state;
        }

        public void ApplyInventory(InventoryState host, ICollection<string> keepSurplus, bool keepGoldSurplus)
        {
            Player player = Game.Instance.Player;
            InventoryState local = GetInventory();

            foreach (var kv in host.Items)
            {
                int have;
                local.Items.TryGetValue(kv.Key, out have);
                if (have >= kv.Value) continue;
                BlueprintItem blueprint = ResourcesLibrary.TryGetBlueprint<BlueprintItem>(kv.Key);
                if (blueprint != null) { player.Inventory.Add(blueprint, kv.Value - have); Log("Inventory: added " + (kv.Value - have) + " x " + blueprint.name + " to match the host"); }
                else Once("no-bp-" + kv.Key, "Inventory: the host has item " + kv.Key + " that this game cannot find");
            }

            foreach (var kv in local.Items)
            {
                int want;
                host.Items.TryGetValue(kv.Key, out want);
                if (kv.Value <= want || keepSurplus.Contains(kv.Key)) continue;
                // Only take away copies nobody is wearing; a worn extra is sorted out by the equipment sync first.
                int loose = 0;
                BlueprintItem blueprint = null;
                foreach (ItemEntity item in player.Inventory.Items)
                    if (item != null && item.Blueprint != null && item.Blueprint.AssetGuid == kv.Key && item.HoldingSlot == null) { loose += item.Count; blueprint = item.Blueprint; }
                int remove = Math.Min(loose, kv.Value - want);
                if (remove > 0 && blueprint != null) { player.Inventory.Remove(blueprint, remove); Log("Inventory: removed " + remove + " x " + blueprint.name + " (host has " + want + ", here " + kv.Value + ")"); }
                else if (kv.Value > want) Once("worn-surplus-" + kv.Key, "Inventory: " + (kv.Value - want) + " more of " + kv.Key + " here than on the host, but worn, so left alone");
                AuditWornSurplus(kv.Key, kv.Value - want - (remove > 0 && blueprint != null ? remove : 0));
            }
            AuditWornSurplusDone();

            long goldDiff = host.Gold - player.Money;
            if (goldDiff > 0 || (goldDiff < 0 && !keepGoldSurplus)) { player.GainMoney(goldDiff); Log("Gold: changed by " + goldDiff + " to match the host's " + host.Gold); }

            if (host.Xp != local.Xp && local.Xp >= 0)
            {
                // Move every party member by the same amount, written directly. GainPartyExperience would scale it by
                // the experience-rate setting and share it out differently, and so overshoot (seen: 2477 against 2288);
                // and it can never bring a copy that got ahead back down.
                int diff = host.Xp - local.Xp;
                foreach (UnitEntityData member in player.ControllableCharacters)
                {
                    var progression = member.Descriptor.Progression;
                    if (member.Descriptor.IsPet) continue;
                    ExperienceSetter.Invoke(progression, new object[] { Math.Max(0, progression.Experience + diff) });
                }
                Log("Experience: " + (diff > 0 ? "+" : "") + diff + " for each party member to match the host's " + host.Xp);
            }
        }

        static readonly System.Reflection.MethodInfo ExperienceSetter = typeof(UnitProgressionData).GetProperty("Experience").GetSetMethod(true);

        /// <summary>Every pile of loot in the area: containers, dropped loot and the bodies of dead non-party units.</summary>
        static List<ItemsCollection> LootSources()
        {
            var sources = new List<ItemsCollection>();
            foreach (LootComponent container in UnityEngine.Object.FindObjectsOfType<LootComponent>())
                if (container != null && container.Loot != null) sources.Add(container.Loot);

            var party = new HashSet<UnitEntityData>(Game.Instance.Player.ControllableCharacters);
            foreach (UnitEntityData unit in Game.Instance.State.Units)
                if (unit.IsInGame && unit.Descriptor.State.IsDead && !party.Contains(unit) && unit.Descriptor.Inventory != null)
                    sources.Add(unit.Descriptor.Inventory);

            sources.Remove(Game.Instance.Player.Inventory);
            return sources;
        }

        public int TakeLoot(string itemGuid, int count)
        {
            int taken = 0;
            foreach (ItemsCollection source in StashOrderSources(itemGuid, LootSources()))
            {
                if (taken >= count) break;
                // Move the real items (not fresh copies), so charges and enchantments come along.
                foreach (ItemEntity item in source.Items.ToList())
                {
                    if (taken >= count) break;
                    if (item == null || item.Blueprint == null || item.Blueprint.AssetGuid != itemGuid) continue;
                    int move = Math.Min(item.Count, count - taken);
                    source.Transfer(item, move, Game.Instance.Player.Inventory);
                    taken += move;
                }
            }
            return taken;
        }

        /// <summary>
        /// The game names its coin item in two places (BlueprintRoot.CoinItem and SystemMechanics.GoldCoin); both exist
        /// in the game's code. Not yet seen in a running game: that coins lying in loot are stacks of one of these.
        /// If they are not, nothing is taken, the client's gold snaps back, and the coins stay for the host to pick up.
        /// </summary>
        static bool LooksLikeCoins(ItemEntity item)
        {
            BlueprintRoot root = BlueprintRoot.Instance;
            return item.Blueprint == root.CoinItem || item.Blueprint == root.SystemMechanics.GoldCoin;
        }

        public long TakeGold(long amount)
        {
            long taken = 0;
            foreach (ItemsCollection source in LootSources())
            {
                if (taken >= amount) break;
                foreach (ItemEntity item in source.Items.ToList())
                {
                    if (taken >= amount) break;
                    if (item == null || item.Blueprint == null || !LooksLikeCoins(item)) continue;
                    int move = (int)Math.Min(item.Count, amount - taken);
                    source.Remove(item.Blueprint, move);
                    taken += move;
                }
            }
            if (taken > 0) Game.Instance.Player.GainMoney(taken);
            return taken;
        }

        public List<string> GetEquipment(string unitId)
        {
            UnitEntityData unit = FindUnit(unitId);
            if (unit == null) return null;
            var worn = new List<string>();
            foreach (ItemSlot slot in unit.Body.AllSlots)
            {
                ItemEntity item = slot.MaybeItem;
                worn.Add(item != null && item.Blueprint != null ? item.Blueprint.AssetGuid : "");
            }
            return worn;
        }

        public void ApplyEquipment(string unitId, List<string> slots)
        {
            UnitEntityData unit = FindUnit(unitId);
            if (unit == null) return;
            List<ItemSlot> mine = unit.Body.AllSlots.ToList();
            if (mine.Count != slots.Count)
            {
                // Different slot layout: leave it to the next save handoff.
                Once("equip-layout-" + unitId, unit.CharacterName + ": equipment not copied, slot count differs (" + mine.Count + " here, " + slots.Count + " reported)");
                return;
            }

            // Two passes, so an item moving from one slot to another is free before it is needed.
            for (int i = 0; i < mine.Count; i++)
            {
                ItemEntity item = mine[i].MaybeItem;
                string have = item != null && item.Blueprint != null ? item.Blueprint.AssetGuid : "";
                if (have != "" && have != slots[i])
                {
                    Log(unit.CharacterName + ": unequipping " + item.Blueprint.name + " from slot " + i);
                    try { mine[i].RemoveItem(); } catch (Exception ex) { Log("Could not unequip from " + unit.CharacterName + ": " + ex.Message); }
                }
            }
            for (int i = 0; i < mine.Count; i++)
            {
                if (slots[i] == "" || mine[i].MaybeItem != null) continue;
                ItemEntity spare = null;
                foreach (ItemEntity item in Game.Instance.Player.Inventory.Items)
                    if (item != null && item.Blueprint != null && item.Blueprint.AssetGuid == slots[i] && item.HoldingSlot == null) { spare = item; break; }
                if (spare == null)
                {
                    // Not in the shared inventory yet; tried again next second.
                    Once("equip-missing-" + unitId + "-" + i + "-" + slots[i], unit.CharacterName + ": cannot equip " + slots[i] + " in slot " + i + ", no unworn copy in the party inventory here");
                    continue;
                }
                Log(unit.CharacterName + ": equipping " + spare.Blueprint.name + " in slot " + i);
                try
                {
                    mine[i].InsertItem(spare);
                    if (mine[i].MaybeItem != spare) Once("equip-refused-" + unitId + "-" + i + "-" + slots[i], unit.CharacterName + ": the game did not accept " + spare.Blueprint.name + " in slot " + i);
                }
                catch (Exception ex) { Log("Could not equip " + spare.Blueprint.name + " on " + unit.CharacterName + ": " + ex); }
            }
        }

        // ---------------------------------------------------------------- save handoff

        SaveInfo _syncSave;
        bool _saving;
        float _savingSince;
        const float SaveGiveUpSeconds = 45f;

        public int PartyLevelSum
        {
            get
            {
                int sum = 0;
                foreach (UnitEntityData unit in Game.Instance.Player.ControllableCharacters) sum += unit.Descriptor.Progression.CharacterLevel;
                return sum;
            }
        }

        public double GameHours { get { return Game.Instance.TimeController.GameTime.TotalHours; } }

        /// <summary>A save taken mid-fight or mid-conversation does not load to the same place on every machine.</summary>
        bool QuietMoment
        {
            get
            {
                // The game's own rule for when saving is allowed (not in combat, not game over, not in certain modes),
                // plus ours: only from normal play.
                if (!InGame || !Game.Instance.SaveManager.IsSaveAllowed()) return false;
                GameModeType mode = Game.Instance.CurrentMode;
                if (mode == GameModeType.Default || mode == GameModeType.Pause) return true;
#if !COOP_STUBS
                // The world map, while the party stands still: the game saves there itself.
                if (mode == GameModeType.GlobalMap)
                {
                    var rules = Kingmaker.Globalmap.GlobalMapRules.Instance;
                    return rules == null || !rules.PartyInTravel;
                }
#endif
                return false;
            }
        }

        public bool BeginSave()
        {
            if (_saving || !QuietMoment || Game.Instance.SaveManager.CommitInProgress) return false;
            // A fresh save each time (the game writes a new file per manual save anyway). Once it is written, the
            // previous one this session made is removed through the game's own delete, so they do not pile up.
            SaveInfo previous = _syncSave;
            _syncSave = Game.Instance.SaveManager.CreateNewSave("Coop sync");
            SaveInfo made = _syncSave;
            _saving = true;
            _savingSince = Time.realtimeSinceStartup;
            try
            {
                Game.Instance.SaveGame(_syncSave, () =>
                {
                    _saving = false;
                    // In real play the newest few are kept instead (AfterCoopSaveDone); this keeps one in a test folder.
                    if (previous != null && SaveFolderOverride != null)
                    {
                        try { Game.Instance.SaveManager.DeleteSave(previous); }
                        catch (Exception ex) { Log("Could not remove the previous co-op save: " + ex.Message); }
                    }
                    TidyCoopSaves(1);   // ones left behind by earlier sessions
                    LeaveCoopSaveFinished(made);
                });
            }
            catch { _saving = false; _syncSave = null; throw; }
            return true;
        }

        public bool SaveInProgress
        {
            get
            {
                // The game can decline a save without calling back; do not let that block every later save.
                if (_saving && Time.realtimeSinceStartup - _savingSince > SaveGiveUpSeconds)
                {
                    _saving = false;
                    _syncSave = null;
                    Log("The game did not finish the save for the other players; it will be tried again on the next occasion.");
                }
                return _saving || Game.Instance.SaveManager.CommitInProgress;
            }
        }

        public bool LoadSave(string path)
        {
            try
            {
                SaveInfo save = Game.Instance.SaveManager.LoadZipSave(path);
                if (save == null) return false;
                _commandOwners.Clear(); _aliasToLocal.Clear(); _aliasToHost.Clear(); _pendingBuffChanges.Clear();
                _dialogSteps.Clear(); _hostChecks.Clear();   // steps of a conversation from before the load
#if !COOP_STUBS
                _localCutscenes.Clear(); _hostEndedAt.Clear();
#endif
                // From the main menu the game must be entered through the menu's own load path; calling the in-game
                // load there fails with "destination scene is not valid" (seen in the first two-copy test).
                MainMenu menu = UnityEngine.Object.FindObjectOfType<MainMenu>();
#if !COOP_STUBS
                PlayersOwnLoad();   // this load is the mod's own: let it through the client's load block
#endif
                if (menu != null) menu.LoadGame(save);
                else Game.Instance.LoadGame(save);
                return true;
            }
            catch (Exception ex)
            {
                Log("Could not load the host's save automatically: " + ex.Message);
                return false;
            }
        }

        // ---------------------------------------------------------------- keeping players in step

        public string GameVersion
        {
            get
            {
                // Unity's own version string is "UNKNOWN" for this game; the game has its own.
                try { return Kingmaker.GameVersion.GetVersion() ?? ""; }
                catch (Exception) { return Application.version ?? ""; }
            }
        }

        public bool StoryBusy
        {
            get
            {
                GameModeType mode = Game.Instance.CurrentMode;
                return mode == GameModeType.Dialog || mode == GameModeType.Cutscene;
            }
        }

        public List<string> OtherMods
        {
            get
            {
                var mods = new List<string>();
                foreach (UnityModManager.ModEntry mod in UnityModManager.modEntries)
                    if (mod.Active && mod.Info.Id != ModId) mods.Add(mod.Info.Id + " " + mod.Info.Version);
                mods.Sort(StringComparer.Ordinal);
                return mods;
            }
        }

        public static string ModId = "KingmakerCoop";
        bool? _runInBackgroundBefore;

        public void KeepRunningInBackground(bool on)
        {
            if (on)
            {
                if (_runInBackgroundBefore == null) _runInBackgroundBefore = Application.runInBackground;
                Application.runInBackground = true;
            }
            else if (_runInBackgroundBefore != null)
            {
                Application.runInBackground = _runInBackgroundBefore.Value;
                _runInBackgroundBefore = null;
            }
        }

        // ---------------------------------------------------------------- conversations
        //
        // A conversation runs on every copy, driven by the host: the host announces the dialogue it starts and every
        // answer chosen; each client starts the same dialogue and picks the same answers, so the conversation's own
        // effects (flags, quests, items, fights, a vendor's window) happen on every copy and no save is needed
        // afterwards. A client's click on an answer is sent to the host as a request. Skill checks rolled inside a
        // conversation take the host's result. If a client's conversation still ends up somewhere else, the state
        // check after it asks for the host's save, as before.

        public Session Session;

        class DialogStep { public string Kind; public Dictionary<string, string> Values; public float Due, Since = -1; }
        readonly List<DialogStep> _dialogSteps = new List<DialogStep>();
        readonly Queue<bool> _hostChecks = new Queue<bool>();
        float _dialogClock;
        const float DialogStepDelay = 0.4f, DialogStepPatience = 25f;
        public int DialogsMirrored, DialogsOutOfStep, ChecksSent, ChecksForced;

        bool Mirroring { get { return Session != null && Session.Mode != SessionMode.Offline; } }
        static Kingmaker.Controllers.Dialog.DialogController Dialogs { get { return Game.Instance.DialogController; } }
        static string GuidOf(BlueprintScriptableObject blueprint) { return blueprint == null ? "" : blueprint.AssetGuid; }

        static bool IsSystemAnswer(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer answer)
        {
            var root = BlueprintRoot.Instance.Dialog;
            return answer == root.ContinueAnswer || answer == root.ExitAnswer || answer == root.InterchapterContinueAnswer || answer == root.InterchapterExitAnswer;
        }

        /// <summary>Hook: a dialogue is about to start here. False cancels it.</summary>
        public bool OnDialogStart(Kingmaker.DialogSystem.Blueprints.BlueprintDialog dialog, UnitEntityData initiator, UnitEntityData unit, MapObjectView mapObject)
        {
            if (ApplyingRemote || !Mirroring || dialog == null) return true;
            if (Session.HostDecidesOutcomes)   // a joined client; one still joining has no host to wait for
            {
                Log("Conversation '" + dialog.name + "' wanted to start here; waiting for the host to start it");
                return false;
            }
            // The host tells the others once the conversation has really begun (AfterDialogBegan): StartDialog only
            // schedules it, and the game may start it later, or not at all while another one is running.
            return true;
        }

        Kingmaker.DialogSystem.Blueprints.BlueprintDialog _announcedDialog;

        /// <summary>Hook, after DialogController.StartScheduledDialogImmediately: a conversation has begun here.</summary>
        /// <summary>Hook, prefix on GameOverController.Tick: on a joined client the host decides when the game is lost.</summary>
        public bool AllowGameOverCheck()
        {
            if (Session == null || Session.Mode != SessionMode.Client || !Session.Welcomed) return true;
            // A client's party can all be down for a moment between corrections (damage arrives before healing); its own
            // game must not declare the game lost. If the host's game ends, the host's players see it there.
            return false;
        }

        public void AfterDialogBegan()
        {
            if (ApplyingRemote || !Mirroring || Session.Mode != SessionMode.Host) return;
            var d = Dialogs;
            if (d.Dialog == null || d.Dialog == _announcedDialog) return;
            _announcedDialog = d.Dialog;
            var v = new Dictionary<string, string> { { "dialog", d.Dialog.AssetGuid }, { "name", d.Dialog.name } };
            if (d.Initiator != null) v["initiator"] = HostId(d.Initiator);
            if (d.FirstSpeaker != null) v["unit"] = HostId(d.FirstSpeaker);
            if (d.MapObject != null)
            {
                var invariant = System.Globalization.CultureInfo.InvariantCulture;
                Vector3 p = d.MapObject.transform.position;
                v["x"] = p.x.ToString("R", invariant); v["y"] = p.y.ToString("R", invariant); v["z"] = p.z.ToString("R", invariant);
            }
            Log("Conversation '" + d.Dialog.name + "' began; telling the others");
            Session.SendGame("dialog.start", v);
        }

        /// <summary>Hook: an answer is about to be chosen here. False cancels it.</summary>
        public bool OnDialogAnswer(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer answer, UnitEntityData unit)
        {
            if (ApplyingRemote || !Mirroring || answer == null) return true;
            var v = new Dictionary<string, string> { { "answer", answer.AssetGuid }, { "name", answer.name }, { "cue", GuidOf(Dialogs.CurrentCue) } };
            if (unit != null) v["unit"] = HostId(unit);
            if (Session.Mode == SessionMode.Client)
            {
                if (!Session.Welcomed) return true;   // SendGame would drop the request and the answer would be lost
                Session.SendGame("dialog.ask", v);   // the host decides; its answer comes back to everyone
                return false;
            }
            v["answered"] = "1";   // a "dialog.answered" follows once the game has run it (see AfterDialogAnswer)
            Session.SendGame("dialog.answer", v);
            return true;
        }

        /// <summary>Hook: the dialogue is ending here.</summary>
        public void OnDialogStop()
        {
            _announcedDialog = null;
            if (ApplyingRemote || !Mirroring || Session.Mode != SessionMode.Host) return;
            Session.SendGame("dialog.end", new Dictionary<string, string>());
        }

        /// <summary>Hook, before a skill check: inside a mirrored conversation a client takes the host's result.</summary>
        public void BeforeSkillCheck(Kingmaker.RuleSystem.Rules.RuleSkillCheck check)
        {
            if (!Mirroring || Session.Mode != SessionMode.Client || check == null) return;
            if (Game.Instance.CurrentMode != GameModeType.Dialog || _hostChecks.Count == 0) return;
            check.EnsureSuccess = _hostChecks.Dequeue();
            ChecksForced++;
            Log("Skill check " + check.StatType + " in the conversation: taking the host's result (" + (check.EnsureSuccess == true ? "passed" : "failed") + ")");
        }

        /// <summary>Hook, after a skill check: the host tells the others how a check inside a conversation went.</summary>
        public void AfterSkillCheck(Kingmaker.RuleSystem.Rules.RuleSkillCheck check)
        {
            if (!Mirroring || Session.Mode != SessionMode.Host || check == null) return;
            if (Game.Instance.CurrentMode != GameModeType.Dialog) return;
            ChecksSent++;
            Log("Skill check " + check.StatType + " in the conversation " + (check.IsPassed ? "passed" : "failed") + "; telling the others");
            Session.SendGame("dialog.check", new Dictionary<string, string> { { "passed", check.IsPassed ? "1" : "0" }, { "stat", check.StatType.ToString() } });
        }

        /// <summary>Hook, after the game applies a rest to one character: the host tells the others, who apply the same.</summary>
        public void AfterRest(UnitDescriptor unit)
        {
            if (ApplyingRemote || !Mirroring || Session.Mode != SessionMode.Host || unit == null || unit.Unit == null) return;
            if (!ConfirmFirstRest(unit.Unit)) return;
            Session.SendGame("rested", new Dictionary<string, string> { { "unit", HostId(unit.Unit) } });
        }

        int _restsCopied;

        public void OnGameMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic == "rested")
            {
                // Spell slots, ability uses, fatigue and item charges are not part of the host's corrections; a rest resets them.
                if (Session.Mode != SessionMode.Client || !InGame) return;
                UnitEntityData rested = FindUnit(Value(v, "unit"));
                if (rested == null) return;
                ApplyingRemote = true;
                try { Kingmaker.Controllers.Rest.RestController.ApplyRest(rested.Descriptor); }
                finally { ApplyingRemote = false; }
                if (_restsCopied++ == 0) Log("Rest copied from host (first time): " + rested.CharacterName);
                return;
            }
            if (FeedbackMessage(topic, v, fromPlayer)) return;
            if (topic == "trade") { if (Session.Mode == SessionMode.Host) ApplyTrade(v, fromPlayer); return; }
            if (topic.StartsWith("vendor.", StringComparison.Ordinal)) { OnVendorMessage(topic, v, fromPlayer); return; }
#if !COOP_STUBS
            if (topic == "exit") { if (Session.Mode == SessionMode.Host) ApplyExitRequest(v, fromPlayer); return; }
            if (topic == "map.travel") { if (Session.Mode == SessionMode.Host) ApplyMapRequest(v, fromPlayer); return; }
            if (topic == "map.answer") { if (Session.Mode == SessionMode.Client) Log("World map " + Value(v, "kind") + ", the host answered: " + Value(v, "result")); return; }

            if (topic == "exit.answer")
            {
                if (Session.Mode == SessionMode.Client) ConfirmExitAnswer(v);
                return;
            }
#endif
#if !COOP_STUBS
            if (topic == "levelup") { if (Session.Mode == SessionMode.Host) OnLevelUpAsked(v, fromPlayer); return; }
            if (topic == "levelup.done") { if (Session.Mode == SessionMode.Client) OnLevelUpDone(v); return; }
#endif
#if !COOP_STUBS
            if (topic == "summon") { OnHostSummon(v); return; }
#endif
#if !COOP_STUBS
            if (OnGapMessage(topic, v, fromPlayer)) return;
            if (OnPlayersMessage(topic, v, fromPlayer)) return;
            if (OnLocalMessage(topic, v, fromPlayer)) return;
            if (OnPortraitsMessage(topic, v, fromPlayer)) return;
            if (OnStashMessage(topic, v, fromPlayer)) return;
            if (OnTurnsMessage(topic, v, fromPlayer)) return;
            if (OnTrapsMessage(topic, v, fromPlayer)) return;
#endif
            if (!topic.StartsWith("dialog.")) return;

            if (topic == "dialog.ask")
            {
                if (Session.Mode != SessionMode.Host || !InGame) return;
                var answer = ResourcesLibrary.TryGetBlueprint<Kingmaker.DialogSystem.Blueprints.BlueprintAnswer>(Value(v, "answer"));
                var dialogs = Dialogs;
                if (answer == null || dialogs.Dialog == null || GuidOf(dialogs.CurrentCue) != Value(v, "cue") || !(IsSystemAnswer(answer) || dialogs.Answers.Contains(answer)))
                {
                    Log("Answer '" + Value(v, "name") + "' asked for by " + Session.PlayerName(fromPlayer) + " is not available here now; ignored");
                    Session.Refuse(fromPlayer, dialogs.Dialog == null ? "the conversation is over on the host" : "the conversation moved on: that answer is no longer offered on the host");
                    return;
                }
                Log("Answer '" + answer.name + "' chosen by " + Session.PlayerName(fromPlayer));
                dialogs.SelectAnswer(answer, v.ContainsKey("unit") ? FindUnit(v["unit"]) : null);   // goes through the hook, so everyone hears it
                return;
            }

            if (Session.Mode != SessionMode.Client) return;
            // Everything in arrival order. A new conversation's start must not drop the last answers of the previous one
            // (they arrive together and are played 0.4 s later), and that one's end must not drop the new one's checks.
            _dialogSteps.Add(new DialogStep { Kind = topic, Values = v, Due = topic == "dialog.check" ? 0f : _dialogClock + DialogStepDelay });
        }

        /// <summary>Client: move the host's check results at the head of the steps to where BeforeSkillCheck takes them.</summary>
        void TakeHostChecks()
        {
            while (_dialogSteps.Count > 0 && _dialogSteps[0].Kind == "dialog.check")
            {
                _hostChecks.Enqueue(Value(_dialogSteps[0].Values, "passed") == "1");
                _dialogSteps.RemoveAt(0);
            }
        }

        static string Value(Dictionary<string, string> v, string key) { string s; return v.TryGetValue(key, out s) ? s : ""; }

        /// <summary>Client: play the host's conversation steps, each when this copy has reached the same point.</summary>
        void DialogTick(float dt)
        {
            _dialogClock += dt;
            TakeHostChecks();
            if (_dialogSteps.Count == 0 || !InGame) return;
            DialogStep step = _dialogSteps[0];
            if (_dialogClock < step.Due) return;
            if (step.Since < 0) step.Since = _dialogClock;
            var dialogs = Dialogs;
            bool waitedTooLong = _dialogClock - step.Since > DialogStepPatience;

            if (step.Kind == "dialog.start")
            {
                var dialog = ResourcesLibrary.TryGetBlueprint<Kingmaker.DialogSystem.Blueprints.BlueprintDialog>(Value(step.Values, "dialog"));
                if (dialog == null) { Log("Conversation '" + Value(step.Values, "name") + "' is unknown here; skipped"); OutOfStep("unknown dialogue"); return; }
                if (dialogs.Dialog == dialog) { _dialogSteps.RemoveAt(0); return; }
                if (dialogs.Dialog != null && dialogs.Dialog != dialog)
                {
                    // The host has moved on to another conversation, so its previous one is over there.
                    Log("The host started '" + dialog.name + "' while '" + dialogs.Dialog.name + "' is still open here; ending that one");
                    StopLocalDialog();
                    return;   // start on a later tick, once this one has closed
                }
                if (dialogs.Dialog != null || Game.Instance.CurrentMode == GameModeType.Cutscene)
                {
                    if (!waitedTooLong) return;   // something else is on screen; give it time to finish
                    OutOfStep("still busy with something else when '" + dialog.name + "' should start"); return;
                }
                UnitEntityData initiator = step.Values.ContainsKey("initiator") ? FindUnit(step.Values["initiator"]) : null;
                UnitEntityData unit = step.Values.ContainsKey("unit") ? FindUnit(step.Values["unit"]) : null;
                MapObjectView mapObject = null;
                if (step.Values.ContainsKey("x"))
                {
                    var invariant = System.Globalization.CultureInfo.InvariantCulture;
                    var at = new Vector3(float.Parse(step.Values["x"], invariant), float.Parse(step.Values["y"], invariant), float.Parse(step.Values["z"], invariant));
                    float best = 2f;
                    foreach (MapObjectView candidate in UnityEngine.Object.FindObjectsOfType<MapObjectView>())
                    {
                        float d = Vector3.Distance(candidate.transform.position, at);
                        if (d <= best) { best = d; mapObject = candidate; }
                    }
                }
                _dialogSteps.RemoveAt(0);
                TakeHostChecks();   // checks in its first lines
                Log("Conversation '" + dialog.name + "' started by the host; starting it here");
                DialogsMirrored++;
                ApplyingRemote = true;
                try
                {
                    if (mapObject != null) dialogs.StartDialogWithMapObject(dialog, mapObject, null, initiator);
                    else if (unit != null) StartDialogExact.Invoke(dialogs, new object[] { dialog, initiator, unit, null, null });
                    else dialogs.StartDialogWithoutTarget(dialog, null, initiator);
                }
                catch (Exception ex) { Log("Could not start the conversation here: " + (ex.InnerException ?? ex).Message); }
                finally { ApplyingRemote = false; }
                return;
            }

            if (step.Kind == "dialog.answer")
            {
                var answer = ResourcesLibrary.TryGetBlueprint<Kingmaker.DialogSystem.Blueprints.BlueprintAnswer>(Value(step.Values, "answer"));
                bool ready = answer != null && dialogs.Dialog != null && GuidOf(dialogs.CurrentCue) == Value(step.Values, "cue")
                             && (IsSystemAnswer(answer) || dialogs.Answers.Contains(answer));
                if (!ready)
                {
                    if (waitedTooLong) OutOfStep("the host chose '" + Value(step.Values, "name") + "' but this copy never reached that point");
                    return;
                }
                if (WaitForAnswered(step)) return;
                _dialogSteps.RemoveAt(0);
                TakeHostChecks();   // checks this answer leads to
                ApplyingRemote = true;
                try { dialogs.SelectAnswer(answer, step.Values.ContainsKey("unit") ? FindUnit(step.Values["unit"]) : null); }
                catch (Exception ex) { Log("Could not choose '" + answer.name + "' here: " + ex.Message); }
                finally { ApplyingRemote = false; }
                return;
            }

            if (step.Kind == "dialog.end")
            {
                // The exit answer normally ends it here too; only step in if this copy is still talking.
                if (dialogs.Dialog != null && _dialogClock - step.Since < 4f) return;
                _dialogSteps.RemoveAt(0);
                if (dialogs.Dialog != null) { Log("The host's conversation is over; ending it here"); StopLocalDialog(); }
                _hostChecks.Clear();
                return;
            }
            _dialogSteps.RemoveAt(0);
        }

        static readonly System.Reflection.MethodInfo StartDialogExact = typeof(Kingmaker.Controllers.Dialog.DialogController).GetMethod("StartDialog",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);

        void StopLocalDialog()
        {
            ApplyingRemote = true;
            try { Dialogs.StopDialog(); }
            catch (Exception ex) { Log("Could not end the conversation here: " + ex.Message); }
            finally { ApplyingRemote = false; }
        }

        void OutOfStep(string why)
        {
            DialogsOutOfStep++;
            Log("Conversation out of step with the host: " + why + ". Ending it here; the state check will fetch the host's save if needed.");
            // Give up this conversation only: keep a later one the host has started since (no longer cleared on arrival).
            int next = -1;
            for (int i = 1; i < _dialogSteps.Count; i++) if (_dialogSteps[i].Kind == "dialog.start") { next = i; break; }
            if (next > 0) _dialogSteps.RemoveRange(0, next); else _dialogSteps.Clear();
            _hostChecks.Clear();
            if (Dialogs.Dialog != null) StopLocalDialog();
        }

        // ---------------------------------------------------------------- vendors
        //
        // The vendor's window opens on every copy (the conversation that opens it is mirrored). When a client
        // closes a deal, it tells the host what was bought and sold and for how much; the host does the same deal
        // with its own copy of the vendor, and the usual belongings sync then agrees with what the client sees.
        // The host's copy of every vendor's goods is the truth: see region "vendor" (stock sync, refusals).

        /// <summary>Hook: a deal is about to be closed here.</summary>
        public void OnVendorDeal(VendorLogic vendor)
        {
            if (!Mirroring || Session.Mode != SessionMode.Client || vendor == null || !vendor.IsDealPossible) return;
            var v = new Dictionary<string, string>();
            long money = 0;
            var touched = new List<string>();
            foreach (ItemEntity item in vendor.ItemsForBuy)
            {
                if (item == null || item.Blueprint == null) continue;
                Add(v, "buy." + item.Blueprint.AssetGuid, item.Count); touched.Add(item.Blueprint.AssetGuid);
                money -= vendor.GetItemBuyPrice(item) * item.Count;
            }
            foreach (ItemEntity item in vendor.ItemsForSell)
            {
                if (item == null || item.Blueprint == null) continue;
                Add(v, "sell." + item.Blueprint.AssetGuid, item.Count); touched.Add(item.Blueprint.AssetGuid);
                money += vendor.GetItemSellPrice(item) * item.Count;
            }
            if (v.Count == 0) return;
            v["money"] = money.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (vendor.VendorUnit != null) v["vendor"] = HostId(vendor.VendorUnit);
            Log("Deal closed here (" + (v.Count - 1 - (v.ContainsKey("vendor") ? 1 : 0)) + " kind(s) of item, gold " + (money >= 0 ? "+" : "") + money + "); telling the host");
            if (ConfirmHoldDeal(v, touched, money)) return;   // sent from the postfix once the game has made the deal
            Session.SendGame("trade", v);
            Session.NoteLocalTrade(touched);
        }

        static void Add(Dictionary<string, string> v, string key, int count)
        {
            string had; int n = 0;
            if (v.TryGetValue(key, out had)) int.TryParse(had, out n);
            v[key] = (n + count).ToString();
        }

        /// <summary>Host: a client's deal. Checked (stock, belongings, gold) and made in region "vendor".</summary>
        void ApplyTrade(Dictionary<string, string> v, int fromPlayer) { VendorApplyTrade(v, fromPlayer); }

        // ---------------------------------------------------------------- level-ups
        //
        // The level-up window works on a preview copy and, on "done", LevelUpController.Commit() replays the list of
        // choices (LevelUpActions) on the real character. That list is the game's own LevelPlanData, which the game
        // already writes into saves with its JSON settings. A client sends it to the host; the host replays it the
        // way Commit does and tells everyone; the other machines replay it too. Party level sums then agree and no
        // save has to change hands. If the host cannot take it, the client fetches the host's save as before.

        const float LevelUpAnswerSeconds = 30f;

        class PendingLevelUp { public float Deadline; public bool InParty; public string Name; }
        readonly Dictionary<string, PendingLevelUp> _levelUpsAwaitingHost = new Dictionary<string, PendingLevelUp>();

        /// <summary>Client: level-ups made here that the host has not answered yet and that count in the party level sum.</summary>
        int LevelUpsAwaitingHost()
        {
            if (_levelUpsAwaitingHost.Count == 0) return 0;
            float now = Time.realtimeSinceStartup;
            foreach (var kv in _levelUpsAwaitingHost.Where(kv => kv.Value.Deadline <= now).ToList())
            {
                _levelUpsAwaitingHost.Remove(kv.Key);
                Log("The host did not answer the level-up of " + kv.Value.Name + " within " + LevelUpAnswerSeconds + " s; the state check will fetch its save");
            }
            return _levelUpsAwaitingHost.Values.Count(p => p.InParty);
        }

#if !COOP_STUBS
        Kingmaker.UnitLogic.LevelPlanData _commitPlan;
        int _commitLevelBefore;
        bool _commitDropsPlans;

        static readonly System.Reflection.FieldInfo PlanChangedField = typeof(LevelUpController).GetField("m_PlanChanged",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        /// <summary>Hook, before LevelUpController.Commit(): take the plan while LevelUpActions still holds it.</summary>
        public void BeforeLevelUpCommit(LevelUpController levelUp)
        {
            _commitPlan = null;
            if (ApplyingRemote || !Mirroring || levelUp == null || levelUp.AutoCommit) return;   // AutoCommit: Commit() only logs a warning
            if (levelUp.Unit == null || levelUp.Unit.Unit == null || levelUp.State == null) return;
            if (levelUp.State.Mode != LevelUpState.CharBuildMode.LevelUp)
            {
                Log("Character creation or respec committed for " + levelUp.Unit.CharacterName + " (" + levelUp.State.Mode + "); not sent, the state check settles it");
                PlayersAfterRebuild(levelUp.Unit.CharacterName);
                return;
            }
            _commitPlan = levelUp.GetPlan();   // new LevelPlanData(State.NextLevel, LevelUpActions.ToArray())
            _commitLevelBefore = levelUp.Unit.Progression.CharacterLevel;
            // Commit drops all stored level plans (companion auto level-up) when the player changed the suggested plan.
            _commitDropsPlans = PlanChangedField != null && (bool)PlanChangedField.GetValue(levelUp);
        }

        /// <summary>Hook, after LevelUpController.Commit(): tell the host (from a client) or the clients (from the host).</summary>
        public void AfterLevelUpCommit(LevelUpController levelUp)
        {
            Kingmaker.UnitLogic.LevelPlanData plan = _commitPlan;
            _commitPlan = null;
            if (plan == null || levelUp == null || levelUp.Unit == null || levelUp.Unit.Unit == null) return;
            UnitDescriptor unit = levelUp.Unit;
            int after = unit.Progression.CharacterLevel;
            if (after != _commitLevelBefore + 1 || plan.Level != after)
            {
                Log("Level-up of " + unit.CharacterName + " committed but level went " + _commitLevelBefore + " -> " + after + " (plan for " + plan.Level + "); not sent");
                return;
            }
            string json = SerializePlan(plan);
            if (json == null) return;
            var v = new Dictionary<string, string>
            {
                { "unit", HostId(unit.Unit) }, { "name", unit.CharacterName }, { "level", plan.Level.ToString() },
                { "plan", json }, { "dropPlans", _commitDropsPlans ? "1" : "0" }
            };
            if (Session.Mode == SessionMode.Client)
            {
                string token = Guid.NewGuid().ToString("N");
                v["token"] = token;
                bool inParty = Game.Instance.Player.ControllableCharacters.Contains(unit.Unit);
                _levelUpsAwaitingHost[token] = new PendingLevelUp { Deadline = Time.realtimeSinceStartup + LevelUpAnswerSeconds, InParty = inParty, Name = unit.CharacterName };
                Log("Level-up of " + unit.CharacterName + " to " + plan.Level + " (" + plan.Actions.Length + " choice(s), " + json.Length + " bytes); asking the host to apply it");
                Session.SendGame("levelup", v);
            }
            else if (Session.Mode == SessionMode.Host)
            {
                v["ok"] = "1";
                Log("Level-up of " + unit.CharacterName + " to " + plan.Level + " here; telling the others");
                Session.SendGame("levelup.done", v);
            }
        }

        /// <summary>Host: a client levelled one of the characters through its own window.</summary>
        void OnLevelUpAsked(Dictionary<string, string> v, int fromPlayer)
        {
            string name = Value(v, "name");
            string why = null;
            UnitEntityData unit = InGame ? FindCharacter(Value(v, "unit")) : null;
            int level;
            Kingmaker.UnitLogic.LevelPlanData plan = null;
            if (!int.TryParse(Value(v, "level"), out level)) why = "no level in the message";
            else if (!InGame) why = "the host is not in a game";
            else if (unit == null) why = "character not found on the host";
            else if (unit.Descriptor.Progression.CharacterLevel + 1 != level) why = "it is level " + unit.Descriptor.Progression.CharacterLevel + " on the host";
            else if (LevelUpWindowOpenFor(unit)) why = "the host has the level-up window open for this character";
            else if (!LevelUpController.CanLevelUp(unit.Descriptor)) why = "the game does not allow a level-up on the host now (combat, death, or not enough experience)";
            else if ((plan = DeserializePlan(Value(v, "plan"))) == null || plan.Level != level) why = "the choices could not be read on the host";

            int skipped = 0;
            if (why == null)
            {
                skipped = ApplyLevelPlan(unit.Descriptor, plan, Value(v, "dropPlans") == "1");
                if (unit.Descriptor.Progression.CharacterLevel != level) why = "the game did not take the level on the host (" + skipped + " choice(s) refused)";
            }

            var answer = new Dictionary<string, string>(v);   // same unit, level and plan, so the other clients can replay it
            answer["ok"] = why == null ? "1" : "0";
            answer["skipped"] = skipped.ToString();
            if (why != null) answer["why"] = why;
            Log("Level-up of " + name + " to " + level + " from " + Session.PlayerName(fromPlayer) + ": " + (why == null ? "applied" + (skipped > 0 ? ", " + skipped + " choice(s) refused by the game" : "") : "refused, " + why));
            Session.SendGame("levelup.done", answer);
        }

        /// <summary>Client: the host's answer to a level-up (ours or someone else's), or a level-up the host made itself.</summary>
        void OnLevelUpDone(Dictionary<string, string> v)
        {
            string token = Value(v, "token");
            bool ok = Value(v, "ok") == "1";
            PendingLevelUp mine;
            if (token != "" && _levelUpsAwaitingHost.TryGetValue(token, out mine))
            {
                _levelUpsAwaitingHost.Remove(token);
                if (ok)
                {
                    Log("The host applied the level-up of " + mine.Name + (Value(v, "skipped") != "0" ? " (" + Value(v, "skipped") + " choice(s) refused there; asking for its save)" : ""));
                    if (Value(v, "skipped") != "0") Session.RequestResync();   // the level matches but some pick differs: take the host's version
                }
                else
                {
                    Log("The host refused the level-up of " + mine.Name + ": " + Value(v, "why") + ". Loading the host's save; the choices made here are lost.");
                    Session.RequestResync();
                }
                return;
            }
            if (!ok || !InGame) return;

            // Someone else's level-up (the host's own, or another client's that the host accepted): replay it here.
            UnitEntityData unit = FindCharacter(Value(v, "unit"));
            int level;
            if (unit == null || !int.TryParse(Value(v, "level"), out level)) return;
            int here = unit.Descriptor.Progression.CharacterLevel;
            if (here + 1 != level) { if (here < level) Log("Level-up of " + unit.CharacterName + " to " + level + " from the host: it is level " + here + " here; left to the state check"); return; }
            if (LevelUpWindowOpenFor(unit)) { Log("Level-up of " + unit.CharacterName + " from the host while the level-up window is open for it here; left to the state check"); return; }
            Kingmaker.UnitLogic.LevelPlanData plan = DeserializePlan(Value(v, "plan"));
            if (plan == null || plan.Level != level) return;
            int skipped = ApplyLevelPlan(unit.Descriptor, plan, Value(v, "dropPlans") == "1");
            Log("Level-up of " + unit.CharacterName + " to " + level + " copied from the host" + (skipped > 0 ? "; " + skipped + " choice(s) refused here" : "")
                + (unit.Descriptor.Progression.CharacterLevel != level ? "; the level did not take, the state check will fetch the host's save" : ""));
        }

        /// <summary>
        /// Replays a level plan on the real character, the way LevelUpController.Commit() does after the window:
        /// importable-companion record, ApplyLevelup (fresh LevelUpState; Check, Apply, OnApplyAction per action;
        /// ReapplyFeaturesOnLevelUp; UpdateAllSlotsSize(true) per spellbook), TurnOff(false)/TurnOn(),
        /// UpdateClassEquipment(), and DropLevelPlans() when the player had changed a suggested plan.
        /// Returns how many actions the game refused (Check false); Commit skips those the same way.
        /// </summary>
        int ApplyLevelPlan(UnitDescriptor unit, Kingmaker.UnitLogic.LevelPlanData plan, bool dropPlans)
        {
            int skipped = 0;
            ApplyingRemote = true;
            try
            {
                // Commit adds the plan to UnitPartImportableCompanion.Levels (DLC dungeon companions). That part is internal.
                object imported = ImportableCompanionGet == null ? null : ImportableCompanionGet.Invoke(unit, null);
                var levels = imported == null || ImportableCompanionLevels == null ? null : ImportableCompanionLevels.GetValue(imported) as List<Kingmaker.UnitLogic.LevelPlanData>;
                if (levels != null) levels.Add(plan);
                var state = new LevelUpState(unit, LevelUpState.CharBuildMode.LevelUp);
                foreach (Kingmaker.UnitLogic.Class.LevelUp.Actions.ILevelUpAction action in plan.Actions)
                {
                    if (action == null || !action.Check(state, unit))
                    {
                        skipped++;
                        Log("Level-up of " + unit.CharacterName + ": the game refused " + (action == null ? "an unreadable choice" : action.GetType().Name));
                        continue;
                    }
                    action.Apply(state, unit);
                    state.OnApplyAction();
                }
                unit.Progression.ReapplyFeaturesOnLevelUp();
                foreach (Kingmaker.UnitLogic.Spellbook book in unit.Spellbooks) book.UpdateAllSlotsSize(true);
                unit.TurnOff(false);
                unit.TurnOn();
                if (unit.Unit.View != null) unit.Unit.View.UpdateClassEquipment();
                if (dropPlans) unit.Progression.DropLevelPlans();
            }
            finally { ApplyingRemote = false; }
            return skipped;
        }

        static readonly Type ImportableCompanionType = typeof(UnitDescriptor).Assembly.GetType("Kingmaker.Dungeon.Units.UnitPartImportableCompanion");
        static readonly System.Reflection.MethodInfo ImportableCompanionGet = ImportableCompanionType == null ? null
            : typeof(UnitDescriptor).GetMethod("Get", Type.EmptyTypes).MakeGenericMethod(ImportableCompanionType);
        static readonly System.Reflection.FieldInfo ImportableCompanionLevels = ImportableCompanionType == null ? null : ImportableCompanionType.GetField("Levels");

        /// <summary>The level-up window is showing for this character on this machine.</summary>
        static bool LevelUpWindowOpenFor(UnitEntityData unit)
        {
            var window = Game.Instance.UI.CharacterBuildController;
            return window != null && window.IsShow && window.Unit == unit.Descriptor;
        }

        /// <summary>Any character the player has (the party, the camp, the capital), then any unit in the area.</summary>
        UnitEntityData FindCharacter(string uniqueId)
        {
            foreach (UnitEntityData unit in Game.Instance.Player.AllCharacters)
                if (unit != null && unit.UniqueId == uniqueId) return unit;
            return FindUnit(uniqueId);
        }

        /// <summary>The game's own save settings: blueprints as guids, actions with "$type", FeatureParam included.</summary>
        string SerializePlan(Kingmaker.UnitLogic.LevelPlanData plan)
        {
            try
            {
                var serializer = Newtonsoft.Json.JsonSerializer.Create(Kingmaker.EntitySystem.Persistence.JsonUtility.DefaultJsonSettings.DefaultSettings);
                using (var writer = new StringWriter(System.Globalization.CultureInfo.InvariantCulture))
                {
                    serializer.Serialize(writer, plan, typeof(Kingmaker.UnitLogic.LevelPlanData));
                    return writer.ToString();
                }
            }
            catch (Exception ex) { Log("Could not write the level-up choices: " + ex.Message); return null; }
        }

        Kingmaker.UnitLogic.LevelPlanData DeserializePlan(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try
            {
                var serializer = Newtonsoft.Json.JsonSerializer.Create(Kingmaker.EntitySystem.Persistence.JsonUtility.DefaultJsonSettings.DefaultSettings);
                var plan = serializer.Deserialize(new Newtonsoft.Json.JsonTextReader(new StringReader(json)), typeof(Kingmaker.UnitLogic.LevelPlanData)) as Kingmaker.UnitLogic.LevelPlanData;
                if (plan == null || plan.Actions == null) return null;
                plan.PostLoad();   // SelectFeature.PostLoad finds its Item again from Selection.Items (feature + param)
                return plan;
            }
            catch (Exception ex) { Log("Could not read the level-up choices: " + ex.Message); return null; }
        }
#endif

        // ---------------------------------------------------------------- saves: own folder, tidy up

        /// <summary>
        /// Point the game at another folder for saves (a test copy should not write into the real saves).
        /// If the new folder has no saves yet, the newest co-op save is copied over so there is something to load.
        /// </summary>
        public string UseSaveFolder(string folder, string usual)
        {
            Directory.CreateDirectory(folder);
            int copied = 0;
            if (Directory.GetFiles(folder, "*.zks").Length == 0 && Directory.Exists(usual) && Path.GetFullPath(usual) != Path.GetFullPath(folder))
            {
                FileInfo newest = new DirectoryInfo(usual).GetFiles("*Coop_sync*.zks").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault();
                if (newest != null) { File.Copy(newest.FullName, Path.Combine(folder, newest.Name), false); copied = 1; }
            }
            // The game keeps the path in SaveManager.m_SavePath and sets it back to the usual folder at the start of
            // every list refresh (UpdateSaveListAsync); the refresh itself (UpdateSaveListTask) then reads the field.
            // Hooks on those two put this folder back each time; see ForceSavePath. A new save's own place is set in
            // PrepareSave from the usual folder again; MoveNewSave corrects that.
            SaveFolderOverride = Path.GetFullPath(folder);
            ForceSavePath(Game.Instance.SaveManager);
            _syncSave = null;
            Game.Instance.SaveManager.UpdateSaveListIfNeeded(true);
            return "saves go to " + folder + (copied > 0 ? " (copied the newest co-op save there)" : "");
        }

        public static string SaveFolderOverride;
        static readonly System.Reflection.FieldInfo SavePathField = typeof(SaveManager).GetField("m_SavePath", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        /// <summary>Hooked after UpdateSaveListAsync and before UpdateSaveListTask, and called once when the folder is chosen.</summary>
        public static void ForceSavePath(SaveManager manager)
        {
            if (SaveFolderOverride != null && manager != null && SavePathField != null) SavePathField.SetValue(manager, SaveFolderOverride);
        }

#if !COOP_STUBS
        // ---------------------------------------------------------------- area exits clicked by a client
        //
        // Leaving an area is the host's to do: its area change is followed by a save for everyone. A client's click on
        // an exit used to do nothing (the order was not relayed). Now it is sent to the host as a request naming the
        // exit, and the host starts the same walk to that exit for the whole party, as its own click would.

        /// <summary>The same steps as a click on an exit (AreaTransitionController.StartAreaTransition), minus the UI.</summary>
        string StartExit(AreaTransition exit)
        {
            if (Game.Instance.Player.IsInCombat) return "fail: the party is in combat";
            if (Kingmaker.UI.MapObjectOvertip.AreaTransitionController.CanNotMove(exit, false)) return "fail: the party is too heavily loaded to leave for the world map";
            Vector3 at = exit.transform.position;
            List<UnitEntityData> walkers = Game.Instance.Player.GetPartyCharactersForGroupCommand(at, true);
            if (walkers.Count == 0) return "fail: no party member can walk to the exit";
            var group = new AreaTransitionGroupCommand(walkers, exit);
            Vector3 spot = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(at, 1.5f);
            foreach (UnitEntityData walker in walkers)
                Kingmaker.UI.MapObjectOvertip.AreaTransitionController.RunUnitTransitionCommand(group, walker, spot, null);
            return walkers.Count + " party member(s) ordered to walk";
        }

        float _lastExitAsk = -100f;
        AreaTransition _pendingExit;

        /// <summary>Client: an order to use an exit. Sends one request to the host (per click) and cancels it here.</summary>
        bool RelayExit(UnitCommand cmd)
        {
            var transition = cmd as UnitAreaTransition;
            if (transition == null) return false;
            AreaTransition exit = transition.AreaTransition;
            // A click makes one order per party member; ask once.
            if (exit != null && Time.realtimeSinceStartup - _lastExitAsk > 2f)
            {
                _lastExitAsk = Time.realtimeSinceStartup;
                var invariant = System.Globalization.CultureInfo.InvariantCulture;
                Vector3 p = exit.transform.position;
                var v = new Dictionary<string, string>
                {
                    { "id", exit.MapObject != null ? exit.MapObject.UniqueId : "" },
                    { "x", p.x.ToString("R", invariant) }, { "y", p.y.ToString("R", invariant) }, { "z", p.z.ToString("R", invariant) },
                    { "to", exit.AreaEnterPoint != null ? exit.AreaEnterPoint.AssetGuid : "" },
                    { "name", exit.AreaEnterPoint != null ? exit.AreaEnterPoint.name : exit.name }
                };
                Log("Exit to '" + v["name"] + "' clicked here; asking the host to lead the party there");
                Session.SendGame("exit", v);
            }
            return true;
        }

        void ApplyExitRequest(Dictionary<string, string> v, int fromPlayer)
        {
            if (!InGame || PlayersRefuseExit(fromPlayer)) return;
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            Vector3 at = new Vector3(float.Parse(Value(v, "x"), invariant), float.Parse(Value(v, "y"), invariant), float.Parse(Value(v, "z"), invariant));
            AreaTransition best = null;
            float bestDistance = 3f;
            foreach (AreaTransition exit in UnityEngine.Object.FindObjectsOfType<AreaTransition>())
            {
                if (exit == null || !exit.isActiveAndEnabled || exit.MapObject == null || !exit.MapObject.IsInGame) continue;
                // The same object on both machines: same scene id, or failing that the same place and destination.
                if (exit.MapObject.UniqueId == Value(v, "id") && Value(v, "id") != "") { best = exit; break; }
                float d = Vector3.Distance(exit.transform.position, at);
                if (d <= bestDistance && (exit.AreaEnterPoint == null || exit.AreaEnterPoint.AssetGuid == Value(v, "to"))) { best = exit; bestDistance = d; }
            }
            if (best == null) { Log("Exit asked for by " + Session.PlayerName(fromPlayer) + " ('" + Value(v, "name") + "') is not usable here; ignored"); Session.Refuse(fromPlayer, "that exit cannot be used on the host right now"); return; }
            string result = ConfirmExitNote(StartExit(best));
            FeedbackAnswerFailed(fromPlayer, "exit", result);
            Log("Exit to '" + Value(v, "name") + "' asked for by " + Session.PlayerName(fromPlayer) + ": " + result);
            _pendingExit = best;
            // When the party reaches the exit, the host's game may first show the "trophies left" window (loot still
            // lying in the area). That choice is the host's; tell the others why nothing happens yet.
            bool lootLeft = false;
            try { lootLeft = !best.SuppressLoot && Kingmaker.Utility.MassLootHelper.CanLootZone(); } catch (Exception) { }
            Session.SendGame("exit.answer", new Dictionary<string, string> { { "result", result }, { "loot", lootLeft ? "1" : "0" } });
        }
#endif

#if !COOP_STUBS
        // ---------------------------------------------------------------- the world map, clicked on a client
        //
        // Travel on the world map moves the game clock and rolls encounters (MapMovementController.Tick and
        // RandomEncountersController.RollTravelEncounter only do anything while GlobalMapRules.PartyInTravel). So only
        // the host travels. A client's click is cancelled here and sent to the host as "map.travel", naming the target
        // by blueprint guid; the host makes the same call its own click would. The client's pawn stays where it is;
        // when the host stops, the state check (story.hours) makes the client load the host's world-map save.

        float _lastMapAsk = -100f;
        string _lastMapAskKey = "";

        static string MapPositionText(Kingmaker.Globalmap.State.MapPosition pos, Dictionary<string, string> v)
        {
            if (pos == null) return "";
            v["loc"] = GuidOf(pos.Location);
            v["edge"] = GuidOf(pos.Edge);
            v["edgePos"] = pos.EdgePosition.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            return pos.Location != null ? pos.Location.name : pos.Edge != null ? pos.Edge.name + "@" + v["edgePos"] : "?";
        }

        static Kingmaker.Globalmap.State.MapPosition MapPositionFrom(Dictionary<string, string> v)
        {
            var location = ResourcesLibrary.TryGetBlueprint<Kingmaker.Globalmap.Blueprints.BlueprintLocation>(Value(v, "loc"));
            if (location != null) return new Kingmaker.Globalmap.State.MapPosition(location);
            var edge = ResourcesLibrary.TryGetBlueprint<Kingmaker.Globalmap.Blueprints.BlueprintMapEdge>(Value(v, "edge"));
            float at;
            if (edge != null && float.TryParse(Value(v, "edgePos"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out at))
                return new Kingmaker.Globalmap.State.MapPosition(edge, at);
            return null;
        }

        /// <summary>Hook: a world-map click. On a client: sends it to the host and returns false (cancelled here).</summary>
        public bool OnMapClick(string kind, Kingmaker.Globalmap.GlobalMapLocation location, Kingmaker.Globalmap.State.MapPosition pos, Kingmaker.Globalmap.State.LocationData data = null)
        {
            if (ApplyingRemote || Session == null || !Session.HostDecidesOutcomes) return true;
            var v = new Dictionary<string, string> { { "kind", kind } };
            string what = kind;
            if (location != null) { v["loc"] = GuidOf(location.Blueprint); what += " " + (location.Blueprint != null ? location.Blueprint.name : "?"); }
            if (pos != null) what += " " + MapPositionText(pos, v);
            if (data != null) { v["loc"] = GuidOf(data.Blueprint); what += " " + (data.Blueprint != null ? data.Blueprint.name : "?"); }
            AskHostOnMap(v, what);
            return false;
        }

        /// <summary>Hook: a click on a direction marker (a point on a road). Sent as its map position.</summary>
        public bool OnMapMarker(Kingmaker.Globalmap.GlobalMapUiDirectionMarker marker)
        {
            if (ApplyingRemote || Session == null || !Session.HostDecidesOutcomes) return true;
            if (marker == null) return false;
            var v = new Dictionary<string, string> { { "kind", "marker" } };
            string what = "marker " + MapPositionText(marker.Position, v);
            if (marker.DirectionLocation != null) v["dir"] = GuidOf(marker.DirectionLocation.Blueprint);
            AskHostOnMap(v, what);
            return false;
        }

        static readonly System.Reflection.FieldInfo TeleportDestination = typeof(Kingmaker.UI.GlobalMap.Teleport.TeleportModel).GetField("m_Destination", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

        /// <summary>Hook: the teleport-circle window's Go. The destination is a private field of the model.</summary>
        public bool OnMapTeleport(Kingmaker.UI.GlobalMap.Teleport.TeleportModel model)
        {
            if (ApplyingRemote || Session == null || !Session.HostDecidesOutcomes) return true;
            var destination = TeleportDestination == null ? null : TeleportDestination.GetValue(model) as Kingmaker.Globalmap.GlobalMapLocation;
            if (destination == null) return false;
            AskHostOnMap(new Dictionary<string, string> { { "kind", "teleport" }, { "loc", GuidOf(destination.Blueprint) } }, "teleport to " + destination.Blueprint.name);
            return false;
        }

        void AskHostOnMap(Dictionary<string, string> v, string what)
        {
            // One click can reach two hooks (OnBreak from a key and the button); ask once per second for the same thing.
            string key = string.Join("|", v.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value).ToArray());
            if (key == _lastMapAskKey && Time.realtimeSinceStartup - _lastMapAsk < 1f) return;
            _lastMapAsk = Time.realtimeSinceStartup; _lastMapAskKey = key;
            Log("World map: " + what + " clicked here; the host leads travel, asking the host");
            Session.SendGame("map.travel", v);
        }

        /// <summary>Host: why the party cannot be moved on the world map right now, or null.</summary>
        static string MapBusy(Kingmaker.Globalmap.GlobalMapRules rules, bool encounterAllowed)
        {
            Game game = Game.Instance;
            string paused = ConfirmMapPaused();
            if (paused != null) return paused;
            if (game.CurrentMode != GameModeType.GlobalMap) return "the host is not on the world map (" + game.CurrentMode + ")";
            if (rules == null) return "the world map is not ready";
            if (game.CutsceneLock) return "a cutscene is running";
            if (game.DialogController.Dialog != null) return "a conversation is running";
            if (!encounterAllowed && Kingmaker.Globalmap.GlobalMapRules.State.CurrentEncounterData != null) return "an encounter is waiting for the host";
            if (rules.PathsVisual != null && rules.PathsVisual.LockControls) return "the map controls are locked";
            return null;
        }

        void ApplyMapRequest(Dictionary<string, string> v, int fromPlayer)
        {
            var rules = Kingmaker.Globalmap.GlobalMapRules.Instance;
            string kind = Value(v, "kind");
            string result = MapBusy(rules, kind == "encounter");
            if (result == null) result = DoMapRequest(rules, kind, v);
            Log("World map " + kind + " asked for by " + Session.PlayerName(fromPlayer) + ": " + result);
            FeedbackAnswerFailed(fromPlayer, "world map", result);
            Session.SendGame("map.answer", new Dictionary<string, string> { { "kind", kind }, { "result", result } });
        }

        /// <summary>Host: the same calls the host's own clicks end in (GlobalMapMessageBox.Accept, the marker, the compass, the buttons).</summary>
        static string DoMapRequest(Kingmaker.Globalmap.GlobalMapRules rules, string kind, Dictionary<string, string> v)
        {
            var state = Kingmaker.Globalmap.GlobalMapRules.State;
            var blueprint = ResourcesLibrary.TryGetBlueprint<Kingmaker.Globalmap.Blueprints.BlueprintLocation>(Value(v, "loc"));
            var location = blueprint == null ? null : rules.GetLocationObject(blueprint);
            switch (kind)
            {
                case "location":
                    if (location == null) return "fail: no such location here";
                    if (!location.Data.EdgesOpened) return "fail: no known road to " + blueprint.name;   // the message box's own rule
                    if (blueprint == state.PartyLocation) return "fail: the party is already there";
                    rules.GoToLocationRevealed(location);
                    return rules.PartyInTravel ? "travelling to " + blueprint.name : "fail: no path to " + blueprint.name;
                case "direction":
                    if (location == null) return "fail: no such location here";
                    rules.TravelByDirection(location);
                    return rules.PartyInTravel ? "travelling towards " + blueprint.name : "fail: cannot head that way";
                case "marker":
                case "position":
                {
                    var pos = MapPositionFrom(v);
                    if (pos == null) return "fail: unknown map position";
                    if (kind == "marker")
                        foreach (var marker in UnityEngine.Object.FindObjectsOfType<Kingmaker.Globalmap.GlobalMapUiDirectionMarker>())
                            if (marker != null && marker.Position != null && marker.Position.IsSame(pos)) { rules.GoToMarker(marker); return rules.PartyInTravel ? "travelling to the marker" : "fail: no path to the marker"; }
                    rules.TravelToMapPosition(pos);
                    return rules.PartyInTravel ? "travelling to the position" : "fail: no path to the position";
                }
                case "break":
                    rules.OnBreak();   // the game's own toggle: stops a walking party, resumes a stopped journey
                    return rules.PartyInTravel ? "travel resumed" : "travel paused";
                case "stop":
                    if (state.TravelData != null && state.TravelData.Walking) state.TravelData.Stop();
                    return "travel paused";
                case "enter":
                    if (rules.PartyInTravel) return "fail: the party is travelling";
                    if (state.PartyLocation == null) return "fail: the party is not at a location";
                    if (blueprint != null && blueprint != state.PartyLocation) return "fail: the host's party is at " + state.PartyLocation.name;
                    rules.EnterLocation();
                    return "entering " + state.PartyLocation.name;
                case "encounter":
                    if (state.CurrentEncounterData == null) return "fail: no encounter is waiting";
                    rules.EnterEncounter();
                    return "entering the encounter";
                case "teleport":
                    if (location == null) return "fail: no such location here";
                    if (!rules.Teleport.CanTeleportSomewhere(location)) return "fail: cannot teleport to " + blueprint.name;
                    rules.Teleport.SetDestination(location);
                    rules.Teleport.Go();
                    return "teleported to " + blueprint.name;
                case "claim":
                    if (location == null || blueprint != state.PartyLocation) return "fail: the host's party is not at that resource";
                    if (location.Data.Resource != Kingmaker.Globalmap.State.LocationData.ResourceStateType.CanClaim) return "fail: the resource cannot be claimed (" + location.Data.Resource + ")";
                    location.Data.ClaimResource();
                    return "claimed " + blueprint.name;
            }
            return "fail: unknown request " + kind;
        }

        // ---------------------------------------------------------------- the kingdom, on a client
        //
        // Kingdom management is the host's. On a client the methods a kingdom-screen click commits through are
        // cancelled with a log line. Some of them are also run by the story (KingdomActionFillSettlement,
        // KingdomActionImproveSettlement, KingdomActionRemoveEvent) or by the kingdom's own day
        // (AutoAssignLeaders); those are cancelled only while the kingdom screens are open ("screen" hooks).
        // The host's changes reach clients through story.kingdom in the state check and the host's save.

        float _lastKingdomRefusal = -100f;
        public int KingdomActionsCancelled;

        static bool KingdomScreenOpen
        {
            get { GameModeType mode = Game.Instance.CurrentMode; return mode == GameModeType.Kingdom || mode == GameModeType.KingdomSettlement; }
        }

        /// <summary>Hook: a kingdom action is about to be committed here. False cancels it.</summary>
        public bool OnKingdomAction(System.Reflection.MethodBase method, bool onlyOnScreen)
        {
            if (ApplyingRemote || Session == null || Session.Mode == SessionMode.Offline) return true;
            if (Session.Mode == SessionMode.Host)
            {
                // Tell the others at once that the kingdom changed (they compare story.kingdom and load the host's save).
                Session.MarkStoryChanged();
                return true;
            }
            if (!Session.HostDecidesOutcomes) return true;
            if (onlyOnScreen && !KingdomScreenOpen) return true;
            KingdomActionsCancelled++;
            string name = method == null ? "?" : method.DeclaringType.Name + "." + method.Name;
            if (Time.realtimeSinceStartup - _lastKingdomRefusal > 2f)
            {
                _lastKingdomRefusal = Time.realtimeSinceStartup;
                Log("Kingdom: " + name + " cancelled here; only the host manages the kingdom (its changes arrive with its save)");
            }
            return false;
        }

        /// <summary>
        /// A fingerprint of what kingdom actions change. Not the day: each copy runs its own clock (up to an hour apart),
        /// so a day boundary would differ for a moment; the day is sent apart, outside story.*.
        /// </summary>
        string KingdomPrint()
        {
            var k = Kingmaker.Kingdom.KingdomState.Instance;
            if (k == null) return "none";
            var parts = new List<string>
            {
                "founded=" + Kingmaker.Kingdom.KingdomState.Founded, "turn=" + k.CurrentTurn, "bp=" + k.BuildPoints,
                "unrest=" + k.Unrest, "name=" + k.KingdomName, "resources=" + k.Resources.Count, "finished=" + k.FinishedEvents.Count
            };
            foreach (var leader in k.Leaders)
                parts.Add("leader." + leader.Type + "=" + (leader.LeaderSelection == null || leader.LeaderSelection.Empty ? "" : GuidOf(leader.LeaderSelection.Blueprint)));
            var events = new List<string>();
            foreach (var e in k.ActiveEvents)
            {
                var t = e.AssociatedTask;
                events.Add(GuidOf(e.EventBlueprint) + "@" + (e.Region != null ? GuidOf(e.Region.Blueprint) : "") + ":" + e.StartedOn
                    + (t == null ? "" : ":" + t.IsStarted + ":" + (t.AssignedLeader != null ? t.AssignedLeader.Type.ToString() : "")));
            }
            foreach (var t in k.ActiveTasks)
                if (!(t is Kingmaker.Kingdom.Tasks.KingdomTaskEvent))
                    events.Add(t.GetType().Name + "@" + (t.Region != null ? GuidOf(t.Region.Blueprint) : "") + ":" + t.StartedOn + ":" + t.IsStarted + ":" + (t.AssignedLeader != null ? t.AssignedLeader.Type.ToString() : ""));
            events.Sort(StringComparer.Ordinal);
            parts.Add("events=" + events.Count + ":" + Fingerprint(events));
            var regions = new List<string>();
            foreach (var r in k.Regions)
            {
                string s = GuidOf(r.Blueprint) + ":" + (r.IsClaimed ? "c" : "") + (r.IsUpgraded ? "u" : "");
                if (r.Settlement != null)
                    s += ":" + r.Settlement.Level + ":" + Fingerprint(r.Settlement.Buildings.Select(b => GuidOf(b.Blueprint) + (b.IsFinished ? "" : "*")).OrderBy(x => x, StringComparer.Ordinal));
                regions.Add(s);
            }
            regions.Sort(StringComparer.Ordinal);
            parts.Add("regions=" + regions.Count + ":" + Fingerprint(regions));
            return AuditKingdomText(parts);   // readable, so a difference says which part
        }
#endif

        /// <summary>Hooked after SaveManager.PrepareSave, which gives a new save its place under the usual folder directly.</summary>
        public static void MoveNewSave(SaveInfo save)
        {
            if (SaveFolderOverride == null || save == null || string.IsNullOrEmpty(save.FolderName)) return;
            string usual = Path.Combine(Kingmaker.Utility.ApplicationPaths.persistentDataPath, SaveManager.SaveFolderName);
            if (!save.FolderName.StartsWith(usual, StringComparison.Ordinal)) return;
            save.FolderName = SaveFolderOverride + save.FolderName.Substring(usual.Length);
#if !COOP_STUBS
            // PrepareSave already made the writer from the usual path, and the save thread writes through it: it first
            // deletes any file of that name in the usual folder (ZipSaver.Clear) and, for a new save, leaves the file
            // there. Give the writer the new place too.
            // ZipSaver (the only kind PrepareSave makes in 2.1.7b) is internal; its constructor takes the path.
            if (save.Saver != null) save.Saver = (ISaver)Activator.CreateInstance(save.Saver.GetType(), save.FolderName);
#endif
        }

        /// <summary>Remove this mod's older saves, keeping the newest few. Only saves named "Coop sync" are touched.</summary>
        void TidyCoopSaves(int keep)
        {
            try
            {
                var manager = Game.Instance.SaveManager;
                manager.UpdateSaveListIfNeeded(false);
                var mine = new List<SaveInfo>();
                // Never in the game's usual saves folder: only in a folder this copy was explicitly given.
                if (SaveFolderOverride == null) return;
                string folder = Path.GetFullPath(SaveFolderOverride);
                foreach (SaveInfo save in manager)
                {
                    if (save == null || save == _syncSave || save.Name == null || !save.Name.StartsWith("Coop sync")) continue;
                    // Only in the folder in use now: the list can still hold entries from a folder used before.
                    if (string.IsNullOrEmpty(save.FolderName) || !Path.GetFullPath(save.FolderName).StartsWith(folder, StringComparison.Ordinal)) continue;
                    mine.Add(save);
                }
                foreach (SaveInfo old in mine.OrderByDescending(s => s.SystemSaveTime).Skip(keep))
                {
                    Log("Removing old co-op save '" + old.Name + "' from " + old.SystemSaveTime.ToString("yyyy-MM-dd HH:mm"));
                    manager.DeleteSave(old);
                }
            }
            catch (Exception ex) { Log("Could not tidy old co-op saves: " + ex.Message); }
        }

        // ---------------------------------------------------------------- test bot

        public bool Stuck { get { return InGame && Game.Instance.CurrentMode == GameModeType.GameOver; } }

        public bool AtMainMenu
        {
            get { return !LoadingProcess.Instance.IsLoadingInProcess && UnityEngine.Object.FindObjectOfType<MainMenu>() != null; }
        }

        /// <summary>Loads the newest save this mod made for the other players (file name contains "Coop_sync").</summary>
        public string LoadLatestCoopSave()
        {
            var dir = new DirectoryInfo(SaveFolder);
            FileInfo newest = dir.Exists ? dir.GetFiles("*Coop_sync*.zks").OrderByDescending(f => f.LastWriteTimeUtc).FirstOrDefault() : null;
            if (newest == null) return "no co-op save found in " + SaveFolder;
            return LoadSave(newest.FullName) ? "loading " + newest.Name : "could not load " + newest.Name;
        }

        ItemsCollection _botLoot;
        ItemSlot _botSlot;
        ItemEntity _botItem;

        UnitEntityData BotUnit(string which)
        {
            List<UnitEntityData> party = Game.Instance.Player.ControllableCharacters.ToList();
            int index;
            if (int.TryParse(which, out index)) return index >= 0 && index < party.Count ? party[index] : null;
            return party.FirstOrDefault(u => string.Equals(u.CharacterName, which, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// One scripted action for the test bot, done the way a player's click would do it: by giving the unit a
        /// real order, so it passes through the same hook as everything else. Returns "ok: ..." or "fail: ...".
        /// </summary>
        public string BotAction(string[] w, Session session)
        {
            { string time = BotTime(w, session); if (time != null) return time; }
            if (!InGame) return "fail: not in a game";
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            Game game = Game.Instance;

            if (w[0] == "pause") { game.IsPaused = true; return "ok: paused"; }
            if (w[0] == "unpause") { game.IsPaused = false; return "ok: unpaused"; }
            { string recover = BotRecover(w, session); if (recover != null) return recover; }
            string lanes = LanesBotAction(w, session); if (lanes != null) return lanes;

            if (w[0] == "take-all")
            {
                if (_botLoot == null) return "fail: nothing was opened to take from";
                int taken = 0; long coins = 0;
                foreach (ItemEntity item in _botLoot.Items.ToList())
                {
                    if (item == null || item.Blueprint == null) continue;
                    if (LooksLikeCoins(item)) { coins += item.Count; _botLoot.Remove(item); }
                    else { taken += item.Count; _botLoot.Transfer(item, game.Player.Inventory); }
                }
                if (coins > 0) game.Player.GainMoney(coins);
                return "ok: took " + taken + " item(s) and " + coins + " gold";
            }

            if (w[0] == "reequip")
            {
                if (_botSlot == null || _botItem == null) return "fail: nothing was unequipped";
                _botSlot.InsertItem(_botItem);
                bool back = _botSlot.MaybeItem == _botItem;
                string name = _botItem.Blueprint.name;
                _botSlot = null; _botItem = null;
                return back ? "ok: put " + name + " back on" : "fail: the game did not accept " + name;
            }

#if !COOP_STUBS   // test-bot actions that use parts of the game the stand-in API in tests/ does not model
            if (w[0] == "rest")
            {
                if (session.Mode == SessionMode.Client) return "fail: only the host can rest the party";
                if (game.Player.IsInCombat) return "fail: the party is in combat";
                if (game.CurrentMode != GameModeType.Default && game.CurrentMode != GameModeType.Pause)
                    return "fail: cannot rest in mode " + game.CurrentMode;

                double hours = 0;
                if (w.Length > 1) double.TryParse(w[1], System.Globalization.NumberStyles.Float, invariant, out hours);
                if (hours < 0 || hours > 24 * 7) return "fail: hours must be between 0 and 168";

                int damageBefore = 0, hpBefore = 0;
                foreach (UnitEntityData u in game.Player.Party) { damageBefore += u.Damage; hpBefore += u.HPLeft; }
                double clockBefore = game.TimeController.GameTime.TotalHours;

                // The game's own scripted rest (what the FakePartyRest game action runs with Immediate set).
                // immediate == true: applies the rest to every living character of the player at once and
                // returns; no camp screen, no Rest game mode, no rations, no encounter roll, no clock change.
                game.RestController.StartScripted(true);

                // The immediate rest leaves the clock alone, so move it here when asked to.
                if (hours > 0) game.AdvanceGameTime(TimeSpan.FromHours(hours));

                int damageAfter = 0, hpAfter = 0;
                foreach (UnitEntityData u in game.Player.Party) { damageAfter += u.Damage; hpAfter += u.HPLeft; }
                double clockAfter = game.TimeController.GameTime.TotalHours;
                Log("Bot rest: party damage " + damageBefore + " -> " + damageAfter + ", game hours " + clockBefore.ToString("0.00", invariant) + " -> " + clockAfter.ToString("0.00", invariant));

                if (damageAfter > 0) return "fail: rested but the party still has " + damageAfter + " damage (was " + damageBefore + ")";
                return "ok: rested, party hit points " + hpBefore + " -> " + hpAfter + ", damage " + damageBefore + " -> 0, game hours "
                    + clockBefore.ToString("0.00", invariant) + " -> " + clockAfter.ToString("0.00", invariant);
            }

            if (w[0] == "where")
            {
                string text = "area " + game.CurrentlyLoadedArea.name + ", mode " + game.CurrentMode + (game.Player.IsInCombat ? ", in combat" : "");
                int exits = 0;
                foreach (AreaTransition exit in UnityEngine.Object.FindObjectsOfType<AreaTransition>())
                    if (exit != null && exit.isActiveAndEnabled && exit.MapObject != null && exit.MapObject.IsInGame && exit.AreaEnterPoint != null) exits++;
                text += ", " + exits + " usable exit(s)";
                Kingmaker.Globalmap.State.GlobalMapState map = game.Player.GlobalMap;
                if (map != null)
                {
                    text += ", world map: at " + (map.PartyLocation != null ? map.PartyLocation.name : "(between places)")
                        + ", last place " + (map.LastLocation != null ? map.LastLocation.name : "(none)")
                        + ", travelling " + (map.TravelData != null && map.TravelData.Walking)
                        + ", miles " + map.MilesTravelled.ToString("0.0", invariant);
                }
                text += ", game time " + game.TimeController.GameTime;   // TimeController.GameTime: see notes, used by the game in GlobalMapRules.EnterLocation
                return "ok: " + text;
            }

            if (w[0] == "goto-area")
            {
                // Straight to Game.LoadArea, the call every exit ends in. No walking, no restrictions, no
                // "party leaves area" event. Host only: a client that loads another area on its own just ends
                // up out of step until the host's save arrives.
                if (session.Mode == SessionMode.Client) return "fail: only the host (or a solo game) may change area";
                if (w.Length < 2) return "fail: goto-area needs the name of an area enter point";
                if (game.Player.IsInCombat) return "fail: the party is in combat";
                Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint wanted = null;
                int close = 0;
                foreach (Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint point in ResourcesLibrary.GetBlueprints<Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint>())
                {
                    if (point == null || point.Area == null) continue;
                    if (string.Equals(point.name, w[1], StringComparison.OrdinalIgnoreCase)) { wanted = point; close = 1; break; }
                    if (point.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0 || point.Area.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        if (wanted == null) wanted = point;
                        close++;
                    }
                }
                if (wanted == null) return "fail: no area enter point named like '" + w[1] + "'";
                if (close > 1) Log("Bot: " + close + " enter points match '" + w[1] + "'; using " + wanted.name);
                string from = game.CurrentlyLoadedArea.name;
                game.LoadArea(wanted, AutoSaveMode.None);   // same area => the game only teleports the party to that enter point
                return "ok: loading " + wanted.Area.name + " at " + wanted.name + " (guid " + wanted.AssetGuid + ") from " + from;
            }


#endif
#if !COOP_STUBS
            if (w[0] == "people")
            {
                // Who is here: conversations on offer and vendors, nearest first.
                UnitEntityData me = game.Player.MainCharacter.Value;
                var partyHere = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
                var lines = new List<string>();
                foreach (UnitEntityData u in Game.Instance.State.Units.Where(x => x.IsInGame && !x.Descriptor.State.IsDead && !partyHere.Contains(x)).OrderBy(x => (x.Position - me.Position).magnitude))
                {
                    var part = u.Get<Kingmaker.UnitLogic.Parts.UnitPartInteractions>();
                    var click = part == null ? null : part.SelectClickInteraction(me);
                    int stock = u.VendorInventory != null ? u.VendorInventory.Count() : 0;
                    if (click == null && stock == 0) continue;
                    lines.Add(u.CharacterName + " " + (u.Position - me.Position).magnitude.ToString("0", invariant) + "m" + (click != null ? " " + click.GetType().Name : "") + (stock > 0 ? " stock=" + stock : "") + (me.IsEnemy(u) ? " ENEMY" : ""));
                    if (lines.Count >= 14) break;
                }
                return "ok: " + (lines.Count == 0 ? "nobody here offers a conversation or goods" : string.Join("; ", lines.ToArray()));
            }
            if (w[0] == "regen") return BotRegen(w);
            { string local = BotLocal(w, session); if (local != null) return local; }
            { string vendorStock = BotVendor(w, session); if (vendorStock != null) return vendorStock; }
            { string portraits = BotPortraits(w); if (portraits != null) return portraits; }
            { string stash = BotStash(w); if (stash != null) return stash; }
            { string feedback = BotFeedback(w, session); if (feedback != null) return feedback; }
            { string turns = BotTurns(w, session); if (turns != null) return turns; }
            { string traps = BotTraps(w, session); if (traps != null) return traps; }
            { string seen = BotSeen(w); if (seen != null) return seen; }
            if (w[0] == "units")
            {
                UnitEntityData me = game.Player.MainCharacter.Value;
                var partyHere = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
                var names = Game.Instance.State.Units.Where(x => x.IsInGame && !partyHere.Contains(x)).OrderBy(x => (x.Position - me.Position).magnitude)
                    .Select(x => x.CharacterName + "/" + x.Blueprint.name + " " + (x.Position - me.Position).magnitude.ToString("0", invariant) + "m" + (x.Descriptor.State.IsDead ? " dead" : "") + (me.IsEnemy(x) ? " ENEMY" : "") + (x.IsSleeping ? " asleep" : "") + (!x.IsViewActive ? " no-view" : "") + (x.IsInCombat ? " fighting" : "")).Take(25).ToArray();
                return "ok: " + names.Length + " shown: " + string.Join("; ", names);
            }
            if (w[0] == "go-near" && w.Length > 1)
            {
                // Host: put the whole party a few metres from someone (by name), the way a teleport effect does.
                // The host's corrections then move the party on every other copy.
                if (session.Mode == SessionMode.Client) return "fail: only the host moves the party this way";
                UnitEntityData me = game.Player.MainCharacter.Value;
                UnitEntityData target = Game.Instance.State.Units.Where(x => x.IsInGame && !x.Descriptor.State.IsDead
                        && (x.CharacterName.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0 || x.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0))
                    .OrderBy(x => (x.Position - me.Position).magnitude).FirstOrDefault();
                if (target == null) return "fail: nobody here is named like '" + w[1] + "'";
                float gap = 6f;
                if (w.Length > 2) float.TryParse(w[2], System.Globalization.NumberStyles.Float, invariant, out gap);
                Vector3 away = me.Position - target.Position; away.y = 0;
                away = away.sqrMagnitude < 0.01f ? new Vector3(1, 0, 0) : away.normalized;
                int n = 0;
                foreach (UnitEntityData member in game.Player.ControllableCharacters)
                {
                    Vector3 side = new Vector3(-away.z, 0, away.x) * (n - 1) * 1.5f;
                    Vector3 spot = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(target.Position + away * gap + side, 1.5f);
                    member.CombatState.PreventAttacksOfOpporunityNextFrame = true;
                    member.Position = spot;
                    n++;
                }
                return "ok: party moved " + gap.ToString("0", invariant) + " m from " + target.CharacterName + " (" + target.Blueprint.name + ")";
            }
            if (w[0] == "set-flag" && w.Length > 1)
            {
                // Set a story flag on this copy only (to test that the host's flags reach the others).
                var flag = ResourcesLibrary.GetBlueprints<BlueprintUnlockableFlag>().FirstOrDefault(f => f != null && string.Equals(f.name, w[1], StringComparison.OrdinalIgnoreCase));
                if (flag == null) return "fail: no story flag named '" + w[1] + "'";
                int value = 1;
                if (w.Length > 2) int.TryParse(w[2], out value);
                var manager = game.Player.UnlockableFlags;
                if (!manager.IsUnlocked(flag)) manager.Unlock(flag);
                manager.SetFlagValue(flag, value);
                return "ok: story flag " + flag.name + " = " + manager.GetFlagValue(flag) + " here";
            }
            if (w[0] == "get-flag" && w.Length > 1)
            {
                var flag = ResourcesLibrary.GetBlueprints<BlueprintUnlockableFlag>().FirstOrDefault(f => f != null && string.Equals(f.name, w[1], StringComparison.OrdinalIgnoreCase));
                if (flag == null) return "fail: no story flag named '" + w[1] + "'";
                var manager = game.Player.UnlockableFlags;
                return "ok: story flag " + flag.name + (manager.IsUnlocked(flag) ? " = " + manager.GetFlagValue(flag) : " not set") + " here";
            }
            if (w[0] == "map-go")
            {
                // The world map, the way a click on a revealed location does it: on a client the hook sends it to the host.
                var rules = Kingmaker.Globalmap.GlobalMapRules.Instance;
                if (rules == null) return "fail: not on the world map";
                var state = Kingmaker.Globalmap.GlobalMapRules.State;
                var options = state.Locations.Values.Where(l => l != null && l.IsRevealed && l.Blueprint != null && l.Blueprint != state.PartyLocation).ToList();
                var pick = w.Length > 1 ? options.FirstOrDefault(l => l.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0) : options.FirstOrDefault();
                if (pick == null) return "fail: no revealed location" + (w.Length > 1 ? " named like '" + w[1] + "'" : "") + " (" + string.Join(", ", options.Select(l => l.Blueprint.name).Take(12).ToArray()) + ")";
                var target = rules.GetLocationObject(pick.Blueprint);
                if (target == null) return "fail: no map object for " + pick.Blueprint.name;
                rules.GoToLocationRevealed(target);
                return "ok: asked to travel to " + pick.Blueprint.name + (session.Mode == SessionMode.Client ? " (sent to the host)" : "");
            }
            if (w[0] == "map-reveal" && w.Length > 1)
            {
                // Reveal a world-map location on this copy (run it on every copy: the story does it on each).
                var rules = Kingmaker.Globalmap.GlobalMapRules.Instance;
                if (rules == null) return "fail: not on the world map";
                var state = Kingmaker.Globalmap.GlobalMapRules.State;
                var data = state.Locations.Values.FirstOrDefault(l => l != null && l.Blueprint != null && l.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0);
                if (data == null) return "fail: no location named like '" + w[1] + "' (" + string.Join(", ", state.Locations.Keys.Where(k => k != null).Select(k => k.name).Take(15).ToArray()) + ")";
                var target = rules.GetLocationObject(data.Blueprint);
                if (target == null) return "fail: no map object for " + data.Blueprint.name;
                rules.RevealLocation(target, false);
                return "ok: revealed " + data.Blueprint.name + " (revealed now: " + data.IsRevealed + ")";
            }
            if (w[0] == "map-state")
            {
                var rules = Kingmaker.Globalmap.GlobalMapRules.Instance;
                if (rules == null) return "fail: not on the world map";
                var state = Kingmaker.Globalmap.GlobalMapRules.State;
                return "ok: at " + (state.PartyLocation != null ? state.PartyLocation.name : "(road)") + ", travelling " + rules.PartyInTravel + ", game time " + game.TimeController.GameTime;
            }
            if (w[0] == "drink" && w.Length > 1)
            {
                // Use a potion (or any usable item) from the inventory on a party member, as the inventory's "use" does.
                UnitEntityData who = BotUnit(w[1]);
                if (who == null) return "fail: no party member '" + w[1] + "'";
                ItemEntity item = game.Player.Inventory.Items.FirstOrDefault(i => i is ItemEntityUsable && i.Wielder == null && i.Blueprint != null && i.Blueprint.name.IndexOf(w.Length > 2 ? w[2] : "Potion", StringComparison.OrdinalIgnoreCase) >= 0);
                if (item == null) return "fail: no usable item named like '" + (w.Length > 2 ? w[2] : "Potion") + "' in the inventory";
                int before = item.Count;
                bool used = item.TryUseFromInventory(who, new Kingmaker.Utility.TargetWrapper(who));
                return "ok: " + who.CharacterName + " used " + item.Blueprint.name + " (" + before + " before, returned " + used + ")" + (session.Mode == SessionMode.Client ? "; sent to the host" : "");
            }
            if (w[0] == "leave-zone")
            {
                // Host: what the "Leave" button of the trophies window does: use the exit now, leaving the loot.
                if (session.Mode == SessionMode.Client) return "fail: only the host leaves the area";
                AreaTransition exit = _pendingExit;
                if (exit == null) return "fail: no exit was asked for";
                AreaTransitionGroupCommand.ExecuteTransition(exit);
                _pendingExit = null;
                return "ok: leaving through '" + exit.name + "' to " + (exit.AreaEnterPoint != null ? exit.AreaEnterPoint.name : "?");
            }
            if (w[0] == "to-menu")
            {
                if (session.Mode == SessionMode.Host && !(w.Length > 1 && w[1] == "force")) return "fail: this is the host; 'to-menu force' to send the host to the menu";
                if (LoadingProcess.Instance.IsLoadingInProcess) return "fail: still loading";
                Game.Instance.ResetToMainMenu(null, null);
                return "ok: returning to the main menu";
            }
            if (w[0] == "find-dialog" && w.Length > 1)
            {
                string filter = w.Length > 2 && w[2] != "any" ? w[2] : "";
                bool anywhere = w.Contains("any");
                var hits = new List<string>();
                int seen = 0, startable = 0, owned = 0;
                foreach (var dialog in ResourcesLibrary.GetBlueprints<Kingmaker.DialogSystem.Blueprints.BlueprintDialog>())
                {
                    if (dialog == null || dialog.FirstCue == null || dialog.name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    seen++;
                    bool canStart = false;
                    try { canStart = (dialog.Conditions == null || dialog.Conditions.Check(null)) && dialog.FirstCue.Cues.Any(c => c != null && c.CanShow()); } catch (Exception) { }
                    if (!canStart) continue;
                    startable++;
                    UnitEntityData owner = SpeakerInArea(dialog);   // cheaper than the graph search, so ask first
                    if (owner != null) owned++;
                    else if (!anywhere) continue;
                    int best = int.MaxValue; string what = null;
                    foreach (var first in dialog.FirstCue.Cues)
                    {
                        string found;
                        int d = DialogDistance(first, w[1], true, out found);
                        if (d < best) { best = d; what = found; }
                    }
                    if (what != null) hits.Add(dialog.name + " [" + what + " after " + best + " step(s)" + (owner != null ? ", with " + owner.CharacterName + "/" + owner.Blueprint.name : ", nobody here") + "]");
                    if (hits.Count >= 10) break;
                }
                return "ok: looked at " + seen + " conversation(s), " + startable + " could start now, " + owned + " with their speaker here: " + (hits.Count == 0 ? "none found" : string.Join("; ", hits.ToArray()));
            }
            if (w[0] == "start-dialog" && w.Length > 1)
            {
                if (session.Mode == SessionMode.Client) return "fail: only the host starts conversations";
                var dialog = ResourcesLibrary.GetBlueprints<Kingmaker.DialogSystem.Blueprints.BlueprintDialog>().FirstOrDefault(x => x != null && string.Equals(x.name, w[1], StringComparison.OrdinalIgnoreCase));
                if (dialog == null) return "fail: no conversation named '" + w[1] + "'";
                if (w.Length > 2)
                {
                    // With the character it belongs to, so the conversation's own actions find their speaker.
                    UnitEntityData speaker = Game.Instance.State.Units.FirstOrDefault(x => x.IsInGame && !x.Descriptor.State.IsDead
                        && (x.CharacterName.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) >= 0 || x.Blueprint.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) >= 0));
                    if (speaker == null) return "fail: nobody here is named like '" + w[2] + "'";
                    StartDialogExact.Invoke(Dialogs, new object[] { dialog, game.Player.MainCharacter.Value, speaker, null, null });
                    return "ok: started '" + dialog.name + "' with " + speaker.CharacterName;
                }
                UnitEntityData owner = SpeakerInArea(dialog);
                if (owner != null) { StartDialogExact.Invoke(Dialogs, new object[] { dialog, game.Player.MainCharacter.Value, owner, null, null }); return "ok: started '" + dialog.name + "' with " + owner.CharacterName; }
                Dialogs.StartDialogWithoutTarget(dialog, null, game.Player.MainCharacter.Value);
                return "ok: started '" + dialog.name + "' without a target";
            }
            if (w[0] == "buy" || w[0] == "sell")
            {
                // A whole deal the way the vendor window does it: begin, put one item on the table, close the deal, end.
                UnitEntityData me = game.Player.MainCharacter.Value;
                var partyNow = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
                // A real vendor if one is here; otherwise a party member stocked by the "stock" action.
                UnitEntityData vendor = Nearest(me, u => !u.Descriptor.State.IsDead && !partyNow.Contains(u) && u.VendorInventory != null && u.VendorInventory.Any(), 300f)
                    ?? Nearest(me, u => !u.Descriptor.State.IsDead && u.VendorInventory != null && u.VendorInventory.Any(), 300f);
                if (vendor == null) return "fail: no vendor with goods in this area";
                long goldBefore = game.Player.Money;
                VendorLogic trade = game.Vendor;
                trade.BeginTrading(vendor);
                string what;
                try
                {
                    if (w[0] == "buy")
                    {
                        ItemEntity item = vendor.VendorInventory.Where(i => i != null && i.Blueprint != null).OrderBy(i => trade.GetItemBuyPrice(i)).FirstOrDefault(i => trade.GetItemBuyPrice(i) > 0 && trade.GetItemBuyPrice(i) <= goldBefore);
                        if (item == null) return "fail: nothing affordable in " + vendor.CharacterName + "'s stock (gold " + goldBefore + ")";
                        what = item.Blueprint.name + " for " + trade.GetItemBuyPrice(item);
                        trade.AddForBuy(item, 1);
                    }
                    else
                    {
                        ItemEntity item = game.Player.Inventory.Items.FirstOrDefault(i => i != null && i.Blueprint != null && i.Wielder == null && !LooksLikeCoins(i) && trade.GetItemSellPrice(i) > 0);
                        if (item == null) return "fail: nothing to sell";
                        what = item.Blueprint.name + " for " + trade.GetItemSellPrice(item);
                        trade.AddForSell(item, 1);
                    }
                    if (!trade.IsDealPossible) return "fail: the game says the deal is not possible (" + what + ")";
                    trade.Deal();
                }
                finally { trade.EndTraiding(); }
                return "ok: " + (w[0] == "buy" ? "bought " : "sold ") + what + " with " + vendor.CharacterName + "; gold " + goldBefore + " -> " + game.Player.Money;
            }
#endif
            if (w[0] == "load-latest") return "ok: " + LoadLatestCoopSave();   // e.g. the host's own game over during a test
            if (w[0] == "dialog-state")
            {
                var d = Dialogs;
                if (d.Dialog == null) return "ok: no conversation (mode " + game.CurrentMode + ", mirrored " + DialogsMirrored + ", out of step " + DialogsOutOfStep + ", checks sent " + ChecksSent + " forced " + ChecksForced + ", in combat " + game.Player.IsInCombat + ", trading " + game.Vendor.IsTrading + ")";
                return "ok: in '" + d.Dialog.name + "' at cue " + (d.CurrentCue != null ? d.CurrentCue.name : "(none)") + " with " + d.Answers.Count() + " answer(s), checks sent " + ChecksSent + " forced " + ChecksForced + ", in combat " + game.Player.IsInCombat + ", trading " + game.Vendor.IsTrading;
            }
            if (w[0] == "answer")
            {
                var d = Dialogs;
                if (d.Dialog == null) return "fail: no conversation is open here";
                List<Kingmaker.DialogSystem.Blueprints.BlueprintAnswer> answers = d.Answers.ToList();
                int pick = 0;
                if (w.Length > 1) int.TryParse(w[1], out pick);
                if (w.Length > 1 && w[1] == "last") pick = answers.Count - 1;
#if !COOP_STUBS
                if (w.Length > 1 && w[1] == "check")
                {
                    // Prefer an answer that leads to a skill check; otherwise the first one not chosen before in this conversation.
                    int found = answers.FindIndex(a => a != null && a.NextCue != null && a.NextCue.Cues != null && a.NextCue.Cues.Any(c => c is Kingmaker.DialogSystem.Blueprints.BlueprintCheck));
                    if (found < 0 && d.LocalSelectedAnswers != null) found = answers.FindIndex(a => !d.LocalSelectedAnswers.Contains(a));
                    pick = Math.Max(0, found);
                }
#endif
#if !COOP_STUBS
                if (w.Length > 2 && w[1] == "seek")
                {
                    // The answer from which a skill check ("check"), a vendor ("trade") or a fight ("fight") is nearest.
                    int best = int.MaxValue; pick = 0;
                    for (int n = 0; n < answers.Count; n++)
                    {
                        string found;
                        int dist = DialogDistance(answers[n], w[2], true, out found);
                        if (dist < best) { best = dist; pick = n; }
                    }
                }
#endif
                var chosen = answers.Count == 0 ? BlueprintRoot.Instance.Dialog.ContinueAnswer : answers[Math.Min(pick, answers.Count - 1)];
                string inDialog = d.Dialog.name;   // the answer may end the conversation
                d.SelectAnswer(chosen, null);   // through the hook: a client's choice goes to the host as a request
                return "ok: chose '" + chosen.name + "' (" + answers.Count + " offered) in '" + inDialog + "'";
            }
            if (w[0] == "end-dialog")
            {
                if (Dialogs.Dialog == null) return "ok: no conversation was open";
                Dialogs.StopDialog();
                return "ok: conversation ended";
            }

            if (w.Length < 2) return "fail: '" + w[0] + "' needs a party member";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            if (w[0] != "stock" && session.Mode != SessionMode.Offline && session.OwnerOf(HostId(unit)) != session.LocalId) return "fail: " + unit.CharacterName + " does not belong to this player";

            switch (w[0])
            {
                case "move":
                {
                    float dx = 0, dz = 0;
                    if (w.Length > 2) float.TryParse(w[2], System.Globalization.NumberStyles.Float, invariant, out dx);
                    if (w.Length > 3) float.TryParse(w[3], System.Globalization.NumberStyles.Float, invariant, out dz);
                    Vector3 target = unit.Position + new Vector3(dx, 0, dz);
                    unit.Commands.Run(new UnitMoveTo(target, 0.3f));
                    return "ok: " + unit.CharacterName + " ordered to " + target.x.ToString("0.0", invariant) + "," + target.z.ToString("0.0", invariant);
                }
                case "talk":
                {
                    var party = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
                    // Someone who has something to say: a click interaction that is a conversation, and is available now.
                    Func<UnitEntityData, string> says = u =>
                    {
                        var part = u.Get<Kingmaker.UnitLogic.Parts.UnitPartInteractions>();
                        var click = part == null ? null : part.SelectClickInteraction(unit);
                        return click == null ? null : click.GetType().Name;
                    };
                    UnitEntityData someone = Nearest(unit, u => !u.Descriptor.State.IsDead && !party.Contains(u) && !unit.IsEnemy(u) && (says(u) ?? "").Contains("Dialog"), 200f);
                    if (someone == null)
                    {
                        var others = Game.Instance.State.Units.Where(u => u.IsInGame && !u.Descriptor.State.IsDead && !party.Contains(u) && !unit.IsEnemy(u))
                            .Select(u => u.CharacterName + "=" + (says(u) ?? "nothing")).Take(12).ToArray();
                        return "fail: nobody in this area has a conversation to offer " + unit.CharacterName + " (" + string.Join(", ", others) + ")";
                    }
                    if (w.Length > 2 && w[2] == "now")
                    {
                        // For tests: start that conversation at once, without walking there (it may be out of reach).
                        someone.Get<Kingmaker.UnitLogic.Parts.UnitPartInteractions>().SelectClickInteraction(unit).Interact(unit, someone);
                        return "ok: started " + someone.CharacterName + "'s conversation directly (" + says(someone) + ")";
                    }
                    unit.Commands.Run(new UnitInteractWithUnit(someone));
                    return "ok: " + unit.CharacterName + " ordered to talk to " + someone.CharacterName + " (" + says(someone) + ", " + (someone.Position - unit.Position).magnitude.ToString("0.0", invariant) + " m away)";
                }
                case "cast":
                {
                    UnitEntityData enemy = Nearest(unit, u => !u.Descriptor.State.IsDead && unit.IsEnemy(u), 120f);
                    foreach (var known in unit.Descriptor.Abilities.Enumerable)
                    {
                        AbilityData data = known.Data;
                        if (data == null || !data.IsAvailableForCast) continue;
                        UnitEntityData on = data.Blueprint.CanTargetEnemies && enemy != null ? enemy : data.Blueprint.CanTargetSelf ? unit : null;
                        if (on == null) continue;
                        unit.Commands.Run(new UnitUseAbility(data, new TargetWrapper(on)));
                        return "ok: " + unit.CharacterName + " ordered to use " + data.Blueprint.name + " on " + on.CharacterName;
                    }
                    return "fail: " + unit.CharacterName + " has no ability ready that targets an enemy or itself";
                }
#if !COOP_STUBS   // test-bot actions that use parts of the game the stand-in API in tests/ does not model
                case "stock":
                {
                    // For tests where no vendor stands in the area: give this party member some goods to sell, so a
                    // deal can be made with them. Run it on every copy; the same item is chosen on each.
                    ItemEntity sample = game.Player.Inventory.Items.Where(i => i != null && i.Blueprint != null && !LooksLikeCoins(i) && i.Blueprint.Cost > 0)
                        .OrderBy(i => i.Blueprint.Cost).ThenBy(i => i.Blueprint.AssetGuid, StringComparer.Ordinal).FirstOrDefault();
                    if (sample == null) return "fail: nothing in the inventory to model the goods on";
                    unit.VendorInventory.Add(sample.Blueprint, 3);
                    return "ok: " + unit.CharacterName + " now offers 3 x " + sample.Blueprint.name + " (" + unit.VendorInventory.Count() + " stack(s) in stock)";
                }
                case "travel":
                {
                    // On a client this goes through the same relay as a player's click: the host leads the party.
                    if (game.Player.IsInCombat) return "fail: the party is in combat (the game refuses exits in combat)";
                    if (game.CurrentMode != GameModeType.Default && game.CurrentMode != GameModeType.Pause) return "fail: game mode is " + game.CurrentMode + ", exits are only clickable while exploring";

                    bool now = false;
                    string like = null;
                    for (int i = 2; i < w.Length; i++)
                    {
                        if (w[i] == "now") now = true; else like = w[i];
                    }

                    AreaTransition best = null;
                    float bestDistance = float.MaxValue;
                    int seen = 0;
                    foreach (AreaTransition exit in UnityEngine.Object.FindObjectsOfType<AreaTransition>())
                    {
                        // MapObject.IsInGame is what the game itself checks every tick (UnitAreaTransition.OnTick);
                        // exits hidden behind an unlockable flag are switched off through it (AreaTransition.UpdateVisibility).
                        if (exit == null || !exit.isActiveAndEnabled || exit.MapObject == null || !exit.MapObject.IsInGame) continue;
                        if (exit.AreaEnterPoint == null || exit.AreaEnterPoint.Area == null) continue;
                        seen++;
                        if (like != null
                            && exit.AreaEnterPoint.name.IndexOf(like, StringComparison.OrdinalIgnoreCase) < 0
                            && exit.AreaEnterPoint.Area.name.IndexOf(like, StringComparison.OrdinalIgnoreCase) < 0
                            && exit.name.IndexOf(like, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        float distance = Vector3.Distance(exit.transform.position, unit.Position);
                        if (distance < bestDistance) { best = exit; bestDistance = distance; }
                    }
                    if (best == null) return "fail: no usable area exit" + (like != null ? " leading to '" + like + "'" : "") + " in " + game.CurrentlyLoadedArea.name + " (" + seen + " exit(s) in total)";

                    Kingmaker.Blueprints.Area.BlueprintAreaEnterPoint target = best.AreaEnterPoint;
                    bool sameArea = target.Area == game.CurrentlyLoadedArea;
                    bool toWorldMap = BlueprintRoot.Instance.GlobalMap.GlobalMapEnterPoint != null && target.Area == BlueprintRoot.Instance.GlobalMap.GlobalMapEnterPoint.Area;
                    Vector3 at = best.transform.position;
                    string what = "exit '" + best.name + "' (id " + best.MapObject.UniqueId + ") to " + target.Area.name + "/" + target.name
                        + (toWorldMap ? " [world map]" : sameArea ? " [same area: teleport]" : "") + ", " + bestDistance.ToString("0.0", invariant) + " m away";
                    Log("Bot: " + what + " at " + at.x.ToString("0.0", invariant) + "," + at.y.ToString("0.0", invariant) + "," + at.z.ToString("0.0", invariant));

                    if (now && session.Mode == SessionMode.Client) return "fail: 'now' skips the walk and the relay; only the host may use it";
                    if (now)
                    {
                        // The game's own last step (public static): checks encumbrance (CanNotMove) and the exit's
                        // restrictions, runs the exit's scripted actions if it has any, otherwise raises
                        // IPartyLeaveAreaHandler and calls Game.LoadArea(exit.AreaEnterPoint, exit.AutoSaveMode).
                        // It returns nothing; if a check refused, the area simply does not change - look at "where".
                        AreaTransitionGroupCommand.ExecuteTransition(best);
                        return "ok: used " + what + " directly; the area should change unless the game refused";
                    }

                    // What a click does (AreaTransitionController.StartAreaTransition), minus the UI parts:
                    // refuse when too heavy for the world map, pick the members able to walk, make one group
                    // order (its constructor registers it with Game.GroupCommands), give each member its order.
                    string started = StartExit(best);
                    return started.StartsWith("fail") ? started : "ok: " + started + " to " + what + "; the area changes once all are within 6 m of it";
                }
                case "kill-enemy":
                {
                    // usage: kill-enemy <party member>     (kills the living enemy nearest to that member)
                    UnitEntityData enemy = Nearest(unit, u => !u.Descriptor.State.IsDead && unit.IsEnemy(u), 120f);
                    if (enemy == null) return "fail: no living enemy within 120 m of " + unit.CharacterName;
                    // The game's own "Kill" action and kill cheat: sets State.ForceKill (and LastHandledDamage, with
                    // the killer). The life controller then raises Damage to at least HP+Con, sets LifeState Dead,
                    // gives experience, sets IsFinallyDead and raises the death events on its next tick.
                    GameHelper.KillUnit(enemy, unit, false);
                    if (w.Length > 2 && w[2] == "hard")
                    {
                        // For units the life controller leaves standing (seen: a kobold leader with a conversation):
                        // set the outcome directly. Test use only.
                        enemy.Damage = enemy.Damage + Math.Max(0, enemy.HPLeft) + 50;
                        enemy.Descriptor.State.LifeState = UnitLifeState.Dead;
                    }
                    return "ok: " + enemy.CharacterName + " (" + enemy.UniqueId + ") marked to die on the next tick, killer " + unit.CharacterName +
                           (game.IsPaused ? " (game is paused: nothing happens until it is unpaused)" : "");
                }
                case "down":
                {
                    // usage: down <party member> [out|dead|final]
                    //   out   (default) damage up to exactly the hit point total: unconscious if the unit has the
                    //         AllowDyingCondition flag, otherwise dead by the normal rules
                    //   dead  State.MarkedForDeath: dead by the normal rules (what death effects do); for a party
                    //         member that is final only on "true death" difficulty settings
                    //   final GameHelper.KillUnit: ForceKill, always IsFinallyDead
                    string how = w.Length > 2 ? w[2] : "out";
                    UnitState state = unit.Descriptor.State;
                    if (state.IsDead) return "fail: " + unit.CharacterName + " is already dead (finally dead: " + state.IsFinallyDead + ")";
                    // GameOverController: game over when no controllable character is conscious.
                    bool someoneElseStands = false;
                    foreach (UnitEntityData other in game.Player.ControllableCharacters)
                        if (other != unit && other.Descriptor.State.IsConscious) someoneElseStands = true;
                    if (!someoneElseStands) return "fail: " + unit.CharacterName + " is the last one standing; downing them ends the game";
                    bool lasts = game.Player.IsInCombat || how == "final";
                    string note = (lasts ? "" : "; not in combat, so the game will stand them up again at once") + (game.IsPaused ? "; game is paused, nothing happens until it is unpaused" : "");
                    if (how == "final")
                    {
                        // GameOverController: game over when a unit that IsEssentialForGame is finally dead.
                        if (unit.Descriptor.IsEssentialForGame) return "fail: " + unit.CharacterName + " is essential for the game; killing them for good ends the game";
                        GameHelper.KillUnit(unit, null, false);
                        return "ok: " + unit.CharacterName + " marked to die for good on the next tick" + note;
                    }
                    if (how == "dead")
                    {
                        state.MarkedForDeath = true;
                        return "ok: " + unit.CharacterName + " marked for death on the next tick" + note;
                    }
                    if (how != "out") return "fail: 'down' takes out, dead or final, not '" + how + "'";
                    if (state.IsUnconscious) return "fail: " + unit.CharacterName + " is already unconscious";
                    int hitPoints = unit.Stats.HitPoints.ModifiedValue;
                    if (unit.Damage < hitPoints) unit.Damage = hitPoints;   // 0 hit points left: below HP+Con, so not dead by damage
                    return "ok: " + unit.CharacterName + " damage now " + unit.Damage + " of " + hitPoints + " hit points; unconscious on the next tick" + note;
                }
                case "revive":
                {
                    // usage: revive <party member>
                    UnitState state = unit.Descriptor.State;
                    if (state.IsConscious) return "fail: " + unit.CharacterName + " is not down";
                    if (state.IsDead)
                    {
                        bool wasFinal = state.IsFinallyDead;
                        // What a full-restore resurrection effect calls: clears IsFinallyDead, ForceKill, MarkedForDeath
                        // and the DeathDoor condition, sets Damage to 0, stands the model up and raises
                        // IUnitResurrectedHandler. It does not set LifeState: the life controller turns Dead into
                        // Conscious on its next tick, because Damage is now below the hit point total.
                        unit.Descriptor.ResurrectAndFullRestore();
                        return "ok: " + unit.CharacterName + " resurrected (was finally dead: " + wasFinal + "), damage " + unit.Damage + "; conscious on the next tick" +
                               (game.IsPaused ? " (game is paused: nothing happens until it is unpaused)" : "");
                    }
                    // Unconscious: the game's own after-combat call. Lowers Damage so that at least max(1, level) hit
                    // points are left, and sets LifeState Conscious at once.
                    UnitReturnToConsciousController.MakeUnitConscious(unit);
                    return "ok: " + unit.CharacterName + " brought round, damage " + unit.Damage + " (" + unit.HPLeft + " hit points left)";
                }
                case "level-up":
                {
                    // usage: level-up <party member>
                    // Gives the party enough experience for that member's next level, then adds one level of the class
                    // they have most of, without the level-up window. Same calls, in the same order, as the game's own
                    // windowless path (AddClassLevels.AddLevel).
                    UnitDescriptor who = unit.Descriptor;
                    UnitProgressionData progression = who.Progression;
                    int before = progression.CharacterLevel;
                    if (who.IsPet) return "fail: " + unit.CharacterName + " is a pet; pets do not gain experience";
                    if (who.State.IsDead) return "fail: " + unit.CharacterName + " is dead";
                    if (game.Player.IsInCombat) return "fail: no level-up during a fight";
                    if (before >= 20) return "fail: " + unit.CharacterName + " is already level " + before;

                    int needed = BlueprintRoot.Instance.Progression.XPTable.GetBonus(before + 1);
                    int xpBefore = progression.Experience;
                    // Party-wide first, as a quest reward would be. How much each member gets depends on the
                    // "only active companions receive experience" setting and on Player.ExperienceRatePercent, so
                    // top this member up afterwards if it fell short.
                    bool windowLike = w.Length > 2 && w[2] == "window";   // through Commit(), as the level-up window does
                    bool xpOnly = w.Length > 2 && w[2] == "xp";
                    if (progression.Experience < needed && session.Mode == SessionMode.Client) return "fail: not enough experience here (" + progression.Experience + " of " + needed + "); give it on the host with 'level-up <unit> xp'";
                    if (progression.Experience < needed) game.Player.GainPartyExperience(needed - progression.Experience);
                    if (progression.Experience < needed) progression.AdvanceExperienceTo(needed, false);
                    if (xpOnly) return "ok: " + unit.CharacterName + " has " + progression.Experience + " experience, enough for level " + (before + 1);
                    if (!LevelUpController.CanLevelUp(who))
                        return "fail: " + unit.CharacterName + " cannot level up (level " + before + ", experience " + progression.Experience + " of " + needed + ")";

                    BlueprintCharacterClass characterClass = null;
                    int most = 0;
                    foreach (ClassData c in progression.Classes)
                        if (c.Level > most) { most = c.Level; characterClass = c.CharacterClass; }
                    if (characterClass == null) return "fail: " + unit.CharacterName + " has no class yet";

                    // instantCommit = true: every choice is applied to the real unit as it is made; there is no
                    // preview copy and no Commit() (Commit only logs a warning in this mode). Not assigned to
                    // Game.Instance.UI.LevelUpController, so the level-up window never hears of it.
                    LevelUpController levelUp = LevelUpController.StartWithoutAssigningStaticInstance(who, !windowLike, null, null, LevelUpState.CharBuildMode.LevelUp);
                    bool fromPlan = levelUp.State.SelectedClass != null;   // the constructor applied a stored level plan (auto level-up setting)
                    if (!fromPlan)
                    {
                        if (!levelUp.SelectClass(characterClass, false)) return "fail: the game refused another level of " + characterClass.name + " for " + unit.CharacterName;
                        levelUp.ApplyClassMechanics();
                        levelUp.ApplySpellbook();
                        while (levelUp.State.AttributePoints > 0)
                            if (!levelUp.SpendAttributePoint(StatType.Constitution)) break;
                        levelUp.ApplySkillPoints();
                        while (levelUp.State.SkillPointsRemaining > 0)
                        {
                            int left = levelUp.State.SkillPointsRemaining;
                            foreach (StatType skill in StatTypeHelper.Skills)
                                if (levelUp.State.SkillPointsRemaining > 0) levelUp.SpendSkillPoint(skill);
                            if (levelUp.State.SkillPointsRemaining == left) break;
                        }
                        // Feats and other picks: take the first thing the game allows for each open choice. A pick can
                        // open further choices, hence the outer loop. GUESS: Items lists the plain choices; choices
                        // with a parameter (weapon focus and the like) may stay open. New spells are not picked.
                        for (int round = 0; round < 8; round++)
                        {
                            bool picked = false;
                            foreach (FeatureSelectionState choice in levelUp.State.Selections.ToList())
                            {
                                if (choice.Selected) continue;
                                foreach (IFeatureSelectionItem item in choice.Selection.Items)
                                {
                                    if (!choice.Selection.CanSelect(who, levelUp.State, choice, item)) continue;
                                    if (levelUp.SelectFeature(choice, item)) { picked = true; break; }
                                }
                            }
                            if (!picked) break;
                        }
                    }
                    if (windowLike)
                    {
                        // The choices went to a preview; Commit() applies them to the real character, as the window's
                        // confirm button does (and so goes through the mod's hook on Commit).
                        levelUp.Commit();
                    }
                    // What AddClassLevels.LevelUp does after its levels (minus the free rest it also gives).
                    progression.ReapplyFeaturesOnLevelUp();
                    if (unit.View != null) unit.View.UpdateClassEquipment();

                    int after = progression.CharacterLevel;
                    if (after == before) return "fail: " + unit.CharacterName + " is still level " + before + " after the level-up calls";
                    int open = levelUp.State.Selections.Count(s => !s.Selected);
                    Log("Bot: " + unit.CharacterName + " level " + before + " -> " + after + " (" + characterClass.name + (fromPlan ? ", from a stored plan" : "") + "), experience " + xpBefore + " -> " + progression.Experience + ", choices left open " + open);
                    return "ok: " + unit.CharacterName + " is now level " + after + " (" + characterClass.name + " " + progression.GetClassLevel(characterClass) + "), experience " + progression.Experience +
                           ", party level sum " + PartyLevelSum + (open > 0 ? ", " + open + " choice(s) left open" : "");
                }
#endif
                case "hurt":
                {
                    int amount = 3;
                    if (w.Length > 2) int.TryParse(w[2], out amount);
                    unit.Damage = Math.Max(0, unit.Damage + amount);
                    return "ok: " + unit.CharacterName + " damage now " + unit.Damage + " (" + unit.HPLeft + " hit points left)";
                }
                case "attack":
                {
                    UnitEntityData enemy = Nearest(unit, u => !u.Descriptor.State.IsDead && unit.IsEnemy(u), 120f);
                    if (enemy == null) return "fail: no living enemy within 120 m of " + unit.CharacterName;
                    unit.Commands.Run(new UnitAttack(enemy));
                    return "ok: " + unit.CharacterName + " ordered to attack " + enemy.CharacterName;
                }
                case "loot-body":
                {
                    var party = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
                    UnitEntityData body = Nearest(unit, u => u.Descriptor.State.IsDead && !party.Contains(u) && u.Descriptor.Inventory != null && u.Descriptor.Inventory.Items.Count > 0, 40f);
                    if (body == null) return "fail: no body with anything on it within 40 m of " + unit.CharacterName;
                    _botLoot = body.Descriptor.Inventory;
                    unit.Commands.Run(new UnitLootUnit(body));
                    return "ok: " + unit.CharacterName + " ordered to loot " + body.CharacterName + " (" + _botLoot.Items.Count + " stack(s))";
                }
                case "loot-chest":
                {
                    LootComponent best = null;
                    float bestDistance = 40f;
                    foreach (LootComponent chest in UnityEngine.Object.FindObjectsOfType<LootComponent>())
                    {
                        if (chest == null || !chest.isActiveAndEnabled || chest.Loot == null || chest.Loot == game.Player.SharedStash || chest.Loot.Items.Count == 0) continue;
                        float distance = Vector3.Distance(chest.transform.position, unit.Position);
                        if (distance <= bestDistance) { best = chest; bestDistance = distance; }
                    }
                    if (best == null) return "fail: no container with anything in it within 40 m of " + unit.CharacterName;
                    _botLoot = best.Loot;
                    unit.Commands.Run(new UnitInteractWithObject(best));
                    Log("Bot: container '" + best.name + "' at " + best.transform.position.x.ToString("0.0", invariant) + "," + best.transform.position.z.ToString("0.0", invariant));
                    return "ok: " + unit.CharacterName + " ordered to open a container " + bestDistance.ToString("0.0", invariant) + " m away (" + _botLoot.Items.Count + " stack(s))";
                }
                case "unequip":
                {
                    foreach (ItemSlot slot in unit.Body.AllSlots)
                    {
                        ItemEntity item = slot.MaybeItem;
                        if (item == null || item.Blueprint == null) continue;
                        slot.RemoveItem();
                        if (slot.MaybeItem != null) continue;   // the game would not let go of this one; try the next
                        _botSlot = slot; _botItem = item;
                        return "ok: took " + item.Blueprint.name + " off " + unit.CharacterName;
                    }
                    return "fail: " + unit.CharacterName + " wears nothing that can be taken off";
                }
            }
            return "fail: unknown action '" + w[0] + "'";
        }

#if !COOP_STUBS
        /// <summary>
        /// How many lines and answers lie between a point in a conversation and the nearest skill check ("check"),
        /// vendor ("trade") or fight ("fight"); int.MaxValue if none. With showable set, only through what the game
        /// would show now.
        /// </summary>
        static int DialogDistance(BlueprintScriptableObject start, string kind, bool showable, out string found)
        {
            string[] marks = kind == "check" ? new string[0] : kind == "trade" ? new[] { "StartTrade" } : new[] { "StartCombat", "SwitchFaction", "Attack", "Hostile", "SwitchToEnemy", "JoinCombat" };
            found = null;
            var visited = new HashSet<BlueprintScriptableObject>();
            var open = new Queue<KeyValuePair<BlueprintScriptableObject, int>>();
            open.Enqueue(new KeyValuePair<BlueprintScriptableObject, int>(start, 0));
            while (open.Count > 0 && visited.Count < 400)
            {
                var at = open.Dequeue();
                BlueprintScriptableObject node = at.Key;
                if (node == null || !visited.Add(node)) continue;
                var next = new List<BlueprintScriptableObject>();
                Kingmaker.ElementsSystem.ActionList[] lists = null;
                var check = node as Kingmaker.DialogSystem.Blueprints.BlueprintCheck;
                var cue = node as Kingmaker.DialogSystem.Blueprints.BlueprintCue;
                var answer = node as Kingmaker.DialogSystem.Blueprints.BlueprintAnswer;
                var list = node as Kingmaker.DialogSystem.Blueprints.BlueprintAnswersList;
                var sequence = node as Kingmaker.DialogSystem.Blueprints.BlueprintCueSequence;
                try
                {
                    var anyCue = node as Kingmaker.DialogSystem.Blueprints.BlueprintCueBase;
                    if (showable && anyCue != null && !anyCue.CanShow()) continue;
                    if (showable && answer != null && !(answer.CanShow() && answer.CanSelect())) continue;
                }
                catch (Exception) { continue; }
                if (check != null) { if (marks.Length == 0) { found = "check " + check.Type + " DC " + check.DC; return at.Value; } next.Add(check.Success); next.Add(check.Fail); }
                if (cue != null) { lists = new[] { cue.OnShow, cue.OnStop }; if (cue.Answers != null) next.AddRange(cue.Answers.Cast<BlueprintScriptableObject>()); if (cue.Continue != null && cue.Continue.Cues != null) next.AddRange(cue.Continue.Cues.Cast<BlueprintScriptableObject>()); }
                if (answer != null) { lists = new[] { answer.OnSelect }; if (answer.NextCue != null && answer.NextCue.Cues != null) next.AddRange(answer.NextCue.Cues.Cast<BlueprintScriptableObject>()); }
                if (list != null && list.Answers != null) next.AddRange(list.Answers.Cast<BlueprintScriptableObject>());
                if (sequence != null && sequence.Cues != null) next.AddRange(sequence.Cues.Cast<BlueprintScriptableObject>());
                if (lists != null && marks.Length > 0)
                    foreach (var actions in lists)
                        if (actions != null && actions.Actions != null)
                            foreach (var action in actions.Actions)
                                if (action != null && marks.Any(m => action.GetType().Name.IndexOf(m, StringComparison.Ordinal) >= 0)) { found = action.GetType().Name + "(" + ActionTargets(action) + ")"; return at.Value; }
                foreach (var n in next) open.Enqueue(new KeyValuePair<BlueprintScriptableObject, int>(n, at.Value + 1));
            }
            return int.MaxValue;
        }
#endif

#if !COOP_STUBS
        static readonly System.Reflection.FieldInfo InteractionsField = typeof(Kingmaker.UnitLogic.Parts.UnitPartInteractions)
            .GetField("m_Interactions", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        /// <summary>
        /// True if clicking this unit starts the conversation: a DialogOnClick component on its blueprint, or a
        /// DialogOnClick / SpawnerInteractionDialog that the game put into its UnitPartInteractions (spawner ones only exist there).
        /// </summary>
        static bool OffersDialog(UnitEntityData unit, Kingmaker.DialogSystem.Blueprints.BlueprintDialog dialog)
        {
            foreach (var c in BlueprintExtenstions.GetComponents<Kingmaker.UnitLogic.Interaction.DialogOnClick>(unit.Blueprint))
                if (c != null && c.Dialog == dialog) return true;
            var part = unit.Get<Kingmaker.UnitLogic.Parts.UnitPartInteractions>();
            var list = part == null || InteractionsField == null ? null : InteractionsField.GetValue(part) as System.Collections.IEnumerable;
            if (list != null)
                foreach (object i in list)
                {
                    var onClick = i as Kingmaker.UnitLogic.Interaction.DialogOnClick;
                    if (onClick != null && onClick.Dialog == dialog) return true;
                    var spawner = i as Kingmaker.UnitLogic.Interaction.SpawnerInteractionDialog;   // a MonoBehaviour: Unity's != null also catches destroyed ones
                    if (spawner != null && spawner.Dialog == dialog) return true;
                }
            return false;
        }

        /// <summary>The unit blueprints named as speakers on the conversation's lines (DialogSpeaker.Blueprint), first lines first.</summary>
        static List<BlueprintUnit> DialogSpeakers(Kingmaker.DialogSystem.Blueprints.BlueprintDialog dialog)
        {
            var result = new List<BlueprintUnit>();
            var visited = new HashSet<BlueprintScriptableObject>();
            var open = new Queue<BlueprintScriptableObject>();
            if (dialog.FirstCue != null && dialog.FirstCue.Cues != null) foreach (var c in dialog.FirstCue.Cues) open.Enqueue(c);
            while (open.Count > 0 && visited.Count < 400)
            {
                BlueprintScriptableObject node = open.Dequeue();
                if (node == null || !visited.Add(node)) continue;
                var cue = node as Kingmaker.DialogSystem.Blueprints.BlueprintCue;
                var answer = node as Kingmaker.DialogSystem.Blueprints.BlueprintAnswer;
                var list = node as Kingmaker.DialogSystem.Blueprints.BlueprintAnswersList;
                var sequence = node as Kingmaker.DialogSystem.Blueprints.BlueprintCueSequence;
                var check = node as Kingmaker.DialogSystem.Blueprints.BlueprintCheck;
                var page = node as Kingmaker.DialogSystem.Blueprints.BlueprintBookPage;
                if (cue != null)
                {
                    if (cue.Speaker != null && !cue.Speaker.NoSpeaker && cue.Speaker.Blueprint != null && !result.Contains(cue.Speaker.Blueprint)) result.Add(cue.Speaker.Blueprint);
                    if (cue.Answers != null) foreach (var a in cue.Answers) open.Enqueue(a);
                    if (cue.Continue != null && cue.Continue.Cues != null) foreach (var c in cue.Continue.Cues) open.Enqueue(c);
                }
                if (answer != null && answer.NextCue != null && answer.NextCue.Cues != null) foreach (var c in answer.NextCue.Cues) open.Enqueue(c);
                if (list != null && list.Answers != null) foreach (var a in list.Answers) open.Enqueue(a);
                if (sequence != null && sequence.Cues != null) foreach (var c in sequence.Cues) open.Enqueue(c);
                if (check != null) { open.Enqueue(check.Success); open.Enqueue(check.Fail); }
                if (page != null) { if (page.Cues != null) foreach (var c in page.Cues) open.Enqueue(c); if (page.Answers != null) foreach (var a in page.Answers) open.Enqueue(a); }
            }
            return result;
        }

        /// <summary>
        /// A living unit in the current area that the conversation belongs to, or null: first one whose click starts it,
        /// else one whose blueprint speaks one of its lines (non-party before party, nearest to the main character first).
        /// </summary>
        static UnitEntityData SpeakerInArea(Kingmaker.DialogSystem.Blueprints.BlueprintDialog dialog)
        {
            if (dialog == null) return null;
            Game game = Game.Instance;
            UnitEntityData me = game.Player.MainCharacter.Value;
            var party = new HashSet<UnitEntityData>(game.Player.Party);
            // Not the party: companions speak lines in many conversations that belong to someone else.
            var here = game.State.Units.Where(u => u != null && u.IsInGame && !u.Descriptor.State.IsDead && u != me && !party.Contains(u) && !u.IsPlayerFaction)
                .OrderBy(u => me == null ? 0f : (u.Position - me.Position).magnitude).ToList();
            foreach (UnitEntityData u in here)
            {
                try { if (OffersDialog(u, dialog)) return u; } catch (Exception) { }
            }
            List<BlueprintUnit> speakers;
            try { speakers = DialogSpeakers(dialog); } catch (Exception) { return null; }
            foreach (BlueprintUnit speaker in speakers)
            {
                UnitEntityData u = here.FirstOrDefault(x => x.Blueprint == speaker);
                if (u != null) return u;
            }
            return null;
        }

        /// <summary>
        /// What a fight or trade action points at, e.g. "Vendor=DialogFirstSpeaker" or "Unit1=PlayerCharacter,Unit2=UnitFromSpawner".
        /// DialogFirstSpeaker / DialogCurrentSpeaker mean the unit the conversation was started with must be the right one.
        /// </summary>
        static string ActionTargets(Kingmaker.ElementsSystem.GameAction action)
        {
            var trade = action as Kingmaker.Designers.EventConditionActionSystem.Actions.StartTrade;
            if (trade != null) return "Vendor=" + EvaluatorName(trade.Vendor);
            var combat = action as Kingmaker.Designers.EventConditionActionSystem.Actions.StartCombat;
            if (combat != null) return "Unit1=" + EvaluatorName(combat.Unit1) + ",Unit2=" + EvaluatorName(combat.Unit2);
            var enemy = action as Kingmaker.Designers.EventConditionActionSystem.Actions.SwitchToEnemy;
            if (enemy != null) return "Target=" + EvaluatorName(enemy.Target);
            return "";
        }

        static string EvaluatorName(Kingmaker.ElementsSystem.UnitEvaluator e) { return e == null ? "none" : e.GetType().Name; }
#endif

#if !COOP_STUBS
        static HashSet<BlueprintBuff> _aiOnlyBuffs;
        /// <summary>What the first SkipBuff call found, for the instance code to Log once (Log is not static).</summary>
        static string AiOnlyBuffNote;

        /// <summary>
        /// Buffs that only steer enemy target choice: the Patience / Impatience / TargetedImpatience buffs named by the
        /// game's ImpatienceWatcherTickingResolve and ImpatienceCalmingPart components, and the buff carrying the ticking one.
        /// They change CombatAiData.DislikedTarget on the side that runs the AI and nothing a player sees.
        /// </summary>
        static bool SkipBuff(BlueprintBuff b)
        {
            if (b == null) return false;
            if (_aiOnlyBuffs == null)
            {
                var found = new HashSet<BlueprintBuff>();
                try
                {
                    foreach (var fact in ResourcesLibrary.GetBlueprints<Kingmaker.Blueprints.Facts.BlueprintUnitFact>())
                        if (fact != null) NoteAiOnlyBuffs(fact, found);
                }
                catch (Exception ex) { AiOnlyBuffNote = "could not list the AI-only buffs: " + ex.Message; }
                _aiOnlyBuffs = found;
                if (AiOnlyBuffNote == null) AiOnlyBuffNote = "buffs not copied between players (AI only): " + string.Join(", ", found.Select(x => x.name).ToArray());
            }
            if (_aiOnlyBuffs.Contains(b)) return true;
            // A buff met later that carries the ticking component (in case the list above missed it).
            if (NoteAiOnlyBuffs(b, _aiOnlyBuffs)) return true;
            return false;
        }

        /// <summary>Adds the buffs named by an Impatience component on this blueprint; true if the blueprint itself is the ticking buff.</summary>
        static bool NoteAiOnlyBuffs(BlueprintScriptableObject fact, HashSet<BlueprintBuff> into)
        {
            bool any = false;
            var components = fact.ComponentsArray;
            if (components == null) return false;
            foreach (var c in components)
            {
                var ticking = c as Kingmaker.Designers.Mechanics.Facts.Behavior.ImpatienceWatcherTickingResolve;
                if (ticking != null)
                {
                    any = true;
                    var self = fact as BlueprintBuff;
                    if (self != null) into.Add(self);
                    if (ticking.Impatience != null) into.Add(ticking.Impatience);
                    if (ticking.TargetedImpatience != null) into.Add(ticking.TargetedImpatience);
                    if (ticking.Patience != null) into.Add(ticking.Patience);
                }
                var calming = c as Kingmaker.Designers.Mechanics.Facts.Behavior.ImpatienceCalmingPart;
                if (calming != null)
                {
                    if (calming.Impatience != null) into.Add(calming.Impatience);
                    if (calming.TargetedImpatience != null) into.Add(calming.TargetedImpatience);
                    if (calming.Patience != null) into.Add(calming.Patience);
                }
            }
            return any;
        }
#else
        // The stand-ins do not model blueprint components; MatchBuffs (outside the #if) still needs the name.
        static bool SkipBuff(BlueprintBuff b) { return false; }
        static string AiOnlyBuffNote = null;
#endif

        static UnitEntityData Nearest(UnitEntityData from, Func<UnitEntityData, bool> wanted, float within)
        {
            UnitEntityData best = null;
            float bestDistance = within;
            foreach (UnitEntityData other in Game.Instance.State.Units)
            {
                if (other == from || !other.IsInGame || !wanted(other)) continue;
                float distance = (other.Position - from.Position).magnitude;
                if (distance <= bestDistance) { best = other; bestDistance = distance; }
            }
            return best;
        }
#if !COOP_STUBS
        // ================================================================ A. potions, scrolls, wands
        //
        // Quick slots: a usable item in a belt slot gives its wearer an Ability fact whose SourceItem is the item
        // (ItemEntity.OnDidEquipped -> UnitHelper.AddFact(Wielder, BlueprintItemEquipment.Ability) -> fact.SourceItem
        // = item; BlueprintAbility.GetTargetCollection is UnitDescriptor.Abilities). Clicking it is an ordinary
        // UnitUseAbility whose Spell.Fact is that fact; AbilityData.Spend calls SourceItem.SpendCharges(Caster).
        // The order is "run and sent", so each copy spends once on its own copy of the item.
        //
        // The old relay sent only the ability's blueprint with an empty spellbook. The host then took the FIRST fact
        // in Abilities with that blueprint, which can be another item giving the same spell (a potion and a wand of
        // the same spell), or nothing at all for a variant. This tags the order with the item and its slot, in the
        // SpellbookGuid string, which is empty for item abilities anyway: no change to the wire format.
        // A host without this code reads the tag as an unknown spellbook and logs "could not find ability", which
        // is what happens today for anything it cannot match. Bump Protocol.Version anyway so the mismatch is named.

        const string ItemTagPrefix = "item:";

        static bool IsItemTag(string spellbookGuid)
        {
            return spellbookGuid != null && spellbookGuid.StartsWith(ItemTagPrefix, StringComparison.Ordinal);
        }

        /// <summary>"item:&lt;item blueprint&gt;:&lt;index in Body.AllSlots or -1&gt;" for an ability that comes from an item, else "".</summary>
        static string ItemTag(UnitEntityData unit, AbilityData spell)
        {
            ItemEntity item = spell != null ? spell.SourceItem : null;
            if (item == null || item.Blueprint == null) return "";
            int index = -1, i = 0;
            foreach (ItemSlot slot in unit.Body.AllSlots)
            {
                if (ReferenceEquals(slot.MaybeItem, item)) { index = i; break; }
                i++;
            }
            return ItemTagPrefix + item.Blueprint.AssetGuid + ":" + index.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Host (and other clients): the same item's ability on this copy of the unit, preferring the same slot.</summary>
        static AbilityData FindItemAbility(UnitEntityData unit, string abilityGuid, string tag)
        {
            string[] parts = tag.Substring(ItemTagPrefix.Length).Split(':');
            string itemGuid = parts[0];
            int wantedIndex = -1;
            if (parts.Length > 1) int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out wantedIndex);

            Ability fact = null;
            int i = 0;
            foreach (ItemSlot slot in unit.Body.AllSlots)
            {
                ItemEntity item = slot.MaybeItem;
                if (item != null && item.Blueprint != null && item.Blueprint.AssetGuid == itemGuid && item.Ability != null)
                {
                    if (fact == null || i == wantedIndex) fact = item.Ability;
                    if (i == wantedIndex) break;
                }
                i++;
            }
            if (fact == null)
            {
                // Not in a slot here (equipment sync behind?): any fact on the unit that the same item gave.
                foreach (Ability candidate in unit.Descriptor.Abilities.Enumerable)
                    if (candidate.SourceItem != null && candidate.SourceItem.Blueprint != null && candidate.SourceItem.Blueprint.AssetGuid == itemGuid) { fact = candidate; break; }
            }
            if (fact == null) return null;
            if (fact.Blueprint.AssetGuid == abilityGuid) return fact.Data;

            // A variant of the item's ability (AbilityVariants): the game builds it as new AbilityData(parent, variant),
            // which keeps the parent's Fact and so its SourceItem.
            BlueprintAbility variant = ResourcesLibrary.TryGetBlueprint<BlueprintAbility>(abilityGuid);
            return variant != null ? new AbilityData(fact.Data, variant) : null;
        }

        /// <summary>
        /// Hook, after ItemEntity.SpendCharges(UnitDescriptor user) on a client. The client spent its own copy before
        /// the host did; without a hold the next belongings tick puts the potion back (ApplyInventory fills every
        /// shortfall) and takes it away again a second later. NoteLocalTrade keeps this copy's count of that item until
        /// the host's count agrees, or 10 s pass (then the host's figure wins: the host could not use it).
        /// </summary>
        public void AfterSpendCharges(ItemEntity item, bool spent)
        {
            if (!spent || ApplyingRemote || item == null || item.Blueprint == null || !Mirroring || Session.Mode != SessionMode.Client) return;
            if (!ReferenceEquals(item.Collection, Game.Instance.Player.Inventory)) return;   // not the party's shared stash
            Session.NoteLocalTrade(new[] { item.Blueprint.AssetGuid });
        }

        /// <summary>
        /// Hook, prefix on ItemEntity.TryUseFromInventory(user, target): the inventory window's "use" (right click or
        /// drag on a portrait, only out of combat). It is not a unit order: it casts at once through RuleCastSpell and
        /// spends the item, so OnLocalRun never sees it. On a client it is sent to the host instead and skipped here;
        /// the host's buffs (MatchBuffs), hit points (snapshot) and item count (ApplyInventory) then reach this copy.
        /// Returns false to skip the original; result is what the UI is told (true: no error sound).
        /// </summary>
        public bool OnUseFromInventory(ItemEntity item, UnitEntityData user, TargetWrapper target, out bool result)
        {
            result = true;
            if (ApplyingRemote || !IsWelcomedClient || item == null || item.Blueprint == null || user == null) return true;
            var v = new Dictionary<string, string> { { "item", item.Blueprint.AssetGuid }, { "user", HostId(user) } };
            UnitEntityData on = target != null ? target.Unit : null;
            if (on != null) v["target"] = HostId(on);
            if (!ConfirmItemUseDue(v)) return false;
            Session.SendGame("item.use", v);
            Log("Asked the host to use " + item.Blueprint.name + " (" + user.CharacterName + (on != null ? " on " + on.CharacterName : "") + ")");
            return false;
        }

        void ApplyItemUse(Dictionary<string, string> v, int fromPlayer)
        {
            UnitEntityData user = FindUnit(Value(v, "user"));
            if (user == null) { Log("Item use from player " + fromPlayer + ": unknown user " + Value(v, "user")); return; }
            if (Session.OwnerOf(user.UniqueId) != fromPlayer) { Log("Item use from player " + fromPlayer + " ignored: " + user.CharacterName + " is not theirs"); return; }
            UnitEntityData target = string.IsNullOrEmpty(Value(v, "target")) ? user : FindUnit(Value(v, "target"));
            if (target == null) target = user;
            string guid = Value(v, "item");
            ItemEntity found = null;
            foreach (ItemEntity item in Game.Instance.Player.Inventory.Items)
                if (item != null && item.Blueprint != null && item.Blueprint.AssetGuid == guid && item.IsUsableFromInventory)
                {
                    found = item;
                    if (item.HoldingSlot == null) break;   // prefer a loose one over one in a belt slot
                }
            if (found == null) { Log("Item use from player " + fromPlayer + ": no usable " + guid + " in the host's inventory (or in combat)"); return; }
            bool ok;
            ApplyingRemote = true;
            try { ok = found.TryUseFromInventory(user, new TargetWrapper(target)); }
            finally { ApplyingRemote = false; }
            Log("Used " + found.Blueprint.name + " for player " + fromPlayer + " (" + user.CharacterName + " on " + target.CharacterName + "): " + (ok ? "done" : "the game refused"));
        }

        // ================================================================ B. camping
        //
        // Camping is host-only. A client never starts the camp here: its marker click, its click on a camp fire
        // and its camp button are turned into a request; the host camps (camp screen, roles, cooking, encounter
        // roll, clock, rations) and, when the camp is over, sends a save so every copy has the same clock, rations,
        // weariness, CampingState and whatever the night spawned.

        /// <summary>Client: the host is in its camp screen or asleep (between camp.start and camp.end).</summary>
        public bool HostCamping { get; private set; }
        /// <summary>Host: start the camp at once when a client asks (false: only tell the host's player).</summary>
        public static bool AutoCampOnRequest = true;

        bool IsWelcomedClient { get { return Mirroring && Session.Mode == SessionMode.Client && Session.HostDecidesOutcomes; } }

        /// <summary>Hook, prefix on RestController.SpawnCampPlace(Vector3 worldPosition): the "place camp" click. False skips it.</summary>
        public bool OnSpawnCampPlace(Vector3 worldPosition)
        {
            if (ApplyingRemote || !IsWelcomedClient) return true;
            var inv = CultureInfo.InvariantCulture;
            Session.SendGame("camp.ask", new Dictionary<string, string> { { "x", worldPosition.x.ToString("R", inv) }, { "y", worldPosition.y.ToString("R", inv) }, { "z", worldPosition.z.ToString("R", inv) } });
            Log("Asked the host to camp here");
            return false;
        }

        /// <summary>Hook, prefix on RestInteraction.OnInteract(UnitEntityData user) (a camp fire clicked). The click's
        /// UnitInteractWithObject is already relayed by position, so on a client only the local camp is skipped.</summary>
        public bool OnRestInteract(UnitEntityData user)
        {
            if (ApplyingRemote || !IsWelcomedClient) return true;
            Once("camp-interact", "Camp fire used here: the host camps for everyone (the order went to the host)");
            return false;
        }

        /// <summary>Hook, prefix on RestController.Start(CampPlaceView campPlace): every way into the camp (camp fire,
        /// world-map camp button via RestCampController.ShowRestUI, scripted camp). Skipped on a client.</summary>
        public bool OnRestStart(CampPlaceView campPlace)
        {
            if (ApplyingRemote || !IsWelcomedClient) return true;
            if (campPlace == null) Session.SendGame("camp.ask", new Dictionary<string, string>());   // world map: no position
            Log("Camp start skipped here: the host camps for everyone");
            return false;
        }

        /// <summary>Hook, postfix on RestController.Start(CampPlaceView campPlace) (host).</summary>
        public void AfterRestStart(CampPlaceView campPlace)
        {
            if (!Mirroring || Session.Mode != SessionMode.Host || _campOpen) return;
            _campOpen = true;
            Session.SendGame("camp.start", new Dictionary<string, string>());
            Log("Camp started on the host");
        }

        bool _campOpen;          // host: between camp.start and camp.end
        bool _wasRestMode;

        /// <summary>Hook, postfix on RestController.Stop() (host). Stop moves the party to its camp positions, runs the
        /// camp's end actions, and calls Game.MatchTimeOfDay; the clock, rations, weariness and camp state are the host's.</summary>
        public void AfterRestStop()
        {
            if (!Mirroring || Session.Mode != SessionMode.Host || !_campOpen) return;
            _campOpen = false;
            Session.SendGame("camp.end", new Dictionary<string, string>());
            Session.RequestHandoff("the party camped");
            Log("Camp over on the host; a save for the others is due");
        }

        /// <summary>Hook, postfix on RestController.StartRandomEncounter(bool enemiesSpotted) (host): note it.</summary>
        public void AfterCampEncounter(bool started)
        {
            if (!Mirroring || Session.Mode != SessionMode.Host || !started) return;
            Log("A camp encounter started on the host; its enemies exist only here until the save after the fight");
            Session.SendGame("camp.encounter", new Dictionary<string, string>());
        }

        void ApplyCampAsk(Dictionary<string, string> v, int fromPlayer)
        {
            Game game = Game.Instance;
            if (game.CurrentMode == GameModeType.Rest) return;
            if (!ConfirmCampAskDue(fromPlayer)) return;
            if (!v.ContainsKey("x"))
            {
                Log("Player " + fromPlayer + " asks to camp (on the world map): use the camp button here");
                return;
            }
            var inv = CultureInfo.InvariantCulture;
            var p = new Vector3(float.Parse(v["x"], inv), float.Parse(v["y"], inv), float.Parse(v["z"], inv));
            if (game.Player.IsInCombat) { Log("Player " + fromPlayer + " asks to camp, but the party is in combat"); return; }
            Log("Player " + fromPlayer + " asks to camp at (" + p.x.ToString("0.0") + ", " + p.y.ToString("0.0") + ", " + p.z.ToString("0.0") + ")");
            ApplyingRemote = true;
            try { RestController.SpawnCampPlace(p); }
            finally { ApplyingRemote = false; }
            ConfirmCampPlacedNote();
            if (!AutoCampOnRequest) return;

            // The camp fire just placed (the nearest RestInteraction); the party leader walks to it like after a click.
            RestInteraction best = null;
            float bestDistance = 5f;
            foreach (RestInteraction fire in UnityEngine.Object.FindObjectsOfType<RestInteraction>())
            {
                if (fire == null || !fire.isActiveAndEnabled) continue;
                float d = Vector3.Distance(fire.transform.position, p);
                if (d < bestDistance) { best = fire; bestDistance = d; }
            }
            UnitEntityData leader = game.Player.MainCharacter.Value;
            if (best == null || leader == null) { Log("No camp fire appeared at the asked spot (camping not allowed here?)"); return; }
            ApplyingRemote = true;
            try { leader.Commands.Run(new UnitInteractWithObject(best)); }
            finally { ApplyingRemote = false; }
        }

        // ================================================================ C. cutscenes
        //
        // Cutscenes start from area scripts and dialogue (PlayCutscene game action), NPC roaming
        // (UnitRoamingController) and the camp (RestController.PlayCutscene). The first two run on every copy, the
        // camp only on the host. The game has no "skip cutscene" (no such command, key or string in 2.1.7b), so
        // there is nothing to relay for a skip. This only watches: the host names each foreground cutscene it starts
        // and finishes; a client logs any that it does not play, or still plays well after the host finished.

        readonly Dictionary<string, string> _localCutscenes = new Dictionary<string, string>();   // guid -> name, playing here
        readonly Dictionary<string, float> _hostEndedAt = new Dictionary<string, float>();         // client: guid -> when the host finished
        const float CutsceneLagSeconds = 20f;
        /// <summary>Client: stop a cutscene the host finished long ago and ask for the host's save (off until seen in a run).</summary>
        public static bool CutsceneCatchUp = false;

        static bool Foreground(CutscenePlayerData data)
        {
            return data != null && data.Cutscene != null && !data.Cutscene.IsBackground;
        }

        /// <summary>Hook, postfix on CutscenePlayerData.Start(bool queued).</summary>
        public void AfterCutsceneStart(CutscenePlayerData data)
        {
            if (!Mirroring || !Foreground(data)) return;
            string guid = data.Cutscene.AssetGuid;
            _localCutscenes[guid] = data.Cutscene.name;
            if (Session.Mode == SessionMode.Host) Session.SendGame("cutscene.start", new Dictionary<string, string> { { "guid", guid }, { "name", data.Cutscene.name } });
            Log("Cutscene started here: " + data.Cutscene.name);
        }

        /// <summary>Hooks, postfix on CutscenePlayerData.set_IsFinished(bool value) with value true, and on CutscenePlayerData.Stop().</summary>
        public void AfterCutsceneEnd(CutscenePlayerData data, bool stopped)
        {
            if (!Mirroring || !Foreground(data)) return;
            string guid = data.Cutscene.AssetGuid;
            if (!_localCutscenes.Remove(guid)) return;   // Stop after finishing, or never seen starting
            _hostEndedAt.Remove(guid);
            if (Session.Mode == SessionMode.Host) Session.SendGame("cutscene.end", new Dictionary<string, string> { { "guid", guid }, { "name", data.Cutscene.name }, { "stopped", stopped ? "1" : "0" } });
            Log("Cutscene " + (stopped ? "stopped" : "finished") + " here: " + data.Cutscene.name);
        }

        void GapsTick()
        {
            // Host: RestController.Stop() has no caller in Assembly-CSharp that the call search finds, so the end of
            // the camp is also taken from the game mode: Rest (8) on, then off. StartScripted(false) (FakePartyRest
            // from a conversation, which runs on every copy) enters Rest mode without Start; it is announced too.
            if (Session != null && Session.Mode == SessionMode.Host && InGame)
            {
                bool rest = Game.Instance.IsModeActive(GameModeType.Rest);
                if (rest && !_wasRestMode) AfterRestStart(null);
                if (!rest && _wasRestMode) AfterRestStop();
                _wasRestMode = rest;
            }
            else if (Session == null || Session.Mode != SessionMode.Host) { _campOpen = false; _wasRestMode = false; }   // not left over for the next hosting
            if (Session == null || Session.Mode != SessionMode.Client) HostCamping = false;
            if (_hostEndedAt.Count == 0 || Session == null || Session.Mode != SessionMode.Client) return;
            float now = Time.realtimeSinceStartup;
            foreach (var kv in new List<KeyValuePair<string, float>>(_hostEndedAt))
            {
                if (now - kv.Value < CutsceneLagSeconds) continue;
                _hostEndedAt.Remove(kv.Key);
                string name;
                if (!_localCutscenes.TryGetValue(kv.Key, out name)) continue;
                Log("Cutscene '" + name + "' is still playing here " + CutsceneLagSeconds + " s after the host finished it" + (CutsceneCatchUp ? "; stopping it and asking for the host's save" : ""));
                if (!CutsceneCatchUp) continue;
                foreach (CutscenePlayerData playing in CutscenePlayerData.Queue)
                    if (playing != null && playing.Cutscene != null && playing.Cutscene.AssetGuid == kv.Key) { playing.Stop(); break; }
                Session.RequestResync();
            }
        }

        /// <summary>The new game messages. True when the topic was one of them.</summary>
        bool OnGapMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            switch (topic)
            {
                case "item.use":
                    if (Session.Mode == SessionMode.Host && InGame) ApplyItemUse(v, fromPlayer);
                    return true;
                case "camp.ask":
                    if (Session.Mode == SessionMode.Host && InGame) ApplyCampAsk(v, fromPlayer);
                    return true;
                case "camp.start":
                    if (Session.Mode == SessionMode.Client) { HostCamping = true; Log("The host is camping; a save follows when the camp is over"); }
                    return true;
                case "camp.end":
                    if (Session.Mode == SessionMode.Client) { HostCamping = false; Log("The host's camp is over"); }
                    return true;
                case "camp.encounter":
                    if (Session.Mode == SessionMode.Client) Log("The host's camp was attacked; those enemies are not on this copy until the save after the fight");
                    return true;
                case "cutscene.start":
                    if (Session.Mode == SessionMode.Client)
                        Log("Host started cutscene " + Value(v, "name") + (_localCutscenes.ContainsKey(Value(v, "guid")) ? " (playing here too)" : " (not playing here yet)"));
                    return true;
                case "cutscene.end":
                    if (Session.Mode == SessionMode.Client && _localCutscenes.ContainsKey(Value(v, "guid")))
                        _hostEndedAt[Value(v, "guid")] = Time.realtimeSinceStartup;
                    return true;
            }
            return false;
        }
#endif
        #region confirm
        // Audit of relays for two failure patterns seen in the game: (a) telling the other copies about something
        // before this copy's game has really done it, or more than once; (b) relying on a later game tick that does
        // not come while paused. Verified in the 2.1.7b IL: pausing is Game.StartMode(Pause); UnitGroupsController
        // ticks in Default, Dialog and Cutscene only, and EntityCreationController (which moves a spawned unit into
        // the area's state) in Default, Dialog, Cutscene, Rest, GlobalMap, Kingdom and KingdomSettlement, not Pause.

        readonly Dictionary<string, float> _confirmSeen = new Dictionary<string, float>();
        readonly Dictionary<string, float> _confirmLogged = new Dictionary<string, float>();

        /// <summary>True the first time a key is seen within `seconds` (real time); false for a repeat.</summary>
        bool ConfirmFirst(string key, float seconds)
        {
            float now = Time.realtimeSinceStartup, last;
            if (_confirmSeen.Count > 500)
                foreach (string old in _confirmSeen.Where(kv => now - kv.Value > 60f).Select(kv => kv.Key).ToList()) _confirmSeen.Remove(old);
            if (_confirmSeen.TryGetValue(key, out last) && now - last < seconds) return false;
            _confirmSeen[key] = now;
            return true;
        }

        /// <summary>One log line per kind every 10 s at most.</summary>
        void ConfirmLog(string kind, string text)
        {
            float now = Time.realtimeSinceStartup, last;
            if (_confirmLogged.TryGetValue(kind, out last) && now - last < 10f) return;
            _confirmLogged[kind] = now;
            Log("Co-op: " + text);
        }

        static bool ConfirmPaused
        {
            get { Game game = Game.Instance; return game != null && (game.IsPaused || game.CurrentMode == GameModeType.Pause); }
        }

        // ---------------------------------------------------------------- attack factions (pattern b)

        /// <summary>After AttackFactions.Match on a client: rebuild the unit's group cache now. The game leaves it to
        /// UnitGroupsController.Tick, which does not run while paused, so IsEnemy stayed stale until unpausing.
        /// UnitGroup.UpdateAttackFactionsCache only rebuilds the list from the members; the tick does the same again.</summary>
        void ConfirmRefreshGroup(UnitEntityData unit)
        {
#if !COOP_STUBS
            if (unit == null || unit.Group == null) return;
            unit.Group.UpdateAttackFactionsCache();
            if (ConfirmPaused) ConfirmLog("attack-paused", unit.CharacterName + ": hostility set from the host while paused; applied at once instead of on the next unpaused tick");
#endif
        }

        // ---------------------------------------------------------------- summons (patterns a and b)

        /// <summary>Host: false for a repeat announcement of the same summoned unit.</summary>
        bool ConfirmFirstSummonAnnounce(string id) { return ConfirmFirst("summon.sent|" + id, 5f); }

        /// <summary>Client: false for a repeat of the same host summon (the alias may not be there yet).</summary>
        bool ConfirmFirstSummonSeen(string hostId)
        {
            if (ConfirmFirst("summon.seen|" + hostId, 5f)) return true;
            ConfirmLog("summon-repeat", "the host's summon " + hostId + " was announced again; made once only");
            return false;
        }

        /// <summary>True while the game holds this unit in its creation queue: spawned, not yet in the area's state.</summary>
        static bool ConfirmWaitingToEnter(UnitEntityData unit)
        {
#if !COOP_STUBS
            if (unit == null || Game.Instance == null || Game.Instance.EntityCreator == null) return false;
            foreach (Kingmaker.Controllers.EntityCreationController.CreateEntry entry in Game.Instance.EntityCreator.CreationQueue)
                if (ReferenceEquals(entry.Entity, unit)) return true;
#endif
            return false;
        }

        /// <summary>Client, after making the host's summon: say so when the game will only add it after unpausing.
        /// PairSummons keeps the pair meanwhile (it used to drop it, as the unit was not in State.Units yet).</summary>
        void ConfirmSummonMade(UnitEntityData made, string name)
        {
            if (ConfirmWaitingToEnter(made) && ConfirmPaused)
                ConfirmLog("summon-paused", "the host's summon " + name + " is made; the game adds it to the area when unpaused (pairing kept)");
        }

        // ---------------------------------------------------------------- rest relay (pattern a: repeats)

        /// <summary>Host: one "rested" per character per game moment. The kingdom's day advance and level-ups also
        /// call ApplyRest, sometimes several times at the same game time; the copies need only one.</summary>
        bool ConfirmFirstRest(UnitEntityData unit)
        {
            string key = "rested|" + unit.UniqueId + "|" + Game.Instance.TimeController.GameTime.Ticks;
            if (ConfirmFirst(key, 5f)) return true;
            ConfirmLog("rest-repeat", unit.CharacterName + " rested again at the same game time; not sent twice");
            return false;
        }

        // ---------------------------------------------------------------- vendor deals (pattern a)

        /// <summary>Set by Main when the postfix on VendorLogic.Deal is installed. Without it the deal is sent from
        /// the prefix as before.</summary>
        public static bool ConfirmDealPostfix;

        Dictionary<string, string> _confirmDeal;
        List<string> _confirmDealTouched;
        long _confirmDealMoneyBefore, _confirmDealMoney;
        int _confirmDealFrame = -1;

        /// <summary>Client, prefix on Deal: keep the deal until the game has made it. True when held.</summary>
        bool ConfirmHoldDeal(Dictionary<string, string> v, List<string> touched, long money)
        {
            if (!ConfirmDealPostfix) return false;
            _confirmDeal = v; _confirmDealTouched = touched; _confirmDealMoney = money;
            _confirmDealMoneyBefore = Game.Instance.Player.Money;
            _confirmDealFrame = Time.frameCount;
            return true;
        }

        /// <summary>Client, postfix on VendorLogic.Deal(): send the deal only if gold moved as planned. Deal buys an
        /// item only when SpendMoney succeeds and returns the rest (ReturnItems), so a short purse means a partial
        /// deal; then nothing is sent and the host's belongings and gold are copied back as usual.</summary>
        public void ConfirmAfterDeal(VendorLogic vendor)
        {
            Dictionary<string, string> v = _confirmDeal;
            _confirmDeal = null;
            if (v == null || _confirmDealFrame != Time.frameCount || !Mirroring || Session.Mode != SessionMode.Client) return;   // held by this same call only
            long moved = Game.Instance.Player.Money - _confirmDealMoneyBefore;
            if (moved != _confirmDealMoney)
            {
                Log("Co-op: the deal went differently here (gold " + moved + ", planned " + _confirmDealMoney + "); not sent, the host's belongings will be copied back");
                return;
            }
            Session.SendGame("trade", v);
            Session.NoteLocalTrade(_confirmDealTouched);
        }

        // ---------------------------------------------------------------- inventory use (pattern a: repeats)

        /// <summary>Client: the item is not spent here until the host's count arrives, so a second click on the same
        /// potion soon after would make the host use two. One request per item, user and target per 2 s.</summary>
        bool ConfirmItemUseDue(Dictionary<string, string> v)
        {
            string key = "item.use|" + Value(v, "item") + "|" + Value(v, "user") + "|" + Value(v, "target");
            if (ConfirmFirst(key, 2f)) return true;
            ConfirmLog("item-repeat", "the same item use was asked again within 2 s; sent once only");
            return false;
        }

        // ---------------------------------------------------------------- exits, the world map, camping

        /// <summary>Host: note on the exit answer when the party will only walk after unpausing.</summary>
        static string ConfirmExitNote(string result)
        {
            if (result == null || result.StartsWith("fail") || !ConfirmPaused) return result;
            return result + " (the host's game is paused; they walk when it continues)";
        }

        /// <summary>Client: the host's exit answer, worded by its result.</summary>
        void ConfirmExitAnswer(Dictionary<string, string> v)
        {
            string result = Value(v, "result");
            if (result.StartsWith("fail"))
                Log("Co-op: the host could not lead the party to the exit: " + result.Substring(Math.Min(result.Length, 6)));
            else
                Log("The host is leading the party to the exit: " + result + (Value(v, "loot") == "1" ? ". Loot is still lying here, so the host will be asked to collect it or leave first." : ""));
        }

        /// <summary>Host: a world-map request while paused. Pausing pushes the Pause mode over GlobalMap, so the
        /// usual "not on the world map" refusal would be misleading.</summary>
        static string ConfirmMapPaused()
        {
            Game game = Game.Instance;
            if (game.CurrentMode == GameModeType.Pause && game.IsModeActive(GameModeType.GlobalMap)) return "fail: the host's game is paused on the world map";
            return null;
        }

        /// <summary>Host: one camp request per player per 3 s (a marker click and a camp start can both ask).</summary>
        bool ConfirmCampAskDue(int fromPlayer)
        {
            if (ConfirmFirst("camp.ask|" + fromPlayer, 3f)) return true;
            ConfirmLog("camp-repeat", "player " + fromPlayer + " asked to camp again within 3 s; ignored");
            return false;
        }

        /// <summary>Host: after placing the camp fire for a client while paused.</summary>
        void ConfirmCampPlacedNote()
        {
            if (ConfirmPaused) ConfirmLog("camp-paused", "camp fire placed for a client while paused; the game adds it and the leader walks there when unpaused");
        }
        #endregion
        #region players
#if !COOP_STUBS
        // ================================================================ players: what a player does besides fighting
        //
        // Loads, the party screen, mercenaries, respecs, the stealth button, weapon sets, dropping items. Each was
        // traced in the game's code (see REPORT.md of the "players" thread); none has been run in the game yet.

        readonly Dictionary<string, float> _playersSaidAt = new Dictionary<string, float>();

        /// <summary>One "Co-op: ..." line per key at most every ten seconds.</summary>
        void PlayersSay(string key, string text)
        {
            float now = Time.realtimeSinceStartup, at;
            if (_playersSaidAt.TryGetValue(key, out at) && now - at < 10f) return;
            _playersSaidAt[key] = now;
            Log("Co-op: " + text);
        }

        // ---------------------------------------------------------------- loading a save

        float _playersOwnLoadUntil = -1f;
        bool _hostLoadPending, _hostLoadSawLoading;
        float _hostLoadAt;

        /// <summary>Called by LoadSave: the next Game.LoadGame (also the one MainMenu.EnterGame makes later) is the mod's own.</summary>
        void PlayersOwnLoad()
        {
            _playersOwnLoadUntil = Time.realtimeSinceStartup + 60f;
            _wantedWeaponSet.Clear(); _sentWeaponSet.Clear();
        }

        /// <summary>
        /// Hook, prefix on Game.LoadGame(SaveInfo saveInfo): every load the game makes (F9 quick load via
        /// Game.LoadQuickSave, the load window, the game-over screen, MainMenu.EnterGame). On a joined client, a load
        /// of its own, made in an area, is cancelled and turned into a request for the host's save. On the host a
        /// load is let through, and a save for the others follows once it is finished. False cancels the load.
        /// </summary>
        public bool OnGameLoad(SaveInfo saveInfo)
        {
            if (!Mirroring) return true;
            if (Session.Mode == SessionMode.Host)
            {
                _hostLoadPending = true; _hostLoadSawLoading = false; _hostLoadAt = Time.realtimeSinceStartup;
                return true;
            }
            if (!Session.Welcomed || !Session.AutoLoadSaves || Time.realtimeSinceStartup < _playersOwnLoadUntil || !InGame) return true;   // automatic loads off: the player manages saves
            if (UnityEngine.Object.FindObjectOfType<MainMenu>() != null) return true;   // the main menu: as before
            bool stuck = Game.Instance.CurrentMode == GameModeType.GameOver;
            PlayersSay("load", "loading a save of your own is blocked while you are joined (it would put you out of step with the host); asked the host for its current save instead"
                + (saveInfo != null ? " (wanted: '" + saveInfo.Name + "')" : ""));
            Session.RequestResync(stuck);
            return false;
        }

        // ---------------------------------------------------------------- the party screen

        bool _groupScreenOpen;
        float _hostChosePartyAt = -100f;

        /// <summary>Hook, postfix on GroupManager.Show(bool state): the party screen opens or closes here.</summary>
        public void AfterGroupScreenShow(bool state) { _groupScreenOpen = state; }

        static string PartyIds(IEnumerable<Kingmaker.EntitySystem.Entities.UnitReference> refs)
        {
            return string.Join(",", refs.Select(r => r.UniqueId).Where(id => !string.IsNullOrEmpty(id)).ToArray());
        }

        /// <summary>
        /// Hook, prefix on GroupManager.SetGroup(List&lt;UnitReference&gt; newCompanions) (private), the party screen's
        /// confirm, which calls Player.ReInitPartyCharacters. On the world map the screen's own confirm action then
        /// calls GlobalMapRules.ChangePartyOnMap (time passes for the trip to the capital). A client's choice is
        /// made here as before and also sent to the host, which makes the same calls when it can; if it cannot,
        /// the state check brings the host's save, as it did before.
        /// </summary>
        public void OnPartyChosen(List<Kingmaker.EntitySystem.Entities.UnitReference> newCompanions)
        {
            if (ApplyingRemote || !Mirroring || newCompanions == null || !InGame) return;
            if (Session.Mode == SessionMode.Host) { _hostChosePartyAt = Time.realtimeSinceStartup; return; }
            if (!IsWelcomedClient) return;
            var v = new Dictionary<string, string>
            {
                { "ids", PartyIds(newCompanions) }, { "area", AreaId },
                { "map", Game.Instance.CurrentMode == GameModeType.GlobalMap ? "1" : "0" }
            };
            Session.SendGame("players.party", v);
            PlayersSay("party", "party chosen here; asked the host to take the same party (if it cannot, its save replaces this choice)");
        }

        static UnitEntityData RosterUnit(string id)
        {
            Player player = Game.Instance.Player;
            foreach (UnitEntityData u in player.AllCharacters) if (u != null && u.UniqueId == id) return u;
            foreach (var r in player.RemoteCompanions) if (r.UniqueId == id && r.Value != null) return r.Value;
            foreach (var r in player.PartyCharacters) if (r.UniqueId == id && r.Value != null) return r.Value;
            return null;
        }

        void ApplyPartyAsk(Dictionary<string, string> v, int fromPlayer)
        {
            Player player = Game.Instance.Player;
            GameModeType mode = Game.Instance.CurrentMode;
            string why = null;
            var wanted = new List<Kingmaker.EntitySystem.Entities.UnitReference>();
            if (_groupScreenOpen) why = "the host has the party screen open itself";
            else if (Time.realtimeSinceStartup - _hostChosePartyAt < 30f) why = "the host chose the party itself moments ago";
            else if (mode != GameModeType.Default && mode != GameModeType.Pause && mode != GameModeType.GlobalMap) why = "the host is busy (" + mode + ")";
            else if (Value(v, "area") != AreaId) why = "the host is in another area";
            else if (Value(v, "map") == "1" && mode != GameModeType.GlobalMap) why = "the host is not on the world map";
            else
            {
                foreach (string id in Value(v, "ids").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    UnitEntityData unit = RosterUnit(id);
                    if (unit == null) { why = "the host does not have one of the chosen characters (" + id + ")"; break; }
                    wanted.Add(unit);
                }
                UnitEntityData main = player.MainCharacter.Value;
                if (why == null && (wanted.Count == 0 || wanted.Count > 6)) why = "a party of " + wanted.Count;
                if (why == null && main != null && !wanted.Any(r => r.UniqueId == main.UniqueId)) why = "the main character is not in it";
            }
            if (why != null)
            {
                Log("Co-op: party chosen by " + Session.PlayerName(fromPlayer) + " not taken: " + why + "; the state check will bring them the host's party");
                Session.SendGame("players.party.answer", new Dictionary<string, string> { { "result", "not taken: " + why } });
                return;
            }
            ApplyingRemote = true;
            try
            {
                player.ReInitPartyCharacters(wanted);
                // As the screen's own confirm on the world map does (IngameMenuManager.ChangePartyOnMap: always, its
                // "unchanged" test compares two different lists). Moves the clock by the trip to the capital.
                if (Value(v, "map") == "1" && Kingmaker.Globalmap.GlobalMapRules.Instance != null) Kingmaker.Globalmap.GlobalMapRules.Instance.ChangePartyOnMap();
            }
            finally { ApplyingRemote = false; }
            Session.MarkStoryChanged();
            Log("Co-op: party chosen by " + Session.PlayerName(fromPlayer) + " taken: " + string.Join(", ", player.Party.Select(u => u.CharacterName).ToArray()));
            Session.SendGame("players.party.answer", new Dictionary<string, string> { { "result", "taken" } });
        }

        // ---------------------------------------------------------------- mercenaries, dismissing, respec

        /// <summary>Hook, prefix on GroupManagerBase.DismissCompanion(UnitReference unitReference). False cancels it.</summary>
        public bool OnDismissCompanion(Kingmaker.EntitySystem.Entities.UnitReference unitReference)
        {
            if (ApplyingRemote || !IsWelcomedClient) return true;
            UnitEntityData unit = unitReference.Value;
            PlayersSay("dismiss", "dismissing " + (unit != null ? unit.CharacterName : "a companion") + " is up to the host in co-op (it is for good); nothing was changed here");
            return false;
        }

        /// <summary>Hook, prefix on Player.CreateCustomCompanion(successCallback, xp, importable): a mercenary's
        /// character creation, started by a conversation that runs on every copy. Only the host's copy creates it.</summary>
        public bool OnCreateCustomCompanion()
        {
            if (ApplyingRemote || !IsWelcomedClient) return true;
            PlayersSay("mercenary", "the host creates the new mercenary; it reaches you with the host's save afterwards");
            return false;
        }

        /// <summary>Hook, prefix on Player.RespecCompanion(UnitEntityData unit, Action successCallback). The window
        /// has already closed (CharSelectWindow.OnButtonOk closes it first), so cancelling leaves nothing open.</summary>
        public bool OnRespecCompanion(UnitEntityData unit)
        {
            if (ApplyingRemote || !IsWelcomedClient) return true;
            PlayersSay("respec", "rebuilding " + (unit != null ? unit.CharacterName : "a character") + " is done on the host in co-op; ask the host to do it, the result reaches you with its save");
            return false;
        }

        /// <summary>From BeforeLevelUpCommit: character creation or a respec was confirmed here.</summary>
        void PlayersAfterRebuild(string name)
        {
            if (Session.Mode != SessionMode.Host) return;
            Session.RequestHandoff(name + " was created or rebuilt");
        }

        // ---------------------------------------------------------------- the stealth button

        static readonly System.Reflection.MethodInfo StealthSetter = typeof(Kingmaker.UI.ActionBar.StealthSwitchButton).GetMethod("SetStealthEnabled",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);

        bool IsPartyMember(UnitEntityData unit)
        {
            foreach (UnitEntityData member in Game.Instance.Player.ControllableCharacters) if (ReferenceEquals(member, unit)) return true;
            return false;
        }

        /// <summary>
        /// Hook, prefix on StealthSwitchButton.SetStealthEnabled(UnitEntityData unit, bool enabled) (private static):
        /// the action bar's stealth button, once per selected unit. It sets UnitStealth.WantEnterStealth directly,
        /// not through an order, so nothing reached the other copies. Now: the owner's (or the host's) toggle is sent,
        /// and a client's toggle for someone else's character is cancelled. False cancels it here.
        /// </summary>
        public bool OnStealthToggle(UnitEntityData unit, bool enabled)
        {
            if (ApplyingRemote || !Mirroring || unit == null || !InGame || !IsPartyMember(unit)) return true;
            var v = new Dictionary<string, string> { { "unit", HostId(unit) }, { "on", enabled ? "1" : "0" }, { "from", Session.LocalId.ToString() } };
            if (Session.Mode == SessionMode.Client)
            {
                if (!Session.Welcomed) return true;
                if (Session.OwnerOf(HostId(unit)) != Session.LocalId)
                {
                    PlayersSay("stealth-not-yours", unit.CharacterName + " belongs to " + Session.PlayerName(Session.OwnerOf(HostId(unit))) + "; their stealth was left as it is");
                    return false;
                }
            }
            Session.SendGame("players.stealth", v);
            return true;
        }

        void ApplyStealth(Dictionary<string, string> v, int fromPlayer)
        {
            UnitEntityData unit = FindUnit(Value(v, "unit"));
            if (unit == null || StealthSetter == null) return;
            if (Session.Mode == SessionMode.Client && Value(v, "from") == Session.LocalId.ToString()) return;   // our own, back from the host
            if (Session.Mode == SessionMode.Host && Session.OwnerOf(unit.UniqueId) != fromPlayer)
            {
                PlayersSay("stealth-refused-" + fromPlayer, "stealth toggle from " + Session.PlayerName(fromPlayer) + " for " + unit.CharacterName + " ignored: not their character");
                return;
            }
            bool on = Value(v, "on") == "1";
            ApplyingRemote = true;
            try { StealthSetter.Invoke(null, new object[] { unit, on }); }
            finally { ApplyingRemote = false; }
            PlayersSay("stealth-" + unit.UniqueId, unit.CharacterName + (on ? " sneaks" : " stops sneaking") + " (from " + Session.PlayerName(fromPlayer) + ")");
            if (Session.Mode == SessionMode.Host) Session.SendGame("players.stealth", v);   // to the other clients; the sender skips its own
        }

        // ---------------------------------------------------------------- weapon sets
        //
        // The weapon-set buttons (WeaponSetsBase.OnValueChanged) set UnitBody.CurrentHandEquipmentSetIndex directly;
        // only the AI makes a UnitSwitchHandEquipmentSet order. The equipment sync covers every set's slots, not which
        // set is in hand. Each owner reports the index of its characters; the others follow it.

        readonly Dictionary<string, int> _sentWeaponSet = new Dictionary<string, int>();
        readonly Dictionary<string, int> _wantedWeaponSet = new Dictionary<string, int>();
        float _weaponSetTimer;

        void WeaponSetTick(float dt)
        {
            _weaponSetTimer += dt;
            if (_weaponSetTimer < 0.5f) return;
            _weaponSetTimer = 0;
            foreach (UnitEntityData unit in Game.Instance.Player.ControllableCharacters)
            {
                if (unit == null || unit.Body == null) continue;
                string id = HostId(unit);
                int index = unit.Body.CurrentHandEquipmentSetIndex;
                if (Session.OwnerOf(id) == Session.LocalId)
                {
                    _wantedWeaponSet.Remove(id);
                    int sent;
                    if (_sentWeaponSet.TryGetValue(id, out sent) && sent == index) continue;
                    _sentWeaponSet[id] = index;
                    Session.SendGame("players.weaponset", new Dictionary<string, string> { { "unit", id }, { "index", index.ToString(CultureInfo.InvariantCulture) }, { "from", Session.LocalId.ToString() } });
                    continue;
                }
                _sentWeaponSet.Remove(id);
                int want;
                if (!_wantedWeaponSet.TryGetValue(id, out want) || want == index) continue;
                if (want < 0 || want >= unit.Body.HandsEquipmentSets.Count || unit.Body.IsPolymorphed) continue;
                unit.Body.CurrentHandEquipmentSetIndex = want;
                PlayersSay("weaponset-" + id, unit.CharacterName + ": weapon set " + (want + 1) + " in hand, as " + Session.PlayerName(Session.OwnerOf(id)) + " has it");
            }
        }

        void ApplyWeaponSet(Dictionary<string, string> v, int fromPlayer)
        {
            string id = Value(v, "unit");
            int index;
            if (!int.TryParse(Value(v, "index"), NumberStyles.Integer, CultureInfo.InvariantCulture, out index)) return;
            if (Session.Mode == SessionMode.Client && Value(v, "from") == Session.LocalId.ToString()) return;
            if (Session.Mode == SessionMode.Host && Session.OwnerOf(id) != fromPlayer) return;   // only the owner's report counts
            _wantedWeaponSet[id] = index;
            _weaponSetTimer = 0.5f;   // apply on the next frame
            if (Session.Mode == SessionMode.Host) Session.SendGame("players.weaponset", v);   // to the other clients
        }

        // ---------------------------------------------------------------- dropping items

        /// <summary>
        /// Hook, prefix on ItemsCollection.DropItem(ItemEntity item) (the inventory's drop, UIUtilityItem.DropItemMechanic):
        /// it makes a loot bag (DroppedLoot) on this copy only. On a client the item then came back through the
        /// inventory sync and the bag stayed as a copy only this player could see. Cancelled on a client.
        /// </summary>
        public bool OnDropItem(ItemEntity item, out bool result)
        {
            result = false;
            if (ApplyingRemote || !IsWelcomedClient || item == null) return true;
            PlayersSay("drop", "dropping items on the ground is left to the host in co-op (the bag would exist on your copy only); "
                + (item.Blueprint != null ? item.Blueprint.name : "the item") + " stays in the inventory");
            return false;
        }

        // ---------------------------------------------------------------- area exits while the host is busy

        /// <summary>From ApplyExitRequest: the host does not start a client's exit during a conversation, cutscene or
        /// camp (the party would walk off as soon as it is over). True when refused.</summary>
        bool PlayersRefuseExit(int fromPlayer)
        {
            GameModeType mode = Game.Instance.CurrentMode;
            string why = mode == GameModeType.Dialog ? "the host is in a conversation"
                : mode == GameModeType.Cutscene ? "a cutscene is playing on the host"
                : mode == GameModeType.Rest ? "the host is camping" : null;
            if (why == null) return false;
            Log("Co-op: exit asked for by " + Session.PlayerName(fromPlayer) + " refused: " + why);
            Session.Refuse(fromPlayer, "exit not taken: " + why + "; click the exit again when it is over");
            Session.SendGame("exit.answer", new Dictionary<string, string> { { "result", "fail: " + why + "; click the exit again when it is over" }, { "loot", "0" } });
            return true;
        }

        // ---------------------------------------------------------------- tick and messages

        float _playersLastTick = -1f;

        void PlayersTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline)
            {
                _sentWeaponSet.Clear(); _wantedWeaponSet.Clear(); _hostLoadPending = false; _playersLastTick = -1f;
                return;
            }
            float now = Time.realtimeSinceStartup;
            float dt = _playersLastTick < 0 ? 0f : now - _playersLastTick;
            _playersLastTick = now;
            bool inGame = InGame;
            if (_hostLoadPending)
            {
                if (session.Mode != SessionMode.Host || now - _hostLoadAt > 120f) _hostLoadPending = false;
                else if (!inGame) _hostLoadSawLoading = true;
                else if (_hostLoadSawLoading)
                {
                    _hostLoadPending = false;
                    Log("Co-op: the host loaded a save; sending it to the others");
                    session.RequestHandoff("the host loaded a save");
                }
            }
            if (!inGame) return;
            if (session.Mode == SessionMode.Client && !session.Welcomed) return;
            WeaponSetTick(dt);
        }

        bool OnPlayersMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (!topic.StartsWith("players.", StringComparison.Ordinal)) return false;
            if (!InGame) return true;
            switch (topic)
            {
                case "players.party":
                    if (Session.Mode == SessionMode.Host) ApplyPartyAsk(v, fromPlayer);
                    break;
                case "players.party.answer":
                    if (Session.Mode == SessionMode.Client) Log("Co-op: the host answered your party choice: " + Value(v, "result"));
                    break;
                case "players.stealth":
                    ApplyStealth(v, fromPlayer);
                    break;
                case "players.weaponset":
                    ApplyWeaponSet(v, fromPlayer);
                    break;
            }
            return true;
        }
#endif
        #endregion

        #region audit
        // ================================================================ state check audit
        //
        // Each digest key compares only what a live correction can make equal. What no correction can reach is
        // either substituted by the host's own value (a host unit this copy does not have; a buff the game refuses
        // here) and named in an "info." key, or sent as an "info." key outright. Session never counts "info." keys
        // as differences: they are logged once with both values and never fail a check or ask for a save.

        List<UnitSnapshot> _auditHostUnits;
        string _auditHostArea = "";
        float _auditHostUnitsAt = -1000f;
        const float AuditSnapshotMaxAge = 10f;

        /// <summary>Client, from ApplySnapshot: the host's units as the latest correction listed them.</summary>
        void AuditNoteHostUnits(List<UnitSnapshot> units)
        {
            _auditHostUnits = units;
            _auditHostArea = AreaId;
            _auditHostUnitsAt = Time.realtimeSinceStartup;
        }

        /// <summary>The host's units from a recent correction in this area, on a joined client; else null.</summary>
        List<UnitSnapshot> AuditHostUnits()
        {
            if (Session == null || !Session.HostDecidesOutcomes || _auditHostUnits == null) return null;
            if (_auditHostArea != AreaId || Time.realtimeSinceStartup - _auditHostUnitsAt > AuditSnapshotMaxAge) return null;
            return _auditHostUnits;
        }

        UnitEntityData AuditLocalFor(string hostId, Dictionary<string, UnitEntityData> byId)
        {
            UnitEntityData unit;
            if (_aliasToLocal.TryGetValue(hostId, out unit)) return unit;
            return byId.TryGetValue(hostId, out unit) ? unit : null;
        }

        /// <summary>
        /// units.dead, units.inCombat, units.combatDamage. On a client they count the host's units only: a unit
        /// this copy also has counts with this copy's state (the corrections make it equal); a unit only the host
        /// has counts with the host's state (nothing here can be corrected); a unit only this copy has is left out.
        /// Damage rather than hit points left: the correction copies Damage, while maximum hit points follow
        /// buffs and levels on each copy. Unit totals and the one-sided counts are info.* (report only).
        /// </summary>
        void AuditUnitKeys(Dictionary<string, string> d)
        {
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            int inGame = 0, dead = 0, combat = 0;
            long damage = 0;
            var byId = new Dictionary<string, UnitEntityData>();
            foreach (UnitEntityData unit in Game.Instance.State.Units)
            {
                if (unit == null || !unit.IsInGame) continue;
                inGame++;
                byId[unit.UniqueId] = unit;
            }
            List<UnitSnapshot> host = AuditHostUnits();
            if (host == null)
            {
                foreach (UnitEntityData unit in byId.Values)
                {
                    if (unit.Descriptor.State.IsDead) dead++;
                    else if (unit.IsInCombat) { combat++; damage += unit.Damage; }
                }
            }
            else
            {
                int onlyHost = 0;
                var matched = new HashSet<UnitEntityData>();
                foreach (UnitSnapshot s in host)
                {
                    UnitEntityData unit = AuditLocalFor(s.UnitId, byId);
                    if (unit != null && unit.IsInGame && matched.Add(unit))
                    {
                        if (unit.Descriptor.State.IsDead) dead++;
                        else if (unit.IsInCombat) { combat++; damage += unit.Damage; }
                    }
                    else
                    {
                        onlyHost++;
                        if (s.Dead) dead++;
                        else if (s.InCombat) { combat++; damage += s.Damage; }
                    }
                }
                d["info.units.onlyHost"] = onlyHost.ToString(invariant);
                d["info.units.onlyHere"] = (byId.Count - matched.Count).ToString(invariant);
            }
            d["info.units.inGame"] = inGame.ToString(invariant);
            d["units.dead"] = dead.ToString(invariant);
            d["units.inCombat"] = combat.ToString(invariant);
            d["units.combatDamage"] = damage.ToString(invariant);
        }

        /// <summary>
        /// party.&lt;who&gt;.*: keyed by blueprint name (not the shown name, which follows each copy's game language),
        /// with a part of the unit id when two members share a blueprint (mercenaries). For a dead member only
        /// "dead" and the level: corrections leave the dead where they lie and send no buffs for them.
        /// </summary>
        void AuditPartyKeys(Dictionary<string, string> d)
        {
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            List<UnitEntityData> party = Game.Instance.Player.ControllableCharacters.ToList();
            var named = new Dictionary<string, int>();
            foreach (UnitEntityData unit in party)
            {
                string n = AuditBlueprintName(unit);
                int c; named.TryGetValue(n, out c); named[n] = c + 1;
            }
            List<UnitSnapshot> host = AuditHostUnits();
            foreach (UnitEntityData unit in party)
            {
                string who = AuditBlueprintName(unit);
                if (named[who] > 1) who += "~" + (unit.UniqueId.Length > 8 ? unit.UniqueId.Substring(0, 8) : unit.UniqueId);
                string key = "party." + who + ".";
                bool dead = unit.Descriptor.State.IsDead;
                d[key + "dead"] = dead.ToString();
                d[key + "level"] = unit.Descriptor.Progression.CharacterLevel.ToString(invariant);
                d[key + "pos"] = dead ? "dead" : unit.Position.x.ToString("0.0", invariant) + "," + unit.Position.z.ToString("0.0", invariant);
                d[key + "damage"] = dead ? "dead" : unit.Damage.ToString(invariant);
                d["info." + key + "maxHp"] = unit.MaxHP.ToString(invariant);
                if (dead) d[key + "buffs"] = "dead";
                else if (!SyncBuffs) d[key + "buffs"] = "not copied";
                else
                {
                    var stuck = new List<string>();
                    List<string> kinds = AuditBuffKinds(unit, host, stuck);
                    d[key + "buffs"] = kinds.Count + (kinds.Count > 0 && kinds.Count <= 6 ? " (" + string.Join(",", kinds.ToArray()) + ")" : "");
                    if (stuck.Count > 0) d["info." + key + "buffsStuck"] = string.Join(",", stuck.ToArray());
                }
                var worn = new List<string>();
                int index = 0;
                foreach (ItemSlot slot in unit.Body.AllSlots)
                {
                    ItemEntity item = slot.MaybeItem;
                    if (item != null && item.Blueprint != null) worn.Add(index + "=" + item.Blueprint.name);
                    index++;
                }
                d[key + "equip"] = worn.Count == 0 ? "nothing" : string.Join(",", worn.ToArray());
            }
        }

        static string AuditBlueprintName(UnitEntityData unit)
        {
            return unit.Blueprint != null && !string.IsNullOrEmpty(unit.Blueprint.name) ? unit.Blueprint.name : "unit";
        }

        /// <summary>
        /// Distinct buff kinds by name, as MatchBuffs matches them. On a client, a buff MatchBuffs has given up on
        /// counts as the host has it: one the host has that the game will not keep here is counted as present,
        /// one the game puts back here after every removal is left out. Those are named in `stuck`.
        /// </summary>
        List<string> AuditBuffKinds(UnitEntityData unit, List<UnitSnapshot> host, List<string> stuck)
        {
            string hostId = HostId(unit);
            var kinds = new HashSet<string>();
            foreach (Buff buff in unit.Descriptor.Buffs.Enumerable)
            {
                if (buff == null || buff.Blueprint == null || SkipBuff(buff.Blueprint)) continue;
                if (host != null && AuditStuck(hostId + "|-" + buff.Blueprint.AssetGuid)) { stuck.Add("-" + buff.Blueprint.name); continue; }
                kinds.Add(buff.Blueprint.name);
            }
            if (host != null)
                foreach (UnitSnapshot s in host)
                {
                    if (s.UnitId != hostId || !s.HasBuffs) continue;
                    foreach (BuffSnapshot b in s.Buffs)
                    {
                        if (!AuditStuck(hostId + "|+" + b.Guid)) continue;
                        BlueprintBuff blueprint = ResourcesLibrary.TryGetBlueprint<BlueprintBuff>(b.Guid);
                        string name = blueprint != null ? blueprint.name : b.Guid;
                        if (kinds.Add(name)) stuck.Add("+" + name);
                    }
                    break;
                }
            var list = kinds.ToList();
            list.Sort(StringComparer.Ordinal);
            stuck.Sort(StringComparer.Ordinal);
            return list;
        }

        // ---- how often a buff correction is tried before it is left alone for a while
        class AuditTry { public int Count; public float Last; public float GaveUpAt = -1f; }
        readonly Dictionary<string, AuditTry> _auditTries = new Dictionary<string, AuditTry>();
        const int AuditMaxTries = 5;
        /// <summary>A correction that held this long counts as having worked: the next need starts a fresh count.</summary>
        const float AuditQuietReset = 30f;
        /// <summary>After giving up, try again this much later (the game may accept it by then).</summary>
        const float AuditRetryAfter = 120f;

        /// <summary>
        /// MatchBuffs: may this add or removal be tried now? False after five tries close together (the game
        /// removes or re-adds it at once); then it is left as it is, named in the state check, and tried again
        /// two minutes later. Before, the count of adds never went back down, so after five ordinary adds of
        /// the same buff on the same unit (an enemy's spell, which only the host casts) it was never copied again,
        /// and removals were tried every half second for ever.
        /// </summary>
        bool AuditMayTry(string key, string what)
        {
            float now = Time.realtimeSinceStartup;
            AuditTry t;
            if (!_auditTries.TryGetValue(key, out t)) _auditTries[key] = t = new AuditTry();
            if (t.GaveUpAt >= 0f)
            {
                if (now - t.GaveUpAt < AuditRetryAfter) return false;
                t.GaveUpAt = -1f; t.Count = 0;
            }
            if (now - t.Last > AuditQuietReset) t.Count = 0;
            t.Last = now;
            if (++t.Count <= AuditMaxTries) return true;
            t.GaveUpAt = now;
            Once("audit-stuck-" + key, "Co-op: " + what + " (" + AuditMaxTries + " tries); left as it is, shown as a note in the state check, tried again every " + AuditRetryAfter + " s");
            return false;
        }

        bool AuditStuck(string key)
        {
            AuditTry t;
            return _auditTries.TryGetValue(key, out t) && t.GaveUpAt >= 0f && Time.realtimeSinceStartup - t.GaveUpAt < AuditRetryAfter;
        }

        // ---- worn items the host does not have
        readonly Dictionary<string, float> _auditWornSince = new Dictionary<string, float>();
        readonly HashSet<string> _auditWornSeen = new HashSet<string>();
        const float AuditWornGraceSeconds = 10f;

        /// <summary>
        /// Client, from ApplyInventory: `excess` copies of this item are here beyond the host's count, and all of
        /// them are worn, so ApplyInventory cannot take them. Worn by someone else's character they are undone by
        /// the equipment sync; worn by this player's own character nothing else ever would (the owner's equipment
        /// is what the others copy, and they cannot equip an item they do not have), so items.* and party.*.equip
        /// would differ for ever. After ten seconds the item is taken off this player's character; ApplyInventory
        /// then removes the loose copy on its next tick.
        /// </summary>
        void AuditWornSurplus(string guid, int excess)
        {
            if (excess <= 0 || Session == null || !Session.HostDecidesOutcomes) return;
            _auditWornSeen.Add(guid);
            float now = Time.realtimeSinceStartup, since;
            if (!_auditWornSince.TryGetValue(guid, out since)) { _auditWornSince[guid] = now; return; }
            if (now - since < AuditWornGraceSeconds) return;
            foreach (ItemEntity item in Game.Instance.Player.Inventory.Items.ToList())
            {
                if (excess <= 0) break;
                if (item == null || item.Blueprint == null || item.Blueprint.AssetGuid != guid || item.HoldingSlot == null) continue;
                UnitEntityData wearer = item.Wielder != null ? item.Wielder.Unit : null;
                if (wearer == null || Session.OwnerOf(wearer.UniqueId) != Session.LocalId) continue;
                string name = item.Blueprint.name;
                try
                {
                    item.HoldingSlot.RemoveItem();
                    excess -= Math.Max(1, item.Count);
                    Log("Co-op: took " + name + " off " + wearer.CharacterName + ": the host has no such item (worn here only for " + (now - since).ToString("0") + " s)");
                }
                catch (Exception ex) { Once("audit-unwear-" + guid, "Co-op: could not take " + name + " off " + wearer.CharacterName + ": " + ex.Message); }
            }
            _auditWornSince[guid] = now;   // give the next ApplyInventory tick time to remove it before trying again
        }

        /// <summary>End of ApplyInventory: forget items that are no longer worn beyond the host's count.</summary>
        void AuditWornSurplusDone()
        {
            foreach (string guid in _auditWornSince.Keys.Where(g => !_auditWornSeen.Contains(g)).ToList()) _auditWornSince.Remove(guid);
            _auditWornSeen.Clear();
        }

        /// <summary>
        /// info.items.charges: charges left on items that spend charges (wands and the like). InventoryState counts
        /// items, not charges, and nothing copies charges, so this is report only: it shows a wand that drifted.
        /// </summary>
        void AuditItemKeys(Dictionary<string, string> d)
        {
#if !COOP_STUBS
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            var per = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (ItemEntity item in Game.Instance.Player.Inventory.Items)
            {
                if (item == null || item.Blueprint == null || !item.IsSpendCharges) continue;
                int n; per.TryGetValue(item.Blueprint.AssetGuid, out n);
                per[item.Blueprint.AssetGuid] = n + item.Charges;
            }
            d["info.items.charges"] = per.Count + ":" + per.Values.Sum().ToString(invariant) + ":" + Fingerprint(per.Select(kv => kv.Key + "=" + kv.Value.ToString(invariant)));
#endif
        }

        /// <summary>
        /// story.kingdom as readable parts (turn, build points, unrest, ...) with fingerprints only for the long
        /// lists, so a difference says what differs. The kingdom's name is hashed (free text).
        /// </summary>
        static string AuditKingdomText(List<string> parts)
        {
            var plain = new List<string>();
            var leaders = new List<string>();
            foreach (string p in parts)
            {
                if (p.StartsWith("leader.", StringComparison.Ordinal)) leaders.Add(p);
                else if (p.StartsWith("name=", StringComparison.Ordinal)) plain.Add("name#" + Fingerprint(new[] { p }));
                else plain.Add(p);
            }
            leaders.Sort(StringComparer.Ordinal);
            plain.Add("leaders=" + leaders.Count + ":" + Fingerprint(leaders));
            return string.Join(";", plain.ToArray());
        }
        #endregion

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

        const int RepairMaxQuestChanges = 12;   // more than this many quest or objective states apart: load the save instead
        const double RepairMaxHours = 3;

#if !COOP_STUBS
        static readonly string[] RepairPatchable = { "story.chapter", "story.flags", "story.hours", "story.quests" };
        const System.Reflection.BindingFlags RepairFieldFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        static readonly System.Reflection.FieldInfo QuestStateField = typeof(Kingmaker.AreaLogic.QuestSystem.Quest).GetField("m_State", RepairFieldFlags);
        static readonly System.Reflection.FieldInfo QuestNextOrderField = typeof(Kingmaker.AreaLogic.QuestSystem.Quest).GetField("m_NextObjectiveOrder", RepairFieldFlags);
        static readonly System.Reflection.FieldInfo ObjectiveStateField = typeof(Kingmaker.AreaLogic.QuestSystem.QuestObjective).GetField("m_State", RepairFieldFlags);
        static readonly System.Reflection.FieldInfo ObjectiveVisibleField = typeof(Kingmaker.AreaLogic.QuestSystem.QuestObjective).GetField("m_IsVisible", RepairFieldFlags);
        static readonly System.Reflection.FieldInfo ObjectiveStartField = typeof(Kingmaker.AreaLogic.QuestSystem.QuestObjective).GetField("m_ObjectiveStartTime", RepairFieldFlags);
#else
        static readonly string[] RepairPatchable = new string[0];
#endif

        public ICollection<string> PatchableStoryKeys { get { return RepairPatchable; } }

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
            foreach (string key in keys)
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
            changes += objectives.Count(w => (int)w.Objective.State != w.State);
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
                int next = q.Objectives.Select(o => o.Order).DefaultIfEmpty(0).Max() + 1;
                if (next > (int)QuestNextOrderField.GetValue(q)) QuestNextOrderField.SetValue(q, next);
            }
            foreach (var q in toClear) { names.Add(q.Blueprint.name + " " + q.State + "->None"); QuestStateField.SetValue(q, Kingmaker.AreaLogic.QuestSystem.QuestState.None); }
            Log("Co-op: quests corrected in place to the host's (" + names.Count + " changes, no rewards or actions run): " + string.Join("; ", names.Take(12).ToArray()) + (names.Count > 12 ? "; ..." : ""));
            return null;
        }
#endif
        #endregion
#if !COOP_STUBS
        #region local
        // ================================================================ local: rolls and object states a client made on its own
        //
        // On a joined client the host is the truth for anything that rolls dice outside a fight:
        // - lockpicking (DisableDeviceRestriction.CheckRestriction, a Thievery check), trap disarming and trap
        //   triggering (TrapObjectView.Interact / TriggerTrap), hidden caches (HiddenComponent.OnInteract) and
        //   skill-check objects (InteractionSkillCheck.OnInteract): all are reached through
        //   InteractionComponent.Interact(user), which a client skips when the component would roll;
        // - perception of hidden map objects (PartyPerceptionController.RollPerception, private static);
        // - item identification (ItemEntity.TryIdentify(character, bonus), reached from ItemsCollection.OnItemAdded,
        //   level-ups and recruiting);
        // - the kingdom's day (KingdomTimelineManager.UpdateTimeline: event rolls, project ends, unrest, even a
        //   kingdom game over). Its result reaches the client through story.kingdom and the host's save.
        // The host reports map-object states ("local.objects": revealed, trap on/off, unlocked, door open, lever
        // state, hidden cache, skill-check object used) as a diff twice a second, and everything when a client asks
        // ("local.ask", sent by a client on arriving in an area). Items: "local.ident" with, per item blueprint, how
        // many are identified on the host. Map objects are named by MapObjectEntityData.UniqueId (from the scene or
        // the save, so the same on every copy) and a component by its place in MapObjectView.Interactions.

        /// <summary>Client: leave the rolls named above to the host and copy its results (on by default).</summary>
        public static bool ClientWaitsForHostRolls = true;

        const float ObjectsInterval = 0.5f;     // host: map-object states compared twice a second
        const float IdentInterval = 1f;         // host: identified items compared once a second
        const float LocalTouchHold = 3f;        // client: a door or lever used here is not corrected for this long
        const float LocalAskInterval = 10f;     // client: asks again for everything until it arrives
        const int ObjectsPerMessage = 1500;     // game messages carry at most 5000 values
        const string TagPrefix = "mo:";

        public int LocalRollsBlocked, ObjectsCorrected, ItemsIdentified, KingdomDaysBlocked, InteractRequests;

        readonly Dictionary<string, string> _objSent = new Dictionary<string, string>();   // host: id -> state last sent
        string _objSentArea = "";
        bool _objFullAsked, _identAsked;
        float _objTimer, _identTimer, _objCheckTimer, _localAskTimer;
        string _identSent = "";
        readonly Dictionary<string, string> _hostObj = new Dictionary<string, string>();    // client: id -> host's state
        readonly HashSet<string> _objPending = new HashSet<string>();                        // client: not applied yet
        string _hostObjArea = "";
        bool _hostObjFull;
        readonly Dictionary<string, float> _localTouch = new Dictionary<string, float>();   // client: component tag -> last used here
        readonly Dictionary<string, float> _localNoteAt = new Dictionary<string, float>();
        Dictionary<string, MapObjectEntityData> _objIndex;
        string _objIndexArea = "";
        float _objIndexAt = -100f;
        string _kingdomBefore;

        static readonly System.Reflection.FieldInfo RestrictionsField = typeof(InteractionComponent).GetField("m_Restrictions", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        static readonly System.Reflection.MethodInfo SetHiddenMethod = typeof(HiddenComponent).GetMethod("SetHidden", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(bool) }, null);

        /// <summary>A log line at most once per <paramref name="seconds"/> for each key.</summary>
        void LocalNote(string key, string text, float seconds = 5f)
        {
            float now = Time.realtimeSinceStartup, at;
            if (_localNoteAt.TryGetValue(key, out at) && now - at < seconds) return;
            _localNoteAt[key] = now;
            Log(text);
        }

        // ---------------------------------------------------------------- naming map objects

        /// <summary>"mo:&lt;map object id&gt;#&lt;index in Interactions&gt;#&lt;component type&gt;", or "".</summary>
        static string InteractionTag(InteractionComponent c)
        {
            MapObjectView view = c == null ? null : c.MapObject;
            if (view == null || view.Data == null || view.Interactions == null) return "";
            return TagPrefix + view.Data.UniqueId + "#" + Array.IndexOf(view.Interactions, c) + "#" + c.GetType().Name;
        }

        MapObjectEntityData FindMapObject(string id)
        {
            string area = AreaId;
            MapObjectEntityData found;
            if (_objIndex != null && _objIndexArea == area && _objIndex.TryGetValue(id, out found) && found != null && found.View != null) return found;
            // Rebuilt at most once a second, so ids this copy does not have cannot make every message rebuild it.
            if (_objIndex == null || _objIndexArea != area || Time.realtimeSinceStartup - _objIndexAt > 1f)
            {
                _objIndex = new Dictionary<string, MapObjectEntityData>();
                _objIndexArea = area; _objIndexAt = Time.realtimeSinceStartup;
                foreach (MapObjectEntityData d in Game.Instance.State.MapObjects)
                    if (d != null && d.UniqueId != null) _objIndex[d.UniqueId] = d;
            }
            return _objIndex.TryGetValue(id, out found) ? found : null;
        }

        InteractionComponent FindTaggedInteraction(string tag)
        {
            if (string.IsNullOrEmpty(tag) || !tag.StartsWith(TagPrefix)) return null;
            string rest = tag.Substring(TagPrefix.Length);
            int typeAt = rest.LastIndexOf('#');
            int indexAt = typeAt <= 0 ? -1 : rest.LastIndexOf('#', typeAt - 1);
            if (indexAt <= 0) return null;
            int index;
            if (!int.TryParse(rest.Substring(indexAt + 1, typeAt - indexAt - 1), out index)) return null;
            MapObjectEntityData data = FindMapObject(rest.Substring(0, indexAt));
            InteractionComponent[] list = data == null || data.View == null ? null : data.View.Interactions;
            if (list == null || index < 0 || index >= list.Length || list[index] == null) return null;
            return list[index].GetType().Name == rest.Substring(typeAt + 1) ? list[index] : null;
        }

        // ---------------------------------------------------------------- what rolls

        static HiddenComponent.HiddenComponentPersistentData HiddenData(InteractionComponent c)
        {
            return c is HiddenComponent ? ((MapObjectComponent)c).Data as HiddenComponent.HiddenComponentPersistentData : null;
        }

        /// <summary>Locked behind a Thievery check that has not been passed (DisableDeviceRestriction, not unlocked).</summary>
        static bool LockedByDevice(InteractionComponent c)
        {
            var data = c.Data;
            if (data == null || data.AlreadyUnlocked || RestrictionsField == null) return false;
            var list = RestrictionsField.GetValue(c) as List<InteractionRestriction>;
            if (list == null) return false;
            foreach (InteractionRestriction r in list)
            {
                var device = r as Kingmaker.View.MapObjects.InteractionRestrictions.DisableDeviceRestriction;
                if (device == null) continue;
                var d = ((MapObjectComponent)device).Data as Kingmaker.View.MapObjects.InteractionRestrictions.DisableDeviceRestriction.DisableDeviceRestrictionData;
                if (d == null || !d.Unlocked) return true;
            }
            return false;
        }

        /// <summary>What using this component now would roll dice for ("lock", "trap", ...), or null.</summary>
        static string RollKind(InteractionComponent c)
        {
            if (c == null) return null;
            TrapObjectView trap = c.Trap;
            if (trap != null && trap.TrapActive) return "trap";
            var disarm = c as DisableTrapInteractionComponent;
            if (disarm != null && disarm.TrapObject != null && disarm.TrapObject.TrapActive) return "disarm";
            if (c is InteractionSkillCheck) return "skill check";
            var hidden = HiddenData(c);
            if (c is HiddenComponent && (hidden == null || !hidden.Checked)) return "search";
            if (LockedByDevice(c)) return "lock";
            return null;
        }

        // ---------------------------------------------------------------- client: hooks

        bool OwnedHere(UnitEntityData unit)
        {
            return unit != null && Session.OwnerOf(HostId(unit)) == Session.LocalId;
        }

        /// <summary>
        /// Hook, prefix on InteractionComponent.Interact(UnitEntityData user). Every use of a map object passes here
        /// (UnitInteractWithObject.OnAction, a click on a Direct object, proximity, OpenLootContainer). On a joined
        /// client a use that would roll is skipped: the host rolls (a click on an Approach object reaches it as the
        /// relayed order; a Direct one is sent as "local.interact"). A door or lever used by another player's
        /// character is skipped too: the host's state follows. False skips the original.
        /// </summary>
        public bool OnInteract(InteractionComponent c, UnitEntityData user)
        {
            if (ApplyingRemote || !ClientWaitsForHostRolls || c == null || !IsWelcomedClient) return true;
            bool party = user != null && Game.Instance.Player.ControllableCharacters.Contains(user);
            bool mine = party && OwnedHere(user);
            string roll = RollKind(c);
            if (roll != null)
            {
                LocalRollsBlocked++;
                string what = c.MapObject != null ? c.MapObject.name : c.name;
                if (mine && c.Type == InteractionType.Direct)
                {
                    Session.SendGame("local.interact", new Dictionary<string, string> { { "tag", InteractionTag(c) }, { "user", HostId(user) } });
                    Log("Co-op: " + roll + " on '" + what + "' by " + user.CharacterName + " sent to the host, which rolls");
                }
                else LocalNote("roll-" + roll, "Co-op: " + roll + " on '" + what + "' not rolled here; the host rolls and its result follows");
                return false;
            }
            if (c is StandardDoor || c is StandardDevice)
            {
                if (party && !mine)
                {
                    LocalNote("door-other", "Co-op: '" + c.name + "' used by another player's character; this copy takes the host's state instead");
                    return false;
                }
                _localTouch[InteractionTag(c)] = Time.realtimeSinceStartup;
            }
            return true;
        }

        /// <summary>Hook, prefix on TrapObjectView.TriggerTrap(UnitEntityData triggeringUnit) (private): a client's
        /// trap goes off only on the host; the host's "trap off" follows. False skips the original.</summary>
        public bool OnTriggerTrap(TrapObjectView trap)
        {
            if (ApplyingRemote || !ClientWaitsForHostRolls || !IsWelcomedClient) return true;
            LocalRollsBlocked++;
            LocalNote("trap-trigger", "Co-op: trap '" + (trap != null ? trap.name : "?") + "' would go off here; left to the host");
            return false;
        }

        /// <summary>Hook, prefix on PartyPerceptionController.RollPerception(character, data) (private static).</summary>
        public bool AllowPerceptionRoll()
        {
            if (!ClientWaitsForHostRolls || !IsWelcomedClient) return true;
            LocalRollsBlocked++;
            LocalNote("perception", "Co-op: perception rolls for hidden objects are the host's; what it finds is revealed here", 60f);
            return false;
        }

        /// <summary>Hook, prefix on ItemEntity.TryIdentify(UnitReference character, int bonus).</summary>
        public bool AllowIdentifyRoll(ItemEntity item)
        {
            if (ApplyingRemote || !ClientWaitsForHostRolls || !IsWelcomedClient || item == null || item.IsIdentified) return true;
            LocalRollsBlocked++;
            LocalNote("identify", "Co-op: identification rolls are the host's (" + (item.Blueprint != null ? item.Blueprint.name : "?") + "); its results are copied", 10f);
            return false;
        }

        /// <summary>Hook, prefix on KingdomTimelineManager.UpdateTimeline(): false skips it on a client.</summary>
        public bool OnKingdomTimeline()
        {
            if (Session == null || Session.Mode == SessionMode.Offline) return true;
            if (Session.Mode == SessionMode.Host)
            {
                try { _kingdomBefore = KingdomPrint(); } catch (Exception) { _kingdomBefore = null; }
                return true;
            }
            if (!IsWelcomedClient) return true;
            KingdomDaysBlocked++;
            LocalNote("kingdom-day", "Co-op: the kingdom's new day (events, projects, build points) is run by the host only; its result arrives with its save", 60f);
            return false;
        }

        /// <summary>Hook, postfix on KingdomTimelineManager.UpdateTimeline() (host): a changed kingdom makes the next state check urgent.</summary>
        public void AfterKingdomTimeline()
        {
            string before = _kingdomBefore;
            _kingdomBefore = null;
            if (before == null || Session == null || Session.Mode != SessionMode.Host) return;
            if (KingdomPrint() == before) return;
            Session.MarkStoryChanged();
            LocalNote("kingdom-day-host", "Co-op: the kingdom changed with the new day here; the others will take this copy's save", 30f);
        }

        // ---------------------------------------------------------------- states

        static string ComponentState(InteractionComponent c)
        {
            if (c == null) return "";
            var s = new System.Text.StringBuilder();
            var data = c.Data;
            if (data != null && data.AlreadyUnlocked) s.Append('u');
            if (!c.Enabled) s.Append('x');
            var door = c as StandardDoor;
            if (door != null) s.Append(door.GetState() ? 'o' : 'c');
            var device = c as StandardDevice;
            if (device != null) s.Append('d').Append(device.GetState());
            var hidden = HiddenData(c);
            if (hidden != null) s.Append('h').Append(hidden.Checked ? '1' : '0').Append(hidden.Opened ? '1' : '0');
            var check = data as SkillCheckData;
            if (check != null) s.Append('s').Append(check.AlreadyUsed ? '1' : '0').Append(check.CheckPassed ? '1' : '0');
            return s.ToString();
        }

        /// <summary>"p" or "-" (perceived), "T"/"t" for a trap (on/off), then ";index=flags" per component with a state.</summary>
        static string ObjectState(MapObjectEntityData d)
        {
            MapObjectView view = d.View;
            if (view == null) return null;
            var s = new System.Text.StringBuilder();
            s.Append(d.IsPerceptionCheckPassed ? 'p' : '-');
            var trap = view as TrapObjectView;
            if (trap != null) s.Append(trap.TrapActive ? 'T' : 't');
            InteractionComponent[] list = view.Interactions;
            if (list != null)
                for (int i = 0; i < list.Length; i++)
                {
                    string c = ComponentState(list[i]);
                    if (c.Length > 0) s.Append(';').Append(i).Append('=').Append(c);
                }
            return s.ToString();
        }

        void LocalTick(float dt)
        {
            if (Session == null) return;
            if (Session.Mode == SessionMode.Host && InGame && Session.PlayerCount > 1)
            {
                HostObjectsTick(dt);
                _identTimer += dt;
                if (_identTimer >= IdentInterval || _identAsked) { _identTimer = 0; HostIdentTick(); }
            }
            else if (Session.Mode != SessionMode.Host) { _objSent.Clear(); _objSentArea = ""; _identSent = ""; }
            if (Session.Mode == SessionMode.Client && Session.HostDecidesOutcomes && InGame) ClientObjectsTick(dt);
            else { _hostObj.Clear(); _objPending.Clear(); _hostObjFull = false; _hostObjArea = ""; }
        }

        void HostObjectsTick(float dt)
        {
            _objTimer += dt;
            if (_objTimer < ObjectsInterval && !_objFullAsked) return;
            _objTimer = 0;
            string area = AreaId;
            bool full = _objFullAsked || area != _objSentArea;
            if (area != _objSentArea) { _objSent.Clear(); _objSentArea = area; }
            _objFullAsked = false;
            var send = new Dictionary<string, string>();
            foreach (MapObjectEntityData d in Game.Instance.State.MapObjects)
            {
                if (d == null || !d.IsInGame || string.IsNullOrEmpty(d.UniqueId) || d.UniqueId.StartsWith("_")) continue;
                string s = ObjectState(d);
                if (s == null) continue;
                string last;
                if (!_objSent.TryGetValue(d.UniqueId, out last)) last = "-";
                if (full ? s != "-" : s != last) send[d.UniqueId] = s;
                _objSent[d.UniqueId] = s;
            }
            if (send.Count == 0 && !full) return;
            var chunk = new Dictionary<string, string>();
            int sent = 0;
            foreach (var kv in send)
            {
                chunk[kv.Key] = kv.Value;
                if (chunk.Count >= ObjectsPerMessage) { SendObjects(chunk, area, full); sent += chunk.Count; chunk = new Dictionary<string, string>(); }
            }
            if (chunk.Count > 0 || sent == 0) { SendObjects(chunk, area, full); sent += chunk.Count; }
            if (full) Log("Co-op: sent the state of " + sent + " map object(s) in " + area + " to the others");
        }

        void SendObjects(Dictionary<string, string> chunk, string area, bool full)
        {
            chunk["_area"] = area;
            if (full) chunk["_full"] = "1";
            Session.SendGame("local.objects", chunk);
        }

        /// <summary>Per item blueprint that needs identifying, how many of the host's are identified.</summary>
        static Dictionary<string, int> IdentifiedCounts()
        {
            var counts = new Dictionary<string, int>();
            foreach (ItemEntity item in Game.Instance.Player.Inventory.Items)
            {
                if (item == null || item.Blueprint == null || !item.IsIdentified || item.Blueprint.IdentifyDC <= 0) continue;
                int n;
                counts.TryGetValue(item.Blueprint.AssetGuid, out n);
                counts[item.Blueprint.AssetGuid] = n + item.Count;
            }
            return counts;
        }

        void HostIdentTick()
        {
            Dictionary<string, int> counts = IdentifiedCounts();
            string print = Fingerprint(counts.Select(kv => kv.Key + "=" + kv.Value).OrderBy(x => x, StringComparer.Ordinal));
            if (print == _identSent && !_identAsked) return;
            _identSent = print; _identAsked = false;
            var v = new Dictionary<string, string>();
            foreach (var kv in counts) v[kv.Key] = kv.Value.ToString();
            Session.SendGame("local.ident", v);
        }

        void ClientObjectsTick(float dt)
        {
            string area = AreaId;
            if (area != _hostObjArea)
            {
                _hostObj.Clear(); _objPending.Clear(); _localTouch.Clear();
                _hostObjFull = false; _hostObjArea = area;
                _localAskTimer = LocalAskInterval - 1f;   // ask one second after arriving
            }
            if (!_hostObjFull)
            {
                _localAskTimer += dt;
                if (_localAskTimer >= LocalAskInterval)
                {
                    _localAskTimer = 0;
                    Session.SendGame("local.ask", new Dictionary<string, string> { { "area", area } });
                }
            }
            _objCheckTimer += dt;
            if (_objCheckTimer < 1f || _objPending.Count == 0) return;
            _objCheckTimer = 0;
            foreach (string id in _objPending.ToList())
            {
                string state;
                if (!_hostObj.TryGetValue(id, out state) || ApplyObject(id, state)) _objPending.Remove(id);
            }
        }

        void OnHostObjects(Dictionary<string, string> v)
        {
            if (!InGame || Value(v, "_area") != AreaId)
            {
                LocalNote("objects-area", "Co-op: map-object states for area '" + Value(v, "_area") + "' ignored here (this copy is not there)");
                return;
            }
            if (_hostObjArea != AreaId) ClientObjectsTick(0f);   // resets for the new area first
            int applied = 0;
            foreach (var kv in v)
            {
                if (kv.Key.StartsWith("_")) continue;
                _hostObj[kv.Key] = kv.Value;
                if (ApplyObject(kv.Key, kv.Value)) _objPending.Remove(kv.Key); else _objPending.Add(kv.Key);
                applied++;
            }
            if (Value(v, "_full") == "1" && !_hostObjFull)
            {
                _hostObjFull = true;
                Log("Co-op: took the host's state of " + applied + " map object(s) (" + _objPending.Count + " wait for this copy's own use to settle)");
            }
        }

        /// <summary>Client: make one map object match the host's state. False when part of it must wait (used here just now).</summary>
        bool ApplyObject(string id, string state)
        {
            MapObjectEntityData d = FindMapObject(id);
            if (d == null || d.View == null)
            {
                LocalNote("objects-missing", "Co-op: the host has map object " + id + " that this copy does not have", 30f);
                return true;
            }
            string[] parts = state.Split(';');
            bool done = true;
            ApplyingRemote = true;
            try
            {
                string head = parts[0];
                if (head.IndexOf('p') >= 0 && !d.IsPerceptionCheckPassed)
                {
                    d.IsPerceptionCheckPassed = true;
                    UnitEntityData spotter = NearestPartyMember(d.View.transform.position);
                    Kingmaker.PubSubSystem.EventBus.RaiseEvent<Kingmaker.PubSubSystem.IPerceptionHandler>(h => h.OnEntityNoticed(d, spotter));
                    Corrected(d, "revealed (the host's perception)");
                }
                var trap = d.View as TrapObjectView;
                if (trap != null && head.IndexOf('t') >= 0 && trap.TrapActive) { trap.Deactivate(); Corrected(d, "trap off"); }
                else if (trap != null && head.IndexOf('T') >= 0 && !trap.TrapActive) LocalNote("trap-on-" + id, "Co-op: trap '" + d.View.name + "' is still armed on the host but not here; left alone", 60f);
                InteractionComponent[] list = d.View.Interactions;
                for (int i = 1; i < parts.Length; i++)
                {
                    int eq = parts[i].IndexOf('=');
                    int index;
                    if (eq <= 0 || !int.TryParse(parts[i].Substring(0, eq), out index) || list == null || index < 0 || index >= list.Length || list[index] == null) continue;
                    if (!ApplyComponent(d, list[index], parts[i].Substring(eq + 1))) done = false;
                }
            }
            finally { ApplyingRemote = false; }
            return done;
        }

        bool ApplyComponent(MapObjectEntityData d, InteractionComponent c, string flags)
        {
            bool unlocked = false, disabled = false, open = false, hasDoor = false, hasDevice = false, hasHidden = false, hasCheck = false;
            bool hiddenChecked = false, hiddenOpened = false, checkUsed = false, checkPassed = false;
            int deviceState = 0;
            for (int i = 0; i < flags.Length; i++)
            {
                char f = flags[i];
                if (f == 'u') unlocked = true;
                else if (f == 'x') disabled = true;
                else if (f == 'o' || f == 'c') { hasDoor = true; open = f == 'o'; }
                else if (f == 'd')
                {
                    int j = i + 1;
                    while (j < flags.Length && char.IsDigit(flags[j])) j++;
                    hasDevice = int.TryParse(flags.Substring(i + 1, j - i - 1), out deviceState);
                    i = j - 1;
                }
                else if ((f == 'h' || f == 's') && i + 2 < flags.Length)
                {
                    bool a = flags[i + 1] == '1', b = flags[i + 2] == '1';
                    if (f == 'h') { hasHidden = true; hiddenChecked = a; hiddenOpened = b; } else { hasCheck = true; checkUsed = a; checkPassed = b; }
                    i += 2;
                }
            }
            float touched;
            bool held = _localTouch.TryGetValue(InteractionTag(c), out touched) && Time.realtimeSinceStartup - touched < LocalTouchHold;
            bool waiting = false;

            var data = c.Data;
            if (data != null && unlocked && !data.AlreadyUnlocked) { data.AlreadyUnlocked = true; Corrected(d, "unlocked"); }
            else if (data != null && !unlocked && data.AlreadyUnlocked)
            {
                if (held) waiting = true; else { data.AlreadyUnlocked = false; Corrected(d, "locked again"); }
            }
            var door = c as StandardDoor;
            if (door != null && hasDoor && door.GetState() != open)
            {
                if (held) waiting = true; else { door.Open(); Corrected(d, open ? "door opened" : "door closed"); }
            }
            var device = c as StandardDevice;
            if (device != null && hasDevice && device.GetState() != deviceState)
            {
                if (held) waiting = true; else { device.SetState(deviceState); Corrected(d, "lever/device state " + deviceState); }
            }
            var hidden = HiddenData(c);
            if (hidden != null && hasHidden && hiddenChecked && !hidden.Checked)
            {
                hidden.Checked = true;
                hidden.Opened = hiddenOpened;
                if (SetHiddenMethod != null) SetHiddenMethod.Invoke(c, new object[] { !hiddenOpened });
                Corrected(d, hiddenOpened ? "hidden cache found" : "hidden cache searched, not found");
            }
            var check = data as SkillCheckData;
            if (check != null && hasCheck && (check.AlreadyUsed != checkUsed || check.CheckPassed != checkPassed))
            {
                check.AlreadyUsed = checkUsed;
                check.CheckPassed = checkPassed;
                Corrected(d, "skill check " + (checkPassed ? "passed" : "failed") + " on the host");
            }
            if (c is InteractionSkillCheck && disabled && c.Enabled) { c.Enabled = false; Corrected(d, "used up"); }
            return !waiting;
        }

        int _correctedLines, _correctedQuiet;
        float _correctedWindow = -100f;

        /// <summary>One line per correction, at most ten every five seconds; the rest are counted in one line.</summary>
        void Corrected(MapObjectEntityData d, string what)
        {
            ObjectsCorrected++;
            float now = Time.realtimeSinceStartup;
            if (now - _correctedWindow > 5f)
            {
                if (_correctedQuiet > 0) Log("Co-op: " + _correctedQuiet + " more map-object correction(s) to match the host not listed");
                _correctedWindow = now; _correctedLines = 0; _correctedQuiet = 0;
            }
            if (_correctedLines >= 10) { _correctedQuiet++; return; }
            _correctedLines++;
            Log("Co-op: map object '" + (d.View != null ? d.View.name : d.UniqueId) + "' " + what + " to match the host");
        }

        static UnitEntityData NearestPartyMember(Vector3 p)
        {
            UnitEntityData best = Game.Instance.Player.MainCharacter.Value;
            float bestDistance = float.MaxValue;
            foreach (UnitEntityData u in Game.Instance.Player.ControllableCharacters)
            {
                float distance = (u.Position - p).magnitude;
                if (distance < bestDistance) { best = u; bestDistance = distance; }
            }
            return best;
        }

        void OnHostIdent(Dictionary<string, string> v)
        {
            if (!InGame) return;
            int made = 0;
            ApplyingRemote = true;
            try
            {
                Dictionary<string, int> have = IdentifiedCounts();
                foreach (var kv in v)
                {
                    int want, got;
                    if (!int.TryParse(kv.Value, out want)) continue;
                    have.TryGetValue(kv.Key, out got);
                    if (got >= want) continue;
                    foreach (ItemEntity item in Game.Instance.Player.Inventory.Items.ToList())
                    {
                        if (got >= want) break;
                        if (item == null || item.Blueprint == null || item.IsIdentified || item.Blueprint.AssetGuid != kv.Key) continue;
                        item.Identify();
                        got += item.Count; made++;
                        Log("Co-op: " + item.Blueprint.name + " identified here, as on the host");
                    }
                }
            }
            finally { ApplyingRemote = false; }
            ItemsIdentified += made;
        }

        void ApplyInteractRequest(Dictionary<string, string> v, int fromPlayer)
        {
            InteractRequests++;
            InteractionComponent c = FindTaggedInteraction(Value(v, "tag"));
            UnitEntityData user = FindUnit(Value(v, "user"));
            if (c == null || user == null) { Log("Co-op: use of '" + Value(v, "tag") + "' asked by player " + fromPlayer + ": " + (c == null ? "no such object here" : "unknown character")); return; }
            if (Session.OwnerOf(user.UniqueId) != fromPlayer) { Log("Co-op: use of '" + c.name + "' by player " + fromPlayer + " ignored: " + user.CharacterName + " is not theirs"); return; }
            if (!c.CanInteract()) { Log("Co-op: '" + c.name + "' cannot be used now (asked by player " + fromPlayer + ")"); return; }
            ApplyingRemote = true;
            try { c.Interact(user); }
            finally { ApplyingRemote = false; }
            Log("Co-op: " + user.CharacterName + " used '" + c.name + "' for player " + fromPlayer + "; the result goes out with the object states");
        }

        /// <summary>The game messages of this part. True when the topic was one of them.</summary>
        bool OnLocalMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            switch (topic)
            {
                case "local.ask":
                    if (Session.Mode == SessionMode.Host) { _objFullAsked = true; _identAsked = true; }
                    return true;
                case "local.objects":
                    if (Session.Mode == SessionMode.Client) OnHostObjects(v);
                    return true;
                case "local.ident":
                    if (Session.Mode == SessionMode.Client && Session.HostDecidesOutcomes) OnHostIdent(v);
                    return true;
                case "local.interact":
                    if (Session.Mode == SessionMode.Host && InGame) ApplyInteractRequest(v, fromPlayer);
                    return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- test bot

        /// <summary>Bot actions: objects [metres], pick &lt;member&gt; &lt;name&gt;, ident, kingdom, local-stats. Null: not one of these.</summary>
        string BotLocal(string[] w, Session session)
        {
            var inv = CultureInfo.InvariantCulture;
            Game game = Game.Instance;
            UnitEntityData me = game.Player.MainCharacter.Value;
            if (w[0] == "objects")
            {
                float within = 25f;
                if (w.Length > 1) float.TryParse(w[1], NumberStyles.Float, inv, out within);
                var lines = new List<KeyValuePair<float, string>>();
                foreach (MapObjectEntityData d in game.State.MapObjects)
                {
                    if (d == null || !d.IsInGame || d.View == null || me == null) continue;
                    float distance = (d.View.transform.position - me.Position).magnitude;
                    if (distance > within) continue;
                    string state = ObjectState(d);
                    if (state == null || (state == "-" && d.View.Interactions.Length == 0)) continue;
                    string roll = null;
                    foreach (InteractionComponent c in d.View.Interactions) if (roll == null) roll = RollKind(c);
                    string id = d.UniqueId ?? "";
                    lines.Add(new KeyValuePair<float, string>(distance, d.View.name + " " + distance.ToString("0", inv) + "m id=" + (id.Length > 8 ? id.Substring(id.Length - 8) : id)
                        + " [" + state + "]" + (roll != null ? " rolls:" + roll : "") + " " + string.Join(",", d.View.Interactions.Select(c => c == null ? "?" : c.GetType().Name).ToArray())));
                }
                var shown = lines.OrderBy(x => x.Key).Take(20).Select(x => x.Value).ToArray();
                return "ok: " + lines.Count + " map object(s) within " + within.ToString("0", inv) + " m" + (shown.Length > 0 ? ": " + string.Join("; ", shown) : "");
            }
            if (w[0] == "pick")
            {
                // pick <member> <name>: the member is ordered to use the nearest object whose name contains <name>,
                // the way a click does (the order goes through the hook, so a client's is relayed).
                if (w.Length < 3) return "fail: pick needs a party member and part of an object's name";
                UnitEntityData unit = BotUnit(w[1]);
                if (unit == null) return "fail: no party member '" + w[1] + "'";
                if (session.Mode != SessionMode.Offline && session.OwnerOf(HostId(unit)) != session.LocalId) return "fail: " + unit.CharacterName + " does not belong to this player";
                InteractionComponent best = null;
                float bestDistance = 40f;
                foreach (MapObjectEntityData d in game.State.MapObjects)
                {
                    if (d == null || !d.IsInGame || d.View == null || d.View.Interactions == null) continue;
                    foreach (InteractionComponent c in d.View.Interactions)
                    {
                        if (c == null || !c.Enabled || !c.isActiveAndEnabled) continue;
                        if (d.View.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) < 0 && c.name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) < 0 && c.GetType().Name.IndexOf(w[2], StringComparison.OrdinalIgnoreCase) < 0) continue;
                        float distance = (c.transform.position - unit.Position).magnitude;
                        if (distance <= bestDistance) { best = c; bestDistance = distance; }
                    }
                }
                if (best == null) return "fail: no usable object named like '" + w[2] + "' within 40 m of " + unit.CharacterName;
                string roll = RollKind(best);
                string before = best.MapObject != null && best.MapObject.Data != null ? ObjectState(best.MapObject.Data) : "?";
                if (best.Type == InteractionType.Direct) best.Interact(unit);
                else unit.Commands.Run(new UnitInteractWithObject(best));
                return "ok: " + unit.CharacterName + " uses " + best.GetType().Name + " on '" + (best.MapObject != null ? best.MapObject.name : best.name) + "' " + bestDistance.ToString("0.0", inv)
                    + " m away (" + best.Type + ", state [" + before + "]" + (roll != null ? ", rolls: " + roll : "") + ", tag " + InteractionTag(best) + ")";
            }
            if (w[0] == "ident")
            {
                int known = 0, unknown = 0;
                var names = new List<string>();
                foreach (ItemEntity item in game.Player.Inventory.Items)
                {
                    if (item == null || item.Blueprint == null || item.Blueprint.IdentifyDC <= 0) continue;
                    if (item.IsIdentified) known += item.Count;
                    else { unknown += item.Count; if (names.Count < 10) names.Add(item.Blueprint.name); }
                }
                return "ok: identifiable items identified=" + known + " not identified=" + unknown + (names.Count > 0 ? " (" + string.Join(", ", names.ToArray()) + ")" : "")
                    + "; identified from the host here=" + ItemsIdentified;
            }
            if (w[0] == "kingdom")
            {
                var k = Kingmaker.Kingdom.KingdomState.Instance;
                if (k == null) return "ok: no kingdom";
                return "ok: founded=" + Kingmaker.Kingdom.KingdomState.Founded + " day=" + k.CurrentDay + " turn=" + k.CurrentTurn + " bp=" + k.BuildPoints + " unrest=" + k.Unrest
                    + " events=" + k.ActiveEvents.Count + " days skipped here=" + KingdomDaysBlocked + " print=" + KingdomPrint();
            }
            if (w[0] == "local-stats")
                return "ok: rolls left to the host=" + LocalRollsBlocked + " objects corrected=" + ObjectsCorrected + " waiting=" + _objPending.Count + " host states known=" + _hostObj.Count
                    + (session.Mode == SessionMode.Client ? " full list " + (_hostObjFull ? "received" : "not yet") : " sent=" + _objSent.Count + " use requests=" + InteractRequests)
                    + " items identified from host=" + ItemsIdentified + " kingdom days skipped=" + KingdomDaysBlocked;
            return null;
        }
        #endregion
#endif
        #region net
        // ---------------------------------------------------------------- real networks: fingerprint, lag allowances

        /// <summary>This mod's version from its Info.json; set by Main when the mod loads.</summary>
        public static string ModVersionText = "";
        public string ModVersion { get { return ModVersionText ?? ""; } }

        List<string> _dlcs;

        /// <summary>
        /// DLC enabled in this copy, by name (DlcType names, plus "BloodOnCharacter"), sorted. DlcRoot.DlcData.Enabled is
        /// the game's own check and asks whichever store the game came from (Steam, GOG...), so no Steam call is needed.
        /// </summary>
        public List<string> Dlcs
        {
            get
            {
                if (_dlcs != null) return new List<string>(_dlcs);
                var list = new List<string>();
#if !COOP_STUBS
                try
                {
                    DlcRoot root = BlueprintRoot.Instance != null ? BlueprintRoot.Instance.DlcSettings : null;
                    if (root == null) return list;   // blueprints not loaded yet: ask again next time
                    foreach (DlcType type in Enum.GetValues(typeof(DlcType)))
                    {
                        if (type == DlcType.None) continue;
                        DlcRoot.DlcData data = root.Get(type);
                        if (data != null && data != DlcRoot.DlcData.None && data.Enabled) list.Add(type.ToString());
                    }
                    if (root.BloodOnCharacterDLC != null && root.BloodOnCharacterDLC.Enabled) list.Add("BloodOnCharacter");
                }
                catch (Exception ex) { Once("net-dlc", "Co-op: could not list this game's DLC (" + ex.Message + "); DLC will not be compared"); return list; }
#endif
                list.Sort(StringComparer.Ordinal);
                _dlcs = list;
                Log("Co-op: DLC enabled here: " + (list.Count == 0 ? "none" : string.Join(", ", list.ToArray())));
                return new List<string>(list);
            }
        }

        // A client's own characters run ahead of the host's copy of them by the round trip: the order reaches the host
        // late, and the host's position comes back late. At 300 ms and running speed that is a few metres, close to
        // PositionTolerance, and the character was pulled back while it walked. While one of this player's own
        // characters is really moving, allow for OwnMovingLeadSeconds of its speed on top (at most OwnMovingCap).
        const float OwnMovingLeadSeconds = 1f, OwnMovingCap = 10f;
#if !COOP_STUBS
        int _ownMovingAllowed;
#endif

        float PositionToleranceFor(UnitEntityData unit, string hostUnitId)
        {
#if !COOP_STUBS
            try
            {
                if (Session == null || Session.Mode != SessionMode.Client) return PositionTolerance;
                if (Session.OwnerOf(hostUnitId) == Session.LocalId && TurnsOwnTurnNow(unit)) return OwnMovingCap;   // turn-based: this player's own turn here leads the host's
                Kingmaker.View.UnitMovementAgent agent = unit.View != null ? unit.View.AgentASP : null;
                if (agent == null || !agent.IsReallyMoving) return PositionTolerance;
                if (Session.OwnerOf(hostUnitId) != Session.LocalId) return MovingTolerance(unit, false);   // [time] the host's position is late by the network
                if (_ownMovingAllowed++ == 0) Log("Co-op: this player's own moving characters get a wider position allowance (network delay), first: " + unit.CharacterName);
                return MovingTolerance(unit, true);
            }
            catch (Exception) { }
#endif
            return PositionTolerance;
        }

        // Conversations over a real network: the host's skill-check results follow its "dialog.answer" message, and a
        // lost packet can hold them back for longer than DialogStepDelay. The host now says when an answer has been
        // run ("dialog.answered", after the game's SelectAnswer), and a client plays the answer only once that marker
        // is in, so the checks it leads to are always there first. AnsweredPatience bounds the wait.
        const float AnsweredPatience = 3f;
        int _answeredWaits;

        /// <summary>Hook, postfix on DialogController.SelectAnswer: the host has run an answer.</summary>
        public void AfterDialogAnswer(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer answer)
        {
            if (ApplyingRemote || !Mirroring || Session.Mode != SessionMode.Host || answer == null) return;
            Session.SendGame("dialog.answered", new Dictionary<string, string> { { "answer", answer.AssetGuid } });
        }

        /// <summary>Client: true while this answer step should wait for the host's "dialog.answered" marker.</summary>
        bool WaitForAnswered(DialogStep step)
        {
            if (Value(step.Values, "answered") != "1") return false;   // an older host: no marker comes
            string guid = Value(step.Values, "answer");
            if (_dialogSteps.Any(x => x.Kind == "dialog.answered" && Value(x.Values, "answer") == guid)) return false;
            if (_dialogClock - step.Since <= AnsweredPatienceNow) return true;
            if (_answeredWaits++ < 5) Log("Co-op: the host's answer '" + Value(step.Values, "name") + "' was not confirmed within " + AnsweredPatienceNow.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s; playing it anyway");
            return false;
        }
        #endregion

        #region leave
        // ---------------------------------------------------------------- leave: co-op saves in the real saves folder; "Save my logs"

        /// <summary>How many of this mod's own co-op saves stay in the real saves folder (when no save-folder override is set).</summary>
        public static int KeepCoopSaves = 5;
        /// <summary>The mod's own folder (Mods/KingmakerCoop): the list of saves the mod made, and the log bundles.</summary>
        public static string LeaveModFolder;
        /// <summary>Full path of the save the game last started to load (hook on Game.LoadGame); null until one is loaded.</summary>
        public static string LoadedSavePath;

        SaveInfo _tidyAfterCommit;
        float _tidyDueSince;

        /// <summary>The save's callback: the game may still be writing the file (CommitInProgress), so the tidy-up waits for that.</summary>
        void LeaveCoopSaveFinished(SaveInfo made)
        {
            if (SaveFolderOverride != null || made == null) return;
            _tidyAfterCommit = made;
            _tidyDueSince = Time.realtimeSinceStartup;
        }

        /// <summary>Every frame (from Tick): run the tidy-up once the game has finished writing the new co-op save.</summary>
        void LeaveTick()
        {
            if (_tidyAfterCommit == null) return;
            var game = Game.Instance;
            bool writing = _saving || game == null || game.SaveManager == null || game.SaveManager.CommitInProgress;
            if (writing && Time.realtimeSinceStartup - _tidyDueSince < 120f) return;
            SaveInfo made = _tidyAfterCommit;
            _tidyAfterCommit = null;
            if (writing) { Log("Co-op: the game was still writing the co-op save after 2 minutes; no old co-op save removed"); return; }
            AfterCoopSaveDone(made);
        }

        static string CoopSaveLedger { get { return LeaveModFolder == null ? null : Path.Combine(LeaveModFolder, "coop-saves-made.txt"); } }

        /// <summary>Hook, prefix on Game.LoadGame(SaveInfo saveInfo): remember which save is in play, so it is never tidied away.</summary>
        public static void OnLoadGame(SaveInfo saveInfo)
        {
            if (saveInfo == null || string.IsNullOrEmpty(saveInfo.FolderName)) return;
            try { LoadedSavePath = Path.GetFullPath(saveInfo.FolderName); } catch (Exception) { LoadedSavePath = null; }
        }

        /// <summary>
        /// Called after a co-op save made by BeginSave has finished, in real play only (no save-folder override): note the
        /// file as the mod's own, then keep the newest KeepCoopSaves of the mod's own co-op saves and remove older ones.
        /// See CoopSaveRules for what may be removed; a manual or automatic save of the player's is never a candidate.
        /// </summary>
        void AfterCoopSaveDone(SaveInfo made)
        {
            if (SaveFolderOverride != null || made == null) return;
            try
            {
                string path = string.IsNullOrEmpty(made.FolderName) ? null : Path.GetFullPath(made.FolderName);
                if (path == null || !File.Exists(path) || new FileInfo(path).Length == 0) { Log("Co-op: the new co-op save is not on disk; no old co-op save removed"); return; }
                string ledger = CoopSaveLedger;
                if (ledger == null) return;
                CoopSaveRules.NoteMade(ledger, path);
                if (!CoopSaveRules.IsOwnName(made.Name) || !CoopSaveRules.IsOwnFileName(Path.GetFileName(path)))
                {
                    Once("leave.pattern", "Co-op: the new co-op save is named '" + made.Name + "' (" + Path.GetFileName(path) + "), not the expected pattern; no old co-op save removed");
                    return;
                }
                string folder = Path.GetDirectoryName(path);
                string usual = Path.GetFullPath(Path.Combine(Kingmaker.Utility.ApplicationPaths.persistentDataPath, SaveManager.SaveFolderName));
                if (!string.Equals(usual.TrimEnd('/', '\\'), folder.TrimEnd('/', '\\'), StringComparison.OrdinalIgnoreCase))
                {
                    Once("leave.folder", "Co-op: the new co-op save is not in the usual saves folder (" + folder + "); no old co-op save removed");
                    return;
                }
                if (LoadedSavePath == null)
                {
                    Once("leave.loaded", "Co-op: old co-op saves are kept for now: the save in play is not known (the mod was reloaded after it was loaded)");
                    return;
                }
                var manager = Game.Instance.SaveManager;
                manager.UpdateSaveListIfNeeded(false);
                var entries = new List<CoopSaveRules.Entry>();
                var byPath = new Dictionary<string, SaveInfo>(StringComparer.OrdinalIgnoreCase);
                foreach (SaveInfo save in manager)
                {
                    if (save == null || string.IsNullOrEmpty(save.FolderName)) continue;
                    string full;
                    try { full = Path.GetFullPath(save.FolderName); } catch (Exception) { continue; }
                    if (byPath.ContainsKey(full)) continue;
                    byPath[full] = save;
                    entries.Add(new CoopSaveRules.Entry { Path = full, Name = save.Name ?? "", Manual = save.Type == SaveInfo.SaveType.Manual, Time = save.SystemSaveTime });
                }
                foreach (CoopSaveRules.Entry old in CoopSaveRules.ToRemove(entries, KeepCoopSaves, folder, CoopSaveRules.ReadMade(ledger), path, LoadedSavePath))
                {
                    if (!File.Exists(old.Path)) continue;
                    Log("Co-op: removing old co-op save '" + old.Name + "' (" + Path.GetFileName(old.Path) + ", " + old.Time.ToString("yyyy-MM-dd HH:mm") + "); keeping the newest " + KeepCoopSaves);
                    manager.DeleteSave(byPath[old.Path]);
                }
            }
            catch (Exception ex) { Log("Co-op: could not tidy old co-op saves: " + ex.Message); }
        }

        volatile string _logBundle = "";
        volatile bool _logBundleBusy;
        /// <summary>Where the last "Save my logs" went, or what went wrong ("" before the first).</summary>
        public string LogBundleResult { get { return _logBundleBusy ? "Saving the logs..." : _logBundle; } }

        /// <summary>
        /// "Save my logs": the game's Unity log (Player.log, or output_log.txt on older setups), the game's own logs if any,
        /// Unity Mod Manager's log and this mod's logs, copied into Mods/KingmakerCoop/logs/coop-logs-&lt;date-time&gt;.zip.
        /// Only .log and .txt files are taken (never saves). Paths are found here; the copying runs on a worker thread.
        /// </summary>
        public void SaveLogs(string about)
        {
            if (_logBundleBusy) return;
            string logs = LeaveModFolder != null ? Path.Combine(LeaveModFolder, "logs") : LogFolder;
            if (logs == null) { _logBundle = "Could not save the logs: the mod's folder is not known"; return; }
            var sources = new List<KeyValuePair<string, string>>();   // name in the zip -> file
            Action<string, string> add = (prefix, file) =>
            {
                try
                {
                    if (string.IsNullOrEmpty(file)) return;
                    string full = Path.GetFullPath(file);
                    string ext = Path.GetExtension(full).ToLowerInvariant();
                    if ((ext != ".log" && ext != ".txt") || !File.Exists(full)) return;
                    if (sources.Any(s => string.Equals(s.Value, full, StringComparison.OrdinalIgnoreCase))) return;
                    string name = prefix + "/" + Path.GetFileName(full);
                    for (int n = 2; sources.Any(s => s.Key == name); n++) name = prefix + "/" + n + "-" + Path.GetFileName(full);
                    sources.Add(new KeyValuePair<string, string>(name, full));
                }
                catch (Exception) { }
            };
            string[] gameLogs = { "Player.log", "Player-prev.log", "output_log.txt", "GameLog.txt", "GameLogFull.txt", "GameLogPrev.txt" };
            Action<string> addFolder = dir => { try { if (!string.IsNullOrEmpty(dir)) foreach (string f in gameLogs) add("game", Path.Combine(dir, f)); } catch (Exception) { } };
            string console = null;
            try { console = UnityEngine.Application.consoleLogPath; } catch (Exception) { }
            add("game", console);
            if (!string.IsNullOrEmpty(console)) addFolder(Path.GetDirectoryName(console));
            string company = "Owlcat Games", product = "Pathfinder Kingmaker";
            try { company = UnityEngine.Application.companyName; product = UnityEngine.Application.productName; } catch (Exception) { }
            string home = Environment.GetEnvironmentVariable("HOME") ?? Environment.GetEnvironmentVariable("USERPROFILE") ?? "";
            if (home != "")
            {
                addFolder(Path.Combine(Path.Combine(home, "Library/Logs"), Path.Combine(company, product)));   // macOS, Unity 2018.4
                addFolder(Path.Combine(home, "Library/Logs/Unity"));                                            // macOS, older Unity
                addFolder(Path.Combine(Path.Combine(home, "AppData/LocalLow"), Path.Combine(company, product))); // Windows
                addFolder(Path.Combine(Path.Combine(home, ".config/unity3d"), Path.Combine(company, product)));  // Linux
            }
            try { addFolder(UnityEngine.Application.persistentDataPath); } catch (Exception) { }
            try { addFolder(Kingmaker.Utility.ApplicationPaths.persistentDataPath); } catch (Exception) { }
            // Unity Mod Manager's log: its Logger.filepath, else Log.txt next to its own assembly.
            try
            {
                Type logger = typeof(UnityModManager).GetNestedType("Logger", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                System.Reflection.FieldInfo field = logger == null ? null : logger.GetField("filepath", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                add("unitymodmanager", field == null ? null : field.GetValue(null) as string);
                add("unitymodmanager", Path.Combine(Path.GetDirectoryName(typeof(UnityModManager).Assembly.Location), "Log.txt"));
            }
            catch (Exception) { }
            // This mod's own logs from the last three days (both copies when two run on one machine), newest first.
            try
            {
                foreach (FileInfo f in new DirectoryInfo(logs).GetFiles("coop-*.log").Where(f => f.LastWriteTime > DateTime.Now.AddDays(-3)).OrderByDescending(f => f.LastWriteTimeUtc).Take(12))
                    add("mod", f.FullName);
            }
            catch (Exception) { }
            RecoverAddDiffReports(logs, add);

            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string target = Path.Combine(logs, "coop-logs-" + stamp + ".zip");
            _logBundleBusy = true;
            Log("Co-op: saving logs (" + sources.Count + " files) to " + target);
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try { _logBundle = WriteLogBundle(logs, target, stamp, sources, about); }
                catch (Exception ex) { _logBundle = "Could not save the logs: " + ex.Message; }
                finally { _logBundleBusy = false; }
            });
        }

        /// <summary>Worker thread: no game or Unity calls here.</summary>
        static string WriteLogBundle(string logs, string target, string stamp, List<KeyValuePair<string, string>> sources, string about)
        {
            const long MaxFileBytes = 300L * 1024 * 1024;
            Directory.CreateDirectory(logs);
            var notes = new System.Text.StringBuilder(about ?? "");
            notes.AppendLine().AppendLine("Files:");
            var entries = new List<KeyValuePair<string, byte[]>>();
            long total = 0;
            foreach (KeyValuePair<string, string> s in sources)
            {
                try
                {
                    long size = new FileInfo(s.Value).Length;
                    if (size > MaxFileBytes || total + size > 3L * 1024 * 1024 * 1024) { notes.AppendLine("  " + s.Key + " <- " + s.Value + ": skipped, " + size + " bytes is too large"); continue; }
                    byte[] data;
                    using (var stream = new FileStream(s.Value, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var copy = new MemoryStream()) { stream.CopyTo(copy); data = copy.ToArray(); }
                    total += data.Length;
                    entries.Add(new KeyValuePair<string, byte[]>(s.Key, data));
                    notes.AppendLine("  " + s.Key + " <- " + s.Value + " (" + data.Length + " bytes)");
                }
                catch (Exception ex) { notes.AppendLine("  " + s.Key + " <- " + s.Value + ": could not be read (" + ex.Message + ")"); }
            }
            entries.Insert(0, new KeyValuePair<string, byte[]>("about.txt", System.Text.Encoding.UTF8.GetBytes(notes.ToString())));
            try
            {
                StoredZip.Write(target, entries);
                return target;
            }
            catch (Exception zipFailed)
            {
                // No zip: a folder of plain copies instead.
                string folder = Path.Combine(logs, "coop-logs-" + stamp);
                Directory.CreateDirectory(folder);
                foreach (KeyValuePair<string, byte[]> e in entries)
                {
                    string file = Path.Combine(folder, e.Key.Replace('/', '_'));
                    File.WriteAllBytes(file, e.Value);
                }
                return folder + " (a folder: the zip failed - " + zipFailed.Message + ")";
            }
        }
        #endregion
        #region vendor
        // ---------------------------------------------------------------- vendor stock (thread "vendor")
        //
        // The host's copy of every vendor's goods is the truth. A vendor's goods live in its unit's
        // UnitPartVendor.Inventory (UnitEntityData.VendorInventory): its own ItemsCollection, or a table shared by
        // several vendors (Player.SharedVendorTables.GetTable). There is no timed restock: goods come and go
        // through deals, story actions (AddItemsToVendor, ItemAddVendorTable, RemoveItemsFromVendor, ...) and
        // CleanupStoreItems in BeginTrading, which drops plain items the party sold long ago.
        //
        // The host sends a vendor's whole list (blueprint -> count) as "vendor.stock" when trading with it opens on
        // the host, when a client opens it ("vendor.ask"), after the host's own deal and after it made or refused a
        // client's deal. A client sets its copy's goods to that list and refreshes the vendor window if it shows that
        // vendor. While the client has goods on its own buy table the list waits (those goods are out of the store
        // collection until the deal or the window closes).
        //
        // A client's deal ("trade", sent after its own deal went through) is checked on the host first: the vendor
        // still has the goods, the party still has what it sells, the gold suffices. Only then does anything move,
        // gold first. Otherwise "vendor.refused" goes back with the reason; the client stops holding its local deal
        // (Session.DropLocalTrade) and the belongings sync puts the host's gold and items back.

        static string _vendorNotice = "";
        static DateTime _vendorNoticeUntil;

        /// <summary>For the mod's window: the last refusal or vendor problem, for 30 s.</summary>
        public static string VendorNotice { get { return DateTime.UtcNow < _vendorNoticeUntil ? _vendorNotice : ""; } }

        static void VendorNote(string text) { _vendorNotice = text; _vendorNoticeUntil = DateTime.UtcNow.AddSeconds(30); }

#if !COOP_STUBS
        const int VendorStockPerMessage = 700;   // about 45 bytes a line: about 32 KB a message at most

        class VendorStockParts { public int Seq, Parts; public readonly Dictionary<int, Dictionary<string, int>> Got = new Dictionary<int, Dictionary<string, int>>(); }

        int _vendorStockSeq;
        readonly Dictionary<string, VendorStockParts> _vendorIncoming = new Dictionary<string, VendorStockParts>();
        readonly Dictionary<string, KeyValuePair<Dictionary<string, int>, string>> _vendorPending = new Dictionary<string, KeyValuePair<Dictionary<string, int>, string>>();
        readonly Dictionary<string, KeyValuePair<string, float>> _vendorLastSent = new Dictionary<string, KeyValuePair<string, float>>();
        readonly Dictionary<string, float> _vendorSaid = new Dictionary<string, float>();
        float _vendorTickAt;

        /// <summary>One "Co-op:" line per kind every 10 s at most.</summary>
        void VendorSay(string kind, string text)
        {
            float now = Time.realtimeSinceStartup, last;
            if (_vendorSaid.TryGetValue(kind, out last) && now - last < 10f) return;
            if (_vendorSaid.Count > 200) _vendorSaid.Clear();
            _vendorSaid[kind] = now;
            Log("Co-op: " + text);
        }

        /// <summary>The vendor part without creating one (UnitEntityData.VendorInventory adds it to any unit).</summary>
        static Kingmaker.UnitLogic.Parts.UnitPartVendor VendorPart(UnitEntityData unit)
        {
            return unit == null ? null : unit.Get<Kingmaker.UnitLogic.Parts.UnitPartVendor>();
        }

        static void VendorCountInto(Dictionary<string, int> counts, IEnumerable<ItemEntity> items)
        {
            foreach (ItemEntity item in items)
            {
                if (item == null || item.Blueprint == null || item.Count <= 0) continue;
                int n; counts.TryGetValue(item.Blueprint.AssetGuid, out n);
                counts[item.Blueprint.AssetGuid] = n + item.Count;
            }
        }

        /// <summary>True when this copy is trading with the vendor (or another vendor on the same shared table).</summary>
        static bool VendorTradingWith(UnitEntityData unit)
        {
            VendorLogic trade = Game.Instance.Vendor;
            return trade != null && trade.IsTrading && VendorPart(unit) != null && trade.StoreItems == unit.VendorInventory;
        }

        /// <summary>A vendor's goods by blueprint. withBuyTable: goods on this copy's buy table count too (they stay
        /// the vendor's until the deal is closed; AddForBuy moves them out of the store collection meanwhile).</summary>
        static Dictionary<string, int> VendorCounts(UnitEntityData unit, bool withBuyTable)
        {
            var counts = new Dictionary<string, int>();
            if (VendorPart(unit) == null) return counts;
            ItemsCollection stock = unit.VendorInventory;
            if (stock == null) return counts;
            VendorCountInto(counts, stock.Items);
            if (withBuyTable && VendorTradingWith(unit)) VendorCountInto(counts, Game.Instance.Vendor.ItemsForBuy.Items);
            return counts;
        }

        static string VendorFingerprint(Dictionary<string, int> counts)
        {
            return Fingerprint(counts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + ":" + kv.Value.ToString(CultureInfo.InvariantCulture)));
        }

        /// <summary>Big game messages go through here, so the merger can move them to the bulk lane.</summary>
        /// <summary>Big payloads (vendor stock, portraits, stash contents...): the low-priority lane once it exists.</summary>
        void SendBulk(string topic, Dictionary<string, string> values)
        {
            if (!Session.SendGameBulk(topic, values)) Session.SendGame(topic, values);   // too big for one bulk message: try the normal way
        }

        /// <summary>Host: send a vendor's whole stock to every player. Without force, the same list is not sent twice within 2 s.</summary>
        void SendVendorStock(UnitEntityData unit, string why, bool force)
        {
            if (!Mirroring || Session.Mode != SessionMode.Host || !InGame || VendorPart(unit) == null) return;
            Dictionary<string, int> counts = VendorCounts(unit, true);
            string id = HostId(unit), fp = VendorFingerprint(counts);
            float now = Time.realtimeSinceStartup;
            KeyValuePair<string, float> last;
            if (!force && _vendorLastSent.TryGetValue(id, out last) && last.Key == fp && now - last.Value < 2f) return;
            _vendorLastSent[id] = new KeyValuePair<string, float>(fp, now);
            var lines = counts.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToList();
            int parts = Math.Max(1, (lines.Count + VendorStockPerMessage - 1) / VendorStockPerMessage);
            int seq = ++_vendorStockSeq;
            var inv = CultureInfo.InvariantCulture;
            for (int p = 0; p < parts; p++)
            {
                var v = new Dictionary<string, string> { { "vendor", id }, { "seq", seq.ToString(inv) }, { "part", p.ToString(inv) }, { "parts", parts.ToString(inv) }, { "fp", fp } };
                foreach (var kv in lines.Skip(p * VendorStockPerMessage).Take(VendorStockPerMessage)) v["i." + kv.Key] = kv.Value.ToString(inv);
                SendBulk("vendor.stock", v);
            }
            Log("Vendor stock of " + unit.CharacterName + " sent to the players (" + why + "): " + counts.Count + " kind(s), " + counts.Values.Sum() + " item(s), fingerprint " + fp);
        }

        /// <summary>Hook, postfix on VendorLogic.BeginTrading(vendor): the host sends the list, a client asks for it.</summary>
        public void VendorAfterBeginTrading(VendorLogic trade, UnitEntityData vendor)
        {
            if (!Mirroring || !InGame || trade == null || !trade.IsTrading || vendor == null) return;
            if (Session.Mode == SessionMode.Host) { SendVendorStock(vendor, "trading opened on the host", false); return; }
            if (Session.Mode != SessionMode.Client || !Session.Welcomed) return;
            Session.SendGame("vendor.ask", new Dictionary<string, string> { { "vendor", HostId(vendor) } });
            Log("Trading with " + vendor.CharacterName + " opened here; asking the host for its goods");
        }

        /// <summary>Hook, postfix on VendorLogic.Deal(): after the host's own deal, every client gets the vendor's new list.</summary>
        public void VendorAfterDeal(VendorLogic trade)
        {
            if (!Mirroring || Session.Mode != SessionMode.Host || trade == null || !trade.IsTrading) return;
            SendVendorStock(trade.VendorUnit, "after the host's deal", true);
        }

        void OnVendorMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (!InGame) return;
            if (topic == "vendor.ask")
            {
                if (Session.Mode != SessionMode.Host) return;
                UnitEntityData unit = FindUnit(Value(v, "vendor"));
                if (unit == null || VendorPart(unit) == null) { VendorSay("ask-missing", Session.PlayerName(fromPlayer) + " asked for the goods of a vendor not here (" + Value(v, "vendor") + ")"); return; }
                SendVendorStock(unit, "asked by " + Session.PlayerName(fromPlayer), true);
                return;
            }
            if (topic == "vendor.stock") { if (Session.Mode == SessionMode.Client) OnVendorStock(v); return; }
            if (topic == "vendor.refused")
            {
                if (Session.Mode != SessionMode.Client || Value(v, "player") != Session.LocalId.ToString(CultureInfo.InvariantCulture)) return;
                string who = Value(v, "name") == "" ? "the vendor" : Value(v, "name");
                VendorSay("refused", "the host refused the deal with " + who + ": " + Value(v, "reason") + "; gold and items go back to the host's figures");
                VendorNote("The host refused your deal with " + who + ": " + Value(v, "reason") + ". Your gold and items are put back.");
                Session.DropLocalTrade();
            }
        }

        /// <summary>Client: one part of the host's list; applied once every part has come.</summary>
        void OnVendorStock(Dictionary<string, string> v)
        {
            var inv = CultureInfo.InvariantCulture;
            string id = Value(v, "vendor");
            int seq, part, parts;
            if (id == "" || !int.TryParse(Value(v, "seq"), NumberStyles.Integer, inv, out seq) || !int.TryParse(Value(v, "part"), NumberStyles.Integer, inv, out part)
                || !int.TryParse(Value(v, "parts"), NumberStyles.Integer, inv, out parts) || parts < 1 || parts > 1000 || part < 0 || part >= parts) return;
            VendorStockParts got;
            if (!_vendorIncoming.TryGetValue(id, out got) || got.Seq != seq || got.Parts != parts) _vendorIncoming[id] = got = new VendorStockParts { Seq = seq, Parts = parts };
            var lines = new Dictionary<string, int>();
            foreach (var kv in v)
            {
                int n;
                if (kv.Key.StartsWith("i.", StringComparison.Ordinal) && int.TryParse(kv.Value, NumberStyles.Integer, inv, out n) && n > 0) lines[kv.Key.Substring(2)] = n;
            }
            got.Got[part] = lines;
            if (got.Got.Count < got.Parts) return;
            _vendorIncoming.Remove(id);
            var all = new Dictionary<string, int>();
            foreach (var p in got.Got.Values) foreach (var kv in p) all[kv.Key] = kv.Value;

            UnitEntityData unit = FindUnit(id);
            if (unit == null || VendorPart(unit) == null) { VendorSay("stock-missing", "the host sent the goods of a vendor that is not here (" + id + "); ignored"); return; }
            if (VendorBuyTableBusy(unit))
            {
                _vendorPending[id] = new KeyValuePair<Dictionary<string, int>, string>(all, Value(v, "fp"));
                VendorSay("stock-wait|" + id, "the host's list of " + unit.CharacterName + "'s goods waits until the buy table here is empty");
                return;
            }
            _vendorPending.Remove(id);
            ApplyVendorStock(unit, all, Value(v, "fp"));
        }

        static bool VendorBuyTableBusy(UnitEntityData unit)
        {
            return VendorTradingWith(unit) && Game.Instance.Vendor.ItemsForBuy.Items.Count > 0;
        }

        /// <summary>Client: make this copy's goods of the vendor match the host's list.</summary>
        void ApplyVendorStock(UnitEntityData unit, Dictionary<string, int> want, string hostFp)
        {
            ItemsCollection stock = unit.VendorInventory;
            if (stock == null) return;
            Dictionary<string, int> have = VendorCounts(unit, false);
            int added = 0, removed = 0, unknown = 0;
            ApplyingRemote = true;
            try
            {
                foreach (string guid in have.Keys.Union(want.Keys).ToList())
                {
                    int h, w;
                    have.TryGetValue(guid, out h); want.TryGetValue(guid, out w);
                    if (h > w)
                    {
                        int left = h - w;
                        foreach (ItemEntity item in stock.Items.Where(i => i != null && i.Blueprint != null && i.Blueprint.AssetGuid == guid).ToList())
                        {
                            if (left <= 0) break;
                            int take = Math.Min(left, item.Count);
                            stock.Remove(item, take);
                            left -= take; removed += take;
                        }
                    }
                    else if (w > h)
                    {
                        BlueprintItem blueprint = ResourcesLibrary.TryGetBlueprint<BlueprintItem>(guid);
                        if (blueprint == null) { unknown++; continue; }
                        stock.Add(blueprint, w - h);
                        added += w - h;
                        // BeginTrading identifies a vendor's goods; goods added after it would show unidentified.
                        foreach (ItemEntity item in stock.Items) if (item != null && item.Blueprint == blueprint && !item.IsIdentified) item.Identify();
                    }
                }
            }
            finally { ApplyingRemote = false; }
            if (added + removed + unknown == 0) return;
            string mine = VendorFingerprint(VendorCounts(unit, false));
            VendorSay("stock-copied|" + HostId(unit), unit.CharacterName + "'s goods copied from the host: " + added + " added, " + removed + " removed"
                + (unknown > 0 ? ", " + unknown + " kind(s) unknown here" : "") + "; fingerprint here " + mine + ", host " + hostFp);
            if (added + removed > 0) RefreshVendorWindow(unit);
        }

        /// <summary>The vendor window, if it shows this vendor, redrawn the way VendorUI.Fill and VendorUI.Deal do it.</summary>
        void RefreshVendorWindow(UnitEntityData unit)
        {
            if (!VendorTradingWith(unit)) return;
            var ui = UnityEngine.Object.FindObjectOfType<Kingmaker.UI.Vendor.VendorUI>();
            if (ui == null) return;   // trading without the window (the test bot), or the window is not shown
            try
            {
                VendorLogic trade = Game.Instance.Vendor;
                if (ui.Store != null)
                {
                    ui.Store.Setup(trade.StoreItems);   // Cleanup + new slots for the collection as it is now
                    if (ui.Store.Filter != null) ui.Store.Filter.ApplySortAndFilters();
                    ui.Store.Refresh();
                }
                if (ui.Buy != null) ui.Buy.Refresh();
                if (ui.PlayerStash != null) ui.PlayerStash.Refresh();
                ui.UpdateDeal(false);
                var money = typeof(Kingmaker.UI.Vendor.VendorUI).GetMethod("UpdatePlayerMoneyAndInventoryWeight", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                if (money != null) money.Invoke(ui, null);
                VendorSay("window-refreshed", "the open vendor window now shows " + unit.CharacterName + "'s goods as the host has them");
            }
            catch (Exception ex)
            {
                VendorSay("window-failed", "could not redraw the open vendor window (" + ex.Message + "); close and reopen it to see the host's goods");
                VendorNote("The vendor's goods changed on the host: close and reopen the vendor window to see them.");
            }
        }

        /// <summary>Every frame: a client's waiting lists are applied once its buy table is empty or trading ended.</summary>
        void VendorTick()
        {
            if (Session == null || Session.Mode != SessionMode.Client) { _vendorPending.Clear(); _vendorIncoming.Clear(); return; }
            if (_vendorPending.Count == 0 || !InGame) return;
            float now = Time.realtimeSinceStartup;
            if (now < _vendorTickAt) return;
            _vendorTickAt = now + 0.5f;
            foreach (string id in _vendorPending.Keys.ToList())
            {
                UnitEntityData unit = FindUnit(id);
                if (unit == null || VendorPart(unit) == null) { _vendorPending.Remove(id); continue; }
                if (VendorBuyTableBusy(unit)) continue;
                var wanted = _vendorPending[id];
                _vendorPending.Remove(id);
                ApplyVendorStock(unit, wanted.Key, wanted.Value);
            }
        }

        /// <summary>Host: a client's deal. Everything is checked before anything moves; gold moves first.</summary>
        void VendorApplyTrade(Dictionary<string, string> v, int fromPlayer)
        {
            if (!InGame) return;
            var inv = CultureInfo.InvariantCulture;
            Player player = Game.Instance.Player;
            string who = Session.PlayerName(fromPlayer);
            UnitEntityData vendorUnit = v.ContainsKey("vendor") ? FindUnit(v["vendor"]) : null;
            if (vendorUnit == null || VendorPart(vendorUnit) == null) { VendorRefuse(fromPlayer, null, "the vendor is not here on the host"); return; }
            ItemsCollection stock = vendorUnit.VendorInventory;
            if (stock == null) { VendorRefuse(fromPlayer, vendorUnit, "the vendor has no goods on the host"); return; }

            var buys = new Dictionary<string, int>();
            var sells = new Dictionary<string, int>();
            foreach (var kv in v)
            {
                int count;
                if (!int.TryParse(kv.Value, NumberStyles.Integer, inv, out count) || count <= 0) continue;
                if (kv.Key.StartsWith("buy.", StringComparison.Ordinal)) buys[kv.Key.Substring(4)] = count;
                else if (kv.Key.StartsWith("sell.", StringComparison.Ordinal)) sells[kv.Key.Substring(5)] = count;
            }
            long money;
            if (!long.TryParse(Value(v, "money"), NumberStyles.Integer, inv, out money)) { VendorRefuse(fromPlayer, vendorUnit, "the deal carried no price"); return; }

            // 1. The vendor still has what is bought (the store only: goods on the host's own buy table are taken).
            var inStock = new Dictionary<string, int>();
            VendorCountInto(inStock, stock.Items);
            foreach (var kv in buys)
            {
                int have; inStock.TryGetValue(kv.Key, out have);
                if (have < kv.Value) { VendorRefuse(fromPlayer, vendorUnit, VendorItemName(kv.Key) + " is no longer for sale (" + have + " of " + kv.Value + " left)"); return; }
            }
            // 2. The party still has what is sold (not worn).
            var carried = new Dictionary<string, int>();
            VendorCountInto(carried, player.Inventory.Items.Where(i => i != null && i.Wielder == null));
            foreach (var kv in sells)
            {
                int have; carried.TryGetValue(kv.Key, out have);
                if (have < kv.Value) { VendorRefuse(fromPlayer, vendorUnit, "the party no longer has " + kv.Value + " x " + VendorItemName(kv.Key) + " to sell (" + have + ")"); return; }
            }
            // 3. Gold, the way VendorLogic.IsDealPossible counts it: what is owned plus the deal's price must not be below zero.
            if (player.Money + money < 0) { VendorRefuse(fromPlayer, vendorUnit, "not enough gold (the deal costs " + (-money) + ", the party has " + player.Money + ")"); return; }
            if (money < 0 && !player.SpendMoney(-money)) { VendorRefuse(fromPlayer, vendorUnit, "not enough gold (the deal costs " + (-money) + ")"); return; }

            // Now move, the way VendorLogic.Deal does: sold goods get a sell time, bought ones lose it and remember the vendor.
            int bought = 0, sold = 0;
            TimeSpan now = Game.Instance.TimeController.GameTime;
            foreach (var kv in sells)
            {
                int left = kv.Value;
                foreach (ItemEntity item in player.Inventory.Items.Where(i => i != null && i.Blueprint != null && i.Blueprint.AssetGuid == kv.Key && i.Wielder == null).ToList())
                {
                    if (left <= 0) break;
                    int give = Math.Min(left, item.Count);
                    ItemEntity moved = player.Inventory.Transfer(item, give, stock);
                    if (moved != null) moved.SellTime = now;
                    left -= give; sold += give;
                }
            }
            foreach (var kv in buys)
            {
                int left = kv.Value;
                foreach (ItemEntity item in stock.Items.Where(i => i != null && i.Blueprint != null && i.Blueprint.AssetGuid == kv.Key).ToList())
                {
                    if (left <= 0) break;
                    int take = Math.Min(left, item.Count);
                    ItemEntity moved = stock.Transfer(item, take, player.Inventory);
                    if (moved != null) { moved.SellTime = null; moved.SetVendorIfNull(vendorUnit); }
                    left -= take; bought += take;
                }
            }
            if (money > 0) player.GainMoney(money);
            Log("Trade from " + who + " with " + vendorUnit.CharacterName + ": checked and made; bought " + bought + ", sold " + sold + ", gold " + (money >= 0 ? "+" : "") + money);
            RefreshVendorWindow(vendorUnit);   // the host's own window, if it shows this vendor
            SendVendorStock(vendorUnit, "after " + who + "'s deal", true);
        }

        static string VendorItemName(string guid)
        {
            BlueprintItem blueprint = ResourcesLibrary.TryGetBlueprint<BlueprintItem>(guid);
            if (blueprint == null) return guid;
            try { string name = blueprint.Name; if (!string.IsNullOrEmpty(name)) return name; } catch (Exception) { }
            return blueprint.name;
        }

        /// <summary>Host: tell the client why its deal was not made, and send the vendor's list so its copy is put right.</summary>
        void VendorRefuse(int fromPlayer, UnitEntityData vendorUnit, string reason)
        {
            string who = Session.PlayerName(fromPlayer);
            VendorSay("refused|" + fromPlayer, "refused " + who + "'s deal" + (vendorUnit != null ? " with " + vendorUnit.CharacterName : "") + ": " + reason);
            var answer = new Dictionary<string, string> { { "player", fromPlayer.ToString(CultureInfo.InvariantCulture) }, { "reason", reason } };
            if (vendorUnit != null) { answer["vendor"] = HostId(vendorUnit); answer["name"] = vendorUnit.CharacterName; }
            Session.SendGame("vendor.refused", answer);
            if (vendorUnit != null) SendVendorStock(vendorUnit, "after refusing " + who + "'s deal", true);
        }

        /// <summary>Bot: "vendor-stock [name]" lists a vendor's goods on this copy (the one traded with if no name).</summary>
        string BotVendor(string[] w, Session session)
        {
            if (w[0] != "vendor-stock") return null;
            Game game = Game.Instance;
            string name = w.Length > 1 ? string.Join(" ", w.Skip(1).ToArray()) : "";
            UnitEntityData unit = null;
            if (name == "") { if (game.Vendor.IsTrading) unit = game.Vendor.VendorUnit; }
            else
            {
                UnitEntityData me = game.Player.MainCharacter.Value;
                unit = game.State.Units.Where(u => u != null && VendorPart(u) != null && u.CharacterName != null && u.CharacterName.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)
                    .OrderBy(u => me != null ? (u.Position - me.Position).sqrMagnitude : 0f).FirstOrDefault();
            }
            if (unit == null) return "fail: " + (name == "" ? "not trading and no vendor named" : "no vendor named '" + name + "' here");
            Dictionary<string, int> counts = VendorCounts(unit, true);
            var shown = counts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Take(12).Select(kv => kv.Value + " x " + VendorBlueprintName(kv.Key)).ToArray();
            return "ok: " + unit.CharacterName + " on the " + session.Mode.ToString().ToLowerInvariant() + ": " + counts.Count + " kind(s), " + counts.Values.Sum() + " item(s), fingerprint " + VendorFingerprint(counts)
                + (_vendorPending.ContainsKey(HostId(unit)) ? " (the host's list waits for the buy table)" : "") + (shown.Length > 0 ? "; " + string.Join(", ", shown) + (counts.Count > shown.Length ? ", ..." : "") : "");
        }

        static string VendorBlueprintName(string guid)
        {
            BlueprintItem blueprint = ResourcesLibrary.TryGetBlueprint<BlueprintItem>(guid);
            return blueprint != null ? blueprint.name : guid;
        }
#else
        void OnVendorMessage(string topic, Dictionary<string, string> v, int fromPlayer) { }
        void VendorApplyTrade(Dictionary<string, string> v, int fromPlayer) { }
#endif
        #endregion
        #region portraits
#if !COOP_STUBS
        // ================================================================ portraits: custom portraits copied to the other computers
        //
        // Traced in the game's code (Kingmaker 2.1.7b), not run in the game yet:
        // - A unit's portrait is UnitDescriptor.UISettings (UnitUISettings): m_CustomPortrait (CustomPortraitRaw) is a
        //   PortraitData; PortraitData.IsCustom == a non-empty m_CustomPortraitId (CustomId).
        // - The images are files: CustomPortraitsManager.PortraitsRootFolderPath (= Application.persistentDataPath +
        //   BlueprintRoot.Instance.CharGen.PortraitFolderName), then <id>/, then CharGen.PortraitSmallName,
        //   PortraitMediumName, PortraitBigName, each + CharGen.PortraitsFormat. The names are blueprint data, read at runtime.
        // - Ids are numbers the game picks itself (CreateNew: the lowest free "D4", "0001"...), so the same id on two
        //   computers is often a different picture: folders are compared by content, never by name.
        // - Showing a custom portrait whose files are missing (PortraitData.EnsureImage -> EnsureCustomPortraits(id, true))
        //   CREATES the folder and writes the game's blank base images (CharGen.BasePortrait*) into it. So "the folder
        //   exists" does not mean "this copy has the picture": a folder whose three files are the base images counts as missing.
        // - The sprites are cached in the PortraitData (m_PortraitImage...) and in CustomPortraitsManager.m_LoadedPortraits by
        //   path. A new PortraitData(id) set with UnitUISettings.SetPortrait(PortraitData) starts with empty sprites; the party
        //   bar redraws on IUnitPortraitChangedHandler.HandlePortraitChanged (GroupCharacter re-runs Initialize), which is
        //   what the game's own SetPortrait action raises.
        //
        // Flow: every copy lists, every few seconds, the custom portraits of Player.AllCharacters with the content hash of
        // its own files ("portraits.have"; host -> everyone, client -> host). A copy whose picture differs asks
        // ("portraits.need", id + wanted hash); a copy whose files have that hash answers with "portraits.file" chunks.
        // A client follows the host's picture. The host only takes a client's picture when it has none of its own for
        // that id (missing, or the game's blank images). Received files go into a folder that does not exist yet: the same
        // id if free, else "coop-<hash>"; the unit is then pointed at that folder on this copy only. Nothing is overwritten.

        const float PortraitsCheckSeconds = 5f, PortraitsResendSeconds = 120f, PortraitsAskAgainSeconds = 45f, PortraitsAnswerAgainSeconds = 30f;
        const int PortraitsMaxAsks = 3, PortraitsBulkPerFrame = 2, PortraitsMaxOutbox = 1500;
        /// <summary>PortraitState: no usable picture here (no folder, a missing file, or only the game's blank images).</summary>
        const string PortraitLacking = "";
        /// <summary>PortraitState: a picture of this copy's own that is not sent (too large, not PNG/JPEG, unsafe id).</summary>
        const string PortraitOwnOnly = "x";

        class PortraitWant { public string Id; public string Hash; public readonly HashSet<string> Units = new HashSet<string>(); public float AskedAt = -1000f; public int Asks; public int From; }
        class PortraitFile { public long Length; public DateTime Time; public string Hash; public bool Image; }

        readonly Dictionary<string, float> _portraitsSaidAt = new Dictionary<string, float>();
        readonly Dictionary<string, PortraitWant> _portraitWants = new Dictionary<string, PortraitWant>();   // by set hash
        readonly PortraitRules.Assembler _portraitParts = new PortraitRules.Assembler();
        readonly Queue<KeyValuePair<string, Dictionary<string, string>>> _portraitOutbox = new Queue<KeyValuePair<string, Dictionary<string, string>>>();
        readonly Dictionary<string, float> _portraitAnsweredAt = new Dictionary<string, float>();
        readonly Dictionary<string, PortraitFile> _portraitFiles = new Dictionary<string, PortraitFile>();
        string _portraitsLastHave;
        float _portraitsHaveAt = -1000f, _portraitsCheckAt = -1000f;
        SessionMode _portraitsMode = SessionMode.Offline;
        string[] _portraitNames, _portraitBlankHashes;
        bool _portraitsSetUp, _portraitsUsable;

        void PortraitsSay(string key, string text)
        {
            float now = Time.realtimeSinceStartup, at;
            if (_portraitsSaidAt.TryGetValue(key, out at) && now - at < 10f) return;
            _portraitsSaidAt[key] = now;
            Log("Co-op: " + text);
        }

        void PortraitsReset()
        {
            _portraitWants.Clear(); _portraitParts.Clear(); _portraitOutbox.Clear(); _portraitAnsweredAt.Clear();
            _portraitsLastHave = null; _portraitsHaveAt = -1000f; _portraitsCheckAt = -1000f;
        }

        /// <summary>
        /// The game's file names (validated) and the hashes of its blank base images. Without both the copying stays off:
        /// a blank folder taken for a real picture would replace a good portrait with a blank one.
        /// </summary>
        bool PortraitsUsable()
        {
            if (_portraitsSetUp) return _portraitsUsable;
            _portraitsSetUp = true;
            try
            {
                CharGenRoot gen = BlueprintRoot.Instance.CharGen;
                string format = gen.PortraitsFormat ?? "";
                var names = new[] { gen.PortraitSmallName + format, gen.PortraitMediumName + format, gen.PortraitBigName + format };
                if (names.Any(n => !PortraitRules.IsSafeFileName(n)) || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
                {
                    Log("Co-op: custom portraits are not copied: unexpected portrait file names " + string.Join(", ", names));
                    return false;
                }
                var blanks = new[] { gen.BasePortraitSmall, gen.BasePortraitMedium, gen.BasePortraitBig }
                    .Select(s => PortraitRules.Sha1(ImageConversion.EncodeToPNG(s.texture))).ToArray();
                _portraitNames = names; _portraitBlankHashes = blanks; _portraitsUsable = true;
                Log("Co-op: custom portraits are compared with the others (" + string.Join(", ", names) + " in " + CustomPortraitsManager.PortraitsRootFolderPath + ")");
            }
            catch (Exception ex) { Log("Co-op: custom portraits are not copied: " + ex.Message); }
            return _portraitsUsable;
        }

        static string PortraitRoot { get { return CustomPortraitsManager.PortraitsRootFolderPath; } }

        static string CustomPortraitId(UnitEntityData unit)
        {
            PortraitData p = unit == null || unit.Descriptor == null || unit.Descriptor.UISettings == null ? null : unit.Descriptor.UISettings.CustomPortraitRaw;
            return p != null && p.IsCustom ? p.CustomId : null;
        }

        bool PortraitFolderExists(string id)
        {
            string folder = PortraitRules.FolderFor(PortraitRoot, id);
            return folder == null || Directory.Exists(folder) || File.Exists(folder);   // an unsafe id counts as taken
        }

        PortraitFile PortraitFileInfo(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists) return null;
            PortraitFile known;
            if (_portraitFiles.TryGetValue(path, out known) && known.Length == info.Length && known.Time == info.LastWriteTimeUtc) return known;
            var f = new PortraitFile { Length = info.Length, Time = info.LastWriteTimeUtc };
            if (info.Length > 0 && info.Length <= PortraitRules.MaxFileBytes)
            {
                byte[] data = File.ReadAllBytes(path);
                f.Image = PortraitRules.LooksLikeImage(data);
                f.Hash = PortraitRules.Sha1(data);
            }
            if (_portraitFiles.Count > 200) _portraitFiles.Clear();
            _portraitFiles[path] = f;
            return f;
        }

        /// <summary>The content hash of portrait folder id here, or PortraitLacking, or PortraitOwnOnly.</summary>
        string PortraitState(string id)
        {
            string folder = PortraitRules.FolderFor(PortraitRoot, id);
            if (folder == null) return PortraitOwnOnly;
            if (!Directory.Exists(folder)) return PortraitLacking;
            var hashes = new List<string>();
            bool own = false;
            for (int k = 0; k < 3; k++)
            {
                PortraitFile f;
                try { f = PortraitFileInfo(Path.Combine(folder, _portraitNames[k])); }
                catch (Exception) { return PortraitOwnOnly; }
                if (f == null) return PortraitLacking;   // the game fills a missing file with its blank image
                if (!f.Image) own = true;
                hashes.Add(f.Hash);
            }
            if (own) return PortraitOwnOnly;
            if (hashes.SequenceEqual(_portraitBlankHashes)) return PortraitLacking;
            return PortraitRules.SetHash(hashes) ?? PortraitOwnOnly;
        }

        UnitEntityData PortraitUnit(string hostId)
        {
            foreach (UnitEntityData u in Game.Instance.Player.AllCharacters)
                if (u != null && HostId(u) == hostId) return u;
            return null;
        }

        /// <summary>Point the unit at portrait folder id on this copy (fresh sprites) and redraw its portrait.</summary>
        void PointPortraitAt(UnitEntityData unit, string id, string why)
        {
            string before = CustomPortraitId(unit);
            unit.Descriptor.UISettings.SetPortrait(new PortraitData(id));
            Kingmaker.PubSubSystem.EventBus.RaiseEvent<Kingmaker.PubSubSystem.IUnitPortraitChangedHandler>(h => h.HandlePortraitChanged(unit));
            PortraitsSay("point-" + unit.UniqueId, unit.CharacterName + "'s portrait on this copy: " + (before ?? "none") + " -> " + id + " (" + why + ")");
        }

        // SendBulk is shared by every part (defined once, in the vendor region).

        void PortraitsTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline || session.Mode != _portraitsMode)
            {
                if (_portraitsMode != SessionMode.Offline || _portraitWants.Count > 0) PortraitsReset();
                _portraitsMode = session == null ? SessionMode.Offline : session.Mode;
                if (_portraitsMode == SessionMode.Offline) return;
            }
            for (int i = 0; i < PortraitsBulkPerFrame && _portraitOutbox.Count > 0; i++)
            {
                var m = _portraitOutbox.Dequeue();
                SendBulk(m.Key, m.Value);
            }
            if (!InGame || (session.Mode == SessionMode.Client && !session.Welcomed)) return;
            float now = Time.realtimeSinceStartup;
            if (now - _portraitsCheckAt < PortraitsCheckSeconds) return;
            _portraitsCheckAt = now;
            if (!PortraitsUsable()) return;

            var v = new Dictionary<string, string>();
            int n = 0;
            foreach (UnitEntityData u in Game.Instance.Player.AllCharacters)
            {
                string id = CustomPortraitId(u);
                if (id == null || !PortraitRules.IsSafeId(id)) continue;
                string ni = n.ToString(CultureInfo.InvariantCulture);
                v["u" + ni] = HostId(u); v["p" + ni] = id; v["h" + ni] = PortraitState(id);
                if (++n >= 64) break;
            }
            v["n"] = n.ToString(CultureInfo.InvariantCulture);
            string sig = string.Join(";", v.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value).ToArray());
            if (sig != _portraitsLastHave || now - _portraitsHaveAt > PortraitsResendSeconds)
            {
                _portraitsLastHave = sig; _portraitsHaveAt = now;
                Session.SendGame("portraits.have", v);
            }
            PortraitsAsk(now);
        }

        void PortraitsAsk(float now)
        {
            var v = new Dictionary<string, string>();
            int n = 0;
            foreach (PortraitWant want in _portraitWants.Values.ToList())
            {
                if (now - want.AskedAt < PortraitsAskAgainSeconds) continue;
                if (want.Asks >= PortraitsMaxAsks)
                {
                    PortraitsSay("gave-up-" + want.Hash, "portrait '" + want.Id + "' did not arrive after " + want.Asks + " requests; this copy keeps showing its own");
                    _portraitWants.Remove(want.Hash); _portraitParts.Drop(want.Hash);
                    continue;
                }
                if (!_portraitParts.Expect(want.Hash)) continue;   // too many at once: the next round
                want.AskedAt = now; want.Asks++;
                string ni = n.ToString(CultureInfo.InvariantCulture);
                v["p" + ni] = want.Id; v["h" + ni] = want.Hash;
                if (++n >= 8) break;
            }
            if (n == 0) return;
            v["n"] = n.ToString(CultureInfo.InvariantCulture);
            Session.SendGame("portraits.need", v);
        }

        bool OnPortraitsMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (!topic.StartsWith("portraits.", StringComparison.Ordinal)) return false;
            if (!InGame || !Mirroring || !PortraitsUsable()) return true;
            try
            {
                switch (topic)
                {
                    case "portraits.have": OnPortraitsHave(v, fromPlayer); break;
                    case "portraits.need": OnPortraitsNeed(v, fromPlayer); break;
                    case "portraits.file": OnPortraitsFile(v, fromPlayer); break;
                }
            }
            catch (Exception ex) { PortraitsSay("failed-" + topic, "portrait message '" + topic + "' failed: " + ex.Message); }
            return true;
        }

        static int PortraitInt(Dictionary<string, string> v, string key)
        {
            int x;
            return int.TryParse(Value(v, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out x) ? x : -1;
        }

        void OnPortraitsHave(Dictionary<string, string> v, int fromPlayer)
        {
            bool host = Session.Mode == SessionMode.Host;
            if (host) _portraitsHaveAt = -1000f;   // a client listed its portraits: answer with the host's at the next check
            int n = Math.Min(PortraitInt(v, "n"), 64);
            for (int i = 0; i < n; i++)
            {
                string ni = i.ToString(CultureInfo.InvariantCulture);
                string unitId = Value(v, "u" + ni), id = Value(v, "p" + ni), hash = Value(v, "h" + ni);
                if (!PortraitRules.IsSafeId(id) || !PortraitRules.IsHash(hash)) continue;   // the sender has nothing to send for it
                UnitEntityData unit = PortraitUnit(unitId);
                if (unit == null) continue;
                string localId = CustomPortraitId(unit);
                string local = localId == null ? PortraitLacking : PortraitState(localId);
                if (local == hash) continue;
                // The host's copy is the truth: a client follows the host's picture. The host takes a client's picture
                // only for a custom portrait of its own that it has no files for.
                if (host && (localId == null || local != PortraitLacking)) continue;
                bool write;
                string target = PortraitRules.ChooseFolder(id, hash, PortraitFolderExists, PortraitState, out write);
                if (target != null && !write)
                {
                    if (localId != target) PointPortraitAt(unit, target, "the same picture as on " + Session.PlayerName(fromPlayer) + "'s copy is already here");
                    continue;
                }
                PortraitWant want;
                if (!_portraitWants.TryGetValue(hash, out want))
                {
                    if (_portraitWants.Count >= 16) { PortraitsSay("too-many", "too many custom portraits to fetch at once; the rest follow later"); continue; }
                    _portraitWants[hash] = want = new PortraitWant { Id = id, Hash = hash, From = fromPlayer };
                    PortraitsSay("want-" + hash, unit.CharacterName + "'s portrait '" + id + "' differs from " + Session.PlayerName(fromPlayer) + "'s copy (" + (local == PortraitLacking ? "no picture here" : "another picture here") + "); asking for it");
                }
                want.Units.Add(unitId);
            }
        }

        void OnPortraitsNeed(Dictionary<string, string> v, int fromPlayer)
        {
            float now = Time.realtimeSinceStartup;
            int n = Math.Min(PortraitInt(v, "n"), 8);
            var used = new HashSet<string>(Game.Instance.Player.AllCharacters.Select(u => CustomPortraitId(u)).Where(PortraitRules.IsSafeId));
            for (int i = 0; i < n; i++)
            {
                string ni = i.ToString(CultureInfo.InvariantCulture);
                string id = Value(v, "p" + ni), hash = Value(v, "h" + ni);
                if (!PortraitRules.IsSafeId(id) || !PortraitRules.IsHash(hash)) continue;
                // Only portraits this copy's characters use (or a copy stored by this mod) are ever sent; never other files.
                string source = used.Concat(new[] { PortraitRules.CoopId(hash) }).FirstOrDefault(x => PortraitState(x) == hash);
                if (source == null) continue;   // not here, or a different picture: another copy may answer
                float at;
                if (_portraitAnsweredAt.TryGetValue(hash, out at) && now - at < PortraitsAnswerAgainSeconds) continue;
                string folder = PortraitRules.FolderFor(PortraitRoot, source);
                var files = new List<byte[]>();
                for (int k = 0; k < 3; k++) files.Add(File.ReadAllBytes(Path.Combine(folder, _portraitNames[k])));
                if (PortraitRules.SetHash(files.Select(PortraitRules.Sha1).ToList()) != hash || files.Any(f => !PortraitRules.LooksLikeImage(f))) continue;   // changed meanwhile
                int messages = files.Sum(f => PortraitRules.PartsFor(f.Length));
                if (_portraitOutbox.Count + messages > PortraitsMaxOutbox) { PortraitsSay("outbox", "portrait sending is busy; '" + id + "' is sent on a later request"); continue; }
                _portraitAnsweredAt[hash] = now;
                for (int k = 0; k < 3; k++)
                {
                    List<string> parts = PortraitRules.Split(files[k]);
                    string fileHash = PortraitRules.Sha1(files[k]);
                    for (int p = 0; p < parts.Count; p++)
                        _portraitOutbox.Enqueue(new KeyValuePair<string, Dictionary<string, string>>("portraits.file", new Dictionary<string, string> {
                            { "p", id }, { "h", hash }, { "kind", PortraitRules.Kinds[k] },
                            { "part", p.ToString(CultureInfo.InvariantCulture) }, { "parts", parts.Count.ToString(CultureInfo.InvariantCulture) },
                            { "size", files[k].Length.ToString(CultureInfo.InvariantCulture) }, { "fh", fileHash }, { "data", parts[p] } }));
                }
                PortraitsSay("send-" + hash, "sending portrait '" + source + "' (" + (files.Sum(f => (long)f.Length) / 1024) + " KB, " + messages + " messages) for " + Session.PlayerName(fromPlayer));
            }
        }

        void OnPortraitsFile(Dictionary<string, string> v, int fromPlayer)
        {
            string hash = Value(v, "h");
            PortraitWant want;
            if (!_portraitWants.TryGetValue(hash, out want) || !_portraitParts.Expects(hash)) return;   // not asked for here (another copy's answer)
            string refused = _portraitParts.Add(hash, Value(v, "kind"), PortraitInt(v, "part"), PortraitInt(v, "parts"), PortraitInt(v, "size"), Value(v, "fh"), Value(v, "data"));
            if (refused != null) { PortraitsSay("refused-" + hash, "portrait '" + want.Id + "' from " + Session.PlayerName(fromPlayer) + " refused: " + refused); return; }
            byte[][] files = _portraitParts.Take(hash);
            if (files == null) return;
            _portraitWants.Remove(hash);
            bool write;
            string target = PortraitRules.ChooseFolder(want.Id, hash, PortraitFolderExists, PortraitState, out write);
            if (target == null) { PortraitsSay("no-folder-" + hash, "portrait '" + want.Id + "' from " + Session.PlayerName(fromPlayer) + " not stored: its id and " + PortraitRules.CoopId(hash) + " are both taken here by other pictures"); return; }
            if (write)
            {
                string failed = PortraitRules.WriteSet(PortraitRoot, target, _portraitNames, files);
                if (failed != null) { PortraitsSay("write-" + hash, "portrait '" + want.Id + "' from " + Session.PlayerName(fromPlayer) + " not stored: " + failed); return; }
                Log("Co-op: stored portrait '" + want.Id + "' from " + Session.PlayerName(fromPlayer) + " in " + PortraitRules.FolderFor(PortraitRoot, target) + " (" + (files.Sum(f => (long)f.Length) / 1024) + " KB)");
            }
            foreach (string unitId in want.Units)
            {
                UnitEntityData unit = PortraitUnit(unitId);
                if (unit != null) PointPortraitAt(unit, target, "picture from " + Session.PlayerName(fromPlayer) + "'s copy");
            }
            _portraitsCheckAt = -1000f;   // list again soon
        }

        string BotPortraits(string[] w)
        {
            if (w[0] != "portraits") return null;
            if (!PortraitsUsable()) return "fail: custom portraits are not compared (see the log)";
            if (w.Length > 1 && w[1] == "check") { _portraitsCheckAt = -1000f; _portraitsHaveAt = -1000f; foreach (PortraitWant want in _portraitWants.Values) want.AskedAt = -1000f; }
            var lines = new List<string>();
            foreach (UnitEntityData u in Game.Instance.Player.AllCharacters)
            {
                string id = CustomPortraitId(u);
                if (id == null) { lines.Add(u.CharacterName + "=game portrait"); continue; }
                string state = PortraitState(id);
                lines.Add(u.CharacterName + "=" + id + (state == PortraitLacking ? " (no files here)" : state == PortraitOwnOnly ? " (files here, not sendable)" : " (files " + state.Substring(0, 8) + ")"));
            }
            return "ok: " + string.Join("; ", lines.ToArray()) + "; fetching " + _portraitWants.Count + ", to send " + _portraitOutbox.Count;
        }
#endif
        #endregion
        #region stash
        // ================================================================ stash: items put into the shared stash or a container
        //
        // The party inventory is copied from the host (ApplyInventory fills every shortfall), but containers were not.
        // An item a client moved from the party inventory into Player.SharedStash (the kingdom stash), a chest or a body
        // came back into its inventory at the next belongings tick while it also stayed in the container on that copy
        // only: a duplicate. Every UI path that moves items (LootWindowController.MoveItemBetweenCollections, the
        // console SlotsGroupVM, VendorLogic, DropItem) ends in the private
        // ItemsCollection.Transfer(ItemEntity item, int count, ItemsCollection to, bool noAutoMerge), which this part hooks.
        // - Client, party inventory -> container: "stash.put" (req, container id, item blueprint, count) to the host,
        //   and the item's count is held here (Session.NoteLocalTrade) until the host's inventory shows the move.
        // - Host: moves the same number of loose copies into the same container and answers "stash.answer"; a
        //   refusal (no such container here, no such item, another area) makes the client move its items back.
        // - Container -> party inventory on a client: the existing loot path (MsgType.LootTake, TakeLoot) takes the
        //   items on the host; "stash.from" only tells the host which container to take them from first.
        // - Host: any container whose items changed through Transfer (its own looting, a repeated put or take) is sent
        //   as "stash.contents" (blueprint counts); clients make their copy match it, except while a put or take of
        //   their own to that container waits for the host, and never while their loot window is open.
        // Container ids: "stash" (Player.SharedStash), the LootComponent's InteractionTag ("mo:<map object>#<i>#<type>",
        // see #region local), "unit:<host unit id>" for the inventory of a dead unit that is not in the party.
        // The state check carries "info.stash" (kinds:total:fingerprint of the shared stash), report-only.

        const float StashPutHold = 10f;      // client: a put waits this long for the host's answer
        const float StashTakeHold = 4f;      // client: a take waits this long (Session's loot grace)
        const float StashSendInterval = 0.5f;
        const int StashMaxKinds = 1500;

        class StashState { public ItemsCollection From, To; public string Guid; public int Count; }
        class StashPut { public string Id, Guid, Name; public int Count; public float At; }

        public static bool StashApplying;   // this part is changing a collection itself: the hook leaves it alone
        public int StashPutsSent, StashPutsDone, StashPutsRefused, StashContentsApplied;
        public string StashNotice = "";
        float _stashNoticeAt = -100f;
        int _stashReq;
        readonly Dictionary<string, StashPut> _stashPuts = new Dictionary<string, StashPut>();          // client: req -> put waiting for the host
        readonly Dictionary<string, KeyValuePair<string, float>> _stashPending = new Dictionary<string, KeyValuePair<string, float>>(); // client: container -> (req or "", until)
        readonly Dictionary<string, Dictionary<string, string>> _stashLatest = new Dictionary<string, Dictionary<string, string>>(); // client: container -> host's contents not yet applied
        readonly HashSet<ItemsCollection> _stashDirty = new HashSet<ItemsCollection>();                  // host: changed through Transfer
        readonly Dictionary<string, KeyValuePair<string, float>> _stashTakeHint = new Dictionary<string, KeyValuePair<string, float>>(); // host: item -> (container, until)
        float _stashSendTimer;
        readonly Dictionary<string, float> _stashSaidAt = new Dictionary<string, float>();

        void StashSay(string key, string text, bool notice)
        {
            float now = Time.realtimeSinceStartup, at;
            if (notice) { StashNotice = "Co-op: " + text; _stashNoticeAt = now; }
            if (_stashSaidAt.TryGetValue(key, out at) && now - at < 5f) return;
            _stashSaidAt[key] = now;
            Log("Co-op: " + text);
        }

        /// <summary>The line for the mod window: the latest refusal or correction, for 30 seconds.</summary>
        public string StashStatusLine { get { return Time.realtimeSinceStartup - _stashNoticeAt < 30f ? StashNotice : ""; } }

        /// <summary>Container id of a collection, or null when it is not a container this part follows.</summary>
        string StashId(ItemsCollection c)
        {
#if COOP_STUBS
            return null;
#else
            Player player = Game.Instance.Player;
            if (c == null || c == player.Inventory || c.IsVendorTable) return null;
            if (c == player.SharedStash) return "stash";
            foreach (LootComponent lc in UnityEngine.Object.FindObjectsOfType<LootComponent>())
            {
                if (lc == null || lc.Loot != c) continue;
                string tag = InteractionTag(lc);
                return tag == "" ? null : tag;
            }
            var party = new HashSet<UnitEntityData>(player.ControllableCharacters);
            foreach (UnitEntityData unit in Game.Instance.State.Units)
                if (unit.Descriptor.Inventory == c && unit.Descriptor.State.IsDead && !party.Contains(unit)) return "unit:" + HostId(unit);
            return null;
#endif
        }

        /// <summary>The collection a container id names on this copy, or null.</summary>
        ItemsCollection StashFind(string id)
        {
#if COOP_STUBS
            return null;
#else
            if (string.IsNullOrEmpty(id)) return null;
            if (id == "stash") return Game.Instance.Player.SharedStash;
            if (id.StartsWith(TagPrefix)) { var lc = FindTaggedInteraction(id) as LootComponent; return lc == null ? null : lc.Loot; }
            if (id.StartsWith("unit:"))
            {
                UnitEntityData unit = FindUnit(id.Substring(5));
                return unit != null && unit.Descriptor.State.IsDead && unit.Descriptor.Inventory != Game.Instance.Player.Inventory ? unit.Descriptor.Inventory : null;
            }
            return null;
#endif
        }

        static bool StashNeedsArea(string id) { return id != "stash"; }

        /// <summary>Called from TakeLoot (host): the container a client said it took this item from comes first.</summary>
        List<ItemsCollection> StashOrderSources(string itemGuid, List<ItemsCollection> sources)
        {
            KeyValuePair<string, float> hint;
            if (!_stashTakeHint.TryGetValue(itemGuid, out hint) || hint.Value < Time.realtimeSinceStartup) return sources;
            ItemsCollection first = StashFind(hint.Key);
            if (first == null || first == Game.Instance.Player.Inventory) return sources;
            var ordered = new List<ItemsCollection> { first };
            foreach (ItemsCollection s in sources) if (s != first) ordered.Add(s);
            return ordered;
        }

#if !COOP_STUBS
        // ---------------------------------------------------------------- the hook (Main.StashTransferPrefix/Postfix)

        /// <summary>Prefix on ItemsCollection.Transfer(item, count, to, noAutoMerge): what is about to move. Null: not followed.</summary>
        public object StashBeforeTransfer(ItemsCollection from, ItemEntity item, int count, ItemsCollection to)
        {
            if (StashApplying || Session == null || item == null || item.Blueprint == null || from == to) return null;
            if (Session.Mode == SessionMode.Host ? Session.PlayerCount <= 1 : Session.Mode != SessionMode.Client || !Session.Welcomed || ApplyingRemote) return null;
            if (!InGame) return null;
            return new StashState { From = from, To = to, Guid = item.Blueprint.AssetGuid, Count = Math.Min(count, item.Count) };
        }

        /// <summary>Postfix: the move happened when the game returned an item.</summary>
        public void StashAfterTransfer(object state, ItemEntity moved)
        {
            var s = state as StashState;
            if (s == null || moved == null || s.Count <= 0) return;
            Player player = Game.Instance.Player;
            if (Session.Mode == SessionMode.Host)
            {
                if (Session.PlayerCount <= 1) return;
                if (s.From != player.Inventory) _stashDirty.Add(s.From);
                if (s.To != player.Inventory) _stashDirty.Add(s.To);
                return;
            }
            if (Session.Mode != SessionMode.Client || Session.AreaMismatch) return;
            if (s.From == player.Inventory)
            {
                string id = StashId(s.To);
                if (id == null) return;
                string req = Session.LocalId + "-" + (++_stashReq);
                string name = moved.Blueprint.name;
                _stashPuts[req] = new StashPut { Id = id, Guid = s.Guid, Name = name, Count = s.Count, At = Time.realtimeSinceStartup };
                _stashPending[id] = new KeyValuePair<string, float>(req, Time.realtimeSinceStartup + StashPutHold);
                Session.NoteLocalTrade(new[] { s.Guid });
                Session.SendGame("stash.put", new Dictionary<string, string> {
                    { "req", req }, { "to", id }, { "area", AreaId }, { "item", s.Guid }, { "n", s.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "name", name } });
                StashPutsSent++;
                StashSay("put-" + id, "put " + s.Count + " x " + name + " into " + StashName(id) + "; the host repeats it", false);
            }
            else if (s.To == player.Inventory)
            {
                string id = StashId(s.From);
                if (id == null) return;
                // The item itself reaches the host through the loot path (LootTake); this only names the container.
                KeyValuePair<string, float> pending;
                if (!_stashPending.TryGetValue(id, out pending) || pending.Key == "")
                    _stashPending[id] = new KeyValuePair<string, float>("", Time.realtimeSinceStartup + StashTakeHold);
                Session.SendGame("stash.from", new Dictionary<string, string> { { "from", id }, { "area", AreaId }, { "item", s.Guid } });
            }
        }

        static string StashName(string id)
        {
            if (id == "stash") return "the shared stash";
            if (id.StartsWith("unit:")) return "a body";
            return "a container";
        }

        // ---------------------------------------------------------------- host

        void StashApplyPut(Dictionary<string, string> v, int fromPlayer)
        {
            string req = Value(v, "req"), id = Value(v, "to"), guid = Value(v, "item"), name = Value(v, "name");
            int n;
            int.TryParse(Value(v, "n"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n);
            string why = null;
            ItemsCollection target = null;
            if (n <= 0 || guid == "") why = "the request was empty";
            else if (!InGame) why = "the host is not in the game";
            else if (StashNeedsArea(id) && Value(v, "area") != AreaId) why = "the host is in another area";
            else if ((target = StashFind(id)) == null) why = "the host cannot find that container";
            int moved = 0;
            if (why == null)
            {
                Player player = Game.Instance.Player;
                // Loose copies only: an item somebody wears on the host stays worn.
                foreach (ItemEntity item in player.Inventory.Items.ToList())
                {
                    if (moved >= n) break;
                    if (item == null || item.Blueprint == null || item.Blueprint.AssetGuid != guid || item.HoldingSlot != null) continue;
                    int take = Math.Min(item.Count, n - moved);
                    if (player.Inventory.Transfer(item, take, target) != null) moved += take;
                }
                if (moved == 0) why = "the host's party inventory has no loose " + (name == "" ? guid : name);
            }
            var answer = new Dictionary<string, string> { { "for", fromPlayer.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "req", req }, { "moved", moved.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "n", n.ToString(System.Globalization.CultureInfo.InvariantCulture) } };
            if (why != null) answer["why"] = why;
            Session.SendGame("stash.answer", answer);
            if (target != null && moved > 0) { _stashDirty.Remove(target); StashSendContents(id, target, req); }
            if (why != null) StashSay("refuse-" + fromPlayer, "refused " + Session.PlayerName(fromPlayer) + "'s " + n + " x " + name + " into " + StashName(id) + ": " + why, true);
            else StashSay("did-" + id, "put " + moved + " x " + name + " into " + StashName(id) + " for " + Session.PlayerName(fromPlayer) + (moved < n ? " (asked for " + n + ")" : ""), false);
        }

        void StashSendContents(string id, ItemsCollection c, string req)
        {
            var counts = StashCounts(c);
            if (counts.Count > StashMaxKinds) { StashSay("big-" + id, StashName(id) + " holds " + counts.Count + " kinds of item, too many to send; clients' copies are not corrected", false); return; }
            var v = new Dictionary<string, string> { { "id", id }, { "area", AreaId }, { "req", req ?? "" } };
            foreach (var kv in counts) v["i:" + kv.Key] = kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            SendBulk("stash.contents", v);
        }


        static Dictionary<string, int> StashCounts(ItemsCollection c)
        {
            var counts = new Dictionary<string, int>();
            foreach (ItemEntity item in c.Items)
            {
                if (item == null || item.Blueprint == null) continue;
                int had;
                counts.TryGetValue(item.Blueprint.AssetGuid, out had);
                counts[item.Blueprint.AssetGuid] = had + item.Count;
            }
            return counts;
        }

        void StashHostTick(float dt)
        {
            _stashSendTimer += dt;
            if (_stashSendTimer < StashSendInterval) return;
            _stashSendTimer = 0;
            if (_stashDirty.Count > 0)
            {
                var dirty = _stashDirty.ToList();
                _stashDirty.Clear();
                foreach (ItemsCollection c in dirty)
                {
                    string id = StashId(c);
                    if (id != null) StashSendContents(id, c, "");
                }
            }
            float now = Time.realtimeSinceStartup;
            foreach (string old in _stashTakeHint.Where(kv => kv.Value.Value < now).Select(kv => kv.Key).ToList()) _stashTakeHint.Remove(old);
        }

        // ---------------------------------------------------------------- client

        void StashOnAnswer(Dictionary<string, string> v)
        {
            if (Value(v, "for") != Session.LocalId.ToString(System.Globalization.CultureInfo.InvariantCulture)) return;
            string req = Value(v, "req");
            StashPut put;
            if (!_stashPuts.TryGetValue(req, out put)) return;
            _stashPuts.Remove(req);
            int moved;
            int.TryParse(Value(v, "moved"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out moved);
            string why = Value(v, "why");
            if (moved >= put.Count) { StashPutsDone++; return; }   // the contents message that follows clears the wait
            KeyValuePair<string, float> pending;
            if (_stashPending.TryGetValue(put.Id, out pending) && pending.Key == req) _stashPending.Remove(put.Id);
            if (moved > 0)
            {
                // Partly done: the host's contents (sent with this req) and inventory figures set both sides right.
                StashPutsDone++;
                StashSay("partial-" + put.Id, "the host had only " + moved + " of " + put.Count + " x " + put.Name + " to put into " + StashName(put.Id) + "; this copy follows the host", true);
                return;
            }
            StashPutsRefused++;
            // Refused: take the items back out of the container here, so nothing is left on this copy only.
            int back = 0;
            ItemsCollection c = StashFind(put.Id);
            if (c != null)
            {
                Player player = Game.Instance.Player;
                StashApplying = true;
                try
                {
                    foreach (ItemEntity item in c.Items.ToList())
                    {
                        if (back >= put.Count) break;
                        if (item == null || item.Blueprint == null || item.Blueprint.AssetGuid != put.Guid) continue;
                        int take = Math.Min(item.Count, put.Count - back);
                        if (c.Transfer(item, take, player.Inventory) != null) back += take;
                    }
                }
                finally { StashApplying = false; }
                Session.NoteLocalTrade(new[] { put.Guid });   // not a pick-up: keep the loot path from reporting it
            }
            StashSay("refused-" + put.Id, "the host refused to put " + put.Count + " x " + put.Name + " into " + StashName(put.Id) + " (" + (why == "" ? "no reason given" : why) + "); " + (back > 0 ? back + " taken back into the party inventory" : "the inventory follows the host"), true);
        }

        void StashOnContents(Dictionary<string, string> v)
        {
            string id = Value(v, "id");
            if (id == "") return;
            if (StashNeedsArea(id) && Value(v, "area") != AreaId) return;
            KeyValuePair<string, float> pending;
            if (_stashPending.TryGetValue(id, out pending))
            {
                string req = Value(v, "req");
                if (pending.Key != "" && req == pending.Key) _stashPending.Remove(id);
                else if (pending.Value > Time.realtimeSinceStartup) { _stashLatest[id] = v; return; }
                else _stashPending.Remove(id);
            }
            _stashLatest[id] = v;
            StashApplyLatest();
        }

        bool StashLootWindowOpen()
        {
            var ui = Game.Instance.UI;
            return ui != null && ui.LootWindowController != null && ui.LootWindowController.IsShow;
        }

        void StashApplyLatest()
        {
            if (_stashLatest.Count == 0 || StashLootWindowOpen()) return;
            float now = Time.realtimeSinceStartup;
            foreach (string id in _stashLatest.Keys.ToList())
            {
                KeyValuePair<string, float> pending;
                if (_stashPending.TryGetValue(id, out pending))
                {
                    if (pending.Value > now) continue;
                    _stashPending.Remove(id);
                }
                Dictionary<string, string> v = _stashLatest[id];
                _stashLatest.Remove(id);
                if (StashNeedsArea(id) && Value(v, "area") != AreaId) continue;
                ItemsCollection c = StashFind(id);
                if (c == null) { StashSay("nofind-" + id, "the host changed " + StashName(id) + " (" + id + ") that this copy cannot find", false); continue; }
                StashMatch(id, c, v);
            }
        }

        void StashMatch(string id, ItemsCollection c, Dictionary<string, string> v)
        {
            var host = new Dictionary<string, int>();
            foreach (var kv in v)
            {
                if (!kv.Key.StartsWith("i:")) continue;
                int n;
                if (int.TryParse(kv.Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out n) && n > 0) host[kv.Key.Substring(2)] = n;
            }
            Dictionary<string, int> here = StashCounts(c);
            int added = 0, removed = 0;
            StashApplying = true;
            try
            {
                foreach (var kv in host)
                {
                    int have;
                    here.TryGetValue(kv.Key, out have);
                    if (have >= kv.Value) continue;
                    BlueprintItem bp = ResourcesLibrary.TryGetBlueprint<BlueprintItem>(kv.Key);
                    if (bp == null) { Once("stash-bp-" + kv.Key, "Co-op: the host's " + StashName(id) + " holds item " + kv.Key + " that this game cannot find"); continue; }
                    c.Add(bp, kv.Value - have);
                    added += kv.Value - have;
                }
                foreach (var kv in here)
                {
                    int want;
                    host.TryGetValue(kv.Key, out want);
                    if (kv.Value <= want) continue;
                    BlueprintItem bp = ResourcesLibrary.TryGetBlueprint<BlueprintItem>(kv.Key);
                    if (bp == null) continue;
                    c.Remove(bp, kv.Value - want);
                    removed += kv.Value - want;
                }
            }
            finally { StashApplying = false; }
            if (added + removed == 0) return;
            StashContentsApplied++;
            StashSay("match-" + id, StashName(id) + " matched to the host: " + added + " item(s) added, " + removed + " removed", false);
        }

        void StashTick(float dt)
        {
            if (Session == null) return;
            if (Session.Mode == SessionMode.Host && InGame && Session.PlayerCount > 1) { StashHostTick(dt); return; }
            _stashDirty.Clear(); _stashTakeHint.Clear();
            if (Session.Mode != SessionMode.Client || !Session.Welcomed || !InGame)
            {
                _stashPuts.Clear(); _stashPending.Clear(); _stashLatest.Clear();
                return;
            }
            float now = Time.realtimeSinceStartup;
            foreach (var kv in _stashPuts.Where(p => now - p.Value.At > StashPutHold).ToList())
            {
                _stashPuts.Remove(kv.Key);
                StashSay("noanswer-" + kv.Value.Id, "the host did not answer about " + kv.Value.Count + " x " + kv.Value.Name + " put into " + StashName(kv.Value.Id) + "; this copy follows the host's figures", true);
            }
            StashApplyLatest();
        }

        bool OnStashMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            switch (topic)
            {
                case "stash.put":
                    if (Session.Mode == SessionMode.Host) StashApplyPut(v, fromPlayer);
                    return true;
                case "stash.from":
                    if (Session.Mode == SessionMode.Host && InGame && (!StashNeedsArea(Value(v, "from")) || Value(v, "area") == AreaId) && Value(v, "item") != "")
                        _stashTakeHint[Value(v, "item")] = new KeyValuePair<string, float>(Value(v, "from"), Time.realtimeSinceStartup + 6f);
                    return true;
                case "stash.answer":
                    if (Session.Mode == SessionMode.Client && InGame) StashOnAnswer(v);
                    return true;
                case "stash.contents":
                    if (Session.Mode == SessionMode.Client && Session.Welcomed && InGame) StashOnContents(v);
                    return true;
            }
            return false;
        }

        /// <summary>State check: the shared stash, report-only (an "info." key).</summary>
        void StashDigestKeys(Dictionary<string, string> d)
        {
            ItemsCollection stash = Game.Instance.Player.SharedStash;
            if (stash == null) return;
            Dictionary<string, int> counts = StashCounts(stash);
            d["info.stash"] = counts.Count + ":" + counts.Values.Sum() + ":" + Fingerprint(counts.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value));
        }

        // ---------------------------------------------------------------- test bot

        /// <summary>Bot actions: stash; stash-put &lt;item name part|any&gt; [count] [opened]. Null: not one of these.</summary>
        string BotStash(string[] w)
        {
            Game game = Game.Instance;
            if (w[0] == "stash")
            {
                var parts = new List<string>();
                Dictionary<string, int> s = StashCounts(game.Player.SharedStash);
                var d = new Dictionary<string, string>();
                StashDigestKeys(d);
                parts.Add("shared stash " + s.Count + " kind(s), " + s.Values.Sum() + " item(s) [" + d["info.stash"] + "]");
                if (_botLoot != null)
                {
                    string id = StashId(_botLoot);
                    Dictionary<string, int> o = StashCounts(_botLoot);
                    parts.Add("opened " + (id ?? "(not followed)") + " " + o.Count + " kind(s), " + o.Values.Sum() + " item(s) [" + Fingerprint(o.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value)) + "]");
                }
                parts.Add("puts sent " + StashPutsSent + ", done " + StashPutsDone + ", refused " + StashPutsRefused + ", waiting " + _stashPuts.Count + "; corrections " + StashContentsApplied);
                return "ok: " + string.Join("; ", parts.ToArray());
            }
            if (w[0] == "stash-put")
            {
                if (w.Length < 2) return "fail: stash-put <item name part|any> [count] [opened]";
                int count = 1;
                bool opened = false;
                for (int i = 2; i < w.Length; i++)
                {
                    if (w[i] == "opened") opened = true;
                    else if (!int.TryParse(w[i], out count) || count <= 0) return "fail: count must be a positive number";
                }
                ItemsCollection target = opened ? _botLoot : game.Player.SharedStash;
                if (target == null) return "fail: nothing was opened (loot-chest or loot-body first)";
                ItemEntity pick = null;
                foreach (ItemEntity item in game.Player.Inventory.Items)
                {
                    if (item == null || item.Blueprint == null || item.HoldingSlot != null || LooksLikeCoins(item)) continue;
                    if (w[1] != "any" && item.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) < 0) continue;
                    pick = item; break;
                }
                if (pick == null) return "fail: no loose item " + (w[1] == "any" ? "" : "named like '" + w[1] + "' ") + "in the party inventory";
                string name = pick.Blueprint.name;
                int n = Math.Min(count, pick.Count);
                string id = StashId(target);
                ItemEntity moved = game.Player.Inventory.Transfer(pick, n, target);
                if (moved == null) return "fail: the game did not move " + name;
                return "ok: put " + n + " x " + name + " into " + (id ?? "an unfollowed collection") + (Session.Mode == SessionMode.Client ? " (sent to the host)" : "");
            }
            return null;
        }
#endif
        #endregion
        #region recover
        // ---------------------------------------------------------------- recover: catch-up package, difference reports, the save kept ready
        //
        // Thread "recover" (the rules are in Session, see IRecoverGame). The package is the host's state of the moment in
        // named values: "units" (a full correction - every unit's position, damage, life state, sides and, unlike the
        // four-a-second corrections, the buffs and sides of every unit, in or out of a fight), "inv" (party inventory,
        // gold, experience), "eq:<unit>" (equipment), "f:<flag>" (story flags), "s:<detail>" (the story repair's detail
        // for the story keys that differed). Map objects are not in it: building it asks the host's map-object watcher
        // for a full list, which goes to every client as "local.objects" (the same as "local.ask").

        /// <summary>Show the small sync light in a corner of the screen while in a session (mod window toggle).</summary>
        public static bool ShowSyncLight = true;

        bool _recoverFull;   // Snapshot(): every unit's buffs and side, not only those in a fight
        bool _recoverWasInGame;
        readonly Queue<string> _recentLog = new Queue<string>();
        const int RecentLogLines = 120;

        /// <summary>From Log(): remember the newest lines for difference reports.</summary>
        void RecoverRemember(string text)
        {
            lock (_recentLog)
            {
                _recentLog.Enqueue(DateTime.Now.ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) + " " + text);
                while (_recentLog.Count > RecentLogLines) _recentLog.Dequeue();
            }
        }

        public List<string> RecentLog(int max)
        {
            lock (_recentLog) return _recentLog.Skip(Math.Max(0, _recentLog.Count - max)).ToList();
        }

        /// <summary>From Tick: on a client back in the game after a load, ask the host for every map object's state again
        /// (the loaded save may be older than what was last applied here, for example the save kept ready).</summary>
        void RecoverTick(Session session)
        {
            bool inGame = InGame;
            bool arrived = inGame && !_recoverWasInGame;
            _recoverWasInGame = inGame;
            if (!arrived || session.Mode != SessionMode.Client || !session.Welcomed) return;
#if !COOP_STUBS
            _hostObjArea = "";   // ClientObjectsTick resets and asks
#endif
        }

        List<UnitSnapshot> RecoverFullSnapshot()
        {
            _recoverFull = true;
            try { return Snapshot(); }
            finally { _recoverFull = false; }
        }

        public Dictionary<string, string> GetCatchUp(ICollection<string> storyKeys)
        {
            if (!InGame || StoryBusy || Session == null) return null;
            var p = new Dictionary<string, string>();
            string area = AreaId;
            p["area"] = area;
            p["units"] = Convert.ToBase64String(Protocol.Encode(new Message { Type = MsgType.Snapshot, Area = area, Units = RecoverFullSnapshot() }));
            InventoryState inv = GetInventory();
            if (inv != null) p["inv"] = Convert.ToBase64String(Protocol.Encode(new Message { Type = MsgType.Inventory, Inventory = inv }));
            foreach (PartySlot slot in GetParty())
            {
                List<string> worn = GetEquipment(slot.UnitId);
                if (worn != null) p["eq:" + slot.UnitId] = string.Join("|", worn.ToArray());
            }
            foreach (var kv in GetFlags()) p["f:" + kv.Key] = kv.Value;
            p["flags"] = "1";
            var keys = (storyKeys ?? new List<string>()).Where(k => PatchableStoryKeys.Contains(k)).ToList();
            if (keys.Count > 0)
            {
                p["storykeys"] = string.Join(",", keys.ToArray());
                foreach (var kv in GetStoryDetail(keys)) p["s:" + kv.Key] = kv.Value;
            }
#if !COOP_STUBS
            _objFullAsked = true; _identAsked = true;   // map objects and identified items: a full list to everyone, as for local.ask
#endif
            return p;
        }

        public bool ApplyCatchUp(Dictionary<string, string> p, out string summary)
        {
            summary = "";
            if (!InGame || StoryBusy) { summary = "this copy is loading or in a conversation"; return false; }
            if (Value(p, "area") != AreaId) { summary = "the host is in '" + Value(p, "area") + "', this copy in '" + AreaId + "'"; return false; }
            var done = new List<string>();
            string text;
            if (p.TryGetValue("units", out text))
            {
                try
                {
                    Message m = Protocol.Decode(Convert.FromBase64String(text));
                    if (m.Area == AreaId && m.Units != null)
                    {
                        int pos = _snapPos, hp = _snapHp, dead = _snapDeaths, up = _snapRevives, add = _buffAdds, rem = _buffRemoves, sides = _sideChanges;
                        // Twice: a change the usual corrections only make when two in a row agree (deaths, buffs,
                        // sides, leaving a fight) is made now, from this one fresh picture.
                        ApplySnapshot(m.Units);
                        ApplySnapshot(m.Units);
                        done.Add(m.Units.Count + " units (moved " + (_snapPos - pos) + ", hit points " + (_snapHp - hp) + ", killed " + (_snapDeaths - dead) + ", revived " + (_snapRevives - up)
                            + ", buffs +" + (_buffAdds - add) + "/-" + (_buffRemoves - rem) + ", sides " + (_sideChanges - sides) + ")");
                    }
                }
                catch (Exception ex) { Log("Co-op: catch-up: the units could not be applied: " + ex.Message); }
            }
            if (p.TryGetValue("inv", out text))
            {
                try
                {
                    Message m = Protocol.Decode(Convert.FromBase64String(text));
                    if (m.Inventory != null)
                    {
                        var keep = Value(p, "keep").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                        ApplyInventory(m.Inventory, keep, Value(p, "keepgold") == "1");
                        done.Add("inventory and gold");
                    }
                }
                catch (Exception ex) { Log("Co-op: catch-up: the inventory could not be applied: " + ex.Message); }
            }
            int equipped = 0;
            foreach (var kv in p.Where(x => x.Key.StartsWith("eq:", StringComparison.Ordinal)).ToList())
            {
                string unit = kv.Key.Substring(3);
                if (Session != null && Session.OwnerOf(unit) == Session.LocalId) continue;   // this player's own: they are the truth
                try { ApplyEquipment(unit, kv.Value.Split('|').ToList()); equipped++; }
                catch (Exception ex) { Log("Co-op: catch-up: equipment of " + unit + " could not be applied: " + ex.Message); }
            }
            if (equipped > 0) done.Add("equipment of " + equipped);
            if (p.ContainsKey("flags"))
            {
                try
                {
                    var flags = p.Where(x => x.Key.StartsWith("f:", StringComparison.Ordinal)).ToDictionary(x => x.Key.Substring(2), x => x.Value);
                    done.Add("story flags (" + ApplyFlags(flags) + " changed)");
                }
                catch (Exception ex) { Log("Co-op: catch-up: story flags could not be applied: " + ex.Message); }
            }
            string story;
            if (p.TryGetValue("storykeys", out story) && story != "")
            {
                try
                {
                    var keys = story.Split(',').ToList();
                    var detail = p.Where(x => x.Key.StartsWith("s:", StringComparison.Ordinal)).ToDictionary(x => x.Key.Substring(2), x => x.Value);
                    ICollection<string> refused = ApplyStoryDetail(keys, detail) ?? new List<string>();
                    done.Add("story " + string.Join(", ", keys.Where(k => !refused.Contains(k)).ToArray()) + (refused.Count > 0 ? " (refused: " + string.Join(", ", refused.ToArray()) + ")" : ""));
                }
                catch (Exception ex) { Log("Co-op: catch-up: the story could not be corrected: " + ex.Message); }
            }
            summary = done.Count == 0 ? "nothing could be applied" : string.Join("; ", done.ToArray());
            return done.Count > 0;
        }

        public bool BusyForAutoCatchUp { get { return !InGame || Game.Instance.Player.IsInCombat; } }

        public bool QuietForReadySave
        {
            get { return QuietMoment && !StoryBusy && !_saving && !Game.Instance.SaveManager.CommitInProgress && !Game.Instance.Player.IsInCombat; }
        }

        public string LastCoopSavePath
        {
            get
            {
                try { return _syncSave == null || string.IsNullOrEmpty(_syncSave.FolderName) ? null : Path.GetFullPath(_syncSave.FolderName); }
                catch (Exception) { return null; }
            }
        }

        static string RecoverLogsFolder { get { return LeaveModFolder != null ? Path.Combine(LeaveModFolder, "logs") : LogFolder; } }

        public string WriteDiffReport(string fileName, string text)
        {
            string folder = RecoverLogsFolder;
            if (folder == null || string.IsNullOrEmpty(fileName)) return null;
            string safe = new string(fileName.Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '.').ToArray());
            if (!safe.StartsWith("diff-") || !safe.EndsWith(".txt")) return null;
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, safe);
            for (int n = 2; File.Exists(path); n++) path = Path.Combine(folder, safe.Substring(0, safe.Length - 4) + "-" + n + ".txt");
            File.WriteAllText(path, text);
            return path;
        }

        /// <summary>From SaveLogs: the difference reports of the last three days go into the bundle too.</summary>
        static void RecoverAddDiffReports(string logs, Action<string, string> add)
        {
            try
            {
                foreach (FileInfo f in new DirectoryInfo(logs).GetFiles("diff-*.txt").Where(f => f.LastWriteTime > DateTime.Now.AddDays(-3)).OrderByDescending(f => f.LastWriteTimeUtc).Take(30))
                    add("diffs", f.FullName);
            }
            catch (Exception) { }
        }

        /// <summary>Bot actions: recover-catchup, recover-ask-save, recover-light, recover-report, recover-ready-save, recover-stats. Null: not one of these.</summary>
        string BotRecover(string[] w, Session session)
        {
            switch (w[0])
            {
                case "recover-catchup":
                    if (session.Mode != SessionMode.Client) return "fail: only a client catches up";
                    return session.CatchUpNow() ? "ok: asked the host for its full state" : "fail: a catch-up cannot start now (" + session.CatchUpState + ")";
                case "recover-button":   // what the window's "Out of step?" button does
                    if (session.Mode != SessionMode.Client) return "fail: only a client has the button";
                    session.RequestResync();
                    return "ok: pressed 'Out of step?' (" + session.CatchUpState + ")";
                case "recover-ask-save":
                    if (session.Mode != SessionMode.Client) return "fail: only a client asks for a save";
                    session.SendResync();
                    return "ok: asked the host for its save directly";
                case "recover-light":
                {
                    Session.SyncLightInfo light = session.SyncLight;
                    return "ok: " + (light.Level == 1 ? "green" : light.Level == 2 ? "yellow" : light.Level == 3 ? "red" : "off") + " - " + light.Text;
                }
                case "recover-report":
                {
                    string path = session.WriteDiffReportNow("asked by the test bot");
                    return path == "" ? "fail: no report written (not in a session, or the limit was reached)" : "ok: " + path;
                }
                case "recover-ready-save":
                    return session.MakeReadySaveNow() ? "ok: the host makes a save to keep ready at the next quiet moment" : "fail: only a host keeps a save ready";
                case "recover-stats":
                    return "ok: catch-ups asked=" + session.CatchUpsAsked + " applied=" + session.CatchUpsApplied + " fixed=" + session.CatchUpsFixed + " fell back to a save=" + session.CatchUpFallbacks
                        + "; ready saves made=" + session.ReadySavesMade + " sent=" + session.ReadySavesSent + "; reports=" + session.DiffReportsWritten + "; state=" + session.CatchUpState + "; last: " + session.LastCatchUp;
            }
            return null;
        }
        #endregion

        #region feedback
        // ================================================================ feedback: refusals the asking player sees; smooth corrections
        //
        // 1. A click that no longer makes sense on the host (the target died there, nothing is left to use, the
        //    conversation moved on, the trade cannot be made) is answered to the player who asked: Session.Refuse sends
        //    "feedback.refused" with a plain reason to that player only (rate-limited there). The client shows it in the
        //    mod window (Session.LastRefusal), on screen and in the combat log (the game's own warning line:
        //    EventBus IWarningNotificationUIHandler.HandleWarning(text, addToLog: true), the call the game makes for
        //    "cannot move there" at area exits), and stops its own copy of the refused order. The host's behaviour is
        //    unchanged: it runs or drops each order exactly as before; the refusal is only an extra message.
        // 2. Small position corrections on a client glide instead of jumping: a unit that is off by more than its
        //    tolerance but less than SmoothFactor times it is moved toward the host's position over 0.25-0.5 s, the
        //    way the game itself moves units (UnitMoveController: the movement agent's Move while it walks along a
        //    path, then Position = the view's position; UnitForceMoveController: Position stepped along the navmesh
        //    with ObstacleAnalyzer.TraceAlongNavmesh while it stands). The host measures each moving unit's velocity
        //    between two snapshots and sends it (optional trailing block, Protocol.WriteVelocities); the glide aims
        //    at where the unit is by now. Larger differences still teleport; this player's own characters are never
        //    glided (PositionToleranceFor and the teleport keep handling them as before).

        // ---------------------------------------------------------------- 1. refusals

        /// <summary>Host, from Execute: tell the owner of the ordered unit why their order came to nothing.</summary>
        void FeedbackRefuse(CommandMsg msg, string reason, bool cancel)
        {
            if (Session == null || Session.Mode != SessionMode.Host || msg == null) return;
            int player = Session.OwnerOf(msg.UnitId);
            if (player == Session.HostId) return;   // an order for one of the host's characters (relayed by a client): nobody to tell
            var detail = new Dictionary<string, string> { { "unit", msg.UnitId ?? "" }, { "kind", msg.Kind.ToString() }, { "target", msg.TargetUnitId ?? "" } };
            if (cancel) detail["cancel"] = "1";
            Session.Refuse(player, reason, detail);
        }

        static string FeedbackWhyNotRebuilt(CommandMsg msg, UnitEntityData target)
        {
            if (!string.IsNullOrEmpty(msg.TargetUnitId) && target == null) return "the target is not there on the host (gone, or not the same creature there)";
            if (msg.Kind == CommandKind.ActivateAbility) return "that ability cannot be switched on the host (not known there)";
            return "the host could not repeat that order (" + msg.Kind + ")";
        }

        /// <summary>Host, from Execute just before the order runs: orders the game will let come to nothing.</summary>
        void FeedbackCheckOrder(CommandMsg msg, UnitEntityData unit, UnitEntityData target, UnitCommand cmd)
        {
            if (Session == null || Session.Mode != SessionMode.Host) return;
            if (unit.Descriptor.State.IsDead) { FeedbackRefuse(msg, unit.CharacterName + " is down on the host and cannot act", true); return; }
            if (msg.Kind == CommandKind.Attack && target != null && target.Descriptor.State.IsDead)
            {
                FeedbackRefuse(msg, "the target is already dead" + (string.IsNullOrEmpty(target.CharacterName) ? "" : " (" + target.CharacterName + ")") + " on the host", true);
                return;
            }
#if !COOP_STUBS
            // A container that someone has opened on the host and that is empty there now. Only after it has been
            // viewed: a container that was never opened may fill itself from its loot tables when it is.
            var use = cmd as UnitInteractWithObject;
            var loot = use != null ? use.Interaction as Kingmaker.View.MapObjects.LootComponent : null;
            if (loot != null && loot.Loot != null && loot.LootViewed && !loot.Loot.Items.Any(i => i != null))
                FeedbackRefuse(msg, "already taken: that container is empty on the host", true);
#endif
        }

        /// <summary>Host, from ApplyTrade.</summary>
        void FeedbackTrade(int fromPlayer, string reason)
        {
            if (Session != null) Session.Refuse(fromPlayer, reason, new Dictionary<string, string> { { "kind", "trade" } });
        }

        /// <summary>Host, from the exit and world-map requests: a "fail: ..." answer also goes to the asker as a refusal.</summary>
        void FeedbackAnswerFailed(int fromPlayer, string what, string result)
        {
            if (Session == null || result == null || !result.StartsWith("fail")) return;
            string why = result.StartsWith("fail: ") ? result.Substring(6) : result;
            Session.Refuse(fromPlayer, what + " not taken: " + why, new Dictionary<string, string> { { "kind", what } });
        }

        bool FeedbackMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != Session.RefusedTopic) return false;
            if (Session.Mode == SessionMode.Client && InGame) FeedbackOnRefused(v);
            return true;
        }

        readonly Dictionary<string, float> _feedbackSaidAt = new Dictionary<string, float>();
        float _feedbackShownAt = -100f;
        string _feedbackShownText = "";
        int _feedbackShown, _feedbackCancelled;

        /// <summary>One log line per key at most every ten seconds.</summary>
        void FeedbackSay(string key, string text)
        {
            float now = Time.realtimeSinceStartup, at;
            if (_feedbackSaidAt.TryGetValue(key, out at) && now - at < 10f) return;
            _feedbackSaidAt[key] = now;
            Log(text);
        }

        /// <summary>Client: the host refused something this player asked for.</summary>
        void FeedbackOnRefused(Dictionary<string, string> v)
        {
            string reason = Value(v, "reason");
            if (reason == "") return;
            FeedbackShow("Co-op: not done on the host - " + reason);
            if (Value(v, "cancel") == "1") FeedbackCancel(Value(v, "unit"), Value(v, "kind"), Value(v, "target"));
        }

        /// <summary>
        /// Client: a short line on screen and in the combat log, the game's own way. At most one every 1.5 s, and the same
        /// text not again within 5 s (the mod window keeps the newest either way).
        /// </summary>
        void FeedbackShow(string text)
        {
            float now = Time.realtimeSinceStartup;
            if (now - _feedbackShownAt < 1.5f || (text == _feedbackShownText && now - _feedbackShownAt < 5f)) return;
            _feedbackShownAt = now; _feedbackShownText = text;
#if !COOP_STUBS
            try
            {
                Kingmaker.PubSubSystem.EventBus.RaiseEvent<Kingmaker.PubSubSystem.IWarningNotificationUIHandler>(h => h.HandleWarning(text, true));
                if (_feedbackShown++ == 0) Log("Co-op: refusals from the host are shown on screen and in the combat log (first: " + text + ")");
            }
            catch (Exception ex) { FeedbackSay("show", "Co-op: could not show a refusal on screen (" + ex.Message + "); it is in the mod window"); }
#endif
        }

        /// <summary>Client: stop this copy's own order that the host refused (e.g. walking up to a target that is dead there).</summary>
        void FeedbackCancel(string unitId, string kind, string targetId)
        {
#if !COOP_STUBS
            if (unitId == "" || Session.OwnerOf(unitId) != Session.LocalId) return;   // only this player's own characters ran it here
            UnitEntityData unit = FindUnit(unitId);
            if (unit == null || unit.Commands == null) return;
            UnitEntityData target = targetId == "" ? null : FindUnit(targetId);
            Func<UnitCommand, bool> refused = null;
            if (kind == CommandKind.Attack.ToString()) refused = c => c is UnitAttack && (target == null || c.TargetUnit == target);
            else if (kind == CommandKind.Ability.ToString()) refused = c => c is UnitUseAbility && (target == null || c.TargetUnit == target);
            else if (kind == CommandKind.Interact.ToString()) refused = c => c is UnitInteractWithObject;
            else if (kind == CommandKind.LootUnit.ToString()) refused = c => c is UnitLootUnit && (target == null || c.TargetUnit == target);
            else if (kind == CommandKind.InteractUnit.ToString()) refused = c => c is UnitInteractWithUnit;
            else if (kind == CommandKind.ActivateAbility.ToString()) refused = null;   // a toggle: the host's buffs settle it
            if (refused == null) return;
            bool had = false;
            Func<UnitCommand, bool> matchAndNote = c => { bool hit = c != null && !c.IsFinished && refused(c); had |= hit; return hit; };
            try { unit.Commands.InterruptAll(matchAndNote); }
            catch (Exception ex) { FeedbackSay("cancel", "Co-op: could not stop " + unit.CharacterName + "'s refused order here: " + ex.Message); return; }
            if (had) { _feedbackCancelled++; FeedbackSay("cancel-" + unitId, "Co-op: stopped " + unit.CharacterName + "'s " + kind + " here too (the host refused it)"); }
#endif
        }

        // ---------------------------------------------------------------- 2. smooth corrections

        /// <summary>Glide when off by more than the tolerance and less than this many times it; teleport beyond.</summary>
        const float SmoothFactor = 2f;
        const float SmoothMinSeconds = 0.25f, SmoothMaxSeconds = 0.5f, SmoothMetresPerSecond = 12f;
        /// <summary>The host-reported velocity is followed for at most this long after a snapshot arrived.</summary>
        const float ExtrapolateMaxSeconds = 0.5f;
        /// <summary>
        /// A unit the host reports as moving is glided once it is this far off, even inside the tolerance: units that
        /// only move by corrections here (enemies, whose orders only run on the host) then follow the host's track
        /// instead of standing still until they are a whole tolerance behind and jumping.
        /// </summary>
        const float FollowMinMetres = 0.75f;
        /// <summary>Host: velocities above this (m/s) are a teleport or a load, not walking.</summary>
        const float VelocityMax = 20f, VelocityMin = 0.3f;

        class Glide { public UnitEntityData Unit; public Vector3 HostPos; public float VX, VZ; public float ArrivedAt, EndsAt; }
        readonly Dictionary<string, Glide> _glides = new Dictionary<string, Glide>();
        int _glidesStarted, _glidesFinished, _glidesDropped, _glidesTeleported;
        int _glidesStartedSaid, _glidesSaidAtCount;

        /// <summary>
        /// How old the snapshot being applied is, in seconds, when the sender says when it was taken. 0 until then:
        /// the helper "time" adds a timestamp to snapshots; the merger can return its age here, and the glide then
        /// aims at hostPos + velocity * age.
        /// </summary>
        float FeedbackSnapshotAge() { return 0f; }

        // Host: the last snapshot's positions, to measure velocity by.
        Dictionary<string, Vector3> _velPrevPos = new Dictionary<string, Vector3>();
        float _velPrevAt = -1f;

        /// <summary>Host, at the end of Snapshot: each unit's velocity from its position in the previous snapshot.</summary>
        void FeedbackAddVelocities(List<UnitSnapshot> units)
        {
            float now = Time.realtimeSinceStartup, dt = now - _velPrevAt;
            var current = new Dictionary<string, Vector3>();
            bool usable = _velPrevAt >= 0 && dt >= 0.1f && dt <= 1.5f;
            foreach (UnitSnapshot s in units)
            {
                var p = new Vector3(s.X, s.Y, s.Z);
                current[s.UnitId] = p;
                Vector3 before;
                if (!usable || s.Dead || !_velPrevPos.TryGetValue(s.UnitId, out before)) continue;
                float vx = (p.x - before.x) / dt, vz = (p.z - before.z) / dt;
                float speed = (float)Math.Sqrt(vx * vx + vz * vz);
                if (speed < VelocityMin || speed > VelocityMax) continue;
                s.HasVelocity = true; s.VX = vx; s.VZ = vz;
            }
            _velPrevPos = current; _velPrevAt = now;
        }

        /// <summary>
        /// Client, from ApplySnapshot for each living unit. True when the glide takes care of the difference (the caller
        /// then does not teleport); false leaves the old behaviour (teleport when beyond the tolerance).
        /// </summary>
        bool FeedbackSmooth(UnitEntityData unit, UnitSnapshot s, Vector3 hostPos, float tolerance)
        {
#if !COOP_STUBS
            try
            {
                if (Session == null || Session.Mode != SessionMode.Client || Paused || unit.View == null || Session.OwnerOf(s.UnitId) == Session.LocalId)
                {
                    if (_glides.Remove(s.UnitId)) _glidesDropped++;
                    return false;
                }
                float age = Math.Min(FeedbackSnapshotAge(), ExtrapolateMaxSeconds);
                Vector3 aim = hostPos;
                if (s.HasVelocity) aim += new Vector3(s.VX, 0f, s.VZ) * age;
                Vector3 off = aim - unit.Position; off.y = 0f;
                float distance = off.magnitude;
                Glide glide;
                bool gliding = _glides.TryGetValue(s.UnitId, out glide);
                if (distance >= tolerance * SmoothFactor)
                {
                    if (gliding) { _glides.Remove(s.UnitId); _glidesDropped++; }
                    _glidesTeleported++;
                    return false;   // far off: the teleport as before
                }
                float now = Time.realtimeSinceStartup;
                if (distance > tolerance || (s.HasVelocity && distance > FollowMinMetres) || (gliding && now < glide.EndsAt))
                {
                    if (!gliding) { glide = new Glide { Unit = unit }; _glides[s.UnitId] = glide; }
                    // A new correction moves the aim; a glide already under way keeps its end (no endless chasing).
                    if (!gliding || now >= glide.EndsAt)
                    {
                        glide.EndsAt = now + Math.Max(SmoothMinSeconds, Math.Min(SmoothMaxSeconds, distance / SmoothMetresPerSecond));
                        _glidesStarted++;
                        if (_glidesStartedSaid++ == 0) Log("Co-op: small position corrections now glide instead of jumping (first: " + unit.CharacterName + ", " + distance.ToString("0.0") + " m)");
                    }
                    glide.Unit = unit;
                    glide.HostPos = hostPos; glide.VX = s.HasVelocity ? s.VX : 0f; glide.VZ = s.HasVelocity ? s.VZ : 0f;
                    glide.ArrivedAt = now - age;
                    return true;
                }
            }
            catch (Exception ex) { FeedbackSay("smooth", "Co-op: position smoothing skipped (" + ex.Message + "); corrections jump as before"); _glides.Remove(s.UnitId); }
#endif
            return false;
        }

        /// <summary>Client, every frame: move each gliding unit a share of its remaining difference.</summary>
        void FeedbackTick(float dt, Session session)
        {
            if (_glides.Count == 0) return;
#if !COOP_STUBS
            if (session.Mode != SessionMode.Client || !InGame || Paused || dt <= 0f)
            {
                _glidesDropped += _glides.Count; _glides.Clear();
                return;
            }
            float now = Time.realtimeSinceStartup;
            foreach (string id in _glides.Keys.ToList())
            {
                Glide g = _glides[id];
                UnitEntityData unit = g.Unit;
                if (unit == null || !unit.IsInGame || unit.View == null || unit.Descriptor.State.IsDead || Session.OwnerOf(id) == Session.LocalId)
                { _glides.Remove(id); _glidesDropped++; continue; }
                float left = g.EndsAt - now;
                if (left <= 0f) { _glides.Remove(id); _glidesFinished++; continue; }
                float since = Math.Min(Math.Max(0f, now - g.ArrivedAt), ExtrapolateMaxSeconds);
                Vector3 aim = g.HostPos + new Vector3(g.VX, 0f, g.VZ) * since;
                Vector3 off = aim - unit.Position; off.y = 0f;
                Vector3 step = off * Math.Min(1f, dt / left);
                if (step.sqrMagnitude < 1e-6f) continue;
                if (step.magnitude > 1f) step = step.normalized * 0.9f;   // the game treats a jump of 1 m or more as a teleport

                var agent = unit.View.MovementAgent;
                if (agent != null && agent.IsReallyMoving && unit.Descriptor.State.CanMove)
                {
                    // Walking (a relayed order): the agent's own transform is the truth while it moves, and
                    // UnitMoveController copies it into Position after each step. Shift it the same way its step does.
                    if (agent.MoveChecked(step)) unit.Position = unit.View.transform.position;
                }
                else
                {
                    // Standing: UnitMoveController places the view at Position; step it along the navmesh like a push.
                    Vector3 from = unit.Position;
                    unit.Position = Kingmaker.View.ObstacleAnalyzer.TraceAlongNavmesh(from, from + step);
                }
                unit.CombatState.PreventAttacksOfOpporunityNextFrame = true;   // as the game's own teleports do
            }
            if (_glidesStarted - _glidesSaidAtCount >= 50)
            {
                _glidesSaidAtCount = _glidesStarted;
                FeedbackSay("glide-stats", "Co-op: position glides so far: " + _glidesStarted + " started, " + _glidesFinished + " finished, " + _glidesDropped + " dropped; " + _glidesTeleported + " differences too large (teleported)");
            }
#endif
        }

        // ---------------------------------------------------------------- bot actions

        int _botGlidesAt, _botTeleportsAt;

        /// <summary>
        /// attack-dead [who]         this player's character attacks the nearest dead creature (on a client: the host refuses)
        /// refused [words...]        ok if the host's newest refusal (within 20 s) contains the words
        /// nudge who metres          host: shift a unit sideways by that many metres (its copies then glide or jump)
        /// glides [smoothed|teleported]  client: glides and teleports since the last call; with a word, fail if none of that kind
        /// </summary>
        string BotFeedback(string[] w, Session session)
        {
#if !COOP_STUBS
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            Game game = Game.Instance;
            if (w[0] == "attack-dead")
            {
                UnitEntityData me = w.Length > 1 ? BotUnit(w[1])
                    : game.Player.ControllableCharacters.FirstOrDefault(u => session.Mode == SessionMode.Offline || session.OwnerOf(HostId(u)) == session.LocalId);
                if (me == null) return "fail: no character of this player" + (w.Length > 1 ? " named '" + w[1] + "'" : "");
                var party = new HashSet<UnitEntityData>(game.Player.ControllableCharacters);
                UnitEntityData dead = game.State.Units.Where(u => u.IsInGame && u.Descriptor.State.IsDead && !party.Contains(u))
                    .OrderBy(u => (u.Position - me.Position).magnitude).FirstOrDefault();
                if (dead == null) return "fail: nobody dead here (kill-enemy first)";
                me.Commands.Run(new UnitAttack(dead));
                return "ok: " + me.CharacterName + " ordered to attack " + dead.CharacterName + " (dead, " + (dead.Position - me.Position).magnitude.ToString("0", invariant) + " m)" + (session.Mode == SessionMode.Client ? "; the host should refuse" : "");
            }
            if (w[0] == "refused")
            {
                string want = string.Join(" ", w.Skip(1).ToArray());
                if (!session.RefusalRecent) return "fail: no refusal from the host in the last " + Session.RefusalShowSeconds + " s (received so far: " + session.RefusalsReceived + ")";
                if (want != "" && session.LastRefusal.IndexOf(want, StringComparison.OrdinalIgnoreCase) < 0) return "fail: the newest refusal is '" + session.LastRefusal + "'";
                return "ok: the host refused: " + session.LastRefusal + " (shown on screen " + _feedbackShown + " time(s), orders stopped here " + _feedbackCancelled + ")";
            }
            if (w[0] == "nudge" && w.Length > 2)
            {
                if (session.Mode == SessionMode.Client) return "fail: nudge on the host (its position is the truth)";
                UnitEntityData unit = BotUnit(w[1]) ?? game.State.Units.FirstOrDefault(u => u.IsInGame && !u.Descriptor.State.IsDead
                    && (u.CharacterName.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0 || u.Blueprint.name.IndexOf(w[1], StringComparison.OrdinalIgnoreCase) >= 0));
                if (unit == null) return "fail: no unit named like '" + w[1] + "'";
                float metres;
                if (!float.TryParse(w[2], System.Globalization.NumberStyles.Float, invariant, out metres) || metres <= 0 || metres > 30) return "fail: metres must be between 0 and 30";
                Vector3 from = unit.Position;
                Vector3 spot = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(from + new Vector3(metres, 0f, 0f), 1.5f);
                if ((spot - from).magnitude < metres * 0.5f) spot = Kingmaker.View.ObstacleAnalyzer.GetDeepNavmeshPoint(from - new Vector3(metres, 0f, 0f), 1.5f);
                unit.CombatState.PreventAttacksOfOpporunityNextFrame = true;
                unit.Position = spot;
                return "ok: moved " + unit.CharacterName + " " + (spot - from).magnitude.ToString("0.0", invariant) + " m" + (session.Mode == SessionMode.Host && session.OwnerOf(unit.UniqueId) != Session.HostId ? " (belongs to " + session.PlayerName(session.OwnerOf(unit.UniqueId)) + ": its owner keeps its own position)" : "");
            }
            if (w[0] == "glides")
            {
                int glides = _glidesStarted - _botGlidesAt, jumps = _glidesTeleported - _botTeleportsAt;
                _botGlidesAt = _glidesStarted; _botTeleportsAt = _glidesTeleported;
                string text = glides + " glide(s) and " + jumps + " teleport(s) since the last ask (gliding now: " + _glides.Count + ")";
                if (w.Length > 1 && w[1] == "smoothed" && glides == 0) return "fail: no glide; " + text;
                if (w.Length > 1 && w[1] == "teleported" && jumps == 0) return "fail: no teleport; " + text;
                return "ok: " + text;
            }
#endif
            return null;
        }
        #endregion

        #region turns
#if !COOP_STUBS
        // Turn-based combat (Kingmaker 2.1 "Enhanced Edition", namespace TurnBased.Controllers).
        // In this mode each copy of the game rolls its own initiative (RuleInitiativeRoll rolls Dice.D20 in
        // UnitCombatPrepareController.Tick), chooses its own next unit (CombatController.ChooseNextUnit), and ends an AI
        // unit's turn on its own once the AI has been idle for a moment (TurnController.ContinueActing). On a client the
        // AI's orders are cancelled, so its enemy turns end at once and it runs ahead of the host.
        // What this region does:
        //  - both: compare the turn-based setting at join and warn both players when it differs;
        //  - host: tells clients every turn start (a sequence number, the unit, the round) and its initiative order;
        //  - client: copies the host's initiative, starts only the turn the host has started, does not end a turn that
        //    is not its own while the host is still in it, and ends its current turn when the host has moved on;
        //  - client: tells the host when its own character's turn has ended; the host ends that turn too;
        //  - both: the end-turn key and the delay button only act for the player who owns the character in turn.
        // A client follows the host only while it hears from it (at least once a second); otherwise it runs its own turns as before.

        /// <summary>Client: follow the host's turns in turn-based combat. Off: the old behaviour (each copy runs its own).</summary>
        public static bool FollowHostTurns = true;
        const string TurnsSettingTopic = "turns.setting", TurnsTurnTopic = "turns.turn", TurnsInitTopic = "turns.init", TurnsEndTopic = "turns.end";
        const float TurnsBeatSeconds = 1f, TurnsHostSilentSeconds = 5f, TurnsInitSeconds = 0.5f;
        const System.Reflection.BindingFlags TurnsFlags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

        // reflection on the game's turn controller (names checked against Assembly-CSharp 2.1.7b)
        static readonly System.Reflection.FieldInfo TbNextUnit = typeof(TurnBased.Controllers.CombatController).GetField("m_NextUnit", TurnsFlags);
        static readonly System.Reflection.FieldInfo TbNextChosen = typeof(TurnBased.Controllers.CombatController).GetField("m_NextUnitChosenThisTick", TurnsFlags);
        static readonly System.Reflection.FieldInfo TbUnits = typeof(TurnBased.Controllers.CombatController).GetField("m_Units", TurnsFlags);
        static readonly System.Reflection.FieldInfo TbKnownInitiative = typeof(TurnBased.Controllers.CombatController).GetField("m_KnownInitiative", TurnsFlags);
        static readonly System.Reflection.MethodInfo TbSortUnits = typeof(TurnBased.Controllers.CombatController).GetMethod("SortUnits", TurnsFlags, null, new[] { typeof(string) }, null);
        static readonly System.Reflection.MethodInfo TbStartRound = typeof(TurnBased.Controllers.CombatController).GetMethod("StartRound", TurnsFlags, null, Type.EmptyTypes, null);
        static readonly System.Reflection.PropertyInfo TbRoundNumber = typeof(TurnBased.Controllers.CombatController).GetProperty("RoundNumber", TurnsFlags);
        static readonly Type TbInfoType = typeof(TurnBased.Controllers.CombatController).GetNestedType("TBUnitInfo", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
        static readonly System.Reflection.FieldInfo TbInfoUnit = TbInfoType != null ? TbInfoType.GetField("Unit", TurnsFlags) : null;
        static readonly System.Reflection.FieldInfo TbInfoOverride = TbInfoType != null ? TbInfoType.GetField("InitiativeOverride", TurnsFlags) : null;
        static readonly System.Reflection.FieldInfo TbInfoSequence = TbInfoType != null ? TbInfoType.GetField("InitiativeSequence", TurnsFlags) : null;

        readonly Dictionary<string, float> _turnsNoteAt = new Dictionary<string, float>();
        /// <summary>A "Co-op: ..." log line at most once per <paramref name="seconds"/> for each key.</summary>
        void TurnsNote(string key, string text, float seconds = 10f)
        {
            float now = Time.realtimeSinceStartup, at;
            if (_turnsNoteAt.TryGetValue(key, out at) && now - at < seconds) return;
            _turnsNoteAt[key] = now;
            Log(text);
        }

        static string TurnsYesNo(bool on) { return on ? "on" : "off"; }

        /// <summary>The game's own "turn-based mode" option (Options, Game), or null when it cannot be read.</summary>
        static bool? TurnBasedSetting()
        {
            try { return Kingmaker.UI.SettingsUI.SettingsRoot.Instance.EnableTurnBasedMode.CurrentValue; }
            catch (Exception) { return null; }
        }

        static bool InTurnBasedCombat()
        {
            try { return TurnBased.Controllers.CombatController.IsInTurnBasedCombat(); } catch (Exception) { return false; }
        }

        static TurnBased.Controllers.CombatController TbController { get { return Game.Instance != null ? Game.Instance.TurnBasedCombatController : null; } }

        // ---- setting guard
        bool? _tbMySettingSent;
        bool _tbWasWelcomed;
        bool? _tbHostSetting;                                                        // client: the host's, as last heard
        readonly Dictionary<int, bool> _tbClientSettings = new Dictionary<int, bool>();   // host: each client's

        void TurnsSendSetting(bool on)
        {
            _tbMySettingSent = on;
            Session.SendGame(TurnsSettingTopic, new Dictionary<string, string> { { "on", on ? "1" : "0" } });
        }

        /// <summary>Puts the mismatch warning in the session's warnings (shown in the mod window) and the log, or takes it out.</summary>
        void TurnsWarn(string who, bool? hostOn, bool? theirOn)
        {
            const string prefix = "Turn-based combat: ";
            string tag = prefix + "the host has it ";
            string text = tag + TurnsYesNo(hostOn == true) + ", " + who + " has it " + TurnsYesNo(theirOn == true) +
                ". Both players must use the same setting (Options > Game > Turn-based mode), or the fight will not stay in step.";
            List<string> warnings = Session.Warnings;
            if (warnings == null) return;
            warnings.RemoveAll(x => x != null && x.StartsWith(tag) && x.Contains(", " + who + " has it "));
            if (hostOn == null || theirOn == null || hostOn == theirOn)
            {
                if (hostOn != null && theirOn != null) TurnsNote("setting-same-" + who, "Co-op: turn-based combat setting is the same for the host and " + who + " (" + TurnsYesNo(hostOn == true) + ")", 30f);
                return;
            }
            if (warnings.Count < 20) warnings.Add(text);
            TurnsNote("setting-differs-" + who, "Co-op: WARNING " + text, 30f);
        }

        void TurnsSettingTick()
        {
            bool? mine = TurnBasedSetting();
            if (mine == null) { TurnsNote("setting-unreadable", "Co-op: could not read this game's turn-based setting; it will not be compared", 300f); return; }
            if (Session.Mode == SessionMode.Client)
            {
                bool welcomed = Session.Welcomed;
                if (welcomed && (!_tbWasWelcomed || _tbMySettingSent != mine)) { TurnsSendSetting(mine.Value); if (_tbHostSetting != null) TurnsWarn("this player", _tbHostSetting, mine); }
                _tbWasWelcomed = welcomed;
                if (!welcomed) { _tbMySettingSent = null; _tbHostSetting = null; }
            }
            else if (Session.Mode == SessionMode.Host)
            {
                _tbWasWelcomed = false;
                if (_tbMySettingSent != mine)
                {
                    bool first = _tbMySettingSent == null;
                    TurnsSendSetting(mine.Value);
                    if (!first) foreach (var kv in _tbClientSettings) TurnsWarn(Session.PlayerName(kv.Key), mine, kv.Value);
                }
            }
            else { _tbMySettingSent = null; _tbWasWelcomed = false; _tbHostSetting = null; _tbClientSettings.Clear(); }
        }

        // ---- host: what clients follow
        int _tbSeq;
        TurnBased.Controllers.TurnController _tbHostTurn;
        float _tbBeatAt, _tbInitAt;
        string _tbInitSent;
        bool _tbHostWasOn;

        void TurnsHostTick()
        {
            float now = Time.realtimeSinceStartup;
            bool on = InGame && InTurnBasedCombat() && TbController != null;
            TurnBased.Controllers.TurnController turn = on ? TbController.CurrentTurn : null;
            bool fresh = turn != null && !ReferenceEquals(turn, _tbHostTurn);
            if (fresh) { _tbHostTurn = turn; _tbSeq++; }
            if (!on && !_tbHostWasOn) return;   // nothing to say outside turn-based combat (one "off" is sent when it ends)
            if (fresh || on != _tbHostWasOn || now - _tbBeatAt >= TurnsBeatSeconds)
            {
                _tbBeatAt = now;
                _tbHostWasOn = on;
                var v = new Dictionary<string, string> { { "on", on ? "1" : "0" }, { "seq", _tbSeq.ToString(CultureInfo.InvariantCulture) } };
                if (on)
                {
                    v["round"] = TbController.RoundNumber.ToString(CultureInfo.InvariantCulture);
                    if (_tbHostTurn != null && _tbHostTurn.Unit != null) { v["unit"] = HostId(_tbHostTurn.Unit); v["status"] = ((int)_tbHostTurn.Status).ToString(CultureInfo.InvariantCulture); }
                }
                Session.SendGame(TurnsTurnTopic, v);
                if (fresh && _tbHostTurn.Unit != null) Log("Co-op: turn " + _tbSeq + " (round " + TbController.RoundNumber + "): " + _tbHostTurn.Unit.CharacterName + " (sent to players)");
                if (!on) { _tbInitSent = null; Log("Co-op: turn-based combat ended on the host (sent to players)"); }
            }
            if (on && now - _tbInitAt >= TurnsInitSeconds)
            {
                _tbInitAt = now;
                string list = TurnsInitiativeList();
                if (list != null && list != _tbInitSent)
                {
                    _tbInitSent = list;
                    Session.SendGame(TurnsInitTopic, new Dictionary<string, string> { { "list", list } });
                }
            }
        }

        /// <summary>The host's turn order: "id|initiative|random|override|sequence;..." in the controller's order.</summary>
        string TurnsInitiativeList()
        {
            var units = TbUnits != null ? TbUnits.GetValue(TbController) as System.Collections.IList : null;
            if (units == null || TbInfoUnit == null) return null;
            var parts = new List<string>();
            foreach (object info in units)
            {
                var unit = TbInfoUnit.GetValue(info) as UnitEntityData;
                if (unit == null) continue;
                int? over = TbInfoOverride != null ? (int?)TbInfoOverride.GetValue(info) : null;
                int sequence = TbInfoSequence != null ? (int)TbInfoSequence.GetValue(info) : 0;
                parts.Add(HostId(unit) + "|" + unit.CombatState.Initiative.ToString(CultureInfo.InvariantCulture) + "|" + unit.CombatState.InitiativeRandom.ToString(CultureInfo.InvariantCulture) + "|" +
                    (over.HasValue ? over.Value.ToString(CultureInfo.InvariantCulture) : "") + "|" + sequence.ToString(CultureInfo.InvariantCulture));
            }
            return string.Join(";", parts.ToArray());
        }

        /// <summary>Host: a client says its own character's turn has ended there.</summary>
        void TurnsOnClientEnd(Dictionary<string, string> v, int fromPlayer)
        {
            string unitId = Value(v, "unit");
            int seq;
            int.TryParse(Value(v, "seq"), NumberStyles.Integer, CultureInfo.InvariantCulture, out seq);
            var turn = InTurnBasedCombat() && TbController != null ? TbController.CurrentTurn : null;
            string who = Session.PlayerName(fromPlayer);
            if (turn == null || turn.Unit == null) { TurnsNote("end-none", "Co-op: " + who + " ended a turn, but no turn is running here"); return; }
            if (seq != _tbSeq || HostId(turn.Unit) != unitId) { TurnsNote("end-stale", "Co-op: " + who + " ended turn " + seq + ", but turn " + _tbSeq + " (" + turn.Unit.CharacterName + ") is running here; ignored"); return; }
            if (Session.OwnerOf(unitId) != fromPlayer) { TurnsNote("end-owner", "Co-op: refused " + who + "'s end of " + turn.Unit.CharacterName + "'s turn: that character belongs to " + Session.PlayerName(Session.OwnerOf(unitId))); return; }
            if ((int)turn.Status >= (int)TurnBased.Controllers.TurnController.TurnStatus.Ending) return;
            ApplyingRemote = true;
            try { turn.ForceToEnd(true); }
            finally { ApplyingRemote = false; }
            Log("Co-op: " + who + " ended " + turn.Unit.CharacterName + "'s turn " + seq + "; ended here too");
        }

        // ---- client: following the host
        int _tbHostSeq = -1, _tbHostRound;
        string _tbHostUnit;
        bool _tbHostOn;
        float _tbHostHeardAt = -1000f, _tbApplyInitAt;
        int _tbStartedSeq = -1;
        TurnBased.Controllers.TurnController _tbStartedTurn;
        bool _tbEndSent, _tbForcing, _tbWasFollowing;
        string _tbHostInit, _tbHostInitApplied;
        public int TurnsCorrections;

        /// <summary>Client, in turn-based combat, hearing from a host that is in turn-based combat too.</summary>
        bool TurnsFollowing
        {
            get
            {
                return FollowHostTurns && Session != null && Session.Mode == SessionMode.Client && Session.Welcomed && _tbHostOn &&
                    Time.realtimeSinceStartup - _tbHostHeardAt < TurnsHostSilentSeconds && InGame && InTurnBasedCombat() && TbController != null;
            }
        }

        bool TurnsOwnedHere(UnitEntityData unit)
        {
            return unit != null && Session != null && Session.OwnerOf(HostId(unit)) == Session.LocalId;
        }

        void TurnsClientTick()
        {
            bool following = TurnsFollowing;
            if (following != _tbWasFollowing)
            {
                _tbWasFollowing = following;
                if (following) Log("Co-op: following the host's turns (turn-based combat)");
                else if (InTurnBasedCombat()) Log("Co-op: no longer following the host's turns (" + (!_tbHostOn ? "the host is not in turn-based combat" : "nothing heard from the host for " + TurnsHostSilentSeconds + " s") + "); this copy runs its own turns");
                if (!following) { _tbStartedTurn = null; _tbStartedSeq = -1; _tbHostInitApplied = null; }
            }
            if (!following) return;

            float now = Time.realtimeSinceStartup;
            if (_tbHostInit != null && (_tbHostInit != _tbHostInitApplied || now - _tbApplyInitAt >= 2f)) { _tbApplyInitAt = now; TurnsApplyInitiative(); }

            var turn = TbController.CurrentTurn;
            if (turn == null || turn.Unit == null) return;
            int status = (int)turn.Status;
            if (!ReferenceEquals(turn, _tbStartedTurn) && _tbHostSeq > _tbStartedSeq && _tbHostUnit != null && HostId(turn.Unit) == _tbHostUnit)
            {
                // Started here before the host's word came, and it is the host's turn too: take it as that turn.
                _tbStartedTurn = turn; _tbStartedSeq = _tbHostSeq; _tbEndSent = false;
                Log("Co-op: " + turn.Unit.CharacterName + "'s turn here is the host's turn " + _tbHostSeq);
            }
            bool mine = ReferenceEquals(turn, _tbStartedTurn);
            bool hostMovedOn = !mine || _tbHostSeq > _tbStartedSeq;
            if (hostMovedOn && status < (int)TurnBased.Controllers.TurnController.TurnStatus.Ending)
            {
                // The host has started another turn (or this one was started here before the host's word came).
                _tbForcing = true;
                try { turn.ForceToEnd(false); }
                finally { _tbForcing = false; }
                TurnsCorrections++;
                TurnsNote("forced-end", "Co-op: ended " + turn.Unit.CharacterName + "'s turn here: the host is on turn " + _tbHostSeq + " (" + TurnsHostUnitName() + ")", 3f);
                return;
            }
            // This player's own character has finished its turn here: tell the host, which ends it too.
            if (mine && !_tbEndSent && _tbStartedSeq == _tbHostSeq && status >= (int)TurnBased.Controllers.TurnController.TurnStatus.Ending && TurnsOwnedHere(turn.Unit))
            {
                _tbEndSent = true;
                Session.SendGame(TurnsEndTopic, new Dictionary<string, string> { { "unit", HostId(turn.Unit) }, { "seq", _tbStartedSeq.ToString(CultureInfo.InvariantCulture) } });
                Log("Co-op: " + turn.Unit.CharacterName + "'s turn " + _tbStartedSeq + " ended here; told the host");
            }
        }

        string TurnsHostUnitName()
        {
            UnitEntityData u = _tbHostUnit != null ? FindUnit(_tbHostUnit) : null;
            return u != null ? u.CharacterName : (_tbHostUnit ?? "nobody");
        }

        /// <summary>Client: give units the host's initiative, roll for roll, and sort the turn order again.</summary>
        void TurnsApplyInitiative()
        {
            _tbHostInitApplied = _tbHostInit;
            var units = TbUnits != null ? TbUnits.GetValue(TbController) as System.Collections.IList : null;
            if (units == null || TbInfoUnit == null) return;
            var infos = new Dictionary<UnitEntityData, object>();
            foreach (object info in units) { var u = TbInfoUnit.GetValue(info) as UnitEntityData; if (u != null) infos[u] = info; }
            var known = TbKnownInitiative != null ? TbKnownInitiative.GetValue(TbController) as Dictionary<string, int> : null;
            int changed = 0, missing = 0;
            foreach (string entry in _tbHostInit.Split(';'))
            {
                string[] p = entry.Split('|');
                if (p.Length < 5) continue;
                UnitEntityData unit = FindUnit(p[0]);
                object info;
                if (unit == null || !infos.TryGetValue(unit, out info)) { missing++; continue; }
                int init, random, sequence, over;
                if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out init) || !int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out random)) continue;
                int.TryParse(p[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out sequence);
                int? hostOver = int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out over) ? (int?)over : null;
                bool diff = false;
                if (unit.CombatState.Initiative != init) { unit.CombatState.Initiative = init; diff = true; }
                if (unit.CombatState.InitiativeRandom != random) { unit.CombatState.InitiativeRandom = random; diff = true; }
                if (TbInfoOverride != null && !Nullable.Equals((int?)TbInfoOverride.GetValue(info), hostOver)) { TbInfoOverride.SetValue(info, hostOver); diff = true; }
                if (TbInfoSequence != null && (int)TbInfoSequence.GetValue(info) != sequence) { TbInfoSequence.SetValue(info, sequence); diff = true; }
                if (known != null) known[unit.UniqueId] = init;
                if (diff) changed++;
            }
            if (missing > 0) _tbHostInitApplied = null;   // try again when those units are in this copy's fight
            if (changed == 0) return;
            if (TbSortUnits != null) TbSortUnits.Invoke(TbController, new object[] { "co-op: the host's initiative" });
            TurnsCorrections++;
            TurnsNote("initiative", "Co-op: took the host's initiative for " + changed + " unit(s)" + (missing > 0 ? " (" + missing + " not in this copy's fight yet)" : ""), 5f);
        }

        /// <summary>Client: the round number of the host's turn, using the game's own StartRound when one round behind.</summary>
        void TurnsMatchRound(TurnBased.Controllers.CombatController cc)
        {
            if (_tbHostRound <= 0 || cc.RoundNumber == _tbHostRound) return;
            int before = cc.RoundNumber;
            if (cc.RoundNumber == _tbHostRound - 1 && TbStartRound != null) TbStartRound.Invoke(cc, null);
            if (cc.RoundNumber != _tbHostRound && TbRoundNumber != null) TbRoundNumber.SetValue(cc, _tbHostRound, null);
            TurnsNote("round", "Co-op: round " + before + " -> " + cc.RoundNumber + " to match the host", 3f);
        }

        // ---- hooks (called from Main.Hooks)

        /// <summary>Prefix, CombatController.ChooseNextUnit. Client: the next unit is the one the host has started, or nobody yet.</summary>
        public bool TurnsAllowChooseNext(TurnBased.Controllers.CombatController cc)
        {
            if (!TurnsFollowing || !ReferenceEquals(cc, TbController)) return true;
            UnitEntityData target = _tbHostSeq > _tbStartedSeq && _tbHostUnit != null ? FindUnit(_tbHostUnit) : null;
            if (target == null)
            {
                TurnsNote("wait", "Co-op: waiting for the host's next turn (host turn " + _tbHostSeq + ", " + TurnsHostUnitName() + ")", 5f);
                return false;
            }
            TurnsMatchRound(cc);
            if (TbNextUnit != null) TbNextUnit.SetValue(cc, target);
            if (TbNextChosen != null) TbNextChosen.SetValue(cc, true);
            return false;
        }

        /// <summary>Prefix, CombatController.StartTurn. Client: only the turn the host has started.</summary>
        public bool TurnsAllowStartTurn(TurnBased.Controllers.CombatController cc, UnitEntityData unit)
        {
            if (!TurnsFollowing || !ReferenceEquals(cc, TbController) || unit == null) return true;
            if (_tbHostSeq > _tbStartedSeq && _tbHostUnit != null && HostId(unit) == _tbHostUnit) return true;
            TurnsCorrections++;
            TurnsNote("start-refused", "Co-op: did not start " + unit.CharacterName + "'s turn here: the host is on turn " + _tbHostSeq + " (" + TurnsHostUnitName() + ")", 3f);
            return false;
        }

        /// <summary>Postfix, CombatController.StartTurn. Client: remember which host turn is now running here.</summary>
        public void TurnsAfterStartTurn(TurnBased.Controllers.CombatController cc, UnitEntityData unit)
        {
            if (!TurnsFollowing || !ReferenceEquals(cc, TbController) || cc.CurrentTurn == null || unit == null) return;
            if (!ReferenceEquals(cc.CurrentTurn.Unit, unit) || ReferenceEquals(cc.CurrentTurn, _tbStartedTurn) || _tbHostUnit == null || HostId(unit) != _tbHostUnit) return;
            if ((int)cc.CurrentTurn.Status >= (int)TurnBased.Controllers.TurnController.TurnStatus.Ending) return;   // the game did not start it (an older, ended turn)
            _tbStartedTurn = cc.CurrentTurn;
            _tbStartedSeq = _tbHostSeq;
            _tbEndSent = false;
            TurnsMatchRound(cc);
        }

        /// <summary>Prefix, TurnController.ToEnd. Client: a turn that is not this player's ends when the host says so.</summary>
        public bool TurnsAllowToEnd(TurnBased.Controllers.TurnController turn)
        {
            if (_tbForcing || ApplyingRemote || !TurnsFollowing) return true;
            if (!ReferenceEquals(turn, _tbStartedTurn) || _tbStartedSeq != _tbHostSeq || TurnsOwnedHere(turn.Unit)) return true;
            TurnsNote("hold-" + _tbStartedSeq, "Co-op: " + (turn.Unit != null ? turn.Unit.CharacterName : "?") + "'s turn is held open here until the host ends it", 30f);
            return false;
        }

        /// <summary>Prefix, Game.PauseBind (the end-turn key and the clock button in turn-based combat).
        /// Only the player who owns the character in turn may end its turn.</summary>
        public bool TurnsAllowEndTurnKey()
        {
            if (Session == null || Session.Mode == SessionMode.Offline || !InGame || !InTurnBasedCombat() || TbController == null) return true;
            var turn = TbController.CurrentTurn;
            if (turn == null || turn.Unit == null) return true;
            if (Session.Mode == SessionMode.Client && !Session.Welcomed) return true;
            int owner = Session.OwnerOf(HostId(turn.Unit));
            if (owner == Session.LocalId) return true;
            if (Session.Mode == SessionMode.Host && !Session.Players.Any(p => p.Id == owner)) return true;   // its player is not here
            bool canEnd = false;
            try { canEnd = turn.CanEndTurnAndNoActing() && !TbController.WaitingForUI.Value; } catch (Exception) { }
            if (!canEnd) return true;   // the key only speeds the game up here; leave that alone
            if (Session.Mode == SessionMode.Client && !TurnsFollowing) return true;
            TurnsNote("key", "Co-op: only " + Session.PlayerName(owner) + " can end " + turn.Unit.CharacterName + "'s turn", 3f);
            return false;
        }

        /// <summary>Prefix, TurnController.DelayInitiaive. A delay changes the turn order on one copy only: host only, for its own characters.</summary>
        public bool TurnsAllowDelay(TurnBased.Controllers.TurnController turn, UnitEntityData delayTarget)
        {
            if (Session == null || Session.Mode == SessionMode.Offline || ApplyingRemote) return true;
            if (Session.Mode == SessionMode.Client && !Session.Welcomed) return true;
            if (Session.Mode == SessionMode.Client) { TurnsNote("delay", "Co-op: delaying a turn is not shared yet; only the host can delay, for its own characters", 3f); return false; }
            if (turn != null && turn.Unit != null && Session.OwnerOf(HostId(turn.Unit)) != Session.HostId) { TurnsNote("delay", "Co-op: " + turn.Unit.CharacterName + " belongs to " + Session.PlayerName(Session.OwnerOf(HostId(turn.Unit))) + "; delaying that turn is not shared yet", 3f); return false; }
            return true;
        }

        /// <summary>Client: this player's own character is in its turn here (position corrections then wait).</summary>
        bool TurnsOwnTurnNow(UnitEntityData unit)
        {
            if (!TurnsFollowing) return false;
            var turn = TbController.CurrentTurn;
            return turn != null && ReferenceEquals(turn, _tbStartedTurn) && ReferenceEquals(turn.Unit, unit) && _tbStartedSeq == _tbHostSeq && TurnsOwnedHere(unit);
        }

        // ---- messages and tick

        /// <summary>Called from Tick every frame.</summary>
        void TurnsTick()
        {
            if (Session == null) return;
            TurnsSettingTick();
            if (Session.Mode == SessionMode.Host) TurnsHostTick();
            else { _tbHostTurn = null; _tbHostWasOn = false; }
            if (Session.Mode == SessionMode.Client) TurnsClientTick();
            else { _tbWasFollowing = false; _tbHostOn = false; _tbStartedTurn = null; _tbStartedSeq = -1; _tbHostSeq = -1; _tbHostInit = null; }
        }

        /// <summary>Game messages of this region; true when the topic was one of them.</summary>
        bool OnTurnsMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (!topic.StartsWith("turns.")) return false;
            if (topic == TurnsSettingTopic)
            {
                bool theirs = Value(v, "on") == "1";
                bool? mine = TurnBasedSetting();
                if (Session.Mode == SessionMode.Host)
                {
                    _tbClientSettings[fromPlayer] = theirs;
                    TurnsWarn(Session.PlayerName(fromPlayer), mine, theirs);
                    if (mine != null) TurnsSendSetting(mine.Value);   // the newcomer hears the host's
                }
                else if (Session.Mode == SessionMode.Client)
                {
                    _tbHostSetting = theirs;
                    TurnsWarn("this player", theirs, mine);
                }
                return true;
            }
            if (topic == TurnsTurnTopic)
            {
                if (Session.Mode != SessionMode.Client) return true;
                int seq, round;
                int.TryParse(Value(v, "seq"), NumberStyles.Integer, CultureInfo.InvariantCulture, out seq);
                int.TryParse(Value(v, "round"), NumberStyles.Integer, CultureInfo.InvariantCulture, out round);
                _tbHostHeardAt = Time.realtimeSinceStartup;
                _tbHostOn = Value(v, "on") == "1";
                if (seq < _tbHostSeq) { _tbStartedSeq = -1; _tbStartedTurn = null; }   // the host's count started again (it reloaded)
                if (seq != _tbHostSeq && _tbHostOn) Log("Co-op: host turn " + seq + " (round " + round + "): " + (FindUnit(Value(v, "unit")) != null ? FindUnit(Value(v, "unit")).CharacterName : Value(v, "unit")));
                _tbHostSeq = seq;
                _tbHostRound = round;
                string unit = Value(v, "unit");
                _tbHostUnit = string.IsNullOrEmpty(unit) ? null : unit;
                if (!_tbHostOn) _tbHostInit = null;
                return true;
            }
            if (topic == TurnsInitTopic)
            {
                if (Session.Mode == SessionMode.Client) { _tbHostInit = Value(v, "list"); _tbApplyInitAt = 0; }
                return true;
            }
            if (topic == TurnsEndTopic)
            {
                if (Session.Mode == SessionMode.Host) TurnsOnClientEnd(v, fromPlayer);
                return true;
            }
            return true;
        }

        /// <summary>Test-bot actions of this region, or null. tb-state: the mode and the current turn; tb-end: end the
        /// current turn as the end-turn key would (refused for a character this player does not own).</summary>
        string BotTurns(string[] w, Session session)
        {
            if (w[0] == "tb-state")
            {
                var cc = TbController;
                bool? setting = TurnBasedSetting();
                bool inTb = InTurnBasedCombat();
                var sb = new System.Text.StringBuilder("ok: setting " + (setting == null ? "unknown" : TurnsYesNo(setting.Value)) + ", turn-based combat " + (inTb ? "yes" : "no"));
                if (inTb && cc != null)
                {
                    var turn = cc.CurrentTurn;
                    sb.Append(", round " + cc.RoundNumber + ", current " + (turn != null && turn.Unit != null ? turn.Unit.CharacterName + " (" + turn.Status + (TurnsOwnedHere(turn.Unit) ? ", mine" : ", owner " + session.PlayerName(session.OwnerOf(HostId(turn.Unit)))) + ")" : "none"));
                    sb.Append(", order " + string.Join(",", cc.SortedUnits.Where(u => u != null).Select(u => u.CharacterName + ":" + u.CombatState.Initiative).ToArray()));
                }
                if (session.Mode == SessionMode.Host) sb.Append(", host turn " + _tbSeq);
                if (session.Mode == SessionMode.Client) sb.Append(", host " + (_tbHostOn ? "in" : "not in") + " turn-based combat, host turn " + _tbHostSeq + " (" + TurnsHostUnitName() + ", round " + _tbHostRound + "), started here " + _tbStartedSeq + ", following " + (TurnsFollowing ? "yes" : "no") + ", corrections " + TurnsCorrections + ", host setting " + (_tbHostSetting == null ? "unknown" : TurnsYesNo(_tbHostSetting.Value)));
                return sb.ToString();
            }
            if (w[0] == "tb-end")
            {
                var cc = TbController;
                if (!InTurnBasedCombat() || cc == null || cc.CurrentTurn == null || cc.CurrentTurn.Unit == null) return "fail: no turn is running";
                var turn = cc.CurrentTurn;
                if (session.Mode != SessionMode.Offline && !TurnsOwnedHere(turn.Unit)) return "fail: " + turn.Unit.CharacterName + " belongs to " + session.PlayerName(session.OwnerOf(HostId(turn.Unit)));
                if (!turn.CanEndTurnAndNoActing()) return "fail: " + turn.Unit.CharacterName + "'s turn cannot be ended now (" + turn.Status + ")";
                turn.ForceToEnd(true);
                return "ok: ended " + turn.Unit.CharacterName + "'s turn";
            }
            return null;
        }
#endif
        #endregion
    #if !COOP_STUBS
        #region traps
        // ================================================================ traps: a trap's look and sound on the clients
        //
        // A client's traps do not go off on their own (region "local": OnTriggerTrap). TrapObjectView.TriggerTrap
        // (checked in the game's IL) is: with a BlueprintTrap.ElementsData(triggeringUnit, trap) scope, if
        // Blueprint.TriggerConditions pass, run Blueprint.TrapActions, AkSoundEngine.PostEvent(TriggerSound,
        // gameObject), Deactivate(). The actions are mostly TrapCastSpell / EvaluatedTrapCastSpell: the trap's hidden
        // actor casts a spell through Rulebook.Trigger(new RuleCastSpell(...)), so the damage, saving throws, buffs
        // and area effects are rules, which only the host runs (their results reach the client as corrections).
        //
        // The host now tells the clients when one of its traps went off ("traps.fired": trap map-object UniqueId,
        // triggering unit). The client plays only what is seen and heard, never a rule:
        // - the trap's TriggerSound, and the purely presentational actions in TrapActions (SpawnFx, Play2DSound,
        //   Play3DSound);
        // - for each spell the trap casts: the spell's AbilitySpawnFx (OnStart, then OnApplyEffect, the way
        //   AbilityExecutionProcess spawns them, through AbilitySpawnFx.Spawn with a context that is only built,
        //   never executed), its projectiles (AbilityDeliverProjectile, launched at a point with no rule attached),
        //   and the Fx prefab of any area effect the spell would spawn (ContextActionSpawnAreaEffect), removed
        //   again after the area's simple duration (at most a minute of game time; 3 rounds when it is rolled).
        // Then the trap is switched off here as on the host (Deactivate); "local.objects" would do the same later.

        /// <summary>Client: show the host's traps going off (sound, effects, a combat-log line). On by default.</summary>
        public static bool ClientShowsTrapEffects = true;
        /// <summary>Client: add "Trap ... triggered by ..." to the combat log (the host's lines come from its rules).</summary>
        public static bool ClientTrapLogLine = true;

        const float TrapProjectileWait = 4f;          // seconds an effect waits for its projectile to land
        const double TrapAreaMaxSeconds = 60.0;       // game seconds an area effect's look is kept at most
        const double TrapAreaDefaultSeconds = 18.0;   // 3 rounds when the area's duration is rolled or computed

        public int TrapsSent, TrapsReceived, TrapsPlayed, TrapsFailed;
        string _trapLast = "";

        class TrapPendingApply
        {
            public List<Kingmaker.Controllers.Projectiles.Projectile> Projectiles;
            public Action Apply;
            public float Started;
        }
        readonly List<TrapPendingApply> _trapPending = new List<TrapPendingApply>();
        readonly List<KeyValuePair<GameObject, TimeSpan>> _trapAreaFx = new List<KeyValuePair<GameObject, TimeSpan>>();
        string _trapFxArea = "";

        static readonly System.Reflection.MethodInfo TriggerTrapMethod = typeof(TrapObjectView).GetMethod("TriggerTrap",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(UnitEntityData) }, null);

        // ---------------------------------------------------------------- host

        /// <summary>Hook, postfix on TrapObjectView.TriggerTrap(UnitEntityData triggeringUnit) (host): a trap that was
        /// armed before and is off now went off; the clients are told so they can show it.</summary>
        public void AfterTriggerTrap(TrapObjectView trap, UnitEntityData triggeringUnit, bool wasActive)
        {
            if (Session == null || Session.Mode != SessionMode.Host || Session.PlayerCount <= 1 || !InGame) return;
            if (trap == null || !wasActive || trap.TrapActive || trap.Data == null || string.IsNullOrEmpty(trap.Data.UniqueId)) return;
            var v = new Dictionary<string, string>
            {
                { "id", trap.Data.UniqueId },
                { "unit", triggeringUnit != null ? HostId(triggeringUnit) : "" },
                { "name", trap.name ?? "" },
                { "_area", AreaId }
            };
            Session.SendGame("traps.fired", v);
            TrapsSent++;
            LocalNote("traps-sent-" + trap.Data.UniqueId, "Co-op: trap '" + trap.name + "' went off here (" + (triggeringUnit != null ? triggeringUnit.CharacterName : "nobody") + "); the others are shown it", 2f);
        }

        // ---------------------------------------------------------------- client

        void OnHostTrapFired(Dictionary<string, string> v)
        {
            TrapsReceived++;
            if (!ClientShowsTrapEffects || !IsWelcomedClient || !InGame) return;
            string id = Value(v, "id");
            if (Value(v, "_area") != AreaId)
            {
                LocalNote("traps-area", "Co-op: the host's trap '" + Value(v, "name") + "' went off in another area; not shown here", 10f);
                return;
            }
            MapObjectEntityData d = FindMapObject(id);
            var trap = d == null ? null : d.View as TrapObjectView;
            if (trap == null)
            {
                TrapsFailed++;
                LocalNote("traps-missing", "Co-op: the host's trap '" + Value(v, "name") + "' (" + id + ") is not on this copy; its effect is not shown", 10f);
                return;
            }
            UnitEntityData unit = string.IsNullOrEmpty(Value(v, "unit")) ? null : FindUnit(Value(v, "unit"));
            string played = PlayTrapVisuals(trap, unit, true);
            Log("Co-op: the host's trap '" + trap.name + "' went off (" + (unit != null ? unit.CharacterName : "?") + "); shown here without its rules: " + played);
        }

        /// <summary>Shows a trap going off without running a rule: sound, effects, projectiles, area looks; then (when
        /// <paramref name="switchOff"/>) switches it off as TriggerTrap does. Returns what was played.</summary>
        string PlayTrapVisuals(TrapObjectView trap, UnitEntityData unit, bool switchOff)
        {
            var done = new List<string>();
            bool remote = ApplyingRemote;
            ApplyingRemote = true;
            try
            {
                if (_trapFxArea != AreaId) { ClearTrapFx(); _trapFxArea = AreaId; }
                if (!string.IsNullOrEmpty(trap.TriggerSound))
                {
                    try { AkSoundEngine.PostEvent(trap.TriggerSound, trap.gameObject); done.Add("sound " + trap.TriggerSound); }
                    catch (Exception ex) { done.Add("sound failed (" + ex.GetType().Name + ")"); }
                }
                var blueprint = trap.Blueprint;
                var spells = new List<string>();
                if (blueprint != null && blueprint.TrapActions != null)
                {
                    using (new Kingmaker.Blueprints.Area.BlueprintTrap.ElementsData(unit, trap))
                        TrapWalk(blueprint.TrapActions.Actions, trap, unit, done, spells, 0);
                }
                if (ClientTrapLogLine) TrapLogLine(trap, unit, spells);
                if (switchOff && trap.TrapActive)
                {
                    trap.Deactivate();
                    done.Add("switched off");
                }
                TrapsPlayed++;
            }
            catch (Exception ex)
            {
                TrapsFailed++;
                done.Add("stopped: " + ex.GetType().Name + " " + ex.Message);
            }
            finally { ApplyingRemote = remote; }
            _trapLast = trap.name + ": " + (done.Count == 0 ? "nothing to show" : string.Join(", ", done.ToArray()));
            return done.Count == 0 ? "nothing to show" : string.Join(", ", done.ToArray());
        }

        /// <summary>Walks a trap's actions; runs only the ones that are pure sight and sound, and shows the spells it casts.</summary>
        void TrapWalk(Kingmaker.ElementsSystem.GameAction[] actions, TrapObjectView trap, UnitEntityData unit, List<string> done, List<string> spells, int depth)
        {
            if (actions == null || depth > 5) return;
            foreach (Kingmaker.ElementsSystem.GameAction a in actions)
            {
                if (a == null) continue;
                try
                {
                    var cast = a as Kingmaker.Designers.EventConditionActionSystem.Actions.TrapCastSpell;
                    var evaluated = a as Kingmaker.Designers.EventConditionActionSystem.Actions.EvaluatedTrapCastSpell;
                    var conditional = a as Kingmaker.Designers.EventConditionActionSystem.Actions.Conditional;
                    if (cast != null)
                        TrapShowCast(trap.Actor, cast.Spell, cast.TargetPoint, cast.TargetUnit != null ? cast.TargetUnit.GetValue() : unit, cast.ActorPosition, done, spells);
                    else if (evaluated != null)
                    {
                        UnitEntityData actor = trap.Actor;
                        if (evaluated.TrapObject != null)
                        {
                            MapObjectEntityData other = evaluated.TrapObject.GetValue();
                            var otherTrap = other == null ? null : other.View as TrapObjectView;
                            if (otherTrap != null) actor = otherTrap.Actor;
                        }
                        TrapShowCast(actor, evaluated.Spell, evaluated.TargetPoint, evaluated.TriggeringUnit != null ? evaluated.TriggeringUnit.GetValue() : unit, evaluated.ActorPosition, done, spells);
                    }
                    else if (a is Kingmaker.Designers.EventConditionActionSystem.Actions.SpawnFx
                        || a is Kingmaker.Designers.EventConditionActionSystem.Actions.Play3DSound
                        || a is Kingmaker.Designers.EventConditionActionSystem.Actions.Play2DSound)
                    {
                        a.RunAction();
                        done.Add(a.GetType().Name);
                    }
                    else if (conditional != null)
                    {
                        bool yes = true;
                        try { yes = conditional.ConditionsChecker == null || conditional.ConditionsChecker.Check(null); } catch (Exception) { }
                        Kingmaker.ElementsSystem.ActionList branch = yes ? conditional.IfTrue : conditional.IfFalse;
                        if (branch != null) TrapWalk(branch.Actions, trap, unit, done, spells, depth + 1);
                    }
                    else
                    {
                        // Other actions are not run; spells or effects nested in them are still looked for.
                        foreach (var list in TrapNestedLists(a))
                            TrapWalk(list.Actions, trap, unit, done, spells, depth + 1);
                    }
                }
                catch (Exception ex) { done.Add(a.GetType().Name + " not shown (" + ex.GetType().Name + ")"); }
            }
        }

        static IEnumerable<Kingmaker.ElementsSystem.ActionList> TrapNestedLists(object element)
        {
            foreach (var f in element.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            {
                if (f.FieldType == typeof(Kingmaker.ElementsSystem.ActionList))
                {
                    var list = f.GetValue(element) as Kingmaker.ElementsSystem.ActionList;
                    if (list != null) yield return list;
                }
                else if (f.FieldType == typeof(Kingmaker.ElementsSystem.ActionList[]))
                {
                    var lists = f.GetValue(element) as Kingmaker.ElementsSystem.ActionList[];
                    if (lists != null) foreach (var l in lists) if (l != null) yield return l;
                }
            }
        }

        /// <summary>The look of one spell a trap casts: what AbilityExecutionProcess would spawn, without its rules.</summary>
        void TrapShowCast(UnitEntityData actor, BlueprintAbility spell, Kingmaker.ElementsSystem.PositionEvaluator targetPoint, UnitEntityData targetUnit,
            Kingmaker.ElementsSystem.PositionEvaluator actorPosition, List<string> done, List<string> spells)
        {
            if (spell == null) return;
            spells.Add(spell.Name);
            if (actor == null || actor.View == null) { done.Add(spell.name + ": the trap has no caster here"); return; }
            if (spell.HasVariants) { done.Add(spell.name + ": a spell with variants, not shown"); return; }
            if (actorPosition != null)
            {
                // TrapCastSpell moves its (hidden) caster the same way before casting.
                actor.Position = actorPosition.GetValue();
                actor.View.transform.position = actor.Position;
            }
            var data = new AbilityData(spell, actor.Descriptor);
            TargetWrapper target;
            switch (data.TargetAnchor)
            {
                case AbilityTargetAnchor.Owner: target = actor; break;
                case AbilityTargetAnchor.Unit: target = targetUnit != null ? (TargetWrapper)targetUnit : (TargetWrapper)actor.Position; break;
                default: target = targetPoint != null ? (TargetWrapper)targetPoint.GetValue() : (targetUnit != null ? (TargetWrapper)targetUnit.Position : (TargetWrapper)actor.Position); break;
            }
            var context = new AbilityExecutionContext(data, new AbilityParams(), target, null);
            var spawners = spell.GetComponents<Kingmaker.UnitLogic.Abilities.Components.Base.AbilitySpawnFx>().ToList();
            context.FxSpawners = spawners;
            int fx = 0;
            foreach (var s in spawners)
                if (s.Time == Kingmaker.UnitLogic.Abilities.Components.Base.AbilitySpawnFxTime.OnStart) { s.Spawn(context, null, null); fx++; }

            // Who the effect lands on: the unit aimed at, else the one who set the trap off.
            TargetWrapper selected = target.Unit != null ? target : (targetUnit != null ? (TargetWrapper)targetUnit : null);
            Vector3 landing = target.Point;
            Action apply = () =>
            {
                bool was = ApplyingRemote;
                ApplyingRemote = true;
                try
                {
                    foreach (var s in spawners)
                    {
                        if (s.Time != Kingmaker.UnitLogic.Abilities.Components.Base.AbilitySpawnFxTime.OnApplyEffect) continue;
                        if (s.UsesSelectedTarget) { if (selected != null) s.Spawn(context, selected, null); }
                        else s.Spawn(context, null, null);
                    }
                    TrapShowAreas(spell, selected, landing);
                }
                catch (Exception ex) { LocalNote("traps-apply", "Co-op: a trap effect's look failed here: " + ex.Message, 10f); }
                finally { ApplyingRemote = was; }
            };
            int launched = 0;
            var projectiles = new List<Kingmaker.Controllers.Projectiles.Projectile>();
            var deliver = spell.GetComponent<Kingmaker.UnitLogic.Abilities.Components.AbilityDeliverProjectile>();
            if (deliver != null && deliver.Projectiles != null)
                foreach (Kingmaker.Blueprints.BlueprintProjectile p in deliver.Projectiles)
                {
                    if (p == null) continue;
                    // Aimed at a point, with no rule attached: nothing is rolled or deflected when it lands.
                    var shot = Game.Instance.ProjectileController.Launch(actor, (TargetWrapper)landing, p, Kingmaker.RuleSystem.Rules.AttackResult.Hit, null);
                    if (shot != null) { projectiles.Add(shot); launched++; }
                }
            foreach (var s in spawners) if (s.Time == Kingmaker.UnitLogic.Abilities.Components.Base.AbilitySpawnFxTime.OnApplyEffect) fx++;
            if (projectiles.Count > 0) _trapPending.Add(new TrapPendingApply { Projectiles = projectiles, Apply = apply, Started = Time.realtimeSinceStartup });
            else apply();
            done.Add(spell.name + " (" + fx + " effect(s)" + (launched > 0 ? ", " + launched + " projectile(s)" : "") + ")");
        }

        /// <summary>The Fx of each area effect the spell would spawn, on the point (or unit), removed after its duration.</summary>
        void TrapShowAreas(BlueprintAbility spell, TargetWrapper selected, Vector3 point)
        {
            var areas = new List<Kingmaker.UnitLogic.Mechanics.Actions.ContextActionSpawnAreaEffect>();
            foreach (var run in spell.GetComponents<Kingmaker.UnitLogic.Abilities.Components.AbilityEffectRunAction>())
                if (run != null && run.Actions != null) TrapFindAreas(run.Actions.Actions, areas, 0);
            foreach (var spawn in areas.Distinct())
            {
                if (spawn.AreaEffect == null || spawn.AreaEffect.Fx == null) continue;
                GameObject prefab = spawn.AreaEffect.Fx.Load(false);
                if (prefab == null) continue;
                GameObject go = spawn.OnUnit && selected != null && selected.Unit != null && selected.Unit.View != null
                    ? Kingmaker.Visual.Particles.FxHelper.SpawnFxOnUnit(prefab, selected.Unit.View, null, Vector3.zero)
                    : Kingmaker.Visual.Particles.FxHelper.SpawnFxOnPoint(prefab, point);
                if (go == null) continue;
                _trapAreaFx.Add(new KeyValuePair<GameObject, TimeSpan>(go, Game.Instance.TimeController.GameTime + TimeSpan.FromSeconds(TrapAreaSeconds(spawn.DurationValue))));
            }
        }

        static void TrapFindAreas(Kingmaker.ElementsSystem.GameAction[] actions, List<Kingmaker.UnitLogic.Mechanics.Actions.ContextActionSpawnAreaEffect> found, int depth)
        {
            if (actions == null || depth > 5) return;
            foreach (var a in actions)
            {
                if (a == null) continue;
                var spawn = a as Kingmaker.UnitLogic.Mechanics.Actions.ContextActionSpawnAreaEffect;
                if (spawn != null) { found.Add(spawn); continue; }
                foreach (var list in TrapNestedLists(a)) TrapFindAreas(list.Actions, found, depth + 1);
            }
        }

        /// <summary>Game seconds an area's look stays: its duration when it is a plain number, else 3 rounds; at most a minute.</summary>
        static double TrapAreaSeconds(Kingmaker.UnitLogic.Mechanics.ContextDurationValue duration)
        {
            if (duration == null || duration.BonusValue == null || !duration.BonusValue.IsValueSimple
                || (duration.DiceType != Kingmaker.RuleSystem.DiceType.Zero && duration.DiceCountValue != null && !duration.DiceCountValue.IsZero))
                return TrapAreaDefaultSeconds;
            double unit = 6.0;
            switch (duration.Rate)
            {
                case Kingmaker.UnitLogic.Mechanics.DurationRate.Minutes: unit = 60.0; break;
                case Kingmaker.UnitLogic.Mechanics.DurationRate.TenMinutes: unit = 600.0; break;
                case Kingmaker.UnitLogic.Mechanics.DurationRate.Hours: unit = 3600.0; break;
                case Kingmaker.UnitLogic.Mechanics.DurationRate.Days: unit = 86400.0; break;
            }
            double seconds = duration.BonusValue.Value * unit;
            if (seconds <= 0) return TrapAreaDefaultSeconds;
            return Math.Min(seconds, TrapAreaMaxSeconds);
        }

        void TrapLogLine(TrapObjectView trap, UnitEntityData unit, List<string> spells)
        {
            try
            {
                var ui = Game.Instance.UI;
                var log = ui == null || ui.BattleLogManager == null ? null : ui.BattleLogManager.LogView;
                if (log == null) return;
                string what = spells.Count > 0 ? string.Join(", ", spells.Distinct().Where(s => !string.IsNullOrEmpty(s)).ToArray()) : "";
                string text = "Trap" + (what.Length > 0 ? " (" + what + ")" : "") + " triggered" + (unit != null ? " by " + unit.CharacterName : "") + " - on the host";
                log.AddLogEntry(text, new Color32(214, 160, 92, 255), Kingmaker.UI.Log.LogChannel.Combat, null, Kingmaker.UI.Log.PrefixIcon.None);
            }
            catch (Exception ex) { LocalNote("traps-log", "Co-op: could not add the trap line to the combat log: " + ex.Message, 60f); }
        }

        void ClearTrapFx()
        {
            foreach (var kv in _trapAreaFx) if (kv.Key != null) Kingmaker.Visual.Particles.FxHelper.Destroy(kv.Key);
            _trapAreaFx.Clear();
            _trapPending.Clear();
        }

        void TrapsTick(float dt)
        {
            if (_trapPending.Count == 0 && _trapAreaFx.Count == 0) return;
            if (!InGame || AreaId != _trapFxArea) { _trapAreaFx.Clear(); _trapPending.Clear(); return; }   // the area's Fx went with it
            float now = Time.realtimeSinceStartup;
            for (int i = _trapPending.Count - 1; i >= 0; i--)
            {
                TrapPendingApply p = _trapPending[i];
                bool landed = p.Projectiles.All(x => x == null || x.IsHit || x.Destroyed);
                if (!landed && now - p.Started < TrapProjectileWait) continue;
                _trapPending.RemoveAt(i);
                p.Apply();
            }
            TimeSpan game = Game.Instance.TimeController.GameTime;
            for (int i = _trapAreaFx.Count - 1; i >= 0; i--)
            {
                if (_trapAreaFx[i].Key != null && game < _trapAreaFx[i].Value) continue;
                if (_trapAreaFx[i].Key != null) Kingmaker.Visual.Particles.FxHelper.Destroy(_trapAreaFx[i].Key);
                _trapAreaFx.RemoveAt(i);
            }
        }

        /// <summary>The game messages of this part. True when the topic was one of them.</summary>
        bool OnTrapsMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "traps.fired") return false;
            if (Session.Mode == SessionMode.Client) OnHostTrapFired(v);
            return true;
        }

        // ---------------------------------------------------------------- test bot

        TrapObjectView BotNearestTrap(UnitEntityData unit, string name, bool armedOnly)
        {
            TrapObjectView best = null;
            float bestDistance = 40f;
            foreach (MapObjectEntityData d in Game.Instance.State.MapObjects)
            {
                var trap = d == null || !d.IsInGame ? null : d.View as TrapObjectView;
                if (trap == null || (armedOnly && !trap.TrapActive)) continue;
                if (!string.IsNullOrEmpty(name) && trap.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0) continue;
                float distance = (trap.transform.position - unit.Position).magnitude;
                if (distance <= bestDistance) { best = trap; bestDistance = distance; }
            }
            return best;
        }

        /// <summary>Bot actions: trap-fire &lt;member&gt; [name] (host: the nearest armed trap goes off at the member,
        /// with its rules), trap-show &lt;member&gt; [name] (this copy: only the look of the nearest trap), trap-stats.</summary>
        string BotTraps(string[] w, Session session)
        {
            var inv = CultureInfo.InvariantCulture;
            if (w[0] == "trap-fire" || w[0] == "trap-show")
            {
                bool fire = w[0] == "trap-fire";
                if (w.Length < 2) return "fail: " + w[0] + " needs a party member (and optionally part of the trap's name)";
                if (fire && session.Mode == SessionMode.Client) return "fail: only the host sets traps off (its rules decide); use trap-show on a client";
                UnitEntityData unit = BotUnit(w[1]);
                if (unit == null) return "fail: no party member '" + w[1] + "'";
                TrapObjectView trap = BotNearestTrap(unit, w.Length > 2 ? w[2] : null, fire);
                if (trap == null) return "fail: no " + (fire ? "armed " : "") + "trap" + (w.Length > 2 ? " named like '" + w[2] + "'" : "") + " within 40 m of " + unit.CharacterName;
                float distance = (trap.transform.position - unit.Position).magnitude;
                if (!fire) return "ok: " + trap.name + " " + distance.ToString("0.0", inv) + " m from " + unit.CharacterName + " shown here only: " + PlayTrapVisuals(trap, unit, false);
                if (TriggerTrapMethod == null) return "fail: TrapObjectView.TriggerTrap not found";
                int sentBefore = TrapsSent;
                TriggerTrapMethod.Invoke(trap, new object[] { unit });
                return "ok: " + trap.name + " " + distance.ToString("0.0", inv) + " m from " + unit.CharacterName + " set off; armed now=" + trap.TrapActive
                    + " clients told=" + (TrapsSent > sentBefore) + " (spells: " + TrapSpellNames(trap) + ")";
            }
            if (w[0] == "trap-stats")
                return "ok: traps sent=" + TrapsSent + " received=" + TrapsReceived + " shown=" + TrapsPlayed + " failed=" + TrapsFailed
                    + " pending=" + _trapPending.Count + " area looks=" + _trapAreaFx.Count + (_trapLast.Length > 0 ? " last: " + _trapLast : "");
            return null;
        }

        static string TrapSpellNames(TrapObjectView trap)
        {
            var names = new List<string>();
            if (trap.Blueprint != null && trap.Blueprint.TrapActions != null && trap.Blueprint.TrapActions.Actions != null)
                foreach (var a in trap.Blueprint.TrapActions.Actions)
                {
                    var c = a as Kingmaker.Designers.EventConditionActionSystem.Actions.TrapCastSpell;
                    var e = a as Kingmaker.Designers.EventConditionActionSystem.Actions.EvaluatedTrapCastSpell;
                    if (c != null && c.Spell != null) names.Add(c.Spell.name);
                    else if (e != null && e.Spell != null) names.Add(e.Spell.name);
                    else if (a != null) names.Add(a.GetType().Name);
                }
            return names.Count == 0 ? "none" : string.Join(", ", names.ToArray());
        }
        #endregion
#endif

        #region lanes
        /// <summary>For Session.InCombat: whether the party is in combat now (the loading pause has an option for each case).</summary>
        public bool LanesInCombat()
        {
            Game game = Game.Instance;
            return game != null && game.Player != null && game.Player.IsInCombat;
        }

        /// <summary>
        /// Bot actions of thread "lanes" (null when the words are not one of them):
        ///   lanes-state                      paused or not, loading pauses taken, who is loading, the latest line
        ///   lanes-expect-paused on|off       fails unless the game's pause is as given
        ///   lanes-expect-loadpauses N        host: fails unless at least N loading pauses were taken in this session
        /// </summary>
        string LanesBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || !w[0].StartsWith("lanes-")) return null;
            Game game = Game.Instance;
            string state = "paused " + (game.IsPaused ? "on" : "off") + ", loading pauses taken " + session.LoadPausesTaken
                + (session.Mode == SessionMode.Host ? ", loading now: " + (session.LoadingPlayers().Count == 0 ? "nobody" : string.Join(", ", session.LoadingPlayers().ToArray())) : "")
                + ", line: '" + session.LoadPauseNotice + "'";
            if (w[0] == "lanes-state") return "ok: " + state;
            if (w[0] == "lanes-expect-paused" && w.Length > 1)
            {
                bool want = w[1] == "on";
                return (game.IsPaused == want ? "ok: " : "fail: expected paused " + w[1] + "; ") + state;
            }
            if (w[0] == "lanes-expect-loadpauses" && w.Length > 1)
            {
                int want;
                if (!int.TryParse(w[1], out want)) return "fail: lanes-expect-loadpauses needs a number";
                return (session.LoadPausesTaken >= want ? "ok: " : "fail: expected at least " + want + " loading pauses; ") + state;
            }
            return "fail: unknown action '" + w[0] + "'";
        }
        #endregion

        #region time
        // ---------------------------------------------------------------- time: the client's game clock follows the host's; allowances that grow with the network
        //
        // Checked against Assembly-CSharp 2.1.7b (IL read with the dis tool):
        // - TimeController.Tick adds DeltaTime (Time.deltaTime, at most PlayerTimeScale x DebugTimeScale / 12 per frame)
        //   to Player.GameTime, a public field, with a plain field write, and only in GameModeType.Default and Cutscene.
        //   TimeController.GameTime only reads Player.GameTime. So a client in its own slow motion, at under 12 frames a
        //   second, or a beat behind on a pause, drifts from the host; nothing in the game brings it back.
        // - In turn-based combat (CombatController.IsInTurnBasedCombat()) CombatController.TickTime overwrites
        //   Player.GameTime with m_StartTime + TimeSinceStart: a write there would be lost or fight the turn timer. Left alone.
        // - Game.AdvanceGameTime adds to the same field and raises IGameTimeAdvancedHandler; the small steps here write the
        //   field the way TimeController.Tick does every frame instead (no event, as for ordinary time passing).
        // - Buff.TimeLeft is EndTime - GameTime, and buffs, area effects, enchantments and negative levels end when GameTime
        //   reaches their EndTime: a step back would make them last longer and give "time since" readers negative spans.
        //   So the clock is never stepped back: when ahead it only advances less (ClockFollow.AheadRate of a frame).
        bool _clockFollowing, _clockSeenValid;
#if !COOP_STUBS
        TimeSpan _clockSeen;
#endif
        double _clockMoved;
        string _clockState = "idle";
        readonly Dictionary<string, float> _timeSaid = new Dictionary<string, float>();
        const float SnapshotSeconds = 0.25f;   // Session's snapshot interval

        void TimeSay(string key, string text)
        {
            float last;
            float now = Time.realtimeSinceStartup;
            if (_timeSaid.TryGetValue(key, out last) && now - last < 60f) return;
            _timeSaid[key] = now;
            Log(text);
        }

        /// <summary>Every frame: a joined client's game clock eases towards the host's (see above).</summary>
        void TimeTick(Session session)
        {
            if (session == null || session.Mode != SessionMode.Client || !session.Welcomed || !InGame)
            {
                _clockSeenValid = false; _clockFollowing = false; _clockState = "idle";
                return;
            }
#if !COOP_STUBS
            var invariant = CultureInfo.InvariantCulture;
            Game game = Game.Instance;
            TimeSpan now = game.Player.GameTime;
            double advanced = _clockSeenValid ? (now - _clockSeen).TotalSeconds : 0;
            _clockSeen = now; _clockSeenValid = true;
            if (game.CurrentMode != GameModeType.Default || game.IsPaused) { _clockFollowing = false; _clockState = "not in ordinary play"; return; }
            if (TurnBased.Controllers.CombatController.IsInTurnBasedCombat()) { _clockFollowing = false; _clockState = "turn-based combat"; return; }
            if (!session.GameClockKnown) { _clockState = "measuring"; return; }
            double offset = session.GameClockOffsetSeconds;
            if (Math.Abs(offset) > ClockFollow.MaxSeconds)
            {
                _clockFollowing = false; _clockState = "too far apart";
                TimeSay("clock-far", "Co-op: this copy's game clock is " + offset.ToString("+0;-0", invariant) + " s from the host's, too far to ease; left to the state check (repair or the host's save)");
                return;
            }
            bool was = _clockFollowing;
            double step = ClockFollow.Step(offset, advanced, ref _clockFollowing);
            if (_clockFollowing && !was)
                TimeSay("clock-start", "Co-op: this copy's game clock is " + Math.Abs(offset).ToString("0.0", invariant) + " s " + (offset > 0 ? "ahead of" : "behind") + " the host's; easing it " + (offset > 0 ? "(running it slower, never backwards)" : "forward"));
            if (!_clockFollowing && was)
                TimeSay("clock-done", "Co-op: game clock in step with the host's again (moved " + _clockMoved.ToString("+0.00;-0.00", invariant) + " s in all so far)");
            _clockState = _clockFollowing ? "following" : "in step";
            if (step == 0) return;
            game.Player.GameTime = now + TimeSpan.FromSeconds(step);
            _clockSeen = game.Player.GameTime;
            session.NoteGameClockStep(step);
            _clockMoved += step;
#endif
        }

#if !COOP_STUBS
        /// <summary>
        /// Client, for a unit that is really moving here: the host's position is half a round trip plus up to one
        /// snapshot interval old when it arrives (a player's own character runs ahead by the whole round trip).
        /// </summary>
        float MovingTolerance(UnitEntityData unit, bool own)
        {
            double rtt = Session != null ? Session.RoundTripSeconds : 0;
            double lead = own ? Math.Max(OwnMovingLeadSeconds, rtt + SnapshotSeconds) : rtt / 2 + SnapshotSeconds;
            return Math.Min(OwnMovingCap, PositionTolerance + Math.Max(0f, unit.CurrentSpeedMps) * (float)lead);
        }
#endif

        /// <summary>The wait for the host's "dialog.answered" marker, longer on a slow network.</summary>
        float AnsweredPatienceNow { get { return Session == null ? AnsweredPatience : (float)Session.LagAllowance(AnsweredPatience, 2, 6); } }

        /// <summary>Bot action net-stats: round trip, jitter, game clock offset and values the state check left out as settling.</summary>
        string BotTime(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "net-stats") return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: not in a session";
            return "ok: " + session.NetStats() + " clock-follow=" + _clockState + " clock-moved=" + _clockMoved.ToString("+0.00;-0.00;0.00", System.Globalization.CultureInfo.InvariantCulture) + "s";
        }
        #endregion
    
#if !COOP_STUBS
        #region seen
        // ---------------------------------------------------------------- fixes from the first two-computer session
        // 2026-11-29, owner's session on two Macs:
        // - Player 1 opened a chest; the relayed order opened the loot window on player 2's copy too, and it did not
        //   update when player 1 took everything, so player 2 could "collect all" a second time from a stale window.
        //   Now a loot window opens only on the copy of the player who controls the character that opened it.
        // - The host moved to another part of the map; player 2's characters were carried along by the corrections,
        //   but player 2's camera stayed behind, looking at darkness. Now, when this player's own characters are moved
        //   far by a correction, the camera follows them.
        int _lootWindowsSkipped;
        Vector3 _cameraFollowTo;
        bool _cameraFollowDue;
        const float CameraFollowMetres = 15f;

        /// <summary>Hook: a loot window is about to open for this unit. False on copies of players who don't control it.</summary>
        public bool LootWindowAllowed(UnitEntityData unit, Action closeCallback)
        {
            if (unit == null || Session == null || Session.Mode == SessionMode.Offline || !Mirroring) return true;
            if (OwnedHere(unit)) return true;
            _lootWindowsSkipped++;
            Once("loot-window-other", "Co-op: a loot window for " + unit.CharacterName + " (" + Session.PlayerName(Session.OwnerOf(HostId(unit))) + "'s character) was not opened here; that player loots");
            try { if (closeCallback != null) closeCallback(); } catch (Exception) { }
            return false;
        }

        /// <summary>Called when a correction moved one of this player's own characters: remember where the camera should go.</summary>
        void SeenNoteOwnMoved(UnitEntityData unit, Vector3 from, Vector3 to)
        {
            if (Session == null || Session.Mode != SessionMode.Client || !OwnedHere(unit)) return;
            if ((to - from).magnitude < CameraFollowMetres) return;
            _cameraFollowTo = to; _cameraFollowDue = true;
        }

        /// <summary>After a snapshot: if this player's characters were carried far, move the camera to them.</summary>
        void SeenAfterSnapshot()
        {
            if (!_cameraFollowDue) return;
            _cameraFollowDue = false;
            try
            {
                var rig = Game.Instance.UI.GetCameraRig();
                if (rig == null) return;
                Vector3 cam = rig.transform.position; cam.y = _cameraFollowTo.y;
                if ((cam - _cameraFollowTo).magnitude < CameraFollowMetres) return;
                rig.ScrollTo(_cameraFollowTo);
                Once("camera-follow", "Co-op: this player's characters were moved far by the host; the camera follows them");
            }
            catch (Exception ex) { Once("camera-follow-fail", "Co-op: could not move the camera: " + ex.Message); }
        }

        string BotSeen(string[] w)
        {
            if (w.Length == 0 || w[0] != "seen-stats") return null;
            return "ok: loot windows not opened here=" + _lootWindowsSkipped;
        }
        #endregion
#else
        public bool LootWindowAllowed(UnitEntityData unit, Action closeCallback) { return true; }
        void SeenNoteOwnMoved(UnitEntityData unit, Vector3 from, Vector3 to) { }
        void SeenAfterSnapshot() { }
        string BotSeen(string[] w) { return null; }
#endif
}
}
