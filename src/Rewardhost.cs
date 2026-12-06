using System.Collections.Generic;
using System.Linq;
using KingmakerCoop.Net;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The reward hooks (src/Game/GameBridge.Rewardhost.cs) belong to the switch "rewardhost" (see OwnerPart).</summary>
        static readonly OwnerPart RewardhostOwners = new OwnerPart(FeatureSwitches.RewardHost, "src/Rewardhost.cs")
            .Patches("RewardListPrefix", "RewardListPostfix");
    }

    /// <summary>
    /// Thread "reward" (issue #538, switch "rewardhost", on by default), free of game types. A conversation's or a level script's own
    /// rewards (ItemGive, ItemGiveToUnit, ItemSwitch, AddPremiumReward, coins given by a script) run on every copy: the
    /// joined copy plays the host's conversation and runs the same action lists (docs/research/scripted-actions.md). The
    /// party's belongings are the host's totals, so the joined copy's own run of the reward only matches what the host's
    /// totals bring a moment later. What doubled it: the joined copy's belongings tick took every gain it saw since its
    /// last look for a pick-up made here and asked the host to take the same from its own loot (loot.take). The host then
    /// took matching items and coins out of any container or body in the area, on top of the reward it had already got
    /// itself: the reward counted twice on the host (and so, through the totals, on every copy), and the container lost
    /// what it held. Reproduced against the fake game (tests/RewardhostTest.cs); not yet seen in the game.
    ///
    /// Now the joined copy notes what an action list added to the party's belongings (the game part measures the party
    /// inventory and gold around the outermost ActionList.Run, out of combat) and leaves that out of its next pick-up
    /// report. The gain is still kept for the usual few seconds, so it does not flicker away before the host's totals
    /// show it. Experience is not affected: a joined copy never reports experience to the host (party.xp and the totals
    /// only flow from the host). Party rest (FakePartyRest) is copied from the host's rest as before.
    /// </summary>
    public static class Rewardhost
    {
        /// <summary>A gain of more than this per item kind or in gold from one action list is not believed (a reload, a
        /// whole inventory swapped in): it is reported as before.</summary>
        public const int MaxItems = 10000;
        public const long MaxGold = 1000000;

        /// <summary>What <paramref name="after"/> holds more of than <paramref name="before"/> (items and gold; experience
        /// is left out); null when nothing was gained or either is missing.</summary>
        public static InventoryState Gained(InventoryState before, InventoryState after)
        {
            if (before == null || after == null) return null;
            var g = new InventoryState { Xp = 0 };
            foreach (var kv in after.Items)
            {
                int was;
                before.Items.TryGetValue(kv.Key, out was);
                int more = kv.Value - was;
                if (more > 0 && more <= MaxItems) g.Items[kv.Key] = more;
            }
            long gold = after.Gold - before.Gold;
            if (gold > 0 && gold <= MaxGold) g.Gold = gold;
            return g.Items.Count == 0 && g.Gold == 0 ? null : g;
        }

        /// <summary>Adds <paramref name="more"/> to <paramref name="into"/>.</summary>
        public static void Add(InventoryState into, InventoryState more)
        {
            if (into == null || more == null) return;
            foreach (var kv in more.Items)
            {
                int n;
                into.Items.TryGetValue(kv.Key, out n);
                into.Items[kv.Key] = n + kv.Value;
            }
            into.Gold += more.Gold;
        }

        /// <summary>
        /// Takes the scripted gains out of a pick-up report (in place): what is left is what was really picked up here.
        /// Says how many items and how much gold were left out.
        /// </summary>
        public static void Discount(InventoryState picked, InventoryState scripted, out int items, out long gold)
        {
            items = 0; gold = 0;
            if (picked == null || scripted == null) return;
            foreach (var kv in scripted.Items)
            {
                int seen;
                if (!picked.Items.TryGetValue(kv.Key, out seen)) continue;
                int off = System.Math.Min(seen, kv.Value);
                items += off;
                if (seen - off > 0) picked.Items[kv.Key] = seen - off; else picked.Items.Remove(kv.Key);
            }
            if (picked.Gold > 0 && scripted.Gold > 0)
            {
                gold = System.Math.Min(picked.Gold, scripted.Gold);
                picked.Gold -= gold;
            }
        }

        /// <summary>"3 x guid, gold 50" for the log.</summary>
        public static string Describe(InventoryState s)
        {
            if (s == null) return "nothing";
            var parts = s.Items.OrderBy(kv => kv.Key, System.StringComparer.Ordinal).Select(kv => kv.Value + " x " + kv.Key).ToList();
            if (s.Gold > 0) parts.Add("gold " + s.Gold);
            return parts.Count == 0 ? "nothing" : string.Join(", ", parts.ToArray());
        }
    }

    /// <summary>A joined copy's scripted gains since its last belongings tick, and the counters the bot reads.</summary>
    public sealed class RewardBook
    {
        InventoryState _pending;
        double _pendingAt;
        /// <summary>Gains older than this are dropped unused (the belongings tick did not run meanwhile: loading, another area).</summary>
        public const double MaxAgeSeconds = 5;
        /// <summary>Action lists that added something here; items and gold left out of pick-up reports.</summary>
        public int Noted, ItemsKept, Reports;
        public long GoldKept;

        public void Note(InventoryState gained, double now)
        {
            if (gained == null) return;
            if (_pending == null) _pending = new InventoryState();
            _pendingAt = now;
            Rewardhost.Add(_pending, gained);
            Noted++;
        }

        /// <summary>The gains noted since the last call (null when none, or when the last was noted more than
        /// <see cref="MaxAgeSeconds"/> ago); the book is empty afterwards.</summary>
        public InventoryState Take(double now)
        {
            InventoryState p = _pending;
            _pending = null;
            return p != null && now - _pendingAt <= MaxAgeSeconds ? p : null;
        }

        public void Kept(int items, long gold)
        {
            ItemsKept += items; GoldKept += gold;
            if (items > 0 || gold > 0) Reports++;
        }

        public void Reset() { _pending = null; Noted = 0; ItemsKept = 0; GoldKept = 0; Reports = 0; }

        public string Line()
        {
            return "scripted gains " + Noted + ", left out of pick-up reports: " + ItemsKept + " item(s), gold " + GoldKept + " (in " + Reports + " report(s))";
        }
    }
}
