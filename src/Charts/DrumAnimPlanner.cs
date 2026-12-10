using System;
using System.Collections.Generic;
using System.Linq;

namespace StageTourEnhanced.Charts
{
    public static class DrumAnimPlanner
    {
        public static readonly string[] TypeNames =
        {
            "l_H_no_snare","l_R_no_snare","l_C_no_snare","l_H_2_backbeat","l_R_2_backbeat","l_C_2_backbeat","l_M_2_backbeat",
            "l_H_2_frontbeat","l_R_2_frontbeat","l_C_2_frontbeat","l_M_2_frontbeat","l_H_4_backbeat","l_R_4_backbeat","l_C_4_backbeat",
            "l_M_4_backbeat","l_H_4_frontbeat","l_R_4_frontbeat","l_C_4_frontbeat","l_M_4_frontbeat","l_H_4_backbeat_back",
            "l_R_4_backbeat_back","l_C_4_backbeat_back","l_H_4_backbeat_front","l_R_4_backbeat_front","l_C_4_backbeat_front",
            "l_H_4_surfer","l_H_disco","l_H_blast","l_R_blast","l_H_hammerblast","l_R_hammerblast","l_freestyle","l_freestyle_cymbals",
            "l_S_single_roll","l_T_single_roll","l_M_single_roll","l_F_single_roll","l_H_swell","l_R_swell","l_C_swell","l_RC_swell",
        };
        public static readonly Dictionary<string, byte> Ids = BuildIds();
        private static Dictionary<string, byte> BuildIds()
        {
            var d = new Dictionary<string, byte>();
            for (int i = 0; i < TypeNames.Length; i++) d[TypeNames[i]] = (byte)i;
            string[] one = { "o_S_flam", "o_RC", "o_C", "o_R", "o_SR", "o_SC", "o_MF", "o_STMF_flams", "o_STS_flams", "o_STMF_sixteenths", "o_STMF_eights", "o_STMF", "o_STFF", "o_STFT", "o_S_one_and_a" };
            for (int i = 0; i < one.Length; i++) d[one[i]] = (byte)(100 + i);
            d["idle"] = 200;
            return d;
        }

        public readonly struct Anim
        {
            public readonly long Us; public readonly string Name; public readonly float Speed;
            public Anim(long us, string name, float speed) { Us = us; Name = name; Speed = speed; }
            public byte Id => Ids[Name];
            public override string ToString() => $"{Us / 1e6,8:F2} {Name} x{Speed}";
        }

        private struct Beat { public long Start, End; public int Index, PerBar; public bool BarStart; }

        const byte Kick = GameBits.Kick, Snare = GameBits.Snare, YPad = GameBits.YellowPad, BPad = GameBits.BluePad, GPad = GameBits.GreenPad,
                   YCym = GameBits.YellowCym, BCym = GameBits.BlueCym, GCym = GameBits.GreenCym;

