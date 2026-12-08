# 2026-12-08: single-joiner sweep, part 2 (travel lines per player, design N-PLAYER F7)

- When the host travelled and could not save on arrival, `TravelBlocked` sent its two lines ("you stay here", then
  the point to follow by) once each, to every player elsewhere at that moment (`_travelSaid`, `_travelFollowSent`). A
  player who was elsewhere only later, such as one who joined or rejoined during the wait, got neither and waited for
  the save with no word. The host now remembers per player who has had each line (`_travelTold`, `_travelPointed`)
  and sends each line only to the players who have not had it yet; the "" that takes the line away still goes to all.
- Test: `NedgeTest` "F7 travel lines per player" (Dee joins after the follow point went out and follows too; Ann and Bo
  are not asked twice). It fails without the change. Fake-game only; not run in the game.
