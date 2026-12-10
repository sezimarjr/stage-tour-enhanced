using System;
using HarmonyLib;
using RebirthClient.Common;

namespace StageTourEnhanced
{
    internal static class ApiGuard
    {
        public static volatile bool CustomSongActive;

        public static void Apply(Harmony harmony)
        {
            var populate = AccessTools.Method(typeof(RebirthClient.Menu.MusicLibrary.Leaderboard), "PopulateLeaderboard");
            if (populate != null)
                harmony.Patch(populate, prefix: new HarmonyMethod(typeof(ApiGuard), nameof(PopulateLeaderboardPrefix)));
            else Plugin.L.LogError("API guard: Leaderboard.PopulateLeaderboard not found");
            Plugin.L.LogInfo("API guard on (custom songs never reach RedOctane's servers).");
        }

        private static bool PopulateLeaderboardPrefix(RebirthClient.Menu.MusicLibrary.Leaderboard __instance)
        {
            try
            {
                var id = __instance._songEntry?.Id;
                if (!CustomSongs.IsCustom(id)) return true;
                if (__instance._spinner != null) __instance._spinner.SetActive(false);
                if (__instance._noEntriesText != null) __instance._noEntriesText.SetActive(false);
                if (__instance._failedText != null) __instance._failedText.SetActive(false);
                if (__instance._playerNoEntryText != null) __instance._playerNoEntryText.SetActive(false);
                if (__instance._noLeaderboardText != null) __instance._noLeaderboardText.SetActive(true);
                Trace.Write($"api: leaderboard skipped for {id}");
                return false;
            }
            catch (Exception e) { Trace.Write("api: leaderboard guard error " + e.Message); return true; }
        }

        private static IntPtr _handledManager;

        public static void Tick()
        {
            if (!CustomSongActive) return;
            try
            {
                var managers = UnityEngine.Object.FindObjectsByType<RebirthClient.Gameplay.GameplayManager>(UnityEngine.FindObjectsSortMode.None);
                if (managers == null || managers.Length == 0)
                {
                    if (_handledManager != IntPtr.Zero) { CustomSongActive = false; _handledManager = IntPtr.Zero; }
                    return;
                }
                var m = managers[0];
                if (m.Pointer == _handledManager) return;
                if (!CustomSongs.IsCustom(m.SongEntry?.Id)) return;
                _handledManager = m.Pointer;

                var analytics = m._gameplayAnalytics;
                if (analytics != null) analytics._submitted = true;
                m.CancelPerformanceServer("Stage Tour Enhanced: custom song (scores stay local)");
                Trace.Write($"api: custom song in play - score stream cancelled, stats submission skipped");
                Plugin.L.LogInfo("Custom song: score stream cancelled and stats submission skipped (game stays online).");
            }
            catch (Exception e) { Trace.Write("api: tick error " + e.Message); }
        }
    }
}
