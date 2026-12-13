using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using Microsoft.Win32;

namespace GlassDesk
{
    public static partial class ThemeEngine
    {
        [DataContract]
        private sealed class WinTaskbarBackup
        {
            [DataMember] public bool HasSystemUsesLightTheme { get; set; }
            [DataMember] public int SystemUsesLightTheme { get; set; }
            [DataMember] public bool HasColorPrevalence { get; set; }
            [DataMember] public int ColorPrevalence { get; set; }
            [DataMember] public bool HasEnableTransparency { get; set; }
            [DataMember] public int EnableTransparency { get; set; }
            [DataMember] public bool HasAccentColorMenu { get; set; }
            [DataMember] public int AccentColorMenu { get; set; }
            [DataMember] public bool HasStartColorMenu { get; set; }
            [DataMember] public int StartColorMenu { get; set; }
            [DataMember] public string AccentPaletteBase64 { get; set; }
            [DataMember] public bool HasDwmAccentColor { get; set; }
            [DataMember] public int DwmAccentColor { get; set; }
            [DataMember] public bool HasDwmColorizationColor { get; set; }
            [DataMember] public int DwmColorizationColor { get; set; }
            [DataMember] public bool HasDwmColorizationAfterglow { get; set; }
            [DataMember] public int DwmColorizationAfterglow { get; set; }
        }

