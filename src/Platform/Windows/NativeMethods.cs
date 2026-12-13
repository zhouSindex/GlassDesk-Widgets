using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    internal static class NativeMethods
    {
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TRANSPARENT = 0x00000020;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_APPWINDOW = 0x00040000;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const int WM_MOUSEACTIVATE = 0x0021;
        public const int MA_NOACTIVATE = 3;
        public const int WM_WINDOWPOSCHANGING = 0x0046;
        public const int WM_SYSCOMMAND = 0x0112;
        public const int SC_MINIMIZE = 0xF020;

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;
        public const uint SWP_FRAMECHANGED = 0x0020;

        public const uint GW_HWNDPREV = 3;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWA_BORDER_COLOR = 34;
        public const int DWMWCP_DEFAULT = 0;
        public const int DWMWCP_DONOTROUND = 1;
        public const int DWMWCP_ROUND = 2;
        public const int DWMWCP_ROUNDSMALL = 3;
        public const uint DWMWA_COLOR_NONE = 0xFFFFFFFE;

        [StructLayout(LayoutKind.Sequential)]
        public struct WINDOWPOS
        {
            public IntPtr hwnd;
            public IntPtr hwndInsertAfter;
            public int x;
            public int y;
            public int cx;
            public int cy;
            public uint flags;
        }

        public enum AccentState
        {
            ACCENT_DISABLED = 0,
            ACCENT_ENABLE_GRADIENT = 1,
            ACCENT_ENABLE_TRANSPARENTGRADIENT = 2,
            ACCENT_ENABLE_BLURBEHIND = 3,
            ACCENT_ENABLE_ACRYLICBLURBEHIND = 4,
            ACCENT_INVALID_STATE = 5
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct AccentPolicy
        {
            public AccentState AccentState;
            public int AccentFlags;
            public uint GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WindowCompositionAttributeData
        {
            public int Attribute;
            public IntPtr Data;
            public int SizeOfData;
        }

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref uint pvAttribute, int cbAttribute);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindow(string lpszClass, string lpszWindow);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern IntPtr SendMessageTimeout(
            IntPtr hWnd, uint Msg, IntPtr wParam, string lParam,
            uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool DestroyIcon(IntPtr hIcon);

        [StructLayout(LayoutKind.Sequential)]
        public struct WIN32_POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        public static extern bool GetCursorPos(out WIN32_POINT lpPoint);

        [DllImport("user32.dll")]
        public static extern IntPtr WindowFromPoint(WIN32_POINT Point);

        [DllImport("user32.dll")]
        public static extern IntPtr GetAncestor(IntPtr hwnd, uint gaFlags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern short GetAsyncKeyState(int vKey);

        [StructLayout(LayoutKind.Sequential)]
        public struct WIN32_RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public WIN32_RECT rcMonitor;
            public WIN32_RECT rcWork;
            public uint dwFlags;
        }

        private const uint MONITOR_DEFAULTTONEAREST = 2;

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out WIN32_RECT lpRect);

        [DllImport("user32.dll")]
        public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        private static readonly uint OwnProcessId = (uint)Process.GetCurrentProcess().Id;

        /// <summary>
        /// Returns true when an external fullscreen application (game, video, presentation) occupies the
        /// same monitor as <paramref name="widgetHwnd"/>. Widgets on other monitors return false.
        /// </summary>
        public static bool IsMonitorOccupiedByFullscreenApp(IntPtr widgetHwnd)
        {
            if (widgetHwnd == IntPtr.Zero) return false;
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || fg == widgetHwnd) return false;
                if (!IsWindowVisible(fg) || IsIconic(fg)) return false;

                uint fgPid;
                GetWindowThreadProcessId(fg, out fgPid);
                if (fgPid == OwnProcessId) return false;

                StringBuilder cls = new StringBuilder(64);
                GetClassName(fg, cls, cls.Capacity);
                string c = cls.ToString();
                if (string.Equals(c, "Progman", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "WorkerW", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "Shell_TrayWnd", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "XamlExplorerHostIslandWindow", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                int exStyle = GetWindowLong(fg, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOOLWINDOW) != 0) return false;

                IntPtr widgetMon = MonitorFromWindow(widgetHwnd, MONITOR_DEFAULTTONEAREST);
                IntPtr fgMon = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
                if (widgetMon == IntPtr.Zero || widgetMon != fgMon) return false;

                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (!GetMonitorInfo(fgMon, ref mi)) return false;

                WIN32_RECT wr;
                if (!GetWindowRect(fg, out wr)) return false;

                int monW = mi.rcMonitor.Right - mi.rcMonitor.Left;
                int monH = mi.rcMonitor.Bottom - mi.rcMonitor.Top;
                if (monW <= 0 || monH <= 0) return false;

                const int tol = 4;
                return wr.Left <= mi.rcMonitor.Left + tol
                    && wr.Top <= mi.rcMonitor.Top + tol
                    && wr.Right >= mi.rcMonitor.Right - tol
                    && wr.Bottom >= mi.rcMonitor.Bottom - tol;
            }
            catch
            {
                return false;
            }
        }

        public static bool IsAnyMonitorOccupiedByFullscreenApp()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero || !IsWindowVisible(fg) || IsIconic(fg)) return false;
                uint fgPid;
                GetWindowThreadProcessId(fg, out fgPid);
                if (fgPid == OwnProcessId) return false;
                StringBuilder cls = new StringBuilder(64);
                GetClassName(fg, cls, cls.Capacity);
                string c = cls.ToString();
                if (string.Equals(c, "Progman", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "WorkerW", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "Shell_TrayWnd", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "Windows.UI.Core.CoreWindow", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c, "XamlExplorerHostIslandWindow", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
                if ((GetWindowLong(fg, GWL_EXSTYLE) & WS_EX_TOOLWINDOW) != 0) return false;
                IntPtr fgMon = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
                if (fgMon == IntPtr.Zero) return false;
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                if (!GetMonitorInfo(fgMon, ref mi)) return false;
                WIN32_RECT wr;
                if (!GetWindowRect(fg, out wr)) return false;
                const int tol = 4;
                return wr.Left <= mi.rcMonitor.Left + tol
                    && wr.Top <= mi.rcMonitor.Top + tol
                    && wr.Right >= mi.rcMonitor.Right - tol
                    && wr.Bottom >= mi.rcMonitor.Bottom - tol;
            }
            catch
            {
                return false;
            }
        }

        public static Rect GetPrimaryWorkAreaDip(Visual visual)
        {
            try
            {
                double sx, sy;
                GetVisualDpiScale(visual, out sx, out sy);
                Forms.Screen pri = Forms.Screen.PrimaryScreen;
                if (pri != null && sx > 0.1 && sy > 0.1)
                {
                    System.Drawing.Rectangle wa = pri.WorkingArea;
                    return new Rect(wa.Left / sx, wa.Top / sy, wa.Width / sx, wa.Height / sy);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            return SystemParameters.WorkArea;
        }

        public static void GetVisualDpiScale(Visual visual, out double scaleX, out double scaleY)
        {
            scaleX = 1.0;
            scaleY = 1.0;
            try
            {
                PresentationSource ps = (visual != null) ? PresentationSource.FromVisual(visual) : null;
                if (ps != null && ps.CompositionTarget != null)
                {
                    scaleX = ps.CompositionTarget.TransformToDevice.M11;
                    scaleY = ps.CompositionTarget.TransformToDevice.M22;
                    if (scaleX > 0.1 && scaleY > 0.1) return;
                }
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                {
                    scaleX = Math.Max(0.5, g.DpiX / 96.0);
                    scaleY = Math.Max(0.5, g.DpiY / 96.0);
                }
            }
            catch
            {
                scaleX = 1.0;
                scaleY = 1.0;
            }
        }

        public static List<Rect> GetAllScreenWorkAreasDip(Visual visual)
        {
            List<Rect> rects = new List<Rect>();
            try
            {
                double sx, sy;
                GetVisualDpiScale(visual, out sx, out sy);
                Forms.Screen[] screens = Forms.Screen.AllScreens;
                if (screens != null && screens.Length > 0)
                {
                    for (int i = 0; i < screens.Length; i++)
                    {
                        System.Drawing.Rectangle wa = screens[i].WorkingArea;
                        rects.Add(new Rect(wa.Left / sx, wa.Top / sy, wa.Width / sx, wa.Height / sy));
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            if (rects.Count == 0)
            {
                rects.Add(SystemParameters.WorkArea);
            }
            return rects;
        }

        /// <summary>
        /// Clamps a window rectangle into the best connected monitor work area (preserving dual-screen placement
        /// while rescuing any window stranded off-screen after disconnecting a monitor or switching 125%/150% DPI).
        /// </summary>
        public static Rect ClampRectToConnectedWorkArea(double left, double top, double width, double height, Visual visual, double minVisiblePx)
        {
            List<Rect> areas = GetAllScreenWorkAreasDip(visual);
            Rect winRect = new Rect(left, top, Math.Max(40.0, width), Math.Max(24.0, height));
            Rect bestArea = GetPrimaryWorkAreaDip(visual);
            double bestOverlap = -1.0;

            for (int i = 0; i < areas.Count; i++)
            {
                Rect a = areas[i];
                double ox = Math.Max(0.0, Math.Min(winRect.Right, a.Right) - Math.Max(winRect.Left, a.Left));
                double oy = Math.Max(0.0, Math.Min(winRect.Bottom, a.Bottom) - Math.Max(winRect.Top, a.Top));
                double area = ox * oy;
                if (area > bestOverlap)
                {
                    bestOverlap = area;
                    bestArea = a;
                }
            }

            if (bestOverlap <= 0.0)
            {
                // Window completely off-screen -> pull back onto primary monitor neatly
                bestArea = GetPrimaryWorkAreaDip(visual);
            }

            double clampedW = Math.Min(winRect.Width, Math.Max(240.0, bestArea.Width - 16.0));
            double clampedH = Math.Min(winRect.Height, Math.Max(40.0, bestArea.Height - 16.0));
            double visX = Math.Min(minVisiblePx, clampedW * 0.5);
            double visY = Math.Min(minVisiblePx, clampedH * 0.5);

            double newLeft = left;
            double newTop = top;
            if (bestOverlap <= 0.0)
            {
                newLeft = Math.Round(bestArea.Left + Math.Max(0.0, (bestArea.Width - clampedW) * 0.5));
                newTop = Math.Max(bestArea.Top + 16.0, Math.Min(bestArea.Bottom - clampedH - 16.0, top));
                if (newTop < bestArea.Top || newTop + clampedH > bestArea.Bottom)
                {
                    newTop = bestArea.Top + 28.0;
                }
            }
            else
            {
                double minL = bestArea.Left - clampedW + visX;
                double maxL = bestArea.Right - visX;
                double minT = bestArea.Top;
                double maxT = bestArea.Bottom - visY;
                if (newLeft < minL) newLeft = bestArea.Left + 8.0;
                if (newLeft > maxL) newLeft = Math.Max(bestArea.Left + 8.0, bestArea.Right - clampedW - 8.0);
                if (newTop < minT) newTop = minT;
                if (newTop > maxT) newTop = Math.Max(bestArea.Top, bestArea.Bottom - clampedH - 8.0);
            }
            return new Rect(Math.Round(newLeft), Math.Round(newTop), clampedW, clampedH);
        }

        public static bool IsMouseButtonDown(int vk)
        {
            return (GetAsyncKeyState(vk) & 0x8000) != 0;
        }

        public static bool IsPointOnDesktopOrWindows(WIN32_POINT pt, IntPtr own1, IntPtr own2)
        {
            try
            {
                IntPtr hit = WindowFromPoint(pt);
                if (hit == IntPtr.Zero) return true;
                if (hit == own1 || hit == own2) return true;

                IntPtr root = GetAncestor(hit, 2); // GA_ROOT
                if (root == own1 || root == own2) return true;

                StringBuilder sb = new StringBuilder(64);
                GetClassName(hit, sb, sb.Capacity);
                string hitCls = sb.ToString();
                if (string.Equals(hitCls, "SysListView32", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(hitCls, "SHELLDLL_DefView", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(hitCls, "Progman", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(hitCls, "WorkerW", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (root != IntPtr.Zero)
                {
                    sb.Length = 0;
                    GetClassName(root, sb, sb.Capacity);
                    string rootCls = sb.ToString();
                    if (string.Equals(rootCls, "Progman", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(rootCls, "WorkerW", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
                return false;
            }
            catch
            {
                return false;
            }
        }

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        public static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);

        [DllImport("user32.dll")]
        public static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

        private static readonly Dictionary<IntPtr, string> _lastCornerRgnKey = new Dictionary<IntPtr, string>();
        private static readonly Dictionary<IntPtr, ulong> _lastBlurKey = new Dictionary<IntPtr, ulong>();
        private static IntPtr _cachedDefViewHost = IntPtr.Zero;
        private static double _cachedDefViewAt = -100.0;

        public static void InvalidateWindowCache(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            _lastCornerRgnKey.Remove(hwnd);
            _lastBlurKey.Remove(hwnd);
        }

        public static void ApplyWindowCornerRadius(IntPtr hwnd, double radiusDip, double widthDip, double heightDip, double dpiScaleX, double dpiScaleY, bool useDwmBackdrop)
        {
            if (hwnd == IntPtr.Zero) return;
            double maxR = Math.Min(widthDip, heightDip) * 0.5;
            double r = Math.Max(0.0, Math.Min(maxR, radiusDip));
            bool effectiveBackdrop = useDwmBackdrop && !RenderPerformance.SmoothMode && r > 0.5;

            if (!effectiveBackdrop)
            {
                string prev;
                if (_lastCornerRgnKey.TryGetValue(hwnd, out prev) && string.Equals(prev, "none", StringComparison.Ordinal))
                {
                    return;
                }
                _lastCornerRgnKey[hwnd] = "none";
                try { SetWindowRgn(hwnd, IntPtr.Zero, true); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                return;
            }

            try
            {
                int wPx = Math.Max(1, (int)Math.Round(widthDip * dpiScaleX));
                int hPx = Math.Max(1, (int)Math.Round(heightDip * dpiScaleY));
                int diamX = Math.Max(2, (int)Math.Round(r * 2.0 * dpiScaleX));
                int diamY = Math.Max(2, (int)Math.Round(r * 2.0 * dpiScaleY));
                string key = string.Concat(wPx.ToString(), "x", hPx.ToString(), ":", diamX.ToString(), "x", diamY.ToString());
                string prev;
                if (_lastCornerRgnKey.TryGetValue(hwnd, out prev) && string.Equals(prev, key, StringComparison.Ordinal))
                {
                    return;
                }
                IntPtr rgn = CreateRoundRectRgn(0, 0, wPx + 1, hPx + 1, diamX, diamY);
                if (rgn != IntPtr.Zero)
                {
                    if (SetWindowRgn(hwnd, rgn, true) == 0)
                    {
                        DeleteObject(rgn);
                    }
                    else
                    {
                        _lastCornerRgnKey[hwnd] = key;
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SIZE
        {
            public int cx;
            public int cy;
        }

        [Flags]
        public enum SIIGBF
        {
            SIIGBF_RESIZETOFIT = 0x00,
            SIIGBF_BIGGERSIZEOK = 0x01,
            SIIGBF_MEMORYONLY = 0x02,
            SIIGBF_ICONONLY = 0x04,
            SIIGBF_THUMBNAILONLY = 0x08,
            SIIGBF_INCACHEONLY = 0x10
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
        public interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(SIZE size, SIIGBF flags, out IntPtr phbm);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        public static extern int SHCreateItemFromParsingName(
            [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
            IntPtr pbc,
            ref Guid riid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory ppv);

        public static IntPtr GetDesktopDefViewHost()
        {
            double now = RenderPerformance.NowSeconds;
            if (_cachedDefViewHost != IntPtr.Zero && (now - _cachedDefViewAt) < 2.0)
            {
                if (IsWindow(_cachedDefViewHost) &&
                    FindWindowEx(_cachedDefViewHost, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                {
                    return _cachedDefViewHost;
                }
            }

            IntPtr defViewHost = IntPtr.Zero;
            EnumWindows(delegate(IntPtr topHwnd, IntPtr lParam)
            {
                IntPtr shellView = FindWindowEx(topHwnd, IntPtr.Zero, "SHELLDLL_DefView", null);
                if (shellView != IntPtr.Zero)
                {
                    defViewHost = topHwnd;
                    return false;
                }
                return true;
            }, IntPtr.Zero);
            _cachedDefViewHost = defViewHost;
            _cachedDefViewAt = now;
            return defViewHost;
        }

        public static bool NeedsDesktopZOrderFix(IntPtr myHwnd, out IntPtr targetInsertAfter)
        {
            targetInsertAfter = IntPtr.Zero;
            IntPtr defHost = GetDesktopDefViewHost();
            if (defHost == IntPtr.Zero) return false;

            IntPtr cursor = GetWindow(defHost, GW_HWNDPREV);
            bool seenMyWindow = false;
            bool visibleWindowBelowMe = false;

            int guard = 0;
            while (cursor != IntPtr.Zero && guard < 200)
            {
                guard++;
                if (cursor == myHwnd)
                {
                    seenMyWindow = true;
                    break;
                }
                if (IsWindowVisible(cursor))
                {
                    int ex = GetWindowLong(cursor, GWL_EXSTYLE);
                    bool isTool = (ex & WS_EX_TOOLWINDOW) != 0;
                    if (!isTool) visibleWindowBelowMe = true;
                }
                cursor = GetWindow(cursor, GW_HWNDPREV);
            }

            if (!seenMyWindow || visibleWindowBelowMe)
            {
                IntPtr prev = GetWindow(defHost, GW_HWNDPREV);
                if (prev != IntPtr.Zero && prev != myHwnd)
                {
                    targetInsertAfter = prev;
                    return true;
                }
            }
            return false;
        }

        public static void ApplyBlurEffect(IntPtr hwnd, AccentState state, uint abgrColor, bool showCorner, uint borderColor)
        {
            if (hwnd == IntPtr.Zero) return;

            AccentState effectiveState = (RenderPerformance.SmoothMode && state != AccentState.ACCENT_DISABLED)
                ? AccentState.ACCENT_DISABLED
                : state;
            uint effectiveColor = (effectiveState == AccentState.ACCENT_DISABLED) ? 0x00000000u : abgrColor;
            ulong key = ((ulong)(uint)effectiveState << 32) | effectiveColor;
            ulong prevKey;
            if (_lastBlurKey.TryGetValue(hwnd, out prevKey) && prevKey == key)
            {
                return;
            }
            _lastBlurKey[hwnd] = key;

            int size = Marshal.SizeOf(typeof(AccentPolicy));
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                WindowCompositionAttributeData data = new WindowCompositionAttributeData();
                data.Attribute = 19;
                data.SizeOfData = size;
                data.Data = ptr;

                // On layered (AllowsTransparency=true) WPF windows, apply ACCENT_ENABLE_BLURBEHIND or
                // ACCENT_DISABLED directly without ACCENT_ENABLE_TRANSPARENTGRADIENT / SWP_FRAMECHANGED
                // so Windows 11 DWM never drops per-pixel alpha or flashes black.
                AccentPolicy accent = new AccentPolicy();
                accent.AccentState = effectiveState;
                accent.AccentFlags = (effectiveState == AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND) ? 2 : 0;
                accent.GradientColor = effectiveColor;
                Marshal.StructureToPtr(accent, ptr, false);
                SetWindowCompositionAttribute(hwnd, ref data);

                // Suppress Windows 11 automatic 1px rectangular DWM window border whenever blur-behind is off
                if (effectiveState == AccentState.ACCENT_DISABLED)
                {
                    try
                    {
                        uint noBorder = DWMWA_COLOR_NONE;
                        DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref noBorder, sizeof(uint));
                        int noRound = DWMWCP_DONOTROUND;
                        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref noRound, sizeof(int));
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        public static BitmapSource ExtractVisual(string path, int pixelSize, bool preferIconOnly, bool isDirectoryFallback)
        {
            if (string.IsNullOrEmpty(path)) return CreateFallbackIcon(isDirectoryFallback);

            try
            {
                Guid iid = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                IShellItemImageFactory factory;
                int hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out factory);
                if (hr == 0 && factory != null)
                {
                    try
                    {
                        SIZE sz = new SIZE { cx = pixelSize, cy = pixelSize };
                        IntPtr hBitmap = IntPtr.Zero;
                        SIIGBF flags = preferIconOnly
                            ? (SIIGBF.SIIGBF_ICONONLY | SIIGBF.SIIGBF_BIGGERSIZEOK)
                            : SIIGBF.SIIGBF_BIGGERSIZEOK;
                        int hrImg = factory.GetImage(sz, flags, out hBitmap);
                        if (hrImg != 0 || hBitmap == IntPtr.Zero)
                        {
                            hrImg = factory.GetImage(sz, SIIGBF.SIIGBF_ICONONLY | SIIGBF.SIIGBF_BIGGERSIZEOK, out hBitmap);
                        }
                        if (hrImg == 0 && hBitmap != IntPtr.Zero)
                        {
                            try
                            {
                                BitmapSource src = Imaging.CreateBitmapSourceFromHBitmap(
                                    hBitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                                src.Freeze();
                                return src;
                            }
                            finally
                            {
                                DeleteObject(hBitmap);
                            }
                        }
                    }
                    finally
                    {
                        Marshal.ReleaseComObject(factory);
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }

            try
            {
                if (!isDirectoryFallback && File.Exists(path))
                {
                    using (Icon ico = Icon.ExtractAssociatedIcon(path))
                    {
                        if (ico != null)
                        {
                            BitmapSource src = Imaging.CreateBitmapSourceFromHIcon(
                                ico.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(pixelSize, pixelSize));
                            src.Freeze();
                            return src;
                        }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }

            return CreateFallbackIcon(isDirectoryFallback);
        }

        private static BitmapSource CreateFallbackIcon(bool isDirectory)
        {
            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                LinearGradientBrush bg = isDirectory
                    ? new LinearGradientBrush(MediaColor.FromRgb(250, 214, 118), MediaColor.FromRgb(234, 178, 66), 90)
                    : new LinearGradientBrush(MediaColor.FromRgb(206, 178, 250), MediaColor.FromRgb(154, 116, 232), 45);
                dc.DrawRoundedRectangle(bg, null, new Rect(10, 14, 76, 68), 14, 14);
            }
            RenderTargetBitmap rtb = new RenderTargetBitmap(96, 96, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        public static BitmapSource BuildWaterReflectionBitmap(BitmapSource source, string quality)
        {
            if (source == null) return null;
            try
            {
                int targetW;
                bool softBlur;
                if (string.Equals(quality, "low", StringComparison.OrdinalIgnoreCase))
                {
                    targetW = 36;
                    softBlur = false;
                }
                else if (string.Equals(quality, "high", StringComparison.OrdinalIgnoreCase))
                {
                    targetW = 80;
                    softBlur = true;
                }
                else
                {
                    targetW = 56;
                    softBlur = true;
                }

                double scaleX = (double)targetW / Math.Max(1, source.PixelWidth);
                double scaleY = (double)targetW / Math.Max(1, source.PixelHeight);
                TransformedBitmap scaled = new TransformedBitmap(source, new ScaleTransform(scaleX, scaleY));
                FormatConvertedBitmap bgra = new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0);

                int w = bgra.PixelWidth;
                int h = bgra.PixelHeight;
                if (w <= 0 || h <= 0) return null;

                int stride = w * 4;
                byte[] srcPixels = new byte[h * stride];
                bgra.CopyPixels(srcPixels, stride, 0);

                // Find lowest non-transparent row so the reflection sits right beneath the icon's true bottom edge
                int bottomOpaqueRow = h - 1;
                for (int y = h - 1; y >= 0; y--)
                {
                    bool found = false;
                    int rowBase = y * stride;
                    for (int x = 0; x < w; x++)
                    {
                        if (srcPixels[rowBase + x * 4 + 3] > 24)
                        {
                            found = true;
                            break;
                        }
                    }
                    if (found)
                    {
                        bottomOpaqueRow = y;
                        break;
                    }
                }

                // Crisp, clearly visible mirror reflection (~54% of icon height) with gentle glassy fade
                int refH = Math.Max(14, (int)Math.Round(h * 0.54));
                byte[] dstPixels = new byte[refH * stride];

                for (int ry = 0; ry < refH; ry++)
                {
                    int srcY = bottomOpaqueRow - ry;
                    if (srcY < 0) break;

                    double t = (double)ry / Math.Max(1, refH - 1);
                    // Rich glassy fade-out curve: ~0.72 right below waterline gliding smoothly to 0.0
                    double fade = 0.72 * Math.Pow(1.0 - t, 1.15);
                    double sheen = (t < 0.22) ? (1.0 + (1.0 - t / 0.22) * 0.08) : 1.0;

                    int srcRow = srcY * stride;
                    int dstRow = ry * stride;

                    for (int x = 0; x < w; x++)
                    {
                        int idx = srcRow + x * 4;
                        double b = srcPixels[idx];
                        double g = srcPixels[idx + 1];
                        double r = srcPixels[idx + 2];
                        double a = srcPixels[idx + 3];

                        if (softBlur && x > 0 && x < w - 1)
                        {
                            int idxL = srcRow + (x - 1) * 4;
                            int idxR = srcRow + (x + 1) * 4;
                            b = b * 0.58 + srcPixels[idxL] * 0.21 + srcPixels[idxR] * 0.21;
                            g = g * 0.58 + srcPixels[idxL + 1] * 0.21 + srcPixels[idxR + 1] * 0.21;
                            r = r * 0.58 + srcPixels[idxL + 2] * 0.21 + srcPixels[idxR + 2] * 0.21;
                            a = a * 0.58 + srcPixels[idxL + 3] * 0.21 + srcPixels[idxR + 3] * 0.21;
                        }

                        double outAlpha = Math.Min(255.0, a * fade);
                        double premul = outAlpha / 255.0;
                        int dIdx = dstRow + x * 4;
                        dstPixels[dIdx] = (byte)Math.Max(0, Math.Min(255, Math.Round(Math.Min(255.0, b * sheen) * premul)));
                        dstPixels[dIdx + 1] = (byte)Math.Max(0, Math.Min(255, Math.Round(Math.Min(255.0, g * sheen) * premul)));
                        dstPixels[dIdx + 2] = (byte)Math.Max(0, Math.Min(255, Math.Round(Math.Min(255.0, r * sheen) * premul)));
                        dstPixels[dIdx + 3] = (byte)Math.Max(0, Math.Min(255, Math.Round(outAlpha)));
                    }
                }

                BitmapSource result = BitmapSource.Create(w, refH, 96, 96, PixelFormats.Pbgra32, null, dstPixels, stride);
                result.Freeze();
                return result;
            }
            catch
            {
                return null;
            }
        }
    }
}
