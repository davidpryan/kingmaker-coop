using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "weather" (issue #213), free of game types. The game rolls its weather on each copy from the shared
    /// random stream when the game clock passes a "next change" time, so after the first change the copies differ.
    /// Here the host's weather is the truth: the host sends its current weather (0 Clear .. 4 Storm) and its next
    /// change time whenever they change (and every ResendSeconds, which also reaches a late joiner); a client
    /// writes the weather, never above its own area part's cap (the game re-rolls at once when the value is above
    /// the cap), and keeps its own next change time later than the host's so it never rolls by itself.
    /// </summary>
    public sealed class WeatherFollow
    {
        public const string Topic = "weather";
        public const double ResendSeconds = 20;
        public const int Max = 4;
        /// <summary>The client's next change lies this far after the host's: the host's message arrives first.</summary>
        public const long MarginTicks = TimeSpan.TicksPerHour;
        /// <summary>A next change nearer than this is pushed on (the host's message has not come yet).</summary>
        public const long NearTicks = 5 * TimeSpan.TicksPerMinute;
        static readonly string[] Names = { "Clear", "Light", "Moderate", "Heavy", "Storm" };
        public static string Name(int weather) { return weather >= 0 && weather < Names.Length ? Names[weather] : "weather " + weather.ToString(CultureInfo.InvariantCulture); }

        // ---- host
        int _sentWeather = -1, _sentPlayers = -1, _sentArrivals; long _sentNext; double _sentAt = -1000;
        public int Sent { get; private set; }

        /// <summary>Host, once a second: the message to send now, or null. Sent on a change, when the number of players changed, and every ResendSeconds.</summary>
        public Dictionary<string, string> HostTick(double now, int weather, long nextTicks, int players, int arrivals = 0)
        {
            if (weather == _sentWeather && nextTicks == _sentNext && players == _sentPlayers && arrivals == _sentArrivals && now - _sentAt < ResendSeconds) return null;
            _sentWeather = weather; _sentNext = nextTicks; _sentPlayers = players; _sentArrivals = arrivals; _sentAt = now; Sent++;
            return new Dictionary<string, string> { { "w", weather.ToString(CultureInfo.InvariantCulture) }, { "next", nextTicks.ToString(CultureInfo.InvariantCulture) } };
        }

        // ---- client
        /// <summary>The host's weather has arrived in this session.</summary>
        public bool Known { get; private set; }
        public int HostWeather { get; private set; }
        public long HostNext { get; private set; }
        public int Received { get; private set; }
        /// <summary>Times the weather was written here / the next change time was written here.</summary>
        public int WeatherWrites { get; private set; }
        public int NextWrites { get; private set; }

        /// <summary>Client: the host's message. False when it cannot be read (then nothing changes).</summary>
        public bool OnMessage(Dictionary<string, string> v)
        {
            string w, next; int weather; long ticks;
            if (v == null || !v.TryGetValue("w", out w) || !v.TryGetValue("next", out next)) return false;
            if (!int.TryParse(w, NumberStyles.Integer, CultureInfo.InvariantCulture, out weather) || weather < 0 || weather > Max) return false;
            if (!long.TryParse(next, NumberStyles.Integer, CultureInfo.InvariantCulture, out ticks)) return false;
            HostWeather = weather; HostNext = ticks; Known = true; Received++;
            return true;
        }

        /// <summary>What this copy's weather should be: the host's, but never above this area part's cap.</summary>
        public static int Target(int hostWeather, int cap) { return Math.Max(0, Math.Min(hostWeather, Math.Min(cap, Max))); }

        /// <summary>
        /// What this copy's next change time should be: the host's plus the margin; when that is (nearly) reached
        /// and no newer message has come, an hour from now, so this copy never rolls by itself.
        /// </summary>
        public long NextFor(long gameTicks, long localNext)
        {
            long want = HostNext + MarginTicks;
            if (localNext == want || want - gameTicks >= NearTicks) return want;
            if (localNext - gameTicks >= NearTicks) return localNext;
            return gameTicks + MarginTicks;
        }

        /// <summary>
        /// Client, once a second: true when a value must be written. Before the host's first message nothing is
        /// touched.
        /// </summary>
        public bool ClientTick(long gameTicks, int localWeather, long localNext, int cap, out int newWeather, out long newNext)
        {
            newWeather = localWeather; newNext = localNext;
#if COOP_MUT
            if (!Mut.On("weather_writes_before_known"))
#endif
            if (!Known) return false;
            newWeather = Target(HostWeather, cap);
#if COOP_MUT
            if (Mut.On("weather_no_cap")) newWeather = Math.Max(0, Math.Min(HostWeather, Max));
#endif
            newNext = NextFor(gameTicks, localNext);
            if (newWeather != localWeather) WeatherWrites++;
            if (newNext != localNext) NextWrites++;
            return newWeather != localWeather || newNext != localNext;
        }

        /// <summary>A new session, or none.</summary>
        public void Reset()
        {
            _sentWeather = -1; _sentPlayers = -1; _sentArrivals = 0; _sentNext = 0; _sentAt = -1000; Sent = 0;
            Known = false; HostWeather = 0; HostNext = 0; Received = 0; WeatherWrites = 0; NextWrites = 0;
        }
    }
}
