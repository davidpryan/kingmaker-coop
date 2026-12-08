## 2026-12-08 — Scene scan: level contents ranked as co-op risks

The PC's `scene-tour` finished (370 areas read, 34 failed: mostly developer, trailer and dungeon-campaign maps; the
hang skip from PR #697 worked as designed). Dump in the project files (`scene-tour/scene-tour.jsonl.gz`, `.tour.tsv`).
`docs/risks/scene-scan.md` ranks what the levels hold against what the mod handles; top new item: loot containers whose
own action lists (`m_ItemTakenTrigger`, `m_OnClosedTrigger`) spawn units or start fights, named nowhere in `src/`.
The high-risk hand-written scripts of `scene-scripts-il.md` (SadistMageZones, BanditAmbush, Backdoor, ...) are placed in
no loaded scene. Summary script `tools/scene-scan/scan.py`. Analysis only, no mod behaviour changed, nothing run in co-op.
