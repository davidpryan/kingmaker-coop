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
    // Part of GameBridge: the "confirm" part (see the region comments). Game-facing code lives in src/Game/ and src/Main.cs.
    public partial class GameBridge
    {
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
            EnterWatch(made, name);   // #235: part "enternow" adds it to the area now when paused (and says so)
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
    }
}
