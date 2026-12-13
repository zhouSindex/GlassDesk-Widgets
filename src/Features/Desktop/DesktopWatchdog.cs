using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace GlassDesk
{
    /// <summary>
    /// Zero-CPU single-file kernel watchdog (GlassDesk.exe --watchdog &lt;mainPid&gt;).
    /// Sleeps inside OS kernel WaitAny (no WPF loaded, no polling).
    /// Exits silently on clean shutdown; restores all hidden shortcuts in exact original order
    /// with full icon cache refresh if main GlassDesk.exe is force-killed in Task Manager or crashes.
    /// </summary>
    internal static class DesktopWatchdog
    {
        private const uint SYNCHRONIZE = 0x00100000;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        private sealed class KernelProcessWaitHandle : WaitHandle
        {
            public KernelProcessWaitHandle(IntPtr nativeHandle)
            {
                this.SafeWaitHandle = new SafeWaitHandle(nativeHandle, true);
            }
        }

        private static EventWaitHandle _cleanExitEvent;

        private static string GetEventName(int pid)
        {
            return "Local\\GlassDesk_CleanExit_" + pid.ToString(CultureInfo.InvariantCulture);
        }

        public static void EnsureStarted(bool shouldRun)
        {
            if (!shouldRun)
            {
                SignalCleanExit();
                return;
            }
            if (_cleanExitEvent != null) return;

            try
            {
                int myPid = Process.GetCurrentProcess().Id;
                _cleanExitEvent = new EventWaitHandle(false, EventResetMode.ManualReset, GetEventName(myPid));

                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = exePath;
                psi.Arguments = "--watchdog " + myPid.ToString(CultureInfo.InvariantCulture);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
        }

        public static void SignalCleanExit()
        {
            if (_cleanExitEvent != null)
            {
                try { _cleanExitEvent.Set(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                try { _cleanExitEvent.Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                _cleanExitEvent = null;
            }
        }

        public static void RunWatchdogLoop(int mainPid)
        {
            if (mainPid <= 0) return;

            IntPtr hProc = OpenProcess(SYNCHRONIZE, false, (uint)mainPid);
            if (hProc == IntPtr.Zero) return;

            EventWaitHandle cleanEvt = null;
            try
            {
                cleanEvt = new EventWaitHandle(false, EventResetMode.ManualReset, GetEventName(mainPid));
                using (KernelProcessWaitHandle procWait = new KernelProcessWaitHandle(hProc))
                {
                    hProc = IntPtr.Zero; // ownership moved to SafeWaitHandle
                    int signaled = WaitHandle.WaitAny(new WaitHandle[] { cleanEvt, procWait });
                    if (signaled == 0)
                    {
                        // Normal graceful exit or seamless auto-update restart -> do nothing!
                        return;
                    }
                }

                // Brief grace beat in case clean exit signal raced process termination
                Thread.Sleep(180);
                if (cleanEvt.WaitOne(0))
                {
                    return;
                }

                // Always restore any native Windows taskbar backup AND taskbar visibility on crash / force-kill!
                try { SystemTaskbarManager.RestoreOriginalTaskbarState(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                try { ThemeEngine.RestoreTaskbar(false, true); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }

                // Main process was force-killed (Task Manager) or crashed -> ALWAYS restore any already-collected shortcuts
                // even if the user later turned off "auto-collect new desktop shortcuts"!
                GlassDeskConfig cfg = AppDataStore.Load();
                if (cfg == null) return;

                List<DockItemConfig> restored = new List<DockItemConfig>();
                List<string> restoredPaths = new List<string>();
                if (cfg.Docks != null)
                {
                    for (int d = 0; d < cfg.Docks.Count; d++)
                    {
                        List<DockItemConfig> items = cfg.Docks[d].Items;
                        if (items == null) continue;
                        for (int i = 0; i < items.Count; i++)
                        {
                            DockItemConfig item = items[i];
                            if (item != null && item.IsFileSystem && item.RemovedFromDesktop)
                            {
                                string actualPath;
                                if (DesktopLayoutManager.RestoreShortcutFileCleanly(item, out actualPath))
                                {
                                    restored.Add(item);
                                    restoredPaths.Add(actualPath);
                                }
                            }
                        }
                    }
                }

                if (restored.Count > 0)
                {
                    AppDataStore.Save(cfg);
                    DesktopLayoutManager.RestoreDesktopLayoutStrict(restored, restoredPaths);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
            finally
            {
                if (cleanEvt != null)
                {
                    try { cleanEvt.Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                }
                if (hProc != IntPtr.Zero)
                {
                    try { CloseHandle(hProc); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                }
            }
        }
    }
}
