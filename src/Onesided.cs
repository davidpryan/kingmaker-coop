using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>One living, in-game, non-party unit that one copy has and the other has not, as the client sees it now.</summary>
    public sealed class OnesidedUnit
    {
        /// <summary>The unit's id on the copy that has it.</summary>
        public string Id = "";
        /// <summary>Blueprint name when known, else the id.</summary>
        public string Name = "";
        /// <summary>True: only the host has it. False: only this copy has it.</summary>
        public bool HostOnly;
        /// <summary>Why it may differ for now (waiting in the game's creation queue, ...); null when nothing excuses it.</summary>
        public string Excuse;
    }

    /// <summary>
    /// Thread "onesided" (issue #194), free of game types: decides when a unit that exists on one copy only counts
    /// as a difference in the state check. A unit counts once it has been one-sided for SettleSeconds of running
    /// (unpaused) game on this copy and in at least MinSightings looks; a summon in flight, a snapshot one tick old
    /// or a spawn the game only adds after unpausing therefore never counts. An excused unit never counts and is
    /// named in the note.
    /// </summary>
    public sealed class Onesided
    {
        public double SettleSeconds = 10;
        public int MinSightings = 2;
        /// <summary>
        /// A longer gap between two looks is a loading screen or a stall, not game time: it adds this much at most.
        /// Longer than the gap between two state checks: while nothing changes the summary is read once per check (#155).
        /// </summary>
        public double MaxStep = 30;
        public const int NamesShown = 3;

        sealed class Seen { public double Since; public int Sightings; public string Name; public bool HostOnly; public string Excuse; }
        readonly Dictionary<string, Seen> _seen = new Dictionary<string, Seen>();
        double _clock, _lastNow = double.NaN;
        int _loadedForSeen;

        /// <summary>
        /// Bot report (#323): running looks at the host's units since a load of the host's save was last made for a
        /// one-sided unit (or since the last Reset, e.g. that load's own loading screen).
        /// </summary>
        public int LooksSinceLoad { get; private set; }

        /// <summary>Units that count now.</summary>
        public int Count { get; private set; }
        /// <summary>One-sided now but not for long enough yet.</summary>
        public int Waiting { get; private set; }
        /// <summary>One-sided but excused: never counted.</summary>
        public int Excused { get; private set; }
        /// <summary>The value of the state check's counted key: "0", or the count with up to three names and which copy has each.</summary>
        public string Value { get; private set; } = "0";
        /// <summary>The report-only companion: waiting and excused units ("" when none).</summary>
        public string Note { get; private set; } = "";
        /// <summary>Keys ("host:id" / "here:id") of the units that count now.</summary>
        public List<string> Counted { get; private set; } = new List<string>();

        // ---- soak 2026-12-08 (#744): a unit the host had and has no more. The 4-player soak left a test enemy alive on a
        // joined copy that the host had killed and removed (host in game 59, here 60); nothing live mended it, and the
        // last resort (the host's save) is two loads a session, long spent in a night. A here-only unit that was once
        // matched to one of the host's units is one the host's game ended: the joined copy takes it out of its game too.
        readonly HashSet<string> _hostHad = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>The most ids remembered as matched to a host unit (an area holds a few hundred units).</summary>
        public const int MaxRemembered = 5000;

        /// <summary>This copy's ids of units matched to one of the host's units in the picture just read.</summary>
        public void NoteMatched(IEnumerable<string> localIds)
        {
            foreach (string id in localIds ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrEmpty(id)) continue;
                if (_hostHad.Count >= MaxRemembered && !_hostHad.Contains(id)) _hostHad.Clear();   // bounded: forget all rather than grow
                _hostHad.Add(id);
            }
        }

        /// <summary>
        /// Here-only units that count now (settled, not excused) and that were matched to a host unit before: the host's
        /// game no longer has them. Their ids on this copy.
        /// </summary>
        public List<string> GoneOnHost()
        {
            var ids = new List<string>();
            foreach (string key in Counted)
            {
                if (!key.StartsWith("here:", StringComparison.Ordinal)) continue;
                string id = key.Substring(5);
#if COOP_MUT
                if (Mut.On("onesided_gone_any")) { ids.Add(id); continue; }
#endif
                if (_hostHad.Contains(id)) ids.Add(id);
            }
            return ids;
        }

        /// <summary>"host:id" or "here:id": the unit's key in Counted and in NotFixedBySave.</summary>
        public static string Key(OnesidedUnit u) { return (u.HostOnly ? "host:" : "here:") + u.Id; }

        /// <summary>
        /// #284: keys of units a load of the host's save was already made for (Session.OneSidedNotFixedBySave). Such a
        /// unit, one-sided again, is excused with NotFixedExcuse: another catch-up or save would not mend it either.
        /// </summary>
        public ICollection<string> NotFixedBySave;
        public const string NotFixedExcuse = "still one-sided after loading the host's save";
        /// <summary>Keys excused with NotFixedExcuse in the last look.</summary>
        public List<string> NotFixedNow { get; private set; } = new List<string>();

        /// <summary>
        /// One look. `now` is any steadily rising clock in seconds; `running` is false while the game is paused or
        /// not ticking (the settle time then stands still: a unit made while paused enters the area only on the
        /// next unpaused tick).
        /// </summary>
        public void Observe(double now, bool running, IEnumerable<OnesidedUnit> units)
        {
            int loadedFor = NotFixedBySave != null ? NotFixedBySave.Count : 0;   // #323: count looks since the last load for a unit
            if (loadedFor != _loadedForSeen) { _loadedForSeen = loadedFor; LooksSinceLoad = 0; }
            else if (running) LooksSinceLoad++;
            if (!double.IsNaN(_lastNow) && running && now > _lastNow) _clock += Math.Min(now - _lastNow, MaxStep);
            _lastNow = now;
            var present = new HashSet<string>();
            NotFixedNow = new List<string>();
            foreach (OnesidedUnit u in units ?? Enumerable.Empty<OnesidedUnit>())
            {
                if (u == null || string.IsNullOrEmpty(u.Id)) continue;
                string key = Key(u);
                if (!present.Add(key)) continue;
                string excuse = u.Excuse;
                if (excuse == null && NotFixedBySave != null && NotFixedBySave.Contains(key)) { excuse = NotFixedExcuse; NotFixedNow.Add(key); }
                Seen s;
                if (!_seen.TryGetValue(key, out s)) _seen[key] = s = new Seen { Since = _clock };
                if (running) s.Sightings++;
#if COOP_MUT
                if (Mut.On("onesided_excuse_counted")) excuse = null;
#endif
                s.Name = string.IsNullOrEmpty(u.Name) ? u.Id : u.Name; s.HostOnly = u.HostOnly; s.Excuse = excuse;
                if (excuse != null) { s.Since = _clock; s.Sightings = 0; }   // the settle time starts when the excuse ends
#if COOP_MUT
                if (Mut.On("onesided_no_settle")) if (excuse == null) s.Since = double.MinValue / 4;
#endif
            }
            foreach (string gone in _seen.Keys.Where(k => !present.Contains(k)).ToList()) _seen.Remove(gone);
            Summarize();
        }

        void Summarize()
        {
            var counted = new List<KeyValuePair<string, Seen>>();
            var notes = new List<string>();
            int waiting = 0, excused = 0;
            foreach (var kv in _seen.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                Seen s = kv.Value;
                if (s.Excuse != null) { excused++; notes.Add(Side(s) + " " + s.Name + " (" + s.Excuse + ")"); }
                else if (_clock - s.Since >= SettleSeconds && s.Sightings >= MinSightings) counted.Add(kv);
                else waiting++;
            }
            Count = counted.Count; Waiting = waiting; Excused = excused;
            Counted = counted.Select(kv => kv.Key).ToList();
            Value = Count == 0 ? "0" : Count + " (" + string.Join(", ", counted.Take(NamesShown).Select(kv => Side(kv.Value) + " " + kv.Value.Name).ToArray()) + (Count > NamesShown ? ", ..." : "") + ")";
            Note = (waiting > 0 ? waiting + " not settled yet" : "") + (waiting > 0 && notes.Count > 0 ? "; " : "")
                + string.Join(", ", notes.Take(NamesShown).ToArray()) + (notes.Count > NamesShown ? ", ..." : "");
        }

        static string Side(Seen s) { return s.HostOnly ? "host only:" : "here only:"; }

        /// <summary>No picture of the host's units now (another area, a loading screen, an old snapshot): start afresh.</summary>
        public void Reset()
        {
            _seen.Clear(); _lastNow = double.NaN; LooksSinceLoad = 0; _hostHad.Clear();
            Count = Waiting = Excused = 0; Value = "0"; Note = ""; Counted = new List<string>(); NotFixedNow = new List<string>();
        }

        /// <summary>Looks after the load that AfterSave waits for before it gives its answer.</summary>
        public const int LooksAfterLoad = 2;

        /// <summary>
        /// Bot action "onesided after-save [repaired]" (#323), the answer of the spawn-onesided scenario: did the
        /// freshly made save the client asked for bring back the unit the bot hid on this copy (key "host:" + its id)?
        /// "fail: waiting ..." until a load was made for that unit and LooksAfterLoad looks followed it (a "retry" step
        /// waits on it); then "ok: REPAIRED ..." or "ok: EXCUSED ..." (still one-sided after loading: the save did not
        /// bring it back). With wantRepaired the EXCUSED answer is a fail. unitHere: whether the unit is in the game
        /// on this copy now (null: not known).
        /// </summary>
        public static string AfterSave(string spawnedId, int savesAsked, int maxSaves, ICollection<string> loadedFor, int looksSinceLoad,
            int count, string value, ICollection<string> notFixedNow, string note, bool? unitHere, bool wantRepaired)
        {
            if (string.IsNullOrEmpty(spawnedId)) return "skip: nothing was spawned on this copy";
            string key = "host:" + spawnedId;
            string here = unitHere == null ? "" : unitHere.Value ? "; the unit is in the game on this copy" : "; the unit is NOT in the game on this copy";
            if (loadedFor == null || !loadedFor.Contains(key))
                return "fail: waiting: no load of the host's save was made for " + key + " yet (saves asked for one-sided units: " + savesAsked + " of " + maxSaves
                    + (savesAsked >= maxSaves ? ", none left this session" : "") + "; needs the switch 'onesided' on and automatic loading on)";
            if (looksSinceLoad < LooksAfterLoad)
                return "fail: waiting: the host's save was loaded for " + key + "; " + looksSinceLoad + " of " + LooksAfterLoad + " looks at the host's units since";
#if COOP_MUT
            if (Mut.On("onesided_excused_ok")) wantRepaired = false;
#endif
            if (notFixedNow != null && notFixedNow.Contains(key))
                return (wantRepaired ? "fail: " : "ok: ") + "EXCUSED: the unit was still there after loading the freshly made save (" + note + "); the save did NOT bring it back" + here;
            if (count > 0) return "fail: " + count + " unit(s) on one copy only still counted after the load: " + value + here;
            return "ok: REPAIRED: the freshly made save brought the unit back (" + key + " is on both copies, none counted or excused)" + here;
        }

        /// <summary>
        /// Session's last resort: may the host's save be asked for because a catch-up left one-sided units?
        /// At most `max` times a session and `gapSeconds` apart.
        /// </summary>
        public static bool MaySave(int asked, int max, double now, double lastAskedAt, double gapSeconds)
        {
            return asked < max && now - lastAskedAt >= gapSeconds;
        }
    }
}
