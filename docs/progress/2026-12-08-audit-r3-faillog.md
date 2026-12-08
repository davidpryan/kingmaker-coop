## 2026-12-08 — Audit R3: one limiter for errors that repeat every frame

New game-free `FailLog` (`src/Faillog.cs`, `tests/FaillogTest.cs`): the first failure of a kind (place, exception
type, throwing method) is logged with its whole stack, later ones at most once every 10 s per kind as a short line
that says how many were left out. Used at the sites the audit named that could log every frame or every order:
`Main.OnUpdate` "Update failed" (whole stack every time before), "Diagnostics failed" (an exception that escaped
`GameBridge.Tick`; it went only to the mod manager's log, now to the mod's own log too, which "Save my logs"
collects), `AllowLocalRun` "Order hook failed" (whole stack per order), the gap watchers in `GameBridge.Tick`
(every frame), and the session's "Bad network event" (a joined copy can get one per message). Behaviour is unchanged;
only what is logged changes. The 66 full-stack hook catches and R2's silent catches are not touched here (R2 is its
own item). Compiled with `tools/build-mcs.sh` against the 2.1.7b libraries, `coretypes: ok`. Nothing here has run in
the game.
