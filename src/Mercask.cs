using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The mercenary request hooks (src/Game/GameBridge.Mercask.cs) belong to the switch "mercask" (see OwnerPart).
        /// The hire hook itself (PlayersCustomCompanionPrefix) stays with the players part: it refuses as before when the switch is off.</summary>
        static readonly OwnerPart MercaskOwners = new OwnerPart(FeatureSwitches.MercAsk, "src/Mercask.cs")
            .Patches("MercCommitPrefix")
            .Files("GameBridge.Mercask.cs");
    }

    /// <summary>
    /// Issue #312, switch "mercask" (opt-in, both copies): a joined player makes a mercenary of their own.
    ///
    /// How the game does it (2.1.7b, read from the IL): the game action CreateCustomCompanion.RunAction (a conversation
    /// answer or cue) checks Player.Money against Player.GetCustomCompanionCost() (CustomCompanionBaseCost x party level
    /// squared) unless ForFree, then calls Player.CreateCustomCompanion(successCallback, xp, importable). That makes a
    /// unit with Game.CreateUnitVacuum(BlueprintRoot.CustomCompanion), gives it the main character's experience and opens
    /// the character window in CharGen mode. The window's "done" (CharacterBuildController.Commit) runs
    /// LevelUpController.Commit: ApplyLevelup replays LevelUpActions (race, gender, portrait, voice, name, alignment,
    /// class, points, feats, spells: the same LevelPlanData a level-up sends), then SetupNewCharacher sets the birthday
    /// and the look (the window's DollState, not in the plan), the starting gear, and puts the new unit in
    /// Player.RemoteCompanions (the reserve, not the active party), then the success callback pays the gold
    /// (SpendMoney) and runs the action's OnCreate list. The game makes a unit the same way without any window in
    /// Player.CreateImportedCompanion (the dungeon's imported companions): vacuum unit, plan, LevelUpController, Commit.
    ///
    /// With "mercask" on both copies:
    /// 1. The hire runs on every copy (the conversation is mirrored). The host decides whose it is: the player who chose
    ///    the conversation answer that led to it (<see cref="Chooser"/>). For a joined player the host does not open its
    ///    own window; it books the hire for that player (<see cref="HireBook"/>, with the game's success callback) and
    ///    sends <see cref="TurnTopic"/>. Otherwise the host makes it as before.
    /// 2. The joined copy that got the turn lets the game open the window (<see cref="ClientSide"/>). On its "done" the
    ///    mod takes the plan, the look and the birthday, closes the window the way the game's own "close" does (nothing
    ///    is made or paid there), and sends <see cref="AskTopic"/> (a tracked request, key <see cref="RequestKey"/>).
    /// 3. The host checks (<see cref="Decide"/>), makes the unit as CreateImportedCompanion does, runs the hire's success
    ///    callback (the gold), hands the unit to the asker and answers (<see cref="AnswerTopic"/>); every copy then gets
    ///    it with the host's save. A refusal changes nothing anywhere; the asker sees why.
    /// Game-free; tests/MercaskTest.cs.
    /// </summary>
    public static class Mercask
    {
        // The game part writes these as literals (wiring check 4 reads topics as literals); MercaskTest checks they agree.
        public const string TurnTopic = "merc.turn", AskTopic = "merc.ask", AnswerTopic = "merc.answer", RequestKey = "mercenary";
        public const string PlayerField = "player", FreeField = "free", NameField = "name", PlanField = "plan", DollField = "doll",
            DayField = "day", MonthField = "month", OkField = "ok", WhyField = "why", UnitField = "unit";

        /// <summary>A booked hire waits this long for the joined player's finished window (character creation takes time).</summary>
        public const double HireSeconds = 30 * 60;
        /// <summary>A joined copy opens the window only within this long after the host's turn message.</summary>
        public const double TurnSeconds = 60;
        /// <summary>How long a joined copy waits for the host's answer (the host makes the unit in one frame; a save may be under way).</summary>
        public const double AnswerSeconds = 30;

        /// <summary>The host's copy: who makes the mercenary. The player whose answer was chosen last in this conversation
        /// (-1: none, the host's own click, or no conversation), when that player is a joined player still here; else the host.</summary>
        public static int Chooser(int lastAnswerFrom, int hostId, Func<int, bool> present)
        {
            if (lastAnswerFrom < 0 || lastAnswerFrom == hostId) return hostId;
            return present != null && present(lastAnswerFrom) ? lastAnswerFrom : hostId;
        }

        /// <summary>The host's copy, with the conversation's speaker (switch "dlgspeaker", -1: no conversation under
        /// that rule): the speaker chose the conversation's real answers, so the speaker makes the mercenary even
        /// when another player ran the plain "continue" that reached the hire (D6 in docs/risks/n-player-edge-cases.md).
        /// A speaker who is not here falls back to the host, as a last chooser does.</summary>
        public static int Chooser(int lastAnswerFrom, int speaker, int hostId, Func<int, bool> present)
        {
            return Chooser(speaker >= 0 ? speaker : lastAnswerFrom, hostId, present);
        }

        // ---------------------------------------------------------------- the host

        public sealed class Hire
        {
            public int Player;
            public double At;
            public bool Free;
            /// <summary>The game's own success callback (gold, OnCreate); null for a hire booked by the bot.</summary>
            public object Callback;
            public int? Xp;
            public bool Importable;
            public bool Expired(double now) { return now - At > HireSeconds; }
        }

        /// <summary>The host's booked hires, one per joined player (a newer one replaces an older).</summary>
        public sealed class HireBook
        {
            readonly Dictionary<int, Hire> _hires = new Dictionary<int, Hire>();
            public int Count { get { return _hires.Count; } }
            public Hire Book(int player, double now, bool free, object callback, int? xp, bool importable)
            {
                var h = new Hire { Player = player, At = now, Free = free, Callback = callback, Xp = xp, Importable = importable };
                _hires[player] = h;
                return h;
            }
            /// <summary>The player's hire still waiting (null: none, or too old, which is then forgotten).</summary>
            public Hire Waiting(int player, double now)
            {
                Hire h;
                if (!_hires.TryGetValue(player, out h)) return null;
                if (h.Expired(now)) { _hires.Remove(player); return null; }
                return h;
            }
            public void Done(int player) { _hires.Remove(player); }
            /// <summary>A hire only booked (no unit made yet) for a player who is no longer in the session is released, so
            /// anyone can hire. A hire already made is a unit, and stays the player's like any of their characters (dualowner
            /// rule, PR 784: the host plays it until they are back). Returns how many were released.</summary>
            public int ReleaseAbsent(Func<int, bool> present)
            {
                var gone = new List<int>();
                foreach (int p in _hires.Keys) if (!present(p)) gone.Add(p);
                foreach (int p in gone) _hires.Remove(p);
                return gone.Count;
            }
            public void Clear() { _hires.Clear(); }
        }

        /// <summary>What the host knows when a request comes.</summary>
        public sealed class Facts
        {
            public bool InGame, InCombat, HostWindowOpen, Busy;
            public bool HireWaiting;
            public bool Free;
            public long Money, Cost;
            public bool PlanRead;
            public int PlanLevel, PlanActions;
            public string Name = "";
        }

        /// <summary>
        /// The host's rules, in order. Null: make it. Otherwise the reason the asker sees. There is no party-size
        /// rule: the game puts a new mercenary in the reserve (RemoteCompanions), not the active party, and has no limit.
        /// </summary>
        public static string Decide(Facts f)
        {
            if (f == null) return "no request";
            if (!f.InGame) return "the host is not in a game (loading or in the menu); try again";
            if (!f.HireWaiting) return "no hire is waiting for you on the host (it comes from a conversation answer you chose, and lasts " + (int)(HireSeconds / 60) + " minutes)";
            if (f.Busy) return "the host is making another mercenary";
            if (f.InCombat) return "the host is in combat";
            if (f.HostWindowOpen) return "the host has a character window open";
            if (!f.PlanRead) return "the choices could not be read on the host";
            if (f.PlanLevel != 1 || f.PlanActions <= 0) return "the choices are not a new character's first level";
            if (string.IsNullOrEmpty((f.Name ?? "").Trim())) return "the new character has no name";
            if (!f.Free && f.Money < f.Cost) return "not enough gold: " + f.Cost + " needed, the party has " + f.Money;
            return null;
        }

        /// <summary>The host, after the game took the plan: whether the made unit is what was asked (null) or why not.</summary>
        public static string Check(int taken, int asked, int levelAfter)
        {
            if (taken != asked) return "the game took " + taken + " of the " + asked + " choices on the host";
            if (levelAfter != 1) return "the new character is level " + levelAfter + " on the host, not 1";
            return null;
        }

        /// <summary>
        /// The bot's "merc-turn [player name] [free]": the name may have spaces ("{client}" becomes "Client bot"); "any"
        /// when none is given. Run A on 0.9.4: the action read w[1] alone, looked for "Client" and lost "free".
        /// </summary>
        public static string TurnName(string[] w, out bool free)
        {
            int n = w == null ? 0 : w.Length;
            free = n > 1 && w[n - 1] == "free";
            int last = free ? n - 2 : n - 1;
            return last >= 1 ? string.Join(" ", w, 1, last) : "any";
        }

        public static Dictionary<string, string> MakeTurn(int player, bool free)
        {
            return new Dictionary<string, string> { { PlayerField, player.ToString(CultureInfo.InvariantCulture) }, { FreeField, free ? "1" : "0" } };
        }

        /// <summary>The host's answer to the asker (with the asker's request fields, so its tracked request ends).</summary>
        public static Dictionary<string, string> MakeAnswer(Dictionary<string, string> ask, string why, string unitId)
        {
            var a = new Dictionary<string, string> { { NameField, Value(ask, NameField) }, { OkField, why == null ? "1" : "0" } };
            foreach (string k in new[] { Hostask.KeyField, Hostask.ReqField, Hostask.EpochField }) if (ask != null && ask.ContainsKey(k)) a[k] = ask[k];
            if (why != null) a[WhyField] = why;
            if (unitId != null) a[UnitField] = unitId;
            return a;
        }

        // ---------------------------------------------------------------- the joined copy

        /// <summary>The joined copy's side: the host's turn, the window it opened, the request out.</summary>
        public sealed class ClientSide
        {
            double _turnAt = double.NegativeInfinity, _openAt = double.NegativeInfinity;
            public bool WindowOpen { get; private set; }
            public bool Asked { get; private set; }
            public string AskedName { get; private set; }

            /// <summary>The host's turn message: true when it is for this player.</summary>
            public bool OnTurn(Dictionary<string, string> v, int localId, double now)
            {
                if (Value(v, PlayerField) != localId.ToString(CultureInfo.InvariantCulture)) return false;
                _turnAt = now;
                return true;
            }

            /// <summary>The game is about to open the hire's window here: allowed once per turn, within TurnSeconds.</summary>
            public bool MayOpen(double now)
            {
                if (now - _turnAt > TurnSeconds || now < _turnAt) return false;
                _turnAt = double.NegativeInfinity;
                WindowOpen = true; _openAt = now;
                return true;
            }

            /// <summary>The window's "done" here: true when it is the hire's window (then it is sent, not made here).</summary>
            public bool TakeCommit(double now)
            {
                if (!WindowOpen || now - _openAt > HireSeconds) { WindowOpen = false; return false; }
                WindowOpen = false;
                return true;
            }

            public void Sent(string name) { Asked = true; AskedName = name ?? ""; }

            /// <summary>The host's answer: the line to show ("" when it is not for this copy's request).</summary>
            public string OnAnswer(Dictionary<string, string> v)
            {
                if (!Asked) return "";
                Asked = false;
                string name = Value(v, NameField);
                if (name.Length == 0) name = AskedName;
                return Value(v, OkField) == "1" ? TakenLine(name) : RefusedLine(name, Value(v, WhyField));
            }

            /// <summary>A load or a new session: nothing is open or out any more.</summary>
            public void Reset() { _turnAt = double.NegativeInfinity; WindowOpen = false; Asked = false; AskedName = ""; }
        }

        // ---------------------------------------------------------------- wording

        public static string WhatLine(string name) { return "your mercenary " + (string.IsNullOrEmpty(name) ? "" : name + " ") + "(the host pays and makes it)"; }
        public static string TakenLine(string name) { return "the host made your mercenary " + name + "; it is yours and reaches you with the host's save"; }
        public static string RefusedLine(string name, string why) { return Hostask.RefusedLine("your mercenary " + name, why); }
        public static string HostTurnLine(string player) { return player + " chose this answer and makes the mercenary on their own copy; the gold is paid here when it is done"; }
        public static string HostMadeLine(string name, string player) { return "mercenary " + name + " made for " + player + " (gold paid here)"; }
        public static string ClientNotYoursLine() { return "the host makes the new mercenary (the host chose this answer); it reaches you with the host's save"; }

        static string Value(Dictionary<string, string> v, string k) { string s; return v != null && v.TryGetValue(k, out s) && s != null ? s : ""; }
    }
}
