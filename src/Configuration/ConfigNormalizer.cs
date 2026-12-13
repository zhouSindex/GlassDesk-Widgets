using System;
using System.Collections.Generic;

namespace GlassDesk
{
    internal static class ConfigNormalizer
    {
        // Order matters: dock and file-box fallback styles clone the global theme.
        // Keep language selection, runtime updates and IO in AppDataStore.Load.
        internal static void Apply(GlassDeskConfig cfg)
        {
            NormalizeAppearance(cfg);
            NormalizeDocks(cfg);
            NormalizeFileBox(cfg);
            NormalizeMusic(cfg);
            NormalizeClock(cfg);
            NormalizeAiQuota(cfg);
            NormalizeSystemMonitor(cfg);
            NormalizeFestival(cfg);
            NormalizeUpdate(cfg);
            NormalizePerformance(cfg);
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
            var kinds = new HashSet<string>();
            d.Items.RemoveAll(delegate(DockItemConfig it)
                { return it == null || (SystemItems.Known(it.Kind) && !kinds.Add(it.Kind)); });
            if (d.Width < 280 || d.Width > 3840) d.Width = 820;
            if (d.Speed <= 0 || d.Speed > 500) d.Speed = 48.0;
            if (d.Direction != 1 && d.Direction != -1) d.Direction = 1;
            if (string.IsNullOrEmpty(d.ReflectionQuality)) d.ReflectionQuality = "medium";
            if (d.CornerRadius < 0 || d.CornerRadius > 60) d.CornerRadius = 10.0;
            if (d.ScalePercent < 60 || d.ScalePercent > 150) d.ScalePercent = 100;
            if (d.ExcludedShortcutNames == null) d.ExcludedShortcutNames = new List<string>();
            if (d.LocalTheme == null) d.LocalTheme = fallbackGlobal.Clone();
            NormalizeTheme(d.LocalTheme);
        }

        private static void NormalizeAppearance(GlassDeskConfig cfg)
        {
            cfg.Typography = (cfg.Typography ?? new TypographySettings()).Copy();
            string tbMode = (cfg.SystemTaskbarMode ?? "keep").ToLowerInvariant();
            if (tbMode != "keep" && tbMode != "autohide" && tbMode != "hide") tbMode = "keep";
            cfg.SystemTaskbarMode = tbMode;

            if (cfg.GlobalTheme == null) cfg.GlobalTheme = ThemeSettings.CreateDefault();
            NormalizeTheme(cfg.GlobalTheme);
        }

        private static void NormalizeDocks(GlassDeskConfig cfg)
        {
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
        }

        private static void NormalizeFileBox(GlassDeskConfig cfg)
        {
            if (cfg.FileBox == null) cfg.FileBox = FileBoxSettings.CreateDefault();
            if (string.IsNullOrEmpty(cfg.FileBox.StoragePath))
            {
                cfg.FileBox.StoragePath = FileBoxSettings.CreateDefault().StoragePath;
            }
            if (string.IsNullOrEmpty(cfg.FileBox.SortMode)) cfg.FileBox.SortMode = "folders_recent";
            string dropDef = (cfg.FileBox.DropActionDefault ?? "ask").ToLowerInvariant();
            if (dropDef != "ask" && dropDef != "move" && dropDef != "copy" && dropDef != "shortcut") dropDef = "ask";
            cfg.FileBox.DropActionDefault = dropDef;
            if (cfg.FileBox.LocalTheme == null) cfg.FileBox.LocalTheme = cfg.GlobalTheme.Clone();
            NormalizeTheme(cfg.FileBox.LocalTheme);
        }

        private static void NormalizeMusic(GlassDeskConfig cfg)
        {
            if (cfg.MusicWidget == null) cfg.MusicWidget = MusicWidgetSettings.CreateDefault();
            cfg.MusicWidget.VisualMode = MusicWidgetSettings.NormalizeVisualMode(cfg.MusicWidget.VisualMode);
            cfg.MusicWidget.ColorScheme = MusicWidgetSettings.NormalizeColorScheme(cfg.MusicWidget.ColorScheme);
            cfg.MusicWidget.ScalePercent = Math.Max(75, Math.Min(140, cfg.MusicWidget.ScalePercent <= 0 ? 100 : cfg.MusicWidget.ScalePercent));
        }

