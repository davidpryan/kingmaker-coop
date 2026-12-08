using System;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using KingmakerCoop;

/// <summary>A fake game with weather: the fields the real game keeps, a roll of its own when the clock passes the next change, and the "weather" part's follow rules.</summary>
class WeatherFakeGame : FakeGame, IGame {
    public WeatherFakeGame(string n) : base(n) { }
    public readonly WeatherFollow Follow = new WeatherFollow();
    public int Weather, Cap = 4, OwnRolls; public long Next, GameTicks; public bool Bad;
    void IGame.OnGameMessage(string topic, Dictionary<string, string> v, int from)
    {
        if (topic == WeatherFollow.Topic) { if (!Follow.OnMessage(v)) Bad = true; }
        else OnGameMessage(topic, v, from);
    }
    /// <summary>One second of this copy: the mod's part first (as GameBridge.WeatherTick), then the game's own roll.</summary>
    public void Second(Session s, double now, long ticksPassed, bool follow = true)
    {
        GameTicks += ticksPassed;
        if (s.Mode == SessionMode.Host) { var m = Follow.HostTick(now, Weather, Next, s.PlayerCount); if (m != null && s.PlayerCount > 1) s.SendGame(WeatherFollow.Topic, m); }
        else if (s.Welcomed && follow && FeatureSwitches.On(FeatureSwitches.Weather)) { int w; long n; if (Follow.ClientTick(GameTicks, Weather, Next, Cap, out w, out n)) { Weather = w; Next = n; } }
        if (GameTicks > Next || Cap < Weather) { OwnRolls++; Weather = Math.Min(Cap, (Weather + 2) % 5); Next = GameTicks + 3 * TimeSpan.TicksPerHour; }   // the game's own roll
    }
}

/// <summary>Thread "weather" (issue #213): the host sends its weather, a joined copy follows and never rolls its own. TCP port 12934.</summary>
static class WeatherTest {
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[weather] " + what); if (!ok) failed++; }
    const long Hour = TimeSpan.TicksPerHour, Minute = TimeSpan.TicksPerMinute;

    public static int Run() {
        try { Rules(); Flow(12934); }
        catch (Exception ex) { Check(false, "unexpected exception " + ex); }
        finally { FeatureSwitches.Set(FeatureSwitches.Weather, true); }
        Console.WriteLine(failed == 0 ? "WEATHER PASSED" : "WEATHER: " + failed + " FAILED");
        return failed;
    }

    static void Rules()
    {
        var h = new WeatherFollow();
        var m = h.HostTick(0, 2, 10 * Hour, 2);
        Check(m != null && m["w"] == "2" && m["next"] == (10 * Hour).ToString(), "host: the first look sends the weather and the next change time");
        Check(h.HostTick(1, 2, 10 * Hour, 2) == null && h.HostTick(19, 2, 10 * Hour, 2) == null, "host: nothing while nothing changes");
        Check(h.HostTick(20.5, 2, 10 * Hour, 2) != null, "host: sent again after " + WeatherFollow.ResendSeconds + " s (a message lost, a copy that loaded)");
        Check(h.HostTick(21, 3, 10 * Hour, 2) != null && h.HostTick(22, 3, 11 * Hour, 2) != null && h.HostTick(23, 3, 11 * Hour, 3) != null && h.Sent == 5, "host: sent at once when the weather, the next change or the number of players changes");
        Check(h.HostTick(24, 3, 11 * Hour, 3, 1) != null && h.HostTick(25, 3, 11 * Hour, 3, 1) == null && h.Sent == 6, "host: N players: a newcomer at the same count is sent at once, once");

        var c = new WeatherFollow();
        int w; long n;
        Check(!c.ClientTick(0, 1, 2 * Hour, 4, out w, out n) && w == 1 && n == 2 * Hour, "client: before the host's first message nothing is touched");
        Check(!c.OnMessage(null) && !c.OnMessage(new Dictionary<string, string> { { "w", "9" }, { "next", "5" } }) && !c.OnMessage(new Dictionary<string, string> { { "w", "x" }, { "next", "5" } })
            && !c.OnMessage(new Dictionary<string, string> { { "w", "1" } }) && !c.Known, "client: a message that cannot be read changes nothing");
        Check(c.OnMessage(m) && c.Known && c.HostWeather == 2 && c.HostNext == 10 * Hour, "client: the host's message is read");
        Check(c.ClientTick(Hour, 0, 2 * Hour, 4, out w, out n) && w == 2 && n == 11 * Hour, "client: the weather is the host's and the next change lies an hour after the host's");
        Check(!c.ClientTick(Hour, 2, 11 * Hour, 4, out w, out n) && c.WeatherWrites == 1 && c.NextWrites == 1, "client: then nothing more is written");
        Check(c.ClientTick(Hour, 2, 11 * Hour, 1, out w, out n) && w == 1, "client: never above this area part's cap (the game would roll again at once)");
        Check(WeatherFollow.Target(4, 4) == 4 && WeatherFollow.Target(4, 0) == 0 && WeatherFollow.Target(0, 3) == 0 && WeatherFollow.Target(3, 9) == 3 && WeatherFollow.Target(-1, 2) == 0, "target: the host's weather, capped, within 0..4");
        Check(c.NextFor(11 * Hour - 4 * Minute, 11 * Hour) == 11 * Hour, "next: the host's plus the margin is kept while it is what this copy has");
        Check(c.NextFor(11 * Hour - 4 * Minute, 3 * Hour) == 12 * Hour - 4 * Minute, "next: the host's is (nearly) reached and no newer message came: an hour from now, so this copy never rolls");
        Check(c.NextFor(11 * Hour, 12 * Hour - 4 * Minute) == 12 * Hour - 4 * Minute, "next: a time pushed on that way is kept, not written again every second");
        Check(c.NextFor(12 * Hour - 6 * Minute, 12 * Hour - 4 * Minute) == 13 * Hour - 6 * Minute, "next: and pushed on again when it comes near");
        Check(WeatherFollow.Name(0) == "Clear" && WeatherFollow.Name(4) == "Storm" && WeatherFollow.Name(7) == "weather 7", "names as the game's (Clear .. Storm)");
        c.Reset();
        Check(!c.Known && c.Received == 0 && !c.ClientTick(0, 1, 2, 4, out w, out n), "a new session starts without the host's weather");
        var info = FeatureSwitches.Find(FeatureSwitches.Weather);
        Check(info != null && info.Side == "client" && FeatureSwitches.On(FeatureSwitches.Weather), "the switch 'weather' exists (client, on)");
    }

