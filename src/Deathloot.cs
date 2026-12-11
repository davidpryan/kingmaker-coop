using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Thread "deathloot", game-free part (switch "lootlists", whose client side it extends). PC round h (q940x002,
    /// "reports", 2026-12-10): the area state hash found 3 items that differ, all left by the earlier fights of the chunk.
    ///
    /// 1. A kobold the host spawned and killed held other loot on the joined copy (host 7 gold coins, here 1 pearl and one
    ///    item more). A unit a joined copy makes for the host (the bot's spawn, a camp attacker, a unit from a script:
    ///    GameBridge.MakeHostUnit) rolls its own random loot, and the body was matched to the host's only when a loot
    ///    window opened on it ("lootwait") or the copy arrived in the area ("loot.all"). Now the host sends a body's
    ///    contents once, <see cref="DelaySeconds"/> after the unit died (topic <see cref="Topic"/>), and every joined copy
    ///    matches the body to them as soon as the unit is dead there too (<see cref="Step"/>).
    ///
    /// 2. A kobold killed in ch7-curse-aura was taken apart on the host: [IL 2.1.7b] UnitEntityView.PlayDeathEffect, for a
    ///    dismembering death, calls UnitEntityData.DropLootToGround(true) (every lootable item moves into a new bag) and then
    ///    EntityDataBase.Destroy(). Whether a death dismembers is decided from the copy's own LastHandledDamage, and a joined
    ///    copy's damage comes from the host's corrections, so it never did: it got the host's bag (thread "lootwin") and
    ///    also kept the whole body with the same items in it (duplicate loot; "gone on the host's copy but here on this one").
    ///    Now the host's bag message says when the unit it came from is gone on the host ("ud"), and the joined copy then
    ///    does what the death effect did: empties the body and destroys it (<see cref="BodyStep"/>), once it is dead there.
    ///
    /// Game part: src/Game/GameBridge.Deathloot.cs. Works for any number of joined copies: the host sends to all.
    /// </summary>
    public sealed class Deathloot
    {
        public const string Topic = "loot.body";
        /// <summary>Seconds a unit must have been dead on the host before its body is sent (a death effect may still move items).</summary>
        public const double DelaySeconds = 1.0;
        /// <summary>A joined copy waits this long for the unit to die there too before it gives a message up.</summary>
        public const double WaitSeconds = 10.0;
        /// <summary>The most kinds of item in one body that are sent (a larger body is left to the loot window's ask).</summary>
        public const int MaxKinds = 200;
        public const int MaxRemembered = 5000;

        // host
        readonly Dictionary<string, double> _deadSince = new Dictionary<string, double>(StringComparer.Ordinal);
        readonly HashSet<string> _sent = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Bodies sent so far (host).</summary>
        public int Sent { get; private set; }

        /// <summary>A new area: the dead already here are known (a joined copy gets them with the area's list on arrival).</summary>
        public void Baseline(IEnumerable<string> deadNow)
        {
            _deadSince.Clear(); _sent.Clear();
            foreach (string id in deadNow ?? Enumerable.Empty<string>()) if (!string.IsNullOrEmpty(id)) _sent.Add(id);
        }

        /// <summary>
        /// Host, now and then: the non-party units dead in the area now. Answers the ids whose body is due to be sent (dead for
        /// at least <see cref="DelaySeconds"/>, not sent since they died). A unit no longer dead (raised) is forgotten, so a
        /// second death sends its body again.
        /// </summary>
        public List<string> Look(double now, IEnumerable<string> deadNow)
        {
            var dead = new HashSet<string>(deadNow ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            dead.Remove(null); dead.Remove("");
            foreach (string id in _deadSince.Keys.Where(k => !dead.Contains(k)).ToList()) _deadSince.Remove(id);
            _sent.RemoveWhere(id => !dead.Contains(id));
            var due = new List<string>();
            foreach (string id in dead)
            {
                if (_sent.Contains(id)) continue;
                double since;
                if (!_deadSince.TryGetValue(id, out since))
                {
                    if (_deadSince.Count >= MaxRemembered) _deadSince.Clear();
                    _deadSince[id] = since = now;
                }
                if (now - since < DelaySeconds) continue;
                due.Add(id);
            }
            due.Sort(StringComparer.Ordinal);
            foreach (string id in due) { _deadSince.Remove(id); _sent.Add(id); Sent++; }
            return due;
        }

        /// <summary>The message for one body: area, the unit's (host) id, "i:&lt;item guid&gt;" = count. Null when it has too many kinds.</summary>
        public static Dictionary<string, string> Encode(string area, string unitId, IDictionary<string, int> counts)
        {
            if (string.IsNullOrEmpty(unitId) || counts == null || counts.Count > MaxKinds) return null;
            var v = new Dictionary<string, string>(StringComparer.Ordinal) { { "area", area ?? "" }, { "id", unitId } };
            foreach (var kv in counts) if (kv.Value > 0) v["i:" + kv.Key] = kv.Value.ToString(CultureInfo.InvariantCulture);
            return v;
        }

        /// <summary>The counts of a body message (only positive whole numbers).</summary>
        public static Dictionary<string, int> Counts(Dictionary<string, string> v)
        {
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            if (v == null) return counts;
            foreach (var kv in v)
            {
                if (!kv.Key.StartsWith("i:", StringComparison.Ordinal)) continue;
                int n;
                if (int.TryParse(kv.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n > 0) counts[kv.Key.Substring(2)] = n;
            }
            return counts;
        }

        public enum Act { Wait, Apply, Drop }

        /// <summary>
        /// Joined copy, for a body message that came <paramref name="waited"/> seconds ago: apply it when the unit is here and
        /// dead (only a dead unit's inventory is a body to loot), wait while it is alive or not made here yet, drop it after
        /// <see cref="WaitSeconds"/> or when it is in another area.
        /// </summary>
        public static Act Step(bool sameArea, bool found, bool deadHere, double waited)
        {
            if (!sameArea) return Act.Drop;
            if (found && deadHere) return Act.Apply;
            return waited >= WaitSeconds ? Act.Drop : Act.Wait;
        }

        /// <summary>
        /// Joined copy, for a host bag that names the unit it came from and says that unit is gone on the host
        /// (<paramref name="hostUnitGone"/>, "ud" = 1: the death effect took the body apart): empty and destroy the body here
        /// once it is dead here (Apply); wait while it still stands (the death correction may come later); nothing to do when
        /// it is not here or already destroyed (Drop).
        /// </summary>
        public static Act BodyStep(bool hostUnitGone, bool found, bool destroyedHere, bool deadHere, double waited)
        {
            if (!hostUnitGone || !found || destroyedHere) return Act.Drop;
            if (deadHere) return Act.Apply;
            return waited >= WaitSeconds ? Act.Drop : Act.Wait;
        }
    }

    public static partial class Topicdrift
    {
        static readonly TopicPart DeathlootTopics = new TopicPart("src/Deathloot.cs").Add(
            T(Deathloot.Topic, TopicKind.State).Because("a dead unit's body as the host has it, sent once after the death; the joined copy asks for it again whenever its loot window opens on the body (loot.ask), and gets every body of an area on arrival (loot.all)"));
    }
}
