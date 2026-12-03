# Design: tell player orders from game orders

Status: proposal, nothing built. The owner approves before any step below is started.
Game version read: 2.1.7b (member names and call sites read from `Assembly-CSharp.dll` with reflection; nothing run
in the game for this page). "IL" below means "read from the method's body", not seen in a game run.

## 1. The problem

Every order a unit starts goes through `UnitCommands.Run`. The mod's prefix decides whether it runs on this copy:

- `src/Main.cs:675-676` hooks `UnitCommands.Run(UnitCommand, bool, bool)` (falls back to `Run(UnitCommand)`);
  `RunPrefix` (`src/Main.cs:1884`) -> `Main.AllowLocalRun` (`src/Main.cs:899`) -> `GameBridge.OnLocalRun`
  (`src/Game/GameBridge.cs:151`) -> `Session.OnLocalCommand` (`src/Session.cs:662`).
- `OnLocalRun` lets through orders being replayed from the network (`ApplyingRemote`, `GameBridge.cs:153`) and every
  order outside the Default and Pause modes (cutscene, dialog: `GameBridge.cs:159-160`). The rest is decided by the
  unit (party member or not) and the order's **type**, never by who gave it:
  - non-party unit, or a host-decided kind (`AttackOfOpportunity`, `RunAway`, `SelfHarm`, `DoNothing`,
    `Protocol.IsHostDecided`, `src/Net/Protocol.cs:20,215`): the host runs and sends, a joined copy cancels
    (`Session.cs:669-677`);
  - a kind the mod cannot send: host only (`Session.cs:680-688`);
  - otherwise the **owner's** copy runs and sends, every other copy cancels: "cancelled here: belongs to ..."
    (`Session.cs:692`).
- The host refuses a client's order that is host-decided or for a character the sender does not own
  (`Session.cs:1398`). A joined copy runs every order the host sends (`Session.cs:1569`).

So an order the game itself gives a party member (its AI, a controller, a script) is treated like a click by the
player who happens to be at this keyboard. Two exceptions were added one at a time: confusion's own forced order
(`Confuse.HostDecides`, `src/Confuse.cs:24-30`; `GameBridge.Confuse.cs:188-198`), and the refusal line, which guesses
"was it a click?" from "selected and a key or mouse button this frame" (`GameBridge.Localrefuse.cs:67-82`).
Issue #428 (observed 2026-12-02): the host cancels the attack a confused character owned by player 2 makes
("UnitAttack: cancelled here: belongs to P...", twice), so the host never runs a confusion round for it.
Issue #378 (read from IL): the same cancel hits the party AI's orders while player 2's copy is in a full-screen window.

## 2. Order sources found in the game

Callers of `UnitCommands.Run` / `AddToQueue*` and constructors of `UnitCommand` subclasses in `Assembly-CSharp.dll`
(IL scan; console UI and cheats left out). "Today" is what the mod does with such an order for a party member owned
by player 2 (P2), read from the code above, not seen unless marked.

