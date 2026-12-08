# Overnight audit 2026-12-08: what to improve, ranked by benefit against risk

Five read-only audits of `main` at `6729366`, run in parallel on 2026-12-08: architecture and layering, performance and
network volume at four players, robustness (errors, recovery, logging), four-player edge cases beyond
`docs/design/N-PLAYER.md` section 8, and test and bot maintainability. The full findings, each with `file:line`, are in
`docs/reviews/audit-2026-12-08/` (`architecture.md`, `performance.md`, `robustness.md`, `four-player.md`, `tests.md`).
This page is the ranked summary. **Nothing here has run in the game**; the top claims of each file were spot-checked
against the code by the session that wrote this page (four-player 1, architecture 1 and 2, robustness 1).

Codes: `A` architecture, `P` performance, `R` robustness, `F` four-player, `T` tests, followed by the item number in
that file. Risk = risk to stability of making the change. Effort S (hours), M (a day or two), L (a week or more).
Timing: **now** = safe to do while 4-player work goes on; **before M1** = should land before the first three-player
game run; **later** = wait until four players are stable (big refactors need the owner's OK first).

## 1. Fix before the first three- or four-player game run

| # | Item | Benefit | Risk | Effort | Timing |
|---|---|---|---|---|---|
| 1 | **F1** A save made for one player's join or resync is sent to every joined copy (`SendLatestSave` → `SendSaveFile`, no recipient list, `Session.cs:2919`); two bystanders get a loading screen and the host waits for the slowest | high: otherwise every join at 4 players reloads everyone | med | S-M | before M1 |
| 2 | **A1** Must-match switches only warn (`Session.cs:3181-3184`); one copy with a stray `switches.txt` hangs or desyncs on host-rolled features. Suggest: the host's values win for the session, in memory only | high at 4 copies | med | M | before M1 |
| 3 | **A2** The both-copies switch list is dropped without a log line past 400 characters (`Session.cs:3225`, `Joincheck.cs:53`); 20 names already take ~200 | stops a silent loss of the check as switches grow | low | S | now (small PR) |
| 4 | **A4** `storybox` needs both copies but is not `.MustMatch()` | one line | low | S | now (small PR) |
| 5 | **R1** A request whose host handler threw is still acknowledged `ok=1` (`Session.cs:2311-2312`, `4530-4532`): the asker's action vanishes silently; the stack trace is logged with no limit | visible failure instead of a silent one | low | S | now (small PR) |
| 6 | **R4** One unit that throws stops the whole snapshot on the host (`GameBridge.cs:796`) or the rest of the corrections and the rest of `Session.Update` on a joined copy (`:852`) | one bad unit no longer freezes sync for everyone | low | S | now (game side: needs a cloud build) |
| 7 | **F2** PR 700's stand-in takes over a player's characters while they are in their own inventory or level-up window (any full-screen window counts as away) | otherwise players lose control mid-equip | low | S | fix in PR 700 before merge |
| 8 | **F3** On a test table with one Steam account every joined copy is the same person (memory key = Steam id); breaks give-back, seats (PR 695) and the drop pause (PR 668) | the PC test table cannot test 4 players honestly without it | low | S | before the first 4-copy run |
| 9 | **A3** Two features share the message name `turns.end` (`Hostturns.cs:19`, `GameBridge.Turns.cs:64`); add a wiring check for duplicate topic names | prevents a latent "session ends" mix-up | low | S | now |
| 10 | **T8** Scenarios hold 11,713 s of fixed waits and the bot has no run-wide time factor; four copies on one PC will be slower | fewer false FAILs on the first 4-copy table | low | S | before the first 4-copy run |
| 11 | **F7, F9, F11** Two camp asks within a second can light two camp fires; the cap of 32 held orders is shared by all joiners; a full table with a lingering crashed connection refuses a substitute silently | each a small per-player fix | low | S | before M2 |

## 2. Performance at four players

| # | Item | Benefit | Risk | Effort | Timing |
|---|---|---|---|---|---|
| 12 | **P2** Steam sends wait up to one frame: the queue is handed to Steam only in `Poll` at the start of the next frame. Flush priority sends at the end of `Main.OnUpdate` | up to ~2 frames less on a player-to-player relay (~250 ms at 8 fps) | low | S | now (game side) |
| 13 | **P6** Log per-player snapshot bytes, keyframes vs deltas and changed fields in the five-minute line | tells where 4-player bandwidth goes before optimising it | none | S | now |
| 14 | **P1** Snapshots are built, encoded and merged once per joined player (`Snapdelta.cs:439-478`); a host-wide keyframe clock would let links on the same base share one delta | ~250 MB less host allocation per 15 min at 3 joiners [estimate] | med | M | own PR, before M2 |
| 15 | **P4, P5** Steam receive copies each 256 KB save piece ~6-7 times (`P2PTransport.cs:491-525`); Steam send copies each message once per peer | ~140 MB less garbage per 20 MB save on each joined copy | low / med | S / M | P4 now, P5 later |
| 16 | **P3, F4, F5, P10** Save hand-over: one recipient without the shared base turns the parts save into a whole save for everyone; the slowest connection (even a non-recipient) paces every save; a newcomer during a whole-party transfer is sent its tail | 2-3x less save traffic in mixed cases | med | M | after M1 |
| 17 | **P7, P11, P12** Cache `AreaId`, measure sync-panel text only on change, remove small per-frame allocations | small, steady GC relief | low | S | now |
| 18 | **P9** The host's 50 MB recording ring holds only ~15 min at 3 joiners | keeps desync diagnosis possible at 4 players | low | S | before M2 |

Earlier proposals checked in the code (P section 3): `docs/research/speed.md` items 1, 2, 4, 5, 6, 11 and
`docs/design/efficiency.md` stages 1-5 (parts) are done; speed.md 7, 9, 15, efficiency F, G, H and N-PLAYER N3 are not.
Correction for the owner: N-PLAYER.md N2 / section 7.6 says the Steam save upload budget is shared by all peers; the code
gives each peer its own budget, and the real limit is the slowest recipient (P10).

## 3. Robustness hardening (no behaviour change for a healthy session)

| # | Item | Benefit | Risk | Effort | Timing |
|---|---|---|---|---|---|
| 19 | **R2** 76 hook catch blocks discard errors silently, many on dice and outcome decisions; add a `HookFaults` counter that logs the first stack per hook | desyncs from a failing hook leave a trace | low | S | now |
| 20 | **R3** Repeating errors log a full stack every frame (`Main.cs:1132`, `Session.cs:1033`, `GameBridge.cs:338`, `Main.cs:1179`); one limiter like `NoteHandlerFailure` | log size, frame time | low | S | now |
| 21 | **A6, R10, A5** A tick or part that throws keeps throwing every frame; a failed `Install*Hooks` leaves its switch on with no hooks. Add a breaker that switches the feature off for the run and says so | turns a stream of errors into one clear notice | low-med | S-M | now (breaker inside the Cadence planner if it lands) |
| 22 | **R5** One failing step in `Session.Update` skips the rest (pause sync, keep-alives, timeouts); `StopFor` can stop half-way on a disposed transport | | low | S | after PRs 668 and 695 land (same lines) |
| 23 | **R6, R7** One error while accepting a Steam invite turns Steam off for the run (`Main.cs:1125`); a failed reload can leave the old build's hooks installed (`Main.cs:918-932`) | | low | S | now |
| 24 | **R8, R9** The host kicks a player after 50 handler failures a minute without naming the topic; a newcomer whose Hello fails retries every 10 s with no reason given | diagnosable kicks | low | S | after PR 695 |
| 25 | **R11-R15** Encoder does not enforce the decoder's 5000-value limit; storing the host's save can block the main thread 120 s; `_lootwinDropUnit` frame guard; no TCP outbox cap; every log line written twice | | low | S each | now, as one small batch |

## 4. Tests and bot

| # | Item | Benefit | Risk | Effort | Timing |
|---|---|---|---|---|---|
| 26 | **T1** The runner prints no suite names or per-suite times (`LoopbackTest.cs:911-918`) | first step to cutting the 9-minute suite | none | S | now |
| 27 | **T2** 27 network wait loops in 15 suites still use bare `Thread.Sleep(3)` instead of `TW.Nap` (#300) | fewer timing flakes | low | S | now |
| 28 | **T3, T6** `--changed` runs only BotTest for a scenario edit (22 suites read scenarios); no offline check that a scenario's action words exist | catches scenario typos in the cloud, not in the game | low | S | now (T6 after PR 683 for `C1-C3`) |
| 29 | **A11** Suites leave switches and static state behind for later suites; reset before each suite and report leaks | fewer order-dependent results | low | S | now |
| 30 | **T4** Shard the whole suite over three processes with port offsets (~9 min → 3-4 min [guess]) | faster rounds | low-med | S-M | **owner's OK**: may a sharded run count as the whole-suite run? |
| 31 | **T7** A generated ledger of which scenarios ever ran in the game (53 of 303 appear in a committed result) instead of the hand-kept lists in HANDOFF.md | | low | M | now |
| 32 | **T9, T11, T12, T15, T16, T17, A12** Twin run (16 never verified), shared TCP ports, `# Needs:` vs `# needs:`, skips counted as passes, Mac-only game-run tools (the game PC is Windows), stale numbers in docs, gen-docs missing two switches | | none-low | S each | now |

## 5. Structure: after four players are stable, each with the owner's OK

| # | Item | Benefit | Risk | Effort |
|---|---|---|---|---|
| 33 | **A7** `Session.cs` (12k lines, touched by 477 of 924 commits since 2026-11-20). Cheapest safe step: a pure move of the separate classes after line 9076 (`FeatureSwitches`, phases, precheck, guard) into their own files, in a quiet window between merge waves. Splitting the `Session` class itself later | fewer merge conflicts | low (move) / high (split) | S / L |
| 34 | **A8, A9** Four central lists every feature edits (message chain, tick chain, hook installs, the single `Hooks` class) and five lists per message name; make them self-registering like `OwnerPart` (making `Hooks` partial changes a `src/Main.cs` rule) | parallel PRs stop colliding | med | L |
| 35 | **A10, A13, A14** Switches are process-global (tests cannot give host and joined copy different switches); dependencies between switches live only in prose; retire the "off" paths of proven switches and group the 16 report-only ones (153 switches, 59 never run in the game) | smaller test matrix | med | M |
| 36 | **T10, T13, T14** Drop the obsolete `COOP_STUBS` build (431 guards in 155 files); shared scenario steps; one `Check` helper instead of 171 copies | | med | M |
| 37 | **P5** Steam send framing once for all peers | | med | M |

## 6. Decisions for the owner

1. **A1**: should the host's must-match switches win for the session (in memory, nothing written), or should a join with
   differing switches be refused? Recommended: host wins, with a notice on the joined copy.
2. **T4**: may a run sharded over three processes count as the whole-suite run before a commit?
3. **T10**: drop the rule to keep the `COOP_STUBS` stub build updated now, and remove the guards after four players are stable?
4. **A7/A8**: approve the pure file move of the classes at the end of `Session.cs` for a quiet window, and later the
   self-registering chains (needs `Hooks` to become partial)?

## 6b. Decisions taken (2026-12-08, by the project's coordinator for the owner, who asked for as little intervention as possible)

1. A1: the host's must-match switches win for the session, logged loudly. Built (below).
2. T4: a sharded run counts as the whole-suite run if every suite runs and the results are combined. Not built yet.
3. T10: keep the stub build for now; revisit after four players are stable.
4. A7/A8: do not split `Session.cs` yet (many threads edit it); revisit after four players are stable.

## 7. Done in the pull request that adds this page

- **A2**: the both-copies switch list is read up to 4000 characters (`Session.BothSwitchesMaxLength`, `JoinCheck.Decode`),
  with a check that the list stays under a quarter of that.
- **A4**: `storybox` is marked `.MustMatch()` (and added to the list `RunBothSwitches` guards).
- **R1**: a tracked request whose host handler threw is answered `ok=0` with the reason `Session.HandlerFailedWhy`, so
  the asker sees a refusal line; a fake-game check in `RequestAcks` throws from the handler.
- **T1**: the runner prints one `info [suites] slowest:` line. First reading (cloud container, whole suite, 587 s of
  suite time): **P2PTest 194 s** (a third of the whole run), BotTest 59, LagTest 50, FuzzTest 33, WiringTest 26,
  AutobackupTest 25, RescueTest 21, TimeTest 20, LanesTest 17. P2PTest is the first place to look for T4/T5.

Whole suite on this branch: 6791 ok, 0 failed (`tools/test-quiet.sh`, 664 s). Nothing here has run in the game.

Second round, the items of section 1 (coordinator's go-ahead, 2026-12-08), each its own commit:

- **F1**: a save made for a join goes only to the joiners (and newcomers or urgent askers still waiting); travel,
  resync asks and requests not tied to one player still go to everyone (a resync's save stays everyone's so a player
  with automatic loading off keeps a copy, as `LoopbackTest` requires). Test `JoinSaveOnlyToJoiner`, twin `handoff_to_everyone`.
- **A1**: `FeatureInfo.HostSays`, in memory only, wins over the copy's own value for must-match switches; new client
  switch `hostswitches` (default on); a WARNING line in the log and the mod window; given back when the session ends;
  a switch changed on the joined copy mid-session takes the host's value again. Test `RunHostSwitches`, twin
  `host_switches_ignored`, scenario `host-switches` (never run in the game). The mod window does not yet mark a switch
  as "set by the host" (a `Main.cs` change, left for later).
- **R4**: per-unit catch in `GameBridge.Snapshot` and `ApplySnapshot` (compiled against the 2.1.7b libraries, coretypes ok).
- **A3**: `Hostturns` topics are now `hostturns.end` / `hostturns.kept`; `WiringTest` check 4b fails on two topic
  consts with the same value (shown to catch the old pair).
- **F9**: the held-order cap counts per player. **F7**: a second player's camp ask within 15 s of the first fire (or
  until camp starts) is answered "already going to camp (asked by X)" (`CampNotes.PlacingFor`, twin `camp_two_fires`).
- **T8**: `autotest/slow.txt` (1 to 5) multiplies every bot wait, retry window and expect-instep limit.
- **F3**: two joined players on one account are kept apart by account and name for the session (`NoteSharedKey`,
  `LinklossTest.OneAccount`, twin `shared_key_one_person`).
Whole suite after the second round: 6810 ok, 0 failed (`tools/test-quiet.sh`, 660 s).

- Not done: **F2** (PR 700's own thread), **F11** (needs PR 695's P2P cap first).
