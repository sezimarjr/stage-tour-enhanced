using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using BepInEx.Configuration;
using HarmonyLib;
using RebirthClient.Common;
using RebirthClient.Common.Players;

namespace StageTourEnhanced
{
    internal static class AutoPlay
    {
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

        private static ConfigEntry<bool> _enabled;
        private static ConfigEntry<string> _key;
        private static bool _keyWasDown;
        private static readonly List<Profile> Flipped = new();

        public static bool Enabled => _enabled.Value;
        public static bool UsedThisSong { get; set; }

        public static void Init(ConfigFile config, Harmony harmony)
        {
            _enabled = config.Bind("AutoPlay", "Enabled", false,
                "Local players are played by the game's built-in bot. Scores from autoplayed songs are never submitted.");
            _key = config.Bind("AutoPlay", "ToggleKey", "F8", "Key that toggles autoplay (F1-F12).");
            var spawn = AccessTools.Method(typeof(RebirthClient.Gameplay.GameplayManager), "SpawnPlayers");
            harmony.Patch(spawn, prefix: new HarmonyMethod(typeof(AutoPlay), nameof(SpawnPrefix)), postfix: new HarmonyMethod(typeof(AutoPlay), nameof(SpawnPostfix)));
        }

        public static void PollHotkey()
        {
            int vk = KeyCode(_key.Value);
            if (vk == 0) return;
            bool down = (GetAsyncKeyState(vk) & 0x8000) != 0;
            if (down && !_keyWasDown)
            {
                _enabled.Value = !_enabled.Value;
                Plugin.L.LogInfo($"Autoplay {(_enabled.Value ? "ON" : "OFF")} (takes effect from the next song).");
            }
            _keyWasDown = down;
        }

        private static int KeyCode(string name)
        {
            if (name != null && name.Length >= 2 && (name[0] == 'F' || name[0] == 'f') && int.TryParse(name.Substring(1), out var n) && n >= 1 && n <= 12)
                return 0x70 + n - 1;
            return 0;
        }

        private static void SpawnPrefix()
        {
            UsedThisSong = false;
            if (!_enabled.Value) return;
            try
            {
                var players = GlobalVariables.Players?._players;
                if (players == null) return;
                foreach (var p in players)
                {
                    if (p == null || p.TryCast<LocalPlayer>() == null) continue;
                    var profile = p.Profile;
                    if (profile == null || profile.IsBot) continue;
                    profile.IsBot = true;
                    Flipped.Add(profile);
                }
                UsedThisSong = Flipped.Count > 0;
                if (UsedThisSong) Plugin.L.LogInfo($"Autoplay: {Flipped.Count} player(s) on bot for this song.");
            }
            catch (Exception e) { Plugin.L.LogWarning($"Autoplay failed: {e.Message}"); }
        }

        private static void SpawnPostfix(RebirthClient.Gameplay.GameplayManager __instance)
        {
            foreach (var profile in Flipped)
                try { profile.IsBot = false; } catch { }
            Flipped.Clear();
            if (!UsedThisSong) return;
            try
            {
                var analytics = __instance._gameplayAnalytics;
                if (analytics != null) analytics._submitted = true;
                __instance.CancelPerformanceServer("Stage Tour Enhanced: autoplay (scores stay local)");
            }
            catch (Exception e) { Plugin.L.LogWarning($"Autoplay score block failed: {e.Message}"); }
        }
    }
}
