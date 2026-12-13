using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace GlassDesk
{
    public static partial class ThemeEngine
    {
        private static string TaskbarFingerprintPath
        {
            get { return Path.Combine(AppDataStore.DataDir, "taskbar_applied.sig"); }
        }

        private static string ComputeStringSha256(string s)
        {
            try
            {
                using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
                {
                    byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""));
                    StringBuilder sb = new StringBuilder(64);
                    for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("X2"));
                    return sb.ToString();
                }
            }
            catch { return ""; }
        }

        private static string ReadCurrentWin11TaskbarFingerprint()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                using (RegistryKey p = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", false))
                {
                    if (p != null)
                    {
                        sb.Append(p.GetValue("EnableTransparency") ?? "").Append('|');
                        sb.Append(p.GetValue("SystemUsesLightTheme") ?? "").Append('|');
                        sb.Append(p.GetValue("ColorPrevalence") ?? "").Append('|');
                    }
                }
                using (RegistryKey a = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", false))
                {
                    if (a != null)
                    {
                        byte[] pal = a.GetValue("AccentPalette") as byte[];
                        if (pal != null) sb.Append(BitConverter.ToString(pal));
                        sb.Append('|').Append(a.GetValue("AccentColorMenu") ?? "");
                    }
                }
                return ComputeStringSha256(sb.ToString());
            }
            catch { return ""; }
        }

        private static void SaveTaskbarFingerprint(string mode, string hash)
        {
            if (string.IsNullOrEmpty(hash)) return;
            try
            {
                AppDataStore.EnsureDirectory(AppDataStore.DataDir);
                File.WriteAllText(TaskbarFingerprintPath, mode + "|" + hash, new UTF8Encoding(false));
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        private static void ClearTaskbarFingerprint()
        {
            try { if (File.Exists(TaskbarFingerprintPath)) File.Delete(TaskbarFingerprintPath); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
        }

        public static bool HasAnyTaskbarBackup()
        {
            return File.Exists(WinTaskbarBackupPath) || File.Exists(TtbBackupPath);
        }

        public static bool DetectTaskbarManualConflict(out string kind)
        {
            kind = "";
            try
            {
                if (!File.Exists(TaskbarFingerprintPath)) return false;
                string raw = File.ReadAllText(TaskbarFingerprintPath, Encoding.UTF8).Trim();
                int sep = raw.IndexOf('|');
                if (sep <= 0 || sep >= raw.Length - 1) return false;
                string mode = raw.Substring(0, sep);
                string expected = raw.Substring(sep + 1);
                if (mode == "win11" && File.Exists(WinTaskbarBackupPath))
                {
                    string actual = ReadCurrentWin11TaskbarFingerprint();
                    if (!string.IsNullOrEmpty(actual) && !string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                    {
                        kind = "Windows 11 Taskbar";
                        return true;
                    }
                }
                else if (mode == "ttb" && File.Exists(TtbBackupPath))
                {
                    List<string> paths = FindAllTranslucentTBSettingsPaths();
                    if (paths.Count > 0 && File.Exists(paths[0]))
                    {
                        string cur = ComputeStringSha256(File.ReadAllText(paths[0], Encoding.UTF8));
                        if (!string.IsNullOrEmpty(cur) && !string.Equals(cur, expected, StringComparison.OrdinalIgnoreCase))
                        {
                            kind = "TranslucentTB";
                            return true;
                        }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            return false;
        }

        public static void DiscardTaskbarBackupsKeepingCurrent()
        {
            try { if (File.Exists(WinTaskbarBackupPath)) File.Delete(WinTaskbarBackupPath); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            try { if (File.Exists(TtbBackupPath)) File.Delete(TtbBackupPath); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "Core"); }
            ClearTaskbarFingerprint();
        }
    }
}
