using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using BepInEx.Configuration;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using RebirthClient.Common.Helpers;
using RebirthCommon.Parsing;
using RebirthCommon.Song;
using StageTourEnhanced.Audio;
using StageTourEnhanced.Charts;

namespace StageTourEnhanced
{
    internal static unsafe class CustomSongs
    {
        public const string IdPrefix = "custom_";

        public sealed class Entry
        {
            public CustomSong Song;
            public long LengthMs;
            public double Bpm;
            public long FirstNoteMs;
            public JsonObject Difficulty;
        }

        public static readonly Dictionary<string, Entry> ById = new();
        private static ConfigEntry<string> _folders;
        public static ConfigEntry<bool> Enabled;

        public static bool IsCustom(string id) => id != null && id.StartsWith(IdPrefix, StringComparison.Ordinal) && ById.ContainsKey(id);

        public static void Init(ConfigFile config, Harmony harmony)
        {
            var defaultFolder = Path.Combine(BepInEx.Paths.GameRootPath, "CustomSongs");
            _folders = config.Bind("Songs", "Folders", defaultFolder,
                "Folders to scan for custom songs (.sng files or Clone Hero song folders). Separate multiple folders with ';'.");
            Enabled = config.Bind("Songs", "Enabled", true, "Show custom songs in the song list (takes effect after a restart).");
            Directory.CreateDirectory(defaultFolder);

            Scan();

            Patch(harmony, typeof(SongContainer).GetMethod("LoadSongs", BindingFlags.Public | BindingFlags.Static), nameof(LoadSongsPrefix));
            Patch(harmony, typeof(SongEntryExtensions.__c__DisplayClass1_0).GetMethod("_LoadChart_b__0"), nameof(LoadChartPrefix));
            Patch(harmony, typeof(SongEntryExtensions.__c__DisplayClass0_0).GetMethod("_LoadAudio_b__0"), nameof(LoadAudioPrefix));
            Patch(harmony, typeof(SongEntryExtensions.__c__DisplayClass3_0).GetMethod("_LoadLipSync_b__0"), nameof(LoadLipSyncPrefix));
            Patch(harmony, typeof(RebirthClient.Common.Song.SongManager).GetMethod("GetSongNode"), nameof(GetSongNodePrefix));
        }

