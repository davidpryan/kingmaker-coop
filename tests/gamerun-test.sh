#!/bin/bash
# Checks tools/gamerun.sh against the fixture logs in tests/fixtures/gamerun/ (written from src/TestBot.cs, not from a
# real run). Run: tests/gamerun-test.sh. Prints "gamerun-test: ok" or the failures; exit 1 on any.
cd "$(dirname "$0")/.."
F=tests/fixtures/gamerun; bad=0
check() { # check NAME PATTERN TEXT
  grep -q -- "$2" <<<"$3" || { echo "FAIL $1: expected /$2/ in:"; echo "$3" | sed 's/^/    /'; bad=1; }
}
out=$(tools/gamerun.sh summary $F/result-new.txt --old $F/result-old.txt --log $F/host.log); code=$?
check exit-fails "" "$code"; [ "$code" = 1 ] || { echo "FAIL exit: want 1 got $code"; bad=1; }
check run-line '^run gr2 finished: 5 passed, 2 failed' "$out"
check scenario-fail 'FAIL pit: 2 passed, 1 failed' "$out"
check scenario-ok 'ok   fizzle: 2 passed' "$out"
check scenario-skip 'SKIP quest-deadline' "$out"
check fail-reason 'host 3 joined 2' "$out"
check skip-reason '2 skip: no timed objective' "$out"
check regression 'now fails: \[party-ask\] party-ask-check' "$out"
check improvement 'now passes: \[fizzle\] check fizzle' "$out"
check log-errors '2 error-looking lines, 1 BOT FAIL lines, Steam Cloud off' "$out"
out=$(tools/gamerun.sh summary $F/result-old.txt --old $F/result-old.txt); code=$?
out2=$(tools/gamerun.sh summary $F/result-all-pass.txt); code2=$?
[ "$code2" = 0 ] || { echo "FAIL exit: all-pass run should exit 0, got $code2"; bad=1; }
check no-fails 'Failed steps (0)' "$out2"
tools/gamerun.sh summary $F/nonexistent.txt >/dev/null 2>&1; [ $? = 2 ] || { echo "FAIL exit: missing file should exit 2"; bad=1; }
[ $bad = 0 ] && echo "gamerun-test: ok"; exit $bad