        public static List<Anim> Build(ProcessedChart pc)
        {
            var result = new List<Anim>();
            var notes = pc.Drums?.Diffs[3];
            if (notes == null || notes.Count == 0) { result.Add(new Anim(0, "idle", 1)); return result; }

            bool proCymbals = notes.Any(n => (n.Lanes & (YCym | BCym | GCym)) != 0);
            byte Lanes(DrumNoteOut n)
            {
                byte l = n.Lanes;
                if (!proCymbals)
                {
                    if ((l & YPad) != 0) { l = (byte)((l & ~YPad) | YCym); }
                    if ((l & GPad) != 0) { l = (byte)((l & ~GPad) | GCym); }
                }
                return l;
            }

            var beats = Beats(pc, notes[^1].Micros + 2_000_000);
            var fillRanges = pc.Drums.Fills;
            int ni = 0;
            var perBeat = new List<List<(long us, byte lanes)>>();
            foreach (var b in beats)
            {
                var list = new List<(long, byte)>();
                while (ni < notes.Count && notes[ni].Micros < b.Start - Tol(b)) ni++;
                int k = ni;
                while (k < notes.Count && notes[k].Micros < b.End - Tol(b)) { list.Add((notes[k].Micros, Lanes(notes[k]))); k++; }
                perBeat.Add(list);
            }

            var isFill = new bool[beats.Count];
            for (int i = 0; i < beats.Count; i++)
            {
                var ns = perBeat[i];
                int cym = ns.Count(n => (n.lanes & (YCym | BCym | GCym)) != 0);
                int drums = ns.Count(n => (n.lanes & (Snare | YPad | BPad | GPad)) != 0);
                bool inFill = fillRanges.Any(f => beats[i].Start >= f.StartMicros - 20_000 && beats[i].Start < f.EndMicros);
                isFill[i] = (cym == 0 && drums >= 3) || (inFill && cym == 0 && drums >= 1);
            }

            string active = null; float activeSpeed = 0; bool afterOneShot = true;
            void Emit(long us, string name, float speed, bool loop)
            {
                if (!Ids.ContainsKey(name)) name = "l_H_4_backbeat";
                if (loop && !afterOneShot && name == active && Math.Abs(speed - activeSpeed) < 0.01f) return;
                if (result.Count > 0 && result[^1].Us >= us) us = result[^1].Us + 1000;
                result.Add(new Anim(us, name, speed));
                if (loop) { active = name; activeSpeed = speed; afterOneShot = false; } else afterOneShot = true;
            }

            Emit(0, "idle", 1, true);
            int bi = 0;
            while (bi < beats.Count)
            {
                if (!beats[bi].BarStart && bi != 0) { bi++; continue; }
                int barEnd = bi + 1; while (barEnd < beats.Count && !beats[barEnd].BarStart) barEnd++;

                var groove = Enumerable.Range(bi, barEnd - bi).Where(i => !isFill[i]).ToList();
                var gNotes = groove.SelectMany(i => perBeat[i]).ToList();
                if (groove.Count > 0)
                {
                    long at = beats[groove[0]].Start;
                    if (gNotes.Count == 0)
                    {
                        if (active != "idle") Emit(at, "idle", 1, true);
                    }
                    else
                    {
                        var first = gNotes[0];
                        if (afterOneShot && (first.lanes & GCym) != 0 && Math.Abs(first.us - at) < Tol(beats[groove[0]]) && groove.Count > 1)
                        {
                            Emit(first.us, (first.lanes & Snare) != 0 ? "o_SC" : "o_C", 1, false);
                            at = beats[groove[1]].Start;
                        }
                        var (name, speed) = Groove(groove.Select(i => (beats[i], perBeat[i])).ToList());
                        Emit(at, name, speed, true);
                    }
                }

                for (int i = bi; i < barEnd; i++)
                {
                    if (!isFill[i] || (i > bi && isFill[i - 1])) continue;
                    int j = i; while (j < barEnd && isFill[j]) j++;
                    var fn = Enumerable.Range(i, j - i).SelectMany(x => perBeat[x]).ToList();
                    if (fn.Count == 0) continue;
                    int sn = fn.Count(n => (n.lanes & Snare) != 0), hi = fn.Count(n => (n.lanes & (YPad | BPad)) != 0), lo = fn.Count(n => (n.lanes & GPad) != 0);
                    string roll = sn >= (hi + lo) * 2 ? "l_S_single_roll" : (hi > 0 && lo > 0) ? "l_M_single_roll" : lo > hi ? "l_F_single_roll" : "l_T_single_roll";
                    double rate = fn.Count / (double)(j - i);
                    Emit(fn[0].us, roll, Snap(rate / 4.0), false);

                    if (j < barEnd && !isFill[j] && groove.Count > 0)
                    {
                        var (name, speed) = Groove(groove.Select(x => (beats[x], perBeat[x])).ToList());
                        Emit(beats[j].Start, name, speed, true);
                    }
                }
                bi = barEnd;
            }
            return result;
        }

