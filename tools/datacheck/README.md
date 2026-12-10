# datacheck: scenario assumptions against the game's data (cloud, no game)

```
python3 -I tools/datacheck/check.py /mnt/project-files [scenario.txt ...]   all 513 scenarios in ~3 s
python3 -I tools/datacheck/selftest.py                                      made-up data, 27 cases; needs no game data (CI)
```
The data folder holds `blueprint-names.tsv`, `areas.jsonl.gz` and `bpdump-out2/*.jsonl.gz` (the project files; they are not
in git, so only the selftest can run in GitHub CI). Rules: a guid in a step exists and has the type its verb needs; `spawn`,
`goto-area`, `buff-apply` names exist; a header claim "Name (BlueprintBuff, guid)" is true; `buff-list`/`buffs` filters match
at least one buff; `start-dialog <Name>` names a BlueprintDialog (`dialog-missing`) and `fixture-set flag <Name>` a BlueprintUnlockableFlag (`flag-missing`); `goto-same-area`: a `# fixture:` scenario whose first `goto-area` goes to the area the manifest says the fixture already stands in starts no trip, so its later `goto-area home` skips (PC run 9e3c674a, gate-area-needs-companion); `# assume:` header lines (`exists <Type> <Name>`, `buff-condition <Buff> <Condition>`,
`area-has-entry <Area>`); `kingdom-event start <part>` matches a kingdom event, project, upgrade or claim blueprint name (not its display title). Unfixed findings go in `known.txt` as `<scenario>:<line>: <rule>`; a stale entry is an error.
First run on main (2026-12-10): 0 findings in 513 scenarios; berserk-round now states the two facts its q886 fix rests on.
