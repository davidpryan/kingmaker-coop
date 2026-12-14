# triage: sort a PC run's failures without Claude

```
python3 -I tools/triage/triage.py <run folder> [--all]   known failures counted by label; unknown ones listed with the chunk's log facts
python3 -I tools/triage/triage.py --selftest             rules against the q886 chunks in testdata/ (CI)
```
`<run folder>` is what the runner leaves (`chunks/*.out`; `INDEX.md` and `logs/` add per-chunk log facts such as the
tutorial flag, EscMode, GameOver, the prologue area). A scenario is judged by its first FAIL line. Output: a count by
label, then only the **unknown** failures and hung chunks. A thread reads those and nothing else.

On q886 (82 failing scenarios) the rules label 53 and leave 29 for a reader (2026-12-10).

## Adding a rule (the standing habit, CONTEXT.md)
When a thread finds a new kind of mistake: add a `RULES` line (label, class, regex, hint) in `triage.py`, copy the
chunk's `.out` into `testdata/`, add the scenario to `testdata/expected.tsv`, run `--selftest`. Prefer also a check that
stops the mistake before a run (`tools/scenariolint`) or ends it early in the bot (`TestBot.RetryNever`, `DeadEnd`).

The output starts with a `RESULT SPLIT` line and a `SETUP-ERROR` list (class `setup`): scenario, fixture, runner or bot faults, kept apart from sync failures so nobody opens a sync investigation for them (2026-12-14).
