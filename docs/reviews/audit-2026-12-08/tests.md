# Audit: test and bot maintainability (2026-12-08, overnight)

Scope: the game-free suite (`tools/test*.sh`, `tests/LoopbackTest.cs` runner, `tests/*Test.cs`, `tests/GameApiStubs.cs`),
mutation twins and fuzzer, the in-game bot (`src/TestBot.cs`, `src/Bot*.cs`, `src/Game/GameBridge.Bot*.cs`,
`tests/scenarios/*.txt`) and `tools/`. Read-only; nothing was edited or committed in the repository.

**Measuring:** `mcs` is not installed in this container (`which mcs` exited 1), so no suite was timed. Wall-time figures
below are static counts [measured: grep/awk over the files] or estimates [guess]. Not repeated here:
`docs/reviews/2026-12-08-scenarios.md` (scenario content bugs, items 1-14) and `docs/design/N-PLAYER.md` section 9
(table harness, `C1..C3`/`C*`, `n-*` scenarios, `NplayerTest`); open PR 683 implements 9.3 and notes "METRICS keep C1's
counters only" (a reporting gap for four-copy tables; not repeated as a finding).

Tags: [read] = read in the file at that line; [measured] = counted by a command over the tree on 2026-12-08;
[guess] = not verified.

## Summary table

