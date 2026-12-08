# Third review pass: PRs 688–729 (2026-12-08)

An independent bug review of the pull requests opened or merged on the night of 2026-12-07/08, with up to four players
in mind, read in five areas side by side (N-player core, the 698 fix pull request and sync core, dialog/notices/reports,
kingdom/DLC/saves, bot and tooling). Everything here comes from reading code; nothing was run in the game. Line numbers
are on each PR's branch (`refs/pull/<N>/head`). It follows `2026-12-08-second-pass.md` (654–687).

**Fixed** marks a finding fixed in the pull request that carries this file (tests named). **Routed** marks a finding
in a pull request that was still open at review time: it was sent to that work's thread and is listed here so it is
not lost. Doc-only and data-only PRs (693, 694, 696's data, 699, 701, 703, 706, 707, 708, 721, 724) had nothing to fix.

## Merge order (open PRs; read before merging)

| # | PRs | Finding | Status |
|---|---|---|---|
| X1 | 728 | Built on 6729366 (before 698) with the rolls-bot stack under it. `git merge-tree` with main conflicts in `GameBridge.Triggerhold.cs`, `GameBridge.Spellres.cs`, `GameBridge.Dispelres.cs`, `Dispelres.cs`, `GameBridge.Dialogcue.cs`, `Main.cs`, `hooks/`. Its side still has the 3 s any-name hold (698 M8) and `DecideStore.Pass` on no-roll in Spellres (698 M1). Taking its side undoes both fixes. Its own change (hold during the load) is already on main through 698's `TriggerholdArea()`. | Routed: close it, or rebase keeping only the bot counters. |
| X2 | 715, 717 | Both replace `SendLatestSave()` / `HandoffRecipients` and the held-orders cap. They conflict, and keeping both sides gives duplicate members. 715 alone drops a resync asked while a joiner's save is being written (`if (_handoff == Handoff.Saving) return;`): host + 3, C3 joins, C2 asks during the save, only C3 gets it and C2's `_lastResync` blocks it for 10 s. | Routed: 717's `RequestHandoff` (records askers during Saving) wins; keep 715's connection filter and `HandoffLoadersClear`. |
| X3 | 709 vs 714, 700 | 709 carries old copies of 695 and 700: `D(Seats…)` (off) against 714's `O(Seats…)` (on), and the old `namedPresent` (`!Standin.Away(...)`) that undoes 700's `AwayLongEnough` (control flaps each time the stand-in opens the menu). | Routed: refresh 709 from main after 714; main's side for those lines. |
| X4 | 695 without 714 | With seats on, an id a second live copy had goes to the next new person, who takes over the departed player's characters (`HomeOf`). | Routed: 695 ships with seats off, or with 714. |

## High

| # | PR | Finding | Status |
|---|---|---|---|
| H1 | 698 attackwait / d20chance | A swing only the host makes (attack of opportunity, or any swing the joined copy skips) leaves that attacker>target pair one **behind** for good. `Ready()` is then true at once because `Early[Next]` holds the host's previous swing: never held, never late, so the drift rule never sees it. Every later swing replays the previous swing's dice (hit/miss/crit text, on-hit effects) until the next load; the HP snapshots correct it afterwards (flicker). The `atk|unit|buff` count of d20chance shifts the same way. M5 of the second pass named this case as open. | Open (needs the game): put the swing's origin in the subject on both copies (`aoo\|a>t` vs `cmd\|a>t`, from `RuleAttackWithWeapon.IsAttackOfOpportunity`), and the same in `D20chance.SharedKind`. Scenario for the PC: `aoo-step` below. |

## Medium

| # | PR | Finding | Status |
|---|---|---|---|
| M1 | 698 clickhost | The double-use guard was a 30 s **real-time** window per tag\|user. Use lost: the host's arrival opens a door, the player uses it again 10 s later, the host's copy of that order is cut short, and the fallback 6 s on is skipped as a "double". Used twice: the host's unit arrives first, the game is paused 40 s, the joined unit arrives after: the watch times out and the fallback uses it again. The 6 s fallback wait also ran while paused. | **Fixed**: uses are counted, not timed. The joined copy counts the host's arrivals it heard per tag\|user and sends that count with a fallback (`heard`); an arrival heard before this copy's unit gets there ends the next watch at once; an arrival after a fallback matches that fallback. The host (`Clickhost.HostLedger`) skips a fallback only when one of its own arrivals was still on the wire, and its own arrival only when a fallback already stood for it (and still announces it, so counts agree). The fallback wait stands still while the game is paused. Tests: `ClickhostTest` (lost, twice, late, pause, ledger). |
| M2 | 698 scenesets | `LocalReload` took a host list older than 5 s for stale. A joined copy that reloads more than 5 s after the host's new list (uneven load times) marked the correct list stale, loaded its own picks, and asked for the host's save after the 60 s wait: the H3 save transfer the other way round. | **Fixed**: the host counts its reloads in the area and sends the count (`r`) with the list (a reload also sends a new version); the joined copy counts its own from the host's count when it enters the area, and a list is stale only while the host's count is below its own. A newer list from before the host's reload does not end the stale state. Older hosts (no `r`): the 5 s rule as before. Tests: `ScenesetsTest.ReloadRace`, `ReloadLate`. |
| M3 | 698 attackwait | The swing hold measured real time: a pause of 1.5–6 s (auto-pause) timed out a held swing on the first frame after the unpause, before the host's swing could run; the late result then counted towards the drift rule. | **Fixed**: a gap between two asks longer than `PauseGap` (0.25 s; the game does not tick the command while paused) is left out of the wait. Test: `AttackwaitTest.Pause`. |
| M4 | 688 partysel | A joined copy that skipped a story party screen treated **any** `players.party.done` within 600 s as the screen's finish. Host closes the story screen without confirming, then recruits or dismisses: every joined copy brings out-of-game members into play. | **Fixed**: a host with the switch on always sends `finish` (`1` from a story screen, `0` otherwise); the wait is the fallback only when the field is missing (switch off on the host). Test: `PartyselTest` (finish=0 ends the wait without the finish). |
| M5 | 700 standin | The stand-in was kept as a bare player id for the next session; ids restart at 1 and follow join order, so Ann's choice of Bo could go to Cy. Within a session, Bo's rejoin (new id) silently dropped the choice. | **Fixed**: the client keeps the stand-in's name too and finds them by it (one present player of that name; none or two: not sent). Test: `StandinTest.NextSession` (fails on the old code). |
| M6 | 729 playreport | A player's ask that reached the host while a report was being made was dropped; the asker was told "Asked the host", and a crash ask is sent only once. | **Fixed**: one ask per reason waits and starts when the current report is done (an ask for the same reason as the report being made is covered by it). Test: `PlayreportTest` (crash ask while busy). |
| M7 | 718 noticelog | The joined copy sets `LeaveNotice` every frame while the host is silent over 8 s (each area load), with the seconds in the text: a new line each second fills the 5 slots and pushes out the leave lines the list is for; the same text bumps the count to "(x60)". `RejoinTick` does the same. | Routed (open PR): don't log countdown/progress texts; count a repeat only for a fresh event. Test idea: `NoticelogTest.Countdown`. |
| M8 | 719 kingdomdeep | "deep" holds the artisans' `ProductionStartedOn`, `CurrentProduction.Count` and `TurnsWithoutMasterpiece`, which the host's daily `Artisan.Update` changes; joined copies run no kingdom day and "deep" is never copied in place, so each production cycle asks every joined copy for a save (3 transfers with 4 players). | **Fixed** (719 merged meanwhile): the compared artisan line (`Kingdomdeep.ArtisanLine`) keeps only what story actions change; the production fields are in the bot's full line only. Test: `KingdomdeepTest.ArtisanDay`. |
| M9 | 690 dungeonkeep | "This copy made the stage" is decided by area blueprint only (`state.StageArea == stage`); the DLC reuses area blueprints across stages, so a joined copy with an older stage in the same area follows into the wrong stage. | Routed: send the host's stage number and compare both. |
| M10 | 714 + 726 | Seats on: two key-less copies with the same name who both drop; B reconnects first and `SeatFor` gives B seat 1 (A's), `_rejoinedFrom[1]=3`, and `DropIdentityBack("pid:1")` then ends A's fight wait: the fight unpauses without A (726's L3 again). | **Fixed** after 714 and 726 merged: a shared key-less name is not seated by name; the copy gets back the id its `RejoinOf` names when that id was handed to this name and is free, else a fresh one. Test: `RejoinholdTest.SharedNameBoth` (fails on the old code). |
| M11 | 717 + 714 | A key that becomes shared after the first holder got a seat (`MemoryKey` changes from `key\|` to `key\|Ann`) loses that seat: each rejoin gets a new id. | Not on main: 717 merged without the `MemoryKey` change for shared keys (`MemoryKey` is still the key alone), so a seat is never re-keyed. Revisit if that change comes back. |
| M12 | 715 recentuse | `Recentuse` records only the direct-request path; a walk-up use (the host's arrival, 698 M9) or the host's own use is not recorded, so a second player's click within 2 s toggles the lever back. | Routed: record in the arrival path too. |
| M13 | 720 / 705 recipes | `fixture-set`/`fixture-preset` start while `backup-save beforebuild` is still writing (only `_botgiveBackupName != null` is checked, and it is never cleared); `backup-load` can start over a `fixture-save` still committing (`wait 25`). | Fixed in 720 before it merged (`FixtureSaveBusy`, backup-load checks `_fixtureWriting`). |
| M14 | 720 | `build-epilogue.txt` waits for `fixture-check area CapitalSquare` after a preset that lands in `HouseAtTheEdgeOfTime`: always fails after 300 s. | Fixed in 720 before it merged. |
| M15 | 697 scene-tour, 720 fixture-preset | Neither requires a test save folder (`savefolder.txt`), unlike soak and load-other-save; any save the game makes during hundreds of area loads or a new game goes to the real save folder. | **Fixed** for scene-tour (refuses without `SaveFolderOverride`); fixture-preset got the same guard in 720 before it merged. |
| M16 | 704 | The copy's own areas folder is set only for pair copies; the ordinary two-copy bot setup (savefolder.txt, no pair.txt) still shares and empties the LocalLow areas folder. | Routed: redirect whenever savefolder.txt is set. |

## Low

- 697 scene-tour: `restart` was ignored on a second tour in one game session, answering "finished" from the old file. **Fixed** (the tour forgets its file when it finishes).
- 698 Decisions: `WaitingFor` is never cleared when a held swing stops asking (target dies); a later run of 3 late results can then move `Next` back with nothing waiting. Open (needs a time on the mark; `Ready` has no clock).
- 698 Spellres: a host "resisted" is ignored when this copy has no SR/immunity for the target (buff only on the host); the reverse is not logged. Open.
- 698 Dispelres: `_dsRule` covers only the latest `RuleDispelMagic` of the frame. Open.
- 700 dlgspeaker: a player who joins or rejoins mid-conversation is never told the speaker; a dropped speaker loses the conversation at once, not after 10 s as documented; the owner's first clicks after returning are refused for up to ~1.5 s; "left" grants held by a stand-in stay with them if no give-back runs.
- 729 playreport: a copy the host stopped waiting for still sends its whole bundle; any player can make the host collect every 20 s (button not counted against the cap).
- 719: an exception reading the deep parts prints only `deep=?`, so the other parts read "only on host"; 710 `Calendar.Find("war")` is now ambiguous; 713 main-campaign test by `ToString() == "None"`.
- 715: a join-save pick-up the host cannot find warns "another player may have taken it" for any cause; `TravelBlocked` may tell a still-loading player to follow. 726: a wait started under a name that becomes shared later can still be ended by the other player. 722: `TableKey` writes the tagged key into `PlayerKey`. 695: with `MaxPlayers=3`, a joiner whose link drops before Welcome retries with `RejoinOf=0` and is refused as full.
- Bot words: 692 auto-check-death passes when the joined copy rolled its own; the perception listener keeps its count across scenarios; 691 kill-pool answers ok with pools missing; 702 pool-wave stopped comparing "side"; 705's recipes have no fixture-check; 720 `fixture-check area` matches part of a name (`CapitalSquare` also matches `CapitalSquareVillage`).

## Uncertain (check in the IL or the game)

- 698 attackwait: only the first act of a `UnitAttack` is held; the iterative attacks of a full attack may be rolled later in the same command and never held.
- 698 triggerhold: on a same-area reload, `HostArea == h.Area` before the host has reloaded, so the 2 s grace may release with this copy's own picks.
- 698 roundsave: skipping `BuffPoisonStatDamage.OnNewRound` skips the stat damage too; right only if the host's corrections carry ability damage.
- 711 sleepdeath: `LifeState = Dead` before the woken unit's life tick; whether `OnUnitDeath` (corpse, loot) still runs.
- 719: `TimelineHistoryEntry.EventId`/`Day` types (a non-string throws after buffs were already removed); whether `m_TimelineHistory` is saved; whether `AvailableNPCLeaders` is a field.
- 713 Iron Man: the mod still creates and deletes its own saves; if `CreateNewSave` reuses the Iron Man slot, tidy-ups could touch the real save. Safer: refuse every mod save/delete in Iron Man.
- 689: whether a pet level-up has choices the replay would default.
- 716: a joined player's camp request now runs `RestInteraction` on the host (`AutoCampOnRequest` on): a player-facing change inside a bot PR; worth an owner look.
- 717 A1 `TakeHostSwitches` flips a must-match switch mid-session; a feature that only reads its switch at startup would then report on while not running.
- 695: Steam lobby limit 4; a silently dropped member rejoining within the 20 s rejoin window may count twice.

## Scenarios for the PC (handed to the PC thread)

- `aoo-step` (H1): host + 1, a joined player's character steps out of an enemy's reach (the enemy makes an attack of opportunity on the host), then the same enemy attacks the same character three more times; `expect-same` on the attack log lines of those three swings.
- `door-twice` (M1): a joined player walks up to a door/lever, the host's arrival uses it; 10 s later the player uses it again while a fight starts on the host; the state must change twice on every copy. Second half: pause the game 40 s right after the host's arrival, then let the joined unit arrive; the state must change once.
- `reload-late` (M2): a story step with `ReloadMechanic`, with the joined copy slowed (lag profile `bad-link` or a load delay) so it reloads >5 s after the host; no save transfer (`scenes-print expect-no-ask`).
- `pause-swing` (M3): auto-pause on, a joined player's swing held, pause 3 s; the swing uses the host's dice (`attackwait` report: `timedOut 0`).
- `partysel-cancel` (M4): host closes the story party screen without confirming, then recruits a companion; joined copies bring nobody into play.
