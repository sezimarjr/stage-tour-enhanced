using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace StageTourEnhanced.Audio
{
    internal static unsafe class AudioOptions
    {
        public sealed class BusOption
        {
            public string Bus, Label;
            public ConfigEntry<int> Volume;
        }

        public static ConfigEntry<bool> MuteAll;
        public static ConfigEntry<bool> MuteOnMiss;
        public static ConfigEntry<bool> WhammyPitch;
        public static readonly List<BusOption> Buses = new();

        private static bool _dumped;
        private static float _next;
        private static bool _dirty = true;

        public static void Init(ConfigFile config, Harmony harmony)
        {
            MuteAll = config.Bind("Dev", "MuteAll", false, "Mutes all game audio (for testing).");
            MuteOnMiss = config.Bind("Audio", "MuteTrackOnMiss", true, "Your instrument's track goes quiet when you miss (game default).");
            WhammyPitch = config.Bind("Audio", "WhammyPitchBend", true, "The whammy bar bends the pitch of your track (game default).");
            void Bus(string bus, string key, string label)
            {
                var e = config.Bind("Audio", key, 100, new ConfigDescription(label + " volume (0-100).", new AcceptableValueRange<int>(0, 100)));
                Buses.Add(new BusOption { Bus = bus, Label = label, Volume = e });
            }
            Bus("bus:/SFX/Gameplay", "GameplaySoundsVolume", "Gameplay Sounds");
            Bus("bus:/SFX/DrumHits", "DrumHitSoundsVolume", "Drum Hit Sounds");
            Bus("bus:/SFX/UI", "MenuSoundsVolume", "Menu Sounds");
            Bus("bus:/SFX/Notifications", "NotificationSoundsVolume", "Notification Sounds");
            Bus("bus:/SFX/Env", "CrowdVolume", "Crowd & Ambience");

            var stemInfo = typeof(RebirthClient.Common.Playback.GameplayStemInfo);
            Patch(harmony, AccessTools.Method(stemInfo, "GetMutePercentage"), nameof(MutePostfix));
            Patch(harmony, AccessTools.Method(stemInfo, "GetPitchShiftMultiplier"), nameof(PitchPostfix));
        }

        private static void Patch(Harmony h, System.Reflection.MethodInfo m, string postfix)
        {
            if (m == null) { Plugin.L.LogWarning("AudioOptions: hook missing for " + postfix); return; }
            h.Patch(m, postfix: new HarmonyMethod(typeof(AudioOptions), postfix));
        }

        private static void MutePostfix(RebirthClient.Common.Playback.GameplayStemInfo __instance, ref float __result)
        {
            if (!MuteOnMiss.Value) { __result = 0f; return; }
            if (__result <= 0f || !ApiGuard.CustomSongActive) return;
            try
            {
                // Custom charts often don't split their audio cleanly (a missing bass track falls back to the
                // backing track, or one file holds the whole mix). Never mute the backing track, and only
                // half-mute a stem that carries most of the song, so a miss can't silence everything.
                var stem = StemOf(__instance);
                if (stem == null) return;
                if (stem == "BackingTrack") { __result = 0f; return; }
                if (CustomAudio.StemShare.TryGetValue(stem, out var share) && share > 0.45) __result = Math.Min(__result, 0.5f);
            }
            catch { }
        }

        private static IntPtr _stemsFor;
        private static readonly Dictionary<IntPtr, string> _stemByInfo = new();
        private static float _nextLookup;

        private static string StemOf(RebirthClient.Common.Playback.GameplayStemInfo info)
        {
            if (_stemByInfo.TryGetValue(info.Pointer, out var name)) return name;
            if (Time.unscaledTime < _nextLookup) return null;
            _nextLookup = Time.unscaledTime + 1f;
            var gm = UnityEngine.Object.FindObjectOfType<RebirthClient.Gameplay.GameplayManager>();
            var arr = gm?._stems?._stemMutingInfo;
            if (arr == null) return null;
            if (gm.Pointer != _stemsFor) { _stemByInfo.Clear(); _stemsFor = gm.Pointer; }
            for (int i = 0; i < arr.Length; i++)
            {
                var e = arr[i];
                if (e == null) continue;
                var n = CustomAudio.StemName(i);
                if (n != null) _stemByInfo[e.Pointer] = n;
            }
            return _stemByInfo.TryGetValue(info.Pointer, out name) ? name : null;
        }
        private static void PitchPostfix(ref float __result) { if (!WhammyPitch.Value) __result = 1f; }

        public static void MarkDirty() => _dirty = true;

        public static void Tick()
        {
            if (MuteAll != null && MuteAll.Value) { try { AudioListener.volume = 0f; } catch { } }
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 1f;
            IntPtr studio;
            try { studio = Fmod.Systems().studio; } catch { return; }
            if (!_dumped && Time.unscaledTime > 15f)
            {
                _dumped = true;
                /* no dump in releases */
            }
            if (MuteAll.Value) SetBusMute(studio, "bus:/", true);
            if (_dirty)
            {
                bool ok = true;
                foreach (var b in Buses) ok &= SetBusVolume(studio, b.Bus, b.Volume.Value / 100f);
                if (ok) _dirty = false;
            }
        }

        public static bool SetBusMute(IntPtr studio, string path, bool mute)
        {
            var b = Encoding.UTF8.GetBytes(path + "\0");
            IntPtr bus;
            fixed (byte* p = b) if (Fmod.FMOD_Studio_System_GetBus(studio, p, out bus) != 0) return false;
            return Fmod.FMOD_Studio_Bus_SetMute(bus, mute ? 1 : 0) == 0;
        }

        public static bool SetBusVolume(IntPtr studio, string path, float volume)
        {
            var b = Encoding.UTF8.GetBytes(path + "\0");
            IntPtr bus;
            fixed (byte* p = b) if (Fmod.FMOD_Studio_System_GetBus(studio, p, out bus) != 0) return false;
            return Fmod.FMOD_Studio_Bus_SetVolume(bus, volume) == 0;
        }

        private delegate int PathFn(IntPtr h, byte* buf, int size, out int got);

        private static string PathOf(IntPtr h, PathFn fn)
        {
            var buf = new byte[512];
            fixed (byte* p = buf)
            {
                if (fn(h, p, buf.Length, out int got) != 0 || got <= 0) return "?";
                return Encoding.UTF8.GetString(buf, 0, Math.Max(0, got - 1));
            }
        }

        private static void Dump(IntPtr studio)
        {
            var sb = new StringBuilder();
            Fmod.FMOD_Studio_System_GetBankCount(studio, out int nb);
            var banks = new IntPtr[nb];
            fixed (IntPtr* pb = banks) Fmod.FMOD_Studio_System_GetBankList(studio, pb, nb, out nb);
            var buses = new SortedSet<string>();
            for (int i = 0; i < nb; i++)
            {
                sb.AppendLine("BANK " + PathOf(banks[i], Fmod.FMOD_Studio_Bank_GetPath));
                var arr = new IntPtr[2048];
                fixed (IntPtr* pa = arr)
                {
                    if (Fmod.FMOD_Studio_Bank_GetBusList(banks[i], pa, arr.Length, out int n) == 0)
                        for (int j = 0; j < n; j++) buses.Add(PathOf(arr[j], Fmod.FMOD_Studio_Bus_GetPath));
                    if (Fmod.FMOD_Studio_Bank_GetEventList(banks[i], pa, arr.Length, out n) == 0)
                        for (int j = 0; j < n; j++) sb.AppendLine("  " + PathOf(arr[j], Fmod.FMOD_Studio_EventDescription_GetPath));
                }
            }
            sb.AppendLine("BUSES");
            foreach (var b in buses) sb.AppendLine("  " + b);
            File.WriteAllText(Path.Combine(Plugin.DataDir, "fmod-dump.txt"), sb.ToString());
        }
    }
}
