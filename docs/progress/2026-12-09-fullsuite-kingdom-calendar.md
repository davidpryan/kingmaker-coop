## 2026-12-09 — Full suite: kingdom and calendar failures (group kingdom-calendar)

From the PC full suite on 9b326b9 (kingdom-long, kingdom-table, advisor-row, ch6-downtime-kingdom, the "host's activity"
four, weather, the calendar and deadline scenarios, two "no state check arrived", map-hop, skip-catchup).

- Mod: KingdomState.BPPerTurnTotal is not in a save (opt-in serializer, no JsonProperty; IL) and only UpdateTimeline sets
  it, which a joined copy skips, so after every load of the host's save story.kingdom differed in kecon and the load was
  judged fruitless; three such loads stop automatic reloads and the rearm never re-arms story.kingdom. A reload now
  counts as having brought the kingdom when only parts copied in place still differ (KingdomPatch.OnlyCopyable).
- Mod: the kingdom's first day (part kday, declared copied in place) is copied by the in-place correction instead of
  refusing it.
- Diagnostics: a story.kingdom difference names its parts first ("differs in kecon, deep; host=..."); an expect-instep
  that times out with no state check says what held it (a conversation, a save arriving, another area).
- Bot: calendar-print answers "calendar day=.." (expect-same calendar found no word "calendar" on any copy);
  calendar-jump and fixture-set kingdom-day keep the game's relation clock day - StartDay = kingdom day (UpdateTimeline
  runs days only while CurrentDay is below it; IL), so later kingdom-day steps pass days again.
- Scenarios: no kingdom comparison in the kingdom screens after a change (kingdomhold holds it by design), an
  expect-instep after a host kingdom change, kingdom-finish's activity check after its kingdom-enter, no expect-instep
  inside an open conversation (ch1-fort-checks, ch1-stag-lord-choice), time-weather-leg compares the capped weather.
- BotTest: three static checks for the kingdom lag (in screens / after a change / enter before activity) and one that an
  expect-same word is in the answer of calendar-print, quest-print, map-key, kingdom-print and kingdom-stats.

Left open, needing PC logs: the field kingdom-long/kingdom-table differ in (rerun shows it in the line), the
"host's activity is ''" on ch2-kingdom-events/ch2-region-claim-skip/kingdom-gameover (read the kingdom-enter answer),
weather (the "written here" counter), map-hop/skip-catchup (the two key values).

Tests (2026-12-09, after all five groups were applied together): tools/test-quiet.sh with 26 suites (Bot Botpick Fieldtrip Botswitches Soak Calendar Fixtureedit KingdomPatch Diffparts Checkwait Botrest Kingdomdeep Rearm Life Attackroll Attackwait Confuse Decisions Hostlag Rejoinhold Solobackup Localrefuse Gearowner Maptravel Loottrig Topicdrift): 1576 ok, 0 failed; the whole suite not yet run. Real build (tools/build-mcs.sh against the 2.1.7b dlls): compiled, `coretypes: ok`, no hook list change.
Nothing here has run in the game yet.
