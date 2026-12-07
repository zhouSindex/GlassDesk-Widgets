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
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public static class AppInfo
    {
        public const string Version = "1.5.0";
        public const string ShortVersion = "v1.5.0";
        public const string GitHubOwner = "zhouSindex";
        public const string GitHubRepo = "GlassDesk-Widgets";
        public const string UserAgent = "GlassDesk-Widgets/1.5.0";
    }

    public static class RenderPerformance
    {
        private static readonly Stopwatch SharedClock = Stopwatch.StartNew();
        private static int _targetFps = 60;
        private static bool _smoothMode = false;
        private static double _minFrameInterval = 1.0 / 60.0;

        public static event Action SettingsChanged;

        public static int TargetFps
        {
            get { return _targetFps; }
        }

        public static bool SmoothMode
        {
            get { return _smoothMode; }
        }

        public static bool IsUnlimited
        {
            get { return _targetFps <= 0; }
        }

        public static double NowSeconds
        {
            get { return SharedClock.Elapsed.TotalSeconds; }
        }

        public static void ApplySettings(PerformanceSettings perf)
        {
            int nextFps = 60;
            bool nextSmooth = false;
            if (perf != null)
            {
                nextFps = NormalizeTargetFps(perf.TargetFps);
                nextSmooth = perf.SmoothMode;
            }
            bool changed = (nextFps != _targetFps) || (nextSmooth != _smoothMode);
            _targetFps = nextFps;
            _smoothMode = nextSmooth;
            _minFrameInterval = (nextFps <= 0) ? 0.0 : (1.0 / nextFps);

            if (changed)
            {
                ThemeEngine.ClearStyleCache();
                Action handler = SettingsChanged;
                if (handler != null)
                {
                    try { handler(); } catch { }
                }
            }
        }

        public static int NormalizeTargetFps(int fps)
        {
            if (fps <= 0) return 0; // 0 = Unlimited (monitor VSync / WPF max)
            if (fps < 30) return 30;
            if (fps > 240) return 240;
            return fps;
        }

        public static void ApplyAnimationFrameRate(Timeline anim)
        {
            if (anim == null) return;
            try
            {
                // WPF defaults Storyboards to 60fps when null; use 240/360 for uncapped so high-refresh screens shine!
                int desired = (_targetFps <= 0) ? 360 : _targetFps;
                Timeline.SetDesiredFrameRate(anim, desired);
            }
            catch
            {
            }
        }

        public static bool ShouldRenderFrame(double nowSeconds, ref double lastRenderTime, out double dt)
        {
            if (lastRenderTime <= 0.0)
            {
                lastRenderTime = nowSeconds;
                dt = 0.016;
                return true;
            }
            double elapsed = nowSeconds - lastRenderTime;
            if (elapsed <= 0.0)
            {
                dt = 0.0;
                return false;
            }
            // Slight 8% jitter tolerance prevents 60fps target from half-stepping to 30fps on 60Hz VSync!
            if (_minFrameInterval > 0.0 && elapsed < _minFrameInterval * 0.92)
            {
                dt = 0.0;
                return false;
            }
            lastRenderTime = nowSeconds;
            dt = (elapsed > 0.05) ? 0.05 : elapsed;
            return true;
        }
    }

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

        [DataMember]
        public string GlassMaterial { get; set; } // "frosted" (default) or "liquid"

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            CustomOpacity = 43;
            FeatherBlend = 9;
            GlassMaterial = "frosted";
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
            t.GlassMaterial = "frosted";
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
            c.GlassMaterial = string.IsNullOrEmpty(this.GlassMaterial) ? "frosted" : this.GlassMaterial;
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
        public bool HideAppNames { get; set; }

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
        public bool WatchdogRestoreOnKill { get; set; }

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
            HideAppNames = false;
            UseCustomStyle = false;
            CornerRadius = 20.0;
            ReflectionQuality = "high";
            AutoCollectAndRestoreDesktop = true;
            WatchdogRestoreOnKill = true;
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
            d.HideAppNames = false;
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
            d.WatchdogRestoreOnKill = true;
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
    public class UpdateSettings
    {
        [DataMember]
        public bool AutoUpdateEnabled { get; set; }

        [DataMember]
        public int CheckIntervalHours { get; set; }

        [DataMember]
        public bool UseMirrorFallback { get; set; }

        [DataMember]
        public string LastCheckUtc { get; set; }

        [DataMember]
        public string LastKnownVersion { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            AutoUpdateEnabled = true;
            CheckIntervalHours = 24;
            UseMirrorFallback = true;
            LastCheckUtc = "";
            LastKnownVersion = "";
        }

        public static UpdateSettings CreateDefault()
        {
            UpdateSettings u = new UpdateSettings();
            u.AutoUpdateEnabled = true;
            u.CheckIntervalHours = 24;
            u.UseMirrorFallback = true;
            u.LastCheckUtc = "";
            u.LastKnownVersion = "";
            return u;
        }
    }

    [DataContract]
    public class PerformanceSettings
    {
        [DataMember]
        public int TargetFps { get; set; } // 0 = Unlimited, 30..240 = FPS cap

        [DataMember]
        public bool SmoothMode { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            TargetFps = 60;
            SmoothMode = false;
        }

        public static PerformanceSettings CreateDefault()
        {
            PerformanceSettings p = new PerformanceSettings();
            p.TargetFps = 60;
            p.SmoothMode = false;
            return p;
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
        public UpdateSettings Update { get; set; }

        [DataMember]
        public PerformanceSettings Performance { get; set; }

        [DataMember]
        public bool Initialized { get; set; }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext ctx)
        {
            Language = "zh-CN";
            Festival = FestivalSettings.CreateDefault();
            Update = UpdateSettings.CreateDefault();
            Performance = PerformanceSettings.CreateDefault();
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
            cfg.Update = UpdateSettings.CreateDefault();
            cfg.Performance = PerformanceSettings.CreateDefault();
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
            if (!string.Equals(t.GlassMaterial, "liquid", StringComparison.OrdinalIgnoreCase))
            {
                t.GlassMaterial = "frosted";
            }
            else
            {
                t.GlassMaterial = "liquid";
            }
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

            if (cfg.Update == null) cfg.Update = UpdateSettings.CreateDefault();
            if (cfg.Update.CheckIntervalHours <= 0) cfg.Update.CheckIntervalHours = 24;
            if (cfg.Update.CheckIntervalHours > 720) cfg.Update.CheckIntervalHours = 720;
            if (cfg.Update.LastCheckUtc == null) cfg.Update.LastCheckUtc = "";
            if (cfg.Update.LastKnownVersion == null) cfg.Update.LastKnownVersion = "";

            if (cfg.Performance == null) cfg.Performance = PerformanceSettings.CreateDefault();
            cfg.Performance.TargetFps = RenderPerformance.NormalizeTargetFps(cfg.Performance.TargetFps);
            RenderPerformance.ApplySettings(cfg.Performance);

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

        private static readonly object SaveIoLock = new object();
        private static DispatcherTimer _deferredSaveTimer;
        private static GlassDeskConfig _pendingSaveCfg;

        private static string SerializeConfig(GlassDeskConfig cfg)
        {
            if (cfg == null) return null;
            if (cfg.Docks != null && cfg.Docks.Count > 0)
            {
                cfg.Dock = cfg.Docks[0];
            }
            using (MemoryStream ms = new MemoryStream())
            {
                DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(GlassDeskConfig));
                ser.WriteObject(ms, cfg);
                return Utf8NoBom.GetString(ms.ToArray());
            }
        }

        private static void WriteJsonAtomic(string json)
        {
            if (string.IsNullOrEmpty(json)) return;
            lock (SaveIoLock)
            {
                try
                {
                    string target = ConfigPath;
                    string tmp = target + ".tmp";
                    File.WriteAllText(tmp, json, Utf8NoBom);
                    try
                    {
                        if (File.Exists(target))
                        {
                            File.Copy(tmp, target, true);
                            File.Delete(tmp);
                        }
                        else
                        {
                            File.Move(tmp, target);
                        }
                    }
                    catch
                    {
                        File.WriteAllText(target, json, Utf8NoBom);
                        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    }
                }
                catch
                {
                }
            }
        }

        public static void Save(GlassDeskConfig cfg)
        {
            try
            {
                if (_deferredSaveTimer != null && _deferredSaveTimer.IsEnabled)
                {
                    _deferredSaveTimer.Stop();
                }
                _pendingSaveCfg = null;
                string json = SerializeConfig(cfg);
                WriteJsonAtomic(json);
            }
            catch
            {
            }
        }

        public static void SaveDeferred(GlassDeskConfig cfg)
        {
            SaveDeferred(cfg, 300);
        }

        public static void SaveDeferred(GlassDeskConfig cfg, int delayMs)
        {
            if (cfg == null) return;
            _pendingSaveCfg = cfg;
            try
            {
                if (Application.Current == null || Application.Current.Dispatcher == null)
                {
                    Save(cfg);
                    return;
                }
                if (_deferredSaveTimer == null)
                {
                    _deferredSaveTimer = new DispatcherTimer(DispatcherPriority.Background, Application.Current.Dispatcher);
                    _deferredSaveTimer.Tick += delegate
                    {
                        _deferredSaveTimer.Stop();
                        GlassDeskConfig toWrite = _pendingSaveCfg;
                        _pendingSaveCfg = null;
                        if (toWrite == null) return;
                        try
                        {
                            // Serialize on UI thread for snapshot consistency, write disk asynchronously off UI thread!
                            string json = SerializeConfig(toWrite);
                            ThreadPool.QueueUserWorkItem(delegate { WriteJsonAtomic(json); });
                        }
                        catch
                        {
                        }
                    };
                }
                _deferredSaveTimer.Stop();
                _deferredSaveTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(80, delayMs));
                _deferredSaveTimer.Start();
            }
            catch
            {
                Save(cfg);
            }
        }

        public static void FlushSave()
        {
            try
            {
                if (_deferredSaveTimer != null && _deferredSaveTimer.IsEnabled)
                {
                    _deferredSaveTimer.Stop();
                }
                GlassDeskConfig toWrite = _pendingSaveCfg;
                _pendingSaveCfg = null;
                if (toWrite != null)
                {
                    string json = SerializeConfig(toWrite);
                    WriteJsonAtomic(json);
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
            string actual;
            return DesktopLayoutManager.RestoreShortcutFileCleanly(item, out actual);
        }

        public static bool RestoreShortcutToDesktop(DockItemConfig item, out string actualTargetPath)
        {
            return DesktopLayoutManager.RestoreShortcutFileCleanly(item, out actualTargetPath);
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
        public bool IsLiquidGlass { get; set; }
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

        private static readonly Dictionary<string, ResolvedGlassStyle> _styleCache = new Dictionary<string, ResolvedGlassStyle>(StringComparer.Ordinal);
        private static readonly Dictionary<string, MediaBrush> _featherBrushCache = new Dictionary<string, MediaBrush>(StringComparer.Ordinal);
        private static readonly Queue<string> _featherCacheOrder = new Queue<string>();
        private static readonly Dictionary<string, MediaBrush> _liquidBrushCache = new Dictionary<string, MediaBrush>(StringComparer.Ordinal);
        private static readonly Queue<string> _liquidCacheOrder = new Queue<string>();
        private static readonly RadialGradientBrush SharedLiquidGlintLight = CreateFrozenLiquidGlint(false);
        private static readonly RadialGradientBrush SharedLiquidGlintDark = CreateFrozenLiquidGlint(true);
        private static readonly SolidColorBrush HitTestTransparentBrush = CreateFrozenBrush(1, 128, 128, 128);
        private static readonly System.Windows.Media.Effects.DropShadowEffect SharedDarkTextShadow = CreateFrozenShadow(MediaColor.FromRgb(0, 0, 0), 1.0, 4.5, 0.88);
        private static readonly System.Windows.Media.Effects.DropShadowEffect SharedLightTextShadow = CreateFrozenShadow(MediaColor.FromRgb(255, 255, 255), 0.0, 4.0, 0.85);

        private static RadialGradientBrush CreateFrozenLiquidGlint(bool isDark)
        {
            RadialGradientBrush rg = new RadialGradientBrush
            {
                Center = new MediaPoint(0.5, 0.5),
                GradientOrigin = new MediaPoint(0.5, 0.36),
                RadiusX = 0.52,
                RadiusY = 0.52
            };
            if (isDark)
            {
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(62, 255, 255, 255), 0.0));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(44, 214, 244, 255), 0.32));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(18, 236, 216, 255), 0.66));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 1.0));
            }
            else
            {
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(78, 255, 255, 255), 0.0));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(52, 220, 248, 255), 0.34));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(20, 244, 224, 255), 0.68));
                rg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 1.0));
            }
            rg.Freeze();
            return rg;
        }

        public static RadialGradientBrush GetLiquidGlintBrush(bool isDark)
        {
            return isDark ? SharedLiquidGlintDark : SharedLiquidGlintLight;
        }

        public static bool IsLiquidMaterial(ThemeSettings state)
        {
            return state != null && string.Equals(state.GlassMaterial, "liquid", StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsSidelessBorder(ThemeSettings state)
        {
            return state != null && IsSidelessBorder(state.BorderMode);
        }

        public static bool IsSidelessBorder(string borderMode)
        {
            return string.Equals(borderMode, "sideless", StringComparison.OrdinalIgnoreCase);
        }

        public static double GetSidelessFadeFraction(int featherBlend)
        {
            int clamped = Math.Max(0, Math.Min(100, featherBlend));
            // 0% -> sleek 3.5% end taper; 9% -> ~6.2%; 50% -> ~19%; 100% -> dramatic 38% beam fade
            return 0.035 + (clamped / 100.0) * 0.345;
        }

        public static MediaBrush BuildSidelessHorizontalFadeMask(int featherBlend)
        {
            double frac = GetSidelessFadeFraction(featherBlend);
            if (frac > 0.46) frac = 0.46;
            LinearGradientBrush mask = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0, 0.5),
                EndPoint = new MediaPoint(1, 0.5)
            };
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 0.0));
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, 255, 255, 255), frac * 0.55));
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(255, 255, 255, 255), frac));
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(255, 255, 255, 255), 1.0 - frac));
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(145, 255, 255, 255), 1.0 - frac * 0.55));
            mask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 1.0));
            mask.Freeze();
            return mask;
        }

        private static SolidColorBrush CreateFrozenBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        private static System.Windows.Media.Effects.DropShadowEffect CreateFrozenShadow(MediaColor color, double depth, double blur, double opacity)
        {
            System.Windows.Media.Effects.DropShadowEffect ds = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = color,
                Direction = 270,
                ShadowDepth = depth,
                BlurRadius = blur,
                Opacity = opacity
            };
            ds.Freeze();
            return ds;
        }

        public static void ClearStyleCache()
        {
            _styleCache.Clear();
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
            string festKey = (allowFestival && festPal != null) ? (FestivalEngine.GetCurrentActiveKey() ?? "") : "";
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
            string borderMode = state.BorderMode ?? "normal";
            string borderHex = state.BorderCustomHex ?? "#FFFFFF";
            int featherBlend = Math.Max(0, Math.Min(100, state.FeatherBlend));
            bool isLiquid = IsLiquidMaterial(state);
            bool smoothMode = RenderPerformance.SmoothMode;

            string cacheKey = string.Concat(
                r.ToString(), ",", g.ToString(), ",", b.ToString(), "|",
                pct.ToString(), "|", borderMode, "|", borderHex, "|",
                featherBlend.ToString(), "|", festKey, "|", isLiquid ? "L" : "F", "|", smoothMode ? "1" : "0");

            ResolvedGlassStyle cached;
            if (_styleCache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            bool isNone = (pct <= 0);
            byte wpfAlpha = (byte)Math.Max(0, Math.Min(255, Math.Round(pct * 2.55)));
            byte tbAlpha = wpfAlpha;
            byte borderAlpha = isNone ? (byte)0 : (byte)Math.Min(220, 52 + Math.Round(pct * 1.55));

            bool isFeather = string.Equals(borderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = IsSidelessBorder(borderMode);
            bool isCustomBorder = string.Equals(borderMode, "custom", StringComparison.OrdinalIgnoreCase);

            // Disable hard rectangular DWM backdrop for 0% opacity, feather, sideless open-ribbon,
            // liquid crystal glass, or Smooth Mode so Windows 11 NEVER casts a faint rectangular outer frame!
            bool disableDwmBackdrop = isNone || isFeather || isSideless || isLiquid || smoothMode;

            double luma = 0.299 * r + 0.587 * g + 0.114 * b;
            bool isDark = (pct <= (isLiquid ? 28 : 22)) || (luma < 118.0);

            ResolvedGlassStyle res = new ResolvedGlassStyle();
            res.R = r; res.G = g; res.B = b;
            res.IsTransparentMode = disableDwmBackdrop;
            res.IsDarkBackground = isDark;
            res.IsLiquidGlass = isLiquid;
            res.UseDwmRoundCorner = !disableDwmBackdrop;

            // Neutral backdrop blur (ACCENT_ENABLE_BLURBEHIND, GradientColor=0) avoids Windows 11's
            // low-alpha acrylic dark/black fallback bug, while WPF OuterBackground drives crisp tint & all 5 opacity tiers!
            res.DwmAbgrColor = 0x00000000u;

            if (isNone)
            {
                res.DwmBorderBgr = 0xFFFFFFFE;
                res.OuterBorderThickness = new Thickness(0);
                // 1/255 alpha is invisible to the human eye while keeping AllowsTransparency=true windows 100% hit-testable!
                res.OuterBackground = HitTestTransparentBrush;
                res.OuterBorderBrush = MediaBrushes.Transparent;
            }
            else if (isFeather || isSideless)
            {
                // Exact per-window SDF feathered / sideless ribbon brush is generated dynamically
                res.DwmBorderBgr = 0xFFFFFFFE;
                res.OuterBorderThickness = new Thickness(0);
                res.OuterBorderBrush = MediaBrushes.Transparent;
                res.OuterBackground = MediaBrushes.Transparent;
            }
            else if (isCustomBorder)
            {
                byte brC, bgC, bbC;
                if (!TryParseHexRgb(borderHex, out brC, out bgC, out bbC))
                {
                    brC = 255; bgC = 255; bbC = 255;
                }
                res.DwmBorderBgr = ((uint)bbC << 16) | ((uint)bgC << 8) | (uint)brC;
                res.OuterBorderThickness = new Thickness(1.5);
                res.OuterBorderBrush = CreateFrozenBrush(225, brC, bgC, bbC);

                byte hiR = (byte)Math.Min(255, r + 28);
                byte hiG = (byte)Math.Min(255, g + 28);
                byte hiB = (byte)Math.Min(255, b + 28);
                byte topA = (byte)Math.Min(225, wpfAlpha + 14);
                byte botA = (byte)Math.Max(10, wpfAlpha - 6);
                LinearGradientBrush lg = new LinearGradientBrush(
                    MediaColor.FromArgb(topA, hiR, hiG, hiB),
                    MediaColor.FromArgb(botA, r, g, b),
                    90);
                lg.Freeze();
                res.OuterBackground = lg;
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
                LinearGradientBrush lg = new LinearGradientBrush(
                    MediaColor.FromArgb(topA, hiR, hiG, hiB),
                    MediaColor.FromArgb(botA, r, g, b),
                    90);
                lg.Freeze();
                res.OuterBackground = lg;
                MediaColor bc = (festPal != null)
                    ? MediaColor.FromArgb((byte)Math.Min(205, (int)borderAlpha + 50), festPal.BorderR, festPal.BorderG, festPal.BorderB)
                    : (isDark
                        ? MediaColor.FromArgb((byte)Math.Min(110, (int)borderAlpha), 255, 255, 255)
                        : MediaColor.FromArgb(borderAlpha, 255, 255, 255));
                res.OuterBorderBrush = CreateFrozenBrush(bc.A, bc.R, bc.G, bc.B);
            }

            bool useLightTextShadow = false;
            if (festPal != null)
            {
                double festLuma = 0.299 * festPal.PrimaryText.R + 0.587 * festPal.PrimaryText.G + 0.114 * festPal.PrimaryText.B;
                useLightTextShadow = (festLuma >= 150.0);
                res.PrimaryTextBrush = CreateFrozenBrush(255, festPal.PrimaryText.R, festPal.PrimaryText.G, festPal.PrimaryText.B);
                res.SecondaryTextBrush = CreateFrozenBrush(240, festPal.SecondaryText.R, festPal.SecondaryText.G, festPal.SecondaryText.B);
                res.HeaderBgBrush = CreateFrozenBrush(36, festPal.BorderR, festPal.BorderG, festPal.BorderB);
                res.HeaderBorderBrush = CreateFrozenBrush(95, festPal.BorderR, festPal.BorderG, festPal.BorderB);
                res.BadgeBgBrush = CreateFrozenBrush(155, festPal.AccentR, festPal.AccentG, festPal.AccentB);
            }
            else if (isDark)
            {
                useLightTextShadow = true;
                res.PrimaryTextBrush = CreateFrozenBrush(255, 255, 255, 255);
                res.SecondaryTextBrush = CreateFrozenBrush(238, 236, 236, 246);
                res.HeaderBgBrush = CreateFrozenBrush(38, 255, 255, 255);
                res.HeaderBorderBrush = CreateFrozenBrush(72, 255, 255, 255);
                res.BadgeBgBrush = CreateFrozenBrush(140, 32, 30, 48);
            }
            else
            {
                useLightTextShadow = false;
                byte tr = (byte)(r * 0.16);
                byte tg = (byte)(g * 0.14);
                byte tb = (byte)(b * 0.18);
                res.PrimaryTextBrush = CreateFrozenBrush(255, tr, tg, tb);
                res.SecondaryTextBrush = CreateFrozenBrush(238, (byte)Math.Min(255, tr + 24), (byte)Math.Min(255, tg + 20), (byte)Math.Min(255, tb + 26));
                res.HeaderBgBrush = CreateFrozenBrush(36, 255, 255, 255);
                res.HeaderBorderBrush = CreateFrozenBrush(88, 255, 255, 255);
                res.BadgeBgBrush = CreateFrozenBrush(165, 255, 255, 255);
            }

            if (useLightTextShadow)
            {
                res.ButtonRestBgBrush = isLiquid
                    ? CreateFrozenBrush(smoothMode ? (byte)138 : (byte)96, 30, 34, 52)
                    : CreateFrozenBrush(smoothMode ? (byte)155 : (byte)120, 22, 20, 34);
                res.ButtonRestBorderBrush = isLiquid
                    ? CreateFrozenBrush(215, 240, 250, 255)
                    : CreateFrozenBrush(165, 255, 255, 255);
                // Keep crisp shared shadow in standard mode (or when very transparent even in smooth mode so 0% stays legible)
                res.TextShadowEffect = (smoothMode && pct > 18) ? null : SharedDarkTextShadow;
            }
            else
            {
                res.ButtonRestBgBrush = isLiquid
                    ? CreateFrozenBrush(smoothMode ? (byte)158 : (byte)118, 255, 255, 255)
                    : CreateFrozenBrush(smoothMode ? (byte)165 : (byte)135, 255, 255, 255);
                res.ButtonRestBorderBrush = isLiquid
                    ? CreateFrozenBrush(225, 255, 255, 255)
                    : CreateFrozenBrush(175, 110, 96, 145);
                res.TextShadowEffect = smoothMode ? null : SharedLightTextShadow;
            }

            res.AccentSolidBrush = CreateFrozenBrush(210, r, g, b);
            res.DropOverlayBgBrush = CreateFrozenBrush(160, r, g, b);
            res.TaskbarRgbaHex = string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", r, g, b, tbAlpha);

            if (_styleCache.Count >= 24)
            {
                _styleCache.Clear();
            }
            _styleCache[cacheKey] = res;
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

            MenuItem sidelessMi = new MenuItem
            {
                Header = L.T("border_sideless"),
                IsCheckable = true,
                IsChecked = IsSidelessBorder(curMode)
            };
            sidelessMi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.BorderMode = "sideless";
                onApply(next, syncAll, syncTaskbar);
            };
            borderMenu.Items.Add(sidelessMi);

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
                    IsChecked = string.Equals(curMode, "feather", StringComparison.OrdinalIgnoreCase) || IsSidelessBorder(curMode)
                };
                sliderMi.Click += delegate { onOpenCustomFeatherSlider(); };
                blendSub.Items.Add(sliderMi);
            }
            borderMenu.Items.Add(blendSub);
        }

        public static void PopulateWpfMaterialMenu(
            MenuItem materialMenu,
            ThemeSettings activeTheme,
            bool syncAll,
            bool syncTaskbar,
            Action<ThemeSettings, bool, bool> onApply)
        {
            materialMenu.Items.Clear();
            bool isLiquid = IsLiquidMaterial(activeTheme);

            MenuItem frostedMi = new MenuItem
            {
                Header = L.T("mat_frosted"),
                IsCheckable = true,
                IsChecked = !isLiquid
            };
            frostedMi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.GlassMaterial = "frosted";
                onApply(next, syncAll, syncTaskbar);
            };
            materialMenu.Items.Add(frostedMi);

            MenuItem liquidMi = new MenuItem
            {
                Header = L.T("mat_liquid"),
                IsCheckable = true,
                IsChecked = isLiquid
            };
            liquidMi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                next.GlassMaterial = "liquid";
                onApply(next, syncAll, syncTaskbar);
            };
            materialMenu.Items.Add(liquidMi);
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
            bool isFeatherOrSideless = string.Equals(activeTheme.BorderMode, "feather", StringComparison.OrdinalIgnoreCase) || IsSidelessBorder(activeTheme.BorderMode);
            MenuItem mi = new MenuItem
            {
                Header = label,
                IsCheckable = true,
                IsChecked = isFeatherOrSideless && activeTheme.FeatherBlend == blend
            };
            mi.Click += delegate
            {
                ThemeSettings next = activeTheme.Clone();
                if (!IsSidelessBorder(next.BorderMode)) next.BorderMode = "feather";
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
            return BuildFeatheredGlassBrush(widthDip, heightDip, cornerRadiusDip, r, g, b, opacityPercent, featherBlend, false);
        }

        public static MediaBrush BuildFeatheredGlassBrush(
            double widthDip,
            double heightDip,
            double cornerRadiusDip,
            byte r,
            byte g,
            byte b,
            int opacityPercent,
            int featherBlend,
            bool fastDraft)
        {
            int pct = Math.Max(0, Math.Min(100, opacityPercent));
            if (pct <= 0)
            {
                return HitTestTransparentBrush;
            }

            double wDip = Math.Max(40.0, widthDip);
            double hDip = Math.Max(40.0, heightDip);
            int clampedBlend = Math.Max(0, Math.Min(100, featherBlend));
            double resScale = (fastDraft || RenderPerformance.SmoothMode) ? 0.28 : 0.45;
            int bw = Math.Max(28, (int)Math.Round(wDip * resScale));
            int bh = Math.Max(20, (int)Math.Round(hDip * resScale));
            int rKey = (int)Math.Round(cornerRadiusDip * 2.0);

            string cacheKey = string.Concat(
                bw.ToString(), "x", bh.ToString(), "|", rKey.ToString(), "|",
                r.ToString(), ",", g.ToString(), ",", b.ToString(), "|",
                pct.ToString(), "|", clampedBlend.ToString());

            MediaBrush cached;
            if (_featherBrushCache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            // Smooth continuous core opacity spanning 1%..100%
            double maxAlpha = Math.Min(255.0, Math.Round(pct * 2.65));
            double minDim = Math.Min(wDip, hDip);

            // Smooth continuous feather blend spanning 0%..100% proportionally to component size!
            double bFrac = clampedBlend / 100.0;
            double halfMin = minDim * 0.5;
            double featherDip = (clampedBlend <= 0) ? 1.5 : Math.Max(2.0, halfMin * (0.08 + 0.92 * bFrac));
            double falloffPow = 1.0 + 0.56 * bFrac;
            double peakScale = (bFrac > 0.78) ? (1.0 - 0.10 * ((bFrac - 0.78) / 0.22)) : 1.0;
            maxAlpha *= peakScale;

            // Precompute 256-entry smoothstep^falloffPow LUT (~10x faster than per-pixel Math.Pow!)
            double[] alphaLut = new double[257];
            for (int i = 0; i <= 256; i++)
            {
                double tt = i / 256.0;
                double sm = tt * tt * (3.0 - 2.0 * tt);
                alphaLut[i] = Math.Pow(sm, falloffPow);
            }

            double scaleX = bw / wDip;
            double scaleY = bh / hDip;
            double scaleAvg = (scaleX + scaleY) * 0.5;

            double halfW = bw * 0.5;
            double halfH = bh * 0.5;
            double radPx = Math.Max(0.0, Math.Min(Math.Min(halfW, halfH), cornerRadiusDip * scaleAvg));
            double featherPx = Math.Max(2.0, featherDip * scaleAvg);
            double invFeatherPx = 1.0 / featherPx;
            double bx = Math.Max(0.0, halfW - radPx);
            double by = Math.Max(0.0, halfH - radPx);
            bool addGrain = !fastDraft && !RenderPerformance.SmoothMode;

            byte[] pixels = new byte[bw * bh * 4];
            int stride = bw * 4;
            for (int y = 0; y < bh; y++)
            {
                double py = Math.Abs((y + 0.5) - halfH);
                double dy = py - by;
                double topFactor = 1.0 - (double)y / bh;
                double vGrad = 1.0 + 0.10 * topFactor; // gentle top glass highlight
                double cr = Math.Min(255.0, r * vGrad + 8.0 * topFactor);
                double cg = Math.Min(255.0, g * vGrad + 8.0 * topFactor);
                double cb = Math.Min(255.0, b * vGrad + 8.0 * topFactor);
                double qy = (dy > 0.0) ? dy : 0.0;
                double qySq = qy * qy;

                int rowBase = y * stride;
                for (int x = 0; x < bw; x++)
                {
                    double px = Math.Abs((x + 0.5) - halfW);
                    double dx = px - bx;

                    double sdf;
                    if (dx > 0.0 && qy > 0.0)
                    {
                        sdf = Math.Sqrt(dx * dx + qySq) - radPx;
                    }
                    else
                    {
                        sdf = (dx > dy ? dx : dy) - radPx;
                    }

                    // Inset by 0.75px so the very outermost pixel ring is strictly 0% alpha (zero seam)
                    double distInside = -sdf - 0.75;
                    if (distInside <= 0.0) continue;

                    double alphaFactor;
                    if (distInside >= featherPx)
                    {
                        alphaFactor = 1.0;
                    }
                    else
                    {
                        int lutIdx = (int)(distInside * invFeatherPx * 256.0);
                        if (lutIdx < 0) lutIdx = 0;
                        else if (lutIdx > 256) lutIdx = 256;
                        alphaFactor = alphaLut[lutIdx];
                    }

                    double grain = 0.0;
                    if (addGrain)
                    {
                        int hash = ((x * 73856093) ^ (y * 19349663)) & 255;
                        grain = ((hash * (1.0 / 255.0)) - 0.5) * 10.0 * alphaFactor;
                    }

                    double aOut = maxAlpha * alphaFactor;
                    double premul = aOut * (1.0 / 255.0);

                    int bv = (int)((cb + grain) * premul + 0.5);
                    int gv = (int)((cg + grain) * premul + 0.5);
                    int rv = (int)((cr + grain) * premul + 0.5);
                    int av = (int)(aOut + 0.5);

                    int idx = rowBase + x * 4;
                    pixels[idx]     = (byte)(bv < 0 ? 0 : (bv > 255 ? 255 : bv));
                    pixels[idx + 1] = (byte)(gv < 0 ? 0 : (gv > 255 ? 255 : gv));
                    pixels[idx + 2] = (byte)(rv < 0 ? 0 : (rv > 255 ? 255 : rv));
                    pixels[idx + 3] = (byte)(av < 0 ? 0 : (av > 255 ? 255 : av));
                }
            }

            BitmapSource bmp = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            bmp.Freeze();
            ImageBrush brush = new ImageBrush(bmp);
            brush.Stretch = Stretch.Fill;
            brush.Freeze();

            if (!fastDraft)
            {
                if (_featherBrushCache.Count >= 24 && _featherCacheOrder.Count > 0)
                {
                    string oldest = _featherCacheOrder.Dequeue();
                    _featherBrushCache.Remove(oldest);
                }
                _featherBrushCache[cacheKey] = brush;
                _featherCacheOrder.Enqueue(cacheKey);
            }
            return brush;
        }

        public static MediaBrush BuildCustomRadiusGlassBackground(byte r, byte g, byte b, int opacityPercent, string borderMode, int featherBlend)
        {
            int pct = Math.Max(0, Math.Min(100, opacityPercent));
            if (pct <= 0)
            {
                return HitTestTransparentBrush;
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
                rad.Freeze();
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
            grad.Freeze();
            return grad;
        }

        /// <summary>
        /// Renders a frosted-glass open horizontal ribbon ("sideless" border mode):
        /// two crisp parallel top &amp; bottom glass rims with ZERO left/right vertical walls,
        /// smoothly fading out into the wallpaper at both horizontal ends.
        /// </summary>
        public static MediaBrush BuildSidelessFrostedBrush(
            double widthDip,
            double heightDip,
            byte r,
            byte g,
            byte b,
            int opacityPercent,
            int featherBlend,
            bool isDark,
            bool fastDraft)
        {
            int pct = Math.Max(0, Math.Min(100, opacityPercent));
            if (pct <= 0) return HitTestTransparentBrush;

            double wDip = Math.Max(40.0, widthDip);
            double hDip = Math.Max(24.0, heightDip);
            int clampedBlend = Math.Max(0, Math.Min(100, featherBlend));
            double resScale = (fastDraft || RenderPerformance.SmoothMode) ? 0.34 : 0.70;
            int bw = Math.Max(36, Math.Min(1100, (int)Math.Round(wDip * resScale)));
            int bh = Math.Max(24, Math.Min(680, (int)Math.Round(hDip * resScale)));

            string cacheKey = string.Concat(
                "SF|", bw.ToString(), "x", bh.ToString(), "|",
                r.ToString(), ",", g.ToString(), ",", b.ToString(), "|",
                pct.ToString(), "|", clampedBlend.ToString(), "|", isDark ? "1" : "0");

            MediaBrush cached;
            if (_featherBrushCache.TryGetValue(cacheKey, out cached)) return cached;

            double opFrac = pct / 100.0;
            double baseAlpha = Math.Min(235.0, Math.Round(pct * 2.48));
            double fadeDip = Math.Max(14.0, wDip * GetSidelessFadeFraction(clampedBlend));
            double scaleX = bw / wDip;
            double scaleY = bh / hDip;
            double fadePx = Math.Max(4.0, fadeDip * scaleX);
            double invFadePx = 1.0 / fadePx;
            double rimTopPx = Math.Max(2.35, 2.55 * scaleY);
            double rimBotPx = Math.Max(2.15, 2.30 * scaleY);
            double padY = 1.0; // strict 0-alpha top/bottom outermost pixel ring for silky AA
            bool addGrain = !fastDraft && !RenderPerformance.SmoothMode;

            // Precompute horizontal smoothstep fade LUT (x=0 and x=bw-1 strictly 0 alpha!)
            double[] xFade = new double[bw];
            for (int x = 0; x < bw; x++)
            {
                double distEdge = Math.Min(x + 0.5, bw - (x + 0.5)) - 1.0;
                if (distEdge <= 0.0) { xFade[x] = 0.0; continue; }
                if (distEdge >= fadePx) { xFade[x] = 1.0; continue; }
                double t = distEdge * invFadePx;
                double sm = t * t * (3.0 - 2.0 * t);
                xFade[x] = sm * Math.Pow(sm, 0.25);
            }

            double hiR = Math.Min(255.0, r + 30.0);
            double hiG = Math.Min(255.0, g + 30.0);
            double hiB = Math.Min(255.0, b + 32.0);
            double rimBaseA = isDark ? (95.0 + opFrac * 110.0) : (120.0 + opFrac * 115.0);

            byte[] pixels = new byte[bw * bh * 4];
            int stride = bw * 4;
            for (int y = 0; y < bh; y++)
            {
                double yc = y + 0.5;
                double dTop = yc - padY;
                double dBot = (bh - padY) - yc;
                if (dTop <= 0.0 || dBot <= 0.0) continue;

                double vAA = 1.0;
                if (dTop < 1.0) vAA = dTop;
                else if (dBot < 1.0) vAA = dBot;

                double yFrac = dTop / Math.Max(1.0, bh - padY * 2.0);
                double cr = hiR * (1.0 - yFrac * 0.85) + r * (yFrac * 0.85);
                double cg = hiG * (1.0 - yFrac * 0.85) + g * (yFrac * 0.85);
                double cb = hiB * (1.0 - yFrac * 0.85) + b * (yFrac * 0.85);
                double rowAlpha = baseAlpha * (1.06 - 0.10 * yFrac);

                // Crisp parallel top & bottom glass edge hairlines (zero vertical side borders!)
                double rimMix = 0.0;
                double rimAlphaBoost = 0.0;
                if (dTop < rimTopPx)
                {
                    double rt = 1.0 - (dTop / rimTopPx);
                    rimMix = Math.Sqrt(rt) * 0.84;
                    rimAlphaBoost = rimBaseA * Math.Sqrt(rt);
                }
                else if (dBot < rimBotPx)
                {
                    double rb = 1.0 - (dBot / rimBotPx);
                    rimMix = Math.Sqrt(rb) * 0.68;
                    rimAlphaBoost = rimBaseA * 0.82 * Math.Sqrt(rb);
                }
                // Subtle soft inner reflection band just below top line
                else if (dTop < rimTopPx * 6.0)
                {
                    double gt = 1.0 - ((dTop - rimTopPx) / (rimTopPx * 5.0));
                    rimMix = gt * gt * 0.16;
                }

                double rr = cr * (1.0 - rimMix) + 255.0 * rimMix;
                double gg = cg * (1.0 - rimMix) + 255.0 * rimMix;
                double bb = cb * (1.0 - rimMix) + 255.0 * rimMix;
                double ra = Math.Min(250.0, rowAlpha + rimAlphaBoost) * vAA;

                int rowBase = y * stride;
                for (int x = 0; x < bw; x++)
                {
                    double xf = xFade[x];
                    if (xf <= 0.0) continue;

                    double grain = 0.0;
                    if (addGrain && rimMix < 0.25)
                    {
                        int hash = ((x * 73856093) ^ (y * 19349663)) & 255;
                        grain = ((hash * (1.0 / 255.0)) - 0.5) * 9.0 * xf;
                    }

                    double aOut = ra * xf;
                    double premul = aOut * (1.0 / 255.0);
                    int bv = (int)((bb + grain) * premul + 0.5);
                    int gv = (int)((gg + grain) * premul + 0.5);
                    int rv = (int)((rr + grain) * premul + 0.5);
                    int av = (int)(aOut + 0.5);

                    int idx = rowBase + x * 4;
                    pixels[idx]     = (byte)(bv < 0 ? 0 : (bv > 255 ? 255 : bv));
                    pixels[idx + 1] = (byte)(gv < 0 ? 0 : (gv > 255 ? 255 : gv));
                    pixels[idx + 2] = (byte)(rv < 0 ? 0 : (rv > 255 ? 255 : rv));
                    pixels[idx + 3] = (byte)(av < 0 ? 0 : (av > 255 ? 255 : av));
                }
            }

            BitmapSource bmp = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            bmp.Freeze();
            ImageBrush brush = new ImageBrush(bmp);
            brush.Stretch = Stretch.Fill;
            brush.Freeze();

            if (!fastDraft)
            {
                if (_featherBrushCache.Count >= 24 && _featherCacheOrder.Count > 0)
                {
                    _featherBrushCache.Remove(_featherCacheOrder.Dequeue());
                }
                _featherBrushCache[cacheKey] = brush;
                _featherCacheOrder.Enqueue(cacheKey);
            }
            return brush;
        }

        /// <summary>
        /// Synthesizes Apple macOS Tahoe / iOS 26 style "Liquid Glass" (high-clarity crystal lens,
        /// Fresnel edge brightening, curved top convex meniscus highlight, inner depth shadow,
        /// and restrained cyan/violet/white prismatic micro-bevel dispersion) in exact DIP space
        /// with a strict 0-alpha outer pixel ring (zero rectangular corner ghosting!).
        /// Supports normal, custom, feather, and sideless (parallel top/bottom glass planes) modes.
        /// </summary>
        public static MediaBrush BuildLiquidGlassBrush(
            double widthDip,
            double heightDip,
            double cornerRadiusDip,
            byte r,
            byte g,
            byte b,
            int opacityPercent,
            string borderMode,
            int featherBlend,
            string borderCustomHex,
            bool fastDraft)
        {
            int pct = Math.Max(0, Math.Min(100, opacityPercent));
            if (pct <= 0)
            {
                return HitTestTransparentBrush;
            }

            double wDip = Math.Max(40.0, widthDip);
            double hDip = Math.Max(24.0, heightDip);
            string bMode = string.IsNullOrEmpty(borderMode) ? "normal" : borderMode;
            bool isFeather = string.Equals(bMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = IsSidelessBorder(bMode);
            bool isCustom = string.Equals(bMode, "custom", StringComparison.OrdinalIgnoreCase);
            int clampedBlend = Math.Max(0, Math.Min(100, featherBlend));
            string customHex = isCustom ? (borderCustomHex ?? "#FFFFFF") : "";

            double resScale = (fastDraft || RenderPerformance.SmoothMode) ? 0.32 : ((isFeather || isSideless) ? 0.72 : 0.85);
            int bw = Math.Max(36, Math.Min(1100, (int)Math.Round(wDip * resScale)));
            int bh = Math.Max(24, Math.Min(680, (int)Math.Round(hDip * resScale)));
            int rKey = isSideless ? 0 : (int)Math.Round(cornerRadiusDip * 2.0);

            string cacheKey = string.Concat(
                "L3|", bw.ToString(), "x", bh.ToString(), "|", rKey.ToString(), "|",
                r.ToString(), ",", g.ToString(), ",", b.ToString(), "|",
                pct.ToString(), "|", bMode, "|", clampedBlend.ToString(), "|", customHex);

            MediaBrush cached;
            if (_liquidBrushCache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            byte cbr = 255, cbg = 255, cbb = 255;
            if (isCustom) TryParseHexRgb(customHex, out cbr, out cbg, out cbb);

            double dipPerPxX = wDip / bw;
            double dipPerPxY = hDip / bh;
            double dipPerPxAvg = (dipPerPxX + dipPerPxY) * 0.5;
            // Strict >=1.25px empty safety margin around the entire bitmap so bilinear filtering NEVER shows a rectangular box!
            double insetDip = Math.Max(1.25 * dipPerPxAvg, 1.2);
            double innerHalfW = Math.Max(1.0, wDip * 0.5 - insetDip);
            double innerHalfH = Math.Max(1.0, hDip * 0.5 - insetDip);
            double radDip = Math.Max(0.0, Math.Min(Math.Min(innerHalfW, innerHalfH), cornerRadiusDip));
            double bx = Math.Max(0.0, innerHalfW - radDip);
            double by = Math.Max(0.0, innerHalfH - radDip);

            double opFrac = pct / 100.0;
            double coreAlpha = Math.Min(232.0, 8.0 + Math.Pow(opFrac, 1.08) * 168.0);
            double specStrength = Math.Min(1.08, 0.52 + opFrac * 0.65);
            double rimBandDip = Math.Max(11.0, Math.Min(26.0, Math.Min(wDip, hDip) * 0.25));
            double invRimBandDip = 1.0 / rimBandDip;

            double bevelWidthDip = Math.Max(1.4 * dipPerPxAvg, 1.85);
            double innerSpecDip = Math.Max(2.8 * dipPerPxAvg, 4.4);
            double prismWidthDip = Math.Max(3.6 * dipPerPxAvg, 6.4);
            double recessEndDip = Math.Max(6.0 * dipPerPxAvg, 12.0);
            double aaDip = Math.Max(1.1 * dipPerPxAvg, 1.0);

            double baseR = r * 0.84 + 255.0 * 0.16;
            double baseG = g * 0.86 + 255.0 * 0.14;
            double baseB = Math.Min(255.0, b * 0.88 + 255.0 * 0.16);
            double invBw = 1.0 / Math.Max(1, bw);

            byte[] pixels = new byte[bw * bh * 4];
            int stride = bw * 4;

            if (isSideless)
            {
                // Open parallel double-plane Liquid Glass ribbon: razor-sharp top & bottom crystal rims,
                // sculpted vertical Fresnel + curved meniscus + delicate prismatic sheen, ZERO vertical side borders!
                double fadeDip = Math.Max(14.0, wDip * GetSidelessFadeFraction(clampedBlend));
                double invFadeDip = 1.0 / fadeDip;
                double[] xFade = new double[bw];
                for (int x = 0; x < bw; x++)
                {
                    double xDip = (x + 0.5) * dipPerPxX;
                    double distSide = Math.Min(xDip, wDip - xDip) - insetDip;
                    if (distSide <= 0.0) { xFade[x] = 0.0; continue; }
                    if (distSide >= fadeDip) { xFade[x] = 1.0; continue; }
                    double t = distSide * invFadeDip;
                    double sm = t * t * (3.0 - 2.0 * t);
                    xFade[x] = sm * Math.Pow(sm, 0.25);
                }

                double spanH = Math.Max(1.0, hDip - insetDip * 2.0);
                for (int y = 0; y < bh; y++)
                {
                    double yDip = (y + 0.5) * dipPerPxY;
                    double dTop = yDip - insetDip;
                    double dBot = (hDip - insetDip) - yDip;
                    if (dTop <= 0.0 || dBot <= 0.0) continue;

                    double distV = (dTop < dBot) ? dTop : dBot;
                    double vEdge = (distV >= aaDip) ? 1.0 : (distV / aaDip);
                    bool nearTop = (dTop <= dBot);
                    double yFrac = dTop / spanH;

                    double skyLift = (1.0 - yFrac) * (1.0 - yFrac) * 0.24;
                    double botBounce = (yFrac > 0.74) ? ((yFrac - 0.74) / 0.26) : 0.0;
                    botBounce = botBounce * botBounce * 0.30;

                    double meniscusY = 0.0;
                    if (yFrac < 0.36)
                    {
                        double mt = 1.0 - (yFrac / 0.36);
                        meniscusY = mt * mt * mt;
                    }

                    double fresnel = 0.0;
                    if (distV < rimBandDip)
                    {
                        double ft = 1.0 - (distV * invRimBandDip);
                        fresnel = ft * ft * ft;
                    }

                    double rimDir = nearTop ? 1.06 : 0.86;
                    double recess = 0.0;
                    if (distV > bevelWidthDip && distV < recessEndDip)
                    {
                        double rt = (distV - bevelWidthDip) / Math.Max(0.5, recessEndDip - bevelWidthDip);
                        double bell = 4.0 * rt * (1.0 - rt);
                        recess = bell * (nearTop ? 0.09 : 0.21) * specStrength;
                    }

                    double bevel = 0.0;
                    double prismMask = 0.0;
                    if (distV < bevelWidthDip)
                    {
                        double bt = 1.0 - (distV / bevelWidthDip);
                        bevel = Math.Sqrt(bt) * 0.96 * rimDir * specStrength;
                    }
                    else if (distV < innerSpecDip)
                    {
                        double it = 1.0 - ((distV - bevelWidthDip) / Math.Max(0.5, innerSpecDip - bevelWidthDip));
                        bevel = it * it * 0.28 * rimDir * specStrength;
                    }
                    if (distV < prismWidthDip)
                    {
                        double pt = 1.0 - (distV / prismWidthDip);
                        prismMask = pt * pt * 0.42 * specStrength;
                    }

                    int rowBase = y * stride;
                    for (int x = 0; x < bw; x++)
                    {
                        double xf = xFade[x];
                        if (xf <= 0.0) continue;

                        double u = x * invBw;
                        double diagPos = u * 0.85 + yFrac * 0.45;
                        double diagBand = 1.0 - Math.Abs(diagPos - 0.36) * 3.8;
                        double diagSheen = (diagBand > 0.0) ? (diagBand * diagBand * 0.12 * specStrength) : 0.0;
                        double meniscus = meniscusY * 0.42 * specStrength;

                        // Gentle iridescent cyan <-> soft violet sweep along the two parallel horizontal glass planes
                        double prismPhase = (nearTop ? 0.48 : -0.44) + (u - 0.5) * 0.85;
                        double cyanLobe = Math.Max(0.0, Math.Min(1.2, prismPhase));
                        double violetLobe = Math.Max(0.0, Math.Min(1.2, -prismPhase));
                        double dispR = (-24.0 * cyanLobe + 40.0 * violetLobe) * prismMask;
                        double dispG = (26.0 * cyanLobe - 5.0 * violetLobe) * prismMask;
                        double dispB = (54.0 * cyanLobe + 48.0 * violetLobe) * prismMask;

                        double whiteMix = Math.Min(0.92, meniscus + diagSheen + fresnel * (0.34 + 0.24 * rimDir) * specStrength + botBounce * 0.36 + skyLift * 0.24);
                        double cr = baseR * (1.0 - whiteMix) + 255.0 * whiteMix;
                        double cg = baseG * (1.0 - whiteMix) + 255.0 * whiteMix;
                        double cb = baseB * (1.0 - whiteMix) + 255.0 * whiteMix;

                        cr = cr * (1.0 - recess) + dispR;
                        cg = cg * (1.0 - recess) + dispG;
                        cb = cb * (1.0 - recess) + dispB;

                        if (bevel > 0.001)
                        {
                            double bMix = Math.Min(0.97, bevel);
                            cr = cr * (1.0 - bMix) + (255.0 + dispR * 0.45) * bMix;
                            cg = cg * (1.0 - bMix) + (255.0 + dispG * 0.45) * bMix;
                            cb = cb * (1.0 - bMix) + (255.0 + dispB * 0.45) * bMix;
                        }

                        double alphaBoost = fresnel * 78.0 * specStrength + meniscus * 56.0 + diagSheen * 46.0 + bevel * 195.0 + botBounce * 32.0;
                        double aOut = Math.Min(253.0, coreAlpha + alphaBoost) * vEdge * xf;
                        double premul = aOut * (1.0 / 255.0);

                        int bv = (int)(cb * premul + 0.5);
                        int gv = (int)(cg * premul + 0.5);
                        int rv = (int)(cr * premul + 0.5);
                        int av = (int)(aOut + 0.5);

                        int idx = rowBase + x * 4;
                        pixels[idx]     = (byte)(bv < 0 ? 0 : (bv > 255 ? 255 : bv));
                        pixels[idx + 1] = (byte)(gv < 0 ? 0 : (gv > 255 ? 255 : gv));
                        pixels[idx + 2] = (byte)(rv < 0 ? 0 : (rv > 255 ? 255 : rv));
                        pixels[idx + 3] = (byte)(av < 0 ? 0 : (av > 255 ? 255 : av));
                    }
                }
            }
            else
            {
                double featherDip = 1.2;
                double invFeatherDip = 1.0 / featherDip;
                double[] featherLut = null;
                if (isFeather)
                {
                    double bFrac = clampedBlend / 100.0;
                    double halfMin = Math.Min(innerHalfW, innerHalfH);
                    featherDip = (clampedBlend <= 0) ? 2.2 : Math.Max(3.2, halfMin * (0.05 + 0.60 * bFrac));
                    invFeatherDip = 1.0 / featherDip;
                    double falloffPow = 1.0 + 0.42 * bFrac;
                    featherLut = new double[257];
                    for (int i = 0; i <= 256; i++)
                    {
                        double tt = i / 256.0;
                        double sm = tt * tt * (3.0 - 2.0 * tt);
                        featherLut[i] = Math.Pow(sm, falloffPow);
                    }
                }

                double[] meniscusXLut = new double[bw];
                double invInnerHalfW = 1.0 / Math.Max(1.0, innerHalfW);
                for (int x = 0; x < bw; x++)
                {
                    double xNorm = Math.Min(1.0, Math.Abs((x + 0.5) * dipPerPxX - wDip * 0.5) * invInnerHalfW);
                    double x2 = xNorm * xNorm;
                    meniscusXLut[x] = Math.Max(0.0, 1.0 - x2 * x2 * 0.58);
                }

                double halfWDip = wDip * 0.5;
                double halfHDip = hDip * 0.5;
                for (int y = 0; y < bh; y++)
                {
                    double sy = (y + 0.5) * dipPerPxY - halfHDip;
                    double py = Math.Abs(sy);
                    double dy = py - by;
                    double qy = (dy > 0.0) ? dy : 0.0;
                    double qySq = qy * qy;
                    double signY = (sy < 0.0) ? -1.0 : 1.0;

                    double yFrac = Math.Max(0.0, Math.Min(1.0, ((y + 0.5) * dipPerPxY - insetDip) / Math.Max(1.0, hDip - insetDip * 2.0)));
                    double skyLift = (1.0 - yFrac) * (1.0 - yFrac) * 0.24;
                    double botBounce = (yFrac > 0.76) ? ((yFrac - 0.76) / 0.24) : 0.0;
                    botBounce = botBounce * botBounce * 0.28;

                    double meniscusY = 0.0;
                    if (yFrac < 0.34)
                    {
                        double mt = 1.0 - (yFrac / 0.34);
                        meniscusY = mt * mt * mt;
                    }

                    int rowBase = y * stride;
                    for (int x = 0; x < bw; x++)
                    {
                        double sx = (x + 0.5) * dipPerPxX - halfWDip;
                        double px = Math.Abs(sx);
                        double dx = px - bx;
                        double signX = (sx < 0.0) ? -1.0 : 1.0;

                        double sdf;
                        double nx, ny;
                        bool isCorner = (dx > 0.0 && qy > 0.0);
                        if (isCorner)
                        {
                            double len = Math.Sqrt(dx * dx + qySq);
                            sdf = len - radDip;
                            double invLen = (len > 1e-5) ? (1.0 / len) : 0.0;
                            nx = signX * dx * invLen;
                            ny = signY * qy * invLen;
                        }
                        else if (dx > dy)
                        {
                            sdf = dx - radDip;
                            nx = signX;
                            ny = 0.0;
                        }
                        else
                        {
                            sdf = dy - radDip;
                            nx = 0.0;
                            ny = signY;
                        }

                        double distInside = -sdf;
                        if (distInside <= 0.0) continue;

                        double edgeMask;
                        if (isFeather)
                        {
                            if (distInside >= featherDip) edgeMask = 1.0;
                            else
                            {
                                int li = (int)(distInside * invFeatherDip * 256.0);
                                if (li < 0) li = 0; else if (li > 256) li = 256;
                                edgeMask = featherLut[li];
                            }
                        }
                        else
                        {
                            edgeMask = (distInside >= aaDip) ? 1.0 : (distInside / aaDip);
                        }

                        double fresnel = 0.0;
                        if (distInside < rimBandDip)
                        {
                            double ft = 1.0 - (distInside * invRimBandDip);
                            fresnel = ft * ft * ft;
                        }

                        double meniscus = meniscusY * meniscusXLut[x] * 0.44 * specStrength;
                        double diagPos = (x * invBw) * 0.85 + yFrac * 0.45;
                        double diagBand = 1.0 - Math.Abs(diagPos - 0.34) * 3.8;
                        double diagSheen = (diagBand > 0.0) ? (diagBand * diagBand * 0.11 * specStrength) : 0.0;

                        double keyLight = Math.Max(0.0, -nx * 0.52 - ny * 0.85);
                        double exitCaustic = Math.Max(0.0, nx * 0.48 + ny * 0.88);
                        double cornerGlint = isCorner ? (Math.Max(keyLight * keyLight, exitCaustic * exitCaustic) * 0.45) : 0.0;
                        double rimDir = 0.30 + 0.78 * keyLight + 0.56 * exitCaustic + cornerGlint;

                        double recess = 0.0;
                        if (distInside > bevelWidthDip && distInside < recessEndDip)
                        {
                            double rt = (distInside - bevelWidthDip) / Math.Max(0.5, recessEndDip - bevelWidthDip);
                            double bell = 4.0 * rt * (1.0 - rt);
                            recess = bell * (0.10 + 0.14 * Math.Max(0.0, ny * 0.65 + nx * 0.35)) * specStrength;
                        }

                        double bevel = 0.0;
                        double prismMask = 0.0;
                        if (isFeather)
                        {
                            double haloCenter = Math.Min(rimBandDip * 0.62, Math.Max(bevelWidthDip * 1.1, featherDip * 0.52));
                            double haloDist = Math.Abs(distInside - haloCenter) / Math.Max(1.8, rimBandDip * 0.28);
                            if (haloDist < 1.0)
                            {
                                double h = 1.0 - haloDist;
                                bevel = h * h * 0.76 * rimDir * specStrength;
                                prismMask = h * h * 0.44 * specStrength;
                            }
                        }
                        else
                        {
                            if (distInside < bevelWidthDip)
                            {
                                double bt = 1.0 - (distInside / bevelWidthDip);
                                bevel = Math.Sqrt(bt) * 0.96 * rimDir * specStrength;
                            }
                            else if (distInside < innerSpecDip)
                            {
                                double it = 1.0 - ((distInside - bevelWidthDip) / Math.Max(0.5, innerSpecDip - bevelWidthDip));
                                bevel = it * it * 0.26 * rimDir * specStrength;
                            }
                            if (distInside < prismWidthDip)
                            {
                                double pt = 1.0 - (distInside / prismWidthDip);
                                prismMask = pt * pt * (isCorner ? 0.62 : 0.36) * specStrength;
                            }
                        }

                        double prismPhase = nx * 0.78 - ny * 0.48 + ((x * invBw) - 0.5) * 0.35;
                        double cyanLobe = Math.Max(0.0, Math.Min(1.2, prismPhase));
                        double violetLobe = Math.Max(0.0, Math.Min(1.2, -prismPhase));
                        double dispR = (-26.0 * cyanLobe + 42.0 * violetLobe) * prismMask;
                        double dispG = (28.0 * cyanLobe - 6.0 * violetLobe) * prismMask;
                        double dispB = (56.0 * cyanLobe + 50.0 * violetLobe) * prismMask;

                        double whiteMix = Math.Min(0.92, meniscus + diagSheen + fresnel * (0.34 + 0.26 * rimDir) * specStrength + botBounce * 0.36 + skyLift * 0.24);
                        double cr = baseR * (1.0 - whiteMix) + 255.0 * whiteMix;
                        double cg = baseG * (1.0 - whiteMix) + 255.0 * whiteMix;
                        double cb = baseB * (1.0 - whiteMix) + 255.0 * whiteMix;

                        cr = cr * (1.0 - recess) + dispR;
                        cg = cg * (1.0 - recess) + dispG;
                        cb = cb * (1.0 - recess) + dispB;

                        if (bevel > 0.001)
                        {
                            double rimR = isCustom ? (cbr * 0.62 + 255.0 * 0.38) : 255.0;
                            double rimG = isCustom ? (cbg * 0.62 + 255.0 * 0.38) : 255.0;
                            double rimB = isCustom ? (cbb * 0.62 + 255.0 * 0.38) : 255.0;
                            double bMix = Math.Min(0.97, bevel);
                            cr = cr * (1.0 - bMix) + (rimR + dispR * 0.45) * bMix;
                            cg = cg * (1.0 - bMix) + (rimG + dispG * 0.45) * bMix;
                            cb = cb * (1.0 - bMix) + (rimB + dispB * 0.45) * bMix;
                        }

                        double alphaBoost = fresnel * 78.0 * specStrength + meniscus * 58.0 + diagSheen * 48.0 + bevel * 195.0 + botBounce * 32.0;
                        double aOut = Math.Min(253.0, coreAlpha + alphaBoost) * edgeMask;
                        double premul = aOut * (1.0 / 255.0);

                        int bv = (int)(cb * premul + 0.5);
                        int gv = (int)(cg * premul + 0.5);
                        int rv = (int)(cr * premul + 0.5);
                        int av = (int)(aOut + 0.5);

                        int idx = rowBase + x * 4;
                        pixels[idx]     = (byte)(bv < 0 ? 0 : (bv > 255 ? 255 : bv));
                        pixels[idx + 1] = (byte)(gv < 0 ? 0 : (gv > 255 ? 255 : gv));
                        pixels[idx + 2] = (byte)(rv < 0 ? 0 : (rv > 255 ? 255 : rv));
                        pixels[idx + 3] = (byte)(av < 0 ? 0 : (av > 255 ? 255 : av));
                    }
                }
            }

            BitmapSource bmp = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            bmp.Freeze();
            ImageBrush brush = new ImageBrush(bmp);
            brush.Stretch = Stretch.Fill;
            brush.Freeze();

            if (!fastDraft)
            {
                if (_liquidBrushCache.Count >= 24 && _liquidCacheOrder.Count > 0)
                {
                    string oldest = _liquidCacheOrder.Dequeue();
                    _liquidBrushCache.Remove(oldest);
                }
                _liquidBrushCache[cacheKey] = brush;
                _liquidCacheOrder.Enqueue(cacheKey);
            }
            return brush;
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
                try { SetWindowRgn(hwnd, IntPtr.Zero, true); } catch { }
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
                    catch { }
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
            RestorePositionsOnDesktop(restoredItems, null);
        }

        public static void RestorePositionsOnDesktop(List<DockItemConfig> restoredItems, List<string> actualRestoredPaths)
        {
            DesktopLayoutManager.RestoreDesktopLayoutStrict(restoredItems, actualRestoredPaths);
        }

        private static void LegacyRestorePositionsUnused(List<DockItemConfig> restoredItems)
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
