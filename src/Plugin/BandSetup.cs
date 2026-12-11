using System;
using HarmonyLib;
using RebirthClient.Common.Campaign;
using RebirthClient.Menu.DifficultySelect;
using MainMenuT = RebirthClient.Menu.MainMenu.MainMenu;

namespace StageTourEnhanced
{
    /// Co-op Tour band setup: when two or more local players start a Tour, show the game's own
    /// instrument / difficulty / ready screen first (the one Quickplay uses), so each player picks
    /// with their own controller. Once everyone is ready, carry on into the Tour.
    internal static class BandSetup
    {
        private static bool _active;      // the ready screen is up for a Tour, not a Quickplay song
        private static bool _passthrough; // we're calling EnterCampaign ourselves after setup
        private static CampaignType _type;
        private static MainMenuT _menu;

        public static void Init(Harmony harmony)
        {
            var enter = AccessTools.Method(typeof(MainMenuT), "EnterCampaign");
            if (enter != null) harmony.Patch(enter, prefix: new HarmonyMethod(typeof(BandSetup), nameof(EnterPrefix)));
            else Plugin.L.LogWarning("BandSetup: EnterCampaign missing");

            var start = AccessTools.Method(typeof(DifficultySelect), "StartGame");
            if (start != null) harmony.Patch(start, prefix: new HarmonyMethod(typeof(BandSetup), nameof(StartPrefix)));
            else Plugin.L.LogWarning("BandSetup: StartGame missing");

            var changed = AccessTools.Method(typeof(RebirthClient.Menu.MenuStateManager), "OnPageChanged");
            if (changed != null) harmony.Patch(changed, postfix: new HarmonyMethod(typeof(BandSetup), nameof(PageChangedPostfix)));
        }

        public static int LocalPlayerCount() => LocalPlayers();
        private static int LocalPlayers()
        {
            int n = 0;
            var arr = RebirthClient.Common.GlobalVariables.Players?._players;
            if (arr == null) return 0;
            foreach (var p in arr)
                if (p != null && p.TryCast<RebirthClient.Common.Players.LocalPlayer>() != null) n++;
            return n;
        }

        private static bool EnterPrefix(MainMenuT __instance, CampaignType type)
        {
            try
            {
                if (_passthrough || !TourSync.Enabled.Value) return true;
                var social = RebirthClient.Common.GlobalVariables.Social;
                bool online = social?.IsInRoom == true;
                if (online && social.IsHost != true) return true;
                int others = 0;
                if (online) { try { others = Math.Max(0, (social._usersInRoom?.Count ?? 1) - 1); } catch { } }
                if (!online && LocalPlayers() < 2) return true;
                if (online && others == 0 && LocalPlayers() < 2) return true;

                var state = __instance._menuStateManager;
                var pages = __instance._pageManager;
                var config = state?._difficultySelect;
                if (pages == null || config == null) return true;

                if (online)
                {
                    // Put the whole party on the game's own ready screen (instrument, difficulty, ready),
                    // the same one online Quickplay uses. Members get it through the room state.
                    var gp = TourParameters(state);
                    if (gp != null)
                    {
                        try { state.GameplayParameters = gp; } catch { }
                        social.SetRoomStateToDifficultySelect(gp);
                        CoopNet.Log("online tour: band setup, party sent to the ready screen");
                    }
                }

                _type = type;
                _menu = __instance;
                _active = true;
                pages.PushPage(config);
                Plugin.L.LogInfo($"Co-op Tour: band setup for {LocalPlayers()} players ({type}).");
                return false;
            }
            catch (Exception e) { Plugin.L.LogWarning("BandSetup enter: " + e); _active = false; return true; }
        }

        // Gameplay parameters for the ready screen: Tour mode, plus an official song so the room has one set
        // (the room needs a song; the real Tour song is chosen later).
        private static RebirthClient.Common.Loading.GameplayParameters TourParameters(RebirthClient.Menu.MenuStateManager state)
        {
            try
            {
                var list = RebirthClient.Common.GlobalVariables.Songs?._Cache_k__BackingField?._songList;
                RebirthCommon.Song.SongEntry pick = null;
                if (list != null)
                    foreach (var e in list)
                        if (e != null && !CustomSongs.IsCustom(e.Id)) { pick = e; break; }
                if (pick == null) return null;
                var gp = state.GameplayParameters;
                if (gp == null) return null;
                gp.Type = RebirthCommon.Info.GameplayType.Campaign;
                gp.Mode = RebirthCommon.Info.GameplayMode.Standard;
                gp.SpeedPercentage = 100;
                gp.SongSelection = new RebirthClient.Common.Song.SongSelection(pick);
                return gp;
            }
            catch (Exception e) { CoopNet.Log("online tour: couldn't build ready-screen parameters: " + e.Message); return null; }
        }

        private static bool StartPrefix(DifficultySelect __instance)
        {
            if (!_active) return true;
            _active = false;
            try
            {
                var menu = _menu;
                _menu = null;
                if (menu == null) return true;
                menu._pageManager?.PopPage();
                var social = RebirthClient.Common.GlobalVariables.Social;
                if (social?.IsInRoom == true && social.IsHost)
                {
                    // Everyone's picked; park the party in the menu while the leader picks a song
                    // (otherwise members keep getting the ready screen again).
                    social.SetRoomStateToMenu();
                    CoopNet.Log("online tour: band ready, party waiting in the menu for the first song");
                }
                _passthrough = true;
                try { menu.EnterCampaign(_type); }
                finally { _passthrough = false; }
                Plugin.L.LogInfo("Co-op Tour: band ready, entering Tour.");
            }
            catch (Exception e) { Plugin.L.LogWarning("BandSetup start: " + e); }
            return false;
        }

        private static void PageChangedPostfix(RebirthClient.Menu.MenuStateManager __instance, RebirthClient.Common.Menu.Pages.PageConfig newPage)
        {
            // Backing out of the ready screen (or going anywhere else) ends band setup,
            // so a later Quickplay song isn't mistaken for a Tour.
            try
            {
                if (_active && newPage != null && __instance._difficultySelect != null && newPage.Pointer != __instance._difficultySelect.Pointer)
                {
                    _active = false;
                    Plugin.L.LogInfo("Co-op Tour: band setup closed.");
                }
            }
            catch { }
        }
    }
}
