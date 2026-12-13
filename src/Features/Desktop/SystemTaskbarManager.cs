using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace GlassDesk
{
    [DataContract]
    internal sealed class TaskbarVisibilityBackup
    {
        [DataMember]
        public bool OriginalAutoHide { get; set; }

        [DataMember]
        public string ActiveMode { get; set; }
    }

    /// <summary>
    /// Manages Windows system taskbar visibility across primary and secondary displays:
    /// - "keep"     : restores backed-up Windows native state & ensures all taskbars are visible.
    /// - "autohide" : backs up original state, then enables native Windows auto-hide (hover bottom to reveal).
    /// - "hide"     : backs up original state, then hides Shell_TrayWnd + all Shell_SecondaryTrayWnd windows.
    ///
    /// Protected by 4 independent recovery layers:
    /// 1) Global emergency hotkey Ctrl+Alt+T
    /// 2) Normal exit & uninstall hooks
    /// 3) Zero-CPU DesktopWatchdog on crash / Task Manager kill
    /// 4) Startup orphan backup check
    /// </summary>
    public static class SystemTaskbarManager
    {
        public const string ModeKeep     = "keep";
        public const string ModeAutoHide = "autohide";
        public const string ModeHide     = "hide";

        private const uint ABM_GETSTATE = 0x00000004;
        private const uint ABM_SETSTATE = 0x0000000A;
        private const int  ABS_AUTOHIDE = 0x00000001;
        private const int  SW_HIDE      = 0;
        private const int  SW_SHOW      = 5;
        private const int  SW_SHOWNA    = 8;

        private const int  WM_HOTKEY    = 0x0312;
        private const uint MOD_ALT      = 0x0001;
        private const uint MOD_CONTROL  = 0x0002;
        private const uint MOD_NOREPEAT = 0x4000;
        private const uint VK_T         = 0x54;
        private const int  HotkeyIdRestoreTaskbar = 0x4744; // "GD"

        [StructLayout(LayoutKind.Sequential)]
        private struct TB_RECT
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
            public TB_RECT rc;
            public IntPtr lParam;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("shell32.dll")]
        private static extern IntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private static string _appliedMode = ModeKeep;
        private static HwndSource _hotkeySource;
        private static Action _onEmergencyRestoreHotkey;

        public static string BackupFilePath
        {
            get { return Path.Combine(AppDataStore.DataDir, "taskbar_vis_backup.json"); }
        }

        public static string CurrentAppliedMode
        {
            get { return _appliedMode; }
        }

        public static bool IsTaskbarModifiedOrBackedUp
        {
            get
            {
                return !string.Equals(_appliedMode, ModeKeep, StringComparison.OrdinalIgnoreCase)
                    || File.Exists(BackupFilePath);
            }
        }

        public static string NormalizeMode(string mode)
        {
            if (string.IsNullOrEmpty(mode)) return ModeKeep;
            string m = mode.Trim().ToLowerInvariant();
            if (m == ModeAutoHide || m == "auto_hide" || m == "auto") return ModeAutoHide;
            if (m == ModeHide || m == "off" || m == "close" || m == "closed") return ModeHide;
            return ModeKeep;
        }

        private static List<IntPtr> FindAllTaskbarWindows()
        {
            List<IntPtr> list = new List<IntPtr>();
            IntPtr main = FindWindow("Shell_TrayWnd", null);
            if (main != IntPtr.Zero) list.Add(main);

            // Also find all secondary-monitor taskbars + Win11 start button auxiliary windows if present
            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                try
                {
                    StringBuilder sb = new StringBuilder(64);
                    if (GetClassName(hWnd, sb, sb.Capacity) > 0)
                    {
                        string cls = sb.ToString();
                        if (string.Equals(cls, "Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase))
                        {
                            if (!list.Contains(hWnd)) list.Add(hWnd);
                        }
                    }
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemTaskbarManager"); }
                return true;
            }, IntPtr.Zero);
            return list;
        }

        private static bool QueryNativeAutoHide()
        {
            try
            {
                APPBARDATA abd = new APPBARDATA();
                abd.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                uint st = (uint)SHAppBarMessage(ABM_GETSTATE, ref abd).ToInt64();
                return (st & ABS_AUTOHIDE) != 0;
            }
            catch (Exception ex)
            {
                AppLog.Warn("TaskbarVis.Query", "Failed to query ABM_GETSTATE", ex);
                return false;
            }
        }

        private static void SetNativeAutoHide(bool enable)
        {
            try
            {
                APPBARDATA abd = new APPBARDATA();
                abd.cbSize = Marshal.SizeOf(typeof(APPBARDATA));
                abd.hWnd = FindWindow("Shell_TrayWnd", null);
                abd.lParam = new IntPtr(enable ? ABS_AUTOHIDE : 0);
                SHAppBarMessage(ABM_SETSTATE, ref abd);
            }
            catch (Exception ex)
            {
                AppLog.Warn("TaskbarVis.AutoHide", "Failed to set ABM_SETSTATE=" + enable, ex);
            }
        }

        private static void EnsureBackupSaved(string targetMode)
        {
            try
            {
                if (File.Exists(BackupFilePath))
                {
                    // Update ActiveMode only, NEVER overwrite OriginalAutoHide once captured!
                    TaskbarVisibilityBackup existing = ReadBackup();
                    if (existing != null)
                    {
                        existing.ActiveMode = targetMode;
                        WriteBackupAtomic(existing);
                        return;
                    }
                }
                TaskbarVisibilityBackup bak = new TaskbarVisibilityBackup
                {
                    OriginalAutoHide = QueryNativeAutoHide(),
                    ActiveMode = targetMode
                };
                WriteBackupAtomic(bak);
            }
            catch (Exception ex)
            {
                AppLog.Warn("TaskbarVis.Backup", "Failed to write taskbar visibility backup", ex);
            }
        }

        private static TaskbarVisibilityBackup ReadBackup()
        {
            try
            {
                if (!File.Exists(BackupFilePath)) return null;
                byte[] bytes = File.ReadAllBytes(BackupFilePath);
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(TaskbarVisibilityBackup));
                    return ser.ReadObject(ms) as TaskbarVisibilityBackup;
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("TaskbarVis.ReadBackup", "Failed to read taskbar visibility backup", ex);
                return null;
            }
        }

        private static void WriteBackupAtomic(TaskbarVisibilityBackup bak)
        {
            try
            {
                byte[] bytes;
                using (MemoryStream ms = new MemoryStream())
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(TaskbarVisibilityBackup));
                    ser.WriteObject(ms, bak);
                    bytes = ms.ToArray();
                }
                string err;
                AppDataStore.WriteFileAtomicWithReplace(BackupFilePath, bytes, BackupFilePath + ".bak", out err);
            }
            catch (Exception ex)
            {
                AppLog.Warn("TaskbarVis.WriteBackup", "Atomic backup write failed", ex);
            }
        }

        private static void DeleteBackupFiles()
        {
            try { if (File.Exists(BackupFilePath)) File.Delete(BackupFilePath); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemTaskbarManager"); }
            try { if (File.Exists(BackupFilePath + ".bak")) File.Delete(BackupFilePath + ".bak"); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemTaskbarManager"); }
        }

        /// <summary>
        /// Applies the desired Windows system taskbar mode ("keep" | "autohide" | "hide").
        /// </summary>
        public static void ApplyMode(string mode)
        {
            string norm = NormalizeMode(mode);
            if (norm == ModeKeep)
            {
                RestoreOriginalTaskbarState();
                return;
            }

            EnsureBackupSaved(norm);
            _appliedMode = norm;

            List<IntPtr> bars = FindAllTaskbarWindows();
            if (norm == ModeAutoHide)
            {
                // Ensure taskbar windows are visible first, then turn on native Windows auto-hide
                for (int i = 0; i < bars.Count; i++)
                {
                    try { ShowWindow(bars[i], SW_SHOWNA); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemTaskbarManager"); }
                }
                SetNativeAutoHide(true);
            }
            else if (norm == ModeHide)
            {
                // Hide primary & all secondary taskbars completely (enable auto-hide too so work-area expands smoothly!)
                SetNativeAutoHide(true);
                for (int i = 0; i < bars.Count; i++)
                {
                    try { ShowWindow(bars[i], SW_HIDE); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemTaskbarManager"); }
                }
            }
        }

        /// <summary>
        /// Re-enforces hidden state if Explorer re-created or re-showed a taskbar window while in "hide" mode.
        /// </summary>
        public static void EnforceHiddenGuardIfNeeded()
        {
            if (!string.Equals(_appliedMode, ModeHide, StringComparison.OrdinalIgnoreCase)) return;
            List<IntPtr> bars = FindAllTaskbarWindows();
            for (int i = 0; i < bars.Count; i++)
            {
                try
                {
                    if (IsWindowVisible(bars[i])) ShowWindow(bars[i], SW_HIDE);
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemTaskbarManager"); }
            }
        }

        /// <summary>
        /// Unconditionally restores all Windows taskbar windows (primary + secondary) and original auto-hide state.
        /// Safe to call from main process, exit handler, uninstall wizard, and DesktopWatchdog!
        /// </summary>
        public static void RestoreOriginalTaskbarState()
        {
            _appliedMode = ModeKeep;
            TaskbarVisibilityBackup bak = ReadBackup();

            // Always show every taskbar window unconditionally first!
            List<IntPtr> bars = FindAllTaskbarWindows();
            for (int i = 0; i < bars.Count; i++)
            {
                try { ShowWindow(bars[i], SW_SHOW); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemTaskbarManager"); }
            }

            if (bak != null)
            {
                SetNativeAutoHide(bak.OriginalAutoHide);
                DeleteBackupFiles();
            }
        }

        // ==================== Global Emergency Hotkey: Ctrl+Alt+T ====================
        public static void RegisterEmergencyRestoreHotkey(Action onRestore)
        {
            _onEmergencyRestoreHotkey = onRestore;
            if (_hotkeySource != null) return;
            try
            {
                HwndSourceParameters p = new HwndSourceParameters("GlassDesk_HotkeySink")
                {
                    Width = 0,
                    Height = 0,
                    PositionX = -32000,
                    PositionY = -32000,
                    WindowStyle = 0
                };
                _hotkeySource = new HwndSource(p);
                _hotkeySource.AddHook(HotkeyWndProc);
                RegisterHotKey(_hotkeySource.Handle, HotkeyIdRestoreTaskbar, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, VK_T);
            }
            catch (Exception ex)
            {
                AppLog.Warn("TaskbarVis.Hotkey", "Could not register Ctrl+Alt+T hotkey", ex);
            }
        }

        public static void UnregisterEmergencyRestoreHotkey()
        {
            if (_hotkeySource != null)
            {
                try { UnregisterHotKey(_hotkeySource.Handle, HotkeyIdRestoreTaskbar); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemTaskbarManager"); }
                try { _hotkeySource.RemoveHook(HotkeyWndProc); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemTaskbarManager"); }
                try { _hotkeySource.Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemTaskbarManager"); }
                _hotkeySource = null;
            }
            _onEmergencyRestoreHotkey = null;
        }

        private static IntPtr HotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyIdRestoreTaskbar)
            {
                handled = true;
                try
                {
                    RestoreOriginalTaskbarState();
                    if (_onEmergencyRestoreHotkey != null) _onEmergencyRestoreHotkey();
                }
                catch (Exception ex)
                {
                    AppLog.Warn("TaskbarVis.HotkeyInvoke", "Error running emergency taskbar restore", ex);
                }
            }
            return IntPtr.Zero;
        }
    }
}