    static void Flow(int port)
    {
        var hg = new WeatherFakeGame("w-host") { Weather = 0, Next = 2 * Hour, GameTicks = Hour };
        var cg = new WeatherFakeGame("w-c") { Weather = 1, Next = Hour + 10 * Minute, GameTicks = Hour };
        var host = new Session(hg); var c = new Session(cg);
        host.StartHost(port, "Hosty"); c.Join("127.0.0.1", port, "Cleo");
        double now = 0;
        // one second of real time is `step` game ticks on both copies
        Action<int, long> run = (seconds, step) => { for (int i = 0; i < seconds; i++) { now += 1; hg.Second(host, now, step); cg.Second(c, now, step); for (int k = 0; k < 4; k++) { host.Update(0.25f); c.Update(0.25f); TW.Nap(3); } } };
        for (int i = 0; i < 40 && !c.Welcomed; i++) { host.Update(0.25f); c.Update(0.25f); TW.Nap(3); }
        run(3, Minute / 10);
        Check(cg.Follow.Known && cg.Weather == 0 && cg.Next == 3 * Hour && cg.OwnRolls == 0, "a joined copy gets the host's weather within seconds and its own next change lies after the host's (" + cg.Weather + ", " + new TimeSpan(cg.Next).TotalHours + " h)");

        hg.Weather = 3; hg.Next = 5 * Hour;
        run(2, Minute / 10);
        Check(cg.Weather == 3 && cg.Next == 6 * Hour, "the host's weather changes 0 -> 3: the client shows 3 within two seconds (" + cg.Weather + ")");

        // the game clock runs through several of the host's changes: the client follows each and never rolls
        int hostRolls = hg.OwnRolls;
        int behind = 0;
        for (int i = 0; i < 40; i++) { run(1, 20 * Minute); if (cg.Weather != hg.Weather) behind++; }
        run(2, 0);
        Check(hg.OwnRolls >= hostRolls + 3 && cg.OwnRolls == 0 && behind <= 2 * (hg.OwnRolls - hostRolls) && cg.Weather == hg.Weather,
            "over " + (hg.OwnRolls - hostRolls) + " weather changes rolled by the host's game the client never rolled its own and had the host's a second or two later each time (" + cg.OwnRolls + " own roll(s), " + behind + " s behind in all)");

        cg.Cap = 1; hg.Weather = 4; hg.Next = hg.GameTicks + 5 * Hour;
        run(3, Minute / 10);
        Check(cg.Weather == 1 && cg.OwnRolls == 0, "in an area part that allows Light at most the client has Light while the host has Storm, and its game does not roll again");
        cg.Cap = 4;
        run(2, Minute / 10);
        Check(cg.Weather == 4, "back in the open: the host's Storm");

        // switched off: the client's game rolls its own again
        FeatureSwitches.Set(FeatureSwitches.Weather, false);
        hg.Weather = 0; hg.Next = hg.GameTicks + 50 * Hour;
        run(30, 20 * Minute);
        Check(cg.OwnRolls >= 1, "switch off: the client's weather is left to its own game (" + cg.OwnRolls + " roll(s) of its own)");
        FeatureSwitches.Set(FeatureSwitches.Weather, true);
        int rolls = cg.OwnRolls;
        run(3, Minute / 10);
        Check(cg.Weather == 0 && cg.OwnRolls == rolls, "switch on again: the host's weather is back");

        // a second player joining later gets it at once (the host sends when the number of players changes)
        var dg = new WeatherFakeGame("w-d") { Weather = 2, Next = hg.GameTicks + 30 * Minute, GameTicks = hg.GameTicks };
        var d = new Session(dg);
        d.Join("127.0.0.1", port, "Dana");
        for (int i = 0; i < 60 && !d.Welcomed; i++) { host.Update(0.25f); c.Update(0.25f); d.Update(0.25f); TW.Nap(3); }
        int sent = hg.Follow.Sent;
        for (int i = 0; i < 3; i++) { now += 1; hg.Second(host, now, 0); cg.Second(c, now, 0); dg.Second(d, now, 0); for (int k = 0; k < 4; k++) { host.Update(0.25f); c.Update(0.25f); d.Update(0.25f); TW.Nap(3); } }
        Check(d.Welcomed && dg.Follow.Known && dg.Weather == 0 && dg.OwnRolls == 0 && hg.Follow.Sent == sent + 1, "a player who joins later gets the host's weather at once, not after the 20 s resend");
        Check(!hg.Bad && !cg.Bad && !dg.Bad && !hg.Follow.Known, "every message could be read; the host follows nobody");
        d.Stop(); c.Stop(); host.Stop();
    }
}
