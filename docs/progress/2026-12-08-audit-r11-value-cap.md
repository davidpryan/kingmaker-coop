## 2026-12-08 — Audit R11: the sender checks the decoder's value cap

The decoder drops a Game or Digest message with more than 5000 values and a Flags message with more than 20000, and
on the host a message that fails to decode ends the connection. The encoder wrote any count. Now the limits are named
constants (`Protocol.MaxGameValues`, `MaxFlagValues`), and `FitsOnWire` refuses a message over them, counts it in
`TooLargeRefused` and logs "Co-op: game message '<topic>' has too many values to send (n, limit m, lane)"; the
connection stays up. It reads only the message head (`Protocol.TooManyValues`, `Protocol.GameTopic`), and only for a
message long enough to hold that many values. The topic of an oversized game message is now read from the head too,
instead of decoding the whole message. Tests: four new checks in `SizecheckTest`. Nothing here has run in the game.