| # | Title | Risk | Effort | Timing | Small PR now? |
|---|---|---|---|---|---|
| 1 | The runner prints neither suite names nor per-suite times | low | S | safe now | **yes** |
| 2 | 27 network loops in 15 suites still use raw `Thread.Sleep(3)` (no #300 settle) | low | S | safe now | **yes** |
| 3 | `--changed` runs only BotTest for a scenario edit; 22 suites read scenario files | low | S | safe now | **yes** |
| 4 | Shard the whole suite over 3 processes with port offsets | low-med | S-M | safe now (needs owner OK on the rule) | after owner OK |
| 5 | `TW.Nap` sleeps a fixed time even when `Settle` already proves nothing is in flight | med | M | after #1 measures | no |
| 6 | No game-free check that a scenario's action words exist in the bot | low | S | safe now | **yes** |
| 7 | No ledger of which scenarios ever ran in the game: 53 of 303 appear in a committed result | low | M | safe now | yes (tool only) |
| 8 | 11,713 s of fixed `wait` in scenarios; no bot-wide time factor for slow tables | med | M | before the first 4-copy run (factor); rest after | factor: yes |
| 9 | Mutation twins: 247 in the code, last full run recorded 231; `MUT_SUITES` duplicates `COOP_TEST_ONLY` | low | S | safe now | yes |
| 10 | `COOP_STUBS` stub build is obsolete: 431 guards in 155 files, ~60% of game lines hidden | med | M | after 4-player is stable | rule change only |
| 11 | Fixed TCP ports reused across suites (12971 in 4 suites), no registry | low | S | safe now (check) | yes |
| 12 | Scenario headers: prose `# Needs:` (293 files) vs machine `# needs:` (10 files) | low | S | safe now | yes |
| 13 | Shared steps copied into 100+ scenarios; `include` is too heavy to share them | med | M | after PR 683 merges | no |
| 14 | 171 copies of `Check`, ~30 copies of `Fast`/`Until` in 9 variants | low | M | after 4-player is stable | no |
| 15 | `Check(true, "... skipped")` counts a skip as a pass | low | S | safe now | yes |
| 16 | Game-run tooling assumes the Mac; the game PC is Windows and cannot push | low | M | safe now | partly |
| 17 | Stale numbers in docs (checks, players in the fuzzer, twins) | low | S | safe now | **yes** |

---

## 1. The runner prints neither suite names nor per-suite times — small PR now

**Found.** `Suites.RunAll` invokes each suite with no header and no timing (`tests/LoopbackTest.cs:911-918`) [read].
`Check` lines are `ok   <text>` / `FAIL <text>` without the suite name (e.g. `tests/LoopbackTest.cs:232`, and the
171 copies of `Check` in `tests/`) [measured], so a `FAIL` line in `local/test-logs/last.log` does not say which
suite printed it, and nobody can say where the 9 minutes go: `docs/PLAN.md:112` already asks "profile the slowest
suites", and there is no data for it.

**Change (precise).** In `tests/LoopbackTest.cs`, `Suites.RunAll`, around the `Invoke`:
```csharp
Console.WriteLine("info [suite] " + t.Name);
var sw = System.Diagnostics.Stopwatch.StartNew();
try { bad += (int)RunOf(t).Invoke(null, null); }
catch (...) { ... }
Console.WriteLine("info [time] " + t.Name + " " + sw.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s");
```
Time `MainBody`'s own checks the same way (`info [time] LoopbackTest(own) ...`). In `tools/test-quiet.sh`, after the
summary, print the ten slowest: `grep '^info \[time\]' "$log" | sort -k4 -rn | head -10`. Optionally make the FAIL grep
show the suite: `awk '/^info \[suite\]/{s=$3} /^FAIL/{print s": "$0}' "$log"`. No check changes; count of `ok` lines
unchanged (`info` lines are not counted by test-quiet's `^ok ` grep, `tools/test-quiet.sh:58`).
**Benefit.** Every later speed-up (items 4, 5) can be measured; a FAIL names its suite. **Risk** low. **Effort** S.
**Timing** safe now.

## 2. 27 network loops in 15 suites still use raw `Thread.Sleep(3)` — small PR now

**Found.** #300 replaced fixed sleeps by `TW.Nap` (sleep, then `Transport.Settle` until nothing is in flight,
`tests/LoopbackTest.cs:204-222`) [read]. These helpers still step the fake clock over real TCP with a bare
`Thread.Sleep(3)`, so on a busy machine the fake clock can move on while a message is in flight — the exact flakiness
#300 fixed elsewhere [measured]:
BuffparamsTest:11, ConfuseTest:11-12, ConfusewireTest:11, DecisionsTest:596, HealthtrigTest:11, LoadinggapTest:12,
OrderoriginTest:203, PitwireTest:11, RewardhostTest:15-16, SaveDeltaTest:16,333,363,372,394,
SaveworkerTest:99,158,181,204,215,218, StealthTest:71-72, SyncbuttonTest:10, SyncpanelTest:11, ZonesyncTest:11
(all `tests/`). ConfuseTest, for one, runs `StartHost`/`Join` over TCP (`tests/ConfuseTest.cs:91`) [read].
HANDOFF "Things that bite" still lists timing checks under load [read: `HANDOFF.md`].

**Change (precise).** In exactly those lines, replace `Thread.Sleep(3)` with `TW.Nap(3)`. Leave
`SaveworkerTest.cs:31,46,127,136` and `SaveDeltaTest.cs:162` alone (they wait for a worker thread, not a socket).
Run the 15 suites with `COOP_TEST_PORT_OFFSET=<n> tools/test-quiet.sh Buffparams Confuse ...`, then the whole suite.
**Benefit.** Fewer load-dependent failures; `COOP_TEST_SLOW` then stretches these too. **Risk** low (Nap only adds a
wait that returns at once when nothing is in flight). **Effort** S. **Timing** safe now.

## 3. `--changed` runs only BotTest for a scenario edit — small PR now

**Found.** `tools/test-quiet.sh:27` maps `tests/scenarios/*` to `BotTest` only [read]. 22 other suites open scenario
files and check them (e.g. `tests/PartyxpTest.cs:90`, `SavebuffTest.cs:99`, `KillhostTest.cs:49`, `TbhostTest.cs:85`,
`InspectwireTest.cs:113`, plus AutobackupTest, BotcombatTest, BotpickTest, BotrestTest, CalendarTest, ClickhostTest,
FieldtripTest, FixtureTest, KingdomriskTest, KingdomstepsTest, LevelcheckTest, PartyaskTest, PartybotTest, SoakTest,
StoryfixTest, StorychoiceTest, WiringTest) [measured: grep for "scenarios" + a File read]. Many of the 40 open PRs
are scenario-only (e.g. 691, 692, 696, 705, 706) [read: `gh api .../pulls`], so `--changed` gives them false comfort.

**Change (precise).** In `changed_suites`, replace the `tests/scenarios/*)` arm with:
```bash
tests/scenarios/*) while IFS= read -r t; do suites+=("$(basename "$t" .cs)"); done < <(grep -l 'tests/scenarios' tests/*Test.cs); name="" ;;
```
(computed, so no list to keep). **Benefit.** Scenario PRs see the checks that read their files. **Risk** low.
**Effort** S. **Timing** safe now.

## 4. Shard the whole suite over three processes

**Found.** The whole suite is one process, ~9 min, "mostly waits" (`docs/PLAN.md:112`) [read]. Port offsets already
let several copies run at once (`src/Net/Transport.cs:127-138`), and the runner can already pick suites:
`COOP_TEST_ONLY` including `LoopbackTest` runs its own checks and then the named suites
(`tests/LoopbackTest.cs:290,869`) [read]. HANDOFF says three or four suites at once are fine [read]. Because the
time is waits, not CPU, three shards should give roughly 9 → 3-4 min [guess, measure with item 1 first].

**Change.** `tools/test-sharded.sh`: build once (`tools/test.sh --build`), list suites
(`grep -l 'static int Run()' tests/*Test.cs`), deal them into 3 shards balanced by the times from item 1 (keep
`LoopbackTest` and `Suites.First` in shard 0, because `Suites.First` says later suites assume those ran first,
`tests/LoopbackTest.cs:881-883`), run `COOP_TEST_ONLY=<shard> COOP_TEST_PORT_OFFSET=<base+1000*i> mono test.exe` in the
background, wait, sum `ok`/`FAIL`, and fail if the union of `info [suite]` names is not every suite (so nothing drops
out). Needs a one-line owner decision: AGENTS.md says a `COOP_TEST_ONLY` run "does not count as the run before a
commit"; a sharded run that covers every suite should count. **Benefit.** ~2-3x faster pre-commit runs for every
session and every agent. **Risk** low-med (a hidden order dependence between suites would show up as a new failure:
that is a finding, not a regression). **Effort** S-M. **Timing** safe now, after the owner's OK on the rule.

## 5. `TW.Nap` sleeps a fixed time even when `Settle` proves nothing is in flight

**Found.** `TW.Nap(ms)` = `Thread.Sleep(ms)` then `Transport.Settle` (`tests/LoopbackTest.cs:219-222`) [read]. With
`TestCounting` on, every TCP send is booked at enqueue and booked off on arrival
(`src/Net/Transport.cs:184,197,318,330`), and `Settle` spins until the book is empty (`:451-473`) [read]. For TCP the
leading fixed sleep therefore adds time without adding a guarantee [guess: holds unless a test depends on real time
passing]. Long loops multiply it: `Fast(900, ...)` at 0.5 s steps = 1,800 Naps (`tests/LoopbackTest.cs:3614,3653`),
RescueTest's `Fast(600)` at 0.25 s steps = 2,400 Naps (`:1067,1086`) [read]; the Nap sizes used are 1-20 ms in 120+
places and 100-900 ms in ten [measured]. Real time *does* matter where a test injects a `Stopwatch` clock
(`tests/LoopbackTest.cs:1065,1082,1095`) or uses `LagTransport` with its default real clock
(`src/Net/Transport.cs:589`).

**Change.** Behind an env var first (`COOP_TEST_NAP=settle`): Nap skips the fixed sleep and only settles. Run the
whole suite both ways with item 1's timings, then flip the default for the suites that pass unchanged, keeping the
sleep where a real clock is involved. Longer term, give RescueTest's sleep cases a fake `TransferClock`
(they already take one, `tests/LoopbackTest.cs:956`) instead of a `Stopwatch`. **Benefit.** Possibly most of the "8 of 9 minutes"
[guess]. **Risk** med (a test that silently needed real time passes vacuously or fails). **Effort** M.
**Timing** after item 1 has measured; not before.

## 6. No game-free check that scenario action words exist — small PR now

**Found.** A misspelled action is only found in the game: each `GameBridge.Bot*` part answers
`fail: unknown action '<w>'` (`src/Game/GameBridge.Itemstate.cs:717`, `Lanes.cs:79`) [read], i.e. one wasted step of
an owner-hour. 497 distinct action words are used in `tests/scenarios/` [measured]. Grepping the dispatch literals
(`w[0] ==/!= "x"`, `case "x"`, `StartsWith("x ")`) in `src/*.cs` and `src/Game/*.cs` finds every one of them today:
0 unknown [measured]. No action reference exists either (`docs/generated/` has codemap, features, game-members only)
[read].

**Change (precise).** In `tests/BotTest.cs`, next to the #54 header check (`:575-616`): read every
`src/*.cs` and `src/Game/*.cs` (repository root found as the other file checks do), collect
`Regex(@"(?:\w+\[0\]\s*[!=]=\s*|case\s+|StartsWith\()""([a-z0-9-]+) ?""")` literals; for each scenario line not
starting with `#`, strip `always `/`retry N `, take the word after a role letter (`^(H|C[0-9*]?)\s`, so PR 683's
`C1..C3`/`C*` also parse) or the first word, and `Check` that every word is in the set (list the unknown ones). Add
the same extraction to `tools/gen-docs.py` → `docs/generated/bot-actions.md` (word, file:line, the `usage =` string
when present, e.g. `GameBridge.Botpick.cs:55`). **Benefit.** Typos and actions renamed in a refactor fail in the
cloud, not at the Mac/PC. **Risk** low (a regex miss shows as a FAIL naming the word; fix the regex). **Effort** S.
**Timing** safe now (merge after or rebase on PR 683).

## 7. No ledger of which scenarios ever ran in the game

**Found.** 303 scenario files [measured]. HANDOFF keeps "never run in the game" as hand-written prose lists (run C,
run C additions, run B) [read: `HANDOFF.md`]. The result files of runs A-F are committed on branches
`runs/runA-094`, `runs/runB` ... `runs/runF` (58 result files); only **53 scenarios appear in any of them, 48 with a
run of 0 failed** [measured: `SCENARIO <name>: N passed, M failed` lines, `/tmp/runsx`]. Results from the Windows PC
(e.g. PR 704's "59 passed, 1 failed") are not on a runs branch [read]. 

**Change.** `tools/scenario-ledger.py`: read `result-*.txt` from `git show origin/runs/*:...` (or `local/runs/`),
emit `docs/generated/scenario-ledger.md` (scenario, last run id, build, passed/failed/skipped, never-run flag),
grouped by the `# features:` switch it covers. HANDOFF's lists then become "see the ledger". Add a `runs/<id>` branch
step to the Windows PC's run notes (it cannot push: commit the result files via the patch file, as PR 704 did).
**Benefit.** The owner's scarce game hours go to never-run scenarios by data, not memory; and a 4-player plan can
start from scenarios that pass with two. **Risk** low (generated, not committed). **Effort** M. **Timing** safe now.

## 8. 11,713 s of fixed waits in scenarios; no bot-wide time factor

**Found.** Summing `wait N` / `always wait N` over all files gives 11,713 s (3.25 h) of fixed waits, led by
deadline-ladder-late 260 s, backup-rolling 230 s, the kingdom-* files 164-181 s each [measured]. `always wait 45`
after `always H backup-load` appears 41 times (e.g. `build-ch3.txt`) [measured]: a guess at load time. Step limits
are literal too: `expect-instep 30` 246x, `expect-instep 90` 93x [measured]. The bot scales only its loading holds
(`HoldLimit`, `src/TestBot.cs:400-402`); `wait` is `_nextAt = _clock + N` (`:546-549`) and `ScenarioSettleSeconds`
is a constant 5 (`:121`) [read]. Two copies ran at ~8 fps (N-PLAYER 9.2); four copies on one PC will be slower, so
every literal tuned on two copies becomes a false FAIL source [guess].

**Change.** (a) Now, before the first 4-copy run: a run-wide factor (`slow: 1.5` line in `run.txt`, or
`autotest/slow.txt`) that multiplies `wait`, `retry` windows, `expect-instep` limits and the settle wait; print it on
the result's first line. Small, game-free in `TestBot.cs`, testable in BotTest. (b) Later: a `wait-loaded` step
(host and clients report not loading and area loaded) to replace the 41 `always wait 45`, and turn waits followed by
a read into `retry N` reads. **Benefit.** Fewer timing FAILs on tables; shorter runs. **Risk** med for (b) (changes
41+ files), low for (a). **Effort** S for (a), M for (b). **Timing** (a) safe now; (b) after 4-player is stable.

## 9. Mutation twins: 16 never verified; duplicated suite picking

**Found.** 247 distinct `Mut.On("...")` names in `src/` [measured]; the last whole-twin result recorded is "231 of 231
caught" (`PROGRESS.md:945`, #518) [read], so ~16 twins added since have no recorded caught/MISSED status [measured
difference]. `tools/mutants/Suites.cs` re-implements suite picking (`MUT_SUITES`, `:15-30`) that the runner now has
as `COOP_TEST_ONLY` (`tests/LoopbackTest.cs:885-899`) [read], with a different name format (full class names only).

**Change.** Overnight, run `tools/mutants/run.sh --offsets 3000,4000,5000 --report local/mutants.md` on the current
main and record the line in a progress entry. Then make `MutSuites.Main` set nothing itself and just call
`LoopbackTest.Main` with `COOP_TEST_ONLY` taken from `MUT_SUITES` (keep the old variable as an alias). **Benefit.**
Known twin coverage; one suite-picking code path. **Risk** low. **Effort** S. **Timing** safe now (the run), small PR
for the alias.

## 10. The `COOP_STUBS` stub build is obsolete

**Found.** `tests/GameApiStubs.cs` is 152 lines declaring 37 namespaces [measured]; `src/Game/` uses 45 game
namespaces the stubs do not declare (e.g. `Kingmaker.Achievements`, `Kingmaker.AreaLogic.Cutscenes`) [measured]. The
stub build compiles only because 431 `#if !COOP_STUBS` blocks in 155 of 175 `src/Game/*.cs` files plus `Main.cs` hide
the game code [measured]; roughly 60% of `src/Game` + `Main.cs` lines sit inside such blocks [measured, approximate:
nested `#else` counted crudely]. Meanwhile the real build runs in the cloud against the project's 2.1.7b libraries
with `coretypes: ok` (`docs/progress/2026-12-08-bpdump.md`) [read]. The stub build is not scripted (no tool calls
it; only `tools/test-files.sh:18` mentions the file) [measured], yet AGENTS.md asks agents to keep the stubs in step
with real signatures — work that protects nothing the real build does not.

**Change.** Owner decision first: drop the AGENTS.md rule "update `tests/GameApiStubs.cs`" and state that the type
check is `tools/build-mcs.sh` against the project's libraries. After 4-player is stable (it touches 156 files and
would conflict with most of the 40 open PRs), remove the `#if !COOP_STUBS` lines mechanically and delete the stubs.
**Benefit.** Less noise in every game-side file; no false "type-checked" claims. **Risk** med (mass edit; a build on
the Mac without the libraries loses its only offline check). **Effort** S (rule) / M (removal). **Timing** rule:
safe now with owner OK; removal: after 4-player is stable.

