using System;
using System.Collections.Generic;
using System.Linq;

namespace StageTourEnhanced.Charts
{
    public static class VenuePlanner
    {
        public const int MoodLight = 0, MoodExcited = 1, MoodNeutral = 2, MoodPowerful = 3, MoodSerious = 4, MoodHeavy = 5;
        public const byte Guitarist = 1, Bassist = 2, Drummer = 4, Vocalist = 8, AllPerformers = 15;
        public const byte StageFront = 1, StageLeft = 2, StageRight = 4, StageRear = 8;

        public enum Kind { Intro, Verse, PreChorus, Chorus, Bridge, Solo, Riff, Breakdown, Outro, Other }
        public enum Style { Neutral, Pop, Metal }

        public sealed class Plan
        {
            public readonly List<(long us, string name)> Sections = new();
            public readonly List<long> CameraCuts = new();
            public readonly List<(long us, string name)> Lighting = new();
            public readonly List<(long us, string name)> Triggers = new();
            public readonly List<(long us, int mood)> Moods = new();
            public readonly List<(long us, byte who)> Priorities = new();
            public readonly List<(long us, byte who)> Avoidances = new();
            public readonly List<(long us, byte where)> Spotlights = new();
            public readonly List<(long us, byte where)> SingAlongs = new();
            public override string ToString() =>
                $"{Sections.Count} sections, {CameraCuts.Count} cuts, {Lighting.Count} lights, {Moods.Count} moods, {Priorities.Count} focus, {SingAlongs.Count} sing-alongs";
        }

        private sealed class Sec { public long Start, End; public string Name; public Kind Kind; }

        public static Style StyleFor(string genre)
        {
            var g = (genre ?? "").ToLowerInvariant();
            if (new[] { "metal", "core", "thrash", "hardcore", "punk", "grunge", "hard rock", "industrial", "djent" }.Any(g.Contains)) return Style.Metal;
            if (new[] { "pop", "dance", "disco", "funk", "r&b", "electro", "synth", "hip", "soul" }.Any(g.Contains)) return Style.Pop;
            return Style.Neutral;
        }

        public static Kind Classify(string name)
        {
            var n = (name ?? "").ToLowerInvariant().Replace('_', ' ');
            if (n.Contains("pre chorus") || n.Contains("prechorus") || n.Contains("pre-chorus") || n.Contains("build")
                || n.Contains("lead into") || n.Contains("lead in") || n.Contains("lead-in") || n.Contains("transition")) return Kind.PreChorus;
            if (n.Contains("chorus") || n.Contains("refrain") || n.Contains("hook")) return Kind.Chorus;
            if (n.Contains("solo") || n.Contains("lead")) return Kind.Solo;
            if (n.Contains("intro") || n.Contains("opening")) return Kind.Intro;
            if (n.Contains("outro") || n.Contains("ending") || n.Contains("end") || n.Contains("coda")) return Kind.Outro;
            if (n.Contains("bridge") || n.Contains("interlude") || n.Contains("middle")) return Kind.Bridge;
            if (n.Contains("breakdown") || n.Contains("break")) return Kind.Breakdown;
            if (n.Contains("riff") || n.Contains("instrumental") || n.Contains("jam") || n.Contains("groove") || n.Contains("main theme")) return Kind.Riff;
            if (n.Contains("verse")) return Kind.Verse;
            return Kind.Other;
        }

        private static int MoodFor(Style s, Kind k) => (s, k) switch
        {
            (Style.Metal, Kind.Intro) => MoodSerious,
            (Style.Metal, Kind.Verse) => MoodSerious,
            (Style.Metal, Kind.PreChorus) => MoodPowerful,
            (Style.Metal, Kind.Chorus) => MoodHeavy,
            (Style.Metal, Kind.Solo) => MoodPowerful,
            (Style.Metal, Kind.Breakdown) => MoodHeavy,
            (Style.Metal, Kind.Riff) => MoodHeavy,
            (_, Kind.Riff) => MoodPowerful,
            (Style.Metal, Kind.Bridge) => MoodSerious,
            (Style.Metal, _) => MoodNeutral,
            (_, Kind.Intro) => MoodNeutral,
            (_, Kind.Verse) => MoodLight,
            (_, Kind.PreChorus) => MoodNeutral,
            (_, Kind.Chorus) => MoodExcited,
            (_, Kind.Solo) => MoodPowerful,
            (_, Kind.Breakdown) => MoodPowerful,
            (_, Kind.Bridge) => MoodNeutral,
            (_, Kind.Outro) => MoodNeutral,
            _ => MoodNeutral,
        };

