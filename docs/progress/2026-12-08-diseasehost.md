## 2026-12-08 — Disease and poison round saves under roundsavehost

`BuffPoisonStatDamage.OnNewRound` (the repeating save of poisons and, by the research's guess, diseases; it rolls
`RuleSavingThrow`, counts saves and calls `Buff.Remove()`) is now a third `Roundsave.Kind.PoisonStat`: a joined copy whose
buff list the host's corrections carry skips it, like a condition's round save; the host's stat damage and buff list come
through the usual channels. No new switch (`roundsavehost`). Hook `RoundsavePoisonPrefix`. Built, coretypes ok, suite run
(see commit). Not run in the game. Whether diseases use this component is still a guess (`docs/research/spell-rule-rolls.md`).
