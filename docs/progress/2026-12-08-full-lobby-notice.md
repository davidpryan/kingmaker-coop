## 2026-12-08 — A joiner turned away from a full session: the host's window says so (weak-spot sweep, UX item 7)

Weak-spot sweep (thread "Find remaining co-op weak spots"): a fifth player refused because the session was full saw
a text, but the host saw only a rate-limited log line, unlike the version, build and DLC refusals, which reach the
host's window. Now the host's notices say "<name> tried to join, but the session is full (4 players in all)", and the
joiner's text ends with what to do ("press Join again once someone has left"). Tests: `NplayerTest` "full" (two new
checks). Whole suite on main of 2026-12-08 19:30: 8289 ok, 1 failed, the failure being main's own (topicdrift: `loot.closed` undeclared, fixed by PR 813). Never run in the game.
