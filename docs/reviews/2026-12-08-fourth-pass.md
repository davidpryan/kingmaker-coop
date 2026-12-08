# Fourth review pass: PRs 730–818 (2026-12-08)

An independent bug review of the 64 pull requests merged on 2026-12-08 after the third pass (which covered 688–729),
with up to four players in mind, read in six areas side by side (N-player/session core; conversation speaker and story
boxes; rolls, combat, loot triggers and spawners; Steam transport, protocol and save packing; catch-up, loot sweep and
topic drift; scenarios, fixtures and tools). Everything here comes from reading code on main (eeeeb06 and later);
nothing was run in the game. File and line references are on main at review time.

**Fixed** names the pull request that carries the fix (its tests are named there). **Open** is left for later, with
the reason. No high-severity sync bug was found; the parallel pull requests on the same files (757–776 on the
conversation speaker, 806/813 on topics and backstops) did not undo each other.

## Fixed

| # | PR | Finding | Status |
|---|---|---|---|
| R1 | 800 | rearm: once reloads stopped on a key loading does not cure, every later host story change cleared the count, so each new quest step or day cost three more reloads (three fresh host saves with readyonce), on each joined copy. | Fixed in #834: the keys reloads stopped for are kept until a clean check; after a re-arm, a difference made only of them stops again at once. `RearmTest.StuckKeyCostsOneReloadPerChange` (fails without the fix: 3 loads per change). |
| R2 | 813 | Loot sweep: `lootwin.ask` had no number, so a late bulk-lane list for an older ask could remove a bag the host made between two asks, for the rest of the visit. | Fixed in #834: ask number echoed in every `lootwin.bags` part; older lists are not taken (old hosts as before). `LootsweepTest`. |
| R3 | 806/813 | The "on arrival" full resends (toggles, weapon set, item state, party XP) fired at the Hello, before the newcomer had loaded the host's save; toggles are dropped outside the game, so a third or fourth player waited for the 30 s resend. | Fixed in #834: they compare `Session.ResendPoint` (arrivals plus finished loads of a save the host sent). |
| R4 | 776/767 | A copy told the conversation's speaker again on arrival (B7) never closed that conversation, so it kept a stale speaker: wrong hold line on a later story box, or a box shown to a player who no longer answers. | Fixed in #843: the host sends the end of the conversation (`dialog.speaker`, s=-1, its guid). `DlgspeakerTest`. |
| R5 | 767 | `boxspeaker` was declared on by default (`O()`), though the PR and `box-speaker.txt` say it waits for that scenario to pass. | Fixed in #843: `D()` (off). |
| R6 | 757/776 | The `dlgspeaker` switch text still said an away speaker hands the conversation to the host. | Fixed in #843. |
| R7 | 754 | Exitbusy kept one warned player, so two players clicking an exit in turn blocked each other. | Already fixed on main by #819 when this pass got to it. |
| R8 | 806 | The topic-drift scan did not read `SendBulk`/`SendBulkTo`/`SendGameBulk`, so three topics were undeclared and the rail could not fail for bulk-lane state (`stash.contents`, `loot.all`, `lootwin.bags`). Its Checked-key check matched only the key's prefix. | Fixed in #835: bulk shapes scanned (and `\bSend`, so `ItemstateSend` is not a topic), the three declared, whole keys required. |
| R9 | 801 | Any miss of a packed save, including a kept-save miss that has nothing to do with packing, stopped packing for every player for the rest of the session. | Fixed in #835: only unpacking faults stop it (`Savepack.UnpackFault`). |
| R10 | 801 | A joined copy with `saveworker` off still offered to unpack, so the whole unpack (about 0.2 s per MB) would run in one frame. | Fixed in #835: `PackFact` needs the save worker. `SavepackTest`. |
| R11 | 782, 649 | `expect-same state` after `C ids-expect-same` could never pass (6 sure FAILs in ch6-house-bosses; also lantern-forms, nyrissa-forms, irovetti-forms), and `ids-expect-same` counted from the session's start, so after the first summon it always passed. | Fixed in #836: order swapped; new bot word `ids-mark` before each spawn. |
| R12 | 796 | The 24 build recipes set `kingdom-day N` after founding on a jumped clock. The IL (`KingdomTimelineManager.MaybeUpdateTimeline`: a day runs while `CurrentDay < (int)GameTime.TotalDays - StartDay`) confirms this froze the kingdom's days for N game days, so `kingdom-day`/`kingdom-days` steps on those fixtures could find nothing changed. | Fixed in #836: `fixture-set kingdom-age N` sets StartDay with CurrentDay; the recipes use it. Fixtures need rebuilding on the PC. |
| R13 | 731/799/812 | `tools/gamerun.sh` called `python3` for the night-to-night comparison, the Windows Store stub, so the nightly run was red from night 2. | Fixed in #836 (and `tools/regen.sh`). |
| R14 | 732 | The desync viewer compared every player with the first host report read and skipped keys a player lacked. | Fixed in #836; committed `.pyc` removed, `__pycache__/` ignored. |
| R15 | 784 | `n-twins-switch` cleanup removed the ability from the wrong twin. | Fixed in #836. |
| R16 | 746 | `release.sh` resolved `--doorstop` against the repository, and a missing explicit file only dropped the Mac zip with a warning. | Fixed in #836: caller-relative paths, missing file fails. |

