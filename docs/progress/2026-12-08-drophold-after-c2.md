# 2026-12-08 DropholdTest after n-edge C2 (main red)

Main was red from #774 (n-edge C2, per-recipient save cursor) on: 4 DropholdTest checks failed (savecut, savesilent,
joinpair). They assumed one busy lane held the save back for every recipient, which is the behaviour C2 removed. Ann's
and Eve's free lanes now get the whole save while Bo's and Dee's are held. The checks now say "the held one has no
SaveEnd yet", and savecut gives Bo's copy up to 10 s to see its cut before checking that no part file stays open,
because Ann and Cy can load before the cut.

No change to src/. Found by bisecting the last 12 main commits with `tools/test-quiet.sh Drophold Syncpanel`
(243deff clean, 0ffc6fe the first red one).
