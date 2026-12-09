## 2026-12-09 — Full suite, save scenarios (groups H, L; savedie, roundsave, party-ask-save)

Read from the PC's full-suite result lines (main 9b326b9; all ran before 08:23, so with every switch as set, not the
switches-off artifact). save-rescue, solo-backup, load-combat-save and load-varnhold-save were already fixed in the
scenarios by #887 (not yet rerun). The rest, none a co-op bug as far as the result lines show:

- save-delta, save-carry: on the Oleg's save "the changed parts are 533 KB of 547 KB": nearly every byte is in entries
  that change, so the host sends it whole by design. Both now ask for the epilogue fixture, where save-pack's run sent 3
  of 5 saves as parts. save-delta's first check only reports (savedelta is on by default, so the fixture load already
  left the copy a kept save).
- save-pack: 0 packed although the save was 2.6 MB: on one machine the link is fast, so packing never pays after the
  first send (`Savepack.Pays`); the fake-game test already sets `PackAlways` for this reason, the scenario never did.
  New bot verb `save-delta pack-always on|off` (host) sets it; the host's save-delta answer now ends with "last not
  packed: <why>" (`Session.LastPackWhy`).
- savedie: the spawned enemy was dead on both copies at the first look with no kill skipped or made by the spell: the
  party fought it. It is now immortal on the host (`area-immortal spawned`) for the DC 1 half, off for the DC 60 half.
- roundsave: the log line it waited for is said once per session (`Once`), so after an earlier round save in the same
  chunk it never comes; the held enemy could also die to the host's attack first. Now `roundsave-state mark` /
  `expect left` (the counter since the mark) and the enemy is immortal.
- party-ask-save: the PC's quick save took 1.5 s and the confirm came at a fixed 4.5 s, after it. Now `C when host-busy 12
  party-screen go` fires on the first frame the joined copy hears the host is saving.

Not done: with a late fourth player, the next save still goes whole to everyone (no common kept save); a split send is
still only proposed.

Tests: tools/test-quiet.sh whole suite 9283 ok, 0 failed; tools/build-mcs.sh against the 2.1.7b dlls: coretypes ok.
Not run in the game: rerun save-delta, save-carry, save-pack (epilogue fixture), savedie, roundsave, party-ask-save,
save-rescue, solo-backup, load-combat-save, load-varnhold-save.
