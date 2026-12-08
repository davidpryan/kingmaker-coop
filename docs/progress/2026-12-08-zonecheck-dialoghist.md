## 2026-12-08 — script zone on/off and dialog history in the state check (blueprint scan S4, S5)

The blueprint scan (`docs/risks/blueprint-scan-state.md`, PR 657) found two kinds of copy-local state nothing compared:
script zones switched on or off by scripts (S4: night triggers, `ScriptZoneActivate`/`Deactivate`, once-only zones) and
the game's dialog history (S5: cues seen, answers chosen, read by `CueSeen`/`AnswerSelected`/`DialogSeen` conditions,
including area-load triggers). Both are now in the state check as report-only keys, the `npccheck` way (listed with both
values when they differ two checks in a row, never counted, never a reload):

- `info.zones.off` (switch `zonecheck`, `src/Zonecheck.cs`, `GameBridge.Zonecheck.cs`): the loaded area's zones that are
  off or out of the game, by name and id. Bot words `zones-print`, `zones-noted yes|no`, `zone-active first|last|<id> on|off`.
- `info.dialog.cues/answers/dialogs/checks` (switch `dialoghist`, `src/Dialoghist.cs`, `GameBridge.Dialoghist.cs`): count
  and an order-free hash per list, rebuilt only when a count changes or a save is loaded. Bot words
  `dialoghist-print [names cues|answers|dialogs|checks [filter]]`, `dialoghist-noted yes|no`.
- Scenarios `zone-onoff` (a zone switched off on the host only must show in the joined copy's notes, and go away when
  switched back) and `seen-cues` (a conversation played to its end leaves the same history on both copies).

Game members read by reflection and compiled against the 2.1.7b libraries in the cloud (`tools/build-mcs.sh`:
`coretypes: ok`). Tests: `ZonecheckTest`, `DialoghistTest`; whole suite 6526 ok, 0 failed (`tools/test-quiet.sh`). Never run in the game.

Game run on the Windows PC (2026-12-08, one pair, normal connection, a save in the starting mansion; build of this
branch plus PR 650 and the PC's area-folder fix): 56 passed, 0 failed. `zone-onoff` 15 passed: after the host switched
one zone off, the joined copy's notes read `info.zones.off: host=1 Tutorial_1_2~f5b2295d here=0`; after switching it
back, no note. `seen-cues` 41 passed: after the conversation both copies showed `cues 35#0cbc740a answers 11#cc85d4d5
dialogs 5#82abf42b checks 0`.
