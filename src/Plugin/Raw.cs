using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;

namespace StageTourEnhanced
{
    internal static unsafe class Raw
    {
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<(IntPtr, string), int> OffsetCache = new();

        public static int FieldOffset(Il2CppObjectBase obj, string fieldName)
        {
            var klass = IL2CPP.il2cpp_object_get_class(obj.Pointer);
            var key = (klass, fieldName);
            if (OffsetCache.TryGetValue(key, out var cached)) return cached;

            IntPtr field = IntPtr.Zero;
            for (var k = klass; k != IntPtr.Zero && field == IntPtr.Zero; k = IL2CPP.il2cpp_class_get_parent(k))
                field = IL2CPP.il2cpp_class_get_field_from_name(k, fieldName);
            if (field == IntPtr.Zero)
                throw new MissingFieldException($"IL2CPP field '{fieldName}' not found");

            var offset = (int)IL2CPP.il2cpp_field_get_offset(field);
            OffsetCache[key] = offset;
            return offset;
        }

        public static IntPtr ReadPtr(Il2CppObjectBase obj, string fieldName) =>
            *(IntPtr*)((byte*)obj.Pointer + FieldOffset(obj, fieldName));

        public static int ReadInt(Il2CppObjectBase obj, string fieldName) =>
            *(int*)((byte*)obj.Pointer + FieldOffset(obj, fieldName));

        public static long ReadLong(Il2CppObjectBase obj, string fieldName) =>
            *(long*)((byte*)obj.Pointer + FieldOffset(obj, fieldName));

        public static IntPtr ListData(Il2CppObjectBase list) => ReadPtr(list, "<Data>k__BackingField");
        public static int ListCount(Il2CppObjectBase list) => ReadInt(list, "<Count>k__BackingField");

        public static int TimedLength(Il2CppObjectBase c) => ReadInt(c, "<Length>k__BackingField");
        public static long* TimedTicks(Il2CppObjectBase c) => (long*)ReadPtr(c, "<Ticks>k__BackingField");
        public static long* TimedMicros(Il2CppObjectBase c) => (long*)ReadPtr(c, "<Microseconds>k__BackingField");
        public static IntPtr TimedElements(Il2CppObjectBase c) => ReadPtr(c, "<Elements>k__BackingField");
    }
}
