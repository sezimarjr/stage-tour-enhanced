using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace StageTourEnhanced.Charts
{
    public sealed class CustomSong
    {
        public static readonly string[] StemNames = { "song", "guitar", "bass", "rhythm", "keys", "vocals", "vocals_1", "vocals_2",
                                                      "drums", "drums_1", "drums_2", "drums_3", "drums_4", "crowd" };
        private static readonly string[] AudioExts = { ".opus", ".ogg", ".mp3", ".wav" };

        public string SourcePath;
        public bool IsSng;
        public SongIni Ini;
        public string Id;
        public string ChartFileName;
        public readonly Dictionary<string, string> Stems = new(StringComparer.OrdinalIgnoreCase);
        public string AlbumArtFileName;

        private SngPackage _sng;

        public static CustomSong Open(string path)
        {
            var s = new CustomSong { SourcePath = path };
            IEnumerable<string> names;
            if (File.Exists(path) && path.EndsWith(".sng", StringComparison.OrdinalIgnoreCase))
            {
                s.IsSng = true;
                s._sng = SngPackage.Open(path);
                s.Ini = SongIni.FromMetadata(s._sng.Metadata);
                names = s._sng.Files.Keys;
            }
            else if (Directory.Exists(path))
            {
                var iniPath = Path.Combine(path, "song.ini");
                s.Ini = File.Exists(iniPath) ? SongIni.Parse(TextDecoding.Decode(File.ReadAllBytes(iniPath))) : new SongIni();
                names = Directory.GetFiles(path).Select(Path.GetFileName);
            }
            else throw new FileNotFoundException("Not an .sng file or song folder", path);

            var list = names.ToList();
            s.ChartFileName = list.FirstOrDefault(n => n.Equals("notes.mid", StringComparison.OrdinalIgnoreCase))
                           ?? list.FirstOrDefault(n => n.Equals("notes.chart", StringComparison.OrdinalIgnoreCase));
            if (s.ChartFileName == null) throw new InvalidDataException($"{path}: no notes.mid or notes.chart");

            foreach (var stem in StemNames)
                foreach (var ext in AudioExts)
                {
                    var hit = list.FirstOrDefault(n => n.Equals(stem + ext, StringComparison.OrdinalIgnoreCase));
                    if (hit != null) { s.Stems[stem] = hit; break; }
                }
            s.AlbumArtFileName = list.FirstOrDefault(n => n.StartsWith("album.", StringComparison.OrdinalIgnoreCase));

            // No name in song.ini (or the .sng metadata): use the file or folder name, like the launcher does,
            // instead of "Unknown Song".
            if (s.Ini.Get("name") == null)
                s.Ini.Values["name"] = s.IsSng ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path.TrimEnd('\\', '/'));

            s.Id = "custom_" + ShortHash(s.ReadFile(s.ChartFileName));
            return s;
        }

        public byte[] ReadFile(string name) =>
            name == null ? null : IsSng ? _sng.Read(name) : File.ReadAllBytes(Path.Combine(SourcePath, name));

        public ChartData ReadChart()
        {
            var bytes = ReadFile(ChartFileName);
            return ChartFileName.EndsWith(".mid", StringComparison.OrdinalIgnoreCase)
                ? MidiChartReader.Read(bytes, Ini)
                : DotChartReader.Read(bytes);
        }

        public ProcessedChart Load() => ChartProcessor.Process(ReadChart(), Ini);

        private static string ShortHash(byte[] data)
        {
            using var sha = SHA256.Create();
            var h = sha.ComputeHash(data ?? Array.Empty<byte>());
            return BitConverter.ToString(h, 0, 8).Replace("-", "").ToLowerInvariant();
        }
    }
}
