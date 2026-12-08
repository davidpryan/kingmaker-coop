# 2026-12-08: release script no longer stops when libdoorstop.dylib is missing

**Done.** `tools/mac-installer/make-bundle.sh` exits 3 when `libdoorstop.dylib` is not in the installer folder and
`$DOORSTOP_DYLIB` is unset; `tools/release.sh` turns that into a warning (no Mac zip, release notes say so) and still
writes the Windows and mod-only zips, `SHA256SUMS.txt` and `RELEASE-NOTES.md`. New option `--doorstop <file>`.
**Seen:** with a fake installer folder (placeholder files) the run without the dylib finished with the warning, and with
`--doorstop` made all three zips. Real zips on the PC: not seen here.
**Not done:** a pinned official source. The cloud cannot read NeighTools/UnityDoorstop (outside this repository's
access), so no release asset name or SHA-256 could be checked; I did not invent one. The owner or the PC thread takes the
macOS zip of a 4.x Doorstop release (the repo's `run.sh` is the 4.x script) and writes its hash here. No test suite run:
only shell scripts and docs changed.
