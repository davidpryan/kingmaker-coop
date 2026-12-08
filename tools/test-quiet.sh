#!/bin/bash
# The test suite with short output, for agents and anyone who does not want 5000 "ok" lines. It runs tools/test.sh,
# keeps the full output in local/test-logs/ (git ignores local/), and prints only failures, errors and a summary.
# The exit code is the suite's.
#
#   tools/test-quiet.sh                     the whole suite (what AGENTS.md asks for before a commit)
#   tools/test-quiet.sh Fizzle Door         only these suites (COOP_TEST_ONLY; "Test" may be left off)
#   tools/test-quiet.sh --changed [BASE]    only the suites of the files changed since BASE (default origin/main),
#                                           plus WiringTest and TestfilesTest; the whole suite when a shared file
#                                           (src/Session.cs, src/Net/, tests/LoopbackTest.cs, ...) changed
#   tools/test-quiet.sh --list-changed      print the suites --changed would run, and stop
#
# COOP_TEST_PORT_OFFSET, COOP_TEST_SLOW and the other COOP_TEST_* settings pass through unchanged.
set -uo pipefail
cd "$(dirname "$0")/.."

changed_suites() {
  local base="${1:-origin/main}" f name suites=() full=0
  local files
  files=$( { git diff --name-only "$base"...HEAD 2>/dev/null; git diff --name-only HEAD 2>/dev/null; git ls-files --others --exclude-standard; } | sort -u)
  while IFS= read -r f; do
    [ -n "$f" ] || continue
    case "$f" in
      src/Session.cs|src/Net/*|src/TestBot.cs|src/Blackbox.cs|tests/LoopbackTest.cs|tools/test.sh|tools/test-files.sh) full=1 ;;
      src/Game/GameBridge.*.cs) name="${f#src/Game/GameBridge.}"; name="${name%.cs}" ;;
      src/*.cs) name="$(basename "$f" .cs)" ;;
      tests/*Test.cs) name="$(basename "$f" Test.cs)" ;;
      tests/scenarios/*) suites+=("BotTest"); name="" ;;
      *) name="" ;;
    esac
    if [ -n "${name:-}" ]; then
      local t
      t=$(ls tests/ 2>/dev/null | grep -ix "${name}Test.cs" | head -n 1)
      [ -n "$t" ] && suites+=("${t%.cs}")
    fi
    name=""
  done <<< "$files"
  if [ "$full" = 1 ]; then echo "ALL"; return; fi
  suites+=("WiringTest" "TestfilesTest")
  printf '%s\n' "${suites[@]}" | sort -u | paste -sd, -
}

case "${1:-}" in
  --list-changed) changed_suites "${2:-}"; exit 0 ;;
  --changed)
    only=$(changed_suites "${2:-}")
    if [ "$only" != "ALL" ]; then export COOP_TEST_ONLY="$only"; fi
    ;;
  "") ;;
  *) export COOP_TEST_ONLY="$(IFS=,; echo "$*")" ;;
esac

mkdir -p local/test-logs
log="local/test-logs/test-$(date +%Y%m%d-%H%M%S)-$$.log"
echo "test-quiet: ${COOP_TEST_ONLY:+suites $COOP_TEST_ONLY; }full output in $log"
start=$(date +%s)
tools/test.sh > "$log" 2>&1
code=$?
cp "$log" local/test-logs/last.log 2>/dev/null
ok=$(grep -c '^ok ' "$log")
fail=$(grep -c '^FAIL' "$log")
# Compiler errors, failures, exceptions and the runner's own info lines; at most 60 lines.
grep -nE '^FAIL|error CS|^Unhandled|^info \[suites\]' "$log" | head -n 60
echo "test-quiet: $ok ok, $fail failed, exit $code, $(( $(date +%s) - start )) s${COOP_TEST_ONLY:+ (only $COOP_TEST_ONLY: run the whole suite before a commit)}"
# The generated maps (docs/generated/) are not committed; make them fresh so the next lookup is right.
# COOP_PYTHON names the interpreter (on Windows python3 is a Store stub that fails); else the first of python3, python that runs.
py="${COOP_PYTHON:-}"
if [ -z "$py" ]; then for c in python3 python; do if "$c" -c '' >/dev/null 2>&1; then py="$c"; break; fi; done; fi
if [ -n "$py" ]; then "$py" tools/gen-docs.py >/dev/null || true; fi
exit $code
