// n-edge C2 (docs/risks/n-player-edge-cases.md): each recipient of a save has its own place in it. The host used to
// read one piece and hand it to every recipient at once, so the next piece waited for the slowest recipient's lane and
// every player got the save at the slowest one's speed. Now each recipient moves through the same source (a file, or
// the parts payload in memory) at its own lane's pace; SaveEnd goes to each one when it has every piece. Game-free.
using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>Host: where each recipient stands in the save being sent: SaveBegin due, so many bytes sent, or done (SaveEnd sent).</summary>
    public sealed class Savecursors
    {
        public enum Step { None, Begin, Piece, End }

        const long BeginDue = -1;
        readonly Dictionary<int, long> _at = new Dictionary<int, long>();
        readonly HashSet<int> _ended = new HashSet<int>();
        readonly int _pieceBytes;

        public Savecursors(int pieceBytes) { _pieceBytes = Math.Max(1, pieceBytes); }

        /// <summary>Bytes of the source to send (the file, or the parts payload).</summary>
        public long Size { get; private set; }
        /// <summary>The source could not be read to the end: every recipient gets SaveEnd next (its size check then rejects the short file).</summary>
        public bool Cut { get; set; }

        /// <summary>A new save for these players; each starts with SaveBegin due.</summary>
        public void Start(IEnumerable<int> ids, long size)
        {
            Clear();
            foreach (int id in ids) _at[id] = BeginDue;
            Size = Math.Max(0, size);
        }

        /// <summary>The size became known later (the parts were made off the main thread); only before anyone has begun.</summary>
        public void SetSize(long size) { if (_at.Values.All(a => a == BeginDue)) Size = Math.Max(0, size); }

        public void Clear() { _at.Clear(); _ended.Clear(); Size = 0; Cut = false; }

        /// <summary>A recipient who left: nothing more of this save goes to them (a new connection of the seat would get pieces without SaveBegin).</summary>
        public void Forget(int id) { _at.Remove(id); _ended.Remove(id); }

        public bool Has(int id) { return _at.ContainsKey(id); }
        /// <summary>Something of the save is still due to this recipient (SaveBegin, a piece or SaveEnd).</summary>
        public bool Going(int id) { return _at.ContainsKey(id) && !_ended.Contains(id); }
        public bool Begun(int id) { long at; return _at.TryGetValue(id, out at) && at != BeginDue; }
        public bool Ended(int id) { return _ended.Contains(id); }
        /// <summary>Bytes of the source sent to this recipient (0 before SaveBegin, or for someone not in this save).</summary>
        public long Offset(int id) { long at; return _at.TryGetValue(id, out at) && at > 0 ? at : 0; }
        public IEnumerable<int> Ids { get { return _at.Keys; } }

        /// <summary>What goes to this recipient next; for a piece, from where in the source and how many bytes.</summary>
        public Step Next(int id, out long offset, out int count)
        {
            offset = 0; count = 0;
            long at;
            if (!_at.TryGetValue(id, out at) || _ended.Contains(id)) return Step.None;
            if (at == BeginDue) return Step.Begin;
            if (Cut || at >= Size) return Step.End;
            offset = at; count = (int)Math.Min(_pieceBytes, Size - at);
            return Step.Piece;
        }

        /// <summary>That step went out to this recipient.</summary>
        public void Sent(int id, Step step, int count)
        {
            long at;
            if (!_at.TryGetValue(id, out at) || _ended.Contains(id)) return;
            if (step == Step.Begin && at == BeginDue) _at[id] = 0;
            else if (step == Step.Piece && at != BeginDue) _at[id] = at + Math.Max(0, count);
            else if (step == Step.End) _ended.Add(id);
        }

        /// <summary>No piece of the source is still due to anyone in this save (the source may be closed).</summary>
        public bool SourceDone { get { return Cut || _at.Where(kv => !_ended.Contains(kv.Key)).All(kv => kv.Value >= Size); } }
    }
}
