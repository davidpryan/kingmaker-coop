using System;
using System.Collections.Generic;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the "autopause" part (issue #217). The game's auto-pause runs on every copy with that copy's
    // own settings. Step 1 (the hook is AutopauseDamagePrefix in src/Main.cs): on a joined copy the auto-pause on
    // damage is skipped together with the damage itself. Step 2 (AutopausePausePostfix): when this copy's game pauses
    // itself, Session.NoteOwnAutoPause tells the others, whose pause line then says "Paused by <player>'s auto-pause".
    // Here: that call, and the test bot's actions to set this copy's options.
    //
    //   autopause-set <name|all> on|off|restore   sets one of the game's auto-pause options on THIS copy (each copy has
    //                                             its own; a script sends it to H and to C). "restore" puts back every
    //                                             option autopause-set changed since the mod was loaded (in memory only,
    //                                             as tb-set: the setter writes the copy's settings file).
    //   autopause-state                            the options that are on here, and how many damage auto-pause checks
    //                                             this copy left to the host so far.
    //
    // Game members used (2.1.7b, member lists; none of this has run in the game): SettingsRoot.Instance (static
    // property, a SettingsRoot+SettingsListScreen) and its public SettingsEntityBool fields named below;
    // SettingsEntityBool.CurrentValue { get; set; }, as tb-set uses EnableTurnBasedMode.
    public partial class GameBridge
    {
        /// <summary>Damage auto-pause checks skipped on this copy since the mod was loaded (the bot's count; AutopauseSkipped is the 5 s log's).</summary>
        public static int AutopauseSkippedTotal;

        /// <summary>The short names autopause-set takes, in the order autopause-state lists them.</summary>
        internal static readonly string[] AutopauseNames = { "ineffective", "lowhealth", "engagement", "meleeengagement", "attacked", "enemyspotted",
            "newenemy", "allydown", "enemydown", "allyunconscious", "enemyunconscious", "endofround", "endofmemberround", "finishedability",
            "spellfinished", "buffended", "aoo", "consumable", "trap", "hidden", "lostfocus" };

#if !COOP_STUBS
        static readonly Dictionary<string, bool> _autopauseBefore = new Dictionary<string, bool>();   // option -> value before the first change

        static Kingmaker.UI.SettingsUI.SettingsEntityBool AutopauseOption(string name)
        {
            var s = Kingmaker.UI.SettingsUI.SettingsRoot.Instance;
            if (s == null) return null;
            switch (name)
            {
                case "ineffective": return s.PauseWeaponIsIneffective;
                case "lowhealth": return s.PauseLowHealth;
                case "engagement": return s.PauseOnEngagement;
                case "meleeengagement": return s.PauseOnMeleeEngagement;
                case "attacked": return s.PauseOnPartyIsAttacked;
                case "enemyspotted": return s.PauseEnemySpotted;
                case "newenemy": return s.PauseNewEnemyAppeared;
                case "allydown": return s.PauseAllyDown;
                case "enemydown": return s.PauseEnemyDown;
                case "allyunconscious": return s.PauseWhenAllyUnconscious;
                case "enemyunconscious": return s.PauseWhenEnemyUnconscious;
                case "endofround": return s.PauseEndOfRound;
                case "endofmemberround": return s.PauseEndOfPartyMembersRound;
                case "finishedability": return s.PausePartyMemberFinishedAbility;
                case "spellfinished": return s.PauseSpellcastFinished;
                case "buffended": return s.PauseEndedBuffSummon;
                case "aoo": return s.PauseAttackOfOpportunetyTriggered;
                case "consumable": return s.PausePartyMemberRanOutOfConsumable;
                case "trap": return s.PauseTrapDetected;
                case "hidden": return s.PauseHiddenObjectDetected;
                case "lostfocus": return s.PauseOnLostFocus;
                default: return null;
            }
        }

        string AutopauseBotAction(string[] w, Session session)
        {
            if (w.Length == 0) return null;
            if (w[0] == "autopause-state") return AutopauseState(session);
            if (w[0] != "autopause-set") return null;
            string what = w.Length > 1 ? w[1] : "", how = w.Length > 2 ? w[2] : "";
            if (what == "restore") { how = "restore"; what = "all"; }
            if ((how != "on" && how != "off" && how != "restore") || (what != "all" && Array.IndexOf(AutopauseNames, what) < 0))
                return "fail: autopause-set <" + string.Join("|", AutopauseNames) + "|all> on|off|restore";
            var changed = new List<string>();
            try
            {
                foreach (string name in what == "all" ? AutopauseNames : new[] { what })
                {
                    var option = AutopauseOption(name);
                    if (option == null) return "fail: the game's settings are not there yet";
                    bool was = option.CurrentValue, target;
                    if (how == "restore") { if (!_autopauseBefore.TryGetValue(name, out target)) continue; _autopauseBefore.Remove(name); }
                    else { target = how == "on"; if (!_autopauseBefore.ContainsKey(name)) _autopauseBefore[name] = was; }
                    if (target != was) { option.CurrentValue = target; changed.Add(name + (option.CurrentValue == target ? "" : " (the game kept it)")); }
                }
            }
            catch (Exception ex) { return "fail: the game's settings cannot be read (" + ex.GetType().Name + ")"; }
            return "ok: auto-pause " + what + " " + how + "; changed: " + (changed.Count == 0 ? "nothing" : string.Join(", ", changed.ToArray())) + "; " + AutopauseState(session).Substring(4);
        }

        string AutopauseState(Session session)
        {
            var on = new List<string>();
            try { foreach (string name in AutopauseNames) { var o = AutopauseOption(name); if (o == null) return "fail: the game's settings are not there yet"; if (o.CurrentValue) on.Add(name); } }
            catch (Exception ex) { return "fail: the game's settings cannot be read (" + ex.GetType().Name + ")"; }
            return "ok: on here: " + (on.Count == 0 ? "none" : string.Join(", ", on.ToArray())) + "; damage auto-pause checks left to the host: " + AutopauseSkippedTotal
                + (session != null && session.HostDecidesOutcomes ? "" : " (this copy decides its own damage)");
        }

        /// <summary>#217 step 2: this copy's game paused itself (from the postfix on AutoPauseController.Pause).</summary>
        internal static void AutopauseNoted(Session session, Kingmaker.EntitySystem.Entities.UnitEntityData unit)
        {
            string who = "";
            try { if (unit != null) who = unit.CharacterName ?? ""; } catch (Exception) { }
            session.NoteOwnAutoPause(who);
        }
#else
        string AutopauseBotAction(string[] w, Session session) { return null; }
#endif
    }
}