## 11. Fixed TCP ports reused across suites, with no registry

**Found.** Suites pick literal ports in their doc comments and code. Port 12971 is used by BuffparamsTest,
FixtureTest (`:56`), LoadinggapTest (`:19`) and SyncbuttonTest (`:13`); 12972 by LoadinggapTest and SyncbuttonTest;
12910-12919 by FieldtripTest (`:9`) and RescueTest in LoopbackTest; also 12979, 12990, 12991, 12994, 12995 shared
[measured: 5-digit literals per file, some literals such as 10000/12345/20000 are not ports]. Serially this works as
long as every socket closes; it blocks any in-process parallelism and makes a leaked listener fail an unrelated
later suite with a confusing message [guess]. The transport also listens on `IPAddress.Any` in tests
(`src/Net/Transport.cs:141`) [read], which on a Windows or Mac desktop raises a firewall prompt [guess].

**Change.** A `TestfilesTest`/`WiringTest` check that parses the "TCP port(s) N[, M]" / "range a-b" phrase every
network suite's summary already carries and fails on overlaps; or a tiny `TestPorts.Take(name, n)` allocator. Leave
`IPAddress.Any` (the game needs it) but consider `Loopback` when `TestCounting` is on. **Benefit.** Removes one class
of order-dependent failure; prerequisite for in-process parallel runs. **Risk** low. **Effort** S. **Timing** safe
now.

