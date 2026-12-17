# 2026-12-17 - 6-hour soak with host-load control and load probe (#1115): read and fixes

PC job `2026-12-17-soak-6h-loadprobe` (main e88d931b, 4 copies, 360 min, seed 1, lag and disconnect chaos,
`loadprobe hostload=1`): 7805 steps, 0 failed, 0 skipped; hostload 175 ok.

## Memory per load (the question of #1115)

| copy | loads probed | settled heap over them | per load |
|---|---|---|---|
| host (its own saves, the game's load path) | 235 | +11.1 MB | +0.05 MB |
| client | 68 | +58.4 MB | +0.86 MB |
| C2 | 68 | +68.2 MB | +1.00 MB |
| C3 | 68 | +58.3 MB | +0.86 MB |

The game's own load keeps almost nothing; a joined copy keeps about 0.9 MB per load of the host's save. That puts the
joined copies' growth on the join path (receiving and loading the host's save), not on the game. Live heap over the run:
host 300 -> 419 MB (24 MB/hour, with 4 times the loads of before), joined 299-300 -> 447-471 MB (31-36 MB/hour).

## Other findings

- charlistguard (PR 1129) worked where it reached: 16-33 rebuilds skipped per copy, the host too (its own loads now).
  But the throw went on inside AddCharacterToLists for units that have a descriptor: IL_0033..IL_0052, a pet stands for
  its master, and the master's IsDetached is read with no check. A pet whose master a load took down throws.
- A second game error in the same moment: EncumbranceHelper.GetPartyCarryingCapacity <- LootWindowController.Update.
  The loot window's Update (157 IL bytes) reads the party's capacity and Player.Party every frame; the soak's loot step
  can leave it open when a load starts. That Update is also the likely reader behind the "get_Party" rebuilds.
- 1 differing state check on C2 in 4743 (items.total host=37 here=38), not repeated: a check caught mid-transfer.
- tools/soak-report.py (what the PC prints) showed only host and client and left out the load-probe and
  "game errors skipped" lines the bot writes.

## Changes

- charlistguard: AddCharacterToLists also leaves out a pet whose master is missing, and a unit when the player's
  PartyCharacters, ExCompanions or DetachedPartyCharacters is missing; a new prefix skips LootWindowController.Update
  while LoadingProcess.IsLoadingInProcess (counter guard.charlists.lootframes).
- tools/soak-report.py shows every copy (C2, C3) and the "game errors skipped" and "load probe" lines; the load probe
  gives the per-load figure to two decimals.

Checks: tools/test-quiet.sh --par 4: 10838 ok, 0 failed. Real build: coretypes ok. Not run in the game yet.
