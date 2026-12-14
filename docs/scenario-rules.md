# Scenario-authoring rules (standing; owner, 2026-12-14: "prevent test setup failures")

In the PC run of 2026-12-13/14 most of the 31 failures were set-up faults, not mod bugs (PRs 989-1004, 994 aside). Each
cost a PC round. The rules below come from them; where a check can enforce a rule, it is named. A scenario or bot change
that breaks one is wrong even if it passes the fake game. Add a rule here (and its check) when a run shows a new kind.

## The causes, grouped (PR -> guard)

| Cause | Seen in | Guard |
|---|---|---|
| The fixture lacks story state the step needs | 989 ch1-end (no 07_ReportToKesten), earlier fight/vendor/traps (nothing in range) | datacheck `dialog-closed`/`answer-plays`; `fixture-verify`; manifest `more`; lint `scene-object-unguarded` |
| A host-only edit compared before it reached the joined copies | 995 `fixture-set` then `expect-same quests` | lint `fixture-set-unsynced` |
| A spawned enemy killed by the party before the step that needs it | 993 roundsave, savebuff | lint `immortal-late` |
| A kill or death assumed without waiting for the game's life tick | 1001 key-companion-death | lint `revive-unchecked` |
| A cleanup line that fails when the scenario passed (`always H revive` after the scenario's own revive) | rerun 2026-12-14 key-companion-death | lint `always-revive-after-revive` |
| Mid-state looks taken while the fight runs | 991, 1002 | lint `mid-state-running` |
| A limit that spans more than one cycle (kingdom visits, marks) | 990 | lint `kingdom-visit-loads` |
| A random event asserted as certain | 1003 confusion | `if-host` / skip words; triage `uncertain-event-asserted` |
| State left behind by the previous scenario (area, switches, options, UI, gold) | 997 switches left off, 999 area, 1000 vendor drift | lint `option-not-restored` (now also feature, protect, kingdom-enter, sell-put, ...), runner reload, settings guard |
| The bot's own edit looks like a legal mod action and gets corrected | 1004 drift-gold | rule 7 below |
| A hung chunk loses its output | 996 | pcqueue keeps every non-PASS chunk |

## Rules

1. **Assume nothing about the previous scenario.** Name the fixture (`# fixture:`) or `H need <...>` what you use. Whatever you
   change (option, switch, area, window, protect, ability, trade table, gold), put it back with an `always` line: it runs after a FAIL or SKIP too.
2. **A step that needs something in the world makes it or checks it first.** Enemy: `spawn ...` (and `area-immortal spawned` on the very next line if a later step needs it alive). Merchant, trap, talker, container: `H need <kind> <m>` or a `# needs:` header, so a fixture without it SKIPs and is not a failure. (lint `scene-object-unguarded`)
3. **Never assert a random or unseen outcome as certain.** Confusion, rolls, wandering units, who dies first: make the step conditional (`if-host`, `if-any`) or SKIP; compare only what the host shows (`expect-host...`).
4. **A kill, down, revive or travel is confirmed before the next step** (`retry N H life <m> expect Dead`, unpause first; `retry ... expect-with-host` after a trip), never by a fixed `wait` alone.
5. **Compare moving state only while paused**, or by a field both copies read at the same moment (mid-state needs `H pause` first).
6. **A host-only edit (`fixture-set`, a build word) reaches the joined copies through a state check**: `expect-instep` before any `expect-same` on that state.
7. **Test edits must not look like a legal action.** A bot word that changes a joined copy only (`drift-*`, `hurt`) must go the way the mod's own sync would not mistake for a pick-up, a loot or a rule (check what the live tick does with it first).
8. **Counters and marks cover one cycle.** `...-loads at-most N`, `ids-mark`, `kingdom-loads mark`: mark again between cycles.
9. **A scenario must not depend on a result the same night's earlier scenario produced** unless its header says so and the runner orders them (chunk plan). The runner reloads the fixture after a scenario that travelled.
10. **Set-up errors are their own result.** Triage prints `SETUP-ERROR` apart from sync failures; a new set-up fault gets a triage label (class `setup`), a lint rule or a datacheck rule in the same PR, named in its progress file (CONTEXT.md, "Every mistake becomes a check").

## Before a PC run
`tools/cloud-check.sh` (its step 7 runs static preflight and every guard's selftest), `python3 -I tools/scenariolint/lint.py`,
`python3 -I tools/datacheck/check.py /mnt/project-files <scenario>`, `python3 tools/fixtures/audit.py`.
