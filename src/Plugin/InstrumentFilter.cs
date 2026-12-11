using System;
using System.Collections.Generic;
using HarmonyLib;
using RebirthCommon.Info;
using UnityEngine;

namespace StageTourEnhanced
{
    /// Song setup: a custom song only offers the instruments it has a chart for (no drum chart = no drums).
    /// Official songs are untouched. If someone already has a missing instrument selected, Ready is held
    /// back with a note on screen until they pick another one.
    internal static class InstrumentFilter
    {
        // Instruments we took out of each panel's allowed set, so they can go back for the next song.
        private static readonly Dictionary<IntPtr, List<Instrument>> _removed = new();
        private static RebirthClient.Menu.MenuStateManager _state;
        private static string _note; private static float _noteUntil;

        public static void Init(Harmony harmony)
        {
            var t = typeof(RebirthClient.Common.Menu.PlayerPanels.BaseDifficultySelectPanelMenu);
            foreach (var name in new[] { "OnRefresh", "SelectInstrument" })
            {
                var m = AccessTools.Method(t, name);
                if (m != null) harmony.Patch(m, prefix: new HarmonyMethod(typeof(InstrumentFilter), nameof(FilterPrefix)));
                else Plugin.L.LogWarning("InstrumentFilter: " + name + " missing");
            }
            var ready = AccessTools.Method(t, "CanReadyWithSelectedInstrument");
            if (ready != null) harmony.Patch(ready, postfix: new HarmonyMethod(typeof(InstrumentFilter), nameof(ReadyPostfix)));
        }

        private static RebirthCommon.Song.SongEntry CurrentSong()
        {
            try
            {
                if (_state == null) _state = UnityEngine.Object.FindObjectOfType<RebirthClient.Menu.MenuStateManager>();
                return _state?.GameplayParameters.Song;
            }
            catch { _state = null; return null; }
        }

        /// Parts a custom song has; null for official songs (they have everything).
        private static HashSet<Instrument> Available(RebirthCommon.Song.SongEntry song)
        {
            var id = song?.Id;
            if (id == null || !CustomSongs.ById.TryGetValue(id, out var e)) return null;
            var d = e.Difficulty;
            var set = new HashSet<Instrument>();
            if (d.ContainsKey("LeadGuitar")) set.Add(Instrument.FiveFretGuitar);
            if (d.ContainsKey("RhythmGuitar")) set.Add(Instrument.FiveFretRhythm);
            if (d.ContainsKey("Drums")) { set.Add(Instrument.FourLaneDrums); set.Add(Instrument.ProDrums); }
            if (d.ContainsKey("Vocals")) set.Add(Instrument.Vocals);
            if (d.ContainsKey("FourLanePad")) set.Add(Instrument.FourLanePad);
            if (d.ContainsKey("FiveLanePad")) set.Add(Instrument.FiveLanePad);
            return set;
        }

        private static void FilterPrefix(RebirthClient.Common.Menu.PlayerPanels.BaseDifficultySelectPanelMenu __instance)
        {
            try
            {
                var allowed = RebirthClient.Common.Menu.PlayerPanels.BaseDifficultySelectPanelMenu._allowedInstruments; // shared by every panel
                if (allowed == null) return;
                if (_removed.TryGetValue(allowed.Pointer, out var back))
                {
                    foreach (var i in back) allowed.Add(i);
                    _removed.Remove(allowed.Pointer);
                }
                if (__instance.IsKaraoke) return;
                var have = Available(CurrentSong());
                if (have == null) return;
                var taken = new List<Instrument>();
                foreach (var i in new[] { Instrument.FiveFretGuitar, Instrument.FiveFretRhythm, Instrument.FourLaneDrums, Instrument.ProDrums, Instrument.Vocals, Instrument.Harmony, Instrument.FourLanePad, Instrument.FiveLanePad })
                    if (!have.Contains(i) && allowed.Contains(i)) { allowed.Remove(i); taken.Add(i); }
                if (taken.Count > 0) _removed[allowed.Pointer] = taken;
            }
            catch (Exception e) { Plugin.L.LogWarning("InstrumentFilter: " + e.Message); }
        }

        private static void ReadyPostfix(RebirthClient.Common.Menu.PlayerPanels.BaseDifficultySelectPanelMenu __instance, ref bool __result)
        {
            if (!__result) return;
            try
            {
                if (__instance.IsKaraoke) return;
                var song = CurrentSong();
                var have = Available(song);
                var inst = __instance.Player?._Profile_k__BackingField?._Instrument_k__BackingField;
                if (have == null || inst == null || have.Contains(inst.Value)) return;
                __result = false;
                string part = inst.Value switch
                {
                    Instrument.FourLaneDrums or Instrument.ProDrums => "drums",
                    Instrument.Vocals or Instrument.Harmony => "vocals",
                    Instrument.FiveFretRhythm => "bass/rhythm",
                    Instrument.FourLanePad or Instrument.FiveLanePad => "4/5-lane track",
                    _ => "lead guitar",
                };
                _note = $"<b>{song?._song?.Name.Original ?? "This song"}</b> has no {part} chart. Pick another instrument.";
                _noteUntil = Time.unscaledTime + 4f;
            }
            catch (Exception e) { Plugin.L.LogWarning("InstrumentFilter ready: " + e.Message); }
        }

        /// Shown on the setup screen when Ready was held back.
        public static string Note => Time.unscaledTime < _noteUntil ? _note : null;
    }
}
