#!/bin/bash
# Condenses a two-copy game run into one screen, so a session reads that and not the logs (docs/PLAN.md, "Run summary").
#
#   tools/gamerun.sh summary RESULT [--old OLD_RESULT] [--log FILE]...
#       RESULT is autotest/result-<id>.txt. Prints: the run line, one line per scenario (the checklist step in
#       docs/run-a.md) with PASS/FAIL/SKIP counts, every FAIL with its reason, every SKIP reason once, the result
#       against OLD_RESULT (tools/compare-results.py) and, per --log file, the lines that look like errors.
#   tools/gamerun.sh start "scenarios: a, b" --autotest DIR [--wait SECONDS]
#       writes DIR/run.txt (the host copy's bot picks it up) and waits for DIR/result-<id>.txt (default 1800 s).
#       Needs the game running with the bot on; run it on the Mac only.
#   tools/gamerun.sh collect ID --autotest DIR [--log FILE]...
#       copies result-ID.txt, done-ID-*.txt and the logs into local/runs/ID/ (git ignores local/), then prints the
#       summary against the newest earlier run in local/runs/ (or --old).
#
# Exit code: 0 all steps passed or skipped, 1 a step failed or a regression, 2 bad use / no result file.
# Never run on the real game install: the autotest folder is the test copies' (docs/SETUP.md).
# Result and log line formats: src/TestBot.cs (Record, Finish) and tools/compare-results.py. Not yet checked against a
# real run's logs (the fixtures in tests/fixtures/gamerun are written from the code).
set -uo pipefail
cd "$(dirname "$0")/.."

usage() { sed -n '2,/^set -uo/p' "$0" | sed '$d;s/^# \{0,1\}//' >&2; exit 2; }

# Error-looking lines in a copy's log: the first few distinct ones, with a count.
scan_log() {
  local f="$1"
  [ -f "$f" ] || { echo "  log $f: not found"; return; }
  local n; n=$(grep -c -E 'Exception|\[Error\]|\bERROR\b|NullReference' "$f" || true)
  local bot; bot=$(grep -c 'BOT FAIL' "$f" || true)
  local cloud="Steam Cloud line missing"; grep -q 'Steam Cloud saving is off' "$f" && cloud="Steam Cloud off"
  echo "  log $(basename "$f"): $n error-looking lines, $bot BOT FAIL lines, $cloud"
  grep -E 'Exception|\[Error\]|\bERROR\b|NullReference' "$f" | sed -E 's/^[0-9:. -]+//' | cut -c1-160 | sort | uniq -c | sort -rn | head -5 | sed 's/^/    /'
}

