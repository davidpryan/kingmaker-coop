# Game data scan

Counts which scripted and data types the game's content uses and ranks them for co-op risk. Results:
`docs/risks/game-data-scan.md` (ranked, written by hand) and `docs/risks/game-data-types.md` (generated). Read-only
on the game; run it against a test copy, never the owner's real install. Outputs go to `local/` (git-ignored).

```
# 1. object counts per script class (Python 3, no packages; reads only the object tables, a few minutes for all files)
D=".../Kingmaker.app/Contents/Resources/Data"     # Windows: Kingmaker_Data
python3 tools/game-data-scan/unityscan.py "$D" local/lib.tsv sharedassets1.assets
python3 tools/game-data-scan/unityscan.py "$D" local/scene-all.tsv 'level*' sharedassets0.assets 'sharedassets[2-9]*.assets' 'sharedassets1?*.assets'
awk -F'\t' 'NR>1 && $2=="Assembly-CSharp.dll"{print $1"\t"$3"\t"$4}' local/scene-all.tsv > local/scene.tsv

# 2. base classes and called methods of every game type (Mono + Mono.Cecil, e.g. apt-get install mono-devel)
mcs -r:"$(ls /usr/lib/mono/gac/Mono.Cecil/0.11*/Mono.Cecil.dll)" tools/game-data-scan/Hier.cs -out:local/hier.exe
MONO_PATH="$(dirname "$(ls /usr/lib/mono/gac/Mono.Cecil/0.11*/Mono.Cecil.dll)")" mono local/hier.exe "$D/Managed/Assembly-CSharp.dll" local/hier.tsv

# 3. the generated table
python3 tools/game-data-scan/report.py local/lib.tsv local/scene.tsv local/hier.tsv docs/risks/game-data-types.md
```

`unityscan.py` handles Unity serialized format 17 without type trees (2.1.7b is Unity 2018.4.10f1); another format
is skipped. Blueprints, their components and every action, condition and cutscene command are separate Unity
objects in Kingmaker, so one object is one use. The 2026-12-07 run left visual, sound and UI classes out of
`scene.tsv`; `report.py` reads either column layout.
