# Checking a sync fix without a full run (2026-12-10)

A full in-game suite is about 8 h at four copies (`tools/fullsuite/README.md`), and while it runs the PC takes no other
job. This page ranks the ways to check a fix without it, cheapest first, with what each catches and what it saves.
Tags: **built** (in the repository and measured), **exists** (was there before this page), **proposed** (not built).

| # | Way | Where, how long | Catches | Saves |
|---|---|---|---|---|
| 1 | Fake-game suites, N players (**exists**), repro test first (**checklist**) | cloud or CI, seconds per suite, ~11 min whole | session rules, ordering, drift, 2-4 players, lag profiles, fuzz | a PC round trip per fix (10-40 min of chunk time, plus hours of queue when a full run holds the PC) |
| 2 | Replay of the game's own recordings (**exists**, collection **built**) | cloud, under 1 s per recording | how changed session code answers the exact messages a failing game run sent | the "rerun to get more logs" loop (30-60 min per round) |
| 3 | Scenario preflight (**built**) | cloud or PC, ~3 s for all 513 scenarios | scenario lines the bot fails on in every save: grammar, unknown words, wrong side | each caught line is a FAIL that would have cost a chunk slot and a rerun |
| 4 | Targeted PC runs (**exists**) | PC, minutes | the game itself, only the scenarios a change touches | 8 h -> minutes when the change maps (4-5 scenarios for 2 of 8 merges on 2026-12-09) |
| 5 | Fixture manifests (**proposed**) | cloud, seconds | names the save must hold: party members, NPCs, a founded kingdom, the fixture's DLC | about 12 of the 40 set-up FAILs of 2026-12-09 |
| 6 | Words-first handlers (**proposed**) | cloud (via 3) | widens 3 from 25 % of steps towards all | grows 3; the goto-area and `talk any` set-up FAILs of 2026-12-09 would have been caught |

## 1. Fake-game suites first (exists)

`tests/*Test.cs` run the real `Session` against `RecoverFakeGame` over `PartyHub` with up to four players, under the lag
profiles (`NetprofileTest`, `COOP_TEST_NET=full`) and the sync fuzzer (`docs/fuzz.md`). This is the industry's standard
shape for netcode (deterministic simulation of several peers in one process, with injected latency, loss and
reordering), and it is the fastest real check of a sync rule. The practice that saves the most PC time: **write the
failing fake-game test from the game run's log before the fix** (`docs/sync-lessons.md` checklist), so the fix is
proved in the cloud, and the PC run only confirms the game part (item 4). `tools/test-quiet.sh <Suite>` runs one in
seconds.

## 2. Replay the game run's recordings (exists; collection built)

Every copy records what it sent and received (switch `recording`, on by default) to
`Mods/KingmakerCoop/logs/recordings/rec-*.bbx`, but keeps only its newest five per role, so a later chunk pushed a
failing chunk's recordings out. **Built:** `tools/fullsuite/fullsuite.py` now copies each copy's recordings written
during a chunk into `<KC_OUT>/rec/<chunk>/<copy>/` whenever a scenario of that chunk failed or the chunk hung (its
`.out` says how many). Then, in the cloud:

```
tools/replay/build.sh
mono tools/replay/replay.exe timeline rec-...-host-....bbx --quiet          what happened, in order
mono tools/replay/replay.exe replay   rec-...-client-....bbx --role client  the recorded host messages into today's session code
mono tools/replay/replay.exe compare  <host.bbx> <client.bbx>               where the two copies' views part
```

Measured on a recording from the PC (2026-12-08, client, 322 records): `info` and the whole `replay` each under 0.2 s.
What it does not do: the game side is the fake game, so a bug inside a game hook still needs item 4.

## 3. Scenario preflight (built)

`tools/preflight/run.sh /mnt/project-files/gamelibs [--changed]` (README there). It runs each scenario line through the
mod's real bot handlers, built against the real game dlls, with the game stubbed out, and reports the lines the bot
answers with its own grammar, an unknown word or the wrong side. On the state of `tests/scenarios` that the 8 h run of
2026-12-09 used it reports `backup-restore` (`clock-ahead 3600`) and `deadline-rest` (`objective-deadline 7200`), two
of that run's FAILs; on main today it reports nothing, and it reported nothing false on seven older states. Run it
before handing scenarios to the PC (a PR that adds or changes a scenario: `--changed`). It cannot run in GitHub CI
(the game dlls never go to GitHub); it runs in any cloud session (project files) and on the PC.