## 12. `# Needs:` prose vs `# needs:` machine header

**Found.** The parser matches the header name case-sensitively (`src/TestBot.cs:852-859`) [read]. 293 files carry a
prose `# Needs: any save ...` line; 10 carry the machine `# needs: vendor 300` / `steam` form [measured]. BotTest
validates only the lower-case form (`tests/BotTest.cs:597-613`) [read]. A writer who types `# Needs: vendor 300`
gets no need check and no warning.

**Change (precise).** In the same BotTest loop, for each `# Needs:` line split its value like `HeaderList` and FAIL
if the first item parses as `<NeedKind> <number>` or `steam...` ("did you mean lower-case `# needs:`?"). Do not
rename the 293 prose lines (conflicts with open PRs). **Benefit.** Removes a silent trap. **Risk** low. **Effort** S.
**Timing** safe now.

## 13. Shared steps copied into 100+ scenarios; `include` is too heavy to share them

**Found.** The same lines recur across files: `H pick mine 0` in 108 files, `H assign {mine} C` in 120,
`always H assign {mine} {mine.owner}` 121x, `always H cleanup` 95x, `H protect all` 45x [measured]. `include` makes a
full scenario boundary (settle wait, new marker, fresh counters, `src/TestBot.cs:1421-1425`) [read], so it cannot
share a three-line preamble. With tables (PR 683), many of these must change from `C` to a chosen seat or `C*`
[read: PR 683 body].

