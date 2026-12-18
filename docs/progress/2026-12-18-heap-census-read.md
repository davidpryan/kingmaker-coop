## 2026-12-18 — Heap census soak read (#1115): no mod table grows; the joined copy keeps game Unity objects

PC job `2026-12-18-soak-2c-census` (2 copies, 60 min, `loadprobe handoff=4 hostload=1`, main with PR 1135): 803 steps
ok, 0 failed. Load probe: host +0.18 MB per own load (57), joined copy +1.64 MB per load of the host's save (28).

Census, summed over the "grew since the last load" entries the bring-back kept (its lines are cut, so only each load's
largest growths are seen):

| count | joined copy (28 loads) | host (57 loads) |
|---|---|---|
| unity.Material | +1190 (in 26 loads, about +45 each) | +596 (about +10 each) |
| unity.Mesh | +140 | +22 |
| unity.WeaponEnergyDamageDice | +180 | +90 |
| unity.GameObject / Transform | +149 / +158 | +6696 / +181 (host's UI comes and goes) |

No EventBus, mod static or nested mod table showed among the growths after the census's own first reading. Read: the
joined copy's loads leave game Unity objects (Materials, Meshes, enchantment components) that something in the game
still references (the game unloads unused assets itself, so a plain unload would not free them), about four times as
many as the host's loads. Which game object holds them is not known; nothing in the mod was found to hold them.
Not fixed. The owner asked to leave the PC idle after this run.
