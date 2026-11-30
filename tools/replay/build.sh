#!/bin/bash
# Builds tools/replay/replay.exe (game-free: the session code, the recorder and the tests' fake game).
# Usage: tools/replay/build.sh, then: mono tools/replay/replay.exe timeline <rec.bbx> --quiet
set -euo pipefail
cd "$(dirname "$0")/../.."
mcs -langversion:6 -main:ReplayTool -out:tools/replay/replay.exe src/Net/Protocol.cs src/Net/Transport.cs src/Net/P2PTransport.cs src/Session.cs src/TestBot.cs src/Blackbox.cs \
    tests/LoopbackTest.cs tests/P2PTest.cs tests/BotTest.cs tests/BlackboxTest.cs tools/replay/Replay.cs
echo "Built tools/replay/replay.exe"
