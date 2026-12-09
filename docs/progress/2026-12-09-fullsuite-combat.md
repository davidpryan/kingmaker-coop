## 2026-12-09 — full suite, combat group: kills that never die, attacks of opportunity, fight fingerprints

Read the combat failures of the PC full suite on 9b326b9 (before #880 and #881).
- Bot kills: GameHelper.KillUnit only marks ForceKill, and [IL] the life controller ticks only awake units; a unit in the
  fog of war, out of combat and without orders falls asleep when its AwakeTimer is below 0. clear-enemies never woke its
  kills, the cleanup woke only units asleep at the kill (its own LeaveCombat then let them sleep), and the cleanup's
  "earlier kills" were counted but never woken, so settles waited 15 s for nothing (area-moving-target, spawn-vendor,
  tb-surprise, tb-surprise-round, spawn-turns' rest). Every bot kill now keeps the unit awake for 5 s; the settle wakes
  again on each look, clears a stale mark on a unit dead for good (never ticked), and says per unit why it waits
  (asleep, fog, life state, turn-based).
- Attack waits (attack-wait, attack-agree): attacks of opportunity were never held (UnitAttackOfOpportunity is not a
  UnitAttack and acts on its first tick) and shared the attacker>target count with swings, so one made on one copy only
  shifted the pair's swings by one (each then timed out and rolled its own). They now wait like a swing and are counted
  apart ("#aoo" subject). With #880 (a queued remote attack order is no longer cancelled on the host) this covers the
  count offsets seen; the measured delay (HostLag) remains for real lag.
- mid-state has "fpi" (id, hit points, side); boss-phase, crowd-allies and npc-brawl pause and compare it, ch5-bard-defection,
  ch5-irovetti-revive and duel-lock compare it. New BotTest checks: "expect-same fp" with fighting units spawned, an
  "H buff" without an "always" buff-drop/buff-end (confusion's buff outlived it into confusion-cast), and spawnpick-run
  needs "always H cleanup". buff-drop takes a guid.
- Scenarios: tb-init-compare and tb-join start their own fight, timed-buff-clock casts twice, raise-after-death uses
  "down final", lostlarn-illusion cleans up before and after, spawn-turns ends the fight before resting.
- Left: boss-leaves needs a live path for a unit the host takes out of the game (follow-up); berserk-round's buff is a
  guess; ch1-oleg-defence and ch7-curse-aura need their logs.
Tests (2026-12-09, after all five groups were applied together): tools/test-quiet.sh with 26 suites (Bot Botpick Fieldtrip Botswitches Soak Calendar Fixtureedit KingdomPatch Diffparts Checkwait Botrest Kingdomdeep Rearm Life Attackroll Attackwait Confuse Decisions Hostlag Rejoinhold Solobackup Localrefuse Gearowner Maptravel Loottrig Topicdrift): 1576 ok, 0 failed; the whole suite not yet run. Real build (tools/build-mcs.sh against the 2.1.7b dlls): compiled, `coretypes: ok`, no hook list change.
Nothing here has run in the game.
