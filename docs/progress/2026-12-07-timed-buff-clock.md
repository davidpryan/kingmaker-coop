## 2026-12-07 — scenario timed-buff-clock (coverage audit, second half of the partial rows)

One bot scenario built from words already on main, for the partial row "timed-buff" (item 25): a Hold Person buff on a spawned kobold, then `clock-ahead 900`;
the buff must be gone on both copies. Also a NOTES.md entry that Magic Fang and Combat Expertise save-load effects are a known game quirk (row E).
`raise-after-death` was dropped: PR 626 has it. Tests: whole suite 5985 ok before the last merges, Bot suite after. WRITTEN, NOT RUN in the game.
