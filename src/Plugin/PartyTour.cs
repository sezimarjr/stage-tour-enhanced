using System;
using HarmonyLib;

namespace StageTourEnhanced
{
    internal static class PartyTour
    {
        private static bool _logged;

        public static void Init(Harmony harmony)
        {
            var t = typeof(RebirthClient.Menu.MainMenu.MainMenu);
            var single = AccessTools.Method(t, "IsInSingleMode");
            if (single != null) harmony.Patch(single, postfix: new HarmonyMethod(typeof(PartyTour), nameof(SinglePostfix)));
            var gm = typeof(RebirthClient.Gameplay.GameplayManager);
            var awake = AccessTools.Method(gm, "Awake");
            if (awake != null) harmony.Patch(awake, prefix: new HarmonyMethod(typeof(PartyTour), nameof(AwakePrefix)), finalizer: new HarmonyMethod(typeof(PartyTour), nameof(AwakeFinalizer)));
            var count = AccessTools.PropertyGetter(typeof(RebirthClient.Common.Players.PlayerContainer), "ActivePlayerCount");
            if (count != null) harmony.Patch(count, postfix: new HarmonyMethod(typeof(PartyTour), nameof(CountPostfix)));
            foreach (var n in new[] { "UpdateButtonsForRoomState", "UpdateLockedButtons" })
            {
                var m = AccessTools.Method(t, n);
                if (m != null) harmony.Patch(m, postfix: new HarmonyMethod(typeof(PartyTour), nameof(ButtonsPostfix)));
            }
        }

        [ThreadStatic] private static bool _inAwake;
        [ThreadStatic] private static RebirthClient.Gameplay.GameplayManager _awaking;
        [ThreadStatic] private static bool _guard;

        private static void AwakePrefix(RebirthClient.Gameplay.GameplayManager __instance) { _inAwake = true; _awaking = __instance; }
        private static Exception AwakeFinalizer(Exception __exception) { _inAwake = false; _awaking = null; return __exception; }

        // Only Tour refuses to start with more than one player, so only report one player while a Tour song loads.
        // Other modes must see the real band, or their layout (e.g. where the vocal lane goes) is wrong.
        private static void CountPostfix(ref int __result)
        {
            if (!_inAwake || __result <= 1 || _guard || !TourSync.Enabled.Value) return;
            _guard = true;
            try
            {
                if (_awaking != null && _awaking.GameplayType == RebirthCommon.Info.GameplayType.Campaign) __result = 1;
            }
            catch { }
            finally { _guard = false; }
        }

        private static void PanelPostfix(RebirthClient.Common.Menu.PlayerPanels.BaseDifficultySelectPanelMenu __instance)
        {
            try
            {
                var allowed = RebirthClient.Common.Menu.PlayerPanels.BaseDifficultySelectPanelMenu._allowedInstruments;
                string scene = __instance.gameObject.scene.name ?? "";
                var list = new System.Collections.Generic.List<string>();
                if (allowed != null) foreach (var i in allowed) list.Add(i.ToString());
                Plugin.L.LogInfo($"Instrument panel in '{scene}': allowed [{string.Join(", ", list)}]");
            }
            catch (Exception e) { Plugin.L.LogWarning("Instrument panel: " + e.Message); }
        }

        private static bool InRoom()
        {
            try { return RebirthClient.Common.GlobalVariables.Social?.IsInRoom == true; } catch { return CoopNet.Room != null; }
        }

        private static void SinglePostfix(ref bool __result)
        {
            try
            {
                if (__result || !TourSync.Enabled.Value) return;
                __result = true;
            }
            catch { }
        }

        private static void ButtonsPostfix(RebirthClient.Menu.MainMenu.MainMenu __instance)
        {
            try
            {
                var list = __instance._disabledInPartyButtons;
                if (list == null) return;
                if (!_logged)
                {
                    _logged = true;
                    var names = new System.Collections.Generic.List<string>();
                    foreach (var b in list) if (b != null) names.Add(b.gameObject.name);
                    CoopNet.Log("disabled-in-party buttons: " + string.Join(", ", names));
                }
                if (!TourSync.Enabled.Value || !InRoom()) return;
                foreach (var b in list)
                {
                    if (b == null) continue;
                    var n = b.gameObject.name ?? "";
                    if (n.IndexOf("Tour", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Campaign", StringComparison.OrdinalIgnoreCase) >= 0)
                        b.SetLocked(false);
                }
            }
            catch (Exception e) { CoopNet.Log("party tour buttons: " + e.Message); }
        }
    }
}