**Change.** A `use <snippet>` line that inlines `tests/scenarios/_snippets/<snippet>.txt` with `{arg}` tokens, no
boundary; BotTest checks every `use` resolves. Convert files gradually, newest first. **Benefit.** One place to change
the give-a-character-to-a-seat steps when tables land. **Risk** med (inlining must keep `always` semantics and step
indices in results). **Effort** M. **Timing** after PR 683 merges, preferably after 4-player is stable.

## 14. 171 copies of `Check`, ~30 copies of `Fast`/`Until` in 9 variants

**Found.** `static void Check(bool ok, string what)` is defined 171 times in `tests/` [measured]; `Fast` exists in 9
distinct bodies (step 0.25 or 0.5, `Nap` 2-6, raw `Sleep(3)`, with or without a `Clock`) across 26 files
[measured]. The variants differ by accident, not intent [guess], and item 2's bug lives in exactly these copies.

**Change.** A `tests/TestKit.cs` (game-free, auto-built) with `Check`, `Fast(step, nap, ...)`, `Until`, `Ever` and a
per-suite failure counter; new suites use it; old ones migrate when touched. **Benefit.** Less drift; one place for
item 5. **Risk** low. **Effort** M (touches many files). **Timing** after 4-player is stable (conflicts with open
PRs); new suites can use it at once.

