using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace KingmakerCoop
{
    // Thread "statehash": compare the game's own save JSON between copies, section by section (game-free half).
    //
    // The game layer (src/Game/GameBridge.StateHash.cs) serializes one live object at a time with the game's own
    // settings (JsonSerializer.Create(DefaultJsonSettings.DefaultSettings), as SaveManager does for player.json,
    // party.json and each area's file) into a string, and hands the text to this file. Here the text is parsed,
    // normalized (values that differ between two copies that are truly in step are dropped or rounded), written out
    // canonically (object keys sorted) and hashed. Two normalized texts can be compared and the differences listed
    // with their JSON paths. No game, Unity, Steam or Newtonsoft types here, so the tests run without the game.
    // See docs/research/statehash.md for what is observed in the game's code and what is guessed.

    public enum JKind { Null, Bool, Number, String, Object, Array }

    /// <summary>A parsed JSON value. Objects keep their keys in order (Keys[i] belongs to Values[i]).</summary>
    public sealed class JNode
    {
        public JKind Kind;
        /// <summary>Number: the literal text; String: the unescaped text; Bool: "true"/"false".</summary>
        public string Text;
        public List<string> Keys;
        public List<JNode> Values;
        public List<JNode> Items;

        public static JNode Str(string s) { return new JNode { Kind = JKind.String, Text = s }; }
        public static JNode Obj() { return new JNode { Kind = JKind.Object, Keys = new List<string>(), Values = new List<JNode>() }; }
        public static JNode Arr() { return new JNode { Kind = JKind.Array, Items = new List<JNode>() }; }

        public JNode Get(string key)
        {
            if (Kind != JKind.Object) return null;
            for (int i = 0; i < Keys.Count; i++) if (Keys[i] == key) return Values[i];
            return null;
        }

        public string GetString(string key)
        {
            JNode n = Get(key);
            return n != null && (n.Kind == JKind.String || n.Kind == JKind.Number || n.Kind == JKind.Bool) ? n.Text : null;
        }
    }

    /// <summary>A small strict JSON reader and the canonical writer (keys as they are, compact, invariant).</summary>
    public static class StateJson
    {
        public static JNode Parse(string text)
        {
            if (text == null) throw new FormatException("no JSON text");
            int i = 0;
            JNode n = ParseValue(text, ref i, 0);
            SkipWs(text, ref i);
            if (i != text.Length) throw new FormatException("unexpected text after the JSON value at " + i);
            return n;
        }

        static void SkipWs(string s, ref int i)
        {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\n' || s[i] == '\r')) i++;
        }

        static JNode ParseValue(string s, ref int i, int depth)
        {
            if (depth > 2000) throw new FormatException("JSON nested too deep");
            SkipWs(s, ref i);
            if (i >= s.Length) throw new FormatException("unexpected end of JSON");
            char c = s[i];
            if (c == '{')
            {
                i++;
                JNode o = JNode.Obj();
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return o; }
                while (true)
                {
                    SkipWs(s, ref i);
                    if (i >= s.Length || s[i] != '"') throw new FormatException("expected a key at " + i);
                    string key = ParseString(s, ref i);
                    SkipWs(s, ref i);
                    if (i >= s.Length || s[i] != ':') throw new FormatException("expected ':' at " + i);
                    i++;
                    o.Keys.Add(key);
                    o.Values.Add(ParseValue(s, ref i, depth + 1));
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == '}') { i++; return o; }
                    throw new FormatException("expected ',' or '}' at " + i);
                }
            }
            if (c == '[')
            {
                i++;
                JNode a = JNode.Arr();
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return a; }
                while (true)
                {
                    a.Items.Add(ParseValue(s, ref i, depth + 1));
                    SkipWs(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == ']') { i++; return a; }
                    throw new FormatException("expected ',' or ']' at " + i);
                }
            }
            if (c == '"') return JNode.Str(ParseString(s, ref i));
            if (Match(s, i, "true")) { i += 4; return new JNode { Kind = JKind.Bool, Text = "true" }; }
            if (Match(s, i, "false")) { i += 5; return new JNode { Kind = JKind.Bool, Text = "false" }; }
            if (Match(s, i, "null")) { i += 4; return new JNode { Kind = JKind.Null }; }
            if (Match(s, i, "-Infinity")) { i += 9; return new JNode { Kind = JKind.Number, Text = "-Infinity" }; }   // #333: before the '-' of a number
            if (c == '-' || (c >= '0' && c <= '9'))
            {
                int start = i;
                i++;
                while (i < s.Length && ((s[i] >= '0' && s[i] <= '9') || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || s[i] == '+' || s[i] == '-')) i++;
                return new JNode { Kind = JKind.Number, Text = s.Substring(start, i - start) };
            }
            // Newtonsoft can write NaN and Infinity bare when FloatFormatHandling.Symbol is set; read them as numbers.
            if (Match(s, i, "NaN")) { i += 3; return new JNode { Kind = JKind.Number, Text = "NaN" }; }
            if (Match(s, i, "Infinity")) { i += 8; return new JNode { Kind = JKind.Number, Text = "Infinity" }; }
            throw new FormatException("unexpected character '" + c + "' at " + i);
        }

        static bool Match(string s, int i, string word) { return string.CompareOrdinal(s, i, word, 0, word.Length) == 0; }

        static string ParseString(string s, ref int i)
        {
            i++;   // opening quote
            StringBuilder b = null;
            int start = i;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '"')
                {
                    string r = b == null ? s.Substring(start, i - start) : b.Append(s, start, i - start).ToString();
                    i++;
                    return r;
                }
                if (c == '\\')
                {
                    if (b == null) b = new StringBuilder();
                    b.Append(s, start, i - start);
                    i++;
                    if (i >= s.Length) break;
                    char e = s[i];
                    switch (e)
                    {
                        case '"': b.Append('"'); break;
                        case '\\': b.Append('\\'); break;
                        case '/': b.Append('/'); break;
                        case 'b': b.Append('\b'); break;
                        case 'f': b.Append('\f'); break;
                        case 'n': b.Append('\n'); break;
                        case 'r': b.Append('\r'); break;
                        case 't': b.Append('\t'); break;
                        case 'u':
                            if (i + 4 >= s.Length) throw new FormatException("short \\u escape at " + i);
                            b.Append((char)int.Parse(s.Substring(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            i += 4;
                            break;
                        default: throw new FormatException("bad escape at " + i);
                    }
                    i++;
                    start = i;
                    continue;
                }
                i++;
            }
            throw new FormatException("unterminated string");
        }

        /// <summary>Compact JSON. With sortKeys, object keys in ordinal order (the canonical form that is hashed).</summary>
        public static string Write(JNode n, bool sortKeys)
        {
            var b = new StringBuilder();
            Write(n, b, sortKeys);
            return b.ToString();
        }

        public static void Write(JNode n, StringBuilder b, bool sortKeys)
        {
            if (n == null) { b.Append("null"); return; }
            switch (n.Kind)
            {
                case JKind.Null: b.Append("null"); return;
                case JKind.Bool: case JKind.Number: b.Append(n.Text); return;
                case JKind.String: WriteString(n.Text, b); return;
                case JKind.Array:
                    b.Append('[');
                    for (int i = 0; i < n.Items.Count; i++) { if (i > 0) b.Append(','); Write(n.Items[i], b, sortKeys); }
                    b.Append(']');
                    return;
                case JKind.Object:
                    b.Append('{');
                    IEnumerable<int> order = Enumerable.Range(0, n.Keys.Count);
                    if (sortKeys) order = order.OrderBy(i => n.Keys[i], StringComparer.Ordinal);
                    bool first = true;
                    foreach (int i in order)
                    {
                        if (!first) b.Append(',');
                        first = false;
                        WriteString(n.Keys[i], b);
                        b.Append(':');
                        Write(n.Values[i], b, sortKeys);
                    }
                    b.Append('}');
                    return;
            }
        }

        public static void WriteString(string s, StringBuilder b)
        {
            b.Append('"');
            foreach (char c in s ?? "")
            {
                switch (c)
                {
                    case '"': b.Append("\\\""); break;
                    case '\\': b.Append("\\\\"); break;
                    case '\n': b.Append("\\n"); break;
                    case '\r': b.Append("\\r"); break;
                    case '\t': b.Append("\\t"); break;
                    default:
                        if (c < 0x20) b.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else b.Append(c);
                        break;
                }
            }
            b.Append('"');
        }
    }

    /// <summary>
    /// What the normalizer drops, rounds and reorders. Default() is the list worked out from the game's types (see
    /// docs/research/statehash.md); each entry says whether the game's code showed it (observed) or it is expected
    /// (guessed). A first in-game run will show which guessed entries are needed and which values are missing.
    /// </summary>
    public sealed class StateHashRules
    {
        /// <summary>Keys dropped wherever they appear.</summary>
        public HashSet<string> DropKeys = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>"TypePart:key": the key is dropped only in objects whose "$type" contains TypePart.</summary>
        public List<KeyValuePair<string, string>> TypedDrops = new List<KeyValuePair<string, string>>();
        /// <summary>"owner/member": the member is dropped only inside an object that sits under that key.</summary>
        public HashSet<string> DropsUnder = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Keys whose array value is a set: its elements are sorted (by their canonical text).</summary>
        public HashSet<string> UnorderedKeys = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Keys whose null value is read as an empty array (the game treats both the same).</summary>
        public HashSet<string> NullIsEmpty = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>Decimal places kept for numbers with a fraction or exponent (integers are left exact). Negative: no rounding.</summary>
        public int Decimals = 2;
        /// <summary>TimeSpan strings ("d.hh:mm:ss.fffffff") are rounded to this many seconds. 0: left as they are.</summary>
        public int TimeSpanSeconds = 6;
        /// <summary>Exact string values replaced (a client's own unit ids -> the host's ids for the same unit).</summary>
        public Dictionary<string, string> IdMap = new Dictionary<string, string>(StringComparer.Ordinal);
        /// <summary>Arrays whose every element is {"Key":..,"Value":..} (the game's DictionaryConverter) are sorted by Key.</summary>
        public bool SortKeyValueArrays = true;
        /// <summary>"$type" values are cut at the first ',' (the assembly name is the same on every copy).</summary>
        public bool ShortTypes = true;
        /// <summary>Types whose "$type" member is dropped (compared on the short name): the game's converter writes it or not
        /// by a mode flag of its own, not by the value (see Default()).</summary>
        public HashSet<string> DropTypeTagOf = new HashSet<string>(StringComparer.Ordinal);
        /// <summary>
        /// Objects that sit at two or more kept places (written in full at one, as {"$ref"} at the others) are written as
        /// their label at every place, and their content once under "#shared" at the root, keyed by the label. Which
        /// place gets the full object depends on the order the serializer met them, which can differ between copies;
        /// this way it does not matter. Objects at one kept place stay in place (a lone $ref is replaced by the content).
        /// </summary>
        public bool HoistShared = true;
        /// <summary>Array keys whose items at these indexes are read as null (a fixed-slot array where only some slots are state).</summary>
        public Dictionary<string, int[]> BlankItems = new Dictionary<string, int[]>(StringComparer.Ordinal);

        public StateHashRules Drop(params string[] keys) { foreach (string k in keys) DropKeys.Add(k); return this; }
        public StateHashRules DropIn(string typePart, string key) { TypedDrops.Add(new KeyValuePair<string, string>(typePart, key)); return this; }
        public StateHashRules DropUnder(string owner, string key) { DropsUnder.Add(owner + "/" + key); return this; }
        public StateHashRules Unordered(params string[] keys) { foreach (string k in keys) UnorderedKeys.Add(k); return this; }
        public StateHashRules NullAsEmpty(params string[] keys) { foreach (string k in keys) NullIsEmpty.Add(k); return this; }
        public StateHashRules BlankAt(string key, params int[] indexes) { BlankItems[key] = indexes; return this; }

        public StateHashRules Clone()
        {
            return new StateHashRules
            {
                DropKeys = new HashSet<string>(DropKeys, StringComparer.Ordinal),
                TypedDrops = new List<KeyValuePair<string, string>>(TypedDrops),
                DropsUnder = new HashSet<string>(DropsUnder, StringComparer.Ordinal),
                UnorderedKeys = new HashSet<string>(UnorderedKeys, StringComparer.Ordinal),
                NullIsEmpty = new HashSet<string>(NullIsEmpty, StringComparer.Ordinal),
                Decimals = Decimals, TimeSpanSeconds = TimeSpanSeconds,
                IdMap = new Dictionary<string, string>(IdMap, StringComparer.Ordinal),
                SortKeyValueArrays = SortKeyValueArrays, ShortTypes = ShortTypes, HoistShared = HoistShared,
                DropTypeTagOf = new HashSet<string>(DropTypeTagOf, StringComparer.Ordinal),
                BlankItems = new Dictionary<string, int[]>(BlankItems, StringComparer.Ordinal),
            };
        }

        /// <summary>The rules for Kingmaker 2.1.7b save JSON (see the comments for what is observed and what guessed).</summary>
        public static StateHashRules Default()
        {
            var r = new StateHashRules();
            // Observed in the IL: written only by Fact.PreSave (and Dispose), read by PostLoad. Outside a save it holds
            // whatever the last save on that copy left there, so two in-step copies differ. The mod does not call PreSave.
            r.Drop("m_ComponentsData");
            // Observed [JsonProperty] members of UnitEntityData that move all the time or are local: the mod corrects
            // positions itself (snapshots), and these never agree to the last digit between two copies.
            r.Drop("Position", "PreviousPosition", "LastMoveTime", "DesiredOrientation", "m_Orientation", "TimeToNextRoundTick",
                   "m_SavedRagdoll", "CachedPerceptionRoll");
            // Observed members; guessed to be per-copy (UI layout, the camera, real time played, local perception rolls).
            r.Drop("UISettings", "m_CameraPos", "RealTime", "LastPerceptionRollRank");
            // Guessed: the inventory slot an item is shown in (the mod copies inventories by content, not by slot), and
            // an item's creation time (items the mod makes on a client are made at the client's game time).
            r.Drop("m_InventorySlotIndex");
            r.DropIn("ItemEntity", "Time");
            // Observed list members whose order is the order things were added on that copy: facts and buffs (the mod
            // adds the host's buffs later on a client), items, entities, perception-rolled locations (a HashSet),
            // stat modifiers.
            r.Unordered("m_Facts", "m_Items", "m_EntityData", "PerceptionRolledLocations", "PersistentModifierList");
            // Observed in game run C (logs/statehash-*.txt): every one of 119 differing area items was a dead kobold whose
            // only difference was State.Prone.Duration, the time it has lain on the ground, which each copy counts on
            // its own (host 3666 s, here 3654 s); and UnitPartWeariness.LastStackTime of the party (fatigue's own clock).
            r.DropUnder("Prone", "Duration");
            r.Drop("LastStackTime");
            // Observed in game run E (reports, area round): the ambient idle cutscenes of the area (CutscenePlayerData) differ only in
            // PlayTime, the seconds each copy has played them (host 10590 s, here 10453 s); every copy counts it from its own load.
            r.DropIn("CutscenePlayerData", "PlayTime");
            // Observed in game run F (reports, area round): every dead kobold the earlier scenarios left differs in State.DeathTime
            // (host ts:103518, here ts:103476): the game time at which each copy applied the death, not part of what happened.
            r.DropUnder("State", "DeathTime");
            // Observed in game run q886 (reports, 2026-12-09): on the host every MechanicsContext.Direction (a Vector3) had a
            // "$type", on the joined copy none (party 7 of 7 and area 22 items differed only by that, as far as the log shows).
            // IL (2.1.7b): Vector3Converter (and QuaternionConverter) write "$type" only while their OutputFullType flag is on;
            // DictionaryConverter.WriteJson sets it on and back without try/finally on one shared converter, so a save that
            // threw or ran on two threads at once can leave it on for the session on one copy. A format mode, not state.
            r.DropTypeTagOf.Add("UnityEngine.Vector3");
            r.DropTypeTagOf.Add("UnityEngine.Quaternion");
            // Same run: an activatable ability's TimeToNextRound (a float the copy counts down each frame, like
            // TimeToNextRoundTick above) was 2.2 on the host and 2.26 here. Guessed per-copy (frame timing), as that one.
            r.Drop("TimeToNextRound");
            // Observed in verify round 1 (q930002, reports, 2026-12-09): Amiri's rage differed only in m_TurnOnTime (host ts:714,
            // here ts:708). IL (2.1.7b): set_IsOn writes the game time of the switch on that copy (Stop clears it), and the one
            // reader, OnTurnOn, only orders the unit's toggles of one group to switch the oldest off. A joined copy takes the
            // host's on/off (src/Togglesync.cs) up to a second later, so the time is each copy's own, like DeathTime above.
            r.Drop("m_TurnOnTime");
            // Same run: Ekundayo's skills differed only in PersistentModifierList (host [], here null). IL: the getter is null
            // while m_ModifierList has no key and [] once a key was added and its modifiers removed again; the setter reads
            // null as empty (EmptyIfNull). Both load the same, so the two are compared as one.
            r.NullAsEmpty("PersistentModifierList");
            // Observed in PC round h (q940x002, reports, 2026-12-10): a dropped bag's m_SavedPosition (host 19.03,-5.83,23.22,
            // here 0). IL (2.1.7b): DroppedLoot.EntityData, CampPlaceView.CampPlaceData and DynamicMapObjectView.EntityData write
            // it only in PreSave (from the view's transform) and read it only when making the view on a load; the host had
            // saved since the bag was made, a joined copy never saves. Where the object is shows in its view, not here.
            r.Drop("m_SavedPosition");
            // Same run, a dead kobold: m_IsDeathRevealed (host false, here true). IL: set only by UnitEntityView.HandleDeath and
            // OnVisibilityChanged, the view's record that this copy showed the death. And GiveExperienceOnDeath (host true,
            // here false): a joined copy clears it on purpose before a correction may kill the unit, so the game does not give
            // experience twice (GameBridge.ApplySnapshot); experience is compared as the party's own totals.
            r.Drop("m_IsDeathRevealed", "GiveExperienceOnDeath");
            // Observed in the PC rerun of 2026-12-13 (reports, normal frame rate): Amiri's Fatigued after her rage differed
            // only in m_Context.m_SharedValues[2] and its ParentContext's (host 10, here 12); its m_EndTime was the same. IL
            // (2.1.7b): AbilitySharedValue 2 is Duration and 3 DurationSecond; ContextActionApplyBuff reads them once, when it
            // puts the buff on, to work out the end time. Each copy worked it out from its own rage (switched on and off up
            // to a second apart, src/Togglesync.cs); the end time is then the host's. The other slots (Damage, Heal,
            // StatBonus, DamageBonus, ...) can be read again by a buff's components each round and stay compared.
            r.BlankAt("m_SharedValues", 2, 3);
            // Same run: three map objects differed only in WasHighlightedOnReveal and m_IsRevealed (host true, here false).
            // IL: m_IsRevealed is set by FogOfWarController.Tick from what that copy's fog of war shows, and
            // WasHighlightedOnReveal by the view's ForceHighlightOnReveal and the highlight controller's Tick (the flash the
            // first time it is seen). Both are that copy's view of the map. Units' m_IsRevealed did not differ and stays.
            r.DropIn("MapObjectEntityData", "m_IsRevealed");
            r.Drop("WasHighlightedOnReveal");
            return r;
        }
    }

    /// <summary>Per-item hashes of one section, and how two of them compare.</summary>
    public sealed class StateHashComparison
    {
        public List<string> Same = new List<string>(), Differ = new List<string>(), OnlyHost = new List<string>(), OnlyHere = new List<string>();
        public bool InStep { get { return Differ.Count == 0 && OnlyHost.Count == 0 && OnlyHere.Count == 0; } }

        public string Summary(int show = 5)
        {
            if (InStep) return "in step (" + Same.Count + " items)";
            var parts = new List<string> { Same.Count + " same" };
            if (Differ.Count > 0) parts.Add(Differ.Count + " differ: " + Show(Differ, show));
            if (OnlyHost.Count > 0) parts.Add(OnlyHost.Count + " only on the host: " + Show(OnlyHost, show));
            if (OnlyHere.Count > 0) parts.Add(OnlyHere.Count + " only here: " + Show(OnlyHere, show));
            return string.Join("; ", parts.ToArray());
        }

        static string Show(List<string> l, int n) { return string.Join(", ", l.Take(n).ToArray()) + (l.Count > n ? ", ..." : ""); }
    }

    public static class StateHash
    {
        /// <summary>A normalized copy of a parsed save-JSON value (the input is left alone).</summary>
        public static JNode Normalize(JNode raw, StateHashRules rules)
        {
            var c = new NormCtx { Rules = rules ?? new StateHashRules() };
            CollectIds(raw, c.Ids);
            if (c.Rules.HoistShared)
            {
                c.RootId = raw != null && raw.Kind == JKind.Object ? raw.GetString("$id") : null;
                Count(raw, null, c, new HashSet<string>(StringComparer.Ordinal));
                if (c.RootId != null) c.Stack.Add(c.RootId);
            }
            // The root is written in place (a reference back to it is its label).
            JNode result = c.Rules.HoistShared && raw != null && raw.Kind == JKind.Object ? NormObject(raw, c, null) : Norm(raw, c, null);
            if (c.Hoisted.Count == 0) return result;
            // "#shared": label -> the content (several objects with the same label: their contents, sorted).
            var byLabel = new SortedDictionary<string, List<JNode>>(StringComparer.Ordinal);
            foreach (KeyValuePair<string, JNode> kv in c.Hoisted)
            {
                string label = RefLabel(c.Ids[kv.Key], c.Rules);
                List<JNode> l;
                if (!byLabel.TryGetValue(label, out l)) byLabel[label] = l = new List<JNode>();
                l.Add(kv.Value);
            }
            JNode shared = JNode.Obj();
            foreach (KeyValuePair<string, List<JNode>> kv in byLabel)
            {
                shared.Keys.Add(kv.Key);
                if (kv.Value.Count == 1) shared.Values.Add(kv.Value[0]);
                else
                {
                    JNode a = JNode.Arr();
                    a.Items = kv.Value.OrderBy(x => StateJson.Write(x, true), StringComparer.Ordinal).ToList();
                    shared.Values.Add(a);
                }
            }
            if (result.Kind != JKind.Object)
            {
                JNode wrap = JNode.Obj();
                wrap.Keys.Add("#root"); wrap.Values.Add(result);
                result = wrap;
            }
            result.Keys.Add("#shared"); result.Values.Add(shared);
            return result;
        }

        sealed class NormCtx
        {
            public StateHashRules Rules;
            public readonly Dictionary<string, JNode> Ids = new Dictionary<string, JNode>(StringComparer.Ordinal);
            /// <summary>How many kept places (full object or $ref) point at each $id, over what is reachable from the root.</summary>
            public readonly Dictionary<string, int> Places = new Dictionary<string, int>(StringComparer.Ordinal);
            /// <summary>The smallest key an object sits under (a hoisted wrapped collection keeps an unordered key).</summary>
            public readonly Dictionary<string, string> PlaceKey = new Dictionary<string, string>(StringComparer.Ordinal);
            public string RootId;
            /// <summary>$ids being written right now (a reference back to one of them is written as its label).</summary>
            public readonly HashSet<string> Stack = new HashSet<string>(StringComparer.Ordinal);
            /// <summary>$id -> normalized content of the objects written once under "#shared".</summary>
            public readonly Dictionary<string, JNode> Hoisted = new Dictionary<string, JNode>(StringComparer.Ordinal);
        }

        static bool Kept(NormCtx c, string type, string key, string owner)
        {
            if (key == "$id" || c.Rules.DropKeys.Contains(key)) return false;
            if (owner != null && c.Rules.DropsUnder.Count > 0 && c.Rules.DropsUnder.Contains(owner + "/" + key)) return false;
            return type == null || !DroppedIn(c.Rules, type, key);
        }

        /// <summary>
        /// Counts the kept places of every $id. Each object's members are walked once, whether it was met in full or
        /// through a $ref first, and members the rules drop are not walked: so the counts depend only on which objects
        /// point at which, not on where the serializer happened to write each object in full.
        /// </summary>
        static void Count(JNode n, string key, NormCtx c, HashSet<string> walked)
        {
            if (n == null) return;
            if (n.Kind == JKind.Array) { foreach (JNode v in n.Items) Count(v, null, c, walked); return; }
            if (n.Kind != JKind.Object) return;
            string r = n.GetString("$ref");
            JNode target = n;
            string id;
            if (r != null && n.Keys.Count == 1) { id = r; c.Ids.TryGetValue(r, out target); }
            else id = n.GetString("$id");
            if (id != null)
            {
                int k;
                c.Places.TryGetValue(id, out k);
                c.Places[id] = k + 1;
                string had;
                if (key != null && (!c.PlaceKey.TryGetValue(id, out had) || string.CompareOrdinal(key, had) < 0)) c.PlaceKey[id] = key;
                if (!walked.Add(id)) return;
            }
            if (target == null) return;
            string type = target.GetString("$type");
            for (int i = 0; i < target.Keys.Count; i++)
                if (Kept(c, type, target.Keys[i], key)) Count(target.Values[i], target.Keys[i] == "$values" ? key : target.Keys[i], c, walked);
        }

        /// <summary>
        /// For an object that has a $id (met in full or as a $ref): its label if it is written elsewhere (under
        /// "#shared", or it is the root, or an object being written around this place), null if it goes here in full.
        /// </summary>
        static JNode SharedLabel(NormCtx c, string id)
        {
            JNode target;
            if (!c.Ids.TryGetValue(id, out target)) return JNode.Str(ExternalLabel(id, c.Rules));   // (Norm handles a missing target first)
            int k;
            if (id != c.RootId && c.Places.TryGetValue(id, out k) && k >= 2) { Hoist(c, id); return JNode.Str(RefLabel(target, c.Rules)); }
            if (id == c.RootId || c.Stack.Contains(id)) return JNode.Str(RefLabel(target, c.Rules));
            return null;
        }

        static void Hoist(NormCtx c, string id)
        {
            if (id == c.RootId || c.Hoisted.ContainsKey(id)) return;
            c.Hoisted[id] = null;   // placeholder: a reference inside its own content stops here
            string key;
            c.PlaceKey.TryGetValue(id, out key);
            c.Stack.Add(id);
            c.Hoisted[id] = NormObject(c.Ids[id], c, key);
            c.Stack.Remove(id);
        }

        /// <summary>Parse, normalize and write canonically. Throws FormatException for text that is not JSON.</summary>
        public static string NormalizeText(string json, StateHashRules rules)
        {
            return StateJson.Write(Normalize(StateJson.Parse(json), rules), true);
        }

        /// <summary>64-bit FNV-1a of the text's UTF-16 code units, as 16 hex digits (the same on every machine).</summary>
        public static string Hash(string canonical)
        {
            unchecked
            {
                ulong h = 14695981039346656037UL;
                foreach (char c in canonical ?? "")
                {
                    h ^= (byte)c; h *= 1099511628211UL;
                    h ^= (byte)(c >> 8); h *= 1099511628211UL;
                }
                return h.ToString("x16", CultureInfo.InvariantCulture);
            }
        }

        static void CollectIds(JNode n, Dictionary<string, JNode> ids)
        {
            if (n == null) return;
            if (n.Kind == JKind.Object)
            {
                string id = n.GetString("$id");
                if (id != null && !ids.ContainsKey(id)) ids[id] = n;
                foreach (JNode v in n.Values) CollectIds(v, ids);
            }
            else if (n.Kind == JKind.Array) foreach (JNode v in n.Items) CollectIds(v, ids);
        }

        /// <summary>
        /// What a {"$ref": id} stands for: the target's UniqueId (entities, unit references), else its blueprint, else
        /// its type. The counter Newtonsoft gives ($id "1", "2", ... in the order objects are met) is not used: one
        /// object more early on one copy would shift every later number.
        /// </summary>
        static string RefLabel(JNode target, StateHashRules rules)
        {
            if (target == null) return "#ref:?";
            string s = target.GetString("UniqueId") ?? target.GetString("m_UniqueId");
            if (s != null) return "#ref:" + MapId(s, rules);
            s = target.GetString("Blueprint");
            if (s != null) return "#ref:bp:" + s;
            s = target.GetString("$type");
            if (s != null) return "#ref:" + ShortType(s);
            return "#ref:object";
        }

        /// <summary>A $ref to an object written outside this item: "ext:<kind>:<id>" (the mod's own references to the
        /// section's other items, GameBridge.StateHash.cs ShRefs) keeps its kind and the id, mapped to the host's;
        /// anything else is unknown.</summary>
        static string ExternalLabel(string id, StateHashRules rules)
        {
            if (id == null || !id.StartsWith("ext:", StringComparison.Ordinal)) return RefLabel(null, rules);
            int k = id.LastIndexOf(':');
            return "#ref:" + id.Substring(0, k + 1) + MapId(id.Substring(k + 1), rules);
        }

        static string MapId(string s, StateHashRules rules)
        {
            string mapped;
            return rules.IdMap.Count > 0 && rules.IdMap.TryGetValue(s, out mapped) ? mapped : s;
        }

        static string ShortType(string t)
        {
            // "Type, Assembly, Version=..." and generic "List`1[[Arg, Assembly, ...]], mscorlib": every ", ..." part up
            // to the next ']' (or the end) is an assembly name; "],[" between type arguments has no space and stays.
            if (t.IndexOf(", ", StringComparison.Ordinal) < 0) return t;
            var b = new StringBuilder(t.Length);
            for (int i = 0; i < t.Length; i++)
            {
                if (t[i] == ',' && i + 1 < t.Length && t[i + 1] == ' ')
                {
                    while (i < t.Length && t[i] != ']') i++;
                    if (i < t.Length) b.Append(']');
                    continue;
                }
                b.Append(t[i]);
            }
            return b.ToString();
        }

        static JNode Norm(JNode n, NormCtx c, string key)
        {
            StateHashRules rules = c.Rules;
            if (n == null) return new JNode { Kind = JKind.Null };
            switch (n.Kind)
            {
                case JKind.Null: return key != null && rules.NullIsEmpty.Contains(key) ? JNode.Arr() : n;
                case JKind.Bool: return n;
                case JKind.Number: return new JNode { Kind = JKind.Number, Text = RoundNumber(n.Text, rules.Decimals) };
                case JKind.String: return JNode.Str(NormString(n.Text, rules));
                case JKind.Array:
                {
                    JNode a = JNode.Arr();
                    foreach (JNode item in n.Items) a.Items.Add(Norm(item, c, null));
                    int[] blank;
                    if (key != null && rules.BlankItems.TryGetValue(key, out blank))
                        foreach (int i in blank) if (i >= 0 && i < a.Items.Count) a.Items[i] = new JNode { Kind = JKind.Null };
                    bool keyed = rules.SortKeyValueArrays && a.Items.Count > 0 && a.Items.All(IsKeyValue);
                    if (keyed) a.Items = a.Items.OrderBy(x => StateJson.Write(x.Get("Key"), true), StringComparer.Ordinal).ThenBy(x => StateJson.Write(x, true), StringComparer.Ordinal).ToList();
                    else if (key != null && rules.UnorderedKeys.Contains(key)) a.Items = a.Items.OrderBy(x => StateJson.Write(x, true), StringComparer.Ordinal).ToList();
                    return a;
                }
                case JKind.Object:
                {
                    string r = n.GetString("$ref");
                    if (r != null && n.Keys.Count == 1)
                    {
                        JNode target;
                        c.Ids.TryGetValue(r, out target);
                        if (target == null) return JNode.Str(ExternalLabel(r, rules));
                        if (!rules.HoistShared) return JNode.Str(RefLabel(target, rules));
                        JNode label = SharedLabel(c, r);
                        if (label != null) return label;
                        // The only kept place of an object written in full somewhere dropped (or met in full there on
                        // the other copy): its content goes here.
                        c.Stack.Add(r);
                        JNode inlined = NormObject(target, c, key);
                        c.Stack.Remove(r);
                        return inlined;
                    }
                    string id = rules.HoistShared ? n.GetString("$id") : null;
                    if (id != null)
                    {
                        JNode label = SharedLabel(c, id);
                        if (label != null) return label;
                        c.Stack.Add(id);
                        JNode o = NormObject(n, c, key);
                        c.Stack.Remove(id);
                        return o;
                    }
                    return NormObject(n, c, key);
                }
            }
            return n;
        }

        /// <summary>An object's kept members, normalized (no $id; "$values" keeps the owner's key).</summary>
        static JNode NormObject(JNode n, NormCtx c, string key)
        {
            StateHashRules rules = c.Rules;
            string type = n.GetString("$type");
            JNode o = JNode.Obj();
            for (int i = 0; i < n.Keys.Count; i++)
            {
                string k = n.Keys[i];
                if (!Kept(c, type, k, key)) continue;
                if (k == "$type" && rules.DropTypeTagOf.Count > 0 && n.Values[i].Kind == JKind.String && rules.DropTypeTagOf.Contains(ShortType(n.Values[i].Text))) continue;
                JNode v;
                if (k == "$type" && rules.ShortTypes && n.Values[i].Kind == JKind.String) v = JNode.Str(ShortType(n.Values[i].Text));
                else if (k == "$values") v = Norm(n.Values[i], c, key);   // a wrapped collection keeps its owner's key
                else v = Norm(n.Values[i], c, k);
                o.Keys.Add(k); o.Values.Add(v);
            }
            return o;
        }

        static bool DroppedIn(StateHashRules rules, string type, string key)
        {
            foreach (KeyValuePair<string, string> d in rules.TypedDrops)
                if (d.Value == key && type.IndexOf(d.Key, StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        static bool IsKeyValue(JNode x)
        {
            if (x == null || x.Kind != JKind.Object || x.Keys.Count != 2) return false;
            return (x.Keys[0] == "Key" && x.Keys[1] == "Value") || (x.Keys[0] == "Value" && x.Keys[1] == "Key");
        }

        static string NormString(string s, StateHashRules rules)
        {
            s = MapId(s, rules);
            if (rules.TimeSpanSeconds > 0)
            {
                double seconds;
                if (TryTimeSpan(s, out seconds))
                {
                    double q = Math.Round(seconds / rules.TimeSpanSeconds, MidpointRounding.AwayFromZero) * rules.TimeSpanSeconds;
                    return "ts:" + q.ToString("0", CultureInfo.InvariantCulture);
                }
            }
            return s;
        }

        /// <summary>"[-][d.]hh:mm:ss[.fffffff]" as Newtonsoft writes a TimeSpan (TimeSpan.ToString()).</summary>
        public static bool TryTimeSpan(string s, out double seconds)
        {
            seconds = 0;
            if (string.IsNullOrEmpty(s) || s.Length < 8 || s.Length > 26) return false;
            int i = 0;
            bool neg = s[0] == '-';
            if (neg) i++;
            // optional days
            int colon = s.IndexOf(':');
            if (colon < 0) return false;
            string head = s.Substring(i, colon - i);
            long days = 0;
            int dot = head.IndexOf('.');
            string hh = head;
            if (dot >= 0)
            {
                if (!AllDigits(head.Substring(0, dot)) || !long.TryParse(head.Substring(0, dot), NumberStyles.None, CultureInfo.InvariantCulture, out days)) return false;
                hh = head.Substring(dot + 1);
            }
            if (hh.Length != 2 || !AllDigits(hh)) return false;
            string rest = s.Substring(colon + 1);
            if (rest.Length < 5 || rest[2] != ':' || !AllDigits(rest.Substring(0, 2)) || !AllDigits(rest.Substring(3, 2))) return false;
            double frac = 0;
            if (rest.Length > 5)
            {
                if (rest[5] != '.' || rest.Length == 6 || !AllDigits(rest.Substring(6))) return false;
                frac = double.Parse("0." + rest.Substring(6), CultureInfo.InvariantCulture);
            }
            seconds = days * 86400.0 + int.Parse(hh, CultureInfo.InvariantCulture) * 3600.0 + int.Parse(rest.Substring(0, 2), CultureInfo.InvariantCulture) * 60.0
                + int.Parse(rest.Substring(3, 2), CultureInfo.InvariantCulture) + frac;
            if (neg) seconds = -seconds;
            return true;
        }

        static bool AllDigits(string s) { if (s.Length == 0) return false; foreach (char c in s) if (c < '0' || c > '9') return false; return true; }

        /// <summary>Integers stay exact; numbers with a fraction or exponent are rounded to the given decimals.</summary>
        public static string RoundNumber(string text, int decimals)
        {
            if (decimals < 0 || text.IndexOfAny(new[] { '.', 'e', 'E' }) < 0) return text;
            double d;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out d) || double.IsNaN(d) || double.IsInfinity(d)) return text;
            double r = Math.Round(d, Math.Min(decimals, 15), MidpointRounding.AwayFromZero);
            if (r == 0) r = 0;   // no "-0"
            return r.ToString("0." + new string('#', Math.Max(1, decimals)), CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------ differences

        /// <summary>
        /// Where two normalized values differ, one line per place: "path: host=X here=Y", "path: only on the host (X)",
        /// "path: only here (Y)". Arrays whose objects all carry a distinct UniqueId, m_UniqueId, Key or Blueprint are
        /// matched by it (path "[UniqueId=...]"); other arrays by position. At most max lines (plus a "... more" line).
        /// </summary>
        public static List<string> Diff(JNode host, JNode here, int max = 50)
        {
            var lines = new List<string>();
            int total = 0;
            DiffInto(host, here, "", lines, max, ref total);
            if (total > lines.Count) lines.Add("... " + (total - lines.Count) + " more");
            return lines;
        }

        static void Add(List<string> lines, int max, ref int total, string line) { total++; if (lines.Count < max) lines.Add(line); }

        static string Short(JNode n)
        {
            string s = StateJson.Write(n, true);
            return s.Length > 80 ? s.Substring(0, 77) + "..." : s;
        }

        static string Path(string at, string key) { return at.Length == 0 ? key : at + "." + key; }

        static void DiffInto(JNode h, JNode m, string at, List<string> lines, int max, ref int total)
        {
            string p = at.Length == 0 ? "(root)" : at;
            if (h == null && m == null) return;
            if (h == null) { Add(lines, max, ref total, p + ": only here (" + Short(m) + ")"); return; }
            if (m == null) { Add(lines, max, ref total, p + ": only on the host (" + Short(h) + ")"); return; }
            if (h.Kind != m.Kind || (h.Kind != JKind.Object && h.Kind != JKind.Array))
            {
                if (h.Kind != m.Kind || h.Text != m.Text) Add(lines, max, ref total, p + ": host=" + Short(h) + " here=" + Short(m));
                return;
            }
            if (h.Kind == JKind.Object)
            {
                var keys = new SortedSet<string>(h.Keys, StringComparer.Ordinal);
                keys.UnionWith(m.Keys);
                foreach (string k in keys) DiffInto(h.Get(k), m.Get(k), Path(at, k), lines, max, ref total);
                return;
            }
            string by = MatchKey(h.Items, m.Items);
            if (by != null)
            {
                var hm = h.Items.ToDictionary(x => x.GetString(by), StringComparer.Ordinal);
                var mm = m.Items.ToDictionary(x => x.GetString(by), StringComparer.Ordinal);
                var keys = new SortedSet<string>(hm.Keys, StringComparer.Ordinal);
                keys.UnionWith(mm.Keys);
                foreach (string k in keys)
                {
                    JNode a, b;
                    hm.TryGetValue(k, out a); mm.TryGetValue(k, out b);
                    DiffInto(a, b, at + "[" + by + "=" + k + "]", lines, max, ref total);
                }
                return;
            }
            int n = Math.Max(h.Items.Count, m.Items.Count);
            for (int i = 0; i < n; i++)
                DiffInto(i < h.Items.Count ? h.Items[i] : null, i < m.Items.Count ? m.Items[i] : null, at + "[" + i + "]", lines, max, ref total);
        }

        static readonly string[] MatchKeys = { "UniqueId", "m_UniqueId", "Key", "Blueprint" };

        static string MatchKey(List<JNode> a, List<JNode> b)
        {
            if (a.Count + b.Count == 0) return null;
            foreach (string k in MatchKeys)
            {
                if (a.Concat(b).All(x => x.Kind == JKind.Object && x.GetString(k) != null)
                    && a.Select(x => x.GetString(k)).Distinct().Count() == a.Count && b.Select(x => x.GetString(k)).Distinct().Count() == b.Count)
                    return k;
            }
            return null;
        }

        /// <summary>Differences between two canonical texts (as NormalizeText writes them).</summary>
        public static List<string> DiffText(string hostCanonical, string hereCanonical, int max = 50)
        {
            return Diff(StateJson.Parse(hostCanonical), StateJson.Parse(hereCanonical), max);
        }

        // ------------------------------------------------------------ per-item hashes of a section

        /// <summary>"item=hash" lines, sorted by item (item names must not contain '=' or a line break).</summary>
        public static string FormatSums(IDictionary<string, string> sums)
        {
            return string.Join("\n", sums.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value).ToArray());
        }

        public static Dictionary<string, string> ParseSums(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(text)) return d;
            foreach (string line in text.Split('\n'))
            {
                int eq = line.LastIndexOf('=');
                if (eq <= 0) continue;
                d[line.Substring(0, eq)] = line.Substring(eq + 1);
            }
            return d;
        }

        public static StateHashComparison Compare(IDictionary<string, string> host, IDictionary<string, string> here)
        {
            var c = new StateHashComparison();
            foreach (KeyValuePair<string, string> kv in host.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                string mine;
                if (!here.TryGetValue(kv.Key, out mine)) c.OnlyHost.Add(kv.Key);
                else if (mine == kv.Value) c.Same.Add(kv.Key);
                else c.Differ.Add(kv.Key);
            }
#if COOP_MUT
            if (!Mut.On("statehash_onlyhere_lost"))
#endif
            foreach (string k in here.Keys.Where(k => !host.ContainsKey(k)).OrderBy(k => k, StringComparer.Ordinal)) c.OnlyHere.Add(k);
            return c;
        }

        /// <summary>One hash for a whole section (over its sorted item=hash lines).</summary>
        public static string SectionHash(IDictionary<string, string> sums) { return Hash(FormatSums(sums)); }

        /// <summary>Cut a long text into parts of at most size characters (at least one part, possibly empty).</summary>
        public static List<string> Chunk(string text, int size)
        {
            var parts = new List<string>();
            text = text ?? "";
            if (size <= 0) size = 1;
            for (int i = 0; i < text.Length; i += size) parts.Add(text.Substring(i, Math.Min(size, text.Length - i)));
            if (parts.Count == 0) parts.Add("");
            return parts;
        }
    }

    /// <summary>Puts parts of a text sent in pieces back together (per key; parts may come in any order).</summary>
    public sealed class StateHashChunks
    {
        sealed class Pending { public string[] Parts; public int Have; public double At; }
        readonly Dictionary<string, Pending> _pending = new Dictionary<string, Pending>(StringComparer.Ordinal);

        public int Waiting { get { return _pending.Count; } }

        /// <summary>The whole text once every part of key has come; null before that (or for a part that does not fit).</summary>
        public string Add(string key, int part, int parts, string text, double now)
        {
            if (parts <= 0 || parts > 10000 || part < 0 || part >= parts) return null;
            Pending p;
            if (!_pending.TryGetValue(key, out p) || p.Parts.Length != parts) { p = new Pending { Parts = new string[parts] }; _pending[key] = p; }
            p.At = now;
            if (p.Parts[part] == null) { p.Parts[part] = text ?? ""; p.Have++; }
            if (p.Have < parts) return null;
            _pending.Remove(key);
            return string.Concat(p.Parts);
        }

        /// <summary>Forget texts whose last part came more than seconds ago. Returns how many were dropped.</summary>
        public int Expire(double now, double seconds)
        {
            var old = _pending.Where(kv => now - kv.Value.At > seconds).Select(kv => kv.Key).ToList();
            foreach (string k in old) _pending.Remove(k);
            return old.Count;
        }

        public void Clear() { _pending.Clear(); }
    }
}
