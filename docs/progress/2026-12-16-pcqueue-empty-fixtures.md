# 2026-12-16 pcqueue: refuse empty fixtures jobs, 0 scenarios is not PASS

Job 2026-12-16-rerun-round10 (`--kind fixtures`, no `build-*` name) ran 0 scenarios and was recorded PASS.
- `job_problems`: kind fixtures needs at least one `build-*` name (else use kind scenarios).
- `run_fullsuite` result: a scenarios/fixtures/suite job (or any job naming scenarios) with 0 finished scenarios is FAIL with detail `NO-SCENARIOS: ...`.
- Selftest cases added (fail on the old code). Not run on the PC.
