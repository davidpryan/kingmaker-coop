#!/bin/bash
# Downloads the official UnityDoorstop 4.5.0 macOS release and writes its libdoorstop.dylib (a universal x86_64+arm64
# binary) to <out file>: tools/mac-installer/fetch-doorstop.sh <out file>
# Source: https://github.com/NeighTools/UnityDoorstop/releases/tag/v4.5.0 (asset doorstop_macos_release_4.5.0.zip).
# The zip's SHA-256 is the digest GitHub's release API shows for that asset (seen 2026-12-09); the dylib's is the hash of
# the file inside it. Both are checked; a mismatch deletes the download and fails.
set -euo pipefail
[ $# -eq 1 ] || { echo "usage: $0 <out file>" >&2; exit 2; }
URL="https://github.com/NeighTools/UnityDoorstop/releases/download/v4.5.0/doorstop_macos_release_4.5.0.zip"
ZIP_SHA256="f53e0906b60fdcaab1ed0259420863d0e9183285d2358e2edd9939a47f8c61e8"
DYLIB_SHA256="cb4aaa97bd9a08178ac2d165b33284b744d18498d5dec5a07fc2b6f6d87d80b9"
W="$(mktemp -d)"; trap 'rm -rf "$W"' EXIT
curl -fsSL -m 120 -o "$W/d.zip" "$URL"
[ "$(sha256sum "$W/d.zip" | cut -d' ' -f1)" = "$ZIP_SHA256" ] || { echo "fetch-doorstop: zip hash differs from the pinned one" >&2; exit 1; }
unzip -q -j "$W/d.zip" universal/libdoorstop.dylib -d "$W"
[ "$(sha256sum "$W/libdoorstop.dylib" | cut -d' ' -f1)" = "$DYLIB_SHA256" ] || { echo "fetch-doorstop: dylib hash differs from the pinned one" >&2; exit 1; }
cp "$W/libdoorstop.dylib" "$1"
