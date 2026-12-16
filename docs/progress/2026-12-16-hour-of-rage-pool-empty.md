## 2026-12-16 — hour-of-rage-late(-4): the gate's pool must reach 0 (hidden defenders); pool-state expect, kill-pool with-hidden; lint pool-trigger-unemptied

PC job 2026-12-16-rerun-round9 (main 3f22df2b): hour-of-rage-late (44/3) and -4 (93/5) FAILED at `expect-min = 0 H -> host
'(no '=')'`: get-flag said "LebedaSceneShown not set here" (src/Flagunset.cs). Both `cutscene-last need EvilLebedaComes` failed
too ("no foreground cutscene started here or announced by the host"). So the flag was not merely unread: the trigger's
cutscene branch never ran.

Should the flag be set after the kill? Areas dump (BrevoyBorderlandsOutdoor, components[7]): SummonPoolTrigger on
BarbarianGateDefenders, Count 0, ChangeType Descending, no conditions; its branch "If Lander comes or Brevoy forces alive"
(step 7 checked FirstBrevoyGroup >= 1) runs UnlockFlag LebedaSceneShown and PlayCutscene EvilLebedaComes. Yes, if it runs.
[IL, 2.1.7b] SummonPoolTrigger.HandleUnitRemoved -> OnPoolChanged runs the actions only when `ISummonPool.Count == Count`;
SummonPoolsManager.HandleUnitDeath unregisters a dead unit from its pools (unless BlueprintSummonPool.DoNotRemoveDeadUnits);
HideUnit.RunAction only sets IsInGame false, so a hidden unit stays in its pool. The same area's ActivateTrigger (components[1])
hides the BarbarianGateDefenders pool, and kill-pool killed only members in the game. Most likely cause (guessed, not seen: no
run printed the pool's members): the fixture's pool still held hidden defenders, so killing the bot's one summoned member left
the count above 0 and the trigger never ran.

Changes (cause: scenario/tool set-up, not a sync bug):
- `pool-state <pool> [expect <n>]` now prints "(living in game a, hidden h, dead d)" and with `expect` FAILs unless the pool holds
  n members, naming hidden members and `with-hidden`. `kill-pool <pools> with-hidden` also kills hidden living members, putting
  them back in the game first (as HideUnit with Unhide). Game-free rule `src/Poolcount.cs`, `tests/PoolcountTest.cs` (16 checks);
  game parts in GameBridge.Poolsync.cs and GameBridge.BotTiming.cs only count and call.
- Both scenarios: `H kill-pool BarbarianGateDefenders with-hidden`, then `retry 20 H pool-state BarbarianGateDefenders expect 0`
  before the flag is read. The flag step and `cutscene-last need EvilLebedaComes` stay, so a pass proves the cutscene ran.
- Check: scenariolint `pool-trigger-unemptied` (a `cutscene-last ... need` or `expect-min =` after `kill-pool` with no
  `pool-state <pool> expect 0` between; flags both old scenarios; 3 new selftest cases, 1 updated).
- Verified: trigger, conditions and actions (areas dump); SummonPoolTrigger, SummonPoolsManager.HandleUnitDeath, HideUnit (IL);
  IsInGame setter, Descriptor.State.IsDead, ISummonPool.Units (already used by other parts; real build in preflight).
  Guessed: that hidden defenders are what kept the pool above 0; that a unit put back in the game and killed in the same frame
  dies the ordinary way (death event, unregister).
- If `pool-state ... expect 0` passes and the flag is still unset, the cause is elsewhere: bring back the host's log lines below.
- Ran: PoolcountTest 16 ok; scenariolint selftest 150 cases 0 wrong, lint 560 files 0 findings; preflight (gamelibs, real build)
  on both scenarios 0 findings; whole suite (see the PR).
- PC: rerun hour-of-rage-late, hour-of-rage-late-4 (fixture ch4-rage). Bring back:
  `pool-state|kill-pool|LebedaSceneShown|EvilLebedaComes|cutscene|Story flag`.
