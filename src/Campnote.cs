using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "campnote" (issue #212): camping is the host's, and a joined player was told nothing about it on screen.
    /// This class is the game-free part: the host's answer to a camp request ("camp.answer"), the wording of every
    /// line, what a joined copy knows about the host's camp (camping or not, the camp's phase, when it last heard of
    /// it) and whether an order given meanwhile is refused here. Messages and lines only: who camps does not change.
    /// </summary>
    public sealed class CampNotes
    {
        public const string AnswerTopic = "camp.answer", PhaseTopic = "camp.phase";
        /// <summary>Host: the phase is sent again this often while the camp lasts, so a copy that joined late knows too.</summary>
        public const float HeartbeatSeconds = 5f;
        /// <summary>Client: with no word of the camp for this long it is taken as over (orders are not held for ever).</summary>
        public const float StaleSeconds = 30f;
        public const string StartLine = "The host is setting up camp: the night passes on the host, its save follows";
        public const string EndLine = "Camp is over; loading the host's save";
        public const string EncounterLine = "The host's camp was attacked: the fight is on the host, its save follows";
        public const string OrderLine = "the host is camping: orders wait until the camp is over";
        public const string StaleLine = "no word of the host's camp for a while; taking it as over";

        // ---------------------------------------------------------------- host: the answer to a request

        /// <summary>What the host found when a player asked to camp.</summary>
        public struct Ask
        {
            /// <summary>The host is in its camp already.</summary>
            public bool Camping;
            /// <summary>The same player asked less than a few seconds ago (a marker click and a camp start both ask).</summary>
            public bool Repeat;
            /// <summary>The request names a spot (false: asked with the world map's camp button).</summary>
            public bool HasSpot;
            public bool InCombat;
            /// <summary>The host's game mode when it cannot place a camp in it (a conversation, a cutscene), else "".</summary>
            public string BlockingMode;
        }

        /// <summary>The refusal for a request, or null when the host may go on and place the camp fire.</summary>
        public static string Refusal(Ask a)
        {
            if (a.Camping) return "asked: the host is already camping";
            if (a.Repeat) return null;   // answered a moment ago; nothing more to say
            if (!a.HasSpot) return "asked: the host must press the camp button (world map)";
#if COOP_MUT
            if (!Mut.On("campnote_combat_ok"))
#endif
            if (a.InCombat) return "fail: the party is in combat";
            if (!string.IsNullOrEmpty(a.BlockingMode)) return "fail: the host's game is in " + ModeWords(a.BlockingMode);
            return null;
        }

        // ---------------------------------------------------------------- host: one camp being placed at a time (audit 2026-12-08 F7)

        /// <summary>Host: a camp fire placed for one player counts as "the party is going to camp" for this long, or until the
        /// game is in its camp mode, so a second player's ask in that time does not place a second fire.</summary>
        public const float PlacingSeconds = 15f;
        int _placingBy = -1;
        float _placingAt = -1000f;

        /// <summary>Host: a camp fire was just placed for this player.</summary>
        public void NotePlaced(int player, float now) { _placingBy = player; _placingAt = now; }
        /// <summary>Host: the camp started or was given up; asks are judged afresh.</summary>
        public void ClearPlacing() { _placingBy = -1; _placingAt = -1000f; }
        /// <summary>Host: the player another player's camp fire is being placed for, or -1 when none (the same player asking again
        /// is the usual repeat check's business).</summary>
        public int PlacingFor(int asker, float now)
        {
#if COOP_MUT
            if (Mut.On("camp_two_fires")) return -1;   // twin: a second player's ask places a second camp fire
#endif
            return _placingBy >= 0 && _placingBy != asker && now - _placingAt < PlacingSeconds ? _placingBy : -1;
        }
        /// <summary>The answer to a second player's ask while the first one's camp fire is being placed.</summary>
        public static string AlreadyPlacingRefusal(string firstAsker) { return "asked: the party is already going to camp (asked by " + (string.IsNullOrEmpty(firstAsker) ? "another player" : firstAsker) + ")"; }

        /// <summary>The answer when the request's spot is missing a part or is not a number (#325).</summary>
        public const string BadSpotRefusal = "fail: the camp spot sent was not a position";
        /// <summary>Sync review 2026-12-10: the asker is not in the host's area (still loading, following, or left behind),
        /// so the spot it sent is a position in another area; the host places no fire there.</summary>
        public const string OtherAreaRefusal = "fail: you are not in the host's area yet, so the camp spot is not one there; ask again once you have arrived";

        /// <summary>
        /// Reads a position sent as "x", "y", "z" (invariant culture, as both sides write it). False, with all three 0,
        /// when a part is missing, not a number, or not finite: the caller answers with a refusal instead of throwing
        /// (#325; camp.ask and exit used float.Parse). Game-free so both handlers and the tests share it.
        /// </summary>
        public static bool TryReadPosition(IDictionary<string, string> v, out float x, out float y, out float z)
        {
            x = y = z = 0f;
            float a, b, c;
#if COOP_MUT
            if (Mut.On("campnote_nan_position") && v != null && v.ContainsKey("x") && v.ContainsKey("y") && v.ContainsKey("z") && float.TryParse(v["x"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out x) && float.TryParse(v["y"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out y) && float.TryParse(v["z"], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out z)) return true;
#endif
            if (!Coordinate(v, "x", out a) || !Coordinate(v, "y", out b) || !Coordinate(v, "z", out c)) return false;
            x = a; y = b; z = c;
            return true;
        }

        static bool Coordinate(IDictionary<string, string> v, string key, out float f)
        {
            f = 0f;
            string s;
            return v != null && v.TryGetValue(key, out s) && s != null
                && float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f)
                && !float.IsNaN(f) && !float.IsInfinity(f);
        }

        /// <summary>The answer after the host tried to place the camp fire.</summary>
        public static string Placed(bool auto, bool fireFound, bool areaForbids)
        {
            if (auto && !fireFound) return "fail: no camp can be made there";
            string note = areaForbids ? " (the game says camping is not allowed in this area)" : "";
            return (auto ? "ok: camp fire placed, the party is walking there" : "asked: camp fire placed, the host decides when to camp") + note;
        }

        static string ModeWords(string mode)
        {
            switch (mode)
            {
                case "Dialog": return "a conversation";
                case "Cutscene": case "CutsceneGlobalMap": return "a cutscene";
                case "GlobalMap": return "the world map";
                case "Kingdom": case "KingdomSettlement": return "the kingdom screen";
                case "GameOver": return "game over";
                default: return "mode " + mode;
            }
        }

        /// <summary>Host: the line for the host's player when a request needs them ("" when the game does it by itself).</summary>
        public static string HostLine(string playerName, string result)
        {
            if (result == null || !result.StartsWith("asked: ", StringComparison.Ordinal) || result.IndexOf("already camping", StringComparison.Ordinal) >= 0) return "";
            string who = string.IsNullOrEmpty(playerName) ? "A player" : playerName;
            return who + " asks to camp" + (result.IndexOf("world map", StringComparison.Ordinal) >= 0 ? " (press the camp button)" : " (a camp fire is placed; use it when ready)");
        }

        // ---------------------------------------------------------------- client: the answer on screen

        public static bool IsFailure(string result) { return result != null && result.StartsWith("fail", StringComparison.Ordinal); }

        /// <summary>The asker's screen line for the host's answer, or "" for an empty answer.</summary>
        public static string AnswerLine(string result)
        {
            if (string.IsNullOrEmpty(result)) return "";
            int colon = result.IndexOf(": ", StringComparison.Ordinal);
            string head = colon > 0 ? result.Substring(0, colon) : "", rest = colon > 0 ? result.Substring(colon + 2) : result;
            if (head == "fail") return "no camp - " + rest;
            if (head == "asked") return "camp asked - " + rest;
            return "camp - " + rest;
        }

        /// <summary>The game's RestPhase name in words ("" for one this build does not know or the end).</summary>
        public static string PhaseWords(string phase)
        {
            switch (phase)
            {
                case "Manage": return "choosing roles, rations and hours";
                case "Camp": return "making camp";
                case "Sleep": return "sleeping";
                case "SkipTime": return "waiting";
                default: return "";
            }
        }

        // ---------------------------------------------------------------- client: what is known of the host's camp

        double _heardAt = -1000;
        /// <summary>The host is in its camp, as far as this copy was told (see Active for "and still heard of").</summary>
        public bool Camping { get; private set; }
        /// <summary>The camp's phase as the host named it ("" unknown).</summary>
        public string Phase { get; private set; }
        /// <summary>Orders held back here while the host camped.</summary>
        public int OrdersHeld { get; private set; }
        /// <summary>The newest line this class made for the screen ("" none).</summary>
        public string Last { get; private set; }

        public CampNotes() { Phase = ""; Last = ""; Roles = ""; }

        string Say(string line) { if (!string.IsNullOrEmpty(line)) Last = line; return line; }

        /// <summary>"camp.start" came. Returns the screen line (null when the camp was known already).</summary>
        public string OnStart(double now)
        {
            bool was = Camping;
            Camping = true; _heardAt = now;
            if (was) return null;
            Phase = ""; Roles = "";
            return Say(StartLine);
        }

        /// <summary>"camp.phase" came (also the heartbeat). Returns the screen line when the phase is news, else null.</summary>
        public string OnPhase(string phase, double now)
        {
            phase = phase ?? "";
            if (phase == "Finished") { _heardAt = now; return null; }   // camp.end says the rest
            bool was = Camping; string old = Phase;
            Camping = true; _heardAt = now; Phase = phase;
            string words = PhaseWords(phase);
            if (!was) return Say(words == "" ? StartLine : "The host is camping (" + words + "): its save follows");
            if (phase == old || words == "") return null;
            return Say("The host's camp: " + words);
        }

        /// <summary>"camp.end" came. Returns the screen line (null when no camp was known).</summary>
        public string OnEnd(double now)
        {
            bool was = Camping;
            Camping = false; Phase = ""; _heardAt = now;
            return was ? Say(EndLine) : null;
        }

        /// <summary>"camp.encounter" came: the camp is a fight now; orders are no longer held.</summary>
        public string OnEncounter(double now)
        {
            Camping = false; Phase = ""; _heardAt = now;
            return Say(EncounterLine);
        }

        /// <summary>Every frame on a joined copy: true once when a camp that was not heard of for StaleSeconds is given up.</summary>
        public bool Tick(double now)
        {
            if (!Camping || now - _heardAt <= StaleSeconds) return false;
            Camping = false; Phase = "";
            return true;
        }

        /// <summary>Left the session or not a joined copy: nothing is known.</summary>
        public void Forget() { Camping = false; Phase = ""; _heardAt = -1000; }

        bool _noteCamping; string _notePhase = "", _note = "";
        /// <summary>The words for the light while the host camps, else "". Read every frame on a joined copy (#264): built
        /// again only when Camping or Phase changed, otherwise the same string instance.</summary>
        public string LightNote
        {
            get
            {
                if (Camping == _noteCamping && string.Equals(Phase, _notePhase)) return _note;
                _noteCamping = Camping; _notePhase = Phase;
                if (!Camping) { _note = ""; return _note; }
                string words = PhaseWords(Phase);
                _note = "the host is camping" + (words == "" ? "" : " (" + words + ")");
                return _note;
            }
        }

        /// <summary>
        /// An order on this copy while the host may be camping. True: do not send it, refuse it here (only this
        /// player's own party characters; everything else goes the usual way, and so does everything when switched off).
        /// </summary>
        public bool HoldOrder(bool switchedOn, bool isParty, bool ownCharacter)
        {
            if (!switchedOn || !Camping || !isParty || !ownCharacter) return false;
            OrdersHeld++;
            return true;
        }

        // ---------------------------------------------------------------- host: when to send the phase

        string _sentPhase = "";
        double _sentAt = -1000;

        /// <summary>Host, while its camp is open: true when the phase changed or the heartbeat is due.</summary>
        public bool PhaseDue(string phase, double now)
        {
            phase = phase ?? "";
            if (phase == _sentPhase && now - _sentAt < HeartbeatSeconds) return false;
            _sentPhase = phase; _sentAt = now;
            return true;
        }

        /// <summary>Host: the camp closed; the next camp's first phase is sent at once.</summary>
        public void PhaseReset() { _sentPhase = ""; _sentAt = -1000; _rolesSent = false; }

        // ---------------------------------------------------------------- host: camp jobs for each player (#313)

        public const string RolesTopic = "camp.roles";

        /// <summary>One party member's camp jobs as the host's camp screen settled them.</summary>
        public struct Job
        {
            public string Name;
            public bool Hunter, Cook, Builder, Special;
            /// <summary>The guard watch, counted from 1 (0: not on guard).</summary>
            public int Watch;
        }

        static string Ordinal(int n)
        {
            int t = n % 100;
            if (t >= 11 && t <= 13) return n + "th";
            switch (n % 10) { case 1: return n + "st"; case 2: return n + "nd"; case 3: return n + "rd"; default: return n + "th"; }
        }

        /// <summary>A member's jobs in words ("" for none), e.g. "hunts and guards (2nd watch)".</summary>
        public static string JobWords(Job j)
        {
            var parts = new List<string>();
            if (j.Hunter) parts.Add("hunts");
            if (j.Cook) parts.Add("cooks");
            if (j.Builder) parts.Add("hides the camp");
            if (j.Special) parts.Add("does the camp's special task");
            if (j.Watch > 0) parts.Add("guards (" + Ordinal(j.Watch) + " watch)");
            if (parts.Count == 0) return "";
            if (parts.Count == 1) return parts[0];
            return string.Join(", ", parts.GetRange(0, parts.Count - 1).ToArray()) + " and " + parts[parts.Count - 1];
        }

        /// <summary>
        /// Host: the line for one player about their own party members (<paramref name="mine"/>), or "" when they own none
        /// in the party. Members without a job are named together; the spell note is added when the camp screen spends
        /// healers' spells (CampingState.UseSpells with HasHealers). Which healers' spells are spent is not traced, so
        /// the note speaks of the party's healers, not of this player's.
        /// </summary>
        public static string RolesLine(IList<Job> mine, bool useSpells, bool hasHealers)
        {
            if (mine == null || mine.Count == 0) return "";
            var said = new List<string>(); var idle = new List<string>();
            foreach (Job j in mine)
            {
                string name = string.IsNullOrEmpty(j.Name) ? "?" : j.Name;
                string w = JobWords(j);
                if (w == "") idle.Add(name); else said.Add(name + " " + w);
            }
            if (idle.Count > 0) said.Add(string.Join(", ", idle.ToArray()) + (idle.Count == 1 ? " has no camp job" : " have no camp job"));
            string line = "Camp: " + string.Join("; ", said.ToArray());
            if (useSpells && hasHealers) line += "; the healers' spells will be spent healing the party (yours too, if they heal)";
            return line;
        }

        bool _rolesSent;
        /// <summary>Host, with the camp's phase every frame while its camp is open: true once per camp, when the phase
        /// first leaves the camp screen ("Manage"), i.e. when the host confirmed the jobs. A camp that starts past the
        /// screen (a scripted rest) is reported at its first phase. PhaseReset() starts the next camp.</summary>
        public bool RolesDue(string phase)
        {
            if (_rolesSent || string.IsNullOrEmpty(phase) || phase == "Manage") return false;
            _rolesSent = true;
            return true;
        }

        /// <summary>Client: "camp.roles" came. The screen line, or null for an empty one.</summary>
        public string OnRoles(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            Roles = text;
            return Say(text);
        }

        /// <summary>Client: the newest camp-jobs line from the host ("" none).</summary>
        public string Roles { get; private set; }

        int _phaseValue = int.MinValue; string _phaseName = "";
        /// <summary>Host, every frame while its camp is open (#264): the name of the game's phase (an enum's ToString()
        /// allocates on Mono), made by <paramref name="name"/> only when the value changed.</summary>
        public string PhaseName(int value, Func<int, string> name)
        {
            if (value == _phaseValue) return _phaseName;
            _phaseValue = value; _phaseName = name(value) ?? "";
            return _phaseName;
        }
    }
}
