# Working rules for helper agents

`AGENTS.md` is the rule book and wins over this file. This page collects the working rules that grew over the
helper rounds of 2026-11-29 and 2026-11-30, so a new round does not depend on anybody's scratch files.
Read `CONTEXT.md` first: it says where each fact lives, so a helper reads the maps in `docs/generated/` and
`docs/game/README.md` instead of whole sources. Agent definitions with a model per job are in `.claude/agents/`.
A coordinator starts helpers, gives each a name, a deadline, a test port offset and its own work folder, merges
their pull requests, and is the only one who touches the owner's computer, test copies or install.

## Three kinds of helper

- **Researcher:** reads the mod and the game's member lists and writes issues (labels `research` + `enhancement`).
  An improvement must say what it improves for players (stability, persistence, performance) and why it is worth
  its risk. Each issue small enough for one pull request. No code.
- **Finder:** looks for real faults and files them (labels `found` + `bug`). Real, specific, actionable; one problem
  per issue; no style remarks.
- **Solver:** takes an open issue without `claimed` or `blocked` (bugs first), adds `claimed` and a comment, works
  on branch `fix/<N>-<slug>` from fresh main, opens one pull request per issue with "Fixes #N".

## The repository is public

Nothing on GitHub (issues, comments, pull requests, branches, commits) may contain a person's real name, Steam
name, user name, a home path, the name of a cloud folder, save names, machine names, or log lines that contain
any of these. Say "the owner's test copy", "a log from a session". No game code beyond a few member names and
signatures; no game files or saves. Private logs may be read for analysis, never quoted beyond a short neutral line.

## GitHub

Use the REST interface through `gh api` (with `R=repos/<owner>/<repo>`):

- list: `gh api "$R/issues?state=all&per_page=100" --paginate`
- create: `gh api $R/issues -f title='...' -f body="$(cat body.md)" -f 'labels[]=found' -f 'labels[]=bug'`
- comment: `gh api $R/issues/N/comments -f body='...'`
- label: `gh api $R/issues/N/labels -f 'labels[]=claimed'`; remove: `gh api -X DELETE $R/issues/N/labels/claimed`
- pull request: push the branch, then `gh api $R/pulls -f title='...' -f head='<branch>' -f base=main -f body=...`

Labels: `research`, `found`, `bug`, `enhancement`, `claimed`, `needs-game-test`, `blocked`, `handover`.
Before filing, list all issues, open and closed, and comment on a duplicate instead of filing again.
Issue sections: Summary / Evidence / Impact / Proposed change / How to verify / Observed vs guessed. End with
"Filed by <name>."

## Code rules for solvers

- Before a sync fix, read `docs/sync-lessons.md` and go through its checklist; fix the class, not only the instance.
- New game code goes in `src/Game/GameBridge.<Part>.cs`; `src/Session.cs`, `src/Net/` and `src/TestBot.cs` stay free
  of game and Steam types. Put the rule in a game-free file with tests and keep the game part thin.
- Use only game members verified against the 2.1.7b libraries (member lists, parameter names, method bodies). Say in
  the pull request what was verified and what is guessed.
- `Install*Hooks` lines are wrapped in `Safely(...)`. A new hook or reflection lookup needs
  `tools/hook-inventory/run.sh <Managed folder> 2.1.7b` rerun and an owner in `HookOwners`.
- The mod loader's Harmony runs every other prefix and all postfixes even when one prefix returns false. A prefix
  that must not act when another blocked the call has to check that itself.
- A new feature switch is named in a scenario's `# features:` line or in `BotTest.NoScenarioYet` with a reason.
  Opt-in switches (`O(...)`) stand with the other opt-in lines at the end of the list. A change that alters the
  game and has never run in the game should start opt-in or be capped.
- Tests get temp folders from `TestTemp.New("<tag>")`, never from the system temp path directly.
- Bot actions may answer `skip: <reason>`; scripts use `{host}`/`{client}`, `retry <seconds> H|C <action>`, and
  `# needs:` / `# features:` headers. Pick characters by ownership, not by index.
- New files need no list: `tools/test-files.sh` builds every game-free `src/*.cs` and every `tests/*Test.cs`, and the
  suite runs every class `<Name>Test` with a `public static int Run()` (order: `Suites.First`, then by name). Do not
  call another suite's `Run()` from yours (make it `internal` if you must, as `JoinSaveTest`'s).
- Put a new hook's owner in an `OwnerPart` beside the feature's rule (example: `src/Pitwire.cs`) rather than in the
  shared `HookOwners` tables, and mark a switch that must match on every copy with `.MustMatch()` on its own entry
  (there is no separate `BothCopies` list any more).
- Before opening a pull request: merge current main into the branch (no force-push), run both builds (the build
  script also regenerates the hook list and inventory and runs the coretypes check) and the full suite once with
  your own `COOP_TEST_PORT_OFFSET` (`COOP_TEST_PORT_OFFSET=<offset> tools/test-quiet.sh`). Iterate with
  single suites (`tools/test-quiet.sh <Suite> ...`). Add a progress entry as a new file in `docs/progress/`; never edit PROGRESS.md/HANDOFF.md in the PR; `docs/generated/` is not committed (`python3 tools/gen-docs.py` makes it). Never `git add -A`: test outputs must not be committed.
- When resolving a conflict keep both sides' logic, and check that merged tables, methods and test classes are
  still closed exactly once. Never hand-merge `hooks/hooks-*.txt` (`tools/hook-inventory/inventory.txt` is gitignored): take
  either side and run `tools/regen.sh "<Managed>"` (the build does it too). A key or switch given twice by a merge
  shows as a named test failure (HookOwners, FeatureSwitches), not as a crash: remove one of the two.
- Do not bump versions, do not edit `PROGRESS.md` or `NOTES.md`, do not merge to main: the coordinator does.
- Issues that need a run in the game get `needs-game-test` and the `run.txt` line in the pull request. Never write
  that something works in the game.
- Commit messages and pull request bodies end with the attribution lines the coordinator gives for the session.

## Time limit and hand-over

Each helper stops after one to two hours at the latest, finished or not, and by the deadline in its task. Before
stopping, every unfinished piece is handed over on GitHub: an issue or a comment with label `handover` saying what
was done, what is left as numbered steps, where partial code is (a pushed branch `wip/<N>-<slug>`; nothing may be
left only in a scratch folder), what was verified, and open questions. Remove `claimed` from what you drop. The
final report lists issues filed, pull requests opened, hand-overs, and anything the coordinator must know.

## For the coordinator

- Merge each pull request with `tools/merge-pr.sh <number>`: it retests the PR merged into current main right before
  merging (docs/ci.md, "Merging"). An open issue labelled `main-red` means main is red: fix it first (docs/ci.md, "Red main").
- Review each pull request (privacy check, builds, suite), merge in batches, fix conflicts by hand, rerun the
  suite on the merged tree, then push. The test file list, the suite run line and `BothCopies` are no longer
  hand-kept, so they no longer conflict; for the two generated hook files, resolve to either side and run
  `tools/regen.sh` (or the build) on the merged tree, then commit them. Most remaining conflicts are adjacent
  additions to `FeatureSwitches`, `HookOwners` or `Main.cs`: keep both lines. Only then bump the version and write `PROGRESS.md` and `NOTES.md`.
- A machine with few cores runs about three or four suites at once before timing checks start to flake.
- Game runs: install the build on both test copies, write `autotest/run.txt` on the host copy, read
  `autotest/result-*.txt` and the logs, file one issue per cause. Switch the bot off (`enable.off`) when done.
