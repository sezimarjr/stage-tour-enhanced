using System;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace StageTourEnhanced
{
    internal static class Display
    {
        public static readonly string[] Modes = { "Game Default", "Borderless", "Windowed" };
        public static readonly (int w, int h)[] Sizes = { (1280, 720), (1600, 900), (1920, 1080), (2560, 1440), (3840, 2160) };
        public static readonly int[] FrameRates = { 30, 60, 120, 144, 165, 240, 360, 1000 };

        public static ConfigEntry<int> WindowMode;
        public static ConfigEntry<string> WindowSize;
        public static ConfigEntry<bool> PauseOnFocusLoss;

        private static float _next = 5f;
        private static bool _applied;

        public static void Init(ConfigFile config, Harmony harmony)
        {
            WindowMode = config.Bind("Display", "WindowMode", 0, "0 = game default, 1 = borderless fullscreen, 2 = windowed.");
            WindowSize = config.Bind("Display", "WindowSize", "1600x900", "Window size when WindowMode is 2.");
            PauseOnFocusLoss = config.Bind("Display", "PauseOnFocusLoss", true, "Pause songs while the game window isn't focused (not in online rooms).");
            var m = AccessTools.Method(typeof(RebirthClient.Gameplay.GameplayManager), "ShouldBePaused");
            if (m != null) harmony.Patch(m, postfix: new HarmonyMethod(typeof(Display), nameof(ShouldBePausedPostfix)));
        }

        private static void ShouldBePausedPostfix(ref bool __result)
        {
            try
            {
                if (__result) return;
                if (DisconnectGuard.Waiting) { __result = true; return; }
                if (!PauseOnFocusLoss.Value || Application.isFocused) return;
                if (CoopNet.Room != null) return;
                __result = true;
            }
            catch { }
        }

        public static (int w, int h) ParseSize()
        {
            var p = (WindowSize.Value ?? "").ToLowerInvariant().Split('x');
            if (p.Length == 2 && int.TryParse(p[0], out var w) && int.TryParse(p[1], out var h) && w >= 640 && h >= 360) return (w, h);
            return (1600, 900);
        }

        public static int SizeIndex()
        {
            var s = ParseSize();
            int i = Array.IndexOf(Sizes, s);
            return i < 0 ? 1 : i;
        }

        public static void Apply()
        {
            try
            {
                switch (WindowMode.Value)
                {
                    case 1:
                        Screen.SetResolution(Display0().w, Display0().h, FullScreenMode.FullScreenWindow);
                        break;
                    case 2:
                        var (w, h) = ParseSize();
                        Screen.SetResolution(w, h, FullScreenMode.Windowed);
                        break;
                }
                _applied = true;
            }
            catch (Exception e) { Plugin.L.LogWarning("Display: " + e.Message); }
        }

        private static (int w, int h) Display0()
        {
            try { var r = Screen.currentResolution; return (r.width, r.height); } catch { return (1920, 1080); }
        }

        private static bool _wasFocused = true;

        public static void FocusTick()
        {
            bool focused;
            try { focused = Application.isFocused; } catch { return; }
            if (focused == _wasFocused) return;
            _wasFocused = focused;
            if (focused || !PauseOnFocusLoss.Value || CoopNet.Room != null) return;
            try
            {
                var gm = UnityEngine.Object.FindObjectOfType<RebirthClient.Gameplay.GameplayManager>();
                if (gm == null || !gm.isActiveAndEnabled || gm.Paused) return;
                foreach (var pc in UnityEngine.Object.FindObjectsOfType<RebirthClient.Gameplay.Controllers.PlayerController>())
                {
                    if (pc == null || pc.Player == null) continue;
                    if (pc.Player.TryCast<RebirthClient.Common.Players.LocalPlayer>() == null) continue;
                    pc.OnPause();
                    Plugin.L.LogInfo("Game lost focus: paused.");
                    break;
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("Focus pause: " + e.Message); }
        }

        public static void Tick()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 3f;
            if (WindowMode.Value == 0) return;
            try
            {
                var want = WindowMode.Value == 2 ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;
                if (!_applied || Screen.fullScreenMode != want) Apply();
            }
            catch { }
        }

        public static RebirthClient.Common.Settings.IntSetting FrameRateSetting() =>
            Resources.FindObjectsOfTypeAll<RebirthClient.Common.Settings.IntSetting>().FirstOrDefault(s => s.name == "TargetFrameRate");

        public static RebirthClient.Common.Settings.BooleanSetting VSyncSetting() =>
            Resources.FindObjectsOfTypeAll<RebirthClient.Common.Settings.BooleanSetting>().FirstOrDefault(s => s.name == "VSync");
    }
}
