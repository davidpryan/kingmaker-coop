## 2026-12-09 — group M/J helper "party": party-ai-p2, party-change, pet-summon-rest (full suite on 9b326b9)

Read: the three scenarios, the order gate (`GameBridge.OnLocalRun`, `Session.OnLocalCommand`), step 6 of the order
routing (`Orderorigin.Route`/`OwnerAwayFor`, `GameBridge.Orderorigin.cs`), the activity keep-alive (`Session`
`LocalActivity`/`PlayerActivity`, `GameBridge.Activity.cs`), the party-screen answer path (`GameBridge.Players.cs`),
the story digest keys and the 2.1.7b IL (StaticCanvas.HandleFullScreenUiChanged, GroupManager.Go, Player.AddCharacterToLists,
AddPet.TryUpdatePet, AiBrainController.TickBrain). No log of the runs was read (none here).

- **party-ai-p2** (full028, "H last-order 0 expect '[ai]: host decides': newest UnitAttack [ai]: cancelled here: belongs
  to <player>"): (d). Not #880/#883: those mark orders that arrived from another copy; this is the host's own brain order,
  tagged `[ai]` (origin GameAi, control not lost), routed AsToday, so step 6 saw the owner as present. The rule reads the
  owner's activity per player (`Activity.Known` from each player's keep-alive; tests cover a third player), so nothing in it
  is tied to player 2. Two causes remain and the run's answer cannot tell them apart: the host never got the joined copy's
  "inventory" activity, or it got it and the brain gave the member no new order while the window was open (the newest
  order is then the cancelled one from before the window; `AiBrainController.TickBrain` waits for `NextCommandTime`).
  Diagnostic added: `last-order` now ends with "[owner <name>: away (in the inventory) | present as this copy knows]"
  (`Orderorigin.AwayWord`, test in `OrderoriginTest`); with the order ages already in the answer it decides it. Also read
  the host log for "<player> is in the inventory" after "C fullscreen inventory".
- **party-change** (full029, "C log-seen 'the host's party is back here': none"): (b)+(d). The line is logged only by the
  "partyundo" path (`ApplyPartyAnswer`) when the host refused the pick and this copy's party differs from the host's.
  Found: `C party-screen toggle {newcomer}` passed the host's party index to the joined copy, whose list may be in another
  order; a toggle that hits another member (or the main character, which the screen keeps) leaves the confirm without the
  change, the answer then finds "this copy already has the host's party" and logs nothing. Both toggles now use
  `{newcomer.name}` (the bot's toggle finds a member by name in the party and in the reserve). Whether that was the cause is
  [guess]: the full029 answer of that toggle names the character it switched. Diagnostic: the partyundo answer is counted in
  the party-ask tally (answer-refused with "(here: <what this copy did>)", answer-taken), and the scenario asks
  `party-ask-report` on both copies before the log line, so the next failure names the side that stopped.
- **pet-summon-rest** (full030, "C log-unseen 'story state differs': story.levels,story.party differ"): (b) [guess]. The
  final log check looked from the scenario's start, which includes the recruit of Ekundayo: a party change on the host
  makes its state check urgent at once (`RefreshParty`), before the hand-over save, so the joined copy logs "story state
  differs (story.levels,story.party); asking the host ... in place". Every pet and list comparison before the end agreed.
  New bot word `log-mark` (src/Botsteam.cs: log-seen and log-unseen look from here); the scenario marks both copies after
  the set-up. If the line still comes, it came after the summon or the rest and is a real difference.

Tests: `COOP_TEST_PORT_OFFSET=3000 tools/test-quiet.sh Orderorigin Bot Activity Partyask`: 464 ok, 0 failed (partial run,
not the whole suite). `tools/build-mcs.sh` against the 2.1.7b libraries: compiled, `coretypes: ok`. Not run in the game.
