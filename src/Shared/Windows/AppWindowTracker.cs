using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace GlassDesk
{
    public sealed class TrackedAppWindow
    {
        public IntPtr Hwnd { get; set; }
        public int Pid { get; set; }
        public string Title { get; set; }
        public string ExePath { get; set; }
        public string ProcessName { get; set; }
        public bool IsMinimized { get; set; }
        public bool IsForeground { get; set; }
        public Rect BoundsPx { get; set; }
    }

    internal sealed class ShortcutMatchKey
    {
        public string ShortcutPath;
        public string ResolvedTargetPath;
        public bool HasArguments;
        public string DisplayName;
    }

    /// <summary>
    /// Tracks external application windows matching Conveyor shortcuts:
    /// - Lightweight foreground WinEvent hook (skips GlassDesk's own PID so clicking Conveyor never masks active app)
    /// - Single-pass EnumWindows snapshot for zero-lag running indicator dots & multi-window picker
    /// - Smart .lnk / Squirrel / Electron / UWP / multi-process app matcher
    /// - PrintWindow + BitBlt window capture with LRU screenshot cache for seamless Genie suction/pop-out
    /// </summary>
    public static class AppWindowTracker
    {
        private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        private const uint WINEVENT_OUTOFCONTEXT   = 0x0000;
        private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

        private const int  GWL_EXSTYLE             = -20;
        private const long WS_EX_TOOLWINDOW        = 0x00000080L;
        private const long WS_EX_APPWINDOW         = 0x00040000L;
        private const uint GW_OWNER                = 4;
        private const int  DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const int  DWMWA_CLOAKED           = 14;
        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
        private const uint PW_RENDERFULLCONTENT    = 0x00000002;
        private const int  SW_SHOWMINIMIZED        = 2;
        private const int  SW_MINIMIZE             = 6;
        private const int  SW_RESTORE              = 9;
        private const uint WPF_RESTORETOMAXIMIZED  = 0x0002;
        private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;

        private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct WIN_RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WIN_POINT
        {
            public int X, Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPLACEMENT
        {
            public int length;
            public uint flags;
            public int showCmd;
            public WIN_POINT ptMinPosition;
            public WIN_POINT ptMaxPosition;
            public WIN_RECT rcNormalPosition;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public WIN_RECT rcMonitor;
            public WIN_RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsZoomed(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out WIN_RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [DllImport("user32.dll")]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromRect(ref WIN_RECT lprc, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out WIN_RECT pvAttribute, int cbAttribute);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr hProcess, uint dwFlags, StringBuilder lpExeName, ref uint lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        private static readonly int OwnPid = GetOwnPidSafe();
        private static WinEventDelegate _winEventProc;
        private static IntPtr _winEventHook = IntPtr.Zero;
        private static readonly ForegroundState _foreground = new ForegroundState();

        // Retain the previous application across a click into the dock, but not
        // across a click on the shell. HWND values can be reused after exit.
        internal sealed class ForegroundState
        {
            internal IntPtr Hwnd { get; private set; }
            private uint _pid;

            internal void Observe(IntPtr hwnd, uint pid, string cls)
            {
                if (hwnd == IntPtr.Zero || pid == 0 || (int)pid == OwnPid ||
                    string.Equals(cls, "Shell_TrayWnd", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cls, "Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cls, "Progman", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cls, "WorkerW", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(cls, "NotifyIconOverflowWindow", StringComparison.OrdinalIgnoreCase))
                {
                    Clear();
                    return;
                }
                Hwnd = hwnd;
                _pid = pid;
            }

            internal IntPtr ForDock(uint owner, bool visibleAndRestored)
            {
                if (owner != _pid || !visibleAndRestored) Clear();
                return Hwnd;
            }

            internal void Clear() { Hwnd = IntPtr.Zero; _pid = 0; }
        }

        private static readonly object _cacheLock = new object();
        private static readonly Dictionary<string, ShortcutMatchKey> _shortcutCache =
            new Dictionary<string, ShortcutMatchKey>(StringComparer.OrdinalIgnoreCase);

        private static readonly object _bmpCacheLock = new object();
        private static readonly Dictionary<long, BitmapSource> _capturedSnapshots = new Dictionary<long, BitmapSource>();
        private static readonly List<long> _capturedOrder = new List<long>();
        private const int MaxCachedSnapshots = 10;
        private const long ThumbnailBudget = 10 * 1024 * 1024;
        private static long _captureBytes;
        private static long Cost(BitmapSource bmp)
        {
            return (long)bmp.PixelHeight * bmp.PixelWidth * Math.Max(4, (bmp.Format.BitsPerPixel + 7)/8);
        }

        // Generic host executables that should NOT match unrelated shortcuts by exe name alone
        private static readonly HashSet<string> GenericHostExes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer.exe", "cmd.exe", "powershell.exe", "pwsh.exe", "conhost.exe",
            "javaw.exe", "java.exe", "python.exe", "pythonw.exe", "wscript.exe", "cscript.exe",
            "rundll32.exe", "mmc.exe", "msiexec.exe", "applicationframehost.exe", "wwahost.exe",
            "update.exe", "squirrel.exe", "launcher.exe", "start.exe"
        };

        // Generic directories that contain many unrelated apps (never match solely by folder)
        private static readonly HashSet<string> GenericFolderNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "windows", "system32", "syswow64", "program files", "program files (x86)",
            "programs", "desktop", "downloads", "documents", "users", "appdata", "local", "roaming",
            "bin", "common files", "microsoft", "application", "app"
        };

        private static int GetOwnPidSafe()
        {
            try { return Process.GetCurrentProcess().Id; }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); return -1; }
        }

        public static IntPtr LastExternalForegroundHwnd
        {
            get { return _foreground.Hwnd; }
        }

        public static void StartForegroundHook()
        {
            if (_winEventHook != IntPtr.Zero) return;
            try
            {
                ObserveForeground(GetForegroundWindow());
                _winEventProc = new WinEventDelegate(OnWinEventForeground);
                _winEventHook = SetWinEventHook(
                    EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND,
                    IntPtr.Zero, _winEventProc, 0, 0,
                    WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            }
            catch (Exception ex)
            {
                AppLog.Warn("AppWindowTracker.Hook", "Failed to install EVENT_SYSTEM_FOREGROUND hook", ex);
            }
        }

        public static void StopForegroundHook()
        {
            if (_winEventHook != IntPtr.Zero)
            {
                try { UnhookWinEvent(_winEventHook); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); }
                _winEventHook = IntPtr.Zero;
            }
            _winEventProc = null;
            _foreground.Clear();
        }

        private static void OnWinEventForeground(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            if (eventType == EVENT_SYSTEM_FOREGROUND) ObserveForeground(hwnd);
        }

        private static uint OwnerOf(IntPtr hwnd)
        {
            uint pid;
            return hwnd != IntPtr.Zero && GetWindowThreadProcessId(hwnd, out pid) != 0 ? pid : 0;
        }

        private static void ObserveForeground(IntPtr hwnd)
        {
            uint pid = OwnerOf(hwnd);
            _foreground.Observe(hwnd, pid, pid == 0 ? null : GetWindowClassNameSafe(hwnd));
        }

        internal static bool IsCurrentWindow(TrackedAppWindow win)
        {
            return win != null && win.Pid > 0 && OwnerOf(win.Hwnd) == (uint)win.Pid
                && IsWindowVisible(win.Hwnd);
        }

        // A vanished popup or tray window is not proof that its application exited.
        internal static bool OwnerExited(TrackedAppWindow win)
        {
            if (win == null || win.Pid <= 0) return false;
            try
            {
                using (Process owner = Process.GetProcessById(win.Pid)) return owner.HasExited;
            }
            catch (ArgumentException) { return true; } // PID no longer exists.
            catch (Exception ex)
            {
                AppLog.Swallow(ex, "AppWindowTracker.OwnerExited");
                return false;
            }
        }

        /// <summary>
        /// Returns the active external foreground HWND. If GlassDesk itself currently holds focus
        /// (because the user just clicked a Conveyor icon), returns the last external foreground HWND!
        /// </summary>
        public static IntPtr GetEffectiveForegroundHwnd()
        {
            IntPtr cur = GetForegroundWindow();
            uint pid = OwnerOf(cur);
            if ((int)pid != OwnPid)
            {
                _foreground.Observe(cur, pid, pid == 0 ? null : GetWindowClassNameSafe(cur));
                return _foreground.Hwnd;
            }
            IntPtr previous = _foreground.Hwnd;
            return _foreground.ForDock(OwnerOf(previous),
                previous != IntPtr.Zero && IsWindowVisible(previous) && !IsIconic(previous));
        }

        public static void ClearLastForegroundIfMatches(IntPtr hwnd)
        {
            if (hwnd != IntPtr.Zero && _foreground.Hwnd == hwnd) _foreground.Clear();
        }

        private static string GetWindowClassNameSafe(IntPtr hwnd)
        {
            try
            {
                StringBuilder sb = new StringBuilder(128);
                int n = GetClassName(hwnd, sb, sb.Capacity);
                return n > 0 ? sb.ToString() : "";
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); return ""; }
        }

        private static string GetProcessExePathSafe(uint pid)
        {
            IntPtr hProc = IntPtr.Zero;
            try
            {
                hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
                if (hProc != IntPtr.Zero)
                {
                    StringBuilder sb = new StringBuilder(1024);
                    uint size = (uint)sb.Capacity;
                    if (QueryFullProcessImageName(hProc, 0, sb, ref size) && size > 0)
                    {
                        return sb.ToString();
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); }
            finally
            {
                if (hProc != IntPtr.Zero)
                {
                    try { CloseHandle(hProc); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); }
                }
            }
            return "";
        }

        private static string GetProcessNameSafe(uint pid, string exePath)
        {
            if (!string.IsNullOrEmpty(exePath))
            {
                try { return Path.GetFileNameWithoutExtension(exePath) ?? ""; }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); }
            }
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    return p.ProcessName ?? "";
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); return ""; }
        }

        internal static string NameForTitledWindow(uint pid)
        {
            if (pid == 0) return "";
            return GetProcessNameSafe(pid, GetProcessExePathSafe(pid));
        }

        private static bool IsWindowCloaked(IntPtr hwnd)
        {
            try
            {
                int cloaked = 0;
                int hr = DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out cloaked, Marshal.SizeOf(typeof(int)));
                return (hr == 0 && cloaked != 0);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); return false; }
        }

        /// <summary>
        /// Single-pass EnumWindows snapshot of all visible/minimized top-level external application windows.
        /// </summary>
        public static List<TrackedAppWindow> TakeRunningWindowSnapshot()
        {
            List<TrackedAppWindow> result = new List<TrackedAppWindow>();
            IntPtr effectiveFg = GetEffectiveForegroundHwnd();
            Dictionary<uint, string> pidPathCache = new Dictionary<uint, string>();

            EnumWindows(delegate(IntPtr hwnd, IntPtr lParam)
            {
                try
                {
                    if (!IsWindowVisible(hwnd)) return true;

                    uint pid;
                    GetWindowThreadProcessId(hwnd, out pid);
                    if (pid == 0 || (int)pid == OwnPid) return true;

                    long exStyle = GetWindowLongPtr64(hwnd, GWL_EXSTYLE).ToInt64();
                    bool isAppWin = (exStyle & WS_EX_APPWINDOW) != 0;
                    if (!isAppWin)
                    {
                        if ((exStyle & WS_EX_TOOLWINDOW) != 0) return true;
                        if (GetWindow(hwnd, GW_OWNER) != IntPtr.Zero) return true;
                    }

                    int textLen = GetWindowTextLength(hwnd);
                    if (textLen <= 0) return true;

                    if (IsWindowCloaked(hwnd)) return true;

                    string cls = GetWindowClassNameSafe(hwnd);
                    if (string.Equals(cls, "Progman", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(cls, "WorkerW", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(cls, "Shell_TrayWnd", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(cls, "Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    bool iconic = IsIconic(hwnd);
                    Rect boundsPx = GetWindowTargetBoundsPx(hwnd);
                    if (!iconic && (boundsPx.Width < 36.0 || boundsPx.Height < 28.0)) return true;

                    StringBuilder titleSb = new StringBuilder(Math.Min(textLen + 2, 260));
                    GetWindowText(hwnd, titleSb, titleSb.Capacity);
                    string title = titleSb.ToString().Trim();
                    if (string.IsNullOrEmpty(title)) return true;

                    string exePath;
                    if (!pidPathCache.TryGetValue(pid, out exePath))
                    {
                        exePath = GetProcessExePathSafe(pid);
                        pidPathCache[pid] = exePath;
                    }
                    string procName = GetProcessNameSafe(pid, exePath);

                    result.Add(new TrackedAppWindow
                    {
                        Hwnd = hwnd,
                        Pid = (int)pid,
                        Title = title,
                        ExePath = exePath,
                        ProcessName = procName,
                        IsMinimized = iconic,
                        IsForeground = (!iconic && hwnd == effectiveFg),
                        BoundsPx = boundsPx
                    });
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); }
                return true;
            }, IntPtr.Zero);

            return result;
        }

        internal static ShortcutMatchKey ResolveShortcutKey(string shortcutPath, string fallbackName, bool refresh = false)
        {
            if (string.IsNullOrEmpty(shortcutPath)) return null;
            lock (_cacheLock)
            {
                ShortcutMatchKey cached;
                if (!refresh && _shortcutCache.TryGetValue(shortcutPath, out cached))
                {
                    if (string.IsNullOrEmpty(cached.DisplayName) && !string.IsNullOrEmpty(fallbackName))
                    {
                        cached.DisplayName = fallbackName;
                    }
                    return cached;
                }
            }

            string target = "";
            bool hasArguments = false;
            string ext = "";
            try { ext = Path.GetExtension(shortcutPath) ?? ""; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); }

            if (string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(shortcutPath))
            {
                target = ResolveLnkTargetPath(shortcutPath, out hasArguments);
            }
            else if (string.Equals(ext, ".exe", StringComparison.OrdinalIgnoreCase))
            {
                target = shortcutPath;
            }

            string disp = !string.IsNullOrEmpty(fallbackName) ? fallbackName : "";
            if (string.IsNullOrEmpty(disp))
            {
                try { disp = Path.GetFileNameWithoutExtension(shortcutPath) ?? ""; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); }
            }

            ShortcutMatchKey key = new ShortcutMatchKey
            {
                ShortcutPath = shortcutPath,
                ResolvedTargetPath = NormalizePathSafe(target),
                HasArguments = hasArguments,
                DisplayName = disp
            };

            lock (_cacheLock)
            {
                _shortcutCache[shortcutPath] = key;
            }
            return key;
        }

        private static string ResolveLnkTargetPath(string lnkPath, out bool hasArguments)
        {
            string arguments, workingDirectory;
            string target=ReadLink(lnkPath,out arguments,out workingDirectory);
            hasArguments=!string.IsNullOrWhiteSpace(arguments);
            return target;
        }

        internal static string ReadLink(string lnkPath,out string arguments,out string workingDirectory)
        {
            arguments = workingDirectory = null;
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return "";
                object shell = Activator.CreateInstance(shellType);
                try
                {
                    object sc = shellType.InvokeMember(
                        "CreateShortcut",
                        System.Reflection.BindingFlags.InvokeMethod,
                        null, shell, new object[] { lnkPath });
                    if (sc == null) return "";
                    try
                    {
                        string target = sc.GetType().InvokeMember(
                            "TargetPath",
                            System.Reflection.BindingFlags.GetProperty,
                            null, sc, null) as string;
                        if (string.IsNullOrEmpty(target)) return "";
                        arguments = sc.GetType().InvokeMember(
                            "Arguments", System.Reflection.BindingFlags.GetProperty, null, sc, null) as string;
                        workingDirectory = sc.GetType().InvokeMember(
                            "WorkingDirectory", System.Reflection.BindingFlags.GetProperty, null, sc, null) as string;
                        return Environment.ExpandEnvironmentVariables(target);
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(sc);
                    }
                }
                finally
                {
                    Marshal.ReleaseComObject(shell);
                }
            }
            catch (Exception _swEx)
            {
                AppLog.Swallow(_swEx, "AppWindowTracker");
                return "";
            }
        }

        private static string NormalizePathSafe(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            try { return Path.GetFullPath(path.Trim().Trim('"')).TrimEnd('\\'); }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); return path.Trim().Trim('"'); }
        }

        private static bool IsNonGenericAppFolder(string dirPath)
        {
            if (string.IsNullOrEmpty(dirPath)) return false;
            try
            {
                string trimmed = dirPath.TrimEnd('\\');
                if (trimmed.Length <= 3) return false; // Drive root like C:
                string leaf = Path.GetFileName(trimmed);
                if (string.IsNullOrEmpty(leaf)) return false;
                return !GenericFolderNames.Contains(leaf);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); return false; }
        }

        /// <summary>
        /// Pure, deterministic matching logic between a resolved shortcut target and a running window.
        /// Exposed publicly for unit testing.
        /// </summary>
        public static bool DoesWindowMatchShortcut(string targetExePath, string targetDisplayName, string winExePath, string winProcessName, string winTitle)
        {
            string tPath = NormalizePathSafe(targetExePath);
            string wPath = NormalizePathSafe(winExePath);
            string tFile = "";
            string wFile = "";
            string tDir = "";
            string wDir = "";
            try
            {
                if (!string.IsNullOrEmpty(tPath))
                {
                    tFile = Path.GetFileName(tPath) ?? "";
                    tDir = Path.GetDirectoryName(tPath) ?? "";
                }
                if (!string.IsNullOrEmpty(wPath))
                {
                    wFile = Path.GetFileName(wPath) ?? "";
                    wDir = Path.GetDirectoryName(wPath) ?? "";
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); }

            // 1) Exact normalized executable path match
            if (!string.IsNullOrEmpty(tPath) && !string.IsNullOrEmpty(wPath)
                && string.Equals(tPath, wPath, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // 2) Exact non-generic executable filename match (handles Chrome/Edge/VSCode/Firefox/WeChat/QQ multi-version paths)
            if (!string.IsNullOrEmpty(tFile) && !GenericHostExes.Contains(tFile))
            {
                if (!string.IsNullOrEmpty(wFile) && string.Equals(tFile, wFile, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                string tStem = Path.GetFileNameWithoutExtension(tFile) ?? "";
                if (!string.IsNullOrEmpty(tStem) && !string.IsNullOrEmpty(winProcessName)
                    && string.Equals(tStem, winProcessName, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            // 3) Squirrel / Electron / Launcher wrapper in dedicated app folder (e.g. Discord/Slack/Obsidian Update.exe -> app-1.x/Discord.exe)
            if (!string.IsNullOrEmpty(tDir) && !string.IsNullOrEmpty(wDir)
                && !string.IsNullOrEmpty(wFile) && !GenericHostExes.Contains(wFile)
                && IsNonGenericAppFolder(tDir))
            {
                string tDirWithSep = tDir.TrimEnd('\\') + "\\";
                string wDirWithSep = wDir.TrimEnd('\\') + "\\";
                bool sameOrChild = string.Equals(tDir, wDir, StringComparison.OrdinalIgnoreCase)
                    || wDirWithSep.StartsWith(tDirWithSep, StringComparison.OrdinalIgnoreCase);
                if (sameOrChild)
                {
                    // Avoid false match when two different apps live under same vendor folder unless target is a wrapper or shares prefix
                    bool isWrapper = GenericHostExes.Contains(tFile)
                        || tFile.IndexOf("launcher", StringComparison.OrdinalIgnoreCase) >= 0
                        || tFile.IndexOf("update", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isWrapper) return true;

                    // Also match sibling exe in the exact same app directory when stem matches (e.g., WeChat.exe vs Weixin.exe, QQ.exe vs QQNT.exe)
                    if (string.Equals(tDir, wDir, StringComparison.OrdinalIgnoreCase))
                    {
                        string tStem = Path.GetFileNameWithoutExtension(tFile) ?? "";
                        string wStem = Path.GetFileNameWithoutExtension(wFile) ?? "";
                        if (tStem.Length >= 2 && wStem.Length >= 2
                            && (wStem.StartsWith(tStem, StringComparison.OrdinalIgnoreCase)
                                || tStem.StartsWith(wStem, StringComparison.OrdinalIgnoreCase)))
                        {
                            return true;
                        }
                    }
                }
            }

            // 4) UWP / ApplicationFrameHost fallback by window title (only when target path is empty or UWP host)
            if (string.Equals(wFile, "ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrEmpty(tPath)
                && !string.IsNullOrEmpty(targetDisplayName) && targetDisplayName.Length >= 2
                && !string.IsNullOrEmpty(winTitle))
            {
                if (string.Equals(winTitle, targetDisplayName, StringComparison.OrdinalIgnoreCase)
                    || winTitle.IndexOf(targetDisplayName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        // Only indicators share this short-lived index. Click/activate always resolves a fresh snapshot.
        internal sealed class IndicatorIndex
        {
            private readonly Dictionary<string,List<TrackedAppWindow>> groups =
                new Dictionary<string,List<TrackedAppWindow>>(StringComparer.OrdinalIgnoreCase);
            private readonly List<TrackedAppWindow> all;
            private void Add(string key, TrackedAppWindow w)
            {
                List<TrackedAppWindow> bucket;
                if (!groups.TryGetValue(key, out bucket)) groups[key] = bucket = new List<TrackedAppWindow>();
                bucket.Add(w);
            }
            internal IndicatorIndex(List<TrackedAppWindow> windows)
            {
                all = windows;
                foreach (var w in windows)
                {
                    if (w == null) continue;
                    string path = NormalizePathSafe(w.ExePath);
                    if (!string.IsNullOrEmpty(w.ProcessName)) Add("p"+w.ProcessName, w);
                    if (path.Length == 0) continue;
                    Add("f"+Path.GetFileName(path),w);
                    Add("d"+Path.GetDirectoryName(path),w);
                }
            }
            private static int Scan(ShortcutMatchKey key, List<TrackedAppWindow> items, int state)
            {
                foreach (var w in items)
                {
                    if (w == null || !DoesWindowMatchShortcut(key.ResolvedTargetPath,key.DisplayName,w.ExePath,w.ProcessName,w.Title)) continue;
                    if (w.IsForeground) return 2;
                    state = 1;
                }
                return state;
            }
            internal int State(string shortcut, string name)
            {
                var key = ResolveShortcutKey(shortcut,name);
                if (key == null) return 0;
                string path = key.ResolvedTargetPath;
                string file = Path.GetFileName(path) ?? "";
                // Wrapper executables may legitimately match any versioned child directory.
                if (file.Length == 0 || GenericHostExes.Contains(file) || file.IndexOf("launcher",StringComparison.OrdinalIgnoreCase)>=0 ||
                    file.IndexOf("update",StringComparison.OrdinalIgnoreCase)>=0) return Scan(key,all,0);
                List<TrackedAppWindow> group;
                int state = 0;
                if (groups.TryGetValue("f"+file,out group)) state=Scan(key,group,state);
                if (state<2 && groups.TryGetValue("p"+Path.GetFileNameWithoutExtension(file),out group)) state=Scan(key,group,state);
                if (state<2 && groups.TryGetValue("d"+Path.GetDirectoryName(path),out group)) state=Scan(key,group,state);
                return state;
            }
        }

        private static IndicatorIndex _indicator;
        private static long _indicatorTick;
        internal static IndicatorIndex ForIndicators()
        {
            long now = Stopwatch.GetTimestamp();
            if (_indicator == null || now - _indicatorTick >= Stopwatch.Frequency / 10)
            {
                _indicator = new IndicatorIndex(TakeRunningWindowSnapshot());
                _indicatorTick = now;
            }
            return _indicator;
        }

        // A click must not activate an unrelated document, launcher, browser profile or
        // same-named executable from a different installation. Keep fuzzy matching for dots.
        internal static List<TrackedAppWindow> FindForActivation(string path, string name, List<TrackedAppWindow> snapshot)
        {
            var matches = new List<TrackedAppWindow>();
            if (!File.Exists(path)) return matches;
            var key = ResolveShortcutKey(path, name, true);
            if (key == null || key.HasArguments || string.IsNullOrEmpty(key.ResolvedTargetPath)) return matches;
            string target = key.ResolvedTargetPath;
            if (!target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                || !File.Exists(target) || GenericHostExes.Contains(Path.GetFileName(target))) return matches;
            foreach (var window in snapshot ?? TakeRunningWindowSnapshot())
                if (window != null && string.Equals(target, NormalizePathSafe(window.ExePath), StringComparison.OrdinalIgnoreCase))
                    matches.Add(window);
            return matches;
        }

        public static List<TrackedAppWindow> FindWindowsForShortcut(string shortcutPath, string displayName, List<TrackedAppWindow> snapshot)
        {
            List<TrackedAppWindow> matches = new List<TrackedAppWindow>();
            if (string.IsNullOrEmpty(shortcutPath)) return matches;
            ShortcutMatchKey key = ResolveShortcutKey(shortcutPath, displayName);
            if (key == null) return matches;

            List<TrackedAppWindow> source = snapshot ?? TakeRunningWindowSnapshot();
            for (int i = 0; i < source.Count; i++)
            {
                TrackedAppWindow w = source[i];
                if (w == null) continue;
                if (DoesWindowMatchShortcut(key.ResolvedTargetPath, key.DisplayName, w.ExePath, w.ProcessName, w.Title))
                {
                    matches.Add(w);
                }
            }
            return matches;
        }

        /// <summary>
        /// Gets the pixel bounds of a window. For minimized windows, returns the exact screen pixel rect
        /// where the window will appear once restored (accounting for monitor work-area offset & maximized flag).
        /// </summary>
        public static Rect GetWindowTargetBoundsPx(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return Rect.Empty;
            try
            {
                if (!IsIconic(hwnd))
                {
                    WIN_RECT ext;
                    if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out ext, Marshal.SizeOf(typeof(WIN_RECT))) == 0
                        && ext.Right > ext.Left && ext.Bottom > ext.Top)
                    {
                        return new Rect(ext.Left, ext.Top, ext.Right - ext.Left, ext.Bottom - ext.Top);
                    }
                    WIN_RECT wr;
                    if (GetWindowRect(hwnd, out wr) && wr.Right > wr.Left && wr.Bottom > wr.Top)
                    {
                        return new Rect(wr.Left, wr.Top, wr.Right - wr.Left, wr.Bottom - wr.Top);
                    }
                }

                // Minimized window: read WINDOWPLACEMENT
                WINDOWPLACEMENT wp = new WINDOWPLACEMENT();
                wp.length = Marshal.SizeOf(typeof(WINDOWPLACEMENT));
                if (GetWindowPlacement(hwnd, ref wp))
                {
                    WIN_RECT norm = wp.rcNormalPosition;
                    IntPtr hMon = MonitorFromRect(ref norm, MONITOR_DEFAULTTONEAREST);
                    if (hMon == IntPtr.Zero) hMon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                    MONITORINFO mi = new MONITORINFO();
                    mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                    if (hMon != IntPtr.Zero && GetMonitorInfo(hMon, ref mi))
                    {
                        if ((wp.flags & WPF_RESTORETOMAXIMIZED) != 0)
                        {
                            return new Rect(mi.rcWork.Left, mi.rcWork.Top,
                                Math.Max(320, mi.rcWork.Right - mi.rcWork.Left),
                                Math.Max(200, mi.rcWork.Bottom - mi.rcWork.Top));
                        }
                        // rcNormalPosition is in workspace coordinates relative to monitor work area offset
                        int offsetX = mi.rcWork.Left - mi.rcMonitor.Left;
                        int offsetY = mi.rcWork.Top - mi.rcMonitor.Top;
                        double x = norm.Left + offsetX;
                        double y = norm.Top + offsetY;
                        double w = Math.Max(260, norm.Right - norm.Left);
                        double h = Math.Max(180, norm.Bottom - norm.Top);
                        return new Rect(x, y, w, h);
                    }
                    if (norm.Right > norm.Left && norm.Bottom > norm.Top)
                    {
                        return new Rect(norm.Left, norm.Top, norm.Right - norm.Left, norm.Bottom - norm.Top);
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); }
            return Rect.Empty;
        }

        public static void CacheWindowSnapshot(IntPtr hwnd, BitmapSource bmp)
        {
            if (hwnd == IntPtr.Zero || bmp == null) return;
            long key = hwnd.ToInt64();
            lock (_bmpCacheLock)
            {
                BitmapSource old;
                if (_capturedSnapshots.TryGetValue(key, out old))
                {
                    _captureBytes -= Cost(old);
                    _capturedSnapshots.Remove(key);
                    _capturedOrder.Remove(key);
                }
                long bytes = Cost(bmp);
                if (bytes > ThumbnailBudget) return;
                _capturedSnapshots[key] = bmp;
                _captureBytes += bytes;
                _capturedOrder.Add(key);
                while (_capturedOrder.Count > MaxCachedSnapshots || _captureBytes > ThumbnailBudget)
                {
                    long oldest = _capturedOrder[0];
                    _capturedOrder.RemoveAt(0);
                    _captureBytes -= Cost(_capturedSnapshots[oldest]);
                    _capturedSnapshots.Remove(oldest);
                }
            }
        }

        public static BitmapSource TryGetCachedWindowSnapshot(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return null;
            long key = hwnd.ToInt64();
            lock (_bmpCacheLock)
            {
                BitmapSource bmp;
                return _capturedSnapshots.TryGetValue(key, out bmp) ? bmp : null;
            }
        }

        /// <summary>
        /// Captures a live window screenshot via PrintWindow(PW_RENDERFULLCONTENT) with screen BitBlt fallback,
        /// returning a frozen BitmapSource downscaled to at most maxDimPx on its longest edge.
        /// </summary>
        public static BitmapSource CaptureWindowBitmap(IntPtr hwnd, int maxDimPx, out Rect boundsPx)
        {
            boundsPx = GetWindowTargetBoundsPx(hwnd);
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || IsIconic(hwnd) || boundsPx.IsEmpty) return null;

            int capW = Math.Max(1, (int)Math.Round(boundsPx.Width));
            int capH = Math.Max(1, (int)Math.Round(boundsPx.Height));
            if (capW < 16 || capH < 16) return null;

            // Clamp raw capture buffer to sane limits
            if (capW > 3840) capW = 3840;
            if (capH > 2160) capH = 2160;

            try
            {
                using (Drawing.Bitmap raw = new Drawing.Bitmap(capW, capH, Drawing.Imaging.PixelFormat.Format32bppPArgb))
                {
                    bool captured = false;
                    using (Drawing.Graphics g = Drawing.Graphics.FromImage(raw))
                    {
                        IntPtr hdc = g.GetHdc();
                        try
                        {
                            captured = PrintWindow(hwnd, hdc, PW_RENDERFULLCONTENT);
                            if (!captured) captured = PrintWindow(hwnd, hdc, 0);
                        }
                        finally
                        {
                            g.ReleaseHdc(hdc);
                        }

                        // Verify PrintWindow did not produce an all-black frame (e.g. hardware-protected surface);
                        // if foreground and visible, fallback cleanly to screen CopyFromScreen
                        if (!captured || LooksAllBlack(raw))
                        {
                            try
                            {
                                g.CopyFromScreen((int)Math.Round(boundsPx.Left), (int)Math.Round(boundsPx.Top), 0, 0, new Drawing.Size(capW, capH));
                                captured = true;
                            }
                            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); }
                        }
                    }

                    if (!captured) return null;

                    int dstW = capW;
                    int dstH = capH;
                    if (maxDimPx > 0 && (capW > maxDimPx || capH > maxDimPx))
                    {
                        double ratio = Math.Min((double)maxDimPx / capW, (double)maxDimPx / capH);
                        dstW = Math.Max(1, (int)Math.Round(capW * ratio));
                        dstH = Math.Max(1, (int)Math.Round(capH * ratio));
                    }

                    Drawing.Bitmap finalBmp = raw;
                    bool disposeFinal = false;
                    if (dstW != capW || dstH != capH)
                    {
                        finalBmp = new Drawing.Bitmap(dstW, dstH, Drawing.Imaging.PixelFormat.Format32bppPArgb);
                        disposeFinal = true;
                        using (Drawing.Graphics g2 = Drawing.Graphics.FromImage(finalBmp))
                        {
                            g2.InterpolationMode = Drawing.Drawing2D.InterpolationMode.Bilinear;
                            g2.DrawImage(raw, 0, 0, dstW, dstH);
                        }
                    }

                    try
                    {
                        IntPtr hBmp = finalBmp.GetHbitmap();
                        try
                        {
                            BitmapSource src = Imaging.CreateBitmapSourceFromHBitmap(
                                hBmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                            src.Freeze();
                            return src;
                        }
                        finally
                        {
                            DeleteObject(hBmp);
                        }
                    }
                    finally
                    {
                        if (disposeFinal) finalBmp.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("AppWindowTracker.Capture", "Window capture failed", ex);
                return null;
            }
        }

        private static bool LooksAllBlack(Drawing.Bitmap bmp)
        {
            try
            {
                int w = bmp.Width;
                int h = bmp.Height;
                for (int iy = 1; iy <= 4; iy++)
                {
                    int py = (h * iy) / 5;
                    for (int ix = 1; ix <= 4; ix++)
                    {
                        int px = (w * ix) / 5;
                        Drawing.Color c = bmp.GetPixel(px, py);
                        if (c.R > 6 || c.G > 6 || c.B > 6) return false;
                    }
                }
                return true;
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); return false; }
        }

        /// <summary>
        /// Synthesizes a clean frosted glass window preview card when restoring an externally minimized
        /// window that has no cached live bitmap.
        /// </summary>
        public static BitmapSource CreateFallbackCardBitmap(BitmapSource appIcon, string title, int width, int height)
        {
            int w = Math.Max(220, Math.Min(640, width));
            int h = Math.Max(140, Math.Min(420, height));
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                LinearGradientBrush bg = new LinearGradientBrush(
                    Color.FromArgb(236, 36, 44, 62),
                    Color.FromArgb(242, 20, 26, 40),
                    45.0);
                Pen border = new Pen(new SolidColorBrush(Color.FromArgb(140, 220, 232, 255)), 1.5);
                dc.DrawRoundedRectangle(bg, border, new Rect(1, 1, w - 2, h - 2), 14, 14);

                if (appIcon != null)
                {
                    double iconSz = Math.Min(72.0, Math.Min(w, h) * 0.34);
                    dc.DrawImage(appIcon, new Rect((w - iconSz) * 0.5, h * 0.38 - iconSz * 0.5, iconSz, iconSz));
                }

                string safeTitle = string.IsNullOrEmpty(title) ? "" : title;
                if (safeTitle.Length > 36) safeTitle = safeTitle.Substring(0, 35) + "...";
                FormattedText ft = new FormattedText(
                    safeTitle,
                    System.Globalization.CultureInfo.CurrentUICulture,
                    FlowDirection.LeftToRight,
                    new Typeface(L.GetUiFontFamily(), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                    15.0,
                    Brushes.White,
                    1.0);
                ft.MaxTextWidth = w - 36;
                ft.Trimming = TextTrimming.CharacterEllipsis;
                ft.TextAlignment = TextAlignment.Center;
                dc.DrawText(ft, new Point(18, h * 0.64));
            }
            RenderTargetBitmap rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        /// <summary>
        /// Minimizes a window immediately via SetWindowPlacement (avoiding duplicate Windows minimize slide
        /// when our Genie animation is already playing over it), preserving its exact restored/maximized state.
        /// </summary>
        public static void MinimizeWindowInstant(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            ClearLastForegroundIfMatches(hwnd);
            try
            {
                bool wasMaximized = IsZoomed(hwnd);
                WINDOWPLACEMENT wp = new WINDOWPLACEMENT();
                wp.length = Marshal.SizeOf(typeof(WINDOWPLACEMENT));
                if (GetWindowPlacement(hwnd, ref wp))
                {
                    wp.showCmd = SW_SHOWMINIMIZED;
                    if (wasMaximized) wp.flags |= WPF_RESTORETOMAXIMIZED;
                    if (SetWindowPlacement(hwnd, ref wp))
                    {
                        return;
                    }
                }
                ShowWindow(hwnd, SW_MINIMIZE);
            }
            catch (Exception ex)
            {
                AppLog.Warn("AppWindowTracker.Min", "Failed to minimize window", ex);
                try { ShowWindow(hwnd, SW_MINIMIZE); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppWindowTracker"); }
            }
        }

        /// <summary>
        /// Restores (if minimized) and reliably brings the target window to the foreground.
        /// </summary>
        public static void ActivateOrRestoreWindow(IntPtr hwnd)
        {
            TryActivateOrRestoreWindow(new TrackedAppWindow { Hwnd = hwnd, Pid = (int)OwnerOf(hwnd) });
        }

        internal static bool TryActivateOrRestoreWindow(TrackedAppWindow win)
        {
            if (!IsCurrentWindow(win)) return false;
            IntPtr hwnd = win.Hwnd;
            ClearLastForegroundIfMatches(hwnd);
            try
            {
                if (IsIconic(hwnd))
                {
                    ShowWindow(hwnd, SW_RESTORE);
                    if (!IsCurrentWindow(win)) return false;
                }

                IntPtr curFg = GetForegroundWindow();
                uint curFgPid;
                uint curFgThread = (curFg != IntPtr.Zero) ? GetWindowThreadProcessId(curFg, out curFgPid) : 0;
                uint myThread = GetCurrentThreadId();
                bool attached = false;
                if (curFgThread != 0 && curFgThread != myThread)
                {
                    attached = AttachThreadInput(myThread, curFgThread, true);
                }
                try
                {
                    if (!IsCurrentWindow(win)) return false;
                    BringWindowToTop(hwnd);
                    if (!IsCurrentWindow(win)) return false;
                    bool accepted = SetForegroundWindow(hwnd);
                    // A successful request may complete asynchronously. Only cache
                    // observed focus, never the attempt (in particular a denial).
                    if (!IsCurrentWindow(win)) return false;
                    if (GetForegroundWindow() == hwnd && !IsIconic(hwnd))
                    {
                        ObserveForeground(hwnd);
                        return true;
                    }
                    return accepted && !IsIconic(hwnd);
                }
                finally
                {
                    if (attached) AttachThreadInput(myThread, curFgThread, false);
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn("AppWindowTracker.Activate", "Failed to activate window", ex);
                return false;
            }
        }
    }
}