        private static (string name, float speed) Groove(List<(Beat beat, List<(long us, byte lanes)> notes)> beats)
        {
            int nb = beats.Count;
            var all = beats.SelectMany(b => b.notes).ToList();
            int h = all.Count(n => (n.lanes & YCym) != 0), r = all.Count(n => (n.lanes & BCym) != 0), c = all.Count(n => (n.lanes & GCym) != 0);
            int toms = all.Count(n => (n.lanes & (YPad | BPad | GPad)) != 0);
            int handHits = Math.Max(Math.Max(h, r), Math.Max(c, toms));
            string hand = handHits == 0 ? "H" : handHits == toms && toms > h + r + c ? "M" : h >= r && h >= c ? "H" : r >= c ? "R" : "C";
            double handRate = handHits / (double)nb;

            var snares = new List<(int beatIdx, double frac)>();
            foreach (var (beat, ns) in beats)
                foreach (var n in ns.Where(n => (n.lanes & Snare) != 0))
                    snares.Add((beat.Index, (n.us - beat.Start) / (double)Math.Max(1, beat.End - beat.Start)));
            double snareRate = snares.Count / (double)nb;
            int kicksWithSnare = all.Count(n => (n.lanes & Snare) != 0 && (n.lanes & Kick) != 0);

            if (snareRate >= 1.8)
            {
                string kind = kicksWithSnare >= snares.Count * 0.7 ? "hammerblast" : "blast";
                return ($"l_{(hand == "R" || hand == "C" ? "R" : "H")}_{kind}", Snap(snareRate / 1.0));
            }
            if (snares.Count == 0)
                return (hand == "M" ? "l_C_no_snare" : $"l_{hand}_no_snare", 1);

            var onBeat = snares.Where(s => s.frac < 0.2 || s.frac > 0.85).Select(s => s.frac > 0.85 ? s.beatIdx + 1 : s.beatIdx).Distinct().ToList();
            int perBar = beats[0].beat.PerBar;
            bool every = onBeat.Count >= Math.Min(nb, perBar) && nb >= 2;
            bool odd = onBeat.Count > 0 && onBeat.All(i => i % 2 == 1);
            bool even = onBeat.Count > 0 && onBeat.All(i => i % 2 == 0);
            bool halfTime = perBar == 4 && onBeat.Count == 1 && onBeat[0] == 2 && nb >= 3;

            string pattern; float speed; int hits;
            if (every) { pattern = "frontbeat"; speed = 2; hits = handRate > 2.5 ? 4 : 2; }
            else if (halfTime) { pattern = "backbeat"; speed = 0.5f; hits = handRate >= 0.75 ? 4 : 2; }
            else if (even) { pattern = "frontbeat"; speed = 1; hits = handRate > 1.4 ? 4 : 2; }
            else { pattern = "backbeat"; speed = 1; hits = handRate > 1.4 ? 4 : 2; }
            if (handRate > 3.2 && speed == 1) speed = 2;
            return ($"l_{hand}_{hits}_{pattern}", speed);
        }

        private static long Tol(Beat b) => (b.End - b.Start) / 8;

        private static float Snap(double s)
        {
            float[] ok = { 0.5f, 0.75f, 1f, 1.5f, 2f, 3f, 4f };
            return ok.OrderBy(x => Math.Abs(x - s)).First();
        }

        private static List<Beat> Beats(ProcessedChart pc, long endMicros)
        {
            var src = pc.Source; var list = new List<Beat>();
            long res = src.Resolution; var sigs = src.TimeSigs;
            int sigIndex = 0, beatInBar = 0; long tick = 0;
            for (int guard = 0; guard < 400_000; guard++)
            {
                while (sigIndex + 1 < sigs.Count && sigs[sigIndex + 1].Tick <= tick) { sigIndex++; beatInBar = 0; }
                var ts = sigs[sigIndex];
                long beatTicks = Math.Max(1, res * 4 / (1 << ts.DenominatorPow));
                long next = tick + beatTicks;
                if (sigIndex + 1 < sigs.Count && next > sigs[sigIndex + 1].Tick) next = sigs[sigIndex + 1].Tick;
                long us = pc.Tempo.ToMicros(tick);
                if (us > endMicros) break;
                list.Add(new Beat { Start = us, End = pc.Tempo.ToMicros(next), Index = beatInBar, PerBar = Math.Max(1, ts.Numerator), BarStart = beatInBar == 0 });
                tick = next;
                beatInBar = (beatInBar + 1) % Math.Max(1, ts.Numerator);
            }
            return list;
        }
    }
}
