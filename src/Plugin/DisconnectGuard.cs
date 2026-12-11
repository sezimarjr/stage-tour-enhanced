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

        // The game's own pause menu handles resuming; nothing to do every frame.
        public static void Tick() { }
    }
}
