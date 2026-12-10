using System;
using System.Collections.Generic;
using System.Globalization;

namespace StageTourEnhanced.Charts
{
    public sealed class SongIni
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

        public static SongIni Parse(string text)
        {
            var ini = new SongIni();
            foreach (var rawLine in text.Split('\n'))
            {
                var line = rawLine.Trim().TrimStart('﻿');
                if (line.Length == 0 || line.StartsWith("[") || line.StartsWith(";") || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var key = line.Substring(0, eq).Trim();
                var value = line.Substring(eq + 1).Trim();
                if (!ini.Values.ContainsKey(key) || ini.Values[key].Length == 0) ini.Values[key] = value;
            }
            return ini;
        }

        public static SongIni FromMetadata(IDictionary<string, string> meta)
        {
            var ini = new SongIni();
            foreach (var kv in meta) ini.Values[kv.Key] = kv.Value;
            return ini;
        }

        public string Get(string key, string fallback = null) =>
            Values.TryGetValue(key, out var v) && v.Length > 0 ? v : fallback;

        public int GetInt(string key, int fallback)
        {
            var v = Get(key);
            return v != null && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : fallback;
        }

        public long GetLong(string key, long fallback)
        {
            var v = Get(key);
            return v != null && long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) ? i : fallback;
        }

        public bool GetBool(string key, bool fallback)
        {
            var v = Get(key);
            if (v == null) return fallback;
            if (bool.TryParse(v, out var b)) return b;
            if (int.TryParse(v, out var i)) return i != 0;
            return fallback;
        }

        public string Name => Get("name", "Unknown Song");
        public string Artist => Get("artist", "Unknown Artist");
        public string Album => Get("album", "");
        public string Genre => Get("genre", "");
        public string Charter => Get("charter", Get("frets", "Unknown Charter"));
        public int Year
        {
            get
            {
                var y = Get("year", "");
                var digits = new string(Array.FindAll(y.ToCharArray(), char.IsDigit));
                return digits.Length >= 4 && int.TryParse(digits.Substring(0, 4), out var v) ? v : 0;
            }
        }
        public long SongLengthMs => GetLong("song_length", 0);
        public long PreviewStartMs => GetLong("preview_start_time", -1);
        public long DelayMs => GetLong("delay", 0);
        public string LoadingPhrase => Get("loading_phrase", "");
    }
}
