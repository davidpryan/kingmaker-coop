## 2026-12-16 — Set-up fixes for nine hollow scenarios (hollow68), with their checks

PC run 2026-12-16 (job hollow68, main d968183c). Each a test set-up fault, not the mod:

| Scenario | First skip | Fix | Check added |
|---|---|---|---|
| combat-check | `ability-use ... at enemy -> no living enemy within 60 m` (party killed the kobold) | spawn `hp 300` | scenariolint `attack-unprotected` now also on `ability-use ... at enemy` (found and fixed area-follow too) |
| ch6-house-bosses | `confusion-state ... follows if-host -> the host has sent no confusion round` (Burble is random) | host gives the confusion buff 886c7407... for 12 s; always buff-drop | rule 3 (random) |
| ch6-house-mirrors | `cutscene-last -> no foreground cutscene` | ThirdMirror: 3 Continues, then Answer_0009 plays 3rdMirror (Answer_0006, index 0, loops): `retry 40 H answer Answer_0009 walk`; `cutscene-last need 3rdMirror` (a FAIL, not a hollow skip) | datacheck `cutscene-unreached` (walks the given answers through the dialog dump; fires on the old lines) |
| rest-resources | `resource-spend 0 heal -> Vyleen has no resource` | pick Linzi/Harrim for resources, Ekundayo (dog) for the pet half; spend any resource | none fits better (party-specific picks) |
| spellcast-variant | `cast-variant ... a -> no variant named like 'a'` | ability-add Resist Energy (21ffef77..., variants ResistAcid..Sonic) on every copy, cast ResistFire; always off | datacheck checks the guid |
| zone-fight, zone-edge | `zone-pick -> no quiet script zone within 60 m` (default save: 3 zones, all start inactive) | `# fixture: varnhold-lot-road` (Gunderson_RoadDunsward: blueprint-less zones 17/28 m from the party; scene tour + fixture save, read in the cloud) | scenariolint `zone-unfixtured` |
| host-turns, host-turns-swap | `the host and P... share one account` | `# accounts: 2`: fullsuite leaves them out with that reason (the PC's copies share one Steam account) | fullsuite selftest case |

Not run in the game. PC rerun: combat-check ch6-house-bosses ch6-house-mirrors rest-resources spellcast-variant zone-fight zone-edge area-follow.
Guesses: the varnhold-lot-road zones are quiet (no blueprint, no Unity events; their IsActive at run time is not in the dump);
Resist Energy as an added ability is castable (no spellbook, no resource); Ekundayo's dog is `Descriptor.Pet`.
