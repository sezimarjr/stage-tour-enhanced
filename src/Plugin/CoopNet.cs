using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using HarmonyLib;
using RebirthApiClient.Core.Room;
using RebirthApiClient.Unity.Room;
using UnityEngine;

namespace StageTourEnhanced
{
    internal static class CoopNet
    {
        public const string Tag = "ste";
        public const int Protocol = 1;

        public static RoomHandle Room;
        public static readonly Dictionary<string, string> Peers = new();
        public static event Action<string, JsonObject> Received;

        private static string _log;
        private static string _lastState;
        private static string _helloRoom;
        private static float _nextPoll;

        public static void Init(Harmony harmony)
        {
            _log = Path.Combine(Plugin.DataDir, "coop-log.txt");
            try { File.WriteAllText(_log, $"Stage Tour Enhanced {Plugin.VERSION} co-op log {DateTime.Now}\n"); } catch { }
            var onMsg = AccessTools.Method(typeof(RoomHandle), "_OnRoomMessage");
            if (onMsg == null) { Plugin.L.LogWarning("CoopNet: _OnRoomMessage not found"); return; }
            harmony.Patch(onMsg, prefix: new HarmonyMethod(typeof(CoopNet), nameof(OnRoomMessagePrefix)));
            // _OnRoomMessage can be inlined into the message loop, so also listen where player messages are handled.
            var onPlayer = AccessTools.Method(typeof(RoomHandle), "_HandlePlayerMessage");
            if (onPlayer != null) harmony.Patch(onPlayer, prefix: new HarmonyMethod(typeof(CoopNet), nameof(OnRoomMessagePrefix)));
            else Plugin.L.LogWarning("CoopNet: _HandlePlayerMessage not found");
        }

        public static readonly Dictionary<string, HashSet<string>> PeerSongs = new();
        private static IntPtr _lastMessage;
        private static readonly HashSet<string> _chatter = new();
        public static void ResetChatterLog() => _chatter.Clear();

        public static string MyAccount()
        {
            try { return Room?.OwnedAccountId.ToString() ?? ""; } catch { return ""; }
        }

        public static void Log(string s)
        {
            try { File.AppendAllText(_log, $"{DateTime.Now:HH:mm:ss.fff} {s}\n"); } catch { }
        }

        private static bool OnRoomMessagePrefix(RoomHandle __instance, RoomMessageWrap message)
        {
            try
            {
                Room = __instance;
                if (message == null) return true;
                if (message.Pointer == _lastMessage) return true; // already seen by the other hook
                _lastMessage = message.Pointer;
                var data = message.Data;
                string json = data == null ? "" : data.ToJsonString(null);
                bool ours = message.Type == RoomMessageType.Player && json.Contains("\"" + Tag + "\"");
                if (!ours)
                {
                    // The game's own keep-alive/sync chatter arrives every couple of seconds; log each kind once per song.
                    var key = json.Contains("HostAlive") ? "HostAlive" : json.Contains("SyncResponse") ? "SyncResponse" : json.Contains("SyncStart") ? "SyncStart" : json.Contains("LoadComplete") ? "LoadComplete" : null;
                    if (key == null || _chatter.Add(key)) Log($"room {message.Type}: {Trim(json, 600)}");
                    return true;
                }
                var node = JsonNode.Parse(json) as JsonObject;
                var payload = FindPayload(node);
                if (payload == null) { Log("ste message without payload: " + Trim(json, 300)); return false; }
                string from = node?["Player"]?.ToString() ?? node?["player"]?.ToString() ?? "?";
                string kind = payload[Tag]?.ToString() ?? "";
                Log($"<- {kind} from {from}: {Trim(payload.ToJsonString(), 400)}");
                var acct = payload["acct"]?.ToString();
                if (!string.IsNullOrEmpty(acct) && acct == MyAccount()) return false; // our own message echoed back
                if (!string.IsNullOrEmpty(acct)) from = acct;
                if (kind == "hello")
                {
                    bool isNew = !Peers.ContainsKey(from);
                    if (payload["songs"] is System.Text.Json.Nodes.JsonArray songs)
                    {
                        var set = new HashSet<string>();
                        foreach (var n in songs) { var id = n?.ToString(); if (!string.IsNullOrEmpty(id)) set.Add(id); }
                        PeerSongs[from] = set;
                    }
                    Peers[from] = payload["v"]?.ToString() ?? "?";
                    if (isNew) Plugin.L.LogInfo($"Co-op: Stage Tour Enhanced {Peers[from]} found on a player in this room.");
                    if (payload["reply"]?.GetValue<bool>() != true) SendHello(true);
                }
                Received?.Invoke(kind, payload);
                return false;
            }
            catch (Exception e)
            {
                Log("message hook failed: " + e.Message);
                return true;
            }
        }

