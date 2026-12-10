using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace StageTourEnhanced.Charts
{
    public sealed class MidiFile
    {
        public int Format;
        public int TicksPerQuarter;
        public readonly List<MidiTrack> Tracks = new();

        public static MidiFile Read(byte[] bytes)
        {
            var mf = new MidiFile();
            int p = 0;
            while (p + 8 <= bytes.Length)
            {
                string id = Encoding.ASCII.GetString(bytes, p, 4);
                int len = BE32(bytes, p + 4);
                int start = p + 8;
                if (len < 0 || start + len > bytes.Length) len = bytes.Length - start;
                if (id == "MThd")
                {
                    mf.Format = BE16(bytes, start);
                    int division = BE16(bytes, start + 4);
                    if ((division & 0x8000) != 0) throw new InvalidDataException("SMPTE-timed MIDI is not supported");
                    mf.TicksPerQuarter = division;
                }
                else if (id == "MTrk")
                {
                    mf.Tracks.Add(MidiTrack.Parse(bytes, start, len));
                }
                p = start + len;
            }
            if (mf.TicksPerQuarter <= 0) throw new InvalidDataException("MIDI header missing");
            return mf;
        }

        internal static int BE16(byte[] b, int p) => (b[p] << 8) | b[p + 1];
        internal static int BE32(byte[] b, int p) => (b[p] << 24) | (b[p + 1] << 16) | (b[p + 2] << 8) | b[p + 3];
    }

    public struct MidiNote { public long Tick; public long Length; public int Note; public int Velocity; public int Channel; }
    public struct MidiText { public long Tick; public int Type; public string Text; }
    public struct MidiSysex { public long Tick; public byte[] Data; }
    public struct MidiTempo { public long Tick; public int MicrosPerQuarter; }
    public struct MidiTimeSig { public long Tick; public int Numerator; public int DenominatorPow; }

    public sealed class MidiTrack
    {
        public string Name = "";
        public readonly List<MidiNote> Notes = new();
        public readonly List<MidiText> Texts = new();
        public readonly List<MidiSysex> Sysex = new();
        public readonly List<MidiTempo> Tempos = new();
        public readonly List<MidiTimeSig> TimeSigs = new();

        internal static MidiTrack Parse(byte[] b, int start, int len)
        {
            var t = new MidiTrack();
            int p = start, end = start + len;
            long tick = 0;
            int running = 0;
            var open = new Dictionary<int, Stack<(long tick, int vel)>>();

            int VarLen()
            {
                int v = 0;
                for (int i = 0; i < 4 && p < end; i++)
                {
                    byte c = b[p++];
                    v = (v << 7) | (c & 0x7F);
                    if ((c & 0x80) == 0) break;
                }
                return v;
            }

            void NoteOff(int ch, int note, long at)
            {
                int key = (ch << 8) | note;
                if (open.TryGetValue(key, out var st) && st.Count > 0)
                {
                    var (onTick, vel) = st.Pop();
                    t.Notes.Add(new MidiNote { Tick = onTick, Length = at - onTick, Note = note, Velocity = vel, Channel = ch });
                }
            }

            while (p < end)
            {
                tick += VarLen();
                if (p >= end) break;
                int status = b[p];
                if (status < 0x80)
                {
                    if (running == 0) break;
                    status = running;
                }
                else p++;

                if (status == 0xFF)
                {
                    if (p >= end) break;
                    int type = b[p++];
                    int mlen = VarLen();
                    if (p + mlen > end) mlen = end - p;
                    switch (type)
                    {
                        case 0x51 when mlen >= 3:
                            t.Tempos.Add(new MidiTempo { Tick = tick, MicrosPerQuarter = (b[p] << 16) | (b[p + 1] << 8) | b[p + 2] });
                            break;
                        case 0x58 when mlen >= 2:
                            t.TimeSigs.Add(new MidiTimeSig { Tick = tick, Numerator = b[p], DenominatorPow = b[p + 1] });
                            break;
                        case 0x03:
                            if (t.Name.Length == 0) t.Name = DecodeText(b, p, mlen);
                            break;
                        case >= 0x01 and <= 0x0F:
                            t.Texts.Add(new MidiText { Tick = tick, Type = type, Text = DecodeText(b, p, mlen) });
                            break;
                        case 0x2F:
                            p = end; continue;
                    }
                    p += mlen;
                    running = 0;
                }
                else if (status == 0xF0 || status == 0xF7)
                {
                    int slen = VarLen();
                    if (p + slen > end) slen = end - p;
                    var data = new byte[slen];
                    Array.Copy(b, p, data, 0, slen);
                    t.Sysex.Add(new MidiSysex { Tick = tick, Data = data });
                    p += slen;
                    running = 0;
                }
                else
                {
                    running = status;
                    int kind = status & 0xF0, ch = status & 0x0F;
                    int d1 = p < end ? b[p++] : 0;
                    int d2 = (kind == 0xC0 || kind == 0xD0) ? 0 : (p < end ? b[p++] : 0);
                    if (kind == 0x90 && d2 > 0)
                    {
                        int key = (ch << 8) | d1;
                        if (!open.TryGetValue(key, out var st)) open[key] = st = new Stack<(long, int)>();
                        st.Push((tick, d2));
                    }
                    else if (kind == 0x80 || (kind == 0x90 && d2 == 0))
                    {
                        NoteOff(ch, d1, tick);
                    }
                }
            }

            foreach (var kv in open)
                while (kv.Value.Count > 0)
                {
                    var (onTick, vel) = kv.Value.Pop();
                    t.Notes.Add(new MidiNote { Tick = onTick, Length = 0, Note = kv.Key & 0xFF, Velocity = vel, Channel = kv.Key >> 8 });
                }

            t.Notes.Sort((x, y) => x.Tick != y.Tick ? x.Tick.CompareTo(y.Tick) : x.Note.CompareTo(y.Note));
            return t;
        }

        private static string DecodeText(byte[] b, int p, int len)
        {
            try { return Encoding.UTF8.GetString(b, p, len); }
            catch { return Encoding.Latin1.GetString(b, p, len); }
        }
    }
}
