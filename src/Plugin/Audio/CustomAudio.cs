using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using StageTourEnhanced.Charts;

namespace StageTourEnhanced.Audio
{
    internal static unsafe class CustomAudio
    {
        private static readonly Dictionary<string, string[]> StemSources = new()
        {
            ["BackingTrack"] = new[] { "song" },
            ["Guitar"] = new[] { "guitar" },
            ["Bass"] = new[] { "bass" },
            ["Rhythm"] = new[] { "rhythm" },
            ["Keys"] = new[] { "keys" },
            ["Drums"] = new[] { "drums", "drums_1", "drums_2", "drums_3", "drums_4" },
            ["Vocals"] = new[] { "vocals", "vocals_1", "vocals_2" },
        };
        private static readonly Dictionary<RebirthCommon.Info.SongStem, string> StemEnumNames = new()
        {
            [RebirthCommon.Info.SongStem.BackingTrack] = "BackingTrack", [RebirthCommon.Info.SongStem.Guitar] = "Guitar",
            [RebirthCommon.Info.SongStem.Bass] = "Bass", [RebirthCommon.Info.SongStem.Rhythm] = "Rhythm",
            [RebirthCommon.Info.SongStem.Keys] = "Keys", [RebirthCommon.Info.SongStem.Drums] = "Drums",
            [RebirthCommon.Info.SongStem.Vocals] = "Vocals",
        };

        private sealed class Session
        {
            public readonly Dictionary<string, IntPtr> Sounds = new(StringComparer.OrdinalIgnoreCase);
            public readonly List<IntPtr> Buffers = new();
            public bool Released;
        }

        private static readonly ConcurrentDictionary<long, Session> Sessions = new();
        private static long _nextSession;
        private static readonly Fmod.EventCallback CallbackDelegate = OnEvent;
        private static readonly IntPtr CallbackPtr = Marshal.GetFunctionPointerForDelegate(CallbackDelegate);

        public static (IntPtr instance, int lengthMs) Create(CustomSong song, ICollection<string> excludedGameStems, CancellationToken token)
        {
            var (core, studio) = Fmod.Systems();
            var session = new Session();

            var decoded = GetDecoded(core, song);
            if (decoded.Count == 0) throw new InvalidOperationException($"{song.Ini.Name}: no playable audio");

            int rate = decoded.Values.First().Rate;
            long frames = decoded.Values.Max(b => b.Frames * (long)rate / b.Rate);
            int lengthMs = (int)(frames * 1000 / rate);

            foreach (var (gameStem, sources) in StemSources)
            {
                if (excludedGameStems.Contains(gameStem)) continue;
                var parts = sources.Where(decoded.ContainsKey).Select(s => decoded[s]).ToList();
                if (parts.Count == 0) continue;

                long bytes = frames * 2 * sizeof(short);
                var buf = Marshal.AllocHGlobal((IntPtr)bytes);
                try
                {
                    Mix(parts, (short*)buf, frames, rate);
                    var ex = Fmod.CREATESOUNDEXINFO.Create();
                    ex.length = (uint)bytes; ex.numchannels = 2; ex.defaultfrequency = rate; ex.format = Fmod.FORMAT_PCM16;

                    Fmod.Check(Fmod.FMOD_System_CreateSound(core, (byte*)buf, Fmod.OPENMEMORY | Fmod.OPENRAW | Fmod.CREATESAMPLE | Fmod.LOOP_OFF | Fmod.MODE_2D, ref ex, out var sound), "createSound " + gameStem);
                    session.Sounds[gameStem] = sound;
                    Trace.Write($"audio: created sound {gameStem} 0x{sound.ToInt64():X} ({bytes / 1048576} MB)");
                }
                finally { Marshal.FreeHGlobal(buf); }
            }

            long id = Interlocked.Increment(ref _nextSession);
            Sessions[id] = session;
            var path = System.Text.Encoding.UTF8.GetBytes("event:/Music/SongInstance\0");
            IntPtr desc, inst;
            fixed (byte* p = path) Fmod.Check(Fmod.FMOD_Studio_System_GetEvent(studio, p, out desc), "getEvent");
            Fmod.Check(Fmod.FMOD_Studio_EventDescription_CreateInstance(desc, out inst), "createInstance");
            Fmod.FMOD_Studio_EventInstance_SetUserData(inst, (IntPtr)id);
            Fmod.Check(Fmod.FMOD_Studio_EventInstance_SetCallback(inst, CallbackPtr, Fmod.CB_DESTROYED | Fmod.CB_CREATE_PROGRAMMER_SOUND | Fmod.CB_DESTROY_PROGRAMMER_SOUND), "setCallback");
            Fmod.FMOD_Studio_EventInstance_SetPaused(inst, 1);
            Fmod.FMOD_Studio_EventInstance_Start(inst);
            Fmod.FMOD_Studio_EventInstance_Release(inst);
            Fmod.FMOD_Studio_System_FlushCommands(studio);
            Trace.Write($"audio: event 0x{inst.ToInt64():X} session {id} started (paused)");
            Plugin.L.LogInfo($"[audio] {song.Ini.Name}: {session.Sounds.Count} stems ({string.Join(", ", session.Sounds.Keys)}), {lengthMs / 1000.0:0.0}s @ {rate} Hz");
            return (inst, lengthMs);
        }

