## 2026-12-08 — area scenes from the host (switch scenesets, blueprint scan S1, S2, S11)

An area's extra scenes (vendors, crowds, units that appear after a story step or with a companion in the party) were
picked by each copy from its own DLC, party and flags when it loaded, so a scene could exist on one copy only. New
switch `scenesets` (on by default, both sides; `src/Scenesets.cs`, `src/Game/GameBridge.Scenesets.cs`, hooks on
`AdditionalDynamicEntry.Check` and `IsDLCEnabled.CheckCondition`):
- design: the host decides and every joined copy follows (rather than warn or block, which leaves units differing or
  stops a four-player session on any DLC difference); the host picks a DLC scene only when every player has that DLC
  (from the "dlcsave" lists; a list not yet received counts as none), so no copy is asked to load a DLC scene it may
  not have. Trade-off: while a player without a DLC plays, the host's copy also lacks that DLC's area scenes (items,
  kingdom and level-up are unchanged).
- the host sends its loaded and not-loaded extra scenes per area (topic `scenes.set`); a joined copy's loader takes the
  host's answer; a host "on" for a scene needing a DLC this copy lacks is left out and said once. A difference that
  lasts 15 s in the host's area asks for the host's save once per list version (no reload loop). `info.scenes` in the
  state check (report only).
- bot word `scenes-print [expect-host]` (fingerprint `scenes <n:hash>` for `expect-same scenes`); `dlc-off` now also
  drops the DLC from the list the host knows. Scenario `dlc-scene-capital` extended to check both copies have the same
  set and no Arcane vendor.
Ran: tools/test.sh whole suite (count in the commit message); mutation twins `scenesets_common_ignores_players` and
`scenesets_client_ignores_host` caught; tools/build-mcs.sh against the 2.1.7b libraries: compiled, coretypes ok. Never
run in the game. Scenario `dynscene-companion` (scan scenario 2): GoblinShrines entered with Nok-Nok in the party and again without; both
copies must have the same extra scenes each time. Not covered: the joined copy loading the area by itself a second before
or after the host (the file says how to try it with scripttravel off).
