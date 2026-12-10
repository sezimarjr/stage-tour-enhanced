using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using StageTourEnhanced.Charts;

namespace StageTourEnhanced
{
    internal static unsafe class LipSyncWriter
    {
        [DllImport("GameAssembly", CallingConvention = CallingConvention.Cdecl)] private static extern void il2cpp_gc_wbarrier_set_field(IntPtr obj, IntPtr* targetAddress, IntPtr value);

        public static void Fill(Il2CppSystem.Collections.Generic.List<RebirthCommon.Parsing.LipSyncViseme> list, List<LipSyncPlanner.Key> keys)
        {
            list.Clear();
            list.Capacity = Math.Max(keys.Count, 4);
            var items = Raw.ReadPtr(list, "_items");
            var empty = IL2CPP.ManagedStringToIl2Cpp("");
            for (int i = 0; i < keys.Count; i++)
            {
                var k = keys[i];
                byte* e = (byte*)items + 0x20 + i * 32;
                *(long*)e = k.Us;
                *(long*)(e + 8) = 0;
                if (k.Viseme >= 0) { e[8] = 1; *(int*)(e + 12) = k.Viseme; }
                *(float*)(e + 16) = k.Viseme >= 0 ? 1f : 0f;
                il2cpp_gc_wbarrier_set_field(items, (IntPtr*)(e + 24), empty);
            }
            byte* lp = (byte*)list.Pointer;
            *(int*)(lp + Raw.FieldOffset(list, "_size")) = keys.Count;
            *(int*)(lp + Raw.FieldOffset(list, "_version")) += 1;
        }
    }
}