        // Palette names are looked up case-sensitively, and every venue spells this one "neutral_Verse".
        private const string NeutralVerse = "neutral_Verse";

        private static string LightFor(Style s, Kind k, int index) => (s, k) switch
        {
            (_, Kind.Intro) => NeutralVerse,
            (Style.Metal, Kind.Verse) => "metal_verse",
            (Style.Pop, Kind.Verse) => "pop_verse",
            (_, Kind.Verse) => index % 2 == 0 ? NeutralVerse : "harmonious_1",
            (_, Kind.PreChorus) => index % 2 == 0 ? "cool_1" : "cool_2",
            (Style.Metal, Kind.Chorus) => "metal_chorus",
            (Style.Pop, Kind.Chorus) => "pop_chorus",
            (_, Kind.Chorus) => "neutral_chorus",
            (Style.Metal, Kind.Solo) => "dissonant_1",
            (_, Kind.Solo) => "warm_2",
            (Style.Metal, Kind.Breakdown) => "dissonant_2",
            (Style.Metal, Kind.Riff) => index % 2 == 0 ? "dissonant_1" : "metal_verse",
            (_, Kind.Riff) => index % 2 == 0 ? "warm_2" : "cool_blend",
            (_, Kind.Breakdown) => "crazy",
            (_, Kind.Bridge) => index % 2 == 0 ? "warm_1" : "harmonious_2",
            (_, Kind.Outro) => "harmonious_1",
            _ => index % 2 == 0 ? "harmonious_2" : "warm_1",
        };

        private static double CutSeconds(Kind k) => k switch
        {
            Kind.Chorus => 2.0, Kind.Solo => 2.2, Kind.Riff => 2.4, Kind.Breakdown => 1.8, Kind.PreChorus => 2.4,
            Kind.Verse => 3.0, Kind.Intro => 3.4, Kind.Outro => 3.4, Kind.Bridge => 3.0, _ => 2.8,
        };

