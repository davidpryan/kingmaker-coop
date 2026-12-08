## 2026-12-08 — dead summons in the character lists (audit of every walk over ControllableCharacters/AllCharacters/Party)

The game keeps a summon of a party member in `Player.ControllableCharacters` and `AllCharacters`, alive or dead
(2.1.7b IL, `Player.UpdateCharacterLists` takes every unit of the cross-scene state; NOTES 2026-12-07; run F saw the host
keep a dead one and the joined copy drop it: party level 11 against 10). `Player.Party` is not affected: it needs the unit
(or its master, for a pet) in `PartyCharacters`. `UnitPartSummonedMonster` has no removal on death, so "has the part and is
not in `Player.Party`" names a summon alive or dead (new rule `src/Realparty.cs`, game part `GameBridge.Realparty.cs`:
`RealControllable(player)`, `RealAll(player)`).

Changed to the filtered lists (they count, fingerprint, compare or index characters):
- state check: `story.party`, `story.levels` (`PartyLevelSum`), `story.roster`; the repair side that must match them
  (`Repair`: `PutControllable`, levels plan, `InPlayLeft`, `RosterHere`); level-check (`Levelcheck`), party-slot list
  (`GetParty`), xp sync and catch-up (`Partyxp`, `GameBridge.cs` xp correction), portrait tables (`Portraits`),
  nearest party member for a point (`Local`), needs check, audit/castcheck party names, soak anchors.
- test bot: `BotUnit` indexes, formation moves, field trip, bot-cleanup (now also kills a live summon), give, change, party print.
Left as they were, each on purpose: the "not a party member" filters that look for lootable bodies, vendors, strangers and
enemies (a dead summon being skipped there is right); orders and "belongs to" (`Stophold`, `Tbset`, `Orderorigin`, `Local` roll
gate, `GameBridge.cs` order path: a live controllable summon is a party-like unit by the #445 design, and the summon's own part
decides); weapon sets and `Door` marks (keyed by unit id, a summon has none); `Snapshot`/`Abil` (the host sends every unit anyway);
`GameOverController`-style "someone is conscious" (mirrors the game); every user of `Player.Party` (already without summons).
Not decided: `Motion` skips host-motion following for any unit in `ControllableCharacters`, so a live summon on a joined copy
is not moved by the host's motion stream: only a game run (scenario `summon-owner` shows it moving) can say if that matters.

New: `tests/RealpartyTest.cs` (rule, 8 checks); scenario `summon-party` (summon, kill, then `summon-counts` equal on both copies
before, with the summon alive and after its death; the joined player owns the live summon; no "story state differs" line);
bot action `summon-counts`. Built in the cloud with `tools/build-mcs.sh` against the 2.1.7b libraries: compiled, `coretypes: ok`.
Never run in the game.
