using System;
using System.Collections.Generic;
using Kingmaker;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "weather" part (issue #213). Game-facing code lives in src/Game/ and src/Main.cs.
    //
    // WeatherController.Tick rolls a new Player.Weather.CurrentWeather from the shared random stream when
    // Player.GameTime passes Player.Weather.NextWeatherChange (or when CurrentWeather is above the area part's
    // InclemencyCap), on each copy by itself. Weather is game state: Perception checks and the party's weather
    // buffs follow it. Here the host sends both fields (topic "weather": w, next) on a change, when a player
    // joins and every 20 s; a client writes CurrentWeather (never above its own cap, or its game would re-roll at
    // once) and keeps NextWeatherChange an hour later than the host's, so it never rolls. Nothing else is needed:
    // the game's own tick eases the picture's intensity towards CurrentWeather every frame and raises
    // IWeatherChangeHandler.OnWeatherChange itself when the shown weather (WeatherData.ActualWeather, read from the
    // picture's intensity) changes, so the sky, the Perception bonus and the party buffs follow by themselves.
    // Switch "weather" (client): off leaves this copy's weather alone. info.weather in the state check (report only).
    // When the session ends the fields stay as they are (the next change at most an hour late).
    //
    // Bot actions:
    //   weather [expect-host]          this copy's weather, hours to its next change, the cap here, what the host sent;
    //                                  expect-host (client): fail unless this copy has the host's weather (capped)
    //   weather-set <0-4|max|next>     host only: write CurrentWeather (max: the cap here; next: one step on,
    //                                  wrapping at the cap) and put the next change an hour ahead; skip when the
    //                                  cap here does not allow the value
    //
    // Game members used (2.1.7b member lists and the IL of WeatherController.Tick; nothing here has run in the game):
    //   Player.Weather (public field, Player.WeatherData), WeatherData.CurrentWeather (public field, InclemencyType:
    //   Clear 0, Light 1, Moderate 2, Heavy 3, Storm 4), WeatherData.NextWeatherChange (public field, TimeSpan),
    //   WeatherData.ActualWeather (public property), Player.GameTime (public field); for the cap, as the tick
    //   reads it: Game.UI.GetCameraRig().CurrentMapArea (null: no cap) .AreaPart.InclemencyCap, and
    //   Game.CurrentlyLoadedArea.IsCapital (cap Light). No hook, no reflection lookup.
    public partial class GameBridge
    {
        readonly WeatherFollow _weather = new WeatherFollow();
        float _weatherAt = -100f, _weatherLoggedAt = -100f;
        int _weatherQuiet;

        void WeatherTick(Session session)
        {
            if (session == null || session.Mode == SessionMode.Offline) { if (_weather.Known || _weather.Sent > 0) _weather.Reset(); return; }
            float now = Time.realtimeSinceStartup;
            if (now - _weatherAt < 1f) return;
            _weatherAt = now;
#if !COOP_STUBS
            if (!InGame || Game.Instance.Player == null || Game.Instance.Player.Weather == null) return;
            Player.WeatherData data = Game.Instance.Player.Weather;
            if (session.Mode == SessionMode.Host)
            {
                Dictionary<string, string> msg = _weather.HostTick(now, (int)data.CurrentWeather, data.NextWeatherChange.Ticks, session.PlayerCount, session.Arrivals);
                if (msg != null && session.PlayerCount > 1) session.SendGame("weather", msg);
                return;
            }
            if (!session.Welcomed || !FeatureSwitches.On(FeatureSwitches.Weather)) return;
            int weather; long next;
            int had = (int)data.CurrentWeather;
            if (!_weather.ClientTick(Game.Instance.Player.GameTime.Ticks, had, data.NextWeatherChange.Ticks, WeatherCap(), out weather, out next)) return;
            data.NextWeatherChange = new TimeSpan(next);
            if (weather == had) return;
            data.CurrentWeather = (Kingmaker.Controllers.InclemencyType)weather;
            if (now - _weatherLoggedAt >= 10f)
            {
                _weatherLoggedAt = now;
                Log("Co-op: weather set to the host's: " + WeatherFollow.Name(had) + " -> " + WeatherFollow.Name(weather)
                    + (weather != _weather.HostWeather ? " (the host has " + WeatherFollow.Name(_weather.HostWeather) + "; this part of the area allows no more)" : "")
                    + (_weatherQuiet > 0 ? " (" + _weatherQuiet + " more change(s) since the last line)" : ""));
                _weatherQuiet = 0;
            }
            else _weatherQuiet++;
#endif
        }

        bool WeatherMessage(string topic, Dictionary<string, string> v, int fromPlayer)
        {
            if (topic != "weather") return false;
            if (Session == null || Session.Mode != SessionMode.Client) return true;
            if (!_weather.OnMessage(v)) Once("weather-bad", "Co-op: the host's weather message could not be read; this copy's weather is left alone");
            return true;
        }

        /// <summary>info.weather: this copy's weather as the game stores it (report only).</summary>
        void WeatherDigest(Dictionary<string, string> d)
        {
#if !COOP_STUBS
            try
            {
                if (Game.Instance == null || Game.Instance.Player == null || Game.Instance.Player.Weather == null) return;
                d["info.weather"] = WeatherFollow.Name((int)Game.Instance.Player.Weather.CurrentWeather);
            }
            catch (Exception) { }
#endif
        }

#if !COOP_STUBS
        /// <summary>The highest weather the game allows where this copy's camera is, as WeatherController.Tick works it out.</summary>
        static int WeatherCap()
        {
            try
            {
                Game game = Game.Instance;
                if (game.CurrentlyLoadedArea != null && game.CurrentlyLoadedArea.IsCapital) return 1;
                Kingmaker.View.CameraRig rig = game.UI != null ? game.UI.GetCameraRig() : null;
                Kingmaker.Visual.LocalMap.LocalMapArea map = rig != null ? rig.CurrentMapArea : null;
                if (map == null || map.AreaPart == null) return WeatherFollow.Max;
                return (int)map.AreaPart.InclemencyCap;
            }
            catch (Exception) { return WeatherFollow.Max; }
        }
#endif

        string WeatherBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || (w[0] != "weather" && w[0] != "weather-set")) return null;
#if COOP_STUBS
            return "skip: no game";
#else
            if (!InGame || Game.Instance.Player == null || Game.Instance.Player.Weather == null) return "fail: not in the game";
            Player.WeatherData data = Game.Instance.Player.Weather;
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            int cap = WeatherCap(), have = (int)data.CurrentWeather;
            if (w[0] == "weather-set")
            {
                if (session == null || session.Mode != SessionMode.Host) return "fail: weather-set is for the host (the others follow it)";
                int want;
                if (w.Length < 2) return "fail: weather-set <0-4|max|next>";
                if (w[1] == "max") want = cap;
                else if (w[1] == "next") want = have + 1 > cap ? 0 : have + 1;
                else if (!int.TryParse(w[1], out want) || want < 0 || want > WeatherFollow.Max) return "fail: weather-set <0-4|max|next>";
                if (want > cap) return "skip: this part of the area allows " + WeatherFollow.Name(cap) + " at most (the game would roll again at once)";
                if (cap == 0 && w[1] != "0") return "skip: this part of the area allows no weather but Clear";
                data.CurrentWeather = (Kingmaker.Controllers.InclemencyType)want;
                data.NextWeatherChange = Game.Instance.Player.GameTime + TimeSpan.FromHours(1);
                return "ok: weather " + WeatherFollow.Name(have) + " -> " + WeatherFollow.Name(want) + " on the host; next change in 1 h; cap here " + WeatherFollow.Name(cap);
            }
            string text = "weather " + WeatherFollow.Name(have) + " (" + have + "), shown " + WeatherFollow.Name((int)data.ActualWeather) + ", next change in "
                + (data.NextWeatherChange - Game.Instance.Player.GameTime).TotalHours.ToString("0.00", invariant) + " h, cap here " + WeatherFollow.Name(cap)
                + (session != null && session.Mode == SessionMode.Client
                    ? (_weather.Known ? "; the host sent " + WeatherFollow.Name(_weather.HostWeather) + " (" + _weather.Received + " message(s), written here " + _weather.WeatherWrites + " time(s))" : "; nothing from the host yet")
                        + "; switch " + (FeatureSwitches.On(FeatureSwitches.Weather) ? "on" : "off")
                    : session != null && session.Mode == SessionMode.Host ? "; sent " + _weather.Sent + " time(s)" : "");
            if (w.Length > 1 && w[1] == "expect-host")
            {
                if (session == null || session.Mode != SessionMode.Client) return "fail: expect-host is for a joined copy; " + text;
                if (!_weather.Known) return "fail: nothing from the host yet; " + text;
                return (have == WeatherFollow.Target(_weather.HostWeather, cap) ? "ok: " : "fail: this copy does not have the host's weather; ") + text;
            }
            return "ok: " + text;
#endif
        }
    }
}
