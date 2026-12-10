using System;
using System.IO;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;

namespace StageTourEnhanced
{
    [BepInPlugin(GUID, NAME, VERSION)]
    public class Plugin : BasePlugin
    {
        public const string GUID = "com.reuben.stagetourenhanced";
        public const string NAME = "Stage Tour Enhanced";
        public const string VERSION = "0.5.1";

        internal static ManualLogSource L;
        internal static string DataDir;

        public override void Load()
        {
            L = Log;
            DataDir = Path.Combine(Paths.BepInExRootPath, "StageTourEnhanced");
            Directory.CreateDirectory(DataDir);

            Trace.Init();
            System.Runtime.InteropServices.NativeLibrary.SetDllImportResolver(typeof(Plugin).Assembly, Audio.OggOpus.Resolver);
            var harmony = new Harmony(GUID);
            SentryBlock.Apply(harmony);
            SentryBlock.CloseIfRunning();
            ApiGuard.Apply(harmony);
            CustomSongs.Init(Config, harmony);
            AutoPlay.Init(Config, harmony);

            ClassInjector.RegisterTypeInIl2Cpp<Watcher>();
            AddComponent<Watcher>();

            L.LogInfo($"{NAME} {VERSION} loaded. Output folder: {DataDir}");
        }
    }
}
