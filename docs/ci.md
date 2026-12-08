# Continuous integration

`.github/workflows/tests.yml` runs on every pull request and every push to `main`.

- **Suite**: seven hosted Ubuntu jobs (`suite 0/7` ... `suite 6/7`) install Mono and run `tools/test-quiet.sh` with
  `COOP_TEST_SHARD=i/7`: shard 0 runs only LoopbackTest's own checks, shards 1-6 each every sixth suite. Suites on separate
  machines cannot clash on ports. The whole suite takes the time of the slowest shard instead of ~11 minutes.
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