## 15. `Check(true, "... skipped")` counts a skip as a pass

**Found.** `tests/AttackrollTest.cs:170`, `FieldtripTest.cs:62`, `CalendarTest.cs:81`, `StorychoiceTest.cs:69` print
`ok` when the repository files are not found [read]; `SavepathsTest.cs:117` is an unconditional `Check(true, ...)`
after a loop [read] (its loop's own checks do the work, so this one only pads the count). A run from the wrong folder
inflates `ok` and hides that the file checks never ran.

**Change (precise).** Print `info [skip] <text>` instead of `Check(true, ...)` in the four skip lines, and make
`tools/test-quiet.sh` show `^info \[skip\]` lines. Drop or keep `SavepathsTest:117` (cosmetic). **Benefit.** Honest
counts. **Risk** low. **Effort** S. **Timing** safe now.

## 16. Game-run tooling assumes the Mac; the game PC is Windows

**Found.** `tools/gamerun.sh start` says "run it on the Mac only" (`tools/gamerun.sh:8-10`) [read];
`docs/steam-bot.md:35-62` covers two macOS users [read]; the only Windows tooling is the installer
(`tools/windows-installer/install.ps1`) [measured]. The PC "cannot push" and sends patch files (PR 704 body) [read].
`docs/bpdump.md:63` already offers the bash command to a Windows user [read].

**Change.** Either document Git Bash as the supported shell on the PC (and test `gamerun.sh summary/collect` there),
or add a ~60-line `tools/gamerun.ps1` (write `run.txt`, wait for `result-<id>.txt`, copy results and logs into
`local/runs/<id>`, then print `git diff`-ready paths) plus a short "send results back" step that puts
`result-*.txt` into the patch. **Benefit.** Runs on the PC produce the same artefacts as the Mac runs; feeds item 7.
**Risk** low. **Effort** M. **Timing** safe now.

## 17. Stale numbers in docs — small PR now

**Found.** `CONTEXT.md:18` says "~5300 checks" [read]; the latest progress entry reports
"Whole suite 6503 ok" (`docs/progress/2026-12-08-bpdump.md`) [read]. `docs/fuzz.md:12` and `:118` say 1 or 2
players; the suite runs 20 seeds each with 3 and 4 joined players (`tests/FuzzTest.cs:1006-1011`) [read].
`docs/PLAN.md:109` says "231 of 231 caught" against 247 twins today [measured]. `docs/PLAN.md:112` asks for profiling
that item 1 enables.

**Change (precise).** CONTEXT.md: "~6500 checks"; docs/fuzz.md:12 "a host and 1 to 4 players (odd seeds 2, even
seeds 1 in the 100 default seeds; 20 fixed seeds each with 3 and 4)", :118 "1 to 4"; PLAN.md:109 "231 of 231 at
#518; 247 twins now, rerun pending". **Benefit.** Fewer wrong assumptions in new sessions. **Risk** low. **Effort** S.
**Timing** safe now (CONTEXT.md and PLAN.md edits are not in the "do not edit in a feature PR" list; HANDOFF/PROGRESS
are untouched).

---

## Suggested order

Tonight / next small PRs: 1, 2, 3, 6, 12, 15, 17 (each S, low risk, independent files except 1+15 both touch
`test-quiet.sh` lines far apart). Then: the twin run (9), the ledger (7), the bot time factor (8a) before the first
four-copy run, sharding (4) with the owner's OK, then measure and try 5. After 4-player is stable: 10 (removal), 13, 14.
