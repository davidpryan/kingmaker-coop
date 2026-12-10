# 2026-12-10 dlc2-hire-4: hired characters are made in the reserve (H5, q930001)

The rebuilt varnhold-lot fixture is right (dlc Varnhold, area VarnholdDLC2; fixture-check passed). The three hires
were made and owned (log "Mercenary Dlc2c1 from ...: made"), but `party-print` showed
`party Baron reserve ...,Dlc2c1,Dlc2c2,Dlc2c3`: the game makes a hired character in the reserve (RemoteCompanions,
SetupNewCharacher). `owner-is` and `level-print` only look at the party, so they failed with "no such party member".
Not a fixture fault and not a co-op fault; the scenario assumed a party of six.

- New bot action `party-add <member>` (host): a reserve member joins the party (Player.AddCompanion).
- dlc2-hire-4 adds the three hires with it before owner-is / party-print / level-print; party ends at four.
- Fixture manifest not changed: the party count of the PC's rebuilt save is not known here (the audit counts
  PartyCharacters, 8 on varnhold-lot-road), so an exact count could fail a good save.

Tests: `COOP_TEST_PORT_OFFSET=5000 tools/test-quiet.sh` whole suite, 9571 ok, 0 failed. Not run in the game.
Rerun on the PC: dlc2-hire-4 (varnhold-lot fixture as rebuilt).
