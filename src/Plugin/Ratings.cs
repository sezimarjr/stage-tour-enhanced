using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;
using StageTourEnhanced.Charts;

namespace StageTourEnhanced
{
    internal static class Ratings
    {
        private static readonly string[] DiffNames = { "Easy", "Medium", "Hard", "Expert" };

        public static JsonObject Build(ProcessedChart pc)
        {
            var root = new JsonObject();
            var bandParts = new List<double>();

            if (pc.Frets.TryGetValue(Part.Guitar, out var lead))
            {
                var g = Guitar(lead); if (g.Count > 0) { root["LeadGuitar"] = g; bandParts.Add(ExpertRating(g)); }
            }
            var groove = pc.Frets.TryGetValue(Part.Rhythm, out var r) ? r : pc.Frets.TryGetValue(Part.Bass, out var b) ? b : null;
            if (groove != null)
            {
                var g = Guitar(groove); if (g.Count > 0) { root["RhythmGuitar"] = g; bandParts.Add(ExpertRating(g)); }
            }
            if (pc.Drums != null)
            {
                var d = Drums(pc.Drums);
                if (d.Count > 0)
                {
                    root["Drums"] = d;
                    root["ProDrums"] = JsonNode.Parse(d.ToJsonString());
                    bandParts.Add(ExpertRating(d));
                }
            }
            if (pc.FourPad != null) { var g = Pad(pc.FourPad); if (g.Count > 0) root["FourLanePad"] = g; }
            if (pc.FivePad != null) { var g = Pad(pc.FivePad); if (g.Count > 0) root["FiveLanePad"] = g; }
            if (pc.Vocals != null && pc.Vocals.HasPitchedLead)
            {
                var notes = pc.Vocals.Parts[0].Notes.Where(n => n.End > n.Start).OrderBy(n => n.Start).ToList();
                if (notes.Count > 1)
                {
                    double secs = Math.Max(1, (notes[^1].End - notes[0].Start) / 1e6);
                    double density = notes.Count / secs;
                    double peak = PeakPerSecond(notes.Select(n => n.Start).ToList());
                    var pitched = notes.Where(n => !n.Talkie && n.Pitch > 0).Select(n => n.Pitch).ToList();
                    double range = pitched.Count > 1 ? pitched.Max() - pitched.Min() : 0;
                    double jumps = pitched.Count > 1 ? pitched.Zip(pitched.Skip(1), (a, b) => Math.Abs(a - b)).Average() : 0;
                    double talkie = notes.Count(n => n.Talkie) / (double)notes.Count;
                    double sung = notes.Sum(n => (n.End - n.Start) / 1e6) / secs;
                    double rating = Math.Min(10, Scale(density) * 0.5 + Math.Min(10, range / 2.4) * 0.3 + Math.Min(10, jumps) * 0.2 + 1);
                    root["Vocals"] = new JsonObject
                    {
                        ["Rating"] = Round(rating),
                        ["Density"] = Round(Scale(density)),
                        ["Peak"] = Round(Scale(peak)),
                        ["Pitch"] = Round(Math.Min(10, range / 2.4)),
                        ["Breath"] = Round(Math.Min(10, sung * 10)),
                        ["Talkie"] = Round(talkie * 10),
                    };
                    bandParts.Add(rating);
                }
            }
            root["Band"] = Round(bandParts.Count > 0 ? bandParts.Average() : 0);
            return root;
        }

        private static double ExpertRating(JsonObject group)
        {
            var top = group.LastOrDefault().Value as JsonObject;
            return top?["Rating"]?.GetValue<double>() ?? 0;
        }

