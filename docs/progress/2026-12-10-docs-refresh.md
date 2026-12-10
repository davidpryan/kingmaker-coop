## 2026-12-10 — CONTEXT.md refreshed for PRs 915 to 952 (docs only)

Cloud-only docs job. CONTEXT.md now matches main at 970bd21:
- switch counts from `tools/gen-docs.py` (195: 101 plain, 94 former opt-ins, 32 must-match; was 181/95/86/28);
  must-match rule written down (`hostswitches` takes the host's value for the session; `summonids`, `neglsync`);
- rows for the PC queue (`tools/pcqueue`), scorecard and hollow passes, triage, datacheck, runlog, fixture manifest;
- commands for datacheck, scorecard and pcqueue; `src/Neglsync.cs`, `src/Sidesend.cs`, `src/FixtureManifest.cs`,
  `src/SettingsGuard.cs` in the code shape.
The suite count is left as the dated 2026-12-08 figure. No C# or test changed; the suite was not rerun for this entry.
Ran: `python3 tools/gen-docs.py` (ok; writes docs/generated, gitignored).
