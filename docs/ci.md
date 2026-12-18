# Continuous integration

`.github/workflows/tests.yml` runs on every pull request and every push to `main`.

- **Suite**: seven hosted Ubuntu jobs (`suite 0/7` ... `suite 6/7`) install Mono and run `tools/test-quiet.sh` with
  `COOP_TEST_SHARD=i/7`: shard 0 runs LoopbackTest's own checks and the tool checks, then its share of the suites; all
  seven share the suites by weight (`Suites.AssignShards` in tests/LoopbackTest.cs: heaviest first, each to the lightest
  shard, shard 0 starting with `LoopbackOwnWeight` + `CiToolsWeight` as its load; weights are rough CI seconds in
  `ShardWeights`, unnamed suites count 3 s; `tests/ShardsTest.cs` checks the split). Every shard computes the same split,
  so each suite runs exactly once. Until 2026-12-18 shard 0 took no suites, which left it idle in a local `--par` run.
  Suites on separate machines cannot clash on ports. The slowest suite sets the floor: P2PTest was ten minutes on its
  shard, so its lobby half is its own suite (P2PLobbyTest). When a shard's time drifts, check its `info [suites] slowest:`
  line in the log and update `ShardWeights`.
- **Mono**: `.github/actions/setup-mono` installs it. The downloaded .deb files are cached per runner image
  (`actions/cache`); on a hit they go in with `dpkg`, no network. On a miss apt runs with `Acquire::Retries`, a timeout per
  attempt and four attempts with a pause (before, one shard failed on `Unable to locate package mono-mcs` and another
  sat twenty minutes in apt).
- **Required check**: the job named `tests` passes only when all seven shards passed. Require that one name in branch
  protection / the merge queue. The full log of each shard is kept 7 days as an artifact.
- **Game build + coretypes** (`game-build`): needs the game's dlls, which are never put on GitHub (the repository is
  public). It is off by default. To turn it on once: register a self-hosted runner labelled `gamelibs` on a machine
  that has the game (the Windows PC, Git Bash and Mono on `D:`), set the runner's environment variables
  `GAMELIBS_MANAGED`, `GAMELIBS_HARMONY` (and optionally `GAMELIBS_UMM`), and set the repository variable
  `GAMELIBS_RUNNER` to `true`. Never enable it for pull requests from forks (a self-hosted runner runs their code).
- Locally: `COOP_TEST_SHARD=2/7 tools/test-quiet.sh` runs one shard. A partial run is not the run before a commit.
- **stale-base** (pull requests only): `tools/stale-base-check.sh` fails when a PR's files lack 8 or more lines that main
  gained in its last 150 commits before the PR's merge base, i.e. the PR would silently undo recent merged work (a stale
  copy of a file, or main merged in the wrong direction). Fix: merge main into the branch and keep main's lines. It is a
  separate check, not part of `tests`; add it to the required checks to block such PRs. `WINDOW` and `MIN` tune it.
  Skipped when the branch is not behind main. A file replaced on purpose is excused by a line `stale-base: intended <path>`
  in the PR body (one line per file); edit the body and re-run the check.

## Red main

Main went red twice on 2026-12-08 when two pull requests that each passed were merged one after the other (#803 + #806
left `loot.closed` undeclared; #813 + #784 then declared it twice). Nobody saw it for hours, because every merge
cancelled the run of the merge before it, so no run on main finished between 12:29 and 20:30.

- **Main runs are not cancelled any more.** `concurrency` cancels only a pull request's older run. On main a started run
  finishes and the newest push waits as the one pending run, so every finished run says whether main was green.
- **main-watch** (`.github/workflows/main-watch.yml`, `tools/main-watch.sh`): after each finished `tests` run on a push
  to main, a red result opens an issue labelled `main-red` (or comments on the open one) with the commit, the commits
  since the last green main (the suspects) and the FAIL lines of each failed shard; the next green run closes it.
  Only the newest finished run acts. `DRY_RUN=1` prints what it would write.
- **Fixing it:** branch from main, `tools/test-quiet.sh <FailingSuite>`, a PR that only fixes main, merged as soon as
  it passes (with `tools/merge-pr.sh <n>`). While a `main-red` issue is open, merge only that fix if you can wait.
- Find it: `gh api "repos/davidpryan/kingmaker-coop/issues?state=open&labels=main-red" --jq '.[].html_url'`.

## Merging

Merge with `tools/merge-pr.sh <number>` instead of the merge API by hand. A PR's CI tested it against main as it was
when it was pushed; main may have gained twenty merges since. The script checks that `tests` passed on the PR's head,
merges the PR into current main in a throwaway worktree, runs there the cross-file suites (Wiring, Testfiles,
Topicdrift, Hookcheck, Botswitches, Protocol: the declarations and registries that crossing PRs break) and the suites
of every file the PR or main changed since they split, then squash-merges with `sha=` the head it tested. If main moved
during the check (about 30 s) it checks again; the third check merges anyway. Both of 2026-12-08's breaks fail
TopicdriftTest, which this catches. `--dry-run` stops before merging, `--no-ci` skips the CI verdict (for a fix to
a red main whose CI is still queued).

Runner capacity is the other limit: each PR run takes 8 hosted jobs, and with twenty PRs open the queue is long; a
push to a PR cancels its older run, so push once when ready rather than in small steps.
