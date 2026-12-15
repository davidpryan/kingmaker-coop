# Sync lessons: what the bugs of PRs 640-794 have in common

Written 2026-12-08 from a survey of about 60 bug fixes and reports (merged and open PRs 640-794, issues 744 and 745).
Most of those fixes were read from the IL and have not run in the game yet, so the classes say where bugs were
*found*, not that the fixes work. Read this before you write code that sends, takes or skips game state. The
checklist at the end is the short form.

## The classes, with how often each came up

| # | Class | Seen | Examples |
|---|---|---|---|
| 1 | The host's state is sent, but no state check compares it, so drift stays unnoticed | 6 | clock ahead (673), script zones and dialog history (676), kingdom days, buffs and decks (719), alignment (781); this survey added toggles, weapon sets and map objects |
| 2 | Each copy rolls its own dice or makes its own ids or objects | 11 | spell resistance, dispel and saves (670, 674, 678), conversation speaker and cue (681, 682), area scenes (675), dungeon stages and pack loot (690, 775) |
| 3 | The joined copy acts before the host's result arrives | 7 | spell resistance roll (761), zone condition (698), late zone events sent as "skip" (671), exit during a level-up (754) |
| 4 | A new or swapped unit or player gets the host as owner, or loses its id | 7 | twins Kalikke and Kanerah (784), same-name players (726, 740), stand-ins after a rehost (756), bot letters after a rejoin (779) |
| 5 | A removal, death or end is not carried over | 4 | unit removed in a script zone (664), sleeping units that do not die (711), enemy only on a joined copy (747) |
| 6 | A host-only event is not forwarded, or a joined copy's own event is refused | 2 | the epilogue's game over (763), trigger events (671) |
| 7 | A scenario fails because of its setup, not because of the mod | 11 | kingdom stats falling to zero over long day runs (749), no wait for a loot window (753), a fixture's party (781) |
| 8 | Code assumes one joined player | 13 | the conversation speaker falls back to the host (757-776), pick-up notes per item (764), save recipients (769), only the host's activity relayed (765) |

The biggest groups were class 8 in the newest work and class 2 in the work before it.

## Lessons

**1. Every value the host sends needs a second way to be put right.** A value sent only when it changes is lost
for good when one change is missed: a copy was loading, a third or fourth player joined after the change, or the
copy's own game changed the value back. For each value, either a state-check key compares it (`story.*` brings a
save or a repair; `info.*` is report-only), or the sender sends the whole value again every few seconds and when a
player arrives (`src/Backstop.cs`). Most bugs in class 1 were a value that had neither.
The survey fixed three such values: toggles and the weapon set in hand (sent on change only, so a third or fourth
player who joined later never got them) and map objects (a joined copy's own change after the host's last word
stayed). Each now has a backstop.
*Guard rail:* `src/Topicdrift.cs` and `tests/TopicdriftTest.cs`. Every message topic in the source must be declared
with its kind. A state or event topic must also say how drift is caught, with one of `Checked(key)`, `Resent(s)`,
`Because(why)` or `Gap(what)`. A new topic that is not declared fails the suite.

**2. If game code rolls dice or makes an id or object, only the host runs it.** The joined copy skips it and takes the
host's result: a decision on `src/Decisions.cs`, a units message, or a save. Look for `UnityEngine.Random`,
`Guid.NewGuid`, `PFStatefulRandom`, `RuleRollDice` and spawners in the method you hook and in everything it calls.
Search `docs/research/rng.md` and `docs/risks/game-data-scan.md` for the method first. Every fix in class 2 was a
method nobody had checked for randomness before it was found in a run or a scan.

**3. Waiting comes with every decision the host makes.** When a joined player's own character acts, its copy reaches
the roll about one round trip before the host. A rule made host-only (lesson 2) also needs a hold on the joined copy
until the host's result is in the store (`DecisionStore.Ready`, see `attackwait` and `srwait`), with a time limit and
a log line when the limit is reached. `srhost` shipped without its wait and needed `srwait` (761). Make the hold and
its twin part of the same pull request.

