# Decisions fuzz: the 4 failing seeds of 300000-302999 (2026-12-08)

Seeds 300892, 301407, 301855, 302278 of `COOP_FUZZ_DECIDE=1 COOP_FUZZ_RUNS=1 COOP_FUZZ_SEED=<n> COOP_TEST_PORT_OFFSET=8000
tools/test-quiet.sh Decisions`. Verdict: [run] a flaw in the fuzz oracle (tests/DecisionsTest.cs, `FuzzRun`), not a bug in
src/Decisions.cs.

## Reproduction (minimal, from a traced copy of the tree)
1. Drift on a subject: the joined copy runs one extra event (`JoinedOnly`), e.g. seed 301407 position 0.3 of subject 0.
   The joined copy's occurrence count for that subject is now one above the host's for good (until it loads).
2. The host loads its last save (`x < 0.0025` branch: `w++; hc = lastSave; ... driftAt.Clear()`), here at t=14.0.
   The joined copy has not loaded yet: its load comes `0.5-3.5 s` later plus `1-8 s` of loading, and it goes on
   running world 0 (`wj == 0`), correctly pairing by the store's occurrence counts.
3. The joined copy reaches 0.17 (t=16.55), uses the host's result of 0.23 (same occurrence number as seen from its
   shifted count) and the oracle reports `paired`/`noshift`, because `driftAt` (the oracle's record of the drift) was
   wiped in step 2, so `drifted` is false.
All four seeds have exactly this shape: an `EV host-load` precedes the failure, the failing key is still in world 0
(`wj` unchanged), and the failing subject had drifted. (302278: the drift is from a joined load at to=119; it is the
same wipe.) The same behaviour is expected of the store: occurrence pairing goes on across epochs until the copy loads
(`Announce` with `willLoad` only sets `PendingEpoch`; `Usable` holds back only results of the new epoch).

## Root cause
`driftAt` is "subject -> positions of drift on the current world line", one list for both copies. The host's load
starts a new world line for the host only; `driftAt.Clear()` there throws away the joined copy's still-valid
old-line drift. Positions also collide: world 1 positions restart at `lastSave`, so a plain list cannot tell worlds
apart.

## Proposed fix (tests/DecisionsTest.cs only; verified on a copy, all 4 seeds pass)
- Remove `driftAt.Clear();` from the host-load branch (`w++; hc = lastSave; loadTo = hc; driftAt.Clear();`).
- Key positions by world: host side `l.Add(hc)` -> `l.Add(w * 100000 + hc)`; joined side `l.Add(jc)` ->
  `l.Add(wj * 100000 + jc)`; the check
  `if (dp >= startJ && dp < jc) drifted = true;` -> `if (dp >= wj * 100000 + startJ && dp < wj * 100000 + jc) drifted = true;`.
(The joined load already moves `startJ` to `loadTo` and `wj` to `w`, which retires old drift.) Run the 3000-seed
campaign again; I only re-ran the four seeds, one process at a time.

## Safety for the domains
No change to src/Decisions.cs, so the 'script', 'attack', 'sr', 'dispel', 'dcue' and 'areasr' domains are untouched.
The fuzz uses only the `script` and `pit` domains; the fix only widens what the oracle accepts (drift recorded on
the right world line) and keeps `nolate`, `ledger`, `bounded`, `waitcap` and the mutant self-checks as they are
(not re-run in full). [guess] if the owner wants the store itself stricter (a host load while the joined copy is
mid-world), it would be a design change, not a fix of this failure.
