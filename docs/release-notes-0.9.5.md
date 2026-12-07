# Kingmaker Co-op 0.9.5 — release notes (draft, not yet cut)

**Status:** prepared, not published. Cut only after the overnight game run passes on the owner's Mac (scenario line below). Until
then nothing here is tagged or released.

## What changed

- **Solo backup.** If player 2 plays alone after the host drops, the mod now saves a backup named "Coop solo backup" before the
  host's save replaces it on rejoin. The mod window names the file; the backup is kept for the newest three. Switch `solobackup`.
- **Switches on by default.** Every opt-in switch starts on. A copy with no `switches.txt` now really runs with them on. Turn one
  off in `switches.txt` if it causes trouble.
- **Smaller sync fixes:** item enchantments are shared (`itemenchant`), an open journal redraws after quest repair
  (`journalrefresh`), and the companion influence figure is logged for a look (`influencecheck`, report only).
- **Game over** is shown to player 2 too; the host decides.
- **Conversation rewards** are no longer counted twice from the host's loot (`rewardhost`).
- **Standing units face the host's way** (`facing`).
- **Save and snapshot cost:** less work per frame on the host and the joined copy when saves and snapshots are sent.
- **State hash** is available as an opt-in (off by default; every 5 minutes when on).
- **Clearer warning** when the host's save does not load and the two copies' checks differ.
- **Steam Cloud** is skipped; the lobby search and the loading limits have their own tests.

## Known limits

- Fake-game tests only so far for most of the above. The game parts of the solo backup, enchantments, journal redraw and
  influence check were not compiled in the cloud; the owner's Mac build is the first check.
- `savedelta` is now on by default. On a 20 MB save the host reads the file into memory in one frame (about 200 ms; estimate).
- The 0.9.4 game run is not finished: its failures were fixed in the bot and scenarios, and the rerun is still to do.

## Before the cut (owner)

1. `tools/build-mcs.sh` on the Mac, ending with `coretypes: ok`.
2. Install on both copies and run: `scenarios: solo-backup, item-enchant, journal-refresh, influence-check, ch2-kingdom-day`
   plus the run A rerun lines in `HANDOFF.md`.
3. Only then tag 0.9.5 and publish.
