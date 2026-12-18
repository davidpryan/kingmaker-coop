# Context: start here, read little

The one page a session reads before anything else. It says what this repository is, where each kind of fact lives,
and which files a job needs, so a session can skip the rest. `AGENTS.md` is the rule book and wins over this page.
Keep this page under about 200 lines and true; change it in the same commit as whatever made it wrong.

## The mod in ten lines

- A Unity Mod Manager mod (C#, .NET 4.x, Harmony) that adds co-op to **Pathfinder: Kingmaker 2.1.7b** (Steam, macOS
  and Windows). Version in `Info.json` (0.9.6 as of 2026-12-09; 0.9.5 was the last cut before it).
- One player hosts; **the host's game is the truth**. Each player owns the party members the host assigns and their
  orders are relayed. A joined copy skips its own outcomes (damage, rolls, AI, travel, kingdom day, ...) and is
  corrected towards the host's snapshots, story keys and decisions; when story state differs it loads the host's save.
- Transport: Steam lobby + P2P (real), TCP on localhost/LAN (tests, and the bot's copies on one machine).
  Both are reliable and ordered; `LagTransport` simulates delay, jitter, per-packet loss (as resend stalls), upload
  speed (per connection, or one upload `shared` by all players), and line stalls, by numbers or a profile name (`good-wifi`,
  `bad-link`, `far-flaky`; `four-home` for 3-4 players: one 1.2 MB/s upload shared by all links, the second joiner at
  250 KB/s) in `autotest/lag.txt`; `NetprofileTest` runs the flows under each, and `COOP_FUZZ_NET` runs the fuzzer on them
  (`docs/fuzz.md`, "Internet runs").
- Behaviour is cut into **202 feature switches** (105 plain, 97 former opt-ins, all on by default; 33 that must match on
  every copy, marked `.MustMatch()`; list in `docs/generated/features.md`, made by `tools/gen-docs.py`). The former opt-ins
  are on by default since 2026-12-06 (owner's call; a failing one is switched off in the copy's `switches.txt`). A
  must-match switch that differs from the host's is set to the host's value for the session (`hostswitches`, audit A1).
- Tested three ways: the game-free suite against a fake game (6934 checks in 176 suites as of 2026-12-08; the count moves,
  `tools/test-quiet.sh` prints it), mutation twins and a
  sync fuzzer, and an **in-game test bot** that drives the copies from scripts (`tests/scenarios/*.txt`).
- Seen in the game: the owner's Windows PC, 2026-12-08 (two to four copies, `docs/progress/2026-12-08-*.md`); earlier,
  one Mac with two copies, plus one early two-computer session. Fake-game passes are not runs in the game; say which
  one you mean (AGENTS.md).

## Where each kind of fact lives

| You need | Read | Not |
|---|---|---|
| What happened last, what is next | `HANDOFF.md`, then `tools/progress.sh` (newest entry; entries are files in `docs/progress/`, folded into `PROGRESS.md` later) | old entries (`docs/history/`) |
| The plan and the round types | `docs/PLAN.md` | |
| How the game itself behaves at a hook point | `docs/game/README.md`, then the "game notes at" lines in `docs/generated/codemap.md` | decompiled code, until those two run out |
| Which game members the mod touches, and which switch owns each | `docs/generated/game-members.md` | `hooks/hooks-*.txt`, `tools/hook-inventory/inventory.txt` (machine files) |
| Which file holds a feature, its suite, its game part | `docs/generated/codemap.md` | `ls` + opening files to see what they are |
| What a switch does, default, both copies | `docs/generated/features.md` | the `FeatureSwitches` class at the end of `src/Session.cs` |
| Inside one big file | `python3 tools/outline.py <file> [word ...]`, then `sed -n 'a,bp'` | the whole file (`Session.cs` is 12.6k lines, `GameBridge.cs` 4.5k, `Main.cs` 3.4k) |
| Observed vs guessed vs unknown, with dates | `NOTES.md` (grep a word; read a section) | the whole file every session |
| Rules for helper agents | `docs/agent-briefing.md` | |
| What past sync bugs teach, and the checklist for a sync PR | `docs/sync-lessons.md` | |
| Designs (owner-approved steps) | `docs/design/*.md` | |
| Deep research (randomness, scripted actions, state hash) | `docs/research/*.md` | |
| Which game controllers and namespaces the mod neither hooks nor names, and why each is safe | `docs/research/controller-sweep.md`; rerun `tools/ctlscan/run.sh <Managed>` | |
| Which game content kinds the mod may not handle, ranked (game data scan) | `docs/risks/game-data-scan.md` | `docs/risks/game-data-types.md` (generated, 1,800 rows) |
| Checking a fix without a full game run (ranked ways) | `docs/fast-verification.md` | |
| Bot, scenarios, soak, fuzz, Steam test | `docs/steam-bot.md`, `docs/soak.md`, `docs/fuzz.md`, `docs/steam-two-accounts.md`, header of a scenario file | `src/TestBot.cs` unless changing the bot |
| The PC's job queue (cloud submits, PC runs, results come back on branch `pc-queue`) | `tools/pcqueue/README.md` | |
| Readiness by game area, hollow passes, 3-4 player coverage (a page per day) | `tools/scorecard/README.md`; `docs/progress/2026-12-10-hollow-passes.md` | |
| Rules for writing a scenario, and the set-up faults they came from (a table of causes and guards) | `docs/scenario-rules.md` | |
| Known failure kinds after a PC run, labelled; the unknown ones | `tools/triage/README.md` | the chunk logs, until triage has run |
| A scenario's assumptions against the game's data (guids, buffs, areas, dialogs) | `tools/datacheck/README.md` | |
| Whether a fixture save is what a scenario says (area, chapter, flags) | `src/FixtureManifest.cs`, `tools/fixtures/audit.py`, `tools/scenariolint/README.md` | |
| Game-free checks on state-check differences from run logs | `tools/runlog/README.md` | |
| Open work | `gh api "repos/davidpryan/kingmaker-coop/issues?state=open&per_page=100" --jq '.[] \| "\(.number) \(.title)"'` | every issue body |

## Shape of the code

```
src/Session.cs            the co-op rules (host/joined), FeatureSwitches, phases; game-free, tested
src/Net/                  Transport (TCP), P2PTransport (Steam-shaped), Protocol; SteamTransport is the real Steam side
src/<Feature>.cs          one game-free rule file per feature ("thread"), each with tests/<Feature>Test.cs
src/TestBot.cs            the bot's script runner (game-free); its game actions are GameBridge.Bot*.cs
src/Game/GameBridge*.cs   everything that touches the game: GameBridge.cs (core) + one partial per feature
src/Neglsync.cs           negative levels (energy drain) sent and set on every copy; src/Sidesend.cs unit sides out of combat
src/FixtureManifest.cs    what each fixture save is (area, chapter, campaign, flags); read by scenariolint, datacheck, audit
src/SettingsGuard.cs      game options a run must start from (each copy's autotest/settings-baseline.txt)
src/Main.cs               Unity Mod Manager entry point, Harmony hook installation (Install*Hooks), the mod window
tests/LoopbackTest.cs     the runner: its own checks, then every <Name>Test.Run() it finds (class Suites)
tests/scenarios/          in-game bot scripts; headers say # needs: and # features:
tools/                    build (build-mcs.sh), tests (test.sh, test-quiet.sh), generated files (regen.sh,
                          gen-docs.py), checks (coretypes, hook-inventory, mutants), installers, replay, reports
```

A feature normally spans four files: `src/<F>.cs` (rule), `tests/<F>Test.cs`, `src/Game/GameBridge.<F>.cs` (thin game
part) and a few lines in `src/Main.cs` (hooks, wrapped in `Safely(...)`), with its switch in `FeatureSwitches` and the
hook's owner in an `OwnerPart` beside the rule (example: `src/Pitwire.cs`). Copy the nearest existing feature.

## Commands

```
tools/test-quiet.sh                    whole suite, short output; full log in local/test-logs/  (~11 min, mostly waits)
tools/test-quiet.sh --par 4            whole suite as 4 shards at once (as CI splits it); counts as the whole suite (~4 min)
tools/test-quiet.sh Fizzle Door        only those suites (COOP_TEST_ONLY)                      (seconds)
tools/test-quiet.sh --changed          only the suites of files changed since origin/main
COOP_TEST_PORT_OFFSET=3000 tools/test-quiet.sh   a second copy at the same time
python3 tools/gen-docs.py              make docs/generated/ (gitignored, not committed: run it after cloning/merging)
tools/progress.sh [--all|--fold]       newest progress entry / all waiting / fold into PROGRESS.md (not in feature PRs)
python3 tools/outline.py <file> [word] types, sections, members with line numbers
tools/playbook-check.sh                has the coop-anything playbook changed since AGENTS.md's recorded commit?
tools/build-mcs.sh "<Managed>" "<0Harmony12.dll>" [UnityModManager.dll]   real build (needs the game's dlls)
tools/mutants/run.sh                   mutation twins (README there)
COOP_TEST_NET=full tools/test-quiet.sh Netprofile   network tier: flows under the named lag profiles, 5 seeds + Steam (~10 s)
tools/preflight/run.sh /mnt/project-files/gamelibs [--changed]   scenario lines the bot fails on in any save, no game (~3 s; docs/fast-verification.md)
tools/replay/corpus.sh <folder> [--check|--update]   replay recordings against today's code; corpus: /mnt/project-files/replay-corpus (~2 s)
tools/savediff/run.sh <host.zks> <other.zks>   two saves compared with the state check's rules (game-free)
tools/preflight/run.sh --static [--changed]   no game, no build: waited-for log lines still printed, fixture build/check agree (CI)
python3 tools/fullsuite/fullsuite.py --budget HEAD --strict   no scenario's worst case over a chunk's 90 min cap (CI)
python tools/fullsuite/fullsuite.py <dll> --rerun-failed   PC: only last run's failures, each alone after its fixture
python3 -I tools/scenariolint/lint.py  dry run of scenarios: steps that can never happen (CI; no game; <1 s)
python3 -I tools/triage/triage.py <run folder>   after a PC run: labels known failures, lists only the unknown ones
tools/cloud-check.sh [--all]           every cloud check before a PR: suite, preflight, replay corpus, savemodel, fixture audit (~15 min)
python3 tools/fixtures/audit.py [<folder>]   fixture saves against src/FixtureManifest.cs (area, chapter, campaign, flags), no game (~5 s)
python3 -I tools/datacheck/check.py /mnt/project-files [scenario.txt ...]   scenarios against the game's data, no game (~3 s)
python3 -I tools/scorecard/scorecard.py --data <data> --out <out>   readiness page by area (no game, no PC; --selftest in CI)
python3 tools/pcqueue/pcqueue.py submit|status|results   queue a job for the PC (branch pc-queue; README there)
tools/savemodel/run.sh /mnt/project-files/gamelibs digest <host> <joined>   the mod's statehash on two saves or state dumps, game's own code, no game (~10 s)
```

**Cloud first (owner, 2026-12-10): the PC runs only what the cloud cannot check.** Before asking for a game run:
the whole suite; `tools/preflight/run.sh --static` and `tools/datacheck` (CI runs their self-tests) and, in a cloud session with the project's game
dlls, the full preflight on changed scenarios; a replay of the run's kept recordings and of the corpus for a sync fix;
`tools/savediff/run.sh` on two copies' saves when a run left them, and `tools/savemodel/run.sh ... digest` on the
state dumps every copy writes at a failing scenario's end (`logs/state/`). `tools/cloud-check.sh` runs the cloud
checks in one go. On the PC: `fullsuite.py` (stable tier and the
preflight gate are on by default; owner's rule 2026-12-10: a scenario that passed last round is not rerun, except 1 in 5
runs by rotation, when a change touches it, or after 7 days), then `--rerun-failed` to check fixes in minutes; a full run before a release only.
Details and measured savings: `docs/fast-verification.md`. Jobs for the PC go through the queue (`tools/pcqueue`, 2026-12-10;
installed and verified on the PC only by its own README's steps). A pass whose main steps were skipped (`PASS-SKIPS`) is
**hollow**: the scorecard counts it as not passing (2026-12-10).

Iterate with named suites; run the whole suite once before each commit and write the count in the commit or in
`PROGRESS.md` (AGENTS.md). In a cloud container, Mono comes from `apt-get install mono-mcs mono-devel` (standing OK from the owner; run
`apt-get update` first). The real build, coretypes, hook inventory and preflight need the game's dlls: on the owner's
machines, or in a cloud session of this project from the project files (`/mnt/project-files/gamelibs`); never in GitHub CI.

**Every mistake becomes a check (owner, 2026-12-10).** When a failure turns out to be a test or set-up fault, add the
cheapest check that would have caught it (scenariolint rule, preflight, datacheck, a bot fail-fast rule, a triage label with
its test data) in the same pull request, and name it in the progress file. The bot gives up a retry that can never succeed
and skips the rest of a scenario after a wrong fixture or a missing party member (`TestBot.RetryNever`, `DeadEnd`).
Checklist: `docs/sync-lessons.md`.
**Settings guard (owner, 2026-12-10: "avoid basic setup issues, double check settings").** A run must not depend on what an
earlier run left in the game's options. The bot's `settings-guard [check|reset|learn|print]` (`src/SettingsGuard.cs`, game part
`GameBridge.Settingsguard.cs`) compares the on/off options that can change a result (turn-based, auto end of turn, weight,
every autopause option) with `autotest/settings-baseline.txt` (else the game's defaults), sets what differs, reads again and
FAILs with the option's name when a reset does not take. `fullsuite.py` runs it first in every chunk and between every two
scenarios (`OPTION_RESET`), and `tools/fullsuite/envcheck.py` checks the copies before any starts (copies and mod present, pairs and
ports consistent, no leftover lag/slow/table file). A new option a scenario can change: add it to `GuardedOptions` and to
`OPTION_CLOSERS` in scenariolint.
**Must-match switches (2026-12-10):** `summonids` and `neglsync` are `.MustMatch()`: each copy must run the same value,
and a joined copy takes the host's value for the session when its own file differs. A new switch that a joined copy
must agree on gets the same mark, on its own entry in `FeatureSwitches`.

## Words used here

- **host / joined copy**: the copy whose game counts / every other copy (any player's copy, not only "player 2").
- **thread**: a feature line of work, named in quotes ("pit") and usually matching a switch and a file.
- **snapshot / correction**: the host's unit states four times a second / a joined copy moving towards them.
- **story key**: chapter, hours, levels, party, roster, quests, flags, kingdom; a difference asks for the host's save
  or is repaired in place.
- **host decision**: a roll the host makes and sends on the ordered channel (`src/Decisions.cs`).
- **test copies**: copies of the game on the owner's test machine (never the real install); `autotest/run.txt` tells the
  bot what to run; results in `autotest/result-*.txt`.
- **round**: one session of work with one goal, ending with a `docs/progress/` entry and a fresh `HANDOFF.md`.

## Rules that bite (details in AGENTS.md and docs/agent-briefing.md)

- Game and Steam types only in `src/Game/` and `src/Main.cs`; a new game-free file needs no list, a new game-typed
  file goes into `EXCLUDED` in `tools/test-files.sh`.
- No field, auto-property or uncaptured lambda of GameBridge/Main/Hooks may name a feature-only game type (coretypes).
- Never hand-merge `hooks/hooks-*.txt`: regenerate. `tools/hook-inventory/inventory.txt` is not committed (gitignored). `docs/generated/*` is not committed.
- Every game-message topic is declared in `src/Topicdrift.cs` (or a `TopicPart` beside its feature) with how drift is
  caught: a state-check key, a resend (`src/Backstop.cs`), a reason, or a known gap (`docs/sync-lessons.md`).
- Harmony here runs every other prefix and all postfixes even when one prefix returns false.
- Nothing private in the public repo: no names, Steam names, home paths, save names, game files. Private state goes in
  `local/` (ignored).
- Ask the owner before installing software, using their accounts, publishing, or anything outside the workspace.
