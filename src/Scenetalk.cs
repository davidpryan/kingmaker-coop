using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Switch "scenetalk": a conversation inside a cutscene on a joined copy, free of game types.
    /// The game's cutscene command CommandStartDialog (2.1.7b IL, read with Mono.Cecil 2026-12-09) calls
    /// DialogController.StartDialogWithUnit / StartDialogWithoutTarget, then subscribes a Finisher
    /// (IDialogFinishHandler) and waits until it is Finished. Finished is set by HandleDialogFinished, which the game
    /// raises from DialogController.Stop() (any conversation that ends) and from StartScheduledDialogImmediately when a
    /// scheduled conversation cannot start. A joined copy cancels its own conversation start (GameBridge.OnDialogStart)
    /// and plays the host's "dialog.start" instead; when that one ends, its Stop() finishes the waiting command.
    /// Two ways this left the cutscene waiting for ever (game mode Cutscene to the end of the run):
    /// <list type="number">
    /// <item>The host started and ended the conversation before this copy's cutscene got to the command (a host that
    ///   skips or closes a scene quickly while another copy is still loading or behind; PC run of build-ch5-rushlight,
    ///   2026-12-08: "Conversation over on the host" logged before "wanted to start here"). No start is coming.</item>
    /// <item>The host's start arrived while a cutscene that locks the controls was on screen here (game mode Cutscene):
    ///   DialogTick waited for "something else" to finish, which was the very cutscene waiting for that conversation,
    ///   and after 25 s dropped it as out of step (PC logs 2026-12-08: Dialogue_DLC2_Velcome_Quartermaster,
    ///   Kalikke_TT_enter_dialog).</item>
    /// </list>
    /// The rule: remember each conversation this copy's game asked for and the host's conversations that are over.
    /// A host's start for a conversation asked for here may run while a cutscene is on screen (<see cref="MayStartInCutscene"/>).
    /// An ask for a conversation the host has already ended, with no start for it still to be played here and the
    /// conversation not open here, is released (<see cref="Due"/>): the game part finishes the waiting cutscene command as
    /// the conversation's own end would have. That holds whether the host's end came before the ask or after it.
    /// Every copy keeps its own state from the host's messages, so it works the same for each joined player of a table
    /// of up to four. Not run in the game when written.
    /// </summary>
    public sealed class SceneTalk
    {
        /// <summary>The host's "over" mark for a conversation counts this long: an older end is a different playing of it.</summary>
        public const double OverSeconds = 300;
        /// <summary>An ask with no start and no end from the host is forgotten after this long (logged).</summary>
        public const double AskSeconds = 900;

        public sealed class Release { public string Guid, Name, Why; }

        sealed class Ask { public string Name; public double At; }

        readonly Dictionary<string, Ask> _asked = new Dictionary<string, Ask>();
        readonly Dictionary<string, double> _overAt = new Dictionary<string, double>();
        readonly List<string> _said = new List<string>();
        string _hostOpen = "";   // the host's conversation that began and has not ended, by guid

        public int Asked, Released, StartsInCutscene, Forgotten;

        /// <summary>A host's "dialog.start", as it arrives here.</summary>
        public void HostStarted(string guid, double now)
        {
            if (string.IsNullOrEmpty(guid)) return;
            if (_hostOpen != "" && _hostOpen != guid) _overAt[_hostOpen] = now;   // a new one means the last one is over there
            _hostOpen = guid;
            _overAt.Remove(guid);   // on again
        }

        /// <summary>A host's "dialog.end" (it names no conversation: the one the host began last), as it arrives here.</summary>
        public void HostEnded(double now)
        {
            if (_hostOpen == "") return;
            _overAt[_hostOpen] = now;
            _hostOpen = "";
        }

        /// <summary>This copy's game asked for the conversation and was cancelled (it waits for the host's).</summary>
        public void LocalAsked(string guid, string name, double now)
        {
            if (string.IsNullOrEmpty(guid)) return;
            _asked[guid] = new Ask { Name = name ?? guid, At = now };
            Asked++;
        }

        /// <summary>The host's start for the conversation was played here: its own end finishes the cutscene's command.</summary>
        public void StartedHere(string guid)
        {
            if (guid != null) _asked.Remove(guid);
        }

        /// <summary>Whether the host's start for this conversation may run here while a cutscene is on screen: this copy's
        /// cutscene asked for it (and waits for it). Counted when true.</summary>
        public bool MayStartInCutscene(string guid)
        {
            if (string.IsNullOrEmpty(guid) || !_asked.ContainsKey(guid)) return false;
            StartsInCutscene++;
            return true;
        }

        /// <summary>Whether the host has ended this conversation within <see cref="OverSeconds"/>.</summary>
        public bool HostOver(string guid, double now)
        {
            double at;
            return guid != null && _overAt.TryGetValue(guid, out at) && now - at <= OverSeconds;
        }

        /// <summary>
        /// The asks to release now. startQueued: whether a host's start for that guid is still waiting to be played here;
        /// openHere: the guid of the conversation open here ("" for none). Released and forgotten asks are dropped.
        /// </summary>
        public List<Release> Due(Func<string, bool> startQueued, string openHere, double now)
        {
            var due = new List<Release>();
            foreach (var kv in _asked.ToList())
            {
                string guid = kv.Key;
                Ask a = kv.Value;
                if (guid == (openHere ?? "")) continue;   // playing here: its end finishes the command
                if (startQueued != null && startQueued(guid)) continue;   // the host's start will be played here
                if (HostOver(guid, now))
                {
                    double over = _overAt[guid];
                    string why = over <= a.At
                        ? "the host had already ended it " + Secs(a.At - over) + " s before this copy's cutscene got there"
                        : "the host ended it without it starting here";
                    due.Add(new Release { Guid = guid, Name = a.Name, Why = why });
                    _asked.Remove(guid);
                    Released++;
                    continue;
                }
                if (now - a.At > AskSeconds)
                {
                    _asked.Remove(guid);
                    Forgotten++;
                    _said.Add("Co-op: scene talk: '" + a.Name + "' was asked for here " + Secs(now - a.At) + " s ago and the host never started or ended it; no longer watched");
                }
            }
            foreach (var kv in _overAt.ToList()) if (now - kv.Value > OverSeconds) _overAt.Remove(kv.Key);
            return due;
        }

        /// <summary>Whether this copy waits on a conversation it asked for.</summary>
        public bool Waiting(string guid) { return guid != null && _asked.ContainsKey(guid); }

        public int WaitingCount { get { return _asked.Count; } }

        public List<string> TakeSaid() { var l = new List<string>(_said); _said.Clear(); return l; }

        /// <summary>Back to nothing known (leaving the session).</summary>
        public void Reset() { _asked.Clear(); _overAt.Clear(); _hostOpen = ""; _said.Clear(); }

        /// <summary>
        /// Bot "scene-talk [released|settled|reset]": the counters ("reset" clears them, between rounds). "released": fail unless at least one ask was released or
        /// started in a cutscene (the fix acted); "settled": fail while an ask still waits. On the host: skip for both.
        /// </summary>
        public string BotAnswer(string check, bool on, bool joined)
        {
            string counts = "scene talk " + (on ? "on" : "off") + ": asked " + Asked + ", started in a cutscene " + StartsInCutscene
                + ", released " + Released + ", forgotten " + Forgotten + ", waiting " + WaitingCount;
            if (string.IsNullOrEmpty(check)) return "ok: " + counts;
            if (check == "reset") { Asked = Released = StartsInCutscene = Forgotten = 0; return "ok: scene talk counters reset (was " + counts + ")"; }
            if (!joined) return "skip: the host waits for no one's conversation (" + counts + ")";
            if (!on) return "skip: switch scenetalk is off here (" + counts + ")";
            if (check == "released") return Released + StartsInCutscene > 0 ? "ok: " + counts : "fail: no conversation inside a cutscene was released or started here (" + counts + ")";
            if (check == "settled") return WaitingCount == 0 ? "ok: " + counts : "fail: a cutscene here still waits for a conversation (" + counts + ")";
            return "fail: scene-talk [released|settled|reset]";
        }

        static string Secs(double s) { return Math.Max(0, s).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture); }
    }
}
