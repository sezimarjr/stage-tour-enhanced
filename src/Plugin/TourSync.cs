using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using BepInEx.Configuration;
using UnityEngine;

namespace StageTourEnhanced
{
    internal static class TourSync
    {
        public enum Role { Off, Leader, Follower }

        public static ConfigEntry<bool> Enabled;
        public static Role Current = Role.Off;

        private static string _pending;
        private static string _backupFor;
        private static float _next;
        private static bool _wasFollower;

        public static void Init(ConfigFile config)
        {
            Enabled = config.Bind("Tour", "CoopTour", true, "Share your Tour run with modded players in your party (the party leader's run is used).");
            CoopNet.Received += OnMessage;
        }

        private static RebirthClient.Common.Campaign.CampaignState Campaign()
        {
            return RebirthClient.Common.GlobalVariables.Campaign;
        }

        public static string TourPath()
        {
            var c = Campaign();
            if (c == null) return null;
            int slot = c.LoadedSaveSlot;
            if (slot < 0) slot = c.SelectedSaveSlot;
            var paths = RebirthClient.Common.Campaign.CampaignState._tourSavePaths;
            if (paths == null || slot < 0 || slot >= paths.Length) return null;
            var p = paths[slot];
            if (string.IsNullOrEmpty(p)) return null;
            return Path.IsPathRooted(p) ? p : Path.Combine(Application.persistentDataPath, p);
        }

        private static bool InSong()
        {
            try { return GameScene.InSong; }
            catch { return false; }
        }

        public static void Tick()
        {
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 1f;
            try
            {
                if (!Enabled.Value) return;
                UpdateRole();
                // The leader's Tour is sent live from memory by OnlineTour (with a version hash members acknowledge).
                if (Current == Role.Off && _wasFollower && _backupFor != null) RestoreBackup();
                if (Current == Role.Follower) _wasFollower = true;
            }
            catch (Exception e) { CoopNet.Log("tour sync: " + e.Message); }
        }

        private static void UpdateRole()
        {
            var room = CoopNet.Room;
            if (room == null || CoopNet.Peers.Count == 0) { Current = Role.Off; return; }
            bool host = false;
            try { host = RebirthClient.Common.GlobalVariables.Social?.IsHost == true; } catch { }
            var role = host ? Role.Leader : Role.Follower;
            if (role != Current)
            {
                Current = role;
                CoopNet.Log("tour role: " + role);
            }
        }

        private static void OnMessage(string kind, JsonObject payload)
        {
            if (!Enabled.Value) return;
            if (kind == "tour.state" && Current != Role.Leader)
            {
                var json = payload["tour"]?.ToString();
                var type = payload["type"]?.ToString() ?? "";
                var mine = Campaign()?.Type.ToString() ?? "";
                if (mine.Length > 0 && type.Length > 0 && mine != type)
                {
                    CoopNet.Log($"leader is in a {type} Tour, you're in {mine}: open the same Tour type to join");
                    return;
                }
                if (!string.IsNullOrEmpty(json)) { LastJson = json; _pending = json; _pendingHash = payload["h"]?.ToString() ?? ""; _stage = 0; }
            }
        }

        private static string _pendingHash = "";
        public static string LastJson;
        public static bool Importing => _pending != null;

        /// Load the leader's latest Tour again (e.g. entering the Tour screens unloaded it).
        public static void ReimportLast()
        {
            if (LastJson == null || _pending != null) return;
            _pending = LastJson;
            _stage = 0;
        }
        private static int _stage;          // 0 idle/pending, 1 waiting for save slot, 2 waiting for the Tour to load
        private static float _stageDeadline;
        private static IntPtr _tourBefore;
        private static float _nextInSongCheck;
        private static bool _inSongCached;

