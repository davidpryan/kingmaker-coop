## 2026-12-14 — ch6-house-bosses: "confusion-state ... follows if-host" (nobody was confused)

Nightly 2026-12-13 (main 11944100), chunk q70d844631002: `ch6-house-bosses` failed at `retry 20 C confusion-state {mine}
follows` with "not confused on this copy; Valerie: confused no, state none ... host round none yet". The host had sent no
confusion round, so nobody was confused on the host either. The header already says that the Lesser Jabberwock's Burble
confusing anyone within 8 s is uncertain. A scenario fault, not a sync bug: there was nothing to follow.
Changed: `confusion-state <member> follows if-host` (rule `Confusebot.FollowsIfHost`, game-free, 2 ConfuseTest checks)
answers `skip:` while the host has sent no round and this copy is not confused. The retry still asks for its whole window, so
a late round is compared. A round that this copy does not follow, or confusion on this copy alone, still fails.
ch6-house-bosses uses it. berserk-round and the other confusion scenarios keep the strict form, because they confuse on
purpose. No triage label: berserk-round's (q886) failure has the same text with the opposite meaning.
Game part: one more word parsed in `GameBridge.Confuse.cs`, with no new game member. Built against the 2.1.7b dlls by
the preflight (tools/build-mcs.sh).
Ran: Confuse and Bot suites, scenariolint, preflight --static and the full preflight with gamelibs (0 findings), suite (see the PR).
