// Weak-spot sweep 2026-12-08, test holes item 5: SaveEnd, Inventory, LootTake, Equip and Bot were never encoded and
// decoded by any suite, and no suite went over every message type. Game-free: a filled sample of every MsgType goes
// through Encode and Decode and comes back field for field (a new type without a sample fails here); a cut-off copy of
// each fixed-shape message, an unknown type and list lengths past the decoder's limits are refused with an exception
// (Session's Update ends that connection; it never reads garbage as data); and the limits sit above what the
// encoders send.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KingmakerCoop;
using KingmakerCoop.Net;

static class ProtocolTest
{
    static int failed;
    static void Check(bool ok, string what) { Console.WriteLine((ok ? "ok   " : "FAIL ") + "[protocol] " + what); if (!ok) failed++; }

    public static int Run()
    {
        failed = 0;
        try { RoundTrips(); CutOff(); Limits(); }
        catch (Exception ex) { Check(false, "no exception: " + ex); }
        Console.WriteLine(failed == 0 ? "PROTOCOL PASSED" : "PROTOCOL " + failed + " FAILED");
        return failed;
    }

    /// <summary>A filled message of each type; null for a type with no sample yet (a test failure).</summary>
    static Message Sample(MsgType t)
    {
        var vals = new Dictionary<string, string> { { "a", "1" }, { "ü", "ß=;\n" }, { "", "" } };
        switch (t)
        {
            case MsgType.Hello: return new Message { Type = t, ProtocolVersion = Protocol.Version, Text = "Ann", GameVersion = "2.1.7b", Mods = new List<string> { "TurnBased 1.0" }, Area = "Oleg", HasFingerprint = true, ModVersion = "0.9.5", Dlcs = new List<string> { "Varnhold", "Tieflings" }, PlayerKey = "steam:1", RejoinOf = 3, JoinFacts = "os=windows;sw=x;bd=abc" };
            case MsgType.Welcome: return new Message { Type = t, PlayerId = 4, Text = "welcome" };
            case MsgType.Reject: return new Message { Type = t, Text = "full" };
            case MsgType.Lobby: return new Message { Type = t, Area = "Oleg", Players = new List<PlayerInfo> { new PlayerInfo { Id = 0, Name = "Host" }, new PlayerInfo { Id = 2, Name = "Bo", Tag = "9f3a01c2" } }, Party = new List<PartySlot> { new PartySlot { UnitId = "u1", Name = "Amiri", OwnerId = 2 } } };
            case MsgType.Command: return new Message { Type = t, Command = new CommandMsg { UnitId = "u1", Kind = CommandKind.SwitchWeaponSet, HasPoint = true, X = 1.5f, Y = -2f, Z = 3.25f, ApproachRadius = 0.5f, TargetUnitId = "u2", AbilityGuid = "ab", SpellbookGuid = "sb", Index = 1 } };
            case MsgType.Pause: return new Message { Type = t, Paused = true, PlayerId = 3 };
            case MsgType.Snapshot:
            {
                var u = new UnitSnapshot { UnitId = "u1", X = 1, Y = 2, Z = 3, Damage = 7, Dead = true, BlueprintGuid = "bp", InCombat = true, FactionGuid = "f", HasAttackFactions = true, AttackFactions = new List<string> { "f2" }, HasBuffs = true, Buffs = new List<BuffSnapshot> { new BuffSnapshot { Guid = "b", SecondsLeft = 6 } } };
                return new Message { Type = t, Area = "Oleg", Units = new List<UnitSnapshot> { u }, HasClock = true, HostTime = 12.5, HostGameHours = 30.25 };
            }
            case MsgType.SaveBegin: return new Message { Type = t, Text = "Auto_1.zks", Size = 6L * 1024 * 1024 * 1024, AutoLoad = true };
            case MsgType.SaveChunk: return new Message { Type = t, Bytes = Enumerable.Range(0, 1000).Select(i => (byte)(i * 7)).ToArray() };
            case MsgType.SaveEnd: return new Message { Type = t };
            case MsgType.Inventory:
            case MsgType.LootTake: return new Message { Type = t, Inventory = new InventoryState { Gold = 5000000000L, Xp = 12345, Items = new Dictionary<string, int> { { "sword", 2 }, { "potion", 17 } } } };
            case MsgType.Equip: return new Message { Type = t, UnitId = "u1", Slots = new List<string> { "sword", "", "ring" } };
            case MsgType.Resync: return new Message { Type = t, Urgent = true, Text = "fresh" };
            case MsgType.Digest: return new Message { Type = t, Urgent = true, Values = vals, HasClock = true, HostTime = 4, HostGameHours = 5, Ages = new Dictionary<string, float> { { "a", 1.5f } } };
            case MsgType.Bot: return new Message { Type = t, Text = "H pick p1 1" };
            case MsgType.Ready: return new Message { Type = t };
            case MsgType.Flags: return new Message { Type = t, Values = vals };
            case MsgType.Game: return new Message { Type = t, Text = "precheck.info", Values = vals };
            case MsgType.Bye: return new Message { Type = t, Text = "quit the game" };
            case MsgType.SnapDelta: return null;   // its own suite (SnapdeltaTest) builds deltas from frames
            default: return null;
        }
    }

