using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace StageTourEnhanced
{
    internal static class Keybinds
    {
        public sealed class Binding
        {
            public string Map, Action, Path, Groups;
            public int Index;
            public string Id => $"{Map}/{Action} #{Index}";
            public string Prefix => Path.StartsWith("<") && Path.IndexOf('>') > 0 ? Path.Substring(0, Path.IndexOf('>') + 1) : "";
            public string Current => _overrides.TryGetValue(Id, out var p) && !string.IsNullOrWhiteSpace(p) ? p : Path;
        }

        public sealed class ActionInfo
        {
            public string Map, Action, Label;
            public bool Axis;
        }

        public static readonly ActionInfo[] Guitar =
        {
            new() { Map = "FiveFretGuitar", Action = "Green", Label = "Green Fret" },
            new() { Map = "FiveFretGuitar", Action = "Red", Label = "Red Fret" },
            new() { Map = "FiveFretGuitar", Action = "Yellow", Label = "Yellow Fret" },
            new() { Map = "FiveFretGuitar", Action = "Blue", Label = "Blue Fret" },
            new() { Map = "FiveFretGuitar", Action = "Orange", Label = "Orange Fret" },
            new() { Map = "FiveFretGuitar", Action = "StrumUp", Label = "Strum Up" },
            new() { Map = "FiveFretGuitar", Action = "StrumDown", Label = "Strum Down" },
            new() { Map = "FiveFretGuitar", Action = "Power", Label = "Stage Power" },
            new() { Map = "FiveFretGuitar", Action = "Whammy", Label = "Whammy", Axis = true },
            new() { Map = "FiveFretGuitar", Action = "Tilt", Label = "Tilt", Axis = true },
        };

        public static readonly ActionInfo[] Drums =
        {
            new() { Map = "FourLaneDrums", Action = "Kick", Label = "Kick" },
            new() { Map = "FourLaneDrums", Action = "RedPad", Label = "Red Pad" },
            new() { Map = "FourLaneDrums", Action = "YellowPad", Label = "Yellow Pad" },
            new() { Map = "FourLaneDrums", Action = "BluePad", Label = "Blue Pad" },
            new() { Map = "FourLaneDrums", Action = "GreenPad", Label = "Green Pad" },
            new() { Map = "FourLaneDrums", Action = "YellowCymbal", Label = "Yellow Cymbal" },
            new() { Map = "FourLaneDrums", Action = "BlueCymbal", Label = "Blue Cymbal" },
            new() { Map = "FourLaneDrums", Action = "GreenCymbal", Label = "Green Cymbal" },
        };

        public static readonly ActionInfo[] Menu =
        {
            new() { Map = "Menu", Action = "Green", Label = "Confirm" },
            new() { Map = "Menu", Action = "Red", Label = "Back" },
            new() { Map = "Menu", Action = "Up", Label = "Up" },
            new() { Map = "Menu", Action = "Down", Label = "Down" },
            new() { Map = "Menu", Action = "Left", Label = "Left" },
            new() { Map = "Menu", Action = "Right", Label = "Right" },
            new() { Map = "Menu", Action = "Start", Label = "Pause / Options" },
            new() { Map = "Vocals", Action = "Power", Label = "Vocals Stage Power" },
        };

        public static ConfigEntry<bool> TiltEnabled;

        private static string _file;
        private static List<Binding> _defaults;
        private static Dictionary<string, string> _overrides = new(StringComparer.OrdinalIgnoreCase);
        private static DateTime _loadedAt;
        private static readonly List<InputActionAsset> _live = new();

        private static ActionInfo _capture;
        private static Action<string> _captureDone;
        private static bool _armed;
        private static float _captureStart;
        private static List<(InputControl c, ButtonControl b, float baseline)> _controls;

        public static bool Capturing => _capture != null;
        public static bool Ready => _defaults != null;

        public static void Init(ConfigFile config, Harmony harmony)
        {
            TiltEnabled = config.Bind("Controls", "TiltActivatesStagePower", true, "Tilting the guitar activates Stage Power.");
            _file = System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "StageTourEnhanced.keybinds.txt");
            var create = AccessTools.Method(typeof(RebirthClient.Common.Input.InputManager), "CreatePlayerActions");
            if (create == null) { Plugin.L.LogWarning("Keybinds: CreatePlayerActions not found"); return; }
            harmony.Patch(create, postfix: new HarmonyMethod(typeof(Keybinds), nameof(CreatePostfix)));
        }

        private static void CreatePostfix(RebirthClient.Common.Input.Actions.PlayerActions __result)
        {
            try
            {
                var asset = __result?._asset;
                if (asset == null) return;
                if (_defaults == null)
                {
                    _defaults = Parse(asset.ToJson());
                    File.WriteAllText(System.IO.Path.Combine(Plugin.DataDir, "keybinds-all-defaults.txt"),
                        string.Join(Environment.NewLine, _defaults.Select(b => $"{b.Id} = {b.Path}    [{b.Groups}]")));
                    LoadOverrides(true);
                    if (!File.Exists(_file)) Save();
                    DumpDevices();
                }
                else LoadOverrides(false);
                _live.RemoveAll(a => a == null || a.WasCollected);
                _live.Add(asset);
                int applied = ApplyAll(asset);
                if (applied > 0) Plugin.L.LogInfo($"Keybinds: {applied} custom binding(s) applied.");
            }
            catch (Exception e) { Plugin.L.LogWarning($"Keybinds failed: {e.Message}"); }
        }

        public static void DumpDevices()
        {
            try
            {
                var sb = new StringBuilder();
                for (int id = 0; id < 1024; id++)
                {
                    InputDevice d = null;
                    try { d = InputSystem.GetDeviceById(id); } catch { }
                    if (d == null) continue;
                    sb.AppendLine($"{id}\t{d.layout}\t{d.displayName}\t{d.path}");
                }
                File.WriteAllText(System.IO.Path.Combine(Plugin.DataDir, "input-devices.txt"), sb.ToString());
            }
            catch (Exception e) { Plugin.L.LogWarning("Keybinds: device list failed: " + e.Message); }
        }

        private static int ApplyAll(InputActionAsset asset)
        {
            int n = 0;
            foreach (var b in _defaults)
            {
                string path = b.Current;
                if (!TiltEnabled.Value && b.Map == "FiveFretGuitar" && b.Action == "Tilt") path = "none";
                if (path == b.Path) continue;
                if (Apply(asset, b, path)) n++;
            }
            return n;
        }

        private static bool Apply(InputActionAsset asset, Binding b, string path)
        {
            var action = asset.FindAction(b.Map + "/" + b.Action, false);
            if (action == null) return false;
            InputActionRebindingExtensions.ApplyBindingOverride(action, b.Index, path == "none" ? "" : path);
            return true;
        }

        private static void ReapplyLive(IEnumerable<Binding> changed)
        {
            _live.RemoveAll(a => a == null || a.WasCollected);
            foreach (var a in _live)
                foreach (var b in changed)
                {
                    string path = b.Current;
                    if (!TiltEnabled.Value && b.Map == "FiveFretGuitar" && b.Action == "Tilt") path = "none";
                    try { Apply(a, b, path); } catch (Exception e) { Plugin.L.LogWarning($"Keybinds: apply failed: {e.Message}"); }
                }
        }

        public static void SetTilt(bool enabled)
        {
            TiltEnabled.Value = enabled;
            Plugin.Cfg.Save();
            if (_defaults != null) ReapplyLive(_defaults.Where(b => b.Map == "FiveFretGuitar" && b.Action == "Tilt"));
        }

        public static IEnumerable<Binding> BindingsOf(ActionInfo a) =>
            _defaults == null ? Enumerable.Empty<Binding>() : _defaults.Where(b => b.Map == a.Map && b.Action == a.Action);

        public static string Describe(ActionInfo a)
        {
            var all = BindingsOf(a).ToList();
            if (all.Count == 0) return "-";
            var key = all.FirstOrDefault(b => b.Prefix == "<Keyboard>" && b.Groups.Contains("Default"))
                      ?? all.FirstOrDefault(b => b.Prefix == "<Keyboard>");
            var parts = new List<string>();
            if (key != null) parts.Add("Key " + Label(key.Current));
            foreach (var g in all.Where(b => b.Prefix != "<Keyboard>" && _overrides.ContainsKey(b.Id)).GroupBy(b => b.Prefix))
            {
                var cur = g.First().Current;
                parts.Add(DeviceWord(g.Key) + " " + Label(cur));
            }
            return parts.Count == 0 ? "Default" : string.Join("   ", parts);
        }

        private static string DeviceWord(string prefix) => prefix switch
        {
            "<Gamepad>" => "Pad",
            "<MidiDevice>" => "MIDI",
            "<FiveFretGuitar>" => "Guitar",
            "<FourLaneDrums>" => "Drums",
            _ => prefix.Trim('<', '>')
        };

        public static string Label(string path)
        {
            if (string.IsNullOrEmpty(path) || path == "none") return "None";
            int gt = path.IndexOf('>');
            var key = gt >= 0 ? path.Substring(gt + 1).TrimStart('/') : path;
            if (key.StartsWith("note") && int.TryParse(key.Substring(4), out var note)) return "Note " + note;
            return Words(key.Replace("/", " ")).ToUpperInvariant();
        }

        public static string Words(string s)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '_') { sb.Append(' '); continue; }
                if (i > 0 && char.IsUpper(c) && !char.IsUpper(s[i - 1]) && s[i - 1] != ' ') sb.Append(' ');
                sb.Append(c);
            }
            return sb.ToString().Trim();
        }

        public static void ResetAll()
        {
            if (_defaults == null) return;
            var changed = _defaults.Where(b => _overrides.ContainsKey(b.Id)).ToList();
            _overrides.Clear();
            ReapplyLive(changed);
            Save();
            Plugin.L.LogInfo("Keybinds: reset to defaults.");
        }

        public static void ResetAction(ActionInfo a)
        {
            var changed = BindingsOf(a).Where(b => _overrides.ContainsKey(b.Id)).ToList();
            foreach (var b in changed) _overrides.Remove(b.Id);
            ReapplyLive(changed);
            Save();
        }

        public static void BeginCapture(ActionInfo a, Action<string> done)
        {
            _capture = a;
            _captureDone = done;
            _armed = false;
            _controls = null;
            _captureStart = Time.unscaledTime;
            SetMenuMaps(false);
        }

        private static void EndCapture(string result)
        {
            var done = _captureDone;
            _capture = null;
            _captureDone = null;
            _controls = null;
            SetMenuMaps(true);
            try { done?.Invoke(result); } catch (Exception e) { Plugin.L.LogWarning("Keybinds: " + e.Message); }
        }

        private static void SetMenuMaps(bool enabled)
        {
            _live.RemoveAll(a => a == null || a.WasCollected);
            foreach (var a in _live)
            {
                try
                {
                    var map = a.FindActionMap("Menu", false);
                    if (map == null) continue;
                    if (enabled) map.Enable(); else map.Disable();
                }
                catch { }
            }
        }

        private static List<(InputControl, ButtonControl, float)> CollectControls()
        {
            var list = new List<(InputControl, ButtonControl, float)>();
            for (int id = 0; id < 1024; id++)
            {
                InputDevice d = null;
                try { d = InputSystem.GetDeviceById(id); } catch { }
                if (d == null) continue;
                var layout = d.layout ?? "";
                if (layout.Contains("Mouse") || layout.Contains("Pen") || layout.Contains("Touch")) continue;
                try
                {
                    var all = d.allControls;
                    var arr = all.m_Array;
                    int start = all.m_StartIndex, n = all.m_Length;
                    for (int i = 0; i < n; i++)
                    {
                        var c = arr[start + i];
                        if (c == null || c.synthetic || c.noisy) continue;
                        if (c.name == "anyKey") continue;
                        var b = c.TryCast<ButtonControl>();
                        float mag = 0;
                        try { mag = c.EvaluateMagnitude(); } catch { }
                        list.Add((c, b, mag));
                    }
                }
                catch (Exception e) { Plugin.L.LogWarning($"Keybinds: controls of {layout}: {e.Message}"); }
            }
            return list;
        }

        public static void PollCapture()
        {
            if (_capture == null) return;
            try
            {
                if (Time.unscaledTime - _captureStart > 10f) { EndCapture(null); return; }
                _controls ??= CollectControls();
                if (!_armed)
                {
                    bool anyHeld = _controls.Any(x => x.b != null && x.b.isPressed);
                    if (!anyHeld)
                    {
                        _armed = true;
                        for (int i = 0; i < _controls.Count; i++)
                        {
                            var x = _controls[i];
                            float m = 0;
                            try { m = x.c.EvaluateMagnitude(); } catch { }
                            _controls[i] = (x.c, x.b, m);
                        }
                    }
                    return;
                }
                foreach (var (c, b, baseline) in _controls)
                {
                    bool hit = false;
                    if (b != null) hit = b.wasPressedThisFrame;
                    else if (_capture.Axis)
                    {
                        float m = 0;
                        try { m = c.EvaluateMagnitude(); } catch { }
                        hit = Math.Abs(m - baseline) > 0.5f;
                    }
                    if (!hit) continue;
                    if (c.device?.layout != null && c.device.layout.Contains("Keyboard") && c.name == "escape") { EndCapture(null); return; }
                    var a = _capture;
                    string label = Bind(a, c);
                    EndCapture(label);
                    return;
                }
            }
            catch (Exception e)
            {
                Plugin.L.LogWarning($"Keybinds: capture failed: {e.Message}");
                EndCapture(null);
            }
        }

        private static string Bind(ActionInfo a, InputControl c)
        {
            var mine = BindingsOf(a).ToList();
            string devicePath = c.device.path ?? "";
            string rel = c.path.StartsWith(devicePath) ? c.path.Substring(devicePath.Length) : "/" + c.name;
            string chosen = null;
            foreach (var prefix in mine.Select(b => b.Prefix).Where(p => p.Length > 0).Distinct())
            {
                try { if (InputControlPath.Matches(prefix + rel, c)) { chosen = prefix; break; } } catch { }
            }
            if (chosen == null)
            {
                Plugin.L.LogWarning($"Keybinds: {c.path} ({c.device.layout}) is not a device type this action supports.");
                return null;
            }
            string path = chosen + rel;
            var changed = new List<Binding>();
            foreach (var g in mine.Where(b => b.Prefix == chosen).GroupBy(b => b.Groups))
            {
                bool first = true;
                foreach (var b in g)
                {
                    if (first) { SetOverride(b, path); changed.Add(b); first = false; }
                    else if (chosen == "<MidiDevice>") { SetOverride(b, "none"); changed.Add(b); }
                }
            }
            ReapplyLive(changed);
            Save();
            Plugin.L.LogInfo($"Keybinds: {a.Map}/{a.Action} = {path}");
            LogControls(a);
            return path;
        }

        public static void LogControls(ActionInfo a)
        {
            foreach (var asset in _live)
            {
                try
                {
                    var action = asset.FindAction(a.Map + "/" + a.Action, false);
                    if (action == null) continue;
                    var ctl = action.controls;
                    var arr = ctl.m_Array;
                    var names = new List<string>();
                    for (int i = 0; i < ctl.m_Length; i++) names.Add(arr[ctl.m_StartIndex + i]?.path ?? "?");
                    Plugin.L.LogInfo($"Keybinds: {a.Map}/{a.Action} now listens to: {string.Join(", ", names)}");
                }
                catch (Exception e) { Plugin.L.LogWarning("Keybinds: controls check failed: " + e.Message); }
            }
        }

        private static void SetOverride(Binding b, string path)
        {
            if (path == b.Path) _overrides.Remove(b.Id);
            else _overrides[b.Id] = path;
        }

        private static List<Binding> Parse(string json)
        {
            var list = new List<Binding>();
            using var doc = JsonDocument.Parse(json);
            foreach (var map in doc.RootElement.GetProperty("maps").EnumerateArray())
            {
                string mapName = map.GetProperty("name").GetString();
                var perAction = new Dictionary<string, int>();
                foreach (var b in map.GetProperty("bindings").EnumerateArray())
                {
                    string action = b.TryGetProperty("action", out var a) ? a.GetString() : "";
                    int idx = perAction.TryGetValue(action, out var n) ? n : 0;
                    perAction[action] = idx + 1;
                    bool composite = b.TryGetProperty("isComposite", out var c) && c.GetBoolean();
                    string path = b.TryGetProperty("path", out var p) ? p.GetString() : "";
                    if (composite || string.IsNullOrEmpty(path)) continue;
                    list.Add(new Binding { Map = mapName, Action = action, Index = idx, Path = path, Groups = b.TryGetProperty("groups", out var g) ? g.GetString() : "" });
                }
            }
            return list;
        }

        private static void Save()
        {
            if (_defaults == null) return;
            var sb = new StringBuilder();
            sb.AppendLine("; Stage Tour Enhanced keybinds. Set these in the game (Settings > Mod) or edit here and restart.");
            sb.AppendLine("; Only changed bindings are listed. Paths use Unity Input System names, e.g. <Keyboard>/a, <Gamepad>/buttonSouth, <MidiDevice>/note036.");
            sb.AppendLine("; 'none' switches a binding off. Delete a line (or this file) to go back to the default.");
            foreach (var group in _defaults.Where(b => _overrides.ContainsKey(b.Id)).GroupBy(b => b.Map))
            {
                sb.AppendLine();
                sb.AppendLine("[" + group.Key + "]");
                foreach (var b in group) sb.AppendLine($"{b.Id} = {_overrides[b.Id]}    ; default {b.Path} [{b.Groups}]");
            }
            File.WriteAllText(_file, sb.ToString());
            _loadedAt = File.GetLastWriteTimeUtc(_file);
        }

        private static void LoadOverrides(bool force)
        {
            if (!File.Exists(_file)) { _overrides.Clear(); return; }
            var stamp = File.GetLastWriteTimeUtc(_file);
            if (!force && stamp == _loadedAt) return;
            _loadedAt = stamp;
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var defaults = _defaults?.ToDictionary(b => b.Id, b => b.Path, StringComparer.OrdinalIgnoreCase);
            foreach (var raw in File.ReadAllLines(_file))
            {
                var line = raw;
                int sc = line.IndexOf(';');
                if (sc >= 0) line = line.Substring(0, sc);
                line = line.Trim();
                if (line.Length == 0 || line.StartsWith("[")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                var id = line.Substring(0, eq).Trim();
                var path = line.Substring(eq + 1).Trim();
                if (path.Length == 0) continue;
                if (defaults != null && (!defaults.TryGetValue(id, out var def) || def == path)) continue;
                d[id] = path;
            }
            _overrides = d;
        }
    }
}
