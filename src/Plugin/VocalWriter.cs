using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime;
using RebirthCommon.Parsing;
using StageTourEnhanced.Charts;

namespace StageTourEnhanced
{
    internal static unsafe class VocalWriter
    {
        private struct Point { public long Us; public byte Raw; }

        public static bool Write(Chart chart, VocalsOut vocals)
        {
            var lead = vocals?.Parts[0];
            if (lead == null || lead.Notes.Count == 0) return false;
            var track = chart.LeadVocals;
            if (track == null || track._parts == null || track._parts.Length == 0) { Plugin.L.LogWarning("vocals: chart has no vocal track"); return false; }
            var part = track._parts[0];

            var notes = lead.Notes.Where(n => n.End > n.Start).OrderBy(n => n.Start).ToList();
            var points = new List<Point>();
            var lyrics = new List<(long us, string text)>();
            for (int i = 0; i < notes.Count; i++)
            {
                var n = notes[i];
                byte pitch = (byte)(n.Talkie ? 0 : Math.Clamp(n.Pitch, 1, 127));
                points.Add(new Point { Us = n.Start, Raw = (byte)(0x80 | pitch) });
                bool slideNext = i + 1 < notes.Count && notes[i + 1].Slide && notes[i + 1].Start - n.End <= 1000;
                if (!slideNext) points.Add(new Point { Us = n.End, Raw = pitch });
                lyrics.Add((n.Start, CleanLyric(n.Lyric, n.Slide)));
            }

            VenueWriter.FillNative(part._NoteSpline_k__BackingField, points, (p, pt) => { *(long*)p = pt.Us; *(long*)(p + 8) = 0; p[8] = pt.Raw; });
            VenueWriter.FillManaged(part._Lyrics_k__BackingField, lyrics, l => (l.us, IL2CPP.ManagedStringToIl2Cpp(l.text)));

            var phrases = vocals.Phrases.Where(p => p.End > p.Start).OrderBy(p => p.Start).ToList();
            VenueWriter.FillNative(track._VocalPhrases_1_k__BackingField, phrases, (p, ph) =>
            {
                *(long*)p = ph.Start; *(long*)(p + 8) = ph.End; *(int*)(p + 16) = ph.Power ? 1 : 0;
            });
            VenueWriter.FillNative(track._PowerPhrases_k__BackingField, vocals.StarPower, (p, r) => { *(long*)p = r.StartMicros; *(long*)(p + 8) = r.EndMicros; });
            VenueWriter.FillNative(track._PlayablePercussion_k__BackingField, vocals.PlayablePercussion, (p, t) => { *(long*)p = t; });
            VenueWriter.FillNative(track._SoundOnlyPercussion_k__BackingField, vocals.SoundPercussion, (p, t) => { *(long*)p = t; });
            VenueWriter.FillNative(track._LyricShifts_k__BackingField, vocals.LyricShifts, (p, t) => { *(long*)p = t; });
            VenueWriter.FillNative(track._RangeShifts_k__BackingField, vocals.RangeShifts, (p, r) => { *(long*)p = r.StartMicros; *(long*)(p + 8) = r.EndMicros; });
            return true;
        }

        private static string CleanLyric(string s, bool slide)
        {
            if (string.IsNullOrEmpty(s) || slide || s == "+") return "";
            var sb = new System.Text.StringBuilder(s.Length);
            foreach (var c in s)
            {
                if (c == '#' || c == '^' || c == '*' || c == '%' || c == '/' || c == '$' || c == '"') continue;
                sb.Append(c == '§' ? '‿' : c == '_' ? ' ' : c);
            }
            return sb.ToString();
        }
    }
}
