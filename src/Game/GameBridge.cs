using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Kingmaker;
using Kingmaker.Blueprints;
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

namespace KingmakerCoop
{
    /// <summary>
    /// The only file that talks to Pathfinder: Kingmaker's own code. If the mod fails to compile
    /// against your game version, the fixes belong here (see "API notes" in the README).
    /// </summary>
    public class GameBridge : IGame, IBotGame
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
            bool inGame = InGame;
            if (inGame) TraceFlags();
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
                if (kv.Key != null) flags[kv.Key.AssetGuid] = kv.Value.ToString();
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
                if (flag == null || !int.TryParse(kv.Value, out value)) continue;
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

            int inGame = 0, dead = 0, combat = 0;
            long combatHp = 0;
            foreach (UnitEntityData unit in game.State.Units)
            {
                if (!unit.IsInGame) continue;
                inGame++;
                if (unit.Descriptor.State.IsDead) dead++;
                else if (unit.IsInCombat) { combat++; combatHp += unit.HPLeft; }
            }
            d["units.inGame"] = inGame.ToString();
            d["units.dead"] = dead.ToString();
            d["units.inCombat"] = combat.ToString();
            d["units.combatHp"] = combatHp.ToString();

            // Story state: what cannot be patched piece by piece. A client that differs here asks for the host's save.
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            Player player = game.Player;
            d["story.chapter"] = player.Chapter.ToString();
            d["story.hours"] = game.TimeController.GameTime.TotalHours.ToString("0.00", invariant);
            d["story.levels"] = PartyLevelSum.ToString();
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

            foreach (UnitEntityData unit in game.Player.ControllableCharacters)
            {
                string key = "party." + unit.CharacterName + ".";
                d[key + "pos"] = unit.Position.x.ToString("0.0", invariant) + "," + unit.Position.z.ToString("0.0", invariant);
                d[key + "hp"] = unit.HPLeft.ToString();
                d[key + "dead"] = unit.Descriptor.State.IsDead.ToString();
                d[key + "level"] = unit.Descriptor.Progression.CharacterLevel.ToString();
                d[key + "buffs"] = unit.Descriptor.Buffs.Enumerable.Count().ToString();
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
            if (unit == null) { _remoteFailed++; Once("unknown-unit-" + msg.UnitId, "Order " + msg.Kind + " for unknown unit " + msg.UnitId + " (are both players on the same save?)"); return; }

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
                    if (ability == null) { Log(unit.CharacterName + ": could not find ability " + msg.AbilityGuid); return; }
                    if (target != null) cmd = new UnitUseAbility(ability, new TargetWrapper(target));
                    else if (msg.HasPoint) cmd = new UnitUseAbility(ability, new TargetWrapper(point, unit.Orientation));
                    break;
            }
            switch (msg.Kind)
            {
                case CommandKind.LootUnit:
                    if (target != null) cmd = new UnitLootUnit(target);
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
                foreach (InteractionComponent candidate in UnityEngine.Object.FindObjectsOfType<InteractionComponent>())
                {
                    if (candidate == null || !candidate.isActiveAndEnabled) continue;
                    float distance = Vector3.Distance(candidate.transform.position, point);
                    if (distance <= bestDistance) { best = candidate; bestDistance = distance; }
                }
                if (best == null) { _remoteFailed++; Log(unit.CharacterName + ": nothing to interact with within " + InteractMatchRadius + " m of the sent position (" + msg.X.ToString("0.0") + ", " + msg.Y.ToString("0.0") + ", " + msg.Z.ToString("0.0") + ")"); return; }
                Log(unit.CharacterName + ": interacting with '" + best.name + "' (" + bestDistance.ToString("0.0") + " m from the sent position)");
                cmd = new UnitInteractWithObject(best);
            }
            if (cmd == null)
            {
                _remoteFailed++;
                Log("Could not rebuild order " + msg.Kind + " for " + unit.CharacterName + (string.IsNullOrEmpty(msg.TargetUnitId) ? "" : " (target " + msg.TargetUnitId + (target == null ? " not found here" : " found") + ")"));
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

            ApplyingRemote = true;
            try { unit.Commands.Run(cmd); }
            finally { ApplyingRemote = false; }
        }

