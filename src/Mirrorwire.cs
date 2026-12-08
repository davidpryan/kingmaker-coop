using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KingmakerCoop
{
    /// <summary>
    /// Issue #267 (switch "mirrorhost", opt-in until a game run), game-free. Mirror Image keeps its images in a unit part
    /// (UnitPartMirrorImage: image numbers 1..n in MechanicsImages and VisualImages) that the host's corrections do not
    /// carry; each copy rolled its own n and popped its own image on every attack. With the switch on, a joined copy
    /// never pops an image itself (GameBridge.Mirror.cs); the host sends, for each unit with images, the image numbers
    /// it still has, and the joined copy removes the ones the host no longer has. This class: the message, when the
    /// host sends, and which images a joined copy removes.
    /// </summary>
    public sealed class MirrorWire
    {
        public const string Topic = "mirror.state";
        /// <summary>The host sends at once on a change, a join or an area change, and otherwise this often (a lost message, a copy that loaded).</summary>
        public const double ResendSeconds = 5;
        /// <summary>A joined copy uses the host's list only while it is this fresh and from the same area.</summary>
        public const double FreshSeconds = 12;
        /// <summary>At most this many units per message (more is not a real fight; the rest wait for the next change).</summary>
        public const int MaxUnits = 64;
        /// <summary>Image numbers above this are ignored (the game's own cap is lower: AddMirrorImage.MaxCount).</summary>
        public const int MaxImage = 16;

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // host side
        string _lastSent; string _lastArea; int _lastPlayers = -1, _lastArrivals; double _sentAt = -1000;
        public int Sent { get; private set; }

        // joined side
        public Dictionary<string, List<int>> Host { get; private set; } = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        public string HostArea { get; private set; } = "";
        public double ReceivedAt { get; private set; } = -1000;
        public int Received { get; private set; }
        public bool Known { get { return Received > 0; } }

        public void Reset()
        {
            _lastSent = null; _lastArea = null; _lastPlayers = -1; _lastArrivals = 0; _sentAt = -1000; Sent = 0;
            Host = new Dictionary<string, List<int>>(StringComparer.Ordinal); HostArea = ""; ReceivedAt = -1000; Received = 0;
        }

        /// <summary>"id=1.3.4;id2=2": units sorted by id, each with its image numbers sorted; a unit with none is "id=".</summary>
        public static string Encode(IDictionary<string, IList<int>> units)
        {
            if (units == null) return "";
            var parts = new List<string>();
            foreach (var kv in units.Where(k => !string.IsNullOrEmpty(k.Key)).OrderBy(k => k.Key, StringComparer.Ordinal).Take(MaxUnits))
            {
                string id = kv.Key.Replace(';', ' ').Replace('=', ' ');
                var images = (kv.Value ?? new int[0]).Where(i => i > 0 && i <= MaxImage).Distinct().OrderBy(i => i).Select(i => i.ToString(Inv)).ToArray();
                parts.Add(id + "=" + string.Join(".", images));
            }
            return string.Join(";", parts.ToArray());
        }

        /// <summary>The reverse of Encode; null when the text cannot be read.</summary>
        public static Dictionary<string, List<int>> Decode(string text)
        {
            var d = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(text)) return d;
            foreach (string part in text.Split(';'))
            {
                if (part == "") continue;
                int eq = part.IndexOf('=');
                if (eq <= 0) return null;
                var images = new List<int>();
                foreach (string s in part.Substring(eq + 1).Split(new[] { '.' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int n;
                    if (!int.TryParse(s, NumberStyles.Integer, Inv, out n) || n <= 0 || n > MaxImage) return null;
                    if (!images.Contains(n)) images.Add(n);
                }
                images.Sort();
                d[part.Substring(0, eq)] = images;
                if (d.Count > MaxUnits) return null;
            }
            return d;
        }

        /// <summary>
        /// Host, every look: the message to send now, or null. Sent at once when a unit's images change, a unit gains
        /// or loses the part, the area changes or the number of players changes, and otherwise every ResendSeconds.
        /// </summary>
        public Dictionary<string, string> HostTick(double now, IDictionary<string, IList<int>> units, string area, int players, int arrivals = 0)
        {
            string text = Encode(units); area = area ?? "";
            bool changed = text != _lastSent || area != _lastArea || players != _lastPlayers || arrivals != _lastArrivals;
            if (!changed && now - _sentAt < ResendSeconds) return null;
            _lastSent = text; _lastArea = area; _lastPlayers = players; _lastArrivals = arrivals; _sentAt = now; Sent++;
            return new Dictionary<string, string> { { "u", text }, { "area", area } };
        }

        /// <summary>Joined copy: the host's message. False (and nothing kept) when it cannot be read.</summary>
        public bool OnMessage(Dictionary<string, string> v, double now)
        {
            if (v == null) return false;
            string text;
            if (!v.TryGetValue("u", out text)) return false;
            var d = Decode(text);
            if (d == null) return false;
            string area; v.TryGetValue("area", out area);
            Host = d; HostArea = area ?? ""; ReceivedAt = now; Received++;
            return true;
        }

        /// <summary>The host's list is fresh and from the area this copy is in.</summary>
        public bool Usable(double now, string area)
        {
#if COOP_MUT
            if (Mut.On("mirror_usable_any_area")) return Known && now - ReceivedAt <= FreshSeconds;
#endif
            return Known && now - ReceivedAt <= FreshSeconds && HostArea == (area ?? "");
        }

        /// <summary>
        /// Which images a joined copy removes from one unit: the ones it shows (visual) or counts (mechanics) that the
        /// host no longer has, highest number first, but never the last one it shows (removing that would end the buff
        /// on this copy; the host's own end of the buff arrives through the buff corrections). fewer: the host still
        /// has images this copy never had (its start roll was lower); they cannot be added here and are only reported.
        /// A unit the host does not list is not touched (its buff is the buff corrections' business).
        /// </summary>
        public static List<int> ToRemove(IList<int> host, IList<int> visualHere, IList<int> mechanicsHere, out bool fewer)
        {
            var remove = new List<int>(); fewer = false;
            if (host == null) return remove;
            var shown = (visualHere ?? new int[0]).Distinct().ToList();
            var all = shown.Concat(mechanicsHere ?? new int[0]).Distinct().OrderByDescending(i => i).ToList();
            fewer = host.Any(i => !all.Contains(i));
            int shownLeft = shown.Count;
            foreach (int i in all)
            {
                if (host.Contains(i)) continue;
                if (shown.Contains(i))
                {
#if COOP_MUT
                    if (!Mut.On("mirror_removes_last_shown"))
#endif
                    if (shownLeft <= 1) continue;
                    shownLeft--;
                }
                remove.Add(i);
            }
            return remove;
        }
    }
}
