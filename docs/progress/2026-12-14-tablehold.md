## 2026-12-14 — sell-table-worn: a copy on the joined player's sell table no longer counts as a drift

PC rerun 2026-12-14 (main 93506679), chunk q763451541004: `sell-table-worn` failed at its last `expect-instep 30` with
"RESYNCED: 1 automatic resend ... (last: inv for items.total, items.print)". The joined copy's log (bring-back.txt, copy b):
22:01:00.6 its copy goes on its own sell table; 22:01:03 the host sells its own copy (`H sell-put worn`, `H sell-end deal`);
22:01:04.6 "1 more of 02e9f83b... here than on the host, but on the sell table, so left alone until the deal or the cancel";
22:01:19.2 `sell-expect-worn` (table 1), then `C sell-end cancel`; 22:01:20.1 "DESYNC ... differed in 3 checks in a row -
items.total: host=29 here=30" and at once "Inventory: removed 1 x ChainmailStandard (host has 1, here 2)".

Cause: not a missed removal after the cancel. The difference ran for the whole time the table was open: GetInventory (and so
the state check) counts the sell table as the party's (#39), and ApplyInventory leaves the table's surplus alone on purpose
(#111). Three state checks (every 5 s: about :10, :15, :20) saw 30 against 29, and the automatic resend came 0.8 s after the
cancel, just ahead of the belongings tick (every 1 s) that would have removed the returned copy. A sync rule fault: the
state check called a deliberate, temporary difference a drift.

Fixed: `src/Tablehold.cs` (game-free). While this copy's sell table holds items (`ISellTableGame.SellTableItems`, game part
in `GameBridge.Selltable.cs`, read from VendorLogic.IsTrading / ItemsForSell, members already used there), the item keys
(items.total, items.print, items.kinds) do not count towards the automatic catch-up (`Session.TableHeldKeys`, in
`RecoverAfterCheck`); a line says so once. Gold and every other key still count. When the table is empty the keys count
again from zero, so a difference that outlasts the table is resent three checks later.
Test: `tests/TableholdTest.cs` (host and two joined copies on the in-memory hub): the table copy is not resent while the
table is open, the other joined copy's same difference is, and after the table empties it is too. Without the Session
change it fails (2 FAIL). Real build against the 2.1.7b dlls: `coretypes: ok`.
Rerun on the PC: sell-table-worn, sell-table, field-sell. Not run in the game.