        public static IEnumerable<string> GameStemNames(IEnumerable<RebirthCommon.Info.SongStem> stems)
        {
            foreach (var s in stems) if (StemEnumNames.TryGetValue(s, out var n)) yield return n;
        }

        private static int OnEvent(uint type, IntPtr instance, IntPtr parameters)
        {
            try
            {
                Fmod.FMOD_Studio_EventInstance_GetUserData(instance, out var ud);
                if (!Sessions.TryGetValue((long)ud, out var session)) return Fmod.OK;

                if (type == Fmod.CB_CREATE_PROGRAMMER_SOUND)
                {
                    var props = (Fmod.PROGRAMMER_SOUND_PROPERTIES*)parameters;
                    var name = Marshal.PtrToStringUTF8(props->name) ?? "";
                    if (session.Sounds.TryGetValue(name, out var sound)) { props->sound = sound; props->subsoundIndex = -1; }
                }
                else if (type == Fmod.CB_DESTROYED)
                {
                    Sessions.TryRemove((long)ud, out _);
                    if (!session.Released)
                    {
                        session.Released = true;
                        foreach (var s in session.Sounds.Values) Fmod.FMOD_Sound_Release(s);
                    }
                }
            }
            catch (Exception e) { Trace.Write("fmod cb EXCEPTION " + e);  }
            return Fmod.OK;
        }

        private static readonly object CacheLock = new();
        private static string _cachedId;
        private static Lazy<Dictionary<string, PcmBuffer>> _cached;

        private static Dictionary<string, PcmBuffer> GetDecoded(IntPtr core, CustomSong song)
        {
            Lazy<Dictionary<string, PcmBuffer>> lazy;
            lock (CacheLock)
            {
                if (_cachedId != song.Id || _cached == null)
                {
                    _cachedId = song.Id;
                    _cached = new Lazy<Dictionary<string, PcmBuffer>>(() => DecodeAll(core, song), System.Threading.LazyThreadSafetyMode.ExecutionAndPublication);
                }
                lazy = _cached;
            }
            return lazy.Value;
        }

        private static Dictionary<string, PcmBuffer> DecodeAll(IntPtr core, CustomSong song)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var decoded = new Dictionary<string, PcmBuffer>(StringComparer.OrdinalIgnoreCase);
            foreach (var (stem, file) in song.Stems)
            {
                try { decoded[stem] = Decode(core, song.ReadFile(file)); }
                catch (Exception e) { Plugin.L.LogWarning($"[audio] {song.Ini.Name}: could not decode {file}: {e.Message}"); }
            }
            Trace.Write($"audio: decoded {decoded.Count} stems of '{song.Ini.Name}' in {sw.ElapsedMilliseconds} ms");
            MeasureShares(song, decoded);
            return decoded;
        }

        /// How much of the song's loudness each game stem carries (0..1), for the current custom song.
        /// Used so that muting a missed part can't silence a chart whose audio is mostly in one file.
        public static volatile Dictionary<string, double> StemShare = new(StringComparer.OrdinalIgnoreCase);

