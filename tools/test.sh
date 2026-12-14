#!/bin/bash
# The test suite: builds test.exe from tools/test-files.sh (every game-free source file and every tests/*Test.cs)
# and runs it. Run it from anywhere; it works in the repository folder. Set COOP_TEST_PORT_OFFSET (3000, 6000, ...
# up to 18000; steps of 3000, wider than the tests' port span) to run several copies at once; it is passed on to the tests unchanged.
#
#   tools/test.sh            build and run the whole suite
#   tools/test.sh --build    build test.exe only
set -euo pipefail
cd "$(dirname "$0")/.."
FILES=()
while IFS= read -r __l; do FILES+=("$__l"); done < <(tools/test-files.sh)
[ ${#FILES[@]} -gt 0 ] || { echo "test.sh: tools/test-files.sh listed no files" >&2; exit 2; }
mcs -out:test.exe "${FILES[@]}"
[ "${1:-}" = "--build" ] && exit 0
exec mono test.exe
