using System;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace StageTourEnhanced
{
    internal static class TourHud
    {
        public static ConfigEntry<int> IconSize;
        public static ConfigEntry<int> IconOpacity;

        public static void Init(ConfigFile config, Harmony harmony)
        {
            IconSize = config.Bind("Tour", "IconSize", 100, new ConfigDescription("Size of the Tour perk/item icons on the gameplay screen (%).", new AcceptableValueRange<int>(25, 100)));
            IconOpacity = config.Bind("Tour", "IconOpacity", 100, new ConfigDescription("Opacity of the Tour perk/item icons (%).", new AcceptableValueRange<int>(0, 100)));
            var m = AccessTools.Method(typeof(RebirthClient.Gameplay.HUD.Campaign.ItemActorContainer), "GameplayStart");
            if (m != null) harmony.Patch(m, postfix: new HarmonyMethod(typeof(TourHud), nameof(Postfix)));
        }

        private static void Postfix(RebirthClient.Gameplay.HUD.Campaign.ItemActorContainer __instance)
        {
            try
            {
                var t = __instance._actorContainer ?? __instance.transform;
                float s = Mathf.Clamp(IconSize.Value, 25, 100) / 100f;
                t.localScale = new Vector3(s, s, 1f);
                var go = t.gameObject;
                var cg = go.GetComponent<CanvasGroup>() ?? go.AddComponent<CanvasGroup>();
                cg.alpha = Mathf.Clamp(IconOpacity.Value, 0, 100) / 100f;
            }
            catch (Exception e) { Plugin.L.LogWarning("TourHud: " + e.Message); }
        }
    }
}
