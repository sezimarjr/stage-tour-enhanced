using System;
using System.Reflection;
using System.Runtime.InteropServices;

namespace StageTourEnhanced.Audio
{
    internal static unsafe class Fmod
    {
        private const string Lib = "fmodstudio";

        public const int OK = 0;

        public const uint LOOP_OFF = 0x1, MODE_2D = 0x8, CREATESTREAM = 0x80, CREATESAMPLE = 0x100, OPENMEMORY = 0x800,
                          OPENRAW = 0x1000, OPENONLY = 0x2000, ACCURATETIME = 0x4000, OPENMEMORY_POINT = 0x10000000;

        public const int FORMAT_PCM8 = 1, FORMAT_PCM16 = 2, FORMAT_PCM24 = 3, FORMAT_PCM32 = 4, FORMAT_PCMFLOAT = 5;

        public const uint TIMEUNIT_MS = 1, TIMEUNIT_PCM = 2, TIMEUNIT_PCMBYTES = 4;

        public const uint CB_DESTROYED = 0x2, CB_CREATE_PROGRAMMER_SOUND = 0x80, CB_DESTROY_PROGRAMMER_SOUND = 0x100;

        [StructLayout(LayoutKind.Sequential)]
        public struct CREATESOUNDEXINFO
        {
            public int cbsize; public uint length; public uint fileoffset; public int numchannels; public int defaultfrequency;
            public int format; public uint decodebuffersize; public int initialsubsound; public int numsubsounds;
            public IntPtr inclusionlist; public int inclusionlistnum;
            public IntPtr pcmreadcallback, pcmsetposcallback, nonblockcallback, dlsname, encryptionkey;
            public int maxpolyphony; public IntPtr userdata; public int suggestedsoundtype;
            public IntPtr fileuseropen, fileuserclose, fileuserread, fileuserseek, fileuserasyncread, fileuserasynccancel, fileuserdata;
            public int filebuffersize; public int channelorder; public IntPtr initialsoundgroup;
            public uint initialseekposition; public uint initialseekpostype; public int ignoresetfilesystem;
            public uint audioqueuepolicy; public uint minmidigranularity; public int nonblockthreadid; public IntPtr fsbguid;

            public static CREATESOUNDEXINFO Create() => new() { cbsize = Marshal.SizeOf<CREATESOUNDEXINFO>() };
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROGRAMMER_SOUND_PROPERTIES { public IntPtr name; public IntPtr sound; public int subsoundIndex; }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate int EventCallback(uint type, IntPtr eventInstance, IntPtr parameters);

        [DllImport(Lib, EntryPoint = "FMOD5_System_CreateSound")] public static extern int FMOD_System_CreateSound(IntPtr system, byte* nameOrData, uint mode, ref CREATESOUNDEXINFO exinfo, out IntPtr sound);
        [DllImport(Lib, EntryPoint = "FMOD5_Sound_Release")] public static extern int FMOD_Sound_Release(IntPtr sound);
        [DllImport(Lib, EntryPoint = "FMOD5_Sound_GetFormat")] public static extern int FMOD_Sound_GetFormat(IntPtr sound, out int type, out int format, out int channels, out int bits);
        [DllImport(Lib, EntryPoint = "FMOD5_Sound_GetDefaults")] public static extern int FMOD_Sound_GetDefaults(IntPtr sound, out float frequency, out int priority);
        [DllImport(Lib, EntryPoint = "FMOD5_Sound_GetLength")] public static extern int FMOD_Sound_GetLength(IntPtr sound, out uint length, uint lengthtype);
        [DllImport(Lib, EntryPoint = "FMOD5_Sound_Lock")] public static extern int FMOD_Sound_Lock(IntPtr sound, uint offset, uint length, out IntPtr ptr1, out IntPtr ptr2, out uint len1, out uint len2);
        [DllImport(Lib, EntryPoint = "FMOD5_Sound_ReadData")] public static extern int FMOD_Sound_ReadData(IntPtr sound, void* buffer, uint length, out uint read);
        [DllImport(Lib, EntryPoint = "FMOD5_Sound_Unlock")] public static extern int FMOD_Sound_Unlock(IntPtr sound, IntPtr ptr1, IntPtr ptr2, uint len1, uint len2);

