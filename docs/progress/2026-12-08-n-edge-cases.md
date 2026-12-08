## 2026-12-08 — edge cases with three or four players: sweep and five fixes

Six read-only sweeps of main + PRs 683, 695, 700 (simultaneous actions and ordering; drops, host leaving, seats and
stand-ins; bandwidth and slow loaders; conversations and group decisions; split parties and loot; the rule files
N-PLAYER.md 8.4 had only grepped). About 55 findings, none crash-class, ranked with severity and confidence in
`docs/risks/n-player-edge-cases.md`, with corrections to N-PLAYER.md section 8 and merged architecture suggestions.

Fixed here (game-free, `src/Session.cs`), each with a check in the new `NedgeTest` that failed before the fix
(7 of 15 checks fail on main). Whole suite 6803 ok, 0 failed (`tools/test-quiet.sh`); `tools/build-mcs.sh` against the 2.1.7b libraries: `coretypes: ok`:

- E1: a joined copy in another area than the host forgets its pick-up totals, so things it looted there are not taken
  from the host's area when it comes back without a save.
- A2: the cap on orders held while the host saves counts per player.
- B1: the save that ends a hand-over asked only for players joining from elsewhere goes to them and anyone else
  waiting for a save, not to everyone in step. A state check's ask still goes to everyone (LoopbackTest's opt-out
  check needs the opted-out copy to receive it).
- B9 was tried and dropped: BotTest's `steam-public-approval` expects the behaviour it would have changed.
- B2: the 10 s fallback save for a newcomer keeps a save owed to everyone (camp, hire, a loaded save) owed.
- C1: a save is paced by its own recipients' bulk lanes, not by another player's.

Second batch (same PR): C3 (the others hear why the travel save waits for a loader, and follow after the usual wait),
C4 (a newcomer-only save waits only on its own recipients' loads), U3 (a cutscene that came in a save waits 60 s for the
host's step, not 10 s, not counting an open conversation; `ScenestepTest`), A7 (a second take of the same item is
refused with a line), E4 (game part: zone and health-trigger events stay in the store while the copy is not in the
host's area), E5 (game part: the area's loot list goes only to the asker), A10 and C8 (wording, "Sent" for recipients
only). E2 stays open: it needs a per-deal ack from the host.

Third batch (same PR, host decides, older builds keep the old behaviour): E2 (`vendor.done` ends a trader's hold at
the next copy of the host's belongings, `NedgeTest`), A3 (the world-map pause key sends `want=stop/go`; `MaptravelTest`),
A4, A5, A6/E6 (`src/Firstclaim.cs`: a second player's use of the same object within 2 s, by request or by a walk-up order's arrival on the host, a different party pick within
10 s or a different exit within 8 s is refused with a line naming the first; `FirstclaimTest`). Whole suite 6834 ok,
0 failed; build-mcs and coretypes ok. The game parts have not run. Scenario for a table of 3 (needs PR 683):
`n-two-buyers` (in the project files, not committed until 683 is in).

Left for their owners (told them): A1/E3 and D-series to PR 700's thread, B3-B6 to the seats work. Next: C2 (per-recipient save cursors), B6, D4/D6/D7, A8 (watchers see toggles late), A9/D12 (two camp asks).
Never run in the game.