summary() {
  local result="" old="" logs=()
  while [ $# -gt 0 ]; do
    case "$1" in
      --old) old="${2:-}"; shift 2 ;;
      --log) logs+=("${2:-}"); shift 2 ;;
      *) if [ -z "$result" ]; then result="$1"; shift; else usage; fi ;;
    esac
  done
  [ -f "$result" ] || { echo "gamerun: no result file: $result" >&2; return 2; }
  local status=0
  grep -m1 '^run ' "$result"
  echo
  echo "Scenarios (one per run.txt step):"
  if grep -q '^SCENARIO ' "$result"; then
    grep '^SCENARIO ' "$result" | sed -E 's/^SCENARIO ([^:]*): (.*)$/  \1: \2/' | awk '{ mark = ($0 ~ /[1-9][0-9]* failed/) ? "FAIL" : ($0 ~ /NOT TESTED/) ? "NONE" : (($0 ~ /skipped/ && $0 !~ /[1-9][0-9]* passed/) ? "SKIP" : "ok  "); print "  " mark " " substr($0, 3) }'
    # audit 2026-12-08: scenarios that passed and failed nothing (all skipped, or no steps) are named once more
    grep '^NOT TESTED: ' "$result" | sed 's/^/  /'
  else
    echo "  (no scenarios: a plain script)"
  fi
  local fails; fails=$(grep -c '^FAIL ' "$result" || true)
  echo
  echo "Failed steps ($fails):"
  if [ "$fails" -gt 0 ]; then
    status=1
    grep '^FAIL ' "$result" | cut -c1-240 | sed 's/^/  /'
  fi
  local skips; skips=$(grep -c '^SKIP ' "$result" || true)
  echo
  echo "Skipped steps ($skips), reasons:"
  grep '^SKIP ' "$result" | sed -E 's/^SKIP step [0-9]+ \[[^]]*\]: //; s/^[^>]* -> //' | cut -c1-120 | sort | uniq -c | sort -rn | head -8 | sed 's/^/  /'
  if [ -n "$old" ]; then
    echo
    echo "Against $(basename "$old"):"
    if [ -f "$old" ]; then
      # COOP_PYTHON, else the first of python3, python that runs (on Windows python3 is a Store stub that fails; as test-quiet.sh)
      local py="${COOP_PYTHON:-}"
      if [ -z "$py" ]; then for c in python3 python; do if "$c" -c '' >/dev/null 2>&1; then py="$c"; break; fi; done; fi
      if [ -z "$py" ]; then echo "  no python found (set COOP_PYTHON): comparison not made"
      else
        "$py" tools/compare-results.py "$old" "$result" | sed 's/^/  /'
        [ "${PIPESTATUS[0]}" -eq 0 ] || status=1
      fi
    else
      echo "  no such file"
    fi
  fi
  if [ ${#logs[@]} -gt 0 ]; then
    echo
    echo "Logs:"
    local l; for l in "${logs[@]}"; do scan_log "$l"; done
  fi
  return $status
}

opt() { # opt NAME ARGS...: the value after --NAME, or empty
  local name="$1"; shift
  while [ $# -gt 0 ]; do [ "$1" = "--$name" ] && { echo "${2:-}"; return; }; shift; done
}

case "${1:-}" in
  summary) shift; summary "$@"; exit $? ;;
  start)
    line="${2:-}"; shift 2 || usage
    dir=$(opt autotest "$@"); wait_s=$(opt wait "$@"); wait_s="${wait_s:-1800}"
    [ -n "$line" ] && [ -d "$dir" ] || usage
    [ -f "$dir/enable.txt" ] || { echo "gamerun: $dir/enable.txt is missing (rename enable.off on the host copy)" >&2; exit 2; }
    id=$(date +%s); printf 'gr%s\n%s\n' "$id" "$line" > "$dir/run.txt"
    echo "wrote $dir/run.txt (run gr$id); waiting up to ${wait_s}s for result-gr$id.txt"
    end=$(( $(date +%s) + wait_s ))
    while [ ! -f "$dir/result-gr$id.txt" ]; do
      [ "$(date +%s)" -lt "$end" ] || { echo "gamerun: no result after ${wait_s}s" >&2; exit 2; }
      sleep 5
    done
    echo "result-gr$id.txt written; collect it with: tools/gamerun.sh collect gr$id --autotest $dir --log <host log> --log <client log>"
    ;;
  collect)
    id="${2:-}"; shift 2 || usage
    dir=$(opt autotest "$@"); old=$(opt old "$@")
    [ -n "$id" ] && [ -f "$dir/result-$id.txt" ] || { echo "gamerun: no $dir/result-$id.txt" >&2; exit 2; }
    out="local/runs/$id"; mkdir -p "$out"
    cp "$dir/result-$id.txt" "$out/"; cp "$dir"/done-"$id"-*.txt "$out/" 2>/dev/null || true
    logs=(); args=("$@")
    for ((i = 0; i < ${#args[@]}; i++)); do
      if [ "${args[i]}" = "--log" ] && [ -f "${args[i+1]:-}" ]; then n=${#logs[@]}; cp "${args[i+1]}" "$out/log$n-$(basename "${args[i+1]}")"; logs+=("$out/log$n-$(basename "${args[i+1]}")"); fi
    done
    if [ -z "$old" ]; then
      old=$(ls -1t local/runs/*/result-*.txt 2>/dev/null | grep -v "/$id/" | head -n 1 || true)
    fi
    lg=(); for l in "${logs[@]}"; do lg+=(--log "$l"); done
    summary "$out/result-$id.txt" ${old:+--old "$old"} "${lg[@]}"; exit $?
    ;;
  *) usage ;;
esac
