# 2026-12-08: blueprint scan for dice and random picks

Read the PC's blueprint dumps (areas, flags, curse, dlc-named) for random and dice content and compared each family with
the switches and `src/`. Result: `docs/risks/blueprint-scan-random.md` (11 ranked entries, a scenario for each, and a list
of dumps still needed). Top items: `ModifyD20` (Lantern King curse, a gap), `RandomAction` pairing inside area-effect
rounds, rule rolls with no hook of their own (single-target SR, dispel, stabilization). No code changed, nothing ran in
the game, no tests run (docs only). The dumps are a sample (33 `RandomAction`s of about 383), so counts are lower bounds.
Next: ask for the `bp-dump` list in the document; write `lantern-curse-rolls` and `gaze-random-pick` first.
