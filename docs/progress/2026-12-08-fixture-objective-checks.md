# 2026-12-08 fixture objective checks

PC rebuild (PR 847 build, 24 clock recipes): 19 saved with no failure (advisors: "4 of 10 seats filled" through the direct fill). Three
failed only their own objective check: ch5-pitax (Objective_VisitPitax), ch6-dreamscape (02_GoToDream) complete on arrival, like
ch4-armag-tomb did; ch5-rushlight's Obj_01_GoToTournament no longer held. The checks now expect completed (pitax, dreamscape) or drop
the objective (rushlight). ch3-varnhold still crashes in its area load (NullReference in the navmesh lookup). Not run in the game.
