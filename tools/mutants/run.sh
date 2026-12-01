#!/bin/bash
# Mutation twins for the game-free code: builds the test suite with every twin compiled in, runs it once with no
# twin (must be 0 failed), then once per twin, and says per twin: caught, MISSED or broke-the-build.
# How to write a twin and read the results: tools/mutants/README.md.
#
# Usage: tools/mutants/run.sh [options] [twin ...]          (run from anywhere; works in the repository folder)
#   twin ...           only these twins (default: every twin found in the scanned files)
#   --scan "<files>"   files to look for twins in (shell globs, default: every src/ file of the test command)
#   --suites A,B       run only these suite classes (e.g. SaveHoldTest,P2PTest), the run with no twin too: quick
#                      tries while writing a twin or a test. The final table should come from a whole-suite run.
#   --list             list the twins found and stop
#   --full             run every twin to the end (default: stop a run at its first FAIL line)
#   --timeout <s>      seconds one run may take before it counts as a hang (default: 3 x the run with no twin)
#   --offsets a,b,...  run several twins at once, one per COOP_TEST_PORT_OFFSET given (default: one at a time on
#                      $COOP_TEST_PORT_OFFSET). Only use offsets nobody else on the machine is using; the run
#                      with no twin is made on each of them and must pass on each.
#   --report <file>    also write the result table as Markdown
#   --keep             keep the work folder (builds and one log per twin) and print where it is
# Exit code: 0 when the run with no twin passed and no twin was MISSED, 1 otherwise, 2 for a broken setup.
set -uo pipefail
cd "$(dirname "$0")/../.." || exit 2
ROOT=$(pwd)

SCAN=""; SUITES=""; LIST=0; FULL=0; TIMEOUT=""; OFFSETS=""; REPORT=""; KEEP=0; ONLY=()
while [ $# -gt 0 ]; do
  case "$1" in
    --scan) SCAN="$2"; shift 2;;
    --suites) SUITES="$2"; shift 2;;
    --list) LIST=1; shift;;
    --full) FULL=1; shift;;
    --timeout) TIMEOUT="$2"; shift 2;;
    --offsets) OFFSETS="$2"; shift 2;;
    --report) REPORT="$2"; shift 2;;
    --keep) KEEP=1; shift;;
    -h|--help) sed -n '2,21p' "$0"; exit 0;;
    -*) echo "mutants: unknown option $1" >&2; exit 2;;
    *) ONLY+=("$1"); shift;;
  esac
done

