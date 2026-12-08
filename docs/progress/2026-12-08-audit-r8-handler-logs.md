## 2026-12-08 — Audit R8: failing message handlers are logged per topic, with a limit

`NoteHandlerFailure` kept its "log at most every 10 s, whole stack the first time" memory per message type, so every
failing game topic shared one entry: a second failing topic was never named and never got its stack. The memory is now
keyed by type and, for a game message, its topic, and the line names it ("could not carry out Game 'x' from ...").
The three places where a game message's own handler throws (`OnGameMessage` on the host, on a joined copy, and for a
held message replayed later) logged the whole stack on every message; they now go through the same limiter: the whole
stack the first time per topic, then one short line at most every 10 s that says how many were left out. Behaviour
(acks, refusals, the disconnect after 50 failures a minute) is unchanged; the kick policy part of R8 is left for after
four players are stable, as the audit says. Tests: three new checks in `HandlerFailureTest`. Nothing here has run in
the game.
