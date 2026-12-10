using System;
using System.Collections.Generic;
#if !COOP_STUBS
using Kingmaker;
using KingmakerCoop.Net;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "fightclock" part (verify round 1, 2026-12-10). The rule and the reasoning are in
    // src/Fightclock.cs: the host's camp.units and map.encounter carry its game time, and a joined copy sets its clock
    // forward to it when it is in the fight's area, so a fight right after the host's rest or journey is not hours
    // apart on the two copies until the save after it.
    //
    // Game members used (2.1.7b): Player.GameTime (public field, TimeSpan), Game.AdvanceGameTime(TimeSpan) (adds to it and
    // raises IGameTimeAdvancedHandler, which only the battle log implements; RepairHours makes the same call),
    // TurnBased.Controllers.CombatController.IsInTurnBasedCombat(), KingdomState.Founded / Instance.StartDay / CurrentDay
    // (the same kingdom-day test as RepairHours).
    public partial class GameBridge
    {
        readonly FightClock _fightClock = new FightClock();

        /// <summary>Host: the game time to send with a fight's announcement.</summary>
        void FightclockStamp(Dictionary<string, string> msg)
        {
#if !COOP_STUBS
            Game game = Game.Instance;
            if (msg == null || game == null || game.Player == null) return;
            msg[FightClock.TicksKey] = FightClock.WriteTicks(game.Player.GameTime.Ticks);
#endif
        }

        /// <summary>Client: a fight in <paramref name="area"/> was announced; keep the host's time from it.</summary>
        void FightclockHold(Dictionary<string, string> v, string area)
        {
            if (Session == null || Session.Mode != SessionMode.Client || !FeatureSwitches.On(FeatureSwitches.FightClock)) return;
            long ticks = FightClock.ReadTicks(v);
            if (ticks > 0) _fightClock.Hold(ticks, area);
        }

        /// <summary>Client, every frame and when the fight's units are made: set the clock forward if the rule says so.</summary>
        void FightclockTick()
        {
            if (!_fightClock.Waiting) return;
            if (Session == null || Session.Mode != SessionMode.Client || !FeatureSwitches.On(FeatureSwitches.FightClock)) { _fightClock.Clear(); return; }
            if (!InGame) return;
#if !COOP_STUBS
            Game game = Game.Instance;
            TimeSpan here = game.Player.GameTime;
            bool turnBased = TurnBased.Controllers.CombatController.IsInTurnBasedCombat();
            var kingdom = Kingmaker.Kingdom.KingdomState.Instance;
            bool kingdomDay = Kingmaker.Kingdom.KingdomState.Founded && kingdom != null
                && (int)TimeSpan.FromTicks(_fightClock.HeldTicks).TotalDays - kingdom.StartDay > kingdom.CurrentDay;
            string why;
            long step = _fightClock.Take(AreaId, here.Ticks, turnBased, kingdomDay, out why);
            if (step == 0)
            {
                if (why != "" && why != "not in the fight's area yet" && why != "nothing held" && !why.StartsWith("in step", StringComparison.Ordinal))
                    Log("Co-op: the game clock is not set to the host's for this fight: " + why);
                return;
            }
            game.AdvanceGameTime(TimeSpan.FromTicks(step));
            Session.NoteGameClockStep(TimeSpan.FromTicks(step).TotalSeconds);   // the easing's offset estimate moves with it, as after a ClockJump
            Log("Co-op: the host's fight came after its rest or journey: this copy's game clock set forward " + TimeSpan.FromTicks(step).TotalHours.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                + " h to the host's (" + _fightClock.Stats() + ")");
#endif
        }

        string FightclockStats() { return _fightClock.Stats(); }
    }
}
