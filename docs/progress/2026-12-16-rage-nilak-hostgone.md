## 2026-12-16 — hour-of-rage-late: a unit the host's script made and destroyed at once stayed on the joined copy (hostgone)

PC job 2026-12-16-rerun-round11 (main 3ed859bc), hour-of-rage-late step 175 `expect-instep 90`: "RESYNCED: 1 automatic resend
(last: units for units.oneSided)". This is the first run in which the gate trigger really fired (PR 1079: the cutscene
EvilLebedaComes ran on the host).

The earlier idea (the bot's host-only unhide of the hidden gate defender left a host-only unit) does not fit the log. The
one-sided unit was **here-only on the joined copy: "units.oneSided: host=0 here=1 (here only: Nilak)",
info.units.oneSidedIds `here:b8209bec-...`**. The gate pool was 0 on the host after the kill. A units resend did not mend it
("DESYNC not mended by resending units"), and the host's save did.

Where Nilak comes from (areas dump, BrevoyBorderlandsOutdoor components[7], SummonPoolTrigger BarbarianGateDefenders Count 0
Descending): after the cutscene/objective branch the same action list runs `Spawn GwartAtCamp`, then, if not
AmiriWasCaptured, `Spawn Nilak` and `Destroy CapturedNilak`, ..., then, if not AmiriLeftForHerQuest, `Destroy CapturedNilak` and
`Destroy Nilak`. [IL] Destroy.RunAction on a non-player unit calls GameHelper.DestroyUnit. So on the host Nilak is made and
destroyed in one frame. The game's own script does this in normal play, so the label is **SYNC-BUG** (class 5: a removal
with no live path).

Inferred route (the bring-back holds no scriptunits lines): the host's Spawn postfix (GameBridge.Scriptunits.cs) named Nilak
in `script.units` before the Destroy ran. No host snapshot ever listed it. After GraceSeconds the joined copy made it under the
host's id (ScriptMatch Make). Hostgone and Onesided.GoneOnHost take out only units once matched to a host snapshot, so
nothing removed it.

Fix: a unit made here from the host's script.units list counts as one the host had (`Hostgone.HostSaid`, called from the Make
step through `GameBridge.HostgoneHostSaid`). When the host's snapshots leave it out for 4 snapshots and 1.5 s, it is taken out
(and put back if the host lists it later), about 5 s after the spawn, before the onesided settle time (10 s).
Switch "onesided" (existing). Members used: none new (UnitEntityData.UniqueId, IsInGame already used here).

Tests: HostgoneTest + MadeForHost (2 checks); twin `hostgone_hostsaid_ignored` caught. Real build + `coretypes: ok`.
Whole suite: `test-quiet: 10585 ok, 0 failed, exit 0, 273 s`. Not run in the game.

Not covered, if the bring-back shows it: the joined copy's OWN script made Nilak and its own Destroy did not remove it (no
"made the host's Nilak" line). Then the fix is elsewhere.

Check added: none of the scenario kind (a sync bug, not a set-up fault).

PC rerun: hour-of-rage-late (fixture ch4-rage). Bring back (host and joined): `Nilak|made the host's|own script made|paired with the one|a script \(|took .* out of the game|units.oneSided|DESYNC`.