## Open

| # | PR | Finding | Why open |
|---|---|---|---|
| O1 | 754 | E7 holds only a joined player's exit request; the host's own exit and world-map travel still close another player's level-up or vendor window. `docs/risks/n-player-edge-cases.md` marks E7 fixed. | Fixed in {PR}: the host's own exit is held once the same way (`HostExitHeld`); entering a location from the world map is still not held. |
| O2 | 775 | Dungeon state (stage, delve, boon, vendor counts) after a pack death reaches joined copies only by a save handoff; no state-check key compares it (sync lesson 1). | Fixed in {PR}: state-check key `story.dungeon` (stage, delve, boon, both vendor counts; none before a delve), so a lasting difference brings the host's save. `PackdeathTest`. |
| O3 | 761 | `srwait` holds only when the target has spell resistance on the joined copy; when the host's target has it and this copy's does not yet, the spell lands here first. | Fixed in {PR}: an effect of a spell that allows spell resistance waits too (`SrWait.Holds`); the host sends every check, NoRoll included, so the wait ends after one round trip. `SrwaitTest`, twin `srwait_only_sr_here`. |
| O4 | 767 | When the host takes a story box back, the speaker's copy keeps the box on screen; a later click only logs "after it was answered". | Fixed in {PR}: when the host's answer arrives for a box this copy showed, the box on screen is closed if it is that one (`BoxCloseShownHere`, read from the IL). |
| O5 | 776/757 | A speaker who drops past `rejoinhold` and reloads gets the role back even if their copy no longer has the conversation open. | Design choice (give back only after an away take-over, or on a "dialog open" report). |
| O6 | 747 | A unit left out of the host's snapshot because its read throws is taken out on joined copies after 10 s. | Rare trigger; the host would need to send the ids it left out. |
| O7 | 803 | Pending `loot.closed` are cleared silently on a host hitch, and the close runs 3 s after arrival, possibly before the player's last takes. | Low. |
| O8 | 730 | Area positions at 0.01 m then whole metres can round differently at .5 (banker's rounding). | Low (~1% of moved areas). |
| O9 | 784 | Twins switching in the reserve keep the host as owner. | Low; needs the switch seen outside the party. |
| O10 | 758 | With `dlgspeaker`, a mercenary hire goes to the host when the speaker is gone, not to the present last chooser. | Asserted by MercaskTest as intended (D6); left as is. |
