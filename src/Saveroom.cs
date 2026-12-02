// Issue #398: room on the disk for saves, and whether a save file was written whole. Game-free.
// A co-op save is tens of MB and the mod adds one at every area change and join. When the host's disk fills, the
// game's save can come out cut short; such a file must never be sent (every player would try to load it), and a
// client that has no room for the host's save says so before writing a part of it.
using System;
using System.IO;

namespace KingmakerCoop
{
    public static class Saveroom
    {
        /// <summary>Room kept free beyond the save itself (the game's own files, logs), in MB.</summary>
        public const long MarginMb = 50;
        /// <summary>Under this many MB (or three saves' worth, whichever is more) a line says the disk is nearly full.</summary>
        public const long LowMb = 1024;
        const long MB = 1024L * 1024L;

        public static long Mb(long bytes) { return bytes <= 0 ? 0 : (bytes + MB - 1) / MB; }

        /// <summary>MB that must be free to write a save of this many bytes.</summary>
        public static long NeedMb(long saveBytes) { return Mb(saveBytes) + MarginMb; }

        /// <summary>True when the free MB are known (not negative) and fewer than the save needs.</summary>
        public static bool TooLittle(long freeMb, long saveBytes) { return freeMb >= 0 && freeMb < NeedMb(saveBytes); }

        /// <summary>True when the free MB are known and under max(LowMb, three saves of this size).</summary>
        public static bool Low(long freeMb, long lastSaveBytes) { return freeMb >= 0 && freeMb < Math.Max(LowMb, 3 * Mb(lastSaveBytes)); }

        /// <summary>
        /// Null when the file looks whole, or is not a zip (only zip files are judged: the game's .zks saves are zips);
        /// otherwise why it is not whole. Reads only the first 4 bytes and the last 64 KB: the end-of-central-directory
        /// record must be there, name at least one entry, and the central directory it points to must start inside the file.
        /// The stream's position is put back.
        /// </summary>
        public static string Incomplete(Stream s)
        {
            long keep = s.Position;
            try
            {
                long len = s.Length;
                if (len < 4) return null;
                var head = new byte[4];
                s.Position = 0; ReadAll(s, head, 4);
                if (U32(head, 0) != 0x04034b50) return null;   // "PK\3\4": not a zip, not judged
                if (len < 22) return "cut short at " + len + " bytes";
                int tail = (int)Math.Min(len, 22 + 65535);
                var b = new byte[tail];
                s.Position = len - tail; ReadAll(s, b, tail);
                for (int i = tail - 22; i >= 0; i--)
                {
                    if (U32(b, i) != 0x06054b50) continue;
                    int comment = U16(b, i + 20);
                    if (i + 22 + comment != tail) continue;   // the signature inside data or a comment
                    int entries = U16(b, i + 10);
                    uint cdSize = U32(b, i + 12), cdOffset = U32(b, i + 16);
                    if (entries == 0xFFFF || cdSize == 0xFFFFFFFF || cdOffset == 0xFFFFFFFF) return null;   // zip64: not judged
                    if (entries == 0) return "the zip names no files";
                    long endAt = len - tail + i;
                    if ((long)cdOffset + cdSize > endAt) return "its file list points past the end of the file";
                    var sig = new byte[4];
                    s.Position = cdOffset; ReadAll(s, sig, 4);
                    if (U32(sig, 0) != 0x02014b50) return "its file list is not where the end record says";
                    return null;
                }
                return "no end record: cut short at " + len + " bytes";
            }
            finally { try { s.Position = keep; } catch (Exception) { } }
        }

        /// <summary>The same for a file; null also when it cannot be read (not judged).</summary>
        public static string Incomplete(string path)
        {
            try { using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) return Incomplete(f); }
            catch (Exception) { return null; }
        }

        static void ReadAll(Stream s, byte[] b, int n)
        {
            int got = 0;
            while (got < n) { int r = s.Read(b, got, n - got); if (r <= 0) throw new EndOfStreamException(); got += r; }
        }
        static int U16(byte[] b, int i) { return b[i] | (b[i + 1] << 8); }
        static uint U32(byte[] b, int i) { return (uint)(b[i] | (b[i + 1] << 8) | (b[i + 2] << 16) | (b[i + 3] << 24)); }
    }
}
