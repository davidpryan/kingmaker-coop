using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.UnitLogic;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "levelcheck" part (#430 step 3, switch "levelcheck"). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // The owner's choice for level-ups (option c): a joined player's level-up applies at once on their copy and the host
    // confirms it, as before. New: before the level-up window opens on a joined copy, the cases the host would refuse
    // (GameBridge.OnLevelUpAsked) are checked here and the window is not opened, with one line, before any choice is made.
    // Rules in src/Levelcheck.cs.
    //
    // Hook: prefix on CharacterBuildController.HandleLevelUpStart(UnitDescriptor unit, JToken unitJson, Action onSuccess,
    // CharBuildMode mode), the event handler that opens the window (raised by the portrait's level-up button and by
    // CharacterBuildController.Commit for the next level). Read from IL (2.1.7b): it returns at once when
    // LevelUpController.CanLevelUp(unit) is false, else calls LevelUpController.Start and Show(true); returning false
    // here is the same as the game's own "cannot level up". Only mode LevelUp is checked (character creation and respec
    // have their own refusals). Host figures: its state summary (party.<who>.level/.dead), its latest unit snapshot (InCombat
    // per unit: this character or a party member in combat; a fight elsewhere in the area is no reason) and its
    // per-character experience (party.xp, #432). The XP table: BlueprintRoot.Progression.XPTable.GetBonus(level).
    public partial class GameBridge
    {
        int _levelcheckRefused;
        /// <summary>The host's experience per host unit id from its party.xp lines (#432), kept for the level-up check.</summary>
        readonly Dictionary<string, int> _hostXp = new Dictionary<string, int>();

        /// <summary>Joined copy: remember the host's per-character experience (called for each party.xp line).</summary>
        void LevelcheckNoteXp(Dictionary<string, string> v)
        {
            foreach (var kv in v) { int xp; if (Partyxp.TryParse(kv.Value, out xp)) _hostXp[kv.Key] = xp; }
        }

#if !COOP_STUBS
        /// <summary>Hook, prefix on CharacterBuildController.HandleLevelUpStart. False: the window is not opened.</summary>
        public bool BeforeLevelUpWindow(UnitDescriptor unit, Kingmaker.UnitLogic.Class.LevelUp.LevelUpState.CharBuildMode mode)
        {
            if (ApplyingRemote || !Mirroring || unit == null || unit.Unit == null || !IsWelcomedClient || !InGame) return true;
            bool respec = mode == Kingmaker.UnitLogic.Class.LevelUp.LevelUpState.CharBuildMode.Respec;
            if (mode != Kingmaker.UnitLogic.Class.LevelUp.LevelUpState.CharBuildMode.LevelUp && !respec) return true;
            if (!FeatureSwitches.On(FeatureSwitches.LevelCheck)) return true;
            Levelcheck.Facts f = LevelcheckFacts(unit.Unit);
            string why = respec ? Levelcheck.RespecWhy(f) : Levelcheck.Why(f);   // a respec only has the owner rule
            if (why == null) return true;
            _levelcheckRefused++;
            Log("Co-op: " + (respec ? "respec" : "level-up") + " window for " + unit.CharacterName + " not opened: " + why);
            LocalRefuseShow("levelup-check", Levelcheck.Line(unit.CharacterName, why));
            return false;
        }

        Levelcheck.Facts LevelcheckFacts(UnitEntityData unit)
        {
            UnitDescriptor d = unit.Descriptor;
            string id = HostId(unit);
            int owner = Session.OwnerOf(id);
            var f = new Levelcheck.Facts
            {
                Name = unit.CharacterName, Owner = owner, LocalId = Session.LocalId, OwnerName = Session.PlayerName(owner),
                CombatHere = Game.Instance.Player.IsInCombat, DeadHere = d.State.IsDead, LevelHere = d.Progression.CharacterLevel,
            };
            Dictionary<string, string> host = Session.LastHostDigest;
            if (host != null)
            {
                string who = LevelcheckWho(unit), s;
                if (who != null)
                {
                    if (host.TryGetValue("party." + who + ".level", out s)) f.HostLevel = s;
                    if (host.TryGetValue("party." + who + ".dead", out s)) f.HostDead = s;
                }
            }
            // Only this character and the party: the host's units.inCombat counts every fighting unit in the area.
            var partyIds = new HashSet<string>(Game.Instance.Player.ControllableCharacters.Select(u => HostId(u)));
            Levelcheck.HostCombat(AuditHostUnits(), id, partyIds, out f.HostUnitInCombat, out f.HostPartyInCombat);
            int xp;
            if (FeatureSwitches.On(FeatureSwitches.PartyXp) && Partyxp.HostSends(_partyxpHeardAt, Time.realtimeSinceStartup) && _hostXp.TryGetValue(id, out xp)) f.HostXp = xp;
            try
            {
                var table = Game.Instance.BlueprintRoot.Progression.XPTable;
                if (table != null && f.LevelHere < 20) f.XpNeeded = table.GetBonus(f.LevelHere + 1);
            }
            catch (Exception) { f.XpNeeded = -1; }
            return f;
        }

        /// <summary>Bot action: level-check &lt;member&gt; [open|refused]. What the check before the level-up window says
        /// for this member now; with open/refused, ok only when it says that.</summary>
        string LevelcheckBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "level-check") return null;
            if (w.Length < 2) return "fail: level-check <member> [open|refused]";
            if (session == null || session.Mode != SessionMode.Client) return "fail: only a joined copy checks before the level-up window";
            if (!InGame) return "fail: not in a game";
            UnitEntityData unit = BotUnit(w[1]);
            if (unit == null) return "fail: no party member '" + w[1] + "'";
            string why = Levelcheck.Why(LevelcheckFacts(unit));
            string said = why == null ? "open: the window would open for " + unit.CharacterName : "refused: " + why;
            if (w.Length > 2 && w[2] != (why == null ? "open" : "refused")) return "fail: wanted " + w[2] + ", got " + said;
            return "ok: " + said + " (" + _levelcheckRefused + " window(s) not opened so far)";
        }

        /// <summary>The state summary's name for a party member (as AuditPartyKeys writes it), or null when not in the party.</summary>
        static string LevelcheckWho(UnitEntityData unit)
        {
            List<UnitEntityData> party = Game.Instance.Player.ControllableCharacters.ToList();
            if (!party.Contains(unit)) return null;
            string who = AuditBlueprintName(unit);
            if (party.Count(u => AuditBlueprintName(u) == who) > 1) who += "~" + (unit.UniqueId.Length > 8 ? unit.UniqueId.Substring(0, 8) : unit.UniqueId);
            return who;
        }
#endif
    }
}
