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

        private static string _lastSent;
        private static DateTime _lastStamp;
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
            try { return Resources.FindObjectsOfTypeAll<RebirthClient.Gameplay.GameplayManager>().Any(g => g != null && g.isActiveAndEnabled); }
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
                if (Current == Role.Leader) BroadcastIfChanged();
                if (Current == Role.Follower && _pending != null && !InSong())
                {
                    var p = _pending;
                    _pending = null;
                    Import(p);
                }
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
            try
            {
                var st = room._roomStatus;
                host = st != null && st.HasValue && st.Value.HostAccount.ToString() == room.OwnedAccountId.ToString();
            }
            catch { }
            var role = host ? Role.Leader : Role.Follower;
            if (role != Current)
            {
                Current = role;
                CoopNet.Log("tour role: " + role);
                if (role == Role.Leader) _lastSent = null;
            }
        }

        private static void BroadcastIfChanged()
        {
            var path = TourPath();
            if (path == null || !File.Exists(path)) return;
            var stamp = File.GetLastWriteTimeUtc(path);
            if (stamp == _lastStamp && _lastSent != null) return;
            _lastStamp = stamp;
            var json = File.ReadAllText(path);
            if (json == _lastSent) return;
            _lastSent = json;
            var c = Campaign();
            var payload = new JsonObject
            {
                ["type"] = c?.Type.ToString() ?? "",
                ["tour"] = json,
            };
            CoopNet.Send("tour.state", payload);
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
                if (!string.IsNullOrEmpty(json)) _pending = json;
            }
            if (kind == "hello" && Current == Role.Leader) _lastSent = null;
        }

        public static void Import(string json)
        {
            var path = TourPath();
            if (path == null) { CoopNet.Log("tour import: no tour slot loaded yet (open Tour Mode first)"); _pending = json; return; }
            if (_backupFor == null && File.Exists(path))
            {
                File.Copy(path, path + ".ste-own", true);
                _backupFor = path;
            }
            else if (_backupFor == null) _backupFor = path;
            File.WriteAllText(path, json);
            var c = Campaign();
            try
            {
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