        public static Plan Build(ProcessedChart pc, string genre, long endMicros, bool hasVocals)
        {
            var plan = new Plan();
            var style = StyleFor(genre);
            var measures = MeasureTimes(pc, endMicros);
            long firstNote = FirstNoteMicros(pc);
            long lastNote = Math.Max(pc.LastNoteMicros, firstNote + 1);
            long songEnd = Math.Max(endMicros, lastNote);

            var secs = new List<Sec>();
            var named = pc.Sections.Where(s => !s.name.StartsWith("_") && s.micros < songEnd).OrderBy(s => s.micros).ToList();
            if (named.Count >= 2)
            {
                for (int i = 0; i < named.Count; i++)
                    secs.Add(new Sec { Start = named[i].micros, End = i + 1 < named.Count ? named[i + 1].micros : songEnd, Name = named[i].name, Kind = Classify(named[i].name) });
                if (secs[0].Start > 4_000_000) secs.Insert(0, new Sec { Start = 0, End = secs[0].Start, Name = "Intro", Kind = Kind.Intro });
            }
            else secs.AddRange(SynthSections(measures, firstNote, lastNote, songEnd));
            foreach (var s in secs) plan.Sections.Add((s.Start, s.Name));

            var solos = pc.Frets.TryGetValue(Part.Guitar, out var lead) ? lead.Solos : new List<RangeOut>();
            foreach (var s in secs)
            {
                long overlap = solos.Sum(r => Math.Max(0, Math.Min(r.EndMicros, s.End) - Math.Max(r.StartMicros, s.Start)));
                if (overlap > (s.End - s.Start) / 2) s.Kind = Kind.Solo;
                if (s.Start >= lastNote - 1_000_000 && s.Kind != Kind.Outro) s.Kind = Kind.Outro;
            }

            int prevMood = -1;
            var kindCount = new Dictionary<Kind, int>();
            foreach (var s in secs)
            {
                int m = MoodFor(style, s.Kind);
                if (m != prevMood) { plan.Moods.Add((s.Start, m)); prevMood = m; }
                kindCount[s.Kind] = kindCount.TryGetValue(s.Kind, out var c) ? c + 1 : 1;
                plan.Lighting.Add((s.Start, LightFor(style, s.Kind, kindCount[s.Kind] - 1)));

                long lastBar = measures.LastOrDefault(t => t < s.End - 500_000 && t > s.Start);
                if (lastBar > 0 && s.End - lastBar < 4_000_000)
                {
                    if (s.Kind == Kind.Solo || s.Kind == Kind.Breakdown) plan.Lighting.Add((lastBar, "strobe_eighth"));
                    else if (s.Kind == Kind.Chorus && style != Style.Neutral) plan.Lighting.Add((lastBar, "strobe_quarter"));
                }
            }
            plan.Lighting.Add((Math.Min(songEnd, lastNote + 1_500_000), "off"));
            plan.Lighting.Sort((a, b) => a.us.CompareTo(b.us));

            var lastChorus = secs.LastOrDefault(s => s.Kind == Kind.Chorus) ?? secs.OrderByDescending(s => s.End - s.Start).First();
            plan.Triggers.Add((lastChorus.Start, "play_special_effect"));

            var grid = new List<long>();
            for (int i = 0; i < measures.Count; i++)
            {
                grid.Add(measures[i]);
                if (i + 1 < measures.Count) grid.Add((measures[i] + measures[i + 1]) / 2);
            }
            grid.Sort();
            long lastCut = long.MinValue / 2;
            foreach (var s in secs)
            {
                long gap = (long)(CutSeconds(s.Kind) * 1_000_000);
                if (s.Start - lastCut > 900_000) { plan.CameraCuts.Add(s.Start); lastCut = s.Start; }
                foreach (var t in grid)
                {
                    if (t <= s.Start || t >= s.End - 400_000) continue;
                    if (t - lastCut >= gap) { plan.CameraCuts.Add(t); lastCut = t; }
                }
            }

            var fills = pc.Drums?.Fills ?? new List<RangeOut>();
            var focus = new List<(long us, byte who)>();
            foreach (var s in secs)
            {
                var cuts = plan.CameraCuts.Where(t => t >= s.Start && t < s.End).ToList();
                switch (s.Kind)
                {
                    case Kind.Solo:
                        focus.Add((s.Start, Guitarist));
                        plan.Spotlights.Add((s.Start, StageFront));
                        plan.Spotlights.Add((s.End, 0));
                        break;
                    case Kind.Verse:
                    case Kind.Chorus:
                    case Kind.PreChorus:
                        if (hasVocals) { focus.Add((s.Start, Vocalist)); if (cuts.Count > 1) focus.Add((cuts[1], 0)); }
                        if (cuts.Count > 3) focus.Add((cuts[3], (focus.Count / 2) % 2 == 0 ? Bassist : Guitarist));
                        if (cuts.Count > 4) focus.Add((cuts[4], 0));
                        break;
                    case Kind.Riff:
                        focus.Add((s.Start, Guitarist));
                        if (cuts.Count > 2) focus.Add((cuts[2], Bassist));
                        if (cuts.Count > 3) focus.Add((cuts[3], 0));
                        break;
                    case Kind.Intro:
                        focus.Add((s.Start, cuts.Count > 0 ? Guitarist : (byte)0));
                        if (cuts.Count > 1) focus.Add((cuts[1], 0));
                        break;
                    default:
                        focus.Add((s.Start, 0));
                        break;
                }
            }
            foreach (var f in fills)
            {
                if (f.EndMicros - f.StartMicros < 700_000) continue;
                if (secs.Any(s => s.Kind == Kind.Solo && f.StartMicros >= s.Start && f.StartMicros < s.End)) continue;
                focus.Add((f.StartMicros, Drummer));
                focus.Add((f.EndMicros, 0));
            }
            focus = Dedup(focus);
            byte cur = 255;
            foreach (var f in focus) if (f.who != cur) { plan.Priorities.Add(f); cur = f.who; }

            if (hasVocals)
                foreach (var s in secs.Where(s => s.Kind == Kind.Chorus))
                {
                    var bars = measures.Where(t => t >= s.Start && t < s.End).ToList();
                    plan.SingAlongs.Add((s.Start, StageLeft | StageRight));
                    if (bars.Count > 4) plan.SingAlongs.Add((bars[bars.Count / 2], StageRight));
                    plan.SingAlongs.Add((s.End, 0));
                }
            var sing = Dedup(plan.SingAlongs); plan.SingAlongs.Clear(); plan.SingAlongs.AddRange(sing);
            var spot = Dedup(plan.Spotlights); plan.Spotlights.Clear(); plan.Spotlights.AddRange(spot);
            return plan;
        }

