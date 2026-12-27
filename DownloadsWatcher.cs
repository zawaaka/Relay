using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace VibeBridge
{
    public class DownloadsWatcher : IDisposable
    {
        private const int DebounceMs = 2000;
        private const int StableMs = 700;
        private const int MaxTries = 60;

        private readonly object sync = new object();
        private readonly Dictionary<string, int> pending = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private FileSystemWatcher watcher;
        private Timer timer;

        // Вызывается из фонового потока.
        public event Action<string[]> BatchReady;

        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid,
            uint flags, IntPtr token, out IntPtr path);

        public static string GetDownloadsPath()
        {
            IntPtr pointer;
            int hr = SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out pointer);
            try
            {
                Marshal.ThrowExceptionForHR(hr);
                return Marshal.PtrToStringUni(pointer);
            }
            finally
            {
                Marshal.FreeCoTaskMem(pointer);
            }
        }

        public void Start()
        {
            Stop();
            string path = GetDownloadsPath();
            lock (sync)
            {
                timer = new Timer(OnTimer, null, Timeout.Infinite, Timeout.Infinite);
                watcher = new FileSystemWatcher(path);
                watcher.InternalBufferSize = 65536;
                watcher.NotifyFilter = NotifyFilters.FileName;
                watcher.Created += OnFile;
                watcher.Renamed += OnRenamed;
                watcher.EnableRaisingEvents = true;
            }
        }

        public void Stop()
        {
            lock (sync)
            {
                if (watcher != null) watcher.Dispose();
                if (timer != null) timer.Dispose();
                watcher = null;
                timer = null;
                pending.Clear();
            }
        }

        public void Dispose()
        {
            Stop();
        }

        private void OnFile(object sender, FileSystemEventArgs e)
        {
            Enqueue(e.FullPath);
        }

        private void OnRenamed(object sender, RenamedEventArgs e)
        {
            Enqueue(e.FullPath);
        }

        private void Enqueue(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".crdownload" || ext == ".part" || ext == ".tmp") return;
            lock (sync)
            {
                if (timer == null) return;
                pending[path] = 0;
                timer.Change(DebounceMs, Timeout.Infinite);
            }
        }

        private void OnTimer(object state)
        {
            List<string> candidates;
            lock (sync) candidates = new List<string>(pending.Keys);
            Dictionary<string, long> sizes = new Dictionary<string, long>();
            foreach (string path in candidates) sizes[path] = Size(path);
            Thread.Sleep(StableMs);

            List<string> ready = new List<string>();
            lock (sync)
            {
                if (timer == null) return;
                bool waiting = false;
                foreach (string path in candidates)
                {
                    if (!pending.ContainsKey(path)) continue;
                    if (IsReady(path, sizes[path]))
                    {
                        ready.Add(path);
                        pending.Remove(path);
                    }
                    else if (!File.Exists(path) || ++pending[path] > MaxTries) pending.Remove(path);
                    else waiting = true;
                }
                if (waiting) timer.Change(DebounceMs, Timeout.Infinite);
            }
            Action<string[]> handler = BatchReady;
            if (ready.Count > 0 && handler != null) handler(ready.ToArray());
        }

        private static long Size(string path)
        {
            FileInfo info = new FileInfo(path);
            try { return info.Exists ? info.Length : -1; }
            catch (IOException) { return -1; }
        }

        private static bool IsReady(string path, long previousSize)
        {
            try
            {
                if (previousSize <= 0 || Size(path) != previousSize) return false;
                if (File.Exists(path + ".crdownload") || File.Exists(path + ".part")) return false;
                string pattern = Path.GetFileNameWithoutExtension(path) + "*.part";
                if (Directory.GetFiles(Path.GetDirectoryName(path), pattern).Length > 0) return false;
                using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None)) return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }
}
