# runlog: a game run's logs as game-free fixtures

`python3 -I tools/runlog/places.py tests/fixtures/runlogs/<run>-places.txt <co-op logs>` keeps one example of each distinct
state-check difference ("... differs from the host at N place(s): ...") a run logged. `tests/RunlogTest.cs` turns each
place back into two small JSON texts (`src/Runlog.cs`) and asks today's `StateHashRules` whether they still differ: a place
the rules should hide must not, and the ones left open are named in the test, so a rule change that opens or closes one
shows. Habit (docs/sync-lessons.md): after a failing PC run, run places.py on its logs and add the file in the fix's PR.
