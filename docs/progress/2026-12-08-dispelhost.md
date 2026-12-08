## 2026-12-08 — dispelhost: dispel magic results are the host's

New switch `dispelhost` (both copies): hooks on `RuleDispelMagic.OnTrigger`, `Buff.Remove` and
`AreaEffectEntityData.ForceEnd`. The host sends the check's result (domain "dispel", subject caster>target>buff or area);
a joined copy lets the removal through only on the host's "success" and removes nothing when no result is there yet (the
host's buff list corrects). Rule in `src/Dispelres.cs`, game part `GameBridge.Dispelres.cs`. Research:
`docs/research/spell-rule-rolls.md`. Built, coretypes ok, whole suite run (see commit). Not run in the game; no scenario yet.
