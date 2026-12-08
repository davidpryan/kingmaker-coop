## 2026-12-08 — the kingdom across copies: why no kingdom day passed, the whole kingdom compared, buffs and decks that stayed behind (switch `kingdomdeep`)

**Why every kingdom day answered SKIP.** Read in the 2.1.7b IL: `KingdomTimelineManager.CanAdvanceTime()` is true only
when the party's world-map place (`GlobalMapState.PartyLocation`) is the settlement location of a claimed region, not
"any world-map place". The founding shortcut claims the capital region, whose prebuilt settlement sits at
`SettlementGlobalmapLocations[0]`, but the early save's party stands in an area entered from elsewhere. New host word
`kingdom-capital` puts the party's world-map place there the way the game's `GlobalMapTeleport` action does off the map
(`PartyPosition = new MapPosition(location)`; on the map as `map-enter` does). `kingdom-setup` runs it as its last
step, so every kingdom scenario built on it now passes days; `build-ch2-kingdom` runs it before saving (a ch2-kingdom
fixture made earlier must be made again, or `H kingdom-capital` run after loading it). The skip text names the word.

**A desync found by reading the day's IL.** A joined copy runs no kingdom day; when only turn, build points, unrest or
name differ it copies them in place (`KingdomPatch`). A host's day also ends kingdom buffs, draws the event decks at a
month's start, stores timeline history, updates artisans, and resolution writes the event history that story
conditions read. None of that was in `story.kingdom`, so after a patched day a joined copy kept an expired buff, an old
deck and a shorter history until the host's next save, and nothing showed it. Switch `kingdomdeep` (default on,
`.MustMatch()`) puts those lists into the fingerprint. What a plain day changes is copied in place with the numbers, so
a kingdom day still loads no save (parts `kbuffs`, `kdecks`, `ktimeline`): buffs that ran out by the host's day are
removed here as the day removes them (never added), the decks are replaced from the host's blueprint lists, the
timeline history is only extended; anything else refuses before changing anything. The rest (event history,
artisans, alignment, advisors on offer, free buildings: part `deep`) changes when an event resolves or a story action
runs; a difference there asks the host's save for that copy only, under the host's per-player cooldown (10 s) and the
`kingdom.patch` guard. Artisans count there only by their unlocks; their production fields (start and end day, items, turns without a masterpiece) change on the host's daily tick and are left out. Counts:
`kingdom-patch` (copies, refusals, deep copies), `kingdom-full` (copied), METRICS `saves.loaded` and
`storyfix.story.kingdom.*`. Rule `src/Kingdomdeep.cs`, game part `src/Game/GameBridge.Kingdomdeep.cs` (one reflection
lookup, `KingdomState.m_TimelineHistory`, owned by the switch).

**Bot words** (`src/Game/GameBridge.BotKingdomFull.cs`): `kingdom-full [part]` (any copy: one word per part - day,
econ, stats, seats, events, tasks, finished, regions, resources, unrestlog, buffs, history, decks, timeline, artisans,
align, npcs, free - after `kfull <hash>`, for `expect-same <part>`; with a part, its entries), `kingdom-capital`,
`kingdom-buff [name] [days]` (default `TradingWithRazmiran`, no components, 3 days).

**Scenarios:** `kingdom-long` (2 copies or a table: about 220 kingdom days; block A in the screen - events Bandits and
TaxEvasion, project Feast, upgrade Capital_Upgrade_Money, the claim, buildings, the game's own roll; blocks B to D out
of the screen - a buff that runs out, low stats and unrest over a month end, an advisor quits, seven AI-played days,
120 more days; whole kingdom compared part by part after each block; block B must load no save; per-copy copies and loads printed) and `kingdom-table` (`# players: 4`: the host
works the screen, each joined copy pokes and is refused, loads at most once after, then the whole kingdom compared).
Names are the game's blueprint names from the bp dump. The wiki tables of PR 707 give wiki names, not blueprint names;
an exclusive project pair can be added once mapped.

Real build against the 2.1.7b libraries in the cloud (`tools/build-mcs.sh`): `coretypes: ok`. Tests: `KingdomdeepTest`;
whole suite 6878 ok, 0 failed (after the in-place copy) (`tools/test-quiet.sh`, after moving the switch entry above `rng`, which StealthTest
wants last). **Never run in the game.**
