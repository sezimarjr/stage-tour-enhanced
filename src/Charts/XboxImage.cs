using System;
using System.IO;
using System.IO.Compression;

namespace StageTourEnhanced.Charts
{
    /// Decodes Rock Band's .png_xbox / .png_ps3 album art (a 32-byte header, then DXT1 or DXT5 blocks;
    /// the Xbox version has every pair of bytes swapped). Plain C# for the launcher too.
    public static class XboxImage
    {
        /// RGBA pixels, top row first.
        public static byte[] Decode(byte[] file, bool xbox, out int width, out int height)
        {
            if (file == null || file.Length < 32 + 8) throw new ArgumentException("image too small");
            int bpp = file[1];
            int format = BitConverter.ToInt32(file, 2);
            bool dxt1 = bpp == 4 && format == 8;
            width = BitConverter.ToInt16(file, 7);
            height = BitConverter.ToInt16(file, 9);
            if (width <= 0 || height <= 0 || width > 4096 || height > 4096) throw new ArgumentException("bad image size");

            var data = new byte[file.Length - 32];
            Buffer.BlockCopy(file, 32, data, 0, data.Length);
            if (xbox) for (int i = 0; i + 1 < data.Length; i += 2) { byte t = data[i]; data[i] = data[i + 1]; data[i + 1] = t; }

            var rgba = new byte[width * height * 4];
            int blockBytes = dxt1 ? 8 : 16;
            int bw = (width + 3) / 4, bh = (height + 3) / 4;
            var colors = new byte[16];
            var alpha = new byte[16];
            for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++)
                {
                    int off = (by * bw + bx) * blockBytes;
                    if (off + blockBytes > data.Length) continue;
                    int colorOff = off;
                    if (!dxt1)
                    {
                        DecodeAlpha(data, off, alpha);
                        colorOff = off + 8;
                    }
                    DecodeColors(data, colorOff, dxt1, colors);
                    uint bits = BitConverter.ToUInt32(data, colorOff + 4);
                    for (int py = 0; py < 4; py++)
                        for (int px = 0; px < 4; px++)
                        {
                            int x = bx * 4 + px, y = by * 4 + py;
                            if (x >= width || y >= height) continue;
                            int idx = (int)((bits >> (2 * (py * 4 + px))) & 3);
                            int o = (y * width + x) * 4;
                            rgba[o] = colors[idx * 4]; rgba[o + 1] = colors[idx * 4 + 1]; rgba[o + 2] = colors[idx * 4 + 2];
                            rgba[o + 3] = dxt1 ? colors[idx * 4 + 3] : alpha[py * 4 + px];
                        }
                }
            return rgba;
        }

        /// The album art as a PNG file, which everything can load.
        public static byte[] ToPng(byte[] file, bool xbox)
        {
            int w, h;
            var rgba = Decode(file, xbox, out w, out h);
            var raw = new byte[(w * 4 + 1) * h];
            for (int y = 0; y < h; y++)
            {
                raw[y * (w * 4 + 1)] = 0; // no filter
                Buffer.BlockCopy(rgba, y * w * 4, raw, y * (w * 4 + 1) + 1, w * 4);
            }
            byte[] deflated;
            using (var ms = new MemoryStream())
            {
                using (var ds = new DeflateStream(ms, CompressionLevel.Fastest, true)) ds.Write(raw, 0, raw.Length);
                deflated = ms.ToArray();
            }
            uint a = 1, b = 0;
            foreach (var x in raw) { a = (a + x) % 65521; b = (b + a) % 65521; }
            var zlib = new byte[deflated.Length + 6];
            zlib[0] = 0x78; zlib[1] = 0x01;
            Buffer.BlockCopy(deflated, 0, zlib, 2, deflated.Length);
            uint adler = b << 16 | a;
            zlib[zlib.Length - 4] = (byte)(adler >> 24); zlib[zlib.Length - 3] = (byte)(adler >> 16);
            zlib[zlib.Length - 2] = (byte)(adler >> 8); zlib[zlib.Length - 1] = (byte)adler;

            using (var png = new MemoryStream())
            {
                png.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, 0, 8);
                var ihdr = new byte[13];
                PutBE(ihdr, 0, (uint)w); PutBE(ihdr, 4, (uint)h);
                ihdr[8] = 8; ihdr[9] = 6; // 8-bit RGBA
                Chunk(png, "IHDR", ihdr);
                Chunk(png, "IDAT", zlib);
                Chunk(png, "IEND", new byte[0]);
                return png.ToArray();
            }
        }

        private static void Chunk(Stream s, string type, byte[] data)
        {
            var head = new byte[8];
            PutBE(head, 0, (uint)data.Length);
            for (int i = 0; i < 4; i++) head[4 + i] = (byte)type[i];
            s.Write(head, 0, 8);
            s.Write(data, 0, data.Length);
            uint crc = 0xFFFFFFFF;
            for (int i = 4; i < 8; i++) crc = Crc(crc, head[i]);
            foreach (var x in data) crc = Crc(crc, x);
            var tail = new byte[4];
            PutBE(tail, 0, crc ^ 0xFFFFFFFF);
            s.Write(tail, 0, 4);
        }

        private static uint[] _crcTable;
        private static uint Crc(uint crc, byte x)
        {
            if (_crcTable == null)
            {
                var t = new uint[256];
                for (uint n = 0; n < 256; n++)
                {
                    uint c = n;
                    for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
                    t[n] = c;
                }
                _crcTable = t;
            }
            return _crcTable[(crc ^ x) & 0xFF] ^ (crc >> 8);
        }

        private static void PutBE(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

        private static void DecodeColors(byte[] d, int off, bool dxt1, byte[] c)
        {
            int c0 = d[off] | d[off + 1] << 8, c1 = d[off + 2] | d[off + 3] << 8;
            Expand(c0, c, 0); Expand(c1, c, 4);
            if (c0 > c1 || !dxt1)
            {
                for (int k = 0; k < 3; k++)
                {
                    c[8 + k] = (byte)((2 * c[k] + c[4 + k]) / 3);
                    c[12 + k] = (byte)((c[k] + 2 * c[4 + k]) / 3);
                }
                c[11] = 255; c[15] = 255;
            }
            else
            {
                for (int k = 0; k < 3; k++) { c[8 + k] = (byte)((c[k] + c[4 + k]) / 2); c[12 + k] = 0; }
                c[11] = 255; c[15] = 0;
            }
        }

        private static void Expand(int v, byte[] c, int o)
        {
            int r = (v >> 11) & 31, g = (v >> 5) & 63, b = v & 31;
            c[o] = (byte)(r << 3 | r >> 2); c[o + 1] = (byte)(g << 2 | g >> 4); c[o + 2] = (byte)(b << 3 | b >> 2); c[o + 3] = 255;
        }

        private static void DecodeAlpha(byte[] d, int off, byte[] a)
        {
            int a0 = d[off], a1 = d[off + 1];
            var table = new int[8];
            table[0] = a0; table[1] = a1;
            if (a0 > a1) for (int k = 1; k < 7; k++) table[k + 1] = ((7 - k) * a0 + k * a1) / 7;
            else
            {
                for (int k = 1; k < 5; k++) table[k + 1] = ((5 - k) * a0 + k * a1) / 5;
                table[6] = 0; table[7] = 255;
            }
            ulong bits = 0;
            for (int k = 0; k < 6; k++) bits |= (ulong)d[off + 2 + k] << (8 * k);
            for (int p = 0; p < 16; p++) a[p] = (byte)table[(int)((bits >> (3 * p)) & 7)];
        }
    }
}