        public static int GetWindowsBuildNumber()
        {
            if (_cachedWinBuild > 0) return _cachedWinBuild;
            try
            {
                using (RegistryKey rk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", false))
                {
                    if (rk != null)
                    {
                        object v = rk.GetValue("CurrentBuildNumber") ?? rk.GetValue("CurrentBuild");
                        int parsed;
                        if (v != null && int.TryParse(v.ToString(), out parsed) && parsed > 0)
                        {
                            _cachedWinBuild = parsed;
                            return _cachedWinBuild;
                        }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            _cachedWinBuild = Environment.OSVersion.Version.Build;
            return _cachedWinBuild;
        }

        private static List<IntPtr> EnumerateTaskbarWindows()
        {
            List<IntPtr> list = new List<IntPtr>();
            IntPtr main = NativeMethods.FindWindow("Shell_TrayWnd", null);
            if (main != IntPtr.Zero) list.Add(main);

            IntPtr sec = IntPtr.Zero;
            for (int guard = 0; guard < 16; guard++)
            {
                sec = NativeMethods.FindWindowEx(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null);
                if (sec == IntPtr.Zero) break;
                list.Add(sec);
            }
            return list;
        }

        private static void ApplySwcaToTaskbars(TaskbarStyleSpec spec)
        {
            // Native SetWindowCompositionAttribute targeting ONLY Explorer's Shell_TrayWnd (Win10 / Win11 21H2 < 22621)
            List<IntPtr> hwnds = EnumerateTaskbarWindows();
            if (hwnds.Count == 0) return;

            NativeMethods.AccentPolicy pol = new NativeMethods.AccentPolicy();
            if (spec == null)
            {
                pol.AccentState = NativeMethods.AccentState.ACCENT_DISABLED;
                pol.AccentFlags = 0;
                pol.GradientColor = 0;
            }
            else if (spec.OpacityPercent <= 2)
            {
                pol.AccentState = (NativeMethods.AccentState)2; // transparent taskbar on Win10 / Win11 21H2
                pol.AccentFlags = 2;
                pol.GradientColor = 0x00000000u;
            }
            else if (spec.OpacityPercent >= 98)
            {
                pol.AccentState = NativeMethods.AccentState.ACCENT_ENABLE_GRADIENT;
                pol.AccentFlags = 2;
                pol.GradientColor = 0xFF000000u | ((uint)spec.B << 16) | ((uint)spec.G << 8) | spec.R;
            }
            else
            {
                // Clamp alpha >= 16 so Windows 10 acrylic never falls back to opaque black
                byte a = spec.IsLiquid
                    ? (byte)Math.Max(16, Math.Min(230, (int)spec.Alpha))
                    : (byte)Math.Max(22, Math.Min(246, (int)spec.Alpha));
                pol.AccentState = NativeMethods.AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND;
                pol.AccentFlags = 2;
                pol.GradientColor = ((uint)a << 24) | ((uint)spec.B << 16) | ((uint)spec.G << 8) | spec.R;
            }

            int size = Marshal.SizeOf(typeof(NativeMethods.AccentPolicy));
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(pol, ptr, false);
                NativeMethods.WindowCompositionAttributeData data = new NativeMethods.WindowCompositionAttributeData();
                data.Attribute = 19;
                data.Data = ptr;
                data.SizeOfData = size;
                for (int i = 0; i < hwnds.Count; i++)
                {
                    try { NativeMethods.SetWindowCompositionAttribute(hwnds[i], ref data); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        private static void StartSwcaKeepAlive()
        {
            if (_swcaKeepAliveTimer != null) return;
            _swcaKeepAliveTimer = new System.Threading.Timer(delegate
            {
                TaskbarStyleSpec snap = _activeSwcaSpec;
                if (snap == null) return;
                if (IsTranslucentTBRunning()) return;
                try { ApplySwcaToTaskbars(snap); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            }, null, 450, 450);
        }

        private static void StopSwcaKeepAlive(bool resetTaskbar)
        {
            _activeSwcaSpec = null;
            if (_swcaKeepAliveTimer != null)
            {
                try { _swcaKeepAliveTimer.Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                _swcaKeepAliveTimer = null;
            }
            if (resetTaskbar && _swcaApplied)
            {
                _swcaApplied = false;
                try { ApplySwcaToTaskbars(null); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            }
        }

        private static void BroadcastImmersiveColorChange()
        {
            try
            {
                IntPtr res;
                NativeMethods.SendMessageTimeout(
                    new IntPtr(0xFFFF),
                    0x001A, // WM_SETTINGCHANGE
                    IntPtr.Zero,
                    "ImmersiveColorSet",
                    0x0002, // SMTO_ABORTIFHUNG
                    800,
                    out res);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        private static void EnsureWin11RegistryBackup()
        {
            if (File.Exists(WinTaskbarBackupPath)) return;
            try
            {
                WinTaskbarBackup bk = new WinTaskbarBackup();
                using (RegistryKey p = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (p != null)
                    {
                        object v1 = p.GetValue("SystemUsesLightTheme");
                        if (v1 is int) { bk.HasSystemUsesLightTheme = true; bk.SystemUsesLightTheme = (int)v1; }
                        object v2 = p.GetValue("ColorPrevalence");
                        if (v2 is int) { bk.HasColorPrevalence = true; bk.ColorPrevalence = (int)v2; }
                        object v3 = p.GetValue("EnableTransparency");
                        if (v3 is int) { bk.HasEnableTransparency = true; bk.EnableTransparency = (int)v3; }
                    }
                }
                using (RegistryKey a = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", false))
                {
                    if (a != null)
                    {
                        object v1 = a.GetValue("AccentColorMenu");
                        if (v1 is int) { bk.HasAccentColorMenu = true; bk.AccentColorMenu = (int)v1; }
                        object v2 = a.GetValue("StartColorMenu");
                        if (v2 is int) { bk.HasStartColorMenu = true; bk.StartColorMenu = (int)v2; }
                        byte[] pal = a.GetValue("AccentPalette") as byte[];
                        if (pal != null && pal.Length > 0) bk.AccentPaletteBase64 = Convert.ToBase64String(pal);
                    }
                }
                using (RegistryKey d = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM", false))
                {
                    if (d != null)
                    {
                        object v1 = d.GetValue("AccentColor");
                        if (v1 is int) { bk.HasDwmAccentColor = true; bk.DwmAccentColor = (int)v1; }
                        object v2 = d.GetValue("ColorizationColor");
                        if (v2 is int) { bk.HasDwmColorizationColor = true; bk.DwmColorizationColor = (int)v2; }
                        object v3 = d.GetValue("ColorizationAfterglow");
                        if (v3 is int) { bk.HasDwmColorizationAfterglow = true; bk.DwmColorizationAfterglow = (int)v3; }
                    }
                }

                AppDataStore.EnsureDirectory(AppDataStore.DataDir);
                string tmp = WinTaskbarBackupPath + ".tmp";
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(WinTaskbarBackup));
                using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    ser.WriteObject(fs, bk);
                }
                if (!File.Exists(WinTaskbarBackupPath))
                {
                    File.Move(tmp, WinTaskbarBackupPath);
                }
                else
                {
                    try { File.Delete(tmp); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        private static void ApplyWin11NativeTaskbarAccent(TaskbarStyleSpec spec)
        {
            if (spec == null) return;
            string key = string.Format("{0},{1},{2},{3}", spec.R, spec.G, spec.B, spec.OpacityPercent / 5);
            if (string.Equals(_lastWin11AccentKey, key, StringComparison.Ordinal) && File.Exists(WinTaskbarBackupPath))
            {
                return;
            }
            try
            {
                EnsureWin11RegistryBackup();
                byte[] origPal = null;
                using (RegistryKey aRead = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", false))
                {
                    if (aRead != null) origPal = aRead.GetValue("AccentPalette") as byte[];
                }

                uint accentMenuAbgr, startMenuAbgr, dwmColorArgb;
                byte[] nextPal = BuildWin11AccentPalette(
                    spec.R, spec.G, spec.B, spec.OpacityPercent, origPal,
                    out accentMenuAbgr, out startMenuAbgr, out dwmColorArgb);

                // Keep AppsUseLightTheme untouched; only enable translucent tinted accent on taskbar/Start chrome
                using (RegistryKey p = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (p != null)
                    {
                        p.SetValue("EnableTransparency", 1, RegistryValueKind.DWord);
                        p.SetValue("SystemUsesLightTheme", 0, RegistryValueKind.DWord);
                        p.SetValue("ColorPrevalence", 1, RegistryValueKind.DWord);
                    }
                }
                using (RegistryKey a = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    if (a != null)
                    {
                        a.SetValue("AccentPalette", nextPal, RegistryValueKind.Binary);
                        a.SetValue("AccentColorMenu", unchecked((int)accentMenuAbgr), RegistryValueKind.DWord);
                        a.SetValue("StartColorMenu", unchecked((int)startMenuAbgr), RegistryValueKind.DWord);
                    }
                }
                using (RegistryKey d = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\DWM"))
                {
                    if (d != null)
                    {
                        d.SetValue("AccentColor", unchecked((int)accentMenuAbgr), RegistryValueKind.DWord);
                        d.SetValue("ColorizationColor", unchecked((int)dwmColorArgb), RegistryValueKind.DWord);
                        d.SetValue("ColorizationAfterglow", unchecked((int)dwmColorArgb), RegistryValueKind.DWord);
                    }
                }

                _lastWin11AccentKey = key;
                SaveTaskbarFingerprint("win11", ReadCurrentWin11TaskbarFingerprint());
                BroadcastImmersiveColorChange();
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        private static bool RestoreWin11RegistryBackup(bool broadcast)
        {
            if (!File.Exists(WinTaskbarBackupPath)) return false;
            try
            {
                WinTaskbarBackup bk = null;
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(WinTaskbarBackup));
                using (FileStream fs = new FileStream(WinTaskbarBackupPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    bk = ser.ReadObject(fs) as WinTaskbarBackup;
                }
                if (bk != null)
                {
                    using (RegistryKey p = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", true))
                    {
                        if (p != null)
                        {
                            if (bk.HasSystemUsesLightTheme) p.SetValue("SystemUsesLightTheme", bk.SystemUsesLightTheme, RegistryValueKind.DWord);
                            if (bk.HasColorPrevalence) p.SetValue("ColorPrevalence", bk.ColorPrevalence, RegistryValueKind.DWord);
                            if (bk.HasEnableTransparency) p.SetValue("EnableTransparency", bk.EnableTransparency, RegistryValueKind.DWord);
                        }
                    }
                    using (RegistryKey a = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", true))
                    {
                        if (a != null)
                        {
                            if (!string.IsNullOrEmpty(bk.AccentPaletteBase64))
                            {
                                a.SetValue("AccentPalette", Convert.FromBase64String(bk.AccentPaletteBase64), RegistryValueKind.Binary);
                            }
                            if (bk.HasAccentColorMenu) a.SetValue("AccentColorMenu", bk.AccentColorMenu, RegistryValueKind.DWord);
                            if (bk.HasStartColorMenu) a.SetValue("StartColorMenu", bk.StartColorMenu, RegistryValueKind.DWord);
                        }
                    }
                    using (RegistryKey d = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM", true))
                    {
                        if (d != null)
                        {
                            if (bk.HasDwmAccentColor) d.SetValue("AccentColor", bk.DwmAccentColor, RegistryValueKind.DWord);
                            if (bk.HasDwmColorizationColor) d.SetValue("ColorizationColor", bk.DwmColorizationColor, RegistryValueKind.DWord);
                            if (bk.HasDwmColorizationAfterglow) d.SetValue("ColorizationAfterglow", bk.DwmColorizationAfterglow, RegistryValueKind.DWord);
                        }
                    }
                }
                try { File.Delete(WinTaskbarBackupPath); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
                _lastWin11AccentKey = null;
                if (broadcast) BroadcastImmersiveColorChange();
                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