        static AbilityData FindAbility(UnitEntityData unit, string abilityGuid, string spellbookGuid)
        {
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
                    Dead = unit.Descriptor.State.IsDead
                };
                if (unit.IsInCombat || unit.IsPlayerFaction) snap.BlueprintGuid = unit.Blueprint.AssetGuid;
                // Who is fighting, and on which side, is often decided by a conversation or script that only ran on
                // the host. Send it, so the others see the same fight.
                snap.InCombat = unit.IsInCombat;
                if (snap.InCombat && unit.Descriptor.Faction != null) snap.FactionGuid = unit.Descriptor.Faction.AssetGuid;

                // Buffs only for units that matter right now, to keep the message small.
                if (SyncBuffs && !snap.Dead && (unit.IsInCombat || party.Contains(unit)))
                {
                    snap.HasBuffs = true;
                    foreach (Buff buff in unit.Descriptor.Buffs.Enumerable)
                    {
                        float left = buff.EndTime == TimeSpan.MaxValue ? -1f : (float)(buff.EndTime - now).TotalSeconds;
                        if (snap.Buffs.Count < 200) snap.Buffs.Add(new BuffSnapshot { Guid = buff.Blueprint.AssetGuid, SecondsLeft = left });
                    }
                }
                result.Add(snap);
            }
            return result;
        }

        public void ApplySnapshot(List<UnitSnapshot> units)
        {
            var local = new Dictionary<string, UnitEntityData>();
            foreach (UnitEntityData unit in Game.Instance.State.Units) local[unit.UniqueId] = unit;

            PairSummons(units, local);

            var stillPending = new HashSet<string>();

            foreach (UnitSnapshot s in units)
            {
                UnitEntityData unit;
                if (!_aliasToLocal.TryGetValue(s.UnitId, out unit) && !local.TryGetValue(s.UnitId, out unit)) continue;
                if (!unit.IsInGame) continue;

                bool localDead = unit.Descriptor.State.IsDead;
                if (localDead)
                {
                    if (s.Dead) continue;
                    // Dead here, alive for the host: bring it back once the difference has lasted two corrections.
                    string key = s.UnitId + "|revive";
                    if (!_pendingBuffChanges.Contains(key)) { stillPending.Add(key); continue; }
                    try
                    {
                        unit.Descriptor.Resurrect(0f, false);
                        unit.Damage = s.Damage;
                        _snapRevives++;
                        Log("Revived " + unit.CharacterName + " to match the host");
                    }
                    catch (Exception ex) { Log("Could not revive " + unit.CharacterName + ": " + ex.Message); }
                    continue;
                }

                var hostPos = new Vector3(s.X, s.Y, s.Z);
                if ((unit.Position - hostPos).magnitude > PositionTolerance)
                {
                    // Same two lines the game's own teleport effects use.
                    unit.CombatState.PreventAttacksOfOpporunityNextFrame = true;
                    unit.Position = hostPos;
                    _snapPos++;
                }

                // The host's hit points are the truth: this machine no longer applies damage or healing itself.
                if (unit.Damage != s.Damage) { unit.Damage = s.Damage; _snapHp++; }

                if (s.Dead)
                {
                    // The host's damage total normally kills the unit on the next tick. If it is still
                    // standing one correction later (death effect, different stats), push it over.
                    string key = s.UnitId + "|dead";
                    if (_pendingBuffChanges.Contains(key)) { unit.Damage = unit.Damage + Math.Max(0, unit.HPLeft) + 100; _snapDeaths++; Log("Forced " + unit.CharacterName + " down to match the host (it was dead there, alive here)"); }
                    else stillPending.Add(key);
                    continue;
                }

                MatchCombat(unit, s, stillPending);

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

        /// <summary>
        /// Pairs units the host has but this machine does not know by id (summons) with unpaired local
        /// units of the same kind standing nearby.
        /// </summary>
        void PairSummons(List<UnitSnapshot> units, Dictionary<string, UnitEntityData> local)
        {
            string area = AreaId;
            if (area != _aliasArea) { _aliasToLocal.Clear(); _aliasToHost.Clear(); _aliasArea = area; }

            // Forget pairs whose local unit has gone.
            foreach (string hostId in _aliasToLocal.Where(kv => !local.ContainsKey(kv.Value.UniqueId)).Select(kv => kv.Key).ToList())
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
            foreach (Buff buff in unit.Descriptor.Buffs.Enumerable) localBuffs[buff.Blueprint.AssetGuid] = buff;

            foreach (var kv in hostBuffs)
            {
                if (localBuffs.ContainsKey(kv.Key)) continue;
                string key = s.UnitId + "|+" + kv.Key;
                if (!_pendingBuffChanges.Contains(key)) { stillPending.Add(key); continue; }

                BlueprintBuff blueprint = ResourcesLibrary.TryGetBlueprint<BlueprintBuff>(kv.Key);
                if (blueprint == null) continue;
                TimeSpan? duration = kv.Value < 0 ? (TimeSpan?)null : TimeSpan.FromSeconds(Math.Max(1f, kv.Value));
                try { unit.Descriptor.Buffs.AddBuff(blueprint, unit, duration); _buffAdds++; Once("buff+" + blueprint.name, "Copied buff from host (first time for this buff): " + blueprint.name + " on " + unit.CharacterName); }
                catch (Exception ex) { Log("Could not add buff " + blueprint.name + " to " + unit.CharacterName + ": " + ex.Message); }
            }

            foreach (var kv in localBuffs)
            {
                if (hostBuffs.ContainsKey(kv.Key)) continue;
                string key = s.UnitId + "|-" + kv.Key;
                if (!_pendingBuffChanges.Contains(key)) { stillPending.Add(key); continue; }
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
            }

            long goldDiff = host.Gold - player.Money;
            if (goldDiff > 0 || (goldDiff < 0 && !keepGoldSurplus)) { player.GainMoney(goldDiff); Log("Gold: changed by " + goldDiff + " to match the host's " + host.Gold); }

            if (host.Xp > local.Xp) { player.GainPartyExperience(host.Xp - local.Xp); Log("Experience: +" + (host.Xp - local.Xp) + " to match the host's " + host.Xp); }
        }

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
            foreach (ItemsCollection source in LootSources())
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
                return mode == GameModeType.Default || mode == GameModeType.Pause;
            }
        }

        public bool BeginSave()
        {
            if (_saving || !QuietMoment || Game.Instance.SaveManager.CommitInProgress) return false;
            // A fresh save each time (the game writes a new file per manual save anyway). Once it is written, the
            // previous one this session made is removed through the game's own delete, so they do not pile up.
            SaveInfo previous = _syncSave;
            _syncSave = Game.Instance.SaveManager.CreateNewSave("Coop sync");
            _saving = true;
            _savingSince = Time.realtimeSinceStartup;
            try
            {
                Game.Instance.SaveGame(_syncSave, () =>
                {
                    _saving = false;
                    if (previous == null) return;
                    try { Game.Instance.SaveManager.DeleteSave(previous); }
                    catch (Exception ex) { Log("Could not remove the previous co-op save: " + ex.Message); }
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
                // From the main menu the game must be entered through the menu's own load path; calling the in-game
                // load there fails with "destination scene is not valid" (seen in the first two-copy test).
                MainMenu menu = UnityEngine.Object.FindObjectOfType<MainMenu>();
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

        // ---------------------------------------------------------------- test bot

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
            if (!InGame) return "fail: not in a game";
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            Game game = Game.Instance;

            if (w[0] == "pause") { game.IsPaused = true; return "ok: paused"; }
            if (w[0] == "unpause") { game.IsPaused = false; return "ok: unpaused"; }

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

            if (w.Length < 2) return "fail: '" + w[0] + "' needs a party member";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            if (session.Mode != SessionMode.Offline && session.OwnerOf(HostId(unit)) != session.LocalId) return "fail: " + unit.CharacterName + " does not belong to this player";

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
                case "attack":
                {
                    UnitEntityData enemy = Nearest(unit, u => !u.Descriptor.State.IsDead && unit.IsEnemy(u), 40f);
                    if (enemy == null) return "fail: no living enemy within 40 m of " + unit.CharacterName;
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
    }
}
