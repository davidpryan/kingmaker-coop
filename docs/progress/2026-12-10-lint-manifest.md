## 2026-12-10 — scenariolint reads the fixture manifest

`tools/scenariolint/lint.py` now checks each scenario's `# fixture:` tags against `src/FixtureManifest.cs` (PR 919): unknown
tag, and kingdom verbs on a fixture with no kingdom. 0 findings on the 513 scenarios with PR 919's manifest (checked
by copying its file in; without the manifest the rules skip). Selftest: 4 new cases on a made-up manifest. No C# changed, so
the game-free suite was not rerun; `python3 -I tools/scenariolint/lint.py --selftest` and the full lint pass.
