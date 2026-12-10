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
    // Part of GameBridge: the "players" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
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
            _partyAsk.Forget();   // #425: the host's save brings its party; an answer still on its way changes nothing
            MercReset(false);   // #312: the hire's window and request end with the load
            foreach (Hostask.Pending p in _requests.NewEpoch()) Log("Co-op: a load replaced this copy's game; the request about " + p.What + " is dropped (a late answer is ignored)");   // #430 §3.3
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
                Session.HostLoadStarted();   // run 906b: an area change this load makes is not travel (no save from a loading screen)
                return true;
            }
            if (!ClientOwnLoadBlocked()) { OwnlayoutBeforeLoad(); return true; }   // #383: this player's own layout, put back after the load
            NoteBlocked(saveInfo);   // the other prefixes on LoadGame still run (Harmony 2, #19): they ask LoadBlockedHere
            bool stuck = Game.Instance.CurrentMode == GameModeType.GameOver;
            PlayersSay("load", "loading a save of your own is blocked while you are joined (it would put you out of step with the host); asked the host for its current save instead"
                + (saveInfo != null ? " (wanted: '" + saveInfo.Name + "')" : ""));
            LocalRefuseShow("load", "you cannot load a save of your own while joined; the host's current save is loading instead");   // #38
            Session.RequestResync(stuck, false, "load-blocked");
            return false;
        }

        /// <summary>
        /// OnGameLoad's verdict on a joined client, with no side effects (the soak and loaded-save prefixes ask it too, #19):
        /// true when a load of the client's own, made in an area, is cancelled.
        /// </summary>
        public bool ClientOwnLoadBlocked()
        {
            if (!Mirroring || Session.Mode == SessionMode.Host) return false;
            if (!Session.Welcomed || !Session.AutoLoadSaves || Time.realtimeSinceStartup < _playersOwnLoadUntil || !InGame) return false;   // automatic loads off: the player manages saves
            if (UnityEngine.Object.FindObjectOfType<MainMenu>() != null) return false;   // the main menu: as before
            return true;
        }

        // ---------------------------------------------------------------- the party screen

        bool _groupScreenOpen;
        float _hostChosePartyAt = -100f;
        readonly Firstclaim _partyClaim = new Firstclaim(10);   // n-edge A5: host, the party a joined player chose a moment ago
        readonly Partyasktally _partyTally = new Partyasktally();   // the test bot reads it (party-ask-report)
        readonly Partyask _partyAsk = new Partyask();   // #425: the joined copy's party choice is a request to the host
        bool _hostPartyDoneDue;   // host, "partyask": its own party screen was confirmed; send players.party.done next tick
        const float PartyAskSeconds = 10f;

        float _groupScreenCheckedAt = -100f;

        /// <summary>
        /// Whether the party screen is open here. The flag follows GroupManager.Show, but a screen whose object goes away
        /// without Show(false) (an area or mechanics reload while it was open) leaves it true for good, and then repairs
        /// and the host's answers to party asks were refused for the rest of the session ("the party screen is open here").
        /// PC run 2026-12-08 (scene-reload-race:35): the flag said open, no GroupManager object was found. While the flag
        /// says open, the object is looked for at most twice a second (GroupManagerBase.Show(true) activates its own
        /// GameObject, and FindObjectOfType finds only active ones); none found: closed, logged once.
        /// </summary>
        bool GroupScreenOpen
        {
            get
            {
                if (!_groupScreenOpen) return false;
                float now = Time.realtimeSinceStartup;
                if (now - _groupScreenCheckedAt < 0.5f) return true;
                _groupScreenCheckedAt = now;
                if (UnityEngine.Object.FindObjectOfType<Kingmaker.UI.Group.GroupManager>() != null) return true;
                _groupScreenOpen = false;
                _partysel.ScreenClosed();
                Log("Co-op: the party screen was marked open but its object is gone (closed without Show(false)); marked closed");
                return false;
            }
        }

        /// <summary>Hook, postfix on GroupManager.Show(bool state): the party screen opens or closes here.</summary>
        public void AfterGroupScreenShow(bool state)
        {
            _groupScreenOpen = state;
            if (!state) _partysel.ScreenClosed();   // risk S9 (partysel)
            // #310: a story action opens the screen on every copy; the joined player is told the host's pick counts
            if (Partyask.ShowScreenLine(state, Session != null && Session.Mode == SessionMode.Client && IsWelcomedClient, FeatureSwitches.On(FeatureSwitches.PartyAsk)))
                LocalRefuseShow(Partyask.ScreenKey, Partyask.ScreenLine);
        }

        /// <summary>
        /// Hook, prefix on GroupManager.SetGroup(List&lt;UnitReference&gt; newCompanions) (private), the party screen's
        /// confirm, which calls Player.ReInitPartyCharacters. On the world map the screen's own confirm action then
        /// calls GlobalMapRules.ChangePartyOnMap (time passes for the trip to the capital). A client's choice is
        /// made here as before and also sent to the host, which makes the same calls when it can; if it cannot,
        /// it answers with its own party and this copy puts that party back at once (#425, switch "partyundo");
        /// only when that cannot be done does the state check bring the host's save, as it did before.
        /// </summary>
        /// <para>#430 step 2 (opt-in "partyask"): on a joined copy the confirm is cancelled (false: SetGroup does not run;
        /// read from IL: SetGroup only calls Player.ReInitPartyCharacters and SetFakeGroup, which rebuilds the screen's own
        /// lists and runs again in Show; GroupManager.Go still closes the screen and runs its go action). The pick is sent
        /// as a request and the party changes here only when the host's answer or players.party.done comes. On the host,
        /// the confirm sends players.party.done to every copy on the next tick.</para>
        public bool OnPartyChosen(List<Kingmaker.EntitySystem.Entities.UnitReference> newCompanions)
        {
            if (ApplyingRemote || !Mirroring || newCompanions == null || !InGame) return true;
            bool ask = FeatureSwitches.On(FeatureSwitches.PartyAsk);
            if (Session.Mode == SessionMode.Host) { _hostChosePartyAt = Time.realtimeSinceStartup; _partysel.HostConfirmed(); if (ask) _hostPartyDoneDue = true; return true; }   // #447; S9: from a story screen?
            if (!IsWelcomedClient) return true;
            if (ask && _requests.IsPending("party"))
            {
                PlayersSay("party", "party chosen here while the last pick still waits for the host; nothing changed here");
                LocalRefuseShow("party", "your last party pick still waits for the host's answer; nothing changed here");   // #430 §3.4
                return false;
            }
            var v = _partyAsk.MakeAsk(newCompanions.Select(r => r.UniqueId), AreaId, Game.Instance.CurrentMode == GameModeType.GlobalMap);
            if (ask)
            {
                _requestsLive = true;
                v = _requests.Ask("party", "your party pick", Time.realtimeSinceStartup, Session.LagAllowance(PartyAskSeconds, 2, 30), v, "story.party", "story.levels");
                Session.SendGame("players.party", v);
                PlayersSay("party", "party chosen here; asked the host (your party changes here when the host's party comes back)");
                LocalRefuseShow("party", Hostask.AskedLine("your party pick; it changes here when the host's party comes back"));   // #430 §3.4
                return false;
            }
            Session.SendGame("players.party", v);
            PlayersSay("party", "party chosen here; asked the host to take the same party (if it cannot, the host's party is put back)");
            LocalRefuseShow("party", "the host was asked to take the same party; if it cannot, the host's party is put back");   // #38
            return true;
        }

        static UnitEntityData RosterUnit(string id)
        {
            Player player = Game.Instance.Player;
            foreach (UnitEntityData u in player.AllCharacters) if (u != null && u.UniqueId == id) return u;
            foreach (var r in player.RemoteCompanions) if (r.UniqueId == id && r.Value != null) return r.Value;
            foreach (var r in player.PartyCharacters) if (r.UniqueId == id && r.Value != null) return r.Value;
            return null;
        }

        /// <summary>n-edge A5: the same party in any order is the same choice.</summary>
        static string PartyClaimKey(string ids)
        {
            var list = (ids ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            list.Sort(StringComparer.Ordinal);
            return string.Join(",", list.ToArray());
        }

        void ApplyPartyAsk(Dictionary<string, string> v, int fromPlayer)
        {
            Player player = Game.Instance.Player;
            GameModeType mode = Game.Instance.CurrentMode;
            string why = null;
            var wanted = new List<Kingmaker.EntitySystem.Entities.UnitReference>();
            if (GroupScreenOpen) why = "the host has the party screen open itself";
            else if (Time.realtimeSinceStartup - _hostChosePartyAt < 30f) why = "the host chose the party itself moments ago";
            else if (_partyClaim.Refuses(PartyClaimKey(Value(v, "ids")), fromPlayer, Time.realtimeSinceStartup, claimer => Session.Players.Any(pl => pl.Id == claimer))) why = _partyClaim.Who + " chose the party moments ago";   // n-edge A5; dropasks: not for a player who has left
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
                _partyTally.Note("host-refused", why);
                Log("Co-op: party chosen by " + Session.PlayerName(fromPlayer) + " not taken: " + why + "; the host's party is sent back to them");
                Session.SendGameTo(fromPlayer, "players.party.answer", Partyask.MakeAnswerFor(v, why, player.PartyCharacters.Select(r => r.UniqueId), fromPlayer));   // #425: with the host's party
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
            _partyClaim.Took(PartyClaimKey(Value(v, "ids")), null, fromPlayer, Session.PlayerName(fromPlayer), Time.realtimeSinceStartup);   // n-edge A5
            _partyTally.Note("host-took", null);
            Log("Co-op: party chosen by " + Session.PlayerName(fromPlayer) + " taken: " + string.Join(", ", player.Party.Select(u => u.CharacterName).ToArray()));
            Session.SendGameTo(fromPlayer, "players.party.answer", Partyask.MakeAnswerFor(v, null, null, fromPlayer));
            if (FeatureSwitches.On(FeatureSwitches.PartyAsk)) SendPartyDone("taken from " + Session.PlayerName(fromPlayer));   // #447: every other copy too
        }

        /// <summary>#430 step 2, #447: host: its party now, to every copy (a target state, numbered per key).</summary>
        void SendPartyDone(string why)
        {
            _hostPartyDoneDue = false; _requestsLive = true;
            _partyTally.Note("done-sent", null);
            var ids = Game.Instance.Player.PartyCharacters.Select(r => r.UniqueId).ToList();
            Session.SendGame("players.party.done", _requests.MakeDone("party", _partysel.MarkDone(Partyask.MakeDone(ids), PartyselOn)));   // S9: marked when from a story screen
            Log("Co-op: the host's party sent to every copy (" + why + "): " + ids.Count + " characters");
        }

        /// <summary>
        /// #430 step 2: put a party the host says is its own on this copy (its .done, a taken pick, a refusal's list)
        /// with the game's own Player.ReInitPartyCharacters, only when it differs and this copy has every character.
        /// </summary>
        void ApplyHostParty(string ids, string why)
        {
            Player player = Game.Instance.Player;
            Partyask.Plan plan = Partyask.TargetPlan(ids, player.PartyCharacters.Select(r => r.UniqueId), id => RosterUnit(id) != null, why);
            if (plan.Step == Partyask.Step.LeaveToCheck) { Log("Co-op: the host's party could not be put on this copy (" + plan.Why + "); the state check decides"); return; }
            if (plan.Step != Partyask.Step.Restore) return;
            var wanted = new List<Kingmaker.EntitySystem.Entities.UnitReference>();
            foreach (string id in plan.Ids) wanted.Add(RosterUnit(id));
            ApplyingRemote = true;
            try { player.ReInitPartyCharacters(wanted); }
            finally { ApplyingRemote = false; }
            Log("Co-op: the host's party is on this copy now (" + why + "): " + string.Join(", ", player.Party.Select(u => u.CharacterName).ToArray()));
        }

        /// <summary>#430 step 2: the host's answer to a "partyask" request. Nothing changed here when it was asked.</summary>
        void PartyRequestAnswer(Dictionary<string, string> v)
        {
            Hostask.Outcome o = _requests.OnAnswer(v);
            if (o.Verdict == Hostask.Verdict.Ignored) { Log("Co-op: an answer about a party pick is ignored: " + o.Why); return; }
            List<string> asked = _partyAsk.AskedIds;
            _partyAsk.Forget();
            _partyTally.Note(o.Verdict == Hostask.Verdict.Taken ? "answer-taken" : "answer-refused", o.Verdict == Hostask.Verdict.Taken ? null : o.Why);
            if (o.Verdict == Hostask.Verdict.Taken) { ApplyHostParty(Partyask.JoinIds(asked), "the host took your pick"); return; }
            Log("Co-op: the host did not take your party pick: " + o.Why + "; nothing was changed here");
            LocalRefuseShow("party", o.Line, LocalRefusals.DefaultSeconds, false);   // #430 §3.5
            ApplyHostParty(Value(v, "party"), "the host's party, with its refusal");   // normally the same already
        }

        /// <summary>#430 step 2: joined copy, each tick: requests the host has not answered in time are dropped (nothing changed here).</summary>
        void RequestsTick(Session session)
        {
            if (session.Mode != SessionMode.Client || _requests.Count == 0) return;
            if (session.HostLoading) _requests.KeepWaiting(Time.realtimeSinceStartup, Hostask.HeldSeconds);   // run D: the host cannot answer while it loads
            foreach (Hostask.Pending p in _requests.Expire(Time.realtimeSinceStartup))
            {
                if (p.Key == "party") _partyAsk.Forget();
                if (p.Key == Mercask.RequestKey) _mercClient.Reset();   // #312
                Log("Co-op: the host did not answer the request about " + p.What + " in time; nothing was changed here");
                LocalRefuseShow(p.Key, Hostask.NoAnswerLine(p.What), LocalRefusals.DefaultSeconds, false);   // #430 §3.6
            }
        }

        /// <summary>
        /// #425: the host's answer to this copy's party choice. A refusal carries the host's party list; this copy
        /// puts it back at once (the game's own Player.ReInitPartyCharacters, as the host does for a taken choice),
        /// so story.party and story.levels match again without a whole save. A world-map choice has also moved this
        /// copy's clock (GlobalMapRules.ChangePartyOnMap); that is not undone here and the state check still sees it.
        /// </summary>
        void ApplyPartyAnswer(Dictionary<string, string> v)
        {
            if (!Partyask.ForMe(v, Session.LocalId)) return;   // #430: the answer to another joined copy
            Log("Co-op: the host answered your party choice: " + Value(v, "result"));
            if (v.ContainsKey(Hostask.KeyField) && FeatureSwitches.On(FeatureSwitches.PartyAsk)) { PartyRequestAnswer(v); return; }
            if (!FeatureSwitches.On(FeatureSwitches.PartyUndo)) { _partyAsk.Forget(); return; }
            Player player = Game.Instance.Player;
            Partyask.Plan plan = _partyAsk.OnAnswer(v, player.PartyCharacters.Select(r => r.UniqueId), id => RosterUnit(id) != null);
            // Full suite 2026-12-09 (party-change): the bot's party-ask-report shows this path too, with what this copy did.
            bool refused = Partyask.IsRefusal(v);
            _partyTally.Note(refused ? "answer-refused" : "answer-taken", refused ? Value(v, "result") + " (here: " + (plan.Step == Partyask.Step.Restore ? "putting the host's party back" : plan.Why) + ")" : null);
            if (plan.Step == Partyask.Step.LeaveToCheck)
            {
                Log("Co-op: the host's party could not be put back here (" + plan.Why + "); the state check will bring the host's save");
                return;
            }
            if (plan.Step != Partyask.Step.Restore) return;
            var wanted = new List<Kingmaker.EntitySystem.Entities.UnitReference>();
            foreach (string id in plan.Ids) wanted.Add(RosterUnit(id));
            ApplyingRemote = true;
            try { player.ReInitPartyCharacters(wanted); }
            finally { ApplyingRemote = false; }
            Log("Co-op: the host's party is back here: " + string.Join(", ", player.Party.Select(u => u.CharacterName).ToArray()));
            LocalRefuseShow("party", "the host did not take your party (" + Value(v, "result") + "); the host's party is back");   // #38
        }

        // ---------------------------------------------------------------- mercenaries, dismissing, respec

        /// <summary>Hook, prefix on GroupManagerBase.DismissCompanion(UnitReference unitReference). False cancels it.</summary>
        public bool OnDismissCompanion(Kingmaker.EntitySystem.Entities.UnitReference unitReference)
        {
            if (ApplyingRemote || !IsWelcomedClient) return true;
            UnitEntityData unit = unitReference.Value;
            PlayersSay("dismiss", "dismissing " + (unit != null ? unit.CharacterName : "a companion") + " is up to the host in co-op (it is for good); nothing was changed here");
            LocalRefuseShow("dismiss", "only the host can dismiss a companion; nothing was changed");   // #38
            return false;
        }

        /// <summary>Hook, prefix on Player.CreateCustomCompanion(successCallback, xp, importable): a mercenary's
        /// character creation, started by a conversation that runs on every copy. Only the host's copy creates it.</summary>
        public bool OnCreateCustomCompanion(Action successCallback, int? xp, bool importable)
        {
            bool? merc = MercOnHire(successCallback, xp, importable);   // #312, switch "mercask" (GameBridge.Mercask.cs)
            if (merc.HasValue) return merc.Value;
            if (ApplyingRemote || !IsWelcomedClient) return true;
            PlayersSay("mercenary", "the host creates the new mercenary; it reaches you with the host's save afterwards");
            LocalRefuseShow("mercenary", "the host creates the new mercenary; it reaches you with the host's save");   // #38
            return false;
        }

        /// <summary>Hook, prefix on Player.RespecCompanion(UnitEntityData unit, Action successCallback). The window
        /// has already closed (CharSelectWindow.OnButtonOk closes it first), so cancelling leaves nothing open.</summary>
        public bool OnRespecCompanion(UnitEntityData unit)
        {
            if (ApplyingRemote || !IsWelcomedClient) return true;
            PlayersSay("respec", "rebuilding " + (unit != null ? unit.CharacterName : "a character") + " is done on the host in co-op; ask the host to do it, the result reaches you with its save");
            LocalRefuseShow("respec", "only the host can rebuild a character; ask the host to do it");   // #38
            return false;
        }

        /// <summary>From BeforeLevelUpCommit: character creation or a respec was confirmed here.</summary>
        void PlayersAfterRebuild(string name)
        {
            if (Session.Mode != SessionMode.Host) return;
            Session.RequestHandoff(name + " was created or rebuilt");
        }

        // ---------------------------------------------------------------- the stealth button

        static readonly System.Reflection.MethodInfo StealthSetter = HookcheckTry(() => typeof(Kingmaker.UI.ActionBar.StealthSwitchButton).GetMethod("SetStealthEnabled",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public));   // by name: null-safe (hookcheck)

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
                    LocalRefuseShow("stealth-" + HostId(unit), unit.CharacterName + " is " + Session.PlayerName(Session.OwnerOf(HostId(unit))) + "'s character: only they can change their stealth");   // #38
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
        /// <summary>Lesson 1 (src/Backstop.cs): the owner's weapon sets go out again every 30 s and when a player came in,
        /// so a copy that missed a change, or a player who joined after it, does not keep the other set in hand.</summary>
        readonly Backstop _weaponSetBackstop = new Backstop(30);

        void WeaponSetTick(float dt)
        {
            _weaponSetTimer += dt;
            if (_weaponSetTimer < 0.5f) return;
            _weaponSetTimer = 0;
            if (_weaponSetBackstop.Due(Time.realtimeSinceStartup, Session.ResendPoint)) _sentWeaponSet.Clear();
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
            LocalRefuseShow("drop", "items cannot be dropped on the ground by a joined player; it stays in the inventory");   // #38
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
            Session.SendGameTo(fromPlayer, "exit.answer", new Dictionary<string, string> { { "result", "fail: " + why + "; click the exit again when it is over" }, { "loot", "0" } });
            return true;
        }

        // ---------------------------------------------------------------- tick and messages

        float _playersLastTick = -1f;

        void PlayersTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline)
            {
                _sentWeaponSet.Clear(); _wantedWeaponSet.Clear(); _hostLoadPending = false; _playersLastTick = -1f;
                if (_requestsLive) { _requests.Clear(); _requestsLive = false; _hostPartyDoneDue = false; }   // #430: a new session starts with nothing pending
                if (_mercBook.Count > 0 || _mercClient.WindowOpen || _mercClient.Asked) MercReset(true);   // #312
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
                    session.HostLoadedSave("the host loaded a save");   // run 906b: not travel, a fresh save for everyone
                }
            }
            if (session.PendingRequestTouches == null) session.PendingRequestTouches = _requests.Touches;   // #430: not compared while asked
            RequestsTick(session);   // #430
            if (session.Mode == SessionMode.Client) PartyselTick();   // risk S9
            if (!inGame) return;
            if (session.Mode == SessionMode.Host && _hostPartyDoneDue) SendPartyDone("the host's party screen");   // #447
            if (session.Mode == SessionMode.Client && !session.Welcomed) return;
            WeaponSetTick(dt);
        }

        bool OnPlayersMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (!topic.StartsWith("players.", StringComparison.Ordinal)) return false;
            if (!InGame && topic == "players.party" && Session.Mode == SessionMode.Host)
            {
                // #446: never dropped without a word; the joined copy waits for this answer
                _partyTally.Note("host-refused", "the host is not in a game");
                Log("Co-op: party chosen by " + Session.PlayerName(fromPlayer) + " not taken: the host is not in a game");
                Session.SendGameTo(fromPlayer, "players.party.answer", Partyask.MakeAnswerFor(v, "the host is not in a game (loading or in the menu); try again", null, fromPlayer));
                return true;
            }
            if (!InGame) return true;
            switch (topic)
            {
                case "players.party":
                    if (Session.Mode == SessionMode.Host) ApplyPartyAsk(v, fromPlayer);
                    break;
                case "players.party.answer":
                    if (Session.Mode == SessionMode.Client) ApplyPartyAnswer(v);
                    break;
                case "players.party.done":   // #430 step 2, #447: the host's party after any change
                    if (Session.Mode == SessionMode.Client && FeatureSwitches.On(FeatureSwitches.PartyAsk) && _requests.TakeDone(v)) { _requestsLive = true; _partyTally.Note("done-applied", null); ApplyHostParty(Value(v, "party"), "the host's party changed"); PartyselAfterDone(v); }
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

    }
}
