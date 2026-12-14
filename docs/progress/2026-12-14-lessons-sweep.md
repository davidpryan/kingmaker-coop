## 2026-12-14 — Lessons from the recent sync bugs, applied across the mod (geargone, entity-table bound)

Owner's ask: review the real sync bugs fixed recently (PRs 992-1034), take the general lessons, look for the same shapes
elsewhere and fix proactively; no PC runs (testing on the PC paused). The lessons are now classes 9-15 of
`docs/sync-lessons.md`, with four new checklist lines.

Sweep (read-only, three passes): owner-truth state changed by the host's game; tables that only grow; host figures written
once that the joined copy's own game also changes (every `TopicKind.State` topic in src/Topicdrift.cs). Found:

1. **Fixed, sync (geargone):** the open item of `2026-12-14-vendor-buyback-setup.md`: the host's game sold an item worn by a
   character a joined player owns, and that player's copy kept it on; neither the equipment backstop nor a catch-up's "eq"
   part took it off (the owner's list is the truth, and an owner ignores lists for its own characters). `src/Geargone.cs`
   (switch "wearer", no new switch, no new topic: the "equip.wearer" message gets a "gone" value): the host remembers which
   items of each owner's list it had a copy of; when one has no copy left on the host, it empties those slots, relays the
   corrected list to every player and tells the owner, again every 10 s until the owner's list drops it or the host has a copy
   again. An item the host never had (an owner's pick-up on its way) is left alone. Second way: after a catch-up the owner takes
   off its own worn items of which the host's inventory has none (`GameBridge.Recover.cs`). Any number of players.
   Test `tests/GeargoneTest.cs`: rules, host plus three joined players on the hub (sale, a lost message told again, the
   pick-up race, switch off). Without the host check 6 checks fail (P3 and P4 kept the shield on Amiri, as in the nightly).
   Mutation twin `geargone_never`.
2. **Fixed, bound (entity table):** `EntityTable._epoch` kept an entry for every unit ever touched, so every summon of a long
   session after its parent link was evicted. Epochs of units no longer tracked are kept for the newest 512
   (`EntityTable.MaxForgotten`); the Clear methods now clear before raising epochs. `EntitiesTest.EpochBound`. Not the table
   the soak saw climb (ModTables counts only the session's own fields); that one is named by PR 1034's soak line.
3. **Not changed, listed for later:** topics written once per host message whose value the joined copy's own game could
   change (class 12): `stash.contents`, `lootwin.bag`, `local.ident`, `spellprep.result`. Each is also covered by the item
   or slot comparison; none has been seen drifting. Checked safe: alignment, weather, stats.abil, itemstate, doors (re-applied
   while different); toggles (host changes go out through Togglesync).

What ran: whole suite `tools/test-quiet.sh --par 4`: 10295 ok, 0 failed (twice). Real build `tools/build-mcs.sh` on the project's 2.1.7b dlls: `coretypes: ok`. Replay corpus: 8 recordings,
0 changed. `tools/preflight/run.sh --static`: 0 findings. Not run in the game.
Rerun on the PC when testing resumes: vendor, vendor-buyback, vendor-price (the shield drift should be gone; look for
"no longer has ... taken off there too" on the host and "took off an item the host's game no longer has" on the owner's copy).
