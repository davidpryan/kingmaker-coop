# 2026-12-08 Weak spots 8 and 9: broken objects and containers in the state check; rules changed mid-session

Weak-spot list 2026-12-08 (`/mnt/project-files/weak-spots/ranked-2026-12-08.md`), items 8 and 9. Nothing here has run
in the game; the fake-game suites and a real build against the game's dlls (mcs, coretypes ok) did.

- **objcheck** (`src/Objcheck.cs`, `src/Game/GameBridge.Objcheck.cs`, report only, on by default): three `info.` keys in
  the state check. `info.objects.out` lists the area's map objects that are out of the game: a breakable wall is a map
  object whose `DamageToMapObjectTrigger` (through `InvisibleKittenComponent`, read in the IL) hides it with
  `HideMapObject`, so a wall broken on one copy only shows here. `info.objects.state` lists the in-game objects' states
  (the same text `local.objects` sends: revealed, trap, unlocked, door, lever, hidden cache, skill check), so a state
  the 15 s backstop could not set shows too. `info.loot` lists each loot container that holds items with a
  stacks/items/hash text, so a chest emptied on one copy shows without anyone opening it. `local.objects` in
  `src/Topicdrift.cs` now names `info.objects.state` as its check. Bot word `objects-print`; scenario `objects-same`.
- **ruleswatch** (`src/Ruleswatch.cs`, every copy, on by default): each copy reads its rules settings every 5 s
  (difficulty options incl. encumbrance and true death, kingdom options, turn-based, auto end of turn, auto-pause,
  language: the precheck's facts, without the costly ones). A change that stays 8 s makes that copy start "Check before
  playing" by itself (a joined copy's run goes to the host, which asks the rest), so the difference shows in every
  window concerned. The host also runs it every 25 min while players are with it. The run carries its reason
  (`autowhy`, `PrecheckExchange.AutoWhy`), so the notice says "after a setting changed" or "on its half-hourly round".
  The difficulty options also go into the state check as `info.rules` (report only). Bot words `rules-set encumbrance
  toggle|on|off` and `rules-watch [expect n]`; scenario `rules-midsession`.

Tests: `tests/ObjcheckTest.cs`, `tests/RuleswatchTest.cs` (host and three joined players over PartyHub: a joined
player's change, a host's change, clicking through options gives one run, the round, switch off, bot gating).
Whole suite: see the PR (TopicdriftTest's `loot.closed` failure is on main already and is fixed by PR 813).

Next: run `objects-same` and `rules-midsession` on the PC; break a wall on the host only (a level with a breakable
wall) and see `info.objects.out` listed in the report.
