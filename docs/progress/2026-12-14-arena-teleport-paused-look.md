## 2026-12-14 — arena-teleport: compare the area's units while paused (fp)

Nightly 2026-12-13 (main 11944100), chunk q70d844631004: `arena-teleport` failed at `expect-same fp` (host '2011514340',
client '679582052'), with `expect-instep 40` passing just before it. `mid-state`'s fp hashes only the area's own units
(the party is left out) with their positions to 0.5 m and their buff counts. Those units were compared while the game
ran, and the jump moves only the party. Not decided whether this is drift or timing: the lines without "all" do not
name the unit, and no copy logs came back. Changed: the look is paused (`H pause`, wait 2), prints every unit (`mid-state
all`), compares fpi (id, hit points, side) and then fp. proximity-buff gets the same pause.
Check added: BotTest #323 flags any `expect-same fp` with no `H pause` before it (it failed on these two before the
change). Earlier, the rule caught only scenarios that spawn fighting units.
If fp still differs while paused, bring back both `mid-state all` lines: the differing unit then shows a real position
drift after the party's jump.
Ran: Bot suite, scenariolint, preflight --static and the full preflight with gamelibs (0 findings), suite (see the PR).
