using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes;
using RebirthCommon.Parsing;
using RebirthCommon.Parsing.Drums;
using RebirthCommon.Parsing.GamePad;
using RebirthCommon.Parsing.Guitar;
using StageTourEnhanced.Charts;

namespace StageTourEnhanced
{
    internal static unsafe class ChartBuilder
    {
        public static Chart Build(ProcessedChart pc, long songLengthMicros)
        {
            var src = pc.Source;
            var chart = new Chart(src.Resolution);

            BuildSync(chart.SyncTrack, src, pc.Tempo);
            BuildBeatMap(chart.BeatMap, src, pc.Tempo, Math.Max(songLengthMicros, pc.LastNoteMicros + 2_000_000));

            if (pc.Frets.TryGetValue(Part.Guitar, out var lead)) BuildFrets(chart.FiveFretGuitar, lead);

            if (pc.Frets.TryGetValue(Part.Rhythm, out var rhythm)) BuildFrets(chart.FiveFretRhythm, rhythm);
            else if (pc.Frets.TryGetValue(Part.Bass, out var bass)) BuildFrets(chart.FiveFretRhythm, bass);
            if (pc.Drums != null) BuildDrums(chart.FourLaneDrums, pc.Drums);
            try
            {
                if (pc.FourPad != null)
                {
                    if (chart.FourLanePad == null) chart._FourLanePad_k__BackingField = GamePadTrack.CreateFourLane();
                    BuildPad(chart.FourLanePad, pc.FourPad);
                }
                if (pc.FivePad != null)
                {
                    if (chart.FiveLanePad == null) chart._FiveLanePad_k__BackingField = GamePadTrack.CreateFiveLane();
                    BuildPad(chart.FiveLanePad, pc.FivePad);
                }
            }
            catch (Exception e) { Plugin.L.LogWarning("gamepad chart: " + e.Message); }
            try { if (pc.Vocals != null && pc.Vocals.HasPitchedLead) VocalWriter.Write(chart, pc.Vocals); }
            catch (Exception e) { Plugin.L.LogWarning("vocals: " + e.Message); }

            WriteLong(chart, "_noteEndTime", pc.LastNoteMicros);
            WriteLong(chart, "_endTime", Math.Max(songLengthMicros, pc.LastNoteMicros));
            return chart;
        }

        private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, MethodInfo> AddUninitCache = new();

        internal static byte* AddSlot(Il2CppObjectBase list)
        {
            var t = list.GetType();
            if (!AddUninitCache.TryGetValue(t, out var m))
                AddUninitCache[t] = m = t.GetMethod("AddUninitialized", BindingFlags.Public | BindingFlags.Instance)
                                        ?? throw new MissingMethodException(t.FullName, "AddUninitialized");
            return (byte*)Pointer.Unbox(m.Invoke(list, null));
        }

        internal static void ClearList(Il2CppObjectBase list) =>
            list.GetType().GetMethod("Clear", BindingFlags.Public | BindingFlags.Instance)?.Invoke(list, null);

        private static void AddRanges(Il2CppObjectBase list, IEnumerable<RangeOut> ranges)
        {
            foreach (var r in ranges)
            {
                var p = AddSlot(list);
                *(long*)p = r.StartMicros;
                *(long*)(p + 8) = r.EndMicros;
            }
        }

        private static void WriteLong(Il2CppObjectBase obj, string field, long value) =>
            *(long*)((byte*)obj.Pointer + Raw.FieldOffset(obj, field)) = value;

        private static void BuildSync(SyncTrack sync, ChartData src, TempoMap tempo)
        {
            var tempos = sync.TempoMarkers;
            ClearList(tempos);
            var ticks = tempo.TempoTicks;
            for (int i = 0; i < ticks.Count; i++)
            {
                var p = AddSlot(tempos);
                *(long*)p = ticks[i];
                *(long*)(p + 8) = tempo.MicrosPerQuarterAt(i);
                *(long*)(p + 16) = tempo.StartMicrosAt(i);
            }

            var sigs = sync.TimeSigs;
            ClearList(sigs);
            long res = src.Resolution, measureTicks = 0, prevTick = 0;
            double prevQuarterTicksPerMeasure = 0;
            var seen = new HashSet<long>();
            for (int i = src.TimeSigs.Count - 1; i >= 0; i--) if (!seen.Add(src.TimeSigs[i].Tick)) src.TimeSigs.RemoveAt(i);
            src.TimeSigs.Sort((a, b) => a.Tick.CompareTo(b.Tick));
            foreach (var ts in src.TimeSigs)
            {
                if (prevQuarterTicksPerMeasure > 0)
                    measureTicks += (long)Math.Round((ts.Tick - prevTick) / prevQuarterTicksPerMeasure * res * 4);
                var p = AddSlot(sigs);
                for (int b = 0; b < 24; b++) p[b] = 0;
                *(long*)p = ts.Tick;
                p[8] = (byte)Math.Max(1, ts.Numerator);
                p[9] = (byte)ts.DenominatorPow;
                p[10] = 24; p[11] = 8;
                *(long*)(p + 16) = measureTicks;
                prevTick = ts.Tick;
                prevQuarterTicksPerMeasure = Math.Max(1, ts.Numerator) * 4.0 / (1 << ts.DenominatorPow) * res;
            }
        }