        private static void MeasureShares(CustomSong song, Dictionary<string, PcmBuffer> decoded)
        {
            try
            {
                var energy = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (var (gameStem, sources) in StemSources)
                {
                    double e = 0;
                    foreach (var src in sources)
                    {
                        if (!decoded.TryGetValue(src, out var pcm) || pcm?.Samples == null) continue;
                        var a = pcm.Samples;
                        for (int i = 0; i < a.Length; i += 61) { double v = a[i]; e += v * v; }
                    }
                    if (e > 0) energy[gameStem] = e;
                }
                double total = 0;
                foreach (var v in energy.Values) total += v;
                var shares = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                if (total > 0) foreach (var (k, v) in energy) shares[k] = v / total;
                StemShare = shares;
                var parts = new List<string>();
                foreach (var (k, v) in shares) parts.Add($"{k} {v:P0}");
                Plugin.L.LogInfo($"[audio] {song.Ini.Name}: loudness by stem: {string.Join(", ", parts)}");
            }
            catch (Exception e) { Plugin.L.LogWarning("[audio] couldn't measure stems: " + e.Message); }
        }

        public static string StemName(int index)
        {
            return StemEnumNames.TryGetValue((RebirthCommon.Info.SongStem)index, out var n) ? n : null;
        }

        private static PcmBuffer Decode(IntPtr core, byte[] data)
        {
            if (OggOpus.IsOpus(data)) return OggOpus.Decode(data);
            return DecodeWithFmod(core, data);
        }

        private static PcmBuffer DecodeWithFmod(IntPtr core, byte[] data)
        {
            IntPtr sound;
            fixed (byte* p = data)
            {
                var ex = Fmod.CREATESOUNDEXINFO.Create();
                ex.length = (uint)data.Length;
                Fmod.Check(Fmod.FMOD_System_CreateSound(core, p, Fmod.OPENMEMORY | Fmod.CREATESAMPLE | Fmod.ACCURATETIME | Fmod.LOOP_OFF | Fmod.MODE_2D, ref ex, out sound), "decode createSound");
            }
            try
            {
                Fmod.Check(Fmod.FMOD_Sound_GetFormat(sound, out _, out int format, out int channels, out int bits), "getFormat");
                Fmod.FMOD_Sound_GetDefaults(sound, out float freq, out _);
                Fmod.Check(Fmod.FMOD_Sound_GetLength(sound, out uint byteLen, Fmod.TIMEUNIT_PCMBYTES), "getLength");
                Fmod.Check(Fmod.FMOD_Sound_Lock(sound, 0, byteLen, out var p1, out var p2, out uint l1, out uint l2), "lock");
                try
                {
                    int bytesPerSample = Math.Max(1, bits / 8);
                    long samples = ((long)l1 + l2) / bytesPerSample;
                    var pcm = new short[samples];
                    long o = 0;
                    Convert((byte*)p1, l1 / (uint)bytesPerSample, format, pcm, ref o);
                    if (p2 != IntPtr.Zero && l2 > 0) Convert((byte*)p2, l2 / (uint)bytesPerSample, format, pcm, ref o);
                    return new PcmBuffer(pcm, channels, (int)freq);
                }
                finally { Fmod.FMOD_Sound_Unlock(sound, p1, p2, l1, l2); }
            }
            finally { Fmod.FMOD_Sound_Release(sound); }
        }

        private static void Convert(byte* c, uint samples, int format, short[] dst, ref long o)
        {
            for (uint i = 0; i < samples && o < dst.Length; i++, o++)
                dst[o] = format switch
                {
                    Fmod.FORMAT_PCM16 => ((short*)c)[i],
                    Fmod.FORMAT_PCMFLOAT => (short)Math.Clamp(((float*)c)[i] * 32767f, -32768f, 32767f),
                    Fmod.FORMAT_PCM8 => (short)((c[i] - 128) << 8),
                    Fmod.FORMAT_PCM24 => (short)(c[i * 3 + 1] | (c[i * 3 + 2] << 8)),
                    Fmod.FORMAT_PCM32 => (short)(((int*)c)[i] >> 16),
                    _ => 0,
                };
        }

        private static void Mix(List<PcmBuffer> parts, short* dst, long frames, int rate)
        {
            for (long f = 0; f < frames; f++)
            {
                int l = 0, r = 0;
                foreach (var b in parts)
                {
                    long sf = b.Rate == rate ? f : f * b.Rate / rate;
                    if (sf >= b.Frames) continue;
                    if (b.Channels == 1) { int v = b.Samples[sf]; l += v; r += v; }
                    else { l += b.Samples[sf * b.Channels]; r += b.Samples[sf * b.Channels + 1]; }
                }
                dst[f * 2] = (short)Math.Clamp(l, short.MinValue, short.MaxValue);
                dst[f * 2 + 1] = (short)Math.Clamp(r, short.MinValue, short.MaxValue);
            }
        }
    }
}
