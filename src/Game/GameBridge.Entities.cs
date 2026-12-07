using System;
using Kingmaker.EntitySystem.Entities;

namespace KingmakerCoop
{
    // Part of GameBridge: the "entities" part (step S1 of docs/research/players-architecture.md; src/Entities.cs holds the
    // table, Session reads ownership, summons and authority from it). The game is touched only to turn a party member's
    // name into its host id. The made-up summons below are ids only: no unit is created, so the scenario checks the
    // table's rules with the real party, a real drop and a real rejoin, not the game's summon spell.
    //
    // Bot actions:
    //   owners [member]                     the table's counts, the party digest, and the member's row (owner, authority, summoner, epoch)
    //   owners-summon <member> <tag>        notes the made-up summon "coop-test-<tag>" of the member, and "coop-test-<tag>-pup" of that summon
    //   owners-expect <member|tag> mine|host|player   fails unless that party member (or made-up summon "coop-test-<tag>") is
    //                                       this copy's, the host's, or a joined player's (owner and authority both)
    public partial class GameBridge
    {
        #region entities
#if !COOP_STUBS
        string BotEntities(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "owners" && w[0] != "owners-summon" && w[0] != "owners-expect")) return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            if (w[0] == "owners")
            {
                string text = "ok: " + session.EntitySummary() + " party: " + session.EntityDigest();
                if (w.Length > 1)
                {
                    string id = EntitiesUnitId(w[1]);
                    if (id == null) return "fail: no party member " + w[1];
                    text += " " + session.EntityRow(id);
                }
                return text;
            }
            if (w[0] == "owners-summon")
            {
                if (w.Length < 3) return "fail: owners-summon <member> <tag>";
                string summoner = EntitiesUnitId(w[1]);
                if (summoner == null) return "fail: no party member " + w[1];
                if (!FeatureSwitches.On(FeatureSwitches.SummonOwner)) return "skip: switch summonowner is off here";
                string summon = "coop-test-" + w[2], pup = summon + "-pup";
                session.NoteSummoner(summon, summoner);
                session.NoteSummoner(pup, summon);
                return "ok: " + session.EntityRow(summon) + " ; " + session.EntityRow(pup);
            }
            // owners-expect
            if (w.Length < 3 || (w[2] != "mine" && w[2] != "host" && w[2] != "player")) return "fail: owners-expect <member|tag> mine|host|player";
            string unit = EntitiesUnitId(w[1]) ?? "coop-test-" + w[1];
            int owner = session.OwnerOf(unit), authority = session.AuthorityOf(unit);
            bool good = w[2] == "player" ? owner != Session.HostId && authority == owner
                : owner == (w[2] == "mine" ? session.LocalId : Session.HostId) && authority == owner;
            string row = session.EntityRow(unit);
            return good ? "ok: " + row : "fail: expected " + w[2] + ": " + row;
        }

        /// <summary>The host id of the party member a bot line names (name or index), or null.</summary>
        string EntitiesUnitId(string which)
        {
            UnitEntityData unit = BotUnit(which);
            return unit != null ? HostId(unit) : null;
        }
#else
        string BotEntities(string[] w, Session session) { return null; }
#endif
        #endregion
    }
}
