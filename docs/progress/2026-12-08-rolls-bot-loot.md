## 2026-12-08 — Bot actions and scenarios for the host-rolled rules; loot window waits longer on a slow link

- Bot action `rolls-stats [expect-sent]` (`GameBridge.Botrolls.cs`): counters of srhost, dispelhost, dialogcue and the
  poison round saves on this copy. Scenarios `sr-roll`, `dispel-roll`, `disease-save`, `dialog-cue` (written from the
  blueprint dump's guids: CR3_DryadStandard as the spell-resistant enemy, HoldPerson, DispelMagic; **never run in the game**,
  headers say what to adjust). `dialog-cue` needs a conversation with a Random `CueSelection`, which the dumps do not name.
- Loot flicker: the client's loot window waited a fixed 1 s for the host's list and then showed its own `AddLoot` roll for a
  spawned body. The wait now grows with the round trip (`LootWaitNow`, 1 s to 4 s). The root fix (skip `AddLoot` for
  host-spawned units, fill from `loot.all`) needs a run to measure with the `rng` report switch first. Not run in the game.
