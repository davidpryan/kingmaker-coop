using System;
using System.Collections.Generic;
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    // Part of GameBridge: the test bot's switch for the game's turn-based mode (issue #143). Bot actions only: no
    // hooks, no reflection lookups, no messages; nothing here runs outside a bot script.
    //
    //   tb-set on|off|toggle   sets the game's own "turn-based mode" option on THIS copy (the option is per copy, so
    //                          a script sends it to H and to C). Answers
    //                          "ok: turn-based setting <was> -> <now>, in turn-based combat <yes|no>".
    //   tb-set restore         puts the option back to the game's default, OFF (the setter writes the copy's settings
    //                          file: a run must not leave the mode on). Not "the value before the first tb-set": that was
    //                          kept in memory only, and a run that stopped early left "on" as the next run's original (q886).
    //                          A run that stops early still leaves it on; the runner's first line of every chunk is tb-set off.
    //   tb-end-mine            ends the running turn if it belongs to a party member of this copy's player and can
    //                          be ended; otherwise answers "ok: nothing to end here: ..." (a script cannot know
    //                          whose turn it is, so it sends this to both copies and neither answer is a failure).
    //
    // Game members used (2.1.7b, read from the member lists and IL; none of this has run in the game):
    //   Kingmaker.UI.SettingsUI.SettingsRoot.Instance (static property, a SettingsRoot+SettingsListScreen), its public
    //   field EnableTurnBasedMode (SettingsEntityBool) and SettingsEntityBool.CurrentValue { get; set; }. The setter
    //   caches the value, stores it (SettingsEntityBase.TrySaveValueString) and runs the option's update command;
    //   the game's own button (IngameMenuController.OnTBMToggle) does the same assignment plus a sound and its icon.
    //   TurnController.CanEndTurnAndNoActing() and ForceToEnd(true): as the existing tb-end.
    public partial class GameBridge
    {
#if !COOP_STUBS
        static bool? _tbsetBefore;   // this copy's option before the first tb-set changed it; null: untouched

        string BotTbset(string[] w, Session session)
        {
            if (w[0] == "tb-end-mine") return TbsetEndMine(session);
            if (w[0] != "tb-set") return null;
            string how = w.Length > 1 ? w[1] : "";
            if (how != "on" && how != "off" && how != "toggle" && how != "restore") return "fail: tb-set on|off|toggle|restore";
            Kingmaker.UI.SettingsUI.SettingsEntityBool option = null;
            try { var root = Kingmaker.UI.SettingsUI.SettingsRoot.Instance; option = root != null ? root.EnableTurnBasedMode : null; }
            catch (Exception ex) { return "fail: the game's settings cannot be read (" + ex.GetType().Name + ")"; }
            if (option == null) return "fail: the game's settings are not there yet";
            bool was = option.CurrentValue;
            string combat = ", in turn-based combat " + (InTurnBasedCombat() ? "yes" : "no");
            if (TbhostDecides)   // #379: on a joined copy the host's setting wins (put back on leaving); the button is refused the same way
                return "ok: turn-based setting " + TurnsYesNo(was) + " (not changed: " + TbhostRule.RefuseLine + "; host " + (_tbHostSetting == null ? "not heard yet" : TurnsYesNo(_tbHostSetting.Value)) + ")" + combat;
            // q886 rerun (2026-12-10): the remembered value is in memory only and an earlier run's scenario that never reached its restore
            // left the option ON in the copy's settings file; the next first tb-set then took "on" as the original, and every later fight
            // ran turn-based. "restore" now goes back to the game's own default, OFF, whatever was remembered: no scenario may rely on
            // a copy that starts with turn-based combat on (the runner also sends "tb-set off" first in every chunk).
            bool target = how == "on" ? true : how == "off" ? false : how == "toggle" ? !was : false;
            if (how != "restore" && _tbsetBefore == null) _tbsetBefore = was;
            if (target != was) option.CurrentValue = target;   // stores it and runs the option's update command, as the game's button does
            bool now = option.CurrentValue;
            if (how == "restore") _tbsetBefore = null;
            combat = ", in turn-based combat " + (InTurnBasedCombat() ? "yes" : "no");
            return (now == target ? "ok: " : "fail: the game kept its value: ") + "turn-based setting " + TurnsYesNo(was) + " -> " + TurnsYesNo(now)
                + (how == "restore" ? " (back to the default, off)" : "") + combat;
        }

        string TbsetEndMine(Session session)
        {
            var cc = TbController;
            if (!InTurnBasedCombat() || cc == null || cc.CurrentTurn == null || cc.CurrentTurn.Unit == null) return "ok: nothing to end here: no turn is running";
            var turn = cc.CurrentTurn;
            UnitEntityData unit = turn.Unit;
            bool member = false;
            foreach (UnitEntityData m in Game.Instance.Player.ControllableCharacters) if (ReferenceEquals(m, unit)) member = true;
            if (!member) return "ok: nothing to end here: the turn is " + unit.CharacterName + "'s, who is not in the party";
            if (session.Mode != SessionMode.Offline && !TurnsOwnedHere(unit)) return "ok: nothing to end here: the turn is " + unit.CharacterName + "'s, who belongs to " + session.PlayerName(session.OwnerOf(HostId(unit)));
            if (!turn.CanEndTurnAndNoActing()) return "ok: nothing to end here: " + unit.CharacterName + "'s turn cannot be ended now (" + turn.Status + ")";
            turn.ForceToEnd(true);
            return "ok: ended " + unit.CharacterName + "'s turn";
        }
#endif
    }
}
