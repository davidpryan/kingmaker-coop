using System;
using System.Collections.Generic;
using System.Text;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The summon-pool hook (src/Game/GameBridge.Poolsync.cs) belongs to the switch "poolsync" (see OwnerPart).</summary>
        static readonly OwnerPart PoolsyncOwners = new OwnerPart(FeatureSwitches.PoolSync, "src/Poolsync.cs")
            .Patches("PoolsyncRegisterPostfix");
    }

    /// <summary>
    /// Game data scan row 4 (switch "poolsync"), free of game types. Level scripts keep units in summon pools: Spawn
    /// (through its spawner's pools) and Summon put each unit they make into one or more pools (SummonPool.Register,
    /// 2.1.7b IL), and later actions act on a whole pool (SummonPoolUnits runs actions on every member, 1,555 uses;
    /// evaluators SummonPoolUnit 2,022 and FirstUnitFromSummonPool 806; conditions count members). With "scriptunits" a
    /// joined copy that did not run the script itself makes the host's unit under the host's id, but that unit joined no
    /// pool there, so a later "turn the whole wave hostile" or "kill the pool" left it out on that copy only.
    /// The host names, with each unit a script made ("script.units"), the pools the unit joined (key "pools"); a joined
    /// copy with the switch on puts a unit it makes for the host into the same pools. A unit its own script made (paired)
    /// joined them by itself. Off: units made for the host join no pool, as before.
    /// Format: "&lt;index&gt;=&lt;guid&gt;+&lt;guid&gt;;..." (index into the list of the same message).
    /// </summary>
    public static class Poolsync
    {
        public const string Key = "pools";
        /// <summary>At most this many pools per unit and characters per value (a unit is rarely in more than two).</summary>
        public const int MaxPerUnit = 8, MaxLength = 4000;

        static bool Guidlike(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 64) return false;
            foreach (char c in s) if (!(char.IsLetterOrDigit(c) || c == '-')) return false;
            return true;
        }

        /// <summary>The value for the message: per unit index, its pools (units with none left out; "" when none has any).</summary>
        public static string Encode(IList<IList<string>> poolsPerUnit)
        {
            var sb = new StringBuilder();
            if (poolsPerUnit == null) return "";
            for (int i = 0; i < poolsPerUnit.Count; i++)
            {
                IList<string> pools = poolsPerUnit[i];
                if (pools == null || pools.Count == 0) continue;
                var part = new StringBuilder();
                int n = 0;
                foreach (string g in pools)
                {
                    if (!Guidlike(g) || n == MaxPerUnit) continue;
                    if (n > 0) part.Append('+');
                    part.Append(g); n++;
                }
                if (n == 0) continue;
                string add = (sb.Length > 0 ? ";" : "") + i + "=" + part;
                if (sb.Length + add.Length > MaxLength) break;
                sb.Append(add);
            }
            return sb.ToString();
        }

        /// <summary>The pools per unit index; nothing usable is skipped (never throws).</summary>
        public static Dictionary<int, List<string>> Decode(string value)
        {
            var result = new Dictionary<int, List<string>>();
            if (string.IsNullOrEmpty(value) || value.Length > MaxLength) return result;
            foreach (string item in value.Split(';'))
            {
                int eq = item.IndexOf('=');
                int index;
                if (eq <= 0 || !int.TryParse(item.Substring(0, eq), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out index) || index > 10000) continue;
                var pools = new List<string>();
                foreach (string g in item.Substring(eq + 1).Split('+'))
                    if (Guidlike(g) && pools.Count < MaxPerUnit && !pools.Contains(g)) pools.Add(g);
                if (pools.Count > 0) result[index] = pools;
            }
            return result;
        }

        /// <summary>True when a joined copy puts a unit it made for the host into the host's pools.</summary>
        public static bool JoinHere(bool joined, bool switchOn, bool madeForHost, int pools) { return joined && switchOn && madeForHost && pools > 0; }
    }
}