    static bool SameValues(Dictionary<string, string> a, Dictionary<string, string> b) { return a.Count == b.Count && a.All(kv => b.ContainsKey(kv.Key) && b[kv.Key] == kv.Value); }

    /// <summary>Every field the type's encoder writes, compared.</summary>
    static bool Same(Message a, Message b)
    {
        if (a.Type != b.Type) return false;
        switch (a.Type)
        {
            case MsgType.Hello:
                return a.ProtocolVersion == b.ProtocolVersion && a.Text == b.Text && a.GameVersion == b.GameVersion && a.Mods.SequenceEqual(b.Mods) && a.Area == b.Area && b.HasFingerprint && a.ModVersion == b.ModVersion
                    && a.Dlcs.OrderBy(x => x, StringComparer.Ordinal).SequenceEqual(b.Dlcs) && a.PlayerKey == b.PlayerKey && a.RejoinOf == b.RejoinOf && a.JoinFacts == b.JoinFacts;
            case MsgType.Welcome: return a.PlayerId == b.PlayerId && a.Text == b.Text;
            case MsgType.Reject: case MsgType.Bot: case MsgType.Bye: return a.Text == b.Text;
            case MsgType.Lobby:
                return a.Area == b.Area && a.Players.Select(p => p.Id + ":" + p.Name + ":" + p.Tag).SequenceEqual(b.Players.Select(p => p.Id + ":" + p.Name + ":" + p.Tag))
                    && a.Party.Select(p => p.UnitId + ":" + p.Name + ":" + p.OwnerId).SequenceEqual(b.Party.Select(p => p.UnitId + ":" + p.Name + ":" + p.OwnerId));
            case MsgType.Command:
            {
                CommandMsg x = a.Command, y = b.Command;
                return x.UnitId == y.UnitId && x.Kind == y.Kind && x.HasPoint == y.HasPoint && x.X == y.X && x.Y == y.Y && x.Z == y.Z && x.ApproachRadius == y.ApproachRadius
                    && x.TargetUnitId == y.TargetUnitId && x.AbilityGuid == y.AbilityGuid && x.SpellbookGuid == y.SpellbookGuid && x.Index == y.Index;
            }
            case MsgType.Pause: return a.Paused == b.Paused && a.PlayerId == b.PlayerId;
            case MsgType.Snapshot:
            {
                if (a.Area != b.Area || a.Units.Count != b.Units.Count || b.HostTime != a.HostTime || b.HostGameHours != a.HostGameHours) return false;
                UnitSnapshot u = a.Units[0], v = b.Units[0];
                return u.UnitId == v.UnitId && u.X == v.X && u.Y == v.Y && u.Z == v.Z && u.Damage == v.Damage && u.Dead == v.Dead && u.FinallyDead == v.FinallyDead && u.BlueprintGuid == v.BlueprintGuid
                    && u.InCombat == v.InCombat && u.FactionGuid == v.FactionGuid && v.HasAttackFactions && u.AttackFactions.SequenceEqual(v.AttackFactions) && v.HasBuffs
                    && u.Buffs.Count == v.Buffs.Count && u.Buffs[0].Guid == v.Buffs[0].Guid && u.Buffs[0].SecondsLeft == v.Buffs[0].SecondsLeft;
            }
            case MsgType.SaveBegin: return a.Text == b.Text && a.Size == b.Size && a.AutoLoad == b.AutoLoad;
            case MsgType.SaveChunk: return a.Bytes.SequenceEqual(b.Bytes);
            case MsgType.SaveEnd: case MsgType.Ready: return true;
            case MsgType.Inventory: case MsgType.LootTake: return a.Inventory.SameAs(b.Inventory);
            case MsgType.Equip: return a.UnitId == b.UnitId && a.Slots.SequenceEqual(b.Slots);
            case MsgType.Resync: return a.Urgent == b.Urgent && a.Text == b.Text;
            case MsgType.Digest: return a.Urgent == b.Urgent && SameValues(a.Values, b.Values) && b.HasClock && a.HostTime == b.HostTime && a.HostGameHours == b.HostGameHours && b.Ages.Count == 1 && b.Ages["a"] == 1.5f;
            case MsgType.Flags: return SameValues(a.Values, b.Values);
            case MsgType.Game: return a.Text == b.Text && SameValues(a.Values, b.Values);
            default: return false;
        }
    }

