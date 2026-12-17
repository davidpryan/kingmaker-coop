using System;
using System.Collections;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// A set of strings that keeps only the newest <see cref="Capacity"/> (the oldest added goes first). For the tables
    /// that remember ids of things that are gone (loot bags that vanished: soak 2026-12-17 kept 280 of them per copy after
    /// six hours in one area, one per loot step, and nothing ever took one out before the area changed). An id is only
    /// asked about for seconds after it went, so the old ones are never needed. Game-free. Count is there for
    /// ModTables (the soak's table sizes).
    /// </summary>
    public sealed class Recentset : IEnumerable<string>
    {
        public const int DefaultCapacity = 256;
        public readonly int Capacity;
        readonly HashSet<string> _set = new HashSet<string>(StringComparer.Ordinal);
        readonly Queue<string> _order = new Queue<string>();

        public Recentset() : this(DefaultCapacity) { }
        public Recentset(int capacity) { Capacity = Math.Max(1, capacity); }

        public int Count { get { return _set.Count; } }

        /// <summary>Adds <paramref name="id"/> (null and a repeat do nothing); the oldest go once past the capacity.</summary>
        public void Add(string id)
        {
            if (id == null || !_set.Add(id)) return;
            _order.Enqueue(id);
            while (_set.Count > Capacity && _order.Count > 0) _set.Remove(_order.Dequeue());
            // ids taken out by Remove are still queued: drop them when the queue grows far past the set
            if (_order.Count > 2 * Capacity + 16) Compact();
        }

        public bool Contains(string id) { return id != null && _set.Contains(id); }

        public bool Remove(string id) { return id != null && _set.Remove(id); }

        public void Clear() { _set.Clear(); _order.Clear(); }

        void Compact()
        {
            var keep = new Queue<string>();
            foreach (string id in _order) if (_set.Contains(id)) keep.Enqueue(id);
            _order.Clear();
            foreach (string id in keep) _order.Enqueue(id);
        }

        public IEnumerator<string> GetEnumerator() { return _set.GetEnumerator(); }
        IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
    }
}
