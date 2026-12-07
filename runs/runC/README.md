# Game run C on main at 7a1b94e (0.9.4 + merged PRs through #555), 2026-12-06/07

Two test copies, one Mac, 127.0.0.1, bot-driven. Build: tools/build-mcs.sh, `coretypes: ok`. Old switches.txt removed (all opt-ins on).
Result files per run.txt line (in order): 022300 party-ask, party-ask-save, party-ask-out, savebuff; 023436 dialog-check-decide,
quest-deadline, dialog-reward, facing; 024156 link-cut-fight, link-cut-dialog, solo-backup; 024802 item-enchant, journal-refresh,
influence-check; 024952 reports, itemstate, portraits, buffparams, roundsave, script-lists; 025528 confusion, confusion-cast,
stealth, party-ai-p2; the 15-minute soak; 031924 party-wipe (last). Logs: excerpts, home folder replaced with `~`.
In the soak report in gamerun-summary.txt, "before:" lines are run C and the unlabelled lines are run B (argument order).
