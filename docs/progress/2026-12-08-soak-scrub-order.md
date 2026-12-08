# 2026-12-08 — SoakTest no longer depends on which suites ran before it

On CI shard 3/7, after new suites shifted the sharding, SoakTest's check "a conversation on the client stops the soak
and says why" failed: an earlier suite in the same process had taught `LogScrub` the player name "a", so the reason
line "a conversation is open" was written with an alias. SoakTest now calls `LogScrub.Reset()` first, as BotTest
does. Reproduced with `COOP_TEST_SHARD=3/7` on the E7 branch (1 failed), passes with the fix (1354 ok, 0 failed).
Game code unchanged.
