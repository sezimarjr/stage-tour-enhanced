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
                var data = message.Data;
                string json = data == null ? "" : data.ToJsonString(null);
                bool ours = message.Type == RoomMessageType.Player && json.Contains("\"" + Tag + "\"");
                if (!ours)
                {
                    Log($"room {message.Type}: {Trim(json, 600)}");
                    return true;
                }
                var node = JsonNode.Parse(json) as JsonObject;
                var payload = FindPayload(node);
                if (payload == null) { Log("ste message without payload: " + Trim(json, 300)); return false; }
                string from = node?["Player"]?.ToString() ?? node?["player"]?.ToString() ?? "?";
                string kind = payload[Tag]?.ToString() ?? "";
                Log($"<- {kind} from {from}: {Trim(payload.ToJsonString(), 400)}");
                if (kind == "hello")
                {
                    bool isNew = !Peers.ContainsKey(from);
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
            var p = new JsonObject { ["v"] = Plugin.VERSION, ["reply"] = reply };
            Send("hello", p);
        }

        public static void Tick()
        {
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + 1f;
            var room = Room;
            if (room == null) return;
            try
            {
                if (room.JoinStatus != RoomHandle.EJoinStatus.Joined) { Room = null; _helloRoom = null; _lastState = null; Peers.Clear(); Log("left room"); return; }
                var id = room.RoomId.ToString();
                if (_helloRoom != id)
                {
                    _helloRoom = id;
                    Peers.Clear();
                    Log($"in room {id}");
                    SendHello(false);
                }
                string state = $"state={room.GetRoomState()} type={room.GetGameplayType()} mode={room.GetGameplayMode()} song={room.GetSongSelected()} venue={room.GetVenue()}";
                if (state != _lastState) { _lastState = state; Log(state); }
            }
            catch (Exception e) { Log("poll failed: " + e.Message); }
        }

        private static string Trim(string s, int n) => s == null ? "" : s.Length <= n ? s : s.Substring(0, n) + "...";
    }
}
