using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Lesson 1 of docs/sync-lessons.md (gap "lootwin.gone" of src/Topicdrift.cs), game-free. A loot bag that vanished
    /// on the host is announced once ("lootwin.gone"); a joined copy that was elsewhere or loading then kept the bag as a
    /// ghost, and the area's list ("lootwin.bags", asked for on arrival) only ever added bags. Now the joined copy asks
    /// for the list again every <see cref="AskAgainSeconds"/>, and when every part of one list has arrived, a bag here
    /// that is not in the host's list and was not announced since the ask is removed as if the host had said "gone".
    /// </summary>
    public sealed class Lootsweep
    {
        public const double AskAgainSeconds = 60;

        string _area;
        int _parts = -1;
        readonly HashSet<int> _gotParts = new HashSet<int>();
        readonly HashSet<string> _hostIds = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<string> _announced = new HashSet<string>(StringComparer.Ordinal);
        bool _open;
        int _ask;
        public int Sweeps { get; private set; }
        /// <summary>Parts of an older ask that arrived after a newer ask, and were not taken.</summary>
        public int Stale { get; private set; }

        /// <summary>
        /// A list was asked for in this area: what arrives from now on belongs to it. Returns the ask's number, sent with
        /// "lootwin.ask" and echoed by the host in every part (fourth review pass: the list comes on the slow bulk lane,
        /// so a list made for an earlier ask could arrive after a re-ask and remove a bag the host made in between, which
        /// was then announced before this ask and so not counted as announced).
        /// </summary>
        public int Begin(string area)
        {
            _area = area; _parts = -1; _open = true; _ask++;
            _gotParts.Clear(); _hostIds.Clear(); _announced.Clear();
            return _ask;
        }

        /// <summary>A bag the host announced on its own (lootwin.bag): made on the host after the list, so never swept by it.</summary>
        public void NoteAnnounced(string id) { if (_open && !string.IsNullOrEmpty(id)) _announced.Add(id); }

        /// <summary>One part of the host's list. True when this part completed it (then call <see cref="Extra"/> once).</summary>
        /// <param name="ask">The ask number the host echoed; null or "" from a host without it (taken as before).</param>
        public bool Part(string area, int part, int parts, IEnumerable<string> ids, string ask = null)
        {
            if (!_open || area != _area || parts < 1 || part < 1 || part > parts) return false;
#if COOP_MUT
            if (!Mut.On("lootsweep_any_ask"))   // twin: a list for an older ask is taken as the answer to the newest
#endif
            if (!string.IsNullOrEmpty(ask) && ask != _ask.ToString(System.Globalization.CultureInfo.InvariantCulture)) { Stale++; return false; }
            if (_parts != -1 && _parts != parts) { _open = false; return false; }   // two lists crossed: wait for the next ask
            _parts = parts;
            if (ids != null) foreach (string id in ids) if (!string.IsNullOrEmpty(id)) _hostIds.Add(id);
            _gotParts.Add(part);
            return _gotParts.Count == _parts;
        }

        /// <summary>
        /// Once a list is complete: the bags here (ids) that the host does not have and did not announce since the ask.
        /// Closes the list (a second call returns nothing).
        /// </summary>
        public List<string> Extra(IEnumerable<string> here)
        {
            var extra = new List<string>();
#if COOP_MUT
            if (Mut.On("lootsweep_keeps_ghosts")) { _open = false; return extra; }   // twin: the list never removes a bag
#endif
            if (!_open || _parts < 1 || _gotParts.Count != _parts || here == null) return extra;
            _open = false; Sweeps++;
            foreach (string id in here)
                if (!string.IsNullOrEmpty(id) && !_hostIds.Contains(id) && !_announced.Contains(id)) extra.Add(id);
            return extra;
        }

        public void Reset() { _open = false; _area = null; _parts = -1; _gotParts.Clear(); _hostIds.Clear(); _announced.Clear(); }
    }
}