    static void RoundTrips()
    {
        var missing = new List<string>();
        int done = 0;
        foreach (MsgType t in Enum.GetValues(typeof(MsgType)))
        {
            if (t == MsgType.SnapDelta) continue;   // SnapdeltaTest round-trips deltas against their keyframes
            Message m = Sample(t);
            if (m == null) { missing.Add(t.ToString()); continue; }
            Message back;
            try { back = Protocol.Decode(Protocol.Encode(m)); }
            catch (Exception ex) { Check(false, t + ": encodes and decodes (" + ex.GetType().Name + ": " + ex.Message + ")"); continue; }
            Check(Same(m, back), t + ": every field comes back as it was sent");
            done++;
        }
        Check(missing.Count == 0, "every message type has a sample here (" + done + " round trips)" + (missing.Count > 0 ? "; add one for: " + string.Join(", ", missing.ToArray()) : ""));
        byte[] chunk = Protocol.Encode(Sample(MsgType.SaveChunk));
        Message view = Protocol.DecodeSaveChunkView(chunk);
        Check(view.PieceLength == 1000 && chunk.Skip(view.BytesOffset).Take(view.BytesCount).SequenceEqual(Sample(MsgType.SaveChunk).Bytes), "SaveChunk: the no-copy view reads the same piece as Decode");
        Message empty = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Equip, UnitId = "u9" }));
        Check(empty.UnitId == "u9" && empty.Slots.Count == 0, "Equip with nothing worn comes back empty, not missing");
        Message noItems = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Inventory, Inventory = new InventoryState() }));
        Check(noItems.Inventory != null && noItems.Inventory.Items.Count == 0 && noItems.Inventory.Gold == 0, "an empty inventory comes back as an empty one");
    }

    static bool Refused(byte[] data)
    {
        try { Protocol.Decode(data); return false; }
        catch (InvalidDataException) { return true; }
        catch (EndOfStreamException) { return true; }
        catch (Exception) { return false; }   // anything else would be a decoder bug, not a refusal
    }

    static void CutOff()
    {
        // Types whose every field is required: any cut-off copy must be refused. (Hello, Resync, Bye, Digest and
        // Snapshot end in optional fields that older builds leave out; their short forms are covered by their suites.)
        foreach (MsgType t in new[] { MsgType.Welcome, MsgType.Reject, MsgType.Lobby, MsgType.Command, MsgType.Pause, MsgType.SaveBegin, MsgType.SaveChunk, MsgType.Inventory, MsgType.LootTake, MsgType.Equip, MsgType.Bot, MsgType.Flags, MsgType.Game })
        {
            byte[] full = Protocol.Encode(Sample(t));
            var bad = new List<int>();
            for (int n = 0; n < full.Length; n++) if (!Refused(full.Take(n).ToArray())) bad.Add(n);
            Check(bad.Count == 0, t + ": every cut-off copy (" + full.Length + " lengths) is refused" + (bad.Count > 0 ? "; read as fine at " + string.Join(",", bad.Take(8).Select(x => x.ToString()).ToArray()) + " bytes" : ""));
        }
        Check(Refused(new byte[] { 0 }) && Refused(new byte[] { 200, 1, 2, 3 }), "an unknown message type is refused");
        Check(Refused(new byte[0]), "an empty packet is refused");
        byte[] chunk = Protocol.Encode(Sample(MsgType.SaveChunk));
        bool viewRefused = false;
        try { Protocol.DecodeSaveChunkView(chunk.Take(chunk.Length - 1).ToArray()); } catch (InvalidDataException) { viewRefused = true; }
        Check(viewRefused, "a cut-off save piece is refused by the no-copy view too");
    }

    static byte[] WithCount(MsgType t, Action<BinaryWriter> before, int count)
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write((byte)t);
        before(w);
        w.Write(count);
        w.Flush();
        return ms.ToArray();
    }

    static void Limits()
    {
        // A list length past the decoder's limit is refused before anything is allocated for it.
        Check(Refused(WithCount(MsgType.Inventory, w => { w.Write(0L); w.Write(0); }, 20001)) && Refused(WithCount(MsgType.Inventory, w => { w.Write(0L); w.Write(0); }, -1)), "Inventory: more than 20000 item kinds, or a negative count, is refused");
        Check(Refused(WithCount(MsgType.Equip, w => w.Write("u1"), 129)), "Equip: more than 128 slots is refused");
        Check(Refused(WithCount(MsgType.Lobby, w => w.Write("Oleg"), 65)), "Lobby: more than 64 players is refused");
        Check(Refused(WithCount(MsgType.SaveChunk, w => { }, Protocol.SaveChunkBytes + 1)), "SaveChunk: a piece larger than SaveChunkBytes is refused");
        Check(Refused(WithCount(MsgType.Game, w => w.Write("t"), Protocol.MaxGameValues + 1)) && Refused(WithCount(MsgType.Flags, w => { }, Protocol.MaxFlagValues + 1)), "Game and Flags: more values than the limits is refused");

        // What the encoders send stays inside those limits: the biggest real lists with room to spare.
        var slots = Enumerable.Range(0, 40).Select(i => "item" + i).ToList();   // a unit's equipment slots: about 20 in the game
        Check(Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Equip, UnitId = "u1", Slots = slots })).Slots.Count == 40, "Equip: twice a unit's slots decode");
        var items = Enumerable.Range(0, 5000).ToDictionary(i => "bp" + i, i => i + 1);
        Check(Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Inventory, Inventory = new InventoryState { Items = items } })).Inventory.Items.Count == 5000, "Inventory: 5000 item kinds decode (a late-game party carries a few hundred)");
        var players = Enumerable.Range(0, 16).Select(i => new PlayerInfo { Id = i, Name = "P" + i }).ToList();
        var party = Enumerable.Range(0, 30).Select(i => new PartySlot { UnitId = "u" + i, Name = "N" + i, OwnerId = i % 4 }).ToList();
        Message lobby = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Lobby, Area = "x", Players = players, Party = party }));
        Check(lobby.Players.Count == 16 && lobby.Party.Count == 30, "Lobby: four times the four-player cap and a full roster with pets decode");
        Message hello = Protocol.Decode(Protocol.Encode(new Message { Type = MsgType.Hello, ProtocolVersion = Protocol.Version, Text = "Ann", Mods = Enumerable.Range(0, 300).Select(i => "Mod" + i + " 1.0").ToList(), HasFingerprint = true }));
        Check(hello.Mods.Count == 300, "Hello: 300 other mods decode (a Hello over 500 would end the connection before any refusal text)");
    }
}
