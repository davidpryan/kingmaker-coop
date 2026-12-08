## 2026-12-08 — dlgspeaker: the take-over goes to the first present player (D7)

- Finding D7 (`docs/risks/n-player-edge-cases.md`, Sweep D): when the conversation's speaker dropped or was away,
  `DialogSpeaker.TakeOver` always gave the role to the host, even when the host was in the Esc menu or the kingdom
  screens; a book event (host is speaker) with the host away waited for the host.
- Now `DialogSpeaker.Tick` takes optional `present` and `players`; `DialogSpeaker.StandIn` picks the host if present,
  else the present joined player with the lowest id, else the host. The host as speaker is also taken over from
  after `AwaySeconds` away. With nobody else present the speaker is kept and nothing is counted. Without the new
  arguments the old rule (always the host) holds.
- Game part: `DlgspeakerCanAnswer` = `DlgspeakerPresent` plus, for the host, `!Standin.Away(Session.LocalActivity)`
  (reported only when the switch `HostWindows` is on). `DlgspeakerPresent` itself is unchanged (Begin and HandTo
  keep their behaviour).
- Tests: `DlgspeakerTest.StandIn` (fails to build before the change); twin `dlgspeaker_standin_host` caught.
- Not run in the game. Whether a joined player's answer runs on the host while the host's Esc menu is open is a guess.
  Suggested run: scenario with a book event, host opens the Esc menu for 12 s; expect `Conversation: <P2> picks the
  answers (took over: the speaker was away)` in the host log.
