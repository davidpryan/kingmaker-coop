# 2026-12-08 — bot tables: each copy joins with a key of its own (sweep B6)

- Every copy on one machine is signed into the same Steam account, so over TCP all joined copies sent the same
  player key. The host remembers characters (and, with seats, player ids) by the key alone (#390): two copies cut
  together and back in the other order swapped characters and ids (docs/risks/n-player-edge-cases.md B6, likely
  the "C2 got no character back" note in docs/test-tables.md, which PR 683's names did not fix).
- `TestBot.TableKey`: with a table of more than two, a TCP join uses `<key>#<CopyTag>`; a table of two, a Steam
  lobby or no key: unchanged.
- Tests: BotTest (two checks). Whole suite `tools/test-quiet.sh`: 6982 ok, 0 failed. Not run in the game; the next PC table run shows it.
