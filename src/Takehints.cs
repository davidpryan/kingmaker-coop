using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Host: the containers clients said they took items from (n-edge E8, E9). Free of game types.
    ///
    /// A client that moves items (or coins) out of a container into the party inventory sends "stash.from" (container
    /// id, item blueprint, count) at once; its pick-up (MsgType.LootTake) follows on the next belongings tick and is
    /// carried out by IGame.TakeLoot / TakeGold. Those take the noted items from the named container only and refuse
    /// what it no longer holds, instead of taking the same kind from another pile nearby.
    /// - E9: a note is the sending player's own. Before, notes were kept per item only, so when Ann and Bo took the same
    ///   kind of item from different containers, Ann's pick-up used (and used up) Bo's note: the take came from Bo's
    ///   container, the refusal and the refused count went against the other player's take.
    /// - E8: coins are noted like items (the client's "stash.from" names the coin blueprint; the game adds coins to the
    ///   party's money, not to the inventory) and the host's TakeGold uses them. Before, it took coins from any body
    ///   or container in the area: two players taking the same body's 50 coins made the host take 50 from a body
    ///   nobody had opened.
    /// Without a note (an older client, a pick-up that is not a container move) the old way applies: any pile in the area.
    /// </summary>
    public sealed class Takehints
    {
        public const double Seconds = 6;   // a note is used this long after it arrived
        public const int MaxCount = 10000;

        sealed class Hint { public int Player; public string Item, From; public int Left; public double Until; }

        /// <summary>What one note covers in a take: up to Want items from container From.</summary>
        public struct Claim { public string From; public int Want; }

        readonly List<Hint> _hints = new List<Hint>();

        /// <summary>Notes waiting (expired ones included until the next Take or Drop).</summary>
        public int Count { get { return _hints.Count; } }

        /// <summary>A player's "stash.from": n of this item came out of container <paramref name="from"/>. False (and nothing noted) for a message without a usable count (an older sender).</summary>
        public bool Note(int player, string item, string from, int n, double now)
        {
            if (string.IsNullOrEmpty(item) || string.IsNullOrEmpty(from) || n <= 0 || n > MaxCount) return false;
            _hints.Add(new Hint { Player = player, Item = item, From = from, Left = n, Until = now + Seconds });
            return true;
        }

        /// <summary>Forgets every note (another area, the session ended).</summary>
        public void Clear() { _hints.Clear(); }

        /// <summary>Forgets expired and used-up notes.</summary>
        public void Drop(double now) { _hints.RemoveAll(h => h.Until < now || h.Left <= 0); }

        /// <summary>
        /// The part of <paramref name="player"/>'s take of <paramref name="count"/> (of any of <paramref name="items"/>)
        /// that their own notes cover, oldest note first; each claim is used up from its note. A note whose container
        /// <paramref name="known"/> rejects (the host does not know it) is skipped and kept: those items are looked for
        /// the old way. Other players' notes are never used. The sum of the claims' Want is at most count.
        /// </summary>
        public List<Claim> Take(int player, ICollection<string> items, long count, double now, Func<string, bool> known)
        {
            Drop(now);
            var claims = new List<Claim>();
            long covered = 0;
            foreach (Hint h in _hints)
            {
                if (covered >= count) break;
#if COOP_MUT
                if (!Mut.On("takehints_any_player"))   // twin: the notes of every player are used (E9 before its fix)
#endif
                if (h.Player != player) continue;
                if (!items.Contains(h.Item)) continue;
                if (known != null && !known(h.From)) continue;
                int want = (int)Math.Min(h.Left, count - covered);
                claims.Add(new Claim { From = h.From, Want = want });
                covered += want; h.Left -= want;
            }
            _hints.RemoveAll(h => h.Left <= 0);
            return claims;
        }

        /// <summary>The key of a "took it from this container first" note that holds no count: per player and item (n-edge E9).</summary>
        public static string Key(int player, string item) { return player.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + item; }
    }
}
