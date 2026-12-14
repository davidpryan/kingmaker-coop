# 2026-12-14: triage test data follows the save-in-kingdom label

PR 1023 recorded kingdom-finish's failure in `tools/triage/testdata/expected.tsv` as `save-not-allowed`; PR 1028 added the
more specific `save-in-kingdom` label ahead of it. Each passed alone; together the triage selftest had 1 wrong. The expected
label is now `save-in-kingdom`. Ran: triage selftest (107, 0 wrong) and `tools/test-quiet.sh --par 4` (10262 ok, 0 failed).