        private static void BuildBeatMap(BeatMap map, ChartData src, TempoMap tempo, long endMicros)
        {
            var all = map.AllBeats; var measures = map.Measure; var strong = map.Strong;
            ClearList(all); ClearList(measures); ClearList(strong);

            long res = src.Resolution;
            var sigs = src.TimeSigs;
            int sigIndex = 0;
            long tick = 0;
            int beatInBar = 0;
            int guard = 0;
            while (guard++ < 200_000)
            {
                while (sigIndex + 1 < sigs.Count && sigs[sigIndex + 1].Tick <= tick) { sigIndex++; beatInBar = 0; }
                var ts = sigs[sigIndex];
                long beatTicks = Math.Max(1, res * 4 / (1 << ts.DenominatorPow));
                long micros = tempo.ToMicros(tick);
                if (micros > endMicros) break;

                var type = beatInBar == 0 ? BeatlineType.Measure : BeatlineType.Strong;
                var p = AddSlot(all);
                *(long*)p = micros;
                *(long*)(p + 8) = 0;
                p[8] = (byte)type;
                if (beatInBar == 0) { var m = AddSlot(measures); *(long*)m = micros; }
                var s = AddSlot(strong); *(long*)s = micros;

                long half = tick + beatTicks / 2;
                var w = AddSlot(all);
                *(long*)w = tempo.ToMicros(half);
                *(long*)(w + 8) = 0;
                w[8] = (byte)BeatlineType.Weak;

                tick += beatTicks;
                beatInBar = (beatInBar + 1) % Math.Max(1, ts.Numerator);
                if (sigIndex + 1 < sigs.Count && tick >= sigs[sigIndex + 1].Tick) { tick = sigs[sigIndex + 1].Tick; }
            }
        }

        private static int _noteSize, _susSize, _oMask, _oCount, _oStyle, _oSusCount, _oSusIndex, _oSMask, _oSCount;

        private static void InitGuitarLayout()
        {
            if (_noteSize != 0) return;
            _noteSize = Il2CppLayout.ValueSize<GuitarNote>();
            _susSize = Il2CppLayout.ValueSize<GuitarSustain>();
            _oMask = Il2CppLayout.ValueFieldOffset<GuitarNote>("LaneMask");
            _oCount = Il2CppLayout.ValueFieldOffset<GuitarNote>("LaneCount");
            _oStyle = Il2CppLayout.ValueFieldOffset<GuitarNote>("Style");
            _oSusCount = Il2CppLayout.ValueFieldOffset<GuitarNote>("SustainCount");
            _oSusIndex = Il2CppLayout.ValueFieldOffset<GuitarNote>("SustainIndex");
            _oSMask = Il2CppLayout.ValueFieldOffset<GuitarSustain>("LaneMask");
            _oSCount = Il2CppLayout.ValueFieldOffset<GuitarSustain>("LaneCount");
            Plugin.L.LogInfo($"GuitarNote layout: size {_noteSize} mask@{_oMask} count@{_oCount} style@{_oStyle} susCount@{_oSusCount} susIndex@{_oSusIndex}; GuitarSustain size {_susSize}");
        }

        private static void BuildFrets(FiveFretTrack track, FretPartOut part)
        {
            InitGuitarLayout();
            var diffs = new[] { track.Easy, track.Medium, track.Hard, track.Expert };
            for (int d = 0; d < 4; d++)
            {
                var notesOut = part.Diffs[d];
                var diff = diffs[d];
                if (diff == null || notesOut.Count == 0) continue;

                int susTotal = 0;
                foreach (var n in notesOut) susTotal += n.Sustains.Count;

                var notes = diff.Notes; var sus = diff.Sustains;
                notes.Resize(notesOut.Count);
                sus.Resize(susTotal);

                long* nTicks = Raw.TimedTicks(notes); long* nMicros = Raw.TimedMicros(notes); byte* nEl = (byte*)Raw.TimedElements(notes);
                long* sTicks = Raw.TimedTicks(sus); long* sMicros = Raw.TimedMicros(sus); byte* sEl = (byte*)Raw.TimedElements(sus);

                int si = 0;
                for (int i = 0; i < notesOut.Count; i++)
                {
                    var n = notesOut[i];
                    nTicks[i] = n.Tick; nMicros[i] = n.Micros;
                    var e = nEl + i * _noteSize;
                    for (int b = 0; b < _noteSize; b++) e[b] = 0;
                    e[_oMask] = n.Mask;
                    e[_oCount] = (byte)BitOperations.PopCount(n.Mask);
                    e[_oStyle] = n.Style;
                    e[_oSusCount] = (byte)n.Sustains.Count;
                    *(int*)(e + _oSusIndex) = n.Sustains.Count > 0 ? si : 0;
                    foreach (var s in n.Sustains)
                    {
                        sTicks[si] = s.EndTick; sMicros[si] = s.EndMicros;
                        var se = sEl + si * _susSize;
                        for (int b = 0; b < _susSize; b++) se[b] = 0;
                        se[_oSMask] = s.Mask;
                        se[_oSCount] = (byte)BitOperations.PopCount(s.Mask);
                        si++;
                    }
                }
            }
            AddRanges(track.Powers, part.StarPower);
            AddRanges(track.Solos, part.Solos);
        }

