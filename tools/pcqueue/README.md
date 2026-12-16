# PC test queue (no live Claude session)

A plain script on the Windows test PC (BIG-DIPPER) runs a queue of test jobs, and cloud threads read the results from a
git branch. No Remote Control session, no hand relay, no usage while it runs. `pcqueue.py` is Python 3 standard library only.

```
cloud thread  --submit-->  branch pc-queue: jobs/<id>.json  --fetch-->  runner on the PC
cloud thread  <--status--  branch pc-queue: status.md, results/<id>/, history/test-history.tsv  <--push--  runner
```

## For cloud threads

```
python3 tools/pcqueue/pcqueue.py submit --id 2026-12-10-fixed --title "fixed tests" \
    --scenarios spawn-turns,turns,n-dialog --bring-back "Story flag" --bring-back "AlarmFlag"
python3 tools/pcqueue/pcqueue.py submit --id 2026-12-11-rerun --kind rerun-failed       # what failed in the last run
python3 tools/pcqueue/pcqueue.py submit --id 2026-12-13-full --kind full                # weekly full run (KC_TIER=full)
python3 tools/pcqueue/pcqueue.py submit --id 2026-12-16-fx --kind fixtures --scenarios build-ch4-rage,dungeon-deeper   # build fixtures (docs/fixtures/BUILDING.md)
python3 tools/pcqueue/pcqueue.py status                       # status.md plus every job and its state
python3 tools/pcqueue/pcqueue.py results [<id>]               # list, or RESULT.json, summary.md, bring-back.txt, plan.txt
```

Options: `--ref <branch|sha>` (default `origin/main`, built at job start), `--min-sha-after <sha>` (refuse a main that lacks a fix),
`--priority N`, `--after id1,id2`, `--table 3|4`, `--prelude "feature x on"`, `--force` (run even scenarios whose latest run passed),
`--env KC_NAME=value`, `--done-tsv`. Pushing to `pc-queue` is the one branch this needs; ask the owner once if your session may push there.
`results/<id>/` also holds `done.tsv`, `times.tsv`, `build.log`, the tail of `fullsuite.log`, and the output of every chunk that failed (last 24 KB).
`history/test-history.tsv` is the scorecard's input (`tools/scorecard`), updated after every job. Cancel a job: add the file
`control/cancel-<id>`; pause everything: add `control/hold` (on the branch).

Defaults come from `tools/fullsuite`: preflight gate first, the stable tier (a scenario whose latest run passed is not run again, owner's
rule), rerun-failed for `--kind rerun-failed`, longest first, at most 4 copies (a job cannot raise it). A job that finishes with nothing to run is `NOTHING-TO-RUN`.
A soak: `submit --id ID --kind soak --minutes 240 --size 4 --options "seed 1 guard go-on check-every 3 fuzz fixtures a,b" --after <last job>` runs `tablerun.ps1` with `soak: <minutes> <options>` (docs/soak.md), then `tools/soak-report.py`; any desync report or red flag makes the job FAIL. Results: `soak-report.txt`, the result file and `desync-*.txt`. Not yet run on the PC.

**Batches and build reuse (2026-12-13).** When the runner takes a plain scenario job, every other ready scenario job with the same
ref, table size, prelude, environment and time limit joins it (up to `batchMaxScenarios`, 40): one build, one fullsuite run with the
union of their scenarios (a scenario named twice runs once), spread over both pairs. Each job still gets its own `RESULT.json` (with
`batch`: the ids that ran together), its own `done.tsv` cut to its scenarios and its state from them alone; the other files are copies of
the lead job's. A job whose `min_sha_after` is missing is refused alone. A build of a commit already built is reused from
`local/pcqueue/builds/<sha>/` (newest four kept). `batchJobs: false` / `reuseBuilds: false` in the config turn them off.

Job states: `PASS`, `FAIL` (a scenario failed, hung or gave no steps), `RED` (the runner or preflight broke, or the ref lacks `min_sha_after`),
`BUILD-FAILED`, `ABANDONED` (interrupted by a reboot more than `maxAttempts` times), `CANCELLED`, `NOTHING-TO-RUN`.

## Runner

`KC_ROOT` is the job's own checkout (the tools and scenarios of the ref under test), `KC_LOCAL` the owner's `local/` (copies, fixtures, history); the owner's checkout may be on any branch.
Per job: fetch, check out the ref in `local/pcqueue/checkout` (never the owner's checkout), `tools/build-mcs.sh` with the game dlls
(coretypes included), `fullsuite.py --plan` (saved), then `fullsuite.py` with `KC_ONLY` / `--rerun-failed` / `KC_TIER`, polled every 20 s.
Every 15 minutes (and at each job's start and end) it commits `status.md` / `status.json` to `pc-queue`; the end of a job pushes `results/<id>/`.
It does not start a job while `local/pcqueue/HOLD` exists, `control/hold` is on the branch, a game process it did not start is running
(the old queue, a hand test, the overnight task), or less than `minFreeGB` is free on the disk of `local/`. After a reboot the scheduled
task starts it again at logon; a job that was running is run once more (scenarios that passed are in the history and skipped), and abandoned after `maxAttempts`.
State: `local/pcqueue/state.json`, `runner.log`, the exchange clone `local/pcqueue/exchange`.
A failed push is not lost: the result stays in the clone and goes out with the next push.

## Install on the PC (the PC thread; only after the current queue has finished)

1. `copy tools\pcqueue\config.example.json local\pcqueue\config.json`, fill in paths (all on D:), `python tools\pcqueue\pcqueue.py check` must say `check: ok`
   (it also makes the branch and proves that git can push there with the PC's own credentials).
2. `powershell -File tools\pcqueue\install.ps1`: registers the task and puts `local\pcqueue\HOLD` in place. Nothing runs yet, so the jobs of the live session are not disturbed.
3. When the old queue is done: `python tools\pcqueue\pcqueue.py release`, then `Start-ScheduledTask KingmakerCoopPcQueue`.
4. `check` wants Git and Mono on D:; folder links to existing installs (`mklink /J`) satisfy it. The task registers for the current user only (no admin).
5. The overnight task (`tools/overnight`) also starts game copies: remove it (`register-task.ps1 -Remove`) or submit the nightly run as a job, so the two never meet.

Not yet run on the PC. The runner's own logic is covered by `python3 tools/pcqueue/pcqueue.py --selftest` (fake build, fake runner, a local bare repo as the remote; CI).
Unverified until the first PC job: the build step under Git Bash, `tasklist` detection, the `bring-back` scan over `local/pcqueue/out/<id>` (add the copies' own
log folders under `logGlobs` for lines that only appear there; only files written during the job are scanned, e.g. `D:\\kingmaker-coop\\local\\logs\\*.log` and `D:\\kingmaker-coop\\local\\kc-test-*\\Mods\\KingmakerCoop\\logs\\*.log`), and push from the PC.
`bring-back.txt` keeps, per file, the first 20 and the last 200 matching lines (a line says how many were cut between), at most
4000 in all (2026-12-16: the first 60 per file cut the host's log of a table chunk before its failure).
