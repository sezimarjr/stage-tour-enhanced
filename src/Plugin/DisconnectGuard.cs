using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace StageTourEnhanced
{
    internal static class DisconnectGuard
    {
        public static ConfigEntry<bool> Enabled;
        public static bool Waiting { get; private set; }
        private static float _since;
        private static float _nextScan;
        private static readonly List<ButtonControl> _buttons = new();

        public static void Init(ConfigFile config, Harmony harmony)
        {
            Enabled = config.Bind("Gameplay", "PauseOnControllerDisconnect", true,
                "When playing on your own, a controller disconnect pauses the song instead of dropping you out (and failing a Tour run).");
            var m = AccessTools.Method(typeof(RebirthClient.Gameplay.GameplayManager), "HandlePotentialDisconnect");
            if (m != null) harmony.Patch(m, prefix: new HarmonyMethod(typeof(DisconnectGuard), nameof(Prefix)));
            else Plugin.L.LogWarning("DisconnectGuard: hook not found");
        }

        private static bool Prefix(RebirthClient.Common.Players.Player player)
        {
            try
            {
                if (!Enabled.Value || player == null || CoopNet.Room != null) return true;
                if (player.TryCast<RebirthClient.Common.Players.LocalPlayer>() == null) return true;
                foreach (var pc in UnityEngine.Object.FindObjectsOfType<RebirthClient.Gameplay.Controllers.PlayerController>())
                {
                    if (pc == null || pc.Player == null || pc.Player.Pointer != player.Pointer) continue;
                    pc.OnPause();
                    Plugin.L.LogInfo("Controller disconnected: song paused instead of dropping the player out.");
                    break;
                }
                return false;
            }
            catch (Exception e)
            {
                Plugin.L.LogWarning("DisconnectGuard: " + e.Message);
                return true;
            }
        }

        public static void Tick()
        {
            if (!Waiting) return;
            if (Time.unscaledTime - _since < 1.5f) return;
            try
            {
                if (Time.unscaledTime >= _nextScan)
                {
                    _nextScan = Time.unscaledTime + 1f;
                    _buttons.Clear();
                    for (int id = 0; id < 1024; id++)
                    {
                        InputDevice d = null;
                        try { d = InputSystem.GetDeviceById(id); } catch { }
                        if (d == null || (d.layout ?? "").Contains("Mouse")) continue;
                        try
                        {
                            var all = d.allControls;
                            var arr = all.m_Array;
                            for (int i = 0; i < all.m_Length; i++)
                            {
                                var b = arr[all.m_StartIndex + i]?.TryCast<ButtonControl>();
                                if (b != null && !b.synthetic) _buttons.Add(b);
                            }
                        }
                        catch { }
                    }
                }
                foreach (var b in _buttons)
                {
                    if (b.wasPressedThisFrame)
                    {
                        Waiting = false;
                        Plugin.L.LogInfo("Controller input received: resuming.");
                        return;
                    }
                }
            }
            catch { }
        }
    }
}
