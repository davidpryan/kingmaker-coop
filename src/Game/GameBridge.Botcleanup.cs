using System;
using System.Collections.Generic;
using System.Linq;
#if !COOP_STUBS
using Kingmaker;
using Kingmaker.Controllers.Units;
using Kingmaker.Designers;
using Kingmaker.EntitySystem.Entities;
using Kingmaker.EntitySystem.Persistence;
using Kingmaker.UnitLogic;
using KingmakerCoop.Net;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botcleanup" part (issue #427). Test bot only; nothing here runs for players.
    //
    // The 2026-12-02 game run: spawned units and enemies of earlier scenarios were still fighting when deaths-door
    // rested ("the party is in combat"); its main character kept the death's door mark, went down again in spawn-fight
    // and the game ended. The bot's "cleanup" step (src/TestBot.cs; rules in src/Botcleanup.cs) asks the host's game:
    //
    //   bot-cleanup [fight]     (host)
    //       kills every unit this copy's bot spawned ("spawn", "spawn-first", "spawn-fact", "crowd-spawn", waves) that is
    //       still alive, and every living enemy of the party still in combat (camp-ambush and map-encounter enemies come
    //       from the game's own encounters); ends the fight on the party when no enemy is left fighting; and, without
    //       "fight", takes the death's door mark off the members the bot downed ("down") and stands them up.
    //   main-character          the main character's unit id and name ("pick ... not-main")
    //   bot-cleanup-waiting     (#450) how many of the last cleanup's kills the game has not applied yet ("ok: N ..."):
    //       the bot's cleanup unpauses a paused game after killing, waits until this is 0 and the corrections have gone
    //       out, then pauses again (src/TestBot.cs Cleanup, rules Botcleanup.Settle).
    //
    // Kills as kill-enemy hard does: GameHelper.KillUnit (the game's own kill: death events and experience on the next
    // unpaused tick) and the outcome set at once (Damage, LifeState Dead), so the "no enemy left" test and the end of
    // the fight do not wait for an unpause.
    // Game members used (2.1.7b, read from the member lists; nothing here has run in the game):
    //   Player.MainCharacter (UnitReference .Value), Player.ControllableCharacters, Player.IsInCombat, Player.
    //   UpdateIsInCombat() (public); UnitEntityData.CombatState (UnitCombatState) .LeaveCombat() (public), IsInCombat,
    //   IsInGame, IsPlayersEnemy, IsEnemy, Damage, HPLeft, UniqueId, CharacterName; Game.State.Units;
    //   UnitState.IsDead, IsConscious, LifeState, RemoveConditionAll(UnitCondition.DeathDoor) (via DoorPut);
    //   UnitDescriptor.ResurrectAndFullRestore(); UnitReturnToConsciousController.MakeUnitConscious(unit);
    //   GameHelper.KillUnit(unit, killer, false); LoadingProcess.Instance.IsLoadingInProcess.
    //   #450, read from the 2.1.7b IL: GameHelper.KillUnit sets only State.ForceKill (and LastHandledDamage);
    //   UnitLifeController.TickOnUnit applies it on the next unpaused tick and sets ForceKill and MarkedForDeath back
    //   to false; SetLifeState(Dead) runs OnUnitDeath even when LifeState is already Dead.
    // Guessed: that LeaveCombat on every party member and UpdateIsInCombat clear Player.IsInCombat until a new enemy
    // joins; the answer says "still in combat" when they do not.
    // No hook, no reflection.
    public partial class GameBridge
    {
#if !COOP_STUBS
        readonly List<UnitEntityData> _botcleanupSpawned = new List<UnitEntityData>();   // units the bot made on this copy (host)
        readonly List<UnitEntityData> _botcleanupDowned = new List<UnitEntityData>();    // members the bot downed
        readonly List<UnitEntityData> _botcleanupKilled = new List<UnitEntityData>();    // #450: what the last cleanup killed
        const int BotcleanupKeep = 2000;

        /// <summary>The bot made this unit (host): "cleanup" kills it if it is still alive.</summary>
        void BotcleanupSpawned(UnitEntityData unit)
        {
            if (unit == null || _botcleanupSpawned.Contains(unit)) return;
            if (_botcleanupSpawned.Count >= BotcleanupKeep) _botcleanupSpawned.RemoveAt(0);
            _botcleanupSpawned.Add(unit);
        }

        /// <summary>The bot downed this party member: "cleanup" clears their death's door mark and stands them up.</summary>
        void BotcleanupDowned(UnitEntityData unit)
        {
            if (unit != null && !_botcleanupDowned.Contains(unit)) _botcleanupDowned.Add(unit);
        }

        string BotcleanupAction(string[] w, Session session)
        {
            Game game = Game.Instance;
            if (w[0] == "main-character")
            {
                UnitEntityData main = game.Player.MainCharacter.Value;
                return main == null ? "fail: no main character" : "ok: " + main.UniqueId + " " + main.CharacterName;
            }
            if (w[0] == "bot-cleanup-waiting")
            {
                // #450: the deaths of the last cleanup the game has not applied yet. GameHelper.KillUnit only sets
                // UnitState.ForceKill; UnitLifeController.TickOnUnit (unpaused ticks only) applies the death and sets
                // ForceKill back to false.
                // Full suite 2026-12-09 (area-moving-target, spawn-vendor, tb-surprise): kills waited 15 s for nothing. Each
                // look wakes a waiting unit again (a unit that falls asleep is never ticked) and says why each one waits.
                int waiting = 0, asleep = 0, stale = 0;
                var why = new List<string>();
                foreach (UnitEntityData u in _botcleanupKilled)
                {
                    if (u == null || u.Destroyed || u.Descriptor == null || !u.IsInGame || !u.Descriptor.State.ForceKill) continue;
                    if (BotKillStale(u)) { stale++; continue; }
                    if (u.IsSleeping) asleep++;
                    if (why.Count < 4) why.Add(u.CharacterName + " life " + u.Descriptor.State.LifeState + (u.IsSleeping ? " asleep" : "") + (u.IsInFogOfWar ? " fog" : "") + (u.IsInCombat ? " in-combat" : ""));
                    BotWakeForDeath(u);
                    waiting++;
                }
                return "ok: " + waiting + " of " + _botcleanupKilled.Count + " deaths not applied yet"
                    + (asleep > 0 ? ", " + asleep + " were asleep (woken)" : "") + (stale > 0 ? ", " + stale + " stale mark(s) on units dead for good cleared" : "")
                    + (why.Count > 0 ? " (" + string.Join("; ", why.ToArray()) + ")" : "")
                    + (InTurnBasedCombat() ? " (turn-based combat)" : "") + (game.IsPaused ? " (paused)" : "")
                    + (game.CurrentMode.ToString() != "Default" && game.CurrentMode.ToString() != "Pause" ? " (game mode " + game.CurrentMode + ": units are not ticked in it" + (TutorialOpen() ? "; a tutorial window is open" : "") + ")" : "");   // q886: EscMode held by a tutorial
            }
            if (w[0] != "bot-cleanup") return null;
            bool fightOnly = w.Length > 1 && w[1] == "fight";
            if (session != null && session.Mode == SessionMode.Client) return "fail: only the host cleans up (its rules decide)";
            if (LoadingProcess.Instance.IsLoadingInProcess) return "fail: still loading";

            List<UnitEntityData> party = RealControllable(game.Player).Where(u => u != null).ToList();
            UnitEntityData killer = game.Player.MainCharacter.Value ?? party.FirstOrDefault();
            var killed = new List<string>();
            int gone = 0;
            _botcleanupKilled.Clear();

            // 1. the bot's own units, wherever they are (one made while paused may not be among the area's units yet)
            foreach (UnitEntityData u in _botcleanupSpawned.ToList())
            {
                if (u == null || u.Destroyed || u.Descriptor == null) { _botcleanupSpawned.Remove(u); gone++; continue; }
                if (u.Descriptor.State.IsDead) { _botcleanupSpawned.Remove(u); continue; }
                BotcleanupKill(u, killer); killed.Add(u.CharacterName); _botcleanupKilled.Add(u);
                _botcleanupSpawned.Remove(u);
            }
            // 2. enemies still fighting the party (the game's own encounters: camp-ambush, map-encounter)
            foreach (UnitEntityData u in game.State.Units.ToList())
            {
                if (u == null || !u.IsInGame || u.Descriptor == null || u.Descriptor.State.IsDead || party.Contains(u)) continue;
                if (!u.IsInCombat || !u.IsPlayersEnemy) continue;
                BotcleanupKill(u, killer); killed.Add(u.CharacterName); _botcleanupKilled.Add(u);
            }

            // 2b. run A on 0.9.4 (crowd-delta): units an earlier kill marked (ForceKill) whose death the game never
            // applied. They are no longer in combat and count as dead, so 1 and 2 pass over them, yet they still stand in
            // the area. The settle waits for them too, so a later scenario does not start beside them unannounced.
            int earlier = 0;
            foreach (UnitEntityData u in game.State.Units.ToList())
            {
                if (u == null || !u.IsInGame || u.Destroyed || u.Descriptor == null || party.Contains(u) || _botcleanupKilled.Contains(u)) continue;
                if (!u.Descriptor.State.ForceKill) continue;
                if (BotKillStale(u)) continue;   // dead for good already: the mark can never be applied
                BotWakeForDeath(u);   // full suite 2026-12-09: they were counted but never woken, so they never died
                _botcleanupKilled.Add(u); earlier++;
            }

            // 3. the fight: over when no living enemy is left in combat
            int left = 0;
            foreach (UnitEntityData u in game.State.Units)
                if (u != null && u.IsInGame && u.Descriptor != null && !u.Descriptor.State.IsDead && !party.Contains(u) && u.IsInCombat && u.IsPlayersEnemy) left++;
            bool ended = false;
            if (Botcleanup.EndCombat(game.Player.IsInCombat, left))
            {
                foreach (UnitEntityData p in party) if (p.CombatState != null && p.CombatState.IsInCombat) p.CombatState.LeaveCombat();
                game.Player.UpdateIsInCombat();
                ended = true;
            }

            // 4. the death's door marks the bot made, and the members it downed stood up
            int marks = 0, stood = 0;
            if (!fightOnly)
            {
                foreach (UnitEntityData u in _botcleanupDowned.ToList())
                {
                    if (u == null || u.Descriptor == null) continue;
                    UnitState state = u.Descriptor.State;
                    if (state.IsDead) { u.Descriptor.ResurrectAndFullRestore(); stood++; }
                    else if (!state.IsConscious) { UnitReturnToConsciousController.MakeUnitConscious(u); stood++; }
                    if (DoorHas(u)) { DoorPut(u, false); marks++; }
                }
                _botcleanupDowned.Clear();
            }

            Log("Co-op: test bot: cleanup killed " + killed.Count + (earlier > 0 ? " (+" + earlier + " earlier kills not applied yet)" : "") + ", " + left + " enemies left fighting, fight ended " + ended + ", marks cleared " + marks + ", stood up " + stood);
            return "ok: killed " + killed.Count + (killed.Count > 0 ? " (" + string.Join(", ", killed.Take(10).ToArray()) + (killed.Count > 10 ? ", ..." : "") + ")" : "")
                + (gone > 0 ? ", " + gone + " already gone" : "")
                + (earlier > 0 ? ", " + earlier + " killed earlier still waiting for the game to apply the death" : "")
                + "; " + (left > 0 ? left + " enemies still fighting" : ended ? "fight ended" : game.Player.IsInCombat ? "still in combat" : "no fight")
                + (fightOnly ? "" : "; death's door marks cleared " + marks + ", stood up " + stood)
                + (game.IsPaused ? " (game is paused)" : "");   // #450: the bot then lets it run until the deaths are applied and sent
        }

        /// <summary>
        /// Every bot kill (cleanup, kill-enemy, clear-enemies): keep the unit awake for a few seconds of game time so the
        /// life controller applies its ForceKill. [IL 2.1.7b] GameHelper.KillUnit only sets ForceKill; UnitLifeController
        /// ticks only State.AwakeUnits (BaseUnitController.Tick, TickSleeping false); SleepingUnitsController puts a unit to
        /// sleep when AwakeTimer &lt; 0 (default -1) and it is in the fog of war, out of combat and without orders.
        /// sleepdeath (2026-12-08) woke only units asleep at the kill; a unit that fell asleep after it (the cleanup's own
        /// LeaveCombat, a clear-enemies kill out of sight) kept its mark for good (full suite 2026-12-09).
        /// </summary>
        static void BotWakeForDeath(UnitEntityData u)
        {
            if (u != null) u.AwakeTimer = Math.Max(u.AwakeTimer, 5f);
        }

        /// <summary>A ForceKill mark on a unit already dead for good is never applied ([IL] UnitLifeController.ShouldTickOnUnit
        /// is !IsFinallyDead): cleared, true. Nothing to wait for.</summary>
        static bool BotKillStale(UnitEntityData u)
        {
            if (!u.Descriptor.State.IsFinallyDead) return false;
            u.Descriptor.State.ForceKill = false;
            return true;
        }

        /// <summary>kill-enemy hard: the game's own kill, and the outcome set now.</summary>
        static void BotcleanupKill(UnitEntityData u, UnitEntityData killer)
        {
            GameHelper.KillUnit(u, killer, false);
            BotWakeForDeath(u);   // awake or not: the LeaveCombat below makes a unit in the fog of war fall asleep
            u.Damage = u.Damage + Math.Max(0, u.HPLeft) + 50;
            u.Descriptor.State.LifeState = UnitLifeState.Dead;
            if (u.CombatState != null && u.CombatState.IsInCombat) u.CombatState.LeaveCombat();
        }
#else
        string BotcleanupAction(string[] w, Session session) { return null; }
#endif
    }
}
