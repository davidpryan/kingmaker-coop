using System;
using System.Collections.Generic;
using System.Globalization;

namespace KingmakerCoop
{
    public static partial class HookOwners
    {
        /// <summary>The loot container trigger hooks (src/Game/GameBridge.Loottrig.cs) belong to the switch "loottrig" (see OwnerPart).</summary>
        static readonly OwnerPart LoottrigOwners = new OwnerPart(FeatureSwitches.LootTrig, "src/Loottrig.cs")
            .Patches("LoottrigTakenPrefix", "LoottrigTakenPostfix", "LoottrigClosedPrefix", "LoottrigClosedPostfix");
    }

    public static partial class Topicdrift
    {
        /// <summary>The joined copy's close goes to the host (src/Loottrig.cs).</summary>
        static readonly TopicPart LoottrigTopics = new TopicPart("src/Loottrig.cs").Add(
            T("loot.closed", TopicKind.Request));
    }

    /// <summary>
    /// Scene scan High risk (docs/risks/scene-scan.md row 1, switch "loottrig"), free of game types. A loot container
    /// placed in a level (LootComponent) can carry two action lists of its own: m_ItemTakenTrigger runs when an item is
    /// taken out of it, m_OnClosedTrigger when its loot window is closed (2.1.7b IL: HandleItemsRemoved and the private
    /// OnLootClosed, each under the conditions in <see cref="WillRun"/>). In FinalDungeon, OldSycamore, Lostlarn Keep,
    /// Irovetti's palace and the Narlmarches they spawn enemies or start fights. The blueprint dump never saw them.
    /// Before: the take list ran on every copy whose chest lost the item (the joined copy's own take, then again when
    /// the host's contents were matched in), and the close list only on the copy whose window it was, so a joined
    /// player's close spawned the enemies on their copy alone, and up to four copies could each run them.
    /// Now the host runs both, once, as the game would in a single game:
    /// - take: a joined copy never runs its own take list (its action is held off during the call); the host's
    ///   TakeLoot moves the same item out of its own chest, which runs the host's list there;
    /// - close: a joined copy does not run its own close list and sends "loot.closed" with the container's tag; the host
    ///   waits <see cref="CloseDelaySeconds"/> (the take requests go out once a second) and runs the container's own
    ///   OnLootClosed, under the host's state (contents, "once" flag);
    /// - either way the host names the list's action types on the host-lists channel, so a joined copy asks for the
    ///   host's save when the list spawned units, started a cutscene or moved the party.
    /// Off: each copy runs its own lists, as before.
    /// </summary>
    public static class Loottrig
    {
        public const string Topic = "loot.closed";
        /// <summary>How long the host waits before running a joined player's close (their last takes arrive first).</summary>
        public const float CloseDelaySeconds = 3f;
        /// <summary>A close older than this (the host was loading, or out of the area) is dropped.</summary>
        public const float CloseDropSeconds = 60f;
        public const int MaxPending = 32;

        /// <summary>True when this copy must not run its own container lists (a joined copy whose host decides, switch on).</summary>
        public static bool SkipHere(bool joinedAndHostDecides, bool switchOn) { return joinedAndHostDecides && switchOn; }

        /// <summary>The game's own test (both lists): the list has actions; "only when empty" needs no lootable item left;
        /// "on a specific item" needs that item (the taken item for the take list, an item still inside for the close list);
        /// "once" needs the container's flag not set yet.</summary>
        public static bool WillRun(bool hasActions, bool onlyWhenEmpty, bool empty, bool onSpecific, bool specificOk, bool once, bool alreadyTriggered)
        {
            if (!hasActions) return false;
            if (onlyWhenEmpty && !empty) return false;
            if (onSpecific && !specificOk) return false;
            if (once && alreadyTriggered) return false;
            return true;
        }

        public static Dictionary<string, string> Encode(string tag, string area)
        {
            return new Dictionary<string, string> { { "tag", tag ?? "" }, { "area", area ?? "" } };
        }

        public static bool Decode(Dictionary<string, string> v, out string tag, out string area)
        {
            tag = null; area = null;
            if (v == null || !v.TryGetValue("tag", out tag) || string.IsNullOrEmpty(tag)) return false;
            if (!v.TryGetValue("area", out area)) area = "";
            return true;
        }

        /// <summary>Host: joined players' closes, each run once after the delay, in the order they came.</summary>
        public sealed class Closes
        {
            public sealed class Close { public string Tag, Area; public int Player; public float At; }
            readonly List<Close> _list = new List<Close>();
            public int Dropped { get; private set; }
            public int Count { get { return _list.Count; } }

            public bool Add(string tag, string area, int player, float now)
            {
                if (_list.Count >= MaxPending) { Dropped++; return false; }
                _list.Add(new Close { Tag = tag, Area = area ?? "", Player = player, At = now });
                return true;
            }

            /// <summary>The closes due now in this area; ones too old or from another area are dropped.</summary>
            public List<Close> Due(float now, string area)
            {
                var due = new List<Close>();
                for (int i = 0; i < _list.Count; i++)
                {
                    Close c = _list[i];
                    bool old = now - c.At > CloseDropSeconds;
                    bool elsewhere = c.Area != "" && area != null && c.Area != area;
                    if (old || elsewhere) { Dropped++; _list.RemoveAt(i--); continue; }
                    if (now - c.At >= CloseDelaySeconds) { due.Add(c); _list.RemoveAt(i--); }
                }
                return due;
            }

            public void Clear() { _list.Clear(); }
        }

        public static string SkippedLine(bool take, string container)
        {
            return "Co-op: loot container '" + (string.IsNullOrEmpty(container) ? "?" : container) + "': its " + (take ? "item-taken" : "window-closed")
                + " actions are the host's to run; not run here" + (take ? "" : " (the host was told)");
        }

        public static string RanLine(bool take, string container, int player)
        {
            return "Co-op: loot container '" + (string.IsNullOrEmpty(container) ? "?" : container) + "': " + (take ? "item-taken" : "window-closed")
                + " actions ran on the host" + (player >= 0 ? " for player " + player.ToString(CultureInfo.InvariantCulture) : "");
        }
    }

    public static partial class Topicdrift
    {
        /// <summary>"loot.closed" (src/Loottrig.cs) was not declared when #803 and #806 met on main: a joined copy asks the host to run a close list.</summary>
        static readonly TopicPart LoottrigTopics = new TopicPart("src/Loottrig.cs").Add(
            new TopicDecl(Loottrig.Topic, TopicKind.Request));
    }
}
