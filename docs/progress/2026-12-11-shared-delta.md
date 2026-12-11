## 2026-12-11 — Snapshots: players on the same base share one delta; periodic keyframes line up (audit item 1)

- `SnapdeltaHost.For` made `Snapdelta.Make`, `Protocol.Encode`, `Protocol.Decode` and `Snapdelta.Merge` once per
  joined player on every snapshot, even when two players held the very same base frame (performance audit 2026-12-08,
  item 1). It now keeps the last delta made, by frame and base object; a link whose base is the same object for the
  same frame reuses its bytes and its kept frame. Nothing is changed after it is made (Merge copies before it changes a
  unit), so the bytes are the same ones the link would have got on its own.
- Periodic keyframes line up: each link still gets one at least every `KeyEverySeconds` on its own clock; when one
  link's is due, every link whose last keyframe is at least half that old takes the same frame's keyframe too. Links
  that drifted apart (late or lost acks, a forced key) share again from the next periodic keyframe, at the cost of at
  most one early keyframe. The five-minute "snapshots" stats line adds "deltas shared by players on one base n".
- The recorder already stores a payload sent to the next player as a repeat (`FlagRepeat`), so shared deltas also
  shrink the host's recording with several players.
- Measured (fake game, `ChurnTest`, 160 units, a fifth changing): host allocation per snapshot with three joined
  players 111 KB before (3 x 37) → 38 KB after; one player unchanged at 37 KB. New check: three players cost at most
  1.5 times one.
- Tests: `SnapdeltaTest` "shared delta" checks (three players, two in step, one late and lossy for a while, forced keys,
  an area change): every send is byte-identical to the same host with sharing off (`NoShare`), every frame the three
  rebuild equals the host's, links share again after the late one keeps up (100 of 100), keyframes per player stay
  near the periodic rate. Mutant check: sharing on frame alone (base ignored) fails three of them.
- Whole suite: see the pull request. Replay corpus (`tools/replay/corpus.sh /mnt/project-files/replay-corpus --check`)
  prints exactly what main prints (all 8 recordings already differ from their stored baselines on main, from the
  factdata switch added since; not touched here). Nothing here has run in the game.
