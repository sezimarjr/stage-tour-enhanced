using System;
using System.Reflection;
using HarmonyLib;

namespace StageTourEnhanced
{
    internal static class SentryBlock
    {
        public static void Apply(Harmony harmony)
        {
            var skip = new HarmonyMethod(typeof(SentryBlock).GetMethod(nameof(SkipOriginal), BindingFlags.Static | BindingFlags.NonPublic));

            Patch(harmony, AccessTools.Method(typeof(Sentry.Unity.SentryInitialization), "Init"), skip);
            foreach (var m in typeof(Sentry.SentrySdk).GetMethods(BindingFlags.Public | BindingFlags.Static))
                if (m.Name == "Init") Patch(harmony, m, skip);
        }

        private static bool SkipOriginal() => false;

        private static void Patch(Harmony harmony, MethodInfo target, HarmonyMethod prefix)
        {
            if (target == null) return;
            try
            {
                harmony.Patch(target, prefix: prefix);
                Plugin.L.LogInfo($"Sentry blocked: {target.DeclaringType?.Name}.{target.Name}({target.GetParameters().Length} args)");
            }
            catch (Exception e)
            {
                Plugin.L.LogWarning($"Could not block {target.DeclaringType?.Name}.{target.Name}: {e.Message}");
            }
        }

        [System.Runtime.InteropServices.DllImport("sentry", CallingConvention = System.Runtime.InteropServices.CallingConvention.Cdecl)]
        private static extern int sentry_close();

        public static void CloseIfRunning()
        {
            try { Sentry.SentrySdk.Close(); Plugin.L.LogInfo("Sentry (managed) closed."); }
            catch (Exception e) { Plugin.L.LogWarning($"Sentry managed close failed: {e.Message}"); }
            try { int r = sentry_close(); Plugin.L.LogInfo($"Sentry (native crash handler) closed ({r})."); }
            catch (Exception e) { Plugin.L.LogWarning($"Sentry native close failed: {e.Message}"); }
        }
    }
}
