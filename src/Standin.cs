using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "standin" (docs/design/N-PLAYER.md section 2.3, decision D3: the host by default; the away player may
    /// name another player). Game-free; the host applies it to the entity table in Session.StandinTick.
    ///
    /// A joined player names a stand-in: another joined player who plays their characters while they are away (the
    /// Esc menu or the kingdom screens, for <see cref="AfterSeconds"/>; see <see cref="Away"/>) or gone (dropped or
    /// left). The owner stays the owner: the host grants control (src/Entities.cs, grants) and takes it back the
    /// moment the owner is present again. With no stand-in named, or the named one away or gone too, today's rule
    /// holds: the host plays them (switch "owneraway" for an away player, the "left" grant for a gone one).
    /// Keyed by player id, which the switch "seats" makes stable per person; the host also keeps each stand-in's identity
    /// and moves the choice to their new id when they come back with another (risk B4, "seats" off).
    /// </summary>
    public static class Standin
    {
        /// <summary>A player to the host: "to" = the player id of their stand-in, -1 for the host (none).</summary>
        public const string Topic = "standin";
        /// <summary>Host to everyone: one line about a stand-in change (field "text"), for the mod window.</summary>
        public const string NoteTopic = "standin.note";
        /// <summary>The entity table's grant reason while a stand-in plays an away player's characters.</summary>
        public const string AwayReason = "standin";
        /// <summary>The grant reason the host uses for a player who left (Session.DropPlayer); kept, whoever holds it.</summary>
        public const string LeftReason = "left";
        /// <summary>An owner must be away this long before a stand-in takes over (a quick look at the inventory does not move control).</summary>
        public const double AfterSeconds = 5;

        /// <summary>
        /// Who plays the owner's characters now. The owner when present; else the named stand-in when it is another
        /// joined player who is present; else the host.
        /// </summary>
        public static int Who(int owner, bool ownerPresent, int named, bool namedPresent, int hostId)
        {
            if (ownerPresent) return owner;
#if COOP_MUT
            if (Mut.On("standin_away_named_taken")) { if (named >= 0 && named != owner && named != hostId) return named; }
#endif
            if (named >= 0 && named != owner && named != hostId && namedPresent) return named;
            return hostId;
        }

        /// <summary>
        /// Away for the group rules (stand-in, conversation speaker): the Esc menu (and the save/load and settings windows
        /// it opens) and the kingdom screens. Not the windows a player manages their own characters in (inventory,
        /// character sheet, spellbook, level-up, vendor...: control must stay theirs there, or their changes would be
        /// refused as another player's), and not the game in the background (copies on one test machine always are).
        /// </summary>
        public static bool Away(string code)
        {
            code = Activity.Clean(code);
#if COOP_MUT
            if (Mut.On("standin_background_away")) return Orderorigin.IsAwayCode(code);
#endif
            return code == Activity.Esc || code == Activity.Kingdom || code == "saveload" || code == "settings";
        }

        /// <summary>
        /// Risk B3: the name a player chose, without the " 2", " 3"... the host adds when two players share it
        /// (Session.OnHello). Which of the two gets the number depends on who joins first, so a stand-in is found again
        /// only when exactly one present player has this base name.
        /// </summary>
        public static string BaseName(string name)
        {
            if (string.IsNullOrEmpty(name)) return name ?? "";
            int i = name.Length;
            while (i > 0 && char.IsDigit(name[i - 1])) i--;
            return i < name.Length && i > 1 && name[i - 1] == ' ' ? name.Substring(0, i - 1) : name;
        }

        public static Dictionary<string, string> Ask(int to)
        {
            return new Dictionary<string, string> { { "to", to.ToString(CultureInfo.InvariantCulture) } };
        }

        public static string Line(string ownerName, string standinName, bool back, bool hostTakes)
        {
            if (back) return ownerName + " is back and plays their own characters again.";
            if (hostTakes) return "While " + ownerName + " is away, the host plays their characters.";
            return "While " + ownerName + " is away, " + standinName + " plays their characters.";
        }
    }

    /// <summary>Host: the stand-in each player named, and since when each owner has been away.</summary>
    public sealed class StandinBook
    {
        readonly Dictionary<int, int> _named = new Dictionary<int, int>();
        readonly Dictionary<int, double> _awaySince = new Dictionary<int, double>();
        readonly Dictionary<int, string> _namedKey = new Dictionary<int, string>();   // owner -> the stand-in's identity (null: not known or shared)

        public int Count { get { return _named.Count; } }

        /// <summary>The player named by owner, -1 for none (the host).</summary>
        public int NamedFor(int owner)
        {
            int n;
            return _named.TryGetValue(owner, out n) ? n : -1;
        }

        /// <summary>
        /// Owner names "to" (-1: none, the host). Null when taken; else why not. A player cannot name themselves or the
        /// host by id (the host is the default, -1), and only a player in the session.
        /// </summary>
        /// toKey: the stand-in's identity (the host's memory key), so <see cref="Rejoined"/> finds them on a new id; null
        /// when there is none that tells them apart (a key-less name two players share).
        public string Name(int owner, int to, int hostId, Func<int, bool> inSession, string toKey = null)
        {
            if (to < 0 || to == hostId) { _named.Remove(owner); _namedKey.Remove(owner); return null; }
            if (to == owner) return "you cannot stand in for yourself";
            if (inSession != null && !inSession(to)) return "that player is not in the session";
            _named[owner] = to;
            if (string.IsNullOrEmpty(toKey)) _namedKey.Remove(owner); else _namedKey[owner] = toKey;
            return null;
        }

        /// <summary>
        /// Risk B4: the person with this identity is in again as player "id" (a new id when "seats" is off). Every choice of
        /// them as a stand-in now names that id. key null or empty (no identity that tells them apart): nothing moves.
        /// Returns how many choices moved.
        /// </summary>
        public int Rejoined(string key, int id)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            int moved = 0;
            foreach (int owner in _namedKey.Where(kv => kv.Value == key).Select(kv => kv.Key).ToList())
            {
#if COOP_MUT
                if (Mut.On("standin_rejoin_kept")) break;
#endif
                if (owner == id) { _named.Remove(owner); _namedKey.Remove(owner); continue; }   // never their own stand-in
                if (NamedFor(owner) != id) { _named[owner] = id; moved++; }
            }
            return moved;
        }

        /// <summary>Owner is present again or gone for good: forget when they went away.</summary>
        public void Back(int owner) { _awaySince.Remove(owner); }

        /// <summary>Forget everything about a player (the session ended, or nobody knows them any more).</summary>
        public void Forget(int player)
        {
            _named.Remove(player); _namedKey.Remove(player);
            _awaySince.Remove(player);
            foreach (int k in _named.Where(kv => kv.Value == player).Select(kv => kv.Key).ToList()) { _named.Remove(k); _namedKey.Remove(k); }
        }

        public void Clear() { _named.Clear(); _namedKey.Clear(); _awaySince.Clear(); }

        /// <summary>
        /// Is the owner away long enough for the stand-in rule? away: the owner's activity code is an away code now.
        /// The clock starts at the first away tick and stops at the first present one.
        /// </summary>
        public bool AwayLongEnough(int owner, bool away, double now)
        {
            if (!away) { _awaySince.Remove(owner); return false; }
            double since;
            if (!_awaySince.TryGetValue(owner, out since) || now < since) { _awaySince[owner] = now; since = now; }
#if COOP_MUT
            if (Mut.On("standin_no_delay")) return true;
#endif
            return now - since >= Standin.AfterSeconds;
        }

        /// <summary>For logs and the bot: "owner->stand-in" pairs.</summary>
        public string Summary()
        {
            if (_named.Count == 0) return "none named";
            return string.Join(", ", _named.OrderBy(kv => kv.Key).Select(kv => kv.Key.ToString(CultureInfo.InvariantCulture) + "->" + kv.Value.ToString(CultureInfo.InvariantCulture)).ToArray());
        }
    }
}
