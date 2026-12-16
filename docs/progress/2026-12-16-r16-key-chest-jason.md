# 2026-12-16 r16: key-chest closes the conversation opened in TrollLair_Exterior (TEST-FAULT)

PC job 2026-12-16-r15-rerun (main c53d859e), chunk qf14a14191002: after `H goto-area EnterPoint_JasonTrip`, every
`expect-instep` said "no state check arrived [a conversation or cutscene is open on the host ...]", and the joined player's
`keychest open` never unlocked the chest (both copies still "locked key ChestKey x1"). The first failing compare came before
any walk, so the conversation opened on arrival or during the clear-enemies wait.

Scene tour (TrollLair_Exterior): Lonely_Jason, a SpawnerInteractionDialog (TriggerOnParty, Dialogue_LonelyJason 5dcc5d60...)
with a RoamingUnitInitializer in the area; the dwarf statue ShowDialog (Approach, radius 10 m) is 16 m from the enter point.
Which one opened is guessed (Jason); `fixture-dialog-close` names what it closes.

Fix: `retry 60 H fixture-dialog-close after-cutscene` after the arrival, before the joined player's open and before each later
compare. Check: scenariolint `arrival-dialog` now knows `JasonTrip` (selftest cases arrival-jason, arrival-jason-closed; it fires
on the old file). Not run in the game. PC rerun: key-chest. Bring back: `fixture-dialog-close|keychest|Dialogue_` lines of the host.
