using System;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "tbhost" part (issue #379). The host's turn-based setting wins on a joined copy.
    // The rules and the wording are in src/Tbhost.cs.
    //
    // How the game switches (Assembly-CSharp 2.1.7b, read from the IL; none of this has run in the game):
    //   IngameMenuController.OnTBMToggle(): plays a sound, sets SettingsRoot.Instance.EnableTurnBasedMode.CurrentValue to
    //     its opposite, shows the HUD icon, UpdateClockState(). No check of combat or turn state. Initialize binds it to the
    //     HUD button and to the key setting SwitchTBM (KeyboardAccess.Bind).
    //   SettingsEntityBool.set_CurrentValue: caches the value, TrySaveValueString (the copy's settings file), then
    //     UpdateCommand.Execute(); GameSettingsController.Initialize gave EnableTurnBasedMode an OnOptionUpdatedCallback
    //     that raises ITurnBasedModeEnabledHandler.HandleTurnBasedModeStateChanged(CurrentValue) on the EventBus.
    //   CombatController.HandleTurnBasedModeStateChanged(bool): Enable() or Disable(). Enable: Reset, which starts
    //     turn-based combat (HandleCombatStart) when the player is in combat. Disable: ends speed-up, gives the units of
    //     the current fight their cooldowns back, reverts the navmesh tags, Reset, and unpauses when in combat.
    //   So the game's own button switches mid-fight, mid-turn, at once, from UI input between two game ticks. This part
    //   writes the value the same way, from the mod's frame tick (never from inside a turn hook), so a switch here is what
    //   the button would do at that moment. After a switch on, the "turns" part's hooks keep this copy on the host's turns.
    public partial class GameBridge
    {
        readonly TbhostRule _tbhost = new TbhostRule();

        /// <summary>True while the host decides turn-based mode on this copy.</summary>
        bool TbhostDecides
        {
            get { Session s = Session; return s != null && TbhostRule.HostDecides(FeatureSwitches.On(FeatureSwitches.TbHost), s.Mode == SessionMode.Client, s.Welcomed); }
        }
#if !COOP_STUBS
        /// <summary>Prefix, IngameMenuController.OnTBMToggle (the HUD button and the SwitchTBM key). False on a joined copy
        /// while the host decides: nothing changes here and a line says why.</summary>
        public bool TbhostAllowToggle()
        {
            Session s = Session;
            if (s == null) return true;
            if (_tbhost.AllowLocalChange(FeatureSwitches.On(FeatureSwitches.TbHost), s.Mode == SessionMode.Client, s.Welcomed)) return true;
            TurnsNote("tbhost-refused", "Co-op: turn-based mode button or key refused here: the host decides turn-based mode (host: " + (_tbHostSetting == null ? "not heard yet" : TurnsYesNo(_tbHostSetting.Value)) + ")", 5f);
            LocalRefuseShow(TbhostRule.RefuseKey, TbhostRule.RefuseLine, 5f);
            return false;
        }

        /// <summary>Every frame, after the setting guard: sets the host's value here, or puts this player's own back.</summary>
        void TbhostTick()
        {
            Session s = Session;
            if (s == null) return;
            bool canWrite = false, inGame = false;
            try { canWrite = !Kingmaker.EntitySystem.Persistence.LoadingProcess.Instance.IsLoadingInProcess; inGame = canWrite && InGame; } catch (Exception) { }
            bool restore;
            bool? write = _tbhost.Tick(FeatureSwitches.On(FeatureSwitches.TbHost), s.Mode == SessionMode.Client, s.Welcomed, _tbHostSetting, TurnBasedSetting(),
                inGame, canWrite, Time.realtimeSinceStartup, out restore);
            if (write == null) return;
            bool was = TurnBasedSetting() == true, combat = InTurnBasedCombat();
            Kingmaker.UI.SettingsUI.SettingsRoot.Instance.EnableTurnBasedMode.CurrentValue = write.Value;   // as the game's button does
            bool? now = TurnBasedSetting();
            if (restore) { Log("Co-op: turn-based mode put back to this player's own setting (" + TurnsYesNo(write.Value) + ") on leaving the session"); return; }
            Log("Co-op: turn-based mode " + TurnsYesNo(was) + " -> " + (now == null ? "unknown" : TurnsYesNo(now.Value)) + " here: the host's setting" + (combat ? " (in turn-based combat when switched)" : "")
                + "; this player's own (" + (_tbhost.Own == null ? "?" : TurnsYesNo(_tbhost.Own.Value)) + ") comes back on leaving");
            if (now == write) LocalRefuseShow("tb-host-" + TurnsYesNo(write.Value), TbhostRule.AppliedLine(write.Value), 5f);
        }

        /// <summary>Bot: "tb-toggle" presses the turn-based button the way OnTBMToggle does (through the same refusal as
        /// the hook): "ok: refused: ..." on a joined copy while the host decides, otherwise "ok: turn-based setting a -> b".</summary>
        string TbhostBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "tb-toggle") return null;
            bool? was = TurnBasedSetting();
            if (was == null) return "fail: the game's settings cannot be read";
            if (!TbhostAllowToggle())
                return "ok: refused: " + TbhostRule.RefuseLine + " (setting stays " + TurnsYesNo(was.Value) + ", host " + (_tbHostSetting == null ? "not heard yet" : TurnsYesNo(_tbHostSetting.Value)) + ", refused " + _tbhost.Refused + ")";
            if (_tbsetBefore == null) _tbsetBefore = was;   // "tb-set restore" puts it back
            Kingmaker.UI.SettingsUI.SettingsRoot.Instance.EnableTurnBasedMode.CurrentValue = !was.Value;
            bool? now = TurnBasedSetting();
            return (now == !was.Value ? "ok: " : "fail: the game kept its value: ") + "turn-based setting " + TurnsYesNo(was.Value) + " -> " + (now == null ? "unknown" : TurnsYesNo(now.Value))
                + ", in turn-based combat " + (InTurnBasedCombat() ? "yes" : "no");
        }
#endif
    }
}
