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

        [DataMember]
        public int OrigDesktopX { get; set; }

        [DataMember]
        public int OrigDesktopY { get; set; }

        [DataMember]
        public bool HasOrigPos { get; set; }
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
        public int CustomOpacity { get; set; }

        [DataMember]
        public bool SyncAll { get; set; }

        [DataMember]
        public bool SyncTaskbar { get; set; }

        [DataMember]
        public string BorderMode { get; set; }

        [DataMember]
        public string BorderCustomHex { get; set; }

        [DataMember]
        public int FeatherBlend { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            CustomOpacity = 43;
            FeatherBlend = 9;
        }

        public static ThemeSettings CreateDefault()
        {
            ThemeSettings t = new ThemeSettings();
            t.ColorPreset = "lavender";
            t.CustomHex = "#F4A261";
            t.FrostLevel = "custom";
            t.CustomOpacity = 43;
            t.SyncAll = true;
            t.SyncTaskbar = true;
            t.BorderMode = "feather";
            t.BorderCustomHex = "#FFFFFF";
            t.FeatherBlend = 9;
            return t;
        }

        public ThemeSettings Clone()
        {
            ThemeSettings c = new ThemeSettings();
            c.ColorPreset = this.ColorPreset;
            c.CustomHex = this.CustomHex;
            c.FrostLevel = this.FrostLevel;
            c.CustomOpacity = this.CustomOpacity;
            c.SyncAll = this.SyncAll;
            c.SyncTaskbar = this.SyncTaskbar;
            c.BorderMode = this.BorderMode;
            c.BorderCustomHex = this.BorderCustomHex;
            c.FeatherBlend = this.FeatherBlend;
            return c;
        }
    }

    [DataContract]
    public class DockSettings
    {
        [DataMember]
        public string Id { get; set; }

        [DataMember]
        public string Name { get; set; }

        [DataMember]
        public bool ShowNameBadge { get; set; }

        [DataMember]
        public bool UseCustomStyle { get; set; }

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
        public bool WaterReflection { get; set; }

        [DataMember]
        public string ReflectionQuality { get; set; }

        [DataMember]
        public double CornerRadius { get; set; }

        [DataMember]
        public bool AutoCollectAndRestoreDesktop { get; set; }

        [DataMember]
        public bool LoopScrolling { get; set; }

        [DataMember]
        public bool StaticPagedMode { get; set; }

        [DataMember]
        public bool DrawerMode { get; set; }

        [DataMember]
        public List<string> ExcludedShortcutNames { get; set; }

        [DataMember]
        public ThemeSettings LocalTheme { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            ShowNameBadge = false;
            UseCustomStyle = false;
            CornerRadius = 20.0;
            ReflectionQuality = "high";
            AutoCollectAndRestoreDesktop = true;
            LoopScrolling = false;
            StaticPagedMode = false;
            DrawerMode = false;
            ExcludedShortcutNames = new List<string>();
        }

        public static DockSettings CreateDefault()
        {
            DockSettings d = new DockSettings();
            d.Id = "dock-default";
            d.Name = "默认传送带";
            d.ShowNameBadge = false;
            d.UseCustomStyle = false;
            d.Visible = true;
            d.Items = new List<DockItemConfig>();
            d.Left = -99999;
            d.Top = -99999;
            d.Width = 879;
            d.Speed = 48.0;
            d.Direction = 1;
            d.PinToDesktop = true;
            d.Locked = true;
            d.Paused = false;
            d.WaterReflection = true;
            d.ReflectionQuality = "high";
            d.CornerRadius = 20.0;
            d.AutoCollectAndRestoreDesktop = true;
            d.LoopScrolling = false;
            d.StaticPagedMode = false;
            d.DrawerMode = false;
            d.ExcludedShortcutNames = new List<string>();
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
        public bool SidebarMode { get; set; }

        [DataMember]
        public string SidebarSide { get; set; }

        [DataMember]
        public ThemeSettings LocalTheme { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            SidebarMode = true;
            SidebarSide = "right";
        }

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
            f.SidebarMode = true;
            f.SidebarSide = "right";
            f.LocalTheme = ThemeSettings.CreateDefault();
            return f;
        }
    }

    [DataContract]
    public class FestivalSettings
    {
        [DataMember]
        public bool Enabled { get; set; }

        [DataMember]
        public string Mode { get; set; }

        [DataMember]
        public string RegionOverride { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            Enabled = true;
            Mode = "auto";
            RegionOverride = "auto";
        }

        public static FestivalSettings CreateDefault()
        {
            FestivalSettings f = new FestivalSettings();
            f.Enabled = true;
            f.Mode = "auto";
            f.RegionOverride = "auto";
            return f;
        }
    }

    [DataContract]
    public class GlassDeskConfig
    {
        [DataMember]
        public string Language { get; set; }

        [DataMember]
        public ThemeSettings GlobalTheme { get; set; }

        [DataMember]
        public DockSettings Dock { get; set; }

        [DataMember]
        public List<DockSettings> Docks { get; set; }

        [DataMember]
        public FileBoxSettings FileBox { get; set; }

        [DataMember]
        public FestivalSettings Festival { get; set; }

        [DataMember]
        public bool Initialized { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            Language = "zh-CN";
            Festival = FestivalSettings.CreateDefault();
        }

        public static GlassDeskConfig CreateDefault()
        {
            GlassDeskConfig cfg = new GlassDeskConfig();
            cfg.Language = "zh-CN";
            cfg.GlobalTheme = ThemeSettings.CreateDefault();
            cfg.Dock = DockSettings.CreateDefault();
            cfg.Docks = new List<DockSettings> { cfg.Dock };
            cfg.FileBox = FileBoxSettings.CreateDefault();
            cfg.Festival = FestivalSettings.CreateDefault();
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

        private static void NormalizeTheme(ThemeSettings t)
        {
            if (t == null) return;
            if (string.IsNullOrEmpty(t.ColorPreset)) t.ColorPreset = "lavender";
            if (string.IsNullOrEmpty(t.CustomHex)) t.CustomHex = "#F4A261";
            if (string.IsNullOrEmpty(t.FrostLevel)) t.FrostLevel = "clear";
            t.CustomOpacity = Math.Max(0, Math.Min(100, t.CustomOpacity));
            if (string.IsNullOrEmpty(t.BorderMode)) t.BorderMode = "normal";
            if (string.IsNullOrEmpty(t.BorderCustomHex)) t.BorderCustomHex = "#FFFFFF";
            t.FeatherBlend = Math.Max(0, Math.Min(100, t.FeatherBlend));
        }

        private static void NormalizeDock(DockSettings d, ThemeSettings fallbackGlobal, int index)
        {
            if (d == null) return;
            if (string.IsNullOrEmpty(d.Id))
            {
                d.Id = (index == 0) ? "dock-default" : ("dock-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            }
            if (string.IsNullOrEmpty(d.Name))
            {
                d.Name = (index == 0) ? "默认传送带" : ("传送带 " + (index + 1));
            }
            if (d.Items == null) d.Items = new List<DockItemConfig>();
            if (d.Width < 280 || d.Width > 3840) d.Width = 820;
            if (d.Speed <= 0 || d.Speed > 500) d.Speed = 48.0;
            if (d.Direction != 1 && d.Direction != -1) d.Direction = 1;
            if (string.IsNullOrEmpty(d.ReflectionQuality)) d.ReflectionQuality = "medium";
            if (d.CornerRadius < 0 || d.CornerRadius > 60) d.CornerRadius = 10.0;
            if (d.ExcludedShortcutNames == null) d.ExcludedShortcutNames = new List<string>();
            if (d.LocalTheme == null) d.LocalTheme = fallbackGlobal.Clone();
            NormalizeTheme(d.LocalTheme);
        }

        private static void Normalize(GlassDeskConfig cfg)
        {
            if (string.IsNullOrEmpty(cfg.Language)) cfg.Language = "zh-CN";
            L.CurrentLanguage = cfg.Language;

            if (cfg.GlobalTheme == null) cfg.GlobalTheme = ThemeSettings.CreateDefault();
            NormalizeTheme(cfg.GlobalTheme);

            if (cfg.Docks == null || cfg.Docks.Count == 0)
            {
                DockSettings primary = cfg.Dock ?? DockSettings.CreateDefault();
                if (!cfg.GlobalTheme.SyncAll) primary.UseCustomStyle = true;
                cfg.Docks = new List<DockSettings> { primary };
            }
            for (int i = 0; i < cfg.Docks.Count; i++)
            {
                if (cfg.Docks[i] == null) cfg.Docks[i] = DockSettings.CreateDefault();
                NormalizeDock(cfg.Docks[i], cfg.GlobalTheme, i);
            }
            cfg.Dock = cfg.Docks[0];

            if (cfg.FileBox == null) cfg.FileBox = FileBoxSettings.CreateDefault();
            if (string.IsNullOrEmpty(cfg.FileBox.StoragePath))
            {
                cfg.FileBox.StoragePath = FileBoxSettings.CreateDefault().StoragePath;
            }
            if (string.IsNullOrEmpty(cfg.FileBox.SortMode)) cfg.FileBox.SortMode = "folders_recent";
            if (cfg.FileBox.LocalTheme == null) cfg.FileBox.LocalTheme = cfg.GlobalTheme.Clone();
            NormalizeTheme(cfg.FileBox.LocalTheme);

            if (cfg.Festival == null) cfg.Festival = FestivalSettings.CreateDefault();
            if (string.IsNullOrEmpty(cfg.Festival.Mode)) cfg.Festival.Mode = "auto";
            if (string.IsNullOrEmpty(cfg.Festival.RegionOverride)) cfg.Festival.RegionOverride = "auto";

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
                if (cfg != null && cfg.Docks != null && cfg.Docks.Count > 0)
                {
                    cfg.Dock = cfg.Docks[0];
                }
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
        public bool UseDwmRoundCorner { get; set; }
        public uint DwmAbgrColor { get; set; }
        public uint DwmBorderBgr { get; set; }
        public Thickness OuterBorderThickness { get; set; }
        public MediaBrush OuterBackground { get; set; }
        public MediaBrush OuterBorderBrush { get; set; }
        public MediaBrush PrimaryTextBrush { get; set; }
        public MediaBrush SecondaryTextBrush { get; set; }
        public MediaBrush AccentSolidBrush { get; set; }
        public MediaBrush HeaderBgBrush { get; set; }
        public MediaBrush HeaderBorderBrush { get; set; }
        public MediaBrush BadgeBgBrush { get; set; }
        public MediaBrush DropOverlayBgBrush { get; set; }
        public MediaBrush ButtonRestBgBrush { get; set; }
        public MediaBrush ButtonRestBorderBrush { get; set; }
        public System.Windows.Media.Effects.Effect TextShadowEffect { get; set; }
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

        public static int GetEffectiveOpacityPercent(ThemeSettings state)
        {
            if (state == null) return 32;
            return GetEffectiveOpacityPercent(state.FrostLevel, state.CustomOpacity);
        }

        public static int GetEffectiveOpacityPercent(string frostLevel, int customOpacity)
        {
            string frost = frostLevel ?? "clear";
            if (string.Equals(frost, "custom", StringComparison.OrdinalIgnoreCase))
            {
                return Math.Max(0, Math.Min(100, customOpacity));
            }
            if (string.Equals(frost, "none", StringComparison.OrdinalIgnoreCase)) return 0;
            if (string.Equals(frost, "ice", StringComparison.OrdinalIgnoreCase)) return 18;
            if (string.Equals(frost, "soft", StringComparison.OrdinalIgnoreCase)) return 50;
            if (string.Equals(frost, "rich", StringComparison.OrdinalIgnoreCase)) return 70;
            return 32; // default "clear"
        }

        public static ResolvedGlassStyle Resolve(ThemeSettings state)
        {
            return Resolve(state, true);
        }

        public static ResolvedGlassStyle Resolve(ThemeSettings state, bool allowFestival)
        {
            if (state == null) state = ThemeSettings.CreateDefault();

            byte r, g, b;
            FestivalPalette festPal = allowFestival ? FestivalEngine.GetCurrentActivePalette() : null;
            if (festPal != null)
            {
                r = festPal.BaseR;
                g = festPal.BaseG;
                b = festPal.BaseB;
            }
            else
            {
                ResolveRgb(state.ColorPreset, state.CustomHex, out r, out g, out b);
            }

            int pct = GetEffectiveOpacityPercent(state);
            bool isNone = (pct <= 0);
            byte wpfAlpha = (byte)Math.Max(0, Math.Min(255, Math.Round(pct * 2.55)));
            byte tbAlpha = wpfAlpha;
            byte borderAlpha = isNone ? (byte)0 : (byte)Math.Min(220, 52 + Math.Round(pct * 1.55));

            string borderMode = state.BorderMode ?? "normal";
            bool isFeather = string.Equals(borderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isCustomBorder = string.Equals(borderMode, "custom", StringComparison.OrdinalIgnoreCase);
            int featherBlend = Math.Max(0, Math.Min(100, state.FeatherBlend));

            // In feather mode (all blend levels) or 0% transparent mode, disable the hard rectangular DWM backdrop
            // so the SDF feathered glass gradient fades smoothly to 0% at every edge with zero hard seam!
            bool disableDwmBackdrop = isNone || isFeather;

            double luma = 0.299 * r + 0.587 * g + 0.114 * b;
            bool isDark = (pct <= 22) || (luma < 118.0);

            ResolvedGlassStyle res = new ResolvedGlassStyle();
            res.R = r; res.G = g; res.B = b;
            res.IsTransparentMode = disableDwmBackdrop;
            res.IsDarkBackground = isDark;
            res.UseDwmRoundCorner = !disableDwmBackdrop;

            // Neutral backdrop blur (ACCENT_ENABLE_BLURBEHIND, GradientColor=0) avoids Windows 11's
            // low-alpha acrylic dark/black fallback bug, while WPF OuterBackground drives crisp tint & all 5 opacity tiers!
            res.DwmAbgrColor = 0x00000000u;

            if (isNone)
            {
                res.DwmBorderBgr = 0xFFFFFFFE;
                res.OuterBorderThickness = new Thickness(0);
                // 1/255 alpha is invisible to the human eye while keeping AllowsTransparency=true windows 100% hit-testable!
                res.OuterBackground = new SolidColorBrush(MediaColor.FromArgb(1, 128, 128, 128));
                res.OuterBorderBrush = MediaBrushes.Transparent;
            }
            else if (isFeather)
            {
                // Exact per-window SDF feathered brush is generated by BuildFeatheredGlassBrush(w, h, r, ...)
                res.DwmBorderBgr = 0xFFFFFFFE;
                res.OuterBorderThickness = new Thickness(0);
                res.OuterBorderBrush = MediaBrushes.Transparent;
                res.OuterBackground = MediaBrushes.Transparent;
            }
            else if (isCustomBorder)
            {
                byte brC, bgC, bbC;
                if (!TryParseHexRgb(state.BorderCustomHex, out brC, out bgC, out bbC))
                {
                    brC = 255; bgC = 255; bbC = 255;
                }
                res.DwmBorderBgr = ((uint)bbC << 16) | ((uint)bgC << 8) | (uint)brC;
                res.OuterBorderThickness = new Thickness(1.5);
                res.OuterBorderBrush = new SolidColorBrush(MediaColor.FromArgb(225, brC, bgC, bbC));

                byte hiR = (byte)Math.Min(255, r + 28);
                byte hiG = (byte)Math.Min(255, g + 28);
                byte hiB = (byte)Math.Min(255, b + 28);
                byte topA = (byte)Math.Min(225, wpfAlpha + 14);
                byte botA = (byte)Math.Max(10, wpfAlpha - 6);
                res.OuterBackground = new LinearGradientBrush(
                    MediaColor.FromArgb(topA, hiR, hiG, hiB),
                    MediaColor.FromArgb(botA, r, g, b),
                    90);
            }
            else
            {
                // Normal refined glass hairline border (or festive gold hairline when a festival theme is active)
                byte br = (festPal != null) ? festPal.BorderR : (byte)Math.Min(255, r + 35);
                byte bg = (festPal != null) ? festPal.BorderG : (byte)Math.Min(255, g + 35);
                byte bb = (festPal != null) ? festPal.BorderB : (byte)Math.Min(255, b + 35);
                res.DwmBorderBgr = ((uint)bb << 16) | ((uint)bg << 8) | (uint)br;
                res.OuterBorderThickness = new Thickness(1);

                byte hiR = (festPal != null) ? festPal.TopR : (byte)Math.Min(255, r + 28);
                byte hiG = (festPal != null) ? festPal.TopG : (byte)Math.Min(255, g + 28);
                byte hiB = (festPal != null) ? festPal.TopB : (byte)Math.Min(255, b + 28);
                byte topA = (byte)Math.Min(225, wpfAlpha + 14);
                byte botA = (byte)Math.Max(10, wpfAlpha - 6);
                res.OuterBackground = new LinearGradientBrush(
                    MediaColor.FromArgb(topA, hiR, hiG, hiB),
                    MediaColor.FromArgb(botA, r, g, b),
                    90);
                res.OuterBorderBrush = new SolidColorBrush(
                    (festPal != null)
                        ? MediaColor.FromArgb((byte)Math.Min(205, (int)borderAlpha + 50), festPal.BorderR, festPal.BorderG, festPal.BorderB)
                        : (isDark
                            ? MediaColor.FromArgb((byte)Math.Min(110, (int)borderAlpha), 255, 255, 255)
                            : MediaColor.FromArgb(borderAlpha, 255, 255, 255)));
            }

            bool useLightTextShadow = false;
            if (festPal != null)
            {
                double festLuma = 0.299 * festPal.PrimaryText.R + 0.587 * festPal.PrimaryText.G + 0.114 * festPal.PrimaryText.B;
                useLightTextShadow = (festLuma >= 150.0);
                res.PrimaryTextBrush = new SolidColorBrush(MediaColor.FromArgb(255, festPal.PrimaryText.R, festPal.PrimaryText.G, festPal.PrimaryText.B));
                res.SecondaryTextBrush = new SolidColorBrush(MediaColor.FromArgb(240, festPal.SecondaryText.R, festPal.SecondaryText.G, festPal.SecondaryText.B));
                res.HeaderBgBrush = new SolidColorBrush(MediaColor.FromArgb(36, festPal.BorderR, festPal.BorderG, festPal.BorderB));
                res.HeaderBorderBrush = new SolidColorBrush(MediaColor.FromArgb(95, festPal.BorderR, festPal.BorderG, festPal.BorderB));
                res.BadgeBgBrush = new SolidColorBrush(MediaColor.FromArgb(155, festPal.AccentR, festPal.AccentG, festPal.AccentB));
            }
            else if (isDark)
            {
                useLightTextShadow = true;
                res.PrimaryTextBrush = new SolidColorBrush(MediaColor.FromArgb(255, 255, 255, 255));
                res.SecondaryTextBrush = new SolidColorBrush(MediaColor.FromArgb(238, 236, 236, 246));
                res.HeaderBgBrush = new SolidColorBrush(MediaColor.FromArgb(38, 255, 255, 255));
                res.HeaderBorderBrush = new SolidColorBrush(MediaColor.FromArgb(72, 255, 255, 255));
                res.BadgeBgBrush = new SolidColorBrush(MediaColor.FromArgb(140, 32, 30, 48));
            }
            else
            {
                useLightTextShadow = false;
                byte tr = (byte)(r * 0.16);
                byte tg = (byte)(g * 0.14);
                byte tb = (byte)(b * 0.18);
                res.PrimaryTextBrush = new SolidColorBrush(MediaColor.FromArgb(255, tr, tg, tb));
                res.SecondaryTextBrush = new SolidColorBrush(MediaColor.FromArgb(238, (byte)Math.Min(255, tr + 24), (byte)Math.Min(255, tg + 20), (byte)Math.Min(255, tb + 26)));
                res.HeaderBgBrush = new SolidColorBrush(MediaColor.FromArgb(36, 255, 255, 255));
                res.HeaderBorderBrush = new SolidColorBrush(MediaColor.FromArgb(88, 255, 255, 255));
                res.BadgeBgBrush = new SolidColorBrush(MediaColor.FromArgb(165, 255, 255, 255));
            }

            if (useLightTextShadow)
            {
                res.ButtonRestBgBrush = new SolidColorBrush(MediaColor.FromArgb(120, 22, 20, 34));
                res.ButtonRestBorderBrush = new SolidColorBrush(MediaColor.FromArgb(165, 255, 255, 255));
                System.Windows.Media.Effects.DropShadowEffect ds = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = MediaColor.FromRgb(0, 0, 0),
                    Direction = 270,
                    ShadowDepth = 1.0,
                    BlurRadius = 4.5,
                    Opacity = 0.88
                };
                ds.Freeze();
                res.TextShadowEffect = ds;
            }
            else
            {
                res.ButtonRestBgBrush = new SolidColorBrush(MediaColor.FromArgb(135, 255, 255, 255));
                res.ButtonRestBorderBrush = new SolidColorBrush(MediaColor.FromArgb(175, 110, 96, 145));
                System.Windows.Media.Effects.DropShadowEffect ds = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = MediaColor.FromRgb(255, 255, 255),
                    Direction = 270,
                    ShadowDepth = 0.0,
                    BlurRadius = 4.0,
                    Opacity = 0.85
                };
                ds.Freeze();
                res.TextShadowEffect = ds;
            }
            res.ButtonRestBgBrush.Freeze();
            res.ButtonRestBorderBrush.Freeze();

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
            Action onOpenCustomPicker,
            Action onOpenCustomOpacitySlider)
        {
            colorMenu.Items.Clear();
            frostMenu.Items.Clear();

            for (int i = 0; i < Presets.Length; i++)
            {
                ColorPresetDef preset = Presets[i];
                MenuItem mi = new MenuItem();
                mi.Header = L.T("preset_" + preset.Key);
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
            customMi.Header = L.T("custom_color");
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
            };
            colorMenu.Items.Add(customMi);

            colorMenu.Items.Add(new Separator());

            MenuItem syncAllMi = new MenuItem();
            syncAllMi.Header = L.T("sync_all");
            syncAllMi.IsCheckable = true;
            syncAllMi.IsChecked = syncAll;
            syncAllMi.Click += delegate { onApply(activeTheme.Clone(), !syncAll, syncTaskbar); };
            colorMenu.Items.Add(syncAllMi);

            if (IsTranslucentTBInstalled())
            {
                MenuItem syncTbMi = new MenuItem();
                syncTbMi.Header = L.T("sync_taskbar");
                syncTbMi.IsCheckable = true;
                syncTbMi.IsChecked = syncTaskbar;
                syncTbMi.IsEnabled = syncAll;
                syncTbMi.Click += delegate { onApply(activeTheme.Clone(), syncAll, !syncTaskbar); };
                colorMenu.Items.Add(syncTbMi);
            }

            AddFrostOption(frostMenu, L.T("frost_ice"), "ice", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, L.T("frost_clear"), "clear", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, L.T("frost_soft"), "soft", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, L.T("frost_rich"), "rich", activeTheme, syncAll, syncTaskbar, onApply);
            AddFrostOption(frostMenu, L.T("frost_none"), "none", activeTheme, syncAll, syncTaskbar, onApply);
            if (onOpenCustomOpacitySlider != null)
            {
                frostMenu.Items.Add(new Separator());
                int curPct = GetEffectiveOpacityPercent(activeTheme);
                MenuItem custOpMi = new MenuItem
                {
                    Header = L.F("frost_custom_slider", curPct),
                    IsCheckable = true,
                    IsChecked = string.Equals(activeTheme.FrostLevel, "custom", StringComparison.OrdinalIgnoreCase)
                };
                custOpMi.Click += delegate { onOpenCustomOpacitySlider(); };
                frostMenu.Items.Add(custOpMi);
            }
        }

        public static void PopulateWpfBorderMenu(
            MenuItem borderMenu,
            ThemeSettings activeTheme,
            bool syncAll,
            bool syncTaskbar,
            Action<ThemeSettings, bool, bool> onApply,
            Action onOpenCustomBorderPicker,
            Action onOpenCustomFeatherSlider)
        {
            borderMenu.Items.Clear();
            string curMode = activeTheme.BorderMode ?? "normal";

            MenuItem normalMi = new MenuItem
            {
                Header = L.T("border_normal"),
                IsCheckable = true,
                IsChecked = string.Equals(curMode, "normal", StringComparison.OrdinalIgnoreCase)
            };
            normalMi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.BorderMode = "normal";
                onApply(next, syncAll, syncTaskbar);
            };
            borderMenu.Items.Add(normalMi);

            byte bcr, bcg, bcb;
            if (!TryParseHexRgb(activeTheme.BorderCustomHex, out bcr, out bcg, out bcb))
            {
                bcr = 255; bcg = 255; bcb = 255;
            }
            MenuItem customBorderMi = new MenuItem
            {
                Header = L.T("border_custom"),
                IsCheckable = true,
                IsChecked = string.Equals(curMode, "custom", StringComparison.OrdinalIgnoreCase),
                Icon = CreateSwatchIcon(bcr, bcg, bcb)
            };
            customBorderMi.Click += delegate
            {
                if (onOpenCustomBorderPicker != null) onOpenCustomBorderPicker();
            };
            borderMenu.Items.Add(customBorderMi);

            MenuItem featherMi = new MenuItem
            {
                Header = L.T("border_feather"),
                IsCheckable = true,
                IsChecked = string.Equals(curMode, "feather", StringComparison.OrdinalIgnoreCase)
            };
            featherMi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.BorderMode = "feather";
                onApply(next, syncAll, syncTaskbar);
            };
            borderMenu.Items.Add(featherMi);

            borderMenu.Items.Add(new Separator());

            MenuItem blendSub = new MenuItem { Header = L.T("border_blend_menu") };
            AddFeatherBlendOption(blendSub, L.T("blend_30"), 30, activeTheme, syncAll, syncTaskbar, onApply);
            AddFeatherBlendOption(blendSub, L.T("blend_55"), 55, activeTheme, syncAll, syncTaskbar, onApply);
            AddFeatherBlendOption(blendSub, L.T("blend_80"), 80, activeTheme, syncAll, syncTaskbar, onApply);
            AddFeatherBlendOption(blendSub, L.T("blend_100"), 100, activeTheme, syncAll, syncTaskbar, onApply);
            if (onOpenCustomFeatherSlider != null)
            {
                blendSub.Items.Add(new Separator());
                MenuItem sliderMi = new MenuItem
                {
                    Header = L.F("blend_custom_slider", Math.Max(0, Math.Min(100, activeTheme.FeatherBlend))),
                    IsCheckable = true,
                    IsChecked = string.Equals(curMode, "feather", StringComparison.OrdinalIgnoreCase)
                };
                sliderMi.Click += delegate { onOpenCustomFeatherSlider(); };
                blendSub.Items.Add(sliderMi);
            }
            borderMenu.Items.Add(blendSub);
        }

        public static void PopulateWpfLanguageMenu(MenuItem langMenu, Action<string> onSelectLang)
        {
            langMenu.Items.Clear();
            for (int i = 0; i < L.Languages.Length; i++)
            {
                LanguageDef lang = L.Languages[i];
                MenuItem mi = new MenuItem
                {
                    Header = lang.NativeName,
                    IsCheckable = true,
                    IsChecked = string.Equals(L.CurrentLanguage, lang.Code, StringComparison.OrdinalIgnoreCase)
                };
                mi.Click += delegate
                {
                    if (onSelectLang != null) onSelectLang(lang.Code);
                };
                langMenu.Items.Add(mi);
            }
        }

        private static void AddFeatherBlendOption(
            MenuItem parent,
            string label,
            int blend,
            ThemeSettings activeTheme,
            bool syncAll,
            bool syncTaskbar,
            Action<ThemeSettings, bool, bool> onApply)
        {
            bool isFeather = string.Equals(activeTheme.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            MenuItem mi = new MenuItem
            {
                Header = label,
                IsCheckable = true,
                IsChecked = isFeather && activeTheme.FeatherBlend == blend
            };
            mi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.BorderMode = "feather";
                next.FeatherBlend = blend;
                onApply(next, syncAll, syncTaskbar);
            };
            parent.Items.Add(mi);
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

        private static ImageBrush _cachedNoiseBrush;

        public static ImageBrush GetFrostedNoiseBrush()
        {
            if (_cachedNoiseBrush != null) return _cachedNoiseBrush;
            try
            {
                int w = 64, h = 64;
                byte[] pixels = new byte[w * h * 4];
                Random rng = new Random(20261206);
                for (int i = 0; i < w * h; i++)
                {
                    byte lum = (byte)rng.Next(215, 256);
                    byte alpha = (byte)rng.Next(4, 15);
                    double p = alpha / 255.0;
                    int idx = i * 4;
                    pixels[idx] = (byte)(lum * p);
                    pixels[idx + 1] = (byte)(lum * p);
                    pixels[idx + 2] = (byte)(lum * p);
                    pixels[idx + 3] = alpha;
                }
                BitmapSource bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, pixels, w * 4);
                bmp.Freeze();
                ImageBrush ib = new ImageBrush(bmp);
                ib.TileMode = TileMode.Tile;
                ib.Viewport = new Rect(0, 0, 64, 64);
                ib.ViewportUnits = BrushMappingMode.Absolute;
                ib.Freeze();
                _cachedNoiseBrush = ib;
                return ib;
            }
            catch
            {
                return null;
            }
        }

        public static MediaBrush BuildFeatheredGlassBrush(
            double widthDip,
            double heightDip,
            double cornerRadiusDip,
            byte r,
            byte g,
            byte b,
            int opacityPercent,
            int featherBlend)
        {
            int pct = Math.Max(0, Math.Min(100, opacityPercent));
            if (pct <= 0)
            {
                return new SolidColorBrush(MediaColor.FromArgb(1, 128, 128, 128));
            }

            // Smooth continuous core opacity spanning 1%..100%
            double maxAlpha = Math.Min(255.0, Math.Round(pct * 2.65));

            double wDip = Math.Max(40.0, widthDip);
            double hDip = Math.Max(40.0, heightDip);
            double minDim = Math.Min(wDip, hDip);

            // Smooth continuous feather blend spanning 0%..100% proportionally to component size!
            int clampedBlend = Math.Max(0, Math.Min(100, featherBlend));
            double bFrac = clampedBlend / 100.0;
            double halfMin = minDim * 0.5;
            double featherDip = (clampedBlend <= 0) ? 1.5 : Math.Max(2.0, halfMin * (0.08 + 0.92 * bFrac));
            double falloffPow = 1.0 + 0.56 * bFrac;
            double peakScale = (bFrac > 0.78) ? (1.0 - 0.10 * ((bFrac - 0.78) / 0.22)) : 1.0;
            maxAlpha *= peakScale;

            // Render at 1/2 resolution (super fast ~1ms, GPU bilinear upscale makes gradients ultra-smooth)
            int bw = Math.Max(32, (int)Math.Round(wDip * 0.5));
            int bh = Math.Max(24, (int)Math.Round(hDip * 0.5));
            double scaleX = bw / wDip;
            double scaleY = bh / hDip;
            double scaleAvg = (scaleX + scaleY) * 0.5;

            double halfW = bw * 0.5;
            double halfH = bh * 0.5;
            double radPx = Math.Max(0.0, Math.Min(Math.Min(halfW, halfH), cornerRadiusDip * scaleAvg));
            double featherPx = Math.Max(2.0, featherDip * scaleAvg);
            double bx = Math.Max(0.0, halfW - radPx);
            double by = Math.Max(0.0, halfH - radPx);

            byte[] pixels = new byte[bw * bh * 4];
            int stride = bw * 4;
            // Subtle deterministic frosted grain
            for (int y = 0; y < bh; y++)
            {
                double py = Math.Abs((y + 0.5) - halfH);
                double dy = py - by;
                double vGrad = 1.0 + 0.10 * (1.0 - (double)y / bh); // gentle top glass highlight
                double cr = Math.Min(255.0, r * vGrad + 8.0 * (1.0 - (double)y / bh));
                double cg = Math.Min(255.0, g * vGrad + 8.0 * (1.0 - (double)y / bh));
                double cb = Math.Min(255.0, b * vGrad + 8.0 * (1.0 - (double)y / bh));

                int rowBase = y * stride;
                for (int x = 0; x < bw; x++)
                {
                    double px = Math.Abs((x + 0.5) - halfW);
                    double dx = px - bx;

                    // Exact Signed Distance Field (SDF) for a rounded rectangle:
                    // negative inside, 0 on outer edge, positive outside
                    double qx = Math.Max(dx, 0.0);
                    double qy = Math.Max(dy, 0.0);
                    double sdf = Math.Sqrt(qx * qx + qy * qy) + Math.Min(Math.Max(dx, dy), 0.0) - radPx;

                    // Inset by 0.75px so the very outermost pixel ring is strictly 0% alpha (zero seam)
                    double distInside = -sdf - 0.75;
                    if (distInside <= 0.0) continue;

                    double t = distInside / featherPx;
                    if (t > 1.0) t = 1.0;

                    // Smoothstep C1 falloff + gentle ease curve for silky vapor-like fade into wallpaper
                    double smooth = t * t * (3.0 - 2.0 * t);
                    double alphaFactor = Math.Pow(smooth, falloffPow);

                    // Delicate frosted noise scaled by alphaFactor so outer edges stay 100% clean
                    int hash = ((x * 73856093) ^ (y * 19349663)) & 255;
                    double grain = ((hash / 255.0) - 0.5) * 10.0 * alphaFactor;

                    double aOut = maxAlpha * alphaFactor;
                    double premul = aOut / 255.0;

                    int idx = rowBase + x * 4;
                    pixels[idx]     = (byte)Math.Max(0, Math.Min(255, Math.Round((cb + grain) * premul)));
                    pixels[idx + 1] = (byte)Math.Max(0, Math.Min(255, Math.Round((cg + grain) * premul)));
                    pixels[idx + 2] = (byte)Math.Max(0, Math.Min(255, Math.Round((cr + grain) * premul)));
                    pixels[idx + 3] = (byte)Math.Max(0, Math.Min(255, Math.Round(aOut)));
                }
            }

            BitmapSource bmp = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            bmp.Freeze();
            ImageBrush brush = new ImageBrush(bmp);
            brush.Stretch = Stretch.Fill;
            brush.Freeze();
            return brush;
        }

        public static MediaBrush BuildCustomRadiusGlassBackground(byte r, byte g, byte b, int opacityPercent, string borderMode, int featherBlend)
        {
            int pct = Math.Max(0, Math.Min(100, opacityPercent));
            if (pct <= 0)
            {
                return new SolidColorBrush(MediaColor.FromArgb(1, 128, 128, 128));
            }

            byte baseAlpha = (byte)Math.Max(1, Math.Min(255, Math.Round(pct * 2.55)));

            byte hiR = (byte)Math.Min(255, r + 34);
            byte hiG = (byte)Math.Min(255, g + 34);
            byte hiB = (byte)Math.Min(255, b + 34);

            bool isFeather = string.Equals(borderMode, "feather", StringComparison.OrdinalIgnoreCase);
            if (isFeather)
            {
                double edgeScale = (featherBlend == 30) ? 0.55 : ((featherBlend == 55) ? 0.25 : ((featherBlend == 80) ? 0.08 : 0.0));
                byte centerA = (byte)Math.Min(205, Math.Round(baseAlpha * 1.12));
                byte edgeA = (byte)Math.Round(baseAlpha * edgeScale);
                RadialGradientBrush rad = new RadialGradientBrush
                {
                    Center = new MediaPoint(0.5, 0.5),
                    GradientOrigin = new MediaPoint(0.5, 0.45),
                    RadiusX = 0.58,
                    RadiusY = 0.64
                };
                rad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(centerA, hiR, hiG, hiB), 0.0));
                rad.GradientStops.Add(new GradientStop(MediaColor.FromArgb((byte)Math.Round((centerA + edgeA) * 0.55), r, g, b), 0.66));
                rad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(edgeA, r, g, b), 1.0));
                return rad;
            }

            LinearGradientBrush grad = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0, 0),
                EndPoint = new MediaPoint(0, 1)
            };
            grad.GradientStops.Add(new GradientStop(MediaColor.FromArgb((byte)Math.Min(230, baseAlpha + 20), hiR, hiG, hiB), 0.0));
            grad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(baseAlpha, r, g, b), 0.55));
            grad.GradientStops.Add(new GradientStop(MediaColor.FromArgb((byte)Math.Min(230, baseAlpha + 10), (byte)(r * 0.92), (byte)(g * 0.92), (byte)(b * 0.95)), 1.0));
            return grad;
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
        public static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string lpszWindow);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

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

        public static void ApplyWindowCornerRadius(IntPtr hwnd, double radiusDip, double widthDip, double heightDip, double dpiScaleX, double dpiScaleY, bool useDwmBackdrop)
        {
            if (hwnd == IntPtr.Zero) return;
            double maxR = Math.Min(widthDip, heightDip) * 0.5;
            double r = Math.Max(0.0, Math.Min(maxR, radiusDip));

            if (!useDwmBackdrop || r <= 0.5)
            {
                try { SetWindowRgn(hwnd, IntPtr.Zero, true); } catch { }
                return;
            }

            try
            {
                int wPx = Math.Max(1, (int)Math.Round(widthDip * dpiScaleX));
                int hPx = Math.Max(1, (int)Math.Round(heightDip * dpiScaleY));
                int diamX = Math.Max(2, (int)Math.Round(r * 2.0 * dpiScaleX));
                int diamY = Math.Max(2, (int)Math.Round(r * 2.0 * dpiScaleY));
                IntPtr rgn = CreateRoundRectRgn(0, 0, wPx + 1, hPx + 1, diamX, diamY);
                if (rgn != IntPtr.Zero)
                {
                    if (SetWindowRgn(hwnd, rgn, true) == 0)
                    {
                        DeleteObject(rgn);
                    }
                }
            }
            catch
            {
            }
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
                accent.AccentState = state;
                accent.AccentFlags = (state == AccentState.ACCENT_ENABLE_ACRYLICBLURBEHIND) ? 2 : 0;
                accent.GradientColor = (state == AccentState.ACCENT_DISABLED) ? 0x00000000u : abgrColor;
                Marshal.StructureToPtr(accent, ptr, false);
                SetWindowCompositionAttribute(hwnd, ref data);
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

                // Keep reflection compact (~38% of icon height) so it stays delicate and understated
                int refH = Math.Max(10, (int)Math.Round(h * 0.38));
                byte[] dstPixels = new byte[refH * stride];

                for (int ry = 0; ry < refH; ry++)
                {
                    int srcY = bottomOpaqueRow - ry;
                    if (srcY < 0) break;

                    double t = (double)ry / Math.Max(1, refH - 1);
                    // Smooth water fade-out curve: ~0.44 at waterline down to 0.0 at bottom
                    double fade = 0.44 * Math.Pow(1.0 - t, 1.55);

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
                            b = b * 0.5 + srcPixels[idxL] * 0.25 + srcPixels[idxR] * 0.25;
                            g = g * 0.5 + srcPixels[idxL + 1] * 0.25 + srcPixels[idxR + 1] * 0.25;
                            r = r * 0.5 + srcPixels[idxL + 2] * 0.25 + srcPixels[idxR + 2] * 0.25;
                            a = a * 0.5 + srcPixels[idxL + 3] * 0.25 + srcPixels[idxR + 3] * 0.25;
                        }

                        double outAlpha = a * fade;
                        double premul = outAlpha / 255.0;
                        int dIdx = dstRow + x * 4;
                        dstPixels[dIdx] = (byte)Math.Max(0, Math.Min(255, Math.Round(b * premul)));
                        dstPixels[dIdx + 1] = (byte)Math.Max(0, Math.Min(255, Math.Round(g * premul)));
                        dstPixels[dIdx + 2] = (byte)Math.Max(0, Math.Min(255, Math.Round(r * premul)));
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

    internal static class DesktopIconPositioner
    {
        private const uint PROCESS_VM_OPERATION = 0x0008;
        private const uint PROCESS_VM_READ = 0x0010;
        private const uint PROCESS_VM_WRITE = 0x0020;
        private const uint MEM_COMMIT = 0x1000;
        private const uint MEM_RELEASE = 0x8000;
        private const uint PAGE_READWRITE = 0x04;

        private const int LVM_GETITEMCOUNT = 0x1004;
        private const int LVM_SETITEMPOSITION = 0x100F;
        private const int LVM_GETITEMPOSITION = 0x1010;
        private const int LVM_SETITEMPOSITION32 = 0x1031;
        private const int LVM_GETITEMSPACING = 0x1033;
        private const int LVM_SETEXTENDEDLISTVIEWSTYLE = 0x1036;
        private const int LVM_GETEXTENDEDLISTVIEWSTYLE = 0x1037;
        private const int LVM_GETITEMTEXTW = 0x1073;
        private const int LVIF_TEXT = 0x0001;
        private const int LVS_EX_SNAPTOGRID = 0x00080000;

        [DllImport("user32.dll")]
        private static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, bool bErase);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct LVITEMW
        {
            public uint mask;
            public int iItem;
            public int iSubItem;
            public uint state;
            public uint stateMask;
            public IntPtr pszText;
            public int cchTextMax;
            public int iImage;
            public IntPtr lParam;
        }

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, IntPtr dwSize, uint flAllocationType, uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualFreeEx(IntPtr hProcess, IntPtr lpAddress, IntPtr dwSize, uint dwFreeType);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, IntPtr nSize, out IntPtr lpNumberOfBytesWritten);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool ReadProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, IntPtr nSize, out IntPtr lpNumberOfBytesRead);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("shell32.dll")]
        private static extern void SHChangeNotify(int wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);

        public static void NotifyDesktopRefresh()
        {
            try
            {
                // Notify both user Desktop and Common Desktop using SHCNF_PATHW | SHCNF_FLUSH (0x1005)
                // so Explorer registers restored .lnk/.url files into SysListView32 promptly!
                string[] dirs = new string[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
                };
                for (int i = 0; i < dirs.Length; i++)
                {
                    if (string.IsNullOrEmpty(dirs[i]) || !Directory.Exists(dirs[i])) continue;
                    IntPtr pPath = Marshal.StringToHGlobalUni(dirs[i]);
                    try
                    {
                        SHChangeNotify(0x00001000, 0x1005, pPath, IntPtr.Zero); // SHCNE_UPDATEDIR | SHCNF_PATHW | SHCNF_FLUSH
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(pPath);
                    }
                }
            }
            catch
            {
            }
        }

        private static IntPtr GetDesktopListViewHandle()
        {
            IntPtr defHost = NativeMethods.GetDesktopDefViewHost();
            if (defHost == IntPtr.Zero) return IntPtr.Zero;
            IntPtr shellView = NativeMethods.FindWindowEx(defHost, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (shellView == IntPtr.Zero) return IntPtr.Zero;
            IntPtr lv = NativeMethods.FindWindowEx(shellView, IntPtr.Zero, "SysListView32", "FolderView");
            if (lv == IntPtr.Zero) lv = NativeMethods.FindWindowEx(shellView, IntPtr.Zero, "SysListView32", null);
            return lv;
        }

        public static Dictionary<string, System.Drawing.Point> CaptureAllDesktopIconPositions()
        {
            Dictionary<string, System.Drawing.Point> map = new Dictionary<string, System.Drawing.Point>(StringComparer.OrdinalIgnoreCase);
            IntPtr lv = GetDesktopListViewHandle();
            if (lv == IntPtr.Zero) return map;

            int count = SendMessage(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
            if (count <= 0) return map;

            uint pid;
            GetWindowThreadProcessId(lv, out pid);
            IntPtr hProc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, pid);
            if (hProc == IntPtr.Zero) return map;

            IntPtr remoteMem = IntPtr.Zero;
            try
            {
                int lviSize = Marshal.SizeOf(typeof(LVITEMW));
                int textBytes = 520;
                int ptSize = Marshal.SizeOf(typeof(POINT));
                int totalBytes = lviSize + textBytes + ptSize + 16;

                remoteMem = VirtualAllocEx(hProc, IntPtr.Zero, new IntPtr(totalBytes), MEM_COMMIT, PAGE_READWRITE);
                if (remoteMem == IntPtr.Zero) return map;

                IntPtr remoteText = new IntPtr(remoteMem.ToInt64() + lviSize);
                IntPtr remotePt = new IntPtr(remoteText.ToInt64() + textBytes);

                byte[] lviBuf = new byte[lviSize];
                byte[] textBuf = new byte[textBytes];
                byte[] ptBuf = new byte[ptSize];

                for (int i = 0; i < count; i++)
                {
                    LVITEMW lvi = new LVITEMW();
                    lvi.mask = LVIF_TEXT;
                    lvi.iItem = i;
                    lvi.iSubItem = 0;
                    lvi.pszText = remoteText;
                    lvi.cchTextMax = 256;

                    IntPtr localPtr = Marshal.AllocHGlobal(lviSize);
                    try
                    {
                        Marshal.StructureToPtr(lvi, localPtr, false);
                        Marshal.Copy(localPtr, lviBuf, 0, lviSize);
                    }
                    finally { Marshal.FreeHGlobal(localPtr); }

                    IntPtr written;
                    WriteProcessMemory(hProc, remoteMem, lviBuf, new IntPtr(lviSize), out written);
                    int chars = SendMessage(lv, LVM_GETITEMTEXTW, new IntPtr(i), remoteMem).ToInt32();

                    string name = "";
                    if (chars > 0)
                    {
                        IntPtr read;
                        if (ReadProcessMemory(hProc, remoteText, textBuf, new IntPtr(Math.Min(textBytes, chars * 2)), out read))
                        {
                            name = Encoding.Unicode.GetString(textBuf, 0, Math.Min(textBytes, chars * 2)).TrimEnd('\0');
                        }
                    }

                    SendMessage(lv, LVM_GETITEMPOSITION, new IntPtr(i), remotePt);
                    IntPtr readPt;
                    if (!string.IsNullOrEmpty(name) && ReadProcessMemory(hProc, remotePt, ptBuf, new IntPtr(ptSize), out readPt))
                    {
                        int x = BitConverter.ToInt32(ptBuf, 0);
                        int y = BitConverter.ToInt32(ptBuf, 4);
                        if (!map.ContainsKey(name))
                        {
                            map[name] = new System.Drawing.Point(x, y);
                        }
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (remoteMem != IntPtr.Zero) VirtualFreeEx(hProc, remoteMem, IntPtr.Zero, MEM_RELEASE);
                CloseHandle(hProc);
            }
            return map;
        }

        private static int FindRestoredListViewIndex(Dictionary<string, int> nameToIdx, DockItemConfig item)
        {
            if (nameToIdx == null || item == null) return -1;
            int idx;
            if (!string.IsNullOrEmpty(item.Name) && nameToIdx.TryGetValue(item.Name, out idx)) return idx;
            if (!string.IsNullOrEmpty(item.Name) && nameToIdx.TryGetValue(item.Name + ".exe", out idx)) return idx;
            if (!string.IsNullOrEmpty(item.OriginalDesktopPath))
            {
                string noExt = Path.GetFileNameWithoutExtension(item.OriginalDesktopPath);
                if (!string.IsNullOrEmpty(noExt) && nameToIdx.TryGetValue(noExt, out idx)) return idx;
                string fn = Path.GetFileName(item.OriginalDesktopPath);
                if (!string.IsNullOrEmpty(fn) && nameToIdx.TryGetValue(fn, out idx)) return idx;
            }
            if (!string.IsNullOrEmpty(item.Path))
            {
                string noExt = Path.GetFileNameWithoutExtension(item.Path);
                if (!string.IsNullOrEmpty(noExt) && nameToIdx.TryGetValue(noExt, out idx)) return idx;
                string fn = Path.GetFileName(item.Path);
                if (!string.IsNullOrEmpty(fn) && nameToIdx.TryGetValue(fn, out idx)) return idx;
            }
            return -1;
        }

        private static void ReadDesktopListViewSnapshot(
            IntPtr lv, IntPtr hProc, IntPtr remoteMem, IntPtr remoteText, IntPtr remotePt,
            int lviSize, int textBytes, int ptSize,
            out Dictionary<string, int> nameToIdx,
            out Dictionary<int, System.Drawing.Point> idxToPos)
        {
            nameToIdx = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            idxToPos = new Dictionary<int, System.Drawing.Point>();

            int count = SendMessage(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
            byte[] lviBuf = new byte[lviSize];
            byte[] textBuf = new byte[textBytes];
            byte[] ptBuf = new byte[ptSize];

            for (int i = 0; i < count; i++)
            {
                LVITEMW lvi = new LVITEMW { mask = LVIF_TEXT, iItem = i, iSubItem = 0, pszText = remoteText, cchTextMax = 256 };
                IntPtr localPtr = Marshal.AllocHGlobal(lviSize);
                try { Marshal.StructureToPtr(lvi, localPtr, false); Marshal.Copy(localPtr, lviBuf, 0, lviSize); }
                finally { Marshal.FreeHGlobal(localPtr); }

                IntPtr written;
                WriteProcessMemory(hProc, remoteMem, lviBuf, new IntPtr(lviSize), out written);
                int chars = SendMessage(lv, LVM_GETITEMTEXTW, new IntPtr(i), remoteMem).ToInt32();
                string name = "";
                if (chars > 0)
                {
                    IntPtr read;
                    if (ReadProcessMemory(hProc, remoteText, textBuf, new IntPtr(Math.Min(textBytes, chars * 2)), out read))
                    {
                        name = Encoding.Unicode.GetString(textBuf, 0, Math.Min(textBytes, chars * 2)).TrimEnd('\0');
                    }
                }

                SendMessage(lv, LVM_GETITEMPOSITION, new IntPtr(i), remotePt);
                IntPtr readPt;
                int x = 0, y = 0;
                if (ReadProcessMemory(hProc, remotePt, ptBuf, new IntPtr(ptSize), out readPt))
                {
                    x = BitConverter.ToInt32(ptBuf, 0);
                    y = BitConverter.ToInt32(ptBuf, 4);
                }

                idxToPos[i] = new System.Drawing.Point(x, y);
                if (!string.IsNullOrEmpty(name) && !nameToIdx.ContainsKey(name))
                {
                    nameToIdx[name] = i;
                }
            }
        }

        private static void ApplyPosition(IntPtr lv, IntPtr hProc, IntPtr remotePt, int lvIdx, int x, int y)
        {
            byte[] setBuf = new byte[8];
            Array.Copy(BitConverter.GetBytes(x), 0, setBuf, 0, 4);
            Array.Copy(BitConverter.GetBytes(y), 0, setBuf, 4, 4);
            IntPtr wr;
            WriteProcessMemory(hProc, remotePt, setBuf, new IntPtr(8), out wr);
            SendMessage(lv, LVM_SETITEMPOSITION32, new IntPtr(lvIdx), remotePt);
        }

        public static void RestorePositionsOnDesktop(List<DockItemConfig> restoredItems)
        {
            if (restoredItems == null || restoredItems.Count == 0) return;

            IntPtr lv = GetDesktopListViewHandle();
            if (lv == IntPtr.Zero) return;

            // Prompt Explorer to register the newly restored .lnk/.url files into SysListView32
            NotifyDesktopRefresh();

            uint pid;
            GetWindowThreadProcessId(lv, out pid);
            IntPtr hProc = OpenProcess(PROCESS_VM_OPERATION | PROCESS_VM_READ | PROCESS_VM_WRITE, false, pid);
            if (hProc == IntPtr.Zero) return;

            IntPtr remoteMem = IntPtr.Zero;
            int origExStyle = SendMessage(lv, LVM_GETEXTENDEDLISTVIEWSTYLE, IntPtr.Zero, IntPtr.Zero).ToInt32();
            bool hadSnapToGrid = (origExStyle & LVS_EX_SNAPTOGRID) != 0;

            try
            {
                int lviSize = Marshal.SizeOf(typeof(LVITEMW));
                int textBytes = 520;
                int ptSize = Marshal.SizeOf(typeof(POINT));
                remoteMem = VirtualAllocEx(hProc, IntPtr.Zero, new IntPtr(lviSize + textBytes + ptSize + 16), MEM_COMMIT, PAGE_READWRITE);
                if (remoteMem == IntPtr.Zero) return;

                IntPtr remoteText = new IntPtr(remoteMem.ToInt64() + lviSize);
                IntPtr remotePt = new IntPtr(remoteText.ToInt64() + textBytes);

                // Poll SysListView32 until all restored items appear (Explorer adds files asynchronously!)
                Dictionary<string, int> nameToIdx = null;
                Dictionary<int, System.Drawing.Point> idxToPos = null;
                int lastFound = -1;
                int stableTicks = 0;

                for (int attempt = 0; attempt < 26; attempt++)
                {
                    System.Threading.Thread.Sleep(attempt == 0 ? 220 : 120);
                    ReadDesktopListViewSnapshot(lv, hProc, remoteMem, remoteText, remotePt, lviSize, textBytes, ptSize, out nameToIdx, out idxToPos);

                    int found = 0;
                    for (int i = 0; i < restoredItems.Count; i++)
                    {
                        if (FindRestoredListViewIndex(nameToIdx, restoredItems[i]) >= 0) found++;
                    }

                    if (found >= restoredItems.Count)
                    {
                        // Wait one brief settle beat so Explorer finishes its own initial layout before we place icons
                        System.Threading.Thread.Sleep(180);
                        ReadDesktopListViewSnapshot(lv, hProc, remoteMem, remoteText, remotePt, lviSize, textBytes, ptSize, out nameToIdx, out idxToPos);
                        break;
                    }
                    if (found == lastFound && found > 0)
                    {
                        stableTicks++;
                        if (stableTicks >= 6) break;
                    }
                    else
                    {
                        lastFound = found;
                        stableTicks = 0;
                    }
                }

                if (nameToIdx == null || nameToIdx.Count == 0) return;

                // Query desktop icon grid spacing
                int spacing = SendMessage(lv, LVM_GETITEMSPACING, IntPtr.Zero, IntPtr.Zero).ToInt32();
                int cellW = Math.Max(68, spacing & 0xFFFF);
                int cellH = Math.Max(78, (spacing >> 16) & 0xFFFF);

                // Identify ListView indices belonging to our restored items vs pre-existing desktop icons
                HashSet<int> restoredLvIndices = new HashSet<int>();
                List<DockItemConfig> ordered = new List<DockItemConfig>();
                for (int i = 0; i < restoredItems.Count; i++)
                {
                    int lvIdx = FindRestoredListViewIndex(nameToIdx, restoredItems[i]);
                    if (lvIdx >= 0)
                    {
                        restoredLvIndices.Add(lvIdx);
                        ordered.Add(restoredItems[i]);
                    }
                }
                if (ordered.Count == 0) return;

                // Place items that have saved original coordinates FIRST (column-major order), then fallback items
                ordered.Sort(delegate(DockItemConfig a, DockItemConfig b)
                {
                    if (a.HasOrigPos != b.HasOrigPos) return a.HasOrigPos ? -1 : 1;
                    if (a.HasOrigPos && b.HasOrigPos)
                    {
                        int cmpX = a.OrigDesktopX.CompareTo(b.OrigDesktopX);
                        if (cmpX != 0) return cmpX;
                        return a.OrigDesktopY.CompareTo(b.OrigDesktopY);
                    }
                    return 0;
                });

                List<System.Drawing.Point> occupied = new List<System.Drawing.Point>();
                int minX = int.MaxValue;
                int minY = int.MaxValue;

                foreach (KeyValuePair<int, System.Drawing.Point> kv in idxToPos)
                {
                    if (!restoredLvIndices.Contains(kv.Key))
                    {
                        occupied.Add(kv.Value);
                        if (kv.Value.X >= 0 && kv.Value.X < minX) minX = kv.Value.X;
                        if (kv.Value.Y >= 0 && kv.Value.Y < minY) minY = kv.Value.Y;
                    }
                }

                int startX = (minX < 200 && minX >= 0) ? minX : 22;
                int startY = (minY < 200 && minY >= 0) ? minY : 10;
                int screenH = Forms.Screen.PrimaryScreen.WorkingArea.Height;
                int screenW = Forms.Screen.PrimaryScreen.WorkingArea.Width;
                int rowsPerCol = Math.Max(4, (screenH - startY - 20) / cellH);
                int maxCols = Math.Max(4, (screenW - startX - 20) / cellW);

                // Compute final target coordinate for every restored item
                List<KeyValuePair<int, System.Drawing.Point>> placements = new List<KeyValuePair<int, System.Drawing.Point>>();
                for (int i = 0; i < ordered.Count; i++)
                {
                    DockItemConfig item = ordered[i];
                    int lvIdx = FindRestoredListViewIndex(nameToIdx, item);
                    if (lvIdx < 0) continue;

                    System.Drawing.Point targetPt;
                    if (item.HasOrigPos && !IsPositionOccupied(occupied, item.OrigDesktopX, item.OrigDesktopY, cellW, cellH))
                    {
                        targetPt = new System.Drawing.Point(item.OrigDesktopX, item.OrigDesktopY);
                    }
                    else
                    {
                        targetPt = FindNextFreeDesktopSlot(occupied, startX, startY, cellW, cellH, rowsPerCol, maxCols);
                    }

                    occupied.Add(targetPt);
                    placements.Add(new KeyValuePair<int, System.Drawing.Point>(lvIdx, targetPt));
                }

                // Temporarily disable Snap-to-Grid & run 2-pass (Evacuate -> Place) so restored icons
                // NEVER bounce off each other when swapping back into their original desktop coordinates!
                if (hadSnapToGrid)
                {
                    SendMessage(lv, LVM_SETEXTENDEDLISTVIEWSTYLE, new IntPtr(LVS_EX_SNAPTOGRID), IntPtr.Zero);
                }

                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass == 1)
                    {
                        System.Threading.Thread.Sleep(240);
                        // Verify if Explorer drifted any icon during async shell updates
                        Dictionary<string, int> checkNames;
                        Dictionary<int, System.Drawing.Point> checkPos;
                        ReadDesktopListViewSnapshot(lv, hProc, remoteMem, remoteText, remotePt, lviSize, textBytes, ptSize, out checkNames, out checkPos);

                        bool needsFix = false;
                        placements.Clear();
                        for (int i = 0; i < ordered.Count; i++)
                        {
                            // Re-resolve indices in case Explorer re-indexed
                            int lvIdx = FindRestoredListViewIndex(checkNames, ordered[i]);
                            if (lvIdx < 0) continue;
                            System.Drawing.Point expected = ordered[i].HasOrigPos
                                ? new System.Drawing.Point(ordered[i].OrigDesktopX, ordered[i].OrigDesktopY)
                                : checkPos[lvIdx];
                            if (ordered[i].HasOrigPos && checkPos.ContainsKey(lvIdx))
                            {
                                System.Drawing.Point actual = checkPos[lvIdx];
                                if (Math.Abs(actual.X - expected.X) > 16 || Math.Abs(actual.Y - expected.Y) > 16)
                                {
                                    needsFix = true;
                                }
                            }
                        }
                        if (!needsFix) break;

                        // Re-compute placements cleanly with latest ListView indices
                        occupied.Clear();
                        HashSet<int> latestRestored = new HashSet<int>();
                        for (int i = 0; i < ordered.Count; i++)
                        {
                            int idx = FindRestoredListViewIndex(checkNames, ordered[i]);
                            if (idx >= 0) latestRestored.Add(idx);
                        }
                        foreach (KeyValuePair<int, System.Drawing.Point> kv in checkPos)
                        {
                            if (!latestRestored.Contains(kv.Key)) occupied.Add(kv.Value);
                        }
                        for (int i = 0; i < ordered.Count; i++)
                        {
                            int idx = FindRestoredListViewIndex(checkNames, ordered[i]);
                            if (idx < 0) continue;
                            System.Drawing.Point targetPt = (ordered[i].HasOrigPos && !IsPositionOccupied(occupied, ordered[i].OrigDesktopX, ordered[i].OrigDesktopY, cellW, cellH))
                                ? new System.Drawing.Point(ordered[i].OrigDesktopX, ordered[i].OrigDesktopY)
                                : FindNextFreeDesktopSlot(occupied, startX, startY, cellW, cellH, rowsPerCol, maxCols);
                            occupied.Add(targetPt);
                            placements.Add(new KeyValuePair<int, System.Drawing.Point>(idx, targetPt));
                        }
                    }

                    // Pass A: Evacuate all restored items to temporary off-screen staging coordinates
                    for (int i = 0; i < placements.Count; i++)
                    {
                        ApplyPosition(lv, hProc, remotePt, placements[i].Key, screenW + 500 + i * 90, 20);
                    }

                    // Pass B: Place every restored item into its exact target coordinate
                    for (int i = 0; i < placements.Count; i++)
                    {
                        ApplyPosition(lv, hProc, remotePt, placements[i].Key, placements[i].Value.X, placements[i].Value.Y);
                    }
                }

                InvalidateRect(lv, IntPtr.Zero, true);
            }
            catch
            {
            }
            finally
            {
                if (hadSnapToGrid)
                {
                    try { SendMessage(lv, LVM_SETEXTENDEDLISTVIEWSTYLE, new IntPtr(LVS_EX_SNAPTOGRID), new IntPtr(LVS_EX_SNAPTOGRID)); } catch { }
                }
                if (remoteMem != IntPtr.Zero) VirtualFreeEx(hProc, remoteMem, IntPtr.Zero, MEM_RELEASE);
                CloseHandle(hProc);
            }
        }

        private static bool IsPositionOccupied(List<System.Drawing.Point> occupied, int x, int y, int cellW, int cellH)
        {
            int threshX = Math.Max(28, cellW / 2);
            int threshY = Math.Max(28, cellH / 2);
            for (int i = 0; i < occupied.Count; i++)
            {
                if (Math.Abs(occupied[i].X - x) < threshX && Math.Abs(occupied[i].Y - y) < threshY)
                {
                    return true;
                }
            }
            return false;
        }

        private static System.Drawing.Point FindNextFreeDesktopSlot(
            List<System.Drawing.Point> occupied, int startX, int startY, int cellW, int cellH, int rowsPerCol, int maxCols)
        {
            for (int col = 0; col < maxCols; col++)
            {
                for (int row = 0; row < rowsPerCol; row++)
                {
                    int cx = startX + col * cellW;
                    int cy = startY + row * cellH;
                    if (!IsPositionOccupied(occupied, cx, cy, cellW, cellH))
                    {
                        return new System.Drawing.Point(cx, cy);
                    }
                }
            }
            return new System.Drawing.Point(startX, startY);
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
