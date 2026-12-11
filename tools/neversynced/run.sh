#!/bin/bash
# Never-synced audit (docs/research/never-synced.md): lists the game's own saved state that a unit or a fact keeps beside
# its blueprint, for comparing against what the mod sends. Game-free; needs mono, mcs, Mono.Cecil and the game's dlls.
#
#   tools/neversynced/run.sh <Managed>    prints two tables into $KC_NEVERSYNCED_DIR (default /tmp/kc-neversynced):
#     parts.tsv  every UnitPart / EntityPart type: its [JsonProperty] members, who creates it (Ensure<T>/Add<T>)
#     facts.tsv  every BlueprintComponent with [JsonProperty] members (per-fact data the corrections do not copy),
#                with its use count from docs/risks/game-data-types.md and how often src/ names it
set -euo pipefail
cd "$(dirname "$0")/../.."
[ $# -ge 1 ] || { sed -n '2,9p' "$0"; exit 2; }
M="$1"; W="${KC_NEVERSYNCED_DIR:-/tmp/kc-neversynced}"; mkdir -p "$W"
CECIL=$(ls /usr/lib/mono/gac/Mono.Cecil/0.11.*/Mono.Cecil.dll 2>/dev/null | head -1)
[ -n "$CECIL" ] || { echo "neversynced: Mono.Cecil.dll not found (it comes with mono-devel)" >&2; exit 2; }
cp "$CECIL" "$W/"
mcs -nologo -out:"$W/parts.exe" -r:"$CECIL" tools/neversynced/Parts.cs
mcs -nologo -out:"$W/facts.exe" -r:"$CECIL" tools/neversynced/Facts.cs
mono "$W/parts.exe" "$M" parts > "$W/parts.tsv"
mono "$W/facts.exe" "$M" > "$W/facts.raw"
python3 -I - "$W/facts.raw" docs/risks/game-data-types.md src > "$W/facts.tsv" <<'PY'
import re, sys, os
raw, types, src = sys.argv[1:4]
use = {}
for l in open(types, encoding='utf-8'):
    m = re.match(r"\| `([^`]+)` \| (\d+) \| (\d+) \|", l)
    if m: use[m.group(1).split('.')[-1]] = int(m.group(2)) + int(m.group(3))
text = ''
for root, _, files in os.walk(src):
    for f in files:
        if f.endswith('.cs'): text += open(os.path.join(root, f), encoding='utf-8', errors='replace').read()
rows = []
for l in open(raw, encoding='utf-8'):
    name, base, saved = l.rstrip('\n').split('\t')
    short = name.split('.')[-1].split('/')[-1]
    rows.append((use.get(short, 0), short, base, saved, text.count(short)))
for r in sorted(rows, reverse=True): print('%d\t%s\t%s\t%s\tsrc=%d' % r)
PY
echo "neversynced: $(wc -l < "$W/parts.tsv") unit parts, $(wc -l < "$W/facts.tsv") components with per-fact data; tables in $W"
