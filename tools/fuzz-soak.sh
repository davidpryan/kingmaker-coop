#!/bin/bash
# Long sync-fuzzer soak (game-free): runs tests/FuzzTest.cs's campaigns in parallel shards for a wall-clock budget,
# over several modes, and gathers every failing seed (with its shrunk steps and replay line) in one summary.
# Made for spare cloud or PC time; see docs/fuzz.md "Soak runs".
#
#   tools/fuzz-soak.sh [minutes] [shards] [modes]
#     minutes  wall-clock budget (default 60)
#     shards   parallel mono processes (default: number of cores)
#     modes    comma list of modes (default p4,p3,crowd4,long4,delta4); each a set of COOP_FUZZ_* variables:
#              p<N>      plain runs with N joined players
#              crowd<N>  crowd runs (waves, deaths, summons, late joins) with N players
#              long<N>   long sessions (COOP_FUZZ_LONG=1: 150-400 steps, bursts of simultaneous actions)
#              delta<N>  plain runs with snapshot deltas on (the default in the game)
#              longdelta<N>, longcrowd<N>, crowddelta<N>  combinations
#              net<N>    internet runs (COOP_FUZZ_NET=mixed: good-wifi host, players on good-wifi/bad-link/far-flaky,
#                        shared host upload, 1 MB saves, stalls); netbad<N>, netfar<N>: everyone on bad-link / far-flaky;
#                        netcrowd<N>, netlong<N>, netdelta<N>: mixed internet with crowds / long runs / snapshot deltas
#   COOP_SOAK_SEED   first seed (default 1000000); each shard walks its own range, chunk by chunk
#   COOP_SOAK_CHUNK  seeds per mono call (default 200)
#   COOP_SOAK_OUT    output folder (default local/fuzz-soak/<time>)
#
# Writes <out>/summary.txt (runs, failures by mode and oracle, every replay line) and <out>/fail-*.txt (each failure's
# full printout). Rebuilds test.exe once unless COOP_SOAK_NOBUILD=1. Uses COOP_TEST_ONLY=Fuzz, no ports.
set -uo pipefail
cd "$(dirname "$0")/.."
MINUTES=${1:-60}
SHARDS=${2:-$(nproc 2>/dev/null || echo 2)}
MODES=${3:-p4,p3,crowd4,long4,delta4}
FIRST=${COOP_SOAK_SEED:-1000000}
CHUNK=${COOP_SOAK_CHUNK:-200}
OUT=${COOP_SOAK_OUT:-local/fuzz-soak/$(date -u +%Y%m%d-%H%M%S)}
mkdir -p "$OUT"
[ "${COOP_SOAK_NOBUILD:-}" = "1" ] || tools/test.sh --build >/dev/null || { echo "fuzz-soak: build failed" >&2; exit 2; }
cp test.exe "$OUT/test.exe"   # the soak keeps its own copy, so a rebuild during the run changes nothing
IFS=',' read -r -a MODE_LIST <<< "$MODES"
END=$(( $(date +%s) + MINUTES * 60 ))

mode_env() {   # prints the env assignments for a mode
  local m=$1 n=${1//[!0-9]/}; n=${n:-4}
  local e="COOP_FUZZ_PLAYERS=$n"
  case "$m" in
    p*) ;;
    netbad*) e="$e COOP_FUZZ_NET=bad-link" ;;
    netfar*) e="$e COOP_FUZZ_NET=far-flaky" ;;
    netcrowd*) e="$e COOP_FUZZ_NET=mixed COOP_FUZZ_CROWD=1" ;;
    netlong*) e="$e COOP_FUZZ_NET=mixed COOP_FUZZ_LONG=1" ;;
    netdelta*) e="$e COOP_FUZZ_NET=mixed COOP_FUZZ_SNAPDELTA=1" ;;
    net*) e="$e COOP_FUZZ_NET=mixed" ;;
    crowddelta*) e="$e COOP_FUZZ_CROWD=1 COOP_FUZZ_SNAPDELTA=1" ;;
    crowd*) e="$e COOP_FUZZ_CROWD=1" ;;
    longcrowd*) e="$e COOP_FUZZ_LONG=1 COOP_FUZZ_CROWD=1" ;;
    longdelta*) e="$e COOP_FUZZ_LONG=1 COOP_FUZZ_SNAPDELTA=1" ;;
    long*) e="$e COOP_FUZZ_LONG=1" ;;
    delta*) e="$e COOP_FUZZ_SNAPDELTA=1" ;;
    *) echo "fuzz-soak: unknown mode $m" >&2; exit 2 ;;
  esac
  echo "$e"
}
for m in "${MODE_LIST[@]}"; do mode_env "$m" >/dev/null || exit 2; done

shard() {
  local k=$1 i=0
  local seed=$(( FIRST + k * 10000000 ))
  while [ "$(date +%s)" -lt "$END" ]; do
    local m=${MODE_LIST[$(( (i + k) % ${#MODE_LIST[@]} ))]}
    local log="$OUT/shard$k-$m-$seed.log"
    env $(mode_env "$m") COOP_TEST_ONLY=Fuzz COOP_FUZZ_SEED=$seed COOP_FUZZ_RUNS=$CHUNK mono "$OUT/test.exe" > "$log" 2>&1
    if grep -q "^FAIL\|\[fuzz\] seed " "$log"; then cp "$log" "$OUT/fail-$m-$seed.txt"; fi
    echo "$m $seed $CHUNK $(grep -c '\[fuzz\] seed ' "$log")" >> "$OUT/done-$k.txt"
    rm -f "$log"
    seed=$(( seed + CHUNK )); i=$(( i + 1 ))
  done
}
echo "fuzz-soak: $SHARDS shard(s), $MINUTES min, modes $MODES, out $OUT"
for k in $(seq 0 $(( SHARDS - 1 ))); do shard "$k" & done
wait

{
  echo "fuzz-soak summary $(date -u +%Y-%m-%dT%H:%MZ): $SHARDS shard(s), $MINUTES min, modes $MODES"
  echo "commit: $(git rev-parse --short HEAD 2>/dev/null)$(git diff --quiet 2>/dev/null || echo ' (+ local changes)')"
  cat "$OUT"/done-*.txt | awk '{runs[$1]+=$3; bad[$1]+=$4} END {for (m in runs) printf "  %-12s %8d runs  %5d failing\n", m, runs[m], bad[m]}' | sort
  echo
  echo "failures by oracle (mode, oracle):"
  for f in "$OUT"/fail-*.txt; do [ -e "$f" ] || continue; m=$(basename "$f" | cut -d- -f2)
    grep -h '\[fuzz\] seed ' "$f" | sed -E 's/.*: ([a-z]+)[ :].*/\1/' | sed "s/^/  $m /"; done | sort | uniq -c | sort -rn
  echo
  echo "replay lines:"
  for f in "$OUT"/fail-*.txt; do [ -e "$f" ] || continue; m=$(basename "$f" | cut -d- -f2)
    grep -h '\[fuzz\] seed \|\[fuzz\] replay:' "$f" | sed 's/^ *\[fuzz\] /  /' | sed "s/^  seed/  [$m] seed/"; done
} > "$OUT/summary.txt"
cat "$OUT/summary.txt"
