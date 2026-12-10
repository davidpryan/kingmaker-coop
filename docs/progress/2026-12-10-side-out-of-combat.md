# 2026-12-10 Sides changed out of combat reach every joined copy (ch5-bard-defection)

PC run (main 791b58b): in ch5-bard-defection the host moved a spawned Kobold Sentinel from Mobs to Neutrals out of
combat ("H mid-side neutral"); the joined copy kept Mobs, so the mid-state compare (fpi) differed. The host sent a
unit's side only in combat. #908 added player-side units and units off their blueprint's side; that covers this
case, but a unit going back to its blueprint's side out of combat was still not sent (the gap #908 named).

Now `src/Sidesend.cs` decides, and once a unit's side has been sent the host keeps sending it (GameBridge `_sideSent`),
so a switch back is seen too. Snapshot deltas carry a side only when it changed, so the steady cost is small. Each
joined copy applies it on its own (2-4 players). Fake-game suite and coretypes only; not seen in the game.

Rerun: ch5-bard-defection, faction-swap. Look for "Kobold Sentinel: side changed to Neutrals to match the host (was
Mobs)" on each joined copy after "mid-side neutral", and equal fpi in the next mid-state compare.