        private static void Patch(Harmony harmony, MethodInfo target, string prefix)
        {
            if (target == null) { Plugin.L.LogError($"CustomSongs: hook target for {prefix} not found"); return; }
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(CustomSongs).GetMethod(prefix, BindingFlags.Static | BindingFlags.NonPublic)));
        }

        private static void Scan()
        {
            var start = DateTime.Now;
            foreach (var folder in _folders.Value.Split(';').Select(f => f.Trim()).Where(f => f.Length > 0))
            {
                if (!Directory.Exists(folder)) { Plugin.L.LogWarning($"Song folder not found: {folder}"); continue; }
                foreach (var path in FindSongs(folder))
                {
                    try
                    {
                        var song = CustomSong.Open(path);
                        if (ById.ContainsKey(song.Id)) continue;
                        var pc = song.Load();
                        var entry = new Entry
                        {
                            Song = song,
                            LengthMs = song.Ini.SongLengthMs > 0 ? song.Ini.SongLengthMs : pc.LastNoteMicros / 1000 + 3000,
                            Bpm = Math.Round(60_000_000.0 / pc.Tempo.MicrosPerQuarterAt(Math.Min(1, pc.Tempo.TempoTicks.Count - 1)), 2),
                            FirstNoteMs = FirstNoteMs(pc),
                            Difficulty = Ratings.Build(pc),
                        };
                        if (entry.Difficulty.Count <= 1) { Plugin.L.LogWarning($"Skipping {path}: no playable guitar/bass/drums parts"); continue; }
                        ById[song.Id] = entry;
                    }
                    catch (Exception e)
                    {
                        Plugin.L.LogWarning($"Skipping {path}: {e.Message}");
                    }
                }
            }
            Plugin.L.LogInfo($"Custom songs: {ById.Count} loaded in {(DateTime.Now - start).TotalSeconds:0.0}s");
        }

        private static IEnumerable<string> FindSongs(string root)
        {
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var dir = stack.Pop();
                string[] files, dirs;
                try { files = Directory.GetFiles(dir); dirs = Directory.GetDirectories(dir); } catch { continue; }
                foreach (var f in files) if (f.EndsWith(".sng", StringComparison.OrdinalIgnoreCase)) yield return f;
                if (files.Any(f => Path.GetFileName(f).Equals("notes.chart", StringComparison.OrdinalIgnoreCase) || Path.GetFileName(f).Equals("notes.mid", StringComparison.OrdinalIgnoreCase)))
                    yield return dir;
                foreach (var d in dirs) stack.Push(d);
            }
        }

        private static long FirstNoteMs(ProcessedChart pc)
        {
            long first = long.MaxValue;
            foreach (var fp in pc.Frets.Values) foreach (var d in fp.Diffs) if (d.Count > 0) first = Math.Min(first, d[0].Micros);
            if (pc.Drums != null) foreach (var d in pc.Drums.Diffs) if (d.Count > 0) first = Math.Min(first, d[0].Micros);
            return first == long.MaxValue ? 0 : first / 1000;
        }

        private static void LoadSongsPrefix(Il2CppReferenceArray<RebirthCommon.IO.Native.NativeArray<byte>> arrays)
        {
            try
            {
                if (arrays == null || arrays.Length == 0 || ById.Count == 0) return;
                Ownership.Poll();
                if (Ownership.Current == Ownership.State.NotOwned || !Enabled.Value) return;
                var baseArr = arrays[0];
                var ptr = (byte*)Raw.ReadPtr(baseArr, "<Ptr>k__BackingField");
                int len = Raw.ReadInt(baseArr, "<Length>k__BackingField");
                var json = Encoding.UTF8.GetString(new ReadOnlySpan<byte>(ptr, len)).TrimStart('﻿');
                var root = JsonNode.Parse(json)!.AsObject();
                var songs = root["Songs"]!.AsObject();
                var genres = root["Genres"] as JsonObject;

                int added = 0, skipped = 0;
                // The game files genres by lower-case name, so "Ballad", "BALLAD" and its own "ballad" are one genre.
                // Use one spelling per genre (the game's own if it has it), or its song list fails to load at all.
                var genreNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (genres != null) foreach (var kv in genres) if (!genreNames.ContainsKey(kv.Key.Trim())) genreNames[kv.Key.Trim()] = kv.Key;
                foreach (var (id, e) in ById)
                {
                    // One odd song (missing tempo, strange numbers in its song.ini...) must never hide the rest.
                    try
                    {
                        var raw = GenreOf(e);
                        if (!genreNames.TryGetValue(raw, out var g)) { g = raw; genreNames[raw] = raw; }
                        var node = BuildManifestEntry(e, g);
                        node.ToJsonString(); // throws here, not later for the whole list, if the entry can't be written
                        songs[id] = node;
                        if (genres != null && !genres.ContainsKey(g)) genres[g] = new JsonArray();
                        added++;
                    }
                    catch (Exception ex)
                    {
                        skipped++;
                        songs.Remove(id);
                        Plugin.L.LogWarning($"Skipping {e.Song.SourcePath}: couldn't add it to the song list ({ex.Message})");
                    }
                }
                if (skipped > 0) Plugin.L.LogWarning($"{skipped} custom song(s) skipped, {added} added.");

                var bytes = Encoding.UTF8.GetBytes(root.ToJsonString());
                var newArr = RebirthCommon.IO.Native.NativeArray<byte>.Alloc(bytes.Length);
                var dst = (byte*)Raw.ReadPtr(newArr, "<Ptr>k__BackingField");
                fixed (byte* s = bytes) Buffer.MemoryCopy(s, dst, bytes.Length, bytes.Length);
                arrays[0] = newArr;
                Plugin.L.LogInfo($"Merged {added} custom song(s) into the song manifest");
            }
            catch (Exception ex)
            {
                Plugin.L.LogError($"Manifest merge failed (custom songs won't appear): {ex}");
            }
        }

        private static string GenreOf(Entry e)
        {
            var g = e.Song.Ini.Genre;
            return string.IsNullOrWhiteSpace(g) ? "Custom" : System.Text.RegularExpressions.Regex.Replace(g.Trim(), @"\s+", " ");
        }

        private static JsonObject BuildManifestEntry(Entry e, string genre)
        {
            var ini = e.Song.Ini;
            long preview = ini.PreviewStartMs > 0 ? ini.PreviewStartMs : e.LengthMs * 3 / 10;
            var chartBytes = e.Song.ReadFile(e.Song.ChartFileName);
            string hash = Convert.ToBase64String(MD5.HashData(chartBytes));
            long fileSize = e.Song.IsSng ? new FileInfo(e.Song.SourcePath).Length : chartBytes.Length;

            return new JsonObject
            {
                ["Song"] = new JsonObject
                {
                    ["Name"] = ini.Name ?? Path.GetFileNameWithoutExtension(e.Song.SourcePath),
                    ["Artist"] = ini.Artist ?? "",
                    ["Album"] = ini.Album ?? "",
                    ["Genre"] = new JsonArray(genre),
                    ["Year"] = ini.Year,
                    ["AlbumTrack"] = ini.GetInt("album_track", 0),
                    ["SongLength"] = e.LengthMs,
                    ["BPM"] = double.IsFinite(e.Bpm) && e.Bpm > 0 ? e.Bpm : 120.0,
                    ["Cover"] = false,
                },
                ["Chart"] = new JsonObject
                {
                    ["Author"] = new JsonArray(ini.Charter ?? ""),
                    ["PreviewStart"] = preview,
                    ["PreviewEnd"] = Math.Min(e.LengthMs, preview + 30_000),
                    ["AudioStart"] = 0,
                    ["FileSize"] = fileSize,
                    ["ChartHash"] = hash,
                    ["AudioHash"] = hash,
                },
                ["Difficulty"] = JsonNode.Parse(e.Difficulty.ToJsonString()),
                ["Credits"] = new JsonObject(),
            };
        }

        private static bool LoadChartPrefix(SongEntryExtensions.__c__DisplayClass1_0 __instance, ref Chart __result)
        {
            var id = __instance?.song?.Id;
            ApiGuard.CustomSongActive = IsCustom(id);
            if (!IsCustom(id)) return true;
            if (!Ownership.Allowed)
            {
                Plugin.L.LogError("Custom songs need a copy of Stage Tour owned on Steam.");
                __result = null;
                return false;
            }
            var e = ById[id];
            Trace.Write($"chart: start '{e.Song.Ini.Name}'");
            try
            {
                var pc = e.Song.Load();
                Trace.Write("chart: parsed, building");
                __result = ChartBuilder.Build(pc, e.LengthMs * 1000);
                Trace.Write("chart: built");
                try
                {
                    bool multiStem = e.Song.Stems.Count > 1;
                    bool vocalStem = e.Song.Stems.Keys.Any(k => k.StartsWith("vocals", StringComparison.OrdinalIgnoreCase));
                    var plan = StageTourEnhanced.Charts.VenuePlanner.Build(pc, e.Song.Ini.Genre, e.LengthMs * 1000, hasVocals: vocalStem || !multiStem);
                    VenueWriter.Write(__result, plan);
                    Trace.Write("venue: " + plan);
                    var drumAnims = StageTourEnhanced.Charts.DrumAnimPlanner.Build(pc);
                    VenueWriter.WriteDrummer(__result, drumAnims);
                    Trace.Write($"drummer: {drumAnims.Count} animation changes");
                    Plugin.L.LogInfo($"[venue] {e.Song.Ini.Name}: {plan}");
                }
                catch (Exception ve) { Plugin.L.LogError($"[venue] {e.Song.Ini.Name}: {ve}"); }
                Plugin.L.LogInfo($"[chart] built '{e.Song.Ini.Name}'");
            }
            catch (Exception ex)
            {
                Plugin.L.LogError($"[chart] '{e.Song.Ini.Name}' failed: {ex}");
                __result = null;
            }
            return false;
        }

        private static bool LoadAudioPrefix(SongEntryExtensions.__c__DisplayClass0_0 __instance, ref RebirthClient.Common.Audio.SongAudio __result)
        {
            var id = __instance?.song?.Id;
            if (!IsCustom(id)) return true;
            var e = ById[id];
            try
            {
                var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var ex = __instance.excludedStems;
                if (ex != null)
                {
                    var list = new List<RebirthCommon.Info.SongStem>();
                    for (int i = 0; i < ex.Length; i++) list.Add(ex[i]);
                    foreach (var n in CustomAudio.GameStemNames(list)) excluded.Add(n);
                }

                Trace.Write($"audio: start '{e.Song.Ini.Name}' excluded=[{string.Join(",", excluded)}] speed={__instance.speed}");
                var (inst, lengthMs) = CustomAudio.Create(e.Song, excluded, System.Threading.CancellationToken.None);
                var instance = new FMOD.Studio.EventInstance { handle = inst };
                Trace.Write("audio: waitTillReady");
                bool ready = RebirthClient.Common.Audio.FMODExtensions.waitTillReady(instance, __instance.cancellation, 10f);
                Trace.Write($"audio: ready={ready}, creating SongAudio");
                __result = new RebirthClient.Common.Audio.SongAudio(instance, e.Song.Ini.Name, lengthMs, __instance.speed);
                Trace.Write("audio: SongAudio created");
            }
            catch (Exception ex)
            {
                Plugin.L.LogError($"[audio] '{e.Song.Ini.Name}' failed: {ex}");
                __result = null;
            }
            return false;
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, RebirthClient.Common.Song.SongNode> FakeNodes = new();

        private static bool GetSongNodePrefix(string id, ref RebirthClient.Common.Song.SongNode __result)
        {
            if (!IsCustom(id)) return true;
            try
            {
                if (!FakeNodes.TryGetValue(id, out var node))
                {
                    var ptr = Il2CppInterop.Runtime.IL2CPP.il2cpp_object_new(Il2CppInterop.Runtime.Il2CppClassPointerStore<RebirthClient.Common.Song.SongNode>.NativeClassPtr);
                    node = new RebirthClient.Common.Song.SongNode(ptr);
                    node._Id_k__BackingField = id;
                    node._AlbumArt_k__BackingField = LoadAlbumArt(ById[id].Song);
                    FakeNodes[id] = node;
                    Trace.Write($"node: placeholder for {id}");
                }
                else
                {
                    // The node outlives every scene, but its art can still be destroyed under it: reload art that
                    // was there and is gone (a destroyed texture compares equal to null), so the cover comes back.
                    var art = node._AlbumArt_k__BackingField;
                    if (!ReferenceEquals(art, null) && art == null)
                    {
                        node._AlbumArt_k__BackingField = LoadAlbumArt(ById[id].Song);
                        Trace.Write($"node: album art reloaded for {id}");
                    }
                }
                __result = node;
            }
            catch (Exception ex)
            {
                Plugin.L.LogError($"GetSongNode placeholder failed for {id}: {ex}");
                __result = null;
            }
            return false;
        }

        private static UnityEngine.Texture2D LoadAlbumArt(CustomSong song)
        {
            try
            {
                var bytes = song.ReadFile(song.AlbumArtFileName);
                if (bytes == null) return null;
                var tex = new UnityEngine.Texture2D(2, 2);
                if (!ImageLoader.Load(tex, bytes)) return null;
                // Only our placeholder SongNode references this texture, and the game can't see that reference:
                // without this flag the Resources.UnloadUnusedAssets() the game runs while loading a venue destroys
                // it, and every custom song's cover disappears after the first song is played.
                // (DontDestroyOnLoad only keeps scene objects; it doesn't protect an asset like this one.)
                tex.hideFlags = UnityEngine.HideFlags.DontUnloadUnusedAsset;
                return tex;
            }
            catch (Exception ex) { Plugin.L.LogWarning($"Album art for {song.Ini.Name}: {ex.Message}"); return null; }
        }

        private static bool LoadLipSyncPrefix(SongEntryExtensions.__c__DisplayClass3_0 __instance, ref LipSyncData __result)
        {
            var id = __instance?.song?.Id;
            if (!IsCustom(id)) return true;
            var data = new LipSyncData();
            try
            {
                var pc = ById[id].Song.Load();
                var keys = StageTourEnhanced.Charts.LipSyncPlanner.Build(pc.Vocals);
                if (keys.Count == 0) keys.Add(new StageTourEnhanced.Charts.LipSyncPlanner.Key(0, -1, 0, ""));
                LipSyncWriter.Fill(data.Visemes, keys);
                Trace.Write($"lipsync: {keys.Count} keys for {id}");
            }
            catch (Exception e) { Plugin.L.LogError($"[lipsync] {id}: {e}"); }
            __result = data;
            return false;
        }
    }
}
