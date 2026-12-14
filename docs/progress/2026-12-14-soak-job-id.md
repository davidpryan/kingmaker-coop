## 2026-12-14 — The PC queue's soak ran 2 minutes: a "soak-<id>" run id before the soak line is now accepted

- Job 2026-12-11-soak-last (4 copies, 240 min) ended after 2 min: tablerun.ps1 writes the job's run id as run.txt's first line
  and the bot refused a soak line after a run id (`TestBot.SoakNotFirst`, from run A). The pcqueue selftest used a fake soak
  command, so it never met the real bot.
- `TestBot.SoakIdLines`: a first line `soak-<id>` (no spaces) followed by a soak line is read as that soak with that id, so the
  result is `result-<id>.txt`, which tablerun.ps1 and `pcqueue.py run_soak` wait for. Any other id before a soak line is still
  refused with the old reason. BotTest (a1a) checks both.
- Tests: whole suite `tools/test-quiet.sh --par 4` (count in the commit). Not run on the PC; the soak job is queued again.
