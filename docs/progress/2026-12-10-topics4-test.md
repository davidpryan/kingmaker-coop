# 2026-12-10 Game-topic tests with four players (Topics4Test)

`tests/Topics4Test.cs` (host + three joined players, fake game) now names the topics no suite touched: save.failed
(per-player, once a minute, trimmed, load vs store, no reason), save.notsent (notice, trimmed to 300, default),
save.got, hostturns.kept, equip.wearer and session.joinask (malformed or out of turn: ignored, nobody drops, no handler
fails), travel.note (line, trimming, clear, same area, bad area), dialog.speaker/suggested/hand (host to all three; a
joined player's reaches the host with that player's id). No code bug found. A client's save.failed text is shown as sent
(the client strips paths before sending; the host does not strip again): noted, not changed.
Not covered: equip.wearer's take-off result, save.got when a save is really in flight, joinask on a copy still joining
(needs the joining flow).
Ran: whole suite via tools/test-quiet.sh (cloud, fake game; not a run in the game).
