## 2026-12-08 — chapters 3 and 4: a check for every fixture, a sync sweep for tables of 2 to 4, and Shrewish Gulch found

Every chapter 3 and 4 fixture now has a `check-<tag>` scenario. New: `check-ch3-synth`, `check-ch4-synth`,
`check-ch3-soul-jars`, `check-ch3-tomb-exit`, `check-ch3-renown`, `check-ch3-raven`, `check-ch4-rage`,
`check-ch4-rage-end`, and the missing builder `build-ch3-raven` (the recipe that stood only in raven-refuse-name's header).
Each check's values are the recipe's own fixture-set and goto-area lines (area names checked in areas.jsonl and the
blueprint list: VordakaiTombLevel1/2, BrevoyBorderlands as part of BrevoyBorderlandsOutdoor). The new checks use `C*`, so
every joined copy of a table of 3 or 4 checks the fixture too (the older checks still use `C`, C1 only).

`ch3-sweep` (fixture ch3-varnhold) and `ch4-sweep` (fixture ch4-armag-tomb): one per chapter, because a scenario loads
one fixture. A short play loop with C1 to C3 each walking a character of its own (C2/C3 lines skip on a smaller table),
a host save, an area change to another area of the chapter (Vordakai's Tomb; the Hour of Rage field), a kingdom day in
the screen and a rest; after each step `expect-instep` and `expect-same` on chapter, game day, quest counts, party,
area, flags, kingdom stats and rations on every joined copy.

Walkthrough-middle Addendum 15 ("Shrewish Gulch", thought to be a mix-up) is real: the world-map location
`Location_GMBE_ExplorersGrave` is displayed as "Shrewish Gulch" (region Glenebon) and opens the book event
`ExplorersGraveDeathwormNest`. Three of its pages are the Fail side of Athletics / Lore (Nature), Mobility and Stealth
checks at DC 30, 34 or 38; their cues kill the DialogActingUnit ("kill if not Jaethal"; Jaethal takes 100d6+500). The
same shape is in `GMBE_BarbariansSearch` ("Pike Stretch", Glenebon). Searched: blueprint-names.tsv, dialog, random and
encounters dumps (Kill, DealDamage, DamageParty actions whose target is a party unit; parents walked to the dialog and
location). Co-op note, not fixed here: this Kill is a dialog GameAction every copy runs itself on showing the cue;
"killhost" hooks only ContextActionKillTarget. It is safe only while all copies agree on the cue (dlgdecide) and the
acting unit (dlgactor). New scenario `shrewish-gulch` checks exactly that (cue, acting, every companion's fate, party).

Nothing here has run in the game. Tests: `COOP_TEST_PORT_OFFSET=9000 tools/test-quiet.sh Bot Fixturecheck Fixtureedit`,
228 ok, 0 failed (partial run, not the whole suite).
