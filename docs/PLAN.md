# Development plan (from 0.9.4, written 2026-12-06)

How the work continues, with Claude usage kept low. The owner starts each round by hand (scheduled tasks are not
available in this project) and cannot run two-player Steam tests for now, so the plan leans on what one Mac and the
fake game can show. Update this page when a round changes the plan; `HANDOFF.md` carries the round-to-round state.

## 1. Where the usage goes, and what this plan does about it

| Cost | Seen in this repository | Countermeasure (status) |
|---|---|---|
| Reading to get oriented | `PROGRESS.md` was 1291 lines, `NOTES.md` 383, `HANDOFF.md` stale since 0.8.6 | `CONTEXT.md` as the single entry point; `PROGRESS.md` trimmed to recent entries, the rest in `docs/history/` (done) |
| Reading big source files | `Session.cs` 11k lines, `GameBridge.cs` 4k, `Main.cs` 3k; 231 files, 76k lines | `docs/generated/codemap.md`, `tools/outline.py` with line numbers (done) |
| Reading decompiled game code | game behaviour spread over dated `NOTES.md` sections and part-file comments | `docs/game/README.md` by subsystem; `docs/generated/game-members.md`; "game notes at" line numbers (done) |
| Test output | the suite prints ~5300 "ok" lines per run | `tools/test-quiet.sh`: failures and a summary only, full log in `local/` (done) |
| Test reruns | the whole suite takes ~9 minutes of mostly waits for every change | `COOP_TEST_ONLY` / `tools/test-quiet.sh <Suite>` / `--changed`; whole suite once before a commit (done) |
| Rereading the playbook | ~6000 lines; AGENTS.md asks for a reread each session | `tools/playbook-check.sh`: reread only what changed (done) |
| Merge repairs | 0.9.1–0.9.4 each needed hand repairs after merging 10–18 parallel PRs | fewer parallel helpers, smaller batches (section 3) |
| Analysing game runs | result files and two copies' logs read by hand | a run-summary script on the Mac (section 4, to build) |
| Re-deriving decisions | decisions live in issue comments | owner decisions recorded in `HANDOFF.md` under "Decisions taken" (from now on) |

## 2. Round types and models

One thread per round, one goal per round. Each round reads `CONTEXT.md`, `HANDOFF.md` and the top of `PROGRESS.md`
and nothing else until the job needs it, and ends with a dated `PROGRESS.md` entry and a rewritten `HANDOFF.md`.

| Round | Goal | Model | Needs the owner | Output |
|---|---|---|---|---|
| **Game run** | run the owed scenarios on the test copies, file one issue per cause | Opus for reading failures; Sonnet to prepare `run.txt` lines | yes, at the Mac (installs the build, starts the copies), ~1 h | results summary, issues, `NOTES.md` moves |
| **Fix** | fix a group of related bugs (usually from the last game run) | Sonnet; Opus when a fix needs a design call | no | one PR per group, each with its `run.txt` line |
| **Feature step** | one approved step of a design (`docs/design/`) | Opus for the design part, Sonnet for the code | approval before starting | PR, opt-in switch, scenario |
| **Research** | answer one question about the game's code; write it into `docs/game/` or `docs/research/` | Sonnet (Opus for IL that decides a design) | no | doc PR, issues |
| **Housekeeping** | issue triage, stale branches, docs refresh, regenerating maps | Haiku or Sonnet | yes for deletions | PR, closed issues |

Rules that keep a round cheap:
- Use the maps before opening sources; open a source by line range from `tools/outline.py`.
- Iterate with named suites; run the whole suite once per commit (or once per batch of commits on one branch).
- Do not start helpers for work one session can do. When helpers are used, at most three at once, each in its own
  area (different files), merged one at a time with a suite run in between, so merges stay mechanical.
