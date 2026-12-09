## 2026-12-09 — Full-suite runner moved into the repo, with a hang watchdog, right blame and a third pair (speed)

The PC's full-suite runner (`local/fullsuite.py`, `onepair.ps1`, `tablerun.ps1`) is now `tools/fullsuite/`, so it is
reviewed and has a game-free self-test (`python3 tools/fullsuite/fullsuite.py --selftest`, 9 ok). Measured on the run
of 2026-12-09 (11.9 h, 1334 chunk-minutes; table and numbers in `tools/fullsuite/README.md`):

- Hangs cost ~290 chunk-minutes: the host's game froze and the chunk waited out a 32-52 min limit. New
  `watchdog.ps1` stops a chunk when a copy's log is silent 6 min, a copy closes, or a joined copy's bot gave up.
- The five "rejoin group" hangs were one hang: **reload-state froze the host game** every time (last host step
  `H negl-apply 0 1`, then silence), but the runner blamed the chunk's first scenario because there was no result
  file, and requeued reload-state four more times. `blame()` now reads the host log's `BOT scenario` lines.
  rejoin-dialogue, rejoin-fight, rejoin-in-dungeon and reload-buffs are not known to hang.
- Fixtures no longer split chunks (33 one-scenario chunks, ~1.5 min boot/close each); `KC_PAIRS=1,2,3` uses the idle
  pair e/f; tables run first on a-d while pair 3 starts; chunks go longest first from `times.tsv`.

Expected: about 5.5-6.5 h for the same suite on three pairs with the QuickSettle change. Not run on the PC yet; the
"Set up game testing on the Windows PC" thread switches to it after its current rerun.
