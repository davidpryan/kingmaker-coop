## 2026-12-08 — "Check before playing" runs by itself after a join (switch precheckauto, weak-spot sweep item 1)

Weak-spot sweep (thread "Find remaining co-op weak spots"): the join compares game release, mod version, build, DLC,
other mods and the both-copies switches, but game language, difficulty options, turn-based and auto-pause settings,
the game's content and disk space were compared only when someone pressed "Check before playing". Playtesters skip
that button, so two copies with different languages (conversation answers and party keys go out of step) or
different custom difficulty played on with nothing said.

- New switch `precheckauto` (default on, host side), rule and scheduler in `src/Precheckauto.cs`: the host starts the
  check by itself once a newly joined player has been in step (or in a story scene) for 15 s, at most once a minute;
  a player who leaves and comes back is checked again. The run carries `auto=1`, so every copy in it knows it was not
  pressed. Each copy puts what it found to fix (not "no answer" lines) into the notices and the warnings that stay:
  "Check before playing (run by itself after a join) found: languages differ (deDE / enGB). Details: ...".
- `PrecheckExchange` (src/Session.cs): `Auto`, `StartAuto()`, the `auto` fact.
- Game part (`GameBridge.Precheck.cs`): the scheduler is ticked on the host; during a test bot run it stays off unless
  the script says `precheck-auto on`, so it never takes the place of a scenario's own `precheck`. Bot words
  `precheck-auto [on|off|expect <n>]`; scenario `precheck-auto`.

Tests: `PrecheckautoTest` (27 checks: rules, a host and two players over PartyHub with one language different, a
pressed check, a rejoin, switch off, a bot run). Real build against the 2.1.7b libraries in the cloud
(`tools/build-mcs.sh`: `coretypes: ok`). Whole suite (`tools/test-quiet.sh`, merged with main at 2f48d10): 8078 ok, 0 failed. Never run in the game.
