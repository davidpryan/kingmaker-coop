## 2026-12-08 — lingering area aimed at a running enemy: pair it anyway and move it onto the host's point; attackwait delay counter

**What the PC showed.** In the mod-lag soak (soak-fight, PR 709 `c9e1908` + PR 650, two copies) every fight ended with
`expect-same with-buff 1 -> host '6', client '0'` (3 once) for Valerie's Stinking Cloud, and the joined copy's state
check noted `info.areas: host=1 StinkingCloudArea<Valerie_Companion@7274 in6 here=1 ...@7274 in0` (once `here=0`).
So it was a real sync difference, not a counting one: the joined copy's cloud held nobody.

**What is known, what is not.** Real sync difference, not a counting one. The joined copy's log (PC grep, same soak)
has "follows the host from now on", no "exists only on this copy" (no stray was ended), and for the second cloud "the
host has area effect StinkingCloudArea that this copy does not" (that cast never made a cloud on the joined copy). The
host aimed at "the ground under Kobold Sentinel", so the order carries a point and both clouds should stand on the
same spot. So for fights 1 and 3 the cloud was most likely paired and still held nobody, which the code does not
explain yet: the candidates are the spell resistance hold of `areahost` (should end after 1.5 s), an id that does not
match, or a unit the game here never asks (`AreaEffectEntityData.UpdateUnits` asks only units within the shape's bounds,
2.1.7b IL). The log had nothing that tells these apart, so this PR adds that (below) and the scenario prints it.
Separately, `expect-same with-buff` counts buffs whose context's SourceAbility is Stinking Cloud; a buff copied from the
host by the corrections does not carry it, so the joined copy can show 0 even when it has the buffs.

**Change (switch `areafollow`).**
- Diagnosis: a paired area whose units inside differ from the host's (units known here) for 3 s is logged once per area
  (at most 8 a session): host count, known/unknown ids, distance between the areas, the `areasr` decision counters, and
  per missing unit: eligible or not, this copy's spell resistance answer for it (`overcome`/`resisted`/`none`), its
  distance from the area. `area-notes` counts them ("inside differing 3 s N"). Reads only.
- Hardening for the case that did happen on the second look (an area aimed at a unit lands where that unit stands on
  each copy, metres apart when it is running, and then was never paired and ended as a stray):
  `Arealist.Match`: a second pass pairs areas on the ground (neither on a unit) still unpaired with an unpaired host area
  of the same blueprint and caster up to `FallbackMeters` (15 m), nearest first; it never takes a host area the first
  pass paired, so a stray beside a paired area is still a stray.
- `AreaFollow.Plan` gives `Move` for a paired ground area more than `MoveMeters` (0.25 m) from the host's; the game part
  (`GameBridge.AreaMoveTo`) sets the view's transform and `m_Position` to the host's x/z (own height kept). Counted
  ("moved N" in `area-notes`), logged once when more than 1 m. The area's spell resistance subject (whole metres of
  its point, `Areadecide`) then matches the host's, since units only enter after pairing.
- Positions in `area.list` now travel to 0.01 m (were 0.1 m).
- GUESSED: that moving the view's transform moves the shape the game reads (the shape is a component of the view's
  object) and that nothing else caches the old point.

**attackwait counter.** `AttackWait` now counts every swing that asked (`Immediate` + held) and the seconds waited
(released and timed out). The bot's METRICS get `atkwait.swings/.held/.timedout/.wait_s` (per minute) and
`atkwait.mean_ms/.meanheld_ms/.longest_ms` (levels), and `attack-state` shows `delay mean N ms per swing, M ms per held
swing, total T s`.

**with-buff check** (bot word `crowd-count from <ability>`): also counts a buff whose blueprint is one the ability
applies (read from its blueprint: components, actions, and the area effect it spawns), so a buff a joined copy got
from the host's corrections (no source ability in its context) counts too. The line now names the buffs it looks for.

**Scenario** `area-moving-target`: six test enemies spawned 12 m away, the host's character casts Stinking Cloud at one
while they run; `C* area-list expect-host`, `expect-same with-buff 1`, `area-notes` (moved count), `attack-state`.

Tests: `ArealistTest` (Fallback: the PC's case, distance limit, caster, on-unit areas, the first pass kept, stray
beside a paired area, the move plan), `AttackwaitTest` (Delay). Built against the 2.1.7b libraries in the cloud
(`tools/build-mcs.sh`: `coretypes: ok`). Whole suite: 7198 ok, 0 failed (`tools/test-quiet.sh`). Never run in the game.
