## 2026-12-10 — Sync review for N players: the four open rows fixed

The open rows O1-O4 of `docs/reviews/2026-12-10-nplayer-sync.md`: the host's "conversation over" waits behind the
answer it follows, so a story box from a conversation's last answer shows on the speaker's copy (O1); a joined
player's walk-up refused by the one-use rule is counted and announced, so its fallback does not use the object again
(O2); a check before playing waits only for the copies it asked (O3); a kept decision store drops its counts when the
host's numbering started over (O4). Each has a fake-game check and a mutation twin, all caught.

Ran: whole suite (`tools/test-quiet.sh`: 9897 ok, 0 failed) and `tools/build-mcs.sh` against the 2.1.7b libraries
(coretypes ok); replay corpus output identical to the base. Nothing ran in the game. Worth a PC run: `box-speaker` (O1), a walk-up of two players to one object
(O2, `n-*` table), `precheck` with a late joiner (O3). Every mistake becomes a check: no set-up fault was involved.
