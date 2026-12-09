## 2026-12-09 — Full-suite runner moved into the repo, with a hang watchdog, right blame and a third pair (speed)

The PC's full-suite runner (`local/fullsuite.py`, `onepair.ps1`, `tablerun.ps1`) is now `tools/fullsuite/`, so it is
reviewed and has a game-free self-test (`python3 tools/fullsuite/fullsuite.py --selftest`, 24 ok). Measured on the run
of 2026-12-09 (11.9 h, 1334 chunk-minutes; table and numbers in `tools/fullsuite/README.md`):

- Hangs cost ~290 chunk-minutes: the host's game froze and the chunk waited out a 32-52 min limit. New
  `watchdog.ps1` stops a chunk when a copy's log is silent 6 min, a copy closes, or a joined copy's bot gave up.
- The five "rejoin group" hangs were one hang: **reload-state froze the host game** every time (last host step
  `H negl-apply 0 1`, then silence), but the runner blamed the chunk's first scenario because there was no result
  file, and requeued reload-state four more times. `blame()` now reads the host log's `BOT scenario` lines.
  rejoin-dialogue, rejoin-fight, rejoin-in-dungeon and reload-buffs are not known to hang.
- Fixtures no longer split chunks (33 one-scenario chunks, ~1.5 min boot/close each); chunks go longest first from
  `times.tsv`. `KC_MAX_COPIES` (default 4, owner's cap of 2026-12-09) keeps at most four copies running: two pairs,
  or the table alone; 6 with `KC_PAIRS=1,2,3` would put pair 3 beside the table.

Expected: about 8-8.5 h for the same suite at four copies (5.5-6.5 h at six) with the QuickSettle change. Not run on the PC yet; the
"Set up game testing on the Windows PC" thread switches to it after its current rerun.

Added the same day after a wider look at practice elsewhere (test impact analysis, lighter test clients):
- `--affected <base>` / `KC_SELECT=changed`: only the scenarios a change touches, plus a smoke set; core or unmapped
  files select everything. On the last eight merges it narrowed two to 4-5 scenarios, six needed everything.
- `autotest/testfx.txt` (`src/Testfx.cs`, `KC_TESTFX`): frame cap, quality level, shadows and sound off on test
  copies. Real build here with the game's dlls: coretypes ok. Not run in the game; to be measured per chunk.
- With #889 merged (a frozen host writes its result after 300 s), the watchdog's 6 min log silence is a backstop.
- Stable tier (`KC_TIER=stable`, owner's ask): scenarios whose last 3 results are clean passes run in turn (a third
  of them each run) or when a change touches them; any failure puts one back to every run. Pass history in
  `local/test-history.tsv`. From the PC's results so far 26 qualify (~10 min a run); after the 183 clean passes of
  the 2026-12-09 run repeat twice, ~1-1.25 h of an 8 h run.
