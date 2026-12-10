using System;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using RebirthCommon.Engine.Stats;

namespace StageTourEnhanced
{
    internal static class LocalCoopTour
    {
        public static void Init(Harmony harmony)
        {
            // The Tour result is trimmed to one player (Tour only accepts one), but the game's achievement
            // step then looks up every player in the band and runs off the end of the list, which aborted
            // the end of the song (stuck on the highway). Skip achievements for that song instead.
            var ach = AccessTools.Method(typeof(RebirthClient.Common.Achievements.AchievementManager), "ApplyResultStats");
            if (ach != null) harmony.Patch(ach, finalizer: new HarmonyMethod(typeof(LocalCoopTour), nameof(AchievementFinalizer)));

            var gm = typeof(RebirthClient.Gameplay.GameplayManager);
            var check = AccessTools.Method(gm, "CheckBandFailed");
            if (check != null) harmony.Patch(check, prefix: new HarmonyMethod(typeof(LocalCoopTour), nameof(CheckBandFailedPrefix)));
            var create = AccessTools.Method(typeof(RebirthCommon.Engine.Band), "CreateResultStats");
            if (create != null) harmony.Patch(create, postfix: new HarmonyMethod(typeof(LocalCoopTour), nameof(ResultPostfix)));
            else Plugin.L.LogWarning("LocalCoopTour: result hook missing");
        }

        private static int _frame;
        private static readonly System.Collections.Generic.HashSet<IntPtr> _fixedHuds = new();

        // The vocal lane decides "singers only (bottom of screen)" vs "with instrumentalists (top)"
        // from the player count while the song is loading, which we report as 1 so Tour lets the band in.
        // Re-run the game's own placement once loading is done so it sees the real band.
        public static void Tick()
        {
            if (++_frame % 30 != 0 || !TourSync.Enabled.Value) return;
            try
            {
                var gm = UnityEngine.Object.FindObjectOfType<RebirthClient.Gameplay.GameplayManager>();
                if (gm == null) { _fixedHuds.Clear(); return; }
                if (!InTour(gm) || gm._controllers == null || gm._controllers.Count < 2) return;
                foreach (var hud in UnityEngine.Object.FindObjectsOfType<RebirthClient.Gameplay.HUD.VocalsHud>())
                {
                    if (hud == null || _fixedHuds.Contains(hud.Pointer)) continue;
                    hud.UpdateVocalHighwayPosition();
                    _fixedHuds.Add(hud.Pointer);
                    Plugin.L.LogInfo("Co-op Tour: moved the vocal lane for a band layout.");
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("LocalCoopTour vocal layout: " + e.Message); _frame = 1; }
        }

        private static Exception AchievementFinalizer(Exception __exception)
        {
            if (__exception == null) return null;
            if (!TourSync.Enabled.Value) return __exception;
            Plugin.L.LogWarning("Co-op Tour: skipped achievements for this song (" + __exception.GetType().Name + ").");
            return null;
        }

        private static bool InTour(RebirthClient.Gameplay.GameplayManager gm = null)
        {
            gm ??= UnityEngine.Object.FindObjectOfType<RebirthClient.Gameplay.GameplayManager>();
            return gm != null && gm.GameplayType == RebirthCommon.Info.GameplayType.Campaign;
        }

        private static bool CheckBandFailedPrefix(RebirthClient.Gameplay.GameplayManager __instance)
        {
            try
            {
                if (!TourSync.Enabled.Value || !InTour(__instance)) return true;
                var controllers = __instance._controllers;
                if (controllers == null || controllers.Count < 2) return true;
                if (__instance._playerFailCount >= controllers.Count) return true;
                Plugin.L.LogInfo($"Co-op Tour: {__instance._playerFailCount}/{controllers.Count} players failed, the band plays on.");
                return false;
            }
            catch (Exception e)
            {
                Plugin.L.LogWarning("LocalCoopTour fail check: " + e.Message);
                return true;
            }
        }

        private static void ResultPostfix(ResultStats __result)
        {
            try
            {
                if (!TourSync.Enabled.Value || !InTour()) return;
                var stats = __result;
                var players = stats?._Players_k__BackingField;
                if (players == null || players.Length <= 1) return;
                PlayerResultStats best = null;
                foreach (var p in players)
                {
                    if (p == null) continue;
                    if (best == null || p._Stars_k__BackingField > best._Stars_k__BackingField ||
                        (p._Stars_k__BackingField == best._Stars_k__BackingField && p._Score_k__BackingField > best._Score_k__BackingField))
                        best = p;
                }
                if (best == null) return;
                var one = new Il2CppReferenceArray<PlayerResultStats>(1);
                one[0] = best;
                stats._Players_k__BackingField = one;
                Plugin.L.LogInfo($"Co-op Tour: {players.Length} players finished, using the best result ({best._Name_k__BackingField}, {best._Stars_k__BackingField:0.0} stars) for the Tour.");
            }
            catch (Exception e) { Plugin.L.LogWarning("LocalCoopTour result: " + e.Message); }
        }
    }
}
