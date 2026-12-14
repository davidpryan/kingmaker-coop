# 2026-12-14: round-5 and soak PRs merged together

PRs 1036, 1037, 1040, 1044, 1045 and 1046 all edited the same lists (scenariolint rules and selftest cases, triage labels,
src/Soak.cs, BotTest). They were merged into one branch on main with their own commits kept, conflicts resolved by keeping
both sides (one `mod.table_entries` line: 1035's `ModTables.Entries` plus 1037's per-table keys; BotTest runs both p5 and p6;
n-summon gets both `H assign all H` and the `caster` pick).

Ran: `tools/test-quiet.sh --par 4` 10350 ok, 0 failed; scenariolint selftest 116 ok and 560 files 0 findings; triage
selftest 107, 0 wrong; datacheck selftest 88, 0 failed.