| # | Source (game member) | Order made | Today, for P2's character | Marked how (IL) |
|---|---|---|---|---|
| U1 | `ClickGroundHandler.RunCommand`, `ClickUnitHandler.OnClick`, `ClickMapObjectHandler.TryInteract`, `AreaTransitionController.RunUnitTransitionCommand` | MoveTo, Attack, LootUnit, InteractWithUnit/Object, AreaTransition | owner runs+sends; host cancels (observed 2026-11-27: "orders for a character the player does not own are refused") | sets `UnitCommand.CreatedByPlayer = true` |
| U2 | `ClickWithSelectedAbilityHandler.OnClick`, `MechanicActionBarSlot{Ability,Item,MemorizedSpell,SpontaneusSpell,SpontaneusConvertedSpell}.OnClick`, `QuickBarButton` lambdas, `InteractiveObjectOvertipController.OnClick` | UseAbility, InteractWithObject | as U1 | **no** `CreatedByPlayer` (no store found) |
| A1 | `AiBrainController.SelectAction` (from `TickBrain`) via `BlueprintAiAttack/CastSpell/Touch/SwitchWeapon/Follow.CreateCommand` | Attack, UseAbility, MoveTo, SwitchWeaponSet, Follow | owner's brain runs+sends; host's brain order cancelled (#378, `LocalRefuseOrder` comment) | `UnitCommand.AiAction` set (`set_AiAction` called only by `SelectAction`, `TryUseCustomHandler`, `TryUseSpecialHandlers`) |
| A2 | `UnitConfusionController.TickOnUnit` / `AttackNearest` / `DoNothing` / `SelfHarm` | Attack or UseAbility, DoNothing, SelfHarm | forced order host-decided (#287, `UnitPartConfusion.Cmd` identity); an attack that is not `part.Cmd` is cancelled on the host (observed, #428) | `UnitPartConfusion.Cmd`; `RetainControl` raises `PreventDirectControl` |
| A3 | `UnitFearController.TickOnUnit` (unit `IsPanicked`, set from condition Frightened) | MoveTo to `GetPointForMove` | a plain Move: owner runs+sends, host cancels; each copy picks its own flee point (guess: random) | none on the order; `UnitState.IsPanicked` makes `IsDirectlyControllable` false |
| A4 | Charm/domination: `ChangeFaction.OnTurnOn` -> `SwitchFactions` + `PreventDirectControl`; the brain (A1) then fights for the other side | as A1 | as A1: P2's copy chooses what the dominated companion does (guess: it stays in `ControllableCharacters`, whose list `Player.AddCharacterToLists` builds without a faction check) | `AiAction`; `IsDirectlyControllable` false |
| A5 | `SummonedUnitsController.TickUnitFollowMaster`, `StalkerUnitController.HandleUnitLeaveCombat`, `UnitRoamingController.TickOnUnit`, `UnitCombatState.ReturnToStartingPositionIfNeeded` | MoveTo, Attack | summons are not in `ControllableCharacters` (`AddCharacterToLists` adds party and pets only), so they are non-party: host decides; pets are party | none |
| S1 | `ActionList` actions `RunCommand.RunAction`, `AttackCommand.RunAction`, `GameHelper.BeginAttack` | MoveTo, Attack | owner's copy runs+sends **if its copy of the script ran**; the host's is cancelled (`docs/research/scripted-actions.md:56,144,257`) | none on the order; the mod already hooks `ActionList.Run` (`Main.cs:386`, log only) |
| S2 | Cutscene commands `CommandMoveUnit/MoveParty/MoveByPath/MoveUnitInCamp/UnitAttack/UnitCastSpell` | MoveTo, MoveAlongPath, RunAway, Attack, UseAbility | in Cutscene mode: unguarded on every copy (`GameBridge.cs:159`); a cutscene playing in Default mode: as S1 (guess: the host's cutscene can wait for a move it cancelled) | `UnitCommand.Cutscene`, stored only in the constructor from `ElementsContext.GetData` |
| R1 | `UnitCombatState.AttackOfOpportunity` | AttackOfOpportunity | host-decided by kind | type |
| R2 | Follow-ups queued by a running order: `UnitUseAbility.OnAction` (touch -> Attack), `AbilityCustomCharge`, `AbilityEffectStickyTouch.Apply`, `AbilityCustomDweomerLeap`, `DweomerLeapLogic`, `FastBombs.HandleUnitCommandDidAct`, `KineticistController.TryRunGatherPowerAction/...BladeActivation`, `ActivatableAbility.OnTurnOn` | Attack, UseAbility, ActivateAbility | the host replays P2's parent order, then **cancels the follow-up** as P2's (guess: a charge or touch spell does its move but not its attack on the host); P2's copy sends it as a second order | `AddToQueueFirst` (-> `AddToQueueOrRun` -> `Run`) during the parent's tick |
| R3 | `RestInteraction.OnInteract`, `CampPositionsSelector.MoveParty`, `CampPlaceView` | ApproachCamp, MoveTo | ApproachCamp not sent (host only); MoveTo as U1 | none |
| M1 | The mod: `Execute` (`GameBridge.cs:547-674`), Stop/Hold (#377), bot actions | any | runs (`ApplyingRemote`) | the mod's own flag |

Also seen: `UnitEntityData.IsDirectlyControllable` (IL) is false when the faction is not controllable, the unit is
panicked, detached, has `PreventDirectControl` (confusion, `ChangeFaction`, `ResurrectionLogic`), or is a summon
whose `UnitPartSummonedMonster` says so; `IsAIEnabled` is `!IsDirectlyControllable || m_AiEnabled` (the party AI
switch, `AiSwitchButton`). Cowering (`UnitCondition.Cowering`) has no order source of its own (guess: it only stops
action). Turn-based mode: `TurnController` uses `IsDirectlyControllable` to hand a turn to the brain; the client
skips the brain on a turn held for the host (`GameBridge.Tbmore.cs:270-280`).

## 3. Proposal: one origin per order, decided once

A game-free `src/Orderorigin.cs` (with `tests/OrderoriginTest.cs`) holds two pure functions.

**Classify(facts) -> origin.** `GameBridge.OnLocalRun` reads the facts (cheap field reads, no new message) and passes
them in; the first rule that matches wins:

| Origin | Facts that decide it | Covers |
|---|---|---|
| `Remote` | `ApplyingRemote` | M1 |
| `Reaction` | host-decided type (AoO, RunAway, SelfHarm, DoNothing), or queued while the same unit's running order acts (a "follow-up" depth counter set around `UnitCommand` ticks - guess, needs a hook; first version: `AddToQueueFirst` caller scope) | R1, R2 |
| `Script` | inside `ActionList.Run` (depth counter on the existing hook) or `UnitCommand.Cutscene` | S1, S2 |
| `GameAi` | `cmd.AiAction != null`, or the order is `UnitPartConfusion.Cmd`, or inside `UnitConfusionController`/`UnitFearController.TickOnUnit` (scope flag; confusion's hook exists), or the unit is not `IsDirectlyControllable` | A1-A5 |
| `PlayerUi` | `cmd.CreatedByPlayer`, or inside a UI click scope (prefix/postfix flag on the U2 handlers), or the existing "selected + input this frame" test as last resort | U1, U2 |
| `Unknown` | none of the above | logged once per order type and caller; treated as today |

`GameAi` also carries **control lost** = the unit is not `IsDirectlyControllable` or is confused/panicked. That one
bit separates "party AI helping its owner" (A1 with the AI switch on) from "the rules took the character away"
(A2-A4).

**Decide(origin, controlLost, isParty, mode, owner, ownerAway) -> verdict** (run+send, run only, cancel):

| Origin | Which copy runs it | Sent? |
|---|---|---|
| `PlayerUi`, party member | the owner's copy; others cancel and show the refusal line (now exact, not the input guess) | yes, by the owner |
| `PlayerUi`, non-party (own summon) | today: host only. Open question for the owner: let a summon follow its caster's owner (separate issue; IL says P2's clicks on their summon are cancelled on their own copy - not seen) | |
| `GameAi`, control lost (confusion, charm, domination, fear) | **host**, whoever owns the unit; joined copies cancel their own | yes, by the host (a joined copy already runs any host order, `Session.cs:1569`) |
| `GameAi`, party AI, owner's copy running | the owner's copy (today's behaviour, now stated) | yes, by the owner |
| `GameAi`, party AI, owner away (window, Esc, background: the activity code on the keep-alive) | host until the owner is back (#378 option 1) | yes, by the host |
| `GameAi`, non-party | host (today) | yes |
| `Script` | host for every unit; joined copies cancel their own (a story script's result is the host's, as for area changes #371/#419) | yes, if the kind is sendable |
| `Reaction`, host-decided type | host (today) | yes |
| `Reaction`, follow-up | every copy that ran the parent order runs its own follow-up; nobody sends or cancels it (the outcome is the host's anyway) | no |
| `Remote` | runs | no |
| `Unknown` | today's rule | as today |

The host's check on incoming orders (`Session.cs:1398`) stays as it is: a client only ever sends `PlayerUi` or
owner-side `GameAi` orders, both of which it owns. A wire field for the origin is not needed; if wanted for logs
later, it is a protocol bump of its own.

## 4. Feature switches

- `orderorigin` (F, default on, one copy): classify and log only. The order log line becomes
  `Order for X - UnitAttack [ai, control lost]: cancelled here: belongs to ...`; `last-order` and the blackbox record
  the origin. Changes nothing a player sees.
- `orderhost` (O, opt-in, **both copies**, in `FeatureSwitches.BothCopies`): control-lost AI and script orders run on
  the host; follow-ups run locally. Supersedes the narrow #428 rule, which stays the fallback while `orderhost` is off.
- `owneraway` (O, opt-in, both copies): #378's host fallback for party AI.

## 5. Tests

**Fake game (suite):** `OrderoriginTest`: one row per case U1-M1 for `Classify` (facts -> origin) and a table for
`Decide` (origin x control lost x host/client x owner/not x owner away -> verdict), including precedence (a confused
unit's click-free AI order inside an `ActionList` is `Script`; `ApplyingRemote` beats all). `LoopbackTest`: a host
and a client session, P2 owns unit u: a `GameAi` control-lost Attack on the host runs and reaches the client; the
same on the client is cancelled; a `PlayerUi` order on the host for u is cancelled with "belongs to". `WiringTest`:
the new hooks have `HookOwners` entries; `tools/hook-inventory` expectations updated. `GameApiStubs.cs`:
`UnitCommand.CreatedByPlayer`, `AiAction`, `Cutscene`; `UnitEntityData.IsDirectlyControllable`, `PreventDirectControl`;
`UnitState.IsPanicked`.

**Game (bot scenarios, both copies, P2 owns the victim; each scenario's pass line is "the host's order log names
the origin and the verdict in the table, and the count of `[unknown]` lines is 0"):**
1. `confusion`, `confusion-cast` (exist) with `orderhost` on: host shows `[ai, control lost]: host decides: run and
   sent` for every forced and AI order; the client's `confusion-state ... follows` passes (#428's wanted result).
2. `charm-p2` (new): domination or charm buff on P2's character (`buff list domin` to find it) next to an enemy;
   with `orderhost` on, the host decides the dominated character's attacks; off: P2's copy does (logged).
3. `fear-p2` (new): a Frightened buff; host's flee MoveTo `[ai, control lost]`, both copies' positions within 2 m.
4. `party-ai-p2` (new, from #378): AI switch on for P2's character in a fight; P2's copy sends `[ai]` orders; then
   `C fullscreen inventory` 15 s with `owneraway` on: the host's `attacks-by` count grows.
5. `script-move-p2` (new): a bot action runs an `ActionList` with `RunCommand` on P2's character: `[script]`, run on
   the host, the character arrives on both copies.
6. `charge-p2` / `touch-p2` (new): P2 casts a touch spell or charges: host log shows the follow-up Attack as
   `[reaction]` run here, not cancelled; the enemy takes one hit, not two.
7. Regression `clicks` (existing order scenarios plus an action-bar cast by both players): every player order is
   `[player]`, verdicts unchanged.

## 6. Migration, one pull request each

1. `Orderorigin.cs` + tests; `OnLocalRun` classifies from fields only (`CreatedByPlayer`, `AiAction`, `Cutscene`,
   `IsDirectlyControllable`, confusion part, `ApplyingRemote`) and logs; switch `orderorigin`. No new hook, no
   behaviour change. Game run: scenarios 1-7 with logs only, to fill section 2's "observed" column.
2. Scope flags: `ActionList.Run` depth (reuse the autonomy hook pair, `Main.cs:386`), confusion/fear controller scope,
   UI click scope on the U2 handlers. Still log only; `[unknown]` count must fall to near 0 in the same run.
3. `orderhost`: control-lost `GameAi` -> host. Folds #428's narrow rule in.
4. `orderhost`: `Script` -> host.
5. `orderhost`: follow-ups run locally, not sent.
6. `owneraway`: #378.
7. Owner decides on summons (section 3) and, if wanted, the origin on the wire.

## 7. Risks

- Missing flags: `CreatedByPlayer` is not set for ability clicks (U2, IL), so step 1 alone would call those
  `Unknown` (treated as today, so no harm) until step 2's UI scope.
- Double orders: a copy that should cancel but does not (a missed `Script` or `GameAi`) runs its own order next to
  the host's. Each step is behind a switch and checked by the "no `[unknown]`, one hit not two" lines.
- Order of hooks: the mod loader's Harmony runs every prefix even when one returned false; the new scope prefixes
  only set flags and must not assume the original ran (clear them in a postfix and on a frame start).
- Control-lost state can differ between copies (a buff on one copy only, or each copy's own fear or confusion
  roll): a joined copy that thinks the unit is free sends AI or click orders the host's rule would not run there,
  and one that thinks it lost control cancels its own. Guess: fear and charm need host-sent state like
  `confusionhost` (scenarios 2-3 will show whether the copies disagree).
- Turn-based mode: the brain plays a non-controllable unit's turn; `orderhost` must agree with the turn hand-off in
  `GameBridge.Tbmore.cs` (whose turn is held for whom). Not checked here.
- Cutscene mode stays unguarded (`GameBridge.cs:159`); this design does not change it.
- Cost: classification is a few field reads per `UnitCommands.Run`; `Framecost` already measures the hook
  (`FcHookOrder`).

## Observed vs guessed

Observed in a game run: #428's cancelled confused attack; "orders for a character the player does not own are
refused" (2026-11-27). Read from the 2.1.7b IL: every call site, flag and list in section 2. Guessed and marked:
random flee points, a dominated companion staying in the party list, cancelled follow-ups on the host, a host
cutscene waiting on a cancelled move, cower having no order, P2's summon clicks being cancelled.
