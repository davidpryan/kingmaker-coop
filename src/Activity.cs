using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    // Thread "activity" (issue #55, step 1): what a player's game is doing that the other copies cannot see.
    //
    // A full-screen window (inventory, character sheet, level-up, vendor, rest camp, save/load, ...) or the Esc menu
    // stops that copy's world (the game's FullScreenUi and EscMode modes run neither the game clock nor unit
    // movement) without counting as a pause, so the other copies keep running and see nothing happen there. Each copy
    // now puts a short code for it on its keep-alive ("act"), at once when it changes; the others show it on the
    // light and once on screen. Older builds ignore the value. #251: a joined copy pauses while the host's world is stopped (Session.MenuPauseTick).
    // No game, Unity or Steam types here (the game layer turns the game's own window kinds into these codes).
    public static class Activity
    {
        public const string None = "", Away = "away", Esc = "esc", Window = "window";
        /// <summary>#268: that copy is in the kingdom or a settlement screen (the game's Kingdom and KingdomSettlement modes,
        /// in their own areas). The game clock does not run there (TimeController.Tick adds time only in Default and Cutscene).</summary>
        public const string Kingdom = "kingdom";
        /// <summary>#215: that copy shows the game's game-over screen. GameOver = the party was defeated; the others name another reason.</summary>
        public const string GameOver = "gameover", GameOverMain = "gameover-main", GameOverKingdom = "gameover-kingdom", GameOverQuest = "gameover-quest", GameOverOther = "gameover-other";
        /// <summary>The story's own end: the Epilogues conversation's finish actions run GameOver with the reason Won (blueprint
        /// dump 2026-12-08; GameOverReasonType.Won = 4, read from the 2.1.7b assembly). Before this code it was "gameover-other",
        /// which a joined copy does not copy (src/Showgameover.cs), so player 2 could be left in the last scene.</summary>
        public const string GameOverWon = "gameover-won";

        static readonly Dictionary<string, string> Words = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "inventory", "in the inventory" }, { "character", "in the character sheet" }, { "spellbook", "in the spellbook" },
            { "journal", "in the journal" }, { "map", "on the local map" }, { "levelup", "in level-up" }, { "saveload", "in the save/load screen" },
            { "rest", "in the rest camp" }, { "vendor", "trading with a vendor" }, { "settings", "in the settings" }, { Esc, "in the Esc menu" },
            { Window, "in a full-screen window" }, { "credits", "watching the credits" }, { "tutorial", "reading a tutorial window" }, { "combatlog", "reading the combat log" },
            { Away, "not in the game's window (alt-tabbed)" }, { Kingdom, "managing the kingdom" },
            { GameOver, "on the game-over screen (the party was defeated)" }, { GameOverMain, "on the game-over screen (a character the story needs has died)" },
            { GameOverKingdom, "on the game-over screen (the kingdom has fallen)" }, { GameOverQuest, "on the game-over screen (a quest the story needs has failed)" },
            { GameOverOther, "on the game's end screen" }, { GameOverWon, "on the game's end screen (the story is over: the epilogue has ended)" },
        };

        /// <summary>A code as sent: one of the known codes, else "" (unknown codes from newer builds are shown as a window).</summary>
        public static string Clean(string code)
        {
            if (string.IsNullOrEmpty(code)) return None;
            if (Words.ContainsKey(code)) return code;
            return code.Length <= 24 ? Window : None;
        }

        /// <summary>"in the inventory" ("" for none).</summary>
        public static string Describe(string code)
        {
            string w;
            code = Clean(code);
            return code == None ? "" : Words.TryGetValue(code, out w) ? w : Words[Window];
        }

        /// <summary>#215: true for the game-over codes. They are shown at once, not after the usual wait.</summary>
        public static bool IsGameOver(string code)
        {
            code = Clean(code);
            return code == GameOver || code.StartsWith(GameOver + "-", StringComparison.Ordinal);
        }

        /// <summary>The game's game-over reason (its enum name; null or "" when it gives none) as a code.</summary>
        public static string FromGameOverReason(string reason)
        {
            switch (reason ?? "")
            {
                case "": case "PartyIsDefeated": return GameOver;
                case "EssentialUnitIsDead": return GameOverMain;
                case "KingdomIsDestroyed": return GameOverKingdom;
                case "QuestFailed": return GameOverQuest;
                case "Won": return GameOverWon;
                default: return GameOverOther;
            }
        }

        /// <summary>True when that copy's world stands still (a window or the Esc menu; not merely out of focus).</summary>
        public static bool StopsWorld(string code)
        {
            code = Clean(code);
#if COOP_MUT
            if (Mut.On("activity_away_stops")) return code != None;
#endif
            return code != None && code != Away;
        }

        /// <summary>
        /// #251: true when player 2's game pauses with the host's: a window or the Esc menu. Not out of focus (the host's
        /// game runs on in the background) and not the game-over screen (player 2's copy plays on there by design).
        /// </summary>
        public static bool PausesClient(string code)
        {
#if COOP_MUT
            if (Mut.On("activity_gameover_pauses")) return StopsWorld(code);
#endif
            return StopsWorld(code) && !IsGameOver(code);
        }

        /// <summary>#251: the line when player 2's game pauses with the host's window.</summary>
        public static string MenuPauseLine(string code)
        {
            string d = Describe(code);
            return "Paused: the host is " + (d == "" ? "in a menu" : d) + ". Your game unpauses when they " + (Clean(code) == Kingdom ? "are back" : "close it") + " (press Space to play on now).";   // #268: the kingdom screens are left, not closed
        }

        /// <summary>The client's light text after "the host is ...": "the host is in the inventory (its game is stopped)".</summary>
        public static string HostLine(string code)
        {
            string d = Describe(code);
            if (d == "") return "";
            if (Clean(code) == GameOverWon) return "the host is " + d + "; the game is finished";
            if (IsGameOver(code)) return "the host is " + d + "; waiting for them to load a save";
            return "the host is " + d + (StopsWorld(code) ? " (its game is stopped)" : "");
        }

        /// <summary>The on-screen line for player 2.</summary>
        public static string HostNotice(string code) { return HostNotice(code, false); }

        /// <summary>#532: <paramref name="gameOverShown"/>: this copy ends its game with the host's (switch "showgameover"), so it does not play on.</summary>
        public static string HostNotice(string code, bool gameOverShown)
        {
            string d = Describe(code);
            if (d == "") return "";
            if (Clean(code) == GameOverWon) return gameOverShown ? "The host is " + d + ". Your game ends with it: the story is finished for the whole table."
                : "The host is " + d + ". Your copy plays on by design (switch 'showgameover' is off).";
            if (IsGameOver(code)) return gameOverShown ? "The host is " + d + ". Your game ends with it: wait for the host to load a save (yours follows)."
                : "The host is " + d + ". Your copy plays on by design: wait for the host to load a save (yours follows).";
            if (Clean(code) == Kingdom) return "The host is managing the kingdom (only the host changes it). Its changes reach you when the host is back, with at most one loading screen.";   // #268
            return StopsWorld(code) ? "The host is " + d + ": their game is stopped until they close it (nothing moves there meanwhile)."
                : "The host is " + d + ".";
        }

        /// <summary>
        /// The bot's "expect-host-activity &lt;code|none|none-or-away&gt;": "ok: ..." or "fail: ...". "none" is the host in
        /// the game with its window focused. "none-or-away" also passes when the host's window merely lacks focus, as
        /// it always does for one of two copies on one machine; a window or the Esc menu (which stop the host's world)
        /// still fail it, so it hides nothing the scenario is about. "gameover" passes for every game-over reason (#215).
        /// </summary>
        public static string ExpectHost(string want, string actual)
        {
            want = want ?? ""; actual = actual ?? "";
            if (want == "none") want = None;
            if (want == "none-or-away")
            {
                if (actual == None) return "ok: the host is in the game";
                if (actual == Away) return "ok: the host is in the game, its window not focused ('away' is accepted here)";
                return "fail: the host's activity is '" + actual + "', not none or away";
            }
            if (want == GameOver && actual != want && IsGameOver(actual)) return "ok: the host is " + Describe(actual) + " ('" + actual + "' counts as gameover)";
            return actual == want ? "ok: the host is " + (want == None ? "in the game" : Describe(want)) : "fail: the host's activity is '" + actual + "', not '" + want + "'";
        }

        // U4 (docs/risks/n-player-edge-cases.md): the host relays every joined player's code to all joined copies as
        // records of type "act" (key: the player's id, payload: the code; the record stream sends only what changed), so
        // a third player's copy knows that P2 is in the inventory. The host's own code still travels on its keep-alive.

        /// <summary>U4: the record type of the relayed activity codes.</summary>
        public const string RecordType = "act";

        /// <summary>U4, host: the records for the players' codes (id -> code); none for a player with nothing open.</summary>
        public static List<KeyValuePair<string, string>> Rows(IEnumerable<KeyValuePair<int, string>> codes)
        {
            var rows = new List<KeyValuePair<string, string>>();
            foreach (KeyValuePair<int, string> kv in codes)
            {
                string code = Clean(kv.Value);
                if (code != None) rows.Add(new KeyValuePair<string, string>(kv.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), code));
            }
            return rows;
        }

        /// <summary>U4, joined copy: a player's code from the host's "act" records ("" none or unknown).</summary>
        public static string FromRows(IDictionary<string, string> records, int playerId)
        {
            string code;
            if (records == null || !records.TryGetValue(playerId.ToString(System.Globalization.CultureInfo.InvariantCulture), out code)) return None;
            return Clean(code);
        }

        /// <summary>U4: what a copy knows of a player's activity. The host: from that player's keep-alive (playerCodes; its own is not here).
        /// A joined copy: its own, the host's (keep-alive), and any other player's from the host's records.</summary>
        public static string Known(bool isHost, int playerId, int localId, int hostId, string localCode, string hostCode, IDictionary<string, string> hostRecords, IDictionary<int, string> playerCodes)
        {
            string code;
            if (isHost) return playerCodes != null && playerCodes.TryGetValue(playerId, out code) ? Clean(code) : None;   // as before U4 (the host's own is LocalActivity)
            if (playerId == localId) return Clean(localCode);
            if (playerId == hostId) return Clean(hostCode);
            return FromRows(hostRecords, playerId);
        }

        /// <summary>The game's full-screen window kind (its enum name) as a code.</summary>
        public static string FromWindowKind(string kind)
        {
            switch (kind ?? "")
            {
                case "EscapeMenu": return Esc;
                case "SaveLoad": return "saveload";
                case "LevelUp": return "levelup";
                case "RestCamp": return "rest";
                case "Inventory": return "inventory";
                case "ChracterScreen": case "CharacterScreen": return "character";
                case "SpellBook": return "spellbook";
                case "Journal": return "journal";
                case "LocalMap": return "map";
                case "Vendor": return "vendor";
                case "Settings": return "settings";
                case "Credits": return "credits";
                case "Tutorial": return "tutorial";
                case "CombatLogDescription": return "combatlog";
                default: return Window;
            }
        }
    }
}
