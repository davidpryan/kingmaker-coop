## 2026-12-18 — Joined-copy memory per load (#1115): "loadunload" confirmed in the game

PC job `2026-12-18-soak-2c-loadunload` (2 copies, 60 min, `loadprobe handoff=4 hostload=1`, PR 1137): 720 steps ok,
0 failed. The joined copy logged `loadunload: ... unused game assets freed` after 40 same-area loads (0 into another area).

| | before (2026-12-18 census soak) | with loadunload |
|---|---|---|
| joined copy, per load of the host's save | +1.64 MB (28 loads) | +0.19 MB (42 loads) |
| host, per own load | +0.18 MB | -0.30 MB |
| joined copy's Mono heap slope | 67.7 MB/hour (2026-12-17 run) | 23.1 MB/hour |

The joined copy's per-load figure is now at the host's level: the game's skipped cleanup on same-area loads was the
cause. #1115 item 1 can close. The owner asked to leave the PC idle after this run; no further job was queued.
