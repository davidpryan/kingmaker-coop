namespace KingmakerCoop
{
    /// <summary>
    /// Why the test bot finds no party member by a name on this copy, free of game types (the bot's member actions take only
    /// Player.ControllableCharacters without summons, GameBridge.BotUnit). PC rerun 2026-12-15 (job rerun-round5, q94663c491007)
    /// ch5-dream-party: after the party screen took Amiri out and back in on the host, "C2 move Amiri 2 0" failed with "no party
    /// member 'Amiri'" on C2 although "expect-same party 3" (Player.PartyCharacters) had just agreed on every copy, and triage
    /// called it a fixture missing a member. A member in the party list that is not controllable is out of play on this copy
    /// (Player.AddCharacterToLists takes a unit only when it is in the game and not detached, 2.1.7b IL): a different fault,
    /// so the failure now says which list holds the member and in what state.
    /// </summary>
    public static class Memberwhy
    {
        /// <summary>The words that mark a member in the party list but out of play (TestBot.DeadEnd and triage read them).</summary>
        public const string OutOfPlay = "in this copy's party list but out of play";

        /// <summary>"" when no list here holds a member of that name; else " (...)" to put after "no party member 'X'".</summary>
        public static string Why(string name, bool inParty, bool inReserve, bool inGame, bool detached)
        {
            if (inParty)
            {
                string how = !inGame && detached ? "out of the game (IsInGame false) and detached" : !inGame ? "out of the game (IsInGame false)" : detached ? "detached" : "not controllable for another reason";
                return " (" + name + " is " + OutOfPlay + ": " + how + "; not a fixture fault)";
            }
            if (inReserve) return " (" + name + " is in this copy's reserve, not in the party)";
            return "";
        }
    }
}
