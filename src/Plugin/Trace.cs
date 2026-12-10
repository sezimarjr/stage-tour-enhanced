using System;
using System.IO;

namespace StageTourEnhanced
{
    internal static class Trace
    {
        private static readonly object Lock = new();
        private static string _path;

        public static void Init()
        {
            _path = Path.Combine(Plugin.DataDir, "trace.log");
            try { File.WriteAllText(_path, $"--- {DateTime.Now:u} ---\n"); } catch { }
        }

        public static void Write(string msg)
        {
            if (_path == null) return;
            try { lock (Lock) File.AppendAllText(_path, $"{DateTime.Now:HH:mm:ss.fff} [{Environment.CurrentManagedThreadId}] {msg}\n"); } catch { }
        }
    }
}
