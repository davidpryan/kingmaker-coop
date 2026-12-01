using System;
using System.Collections.Generic;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "tables" part (issue #156). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // The bridge keeps many small tables keyed by unit, container or message ids: the "said at" rate limits of the
    // parts (_stashSaidAt, _lootSaidAt, _localNoteAt, ...) and the per-unit ones of the core (_lastTrace, _lastTraceAt,
    // _lastLifeChange). None was ever trimmed, so each kept one entry per id seen for the life of the process. Here:
    //   TableEntries   the sum of Count over every collection field of the bridge (ModTables, by reflection), for the
    //                  soak's mod.table_entries and the bot's "perf tables";
    //   TablesTick     once a minute: a table with more than ModTables.Over (512) entries loses those older than
    //                  TablesKeepSeconds before its own newest entry. The longest rate limit in the parts is 60 s, so
    //                  the worst a trim can do is let one rate-limited log line come a second time.
    //                  Also (#272): the per-unit keys of _saidOnce once it is past the bound, and the spent entries of
    //                  _auditTries (last tried half an hour ago, no give-up window running).
    // Nothing here touches the game.
    public partial class GameBridge
    {
        /// <summary>Field-name endings of the rate-limit tables (Dictionary&lt;string|int, float&gt; of "when was this last said").</summary>
        static readonly string[] TablesSaidEndings = { "SaidAt", "NoteAt", "NotedAt", "Said" };
        const float TablesKeepSeconds = 1800f, TablesEverySeconds = 60f;
        float _tablesNextTrim;

        /// <summary>Entries in all of the bridge's own tables.</summary>
        public int TableEntries() { return ModTables.Entries(this); }

        string TablesBrief(Session session)
        {
            string big;
            int bridge = ModTables.Entries(this, out big);
            return "tables: bridge " + bridge + " entries (largest " + (big == "" ? "-" : big) + "), session " + (session == null ? 0 : session.TableEntries());
        }

        void TablesTick()
        {
            float now = Time.realtimeSinceStartup;
            if (now < _tablesNextTrim) return;
            _tablesNextTrim = now + TablesEverySeconds;
            int gone = ModTables.TrimNamed(this, TablesSaidEndings, TablesKeepSeconds);
            gone += ModTables.Trim(_lastLifeChange, TablesKeepSeconds);
            if (ModTables.Trim(_lastTraceAt, TablesKeepSeconds) > 0)
            {
                // _lastTrace holds the line for the same unit ids: keep the two in step.
                var stale = new List<string>();
                foreach (string id in _lastTrace.Keys) if (!_lastTraceAt.ContainsKey(id)) stale.Add(id);
                foreach (string id in stale) _lastTrace.Remove(id);
                gone += stale.Count;
            }
            // #272: one "said once" line per unit, and one try record per unit and buff, kept for the whole process
            gone += ModTables.TrimOnce(_saidOnce, ModTables.UnitOnceKeyPrefixes);
            gone += ModTables.TrimSpent(_auditTries, t => t.Last, t => t.GaveUpAt, now, TablesKeepSeconds, AuditRetryAfter);
            if (gone > 0) Log("Co-op: dropped " + gone + " old entr" + (gone == 1 ? "y" : "ies") + " from the mod's own rate-limit tables (" + TablesBrief(null) + ")");
        }
    }
}
