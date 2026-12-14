## 2026-12-14 — 4-shard suite: ZonesyncTest met KingdomTest on one port; shards now 3000 apart

`tools/test-quiet.sh --par 4` (cloud-check's first step) gave each shard COOP_TEST_PORT_OFFSET base + 1000 * i, but the
suites' fixed TCP ports span 11811..13998. ZonesyncTest's Flow hosts on 13411; KingdomTest uses 12410-12419, so with
KingdomTest one shard above ZonesyncTest both used 13411+1000s at once: ZonesyncTest's host could not listen, its joined
copy joined KingdomTest's host, and Flow failed exactly the three checks reported ("runs the host's three events in order
()", "inside set arrives as a record", "sees the one unit it lacks"). Reproduced alone by holding 13411 open while running
ZonesyncTest: the same three FAILs. Whether it hit depended on the shard assignment and timing, so it came and went.
Other pairs 1000 apart had the same exposure (12412/13412 SavebasesTest, 12997/13997, 12998/13998, 11812/12812...).

Fixed: SHARD_PORT_STEP=3000 in test-quiet.sh (wider than the span; offsets stay below Transport's 20000 limit), and the
documented offsets for parallel copies are multiples of 3000 (AGENTS.md, CONTEXT.md, tools/test.sh, merge-pr.sh's random
one). New PortsTest: reads tests/*.cs for the suites' port numbers and fails when their span reaches the shard step.
Ran: tools/test-quiet.sh --par 4 (whole suite): 10227 ok, 0 failed; ZonesyncTest alone with 13411 held open: the three FAILs (before and after: the test itself is unchanged).