        private static List<(long us, byte v)> Dedup(List<(long us, byte v)> list)
        {
            var outp = new List<(long us, byte v)>();
            foreach (var g in list.Select((x, i) => (x, i)).OrderBy(t => t.x.us).ThenBy(t => t.i).GroupBy(t => t.x.us))
            {
                var items = g.Select(t => t.x).ToList();
                var pick = items.LastOrDefault(x => x.v != 0);
                outp.Add(pick.us == g.Key && items.Any(x => x.v != 0) ? pick : items.Last());
            }
            return outp;
        }

        private static IEnumerable<Sec> SynthSections(List<long> measures, long firstNote, long lastNote, long end)
        {
            var list = new List<Sec>();
            long cursor = 0;
            if (firstNote > 3_000_000) { list.Add(new Sec { Start = 0, End = firstNote, Name = "Intro", Kind = Kind.Intro }); cursor = firstNote; }
            var bars = measures.Where(t => t >= cursor && t < lastNote).ToList();
            for (int i = 0, n = 0; i < bars.Count; i += 8, n++)
            {
                long st = i == 0 ? cursor : bars[i];
                long en = i + 8 < bars.Count ? bars[i + 8] : lastNote;
                bool chorus = n % 2 == 1;
                list.Add(new Sec { Start = st, End = en, Name = chorus ? $"Chorus {n / 2 + 1}" : $"Verse {n / 2 + 1}", Kind = chorus ? Kind.Chorus : Kind.Verse });
            }
            if (end - lastNote > 2_000_000) list.Add(new Sec { Start = lastNote, End = end, Name = "Outro", Kind = Kind.Outro });
            if (list.Count == 0) list.Add(new Sec { Start = 0, End = end, Name = "Song", Kind = Kind.Verse });
            return list;
        }

        private static long FirstNoteMicros(ProcessedChart pc)
        {
            long best = long.MaxValue;
            foreach (var f in pc.Frets.Values) foreach (var d in f.Diffs) if (d.Count > 0) best = Math.Min(best, d[0].Micros);
            if (pc.Drums != null) foreach (var d in pc.Drums.Diffs) if (d.Count > 0) best = Math.Min(best, d[0].Micros);
            return best == long.MaxValue ? 0 : best;
        }

        public static List<long> MeasureTimes(ProcessedChart pc, long endMicros)
        {
            var src = pc.Source; var list = new List<long>();
            long res = src.Resolution; var sigs = src.TimeSigs;
            int sigIndex = 0, beatInBar = 0; long tick = 0;
            for (int guard = 0; guard < 200_000; guard++)
            {
                while (sigIndex + 1 < sigs.Count && sigs[sigIndex + 1].Tick <= tick) { sigIndex++; beatInBar = 0; }
                var ts = sigs[sigIndex];
                long micros = pc.Tempo.ToMicros(tick);
                if (micros > endMicros) break;
                if (beatInBar == 0) list.Add(micros);
                tick += Math.Max(1, res * 4 / (1 << ts.DenominatorPow));
                beatInBar = (beatInBar + 1) % Math.Max(1, ts.Numerator);
                if (sigIndex + 1 < sigs.Count && tick >= sigs[sigIndex + 1].Tick) tick = sigs[sigIndex + 1].Tick;
            }
            return list;
        }
    }
}
