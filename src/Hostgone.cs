using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "hostgone" (full suite 2026-12-09, boss-leaves: "expect-same n -> host '3', client '4'"). A script on the
    /// host takes a unit out of the game (HideUnit: IsInGame false; a boss that leaves after its dialogue) while the
    /// joined copy, which does not run that script, keeps it standing, attackable, in its fight. The host's snapshot
    /// lists every unit in its game four times a second, so a unit this copy matched to one of the host's units, that is
    /// alive here and that the host's whole snapshots have stopped listing, has left the host's game. The slow path
    /// (Onesided.GoneOnHost, #744) waits 10 s of running game and two state checks; this one takes it out after a few
    /// snapshots and about a second and a half, paused or not (a script hides a unit while paused too), and puts it back
    /// when the host's snapshots list it again (ShowUnit, or the bot's "mid-vanish show"). Game-free; the game part is
    /// GameBridge.Hostgone.cs, under switch "onesided" (client).
    /// </summary>
    public sealed class Hostgone
    {
        /// <summary>Whole snapshots in a row that must leave the unit out.</summary>
        public int MissedSnapshots = 4;
        /// <summary>And at least this long (seconds, any rising clock) since the first one that left it out.</summary>
        public double MissedSeconds = 1.5;
        /// <summary>The most ids remembered (an area holds a few hundred units): past it, all are forgotten.</summary>
        public const int MaxRemembered = 5000;

        sealed class Miss { public double Since; public int Count; }
        readonly HashSet<string> _hostHad = new HashSet<string>(StringComparer.Ordinal);       // local ids matched to a host unit
        readonly Dictionary<string, Miss> _missing = new Dictionary<string, Miss>(StringComparer.Ordinal);
        readonly Dictionary<string, string> _takenOut = new Dictionary<string, string>(StringComparer.Ordinal);  // host id -> local id

        /// <summary>Units taken out and not put back yet.</summary>
        public int OutNow { get { return _takenOut.Count; } }

        /// <summary>
        /// One whole snapshot of the host's units applied here. `matched`: this copy's ids of the units matched to one
        /// of the host's units in it. `hereAlive`: this copy's living, in-game units that are not party members.
        /// Answers the ids (this copy's) to take out of the game now.
        /// </summary>
        public List<string> Look(double now, IEnumerable<string> matched, IEnumerable<string> hereAlive)
        {
            var listed = new HashSet<string>(matched ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            foreach (string id in listed)
            {
                if (string.IsNullOrEmpty(id)) continue;
                if (_hostHad.Count >= MaxRemembered && !_hostHad.Contains(id)) _hostHad.Clear();
                _hostHad.Add(id);
            }
            var due = new List<string>();
            var still = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in hereAlive ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrEmpty(id) || listed.Contains(id) || !_hostHad.Contains(id)) continue;
#if COOP_MUT
                if (Mut.On("hostgone_first_miss")) { due.Add(id); continue; }
#endif
                still.Add(id);
                Miss m;
                if (!_missing.TryGetValue(id, out m)) _missing[id] = m = new Miss { Since = now };
                m.Count++;
                if (m.Count >= MissedSnapshots && now - m.Since >= MissedSeconds) due.Add(id);
            }
            foreach (string id in _missing.Keys.Where(k => !still.Contains(k)).ToList()) _missing.Remove(id);   // listed again, or gone here too
            foreach (string id in due) _missing.Remove(id);
            return due;
        }

        /// <summary>
        /// hour-of-rage-late (PC job 2026-12-16-rerun-round11): this copy made the unit because the host said its game made it
        /// (script.units, ScriptMatch Make). That counts as matched: if the host's snapshots never list it (its script destroyed
        /// it in the same frame, as the gate trigger's Spawn Nilak ... Destroy Nilak), it is taken out like any unit the host lost.
        /// </summary>
        public void HostSaid(string localId)
        {
#if COOP_MUT
            if (Mut.On("hostgone_hostsaid_ignored")) return;   // twin: a unit made for the host but never listed by it stays here
#endif
            if (string.IsNullOrEmpty(localId)) return;
            if (_hostHad.Count >= MaxRemembered && !_hostHad.Contains(localId)) _hostHad.Clear();
            _hostHad.Add(localId);
        }

        /// <summary>This copy took the unit out (its id here, and the host's id for it).</summary>
        public void TookOut(string localId, string hostId)
        {
            if (string.IsNullOrEmpty(localId)) return;
            if (_takenOut.Count >= MaxRemembered) _takenOut.Clear();
            _takenOut[string.IsNullOrEmpty(hostId) ? localId : hostId] = localId;
        }

        /// <summary>
        /// Units this copy took out that the host's snapshot lists again: this copy's ids, to put back in the game. Each
        /// is answered once (forgotten here); `hostIds` are the ids in the host's snapshot.
        /// </summary>
        public List<string> BackOnHost(IEnumerable<string> hostIds)
        {
            var back = new List<string>();
            if (_takenOut.Count == 0) return back;
            foreach (string hostId in hostIds ?? Enumerable.Empty<string>())
            {
                string local;
                if (hostId == null || !_takenOut.TryGetValue(hostId, out local)) continue;
                _takenOut.Remove(hostId);
                back.Add(local);
            }
            return back;
        }

        /// <summary>Another area, a load, or the switch off: start afresh (units taken out stay out; a load replaces them).</summary>
        public void Reset()
        {
            _hostHad.Clear(); _missing.Clear(); _takenOut.Clear();
        }
    }
}
