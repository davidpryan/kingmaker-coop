using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Harmony12;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.RuleSystem;
using Kingmaker.RuleSystem.Rules;
using Kingmaker.RuleSystem.Rules.Damage;
using Kingmaker.UnitLogic.Commands;
using Kingmaker.UnitLogic.Commands.Base;
using KingmakerCoop.Net;
using UnityEngine;
using UnityModManagerNet;

namespace KingmakerCoop
{
    [EnableReloading]
    public static class Main
    {
        public const string ModTag = "KingmakerCoop";

        static UnityModManager.ModEntry _mod;
        static GameBridge _bridge;
        internal static GameBridge Bridge { get { return _bridge; } }
        static bool _saveFolderDone;
        static Session _session;
        static TestBot _bot;
        static bool _enabled;
        static readonly List<string> _hookErrors = new List<string>();
        static int _hooksInstalled, _hooksWanted;
        static HarmonyInstance _harmony;
        static string _markerNote = "";

        static string _name = "Player";
        static string _address = "127.0.0.1";
        static string _port = Protocol.DefaultPort.ToString();
        static string _lobbyText = "";

        // Steam is optional and may come up late: the game starts it some time after mods load.
        enum SteamState { Waiting, Ready, Unavailable }
        static SteamState _steam = SteamState.Waiting;
        static string _steamProblem = "";
        static float _steamRetryTimer, _steamWaited;
        const float SteamRetrySeconds = 2f, SteamGiveUpSeconds = 180f;
        static List<KeyValuePair<ulong, string>> _friends;
        static float _friendsAge;

