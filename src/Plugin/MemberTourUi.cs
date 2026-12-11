using System;
using System.Text.Json.Nodes;
using HarmonyLib;
using RebirthClient.Common;
using UnityEngine;

namespace StageTourEnhanced
{
    /// Online co-op Tour for party members: follow the leader into the Tour screens and keep showing the
    /// same run. Choices are band votes (see TourVote); this class only moves the member's screens along.
    internal static class MemberTourUi
    {
        private static bool _allow;
        private static string _leaderWhere = "";
        private static string _leaderPage = "game";
        private static string _shownPage = "game";
        private static string _leaderType = "Shred";
        private static bool _pageDirty;
        private static bool _inMainMenu;
        private static float _next, _nextEnter;

        public static void Init(Harmony harmony)
        {
            CoopNet.Received += OnMessage;
        }

        public static bool Allowing => _allow;

        public static bool Following
        {
            get
            {
                try
                {
                    var s = GlobalVariables.Social;
                    return TourSync.Enabled.Value && s != null && s.IsInRoom && !s.IsHost && CoopNet.Peers.Count > 0;
                }
                catch { return false; }
            }
        }

        /// The leader is in the Tour screens and we're still in the main menu: entering Tour loads the save slot,
        /// so don't load it separately just to import (that made following in slow).
        public static bool HoldImport => _inMainMenu && _leaderWhere == "tour" && Following;

        /// The band agreed on a new Tour; once the leader's new run arrives, leave the setup screen.
        public static void SetupDecided() { _pageDirty = true; }

        private static void OnMessage(string kind, JsonObject payload)
        {
            if (kind != "tour.state" && kind != "tour.page") return;
            var where = payload?["where"]?.ToString();
            if (!string.IsNullOrEmpty(where)) _leaderWhere = where;
            var type = payload?["type"]?.ToString();
            if (!string.IsNullOrEmpty(type)) _leaderType = type;
            var page = payload?["page"]?.ToString();
            if (!string.IsNullOrEmpty(page)) _leaderPage = page;
            if (kind == "tour.state") _pageDirty = true;
            _next = 0; // react now, not on the next half-second
        }

        private static bool TourActive()
        {
            try { return GlobalVariables.Campaign?._tourContainer?._Tour_k__BackingField != null; } catch { return false; }
        }

        private static T Find<T>() where T : Component
        {
            var active = UnityEngine.Object.FindObjectOfType<T>();
            if (active != null) return active;
            foreach (var o in Resources.FindObjectsOfTypeAll<T>())
                if (o != null && o.gameObject.scene.IsValid()) return o;
            return null;
        }

        public static void Tick()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.25f;
            try
            {
                if (!Following) { _inMainMenu = false; _shownPage = "game"; return; }
                if (GameScene.InSong) { _inMainMenu = false; return; }
                var cmm = UnityEngine.Object.FindObjectOfType<RebirthClient.Campaign.CampaignMenuManager>();
                _inMainMenu = cmm == null;

                if (cmm == null)
                {
                    _shownPage = "game";
                    // Leader is in the Tour menus and we're in the main menu: follow them in.
                    if (_leaderWhere != "tour" || Time.unscaledTime < _nextEnter || TourSync.Importing) return;
                    var mm = UnityEngine.Object.FindObjectOfType<RebirthClient.Menu.MainMenu.MainMenu>();
                    if (mm == null || !mm.isActiveAndEnabled) return;
                    if (!Enum.TryParse<RebirthClient.Common.Campaign.CampaignType>(_leaderType, out var type)) type = RebirthClient.Common.Campaign.CampaignType.Shred;
                    _nextEnter = Time.unscaledTime + 5f;
                    _pageDirty = true;
                    CoopNet.Log("member tour ui: following the leader into Tour");
                    // Entering Tour loads the save slot itself and refuses if one is already loaded, so hand it back first.
                    var c = GlobalVariables.Campaign;
                    try
                    {
                        if (c?._tourContainer?._Tour_k__BackingField != null) c.UnloadActiveTour();
                        if (c != null && c.LoadedSaveSlot >= 0) c.UnloadCurrentSaveSlot();
                    }
                    catch (Exception e) { CoopNet.Log("member tour ui: couldn't unload the save slot: " + e.Message); }
                    _allow = true;
                    try { mm.EnterCampaign(type); } finally { _allow = false; }
                    return;
                }

                // Leader is setting up a new Tour: open the same setup screen so we can pick and vote.
                if (_leaderPage == "setup")
                {
                    if (_shownPage == "setup") return;
                    _shownPage = "setup";
                    OpenSetup(cmm);
                    return;
                }
                if (_shownPage == "setup")
                {
                    // Leader backed out of setup, or the band's new Tour is on its way.
                    _shownPage = "game";
                    var nt = Find<RebirthClient.Campaign.NewTourMenu.NewTourMenu>();
                    _allow = true;
                    try { nt?.CancelConfigFlow(); } catch { } finally { _allow = false; }
                    _pageDirty = true;
                }

                // In the Tour screens: make sure the leader's Tour is loaded, then show the screen it's on.
                if (TourSync.LastJson == null || TourSync.Importing) return;
                if (!TourActive()) { TourSync.ReimportLast(); _pageDirty = true; return; }
                if (!_pageDirty) return;
                _pageDirty = false;
                _allow = true;
                try { cmm.SetToGameStatePage(true); } finally { _allow = false; }
                CoopNet.Log("member tour ui: showing the leader's Tour screen");
            }
            catch (Exception e) { CoopNet.Log("member tour ui: " + e.Message); _allow = false; }
        }

        private static void OpenSetup(RebirthClient.Campaign.CampaignMenuManager cmm)
        {
            var ov = Find<RebirthClient.Campaign.OverviewMenu.OverviewMenu>();
            var nt = Find<RebirthClient.Campaign.NewTourMenu.NewTourMenu>();
            if (nt == null) { CoopNet.Log("member tour ui: no new-Tour screen to open"); return; }
            _allow = true;
            try
            {
                var page = ov != null ? ov.GetComponentInParent<RebirthClient.Common.Menu.Pages.Page>(true) : null;
                if (page != null && !page.IsCurrentPage && page.PageConfig != null) cmm.OpenPage(page.PageConfig, true);
                try { ov?.ShowNewTourTab(); } catch { }
                nt.BeginConfigFlow();
                CoopNet.Log("member tour ui: opened the new-Tour setup to vote");
                VoteHud.Toast("New Tour: pick your setup, then confirm to vote");
            }
            catch (Exception e) { CoopNet.Log("member tour ui: couldn't open setup: " + e.Message); }
            finally { _allow = false; }
        }
    }
}
