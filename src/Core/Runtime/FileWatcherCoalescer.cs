using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace GlassDesk
{
    /// <summary>
    /// Group E5: 300ms debounced FileSystemWatcher event coalescer (64KB buffer, thread-safe path map,
    /// overflow full-rescan fallback) ensuring rapid multi-event file writes trigger exactly ONE UI reload.
    /// </summary>
    public sealed class FileWatcherCoalescer : IDisposable
    {
        private readonly object _lock = new object();
        private readonly Dictionary<string, WatcherChangeTypes> _pending = new Dictionary<string, WatcherChangeTypes>(StringComparer.OrdinalIgnoreCase);
        private readonly Timer _debounceTimer;
        private readonly Action<bool, int> _onBatchReady;
        internal Action<string[]> OnPathsReady;
        private readonly int _debounceMs;
        private FileSystemWatcher _watcher;
        private bool _fullRescan = false;
        private bool _disposed = false;

        public FileWatcherCoalescer(int debounceMs, Action<bool, int> onBatchReady)
        {
            _debounceMs = Math.Max(80, debounceMs);
            _onBatchReady = onBatchReady;
            _debounceTimer = new Timer(OnDebounceElapsed, null, Timeout.Infinite, Timeout.Infinite);
        }

        public void StartWatching(string directoryPath)
        {
            StopWatching();
            if (string.IsNullOrEmpty(directoryPath)) return;
            try
            {
                AppDataStore.EnsureDirectory(directoryPath);
                _watcher = new FileSystemWatcher(directoryPath);
                _watcher.IncludeSubdirectories = false;
                _watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.Attributes;
                _watcher.InternalBufferSize = 65536;
                _watcher.Created += OnFsEvent;
                _watcher.Deleted += OnFsEvent;
                _watcher.Changed += OnFsEvent;
                _watcher.Renamed += OnRenamedEvent;
                _watcher.Error += OnWatcherError;
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex)
            {
                AppLog.Warn("FileWatch.Start", "Failed to start FileSystemWatcher", ex);
            }
        }

        public void StopWatching()
        {
            if (_watcher != null)
            {
                try
                {
                    _watcher.EnableRaisingEvents = false;
                    _watcher.Dispose();
                }
                catch (Exception ex) { AppLog.Swallow(ex, "FileWatch.Stop"); }
                _watcher = null;
            }
        }

        private void ArmDebounce()
        {
            lock (_lock)
            {
                if (!_disposed) _debounceTimer.Change(_debounceMs, Timeout.Infinite);
            }
        }

        public void EnqueueSyntheticEvent(string fullPath, WatcherChangeTypes changeType)
        {
            if (_disposed || string.IsNullOrEmpty(fullPath)) return;
            lock (_lock)
            {
                _pending[fullPath] = changeType;
            }
            ArmDebounce();
        }

        private void OnFsEvent(object sender, FileSystemEventArgs e)
        {
            if (e != null) EnqueueSyntheticEvent(e.FullPath, e.ChangeType);
        }

        private void OnRenamedEvent(object sender, RenamedEventArgs e)
        {
            if (e == null || _disposed) return;
            lock (_lock)
            {
                if (!string.IsNullOrEmpty(e.OldFullPath)) _pending[e.OldFullPath] = WatcherChangeTypes.Deleted;
                if (!string.IsNullOrEmpty(e.FullPath))
                {
                    _pending.Remove(e.FullPath);
                    _pending[e.FullPath] = WatcherChangeTypes.Created;
                }
            }
            ArmDebounce();
        }

        private void OnWatcherError(object sender, ErrorEventArgs e)
        {
            if (_disposed) return;
            lock (_lock) { _fullRescan = true; }
            ArmDebounce();
        }

        private void OnDebounceElapsed(object state)
        {
            if (_disposed) return;
            bool rescan;
            string[] paths = null;
            int count;
            lock (_lock)
            {
                rescan = _fullRescan;
                count = _pending.Count;
                if (OnPathsReady != null && !rescan && count <= 64)
                {
                    paths = new string[count];
                    _pending.Keys.CopyTo(paths,0);
                }
                _fullRescan = false;
                _pending.Clear();
            }
            if (!rescan && count == 0) return;
            try
            {
                if (OnPathsReady != null) OnPathsReady(paths);
                else if (_onBatchReady != null) _onBatchReady(rescan, count);
            }
            catch (Exception ex)
            {
                AppLog.Swallow(ex, "FileWatch.BatchCallback");
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
            }
            StopWatching();
            try { _debounceTimer.Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "RuntimeServices"); }
        }
    }
}
