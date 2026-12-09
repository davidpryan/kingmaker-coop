## 2026-12-09 — The fight scenario makes its own enemy

The nightly on main 1b44ccd (with "hpgap" and "rejoinunits") ran `fight` on the starting save, which has no enemy:
4 FAILs "no living enemy within 120 m" (the set-up, as the scenario's header said; every state check passed).
`tests/scenarios/fight.txt` now spawns the game's test enemy near the client's character (200 hp, as drop-hold-fight
does with 2000) and waits for it on both copies, so it runs on any save in the normal mode. Ran: the whole suite
(9136 ok, 0 failed). Not run in the game.
