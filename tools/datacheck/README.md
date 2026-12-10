# datacheck: scenario assumptions against the game's data (cloud, no game)

```
python3 -I tools/datacheck/check.py /mnt/project-files [scenario.txt ...]   all 513 scenarios in ~3 s
python3 -I tools/datacheck/selftest.py                                      made-up data, 20 cases; needs no game data (CI)
```
The data folder holds `blueprint-names.tsv`, `areas.jsonl.gz` and `bpdump-out2/*.jsonl.gz` (the project files; they are not
in git, so only the selftest can run in GitHub CI). Rules: a guid in a step exists and has the type its verb needs; `spawn`,
`goto-area`, `buff-apply` names exist; a header claim "Name (BlueprintBuff, guid)" is true; `buff-list`/`buffs` filters match
at least one buff; `# assume:` header lines (`exists <Type> <Name>`, `buff-condition <Buff> <Condition>`,
`area-has-entry <Area>`); `kingdom-event start <part>` matches a kingdom event, project, upgrade or claim blueprint name (not its display title). Unfixed findings go in `known.txt` as `<scenario>:<line>: <rule>`; a stale entry is an error.
First run on main (2026-12-10): 0 findings in 513 scenarios; berserk-round now states the two facts its q886 fix rests on.
