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
    ///   standin [host|id|name]    "standin": a joined copy names its stand-in; alone: the stand-ins and the newest line
    ///   standin-line &lt;text...&gt;   ok when the newest stand-in line contains the text (lower case compared)
    ///   activity &lt;code&gt;|off       this copy reports that activity code (levelup, vendor, ...) instead of its real one
    ///                             until "activity off" (holds an exit the way an open level-up window does)
    ///   menu-hold on|off          joined copy: the host's saves are not loaded while on (the newest waits, no Ready
    ///                             is sent), so after "to-menu" the copy stays at the main menu like a long loader;
    ///                             off loads the save that waited, or at the menu with none asks the host for its save
    ///   refused-mark / refused-new [n|none]
    ///                             joined copy: the host's refusals that reached this copy (Session.RefusalsReceived;
    ///                             "refusals-new" counts only refusals made on this copy), since the mark: ok when at
    ///                             least n (default 1) came, or with "none" when not one did; the newest line is shown
    ///   load-pause [text...]      host: the load-pause line, whether the game is paused and how many load pauses were
    ///                             taken; with text: ok when the line contains it (lower case compared)
    ///   notices [n] [text...]     the notice list of the mod window (leave, pause, travel, switches; newest first);
    ///                             with n: ok when at least n recent lines contain the text (lower case compared)
    /// "owner-is &lt;unit&gt; H|C" (host) is in TestBot.HostAction, which knows the party's names.
    /// </summary>
    public static class BotSwitches
    {
        static Func<string, long> _realFree;
        static bool _fakeFree;
        static int _refusedMark;

        /// <summary>A player of the session by "host" (-1), id, or part of the name; -2 when nobody matches.</summary>
        public static int FindPlayer(Session session, string what)
        {
            what = (what ?? "").Trim();
            if (what == "host" || what == "H" || what == "-1") return -1;
            int id;
            if (int.TryParse(what, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out id) && session.Players.Any(p => p.Id == id)) return id == Session.HostId ? -1 : id;
            var hit = session.Players.FirstOrDefault(p => p.Name == what) ?? session.Players.FirstOrDefault(p => what != "" && p.Name.IndexOf(what, StringComparison.OrdinalIgnoreCase) >= 0);
            if (hit == null) return -2;
            return hit.Id == Session.HostId ? -1 : hit.Id;
        }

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
                case "standin":
                {
                    // thread "standin": "standin <host|player id|name part>" names this joined player's stand-in;
                    // "standin" alone reports the stand-ins (host) or this player's choice and the newest line.
                    if (w.Length == 1)
                        return "ok: " + (session.Mode == SessionMode.Host ? "named " + session.StandinSummary() + ", grants " + session.StandinGrants + ", returned " + session.StandinReturns
                            : "named " + (session.StandinWanted < 0 ? "the host" : session.PlayerName(session.StandinWanted))) + "; line: '" + session.StandinNotice + "'";
                    if (session.Mode != SessionMode.Client) return "skip: a joined player names their stand-in";
                    int to = FindPlayer(session, string.Join(" ", w, 1, w.Length - 1));
                    if (to == -2) return "fail: no player like '" + string.Join(" ", w, 1, w.Length - 1) + "' in the session";
                    string why = session.NameStandin(to);
                    return why == null ? "ok: asked the host to let " + (to < 0 ? "the host" : session.PlayerName(to)) + " play this player's characters while they are away" : "fail: " + why;
                }
                case "standin-line":
                {
                    string want = string.Join(" ", w, 1, w.Length - 1).ToLowerInvariant();
                    return session.StandinNotice.ToLowerInvariant().Contains(want) ? "ok: '" + session.StandinNotice + "'" : "fail: wanted '" + want + "' in the stand-in line, it is '" + session.StandinNotice + "'";
                }
                case "memory-reset":
                    return session.BotMemoryReset();
                case "memory-reset-on-leave":
                    if (session.Mode != SessionMode.Host) return "skip: only the host keeps who controls whom";
                    session.BotForgetOnLeave = true;
                    return "ok: the next player to leave is forgotten by this session; only the campaign's file remembers them";
                case "activity":
                {
                    if (w.Length == 1) return null;   // bare "activity" is the report (src/Game/GameBridge.Activity.cs); full suite 2026-12-09
                    if (w.Length != 2) return "fail: activity <code>|off";
                    string code = w[1] == "off" ? "" : Activity.Clean(w[1]);
                    if (w[1] != "off" && code == "") return "fail: '" + w[1] + "' is not an activity code";
                    session.BotActivity = code;
                    return "ok: " + (code == "" ? "this copy reports its real activity again" : "this copy reports '" + code + "' until 'activity off'")
                        + (FeatureSwitches.On(FeatureSwitches.HostWindows) ? "" : " (switch hostwindows is off: nothing is reported)");
                }
                case "refused-mark":
                    _refusedMark = session.RefusalsReceived;
                    return "ok: the host's refusals received here so far: " + _refusedMark;
                case "refused-new":
                {
                    int added = session.RefusalsReceived - _refusedMark;
                    string last = " (newest: '" + session.LastRefusal + "')";
                    if (w.Length > 1 && w[1] == "none") return (added == 0 ? "ok: " : "fail: wanted none, ") + added + " refusal(s) from the host since refused-mark" + last;
                    int least = 1;
                    if (w.Length > 1 && !int.TryParse(w[1], out least)) return "fail: refused-new [at-least|none]";
                    return (added >= least ? "ok: " : "fail: wanted at least " + least + ", ") + added + " refusal(s) from the host since refused-mark" + last;
                }
                case "load-pause":
                {
                    string line = session.LoadPauseNotice ?? "";
                    string state = "'" + line + "', " + (session.LoadPauseActive ? "load pause active" : "no load pause") + ", pauses taken " + session.LoadPausesTaken;
                    if (w.Length == 1) return "ok: " + state;
                    string want = string.Join(" ", w, 1, w.Length - 1).ToLowerInvariant();
                    return (line.ToLowerInvariant().Contains(want) ? "ok: " : "fail: wanted '" + want + "' in the line; ") + state;
                }
                case "menu-hold":
                    if (w.Length != 2 || (w[1] != "on" && w[1] != "off")) return "fail: menu-hold on|off";
                    if (session.Mode != SessionMode.Client) return "skip: menu-hold is for a joined copy";
                    bool held = session.BotHeldSave != null;
                    session.BotHoldLoad = w[1] == "on";
                    return "ok: " + (session.BotHoldLoad ? "the host's saves wait here until 'menu-hold off'" : held ? "loading the host's save that waited" : "the host's saves load as usual (none waited; a copy out of the game asks the host for its save)");
                case "notices":
                {
                    var lines = session.Notices.Recent(session.Now);
                    string shown = lines.Count == 0 ? "no notice lines" : string.Join(" | ", lines.Select(l => Noticelog.Show(l, session.Now)).ToArray());
                    if (w.Length == 1) return "ok: " + shown;
                    int least;
                    if (!int.TryParse(w[1], out least) || least < 0) return "fail: notices [at-least] [text...]";
                    string want = string.Join(" ", w, 2, w.Length - 2).ToLowerInvariant();
                    int hits = lines.Count(l => l.Text.ToLowerInvariant().Contains(want));
                    return (hits >= least ? "ok: " : "fail: wanted " + least + " line(s) with '" + want + "', ") + hits + " found; " + shown;
                }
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
