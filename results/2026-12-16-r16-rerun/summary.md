# Full suite
22f9f782 day-triggered-talk: redesigned around a throne-room visit (r16) (#1113)
8 of 8 scenarios run so far; 0 left out; pairs 1,2, at most 4 copies
FAIL 5, PASS 3

## HUNG-OR-CRASHED

## FAIL
- dlc-event-guest [q10b0a9281001] 92/1/0 FAIL step 293 [dlc-event-guest:95]: C kingdom-loads at-most 1 -> fail: more than 1 save load(s) since the mark; 5 since the mark; saves loaded 17, kingdom holds 0, the host in the kingdom screens no
- key-chest [q10b0a9281001] 32/3/0 FAIL step 101 [key-chest:32]: retry 30 H keychest state unlocked -> fail: wanted unlocked; tag mo:e7535a3a-b7c9-43b5-87ee-6d4cdc99c946#0#LootComponent locked key ChestKey x1 (try 15)
- loot-trigger-p2 [q10b0a9281001] 48/3/0 FAIL step 168 [loot-trigger-p2:44]: C loottrig-close -> fail: no loot window is open here
- zone-edge [q10b0a9281001] 18/2/0 FAIL step 433 [zone-edge:16]: retry 30 H zone-inside 2 no -> fail: Linzi is in fd2ff601-1704-4730-a5b5-c6f4dba96a8d here (stands inside it) (try 15)
- zone-fight [q10b0a9281001] 33/4/0 FAIL step 472 [zone-fight:21]: C zone-walk {mine} -> fail: Linzi already stands inside fd2ff601-1704-4730-a5b5-c6f4dba96a8d before the walk, so the walk proves nothing (zone-pick passes over zones the party stands in; pick again)

## NOT-RUN

## NO-STEPS

## SKIPPED

## HOLLOW (passed with skipped steps: not proof, fix the set-up)

## Skip reasons (first per scenario)

## Left out
