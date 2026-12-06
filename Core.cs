using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    #region Unified Configuration

    [DataContract]
    public class DockItemConfig
    {
        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public string Path { get; set; }

        [DataMember]
        public string OriginalDesktopPath { get; set; }

        [DataMember]
        public bool RemovedFromDesktop { get; set; }
    }

    public class DesktopShortcutCandidate
    {
        public string Name { get; set; }
        public string SourcePath { get; set; }
        public bool IsPublicDesktop { get; set; }
        public bool IsSelected { get; set; }
    }

    [DataContract]
    public class ThemeSettings
    {
        [DataMember]
        public string ColorPreset { get; set; }

        [DataMember]
        public string CustomHex { get; set; }

        [DataMember]
        public string FrostLevel { get; set; }

        [DataMember]
        public bool SyncAll { get; set; }

        [DataMember]
        public bool SyncTaskbar { get; set; }

        public static ThemeSettings CreateDefault()
        {
            ThemeSettings t = new ThemeSettings();
            t.ColorPreset = "lavender";
            t.CustomHex = "#F4A261";
            t.FrostLevel = "clear";
            t.SyncAll = true;
            t.SyncTaskbar = true;
            return t;
        }

        public ThemeSettings Clone()
        {
            ThemeSettings c = new ThemeSettings();
            c.ColorPreset = this.ColorPreset;
            c.CustomHex = this.CustomHex;
            c.FrostLevel = this.FrostLevel;
            c.SyncAll = this.SyncAll;
            c.SyncTaskbar = this.SyncTaskbar;
            return c;
        }
    }

    [DataContract]
    public class DockSettings
    {
        [DataMember]
        public bool Visible { get; set; }

        [DataMember]
        public List<DockItemConfig> Items { get; set; }

        [DataMember]
        public double Left { get; set; }

        [DataMember]
        public double Top { get; set; }

        [DataMember]
        public double Width { get; set; }

        [DataMember]
        public double Speed { get; set; }

        [DataMember]
        public int Direction { get; set; }

        [DataMember]
        public bool PinToDesktop { get; set; }

        [DataMember]
        public bool Locked { get; set; }

        [DataMember]
        public bool Paused { get; set; }

        [DataMember]
        public ThemeSettings LocalTheme { get; set; }

        public static DockSettings CreateDefault()
        {
            DockSettings d = new DockSettings();
            d.Visible = true;
            d.Items = new List<DockItemConfig>();
            d.Left = -99999;
            d.Top = -99999;
            d.Width = 820;
            d.Speed = 48.0;
            d.Direction = 1;
            d.PinToDesktop = true;
            d.Locked = false;
            d.Paused = false;
            d.LocalTheme = ThemeSettings.CreateDefault();
            return d;
        }
    }

    [DataContract]
    public class FileBoxSettings
    {
        [DataMember]
        public bool Visible { get; set; }

        [DataMember]
        public string StoragePath { get; set; }

        [DataMember]
        public double Left { get; set; }

        [DataMember]
        public double Top { get; set; }

        [DataMember]
        public bool PinToDesktop { get; set; }

        [DataMember]
        public bool Locked { get; set; }

        [DataMember]
        public string SortMode { get; set; }

        [DataMember]
        public ThemeSettings LocalTheme { get; set; }

        public static FileBoxSettings CreateDefault()
        {
            FileBoxSettings f = new FileBoxSettings();
            f.Visible = true;
            f.StoragePath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "桌面文件收纳箱");
            f.Left = -99999;
            f.Top = -99999;
            f.PinToDesktop = true;
            f.Locked = false;
            f.SortMode = "folders_recent";
            f.LocalTheme = ThemeSettings.CreateDefault();
            return f;
        }
    }

    [DataContract]
    public class GlassDeskConfig
    {
        [DataMember]
        public ThemeSettings GlobalTheme { get; set; }

        [DataMember]
        public DockSettings Dock { get; set; }

        [DataMember]
        public FileBoxSettings FileBox { get; set; }

        [DataMember]
        public bool Initialized { get; set; }

        public static GlassDeskConfig CreateDefault()
        {
            GlassDeskConfig cfg = new GlassDeskConfig();
            cfg.GlobalTheme = ThemeSettings.CreateDefault();
            cfg.Dock = DockSettings.CreateDefault();
            cfg.FileBox = FileBoxSettings.CreateDefault();
            cfg.Initialized = false;
            return cfg;
        }
    }

    public static class AppDataStore
    {
        public static string DataDir
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "GlassDesk");
                if (!Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch { }
                }
                return dir;
            }
        }

        public static string ConfigPath
        {
            get { return Path.Combine(DataDir, "config.json"); }
        }

        public static string ManagedShortcutsDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "shortcuts");
                if (!Directory.Exists(dir))
                {
                    try { Directory.CreateDirectory(dir); } catch { }
                }
                return dir;
            }
        }

        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public static GlassDeskConfig Load()
        {
            try
            {
                if (File.Exists(ConfigPath))
                {
                    byte[] bytes = File.ReadAllBytes(ConfigPath);
                    int offset = (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) ? 3 : 0;
                    using (MemoryStream ms = new MemoryStream(bytes, offset, bytes.Length - offset))
                    {
                        DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(GlassDeskConfig));
                        GlassDeskConfig cfg = ser.ReadObject(ms) as GlassDeskConfig;
                        if (cfg != null)
                        {
                            Normalize(cfg);
                            return cfg;
                        }
                    }
                }
            }
            catch
            {
            }

            GlassDeskConfig def = GlassDeskConfig.CreateDefault();
            def.Initialized = false;
            EnsureDirectory(def.FileBox.StoragePath);
            return def;
        }

        private static void Normalize(GlassDeskConfig cfg)
        {
            if (cfg.GlobalTheme == null) cfg.GlobalTheme = ThemeSettings.CreateDefault();
            if (string.IsNullOrEmpty(cfg.GlobalTheme.ColorPreset)) cfg.GlobalTheme.ColorPreset = "lavender";
            if (string.IsNullOrEmpty(cfg.GlobalTheme.CustomHex)) cfg.GlobalTheme.CustomHex = "#F4A261";
            if (string.IsNullOrEmpty(cfg.GlobalTheme.FrostLevel)) cfg.GlobalTheme.FrostLevel = "clear";

            if (cfg.Dock == null) cfg.Dock = DockSettings.CreateDefault();
            if (cfg.Dock.Items == null) cfg.Dock.Items = new List<DockItemConfig>();
            if (cfg.Dock.Width < 320 || cfg.Dock.Width > 3000) cfg.Dock.Width = 820;
            if (cfg.Dock.Speed <= 0 || cfg.Dock.Speed > 500) cfg.Dock.Speed = 48.0;
            if (cfg.Dock.Direction != 1 && cfg.Dock.Direction != -1) cfg.Dock.Direction = 1;
            if (cfg.Dock.LocalTheme == null) cfg.Dock.LocalTheme = cfg.GlobalTheme.Clone();

            if (cfg.FileBox == null) cfg.FileBox = FileBoxSettings.CreateDefault();
            if (string.IsNullOrEmpty(cfg.FileBox.StoragePath))
            {
                cfg.FileBox.StoragePath = FileBoxSettings.CreateDefault().StoragePath;
            }
            if (string.IsNullOrEmpty(cfg.FileBox.SortMode)) cfg.FileBox.SortMode = "folders_recent";
            if (cfg.FileBox.LocalTheme == null) cfg.FileBox.LocalTheme = cfg.GlobalTheme.Clone();

            EnsureDirectory(cfg.FileBox.StoragePath);
        }

        public static void EnsureDirectory(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && !Directory.Exists(path))
                {
                    Directory.CreateDirectory(path);
                }
            }
            catch
            {
            }
        }

        public static void Save(GlassDeskConfig cfg)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(GlassDeskConfig));
                    ser.WriteObject(ms, cfg);
                    string json = Utf8NoBom.GetString(ms.ToArray());
                    File.WriteAllText(ConfigPath, json, Utf8NoBom);
                }
            }
            catch
            {
            }
        }

        public static string ImportIfShortcut(string sourcePath)
        {
            if (string.IsNullOrEmpty(sourcePath)) return sourcePath;
            try
            {
                string ext = Path.GetExtension(sourcePath);
                if (string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase))
                {
                    string targetDir = ManagedShortcutsDir;
                    string fullSrc = Path.GetFullPath(sourcePath);
                    string fullDir = Path.GetFullPath(targetDir);
                    if (fullSrc.StartsWith(fullDir, StringComparison.OrdinalIgnoreCase))
                    {
                        return sourcePath;
                    }
                    string fileName = Path.GetFileName(sourcePath);
                    string destPath = Path.Combine(targetDir, fileName);
                    File.Copy(sourcePath, destPath, true);
                    return destPath;
                }
            }
            catch
            {
            }
            return sourcePath;
        }

        public static List<DesktopShortcutCandidate> ScanRawDesktopShortcuts()
        {
            List<DesktopShortcutCandidate> result = new List<DesktopShortcutCandidate>();
            HashSet<string> seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string userDesktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            string pubDesktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
            string[] dirs = new string[] { userDesktop, pubDesktop };
            string[] allowedExts = new string[] { ".lnk", ".url" };

            for (int d = 0; d < dirs.Length; d++)
            {
                string dir = dirs[d];
                bool isPublic = (d == 1);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;

                string[] files;
                try { files = Directory.GetFiles(dir); }
                catch { continue; }

                Array.Sort(files, StringComparer.CurrentCultureIgnoreCase);

                for (int i = 0; i < files.Length; i++)
                {
                    string file = files[i];
                    string ext = Path.GetExtension(file);
                    bool ok = false;
                    for (int e = 0; e < allowedExts.Length; e++)
                    {
                        if (string.Equals(ext, allowedExts[e], StringComparison.OrdinalIgnoreCase))
                        {
                            ok = true;
                            break;
                        }
                    }
                    if (!ok) continue;

                    string cleanName = CleanDisplayName(file);
                    if (string.IsNullOrEmpty(cleanName)) continue;
                    if (IsSelfName(cleanName)) continue;
                    if (seenNames.Contains(cleanName)) continue;
                    seenNames.Add(cleanName);

                    DesktopShortcutCandidate cand = new DesktopShortcutCandidate();
                    cand.Name = cleanName;
                    cand.SourcePath = file;
                    cand.IsPublicDesktop = isPublic;
                    cand.IsSelected = true;
                    result.Add(cand);
                }
            }
            return result;
        }

        public static bool VerifyShortcutUsable(string managedPath)
        {
            if (string.IsNullOrEmpty(managedPath) || !File.Exists(managedPath)) return false;
            try
            {
                FileInfo fi = new FileInfo(managedPath);
                if (fi.Length == 0) return false;

                string ext = Path.GetExtension(managedPath);
                if (string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase))
                {
                    string text = File.ReadAllText(managedPath, Encoding.UTF8);
                    return text.IndexOf("URL=", StringComparison.OrdinalIgnoreCase) >= 0;
                }

                if (string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                    if (shellType == null) return true;
                    object shell = Activator.CreateInstance(shellType);
                    try
                    {
                        object sc = shellType.InvokeMember(
                            "CreateShortcut",
                            System.Reflection.BindingFlags.InvokeMethod,
                            null,
                            shell,
                            new object[] { managedPath });
                        if (sc == null) return false;
                        try
                        {
                            string target = sc.GetType().InvokeMember(
                                "TargetPath",
                                System.Reflection.BindingFlags.GetProperty,
                                null,
                                sc,
                                null) as string;
                            if (string.IsNullOrEmpty(target))
                            {
                                // Some MSI / UWP advertised shortcuts have empty TargetPath but valid shell link data
                                return fi.Length >= 128;
                            }
                            string expanded = Environment.ExpandEnvironmentVariables(target);
                            return File.Exists(expanded) || Directory.Exists(expanded);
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

                return true;
            }
            catch
            {
                return false;
            }
        }

        public static int RemoveDesktopShortcutsSafely(List<string> desktopPaths)
        {
            if (desktopPaths == null || desktopPaths.Count == 0) return 0;

            int removedCount = 0;
            List<string> needElevation = new List<string>();

            for (int i = 0; i < desktopPaths.Count; i++)
            {
                string p = desktopPaths[i];
                if (string.IsNullOrEmpty(p) || !File.Exists(p)) continue;
                try
                {
                    File.Delete(p);
                    if (!File.Exists(p)) removedCount++;
                }
                catch (UnauthorizedAccessException)
                {
                    needElevation.Add(p);
                }
                catch
                {
                }
            }

            if (needElevation.Count > 0)
            {
                try
                {
                    string tempBat = Path.Combine(Path.GetTempPath(), "glassdesk_clean_" + Guid.NewGuid().ToString("N") + ".cmd");
                    StringBuilder sb = new StringBuilder();
                    sb.AppendLine("@echo off");
                    sb.AppendLine("chcp 65001 >nul");
                    for (int i = 0; i < needElevation.Count; i++)
                    {
                        sb.AppendLine("del /f /q \"" + needElevation[i].Replace("\"", "") + "\"");
                    }
                    File.WriteAllText(tempBat, sb.ToString(), new UTF8Encoding(false));

                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = "cmd.exe";
                    psi.Arguments = "/c \"" + tempBat + "\"";
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    psi.WindowStyle = ProcessWindowStyle.Hidden;

                    Process proc = Process.Start(psi);
                    if (proc != null)
                    {
                        proc.WaitForExit(10000);
                    }
                    try { File.Delete(tempBat); } catch { }

                    for (int i = 0; i < needElevation.Count; i++)
                    {
                        if (!File.Exists(needElevation[i])) removedCount++;
                    }
                }
                catch
                {
                    // User cancelled UAC prompt; keep Public Desktop icons intact safely
                }
            }

            return removedCount;
        }

        public static bool RestoreShortcutToDesktop(DockItemConfig item)
        {
            if (item == null || string.IsNullOrEmpty(item.Path) || !File.Exists(item.Path)) return false;
            try
            {
                string targetPath = item.OriginalDesktopPath;
                if (string.IsNullOrEmpty(targetPath))
                {
                    string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    targetPath = Path.Combine(desktop, Path.GetFileName(item.Path));
                }
                string parentDir = Path.GetDirectoryName(targetPath);
                if (string.IsNullOrEmpty(parentDir) || !Directory.Exists(parentDir))
                {
                    targetPath = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        Path.GetFileName(item.Path));
                }
                try
                {
                    File.Copy(item.Path, targetPath, true);
                }
                catch (UnauthorizedAccessException)
                {
                    // Fallback to user's own desktop if Public Desktop requires admin
                    string fallback = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        Path.GetFileName(item.Path));
                    File.Copy(item.Path, fallback, true);
                }
                item.RemovedFromDesktop = false;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static List<DockItemConfig> ScanDesktopShortcuts()
        {
            List<DockItemConfig> result = new List<DockItemConfig>();
            HashSet<string> seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string[] dirs = new string[]
            {
                ManagedShortcutsDir,
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
            };

            string[] allowedExts = new string[] { ".lnk", ".url", ".exe" };

            for (int d = 0; d < dirs.Length; d++)
            {
                string dir = dirs[d];
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;

                string[] files;
                try { files = Directory.GetFiles(dir); }
                catch { continue; }

                Array.Sort(files, StringComparer.CurrentCultureIgnoreCase);

                for (int i = 0; i < files.Length; i++)
                {
                    string file = files[i];
                    string ext = Path.GetExtension(file);
                    bool ok = false;
                    for (int e = 0; e < allowedExts.Length; e++)
                    {
                        if (string.Equals(ext, allowedExts[e], StringComparison.OrdinalIgnoreCase))
                        {
                            ok = true;
                            break;
                        }
                    }
                    if (!ok) continue;

                    string cleanName = CleanDisplayName(file);
                    if (string.IsNullOrEmpty(cleanName)) continue;
                    if (IsSelfName(cleanName)) continue;
                    if (seenNames.Contains(cleanName)) continue;
                    seenNames.Add(cleanName);

                    string managedPath = ImportIfShortcut(file);
                    DockItemConfig item = new DockItemConfig();
                    item.Name = cleanName;
                    item.Path = managedPath;
                    result.Add(item);
                }
            }

            return result;
        }

        public static bool IsSelfName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("GlassDesk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("琉璃桌面", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("淡紫磨砂传送带", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("淡紫文件收纳箱", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("LavenderConveyorDock", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("LavenderFileBox", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string CleanDisplayName(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string name = Path.GetFileNameWithoutExtension(path);
            if (string.IsNullOrEmpty(name))
            {
                name = Path.GetFileName(path.TrimEnd('\\', '/'));
            }
            if (!string.IsNullOrEmpty(name) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                name = name.Substring(0, name.Length - 4);
            }
            return name ?? "";
        }
    }

    #endregion

    #region Theme System (Multi-Color + Instant In-Process Sync + Optional Taskbar Sync)

    public class ColorPresetDef
    {
        public string Key { get; set; }
        public string DisplayName { get; set; }
        public byte R { get; set; }
        public byte G { get; set; }
        public byte B { get; set; }

        public ColorPresetDef(string key, string displayName, byte r, byte g, byte b)
        {
            Key = key;
            DisplayName = displayName;
            R = r;
            G = g;
            B = b;
        }
    }

    public class ResolvedGlassStyle
    {
        public byte R { get; set; }
        public byte G { get; set; }
        public byte B { get; set; }
        public bool IsTransparentMode { get; set; }
        public bool IsDarkBackground { get; set; }
        public uint DwmAbgrColor { get; set; }
        public uint DwmBorderBgr { get; set; }
        public MediaBrush OuterBackground { get; set; }
        public MediaBrush OuterBorderBrush { get; set; }
        public MediaBrush PrimaryTextBrush { get; set; }
        public MediaBrush SecondaryTextBrush { get; set; }
        public MediaBrush AccentSolidBrush { get; set; }
        public MediaBrush HeaderBgBrush { get; set; }
        public MediaBrush HeaderBorderBrush { get; set; }
        public MediaBrush BadgeBgBrush { get; set; }
        public MediaBrush DropOverlayBgBrush { get; set; }
        public string TaskbarRgbaHex { get; set; }
    }

    public static class ThemeEngine
    {
        public static readonly ColorPresetDef[] Presets = new ColorPresetDef[]
        {
            new ColorPresetDef("lavender",      "薰衣草淡紫", 184, 146, 240),
            new ColorPresetDef("sunset_orange", "落日暖橙",   244, 162,  97),
            new ColorPresetDef("cream_white",   "奶油米白",   245, 238, 219),
            new ColorPresetDef("sakura_pink",   "樱花粉桃",   244, 168, 200),
            new ColorPresetDef("ice_blue",      "海盐冰蓝",   138, 198, 242),
            new ColorPresetDef("mint_green",    "薄荷抹茶",   146, 223, 196),
            new ColorPresetDef("mist_gray",     "琉璃浅灰",   210, 214, 224),
            new ColorPresetDef("obsidian_dark", "曜石烟黑",    40,  42,  54)
        };

        public static void ResolveRgb(string presetKey, string customHex, out byte r, out byte g, out byte b)
        {
            if (string.Equals(presetKey, "custom", StringComparison.OrdinalIgnoreCase))
            {
                if (TryParseHexRgb(customHex, out r, out g, out b)) return;
            }
            for (int i = 0; i < Presets.Length; i++)
            {
                if (string.Equals(Presets[i].Key, presetKey, StringComparison.OrdinalIgnoreCase))
                {
                    r = Presets[i].R; g = Presets[i].G; b = Presets[i].B;
                    return;
                }
            }
            r = 184; g = 146; b = 240;
        }

        public static bool TryParseHexRgb(string hex, out byte r, out byte g, out byte b)
        {
            r = 184; g = 146; b = 240;
            if (string.IsNullOrEmpty(hex)) return false;
            string s = hex.Trim();
            if (s.StartsWith("#")) s = s.Substring(1);
            if (s.Length != 6 && s.Length != 8) return false;
            try
            {
                r = Convert.ToByte(s.Substring(0, 2), 16);
                g = Convert.ToByte(s.Substring(2, 2), 16);
                b = Convert.ToByte(s.Substring(4, 2), 16);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static ResolvedGlassStyle Resolve(ThemeSettings state)
        {
            if (state == null) state = ThemeSettings.CreateDefault();

            byte r, g, b;
            ResolveRgb(state.ColorPreset, state.CustomHex, out r, out g, out b);

            string frost = state.FrostLevel ?? "clear";
            bool isNone = string.Equals(frost, "none", StringComparison.OrdinalIgnoreCase);

            byte dwmAlpha, tbAlpha, wpfTopAlpha, wpfBotAlpha, borderAlpha;
            if (isNone)
            {
                dwmAlpha = 0x00; tbAlpha = 0x00; wpfTopAlpha = 0; wpfBotAlpha = 0; borderAlpha = 0;
            }
            else if (string.Equals(frost, "ice", StringComparison.OrdinalIgnoreCase))
            {
                dwmAlpha = 0x22; tbAlpha = 0x30; wpfTopAlpha = 10; wpfBotAlpha = 4; borderAlpha = 75;
            }
            else if (string.Equals(frost, "soft", StringComparison.OrdinalIgnoreCase))
            {
                dwmAlpha = 0x62; tbAlpha = 0x78; wpfTopAlpha = 26; wpfBotAlpha = 12; borderAlpha = 118;
            }
            else if (string.Equals(frost, "rich", StringComparison.OrdinalIgnoreCase))
            {
                dwmAlpha = 0x92; tbAlpha = 0xA6; wpfTopAlpha = 38; wpfBotAlpha = 20; borderAlpha = 140;
            }
            else
            {
                dwmAlpha = 0x3C; tbAlpha = 0x52; wpfTopAlpha = 16; wpfBotAlpha = 6; borderAlpha = 98;
            }

            double luma = 0.299 * r + 0.587 * g + 0.114 * b;
            bool isDark = isNone || (luma < 118.0);

            ResolvedGlassStyle res = new ResolvedGlassStyle();
            res.R = r; res.G = g; res.B = b;
            res.IsTransparentMode = isNone;
            res.IsDarkBackground = isDark;
            res.DwmAbgrColor = ((uint)dwmAlpha << 24) | ((uint)b << 16) | ((uint)g << 8) | (uint)r;

            byte br = (byte)Math.Min(255, r + 35);
            byte bg = (byte)Math.Min(255, g + 35);
            byte bb = (byte)Math.Min(255, b + 35);
            res.DwmBorderBgr = isNone ? 0xFFFFFFFE : (((uint)bb << 16) | ((uint)bg << 8) | (uint)br);

            if (isNone)
            {
                res.OuterBackground = MediaBrushes.Transparent;
                res.OuterBorderBrush = MediaBrushes.Transparent;
            }
            else
            {
                byte hiR = (byte)Math.Min(255, r + 32);
                byte hiG = (byte)Math.Min(255, g + 32);
                byte hiB = (byte)Math.Min(255, b + 32);
                res.OuterBackground = new LinearGradientBrush(
                    MediaColor.FromArgb(wpfTopAlpha, hiR, hiG, hiB),
                    MediaColor.FromArgb(wpfBotAlpha, r, g, b),
                    90);
                res.OuterBorderBrush = new SolidColorBrush(
                    isDark
                        ? MediaColor.FromArgb((byte)Math.Min(110, (int)borderAlpha), 255, 255, 255)
                        : MediaColor.FromArgb(borderAlpha, 255, 255, 255));
            }

            if (isDark)
            {
                res.PrimaryTextBrush = new SolidColorBrush(MediaColor.FromArgb(245, 250, 250, 255));
                res.SecondaryTextBrush = new SolidColorBrush(MediaColor.FromArgb(195, 224, 224, 236));
                res.HeaderBgBrush = new SolidColorBrush(MediaColor.FromArgb(24, 255, 255, 255));
                res.HeaderBorderBrush = new SolidColorBrush(MediaColor.FromArgb(42, 255, 255, 255));
                res.BadgeBgBrush = new SolidColorBrush(MediaColor.FromArgb(52, 255, 255, 255));
            }
            else
            {
                byte tr = (byte)(r * 0.22);
                byte tg = (byte)(g * 0.20);
                byte tb = (byte)(b * 0.24);
                res.PrimaryTextBrush = new SolidColorBrush(MediaColor.FromArgb(242, tr, tg, tb));
                res.SecondaryTextBrush = new SolidColorBrush(MediaColor.FromArgb(185, (byte)Math.Min(255, tr + 26), (byte)Math.Min(255, tg + 22), (byte)Math.Min(255, tb + 28)));
                res.HeaderBgBrush = new SolidColorBrush(MediaColor.FromArgb(26, 255, 255, 255));
                res.HeaderBorderBrush = new SolidColorBrush(MediaColor.FromArgb(62, 255, 255, 255));
                res.BadgeBgBrush = new SolidColorBrush(MediaColor.FromArgb(80, 255, 255, 255));
            }

            res.AccentSolidBrush = new SolidColorBrush(MediaColor.FromArgb(210, r, g, b));
            res.DropOverlayBgBrush = new SolidColorBrush(MediaColor.FromArgb(160, r, g, b));
            res.TaskbarRgbaHex = string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", r, g, b, tbAlpha);
            return res;
        }

        public static bool IsTranslucentTBInstalled()
        {
            try
            {
                string ttbPath = GetTranslucentTBSettingsPath();
                return !string.IsNullOrEmpty(ttbPath) && File.Exists(ttbPath);
            }
            catch
            {
                return false;
            }
        }

        private static string GetTranslucentTBSettingsPath()
        {
            string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(
                localApp,
                @"Packages\28017CharlesMilette.TranslucentTB_v826wp6bftszj\RoamingState\settings.json");
        }

        public static void SyncTranslucentTB(string rgbaHex)
        {
            try
            {
                string ttbPath = GetTranslucentTBSettingsPath();
                if (!File.Exists(ttbPath)) return;

                string content = File.ReadAllText(ttbPath, Encoding.UTF8);
                string updated = Regex.Replace(
                    content,
                    @"(""desktop_appearance""\s*:\s*\{[^{}]*?""color""\s*:\s*"")#[0-9A-Fa-f]{6,8}("")",
                    "$1" + rgbaHex + "$2",
                    RegexOptions.Singleline);

                if (!string.Equals(updated, content, StringComparison.Ordinal))
                {
                    File.WriteAllText(ttbPath, updated, new UTF8Encoding(false));
                }
            }
            catch
            {
            }
        }

        public static void PopulateWpfThemeMenus(
            MenuItem colorMenu,
            MenuItem frostMenu,
            ThemeSettings activeTheme,
            bool syncAll,
            bool syncTaskbar,
            Action<ThemeSettings, bool, bool> onApply,
            Action onOpenCustomPicker)
        {
            colorMenu.Items.Clear();
            frostMenu.Items.Clear();

            for (int i = 0; i < Presets.Length; i++)
            {
                ColorPresetDef preset = Presets[i];
                MenuItem mi = new MenuItem();
                mi.Header = preset.DisplayName;
                mi.IsCheckable = true;
                mi.IsChecked = string.Equals(activeTheme.ColorPreset, preset.Key, StringComparison.OrdinalIgnoreCase);
                mi.Icon = CreateSwatchIcon(preset.R, preset.G, preset.B);
                mi.Click += delegate
                {
                    ThemeSettings next = activeTheme.Clone();
                    next.ColorPreset = preset.Key;
                    onApply(next, syncAll, syncTaskbar);
                };
                colorMenu.Items.Add(mi);
            }

            colorMenu.Items.Add(new Separator());

            byte cr, cg, cb;
            TryParseHexRgb(activeTheme.CustomHex, out cr, out cg, out cb);
            MenuItem customMi = new MenuItem();
            customMi.Header = "自定义实时取色...";
            customMi.IsCheckable = true;
            customMi.IsChecked = string.Equals(activeTheme.ColorPreset, "custom", StringComparison.OrdinalIgnoreCase);
            customMi.Icon = CreateSwatchIcon(cr, cg, cb);
            customMi.Click += delegate
            {
                if (onOpenCustomPicker != null)
                {
                    onOpenCustomPicker();
                    return;
                }
                using (Forms.ColorDialog dlg = new Forms.ColorDialog())
                {
                    dlg.FullOpen = true;
                    dlg.Color = System.Drawing.Color.FromArgb(cr, cg, cb);
                    if (dlg.ShowDialog() == Forms.DialogResult.OK)
                    {
                        ThemeSettings next = activeTheme.Clone();
                        next.ColorPreset = "custom";
                        next.CustomHex = string.Format("#{0:X2}{1:X2}{2:X2}", dlg.Color.R, dlg.Color.G, dlg.Color.B);
                        onApply(next, syncAll, syncTaskbar);
                    }
                }
            };
            colorMenu.Items.Add(customMi);

            colorMenu.Items.Add(new Separator());

            MenuItem syncAllMi = new MenuItem();
            syncAllMi.Header = "组件联动换色（传送带 + 文件箱同步）";
            syncAllMi.IsCheckable = true;
            syncAllMi.IsChecked = syncAll;
            syncAllMi.Click += delegate { onApply(activeTheme.Clone(), !syncAll, syncTaskbar); };
            colorMenu.Items.Add(syncAllMi);

            if (IsTranslucentTBInstalled())
            {
                MenuItem syncTbMi = new MenuItem();
                syncTbMi.Header = "同时联动 Windows 任务栏（TranslucentTB）";
                syncTbMi.IsCheckable = true;
                syncTbMi.IsChecked = syncTaskbar;
                syncTbMi.IsEnabled = syncAll;
                syncTbMi.Click += delegate { onApply(activeTheme.Clone(), syncAll, !syncTaskbar); };
                colorMenu.Items.Add(syncTbMi);
            }

            AddFrostOption(frostMenu, "极透轻磨砂（~18%）", "ice", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, "清透磨砂（~30% 推荐）", "clear", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, "柔和磨砂（~45%）", "soft", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, "浓郁雾面（~65%）", "rich", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, "纯透明无背景（0%）", "none", activeTheme, syncAll, syncTaskbar, onApply);
        }

        private static void AddFrostOption(
            MenuItem parent,
            string label,
            string key,
            ThemeSettings activeTheme,
            bool syncAll,
            bool syncTaskbar,
            Action<ThemeSettings, bool, bool> onApply)
        {
            MenuItem mi = new MenuItem();
            mi.Header = label;
            mi.IsCheckable = true;
            mi.IsChecked = string.Equals(activeTheme.FrostLevel, key, StringComparison.OrdinalIgnoreCase);
            mi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.FrostLevel = key;
                onApply(next, syncAll, syncTaskbar);
            };
            parent.Items.Add(mi);
        }

        private static UIElement CreateSwatchIcon(byte r, byte g, byte b)
        {
            Border bdr = new Border();
            bdr.Width = 14;
            bdr.Height = 14;
            bdr.CornerRadius = new CornerRadius(4);
            bdr.Background = new SolidColorBrush(MediaColor.FromRgb(r, g, b));
            bdr.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(140, 120, 120, 130));
            bdr.BorderThickness = new Thickness(1);
            return bdr;
        }
    }

    #endregion

    #region Native Win32 & Shell Helpers

    internal static class NativeMethods
    {
        public const int GWL_EXSTYLE = -20;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_APPWINDOW = 0x00040000;

        public const int WM_WINDOWPOSCHANGING = 0x0046;
        public const int WM_SYSCOMMAND = 0x0112;
        public const int SC_MINIMIZE = 0xF020;

        public const uint SWP_NOSIZE = 0x0001;
        public const uint SWP_NOMOVE = 0x0002;
        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_NOACTIVATE = 0x0010;

        public const uint GW_HWNDPREV = 3;

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);

        public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        public const int DWMWA_BORDER_COLOR = 34;
        public const int DWMWCP_ROUND = 2;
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
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("gdi32.dll")]
        public static extern bool DeleteObject(IntPtr hObject);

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

            AccentPolicy accent = new AccentPolicy();
            accent.AccentState = state;
            accent.AccentFlags = (state == AccentState.ACCENT_DISABLED) ? 0 : 2;
            accent.GradientColor = abgrColor;

            int size = Marshal.SizeOf(accent);
            IntPtr ptr = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, ptr, false);
                WindowCompositionAttributeData data = new WindowCompositionAttributeData();
                data.Attribute = 19;
                data.SizeOfData = size;
                data.Data = ptr;
                SetWindowCompositionAttribute(hwnd, ref data);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }

            try
            {
                int corner = showCorner ? DWMWCP_ROUND : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

                uint bColor = borderColor;
                DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref bColor, sizeof(uint));
            }
            catch
            {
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
            catch
            {
            }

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
            catch
            {
            }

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
    }

    internal static class StartupHelper
    {
        private const string RegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "GlassDeskSuite";

        public static bool IsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegKey, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(ValueName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetEnabled(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RegKey, true))
                {
                    if (key == null) return;
                    if (enable)
                    {
                        string exePath = Process.GetCurrentProcess().MainModule.FileName;
                        key.SetValue(ValueName, "\"" + exePath + "\"");
                    }
                    else
                    {
                        key.DeleteValue(ValueName, false);
                    }
                }
            }
            catch
            {
            }
        }
    }

    internal class SimpleInputDialog : Window
    {
        private TextBox _textBox;
        public string InputText { get; private set; }

        public SimpleInputDialog(string title, string prompt, string defaultValue)
        {
            Title = title;
            Width = 340;
            Height = 160;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Background = new SolidColorBrush(MediaColor.FromRgb(248, 245, 255));

            StackPanel sp = new StackPanel { Margin = new Thickness(16) };
            sp.Children.Add(new TextBlock
            {
                Text = prompt,
                FontSize = 13,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(42, 24, 72)),
                Margin = new Thickness(0, 0, 0, 8)
            });

            _textBox = new TextBox
            {
                Text = defaultValue ?? "",
                FontSize = 13,
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(0, 0, 0, 14)
            };
            sp.Children.Add(_textBox);

            StackPanel btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            Button okBtn = new Button
            {
                Content = "确定",
                Width = 74,
                Height = 28,
                IsDefault = true,
                Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(MediaColor.FromRgb(148, 108, 224)),
                Foreground = MediaBrushes.White,
                BorderThickness = new Thickness(0)
            };
            okBtn.Click += delegate
            {
                InputText = (_textBox.Text ?? "").Trim();
                DialogResult = true;
                Close();
            };

            Button cancelBtn = new Button { Content = "取消", Width = 74, Height = 28, IsCancel = true };
            btnRow.Children.Add(okBtn);
            btnRow.Children.Add(cancelBtn);
            sp.Children.Add(btnRow);

            Content = sp;
            Loaded += delegate { _textBox.Focus(); _textBox.SelectAll(); };
        }
    }

    #endregion
}
