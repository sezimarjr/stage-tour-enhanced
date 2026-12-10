using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using RebirthCommon.Parsing;
using StageTourEnhanced.Charts;

namespace StageTourEnhanced
{
    internal static unsafe class VenueWriter
    {
        [DllImport("GameAssembly", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr il2cpp_array_new(IntPtr elementClass, ulong length);
        [DllImport("GameAssembly", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr il2cpp_class_get_element_class(IntPtr klass);
        [DllImport("GameAssembly", CallingConvention = CallingConvention.Cdecl)] private static extern int il2cpp_class_array_element_size(IntPtr klass);
        [DllImport("GameAssembly", CallingConvention = CallingConvention.Cdecl)] private static extern void il2cpp_gc_wbarrier_set_field(IntPtr obj, IntPtr* targetAddress, IntPtr value);

        public static void Write(Chart chart, VenuePlanner.Plan plan)
        {
            var v = chart._Venue_k__BackingField;
            if (v == null) { v = new VenueTrack(); chart._Venue_k__BackingField = v; }

            FillManaged(chart._Sections_k__BackingField, plan.Sections, s => (s.us, IL2CPP.ManagedStringToIl2Cpp(s.name)));
            FillManaged(v._CameraCuts_k__BackingField, plan.CameraCuts, t => (t, new Il2CppStringArray(0).Pointer));
            FillManaged(v._Lighting_k__BackingField, plan.Lighting, l => (l.us, new Il2CppStringArray(new[] { l.name }).Pointer));
            FillManaged(v._VenueTriggers_k__BackingField, plan.Triggers, l => (l.us, new Il2CppStringArray(new[] { l.name }).Pointer));

            FillNative(v._Moods_k__BackingField, plan.Moods, (p, m) => { *(long*)p = m.us; *(long*)(p + 8) = 0; *(int*)(p + 8) = m.mood; });
            FillNative(v._PerformerPriorities_k__BackingField, plan.Priorities, (p, m) => { *(long*)p = m.us; *(long*)(p + 8) = 0; p[8] = m.who; });
            FillNative(v._PerformerAvoidances_k__BackingField, plan.Avoidances, (p, m) => { *(long*)p = m.us; *(long*)(p + 8) = 0; p[8] = m.who; });
            FillNative(v._Spotlights_k__BackingField, plan.Spotlights, (p, m) => { *(long*)p = m.us; *(long*)(p + 8) = 0; p[8] = m.where; });
            FillNative(v._SingAlongs_k__BackingField, plan.SingAlongs, (p, m) => { *(long*)p = m.us; *(long*)(p + 8) = 0; p[8] = m.where; });
        }

        public static void WriteDrummer(Chart chart, List<DrumAnimPlanner.Anim> anims)
        {
            var d = chart.FourLaneDrums;
            if (d == null) return;
            FillNative(d._BodyAnimations_k__BackingField, anims, (p, a) => { *(long*)p = a.Us; *(long*)(p + 8) = 0; p[8] = a.Id; *(float*)(p + 12) = a.Speed; });
            FillNative(d._HihatAnimations_k__BackingField, new List<long> { 0 }, (p, t) => { *(long*)p = t; *(long*)(p + 8) = 0; p[8] = 0; });
        }

        internal static void FillNative<T>(Il2CppObjectBase list, List<T> items, WriteRaw<T> write)
        {
            if (list == null) { Plugin.L.LogWarning("venue: native list missing"); return; }
            ChartBuilder.ClearList(list);
            foreach (var it in items) write(ChartBuilder.AddSlot(list), it);
        }
        internal delegate void WriteRaw<T>(byte* slot, T item);

        internal static void FillManaged<T>(Il2CppObjectBase list, List<T> items, Func<T, (long us, IntPtr obj)> map)
        {
            if (list == null) { Plugin.L.LogWarning("venue: managed list missing"); return; }
            var oldBuf = Raw.ReadPtr(list, "_buffer");
            if (oldBuf == IntPtr.Zero) { Plugin.L.LogWarning("venue: managed list has no buffer"); return; }
            var arrClass = IL2CPP.il2cpp_object_get_class(oldBuf);
            var elemClass = il2cpp_class_get_element_class(arrClass);
            int elemSize = il2cpp_class_array_element_size(elemClass);
            if (elemSize != 16) { Plugin.L.LogWarning($"venue: unexpected element size {elemSize}"); return; }

            var arr = il2cpp_array_new(elemClass, (ulong)Math.Max(4, items.Count));
            byte* data = (byte*)arr + 0x20;
            for (int i = 0; i < items.Count; i++)
            {
                var (us, obj) = map(items[i]);
                byte* e = data + i * 16;
                *(long*)e = us;
                il2cpp_gc_wbarrier_set_field(arr, (IntPtr*)(e + 8), obj);
            }
            byte* lp = (byte*)list.Pointer;
            il2cpp_gc_wbarrier_set_field(list.Pointer, (IntPtr*)(lp + Raw.FieldOffset(list, "_buffer")), arr);
            *(int*)(lp + Raw.FieldOffset(list, "<Count>k__BackingField")) = items.Count;
            *(int*)(lp + Raw.FieldOffset(list, "_version")) += 1;
        }
    }
}
