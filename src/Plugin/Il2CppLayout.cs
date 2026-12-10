using System;
using Il2CppInterop.Runtime;

namespace StageTourEnhanced
{
    internal static class Il2CppLayout
    {
        public static int ValueSize<T>()
        {
            uint align = 0;
            return IL2CPP.il2cpp_class_value_size(Il2CppClassPointerStore<T>.NativeClassPtr, ref align);
        }

        public static int ValueFieldOffset<T>(string name)
        {
            var f = IL2CPP.il2cpp_class_get_field_from_name(Il2CppClassPointerStore<T>.NativeClassPtr, name);
            if (f == IntPtr.Zero) throw new MissingFieldException(typeof(T).Name, name);
            return (int)IL2CPP.il2cpp_field_get_offset(f) - 16;
        }
    }
}
