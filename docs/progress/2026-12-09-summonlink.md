## 2026-12-09 — Summons and pets follow their summoner's or master's player (soak-fight's dog)

The PC soak on main 7f64f946 failed `summon-side` twice in soak-fight: C1's Summon Monster I dog was "controllable no,
summoner seen by the mod no" on the host and on C1. Cause (IL and blueprint data, NOTES.md): the game's own summon spells
make summons its AI runs (192 of 193 spawn actions have `IsDirectlyControllable` false), and the mod linked a summon to its
summoner only when it was directly controllable. Pets were never linked to their master, so an animal companion stayed the
host's (its master's player could not click it) unless the host assigned it by hand.

- New game-free rule `src/Summonlink.cs` (which party member a unit follows: a summon's summoner unless it names itself or is
  an enemy's; a pet's master), suite `tests/SummonlinkTest.cs` (host and two joined players: a pet follows its master's
  player on all copies and its clicks run; an AI summon and its own summon follow the chain; an assigned pet keeps its
  owner; the summoner's player leaves and the host controls the summons; switch off).
- Game part (`GameBridge.Orderorigin.cs`): `SummonlinkOfUnit`, `SummonlinkOf` (the host's lookup for an order on a unit it
  never linked, replaces `OrderoriginSummonerOf`), and `SummonlinkTick` (host, every 2 s over `ControllableCharacters`).
  `AfterSummonRule` links every summon of the player's characters, not only controllable ones.
- Session: `NoteSummoner` sends the party list again when a party slot (a pet) gets a link, so joined copies learn the pet's
  owner at once. Fixed on the way: a joined copy followed the host's summon link even for a unit the party list named the
  host for (a pet the host kept), so the host and the joined copy disagreed; `ControlOf` now looks up the link only for a
  unit this copy has no owner for.
- Who runs an uncontrollable summon's AI does not change (game AI with control lost: the host, switch "orderhost").
- Bot: `summon-side` now passes when the summon is linked here and has its summoner's owner; "controllable" is shown, not required.
- Ran: the whole suite (see the commit). Not run in the game. Game run line: `scenarios: soak-fight` on a table of 3-4
  (and `summon-owner`, `summon-party`, `pet-growth` as regressions).
