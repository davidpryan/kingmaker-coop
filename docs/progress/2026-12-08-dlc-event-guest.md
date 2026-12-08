## 2026-12-08 — scenario dlc-event-guest (DLC kingdom events, 200-day auto-fail, guest without the DLC)

New scenario `tests/scenarios/dlc-event-guest.txt` built only from existing bot words (dlc-off/on, kingdom-event, kingdom-days,
kingdom-stats); its shape is checked by `CalendarTest`. No new game code. Built with tools/build-mcs.sh against the game's
libraries: see the commit. Never run in the game.
