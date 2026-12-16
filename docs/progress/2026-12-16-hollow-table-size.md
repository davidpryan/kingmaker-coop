## 2026-12-16 — hollow passes from the table size: ch3-sweep, ch4-sweep, partymemory, host-turns (scenariolint beyond-table, shared-account)

PC job 2026-12-16-hollow68 (main d968183c, pairs) passed these with skipped steps. Label: **SETUP-ERROR** (scenario header).

- ch3-sweep, ch4-sweep: `C2 move {m2} -4 0 -> skip: needs C2 (a table of 3 copies; this one has 2)`; a skip ends the scenario,
  so every step after it was "not run". The pair versions now have no C2/C3 lines; `ch3-sweep-4` and `ch4-sweep-4` keep them with
  `# players: 4` (fullsuite runs them on the table, after the pair version passes).
- partymemory (and host-turns, host-turns-swap, same skip): `memory-file 1 -> skip: the host and ... share one account`. The PC's
  copies share one Steam account; on a table of three each joined copy gets a key of its own (`Botsteam.TableKey`), so they now say
  `# players: 3`.
- Checks (every mistake becomes a check): scenariolint `beyond-table` (a C2/C3 line beyond `# players:`) and `shared-account`
  (memory-file / turn-end / turn-check on a pair without `# needs: steam`), with selftest cases; four older selftest snippets that
  used C2 now say `# players: 3`.
- Cloud: whole suite `COOP_TEST_PORT_OFFSET=9000 tools/test-quiet.sh --par 4`: 10597 ok, 0 failed. scenariolint selftest 168/0 wrong, lint 0 findings, preflight --static ok, datacheck 0 findings. Not run in the game.
