using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace KingmakerCoop.Net
{
    public enum MsgType : byte { Hello = 1, Welcome = 2, Reject = 3, Lobby = 4, Command = 5, Pause = 6, Snapshot = 7, SaveBegin = 8, SaveChunk = 9, SaveEnd = 10, Inventory = 11, LootTake = 12, Equip = 13, Resync = 14, Digest = 15, Bot = 16, Ready = 17, Flags = 18, Game = 19,
        /// <summary>Goodbye: the sender is leaving on purpose (Text = why). Optional: a peer that never says it is noticed by silence or by the transport.</summary>
        Bye = 20,
        /// <summary>#26 (switch "snapdelta"): a snapshot as the changes since a frame the player acknowledged (Snapdelta).
        /// Sent only to a player whose copy acknowledged a numbered snapshot, so an older build never gets one.</summary>
        SnapDelta = 21 }

    public enum CommandKind : byte
    {
        // Orders a player gives: sent by the character's owner.
        Move = 1, Attack = 2, Ability = 3, Interact = 4, LootUnit = 5, ActivateAbility = 6, SwitchWeaponSet = 7, InteractUnit = 8,
        // #377: the Stop and Hold keys and buttons (SelectionManagerBase.Stop / .Hold), which act on a unit directly
        Stop = 9, Hold = 10,
        // Things the rules make a unit do: decided by the host for every unit, whoever owns it.
        AttackOfOpportunity = 20, RunAway = 21, SelfHarm = 22, DoNothing = 23
    }

    public class PlayerInfo
    {
        public int Id;
        public string Name = "";
        /// <summary>Risk B3 (protocol 18): who this player is, as an opaque tag the host makes from their party-memory key
        /// (Standin.Tag); the same person has the same tag in every session and after a rejoin. Empty when nothing tells
        /// them apart (no key, or a key-less name two players held), and for the host.</summary>
        public string Tag = "";
    }

    /// <summary>One controllable party member and the player who owns it.</summary>
    public class PartySlot
    {
        public string UnitId = "";
        public string Name = "";
        public int OwnerId;
    }

    /// <summary>A player order for one unit, in a form that can cross the network.</summary>
    public class CommandMsg
    {
        public string UnitId = "";
        public CommandKind Kind;
        public bool HasPoint;
        public float X, Y, Z;
        public float ApproachRadius;
        public string TargetUnitId = "";
        public string AbilityGuid = "";
        public string SpellbookGuid = "";
        /// <summary>Weapon set number for SwitchWeaponSet.</summary>
        public int Index;

        /// <summary>True for kinds only the host may start (see CommandKind).</summary>
        public bool HostDecided { get { return Protocol.IsHostDecided(Kind); } }
    }

    /// <summary>The party's shared belongings: how many of each item (by blueprint), gold and experience.</summary>
    public class InventoryState
    {
        public long Gold;
        public int Xp;
        public Dictionary<string, int> Items = new Dictionary<string, int>();

        /// <summary>
        /// A client has `here` copies of an item and the host `host` (fewer). Of the copies here, `loose` lie in the
        /// inventory and `onTable` on this player's sell table (#111); the rest are worn. Says how many loose copies to
        /// remove now, how many of the surplus are on the table (left alone: the deal or the cancel settles them) and how
        /// many are worn beyond that (the only ones the worn-surplus rule may take off a character).
        /// </summary>
        public static void SplitSurplus(int here, int host, int loose, int onTable, out int remove, out int table, out int worn)
        {
            int surplus = Math.Max(0, here - Math.Max(0, host));
            remove = Math.Min(Math.Max(0, loose), surplus);
            table = Math.Min(Math.Max(0, onTable), surplus - remove);
            worn = surplus - remove - table;
        }

        public bool SameAs(InventoryState other)
        {
            if (other == null || Gold != other.Gold || Xp != other.Xp || Items.Count != other.Items.Count) return false;
            foreach (var kv in Items)
            {
                int n;
                if (!other.Items.TryGetValue(kv.Key, out n) || n != kv.Value) return false;
            }
            return true;
        }
    }

    public class BuffSnapshot
    {
        public string Guid = "";
        /// <summary>Seconds remaining, or a negative number for a permanent buff.</summary>
        public float SecondsLeft;
    }

    public class UnitSnapshot
    {
        public string UnitId = "";
        public float X, Y, Z;
        public int Damage;
        public bool Dead;
        /// <summary>Dead for good: no standing up again after the fight (a party member killed outright, or on true-death difficulty).</summary>
        public bool FinallyDead;
        /// <summary>Unit blueprint, sent only for units that may need pairing with a differently-numbered local copy (summons).</summary>
        public string BlueprintGuid = "";
        /// <summary>Whether the host has this unit in combat, and which side it is on there ("" when not sent).</summary>
        public bool InCombat;
        public string FactionGuid = "";
        /// <summary>
        /// True when the host lists this unit's attack factions (always while it is in combat, and whenever they differ
        /// from its blueprint's defaults). The game decides `IsEnemy` from these, not from the unit's faction: a
        /// conversation's SwitchToEnemy, an attack on a neutral, StartCombat... only add to this set.
        /// </summary>
        public bool HasAttackFactions;
        public List<string> AttackFactions;
        /// <summary>False when the host did not list buffs for this unit (so the client leaves them alone).</summary>
        public bool HasBuffs;
        public List<BuffSnapshot> Buffs;
        /// <summary>
        /// The host's measured ground velocity of a moving unit, in metres per second (thread "feedback"). False when the
        /// unit stands, or the host is an older build. Travels in an optional block after all units (see Protocol).
        /// </summary>
        public bool HasVelocity;
        public float VX, VZ;
        /// <summary>
        /// Thread "motion" (#452): the host's movement intent for a unit whose orders run only there (null: not sent, the
        /// host's switch "motion" is off or an older host). Travels in an optional block after the velocities (Motion).
        /// </summary>
        public MotionIntent Motion;
        /// <summary>
        /// Thread "facing" (#324 item 5): the host's orientation of a standing living unit, in 256 steps of a full turn
        /// (Facing.Quant). False when not sent (moving, dead, the host's switch off, an older host). Travels in an optional
        /// block at the end of a keyframe (Facing.WriteBlock) and as the delta field Snapdelta.FFacing.
        /// </summary>
        public bool HasFacing;
        public byte Facing;
        /// <summary>
        /// Not on the wire (design docs/design/efficiency.md stage 3). The game hours at which this unit's timed buffs'
        /// SecondsLeft were measured; NaN: the hours of the frame that holds it. Lets the host keep an unchanged unit of
        /// a frame it rebuilt for a player as the same object instead of a copy with its buff times carried
        /// (Snapdelta.Merge without carrying). Units the game side makes, decodes and the joined copy's frames keep NaN.
        /// </summary>
        public double BuffHours = double.NaN;

        public UnitSnapshot() { AttackFactions = new List<string>(); Buffs = new List<BuffSnapshot>(); }
        /// <summary>Without the two lists, for a copy that sets them itself (Snapdelta.Clone).</summary>
        internal UnitSnapshot(bool bare) { }
    }

    public class Message
    {
        public MsgType Type;

        // Hello / Welcome / Reject
        public int ProtocolVersion;
        public string Text = "";      // player name (Hello) or reason (Reject)
        public int PlayerId;          // Welcome, Pause (who paused)
        public string GameVersion = "";              // Hello
        public List<string> Mods = new List<string>();  // Hello: the other mods this player runs ("id version")
        /// <summary>Hello, optional and last: this co-op mod's version and the DLC enabled in this copy (sorted).
        /// HasFingerprint is false when the sender's build did not send them.</summary>
        public bool HasFingerprint;
        public string ModVersion = "";
        public List<string> Dlcs = new List<string>();
        /// <summary>Hello: who this player is across reconnects (Steam id, or ""), so a returning player gets their characters back.</summary>
        public string PlayerKey = "";
        /// <summary>Hello, optional and last (#107): the player id this copy had in the session it is reconnecting to, or 0
        /// on a first join. The host then replaces that player's old connection at once. Older builds neither send nor read it.</summary>
        public int RejoinOf;
        /// <summary>Hello, optional and after RejoinOf (#471): JoinCheck.Encode's text (system, both-copies switches), or "".
        /// When it is sent, RejoinOf is written too (0 on a first join). Older builds neither send nor read it.</summary>
        public string JoinFacts = "";

        // Lobby / Snapshot
        public string Area = "";
        public List<PlayerInfo> Players = new List<PlayerInfo>();
        public List<PartySlot> Party = new List<PartySlot>();
        public List<UnitSnapshot> Units = new List<UnitSnapshot>();

        // Command
        public CommandMsg Command;

        // Pause
        public bool Paused;

        // SaveBegin (Text = file name, Size = total bytes) / SaveChunk (Bytes)
        public long Size;
        public byte[] Bytes;
        /// <summary>SaveChunk from DecodeSaveChunkView: the piece is Bytes[BytesOffset .. BytesOffset + BytesCount), inside the received
        /// packet, not copied. -1 (as Decode makes it): the piece is the whole of Bytes.</summary>
        public int BytesOffset, BytesCount = -1;
        public int PieceLength { get { return BytesCount >= 0 ? BytesCount : (Bytes != null ? Bytes.Length : 0); } }
        /// <summary>SaveBegin: the host asks clients to load this save as soon as it arrives.</summary>
        public bool AutoLoad;

        // Inventory (host's totals) / LootTake (what a client just picked up)
        public InventoryState Inventory;

        // Equip: UnitId plus one blueprint id per equipment slot ("" for empty)
        public string UnitId = "";
        public List<string> Slots = new List<string>();

        // Digest: the host's summary of its own state, as named values, for clients to compare with theirs
        public Dictionary<string, string> Values = new Dictionary<string, string>();
        /// <summary>Digest: sent right after something happened in the story on the host, so a client that differs should not wait.</summary>
        public bool Urgent;

        // Snapshot / Digest, optional and last (thread "time"): when the host made it, on its session clock (seconds),
        // and its game clock (hours). HasClock is false when the sender's build did not write them.
        public bool HasClock;
        public double HostTime, HostGameHours;
        /// <summary>Digest, after the clock: keys whose value changed on the host recently, with how many seconds before
        /// the digest was made (keys not listed have been stable for longer, or the sender did not say).</summary>
        public Dictionary<string, float> Ages = new Dictionary<string, float>();

        /// <summary>#26: Snapshot (optional block, 0 when absent) and SnapDelta: the host's snapshot number.</summary>
        public int Seq;
        /// <summary>SnapDelta: the acknowledged frame the delta is based on, and the changes.</summary>
        public int BaseSeq;
        public DeltaBody Delta;
    }

    public static class Protocol
    {
        public const int Version = 18;   // 18: the lobby lists each player's tag (PlayerInfo.Tag, risk B3)

        // Issue #50 / #121: the words for a refused join, shared by the host's answer to a Hello (Session) and the
        // joiner's own reading of the Steam lobby (P2PTransport), so both say the same thing.
        public static string ShownVersion(string v) { return string.IsNullOrEmpty(v) ? "(unknown)" : v; }

        /// <summary>The joiner runs another version of the mod than the host (same protocol).</summary>
        public static string ModVersionRefusalText(string hostVersion, string joinerVersion)
        {
            return "the host runs co-op mod " + hostVersion + ", you run " + ShownVersion(joinerVersion) + ": install the same version on both computers, then join again. (The host can let other versions in: \"Let a player with another version of this mod join\" in the host's mod window. Things will then go out of step in places.)";
        }

        /// <summary>Same mod version, another build of the dll (build = first 8 hex digits of its SHA-256).</summary>
        public static string BuildRefusalText(string version, string hostBuild, string joinerBuild)
        {
            return "the host runs co-op mod " + version + " build " + hostBuild + ", you run the same version but build " + joinerBuild + ": install the very same download as the host (the same zip file) on both computers, then join again. (The host can let other builds in: \"Let a player with another version of this mod join\" in the host's mod window. Things will then go out of step in places.)";
        }

        /// <summary>
        /// The joiner's network protocol is not the host's: the two builds cannot talk at all, whatever the host
        /// allows. Versions may be "" (an older build sends none); the protocol numbers are always known.
        /// </summary>
        public static string ProtocolRefusalText(string hostVersion, int hostProtocol, string joinerVersion, int joinerProtocol)
        {
            return "the host runs co-op mod " + (string.IsNullOrEmpty(hostVersion) ? "" : hostVersion + " ") + "(protocol " + hostProtocol + "), your copy "
                + (string.IsNullOrEmpty(joinerVersion) ? "" : "is " + joinerVersion + " ") + "(protocol " + joinerProtocol + "), " + (joinerProtocol < hostProtocol ? "an older" : "a newer")
                + " build that cannot talk to it: install the same zip on both computers, then join again.";
        }
        public const int DefaultPort = 7777;
        public const int MaxMessageBytes = 1 << 20;
        /// <summary>The most values Decode reads in a Game or Digest message (audit R11: the sender checks it too).</summary>
        public const int MaxGameValues = 5000;
        /// <summary>The most values Decode reads in a Flags message.</summary>
        public const int MaxFlagValues = 20000;
        public const int SaveChunkBytes = 256 * 1024;
        public const long MaxSaveBytes = 512L * 1024 * 1024;

        public static bool IsHostDecided(CommandKind kind) { return (byte)kind >= 20; }

        /// <summary>Bytes a SaveChunk message adds to its piece: the type and the length.</summary>
        public const int SaveChunkHeaderBytes = 5;

        /// <summary>
        /// #154: the same bytes as Encode of a SaveChunk holding the next count bytes of source, read straight into
        /// the message (one array of the piece's size, no copies). Throws when source ends early.
        /// </summary>
        public static byte[] EncodeSaveChunk(Stream source, int count)
        {
            if (count < 0 || count > SaveChunkBytes) throw new ArgumentOutOfRangeException("count");
            var data = new byte[SaveChunkHeaderBytes + count];
            data[0] = (byte)MsgType.SaveChunk;
            data[1] = (byte)count; data[2] = (byte)(count >> 8); data[3] = (byte)(count >> 16); data[4] = (byte)(count >> 24);
            int at = SaveChunkHeaderBytes;
            while (at < data.Length)
            {
                int n = source.Read(data, at, data.Length - at);
                if (n <= 0) throw new EndOfStreamException("the file ended " + (data.Length - at) + " bytes early");
                at += n;
            }
            return data;
        }

        // Design docs/design/efficiency.md stage 3: one stream and writer per thread for every message but a save piece,
        // reused (cleared) instead of a new MemoryStream growing by doubling and a new BinaryWriter per message. Only the
        // final ToArray allocates. Not re-entrant: EncodeInto never calls Encode. A stream that grew past PooledMax
        // after a large message is let go.
        [ThreadStatic] static MemoryStream _encStream;
        [ThreadStatic] static BinaryWriter _encWriter;
        [ThreadStatic] static bool _encBusy;
        const int PooledMax = 1 << 20;

        public static byte[] Encode(Message m)
        {
            // #154: a save piece gets its final size at once instead of doubling up to it
            if ((m.Type == MsgType.SaveChunk && m.Bytes != null) || _encBusy)
            {
                using (var ms = m.Type == MsgType.SaveChunk && m.Bytes != null ? new MemoryStream(m.Bytes.Length + 16) : new MemoryStream())
                using (var w = new BinaryWriter(ms, Encoding.UTF8))
                    return EncodeInto(m, ms, w);
            }
            if (_encStream == null) { _encStream = new MemoryStream(4096); _encWriter = new BinaryWriter(_encStream, Encoding.UTF8); }
            _encBusy = true;
            try
            {
                _encStream.SetLength(0);
                return EncodeInto(m, _encStream, _encWriter);
            }
            catch
            {
                _encStream = null; _encWriter = null;   // a half-written writer is not reused
                throw;
            }
            finally
            {
                _encBusy = false;
                if (_encStream != null && _encStream.Capacity > PooledMax) { _encStream = null; _encWriter = null; }
            }
        }

        static byte[] EncodeInto(Message m, MemoryStream ms, BinaryWriter w)
        {
            {
                w.Write((byte)m.Type);
                switch (m.Type)
                {
                    case MsgType.Hello:
                        w.Write(m.ProtocolVersion);
                        w.Write(m.Text ?? "");
                        w.Write(m.GameVersion ?? "");
                        w.Write(m.Mods.Count);
                        foreach (string mod in m.Mods) w.Write(mod ?? "");
                        w.Write(m.Area ?? "");   // where the joiner already is, or "" at the menu
                        if (m.HasFingerprint || !string.IsNullOrEmpty(m.PlayerKey) || m.RejoinOf > 0 || !string.IsNullOrEmpty(m.JoinFacts))   // the player key comes after it, so it is written when that is
                        {
                            w.Write(m.ModVersion ?? "");
                            var dlcs = (m.Dlcs ?? new List<string>()).Select(x => x ?? "").Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
                            w.Write(dlcs.Count);
                            foreach (string dlc in dlcs) w.Write(dlc);
                            w.Write(m.PlayerKey ?? "");   // optional: older builds stop before it
                            if (m.RejoinOf > 0 || !string.IsNullOrEmpty(m.JoinFacts)) w.Write(m.RejoinOf);   // optional (#107): a reconnect writes it, or 0 before the join facts
                            if (!string.IsNullOrEmpty(m.JoinFacts)) w.Write(m.JoinFacts);   // optional and last (#471): older readers stop at RejoinOf
                        }
                        break;
                    case MsgType.Bye:
                        w.Write(m.Text ?? "");
                        break;
                    case MsgType.Welcome:
                        w.Write(m.PlayerId);
                        w.Write(m.Text ?? "");
                        break;
                    case MsgType.Resync:
                        w.Write(m.Urgent);   // the client cannot play on (game-over screen): any save will do
                        if (!string.IsNullOrEmpty(m.Text)) w.Write(m.Text);   // optional (#284): "fresh" = not the save kept ready; older readers stop before it
                        break;
                    case MsgType.Bot:
                        w.Write(m.Text ?? "");
                        break;
                    case MsgType.Ready:
                        break;
                    case MsgType.Game:
                        w.Write(m.Text ?? "");
                        w.Write(m.Values.Count);
                        foreach (var kv in m.Values) { w.Write(kv.Key ?? ""); w.Write(kv.Value ?? ""); }
                        break;
                    case MsgType.Flags:
                        w.Write(m.Values.Count);
                        foreach (var kv in m.Values) { w.Write(kv.Key ?? ""); w.Write(kv.Value ?? ""); }
                        break;
                    case MsgType.Digest:
                        w.Write(m.Urgent);
                        w.Write(m.Values.Count);
                        foreach (var kv in m.Values) { w.Write(kv.Key ?? ""); w.Write(kv.Value ?? ""); }
                        if (m.HasClock)   // optional: older builds stop before it
                        {
                            w.Write(m.HostTime); w.Write(m.HostGameHours);
                            var ages = m.Ages ?? new Dictionary<string, float>();
                            w.Write(ages.Count);
                            foreach (var kv in ages) { w.Write(kv.Key ?? ""); w.Write((ushort)Math.Max(0, Math.Min(65535, Math.Round(kv.Value * 10)))); }
                        }
                        break;
                    case MsgType.Reject:
                        w.Write(m.Text ?? "");
                        break;
                    case MsgType.Lobby:
                        w.Write(m.Area ?? "");
                        w.Write(m.Players.Count);
                        foreach (var p in m.Players) { w.Write(p.Id); w.Write(p.Name ?? ""); w.Write(p.Tag ?? ""); }
                        w.Write(m.Party.Count);
                        foreach (var s in m.Party) { w.Write(s.UnitId ?? ""); w.Write(s.Name ?? ""); w.Write(s.OwnerId); }
                        break;
                    case MsgType.Command:
                        var c = m.Command;
                        w.Write(c.UnitId ?? "");
                        w.Write((byte)c.Kind);
                        w.Write(c.HasPoint);
                        w.Write(c.X); w.Write(c.Y); w.Write(c.Z);
                        w.Write(c.ApproachRadius);
                        w.Write(c.TargetUnitId ?? "");
                        w.Write(c.AbilityGuid ?? "");
                        w.Write(c.SpellbookGuid ?? "");
                        w.Write(c.Index);
                        break;
                    case MsgType.Pause:
                        w.Write(m.Paused);
                        w.Write(m.PlayerId);
                        break;
                    case MsgType.Snapshot:
                        w.Write(m.Area ?? "");
                        w.Write(m.Units.Count);
                        foreach (var u in m.Units)
                        {
                            w.Write(u.UnitId ?? "");
                            w.Write(u.X); w.Write(u.Y); w.Write(u.Z);
                            w.Write(u.Damage);
                            w.Write((byte)(u.FinallyDead ? 2 : u.Dead ? 1 : 0));
                            w.Write(u.BlueprintGuid ?? "");
                            w.Write(u.InCombat);
                            w.Write(u.FactionGuid ?? "");
                            w.Write(u.HasAttackFactions);
                            if (u.HasAttackFactions)
                            {
                                w.Write((ushort)u.AttackFactions.Count);
                                foreach (string f in u.AttackFactions) w.Write(f ?? "");
                            }
                            w.Write(u.HasBuffs);
                            if (u.HasBuffs)
                            {
                                w.Write((ushort)u.Buffs.Count);
                                foreach (var b in u.Buffs) { w.Write(b.Guid ?? ""); w.Write(b.SecondsLeft); }
                            }
                        }
                        // optional trailing blocks, in this order: the host's clock (time), then velocities (feedback)
                        bool moving = m.Units != null && m.Units.Exists(u => u.HasVelocity);
                        bool intents = Motion.Any(m.Units);   // thread "motion" (#452)
                        bool facings = Facing.Any(m.Units);   // thread "facing" (#324 item 5)
                        if (m.HasClock || moving || intents || facings || m.Seq > 0) { w.Write(m.HasClock ? m.HostTime : 0.0); w.Write(m.HasClock ? m.HostGameHours : 0.0); }
                        if (moving) WriteVelocities(w, m.Units);   // after the clock block, so the reader never mistakes one for the other
                        if (intents) Motion.WriteBlock(w, m.Units);   // after the velocities; tagged, so a reader without it stops before it
                        if (m.Seq > 0) { w.Write(Snapdelta.SeqBlockTag); w.Write(m.Seq); }   // #26: last, tagged; older readers stop before it
                        if (facings) Facing.WriteBlock(w, m.Units);   // after the keyframe number, so readers without it keep that number
                        break;
                    case MsgType.SnapDelta:
                        w.Write(m.Area ?? "");
                        w.Write(m.Seq); w.Write(m.BaseSeq);
                        w.Write(m.HostTime); w.Write(m.HostGameHours);
                        Snapdelta.WriteBody(w, m.Delta ?? new DeltaBody());
                        break;
                    case MsgType.SaveBegin:
                        w.Write(m.Text ?? "");
                        w.Write(m.Size);
                        w.Write(m.AutoLoad);
                        break;
                    case MsgType.Inventory:
                    case MsgType.LootTake:
                        w.Write(m.Inventory.Gold);
                        w.Write(m.Inventory.Xp);
                        w.Write(m.Inventory.Items.Count);
                        foreach (var kv in m.Inventory.Items) { w.Write(kv.Key); w.Write(kv.Value); }
                        break;
                    case MsgType.Equip:
                        w.Write(m.UnitId ?? "");
                        w.Write(m.Slots.Count);
                        foreach (string slot in m.Slots) w.Write(slot ?? "");
                        break;
                    case MsgType.SaveChunk:
                        w.Write(m.Bytes.Length);
                        w.Write(m.Bytes);
                        break;
                    case MsgType.SaveEnd:
                        break;
                    default:
                        throw new InvalidDataException("Unknown message type " + m.Type);
                }
                w.Flush();
                return ms.ToArray();
            }
        }

        /// <summary>
        /// A received SaveChunk without the copy Decode makes of its 256 KB piece: the message's Bytes is the packet itself and
        /// the piece is Bytes[BytesOffset, BytesOffset + BytesCount). Refuses what Decode refuses (not a SaveChunk, a count out
        /// of range, a packet shorter than its count).
        /// </summary>
        public static Message DecodeSaveChunkView(byte[] data)
        {
            if (data == null || data.Length < SaveChunkHeaderBytes || data[0] != (byte)MsgType.SaveChunk) throw new InvalidDataException("Not a save chunk");
            int n = data[1] | (data[2] << 8) | (data[3] << 16) | (data[4] << 24);   // BinaryWriter.Write(int): little endian, as ReadInt32 reads it
            if (n < 0 || n > SaveChunkBytes) throw new InvalidDataException("Bad list length " + n);
            if (data.Length - SaveChunkHeaderBytes < n) throw new InvalidDataException("Truncated save chunk");
            return new Message { Type = MsgType.SaveChunk, Bytes = data, BytesOffset = SaveChunkHeaderBytes, BytesCount = n };
        }

        public static Message Decode(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var r = new BinaryReader(ms, Encoding.UTF8))
            {
                var m = new Message { Type = (MsgType)r.ReadByte() };
                switch (m.Type)
                {
                    case MsgType.Hello:
                        m.ProtocolVersion = r.ReadInt32();
                        m.Text = r.ReadString();
                        // Older builds stop here; the version check answers them before these fields matter.
                        if (r.BaseStream.Position < r.BaseStream.Length)
                        {
                            m.GameVersion = r.ReadString();
                            int mods = ReadCount(r, 500);
                            for (int i = 0; i < mods; i++) m.Mods.Add(r.ReadString());
                            if (r.BaseStream.Position < r.BaseStream.Length) m.Area = r.ReadString();
                            if (r.BaseStream.Position < r.BaseStream.Length)
                            {
                                m.HasFingerprint = true;
                                m.ModVersion = r.ReadString();
                                int dlcs = ReadCount(r, 200);
                                for (int i = 0; i < dlcs; i++) m.Dlcs.Add(r.ReadString());
                            }
                            if (r.BaseStream.Position < r.BaseStream.Length) m.PlayerKey = r.ReadString();
                            if (r.BaseStream.Length - r.BaseStream.Position >= 4) m.RejoinOf = r.ReadInt32();
                            if (r.BaseStream.Position < r.BaseStream.Length) m.JoinFacts = r.ReadString();   // #471
                        }
                        break;
                    case MsgType.Welcome:
                        m.PlayerId = r.ReadInt32();
                        m.Text = r.ReadString();
                        break;
                    case MsgType.Resync:
                        if (r.BaseStream.Position < r.BaseStream.Length) m.Urgent = r.ReadBoolean();
                        if (r.BaseStream.Position < r.BaseStream.Length) m.Text = r.ReadString();
                        break;
                    case MsgType.Bot:
                        m.Text = r.ReadString();
                        break;
                    case MsgType.Ready:
                        break;
                    case MsgType.Bye:
                        if (r.BaseStream.Position < r.BaseStream.Length) m.Text = r.ReadString();
                        break;
                    case MsgType.Game:
                    {
                        m.Text = r.ReadString();
                        int n = ReadCount(r, MaxGameValues);
                        for (int i = 0; i < n; i++) { string key = r.ReadString(); m.Values[key] = r.ReadString(); }
                        break;
                    }
                    case MsgType.Flags:
                    {
                        int n = ReadCount(r, MaxFlagValues);
                        for (int i = 0; i < n; i++) { string key = r.ReadString(); m.Values[key] = r.ReadString(); }
                        break;
                    }
                    case MsgType.Digest:
                    {
                        m.Urgent = r.ReadBoolean();
                        int n = ReadCount(r, MaxGameValues);
                        for (int i = 0; i < n; i++) { string key = r.ReadString(); m.Values[key] = r.ReadString(); }
                        if (r.BaseStream.Position < r.BaseStream.Length)
                        {
                            m.HasClock = true;
                            m.HostTime = r.ReadDouble(); m.HostGameHours = r.ReadDouble();
                            int ages = ReadCount(r, MaxGameValues);
                            for (int i = 0; i < ages; i++) { string key = r.ReadString(); m.Ages[key] = r.ReadUInt16() / 10f; }
                        }
                        break;
                    }
                    case MsgType.Reject:
                        m.Text = r.ReadString();
                        break;
                    case MsgType.Lobby:
                    {
                        m.Area = r.ReadString();
                        int players = ReadCount(r, 64);
                        for (int i = 0; i < players; i++)
                            m.Players.Add(new PlayerInfo { Id = r.ReadInt32(), Name = r.ReadString(), Tag = r.ReadString() });
                        int slots = ReadCount(r, 256);
                        for (int i = 0; i < slots; i++)
                            m.Party.Add(new PartySlot { UnitId = r.ReadString(), Name = r.ReadString(), OwnerId = r.ReadInt32() });
                        break;
                    }
                    case MsgType.Command:
                    {
                        var c = new CommandMsg();
                        c.UnitId = r.ReadString();
                        c.Kind = (CommandKind)r.ReadByte();
                        c.HasPoint = r.ReadBoolean();
                        c.X = r.ReadSingle(); c.Y = r.ReadSingle(); c.Z = r.ReadSingle();
                        c.ApproachRadius = r.ReadSingle();
                        c.TargetUnitId = r.ReadString();
                        c.AbilityGuid = r.ReadString();
                        c.SpellbookGuid = r.ReadString();
                        c.Index = r.ReadInt32();
#if COOP_MUT
                        if (Mut.On("proto_command_index_lost")) c.Index = 0;   // twin: one field of an order is lost on the way
#endif
                        m.Command = c;
                        break;
                    }
                    case MsgType.Pause:
                        m.Paused = r.ReadBoolean();
                        m.PlayerId = r.ReadInt32();
                        break;
                    case MsgType.Snapshot:
                    {
                        // #435: the ids and guids repeat in every snapshot; ReadPooled hands out the string from the
                        // last snapshot instead of a new one each time (same text, less garbage for the collector).
                        m.Area = ReadPooled(r, data);
                        int units = ReadCount(r, 20000);
                        for (int i = 0; i < units; i++)
                        {
                            string id = ReadPooled(r, data);
                            float x = r.ReadSingle(), y = r.ReadSingle(), z = r.ReadSingle();
                            int damage = r.ReadInt32();
                            byte life = r.ReadByte();
                            var u = new UnitSnapshot
                            {
                                UnitId = id, X = x, Y = y, Z = z, Damage = damage,
                                Dead = life != 0, FinallyDead = life == 2,
                                BlueprintGuid = ReadPooled(r, data),
                                InCombat = r.ReadBoolean(),
                                FactionGuid = ReadPooled(r, data)
                            };
                            u.HasAttackFactions = r.ReadBoolean();
                            if (u.HasAttackFactions)
                            {
                                int count = r.ReadUInt16();
                                for (int f = 0; f < count; f++) u.AttackFactions.Add(ReadPooled(r, data));
                            }
                            u.HasBuffs = r.ReadBoolean();
                            if (u.HasBuffs)
                            {
                                int buffs = r.ReadUInt16();
                                for (int b = 0; b < buffs; b++)
                                    u.Buffs.Add(new BuffSnapshot { Guid = ReadPooled(r, data), SecondsLeft = r.ReadSingle() });
                            }
                            m.Units.Add(u);
                        }
                        if (r.BaseStream.Length - r.BaseStream.Position >= 16) { m.HasClock = true; m.HostTime = r.ReadDouble(); m.HostGameHours = r.ReadDouble(); }
                        if (m.HasClock) { ReadVelocities(r, m.Units); Motion.ReadBlock(r, m.Units); ReadSeq(r, m); Facing.ReadBlock(r, m.Units); }
                        break;
                    }
                    case MsgType.SnapDelta:
                    {
                        m.Area = ReadPooled(r, data);
                        m.Seq = r.ReadInt32(); m.BaseSeq = r.ReadInt32();
                        m.HasClock = true; m.HostTime = r.ReadDouble(); m.HostGameHours = r.ReadDouble();
                        m.Delta = Snapdelta.ReadBody(r, () => ReadPooled(r, data));
                        break;
                    }
                    case MsgType.SaveBegin:
                        m.Text = r.ReadString();
                        m.Size = r.ReadInt64();
                        m.AutoLoad = r.ReadBoolean();
                        break;
                    case MsgType.Inventory:
                    case MsgType.LootTake:
                    {
                        var inv = new InventoryState { Gold = r.ReadInt64(), Xp = r.ReadInt32() };
                        int kinds = ReadCount(r, 20000);
                        for (int i = 0; i < kinds; i++) { string guid = r.ReadString(); inv.Items[guid] = r.ReadInt32(); }
                        m.Inventory = inv;
                        break;
                    }
                    case MsgType.Equip:
                    {
                        m.UnitId = r.ReadString();
                        int slots = ReadCount(r, 128);
                        for (int i = 0; i < slots; i++) m.Slots.Add(r.ReadString());
                        break;
                    }
                    case MsgType.SaveChunk:
                    {
                        int n = ReadCount(r, SaveChunkBytes);
                        m.Bytes = r.ReadBytes(n);
                        if (m.Bytes.Length != n) throw new InvalidDataException("Truncated save chunk");
                        break;
                    }
                    case MsgType.SaveEnd:
                        break;
                    default:
#if COOP_MUT
                        if (Mut.On("proto_unknown_type")) return m;   // twin: a message of an unknown type is read as if it were fine
#endif
                        throw new InvalidDataException("Unknown message type " + (byte)m.Type);
                }
                return m;
            }
        }

        // Velocities of moving units, appended after all units of a snapshot: a tag byte, a count, then (unit index,
        // vx, vz) per moving unit. Older readers stop before it (Decode ignores trailing bytes); a snapshot without it
        // (older host, nobody moving) decodes with HasVelocity false everywhere. Another optional trailing block may
        // come before or after it: the tag tells them apart, and a reader that does not find its tag rewinds.
        public const byte VelocityBlockTag = 0x56;

        static void WriteVelocities(BinaryWriter w, List<UnitSnapshot> units)
        {
            int moving = 0;
            foreach (var u in units) if (u.HasVelocity) moving++;
            if (moving == 0) return;
            w.Write(VelocityBlockTag);
            w.Write(moving);
            for (int i = 0; i < units.Count; i++)
                if (units[i].HasVelocity) { w.Write(i); w.Write(units[i].VX); w.Write(units[i].VZ); }
        }

        /// <summary>#26: the keyframe number block, if it is next (it is the last block); otherwise rewinds.</summary>
        static void ReadSeq(BinaryReader r, Message m)
        {
            Stream s = r.BaseStream;
            if (s.Length - s.Position < 5) return;
            long start = s.Position;
            if (r.ReadByte() != Snapdelta.SeqBlockTag) { s.Position = start; return; }
            m.Seq = r.ReadInt32();
        }

        static void ReadVelocities(BinaryReader r, List<UnitSnapshot> units)
        {
            Stream s = r.BaseStream;
            if (s.Length - s.Position < 5) return;
            long start = s.Position;
            if (r.ReadByte() != VelocityBlockTag) { s.Position = start; return; }
            int n = ReadCount(r, units.Count);
            for (int k = 0; k < n; k++)
            {
                int i = r.ReadInt32();
                float vx = r.ReadSingle(), vz = r.ReadSingle();
                if (i < 0 || i >= units.Count) throw new InvalidDataException("Bad unit index " + i + " in velocities");
                units[i].HasVelocity = true; units[i].VX = vx; units[i].VZ = vz;
            }
        }

        // ---------------------------------------------------------------- #435: pooled snapshot strings
        //
        // A 160-unit snapshot carries about 1100 short ids and guids (unit ids, blueprints, factions, buffs), the same
        // ones snapshot after snapshot. Read as new strings each time they were most of the ~160 KB a snapshot left for
        // the collector. ReadPooled reads the same bytes BinaryWriter.Write(string) wrote, and when the text is plain
        // ASCII and short, it returns the string kept in a small table (two slots per hash, the newest text in the
        // first) if that string has the same characters; otherwise it makes one and keeps it. The table is
        // fixed in size (PoolSlots strings) and per thread, so nothing grows and no lock is needed. Anything else
        // (longer, non-ASCII, no array to look at) is read by BinaryReader.ReadString as before. Errors are the same:
        // a string past the end throws EndOfStreamException, a bad length FormatException.

        public const int PoolSlots = 8192;
        public const int PoolMaxLength = 64;
        [ThreadStatic] static string[] _pool;
        /// <summary>Tests: strings ReadPooled made and strings it handed out again (this thread).</summary>
        [ThreadStatic] public static long PoolMade, PoolReused;

        static string ReadPooled(BinaryReader r, byte[] data)
        {
            Stream s = r.BaseStream;
            if (data == null || s.Length != data.Length) return r.ReadString();
            long start = s.Position;
            int len = 0, shift = 0;
            byte b;
            do
            {
                if (shift == 35) throw new FormatException("Bad 7-bit encoded string length");
                b = r.ReadByte();
                len |= (b & 0x7F) << shift;
                shift += 7;
            } while ((b & 0x80) != 0);
            if (len < 0) throw new IOException("Bad string length " + len);
            if (len == 0) return string.Empty;
            long at = s.Position;
            if (len > PoolMaxLength) { s.Position = start; return r.ReadString(); }
            if (at + len > data.Length) throw new EndOfStreamException("Unable to read beyond the end of the stream.");
            int o = (int)at;
            uint h = 2166136261;
            for (int i = 0; i < len; i++)
            {
                byte c = data[o + i];
                if (c >= 0x80) { s.Position = start; return r.ReadString(); }
                h = (h ^ c) * 16777619;
            }
            string[] pool = _pool ?? (_pool = new string[PoolSlots]);
            int slot = (int)((h ^ (h >> 15)) & (PoolSlots - 2));   // two slots per hash: the newest text first
            s.Position = at + len;
            if (SameText(pool[slot], data, o, len)) { PoolReused++; return pool[slot]; }
            if (SameText(pool[slot + 1], data, o, len)) { PoolReused++; return pool[slot + 1]; }
            string made = Encoding.ASCII.GetString(data, o, len);
            pool[slot + 1] = pool[slot];
            pool[slot] = made;
            PoolMade++;
            return made;
        }

        static bool SameText(string kept, byte[] data, int o, int len)
        {
            if (kept == null || kept.Length != len) return false;
            for (int i = 0; i < len; i++) if (kept[i] != data[o + i]) return false;
            return true;
        }

        /// <summary>
        /// Audit R11: true when an encoded Game, Flags or Digest message holds more values than Decode accepts (the
        /// receiver would drop the connection). Reads only the head of the message; any other type, or a message
        /// too short to hold that many values, is false at once. count and limit say what was found.
        /// </summary>
        public static bool TooManyValues(byte[] data, out int count, out int limit)
        {
            count = 0; limit = 0;
            if (data == null || data.Length < 1) return false;
            var type = (MsgType)data[0];
            limit = type == MsgType.Flags ? MaxFlagValues : MaxGameValues;
            if (type != MsgType.Game && type != MsgType.Flags && type != MsgType.Digest) return false;
            if (data.Length < 2L * limit) return false;   // each value takes at least two bytes (two empty strings)
            try
            {
                using (var ms = new MemoryStream(data))
                using (var r = new BinaryReader(ms, Encoding.UTF8))
                {
                    r.ReadByte();
                    if (type == MsgType.Game) r.ReadString();
                    else if (type == MsgType.Digest) r.ReadBoolean();
                    count = r.ReadInt32();
                }
            }
            catch (Exception) { return false; }
            return count > limit;
        }

        /// <summary>The topic (Text) of an encoded Game message without decoding its values; "" when it cannot be read.</summary>
        public static string GameTopic(byte[] data)
        {
            if (data == null || data.Length < 2 || data[0] != (byte)MsgType.Game) return "";
            try
            {
                using (var ms = new MemoryStream(data))
                using (var r = new BinaryReader(ms, Encoding.UTF8)) { r.ReadByte(); return r.ReadString(); }
            }
            catch (Exception) { return ""; }
        }

        static int ReadCount(BinaryReader r, int max)
        {
            int n = r.ReadInt32();
#if COOP_MUT
            if (Mut.On("proto_count_unbounded") && n >= 0) return n;   // twin: list lengths are not capped
#endif
            if (n < 0 || n > max) throw new InvalidDataException("Bad list length " + n);
            return n;
        }
    }
}