        private static int _padSize, _padSusSize, _pMask, _pCount, _pSusCount, _pSusIndex, _pSMask;

        private static void BuildPad(GamePadTrack track, FretPartOut part)
        {
            if (_padSize == 0)
            {
                _padSize = Il2CppLayout.ValueSize<PadNote>();
                _padSusSize = Il2CppLayout.ValueSize<PadSustain>();
                _pMask = Il2CppLayout.ValueFieldOffset<PadNote>("LaneMask");
                _pCount = Il2CppLayout.ValueFieldOffset<PadNote>("LaneCount");
                _pSusCount = Il2CppLayout.ValueFieldOffset<PadNote>("SustainCount");
                _pSusIndex = Il2CppLayout.ValueFieldOffset<PadNote>("SustainIndex");
                _pSMask = Il2CppLayout.ValueFieldOffset<PadSustain>("LaneMask");
                Plugin.L.LogInfo($"PadNote layout: size {_padSize} mask@{_pMask} count@{_pCount} susCount@{_pSusCount} susIndex@{_pSusIndex}; PadSustain size {_padSusSize} mask@{_pSMask}");
            }
            var diffs = new[] { track.Easy, track.Medium, track.Hard, track.Expert };
            for (int d = 0; d < 4; d++)
            {
                var notesOut = part.Diffs[d];
                var diff = diffs[d];
                if (diff == null || notesOut.Count == 0) continue;
                int susTotal = 0;
                foreach (var n in notesOut) susTotal += n.Sustains.Count;
                var notes = diff.Notes; var sus = diff.Sustains;
                notes.Resize(notesOut.Count);
                sus.Resize(susTotal);
                long* nTicks = Raw.TimedTicks(notes); long* nMicros = Raw.TimedMicros(notes); byte* nEl = (byte*)Raw.TimedElements(notes);
                long* sTicks = Raw.TimedTicks(sus); long* sMicros = Raw.TimedMicros(sus); byte* sEl = (byte*)Raw.TimedElements(sus);
                int si = 0;
                for (int i = 0; i < notesOut.Count; i++)
                {
                    var n = notesOut[i];
                    nTicks[i] = n.Tick; nMicros[i] = n.Micros;
                    var e = nEl + i * _padSize;
                    for (int b = 0; b < _padSize; b++) e[b] = 0;
                    *(int*)(e + _pMask) = n.Mask;
                    e[_pCount] = (byte)BitOperations.PopCount(n.Mask);
                    e[_pSusCount] = (byte)n.Sustains.Count;
                    *(int*)(e + _pSusIndex) = si; // like the game's own loader: the running index, even with no sustains
                    foreach (var s in n.Sustains)
                    {
                        sTicks[si] = s.EndTick; sMicros[si] = s.EndMicros;
                        var se = sEl + si * _padSusSize;
                        for (int b = 0; b < _padSusSize; b++) se[b] = 0;
                        *(int*)(se + _pSMask) = s.Mask;
                        si++;
                    }
                }
            }
            AddRanges(track.Powers, part.StarPower);
            AddRanges(track.Solos, part.Solos);
        }

        private static void BuildDrums(FourLaneDrumTrack track, DrumPartOut part)
        {
            int noteSize = Il2CppLayout.ValueSize<DrumNote>();
            int oLanes = Il2CppLayout.ValueFieldOffset<DrumNote>("Lanes");
            int oDyn = Il2CppLayout.ValueFieldOffset<DrumNote>("Dynamics");
            int oFlags = Il2CppLayout.ValueFieldOffset<DrumNote>("Flags");

            var diffs = new[] { track.Easy, track.Medium, track.Hard, track.Expert };
            for (int d = 0; d < 4; d++)
            {
                var list = diffs[d];
                if (list == null) continue;
                foreach (var n in part.Diffs[d])
                {
                    var p = AddSlot(list);
                    for (int b = 0; b < 24; b++) p[b] = 0;
                    *(long*)p = n.Tick;
                    *(long*)(p + 8) = n.Micros;
                    var note = p + 16;
                    note[oLanes] = n.Lanes;
                    note[oDyn] = n.Dynamics;
                    note[oFlags] = n.Flags;
                }
            }
            AddRanges(track.Powers, part.StarPower);
            AddRanges(track.Solos, part.Solos);
            AddRanges(track.Activations, part.Fills);
            _ = noteSize;
        }
    }
}