### 3b. Static scenario checks (built 2026-12-10, in CI)

`tools/preflight/run.sh --static`: no game files, no build. Waited-for log lines must still be printed by `src/`;
fixture build and check steps must agree. See `tools/preflight/README.md`.

## 4. Targeted runs on the PC (exists)

`python tools/fullsuite/fullsuite.py --affected <base>` lists the scenarios a change needs; `KC_ONLY=a,b` with a PR's
DLL runs only those; the stable tier skips scenarios with a clean history. Keep these for the game half of a fix,
after items 1-3 have passed. Since 2026-12-10 a run checks the preflight first (gate) and `--rerun-failed` reruns only
the last run's failures, each alone after its fixture (tools/fullsuite/README.md).

## 5. Fixture manifests (proposed)

Of the 40 set-up FAILs of 2026-12-09, about 12 were names the save did not hold: `Kalikke` (twice), `Oleg` (twice),
"no kingdom founded" (twice), the Varnhold DLC (twice), a guest who "does not belong to this player" (four). One PC
job that loads each fixture tag and writes its `fixture-state` (party, area, chapter, kingdom, DLC, NPCs within reach)
to `tests/fixtures/manifests/<tag>.txt` would let a static check compare each scenario's `# fixture:` with the names it
uses, in seconds in CI. Not built: it needs that PC job first.

## 6. Words-first handlers (proposed)

Preflight sees a line's words only when its handler reads them before it looks at the game. Today 25 % of steps are
answered that way. `BotLocal` (256 verbs) was the largest blocker and was changed here (it reads the main character only
when there is a game); the next is `BotUnit` (120 verbs look up a party member before their other words). A rule for new
handlers, "check the words, then touch the game", makes every new verb preflight-checked at no cost.

## 7. The PC job queue (built 2026-12-10, not yet run on the PC)

Cloud threads no longer need a live session on the PC to get a game run. A thread submits a job (`tools/pcqueue/pcqueue.py submit`:
scenarios, or `--kind rerun-failed`, or a weekly `--kind full`) to the branch `pc-queue`; a runner on the PC builds the job's ref, runs
`tools/fullsuite` (preflight gate, stable tier, at most 4 copies) and pushes the status, the results and the scorecard's history back to
the same branch. Read `tools/pcqueue/README.md` for the commands, the job states and the install steps.

- What it saves: no Remote Control relay and no usage while the queue runs; a finished job is read with `pcqueue.py results`.
- What it does not do yet: the PC install (`install.ps1`, `HOLD` until the old queue ends) and the first job are still to do. Until then
  the game checks stay as in section 4.
- Checked here: `python3 -I tools/pcqueue/pcqueue.py --selftest` (fake build and runner against a local bare repo; in CI).
  Unverified until the first PC job: the build under Git Bash, `tasklist` detection, the bring-back scan and push from the PC.
- Readiness and hollow passes (a pass whose main steps were skipped counts as not passing) are read from the same history by
  `tools/scorecard` (`docs/progress/2026-12-10-hollow-passes.md`).

## Survey: approximations of the game, and plans (2026-12-10)

How mods and netcode are tested elsewhere without the full game, and what each would take here. Ranked by what it buys
per day of work. "Spiked" means tried in a cloud session today, with the result given.

