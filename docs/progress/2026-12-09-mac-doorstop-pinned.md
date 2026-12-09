# 2026-12-09: official libdoorstop.dylib pinned, release script fetches it

**Done.** `tools/mac-installer/fetch-doorstop.sh <out>` downloads the official UnityDoorstop macOS release and checks two hashes
before writing the dylib. `tools/release.sh` calls it only with the option `--fetch-doorstop`
(the owner declined automatic downloads on 2026-12-09; without the option a missing dylib still skips the Mac zip with a
warning, and `--doorstop <file>` takes a dylib the owner provides).
**Source (seen 2026-12-09 in GitHub's release API, built-in browser on the PC):**
https://github.com/NeighTools/UnityDoorstop/releases/download/v4.5.0/doorstop_macos_release_4.5.0.zip
- zip SHA-256 `f53e0906b60fdcaab1ed0259420863d0e9183285d2358e2edd9939a47f8c61e8` (the digest GitHub shows for the asset; the
  cloud download matched it)
- `universal/libdoorstop.dylib` SHA-256 `cb4aaa97bd9a08178ac2d165b33284b744d18498d5dec5a07fc2b6f6d87d80b9`
  (Mach-O universal: x86_64 and arm64). The zip's `run.sh` differs from `tools/mac-installer/run.sh` only in the two settings
  the installer fills in.
**Seen:** the fetch script ran in the cloud and wrote a byte-identical dylib. **Not seen:** a full `release.sh` run with the
real installer folder, a published Mac zip, or the Mac zip running on a Mac. Needs the PC for the release (next step).

**Also:** main failed the suite on topicdrift (`loot.closed` from #803 was undeclared after #806); declared it in `src/Loottrig.cs` as a request topic.
