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
            // The band's results keep every player (the results screen, achievements and the rest of the
            // game expect that); only the Tour's own bookkeeping sees just the best player.
            var finish = AccessTools.Method(typeof(RebirthClient.Common.Campaign.Tour), "FinishSong");
            if (finish != null) harmony.Patch(finish, prefix: new HarmonyMethod(typeof(LocalCoopTour), nameof(FinishPrefix)),
                finalizer: new HarmonyMethod(typeof(LocalCoopTour), nameof(FinishFinalizer)));
            var ach = AccessTools.Method(typeof(RebirthClient.Common.Achievements.AchievementManager), "ApplyResultStats");
            if (ach != null) harmony.Patch(ach, prefix: new HarmonyMethod(typeof(LocalCoopTour), nameof(AchievementPrefix)),
                finalizer: new HarmonyMethod(typeof(LocalCoopTour), nameof(AchievementFinalizer)));

            var gm = typeof(RebirthClient.Gameplay.GameplayManager);
            var check = AccessTools.Method(gm, "CheckBandFailed");
            if (check != null) harmony.Patch(check, prefix: new HarmonyMethod(typeof(LocalCoopTour), nameof(CheckBandFailedPrefix)));
            var create = AccessTools.Method(typeof(RebirthCommon.Engine.Band), "CreateResultStats");
            if (create != null) harmony.Patch(create, postfix: new HarmonyMethod(typeof(LocalCoopTour), nameof(ResultPostfix)));
            else Plugin.L.LogWarning("LocalCoopTour: result hook missing");
        }

        private static int _frame;
        private static readonly System.Collections.Generic.HashSet<IntPtr> _fixedHuds = new();
        private static IntPtr _doneFor;
        private static int _passesAfter;

        // The vocal lane decides "singers only (bottom of screen)" vs "with instrumentalists (top)"
        // from the player count while the song is loading, which we report as 1 so Tour lets the band in.
        // Re-run the game's own placement once loading is done so it sees the real band.
        public static void Tick()
        {
            if (++_frame % 30 != 0 || !TourSync.Enabled.Value) return;
            try
            {
                var gm = GameScene.Gameplay;
                if (gm == null) { _fixedHuds.Clear(); _doneFor = IntPtr.Zero; _passesAfter = 0; return; }
                if (gm.Pointer == _doneFor) return; // already placed for this song
                if (!InTour(gm) || gm._controllers == null || gm._controllers.Count < 2) return;
                foreach (var hud in UnityEngine.Object.FindObjectsOfType<RebirthClient.Gameplay.HUD.VocalsHud>())
                {
                    if (hud == null || _fixedHuds.Contains(hud.Pointer)) continue;
                    hud.UpdateVocalHighwayPosition();
                    _fixedHuds.Add(hud.Pointer);
                    Plugin.L.LogInfo("Co-op Tour: moved the vocal lane for a band layout.");
                }
                // Huds appear a moment after loading; stop looking a few seconds after the first one is placed.
                if (_fixedHuds.Count > 0 && ++_passesAfter > 10) _doneFor = gm.Pointer;
            }
            catch (Exception e) { Plugin.L.LogWarning("LocalCoopTour vocal layout: " + e.Message); _frame = 1; }
        }

        private static ResultStats _trimmed;
        private static Il2CppReferenceArray<PlayerResultStats> _fullPlayers;

        private static void FinishPrefix(RebirthClient.Common.Campaign.TourSongResult songResults)
        {
            _trimmed = null;
            try
            {
                if (!TourSync.Enabled.Value) return;
                var stats = songResults?._Stats_k__BackingField;
                var players = stats?._Players_k__BackingField;
                if (players == null || players.Length <= 1) return;
                PlayerResultStats best = null;
                foreach (var p in players)
                    if (p != null && (best == null || p._Stars_k__BackingField > best._Stars_k__BackingField ||
                        (p._Stars_k__BackingField == best._Stars_k__BackingField && p._Score_k__BackingField > best._Score_k__BackingField)))
                        best = p;
                if (best == null) return;
                var one = new Il2CppReferenceArray<PlayerResultStats>(1);
                one[0] = best;
                CoopNet.Log($"song end: Tour takes {best._Name_k__BackingField}'s result ({best._Stars_k__BackingField:0.0} stars, failed={stats._Failed_k__BackingField})");
                _fullPlayers = players;
                _trimmed = stats;
                stats._Players_k__BackingField = one;
            }
            catch (Exception e) { Plugin.L.LogWarning("LocalCoopTour finish: " + e.Message); }
        }

        private static Exception FinishFinalizer(Exception __exception)
        {
            CoopNet.Log("song end: Tour bookkeeping done" + (__exception == null ? "" : " with an error: " + __exception.Message));
            try
            {
                if (_trimmed != null && _fullPlayers != null) _trimmed._Players_k__BackingField = _fullPlayers;
            }
            catch { }
            _trimmed = null;
            _fullPlayers = null;
            return __exception;
        }

        // Achievements look up every player in the band; skip them while the Tour has its one-player view.
        private static bool AchievementPrefix() => _trimmed == null;

        private static Exception AchievementFinalizer(Exception __exception)
        {
            if (__exception == null) return null;
            if (!TourSync.Enabled.Value) return __exception;
            Plugin.L.LogWarning("Co-op Tour: skipped achievements for this song (" + __exception.GetType().Name + ").");
            return null;
        }

        private static bool InTour(RebirthClient.Gameplay.GameplayManager gm = null)
        {
            gm ??= GameScene.Gameplay;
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
                var players = __result?._Players_k__BackingField;
                if (players == null || players.Length <= 1) return;
                Plugin.L.LogInfo($"Co-op Tour: {players.Length} players finished; the Tour uses the best result.");
                CoopNet.Log($"song end: {players.Length} results made (band failed={__result._Failed_k__BackingField})");
            }
            catch (Exception e) { Plugin.L.LogWarning("LocalCoopTour result: " + e.Message); }
        }
    }
}
