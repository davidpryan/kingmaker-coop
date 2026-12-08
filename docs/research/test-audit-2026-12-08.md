# Test audit, 2026-12-08: can every test fail?

The owner asked whether every test can actually fail, and where the gaps are. This audit covers the game-free suite
(about 7,000 check lines, run with Mono) and the in-game bot scenarios (`tests/scenarios/*.txt`, 330 files). It was
done by reading the code and by running the suite and the mutation twins in the cloud. No game was run.

What changed in the same pull request is marked **fixed**. Everything else is a follow-up, ranked.

## 1. Summary

- The game-free suite has **no check that can never fail** (no `Check(true)`, `x == x`, `|| true` or
  catch-then-pass). Its weak spots were silent skips: about a dozen places returned early, or printed a line that
  nothing counted, when a source file or scenario folder was not found. The runner also never noticed a suite that
  ran **zero checks**. **Fixed**: the runner counts every check line per suite and fails a suite that printed none,
  and the silent skips are now `FAIL`s.
- Several full-suite failures that passed when run alone came from **timing and shared state**: switches left
  changed by earlier suites, fake clocks stepped faster than TCP delivered, and fixed sleeps. **Fixed** (section 4).
  The full suite run pinned to one busy CPU went from 6 failures to 0.
- The bot scenarios are where most "passes that test nothing" live. `expect-same` passes when both copies say `0` or
  `none`. Many actions answer `ok` when they found nothing to act on. An order acknowledgement ("ok: X ordered to
  cast ...") passed even when the session cancelled the order on that copy. A scenario whose steps all skipped, or
  that has no steps, read like a quiet pass. **Fixed** for the runner (section 3). Action-by-action fixes are listed as
  follow-ups (section 6).
- The mutation twins are the strongest evidence that the suite can fail: 196 of 196 run here were caught (section 5).
- Coverage gaps, ranked, are in section 7. The biggest: nothing tests 4 players in the game, and the decision, host-ask,
  party-ask and story-fix flows are unit-tested with one joined player only.

## 2. Game-free suite: findings

| Where | What | Status |
|---|---|---|
| `tests/LoopbackTest.cs` `Suites.RunAll` | A suite that ran 0 checks passed as "0 failed". Each suite has its own `Check` and `failed`, so nothing totalled checks. | **fixed**: `CheckCount` counts "ok"/"FAIL" lines per suite. A suite with none is a `FAIL [suites] X ran no checks`, and the total is printed. |
| `CalendarTest.cs:81`, `AttackrollTest.cs:170`, `StorychoiceTest.cs:69`, `FieldtripTest.cs:62` | `Check(true, "... not found, skipped")` | **fixed**: `Check(false, ...)` (the suite always runs from the repository) |
| `FieldtripTest.cs:152`, `HostaskTest.cs:135` | `if (repo == null) return;` with no line at all | **fixed** |
| `SpelltagTest.cs:349`, `HookcheckTest.cs:182`, `WiringTest.cs:778`, `AutobackupTest.cs:195` | printed "(skipped)", not counted | **fixed** |
| `FramecostTest.cs:206` | `TableEntries() >= 0`, a count that cannot be negative | **fixed**: `> 0` |
| `FuzzTest.cs:816-820` | a real crowd-fuzz "onesided" violation is cleared and counted as `KNOWN #389` unless `COOP_FUZZ_STRICT=1` | follow-up: cap how many are cleared, so a new regression of the same shape shows |
| `ChurnTest.cs:25`, `MaptravelTest.cs:132`, `LifeTest.cs:1401/1420`, `SpawnpaceTest.cs:163`, `FlagsigTest.cs:81/143`, `FramecostTest.cs:236` | allocation checks skip when the runtime has no `GC.GetAllocatedBytesForCurrentThread` | left: Mono 6.8 has it, so they run. A runtime without it would skip them quietly. |
| `LoopbackTest.cs:513` | checks `Applied != null`, but the message claims "applied in one step" | follow-up: assert the step count |
| `LoopbackTest.cs:290` | "waits that gave up on a message in flight" is only printed | follow-up: a wait that gave up can make a later "nothing happened" check pass for the wrong reason. Fail above a small number. |

## 3. Bot scenarios: what made a pass meaningless, and what changed in the runner

**Fixed in `src/TestBot.cs`:**

- **Order acknowledgements.** A bot action that gives an order answers "ok: X ordered to ..." as soon as the order is
  handed to the game. In the roll scenarios the session then cancelled it on that copy ("cancelled here: belongs to
  ..."), so whole scenarios passed while nothing ran. `Session` now counts orders it cancels (`LocalCancels`,
  `LastCancel`). The bot turns an "ok ... ordered to" (or "given a script move") answer into a `FAIL` when an order was
  cancelled on that copy during the action. A step that gives the order in order to see it refused ends with
  `may-cancel` (`summon-owner`, `script-move-p2`).
  - Found by this check: `arena-teleport` and `held-switch` used `C script-move` for the joined player's own walk.
    The session always cancels script moves on a joined copy, so the walk the scenario relies on never happened.
    They now use `C move`.
- **`expect-min <word> <n> [H|C|both] [or-skip]`.** The number after `<word>` must be at least `n`. A missing word,
  `none` or `nomark` counts as 0. With `or-skip`, a smaller number skips the rest of the scenario instead of failing
  it (for "this save has nothing to test").
- **`decisions <domain> [noskip] [noown] [min <n>]`.** `min` fails unless at least `n` items went through the host
  decision channel: the host's `sent`, the joined copy's `used`. `noown` fails when the joined copy rolled any itself.
  Before, `decisions` was always `ok` and read by eye.
- **Result file.** A scenario that passed and failed nothing gets `-- NOT TESTED` on its `SCENARIO` line. A scenario
  with no steps at all (e.g. `faction-swap.txt`, comments only) used to leave no line and now shows `SCENARIO x: no
  steps ran -- NOT TESTED`. A `NOT TESTED: a, b` line lists them. A scenario that only includes others is not
  listed.
- **Mode-check timeout.** A copy that never answered the start-mode check was a log line ("going on"). It is now a `FAIL`.
- `tools/gamerun.sh` marks such scenarios `NONE` and prints the `NOT TESTED` line. `tools/compare-results.py` reports a
  scenario that passed steps in the old run and passes or fails none now as a regression ("now tests nothing").

**Scenarios changed:**

- `ambush-wave`: `ambush-state` counted hostile units only, and the stand-in wave is spawned neutral. So `new` and
  `newnames` were 0 or `none` on both copies, and seven of ten `expect-same` lines compared 0 with 0. `new` now counts
  every unit outside the party that came since the mark (`GameBridge.Botambush.cs`), and the scenario has
  `expect-min new 2`. The zone words still prove nothing in a save without script zones (the header says so).
- `script-roll`: `H decisions script noskip min 40` and `C decisions script noskip noown min 40`. The header's
  by-eye pass rule ("used 40, own 0") is now asserted.

None of the bot changes has run in the game yet. They are covered by `BotTest` against the fake game only.

## 4. Flaky timing tests (fixed)

These failed now and then in full-suite runs and passed when run alone. They were reproduced by pinning the test
process to one CPU with busy loops on it: main failed 6 checks that way, this branch 0.

| Test | Cause | Fix |
|---|---|---|
| Verbs, alone | `SwitchesTest` and `HookcheckTest` ended with "all on" after safe mode, which leaves the opt-in switches off for every later suite. Verbs passed in the full run only because `rejoinhold` happened to be off. | Both reset to the defaults. The runner now starts every suite from the default switches and fails, by name, a suite that leaves a switch changed. |
| Syncpanel (PR 716) | 30 simulated seconds were stepped in about 0.4 s of real time over TCP with `Thread.Sleep(3)`, and the wait never waited for the joined copy's ping of the host, which the check reads | `TW.Nap` (waits for messages in flight, #300), and wait for that ping |
| Cadence (PR 711) | waited for in-flight messages only every 10th frame. A snapshot still in the send queue counts as a backlog, so the host held the next one back. | settle every frame; the `>= 90` bound unchanged |
| Saveworker | the handoff wait allowed about 1.5 s of real time for a 16 MB save built on worker threads | also allow up to 30 s of real time, stopping when done. The wall-clock benchmarks collect garbage first and take the best of up to 3. |
| Lanes, "a player's pause made during the loading pause" (`P2PTest.cs:1373`) | a **real bug**, not only a test race: a joined copy handles incoming messages before it reads the game's pause. A pause pressed between two frames was overwritten by a Pause message handled in the next frame (the host's echo of the player's own unpause, or with 3-4 players another player's change), so the press was never sent and every copy ended unpaused | fixed in `Session` (a press not yet sent goes out before a Pause message is applied; the message then counts as one that crossed it, #342). Regression test `WhopausedTest.PressBeforeMessage` (four copies, frame order fixed by hand, fails 3 of 3 checks on main), twin `pause_unsent_overwritten` (caught). |
| Syncpanel (again, under the mutation run's load) | port 12991 was shared with `DecisionsTest` and `LoadlimitTest`, whose hang test can leave a host listening: the panel test joined that host (its rows showed Loadlimit's "Alice") | its own port, 12998, and its waits end only after real time passed too (the first fix was lost when main was merged into PR 734; redone after CI shard 1/7 failed the ping check) |
| 14 other suites | the same `Thread.Sleep(3)` over real TCP | `TW.Nap(3)` |
| Framecost (`FramecostTest.cs:222`) | a 20 us bound over one ~2 ms measurement | fastest of 5 rounds |

Not changed (low risk, not reproduced): `LogfileTest.cs:269-282` (process-wide GC counts), `BlackboxTest.cs:893-902`,
`TicksampleTest.cs:52-60`.

## 5. Mutation twins

There are 262 twins (`tools/mutants/run.sh --list`), plus `pause_unsent_overwritten` from the pause fix, which
`WhopausedTest` catches. Run in the cloud on this branch, four at a time. The clean run first passed the whole suite
on all four ports, after the Syncpanel port fix; before it, two attempts stopped on that flake.

- On this machine a whole-suite run per twin takes 7-10 minutes, so all 262 would take about 7 hours. Each twin was
  therefore run first against the suites that cover its file. A twin those suites missed was then run against the
  whole suite.
- **Feature files (181 twins):** run against their own `<File>Test` suites. All 181 caught.
- **Session and network code (81 twins):** run against P2P, Life, Linkloss, Bot, Leave, Rescue, Recover, Feedback,
  Lanes, Time, Churn, Whopaused, SaveHold, Lag, Saveworker and Fuzz.
  - 15 were run: 7 caught; 8 were not caught by those suites and were run against the whole suite.
  - The 8 rerun on the whole suite, all caught: `proto_unknown_type`, `tcp_frame_unbounded`, `safecopy_short_kept`,
    `safefile_in_place`, `local_hostdecided_client_runs`, `local_unsynced_client_runs`, `snap_other_area` and
    `savedelta_have_unchecked`.
  - Several of those 8 are caught only by LoopbackTest's own checks, which cannot be picked with `--suites`. Four took
    8-9 minutes to fail: the protocol framing and SafeFile twins. They are guarded by one place in the suite, which is
    thin for code every message goes through (gap 6 below).
- **Not rerun here:** the other 66 Session twins. The last whole-suite run on main (#518) caught 231 of 231.
- **Result:** 196 of 196 twins run were caught, none missed. Twins show only that the rules someone thought to break
  are guarded. The gaps in section 7 are mostly code with no twin at all.
- **Faster runs:** most of a twin's run goes on the suites that run first (`Suites.First`) and LoopbackTest's own
  checks. A `--suites` list per twin file is a fast pre-pass; the final table still needs the whole suite.

## 6. Bot follow-ups, ranked (not changed here)

1. **`spawn-check`** (`src/Spawnwatch.cs:84-102`, 83 uses) answers `ok` with only its own state before the other
   copy reported, and `retry` stops there. Fail until the peer's report arrived.
2. **Loot**: `take-all` answers "ok: took 0 item(s) and 0 gold" even if the container was never opened
   (`GameBridge.cs:2988-3000`). `ident`/`objects` compare 0 with 0. Affects loot-chest, loot-differs, lootwin, field-loot.
   Add `expect-min` after take-all, or skip when nothing was taken.
3. **Books**: `book-state` says `cue none type none acting none` with no conversation, and `book-through` answers
   "the conversation has closed" when none was ever open (`Botscene.cs:352, 403-408`). Affects book-event,
   book-chain, book-chain-checks.
4. **Dialog checks**: `decisions dlgcheck` without `min` in dialog-check-twice, -decide, -chain, ch1-envoy-choice,
   ch6-pludok-fate, decide-epoch, re-trader-pick. zone-fight's `noskip` passes with zero decisions. Add `min 1` once
   a run shows the counts.
5. **influence-check**: `influence-print` puts "differs from the host's" inside an `ok` answer
   (`Influencecheck.cs:81`). Make it `fail:`.
6. **curse-buff**: the header promises the same `buffs` line on both copies, but there is no `expect-same`.
7. **Turn-based**: `tb-end-mine` answers "ok: nothing to end here" when no turn is running (`Tbset.cs:63-70`).
8. **Negative checks** pass when the thing never ran: `log-unseen` (pair it with a `log-seen` of the positive event)
   and `lanes-expect-paused off`.
9. **Print-only scenarios** that cannot fail except on a broken action: achievements-copy, portraits, script-lists,
   dialog-find-report, bp-dump, journal-refresh, save-parts, steam-join:28.
10. **Headers**: only 10 of 329 scenarios have a machine-read `# needs:`. The other ~315 write `# Needs:` as prose
    that nothing reads, so a save without what they need runs them anyway. `needs stairs` answers "ok: not checked".
11. **Timeouts that go on silently**: the busy hold (`TestBot.cs` ~513-520) lapses into the next step with no record,
    and a refused save is held 15 s, then the steps go on.
12. **Fixture builders** (`build-*`) save a fixture and assert nothing about it.

## 7. Coverage gaps, ranked

1. **4 players** (rechecked after PRs 683 and 700 merged): six scenarios need at least 3 copies (`n-join`, `n-drop`,
   `n-pause`, `n-dialog`, `n-standin`, `n-playreport`) and run on a 4-copy table too (`C*` lines reach every joined
   copy). None asks for 4, so nothing fails on a 3-copy table that only a fourth player would show. The 4-player soak
   with cycle scenarios is PR 709, still open. Smaller than it looked, but a 4-player-only check is still missing.
2. **One joined player in unit tests** of decisions, host asks, party asks, storyfix and snapdelta. Per-player acks,
   epochs and answers can cross-talk with more players. LinklossTest and FuzzTest do run 3 and 4 players.
3. **Shared per-player timers in `Session`** (`_awaitingSince`, `_awaitingReady`, `Loadlimit._peer`, `_mercBusy`;
   `docs/design/N-PLAYER.md` section 8) have no twin and no test with two slow joiners.
4. **Order ownership** has two twins (`host_order_owner`, `local_order_owner`). A third player's character, and
   ownership after rejoin in swapped order, are untested.
5. **Files with no twin** on the sync path: `Rng.cs`, `Saveasks.cs`, `Storychoice.cs`, `Zonesync.cs`, `Poolsync.cs`,
   `Pairing.cs`, `Entities.cs`, `Verbs.cs`, `Recordstream.cs`. `StateHash.cs` has 1 twin in 858 lines.
6. **Protocol**: no `ProtocolTest`. The message types SaveEnd, Inventory, LootTake, Equip, Bot and Flags appear in no
   test. A reflection-driven round trip of every `MsgType`, plus truncated and unknown frames, would cover it.
7. **Risk table**: risk 5 (non-party unit state outside combat) is not in the state hash and has no test. Risk 9
   (story travel not on the guarded list) has no test. Risks 6, 10 and 11 have no scenario on main (`onhit-proc`,
   `party-detach`, `item-trigger`). Cutscene scenarios (risk 2, High) assert only that the state hashes match.
8. **Switches with no scenario** naming them: `srhost`, `verbgate`, `entitytable`, `recstream` (the authority core),
   `itemtrig`, `saveworker`, `cloudskip`, `lobbysearch`. All 65 former opt-ins are on by default and none has run in
   the game. `features.md` marks only 5 as never run.
9. **MustMatch switches**: one twin (`bothsw_not_compared`) for about 20 switches.

Full sweep notes (per-file twin counts, switch lists, every scenario finding) were kept outside the repository. This
page holds what is needed to act.
