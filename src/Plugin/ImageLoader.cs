using System;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;

namespace StageTourEnhanced
{
    internal static unsafe class ImageLoader
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct ManagedSpanWrapper { public void* begin; public int length; }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate byte LoadImageInjected(IntPtr texNative, ManagedSpanWrapper* data, byte markNonReadable);

        private static LoadImageInjected _icall;

        public static bool Load(UnityEngine.Texture2D tex, byte[] bytes)
        {
            _icall ??= IL2CPP.ResolveICall<LoadImageInjected>("UnityEngine.ImageConversion::LoadImage_Injected");
            var native = Raw.ReadPtr(tex, "m_CachedPtr");
            if (native == IntPtr.Zero) throw new InvalidOperationException("texture has no native object");
            fixed (byte* p = bytes)
            {
                var span = new ManagedSpanWrapper { begin = p, length = bytes.Length };
                return _icall(native, &span, 0) != 0;
            }
        }
    }
}
