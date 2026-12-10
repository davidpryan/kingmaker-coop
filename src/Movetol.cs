using System;

namespace KingmakerCoop
{
    /// <summary>
    /// How far a joined copy lets a unit stand from the host's position before the host's snapshot moves it
    /// (GameBridge.PositionToleranceFor). Game-free, so the choice is tested without the game.
    ///
    /// A unit that is really moving here gets a wider allowance: the host's position is late by half a round trip plus
    /// up to one snapshot interval (a player's own character runs ahead by the whole round trip). A unit standing still
    /// gets the plain 4 m (the state check allows 4.5 m, Session.CloseEnough, a little more, so a unit 4-4.5 m off is
    /// corrected before it is reported).
    ///
    /// PC round h (q940x002 camp-watch, q940x003 rng-gens, 2026-12-10): after the night ambush the host relayed its AI's
    /// attack orders and its auto-pause stopped both games 54 ms later. The joined copy's party had just started to run
    /// from where it stood (it never camps, so it was not at the host's camp spots); a game paused mid-run keeps the
    /// unit's movement agent "really moving", so Ekundayo's wolf kept the moving allowance (4 m plus its speed times
    /// ~0.25 s) for the whole pause and stayed 4.9 m from the host's wolf, beyond the state check's 4.5 m, until the
    /// step's 60 s ran out ("party.AnimalCompanionUnitWolfEkun.pos: host=24.0,33.5 here=20.7,37.1"). While this copy is
    /// paused nothing moves here and the host's paused position is exact, so the standing allowance applies.
    /// Per copy: each joined copy of a 2-4 player table decides for itself.
    /// </summary>
    public static class Movetol
    {
        public enum Kind { Standing, OwnTurn, Moving, OwnMoving }

        /// <summary>Which allowance a unit gets on this copy.</summary>
        /// <param name="client">this copy is a joined copy (the host corrects no one)</param>
        /// <param name="ownUnit">the unit belongs to this copy's player</param>
        /// <param name="ownTurnNow">turn-based: it is this unit's own turn here, which leads the host's</param>
        /// <param name="reallyMoving">the game's movement agent says the unit is moving</param>
        /// <param name="paused">this copy's game is paused</param>
        public static Kind Pick(bool client, bool ownUnit, bool ownTurnNow, bool reallyMoving, bool paused)
        {
            if (!client) return Kind.Standing;
            if (ownUnit && ownTurnNow) return Kind.OwnTurn;
            if (!reallyMoving || paused) return Kind.Standing;   // round h: a pause freezes a running unit with its agent still "moving"
            return ownUnit ? Kind.OwnMoving : Kind.Moving;
        }

        /// <summary>The moving allowance in metres: standing plus the speed times the lead, at most cap.</summary>
        public static float MovingMetres(bool own, float speedMps, double roundTripSeconds, float standing, float cap, float ownLeadSeconds, float snapshotSeconds)
        {
            double rtt = double.IsNaN(roundTripSeconds) || roundTripSeconds < 0 ? 0 : roundTripSeconds;
            double lead = own ? Math.Max(ownLeadSeconds, rtt + snapshotSeconds) : rtt / 2 + snapshotSeconds;
            return Math.Min(cap, standing + Math.Max(0f, speedMps) * (float)lead);
        }

        /// <summary>The allowance in metres for a kind (the game layer's constants passed in).</summary>
        public static float Metres(Kind kind, float speedMps, double roundTripSeconds, float standing, float cap, float ownLeadSeconds, float snapshotSeconds)
        {
            switch (kind)
            {
                case Kind.OwnTurn: return cap;
                case Kind.Moving: return MovingMetres(false, speedMps, roundTripSeconds, standing, cap, ownLeadSeconds, snapshotSeconds);
                case Kind.OwnMoving: return MovingMetres(true, speedMps, roundTripSeconds, standing, cap, ownLeadSeconds, snapshotSeconds);
                default: return standing;
            }
        }
    }
}