**4. Ownership is decided on purpose, never by default.** Any path that makes a unit or player id (the game replacing
a companion, a summon, a rejoin, a rehost, a stand-in, a second key-less player with the same name) must say who
owns the result. Falling back to the host is a bug, unless the player is away, and then it is written down. Keep an
owner keyed by the player's id, not by the unit's id, so it survives the game swapping units.

**5. Removals need a live path, not only the save.** The game often skips a removal, death or end on a joined copy
for its own reasons: units that are asleep, `RemoveUnit` skipped on the joined copy, buffs ended by a rule the copy
does not run. A one-sided unit, buff or bag has to be removed during play. Counting it in a state check is not
enough, because the last resort (loading the host's save) is limited and runs out in long sessions (747).

**6. Every end the host reaches is sent with its reason.** Game over, the end of a conversation, the end of a
cutscene, the end of a camp: map every reason the game has, not only the ones seen so far. Do not refuse a joined
copy's own end while the host's has not arrived yet (763: `GameOver(Won)` was `gameover-other`).

**7. A failing scenario is not a sync bug until its setup is ruled out.** Before you blame the mod, check the
fixture: the party, the DLC, the kingdom stats over long day runs, waits for windows, and whether a shortcut that
finds nothing should use `or-ok`. Write the setup a scenario needs in its header.

**8. Write for up to four players from the first line.** Key per-player state by the player's id. Never assume "the
other copy" or a single "player 2". A fallback goes to the first present player, host first, and never to the host
alone. A set of recipients is made when the action starts. Test every new rule with a host and three joined players
(the fake party has six members, `FakeGame.FullParty`).

## Second survey: the fixes of 2026-12-13 and 2026-12-14 (PRs 992-1034)

Seven real sync bugs, read from PC runs; each fix is in the cloud only so far. What they have in common, and where else the
same shape was looked for (sweep of 2026-12-14, `docs/progress/2026-12-14-lessons-sweep.md`):

| # | Shape | Bugs | Rule for new code |
|---|---|---|---|
| 9 | An order names an object the receiving copy does not have yet | attack at a kobold not yet in the host's area (orderwait, 992) | a relayed order waits, with a limit, for its target to exist here; a newer order replaces it |
| 10 | The game changes an order without making a new one | an attack moves to another enemy when its target dies (UnitAttack.UpdateTarget, 1021) | for every hooked command, check in the IL whether it can change its target or end itself inside the command; send that change as an order |
| 11 | A value is spent or changed on one copy only, by a path the sync does not watch | the host's character's toggle spent a use only on the host (party resources, 1010) | every counter (uses, charges, slots, xp, gold) has one sender for every character, not only for the units a feature first thought of |
| 12 | The host's figure is written once, then the copy's own game adds the same change on top | party xp after a conversation's GainExp (xphold, 1016) | a counter the game also changes locally is held to the host's last figure every tick while it differs (as `Alignsync.ClientTick`), not written once per message |
| 13 | A value is computed from a start captured at an event this copy missed | turn-based clock from a zero start (tbclock, 998) | a "start" field written only by a lifecycle event is checked when the state is entered another way |
| 14 | The host's game changes state another copy is the truth for | the host sold a shield worn by a joined player's character (geargone, this survey) | owner-truth state (equipment, toggles) needs a path for changes the host's game makes: detect, tell the owner, repeat until it is gone |
| 15 | Tables that only grow | joined copies' tables 473 -> 2000 in the 4-hour soak (1034 names the largest); the entity table kept an epoch for every summon ever made (bounded in this survey) | every per-unit, per-item or per-event table has a removal or a bound; ModTables counts only the session's own fields, so tables inside helper objects need their own bound and a count |

Also a test-side lesson (switch restore, 997): a memory of settings must read the values, not the text a file prints them as.

Places the sweep found with the shape of 12 (written once per host message, value the joined copy's own game could change),
not yet shown to drift: `stash.contents`, `lootwin.bag`, `local.ident` (item counts, each also under the item comparison) and
`spellprep.result`. Look at these first if a RESYNCED line names items in a stash, a dropped bag, identified items or prepared slots.

### Additions from the second review of the same week (2026-12-14, project file reviews/2026-12-14-bug-lessons.md)

| # | Shape | Seen | Rule for new code |
|---|---|---|---|
| 16 | A write to game state that the game refuses in some mode, read as success or as the player's own act | rejoin hold on the world map (1013), save in the kingdom screens (1028), fightclock's RepairHours outside ordinary play; **the pause relay itself** (fixed 2026-12-14, `src/Pauseback.cs`: a pause refused in a conversation, cutscene or on the world map went out as that player's unpause and unpaused every copy) | every write is read back before the mod draws a conclusion from it (`Rejoinhold.WhyNotPaused`, `Pauseback`) |
| 17 | A joined copy replays the host's start, but the game checks preconditions on the joined copy's own state | IgnoreRequiredSpeakers set on the host only (dlgfree), a start's flag set on the host only (1011), ShowOnce first cue (1027), turn-based start heard only in some modes | list what the started thing reads (statics, flags, history) and make it equal first |
| 18 | The state check calls a deliberate, temporary difference a drift | tablehold (1009) | a hold the sync makes on purpose takes its keys out of the catch-up count while it lasts |

Class 10 widened: **a fix that names a game call which chooses something (a target, a point, a branch) lists every other caller
of that call in the IL before it is closed.** For `UnitGroupMemory.Enemies` that list is `UnitAttack` (fixed, 1021),
`AbilityCustomCleave` (Cleave picks its later targets per copy), `ContextActionMeleeAttack` (Cleaving Finish, Blade Whirlwind),
`AbilityCustomFlashStep`, and the fear/confusion controllers and AI (already host-decided).
Class 12 widened: a value both copies compute while the host also sends it is held one of three ways: **suppress** the
local action (rewardhost), **enforce** the host's value while it differs (`Alignsync.ClientTick`, xphold), or keep an **echo
ledger** (`src/Flagecho.cs`). Say which one in the PR.

Open from that review, not changed yet (each needs a game run or the owner's call):
- Ability-delivered weapon attacks (Vital Strike, Charge, Overrun, Cleave) are not held for the host's dice:
  `GameBridge.Attackwait.cs` `SpellNeedsAttackRoll` holds only projectiles that need an attack roll and touch deliveries.
  Class 3; needs a scenario with such a feat to check in the game.
- Romance counters: `RomanceIncrease` writes through `BlueprintRomanceCounter.Increase`, which the flagecho hook does not see.
  The flag copy puts the host's value back, so a difference is short, but `Romancecheck.cs` ("a joined copy never runs the
  romance actions' outcomes itself") and `docs/research/scripted-actions.md` ("runs here too") disagree; one is wrong.
- Done 2026-12-15 (owner said yes to both): a refused conversation start's `BlueprintDialog.ReplaceActions` now runs on
  every copy from a live `dialog.replaced` (switch `dlgreplace`, `src/Dlgreplace.cs`), and a dialog history
  (`info.dialog.*`) that differs in two checks in a row is set to the host's list (switch `dialogfix`, `src/Dialogfix.cs`;
  the keys stay report-only, so a correction that fails never loads a save). Not run in the game yet.
- Soak tables: `Attackroll.MaxWaiting` and `Facing.MaxWatched` are the only caps of 2000 in `src/`, the number the joined
  copies' tables stopped at; read the next soak's minute line (PR 1034) before changing either.

## Checklist for a pull request that touches sync

- [ ] New message topic: declared in `src/Topicdrift.cs`, or in a `TopicPart` beside the feature, with how drift is caught.
- [ ] Value sent on change: also resent (`Backstop`) or compared by a state-check key.
- [ ] Hooked game method: checked for randomness, new ids and spawns (lesson 2); the joined copy skips it.
- [ ] A host decision: the joined copy waits for it (lesson 3), and the wait has a mutation twin.
- [ ] New unit or id: owner set on purpose (lesson 4).
- [ ] A removal, death or end: a live path on every copy (lessons 5 and 6).
- [ ] Tested with a host and three joined players (lesson 8).
- [ ] A relayed order: its target may not exist yet here (9), and the game may change it without a new order (10).
- [ ] A counter: the joined copy holds the host's figure every tick while it differs (12); every character has a sender (11).
- [ ] Owner-truth state: a change the host's game makes reaches the owner (14).
- [ ] A new table keyed by unit, item, event or time: removal or bound (15).
- [ ] A write to game state: read back before acting on it (16).
- [ ] A fix that names a game call which chooses something: its other callers in the IL listed (10).
- [ ] A value both copies compute while the host sends it: suppress, enforce or ledger, named (12).
- [ ] A fix for a bug seen in a game run: a fake-game test that fails without the fix came first, and the run's kept
      recordings were replayed against the fix (`tools/replay/corpus.sh <KC_OUT>/rec/<chunk>`; docs/fast-verification.md).
- [ ] The replay corpus still matches, or its changed outputs are the fix's intended effect (`tools/replay/corpus.sh
      /mnt/project-files/replay-corpus`, then `--update` once reviewed).
- [ ] A changed scenario passes `tools/preflight/run.sh --static` (CI) and, in a cloud session, the full preflight
      (`tools/preflight/run.sh /mnt/project-files/gamelibs --changed`) before it goes to the PC.
- [ ] A game run is asked for only for what the cloud cannot show; after a fix, the PC reruns only the failed
      scenarios (`fullsuite.py <dll> --rerun-failed`), not the whole suite.
- [ ] `tools/cloud-check.sh` passed (suite, preflight, replay corpus, and savemodel when the state check changed).
- [ ] A failing game run: compare the copies' state dumps first (`Mods/KingmakerCoop/logs/state/<run>-<scenario>-*`,
      `tools/savemodel/run.sh <Managed> digest <host folder> <joined folder>`); the differing fields name the drift.

- [ ] **Every mistake becomes a check.** A failure that was a test or set-up fault (not the mod) leaves behind the
      cheapest check that would have caught it: a rule in `tools/scenariolint/lint.py` (order of steps, with a selftest
      case), `tools/preflight` (words, log lines, fixtures), `tools/datacheck` (game data), a fail-fast rule in the bot
      (`TestBot.RetryNever` / `DeadEnd`), and a label in `tools/triage/triage.py` (with the chunk's `.out` in
      `tools/triage/testdata/`). Say in the progress file which one was added, or why none fits.
- [ ] After a PC run: `python3 -I tools/triage/triage.py <run folder>` first; read only what it lists as UNKNOWN.

## Known gaps (follow-up work)

These are the `Gap(...)` entries of `src/Topicdrift.cs`. The suite prints them as a note line, and fixing one means
changing its entry.

None open from the 2026-12-08 sweep. `cast.fizzle` was closed by switch `castwait` (`src/Castwait.cs`): a joined
player's own cast waits for the host's verdict ("went" or "lost") before its effects land, the shape of lesson 3.

Checked on 2026-12-08 and found already covered: `trigger.fired` (firings now travel on the host decision channel,
which holds them during loads) and `local.hostlist` (the ask for a save, `local.objects`, and the one-sided unit check).

Still open according to the PR texts: the dungeon DLC's other systems (`docs/research/dungeon-random.md`; pack deaths
are in PR 775), and a reaper for a dead summon dropped on one copy only (651).
