using System;
#if !COOP_STUBS
using System.Linq;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
#endif

namespace KingmakerCoop
{
    // Part of GameBridge: the "botspeed" part. Test-bot action move-speed (coverage audit: encumbrance and party-wide weight, "party move
    // speed is not compared"): each party member's movement speed as this copy's game computes it, so two copies' lines can be compared.
    public partial class GameBridge
    {
        /// <summary>
        /// move-speed: "ok: speed Name=metres per second (stat feet)" for every party member, then "party min" (the slowest, what a
        /// group move walks at). The words after "min" are what "expect-same min" reads. A weight difference should show as a speed
        /// difference here before it shows as a position difference.
        /// </summary>
        string BotMoveSpeed(string[] w)
        {
            if (w.Length == 0 || w[0] != "move-speed") return null;
#if !COOP_STUBS
            if (!InGame) return "fail: not in a game";
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var parts = new System.Collections.Generic.List<string>();
            double min = double.MaxValue;
            foreach (UnitEntityData u in Game.Instance.Player.Party)
            {
                if (u == null) continue;
                double mps = u.ModifiedSpeedMps;
                if (mps < min) min = mps;
                parts.Add(u.CharacterName.Replace(' ', '_') + "=" + mps.ToString("0.00", inv) + "(" + u.Stats.Speed.ModifiedValue.ToString(inv) + "ft)");
            }
            if (parts.Count == 0) return "fail: no party";
            return "ok: speed " + string.Join(",", parts.ToArray()) + ", min " + min.ToString("0.00", inv);
#else
            return "skip: no game";
#endif
        }
    }
}
