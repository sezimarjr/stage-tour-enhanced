using System;
using System.Collections.Generic;
using System.Globalization;

namespace StageTourEnhanced.Charts
{
    /// One song's entry in a Rock Band songs.dta: its info, where its files are and how its
    /// multitrack audio (.mogg) is split between instruments. Plain C# for the launcher too.
    public sealed class RbSong
    {
        public sealed class Channel { public string Stem = "song"; public double Pan; public double VolDb; }

        public string ShortName, Name, Artist, Album, Genre, Charter;
        public int Year, AlbumTrack, HopoThreshold;
        public long LengthMs, PreviewStartMs = -1;
        public string MidiPath, MoggPath, ArtPath;
        public readonly Dictionary<string, int> Ranks = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public readonly List<Channel> Channels = new List<Channel>();

        private static readonly Dictionary<string, string> GenreNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "alternative", "Alternative" }, { "blues", "Blues" }, { "classical", "Classical" }, { "classicrock", "Classic Rock" },
            { "country", "Country" }, { "emo", "Emo" }, { "fusion", "Fusion" }, { "glam", "Glam" }, { "grunge", "Grunge" },
            { "hiphoprap", "Hip-Hop/Rap" }, { "indierock", "Indie Rock" }, { "inspirational", "Inspirational" }, { "jazz", "Jazz" },
            { "jrock", "J-Rock" }, { "latin", "Latin" }, { "metal", "Metal" }, { "new_wave", "New Wave" }, { "newwave", "New Wave" },
            { "novelty", "Novelty" }, { "numetal", "Nu-Metal" }, { "popdanceelectronic", "Pop/Dance/Electronic" },
            { "poprock", "Pop-Rock" }, { "prog", "Prog" }, { "punk", "Punk" }, { "rbsoulfunk", "R&B/Soul/Funk" },
            { "reggaeska", "Reggae/Ska" }, { "rock", "Rock" }, { "southernrock", "Southern Rock" }, { "world", "World" },
            { "urban", "Urban" }, { "other", "Other" },
        };

        // Rank at which each of Rock Band's difficulty tiers (1..6) starts, per instrument.
        private static readonly Dictionary<string, int[]> Tiers = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase)
        {
            { "drum", new[] { 124, 151, 178, 242, 345, 448 } },
            { "guitar", new[] { 139, 176, 221, 267, 333, 409 } },
            { "bass", new[] { 135, 181, 228, 293, 364, 436 } },
            { "vocals", new[] { 132, 175, 218, 279, 353, 427 } },
            { "keys", new[] { 153, 211, 269, 327, 385, 443 } },
            { "band", new[] { 163, 215, 243, 267, 292, 345 } },
        };

        private static readonly Dictionary<string, string> TrackStems = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "drum", "drums" }, { "drums", "drums" }, { "bass", "bass" }, { "guitar", "guitar" },
            { "vocals", "vocals" }, { "keys", "keys" },
        };

        /// Every song in a songs.dta. Entries without a ('song' ...) block are skipped.
        public static List<RbSong> ReadAll(byte[] dta)
        {
            var list = new List<RbSong>();
            foreach (var o in DtaNode.Parse(dta).Items)
            {
                var node = o as DtaNode;
                if (node == null || node.Find("song") == null) continue;
                list.Add(From(node));
            }
            return list;
        }

        public static RbSong From(DtaNode n)
        {
            var song = n.Find("song");
            var s = new RbSong { ShortName = n.Key };
            s.Name = Clean(n.Value("name")) ?? s.ShortName;
            s.Artist = Clean(n.Value("artist")) ?? "";
            s.Album = Clean(n.Value("album_name")) ?? "";
            var g = n.Value("genre");
            string gname;
            s.Genre = g == null ? "" : GenreNames.TryGetValue(g, out gname) ? gname : g;
            s.Charter = Clean(n.Value("author")) ?? Clean(n.Value("charter")) ?? "";
            s.Year = n.Int("year_released", 0);
            s.AlbumTrack = n.Int("album_track_number", 0);
            s.LengthMs = n.Int("song_length", 0);
            var preview = n.Numbers("preview");
            if (preview.Count > 0) s.PreviewStartMs = (long)preview[0];
            s.HopoThreshold = song.Int("hopo_threshold", 0);

            var rank = n.Find("rank");
            if (rank != null)
                foreach (var o in rank.Items)
                {
                    var r = o as DtaNode;
                    double v;
                    if (r != null && r.Key != null && double.TryParse(r.Atom(1), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                        s.Ranks[r.Key] = (int)v;
                }

            // songs/foo/foo is the base name of the song's files.
            var basePath = (song.Value("name") ?? ("songs/" + s.ShortName + "/" + s.ShortName)).Trim().Replace('\\', '/');
            // ('midi_file' ...) normally sits in the ('song' ...) block; a few files have it at the top.
            s.MidiPath = (song.Value("midi_file") ?? n.Value("midi_file") ?? basePath + ".mid").Trim().Replace('\\', '/');
            s.MoggPath = basePath + ".mogg";
            int slash = basePath.LastIndexOf('/');
            var dir = slash >= 0 ? basePath.Substring(0, slash) : "";
            var file = slash >= 0 ? basePath.Substring(slash + 1) : basePath;
            s.ArtPath = (dir.Length > 0 ? dir + "/" : "") + "gen/" + file + "_keep.png_xbox";

            ReadChannels(s, song);
            return s;
        }

        private static void ReadChannels(RbSong s, DtaNode song)
        {
            var pans = song.Numbers("pans");
            var vols = song.Numbers("vols");
            int count = Math.Max(pans.Count, vols.Count);
            var stems = new Dictionary<int, string>();

            var tracks = song.Find("tracks");
            if (tracks != null)
            {
                // ('tracks' (('drum' (0 1)) ('bass' 2) ...)) or without the extra brackets.
                var nodes = new List<DtaNode>();
                foreach (var o in tracks.Items)
                {
                    var t = o as DtaNode;
                    if (t == null) continue;
                    if (t.Key != null) nodes.Add(t);
                    else foreach (var o2 in t.Items) { var t2 = o2 as DtaNode; if (t2 != null && t2.Key != null) nodes.Add(t2); }
                }
                foreach (var t in nodes)
                {
                    string stem;
                    if (!TrackStems.TryGetValue(t.Key, out stem)) continue;
                    foreach (var ch in t.Numbers()) { stems[(int)ch] = stem; count = Math.Max(count, (int)ch + 1); }
                }
            }
            foreach (var ch in song.Numbers("crowd_channels")) { stems[(int)ch] = "crowd"; count = Math.Max(count, (int)ch + 1); }

            for (int i = 0; i < count; i++)
            {
                string stem;
                s.Channels.Add(new Channel
                {
                    Stem = stems.TryGetValue(i, out stem) ? stem : "song",
                    Pan = i < pans.Count ? pans[i] : 0,
                    VolDb = i < vols.Count ? vols[i] : 0,
                });
            }
        }

        /// Clone Hero style song.ini values for this song, so the rest of the mod treats it like any other.
        public Dictionary<string, string> IniValues()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            d["name"] = Name; d["artist"] = Artist; d["album"] = Album; d["genre"] = Genre;
            if (Charter.Length > 0) d["charter"] = Charter;
            if (Year > 0) d["year"] = Year.ToString(CultureInfo.InvariantCulture);
            if (AlbumTrack > 0) d["album_track"] = AlbumTrack.ToString(CultureInfo.InvariantCulture);
            if (LengthMs > 0) d["song_length"] = LengthMs.ToString(CultureInfo.InvariantCulture);
            if (PreviewStartMs >= 0) d["preview_start_time"] = PreviewStartMs.ToString(CultureInfo.InvariantCulture);
            if (HopoThreshold > 0) d["hopo_frequency"] = HopoThreshold.ToString(CultureInfo.InvariantCulture); // RB charts are 480 ticks per beat
            d["pro_drums"] = "True"; // Rock Band drums are cymbals unless marked as toms
            foreach (var kv in new[] { new[] { "guitar", "diff_guitar" }, new[] { "bass", "diff_bass" }, new[] { "drum", "diff_drums" },
                                        new[] { "vocals", "diff_vocals" }, new[] { "keys", "diff_keys" }, new[] { "band", "diff_band" } })
            {
                int r;
                if (Ranks.TryGetValue(kv[0], out r)) d[kv[1]] = Tier(kv[0], r).ToString(CultureInfo.InvariantCulture);
            }
            return d;
        }

        public static int Tier(string instrument, int rank)
        {
            int[] t;
            if (rank <= 0) return -1;
            if (!Tiers.TryGetValue(instrument, out t)) return 3;
            int tier = 0;
            foreach (var start in t) if (rank >= start) tier++;
            return tier;
        }

        private static string Clean(string s) { return s == null ? null : s.Trim(); }
    }
}
