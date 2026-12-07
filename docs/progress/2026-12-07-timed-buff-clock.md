## 2026-12-07 — scenario timed-buff-clock (coverage audit, second half of the partial rows)

Two bot scenarios built from words already on main, for the partial rows "7 companion death, resurrection, lost list" (a companion downed dead and raised
with `revive`, life, party and roster compared on both copies) and "timed-buff" (a Hold Person buff on a spawned kobold, then `clock-ahead 900`; the buff
must be gone on both copies). Also a NOTES.md entry that Magic Fang and Combat Expertise save-load effects are a known game quirk (row E). Tests: Bot suite
and `tools/gen-docs.py`; whole suite run before commit, see the commit. WRITTEN, NOT RUN in the game: the scenarios are untested against the real game.
