## 2026-12-14 — resync-gold: drift-gold no longer heals itself as a pick-up

Nightly 2026-12-13 (main 11944100), chunk q70d844631014: `resync-gold` failed at `retry 90 C resync-stats targeted 1`
("automatic resends=0 targeted=0 ... state=idle"). This was its first run. Cause: the scenario's drift was not one.
`drift-gold 37` raised the joined copy's gold, and the client's belongings tick (`Session.SyncBelongingsTick`) takes any
gold that appeared there for a pick-up. It asks the host for it (LootTake), keeps it for the loot grace, then takes it
back to the host's figure (`ApplyInventory`), because the host found no gold to take. The state check never saw gold
differ in three checks in a row, so no targeted resend came. The fake-game test of the resend set the digest's gold
directly and never went through the inventory, so it passed.
Fixed (test bot only): `Session.DriftGoldForTest(seconds)`, which `drift-gold` calls for 120 s. During that time, this
copy's own gold surplus is neither asked of the host nor taken back by the belongings tick, as when the live sync misses a
change. The targeted resend's package carries no `keepgold` for it, so the resend still puts it right.
New ResyncpartsTest `GoldDriftHold`: the held copy keeps its 37 gold and asks nothing; another joined copy's same gain is a
pick-up and is taken back. It fails without the hold (2 FAIL).
Game part: one call in `GameBridge.Recover.cs` (no new game member); built against the 2.1.7b dlls by the preflight.
Ran: Resyncparts suite, preflight with gamelibs on resync-gold (0 findings), suite (see the PR). PC: rerun resync-gold.
