using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace StageTourEnhanced.Charts
{
    public sealed class SngPackage
    {
        public sealed class Entry
        {
            public string Name;
            public long Size;
            public long Offset;
        }

        public string Path { get; }
        public uint Version { get; private set; }
        public Dictionary<string, string> Metadata { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Entry> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

        private byte[] _mask;

        private SngPackage(string path) { Path = path; }

        public static SngPackage Open(string path)
        {
            var pkg = new SngPackage(path);
            using var fs = File.OpenRead(path);
            using var br = new BinaryReader(fs, Encoding.UTF8);

            var magic = br.ReadBytes(6);
            if (Encoding.ASCII.GetString(magic) != "SNGPKG")
                throw new InvalidDataException($"{path}: not an SNG package");
            pkg.Version = br.ReadUInt32();
            pkg._mask = br.ReadBytes(16);

            br.ReadUInt64();
            ulong metaCount = br.ReadUInt64();
            for (ulong i = 0; i < metaCount; i++)
            {
                string key = Encoding.UTF8.GetString(br.ReadBytes(br.ReadInt32()));
                string value = Encoding.UTF8.GetString(br.ReadBytes(br.ReadInt32()));
                pkg.Metadata[key] = value;
            }

            br.ReadUInt64();
            ulong fileCount = br.ReadUInt64();
            for (ulong i = 0; i < fileCount; i++)
            {
                string name = Encoding.UTF8.GetString(br.ReadBytes(br.ReadByte()));
                long size = (long)br.ReadUInt64();
                long offset = (long)br.ReadUInt64();
                pkg.Files[name] = new Entry { Name = name, Size = size, Offset = offset };
            }
            return pkg;
        }

        public bool Has(string name) => Files.ContainsKey(name);

        public byte[] Read(string name)
        {
            if (!Files.TryGetValue(name, out var e)) return null;
            var data = new byte[e.Size];
            using (var fs = File.OpenRead(Path))
            {
                fs.Seek(e.Offset, SeekOrigin.Begin);
                int read = 0;
                while (read < data.Length)
                {
                    int n = fs.Read(data, read, data.Length - read);
                    if (n <= 0) throw new EndOfStreamException($"{Path}: truncated file '{name}'");
                    read += n;
                }
            }
            for (int i = 0; i < data.Length; i++)
                data[i] ^= (byte)(_mask[i & 15] ^ (i & 0xFF));
            return data;
        }
    }
}
