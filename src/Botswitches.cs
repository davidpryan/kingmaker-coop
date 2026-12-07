using System;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Game-free test-bot actions that reach switches no scenario could reach before (run C gaps list; the game-typed ones
    /// are in src/Game/GameBridge.Botswitches.cs). Either copy, in or out of a game. Null for any other action.
    ///   disk-free &lt;mb|real&gt;      "diskroom": this copy's free-space reader answers mb until "real" gives the real one back
    ///   disk-notice &lt;text...&gt;    "diskroom": ok when the host's disk notice (host) or the store problem of the host's save
    ///                             (joined copy) contains the text (lower case compared)
    ///   ack-mute on|off           "requestwait": the host does not send req.ack ("handled") for requests it takes
    ///   memory-reset              "partymemory" (host): forget the players who left in this session; the campaign's file
    ///                             is read again at the next tick, as after stopping to host and hosting again
    ///   memory-reset-on-leave     the same, done at the moment the next player leaves (the host's steps wait while a "C rejoin" runs)
    ///   memory-file [n]           ok when the campaign's file names at least n characters for joined players
    /// "owner-is &lt;unit&gt; H|C" (host) is in TestBot.HostAction, which knows the party's names.
    /// </summary>
    public static class BotSwitches
    {
        static Func<string, long> _realFree;
        static bool _fakeFree;

        public static string Action(string[] w, Session session)
        {
            if (w == null || w.Length == 0 || session == null) return null;
            switch (w[0])
            {
                case "disk-free":
                {
                    long mb;
                    if (w.Length != 2 || (w[1] != "real" && (!long.TryParse(w[1], out mb) || mb < 0 || mb > 100000000)))
                        return "fail: disk-free <free megabytes|real>";
                    if (w[1] == "real")
                    {
                        if (_fakeFree) { session.FreeMbOf = _realFree; _fakeFree = false; }
                        return "ok: the real free-space reader is back";
                    }
                    long fake = long.Parse(w[1]);
                    if (!_fakeFree) { _realFree = session.FreeMbOf; _fakeFree = true; }
                    session.FreeMbOf = folder => fake;
                    return "ok: this copy reports " + fake + " MB free where saves go until 'disk-free real'";
                }
                case "disk-notice":
                {
                    string want = string.Join(" ", w, 1, w.Length - 1).ToLowerInvariant();
                    string have = session.Mode == SessionMode.Client ? (session.SaveStoreProblem ?? "") : (session.DiskNotice ?? "");
                    if (want.Length == 0) return "ok: " + (have.Length == 0 ? "no notice" : have);
                    return have.ToLowerInvariant().Contains(want) ? "ok: " + have : "fail: wanted '" + want + "' in the notice, it is '" + have + "'";
                }
                case "ack-mute":
                    if (w.Length != 2 || (w[1] != "on" && w[1] != "off")) return "fail: ack-mute on|off";
                    if (session.Mode != SessionMode.Host) return "skip: only the host answers requests";
                    session.BotMuteAcks = w[1] == "on";
                    return "ok: the host " + (session.BotMuteAcks ? "no longer sends" : "sends") + " req.ack";
                case "memory-reset":
                    return session.BotMemoryReset();
                case "memory-reset-on-leave":
                    if (session.Mode != SessionMode.Host) return "skip: only the host keeps who controls whom";
                    session.BotForgetOnLeave = true;
                    return "ok: the next player to leave is forgotten by this session; only the campaign's file remembers them";
                case "memory-file":
                {
                    int least = 1;
                    if (w.Length > 1 && !int.TryParse(w[1], out least)) return "fail: memory-file [at-least]";
                    return session.BotMemoryFile(least);
                }
            }
            return null;
        }
    }
}
