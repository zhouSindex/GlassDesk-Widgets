using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace GlassDesk
{
    /// <summary>
    /// Group E5: Reference-counted CompositionTarget.Rendering wrapper guaranteeing 0 frames/sec when idle.
    /// Subscribers register via Request(owner, handler) and Release(owner); when count reaches 0, WPF VSync
    /// rendering hook is unsubscribed completely.
    /// </summary>
    public static class FrameClock
    {
        private static readonly object SyncLock = new object();
        private static readonly Dictionary<object, EventHandler> Owners = new Dictionary<object, EventHandler>();
        private static bool _subscribed = false;

        public static int ActiveCount
        {
            get { lock (SyncLock) { return Owners.Count; } }
        }

        public static bool IsSubscribed
        {
            get { lock (SyncLock) { return _subscribed; } }
        }

        public static void Request(object owner, EventHandler onRender)
        {
            if (owner == null || onRender == null) return;
            bool needHook = false;
            lock (SyncLock)
            {
                Owners[owner] = onRender;
                if (!_subscribed)
                {
                    _subscribed = true;
                    needHook = true;
                }
            }
            if (needHook)
            {
                try { CompositionTarget.Rendering += OnCompositionRendering; }
                catch (Exception ex) { AppLog.Swallow(ex, "FrameClock.Subscribe"); }
            }
        }

        public static void Release(object owner)
        {
            if (owner == null) return;
            bool needUnhook = false;
            lock (SyncLock)
            {
                Owners.Remove(owner);
                if (Owners.Count == 0 && _subscribed)
                {
                    _subscribed = false;
                    needUnhook = true;
                }
            }
            if (needUnhook)
            {
                try { CompositionTarget.Rendering -= OnCompositionRendering; }
                catch (Exception ex) { AppLog.Swallow(ex, "FrameClock.Unsubscribe"); }
            }
        }

        private static void OnCompositionRendering(object sender, EventArgs e)
        {
            EventHandler[] snapshot;
            lock (SyncLock)
            {
                if (Owners.Count == 0) return;
                snapshot = new EventHandler[Owners.Count];
                Owners.Values.CopyTo(snapshot, 0);
            }
            for (int i = 0; i < snapshot.Length; i++)
            {
                try { snapshot[i](sender, e); }
                catch (Exception ex) { AppLog.Swallow(ex, "FrameClock.Tick"); }
            }
        }
    }

    /// <summary>
    /// Group E5: Single DispatcherTimer priority scheduler replacing scattered background polling timers,
    /// plus exact 06:00 / 18:00 day-night transition alarm math.
    /// </summary>
    public static class AppScheduler
    {
        private sealed class ScheduledTask
        {
            public string Key;
            public DateTime DueUtc;
            public Action Callback;
        }

        private static readonly object SyncLock = new object();
        private static readonly Dictionary<string, ScheduledTask> Tasks = new Dictionary<string, ScheduledTask>(StringComparer.OrdinalIgnoreCase);
        private static DispatcherTimer _timer;

        public static int PendingCount
        {
            get { lock (SyncLock) { return Tasks.Count; } }
        }

        /// <summary>
        /// Computes exact wall-clock delay until the next 06:00 (Day) or 18:00 (Night) boundary (+2s safety buffer).
        /// </summary>
        public static TimeSpan ComputeNextDayNightDelay(DateTime nowLocal)
        {
            DateTime today6  = new DateTime(nowLocal.Year, nowLocal.Month, nowLocal.Day, 6, 0, 2);
            DateTime today18 = new DateTime(nowLocal.Year, nowLocal.Month, nowLocal.Day, 18, 0, 2);
            DateTime next;
            if (nowLocal < today6) next = today6;
            else if (nowLocal < today18) next = today18;
            else next = today6.AddDays(1);
            TimeSpan span = next - nowLocal;
            if (span.TotalSeconds < 2.0) span = TimeSpan.FromSeconds(2.0);
            return span;
        }

        public static void ScheduleOnce(string key, TimeSpan delay, Action callback)
        {
            if (string.IsNullOrEmpty(key) || callback == null) return;
            if (delay < TimeSpan.FromMilliseconds(50)) delay = TimeSpan.FromMilliseconds(50);
            lock (SyncLock)
            {
                Tasks[key] = new ScheduledTask
                {
                    Key = key,
                    DueUtc = DateTime.UtcNow.Add(delay),
                    Callback = callback
                };
            }
            RearmOnDispatcher();
        }

        public static void Cancel(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            lock (SyncLock)
            {
                Tasks.Remove(key);
            }
            RearmOnDispatcher();
        }

        public static void CancelAll()
        {
            lock (SyncLock)
            {
                Tasks.Clear();
            }
            if (_timer != null)
            {
                try { _timer.Stop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "RuntimeServices"); }
            }
        }

        private static void RearmOnDispatcher()
        {
            Application app = Application.Current;
            if (app == null || app.Dispatcher == null) return;
            app.Dispatcher.BeginInvoke(new Action(RearmInternal), DispatcherPriority.Background);
        }

        private static void RearmInternal()
        {
            if (_timer == null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Background);
                _timer.Tick += OnTimerTick;
            }
            DateTime nextDue = DateTime.MaxValue;
            lock (SyncLock)
            {
                foreach (ScheduledTask t in Tasks.Values)
                {
                    if (t.DueUtc < nextDue) nextDue = t.DueUtc;
                }
            }
            if (nextDue == DateTime.MaxValue)
            {
                _timer.Stop();
                return;
            }
            TimeSpan wait = nextDue - DateTime.UtcNow;
            if (wait.TotalMilliseconds < 30.0) wait = TimeSpan.FromMilliseconds(30.0);
            if (wait.TotalHours > 12.0) wait = TimeSpan.FromHours(12.0); // safe upper slice for clock adjustments
            _timer.Stop();
            _timer.Interval = wait;
            _timer.Start();
        }

        private static void OnTimerTick(object sender, EventArgs e)
        {
            List<Action> due = new List<Action>();
            DateTime now = DateTime.UtcNow;
            lock (SyncLock)
            {
                List<string> remove = new List<string>();
                foreach (KeyValuePair<string, ScheduledTask> kv in Tasks)
                {
                    if (kv.Value.DueUtc <= now.AddMilliseconds(40))
                    {
                        due.Add(kv.Value.Callback);
                        remove.Add(kv.Key);
                    }
                }
                for (int i = 0; i < remove.Count; i++) Tasks.Remove(remove[i]);
            }
            for (int i = 0; i < due.Count; i++)
            {
                try { due[i](); }
                catch (Exception ex) { AppLog.Swallow(ex, "AppScheduler.Callback"); }
            }
            RearmInternal();
        }
    }

    /// <summary>
    /// Group E3: Queries Windows Shell user notification state (SHQueryUserNotificationState)
    /// to automatically suppress Easter eggs and sounds during fullscreen games, D3D apps, or presentations.
    /// </summary>
    public static class ShellNotificationGuard
    {
        private const int QUNS_NOT_PRESENT = 1;
        private const int QUNS_BUSY = 2;
        private const int QUNS_RUNNING_D3D_FULL_SCREEN = 3;
        private const int QUNS_PRESENTATION_MODE = 4;

        [DllImport("shell32.dll")]
        private static extern int SHQueryUserNotificationState(out int pquns);

        public static bool IsUserBusyOrFullscreen()
        {
            try
            {
                int state;
                int hr = SHQueryUserNotificationState(out state);
                if (hr == 0)
                {
                    if (state == QUNS_BUSY || state == QUNS_RUNNING_D3D_FULL_SCREEN || state == QUNS_PRESENTATION_MODE || state == QUNS_NOT_PRESENT)
                        return true;
                }
            }
            catch (Exception ex)
            {
                AppLog.Swallow(ex, "ShellGuard.QUNS");
            }
            return RenderPerformance.AvoidFullscreenFocus && NativeMethods.IsAnyMonitorOccupiedByFullscreenApp();
        }
    }

    /// <summary>
    /// Group E4: Per-monitor relative position persistence, 12 DIP edge/centerline magnetic snap,
    /// Windows auto-hide taskbar clearance (+8 DIP), and portable-safe HKCU Run path self-repair.
    /// </summary>
    public static class DisplayPositionHelper
    {
        public const double SnapThresholdDip = 12.0;
        public const double AutoHideTaskbarLiftDip = 8.0;

        private const uint ABM_GETSTATE = 0x00000004;
        private const uint ABS_AUTOHIDE = 0x00000001;

        [StructLayout(LayoutKind.Sequential)]
        private struct APPBAR_RECT
        {
            public int left, top, right, bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct APPBARDATA
        {
            public int cbSize;
            public IntPtr hWnd;
            public uint uCallbackMessage;
            public uint uEdge;
            public APPBAR_RECT rc;
            public int lParam;
        }

        [DllImport("shell32.dll")]
        private static extern IntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

        public static bool IsTaskbarAutoHideEnabled()
        {
            try
            {
                APPBARDATA abd = new APPBARDATA();
                abd.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                uint st = (uint)SHAppBarMessage(ABM_GETSTATE, ref abd).ToInt64();
                return (st & ABS_AUTOHIDE) != 0;
            }
            catch
            {
                return false;
            }
        }

        public static void ComputeRelativePosition(double left, double top, double winW, double winH, Rect workArea, out double relX, out double relY)
        {
            double spanX = Math.Max(1.0, workArea.Width - winW);
            double spanY = Math.Max(1.0, workArea.Height - winH);
            relX = Math.Max(0.0, Math.Min(1.0, (left - workArea.Left) / spanX));
            relY = Math.Max(0.0, Math.Min(1.0, (top - workArea.Top) / spanY));
        }

        public static void RestoreFromRelative(double relX, double relY, double winW, double winH, Rect workArea, out double left, out double top)
        {
            double rx = Math.Max(0.0, Math.Min(1.0, relX));
            double ry = Math.Max(0.0, Math.Min(1.0, relY));
            double spanX = Math.Max(0.0, workArea.Width - winW);
            double spanY = Math.Max(0.0, workArea.Height - winH);
            left = Math.Round(workArea.Left + rx * spanX);
            top = Math.Round(workArea.Top + ry * spanY);
        }

        public static void SnapToWorkAreaEdges(
            double left, double top, double winW, double winH,
            Rect workArea, bool bypassShift, bool taskbarAutoHide,
            out double snappedLeft, out double snappedTop)
        {
            snappedLeft = left;
            snappedTop = top;
            double bottomLimit = workArea.Bottom - (taskbarAutoHide ? AutoHideTaskbarLiftDip : 0.0);

            if (!bypassShift)
            {
                double centerTargetX = workArea.Left + (workArea.Width - winW) * 0.5;
                if (Math.Abs(left - workArea.Left) <= SnapThresholdDip) snappedLeft = workArea.Left;
                else if (Math.Abs((left + winW) - workArea.Right) <= SnapThresholdDip) snappedLeft = workArea.Right - winW;
                else if (Math.Abs(left - centerTargetX) <= SnapThresholdDip) snappedLeft = Math.Round(centerTargetX);

                double centerTargetY = workArea.Top + (workArea.Height - winH) * 0.5;
                if (Math.Abs(top - workArea.Top) <= SnapThresholdDip) snappedTop = workArea.Top;
                else if (Math.Abs((top + winH) - bottomLimit) <= SnapThresholdDip) snappedTop = bottomLimit - winH;
                else if (Math.Abs(top - centerTargetY) <= SnapThresholdDip) snappedTop = Math.Round(centerTargetY);
            }

            if (taskbarAutoHide && (snappedTop + winH) > bottomLimit)
            {
                snappedTop = Math.Max(workArea.Top, bottomLimit - winH);
            }
        }

        public static string GetMonitorDeviceNameForRect(double leftDip, double topDip, double widthDip, double heightDip, Visual refVisual)
        {
            try
            {
                double dpiX, dpiY;
                NativeMethods.GetVisualDpiScale(refVisual, out dpiX, out dpiY);
                System.Drawing.Point centerPx = new System.Drawing.Point(
                    (int)Math.Round((leftDip + widthDip * 0.5) * dpiX),
                    (int)Math.Round((topDip + heightDip * 0.5) * dpiY));
                Forms.Screen scr = Forms.Screen.FromPoint(centerPx);
                return scr != null ? (scr.DeviceName ?? "") : "";
            }
            catch
            {
                return "";
            }
        }

        public static Rect GetWorkAreaForRectDip(double leftDip, double topDip, double widthDip, double heightDip, Visual refVisual)
        {
            List<Rect> areas = NativeMethods.GetAllScreenWorkAreasDip(refVisual);
            Rect best = NativeMethods.GetPrimaryWorkAreaDip(refVisual);
            double cx = leftDip + widthDip * 0.5;
            double cy = topDip + heightDip * 0.5;
            for (int i = 0; i < areas.Count; i++)
            {
                if (areas[i].Contains(cx, cy)) return areas[i];
            }
            return best;
        }

        /// <summary>
        /// Computes a comfortable screen-proportional Conveyor scale percentage [75..135] (step 5%)
        /// from the logical work-area size of the monitor hosting the conveyor (1040 DIP height -> 100%).
        /// </summary>
        public static int ComputeAdaptiveDockScalePercent(Rect workArea)
        {
            double w = workArea.Width > 100.0 ? workArea.Width : 1920.0;
            double h = workArea.Height > 100.0 ? workArea.Height : 1040.0;
            double effectiveH = Math.Min(h, w * 0.5625);
            double raw = 100.0 * Math.Pow(Math.Max(540.0, effectiveH) / 1040.0, 0.55);
            int snapped = ((int)Math.Round(raw / 5.0)) * 5;
            return Math.Max(75, Math.Min(135, snapped));
        }

        /// <summary>
        /// Repairs stale HKCU\...\Run\GlassDesk path when portable exe is moved to a new directory.
        /// Never creates a startup entry if user has startup disabled!
        /// </summary>
        public static bool EnsureAutostartRegistryPathUpToDate(string currentExePath)
        {
            if (string.IsNullOrEmpty(currentExePath)) return false;
            try
            {
                using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (rk == null) return false;
                    string existing = rk.GetValue("GlassDesk") as string;
                    if (string.IsNullOrEmpty(existing)) return false;
                    string desired = "\"" + currentExePath + "\" --autostart";
                    if (!string.Equals(existing.Trim(), desired, StringComparison.OrdinalIgnoreCase))
                    {
                        rk.SetValue("GlassDesk", desired);
                        AppLog.Info("Startup.Repair", "Updated stale autostart path to current executable.");
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("Startup.Repair", "Failed to verify/repair autostart registry value", ex);
            }
            return false;
        }
    }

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
                _watcher.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite;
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

        public void EnqueueSyntheticEvent(string fullPath, WatcherChangeTypes changeType)
        {
            if (_disposed || string.IsNullOrEmpty(fullPath)) return;
            lock (_lock)
            {
                _pending[fullPath] = changeType;
            }
            _debounceTimer.Change(_debounceMs, Timeout.Infinite);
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
                if (!string.IsNullOrEmpty(e.FullPath)) _pending[e.FullPath] = WatcherChangeTypes.Created;
            }
            _debounceTimer.Change(_debounceMs, Timeout.Infinite);
        }

        private void OnWatcherError(object sender, ErrorEventArgs e)
        {
            if (_disposed) return;
            lock (_lock) { _fullRescan = true; }
            _debounceTimer.Change(_debounceMs, Timeout.Infinite);
        }

        private void OnDebounceElapsed(object state)
        {
            if (_disposed) return;
            bool rescan;
            int count;
            lock (_lock)
            {
                rescan = _fullRescan;
                count = _pending.Count;
                _fullRescan = false;
                _pending.Clear();
            }
            if (!rescan && count == 0) return;
            try
            {
                if (_onBatchReady != null) _onBatchReady(rescan, count);
            }
            catch (Exception ex)
            {
                AppLog.Swallow(ex, "FileWatch.BatchCallback");
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            StopWatching();
            try { _debounceTimer.Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "RuntimeServices"); }
        }
    }
}
