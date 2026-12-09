## 2026-12-09 — Full suite, group map-world: three sync fixes, a host refusal, scenario set-up fixes

From the PC full suite on 9b326b9. Read from the code and the 2.1.7b IL; nothing here has
run in the game yet.

- companion-away (real): the host ran a joined player's order for a character its rules hold out of anyone's control
  (PreventDirectControl, "can't be controlled for now"): UnitCommands.Run does not check it. The host now refuses such an
  order with "<name> cannot be controlled for now on the host ..." (LocalRefusals.ControlHoldWhy, switch orderhost;
  confusion keeps its own rule; orders the rules make still run).
- gear-owner (real, lesson 1): a joined copy forgot every owner's equipment list when the host's save arrived, and lists
  are sent on change only, so after any load gear changed on another player's character was never put back. The host
  sends every list again when a player arrives or finishes loading and every 30 s (Backstop in SyncEquipment).
- sell-table (real): items on the vendor window's sell table counted for the inventory but not for items.state; they
  now count as loose items there too.
- loot-trigger-p2 (real, lesson 1): a loot container's "once" flags (TriggeredTake/Close) set by the host's run of its
  own lists never reached the joined copies; they now ride in the object's state (local.objects, info.objects.state).
- Scenario and bot set-up: duel-lock counts refusals from a mark (report only); autopause-name switches autopausehost
  off on the client (on by default, it leaves exactly that auto-pause to the host); who-paused unpauses first, and the
  bot's pause/unpause say when they changed nothing; choice-exit-event leaves the tomb with map-ready instead of
  map-go; guard-detect unpauses before waiting for the guard; the three map-travel scenarios look for the host's journey right after it starts, and map-note reports "journeys heard".
- New BotTest check: refusal counts start at a mark, map-go starts on the world map, a named pause starts unpaused, a
  joined copy's auto-pause needs autopausehost off.
- Left for the logs: n-exit-hold (exit taken or request lost: the host's "held once" / "Exit to ... asked for by" lines),
  partymemory, reports, lootwin, zone-onoff, dlc2-lostlarn-traps, party-ai-p2, party-change, twins-switch, climb-fail-p2 (the `H climb-go` answer decides whether climb-go should skip objects with only the
  built-in fail teleport; that change waits for it), and the map-travel cause (states heard / journeys heard in the new map-note line).

Tests (2026-12-09, after all five groups were applied together): tools/test-quiet.sh with 26 suites (Bot Botpick Fieldtrip Botswitches Soak Calendar Fixtureedit KingdomPatch Diffparts Checkwait Botrest Kingdomdeep Rearm Life Attackroll Attackwait Confuse Decisions Hostlag Rejoinhold Solobackup Localrefuse Gearowner Maptravel Loottrig Topicdrift): 1576 ok, 0 failed; the whole suite not yet run. Real build (tools/build-mcs.sh against the 2.1.7b dlls): compiled, `coretypes: ok`, no hook list change.
Nothing here has run in the game yet.