# The test command's files, read from AGENTS.md so the twin build always matches the real suite.
CMDLINE=$(grep -o 'mcs -out:test.exe[^`]*' AGENTS.md | head -1)
[ -n "$CMDLINE" ] || { echo "mutants: no 'mcs -out:test.exe' line in AGENTS.md" >&2; exit 2; }
FILES=(); for w in $CMDLINE; do case "$w" in *.cs) FILES+=("$w");; esac; done
[ ${#FILES[@]} -gt 0 ] || { echo "mutants: no .cs files in the test command" >&2; exit 2; }

if [ -z "$SCAN" ]; then SCANFILES=(); for f in "${FILES[@]}"; do case "$f" in src/*) SCANFILES+=("$f");; esac; done
else SCANFILES=($SCAN); fi

# Twins: run-time ones are Mut.On("name") calls; compile-time ones are "#if MUT_name" blocks.
mapfile -t RT < <(grep -ho 'Mut\.On("[A-Za-z0-9_]*")' "${SCANFILES[@]}" 2>/dev/null | sed 's/Mut\.On("\(.*\)")/\1/' | awk '!s[$0]++')
mapfile -t CT < <(grep -hoE '^[[:space:]]*#(el)?if[[:space:]]+.*\bMUT_[A-Za-z0-9_]+' "${SCANFILES[@]}" 2>/dev/null | grep -oE '\bMUT_[A-Za-z0-9_]+' | sed 's/^MUT_//' | awk '!s[$0]++')
# A name used both ways counts once, as compile-time.
RT2=(); for n in "${RT[@]}"; do skip=0; for c in "${CT[@]}"; do [ "$n" = "$c" ] && skip=1; done; [ $skip = 0 ] && RT2+=("$n"); done; RT=("${RT2[@]}")

pick() { [ ${#ONLY[@]} -eq 0 ] && return 0; for o in "${ONLY[@]}"; do [ "$o" = "$1" ] && return 0; done; return 1; }
for o in "${ONLY[@]}"; do found=0; for n in "${RT[@]}" "${CT[@]}"; do [ "$o" = "$n" ] && found=1; done
  [ $found = 1 ] || { echo "mutants: no twin named '$o' in the scanned files" >&2; exit 2; }; done

if [ $LIST = 1 ]; then
  for n in "${RT[@]}"; do pick "$n" && echo "run-time      $n"; done
  for n in "${CT[@]}"; do pick "$n" && echo "compile-time  $n"; done
  exit 0
fi

WORK="${MUT_WORK:-$(mktemp -d "${TMPDIR:-/tmp}/coop-mutants-XXXXXX")}"; mkdir -p "$WORK"
cleanup() { if [ $KEEP = 1 ]; then echo "mutants: work folder kept: $WORK"; else rm -rf "$WORK"; fi; }
trap cleanup EXIT

# 1. The normal test build (no COOP_MUT) must still compile: a Mut.On outside "#if COOP_MUT" would break it, and
#    with it the game build.
if ! mcs -nowarn:CS0649,CS0414,CS0169,CS0219,CS0162 -out:"$WORK/plain.exe" "${FILES[@]}" > "$WORK/plain-build.log" 2>&1; then
  echo "mutants: the normal test build fails (a Mut.On outside '#if COOP_MUT'?):"; grep -m5 'error' "$WORK/plain-build.log"; exit 2
fi
# 2. One build with every run-time twin in it.
MUTSRC=(tools/mutants/Mut.cs tools/mutants/Suites.cs)
if ! mcs -d:COOP_MUT -main:MutSuites -out:"$WORK/mut.exe" "${FILES[@]}" "${MUTSRC[@]}" > "$WORK/mut-build.log" 2>&1; then
  echo "mutants: the twin build fails:"; grep -m5 'error' "$WORK/mut-build.log"; exit 2
fi

# run_one <name|""> <exe> <offset> <log> : runs the suite, stops at the first FAIL unless --full, writes
# "<status> <seconds> <exit>" to <log>.res. status: fail, pass, hang, crash.
run_one() {
  local name="$1" exe="$2" off="$3" log="$4" t0 pid code status tmp
  tmp="$WORK/tmp-${name:-none}-$off"; rm -rf "$tmp"; mkdir -p "$tmp"
  t0=$(date +%s)
  if [ -n "$name" ]; then COOP_MUT="$name" MUT_SUITES="$SUITES" TMPDIR="$tmp" COOP_TEST_PORT_OFFSET="$off" mono "$exe" > "$log" 2>&1 &
  else env -u COOP_MUT MUT_SUITES="$SUITES" TMPDIR="$tmp" COOP_TEST_PORT_OFFSET="$off" mono "$exe" > "$log" 2>&1 & fi
  pid=$!; status=""
  while kill -0 $pid 2>/dev/null; do
    sleep 1
    if [ -n "$name" ] && [ $FULL = 0 ] && grep -q '^FAIL ' "$log"; then status=fail; kill $pid 2>/dev/null; break; fi
    if [ -n "$TIMEOUT" ] && [ $(( $(date +%s) - t0 )) -gt "$TIMEOUT" ]; then status=hang; kill $pid 2>/dev/null; break; fi
  done
  wait $pid 2>/dev/null; code=$?
  if [ -z "$status" ]; then
    if grep -q '^FAIL ' "$log"; then status=fail
    elif [ $code -ne 0 ]; then status=crash
    else status=pass; fi
  fi
  rm -rf "$tmp"
  echo "$status $(( $(date +%s) - t0 )) $code" > "$log.res"
}

# 3. The run with no twin: every check must pass, on every port offset that will be used (a port another program
#    already listens on makes some checks fail on that offset only, and every twin run there would look caught).
OFF0="${COOP_TEST_PORT_OFFSET:-0}"
IFS=',' read -r -a SLOTS <<< "${OFFSETS:-$OFF0}"
echo "mutants: run with no twin (offset(s) ${SLOTS[*]}${SUITES:+, suites $SUITES}) ..."
PIDS=(); for s in "${!SLOTS[@]}"; do run_one "" "$WORK/mut.exe" "${SLOTS[$s]}" "$WORK/none-${SLOTS[$s]}.log" & PIDS+=($!); done
for p in "${PIDS[@]}"; do wait "$p"; done
secs=0
for off in "${SLOTS[@]}"; do
  read -r st s code < "$WORK/none-$off.log.res"
  OKS=$(grep -c '^ok ' "$WORK/none-$off.log"); FAILS=$(grep -c '^FAIL ' "$WORK/none-$off.log")
  if [ "$st" != pass ] || [ "$OKS" -eq 0 ]; then
    echo "mutants: the run with no twin did not pass on offset $off ($st, exit $code, $OKS ok, $FAILS failed); nothing else is judged:"
    grep -m10 '^FAIL ' "$WORK/none-$off.log"; tail -3 "$WORK/none-$off.log"; KEEP=1; exit 1
  fi
  [ "$s" -gt "$secs" ] && secs=$s
done
echo "mutants: run with no twin: $OKS ok, 0 failed, ${secs} s"
[ -n "$TIMEOUT" ] || TIMEOUT=$(( secs * 3 + 60 ))

# 4. One run per twin.
NAMES=(); KINDS=()
for n in "${RT[@]}"; do pick "$n" && { NAMES+=("$n"); KINDS+=(rt); }; done
for n in "${CT[@]}"; do pick "$n" && { NAMES+=("$n"); KINDS+=(ct); }; done
declare -A BUSY=()   # slot index -> pid
start_twin() {   # <i> <slot>
  local i="$1" s="$2" n="${NAMES[$1]}" exe="$WORK/mut.exe"
  if [ "${KINDS[$i]}" = ct ]; then
    exe="$WORK/ct-$n.exe"
    if ! mcs -d:COOP_MUT -d:"MUT_$n" -main:MutSuites -out:"$exe" "${FILES[@]}" "${MUTSRC[@]}" > "$WORK/$n.log" 2>&1; then
      echo "build 0 1" > "$WORK/$n.log.res"; return; fi
  fi
  run_one "$n" "$exe" "${SLOTS[$s]}" "$WORK/$n.log"
}
i=0
while [ $i -lt ${#NAMES[@]} ] || [ ${#BUSY[@]} -gt 0 ]; do
  for s in "${!SLOTS[@]}"; do
    if [ -n "${BUSY[$s]:-}" ] && ! kill -0 "${BUSY[$s]}" 2>/dev/null; then wait "${BUSY[$s]}" 2>/dev/null; unset "BUSY[$s]"; fi
    if [ -z "${BUSY[$s]:-}" ] && [ $i -lt ${#NAMES[@]} ]; then
      echo "mutants: [$((i + 1))/${#NAMES[@]}] ${NAMES[$i]} (offset ${SLOTS[$s]})"
      start_twin $i $s & BUSY[$s]=$!; i=$((i + 1))
    fi
  done
  sleep 1
done

# 5. The table.
CAUGHT=0; MISSED=0; BROKE=0; ROWS=()
for n in "${NAMES[@]}"; do
  read -r st secs code < "$WORK/$n.log.res"
  first=$(grep -m1 '^FAIL ' "$WORK/$n.log" | cut -c6- | cut -c1-110)
  case "$st" in
    fail)  r="caught"; CAUGHT=$((CAUGHT + 1)); why="$first";;
    hang)  r="caught"; CAUGHT=$((CAUGHT + 1)); why="hang: no end after ${secs} s";;
    crash) r="caught"; CAUGHT=$((CAUGHT + 1)); why="crash (exit $code): $(grep -m1 -E 'Exception|rror' "$WORK/$n.log" | cut -c1-100)";;
    pass)  r="MISSED"; MISSED=$((MISSED + 1)); why="all $(grep -c '^ok ' "$WORK/$n.log") checks passed";;
    build) r="broke-the-build"; BROKE=$((BROKE + 1)); why="$(grep -m1 'error' "$WORK/$n.log" | cut -c1-110)";;
  esac
  ROWS+=("$r|$n|${secs}|$why")
  printf '%-16s %-34s %5ss  %s\n' "$r" "$n" "$secs" "$why"
done
if [ -n "$REPORT" ]; then
  { echo "| Twin | Result | Seconds | First failing check / note |"; echo "|---|---|---|---|"
    for row in "${ROWS[@]}"; do IFS='|' read -r r n s w <<< "$row"; echo "| \`$n\` | $r | $s | ${w//|//} |"; done
    echo; echo "Suites: ${SUITES:-the whole suite}. Run with no twin: $OKS ok, 0 failed. Twins: ${#NAMES[@]}; caught $CAUGHT, MISSED $MISSED, broke-the-build $BROKE."
  } > "$REPORT"
fi
echo "mutants: run with no twin $OKS ok, 0 failed; ${#NAMES[@]} twin(s): $CAUGHT caught, $MISSED MISSED, $BROKE broke-the-build$( [ $MISSED -eq 0 ] && echo ' - ALL CAUGHT')"
[ $MISSED -eq 0 ]
