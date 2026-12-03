using System;
using System.Collections.Generic;
using Kingmaker;
using Kingmaker.EntitySystem.Entities;
using KingmakerCoop.Net;
using UnityEngine;

namespace KingmakerCoop
{
    // Part of GameBridge: the "partynote" part (issue #311). Game-facing code lives in src/Game/ and src/Main.cs; the
    // rule and the wording are game-free in src/Partywatch.cs.
    //
    // When the party changes outside the party screen (a recruit in a conversation, a companion who leaves, a
    // mercenary, members left behind for a scene), the host now says so, behind the switch "partynote":
    // - a newcomer, who belongs to the host until handed on, is a screen line for the host's player;
    // - a joined player whose party members all left gets "party.note" {text} (a screen line there), and the host's
    //   player a line naming that player.
    // The host looks once a second at Player.Party (the list story.party is made from
    // is ControllableCharacters; Party is the members without pets). Out of the game (a load included) the base is
    // dropped; the first lists after it are only taken as the base for 5 s. Nobody's characters change hands. Members read (2.1.7b): Player.Party (public,
    // List of UnitEntityData), UnitEntityData.UniqueId, CharacterName. Nothing of this part has run in the game.
    public partial class GameBridge
    {
        readonly Partywatch _partywatch = new Partywatch();
        double _partywatchAt;
        bool _partywatchWasIn;
        string _partyNoteHeard = "";
        int _partyNotesHeard;

        static bool PartynoteOn { get { return FeatureSwitches.On(FeatureSwitches.PartyNote); } }

        /// <summary>Every frame: on the host, once a second, the party compared with the last look.</summary>
        void PartywatchTick(Session session)
        {
            double now = Time.realtimeSinceStartup;
            bool active = session != null && session.Mode == SessionMode.Host && PartynoteOn && InGame;
            if (!active)
            {
                if (_partywatchWasIn) { _partywatchWasIn = false; _partywatch.Reset(now); }
                return;
            }
            if (!_partywatchWasIn) { _partywatchWasIn = true; _partywatch.Reset(now); }
            if (now - _partywatchAt < 1.0) return;
            _partywatchAt = now;
            var ids = new List<string>();
            var names = new Dictionary<string, string>();
            foreach (UnitEntityData u in Game.Instance.Player.Party)
            {
                if (u == null || names.ContainsKey(u.UniqueId)) continue;
                ids.Add(u.UniqueId);
                names[u.UniqueId] = u.CharacterName;
            }
            var players = new List<KeyValuePair<int, string>>();
            foreach (PlayerInfo p in session.Players) players.Add(new KeyValuePair<int, string>(p.Id, p.Name));
            Partywatch.Result r = _partywatch.Look(ids, id => { string n; return names.TryGetValue(id, out n) ? n : ""; }, session.OwnerOf, players, session.LocalId, now);
            if (r.Empty) return;
            foreach (string line in r.HostLines) { Log("Co-op: " + line); FeedbackShow("Co-op: " + line, ScreenLines.Notice); }
            foreach (KeyValuePair<int, string> n in r.Notes)
                session.SendGameTo(n.Key, "party.note", new Dictionary<string, string> { { "text", n.Value } });
        }

        /// <summary>Client: "party.note" from the host.</summary>
        void PartywatchHeard(Dictionary<string, string> v)
        {
            string text = Value(v, "text");
            if (string.IsNullOrEmpty(text)) return;
            _partyNoteHeard = text; _partyNotesHeard++;
            Log("Co-op: " + text);
            if (PartynoteOn) FeedbackShow("Co-op: " + text, ScreenLines.Notice);
        }

        /// <summary>Bot: "party-note [expect &lt;text&gt;]": the lines this copy made (host) or heard (joined copy); with
        /// expect, that report contains the text.</summary>
        string PartywatchBotAction(string[] w, Session session)
        {
            if (w.Length == 0 || w[0] != "party-note") return null;
            if (session == null || session.Mode == SessionMode.Offline) return "fail: no session";
            string state = session.Mode == SessionMode.Host
                ? "host lines " + _partywatch.Said + (_partywatch.LastHostLine != "" ? " newest '" + _partywatch.LastHostLine + "'" : "")
                : "notes heard " + _partyNotesHeard + (_partyNoteHeard != "" ? " newest '" + _partyNoteHeard + "'" : "");
            if (w.Length < 3 || w[1] != "expect") return "ok: " + state;
            string want = string.Join(" ", w, 2, w.Length - 2);
            return (state.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0 ? "ok: " : "fail: '" + want + "' is not in: ") + state;
        }
    }
}