### A. Fake game in-process (what the suite is) — exists
Others: Valheim and RimWorld mod kits publish "testing doubles" of the game's objects
(https://www.nuget.org/packages/Valheim.Testing.Doubles, https://www.nuget.org/packages/Zlepper.RimWorld.ModSdk.Testing);
netcode teams run several peers in one process with injected lag and loss. This repository already does both
(`RecoverFakeGame`, `PartyHub`, `LagTransport`, fuzz). Weak spot: the fake game is written from guesses about the game.
**Plan:** (1) repro test first for every sync bug from a run (process, today); (2) *contract checks*: a PC job runs the
bot's report verbs on each fixture and saves the answers; a suite asserts the fake game gives the same answers for the
same inputs, so a wrong guess in the fake shows up as a test failure, not as a green suite and a red game run.

### B. Static checks of scenarios and the runner — built in part
- Built: preflight (item 3 above); the runner's `--selftest`, the preflight line reader and the desync viewer's test
  now run in CI on every pull request (shard 0 of `tests`), as the hangs thread suggested.
- **Plan, half a day:** a *time budget* check: each scenario's worst case (its `wait`s, `retry N` x step time, fixture
  loads) against the chunk time limit `fullsuite.py` gives it, so a scenario that cannot finish in its slot is flagged
  in CI instead of hanging a chunk.
- **Plan, one PC job + half a day:** fixture manifests (item 5 above).

