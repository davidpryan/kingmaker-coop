# 2026-12-08 dispel waits for the host's result (srwait)

PC run of the rolls set: dispel-roll 37/0 but "dispel own 1, blocked 1" on the joined copy: its dispel ran before the
host's result (lesson 3 of docs/sync-lessons.md). `src/Game/GameBridge.Srwait.cs`: the DoApplyEffect hold of switch
"srwait" now also holds a spell whose AbilityEffectRunAction has a ContextActionDispelMagic (with "dispelhost" on),
keyed `dispel:<caster>><target>>`; it is released when the dispel domain has a ready subject beginning with that key
(the buff the rule picks is not known beforehand), or after the usual limit. [guess] the dispel action sits in
AbilityEffectRunAction.Actions (possibly in a conditional). Builds against the game dlls, coretypes ok; not run in
the game: expect "dispel own 0" and srwait held > 0 on the joined copy in dispel-roll.
re-trader-pick: main's scenario already names `SE_TraderForest custom` (706); the failure came from a build before 706.
