## 2026-12-10 — CI: balanced shards, Mono install that retries and caches

Findings from the last runs: P2PTest took ~575 s on shard 1 (everything else on that shard ~95 s), so a run was always
~12 min while four shards finished in 2-5 min; three runs failed only because `apt-get update -qq` failed quietly
(`Unable to locate package mono-mcs`) and one shard sat 20 min in apt.
Changes: composite action `.github/actions/setup-mono` (deb cache keyed by runner image, dpkg install on a hit, apt with
retries + timeouts + 4 attempts on a miss); suites are now shared over shards 1-6 by weight instead of round robin; the lobby
half of P2PTest (lobby owner, search fallback, versions, join asks) became suite `P2PLobbyTest` (both halves ~90 s at
COOP_TEST_SLOW=1, were 197 s). Ran: full `tools/test-quiet.sh` locally. Whether the CI wall time dropped as planned is
read off the first runs of this PR.
