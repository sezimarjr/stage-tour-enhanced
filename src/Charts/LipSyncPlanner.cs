using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace StageTourEnhanced.Charts
{
    public static class LipSyncPlanner
    {
        public const int Aaa = 0, Eh = 1, Ahh = 2, Ohh = 3, Uuu = 4, Iee = 5, Rrr = 6, Www = 7, Sss = 8, Fff = 9, Tth = 10, Mbp = 11, Ssh = 12, Schwa = 13, Gk = 14, Lntd = 15;
        public const int Rest = -1;

        public readonly struct Key
        {
            public readonly long Us; public readonly int Viseme; public readonly float Weight; public readonly string Word;
            public Key(long us, int v, float w, string word) { Us = us; Viseme = v; Weight = w; Word = word; }
            public override string ToString() => $"{Us / 1e6:F3} {(Viseme < 0 ? "-" : Viseme.ToString())} {Weight:0.##} {Word}";
        }

        public static List<Key> Build(VocalsOut vocals)
        {
            var keys = new List<Key>();
            var notes = vocals.Parts[0].Notes;
            if (notes.Count == 0) return Fallback(vocals);

            keys.Add(new Key(0, Rest, 0, ""));
            for (int i = 0; i < notes.Count; i++)
            {
                var n = notes[i];
                if (n.Slide && keys.Count > 0) continue;
                long end = n.End;

                for (int j = i + 1; j < notes.Count && notes[j].Slide && notes[j].Start - end < 80_000; j++) end = notes[j].End;
                long nextStart = i + 1 < notes.Count ? notes[i + 1].Start : long.MaxValue;
                Syllable(keys, n.Start, end, n.Lyric, nextStart);
            }
            return Clean(keys);
        }

        private static List<Key> Fallback(VocalsOut vocals)
        {
            var keys = new List<Key> { new Key(0, Rest, 0, "") };
            var ly = vocals.Parts[0].Lyrics;
            for (int i = 0; i < ly.Count; i++)
            {
                long st = ly[i].us, next = i + 1 < ly.Count ? ly[i + 1].us : st + 400_000;
                long end = st + Math.Min(Math.Max(next - st - 40_000, 80_000), 500_000);
                Syllable(keys, st, end, ly[i].text, next);
            }
            return Clean(keys);
        }

        private static void Syllable(List<Key> keys, long start, long end, string lyric, long nextStart)
        {
            string word = Clean(lyric);
            var (onset, vowel, coda) = Split(word);
            long len = Math.Max(40_000, end - start);
            long t = start;
            if (onset >= 0)
            {
                keys.Add(new Key(t, onset, 0.75f, word));
                t += Math.Min(70_000, len / 4);
            }
            keys.Add(new Key(t, vowel, 1f, word));
            if (coda >= 0 && len > 160_000) keys.Add(new Key(Math.Max(t + 40_000, end - Math.Min(70_000, len / 4)), coda, 0.7f, word));

            if (nextStart - end > 140_000) keys.Add(new Key(end + 20_000, Rest, 0, ""));
        }

        private static string Clean(string lyric)
        {
            var sb = new StringBuilder();
            foreach (var c in lyric ?? "") if (char.IsLetter(c) || c == '\'') sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }

        public static (int onset, int vowel, int coda) Split(string w)
        {
            if (string.IsNullOrEmpty(w)) return (Rest, Ahh, Rest);
            int firstV = w.IndexOfAny("aeiouy".ToCharArray());
            if (firstV == 0 && w[0] == 'y' && w.Length > 1) firstV = w.IndexOfAny("aeiou".ToCharArray(), 1) is var k && k > 0 ? k : 0;
            if (firstV < 0) return (Consonant(w, 0), Schwa, Rest);
            int lastV = firstV; while (lastV + 1 < w.Length && "aeiouy".IndexOf(w[lastV + 1]) >= 0) lastV++;
            string nucleus = w.Substring(firstV, lastV - firstV + 1);
            string after = w.Substring(lastV + 1);
            int onset = firstV > 0 ? Consonant(w, 0) : Rest;
            int coda = after.Length > 0 ? Consonant(after, Math.Max(0, LastConsonantStart(after))) : Rest;
            return (onset, Vowel(nucleus, after), coda);
        }

        private static int LastConsonantStart(string s)
        {
            if (s.EndsWith("sh") || s.EndsWith("ch") || s.EndsWith("th") || s.EndsWith("ng") || s.EndsWith("ck")) return s.Length - 2;
            if (s.EndsWith("e") && s.Length > 1) return s.Length - 2;
            return s.Length - 1;
        }

        private static int Vowel(string v, string after)
        {
            if (v.StartsWith("ee") || v.StartsWith("ea") || v.StartsWith("ie") || v == "i" && after.EndsWith("e") || v == "y" || v == "ey") return Iee;
            if (v.StartsWith("oo") || v.StartsWith("ou") || v == "u" && after.EndsWith("e") || v.StartsWith("ew") || v.StartsWith("ue")) return Uuu;
            if (v.StartsWith("o") || v.StartsWith("au") || v.StartsWith("aw")) return Ohh;
            if (v.StartsWith("ai") || v.StartsWith("ay") || v == "a" && after.EndsWith("e")) return Aaa;
            if (v.StartsWith("a")) return Ahh;
            if (v.StartsWith("e")) return after.StartsWith("r") ? Rrr : Eh;
            if (v.StartsWith("i")) return after.StartsWith("r") ? Rrr : Iee;
            if (v.StartsWith("u")) return after.StartsWith("r") ? Rrr : Schwa;
            return Ahh;
        }

        private static int Consonant(string s, int i)
        {
            if (i >= s.Length) return Rest;
            string two = i + 1 < s.Length ? s.Substring(i, 2) : "";
            if (two == "th") return Tth;
            if (two == "sh" || two == "ch") return Ssh;
            if (two == "wh") return Www;
            if (two == "ph") return Fff;
            return s[i] switch
            {
                'm' or 'b' or 'p' => Mbp,
                'f' or 'v' => Fff,
                's' or 'z' or 'c' or 'x' => Sss,
                'j' => Ssh,
                'r' => Rrr,
                'w' => Www,
                'l' or 'n' or 't' or 'd' => Lntd,
                'g' or 'k' or 'q' or 'h' => Gk,
                'y' => Iee,
                _ => Schwa,
            };
        }

        private static List<Key> Clean(List<Key> keys)
        {
            var sorted = keys.Select((k, i) => (k, i)).OrderBy(t => t.k.Us).ThenBy(t => t.i).Select(t => t.k).ToList();
            var outp = new List<Key>();
            foreach (var k in sorted)
            {
                if (outp.Count > 0 && outp[^1].Us == k.Us) outp[^1] = k;
                else if (outp.Count > 0 && outp[^1].Viseme == k.Viseme && Math.Abs(outp[^1].Weight - k.Weight) < 0.01f) continue;
                else outp.Add(k);
            }
            return outp;
        }
    }
}
