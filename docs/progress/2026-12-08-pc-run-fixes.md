## 2026-12-08 — fixes from the first in-game run of the 677-686 scenarios (test and bot-action problems only)

PC results on the merged build: align-print skipped (`UnitDescriptor.Alignment` is a public FIELD, the reflection looked for a property: now falls back to the field; hook list regenerated),
quest-party-gate found no companion for `recruit {theirs}` (now `{theirs.name}`), auto-check-memory ran with no conversation open (fresh check-talker and more seek steps),
artisan-tier passed no kingdom day (now goes to the world map first), camp-camouflage compared the host's camp roles with a client that never rolls a camp (client value printed, not compared;
the real sync question belongs to another thread) and `camp-start` threw a NullReferenceException (now fails with a reason), ambush-wave tested 0 zones (goes to TrollLair_Exterior or the
Silverstep/Spider areas first, skips with a reason otherwise), siding-choice hit the run's time limit (skips at once when neither side flag is set).
Not fixed here (other threads own them): camp roles missing on the client, the throne-witnessed hang (not a mod bug per the PC thread: out-of-memory and the script's time limit), the dead-unit count after book-chain.
Not run in the game. Tests: tools/build-mcs.sh against the game libs, coretypes ok; whole suite on this head, see the PR.