        private static JsonObject Guitar(FretPartOut part)
        {
            var group = new JsonObject();
            for (int d = 0; d < 4; d++)
            {
                var notes = part.Diffs[d];
                if (notes.Count < 2) continue;
                double secs = Math.Max(1, (notes[^1].Micros - notes[0].Micros) / 1e6);
                double density = notes.Count / secs;
                double peak = PeakPerSecond(notes.Select(n => n.Micros).ToList());
                double strum = notes.Count(n => n.Style == GameBits.StyleStrum) / secs;
                double taps = notes.Count(n => n.Style != GameBits.StyleStrum) / secs;
                double chords = notes.Count(n => BitOperations.PopCount(n.Mask) > 1) / (double)notes.Count;
                double rating = Scale(density * 0.55 + peak * 0.25 + taps * 0.3) + chords * 1.5;
                group[DiffNames[d]] = new JsonObject
                {
                    ["Rating"] = Round(Math.Min(7, rating)),
                    ["Density"] = Round(Scale(density)),
                    ["Peak"] = Round(Scale(peak)),
                    ["Strumming"] = Round(Scale(strum)),
                    ["Tapping"] = Round(Scale(taps * 2)),
                    ["Chording"] = Round(Math.Min(7, chords * 7)),
                };
            }
            return group;
        }

        private static JsonObject Pad(FretPartOut part)
        {
            var group = new JsonObject();
            for (int d = 0; d < 4; d++)
            {
                var notes = part.Diffs[d];
                if (notes.Count < 2) continue;
                double secs = Math.Max(1, (notes[^1].Micros - notes[0].Micros) / 1e6);
                double density = notes.Count / secs;
                var times = notes.Select(n => n.Micros).ToList();
                double peak = PeakPerSecond(times);
                double chords = notes.Count(n => BitOperations.PopCount(n.Mask) > 1) / (double)notes.Count;
                double sustains = notes.Count(n => n.Sustains.Count > 0) / (double)notes.Count;
                // Rhythm: how uneven the gaps between notes are (syncopation is harder to read).
                double rhythm = 0;
                if (notes.Count > 2)
                {
                    var gaps = times.Zip(times.Skip(1), (a, b) => (double)(b - a)).Where(g => g > 0).ToList();
                    if (gaps.Count > 1)
                    {
                        double mean = gaps.Average();
                        double sd = Math.Sqrt(gaps.Sum(g => (g - mean) * (g - mean)) / gaps.Count);
                        rhythm = Math.Min(7, sd / Math.Max(1, mean) * 4);
                    }
                }
                double rating = Scale(density * 0.6 + peak * 0.3) + chords * 1.2 + rhythm * 0.1;
                group[DiffNames[d]] = new JsonObject
                {
                    ["Rating"] = Round(Math.Min(7, rating)),
                    ["Density"] = Round(Scale(density)),
                    ["Peak"] = Round(Scale(peak)),
                    ["Sustains"] = Round(Math.Min(7, sustains * 7)),
                    ["Chords"] = Round(Math.Min(7, chords * 7)),
                    ["Rhythms"] = Round(rhythm),
                };
            }
            return group;
        }

        private static JsonObject Drums(DrumPartOut part)
        {
            var group = new JsonObject();
            for (int d = 0; d < 4; d++)
            {
                var notes = part.Diffs[d];
                if (notes.Count < 2) continue;
                double secs = Math.Max(1, (notes[^1].Micros - notes[0].Micros) / 1e6);
                double hits = notes.Sum(n => BitOperations.PopCount((uint)n.Lanes));
                double density = hits / secs;
                double peak = PeakPerSecond(notes.Select(n => n.Micros).ToList());
                double kicks = notes.Count(n => (n.Lanes & GameBits.Kick) != 0) / secs;
                double rating = Scale(density * 0.4 + peak * 0.35 + kicks * 0.25);
                group[DiffNames[d]] = new JsonObject
                {
                    ["Rating"] = Round(Math.Min(7, rating)),
                    ["Density"] = Round(Scale(density * 0.6)),
                    ["Peak"] = Round(Scale(peak)),
                    ["Beat"] = Round(Scale(density * 0.4)),
                    ["Fills"] = Round(Math.Min(7, part.Fills.Count * 0.5)),
                    ["Kicks"] = Round(Scale(kicks * 1.5)),
                };
            }
            return group;
        }

        private static double PeakPerSecond(List<long> times)
        {
            int best = 0, j = 0;
            for (int i = 0; i < times.Count; i++)
            {
                while (times[i] - times[j] > 2_000_000) j++;
                best = Math.Max(best, i - j + 1);
            }
            return best / 2.0;
        }

        private static double Scale(double nps) => Math.Clamp(7 * (1 - Math.Exp(-nps / 6.0)), 0, 7);
        private static double Round(double v) => Math.Round(v, 2);
    }
}
