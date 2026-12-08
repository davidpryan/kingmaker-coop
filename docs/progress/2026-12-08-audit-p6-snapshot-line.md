## 2026-12-08 — Audit P6: the five-minute log says what each player was sent in snapshots

The five-minute frame-cost line gave bytes by message type only, so the average delta size seen in run F could not be
explained from the logs (too many keyframes, or fields that change every snapshot). `SnapdeltaHost` now counts, per
link and window, keyframes and deltas with their bytes, and for the deltas sent how many changed units carried each
field (pos, damage, life, blueprint, side, attack, buffs, velocity, motion, facing). `Session.SnapshotWindowLine()`
names each link by its player and resets the counts; `GameBridge.FramecostFrameEnd` logs it as its own
"Co-op: snapshots sent: player 2 ... KB (keys k = ... KB, deltas d = ... KB, avg b B); ...; delta units n, fields ..."
line after the frame-cost line, when there is anything to say. Report only; nothing sent changes. Test: three checks
in `SnapdeltaTest`. Compiled with `tools/build-mcs.sh` against the 2.1.7b libraries, `coretypes: ok`. Nothing here
has run in the game.