        // Entry point named in Info.json.
        static bool Load(UnityModManager.ModEntry modEntry)
        {
            _mod = modEntry;
            GameBridge.ModId = modEntry.Info.Id;
            GameBridge.LogFolder = System.IO.Path.Combine(modEntry.Path, "logs");
            _bridge = new GameBridge(text => modEntry.Logger.Log(text));
            _session = new Session(_bridge);
            _bridge.Session = _session;
            _saveFolderDone = false; GameBridge.SaveFolderOverride = null;
            _bot = new TestBot(modEntry.Path, () =>
            {
                // The mod manager's Reload is not public; it is the same call its own Reload button makes.
                MethodInfo reload = modEntry.GetType().GetMethod("Reload", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (reload != null) reload.Invoke(modEntry, null);
                else modEntry.Logger.Log("Cannot reload: the mod manager has no Reload method");
            }, _session, _bridge);
            _enabled = true;

            // Each hook is installed on its own, so one wrong name does not take the others down,
            // and the window shows how many of them took.
            _hookErrors.Clear(); _hooksInstalled = 0; _hooksWanted = 0;
            HarmonyInstance harmony = _harmony = HarmonyInstance.Create(modEntry.Info.Id);
            // The game's public Run(cmd) only forwards to an internal Run(cmd, fromQueue, doNotClearQueue), which is
            // also what starts queued orders. Hooking the inner one catches both; the outer one is the fallback.
            if (!Hook(harmony, "unit orders, inner", typeof(UnitCommands), "Run", new[] { typeof(UnitCommand), typeof(bool), typeof(bool) }, "RunPrefix", true))
                Hook(harmony, "unit orders (co-op cannot work without this)", typeof(UnitCommands), "Run", new[] { typeof(UnitCommand) }, "RunPrefix");
            Hook(harmony, "damage (clients will apply their own damage)", typeof(RuleDealDamage), "OnTrigger", new[] { typeof(RulebookEventContext) }, "OutcomePrefix");
            Hook(harmony, "healing (clients will apply their own healing)", typeof(RuleHealDamage), "OnTrigger", new[] { typeof(RulebookEventContext) }, "OutcomePrefix");
            var dialogs = typeof(Kingmaker.Controllers.Dialog.DialogController);
            Hook(harmony, "conversation start (conversations will not be shared)", dialogs, "StartDialog", new[] { typeof(Kingmaker.DialogSystem.Blueprints.BlueprintDialog), typeof(UnitEntityData), typeof(UnitEntityData), typeof(Kingmaker.View.MapObjects.MapObjectView), typeof(Kingmaker.Localization.LocalizedString) }, "DialogStartPrefix");
            Hook(harmony, "conversation begins", dialogs, "StartScheduledDialogImmediately", new Type[0], "NothingPrefix", false, "DialogBeganPostfix");
            Hook(harmony, "conversation answers (conversations will not be shared)", dialogs, "SelectAnswer", new[] { typeof(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer), typeof(UnitEntityData) }, "DialogAnswerPrefix");
            Hook(harmony, "conversation end", dialogs, "StopDialog", new Type[0], "DialogStopPrefix");
            Hook(harmony, "skill checks in conversations", typeof(Kingmaker.RuleSystem.Rules.RuleSkillCheck), "OnTrigger", new[] { typeof(RulebookEventContext) }, "SkillCheckPrefix", false, "SkillCheckPostfix");
            Hook(harmony, "vendor deals (a client's purchases will not reach the host)", typeof(Kingmaker.Items.VendorLogic), "Deal", new Type[0], "DealPrefix");
            var saves = typeof(Kingmaker.EntitySystem.Persistence.SaveManager);
            Hook(harmony, "save folder, list refresh", saves, "UpdateSaveListAsync", new Type[0], "NothingPrefix", true, "SaveListFix");
            Hook(harmony, "save folder, list task", saves, "UpdateSaveListTask", new Type[0], "SaveListFix", true);
            Hook(harmony, "save folder, new saves", saves, "PrepareSave", new[] { typeof(Kingmaker.EntitySystem.Persistence.SaveInfo) }, "NothingPrefix", true, "NewSaveFix");
            Hook(harmony, "rests (clients will keep used spells after the host rests)", typeof(Kingmaker.Controllers.Rest.RestController), "ApplyRest", new[] { typeof(Kingmaker.UnitLogic.UnitDescriptor) }, "NothingPrefix", false, "RestPostfix");
#if !COOP_STUBS
            // LevelUpController.Commit() is the level-up window's "done" (CharacterBuildController.Commit calls it).
            // Prefix: Commit's ApplyLevelup empties LevelUpActions, so the plan must be read before it runs.
            Hook(harmony, "level-ups (a client's level-up will be replaced by the host's save)", typeof(Kingmaker.UnitLogic.Class.LevelUp.LevelUpController), "Commit", new Type[0], "LevelUpCommitPrefix", false, "LevelUpCommitPostfix");
#endif

            modEntry.Logger.Log("Hooks installed: " + _hooksInstalled + " of " + _hooksWanted);
            try { _bridge.LogEnvironment(modEntry.Info.Version); _bridge.Log("Hooks installed: " + _hooksInstalled + " of " + _hooksWanted); }
            catch (Exception ex) { modEntry.Logger.Log("Could not write the environment to the log: " + ex.Message); }

            TrySteam();

            modEntry.OnToggle = OnToggle;
            modEntry.OnUpdate = OnUpdate;
            modEntry.OnGUI = OnGUI;
            modEntry.OnUnload = OnUnload;
            return true;
        }

        /// <summary>
        /// Lets Unity Mod Manager's Reload button swap in a new build without restarting the game:
        /// leave any session and take every hook back out, so the new copy starts clean.
        /// </summary>
        static bool OnUnload(UnityModManager.ModEntry modEntry)
        {
            try
            {
                _bridge.Log("Unloading for a reload");
                _session.Stop();
                if (_harmony != null) _harmony.UnpatchAll(modEntry.Info.Id);
            }
            catch (Exception ex) { modEntry.Logger.Log("Unload failed: " + ex); }
            _enabled = false;
            return true;
        }

        static bool Hook(HarmonyInstance harmony, string label, Type type, string method, Type[] args, string prefix, bool quietIfMissing = false, string postfix = null)
        {
            if (!quietIfMissing) _hooksWanted++;
            try
            {
                // Always name the parameter types: a lookup by name alone throws on an overloaded method.
                MethodInfo original = AccessTools.Method(type, method, args);
                if (original == null) throw new MissingMethodException(type.Name + "." + method + " not found");
                MethodInfo patch = typeof(Hooks).GetMethod(prefix, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                MethodInfo after = postfix == null ? null : typeof(Hooks).GetMethod(postfix, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                harmony.Patch(original, prefix: new HarmonyMethod(patch), postfix: after == null ? null : new HarmonyMethod(after));
                if (quietIfMissing) _hooksWanted++;
                _hooksInstalled++;
                return true;
            }
            catch (Exception ex)
            {
                _mod.Logger.Log("Hook failed - " + label + ": " + ex);
                if (!quietIfMissing) _hookErrors.Add(label + ": " + ex.Message);
                return false;
            }
        }

        static void TrySteam()
        {
            try
            {
                SteamGlue.Install();
                _steam = SteamState.Ready;
                _name = SteamGlue.Name();
                if (_bridge != null) _bridge.Log("Steam: signed in as '" + _name + "' after " + _steamWaited.ToString("0") + " s; invites available");
            }
            catch (InvalidOperationException)
            {
                // Steam is not up yet. Checking once at start-up is not enough; keep trying for a while.
                if (_steamWaited >= SteamGiveUpSeconds) SteamFailed("Steam did not start");
            }
            catch (Exception ex)
            {
                SteamFailed(ex.GetType().Name);
                _mod.Logger.Log("Steam invites unavailable: " + ex.Message);
            }
        }

        static void SteamFailed(string why)
        {
            _steam = SteamState.Unavailable;
            _steamProblem = why;
            if (_bridge != null) _bridge.Log("Steam: not available (" + why + "); direct connection only");
        }

        static bool OnToggle(UnityModManager.ModEntry modEntry, bool value)
        {
            _enabled = value;
            if (!value) _session.Stop();
            return true;
        }

        static void OnUpdate(UnityModManager.ModEntry modEntry, float dt)
        {
            // The mod manager passes game time, which stands still while the game is paused. The session's timers
            // (corrections, state checks, the test bot's waits) must keep running then, so use real time.
            dt = Math.Min(UnityEngine.Time.unscaledDeltaTime, 1f);

            if (!_enabled) return;

            if (_steam == SteamState.Waiting)
            {
                _steamRetryTimer += dt; _steamWaited += dt;
                if (_steamRetryTimer >= SteamRetrySeconds) { _steamRetryTimer = 0; TrySteam(); }
            }
            else if (_steam == SteamState.Ready)
            {
                // Accepting a Steam invite or pressing "Join Game" lands here, also when it started the game.
                try { SteamGlue.JoinIfInvited(_session, _name); }
                catch (Exception ex) { SteamFailed(ex.GetType().Name); modEntry.Logger.Log("Steam invite handling failed: " + ex); }
            }

            try { _session.Update(dt); }
            catch (Exception ex) { _bridge.Log("Update failed: " + ex); }
            try { _bridge.Tick(dt, _session); }
            catch (Exception ex) { modEntry.Logger.Log("Diagnostics failed: " + ex.Message); }
            if (!_saveFolderDone && Kingmaker.Game.Instance != null && Kingmaker.Game.Instance.SaveManager != null)
            {
                // Mods/KingmakerCoop/savefolder.txt names a folder for this copy's saves (relative to the game's folder,
                // or absolute). Meant for a test copy, so it stops writing into the real saves.
                _saveFolderDone = true;
                try
                {
                    string file = System.IO.Path.Combine(modEntry.Path, "savefolder.txt");
                    if (System.IO.File.Exists(file))
                    {
                        string wanted = System.IO.File.ReadAllText(file).Trim();
                        if (wanted.Length > 0)
                        {
                            string gameFolder = System.IO.Path.GetFullPath(System.IO.Path.Combine(modEntry.Path, "..", ".."));
                            string folder = System.IO.Path.IsPathRooted(wanted) ? wanted : System.IO.Path.Combine(gameFolder, wanted);
                            string usual = Kingmaker.Game.Instance.SaveManager.SavePath;
                            _bridge.Log("Save folder: " + _bridge.UseSaveFolder(folder, usual));
                        }
                    }
                }
                catch (Exception ex) { _bridge.Log("Could not switch the save folder: " + ex.Message); }
            }
            try { _bot.Tick(dt); }
            catch (Exception ex) { modEntry.Logger.Log("Test bot failed: " + ex.Message); }
        }

        /// <summary>True when this machine must leave damage and healing to the host.</summary>
        internal static bool HostDecidesOutcomes
        {
            get { return _enabled && _session != null && _session.HostDecidesOutcomes; }
        }

        /// <summary>Used by the Harmony hook. Returns false to cancel an order on this machine.</summary>
        internal static bool AllowLocalRun(UnitCommands commands, UnitCommand cmd)
        {
            if (!_enabled || _session == null) return true;
            try { return _bridge.OnLocalRun(_session, commands, cmd); }
            catch (Exception ex)
            {
                _bridge.Log("Order hook failed: " + ex);
                return true;
            }
        }

        // ---------------------------------------------------------------- mod manager window (Ctrl+F10)

        static void OnGUI(UnityModManager.ModEntry modEntry)
        {
            foreach (string error in _hookErrors)
                GUILayout.Label("WARNING: hook failed - " + error);
            if (_hooksInstalled == 0)
                GUILayout.Label("WARNING: no game hooks could be installed. The mod does not match this game version and will do nothing.");

            GUILayout.Label("Status: " + _session.Status + "   (hooks " + _hooksInstalled + "/" + _hooksWanted + ")");
            if (_bot != null && _bot.Enabled) GUILayout.Label("Test bot enabled (autotest/enable.txt): " + (_bot.Status == "" ? "waiting for autotest/run.txt" : _bot.Status));

            // For testing: drop a numbered line in this copy's log, so "after marker 3 I looted the chest" can be matched up.
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Mark this moment in the log", GUILayout.Width(240))) _markerNote = "Marker " + _session.AddMarker() + " written";
            GUILayout.Label(_markerNote);
            GUILayout.EndHorizontal();

            if (_session.Mode == SessionMode.Offline) { OfflineGUI(modEntry); return; }

            if (GUILayout.Button(_session.Mode == SessionMode.Host ? "Stop hosting" : "Leave", GUILayout.Width(140)))
            {
                _session.Stop();
                return;
            }

            foreach (string warning in _session.Warnings) GUILayout.Label("WARNING: " + warning);
            if (_session.AreaMismatch)
                GUILayout.Label("WARNING: the host is in '" + _session.HostArea + "' but you are somewhere else. Load the host's save.");

            if (_session.Mode == SessionMode.Host) SteamHostGUI(modEntry);

            // ---- saves
            if (_session.Mode == SessionMode.Host)
            {
                _session.AutoSendSaves = GUILayout.Toggle(_session.AutoSendSaves, " Send my save automatically (when someone joins, after travel, rest and level-ups)");
                if (GUILayout.Button("Send my newest save to everyone now", GUILayout.Width(300))) _session.SendLatestSave();
            }
            else
            {
                _session.AutoLoadSaves = GUILayout.Toggle(_session.AutoLoadSaves, " Load the host's saves automatically");
                if (GUILayout.Button("Out of step? Ask the host for a fresh save", GUILayout.Width(300))) _session.RequestResync();
            }
            if (!string.IsNullOrEmpty(_session.SaveNotice)) GUILayout.Label(_session.SaveNotice);

            // ---- what is shared live
            _session.SyncBelongings = GUILayout.Toggle(_session.SyncBelongings, " Share inventory, gold, experience and equipment live (same setting on every machine)");
            GameBridge.SyncBuffs = GUILayout.Toggle(GameBridge.SyncBuffs, " Copy the host's buffs and conditions (same setting on every machine)");

            GUILayout.Label("Players:");
            foreach (PlayerInfo p in _session.Players)
                GUILayout.Label("  " + p.Name + (p.Id == _session.LocalId ? " (you)" : "") + (p.Id == Session.HostId ? " [host]" : ""));

            GUILayout.Label(_session.Mode == SessionMode.Host ? "Party (click a name to hand the character to the next player):" : "Party:");
            foreach (PartySlot slot in _session.Party)
            {
                int owner = _session.OwnerOf(slot.UnitId);
                GUILayout.BeginHorizontal();
                GUILayout.Label("  " + slot.Name, GUILayout.Width(220));
                if (_session.Mode == SessionMode.Host)
                {
                    if (GUILayout.Button(_session.PlayerName(owner), GUILayout.Width(200)))
                        _session.Assign(slot.UnitId, NextPlayer(owner));
                }
                else
                {
                    GUILayout.Label(_session.PlayerName(owner) + (owner == _session.LocalId ? " (you)" : ""), GUILayout.Width(200));
                }
                GUILayout.EndHorizontal();
            }
        }

        static void OfflineGUI(UnityModManager.ModEntry modEntry)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Your name", GUILayout.Width(110));
            _name = GUILayout.TextField(_name, 24, GUILayout.Width(200));
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Steam", GUILayout.Width(110));
            if (_steam == SteamState.Ready)
            {
                if (GUILayout.Button("Host through Steam (friends only)", GUILayout.Width(260)))
                {
                    try { SteamGlue.Host(_session, _name); }
                    catch (Exception ex) { SteamFailed(ex.GetType().Name); modEntry.Logger.Log("Steam hosting failed: " + ex); }
                }
                GUILayout.Label("To join: accept a friend's invite, or use Join Game on them in your friends list.");
            }
            else if (_steam == SteamState.Waiting) GUILayout.Label("Waiting for the game to start Steam...");
            else GUILayout.Label("Steam invites unavailable (" + _steamProblem + "). Use the address fields below.");
            GUILayout.EndHorizontal();

            if (_steam == SteamState.Ready)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Lobby number", GUILayout.Width(110));
                _lobbyText = GUILayout.TextField(_lobbyText, 24, GUILayout.Width(200));
                if (GUILayout.Button("Join by lobby number", GUILayout.Width(180)))
                {
                    ulong lobby;
                    if (ulong.TryParse(_lobbyText.Trim(), out lobby) && lobby != 0)
                    {
                        try { SteamGlue.Join(_session, _name, lobby); }
                        catch (Exception ex) { SteamFailed(ex.GetType().Name); modEntry.Logger.Log("Steam join failed: " + ex); }
                    }
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label("Direct: port", GUILayout.Width(110));
            _port = GUILayout.TextField(_port, 5, GUILayout.Width(80));
            if (GUILayout.Button("Host a game", GUILayout.Width(140))) _session.StartHost(ParsePort(), _name);
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label("Direct: address", GUILayout.Width(110));
            _address = GUILayout.TextField(_address, 64, GUILayout.Width(200));
            if (GUILayout.Button("Join", GUILayout.Width(140))) _session.Join(_address.Trim(), ParsePort(), _name);
            GUILayout.EndHorizontal();

            GUILayout.Label("The host loads their save first. Everyone else just joins: the host's save is sent and loaded automatically.");
        }

        /// <summary>Invite controls for a host using Steam. P2PTransport itself names no Steam types.</summary>
        static void SteamHostGUI(UnityModManager.ModEntry modEntry)
        {
            var steam = _session.Net as P2PTransport;
            if (steam == null || !steam.LobbyReady) return;
            try
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Invite friends (Steam overlay)", GUILayout.Width(240))) steam.InviteFriends();
                GUILayout.Label("Lobby number " + steam.LobbyId, GUILayout.Width(260));
                if (GUILayout.Button("Copy", GUILayout.Width(70))) GUIUtility.systemCopyBuffer = steam.LobbyId.ToString();
                GUILayout.EndHorizontal();

                // The overlay does not open in every game or on every system, so friends can also be invited from here.
                _friendsAge += Time.unscaledDeltaTime;
                if (_friends == null || _friendsAge > 10f) { _friends = steam.OnlineFriends(); _friendsAge = 0; }
                if (_friends.Count > 0) GUILayout.Label("Or invite a friend who is online:");
                int shown = 0;
                foreach (KeyValuePair<ulong, string> friend in _friends)
                {
                    if (shown++ >= 12) break;
                    if (GUILayout.Button("Invite " + friend.Value, GUILayout.Width(300))) steam.Invite(friend.Key);
                }
            }
            catch (Exception ex) { SteamFailed(ex.GetType().Name); modEntry.Logger.Log("Steam invite failed: " + ex); }
        }

        static int NextPlayer(int current)
        {
            var players = _session.Players;
            int index = players.FindIndex(p => p.Id == current);
            return players.Count == 0 ? Session.HostId : players[(index + 1) % players.Count].Id;
        }

        static int ParsePort()
        {
            int port;
            return int.TryParse(_port, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out port) && port > 0 && port < 65536
                ? port : Protocol.DefaultPort;
        }
    }

    /// <summary>
    /// The only place Main touches Steam types. Each method is kept out of line so that, on a copy of the
    /// game without Steamworks, the failure happens inside the call (where Main catches it) and not
    /// while Main's own methods are being prepared.
    /// </summary>
    static class SteamGlue
    {
#if NO_STEAM
        // Built with -p:NoSteam=true: every Steam feature reports itself as unavailable.
        public static void Install() { throw new NotSupportedException("built without Steam support"); }
        public static string Name() { return "Player"; }
        public static void Host(Session session, string name) { }
        public static void Join(Session session, string name, ulong lobby) { }
        public static void JoinIfInvited(Session session, string name) { }
#else
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Install() { SteamBackend.Install(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static string Name() { return SteamBackend.PersonaName(); }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Host(Session session, string name)
        {
            session.StartHost(P2PTransport.Host(new SteamBackend(), Main.ModTag), name, "Opening a Steam lobby...");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Join(Session session, string name, ulong lobby)
        {
            session.Join(P2PTransport.Join(new SteamBackend(), lobby, Main.ModTag), name, "Joining through Steam...");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void JoinIfInvited(Session session, string name)
        {
            ulong lobby = SteamBackend.TakePendingLobby();
            if (lobby != 0) Join(session, name, lobby);
        }
#endif
    }

    static class Hooks
    {
        /// <summary>
        /// Every order a unit starts goes through UnitCommands.Run. Hooking it lets the mod send orders to
        /// the other players and cancel orders this machine is not allowed to give.
        /// </summary>
        static bool RunPrefix(UnitCommands __instance, UnitCommand cmd)
        {
            return Main.AllowLocalRun(__instance, cmd);
        }

        /// <summary>
        /// On a joined client, damage and healing are skipped: hit points come from the host's corrections,
        /// so each machine's own dice no longer decide who lives.
        /// </summary>
        static bool DialogStartPrefix(Kingmaker.DialogSystem.Blueprints.BlueprintDialog dialog, UnitEntityData initiator, UnitEntityData unit, Kingmaker.View.MapObjects.MapObjectView mapObject)
        {
            try { return Main.Bridge.OnDialogStart(dialog, initiator, unit, mapObject); } catch (Exception ex) { Main.Bridge.Log("Conversation hook failed: " + ex); return true; }
        }

        static bool DialogAnswerPrefix(Kingmaker.DialogSystem.Blueprints.BlueprintAnswer answer, UnitEntityData manualUnitSelection)
        {
            try { return Main.Bridge.OnDialogAnswer(answer, manualUnitSelection); } catch (Exception ex) { Main.Bridge.Log("Answer hook failed: " + ex); return true; }
        }

        static void DialogBeganPostfix()
        {
            try { Main.Bridge.AfterDialogBegan(); } catch (Exception ex) { Main.Bridge.Log("Conversation hook failed: " + ex); }
        }

        static void DialogStopPrefix()
        {
            try { Main.Bridge.OnDialogStop(); } catch (Exception ex) { Main.Bridge.Log("Conversation end hook failed: " + ex); }
        }

        static void SkillCheckPrefix(Kingmaker.RuleSystem.Rules.RuleSkillCheck __instance)
        {
            try { Main.Bridge.BeforeSkillCheck(__instance); } catch (Exception ex) { Main.Bridge.Log("Skill check hook failed: " + ex); }
        }

        static void SkillCheckPostfix(Kingmaker.RuleSystem.Rules.RuleSkillCheck __instance)
        {
            try { Main.Bridge.AfterSkillCheck(__instance); } catch (Exception ex) { Main.Bridge.Log("Skill check hook failed: " + ex); }
        }

#if !COOP_STUBS
        static void LevelUpCommitPrefix(Kingmaker.UnitLogic.Class.LevelUp.LevelUpController __instance)
        {
            try { Main.Bridge.BeforeLevelUpCommit(__instance); } catch (Exception ex) { Main.Bridge.Log("Level-up hook failed: " + ex); }
        }

        static void LevelUpCommitPostfix(Kingmaker.UnitLogic.Class.LevelUp.LevelUpController __instance)
        {
            try { Main.Bridge.AfterLevelUpCommit(__instance); } catch (Exception ex) { Main.Bridge.Log("Level-up hook failed: " + ex); }
        }
#endif

        static void NothingPrefix() { }

        static void NewSaveFix(Kingmaker.EntitySystem.Persistence.SaveInfo save)
        {
            GameBridge.MoveNewSave(save);
        }

        static void SaveListFix(Kingmaker.EntitySystem.Persistence.SaveManager __instance)
        {
            GameBridge.ForceSavePath(__instance);
        }

        static void RestPostfix(Kingmaker.UnitLogic.UnitDescriptor unit)
        {
            try { Main.Bridge.AfterRest(unit); } catch (Exception ex) { Main.Bridge.Log("Rest hook failed: " + ex); }
        }

        static void DealPrefix(Kingmaker.Items.VendorLogic __instance)
        {
            try { Main.Bridge.OnVendorDeal(__instance); } catch (Exception ex) { Main.Bridge.Log("Vendor hook failed: " + ex); }
        }

        static bool OutcomePrefix()
        {
            if (!Main.HostDecidesOutcomes) return true;
            GameBridge.OutcomesSkipped++;
            return false;
        }
    }
}
