using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace StageTourEnhanced.Charts
{
    /// Reads Xbox 360 STFS packages ("CON"/"LIVE" files), the format Rock Band songs and customs ship in.
    /// Kept to plain C# so the launcher (built with mono's compiler) can use it too.
    public sealed class ConPackage
    {
        public sealed class Entry
        {
            public string Name;      // full path inside the package, e.g. songs/foo/foo.mid
            public bool IsDirectory, Consecutive;
            public int FirstBlock, BlockCount, Size;
        }

        private const int BlockSize = 0x1000, PerSection = 170, PerSectionSquared = 170 * 170, HashEntrySize = 0x18;

        public readonly string Path;
        public readonly List<Entry> Entries = new List<Entry>();
        private readonly Dictionary<string, Entry> _byName = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        private readonly int _shift;      // 1 when every hash table is stored twice (the two copies alternate on writes)
        private readonly long _firstTable; // file offset of the first hash table
        private readonly int _blockSep, _allocated;
        private readonly int[] _step;

        /// True if the file starts like an STFS package (cheap: reads 4 bytes).
        public static bool LooksLikeCon(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 16))
                {
                    if (fs.Length < 0xC000) return false;
                    var b = new byte[4];
                    if (fs.Read(b, 0, 4) != 4) return false;
                    var tag = Encoding.ASCII.GetString(b);
                    return tag == "CON " || tag == "LIVE" || tag == "PIRS";
                }
            }
            catch { return false; }
        }

        public static ConPackage Open(string path) { return new ConPackage(path); }

        private ConPackage(string path)
        {
            Path = path;
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096))
            {
                var head = ReadAt(fs, 0, 0x3A0);
                var tag = Encoding.ASCII.GetString(head, 0, 4);
                if (tag != "CON " && tag != "LIVE" && tag != "PIRS") throw new InvalidDataException("not a CON/LIVE package");

                int headerSize = head[0x340] << 24 | head[0x341] << 16 | head[0x342] << 8 | head[0x343];
                _firstTable = (headerSize + 0xFFF) & ~0xFFF;
                // The STFS volume descriptor (0x379): bit 0 of the block separation byte set = one copy of each hash table.
                _blockSep = head[0x37B];
                _shift = (~_blockSep) & 1;
                _step = _shift == 0 ? new[] { 0xAB, 0x718F } : new[] { 0xAC, 0x723A };
                _allocated = head[0x395] << 24 | head[0x396] << 16 | head[0x397] << 8 | head[0x398];

                int tableBlocks = head[0x37C] | head[0x37D] << 8;
                int tableStart = head[0x37E] | head[0x37F] << 8 | head[0x380] << 16;
                if (tableBlocks <= 0 || tableBlocks > 4096) throw new InvalidDataException("bad file table size");

                var table = ReadBlocks(fs, tableStart, tableBlocks, tableBlocks * BlockSize, true);
                for (int o = 0; o + 0x40 <= table.Length; o += 0x40)
                {
                    int nameLen = table[o + 0x28] & 0x3F;
                    if (nameLen == 0 || table[o] == 0) break;
                    int parent = (short)(table[o + 0x32] << 8 | table[o + 0x33]);
                    var name = Encoding.ASCII.GetString(table, o, nameLen);
                    if (parent >= 0 && parent < Entries.Count) name = Entries[parent].Name + "/" + name;
                    var e = new Entry
                    {
                        Name = name,
                        Consecutive = (table[o + 0x28] & 0x40) != 0,
                        IsDirectory = (table[o + 0x28] & 0x80) != 0,
                        BlockCount = table[o + 0x29] | table[o + 0x2A] << 8 | table[o + 0x2B] << 16,
                        FirstBlock = table[o + 0x2F] | table[o + 0x30] << 8 | table[o + 0x31] << 16,
                        Size = table[o + 0x34] << 24 | table[o + 0x35] << 16 | table[o + 0x36] << 8 | table[o + 0x37],
                    };
                    Entries.Add(e);
                    if (!e.IsDirectory) _byName[name] = e;
                }
            }
        }

        public bool Has(string name) { return name != null && _byName.ContainsKey(name); }

        public Entry Find(string name)
        {
            Entry e;
            return name != null && _byName.TryGetValue(name, out e) ? e : null;
        }

        public byte[] Read(string name)
        {
            var e = Find(name);
            if (e == null) throw new FileNotFoundException(name + " is not in " + System.IO.Path.GetFileName(Path));
            using (var fs = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096))
                return ReadBlocks(fs, e.FirstBlock, e.BlockCount, e.Size, e.Consecutive);
        }

        /// The first count bytes of a file (or all of it if it's shorter).
        public byte[] ReadStart(string name, int count)
        {
            var e = Find(name);
            if (e == null) throw new FileNotFoundException(name + " is not in " + System.IO.Path.GetFileName(Path));
            using (var fs = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096))
                return ReadBlocks(fs, e.FirstBlock, e.BlockCount, Math.Min(count, e.Size), e.Consecutive);
        }

        /// File offset of data block n: data blocks are interleaved with hash tables, one level-0 table
        /// every 170 blocks and one level-1 table every 170*170 (each doubled when _shift is 1).
        private long BlockOffset(int block)
        {
            long n = ((long)(block + PerSection) / PerSection << _shift) + block;
            if (block >= PerSection) n += (long)(block + PerSectionSquared) / PerSectionSquared << _shift;
            if (block >= PerSectionSquared) n += 1L << _shift; // the level-2 table
            return _firstTable + n * BlockSize;
        }

        /// File offset of a data block's entry in its level-0 hash table (the live copy of it).
        private long HashEntryOffset(FileStream fs, int block)
        {
            long l0 = 0;
            if (block >= PerSection)
            {
                l0 = (long)(block / PerSection) * _step[0] + ((long)(block / PerSectionSquared + 1) << _shift);
                if (block >= PerSectionSquared) l0 += 1L << _shift;
            }
            long at = _firstTable + l0 * BlockSize + (long)(block % PerSection) * HashEntrySize;
            if (_shift == 0) return at;

            int top = _allocated <= PerSection ? 0 : _allocated <= PerSectionSquared ? 1 : 2;
            if (top == 0) return at + ((_blockSep & 2) != 0 ? BlockSize : 0);
            // Which copy of the level-0 table is live is in the status byte of the level above.
            long l1 = block < PerSectionSquared ? _step[0] : (1L << _shift) + (long)(block / PerSectionSquared) * _step[1];
            long l1At = _firstTable + l1 * BlockSize;
            if (top == 2)
            {
                long l2At = _firstTable + (long)_step[1] * BlockSize + ((_blockSep & 2) != 0 ? BlockSize : 0);
                if ((ReadAt(fs, l2At + (long)(block / PerSectionSquared) * HashEntrySize + 0x14, 1)[0] & 0x40) != 0) l1At += BlockSize;
            }
            else if ((_blockSep & 2) != 0) l1At += BlockSize;
            if ((ReadAt(fs, l1At + (long)(block / PerSection % PerSection) * HashEntrySize + 0x14, 1)[0] & 0x40) != 0) at += BlockSize;
            return at;
        }

        private byte[] ReadBlocks(FileStream fs, int first, int count, int size, bool consecutive)
        {
            if (size < 0) throw new InvalidDataException("bad file size");
            var data = new byte[size];
            int done = 0, block = first;
            for (int i = 0; i < count && done < size; i++)
            {
                long at = BlockOffset(block);
                int n = Math.Min(BlockSize, size - done);
                // Read as many blocks as sit next to each other in the file in one go.
                int run = 1;
                if (consecutive)
                    while (i + run < count && done + run * BlockSize < size && BlockOffset(block + run) == at + run * BlockSize) run++;
                n = Math.Min(run * BlockSize, size - done);
                fs.Position = at;
                ReadFully(fs, data, done, n);
                done += n;
                if (consecutive) { block += run; i += run - 1; continue; }
                if (done >= size) break;
                // Scattered file: the next block number is in this block's hash entry.
                var next = ReadAt(fs, HashEntryOffset(fs, block) + 0x15, 3);
                block = next[0] << 16 | next[1] << 8 | next[2];
            }
            if (done < size) throw new InvalidDataException("file ends early");
            return data;
        }

        private static byte[] ReadAt(FileStream fs, long offset, int count)
        {
            var b = new byte[count];
            fs.Position = offset;
            ReadFully(fs, b, 0, count);
            return b;
        }

        private static void ReadFully(Stream s, byte[] buf, int off, int count)
        {
            while (count > 0)
            {
                int r = s.Read(buf, off, count);
                if (r <= 0) throw new EndOfStreamException("package is cut short");
                off += r; count -= r;
            }
        }
    }
}
