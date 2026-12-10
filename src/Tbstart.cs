using System;

namespace KingmakerCoop
{
    /// <summary>
    /// Verify round 2, scenario "turns" (q931x001, 2026-12-10): a turn-based fight that the game never set up on a copy.
    /// Game-free rules; the game side is TurnsStartTick in src/Game/GameBridge.Turns.cs. Part of the "turns" feature.
    ///
    /// Seen [run q931x001, joined copy]: "H tb-set on" mid-fight; the joined copy wrote the host's setting (tbhost), was in
    /// turn-based combat from then on, but its CombatController had no units: tb-state "order" empty, "current none",
    /// the round still 0 a millisecond after the switch, and no "took the host's initiative" for 35 s (every unit
    /// missing). The host's copy, switched the same way the same second, set its fight up.
    ///
    /// How the game sets a fight up [IL, Assembly-CSharp 2.1.7b]:
    ///   - Only CombatController.HandleCombatStart fills m_Units (every unit with IsInCombat), sets RoundNumber (1, or 0
    ///     for a surprise round) and Initialized. It runs from Reset(tryToInitialize: true, ...) and nowhere else.
    ///   - Reset runs from Enable (HandleTurnBasedModeStateChanged(true), i.e. the setting switched on) and from
    ///     HandlePartyCombatStateChanged (the party's fight starts or ends). Enable returns at once when m_Enabled is
    ///     already true.
    ///   - Both reach the controller only as EventBus events. GameModesFactory registers CombatController in the modes
    ///     Default and Cutscene only, and GameMode.OnActivate/OnDeactivate subscribe and unsubscribe a mode's controllers,
    ///     so while Pause (or EscMode, Dialog, ...) is on top of the mode stack the controller hears neither event. On
    ///     going back to Default, Activate() calls HandleTurnBasedModeStateChanged(setting): with the setting on that is
    ///     Enable, a no-op when m_Enabled is already true, so a party fight that started under Pause is never set up.
    ///   - The EventBus (SubscriptionManager.RaiseEvent) catches a subscriber's exception and writes it only to the
    ///     game's own log (UberDebug), so a throw inside HandleCombatStart leaves the fight half made with no line in the
    ///     mod's log.
    ///   - Once in turn-based combat the game refuses to start Pause (Game.DoStartMode), so no mode change comes to heal it.
    /// Which of these happened in q931x001 is not known (the game's own log was not kept): the round was 0 right after the
    /// switch, so HandleCombatStart did not get as far as setting it.
    ///
    /// The rule: on any copy (host or any joined copy), in turn-based combat whose controller is not set up (not
    /// Initialized, or no units) for HoldSeconds, run the game's own set-up (Reset(true, false), the body of Enable) and
    /// log the outcome or the exception. At most MaxTries per fight, RetrySeconds apart.
    /// </summary>
    public sealed class TbstartRule
    {
        /// <summary>The game sets a fight up in the same tick as the event; this long without it is a fight it missed.</summary>
        public const double HoldSeconds = 1.0;
        public const double RetrySeconds = 3.0;
        public const int MaxTries = 3;

        public int Starts { get; private set; }
        public int GaveUp { get; private set; }
        double _since = double.NaN, _lastTry = double.NegativeInfinity;
        int _tries;
        bool _gaveUpThisFight;

        /// <summary>The game's fight is set up: the controller is Initialized and holds units.</summary>
        public static bool SetUp(bool initialized, int units) { return initialized && units > 0; }

        /// <summary>Once a frame. True: run the game's own set-up now.</summary>
        public bool Tick(bool switchOn, bool inTurnBasedCombat, bool setUp, double now)
        {
            if (!switchOn || !inTurnBasedCombat) { _since = double.NaN; _tries = 0; _gaveUpThisFight = false; _lastTry = double.NegativeInfinity; return false; }
            if (setUp) { _since = double.NaN; return false; }
            if (double.IsNaN(_since)) { _since = now; return false; }
#if COOP_MUT
            if (!Mut.On("tbstart_no_hold"))
#endif
            if (now - _since < HoldSeconds) return false;
            if (_tries >= MaxTries)
            {
                if (!_gaveUpThisFight) { _gaveUpThisFight = true; GaveUp++; }
                return false;
            }
            if (now - _lastTry < RetrySeconds) return false;
            _tries++;
            _lastTry = now;
            Starts++;
            return true;
        }

        public int TriesThisFight { get { return _tries; } }

        /// <summary>The log line for a set-up run here (after "Co-op: ").</summary>
        public static string Line(bool initializedBefore, int unitsBefore, int roundBefore, int unitsAfter, int roundAfter, string error, int tryNo)
        {
            string before = "not set up here (initialized " + (initializedBefore ? "yes" : "no") + ", " + unitsBefore + " unit(s), round " + roundBefore + ")";
            if (error != null) return "turn-based fight " + before + "; the game's own set-up failed (try " + tryNo + " of " + MaxTries + "): " + error;
            return "turn-based fight " + before + "; ran the game's own set-up (try " + tryNo + " of " + MaxTries + "): " + unitsAfter + " unit(s), round " + roundAfter;
        }
    }
}
