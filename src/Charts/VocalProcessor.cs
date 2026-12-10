using System;
using System.Collections.Generic;
using System.Linq;

namespace StageTourEnhanced.Charts
{
    public struct VocalNoteOut { public long Start, End; public int Pitch; public bool Talkie; public bool Slide; public string Lyric; }
    public struct VocalPhraseOut { public long Start, End; public bool Power; }

    public sealed class VocalPartOut
    {
        public readonly List<VocalNoteOut> Notes = new();
        public readonly List<(long us, string text)> Lyrics = new();
        public bool IsEmpty => Notes.Count == 0 && Lyrics.Count == 0;
    }

    public sealed class VocalsOut
    {
        public readonly VocalPartOut[] Parts = { new(), new(), new(), new() };
        public readonly List<VocalPhraseOut> Phrases = new();
        public readonly List<VocalPhraseOut> HarmonyPhrases = new();
        public readonly List<RangeOut> StarPower = new();
        public readonly List<long> PlayablePercussion = new(), SoundPercussion = new(), LyricShifts = new();
        public readonly List<RangeOut> RangeShifts = new();
        public bool HasPitchedLead => Parts[0].Notes.Any(n => n.Pitch > 0);
        public bool HasHarmonies => Parts[1].Notes.Count > 0;
    }

    public static class VocalProcessor
    {
        public static VocalsOut Process(ChartData data, TempoMap tempo)
        {
            var o = new VocalsOut();
            for (int p = 0; p < 4; p++) BuildPart(data.Vocals[p], tempo, o.Parts[p]);

            var lead = data.Vocals[0];
            o.Phrases.AddRange(Phrases(lead, tempo, o.Parts[0]));
            o.HarmonyPhrases.AddRange(Phrases(data.Vocals[1], tempo, o.Parts[1]));
            foreach (var sp in lead.StarPower) o.StarPower.Add(new RangeOut { StartMicros = tempo.ToMicros(sp.Tick), EndMicros = tempo.ToMicros(sp.EndTick) });

            for (int i = 0; i < o.Phrases.Count; i++)
            {
                var ph = o.Phrases[i];
                if (o.StarPower.Any(s => s.StartMicros < ph.End && s.EndMicros > ph.Start)) o.Phrases[i] = new VocalPhraseOut { Start = ph.Start, End = ph.End, Power = true };
            }
            o.PlayablePercussion.AddRange(lead.PlayablePercussion.Select(tempo.ToMicros));
            o.SoundPercussion.AddRange(lead.SoundPercussion.Select(tempo.ToMicros));
            o.LyricShifts.AddRange(lead.LyricShifts.Select(tempo.ToMicros));
            foreach (var r in lead.RangeShifts) o.RangeShifts.Add(new RangeOut { StartMicros = tempo.ToMicros(r.Tick), EndMicros = tempo.ToMicros(r.EndTick) });
            return o;
        }

        private static void BuildPart(VocalTrackRaw raw, TempoMap tempo, VocalPartOut outp)
        {
            var lyricAt = new Dictionary<long, string>();
            foreach (var l in raw.Lyrics) lyricAt[l.Tick] = l.Text;
            foreach (var n in raw.Notes)
            {
                lyricAt.TryGetValue(n.Tick, out var lyr);
                lyr ??= "";
                bool talkie = lyr.Contains('#') || lyr.Contains('^');
                bool slide = lyr.StartsWith("+");
                outp.Notes.Add(new VocalNoteOut
                {
                    Start = tempo.ToMicros(n.Tick), End = tempo.ToMicros(n.Tick + n.Length),
                    Pitch = n.Pitch, Talkie = talkie, Slide = slide, Lyric = lyr,
                });
            }
            foreach (var l in raw.Lyrics) outp.Lyrics.Add((tempo.ToMicros(l.Tick), l.Text));
        }

        private static IEnumerable<VocalPhraseOut> Phrases(VocalTrackRaw raw, TempoMap tempo, VocalPartOut part)
        {
            var list = new List<VocalPhraseOut>();
            var src = raw.Phrases.OrderBy(p => p.Tick).ToList();
            for (int i = 0; i < src.Count; i++)
            {
                long st = src[i].Tick;
                long en = src[i].Length > 0 ? src[i].EndTick : (i + 1 < src.Count ? src[i + 1].Tick : st + 1);
                long stUs = tempo.ToMicros(st), enUs = tempo.ToMicros(en);
                if (src[i].Length <= 0)
                {
                    long last = part.Lyrics.Where(l => l.us >= stUs && l.us < enUs).Select(l => l.us).DefaultIfEmpty(stUs).Max();
                    enUs = Math.Min(enUs, last + 600_000);
                }
                if (enUs > stUs) list.Add(new VocalPhraseOut { Start = stUs, End = enUs });
            }

            if (list.Count == 0 && part.Notes.Count > 0)
            {
                long s = part.Notes[0].Start, e = part.Notes[0].End;
                foreach (var n in part.Notes.Skip(1))
                {
                    if (n.Start - e > 1_200_000) { list.Add(new VocalPhraseOut { Start = s, End = e }); s = n.Start; }
                    e = Math.Max(e, n.End);
                }
                list.Add(new VocalPhraseOut { Start = s, End = e });
            }
            return list;
        }
    }
}
