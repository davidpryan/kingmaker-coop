## 2026-12-14 — the two hung nightly scenarios: a rejoin during a kingdom visit never counted as back

Nightly 2026-12-13 (q70d844631016 ch2-audience-stuck, q70d844631040 n-drop-kingdom) and the rerun after it
(q763451541002, q763451541010) were HUNG-OR-CRASHED each time. Read from the PC's copy logs (kc-test-b
coop-20261213-175214-29512.log and coop-20261213-195817-2520.log): the joined copy left and rejoined (`C rejoin 5`) or
dropped (`C1 soak-drop`) while the host was in the kingdom screens. The session was back within a second
("Joined as player 1", phase InStep -> OtherArea "the host is in KingdomArea"; the host had "joined, already in the area the
host left for the kingdom screens"), but the bot's rejoin wait asked for `!AreaMismatch`, i.e. the host's area, which is
KingdomArea for the whole visit. After 300 s: "BOT could not rejoin in 300 s", "stopped early: 0 passed, 0 failed"; the host's
bot was still waiting for the step's answer, and the runner's watchdog called it a hang. Not a sync failure: the bot's own wait.

Fixed: `Session.WithHost` (client: welcomed, in the game, and in the host's area or the host in the kingdom screens) is what
the bot's join and rejoin waits use (TestBot twice, Botsteam once). New check in HostfreezeTest ("kingdom rejoin"): `C rejoin 5`
while the host is in the kingdom on two bots over TCP; before the fix it failed with the nightly's own line ("could not rejoin
in 300 s", "no answer from the client in time"), now the step passes and the run finishes.
Fake-game only; not run in the game. Rerun on the PC: ch2-audience-stuck, n-drop-kingdom (neither has got past its rejoin
step in any run so far, so later steps may still fail).
Ran: tools/test-quiet.sh --par 4 (whole suite): 10146 ok, 0 failed.