- A failing check in the game becomes a fake-game test first when the fake game can show it (the playbook's "offline
  repro"); the fix is then iterated without the game.
- Stop at the first contradiction between this plan, `AGENTS.md` and the owner, and ask.

## 3. Testing without two players

The ladder, cheapest first. Each change climbs only as far as it needs to.

1. **Game-free suite** (`tools/test-quiet.sh`): rules, sessions over real sockets with fake games, protocol, bot
   scripts' syntax. Every change.
2. **Fuzzer and mutation twins** (`docs/fuzz.md`, `tools/mutants/`): after a change to `Session.cs`, `src/Net/` or a
   rule's guard. Each new rule gets a twin.
3. **Offline replay** (`tools/replay/`, the session recorder in `src/Blackbox.cs`): a recorded game session replayed
   without the game. Use it to turn an in-game failure into a test before fixing it.
4. **Two copies on one Mac over 127.0.0.1, the bot as player 2** (`autotest/run.txt`, `tests/scenarios/`): the main
   in-game check. Needs the owner to install the build on both test copies.
5. **Shortcuts to the rest of the game from the early save**: field trips (`Game.LoadArea` to any enter point),
   world map (`to-map`, `map-road`, `map-enter`), camp, kingdom (`kingdom-setup`, `kingdom-day`), interchapter and book
   events, spawned fights, recruits, give-xp/level-up. Scenarios carry `# needs:` and `# features:` headers.
6. **A save library for what shortcuts cannot reach** (to build, see below): later chapters, casters with prepared
   spells, a founded kingdom, the dungeon DLC.
7. **Two Steam accounts on one Mac** (`docs/steam-two-accounts.md`, `docs/steam-bot.md`): the Steam path without a
   second person. Written, never run.
8. **Two computers** (#151): only when the owner and a friend can. Keep the checklist current; nothing else waits on it.

To build for steps 4–6 (in this order):
- **Run summary on the Mac** (`tools/gamerun.sh`, Sonnet, needs one owner run to check): install the newest build on
  both test copies, write `run.txt`, wait for the result files, copy results and both logs into `local/runs/<id>/`,
  run `tools/compare-results.py` against the previous run, and print one screen: passed/failed per scenario, the
  failing steps with their reason lines, regressions. A session then reads that screen, not the logs.
- **Save library**: `local/saves/` on the Mac with a short `local/saves/README.md` (not committed) listing each save
  by tag (`early-trading-post`, `ch2-caster-prepared`, `kingdom-founded`, `ch3-...`) and what it has. Scenarios name
  a tag in `# needs: save <tag>`; the bot loads it with its existing backup/rescue load path or skips with a reason.
  The owner copies one or two later saves from their own game into the test copy (never the real install).
- **Story-state shortcuts** where a save is missing: bot actions for the game's own cheat routes (set an unlockable
  flag, start an etude, jump to a chapter's start area). Research first (Sonnet): list the game's cheat commands and
  what they call, write it into `docs/game/README.md`, then add actions one by one, each with a scenario.
- **Resumable scenarios** (playbook "fast iteration"): `run.txt` options to start a scenario at step N and to run one
  step, so a failing step is retried without the rest.
- **Hot reload between runs**: the mod reloads in a running game (Unity Mod Manager's Reload, seen 2026-11-27); use it
  instead of restarting both copies when only `KingmakerCoop.dll` changed.

## 4. Roadmap

Numbers are GitHub issues; list them fresh at the start of a round.

1. **Game run A on 0.9.4** (owner at the Mac). The opt-in switches merged in 0.9.0–0.9.4 have never run in the game.
   One switch group per scenario line, the list in `HANDOFF.md`. Then **game run B** for what A could not reach.
   **Game run C list (added 2026-12-07)**, scenarios never run in the game, full list in `HANDOFF.md`: `prone`, `stealth`,
   `confusion`, `confusion-cast`, `confusion-orderhost`, `script-roll`, `script-teleport`, `mirror`, `layout-keep`,
   `repair-roster`, `save-delta`, `camp-jobs`, `map-travel`, `map-hop`, `vendor`, the kingdom advisor path (`ch2-kingdom-*`),
   and the files of #354 and #331 (`save-game-auto`, `save-game-quick`, `save-rescue`, `precheck`, `hookcheck`, `menu-pause`).
2. **Fix round** for A/B's failures, grouped by cause, plus the open bot bug #495 and the party-screen pair #446/#447.
3. **Housekeeping**: close or fold the old hand-overs (#68, #74, #206, #331) into current issues; refresh `README.md`'s
   status section (it still describes 0.8.0); list stale remote branches and delete merged ones with the owner's OK.
4. **Run summary script and save library** (section 3), then the later-chapter scenarios from `HANDOFF.md` (spell
   preparation, casters, camp, world map, kingdom) on the library's saves.
5. **Default-on decisions**: a switch that passed its scenario in two game runs goes default-on in its own small PR,
   with the owner's OK (the first ones: `spellprepfix`, `snapdelta`, `motion` once they pass).
6. **Design steps** still open on #433 (host decisions), #430 (requests), #436 (order origin), one approved step per
   round.
7. **Two Steam accounts on one Mac** trial (#352), when the owner has an hour for it.
8. **Two computers** (#151), when possible.

## 5. Techniques from coop-anything, and where they stand here

| Technique (playbook page) | Status here | Next |
|---|---|---|
| Fake-world tests, oracles (fake-world-testing) | done: `tests/`, ~5300 checks | keep |
| Sync fuzzer (fuzzing-coop-sync) | done: `tests/FuzzTest.cs` | long runs after session changes |
| Mutation twins (fast-iteration, mutants) | done: 231 of 231 caught | a twin per new rule |
| Flight recorder and offline repro (desync-hunting, flight) | recorder and replay exist | use replay for every in-game failure that can be shown offline |
| In-game bot with explained actions (bots-and-playbooks) | done: actions answer `ok`/`skip: reason` | resumable steps (section 3) |
| Event waits instead of fixed sleeps (fast-iteration) | done in the suite (#300) | the suite still spends ~8 of 9 minutes in waits; profile the slowest suites |
| Several copies on one machine (multi-instance-testing) | done: two copies, one Mac | |
| Hot reload (hot-reloading-your-mod) | the mod reloads through Unity Mod Manager | use it in game rounds |
| In-game RPC bridge (in-game-bridge) | not built: the bot reads `autotest/run.txt` | a loopback bridge would let a session query a running copy without logs; consider after the run summary script |
| Network chaos (network-chaos-testing) | lag/leave/rescue suites over fake links | a chaos run over the real TCP path between the two copies |
| Workers on a cheaper model (multi-agent-workflows) | `.claude/agents/` (done) | |
| Agent context files (AGENTS.md, skills) | `CONTEXT.md`, `.claude/skills/` (done) | |

## 6. What the owner decides

- Approve or change this plan, and the reading order in `AGENTS.md` (it now starts with `CONTEXT.md`).
- For each game run: an hour at the Mac. For deletions (branches, issues) and default-on switches: a yes.
- Later saves for the save library, copied into the test copy.
