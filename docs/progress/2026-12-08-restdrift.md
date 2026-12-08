## 2026-12-08 — Rest and time-skip state compared and corrected in place (switch restdrift)

Follow-up of PR 800, which named what a time skip changes and nothing compared: random encounter timers, camping state,
companion stories and vendor restock. Those were left to the host's save that only a skip of more than 3 hours loads,
so a short skip, a missed message or a joined copy's own game left them apart for good.

**Read from the 2.1.7b IL (Mono.Cecil in the cloud; NOTES.md):** the encounter timers are three private serialized
fields of `Player.REManager`, written only when an encounter starts, with the copy's own clock. The camp state that
lasts is `CampingState.ExtraEncounters`, `KnownRecipes` and `PlayedBanters`. Companion stories are a private
dictionary that `CompanionStoriesManager.Unlock` only adds to. **There is no timed vendor restock**: shared vendor
tables change by deals, story actions and `CleanupStoreItems` when trading opens, and a joined copy already takes the
host's whole list each time trading opens (thread "vendor").

**Change (rules game-free in `src/Restdrift.cs`, game part `src/Game/GameBridge.Restdrift.cs`; nothing run in the game):**
- Three story keys in the state check: `story.encounters` (run of normal encounters, last camp encounter, last
  encounter per region; times count as the same within an hour, since each copy stamps them with its own clock),
  `story.camp` (counts and prints of the three lists) and `story.compstories`. They are listed as correctable in
  place: a difference asks the host for the detail through the existing repair.ask / repair.data path, and the joined
  copy writes the host's values (plain data fields; no game action, event or reward runs). Only a refusal falls back to
  the host's save, as for any story key.
- A blueprint the host has and this game lacks (a DLC) is noted as absent and counted as present, so it does not
  bring the host's save again and again.
- `info.vendors` (report only): tables, goods and a print of the shared vendor tables.
- Switch `restdrift` (client, opt-in list, on by default): off makes the three keys notes only.
- No new message topic (the repair path's topics are reused), so `src/Topicdrift.cs` is unchanged.
- Bot words `restdrift-print [expect-host]` and `restdrift-break encounters|camp|stories`; scenario `rest-drift`
  (pair or table of up to 4: a 2-hour rest moved in place, then a break of each value on a joined copy).

Tests: `RestdriftTest` 43 checks: texts, tolerance, plans, absent blueprints, and flows with a host and three joined
players (each copy drifting in another value, clocks a little apart, a DLC story one copy lacks, a copy that refuses,
the switch off). Mutation twins `restdrift_times_exact` and `restdrift_absent_unfolded`: both caught. Real build
`tools/build-mcs.sh` against the 2.1.7b libraries in the cloud: `coretypes: ok`; hook list regenerated (five field
lookups, owner `restdrift`). Whole suite: see the pull request.

Next on the PC: `rest-drift` on a pair, then on a table of 4.
