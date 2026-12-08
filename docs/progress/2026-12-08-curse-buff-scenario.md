## 2026-12-08 — curse tiers and area placement rows built from the blueprint dumps

The blueprint dump (curse.jsonl.gz) shows the chapter-7 curse is the Lantern King's: `LanternKingCursePartyEffectBuffStack1..4` (ModifyD20,
less damage, lower BAB, saves and HP, spell-level cap) and `LanternKingCurseEnemiesEffectBuffStack1..4`. New bot part
`src/Game/GameBridge.Botcurse.cs` (`buff-apply`, `buff-drop`, `buff-list`) and scenario `curse-buff`: a tier, a tier change and removal
must list the same buffs on both copies. The percent roll itself stays `attack-agree`'s question. Area placement: new
`tools/game-data-scan/areas.py` makes `docs/risks/area-placement.md` from areas.jsonl.gz (517 areas, 55 split into parts, 65 shared
scenes, 7 without an enter point), and scenario `area-parts` walks into the multi-part areas (the "floors" switch moves lights and
camera on a part change). Unit placement inside a scene is in the scene files, which the dump lacks. Ran: `tools/build-mcs.sh` with
the project's gamelibs, `coretypes: ok`; full suite 6485 ok, 0 failed. Never run in the game.
