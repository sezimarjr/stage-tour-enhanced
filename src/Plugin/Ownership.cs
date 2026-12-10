using System;

namespace StageTourEnhanced
{
    internal static class Ownership
    {
        public const uint AppId = 4452700;
        public enum State { Unknown, Owned, NotOwned }

        public static State Current { get; private set; } = State.Unknown;

        public static void Poll()
        {
            if (Current != State.Unknown) return;
            try
            {
                if (!Steamworks.SteamClient.IsValid) return;
                bool owned = Steamworks.SteamClient.AppId.Value == AppId && Steamworks.SteamApps.IsSubscribed;
                Current = owned ? State.Owned : State.NotOwned;
                if (owned) Plugin.L.LogInfo("Steam ownership verified.");
                else Plugin.L.LogError("Stage Tour Enhanced needs a copy of Stage Tour owned on Steam. Custom songs are disabled.");
            }
            catch (Exception e) { Plugin.L.LogWarning($"Steam ownership check failed: {e.Message}"); }
        }

        public static bool Allowed
        {
            get { Poll(); return Current != State.NotOwned; }
        }
    }
}