        private static JsonObject FindPayload(JsonObject node)
        {
            if (node == null) return null;
            if (node.ContainsKey(Tag)) return node;
            foreach (var kv in node)
                if (kv.Value is JsonObject child && FindPayload(child) is JsonObject found) return found;
            return null;
        }

        public static bool Send(string kind, JsonObject payload = null)
        {
            var room = Room;
            if (room == null) return false;
            try
            {
                payload ??= new JsonObject();
                payload[Tag] = kind;
                payload["p"] = Protocol;
                payload["acct"] = MyAccount();
                var text = payload.ToJsonString();
                var il = Il2CppSystem.Text.Json.Nodes.JsonNode.Parse(text, new Il2CppSystem.Nullable<Il2CppSystem.Text.Json.Nodes.JsonNodeOptions>(), new Il2CppSystem.Text.Json.JsonDocumentOptions())
                    .Cast<Il2CppSystem.Text.Json.Nodes.JsonObject>();
                room.PublishRoomMessage(il, new Il2CppSystem.Threading.CancellationToken());
                Log($"-> {kind}: {Trim(text, 400)}");
                return true;
            }
            catch (Exception e)
            {
                Log($"send {kind} failed: {e.Message}");
                return false;
            }
        }

        private static void SendHello(bool reply)
        {
            var songs = new System.Text.Json.Nodes.JsonArray();
            foreach (var id in CustomSongs.ById.Keys) songs.Add(id);
            var p = new JsonObject { ["v"] = Plugin.VERSION, ["reply"] = reply, ["songs"] = songs };
            Send("hello", p);
        }

        private static float _nextHello;

        public static void Tick()
        {
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + 1f;
            // Don't wait for a room message to learn which room we're in: ask the game.
            try
            {
                var handle = RebirthClient.Common.GlobalVariables.Social?._roomHandle;
                if (handle != null && handle.JoinStatus == RoomHandle.EJoinStatus.Joined && (Room == null || Room.Pointer != handle.Pointer)) Room = handle;
            }
            catch { }
            var room = Room;
            if (room == null) return;
            try
            {
                if (room.JoinStatus != RoomHandle.EJoinStatus.Joined) { Room = null; _helloRoom = null; _lastState = null; Peers.Clear(); PeerSongs.Clear(); Log("left room"); return; }
                var id = room.RoomId.ToString();
                if (_helloRoom != id)
                {
                    _helloRoom = id;
                    Peers.Clear();
                    PeerSongs.Clear();
                    Log($"in room {id}");
                    SendHello(false);
                    _nextHello = Time.unscaledTime + 10f;
                }
                // Keep saying hello until another modded player answers (they may join after us).
                if (Peers.Count == 0 && Time.unscaledTime >= _nextHello) { _nextHello = Time.unscaledTime + 10f; SendHello(false); }
                string state = $"state={room.GetRoomState()} type={room.GetGameplayType()} mode={room.GetGameplayMode()} song={room.GetSongSelected()} venue={room.GetVenue()}";
                if (state != _lastState) { _lastState = state; Log(state); _chatter.Clear(); }
            }
            catch (Exception e) { Log("poll failed: " + e.Message); }
        }

        private static string Trim(string s, int n) => s == null ? "" : s.Length <= n ? s : s.Substring(0, n) + "...";
    }
}
