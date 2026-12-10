using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes;
using RebirthCommon.Info;

namespace StageTourEnhanced
{
    /// Co-op Tour: never offer a custom song that is missing a part someone in the band plays
    /// (e.g. no vocal chart for the singer, no drum chart for the drummer). Official songs have every part.
    internal static unsafe class TourSongFilter
    {
        [DllImport("GameAssembly", CallingConvention = CallingConvention.Cdecl)]
        private static extern void il2cpp_gc_wbarrier_set_field(IntPtr obj, IntPtr* targetAddress, IntPtr value);

        public static void Init(Harmony harmony)
        {
            var m = AccessTools.Method(typeof(RebirthClient.Campaign.TourTimeline.SongSelection.SongSelectionSubMenu), "GetCandidates");
            if (m != null) harmony.Patch(m, postfix: new HarmonyMethod(typeof(TourSongFilter), nameof(Postfix)));
            else Plugin.L.LogWarning("TourSongFilter: GetCandidates missing");
        }

        private static string PartKey(Instrument i) => i switch
        {
            Instrument.FiveFretGuitar => "LeadGuitar",
            Instrument.FiveFretRhythm => "RhythmGuitar",
            Instrument.FourLaneDrums or Instrument.ProDrums => "Drums",
            Instrument.Vocals or Instrument.Harmony => "Vocals",
            _ => null,
        };

        private static List<string> NeededParts()
        {
            var parts = new List<string>();
            var arr = RebirthClient.Common.GlobalVariables.Players?._players;
            if (arr == null) return parts;
            foreach (var p in arr)
            {
                if (p == null || p.TryCast<RebirthClient.Common.Players.LocalPlayer>() == null) continue;
                var prof = p._Profile_k__BackingField;
                if (prof == null) continue;
                var key = PartKey(prof._Instrument_k__BackingField);
                if (key != null && !parts.Contains(key)) parts.Add(key);
            }
            return parts;
        }

        private static void Postfix(Il2CppObjectBase __result)
        {
            try
            {
                if (__result == null || !TourSync.Enabled.Value) return;
                var parts = NeededParts();
                if (parts.Count == 0) return;

                var list = __result;
                byte* lp = (byte*)list.Pointer;
                int size = *(int*)(lp + Raw.FieldOffset(list, "_size"));
                var items = Raw.ReadPtr(list, "_items");
                if (items == IntPtr.Zero || size <= 0) return;
                byte* data = (byte*)items + 0x20;
                const int elem = 16; // (SongEntry ref, float)

                // Count first: if too few songs would be left, leave the list alone rather than break Tour.
                int keepable = 0;
                for (int i = 0; i < size; i++)
                {
                    var sp = *(IntPtr*)(data + i * elem);
                    if (sp == IntPtr.Zero) { keepable++; continue; }
                    var sid = new RebirthCommon.Song.SongEntry(sp).Id;
                    if (!CustomSongs.ById.TryGetValue(sid ?? "", out var en) || parts.All(k => en.Difficulty?[k] != null)) keepable++;
                }
                if (keepable < 6) { Plugin.L.LogWarning($"Co-op Tour: only {keepable} songs have every part the band plays; not filtering."); return; }

                int kept = 0;
                var dropped = new List<string>();
                for (int i = 0; i < size; i++)
                {
                    byte* e = data + i * elem;
                    var songPtr = *(IntPtr*)e;
                    bool keep = true;
                    if (songPtr != IntPtr.Zero)
                    {
                        var id = new RebirthCommon.Song.SongEntry(songPtr).Id;
                        if (CustomSongs.ById.TryGetValue(id ?? "", out var entry))
                        {
                            var missing = parts.Where(k => entry.Difficulty?[k] == null).ToList();
                            if (missing.Count > 0) { keep = false; dropped.Add($"{entry.Song.Ini.Name} (no {string.Join("/", missing)})"); }
                        }
                    }
                    if (!keep) continue;
                    if (kept != i)
                    {
                        byte* d = data + kept * elem;
                        il2cpp_gc_wbarrier_set_field(items, (IntPtr*)d, songPtr);
                        *(float*)(d + 8) = *(float*)(e + 8);
                    }
                    kept++;
                }
                if (kept == size) return;
                for (int i = kept; i < size; i++) il2cpp_gc_wbarrier_set_field(items, (IntPtr*)(data + i * elem), IntPtr.Zero);
                *(int*)(lp + Raw.FieldOffset(list, "_size")) = kept;
                *(int*)(lp + Raw.FieldOffset(list, "_version")) += 1;
                Plugin.L.LogInfo($"Co-op Tour: band plays {string.Join(", ", parts)}; skipped {size - kept} custom song(s) missing a part: " +
                                 string.Join("; ", dropped.Take(15)) + (dropped.Count > 15 ? " ..." : ""));
            }
            catch (Exception e) { Plugin.L.LogWarning("TourSongFilter: " + e); }
        }
    }
}
