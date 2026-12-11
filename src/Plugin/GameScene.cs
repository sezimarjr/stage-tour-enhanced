using HarmonyLib;

namespace StageTourEnhanced
{
    /// Cheap "is a song running?" check: remembers the GameplayManager when it wakes up, instead of
    /// several features searching the whole scene for it every second.
    internal static class GameScene
    {
        private static RebirthClient.Gameplay.GameplayManager _gm;

        public static void Init(Harmony harmony)
        {
            var awake = AccessTools.Method(typeof(RebirthClient.Gameplay.GameplayManager), "Awake");
            if (awake != null) harmony.Patch(awake, prefix: new HarmonyMethod(typeof(GameScene), nameof(AwakePrefix)));
        }

        private static void AwakePrefix(RebirthClient.Gameplay.GameplayManager __instance) { _gm = __instance; }

        /// The running song's GameplayManager, or null in the menus (Unity's null check covers destroyed ones).
        public static RebirthClient.Gameplay.GameplayManager Gameplay
        {
            get
            {
                try { if (_gm != null && _gm) return _gm; } catch { }
                _gm = null;
                return null;
            }
        }

        public static bool InSong => Gameplay != null;
    }
}
