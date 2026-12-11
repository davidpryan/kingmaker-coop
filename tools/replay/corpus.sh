#!/bin/bash
# Replays a folder of session recordings (rec-*.bbx, thread "blackbox") against today's session code, game-free.
#
#   tools/replay/corpus.sh <folder>            each recording: what today's code does with the recorded messages
#                                              (one summary per recording; folders below are searched too, so a
#                                              failing chunk's <KC_OUT>/rec/<chunk>/ works as it is)
#   tools/replay/corpus.sh <folder> --update   also store each output as <folder>/expected/<recording>.txt
#   tools/replay/corpus.sh <folder> --check    compare each output with the stored one: exit 1 and a diff for each
#                                              recording whose replay changed (a golden master for sync rules)
#
# Keep the corpus in the project files (/mnt/project-files/replay-corpus), not in git: recordings may hold player names.
# Outputs are normalized first (decimals and the clock line, which depend on the machine) so only behaviour shows.
set -euo pipefail
cd "$(dirname "$0")/../.."
[ $# -ge 1 ] || { sed -n '4,11p' "$0"; exit 2; }
DIR="${1%/}"; MODE="${2:-}"
[ -d "$DIR" ] || { echo "corpus: no folder $DIR" >&2; exit 2; }
if [ ! -f tools/replay/replay.exe ] || [ -n "$(find src tools/replay -name '*.cs' -newer tools/replay/replay.exe | head -1)" ]; then
    log=$(mktemp); tools/replay/build.sh > "$log" 2>&1 || { grep -v 'warning CS' "$log" >&2; exit 2; }; rm -f "$log"
fi
norm() { sed -E -e '/clocks: the host.s UTC clock/d' -e '/clocks: player [0-9]+.s UTC clock read/d' -e 's#managed [0-9]+/[0-9]+/[0-9]+ MB#managed N MB#g' -e 's#[0-9]+ frame\(s\) sampled#N frame(s) sampled#g' -e 's#[0-9]+ collection\(s\) during it#N collection(s) during it#g' -e 's/[0-9]+\.[0-9]+/N.N/g' -e 's/round trip of [0-9]+ ms/round trip of N ms/g'; }
n=0; changed=0; new=0
while IFS= read -r rec; do
    base=$(basename "$rec"); key=${base%.s000.bbx}; key=${key%.bbx}
    role=client; case "$base" in *-host-*) role=host;; esac
    rel=${rec#"$DIR"/}; out_name=$(echo "${rel%.s000.bbx}" | tr '/' '_'); out_name=${out_name%.bbx}.txt
    got=$(mono tools/replay/replay.exe replay "$rec" --role "$role" 2>&1 | norm || true)
    n=$((n + 1))
    exp="$DIR/expected/$out_name"
    case "$MODE" in
        --update) mkdir -p "$DIR/expected"; printf '%s\n' "$got" > "$exp"; echo "stored $out_name";;
        --check)
            if [ ! -f "$exp" ]; then echo "NEW     $rel (no stored output; --update stores it)"; new=$((new + 1))
            elif ! diff -q <(printf '%s\n' "$got") "$exp" >/dev/null; then
                echo "CHANGED $rel"; { diff -u "$exp" <(printf '%s\n' "$got") || true; } | sed -n '3,40p'; changed=$((changed + 1))
            else echo "same    $rel"; fi;;
        *) echo "== $rel ($role)"; printf '%s\n' "$got" | grep -E '^(Replay as|State checks|Messages sent|Note:|  Game )' || true;;
    esac
done < <(find "$DIR" -path "$DIR/expected" -prune -o \( -name 'rec-*.s000.bbx' -o \( -name 'rec-*.bbx' ! -name '*.s0[0-9][0-9].bbx' \) \) -print | sort)
[ $n -gt 0 ] || { echo "corpus: no rec-*.bbx under $DIR"; exit 2; }
echo "corpus: $n recording(s)$([ "$MODE" = --check ] && echo ", $changed changed, $new new")"
[ "$MODE" != --check ] || [ $changed -eq 0 ]
