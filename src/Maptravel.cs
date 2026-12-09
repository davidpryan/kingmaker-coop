using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "maptravel" (issue #149): travel on the world map is the host's, and a joined player saw nothing of it.
    /// This class is the game-free part: when the host sends "map.state" (travelling or not, where to, where its
    /// marker is), what a joined copy knows from it, the lines for the screen and the light, and which map clicks are
    /// refused while the host's party is already travelling. Display and refusals only: who travels does not change.
    /// </summary>
    public sealed class MapTravelNotes
    {
        public const string Topic = "map.state";
        /// <summary>Host: while travelling, the marker's place is sent this often.</summary>
        public const float MovingSeconds = 0.5f;
        /// <summary>Client: with no word of the journey for this long it is taken as over.</summary>
        public const float StaleSeconds = 10f;
        public const string StaleLine = "no word of the host's journey for a while; taking it as over";

        /// <summary>The asker's line and the host's answer for a click that would turn a travelling party round.</summary>
        public static string AlreadyTravelling(string to)
        {
            return "the party is already travelling" + (string.IsNullOrEmpty(to) ? "" : " to " + to) + "; stop the journey first";
        }

        /// <summary>True for the requests that start a journey (a location, a direction, a road marker, a point); stopping,
        /// resuming, entering and the rest are never refused for "already travelling".</summary>
        public static bool StartsJourney(string kind)
        {
            return kind == "location" || kind == "direction" || kind == "marker" || kind == "position";
        }

        /// <summary>
        /// n-edge A3: the world map's pause key is the game's toggle (OnBreak). Two players pressing it within a round
        /// trip made the host stop and then resume the party. A joined copy now says what it wants, from what it knows of
        /// the host's journey ("stop" while the host's party walks, "go" otherwise; null when it knows nothing, which is
        /// the old toggle), and the host toggles only if its party is not already that way.
        /// </summary>
        public static string BreakWant(bool known, bool hostWalking) { return !known ? null : hostWalking ? "stop" : "go"; }

        /// <summary>Host: the answer when the party is already as the asker wants (nothing is toggled), or null to toggle.</summary>
        public static string BreakAlready(string want, bool walking)
        {
            if (want == "stop" && !walking) return "travel already paused";
            if (want == "go" && walking) return "travel already under way";
            return null;
        }

        /// <summary>Host: the refusal ("fail: ...") for a request from a joined player, or null to carry it out.</summary>
        public static string HostRefusal(bool switchedOn, string kind, bool partyInTravel, string to)
        {
#if COOP_MUT
            if (Mut.On("maptravel_refuse_any_kind") && switchedOn && partyInTravel) return "fail: " + AlreadyTravelling(to);
#endif
            if (!switchedOn || !partyInTravel || !StartsJourney(kind)) return null;
            return "fail: " + AlreadyTravelling(to);
        }

        /// <summary>The asker's screen line for an answer of the host that nothing else puts on screen, or "": failures
        /// are shown as refusals already, and "travelling to" is said by the journey's own line.</summary>
        public static string AnswerLine(string result, bool mine, bool journeyKnown)
        {
            if (!mine || string.IsNullOrEmpty(result) || result.StartsWith("fail", StringComparison.Ordinal)) return "";
            if (journeyKnown && result.StartsWith("travelling", StringComparison.Ordinal)) return "";
            return "world map - the host answered: " + result;
        }

        // ---------------------------------------------------------------- host: when to send

        bool _sentTravel; string _sentTo = ""; double _sentAt = -1000; bool _sentAny;

        /// <summary>
        /// Host, every frame on the world map: true when "map.state" is due - the journey started, stopped or changed
        /// its destination (at once), or the party is travelling and MovingSeconds passed. Standing still sends nothing more.
        /// </summary>
        public bool SendDue(bool travel, string to, double now)
        {
            to = to ?? "";
            bool changed = !_sentAny ? travel : travel != _sentTravel || (travel && to != _sentTo);
            if (!changed && !(travel && now - _sentAt >= MovingSeconds)) return false;
            _sentAny = true; _sentTravel = travel; _sentTo = to; _sentAt = now;
            return true;
        }

        /// <summary>Host: left the world map (or the session) while travelling was announced: true once, to say "stopped".</summary>
        public bool LeftMap()
        {
            bool was = _sentAny && _sentTravel;
            _sentAny = false; _sentTravel = false; _sentTo = ""; _sentAt = -1000;
            return was;
        }

        // ---------------------------------------------------------------- client: what is known of the host's journey

        double _heardAt = -1000;
        /// <summary>The host's party is travelling, as far as this copy was told.</summary>
        public bool Travelling { get; private set; }
        /// <summary>Where to, in this copy's words ("" unknown: a point on a road).</summary>
        public string To { get; private set; }
        /// <summary>The newest line this class made for the screen ("" none).</summary>
        public string Last { get; private set; }
        /// <summary>"map.state" messages taken, and own map clicks refused here.</summary>
        public int Heard { get; private set; }
        public int ClicksRefused { get; private set; }
        /// <summary>Journeys whose start was heard (a "travelling" after none). Full suite 2026-12-09: a journey shorter
        /// than the bot's wait was over before "map-note" looked; this count still shows it.</summary>
        public int Journeys { get; private set; }

        public MapTravelNotes() { To = ""; Last = ""; }

        string Say(string line) { Last = line; return line; }

        /// <summary>"map.state" came. Returns the screen line when it is news (started, another destination, stopped), else null.</summary>
        public string OnState(bool travel, string to, bool markerFollows, double now)
        {
            to = to ?? "";
            Heard++;
            bool was = Travelling; string old = To;
            if (travel && !was) Journeys++;
            _heardAt = now; Travelling = travel; To = travel ? to : "";
            if (travel && (!was || to != old))
                return Say("The host is travelling" + (to == "" ? "" : " to " + to) + ": "
                    + (markerFollows ? "your marker follows the host's" : "your map does not move") + ", the host's save follows on arrival");
            if (!travel && was) return Say("The host's party stopped on the world map");
            return null;
        }

        /// <summary>Every frame on a joined copy: true once when a journey not heard of for StaleSeconds is given up.</summary>
        public bool Tick(double now)
        {
            if (!Travelling || now - _heardAt <= StaleSeconds) return false;
            Travelling = false; To = "";
            return true;
        }

        public void Forget() { Travelling = false; To = ""; _heardAt = -1000; }

        bool _noteTravelling; string _noteTo = "", _note = "";
        /// <summary>The words for the light while the host travels, else "". Read every frame on a joined copy (#264): built
        /// again only when Travelling or To changed, otherwise the same string instance.</summary>
        public string LightNote
        {
            get
            {
                if (Travelling == _noteTravelling && string.Equals(To, _noteTo)) return _note;
                _noteTravelling = Travelling; _noteTo = To;
                _note = !Travelling ? "" : "the host is travelling" + (To == "" ? "" : " to " + To);
                return _note;
            }
        }

        /// <summary>A map click on this copy: the refusal line when it would turn the travelling host round, else null (send it).</summary>
        public string RefuseClick(bool switchedOn, string kind)
        {
            if (!switchedOn || !Travelling || !StartsJourney(kind)) return null;
            ClicksRefused++;
            return AlreadyTravelling(To);
        }
    }
    /// <summary>
    /// #254: which world-map location the test bot's "map-go [name]" travels to. The game part hands in the revealed
    /// locations other than the party's, each with whether a road to it is known (LocationData.EdgesOpened) and its
    /// distance from the party's marker. A location without a known road is never taken (the game's own message box
    /// refuses it). Without a name the nearest with a road is taken, with "far" the farthest (a journey long enough to
    /// watch); with a name ('|'-separated alternatives tried in
    /// order, a part of the name, case ignored) the nearest with a road among those named so. Returns the index or -1
    /// with why ("skip: ..." words: the save has no such place, nothing the mod did).
    /// </summary>
    public static class MapGo
    {
        public struct Place { public string Name; public bool Road; public float Distance; public Place(string name, bool road, float distance) { Name = name; Road = road; Distance = distance; } }

        public static int Pick(IList<Place> places, string wanted, out string why)
        {
            why = null;
            string listed = string.Join(", ", places.Take(12).Select(p => p.Name + (p.Road ? "" : " (no road)")).ToArray());
            if (string.IsNullOrEmpty(wanted) || wanted == "far")
            {
                int near = wanted == "far" ? Farthest(places) : Nearest(places, i => true);
                if (near < 0) why = places.Count == 0 ? "no revealed location other than the party's" : "no revealed location with a known road (" + listed + ")";
                return near;
            }
            string noRoad = null;
            foreach (string alt in wanted.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
            {
                Func<int, bool> named = i => places[i].Name != null && places[i].Name.IndexOf(alt, StringComparison.OrdinalIgnoreCase) >= 0;
                int pick = Nearest(places, named);
                if (pick >= 0) return pick;
                if (noRoad == null) for (int i = 0; i < places.Count; i++) if (named(i)) { noRoad = places[i].Name; break; }
            }
            why = noRoad != null ? "no known road to " + noRoad : "no revealed location named like '" + wanted + "' (" + listed + ")";
            return -1;
        }

        static int Farthest(IList<Place> places)
        {
            int best = -1;
            for (int i = 0; i < places.Count; i++)
                if (places[i].Road && (best < 0 || places[i].Distance > places[best].Distance)) best = i;
            return best;
        }

        static int Nearest(IList<Place> places, Func<int, bool> fits)
        {
            int best = -1;
#if COOP_MUT
            if (Mut.On("mapgo_noroad_picked")) { for (int i = 0; i < places.Count; i++) if (fits(i) && (best < 0 || places[i].Distance < places[best].Distance)) best = i; return best; }
#endif
            for (int i = 0; i < places.Count; i++)
                if (places[i].Road && fits(i) && (best < 0 || places[i].Distance < places[best].Distance)) best = i;
            return best;
        }
    }
    /// <summary>
    /// Thread "scripttravel" (issue #371), the game-free part. A story script that takes the party to another area
    /// (TeleportParty to an enter point of another area, EnterKingdomArea, CapitalExit, the dungeon's entry and
    /// next-stage actions) runs on every copy that runs its conversation, cutscene or trigger, so a joined copy
    /// loaded the area by itself and then once more from the host's arrival save. With the switch on, a joined copy
    /// does not start such an area change and waits for the host's save (or, when the host's game refuses that save,
    /// for the host's enter point to follow by). A teleport inside this copy's area always runs. Report only with the
    /// switch off: the line says this copy changes area by itself.
    /// </summary>
    public static class ScriptTravel
    {
        /// <summary>True when a joined copy leaves this scripted area change to the host (its run is skipped here).</summary>
        public static bool LeftToHost(bool joinedClient, bool switchOn, bool otherArea)
        {
            return joinedClient && switchOn && otherArea;
        }

        /// <summary>The log line for a scripted area change, or null when there is nothing to say (not joined, or the
        /// same area: the teleport runs here as on the host).</summary>
        public static string Line(string action, string to, bool joinedClient, bool switchOn, bool otherArea)
        {
            if (!joinedClient || !otherArea) return null;
            string what = "the story (" + (string.IsNullOrEmpty(action) ? "a script" : action) + ") takes the party to " + (string.IsNullOrEmpty(to) ? "another area" : to);
            return LeftToHost(joinedClient, switchOn, otherArea)
                ? what + "; this copy does not load it by itself and waits for the host's save"
                : what + "; this copy loads it by itself and then loads the host's save once more ('Story travel waits for the host' is off)";
        }

        /// <summary>The line on screen when the change is left to the host.</summary>
        public static string Screen(string to)
        {
            return "the host's story takes the party to " + (string.IsNullOrEmpty(to) ? "another area" : to) + "; waiting for the host's save";
        }
    }
}
