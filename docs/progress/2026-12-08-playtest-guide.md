## 2026-12-08 — Playtest guide for the first four-player session (docs/PLAYTEST.md)

Docs only, nothing run in the game. `docs/PLAYTEST.md` is written for one host and three joined players, built on
`FIRST-SESSION.md` and `PLAYING.md`: install, host and join one at a time, check, seats, the sync panel, Sync to Host,
automatic rejoin, backups and "Restore last backup for everyone", the conversation rule (the speaker picks, the others
suggest), what to do on a desync, and what to send back (Save my logs on each computer, `diff-*.txt` files, marker names).

It says what is not on `main` yet: PR 660 (backups and restore), PR 668 (rejoin hold) and PR 669 (sync panel) are open,
and the conversation click rule (`dlgspeaker`, design decision D1) is not built, so the guide calls it a table agreement.
Four-player play is still in the design (`docs/design/N-PLAYER.md`); nothing with four real players has run.

Tests: whole suite (fake game, Mono) 6514 ok, 0 failed. Docs-only change, no code touched.