        private static void NormalizeClock(GlassDeskConfig cfg)
        {
            if (cfg.ClockWidget == null) cfg.ClockWidget = ClockWidgetSettings.CreateDefault();
            cfg.ClockWidget.Style = ClockWidgetSettings.NormalizeStyle(cfg.ClockWidget.Style);
            cfg.ClockWidget.ScalePercent = Math.Max(75, Math.Min(150, cfg.ClockWidget.ScalePercent <= 0 ? 100 : cfg.ClockWidget.ScalePercent));
        }

        private static void NormalizeAiQuota(GlassDeskConfig cfg)
        {
            if (cfg.AiQuotaWidget == null) cfg.AiQuotaWidget = AiQuotaWidgetSettings.CreateDefault();
            cfg.AiQuotaWidget.ScalePercent = Math.Max(75, Math.Min(140, cfg.AiQuotaWidget.ScalePercent <= 0 ? 100 : cfg.AiQuotaWidget.ScalePercent));
            cfg.AiQuotaWidget.RefreshIntervalMinutes = Math.Max(1, Math.Min(30, cfg.AiQuotaWidget.RefreshIntervalMinutes <= 0 ? 3 : cfg.AiQuotaWidget.RefreshIntervalMinutes));
            if (cfg.AiQuotaWidget.Calibrations == null) cfg.AiQuotaWidget.Calibrations = new List<AiProviderCalibration>();
            cfg.AiQuotaWidget.EnsureAccountsInitialized();
        }

        private static void NormalizeSystemMonitor(GlassDeskConfig cfg)
        {
            if (cfg.SystemMonitorWidget == null) cfg.SystemMonitorWidget = SystemMonitorWidgetSettings.CreateDefault();
            cfg.SystemMonitorWidget.GpuSelectionMode = SystemMonitorWidgetSettings.NormalizeGpuSelectionMode(cfg.SystemMonitorWidget.GpuSelectionMode);
            cfg.SystemMonitorWidget.ScalePercent = Math.Max(75, Math.Min(140, cfg.SystemMonitorWidget.ScalePercent <= 0 ? 100 : cfg.SystemMonitorWidget.ScalePercent));
            if (cfg.SystemMonitorWidget.CornerRadius < -1.0 || cfg.SystemMonitorWidget.CornerRadius > 24.0)
            {
                cfg.SystemMonitorWidget.CornerRadius = -1.0;
            }
            if (cfg.SystemMonitorWidget.MonitorDeviceName == null) cfg.SystemMonitorWidget.MonitorDeviceName = "";
        }

        private static void NormalizeFestival(GlassDeskConfig cfg)
        {
            if (cfg.Festival == null) cfg.Festival = FestivalSettings.CreateDefault();
            if (string.IsNullOrEmpty(cfg.Festival.Mode)) cfg.Festival.Mode = "auto";
            if (string.IsNullOrEmpty(cfg.Festival.RegionOverride)) cfg.Festival.RegionOverride = "auto";
        }

        private static void NormalizeUpdate(GlassDeskConfig cfg)
        {
            if (cfg.Update == null) cfg.Update = UpdateSettings.CreateDefault();
            if (cfg.Update.CheckIntervalHours <= 0) cfg.Update.CheckIntervalHours = 24;
            if (cfg.Update.CheckIntervalHours > 720) cfg.Update.CheckIntervalHours = 720;
            if (cfg.Update.LastCheckUtc == null) cfg.Update.LastCheckUtc = "";
            if (cfg.Update.LastKnownVersion == null) cfg.Update.LastKnownVersion = "";
            if (cfg.Update.LastSeenWhatsNewVersion == null) cfg.Update.LastSeenWhatsNewVersion = "";
        }

        private static void NormalizePerformance(GlassDeskConfig cfg)
        {
            if (cfg.Performance == null) cfg.Performance = PerformanceSettings.CreateDefault();
            cfg.Performance.TargetFps = RenderPerformance.NormalizeTargetFps(cfg.Performance.TargetFps);
            cfg.Performance.AudioVolumePercent = Math.Max(0, Math.Min(100, cfg.Performance.AudioVolumePercent));
            if (string.IsNullOrEmpty(RenderPerformance.NormalizePreset(cfg.Performance.Preset)))
            {
                string legacyTop = RenderPerformance.NormalizePreset(cfg.PerformancePreset);
                cfg.Performance.Preset = !string.IsNullOrEmpty(legacyTop)
                    ? legacyTop
                    : RenderPerformance.InferPresetFromLegacy(cfg.Performance.TargetFps, cfg.Performance.SmoothMode);
            }
            cfg.PerformancePreset = cfg.Performance.Preset;
        }
    }
}
