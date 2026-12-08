## 2026-12-07 — middle-chapter risk rows, first half: 10 scenarios and `mid-*` bot actions (COVERAGE.md "Uncovered, Middle")

Rows from `docs/risks/COVERAGE.md` (PR 627, not merged, so that file is not edited here): held-switch, boss-phase, boss-leaves, crowd-allies,
random-pick-name, duel-lock, book-chain, npc-brawl, proximity-buff, arena-teleport. (day-triggered-talk, companion-required and quest-order went to PR 634.) Each now has
`tests/scenarios/<name>.txt`. New game part `src/Game/GameBridge.Botmid.cs` (`mid-hp`, `mid-vanish`, `mid-state` (count + fingerprint for `expect-same fp`),
`mid-arena`, `mid-pick-name` (RandomPartyUnit), `mid-zones`/`mid-zone-go`/`mid-zone-in` (script zones: the held-switch model), `mid-near`); spawn and
crowd-spawn take the side `friend` (the party's faction) for allied AI. Built with the game's dlls (`tools/build-mcs.sh`): compiles, `coretypes: ok`.
Nothing ran in the game. Limits: duel-lock models a friend against an enemy under AI, since the game's duel rule was not found by name; held-switch needs an
area with script zones and does not prove a door opens; boss-phase needs no real boss.
No sync fix was needed or found without a run. Second half: PR 634.
Tests: whole suite 6094 ok, 0 failed (tools/test-quiet.sh).

