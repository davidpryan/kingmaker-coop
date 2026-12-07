using System;
using System.Collections.Generic;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Step S3 of docs/research/players-architecture.md: the requests a joined copy sends the host about one character
    /// ("verbs"), in one table. With switch "verbgate" on, the host checks every one of them in one place, before the game
    /// layer sees it: the character must be under the asker's control now (Session.AuthorityOf, so a character the host
    /// plays for a player who left is refused too). A refused verb gets the same answer whatever it was: a refusal line
    /// for the player (feedback.refused, kind "verb"), and, when the request carries the request fields
    /// (Hostask: key, req, ep), req.ack with ok=0, so the asker stops waiting at once.
    ///
    /// Verbs whose own handler already answers a refusal its own way (feedback.refused for item.use, item.copied, levelup.done,
    /// tbmore.delayno) are
    /// listed with OwnAnswer: the gate only counts them and leaves the answer to the handler, whose check asks the same
    /// question (OwnerOf answers who controls a unit since step S2). Game-free.
    /// </summary>
    public static class Verbs
    {
        public sealed class Verb
        {
            public string Topic, UnitField, What;
            /// <summary>The game layer's handler sends its own refusal; the gate does not answer for it.</summary>
            public bool OwnAnswer;
            /// <summary>Sent by the copy on its own (a background check, a report), not by a click: refused without a line on screen.</summary>
            public bool Quiet;
        }

        static readonly List<Verb> _all = new List<Verb>
        {
            Q("castfix.ask", "unit", "a spell cast's figures"),
            V("local.interact", "user", "using an object"),
            V("players.stealth", "unit", "stealth"),
            Q("players.weaponset", "unit", "a weapon set change"),
            V("spellprep.book", "unit", "spell preparation"),
            V("toggles.set", "unit", "a toggle"),
            V("turns.end", "unit", "ending the turn"),
            Own("item.use", "user", "using an item"),
            Own("item.copy", "unit", "copying a scroll"),
            Own("levelup", "unit", "a level-up"),
            Own("tbmore.delay", "unit", "delaying the turn"),
        };

        static Verb V(string topic, string field, string what) { return new Verb { Topic = topic, UnitField = field, What = what }; }
        static Verb Q(string topic, string field, string what) { return new Verb { Topic = topic, UnitField = field, What = what, Quiet = true }; }
        static Verb Own(string topic, string field, string what) { return new Verb { Topic = topic, UnitField = field, What = what, OwnAnswer = true }; }

        public static IEnumerable<Verb> All { get { return _all; } }

        /// <summary>The verb for this topic, or null.</summary>
        public static Verb Find(string topic)
        {
            return topic == null ? null : _all.FirstOrDefault(v => v.Topic == topic);
        }

        /// <summary>A topic listed twice (a test failure, never a crash).</summary>
        public static string Doubled()
        {
            var seen = new HashSet<string>();
            foreach (Verb v in _all) if (!seen.Add(v.Topic)) return v.Topic;
            return null;
        }

        /// <summary>The unit id the request names, or null.</summary>
        public static string UnitIn(Verb verb, Dictionary<string, string> values)
        {
            string id;
            return verb != null && values != null && values.TryGetValue(verb.UnitField, out id) && !string.IsNullOrEmpty(id) ? id : null;
        }

        public enum Gate { Pass, Refuse, CountOnly }

        /// <summary>
        /// The host's decision for a request from player asker about unit, which authority (Session.AuthorityOf) has
        /// now. Pass: not a verb, no unit named, or the asker controls it. Refuse: answer it here. CountOnly: refused,
        /// but its own handler answers.
        /// </summary>
        public static Gate Decide(Verb verb, string unit, int asker, int authority)
        {
            if (verb == null || unit == null || authority == asker) return Gate.Pass;
            return verb.OwnAnswer ? Gate.CountOnly : Gate.Refuse;
        }

        /// <summary>The line the player sees.</summary>
        public static string Why(Verb verb, string who, string controller, bool hostPlaysForAway)
        {
            string name = string.IsNullOrEmpty(who) ? "that character" : who;
            return (verb != null ? verb.What : "that") + " for " + name + " was not done: "
                + (hostPlaysForAway ? "the host plays " + name + " until their player is back" : name + " is " + controller + "'s character");
        }
    }
}
