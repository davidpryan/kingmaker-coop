## 2026-12-08 — Design for up to four players (docs/design/N-PLAYER.md)

Design study only, no code changed, nothing run in the game. The owner's goal is stable co-op for up to four players
(host + three joined copies). Four read-only code sweeps (Session.cs; the other game-free rules; `src/Game/` and
`Main.cs`; transport, bot and harness) plus hand checks of the findings that decide a design point. Result: the
session, transport and snapshot code are already per player (star through the host, per-connection lanes, per-player
ack baselines, save recipient sets); no crash-class single-peer assumption was found; about 20 per-player timers,
flags and notices degrade with three or four players (listed as follow-ups F1-F12), and the test bot is the largest
two-copy assumption (`H`/`C`, step-only reply matching; follow-ups B1-B6). The design adds stable seats per player,
a speaker rule for conversations, a stand-in for away players, watcher-side waiting for host dice (and an optional
"owner rolls its own attack dice" experiment), shared save transfers, and a table of 2-4 test copies with bot
letters `C1`..`C3` (`C` = `C1`, so existing scenarios keep their meaning). Owner decided D1 on 2026-12-08 (the player who starts a conversation picks, others suggest); D2-D5 take the recommended defaults. Phases: P0 per-player state and seats,
P1 bot and table, M1 three players, P2 people rules, P3 dice, M2 four players.
