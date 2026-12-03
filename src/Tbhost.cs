using System;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #379 (switch "tbhost", default on): the host's turn-based setting wins on a joined copy. Game-free rules.
    ///
    /// The game's "turn-based mode" option (SettingsRoot.EnableTurnBasedMode) is per copy, and the HUD button and its key
    /// (IngameMenuController.OnTBMToggle) flip it at any moment, also in a fight. Before, the mod only warned in the mod
    /// window when the copies differed, and one click by player 2 split the fight. Owner decision 2026-12-02: the host's
    /// setting always wins.
    ///
    /// - A joined copy sets the host's value (heard as "turns.setting" at join and on every change of the host's) once it
    ///   is in the game, remembering this player's own value the first time; it puts that value back when it leaves the
    ///   session (or when the switch is turned off).
    /// - The button and the key on a joined copy change nothing there: refused with a line on screen. No request goes to
    ///   the host: the owner decided the host's setting always wins, so the host would refuse every such request anyway,
    ///   and switching the host's mode on a joined player's word would be the very mid-fight surprise this prevents.
    /// - The value is written the way the game's own button writes it (SettingsEntityBool.CurrentValue), which runs the
    ///   game's own switch (CombatController.HandleTurnBasedModeStateChanged: Enable or Disable). It is written from the
    ///   mod's frame tick, never from inside a turn hook, like a button press between two game ticks.
    /// </summary>
    public sealed class TbhostRule
    {
        /// <summary>Screen line (after "Co-op: ") when the button or key is pressed on a joined copy.</summary>
        public const string RefuseLine = "the host decides turn-based mode";
        public const string RefuseKey = "tb-toggle";
        /// <summary>A write the game did not keep is tried again only after this long.</summary>
        public const double RetrySeconds = 2;

        public static string AppliedLine(bool on) { return "turn-based mode " + (on ? "on" : "off") + ": the host's setting"; }

        /// <summary>This player's own value before the host's was first set here; null while nothing was changed.</summary>
        public bool? Own { get; private set; }
        public int Applied { get; private set; }
        public int Restored { get; private set; }
        public int Refused { get; private set; }
        double _triedAt = double.NegativeInfinity;

        /// <summary>True while the host decides on this copy: switch on, joined, welcomed.</summary>
        public static bool HostDecides(bool switchOn, bool client, bool welcomed) { return switchOn && client && welcomed; }

        /// <summary>The button, the key or the bot's tb-set on this copy: may it change the setting? Counts refusals.</summary>
        public bool AllowLocalChange(bool switchOn, bool client, bool welcomed)
        {
#if COOP_MUT
            if (Mut.On("tbhost_local_change_allowed")) return true;
#endif
            if (!HostDecides(switchOn, client, welcomed)) return true;
            Refused++;
            return false;
        }

        /// <summary>
        /// Once a frame. Returns the value to write now, or null. <paramref name="restore"/> is true when that value is this
        /// player's own being put back. <paramref name="inGame"/>: an area is loaded and no loading screen (the host's value
        /// is written only then); <paramref name="canWrite"/>: no loading screen (the own value may go back in the menu).
        /// While joined but not welcomed (a rejoin, the host's save loading) nothing happens: the own value stays kept.
        /// </summary>
        public bool? Tick(bool switchOn, bool client, bool welcomed, bool? host, bool? mine, bool inGame, bool canWrite, double now, out bool restore)
        {
            restore = false;
            if (mine == null) return null;
            if (HostDecides(switchOn, client, welcomed))
            {
                if (host == null || !inGame || host.Value == mine.Value) return null;
#if COOP_MUT
                if (!Mut.On("tbhost_retry_every_frame"))
#endif
                if (now - _triedAt < RetrySeconds) return null;
                _triedAt = now;
#if COOP_MUT
                if (Mut.On("tbhost_own_overwritten")) Own = mine;
#endif
                if (Own == null) Own = mine;
                Applied++;
                return host;
            }
#if COOP_MUT
            if (!Mut.On("tbhost_restores_unwelcomed"))
#endif
            if (switchOn && client) return null;   // joined, not welcomed yet (or again): keep everything as it is
            if (Own == null || !canWrite) return null;
            bool own = Own.Value;
            Own = null;
            _triedAt = double.NegativeInfinity;
            if (own == mine.Value) return null;
            Restored++;
            restore = true;
            return own;
        }
    }
}
