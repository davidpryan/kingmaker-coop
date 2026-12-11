## 2026-12-11 — PC queue: run ids unique per job

Job `fix-threads-pairs-2` ended RED with 8 scenarios "finished" that never ran: the queue built KC_PREFIX from the first 8 letters of the job id (the date), so two jobs of one day shared run ids and the first chunk read the previous job's result files. `run_prefix(jid, attempt)` is now a hash of the id plus the attempt. Ran: `pcqueue.py --selftest`. Not run on the PC.
