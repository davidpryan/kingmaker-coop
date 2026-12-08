using System;
using System.Collections.Generic;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "dlgspeaker" (docs/design/N-PLAYER.md section 5.1, decision D1 by the owner on 2026-12-08): the player who
    /// starts a conversation picks its answers and the others suggest. Game-free; the game part is
    /// src/Game/GameBridge.Dlgspeaker.cs.
    ///
    /// - The speaker is the player who controls the conversation's initiator (the party member who walked up and spoke),
    ///   else the host (book events, interchapters, a map object, a story script with no party initiator).
    /// - Only the speaker's answers run. Another player's real answer is a suggestion: the host shows "X suggests: ..."
    ///   on every copy and runs nothing. "Continue" and "exit" (system answers) run for anyone: they carry no choice.
    /// - The speaker, or the host, can hand the conversation to another connected player.
    /// - A speaker who is away (Esc menu, kingdom screens, loading, another area) or gone for <see cref="AwaySeconds"/>
    ///   hands it to the first present player (the host if present) by itself, so the party is never stuck; a speaker who is not present at the start is
    ///   not chosen, and a conversation a script starts right after another keeps its speaker (<see cref="ChainSeconds"/>).
    /// Keyed by player id, which the switch "seats" makes stable per person (design section 2.2).
    /// Off (switch off): today's rule, whoever clicks first (thread "dlgcross").
    /// </summary>
    public sealed class DialogSpeaker
    {
        /// <summary>Host to everyone: who answers now. Fields s (player id), n (name), why.</summary>
        public const string SpeakerTopic = "dialog.speaker";
        /// <summary>Host to everyone: a suggestion. Fields by (player id), n (name), answer (guid), text (answer name), cue.</summary>
        public const string SuggestTopic = "dialog.suggested";
        /// <summary>A player to the host: hand the conversation to player "to".</summary>
        public const string HandTopic = "dialog.hand";

        /// <summary>A speaker away or gone this long hands the conversation to the host.</summary>
        public const double AwaySeconds = 10;
        /// <summary>At most this many suggestions are kept per line (one per player).</summary>
        public const int MaxSuggestions = 8;

        /// <summary>A conversation with no party initiator that begins this soon after the last one ended keeps its speaker (a script chain).</summary>
        public const double ChainSeconds = 2;

        public const string WhyStarted = "started it", WhyChained = "answers on: the next conversation followed by itself", WhyHanded = "was handed it", WhyAway = "took over: the speaker was away", WhyGone = "took over: the speaker left";

        public enum Verdict
        {
            /// <summary>The answer runs (the speaker's, a system answer, or no conversation the rule knows of).</summary>
            Run,
            /// <summary>Not run: shown to everyone as this player's suggestion.</summary>
            Suggest,
        }

        int _speaker = -1;
        string _dialog = "";
        string _cue = "";
        double _awaySince = -1;
        int _lastSpeaker = -1;
        double _lastEndAt = -1000;
        readonly Dictionary<int, string> _suggested = new Dictionary<int, string>();   // this line: player -> answer

        /// <summary>The player who answers now, or -1 while no conversation is open.</summary>
        public int Speaker { get { return _speaker; } }
        public bool Open { get { return _speaker >= 0; } }
        /// <summary>The open conversation's id (blueprint guid), "" none.</summary>
        public string Dialog { get { return _dialog; } }
        public string LastWhy { get; private set; } = "";

        public int Runs { get; private set; }
        public int Suggestions { get; private set; }
        public int Repeats { get; private set; }
        public int Handovers { get; private set; }
        public int Takeovers { get; private set; }

        /// <summary>
        /// The speaker for a conversation: the controller of its initiator when the initiator is a party member
        /// (initiatorController >= 0), else the host.
        /// </summary>
        public static int SpeakerFor(int initiatorController, int hostId)
        {
#if COOP_MUT
            if (Mut.On("dlgspeaker_always_host")) return hostId;
#endif
            return initiatorController >= 0 ? initiatorController : hostId;
        }

        /// <summary>
        /// Host: a conversation began (AfterDialogBegan). Returns the speaker. now: the clock End was given; a conversation
        /// with no party initiator within ChainSeconds of the last one's end keeps that one's speaker (a story script
        /// chaining conversations), when keep says that player is still present.
        /// </summary>
        public int Begin(string dialog, int initiatorController, int hostId, double now = -1000, Func<int, bool> present = null)
        {
            _dialog = dialog ?? "";
            _speaker = SpeakerFor(initiatorController, hostId);
            bool chained = initiatorController < 0 && _lastSpeaker >= 0 && _lastSpeaker != hostId && now >= _lastEndAt && now - _lastEndAt <= ChainSeconds && (present == null || present(_lastSpeaker));
#if COOP_MUT
            if (Mut.On("dlgspeaker_chain_lost")) chained = false;
#endif
            if (chained) _speaker = _lastSpeaker;
            _cue = "";
            _awaySince = -1;
            _suggested.Clear();
            LastWhy = chained ? WhyChained : WhyStarted;
            return _speaker;
        }

        /// <summary>The conversation ended at "now" (remembered for a chained one; -1000: the session ended).</summary>
        public void End(double now = -1000)
        {
            _lastSpeaker = now > -1000 ? _speaker : -1; _lastEndAt = now;
            _speaker = -1; _dialog = ""; _cue = ""; _awaySince = -1; _suggested.Clear(); LastWhy = "";
        }

        /// <summary>The conversation moved to another line: the suggestions of the last one are forgotten.</summary>
        public void Line(string cue)
        {
            cue = cue ?? "";
            if (cue == _cue) return;
            _cue = cue;
            _suggested.Clear();
        }

        /// <summary>
        /// Host: may this player's answer run? Never Suggest outside a conversation the rule knows of, for a system
        /// answer ("continue", "exit"), or for the speaker.
        /// </summary>
        public Verdict Ask(int player, bool systemAnswer)
        {
#if COOP_MUT
            if (Mut.On("dlgspeaker_anyone_runs")) { Runs++; return Verdict.Run; }
            if (Mut.On("dlgspeaker_system_suggests") && Open && player != _speaker) { Suggestions++; return Verdict.Suggest; }
#endif
            if (!Open || systemAnswer || player == _speaker) { Runs++; return Verdict.Run; }
            Suggestions++;
            return Verdict.Suggest;
        }

        /// <summary>
        /// Host: note a suggestion at the current line. False when the same player already suggested the same answer at
        /// this line (a double click: not shown again).
        /// </summary>
        public bool Note(int player, string cue, string answer)
        {
            Line(cue);
            string before;
            if (_suggested.TryGetValue(player, out before) && before == (answer ?? "")) { Repeats++; return false; }
            if (!_suggested.ContainsKey(player) && _suggested.Count >= MaxSuggestions) return false;
            _suggested[player] = answer ?? "";
            return true;
        }

        /// <summary>The suggestions at the current line, player -> answer (a copy).</summary>
        public Dictionary<int, string> Suggested() { return new Dictionary<int, string>(_suggested); }

        /// <summary>
        /// Host: player "from" hands the conversation to player "to". Null when done; else why not. Only the speaker or
        /// the host may hand it on, only to a connected player, and only while a conversation is open.
        /// </summary>
        public string HandTo(int from, int to, bool toConnected, int hostId)
        {
            if (!Open) return "no conversation is open";
            if (from != _speaker && from != hostId) return "only the player who answers in this conversation, or the host, can hand it on";
            if (!toConnected) return "that player is not in the session";
            if (to == _speaker) return null;
            _speaker = to;
            _awaySince = -1;
            LastWhy = WhyHanded;
            Handovers++;
            return null;
        }

        /// <summary>
        /// Host, every frame or tick: a speaker who is gone, or away for AwaySeconds, hands the conversation to the first
        /// present player (<see cref="StandIn"/>: the host if present, else the lowest-id present player of "players").
        /// The host as speaker counts too (a book event while the host is in the Esc menu). True when the speaker
        /// changed (tell everyone). Without present/players: to the host, as before.
        /// </summary>
        public bool Tick(double now, bool speakerConnected, bool speakerAway, int hostId, Func<int, bool> present = null, IEnumerable<int> players = null)
        {
            if (!Open || (_speaker == hostId && present == null)) { _awaySince = -1; return false; }
            if (!speakerConnected) return TakeOver(StandIn(hostId, present, players), WhyGone);
            if (!speakerAway) { _awaySince = -1; return false; }
            if (_awaySince < 0 || now < _awaySince) { _awaySince = now; return false; }
#if COOP_MUT
            if (Mut.On("dlgspeaker_never_takes_over")) return false;
#endif
            if (now - _awaySince < AwaySeconds) return false;
            return TakeOver(StandIn(hostId, present, players), WhyAway);
        }

        /// <summary>Who takes over: the host if present (or no predicate), else the present player with the lowest id, else the host.</summary>
        public static int StandIn(int hostId, Func<int, bool> present, IEnumerable<int> players)
        {
#if COOP_MUT
            if (Mut.On("dlgspeaker_standin_host")) return hostId;
#endif
            if (present == null || present(hostId) || players == null) return hostId;
            int best = -1;
            foreach (int p in players) if (p != hostId && (best < 0 || p < best) && present(p)) best = p;
            return best >= 0 ? best : hostId;
        }

        bool TakeOver(int to, string why)
        {
            if (to == _speaker) return false;   // nobody else present: keep waiting
            _speaker = to;
            _awaySince = -1;
            LastWhy = why;
            Takeovers++;
            return true;
        }

        // ------------------------------------------------------------ lines and messages

        /// <summary>The message telling everyone who answers.</summary>
        public static Dictionary<string, string> SpeakerMessage(int speaker, string name, string why, string dialog = "")
        {
            return new Dictionary<string, string> { { "s", speaker.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "n", name ?? "" }, { "why", why ?? "" }, { "dialog", dialog ?? "" } };
        }

        public static Dictionary<string, string> SuggestMessage(int by, string name, string answer, string text, string cue)
        {
            return new Dictionary<string, string> { { "by", by.ToString(System.Globalization.CultureInfo.InvariantCulture) }, { "n", name ?? "" }, { "answer", answer ?? "" }, { "text", text ?? "" }, { "cue", cue ?? "" } };
        }

        /// <summary>A player id field (-1 when missing or not a number).</summary>
        public static int Id(Dictionary<string, string> v, string field)
        {
            string s; int id;
            return v != null && v.TryGetValue(field, out s) && int.TryParse(s, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out id) ? id : -1;
        }

        /// <summary>The line on screen when the speaker is set or changes, for the copy of player "me".</summary>
        public static string SpeakerLine(int speaker, string name, string why, int me)
        {
            if (speaker == me)
                return why == WhyStarted ? "Co-op: you started this conversation: you pick the answers; the others can suggest"
                    : "Co-op: you pick the answers in this conversation now (" + (why ?? "") + ")";
            return "Co-op: " + (string.IsNullOrEmpty(name) ? "another player" : name) + " picks the answers in this conversation" + (why == WhyStarted ? "" : " now") + "; your clicks are suggestions";
        }

        /// <summary>The line on screen for a suggestion.</summary>
        public static string SuggestLine(string name, string text, bool mine)
        {
            string said = string.IsNullOrEmpty(text) ? "an answer" : "'" + text + "'";
            return mine ? "Co-op: you suggested " + said + "; the player who answers decides" : "Co-op: " + (string.IsNullOrEmpty(name) ? "a player" : name) + " suggests " + said;
        }

        /// <summary>For the bot and logs: one line with the speaker and the counts.</summary>
        public string Summary()
        {
            return "speaker " + (Open ? _speaker.ToString(System.Globalization.CultureInfo.InvariantCulture) + " (" + LastWhy + ")" : "none")
                + ", runs " + Runs + ", suggestions " + Suggestions + " (" + _suggested.Count + " at this line, repeats " + Repeats + ")"
                + ", hand-overs " + Handovers + ", take-overs " + Takeovers;
        }
    }

    /// <summary>
    /// A joined copy's view of the rule (thread "dlgspeaker"): who answers in the open conversation, as the host last
    /// said, and the suggestions heard at the current line, for the mod window and the bot.
    /// </summary>
    public sealed class DialogSpeakerView
    {
        public int Speaker { get; private set; } = -1;
        public string SpeakerName { get; private set; } = "";
        public string Why { get; private set; } = "";
        /// <summary>The conversation the speaker is for (blueprint guid; "" when the host did not say).</summary>
        public string Dialog { get; private set; } = "";
        /// <summary>The newest suggestion line ("" none).</summary>
        public string LastSuggestion { get; private set; } = "";
        public int SuggestionsHeard { get; private set; }

        /// <summary>From dialog.speaker. True when it changed.</summary>
        public bool OnSpeaker(Dictionary<string, string> v)
        {
            int s = DialogSpeaker.Id(v, "s");
            string n, why, dialog;
            v.TryGetValue("n", out n); v.TryGetValue("why", out why); v.TryGetValue("dialog", out dialog);
            bool changed = s != Speaker;
            Speaker = s; SpeakerName = n ?? ""; Why = why ?? ""; Dialog = dialog ?? "";
            return changed;
        }

        public void OnSuggested(string line) { LastSuggestion = line ?? ""; SuggestionsHeard++; }

        public void End() { Speaker = -1; SpeakerName = ""; Why = ""; Dialog = ""; LastSuggestion = ""; }

        /// <summary>
        /// A conversation closed on this copy. The host's speaker message for the next one can come before this copy
        /// closes the previous one (its steps are played 0.4 s late): only a speaker for the closed conversation (or one
        /// the host named no conversation for) is forgotten.
        /// </summary>
        public void Closed(string dialog)
        {
#if COOP_MUT
            if (Mut.On("dlgspeaker_view_forgets_next")) { End(); return; }
#endif
            if (Dialog == "" || Dialog == (dialog ?? "")) End();
        }

        /// <summary>The mod window's line ("" with no conversation).</summary>
        public string WindowLine(int me)
        {
            if (Speaker < 0) return "";
            return (Speaker == me ? "Conversation: you pick the answers" : "Conversation: " + (SpeakerName == "" ? "player " + Speaker : SpeakerName) + " picks the answers; your clicks are suggestions")
                + (LastSuggestion != "" ? " (" + LastSuggestion.Replace("Co-op: ", "") + ")" : "");
        }
    }
}