        [DllImport(Lib)] public static extern int FMOD_Studio_System_GetEvent(IntPtr system, byte* path, out IntPtr description);
        [DllImport(Lib)] public static extern int FMOD_Studio_System_FlushCommands(IntPtr system);
        [DllImport(Lib)] public static extern int FMOD_Studio_System_GetBus(IntPtr system, byte* path, out IntPtr bus);
        [DllImport(Lib)] public static extern int FMOD_Studio_System_GetVCA(IntPtr system, byte* path, out IntPtr vca);
        [DllImport(Lib)] public static extern int FMOD_Studio_System_GetBankCount(IntPtr system, out int count);
        [DllImport(Lib)] public static extern int FMOD_Studio_System_GetBankList(IntPtr system, IntPtr* array, int capacity, out int count);
        [DllImport(Lib)] public static extern int FMOD_Studio_Bank_GetPath(IntPtr bank, byte* path, int size, out int retrieved);
        [DllImport(Lib)] public static extern int FMOD_Studio_Bank_GetBusList(IntPtr bank, IntPtr* array, int capacity, out int count);
        [DllImport(Lib)] public static extern int FMOD_Studio_Bank_GetVCAList(IntPtr bank, IntPtr* array, int capacity, out int count);
        [DllImport(Lib)] public static extern int FMOD_Studio_Bank_GetEventList(IntPtr bank, IntPtr* array, int capacity, out int count);
        [DllImport(Lib)] public static extern int FMOD_Studio_Bus_GetPath(IntPtr bus, byte* path, int size, out int retrieved);
        [DllImport(Lib)] public static extern int FMOD_Studio_Bus_SetMute(IntPtr bus, int mute);
        [DllImport(Lib)] public static extern int FMOD_Studio_Bus_SetVolume(IntPtr bus, float volume);
        [DllImport(Lib)] public static extern int FMOD_Studio_Bus_GetVolume(IntPtr bus, out float volume, out float finalvolume);
        [DllImport(Lib)] public static extern int FMOD_Studio_VCA_GetPath(IntPtr vca, byte* path, int size, out int retrieved);
        [DllImport(Lib)] public static extern int FMOD_Studio_VCA_SetVolume(IntPtr vca, float volume);
        [DllImport(Lib)] public static extern int FMOD_Studio_EventDescription_GetPath(IntPtr desc, byte* path, int size, out int retrieved);
        [DllImport(Lib)] public static extern int FMOD_Studio_EventDescription_GetParameterDescriptionCount(IntPtr desc, out int count);
        [DllImport(Lib)] public static extern int FMOD_Studio_EventDescription_CreateInstance(IntPtr description, out IntPtr instance);
        [DllImport(Lib)] public static extern int FMOD_Studio_EventInstance_SetUserData(IntPtr instance, IntPtr userdata);
        [DllImport(Lib)] public static extern int FMOD_Studio_EventInstance_GetUserData(IntPtr instance, out IntPtr userdata);
        [DllImport(Lib)] public static extern int FMOD_Studio_EventInstance_SetCallback(IntPtr instance, IntPtr callback, uint callbackmask);
        [DllImport(Lib)] public static extern int FMOD_Studio_EventInstance_SetPaused(IntPtr instance, int paused);
        [DllImport(Lib)] public static extern int FMOD_Studio_EventInstance_Start(IntPtr instance);
        [DllImport(Lib)] public static extern int FMOD_Studio_EventInstance_Stop(IntPtr instance, int mode);
        [DllImport(Lib)] public static extern int FMOD_Studio_EventInstance_Release(IntPtr instance);
        [DllImport(Lib)] public static extern int FMOD_Studio_EventInstance_IsValid(IntPtr instance);

        public static void Check(int result, string what)
        {
            if (result != OK) throw new InvalidOperationException($"FMOD {what} failed: result {result}");
        }

        public static (IntPtr core, IntPtr studio) Systems()
        {
            var core = FMODUnity.RuntimeManager.CoreSystem.handle;
            var studio = FMODUnity.RuntimeManager.StudioSystem.handle;
            if (core == IntPtr.Zero || studio == IntPtr.Zero) throw new InvalidOperationException("FMOD systems not initialised");
            return (core, studio);
        }
    }
}