        /// Runs every frame: brings a Tour from the leader in step by step (save slot, then the Tour),
        /// then tells the leader it's ready so the song can start.
        public static void ImportTick()
        {
            if (_pending == null || Current == Role.Leader || !Enabled.Value) return;
            if (MemberTourUi.HoldImport) return; // about to follow the leader into Tour, which loads the slot itself
            try
            {
                if (Time.unscaledTime >= _nextInSongCheck) { _nextInSongCheck = Time.unscaledTime + 0.5f; _inSongCached = InSong(); }
                if (_inSongCached) return;
                var c = Campaign();
                if (c == null) return;
                switch (_stage)
                {
                    case 0:
                        if (c.LoadedSaveSlot < 0)
                        {
                            EnsureSlot();
                            _stage = 1;
                            _stageDeadline = Time.unscaledTime + 6f;
                            return;
                        }
                        goto case 10;
                    case 1:
                        if (c.LoadedSaveSlot < 0 && Time.unscaledTime < _stageDeadline) return;
                        if (c.LoadedSaveSlot < 0) CoopNet.Log("save slot still not loaded after 6s; importing anyway");
                        goto case 10;
                    case 10:
                        try { _tourBefore = c._tourContainer?._Tour_k__BackingField?.Pointer ?? IntPtr.Zero; } catch { _tourBefore = IntPtr.Zero; }
                        Import(_pending);
                        _stage = 2;
                        _stageDeadline = Time.unscaledTime + 6f;
                        return;
                    case 2:
                        IntPtr now = IntPtr.Zero;
                        try { now = c._tourContainer?._Tour_k__BackingField?.Pointer ?? IntPtr.Zero; } catch { }
                        // The game may reuse the same Tour object, so don't rely on it changing:
                        // a short settle time with an active Tour is enough (the load is quick once the slot is in).
                        bool loaded = now != IntPtr.Zero && (now != _tourBefore || Time.unscaledTime >= _stageDeadline - 5.5f);
                        if (!loaded && Time.unscaledTime < _stageDeadline) return;
                        if (now == IntPtr.Zero) CoopNet.Log("tour import: no active Tour after loading; the song may not start for you");
                        else CoopNet.Log("tour import: Tour active, ready for the song");
                        CoopNet.Send("tour.ready", new JsonObject { ["h"] = _pendingHash });
                        _pending = null;
                        _stage = 0;
                        Current = Current == Role.Off ? Role.Follower : Current;
                        _wasFollower = true;
                        return;
                }
            }
            catch (Exception e) { CoopNet.Log("tour import step failed: " + e.Message); _pending = null; _stage = 0; }
        }

        // A member who hasn't opened Tour this session has no save slot loaded; load their selected one
        // so the leader's Tour has somewhere to go (it's backed up and restored when they leave the party).
        private static void EnsureSlot()
        {
            var c = Campaign();
            if (c == null || c.LoadedSaveSlot >= 0) return;
            try
            {
                if (c.SelectedSaveSlot < 0) c._SelectedSaveSlot_k__BackingField = 0;
                c.LoadCurrentSaveSlot();
                CoopNet.Log($"loading Tour save slot {c.SelectedSaveSlot + 1} to receive the leader's Tour");
            }
            catch (Exception e) { CoopNet.Log("couldn't load a Tour save slot: " + e.Message); }
        }

        public static void Import(string json)
        {
            var path = TourPath();
            if (path == null) { CoopNet.Log("tour import: no Tour save slot to write to"); return; }
            if (_backupFor == null && File.Exists(path))
            {
                // Keep an older backup (e.g. the game closed mid-session): that one is the player's own run.
                if (!File.Exists(path + ".ste-own")) File.Copy(path, path + ".ste-own", false);
                _backupFor = path;
            }
            else if (_backupFor == null) _backupFor = path;
            File.WriteAllText(path, json);
            var c = Campaign();
            try
            {
                // The game refuses to load a Tour over one that's already loaded, so unload the old copy first.
                if (c?._tourContainer?._Tour_k__BackingField != null) c.UnloadActiveTour();
                c?.LoadTourFromCurrentSave();
                CoopNet.Log($"tour imported ({json.Length} bytes) into {path}");
            }
            catch (Exception e) { CoopNet.Log("tour reload failed: " + e.Message); }
        }

        private static void RestoreBackup()
        {
            if (InSong()) return;
            var path = _backupFor;
            _backupFor = null;
            _wasFollower = false;
            try
            {
                var own = path + ".ste-own";
                if (File.Exists(own)) { File.Copy(own, path, true); File.Delete(own); }
                else if (File.Exists(path)) File.Delete(path);
                Campaign()?.LoadTourFromCurrentSave();
                CoopNet.Log("co-op over: your own Tour run is back");
            }
            catch (Exception e) { CoopNet.Log("tour restore failed: " + e.Message); }
        }
    }
}
