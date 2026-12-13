using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace GlassDesk
{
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
}