- From the combat thread (PR 901: 9 of its 10 failures were scenario mistakes): its **order lint** (a spawn check with
  no spawn before it, a wait with no reset) lives in that PR; preflight checks words, that lint checks order, and they
  do not overlap. **Plan, one day:** *assumption checks against the game data dumps* in the project files (`bpdump-out2/`,
  `blueprint-names.tsv`): a scenario's header names what it relies on ("this buff confuses", "this area has an exit
  to X") and a check reads the dump to confirm it. **Plan, half a day per bug:** turn the log lines of a failing run into a
  game-free fixture for the fake game (the same habit as A's repro test). **Plan, PC:** rerun a failing scenario alone
  right after its fixture load (`KC_ONLY=<name>`, one scenario per chunk) before calling it a mod bug, to rule out
  leftovers from the scenario before it.

### C. Recorded sessions, replayed — exists, collection built
Others: record/replay is the usual way to turn a one-off multiplayer bug into a repeatable test
(https://tessl.io/registry/testland/gameplay-recording-replay). Here `tools/replay` replays a `.bbx` into today's
session code in under a second, and the runner now keeps the recordings of failing chunks.
**Plan, one day:** a *replay corpus*: the recordings of a few dozen passing and failing scenarios (in the project files,
not on GitHub: they may hold player names) replayed against every PR's session code in a cloud session; a change in what
the client does with the same input is shown as a diff (golden master). Catches regressions in sync rules that no
scenario was written for.

### D. The game's own code under Mono, engine stubbed — spiked: works further than expected
Unity's engine calls are native, so the game cannot start outside Unity; but the game's C# can run if each native call
is replaced. Spiked today on the 2.1.7b dlls in `/mnt/project-files/gamelibs`:
1. Rewriting every native (internal-call) method of the `UnityEngine.*` dlls to return an empty value (Mono.Cecil,
   2,436 methods in CoreModule alone) plus `Application.dataPath` pointing at a folder: the game's static set-up runs.
2. The game's own save reader (`DefaultJsonSettings`, the same settings `SaveManager` uses) then reads a real fixture's
   `player.json` in about 1 s until it needs a blueprint.
3. Redirecting `ResourcesLibrary.TryGetBlueprint` to a stand-in that makes an empty blueprint of the right type from
   `blueprint-names.tsv` gets past most references; it stops at objects that are not in the names list (achievement data).
**Plan, two to three days:** a typed stand-in library (types from the names list and the bpdump, empty components),
then: load the host's and a joined copy's saves with the game's own types and run the mod's own state digest and
statehash code (`GameBridge.StateHash.cs`) on both, in the cloud. A further step (rules: attack rolls, buffs) needs the
blueprints' components, which only the bpdump has in part: weeks, uncertain; not recommended before the first two.

### E. Save files as the oracle, no game code — cheap
The saves are plain JSON in a zip. `src/StateHash.cs` already normalises and compares the game's JSON, game-free.
**Plan, half a day:** `tools/savediff <host.zks> <client.zks>`: the same comparison on two saved files; the bot saves on
every copy at the end of a failing scenario (one step, `H`/`C` `own-save`). Catches differences no scenario checks.

### F. The real game, headless or lighter, on the PC — guess, try once
Unity players accept `-batchmode -nographics` (https://docs.unity3d.com/Manual/desktop-headless-mode.html). The bot
reads real windows (loot, dialog, kingdom screen), so many scenarios may fail for the wrong reason [guess].
**Plan, 30 min of PC time:** one pair, joined copy headless, the stable-tier scenarios; keep it only if results match
the windowed pair and boot or load is faster. The gain is bounded: the cap is four copies, not the GPU.

### G. The real game in cloud containers — biggest gain, needs the owner
Kingmaker shipped a native Linux build. Copies under a virtual display with software rendering in cloud containers
would run the in-game suite in parallel shards, off the PC and past its four-copy cap (eight shards: ~8 h -> ~1 h, if a
software-rendered copy runs at a usable speed [guess]). Needs the owner's decision: the game's files in private cloud
storage, whether the Steam build starts without a Steam client (the bot's copies already talk TCP), and the license.
**Plan, one day spike after the owner's OK:** one copy boots to the main menu in a container and loads a fixture; then
a pair runs `precheck`.

### Built on 2026-12-10, second round (owner: "build 1-4")

- **Habits (1):** `tools/replay/corpus.sh <folder>` replays every recording under a folder (a failing chunk's
  `<KC_OUT>/rec/<chunk>/` as it is) and prints what today's code does with it; `docs/sync-lessons.md`'s checklist now
  asks for the repro test first and a replay of the run's recordings.
- **Replay tool fixed:** a replayed host refused every recorded player, because the fake game said game version 2.1.7
  and the recordings 2.1.7b; host replays of PC recordings sent 1 message of thousands. The replayed copy now takes
  game, mod, DLC and mod lists from the recording's header: 3280 of 3349 messages replayed for one host recording.
- **Time budget (B):** `worst_seconds()` in `tools/fullsuite/fullsuite.py`; `time_limit()` now covers the chunk's slowest
  scenario failing in full beside the others (at most 90 min). `python3 tools/fullsuite/fullsuite.py --budget` lists
  the 26 scenarios whose failing run could have been cut off and blamed as a hang under the old limit (17 min alone).
- **Save diff (E):** `tools/savediff/run.sh <host.zks> <other.zks>`: every JSON file of two saves, normalized with the
  live state check's rules (`StateHashRules.Default()`), differences with their paths; 0.3 s on a real fixture. A joined
  copy cannot save on its own (`own-save` is the host's), so its use is comparing saves that exist: a built fixture
  against a real save of the same point (docs/fixtures/BUILDING.md asks for exactly that), the host's handoff save
  against an older one, two hosts' saves after the same scenario on different builds. The live state check
  (`statehash-*`) already compares running copies.
- **Replay corpus (C):** `/mnt/project-files/replay-corpus/` holds 8 recordings from the PC (2026-12-08/09, hosts and
  joined copies); `tools/replay/corpus.sh /mnt/project-files/replay-corpus --check` replays all of them against
  today's code in about 2 s and shows a diff for each whose outputs changed (`--update` stores the new outputs once
  the change is intended). Tested by changing one log line in `Session.cs`: the check showed it.
  Found while building it: in 2 of the 4 joined-copy recordings, replayed state checks disagree with the recorded
  ones (12 of 57 match in one); a fake-game fidelity gap or a real difference, not traced yet.

### Recommended order
1. Built (above): A's habits, B's time budget, C's corpus, E's save diff.
2. D, the save model under Mono: under investigation in its own thread (two to three days; the spike says it is reachable).
3. G, the game in cloud containers: researched in its own thread; needs the owner's decisions. F only as a 30-minute check.

## Sources

Practice references read for this page: network-condition and rollback testing
(https://helpmetest.com/blog/netcode-lag-compensation-testing/), modding test kits (Valheim, RimWorld links above), gameplay record and replay
(https://tessl.io/registry/testland/gameplay-recording-replay), Unity headless mode
(https://docs.unity3d.com/Manual/desktop-headless-mode.html), multiplayer automation with several clients
(https://developers.meta.com/horizon/documentation/unity/xrsim-unity-automated-testing-multiplayer).
