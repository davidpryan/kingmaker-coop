# 2026-12-16 r17a: loot-trigger-p2: a refused loot window ran the container's close list at the open (SYNC-BUG) + a fight before the open (TEST-FAULT)

PC job 2026-12-16-r16-rerun (main 22f9f782), chunk q10b0a9281001, step 168: `C loottrig-close -> fail: no loot window is open here`
after `C loottrig-open {mine} close` on BigNarlmarches' Backpack_TaldarMemento_Food2 ("close once [StartCombat]"); then
`expect-min closes-sent 1 C` and `expect-min for-joined 1 H` failed (both 0), while the joined copy's `loottrig-fired` said
"take not-fired close fired".

1. SYNC-BUG. "close fired" on the joined copy with no close sent and none received can only come from the host's flags
   (GameBridge.Local.cs marks loot scripts as run when the host's TriggeredClose is set). The host's flag was set at the open:
   `LootWindowAllowed` (GameBridge.Seen.cs) refuses the window for another player's character and called its close callback at
   once, and the only game caller that passes one is LootComponent.OnInteract, whose callback is OnLootClosed (2.1.7b IL: ldftn
   LootComponent::OnLootClosed in <OnInteract>b__0; StandardChest.TryToOpen and UnitLootUnit pass none). So the host ran the close
   list at the joined player's open, and a third or fourth player's copy sent "loot.closed" for a window nobody closed.
   Fix: with "loottrig" on the refused window's callback is left alone; the owner's close is relayed and run on the host as
   designed (src/Loottrig.cs RefusedWindowRunsClose; off: as before). Test: LoottrigTest, a host and three joined players, the list
   runs once and not at the open; mutation twin `loottrig_refused_close` (the old behaviour) is caught.
2. TEST-FAULT (probable). The party was already fighting 2-4 s before the open (joined copy: "into combat=11", the host's Valerie on
   AI attacks at 10:18:23; `loottrig-go close 3` puts the party 3 m from the backpack). Why the joined copy showed no window 6 s later
   is not in the logs. The scenario now clears hostiles near the backpack (`H clear-enemies 40`, `retry 60 H cleanup fight`, `H unpause`)
   before the open and retries the close for 15 s; `loottrig-close` now says why no window is open (held for the host's list,
   paused, in combat, the member's command and distance; src/Loottrig.cs NoWindowNote). Check: scenariolint `loot-open-fight`
   (flags the old file, nothing else).

Verified: IL above; built with tools/build-mcs.sh, coretypes ok. Guessed: what started the fight before the open; that the
backpack's own StartCombat units are not hostile before it runs (so clear-enemies leaves them). Not run in the game.
PC rerun: loot-trigger-p2. Bring back: `loottrig|loot window|Co-op: loot|LootSay|Order for Vyleen` lines of both copies.
