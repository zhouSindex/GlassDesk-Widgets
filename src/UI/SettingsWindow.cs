using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public sealed class DockVisualDraft
    {
        public string DockId;
        public bool UseCustomStyle;
        public ThemeSettings LocalTheme;
        public double CornerRadius;
        public double Width;
        public bool WaterReflection;
        public string ReflectionQuality;

        public static DockVisualDraft FromDock(DockSettings d, ThemeSettings fallbackGlobal)
        {
            DockVisualDraft dv = new DockVisualDraft();
            dv.DockId = d.Id;
            dv.UseCustomStyle = d.UseCustomStyle;
            dv.LocalTheme = (d.LocalTheme != null ? d.LocalTheme : fallbackGlobal).Clone();
            dv.CornerRadius = d.CornerRadius;
            dv.Width = d.Width;
            dv.WaterReflection = d.WaterReflection;
            dv.ReflectionQuality = string.IsNullOrEmpty(d.ReflectionQuality) ? "medium" : d.ReflectionQuality;
            return dv;
        }
    }

    /// <summary>
    /// Isolated appearance and theme draft basket implementing strict "preview before apply".
    /// Modifying properties on this basket NEVER alters live windows, system taskbar, FestivalEngine.ActiveSettings,
    /// or config.json on disk until ApplyToLive is explicitly called.
    /// </summary>
    public sealed class AppearanceDraftBasket
    {
        public ThemeSettings GlobalTheme { get; set; }
        public ThemeSettings FileBoxTheme { get; set; }
        public FestivalSettings Festival { get; set; }
        public Dictionary<string, DockVisualDraft> Docks { get; private set; }
        public bool OverwriteIndependentOnGlobalApply { get; set; }

        public AppearanceDraftBasket()
        {
            Docks = new Dictionary<string, DockVisualDraft>(StringComparer.OrdinalIgnoreCase);
        }

        public void ResetFromConfig(GlassDeskConfig liveCfg)
        {
            Docks.Clear();
            OverwriteIndependentOnGlobalApply = false;
            if (liveCfg == null)
            {
                GlobalTheme = ThemeSettings.CreateDefault();
                FileBoxTheme = ThemeSettings.CreateDefault();
                Festival = FestivalSettings.CreateDefault();
                return;
            }
            GlobalTheme = (liveCfg.GlobalTheme != null ? liveCfg.GlobalTheme : ThemeSettings.CreateDefault()).Clone();
            FileBoxTheme = (liveCfg.FileBox != null && liveCfg.FileBox.LocalTheme != null
                ? liveCfg.FileBox.LocalTheme : GlobalTheme).Clone();
            Festival = (liveCfg.Festival != null ? liveCfg.Festival : FestivalSettings.CreateDefault()).Clone();

            if (liveCfg.Docks != null)
            {
                for (int i = 0; i < liveCfg.Docks.Count; i++)
                {
                    DockSettings d = liveCfg.Docks[i];
                    if (d != null && !string.IsNullOrEmpty(d.Id))
                    {
                        Docks[d.Id] = DockVisualDraft.FromDock(d, GlobalTheme);
                    }
                }
            }
        }

        /// <summary>
        /// Syncs newly added or deleted docks from live config without discarding pending drafts on existing widgets.
        /// </summary>
        public void SyncDockTopology(GlassDeskConfig liveCfg)
        {
            if (liveCfg == null || liveCfg.Docks == null) return;
            HashSet<string> alive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < liveCfg.Docks.Count; i++)
            {
                DockSettings d = liveCfg.Docks[i];
                if (d == null || string.IsNullOrEmpty(d.Id)) continue;
                alive.Add(d.Id);
                if (!Docks.ContainsKey(d.Id))
                {
                    Docks[d.Id] = DockVisualDraft.FromDock(d, GlobalTheme);
                }
            }
            List<string> stale = new List<string>();
            foreach (KeyValuePair<string, DockVisualDraft> kv in Docks)
            {
                if (!alive.Contains(kv.Key)) stale.Add(kv.Key);
            }
            for (int i = 0; i < stale.Count; i++) Docks.Remove(stale[i]);
        }

        public DockVisualDraft GetOrCreateDockDraft(DockSettings d)
        {
            if (d == null || string.IsNullOrEmpty(d.Id)) return null;
            DockVisualDraft dv;
            if (!Docks.TryGetValue(d.Id, out dv))
            {
                dv = DockVisualDraft.FromDock(d, GlobalTheme);
                Docks[d.Id] = dv;
            }
            return dv;
        }

        public bool IsGlobalDirty(GlassDeskConfig liveCfg)
        {
            if (liveCfg == null || liveCfg.GlobalTheme == null) return false;
            return !GlobalTheme.VisualEquals(liveCfg.GlobalTheme)
                || GlobalTheme.SyncAll != liveCfg.GlobalTheme.SyncAll
                || GlobalTheme.SyncTaskbar != liveCfg.GlobalTheme.SyncTaskbar;
        }

        public bool IsFileBoxDirty(GlassDeskConfig liveCfg)
        {
            if (liveCfg == null || liveCfg.FileBox == null || liveCfg.FileBox.LocalTheme == null) return false;
            return !FileBoxTheme.VisualEquals(liveCfg.FileBox.LocalTheme);
        }

        public bool IsDockDirty(DockSettings liveDock)
        {
            if (liveDock == null || string.IsNullOrEmpty(liveDock.Id)) return false;
            DockVisualDraft dv;
            if (!Docks.TryGetValue(liveDock.Id, out dv)) return false;
            if (dv.UseCustomStyle != liveDock.UseCustomStyle) return true;
            if (dv.UseCustomStyle && !dv.LocalTheme.VisualEquals(liveDock.LocalTheme)) return true;
            if (Math.Abs(dv.CornerRadius - liveDock.CornerRadius) > 0.25) return true;
            if (Math.Abs(dv.Width - liveDock.Width) > 0.5) return true;
            if (dv.WaterReflection != liveDock.WaterReflection) return true;
            if (!string.Equals(dv.ReflectionQuality ?? "medium", liveDock.ReflectionQuality ?? "medium", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public bool IsFestivalDirty(GlassDeskConfig liveCfg)
        {
            if (liveCfg == null) return false;
            FestivalSettings liveFest = liveCfg.Festival ?? FestivalSettings.CreateDefault();
            return !Festival.ContentEquals(liveFest);
        }

        public int CountDirtyItems(GlassDeskConfig liveCfg)
        {
            if (liveCfg == null) return 0;
            int n = 0;
            if (liveCfg.GlobalTheme != null)
            {
                if (!GlobalTheme.VisualEquals(liveCfg.GlobalTheme)) n++;
                if (GlobalTheme.SyncAll != liveCfg.GlobalTheme.SyncAll) n++;
                if (GlobalTheme.SyncTaskbar != liveCfg.GlobalTheme.SyncTaskbar) n++;
            }
            if (IsFileBoxDirty(liveCfg) && !GlobalTheme.SyncAll) n++;
            if (liveCfg.Docks != null)
            {
                for (int i = 0; i < liveCfg.Docks.Count; i++)
                {
                    if (IsDockDirty(liveCfg.Docks[i])) n++;
                }
            }
            if (IsFestivalDirty(liveCfg)) n++;
            if (OverwriteIndependentOnGlobalApply && GetIndependentWidgetNames(liveCfg).Count > 0) n++;
            return n;
        }

        public bool HasDirtyChanges(GlassDeskConfig liveCfg)
        {
            return CountDirtyItems(liveCfg) > 0;
        }

        public List<string> GetIndependentWidgetNames(GlassDeskConfig liveCfg)
        {
            List<string> names = new List<string>();
            if (liveCfg == null) return names;
            if (liveCfg.Docks != null)
            {
                for (int i = 0; i < liveCfg.Docks.Count; i++)
                {
                    DockSettings d = liveCfg.Docks[i];
                    if (d == null) continue;
                    DockVisualDraft dv;
                    bool isCustom = Docks.TryGetValue(d.Id, out dv) ? dv.UseCustomStyle : d.UseCustomStyle;
                    if (isCustom)
                    {
                        names.Add(string.IsNullOrEmpty(d.Name) ? L.F("set_dock_fallback_name", i + 1) : d.Name);
                    }
                }
            }
            if (!GlobalTheme.SyncAll)
            {
                names.Add(L.T("set_grp_box_title"));
            }
            return names;
        }

        /// <summary>
        /// Commits pending draft changes strictly to liveCfg (pure data step, usable by both UI host and tests).
        /// Returns whether taskbar sync should run or restore.
        /// </summary>
        public void ApplyToConfigData(GlassDeskConfig liveCfg, out bool shouldSyncTaskbar, out bool shouldRestoreTaskbar)
        {
            shouldSyncTaskbar = false;
            shouldRestoreTaskbar = false;
            if (liveCfg == null) return;

            bool prevSyncTb = (liveCfg.GlobalTheme != null && liveCfg.GlobalTheme.SyncTaskbar);
            bool globalVisualChanged = (liveCfg.GlobalTheme == null) || !GlobalTheme.VisualEquals(liveCfg.GlobalTheme);
            bool festChanged = IsFestivalDirty(liveCfg);
            bool overwriteAll = OverwriteIndependentOnGlobalApply;

            if (overwriteAll)
            {
                GlobalTheme.SyncAll = true;
            }

            liveCfg.GlobalTheme = GlobalTheme.Clone();

            if (liveCfg.Docks != null)
            {
                for (int i = 0; i < liveCfg.Docks.Count; i++)
                {
                    DockSettings d = liveCfg.Docks[i];
                    if (d == null) continue;
                    DockVisualDraft dv;
                    bool hasDv = Docks.TryGetValue(d.Id, out dv);

                    if (overwriteAll)
                    {
                        d.UseCustomStyle = false;
                        d.LocalTheme = GlobalTheme.Clone();
                        if (hasDv)
                        {
                            d.CornerRadius = dv.CornerRadius;
                            d.Width = dv.Width;
                            d.WaterReflection = dv.WaterReflection;
                            d.ReflectionQuality = dv.ReflectionQuality;
                        }
                    }
                    else if (hasDv)
                    {
                        d.UseCustomStyle = dv.UseCustomStyle;
                        d.LocalTheme = dv.UseCustomStyle ? dv.LocalTheme.Clone() : GlobalTheme.Clone();
                        d.CornerRadius = dv.CornerRadius;
                        d.Width = dv.Width;
                        d.WaterReflection = dv.WaterReflection;
                        d.ReflectionQuality = dv.ReflectionQuality;
                    }
                    else if (!d.UseCustomStyle)
                    {
                        d.LocalTheme = GlobalTheme.Clone();
                    }
                }
            }

            if (liveCfg.FileBox != null)
            {
                if (overwriteAll || GlobalTheme.SyncAll)
                {
                    liveCfg.FileBox.LocalTheme = GlobalTheme.Clone();
                }
                else
                {
                    liveCfg.FileBox.LocalTheme = FileBoxTheme.Clone();
                }
            }

            liveCfg.Festival = Festival.Clone();

            if (liveCfg.GlobalTheme.SyncTaskbar)
            {
                if (!prevSyncTb || globalVisualChanged || festChanged || overwriteAll)
                {
                    shouldSyncTaskbar = true;
                }
            }
            else if (prevSyncTb)
            {
                shouldRestoreTaskbar = true;
            }
        }

        public void ApplyToLive(GlassDeskHost host)
        {
            if (host == null || host.Config == null) return;
            GlassDeskConfig cfg = host.Config;
            bool syncTb, restoreTb;
            ApplyToConfigData(cfg, out syncTb, out restoreTb);

            FestivalEngine.ActiveSettings = cfg.Festival;
            ThemeEngine.ClearStyleCache();
            AppDataStore.Save(cfg);

            for (int i = 0; i < host.DockWins.Count; i++)
            {
                ConveyorWindow dw = host.DockWins[i];
                DockSettings dc = dw.DockCfg;
                if (Math.Abs(dw.Width - dc.Width) > 0.5)
                {
                    dw.SetDockWidth(dc.Width);
                }
                dw.ApplyReflectionSettings(dc.WaterReflection, dc.ReflectionQuality);
                dw.SetCornerRadius(dc.CornerRadius, false, false);
                dw.ApplyTheme(false);
            }
            if (host.BoxWin != null)
            {
                host.BoxWin.ApplyTheme(false);
            }
            host.RefreshTrayIconPublic();

            if (syncTb)
            {
                ThemeEngine.SyncTaskbarThemeAsync(cfg.GlobalTheme.Clone(), false);
            }
            else if (restoreTb)
            {
                ThemeEngine.RestoreTaskbarAsync(true);
            }

            ResetFromConfig(cfg);
        }
    }

    public sealed class DockBehaviorSnapshot
    {
        public string DockId;
        public bool Visible;
        public bool DrawerMode;
        public bool PinToDesktop;
        public bool Locked;
        public bool HideAppNames;
        public bool ShowNameBadge;
        public bool LoopScrolling;
        public bool StaticPagedMode;
        public bool Paused;
        public double Speed;
        public int Direction;
        public bool AutoCollectAndRestoreDesktop;
        public bool WatchdogRestoreOnKill;
        public bool AutoScaleToScreen;
        public int ScalePercent;

        public static DockBehaviorSnapshot FromDock(DockSettings d)
        {
            return new DockBehaviorSnapshot
            {
                DockId = d.Id,
                Visible = d.Visible,
                DrawerMode = d.DrawerMode,
                PinToDesktop = d.PinToDesktop,
                Locked = d.Locked,
                HideAppNames = d.HideAppNames,
                ShowNameBadge = d.ShowNameBadge,
                LoopScrolling = d.LoopScrolling,
                StaticPagedMode = d.StaticPagedMode,
                Paused = d.Paused,
                Speed = d.Speed,
                Direction = d.Direction,
                AutoCollectAndRestoreDesktop = d.AutoCollectAndRestoreDesktop,
                WatchdogRestoreOnKill = d.WatchdogRestoreOnKill,
                AutoScaleToScreen = d.AutoScaleToScreen,
                ScalePercent = d.ScalePercent
            };
        }
    }

    /// <summary>
    /// Captures all non-appearance settings so Tab 0 changes can preview live on desktop immediately
    /// without writing config.json, and cleanly roll back on Revert or Discard (leaving shortcut Items untouched).
    /// </summary>
    public sealed class SystemSettingsSnapshot
    {
        public string Language;
        public bool StartupEnabled;
        public bool StartExpandedOnBoot;
        public string SystemTaskbarMode;
        public bool WindowGenieAnimationEnabled;
        public string PerfPreset;
        public string PerfCustomBase;
        public int PerfTargetFps;
        public bool PerfSmoothMode;
        public bool PerfPauseOnLock;
        public bool PerfAvoidFs;
        public bool PerfBattLow;
        public int PerfAudioVol;
        public bool PerfSoundMuted;
        public bool UpdAuto;
        public int UpdIntervalHours;
        public bool UpdUseMirror;
        public bool BoxVisible;
        public bool BoxSidebarMode;
        public string BoxSidebarSide;
        public bool BoxPinToDesktop;
        public bool BoxLocked;
        public string BoxSortMode;
        public string BoxDropActionDefault;
        public Dictionary<string, DockBehaviorSnapshot> Docks = new Dictionary<string, DockBehaviorSnapshot>(StringComparer.OrdinalIgnoreCase);

        public void CaptureFrom(GlassDeskConfig cfg, bool startupEnabled)
        {
            Docks.Clear();
            StartupEnabled = startupEnabled;
            if (cfg == null) return;
            Language = cfg.Language ?? "zh-CN";
            StartExpandedOnBoot = cfg.StartExpandedOnBoot;
            SystemTaskbarMode = string.IsNullOrEmpty(cfg.SystemTaskbarMode) ? "keep" : cfg.SystemTaskbarMode;
            WindowGenieAnimationEnabled = cfg.WindowGenieAnimationEnabled;
            PerformanceSettings p = cfg.Performance ?? PerformanceSettings.CreateDefault();
            PerfPreset = p.Preset ?? RenderPerformance.TierBalanced;
            PerfCustomBase = p.CustomBasePreset ?? RenderPerformance.TierBalanced;
            PerfTargetFps = p.TargetFps;
            PerfSmoothMode = p.SmoothMode;
            PerfPauseOnLock = p.PauseOnLockScreen;
            PerfAvoidFs = p.AvoidFullscreenFocus;
            PerfBattLow = p.BatteryAutoLowPower;
            PerfAudioVol = p.AudioVolumePercent;
            PerfSoundMuted = p.SoundMuted;

            UpdateSettings u = cfg.Update ?? UpdateSettings.CreateDefault();
            UpdAuto = u.AutoUpdateEnabled;
            UpdIntervalHours = u.CheckIntervalHours;
            UpdUseMirror = u.UseMirrorFallback;

            FileBoxSettings f = cfg.FileBox ?? FileBoxSettings.CreateDefault();
            BoxVisible = f.Visible;
            BoxSidebarMode = f.SidebarMode;
            BoxSidebarSide = f.SidebarSide ?? "right";
            BoxPinToDesktop = f.PinToDesktop;
            BoxLocked = f.Locked;
            BoxSortMode = f.SortMode ?? "folders_recent";
            BoxDropActionDefault = f.DropActionDefault ?? "ask";

            if (cfg.Docks != null)
            {
                for (int i = 0; i < cfg.Docks.Count; i++)
                {
                    DockSettings d = cfg.Docks[i];
                    if (d != null && !string.IsNullOrEmpty(d.Id))
                    {
                        Docks[d.Id] = DockBehaviorSnapshot.FromDock(d);
                    }
                }
            }
        }

        public void SyncDockTopology(GlassDeskConfig cfg)
        {
            if (cfg == null || cfg.Docks == null) return;
            HashSet<string> alive = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < cfg.Docks.Count; i++)
            {
                DockSettings d = cfg.Docks[i];
                if (d == null || string.IsNullOrEmpty(d.Id)) continue;
                alive.Add(d.Id);
                if (!Docks.ContainsKey(d.Id)) Docks[d.Id] = DockBehaviorSnapshot.FromDock(d);
            }
            List<string> stale = new List<string>();
            foreach (KeyValuePair<string, DockBehaviorSnapshot> kv in Docks)
                if (!alive.Contains(kv.Key)) stale.Add(kv.Key);
            for (int i = 0; i < stale.Count; i++) Docks.Remove(stale[i]);
        }

        public int CountDirtyItems(GlassDeskConfig cfg, bool draftStartupEnabled)
        {
            if (cfg == null) return 0;
            int n = 0;
            if (draftStartupEnabled != StartupEnabled) n++;
            if (cfg.StartExpandedOnBoot != StartExpandedOnBoot) n++;
            if (!string.Equals(cfg.SystemTaskbarMode ?? "keep", SystemTaskbarMode ?? "keep", StringComparison.OrdinalIgnoreCase)) n++;
            if (cfg.WindowGenieAnimationEnabled != WindowGenieAnimationEnabled) n++;
            if (!string.Equals(cfg.Language ?? "zh-CN", Language ?? "zh-CN", StringComparison.OrdinalIgnoreCase)) n++;
            PerformanceSettings p = cfg.Performance;
            if (p != null)
            {
                if (!string.Equals(p.Preset ?? "", PerfPreset ?? "", StringComparison.OrdinalIgnoreCase)
                    || p.TargetFps != PerfTargetFps
                    || p.SmoothMode != PerfSmoothMode) n++;
                if (p.PauseOnLockScreen != PerfPauseOnLock) n++;
                if (p.AvoidFullscreenFocus != PerfAvoidFs) n++;
                if (p.BatteryAutoLowPower != PerfBattLow) n++;
                if (p.AudioVolumePercent != PerfAudioVol || p.SoundMuted != PerfSoundMuted) n++;
            }
            UpdateSettings u = cfg.Update;
            if (u != null)
            {
                if (u.AutoUpdateEnabled != UpdAuto || u.CheckIntervalHours != UpdIntervalHours || u.UseMirrorFallback != UpdUseMirror) n++;
            }
            FileBoxSettings f = cfg.FileBox;
            if (f != null)
            {
                if (f.Visible != BoxVisible) n++;
                if (f.SidebarMode != BoxSidebarMode || !string.Equals(f.SidebarSide ?? "right", BoxSidebarSide ?? "right", StringComparison.OrdinalIgnoreCase)) n++;
                if (f.PinToDesktop != BoxPinToDesktop) n++;
                if (f.Locked != BoxLocked) n++;
                if (!string.Equals(f.SortMode ?? "folders_recent", BoxSortMode ?? "folders_recent", StringComparison.OrdinalIgnoreCase)) n++;
                if (!string.Equals(f.DropActionDefault ?? "ask", BoxDropActionDefault ?? "ask", StringComparison.OrdinalIgnoreCase)) n++;
            }
            if (cfg.Docks != null)
            {
                for (int i = 0; i < cfg.Docks.Count; i++)
                {
                    DockSettings d = cfg.Docks[i];
                    if (d == null || string.IsNullOrEmpty(d.Id)) continue;
                    DockBehaviorSnapshot s;
                    if (!Docks.TryGetValue(d.Id, out s)) continue;
                    if (d.Visible != s.Visible) n++;
                    if (d.DrawerMode != s.DrawerMode) n++;
                    if (d.PinToDesktop != s.PinToDesktop) n++;
                    if (d.Locked != s.Locked) n++;
                    if (d.HideAppNames != s.HideAppNames) n++;
                    if (d.ShowNameBadge != s.ShowNameBadge) n++;
                    if (d.LoopScrolling != s.LoopScrolling || d.StaticPagedMode != s.StaticPagedMode) n++;
                    if (d.Paused != s.Paused) n++;
                    if (Math.Abs(d.Speed - s.Speed) > 0.5) n++;
                    if (d.Direction != s.Direction) n++;
                    if (d.AutoCollectAndRestoreDesktop != s.AutoCollectAndRestoreDesktop) n++;
                    if (d.WatchdogRestoreOnKill != s.WatchdogRestoreOnKill) n++;
                    if (d.AutoScaleToScreen != s.AutoScaleToScreen || d.ScalePercent != s.ScalePercent) n++;
                }
            }
            return n;
        }

        public void RestoreToLive(GlassDeskHost host)
        {
            if (host == null || host.Config == null) return;
            GlassDeskConfig cfg = host.Config;
            AppDataStore.RunWithoutSaving(delegate
            {
                cfg.StartExpandedOnBoot = StartExpandedOnBoot;
                cfg.WindowGenieAnimationEnabled = WindowGenieAnimationEnabled;
                if (!string.Equals(cfg.SystemTaskbarMode ?? "keep", SystemTaskbarMode ?? "keep", StringComparison.OrdinalIgnoreCase))
                {
                    host.SetSystemTaskbarMode(SystemTaskbarMode ?? "keep", false, false);
                }
                if (cfg.Performance == null) cfg.Performance = PerformanceSettings.CreateDefault();
                cfg.Performance.Preset = PerfPreset;
                cfg.Performance.CustomBasePreset = PerfCustomBase;
                cfg.Performance.TargetFps = PerfTargetFps;
                cfg.Performance.SmoothMode = PerfSmoothMode;
                cfg.Performance.PauseOnLockScreen = PerfPauseOnLock;
                cfg.Performance.AvoidFullscreenFocus = PerfAvoidFs;
                cfg.Performance.BatteryAutoLowPower = PerfBattLow;
                cfg.Performance.AudioVolumePercent = PerfAudioVol;
                cfg.Performance.SoundMuted = PerfSoundMuted;
                cfg.PerformancePreset = PerfPreset;
                RenderPerformance.ApplySettings(cfg.Performance);
                NaiwaAudioPlayer.ApplyVolumeLive();

                if (cfg.Update == null) cfg.Update = UpdateSettings.CreateDefault();
                cfg.Update.AutoUpdateEnabled = UpdAuto;
                cfg.Update.CheckIntervalHours = UpdIntervalHours;
                cfg.Update.UseMirrorFallback = UpdUseMirror;

                if (cfg.FileBox != null)
                {
                    bool visChanged = cfg.FileBox.Visible != BoxVisible;
                    bool modeChanged = cfg.FileBox.SidebarMode != BoxSidebarMode ||
                        !string.Equals(cfg.FileBox.SidebarSide ?? "right", BoxSidebarSide ?? "right", StringComparison.OrdinalIgnoreCase);
                    bool pinChanged = cfg.FileBox.PinToDesktop != BoxPinToDesktop;
                    bool lockChanged = cfg.FileBox.Locked != BoxLocked;
                    bool sortChanged = !string.Equals(cfg.FileBox.SortMode ?? "folders_recent", BoxSortMode ?? "folders_recent", StringComparison.OrdinalIgnoreCase);

                    cfg.FileBox.DropActionDefault = BoxDropActionDefault;
                    cfg.FileBox.PinToDesktop = BoxPinToDesktop;
                    if (host.BoxWin != null)
                    {
                        if (modeChanged) host.BoxWin.SetSidebarMode(BoxSidebarMode, BoxSidebarSide, false);
                        if (visChanged) host.SetFileBoxVisible(BoxVisible);
                        if (pinChanged) host.BoxWin.ApplyPinMode();
                        if (lockChanged) host.BoxWin.SetLocked(BoxLocked);
                        if (sortChanged) host.BoxWin.SetSortMode(BoxSortMode);
                    }
                    else
                    {
                        cfg.FileBox.Visible = BoxVisible;
                        cfg.FileBox.SidebarMode = BoxSidebarMode;
                        cfg.FileBox.SidebarSide = BoxSidebarSide;
                        cfg.FileBox.Locked = BoxLocked;
                        cfg.FileBox.SortMode = BoxSortMode;
                    }
                }

                if (cfg.Docks != null)
                {
                    for (int i = 0; i < cfg.Docks.Count; i++)
                    {
                        DockSettings d = cfg.Docks[i];
                        if (d == null || string.IsNullOrEmpty(d.Id)) continue;
                        DockBehaviorSnapshot s;
                        if (!Docks.TryGetValue(d.Id, out s)) continue;
                        ConveyorWindow dw = host.FindDockById(d.Id);

                        bool visChanged = d.Visible != s.Visible;
                        bool drawerChanged = d.DrawerMode != s.DrawerMode;
                        bool pinChanged = d.PinToDesktop != s.PinToDesktop;
                        bool lockChanged = d.Locked != s.Locked;
                        bool hideChanged = d.HideAppNames != s.HideAppNames;
                        bool badgeChanged = d.ShowNameBadge != s.ShowNameBadge;
                        bool scrollChanged = d.LoopScrolling != s.LoopScrolling || d.StaticPagedMode != s.StaticPagedMode;
                        bool scaleChanged = d.AutoScaleToScreen != s.AutoScaleToScreen || d.ScalePercent != s.ScalePercent;

                        d.Paused = s.Paused;
                        d.Speed = s.Speed;
                        d.Direction = s.Direction;
                        d.PinToDesktop = s.PinToDesktop;
                        d.AutoCollectAndRestoreDesktop = s.AutoCollectAndRestoreDesktop;
                        d.WatchdogRestoreOnKill = s.WatchdogRestoreOnKill;

                        if (dw != null)
                        {
                            if (drawerChanged) dw.SetDrawerMode(s.DrawerMode, false);
                            if (visChanged) host.SetDockVisible(dw, s.Visible);
                            if (hideChanged) dw.SetHideAppNames(s.HideAppNames);
                            if (badgeChanged) dw.SetShowNameBadge(s.ShowNameBadge);
                            if (scrollChanged) dw.SetScrollMode(s.LoopScrolling, s.StaticPagedMode);
                            if (scaleChanged) dw.SetScaleSettings(s.AutoScaleToScreen, s.ScalePercent, false);
                            if (pinChanged) dw.ApplyPinMode();
                            if (lockChanged) dw.SetLocked(s.Locked);
                            dw.UpdateRenderingLoopState();
                        }
                        else
                        {
                            d.Visible = s.Visible;
                            d.DrawerMode = s.DrawerMode;
                            d.Locked = s.Locked;
                            d.HideAppNames = s.HideAppNames;
                            d.ShowNameBadge = s.ShowNameBadge;
                            d.LoopScrolling = s.LoopScrolling;
                            d.StaticPagedMode = s.StaticPagedMode;
                            d.AutoScaleToScreen = s.AutoScaleToScreen;
                            d.ScalePercent = s.ScalePercent;
                        }
                    }
                }

                if (!string.Equals(cfg.Language ?? "zh-CN", Language ?? "zh-CN", StringComparison.OrdinalIgnoreCase))
                {
                    host.ChangeLanguage(Language);
                }
                if (host.DockWin != null) host.SyncWatchdogState();
            });
        }
    }

    /// <summary>
    /// 3-tab unified Settings Center:
    /// Tab 0 = System & Settings (instant-apply for non-visual system/behavior controls)
    /// Tab 1 = Appearance & Style (strict preview-before-apply draft basket)
    /// Tab 2 = Themes & Store (strict preview-before-apply draft basket + offline built-in themes + Phase 3 store slot)
    /// </summary>
    public class SettingsWindow : Window
    {
        public const int TabSystem = 0;
        public const int TabAppearance = 1;
        public const int TabLanguage = 2;
        public const int TabThemes = 1; // Backward-compatible alias routing to Appearance -> Themes & Store sub-tab

        private GlassDeskHost _host;
        private UiPalette _pal = DesignTokens.GetCurrentUiPalette();
        private int _activeTab = 0;
        private int _appearanceSubTab = 0; // 0 = Widgets & Style, 1 = Themes & Store
        private string _selectedDockId = null;
        private string _themeTargetKey = "global"; // "global", "filebox", or "dock:<id>"
        private string _previewWallpaperMode = "twilight"; // "twilight" | "light" | "dark"
        private bool _previewUseMyLayout = true;
        private bool _forceCloseWithoutPrompt = false;
        private bool _inInternalLivePreview = false;
        private bool _draftStartupEnabled = false;
        private readonly AppearanceDraftBasket _draft = new AppearanceDraftBasket();
        private readonly SystemSettingsSnapshot _sysSnap = new SystemSettingsSnapshot();

        private RadioButton[] _navRadios;
        private Border[] _navButtons;
        private TextBlock[] _navLabels;
        private System.Windows.Shapes.Path[] _navIcons;
        private Border[] _navDirtyDots;
        private TextBlock _brandTitleText;
        private StackPanel _contentHost;
        private ScrollViewer _contentScroll;
        private TextBlock _headerTitle;
        private TextBlock _headerSubTitle;
        private TextBlock _sideStatusText;

        // Pinned Top Bar (Appearance tab ONLY): Target selector + Live Draft Preview + Sub-tab bar
        private Border _previewStripBorder;
        private WrapPanel _targetPillsWrap;
        private Border[] _subTabPills;
        private TextBlock[] _subTabLabels;
        private Border _previewStage;
        private TextBlock _previewCaptionText;
        private TextBlock _previewMetaText;
        private TextBlock _previewDraftPillText;
        private Border _previewDraftPill;
        private Border _previewDockBorder;
        private System.Windows.Controls.Image _previewLaceImg;
        private StackPanel _previewIconsRow;
        private Border _previewBoxCard;
        private System.Windows.Controls.Image _previewFestL;
        private System.Windows.Controls.Image _previewFestR;
        private Border[] _wallChips;
        private TextBlock[] _wallChipTexts;

        // On-Demand Bottom Bar (Collapsed when dirty == 0; Visible ONLY when dirty > 0!)
        private Border _footerBar;
        private Border _footerStatusPill;
        private TextBlock _footerStatusText;
        private Button _revertBtn;
        private Button _applyBtn;
        private UniformGrid _perfTierGrid;

        private DispatcherTimer _sliderFrameTimer;
        private DispatcherTimer _sliderSettleTimer;
        private Action _pendingSliderDraft;
        private Action _pendingSliderCommit;
        private TextBlock _updMetaText;
        private TextBlock _updStatusText;
        private Button _updCheckBtn;
        private Border _perfRuntimeBanner;
        private TextBlock _perfRuntimeText;
        private Button _perfRuntimeActionBtn;

        // Phase 3 Official Theme Store state
        private List<ThemePackManifest> _storeCatalog = ThemeStoreManager.GetFallbackOfficialCatalog();
        private bool _storeCatalogFetched = false;
        private bool _storeCatalogLoading = false;
        private bool _storeCatalogOnline = false;
        private string _storeStatusHint = "";
        private string _storeFilterMode = "all"; // "all" | "available" | "downloaded"

        private const string IconPalette  = "M 12,2 A 10,10 0 1 0 12,22 A 2.2,2.2 0 0 0 14.2,19.8 C 14.2,19.2 14,18.7 13.7,18.3 A 2.1,2.1 0 0 1 15.3,14.8 L 17.6,14.8 A 4.4,4.4 0 0 0 22,10.4 C 22,5.6 17.5,2 12,2 Z";
        private const string IconFolder   = "M 3,6 A 2,2 0 0 1 5,4 L 9.5,4 L 11.5,6.5 L 19,6.5 A 2,2 0 0 1 21,8.5 L 21,18 A 2,2 0 0 1 19,20 L 5,20 A 2,2 0 0 1 3,18 Z";
        private const string IconSparkle  = "M 12,2 L 14.4,9.6 L 22,12 L 14.4,14.4 L 12,22 L 9.6,14.4 L 2,12 L 9.6,9.6 Z";
        private const string IconGear     = "M 12,15 A 3,3 0 1 0 12,9 A 3,3 0 1 0 12,15 Z M 19.4,15 A 1.65,1.65 0 0 0 19.73,16.82 L 19.79,16.88 A 2,2 0 1 1 16.96,19.71 L 16.9,19.65 A 1.65,1.65 0 0 0 15.08,19.32 A 1.65,1.65 0 0 0 14,20.85 L 14,21 A 2,2 0 1 1 10,21 L 10,20.91 A 1.65,1.65 0 0 0 8.92,19.38 A 1.65,1.65 0 0 0 7.1,19.71 L 7.04,19.77 A 2,2 0 1 1 4.21,16.94 L 4.27,16.88 A 1.65,1.65 0 0 0 4.6,15.06 A 1.65,1.65 0 0 0 3.07,14 L 3,14 A 2,2 0 1 1 3,10 L 3.09,10 A 1.65,1.65 0 0 0 4.62,8.92 A 1.65,1.65 0 0 0 4.29,7.1 L 4.23,7.04 A 2,2 0 1 1 7.06,4.21 L 7.12,4.27 A 1.65,1.65 0 0 0 8.94,4.6 L 9,4.6 A 1.65,1.65 0 0 0 10,3.09 L 10,3 A 2,2 0 1 1 14,3 L 14,3.09 A 1.65,1.65 0 0 0 15,4.6 A 1.65,1.65 0 0 0 16.82,4.27 L 16.88,4.21 A 2,2 0 1 1 19.71,7.04 L 19.65,7.1 A 1.65,1.65 0 0 0 19.32,8.92 L 19.32,9 A 1.65,1.65 0 0 0 20.85,10 L 21,10 A 2,2 0 1 1 21,14 L 20.91,14 A 1.65,1.65 0 0 0 19.4,15 Z";
        private const string IconPlus     = "M 12,5 L 12,19 M 5,12 L 19,12";
        private const string IconEdit     = "M 16.5,3.5 L 20.5,7.5 L 8,20 L 3,21 L 4,16 Z";
        private const string IconTrash    = "M 4,7 L 20,7 M 10,11 L 10,17 M 14,11 L 14,17 M 6,7 L 7,20 L 17,20 L 18,7 M 9,7 L 9,4 L 15,4 L 15,7";
        private const string IconRefresh  = "M 20,12 A 8,8 0 1 1 17.6,6.3 L 20,8.5 M 20,4 L 20,8.5 L 15.5,8.5";
        private const string IconReset    = "M 4,12 A 8,8 0 1 0 6.4,6.3 L 4,8.5 M 4,4 L 4,8.5 L 8.5,8.5";
        private const string IconList     = "M 8,6 L 20,6 M 8,12 L 20,12 M 8,18 L 20,18 M 4,6 L 4.01,6 M 4,12 L 4.01,12 M 4,18 L 4.01,18";
        private const string IconDownload = "M 12,3 L 12,15 M 7,10 L 12,15 L 17,10 M 4,19 L 20,19";
        private const string IconPin      = "M 12,21 L 12,13 M 7,4 L 17,4 L 15,10 L 18,13 L 6,13 L 9,10 Z";
        private const string IconTarget   = "M 12,21 A 9,9 0 1 0 12,3 A 9,9 0 1 0 12,21 Z M 12,15 A 3,3 0 1 0 12,9 A 3,3 0 1 0 12,15 Z";
        private const string IconPlay     = "M 7,5 L 19,12 L 7,19 Z";
        private const string IconDrop     = "M 12,2.5 C 12,2.5 5.5,10 5.5,14.5 A 6.5,6.5 0 0 0 18.5,14.5 C 18.5,10 12,2.5 12,2.5 Z";
        private const string IconCheck    = "M 4,12.5 L 9.5,18 L 20,6";
        private const string IconShield   = "M 12,2.5 L 19.5,5.5 L 19.5,11.5 C 19.5,16.2 16.3,19.8 12,21.5 C 7.7,19.8 4.5,16.2 4.5,11.5 L 4.5,5.5 Z";
        private const string IconGlobe    = "M 12,2 A 10,10 0 1 0 12,22 A 10,10 0 1 0 12,2 Z M 2,12 L 22,12 M 12,2 C 14.8,5 16.2,8.4 16.2,12 C 16.2,15.6 14.8,19 12,22 C 9.2,19 7.8,15.6 7.8,12 C 7.8,8.4 9.2,5 12,2 Z";

        // Group D1: All semantic UI brushes read from DesignTokens (zero literal RGB values in page code!)
        private SolidColorBrush BgWindow            { get { return _pal.SurfaceAlt; } }
        private SolidColorBrush BgSidebar           { get { return _pal.Sidebar; } }
        private SolidColorBrush BgCard              { get { return _pal.Surface; } }
        private SolidColorBrush BgFooter            { get { return _pal.Footer; } }
        private SolidColorBrush BorderSubtle        { get { return _pal.Border; } }
        private SolidColorBrush BorderHoverBrush    { get { return _pal.BorderHover; } }
        private SolidColorBrush BgHoverBrush        { get { return _pal.BgHover; } }
        private SolidColorBrush AccentBrush         { get { return _pal.Accent; } }
        private SolidColorBrush AccentHoverBrush    { get { return _pal.AccentHover; } }
        private SolidColorBrush AccentSoftBg        { get { return _pal.AccentSoft; } }
        private SolidColorBrush OnAccentBrush       { get { return _pal.OnAccent; } }
        private SolidColorBrush SecondaryHoverBrush { get { return _pal.BgHover; } }
        private SolidColorBrush TextPrimary         { get { return _pal.Text; } }
        private SolidColorBrush TextSecondary       { get { return _pal.TextSub; } }
        private SolidColorBrush ToggleOffBg         { get { return _pal.ToggleOff; } }
        private SolidColorBrush NavHoverBg          { get { return _pal.NavHover; } }
        private SolidColorBrush LiveChipBg          { get { return _pal.LiveBg; } }
        private SolidColorBrush LiveChipBorder      { get { return _pal.LiveBorder; } }
        private SolidColorBrush LiveChipText        { get { return _pal.LiveText; } }
        private SolidColorBrush DraftChipBg         { get { return _pal.DraftBg; } }
        private SolidColorBrush DraftChipBorder     { get { return _pal.DraftBorder; } }
        private SolidColorBrush DraftChipText       { get { return _pal.DraftText; } }
        private SolidColorBrush WarnBannerBg        { get { return _pal.WarnBg; } }
        private SolidColorBrush WarnBannerBorder    { get { return _pal.WarnBorder; } }
        private SolidColorBrush WarnBannerText      { get { return _pal.WarnText; } }
        private SolidColorBrush DangerBrush         { get { return _pal.Danger; } }
        private SolidColorBrush DangerBorderBrush   { get { return _pal.DangerBorder; } }
        private SolidColorBrush DangerSoftBrush     { get { return _pal.DangerSoft; } }
        private SolidColorBrush SwatchBorder        { get { return _pal.SwatchBorder; } }
        private System.Windows.Media.FontFamily UiFont   { get { return L.GetUiFontFamily(); } }
        private static readonly System.Windows.Media.FontFamily MonoFont = new System.Windows.Media.FontFamily("Consolas");

        private static SolidColorBrush CreateFrozenBrush(byte a, byte r, byte g, byte b)
        {
            return DesignTokens.FrozenBrush(MediaColor.FromArgb(a, r, g, b));
        }

        public void SetPaletteModeForTesting(bool dark)
        {
            _pal = DesignTokens.GetPaletteForMode(dark);
            Background = BgWindow;
            FontFamily = UiFont;
            BuildShellUI();
            SelectTab(_activeTab);
        }

        public void SelectAppearanceSubTab(int subTab)
        {
            _appearanceSubTab = (subTab == 1) ? 1 : 0;
            if (_activeTab != TabAppearance)
            {
                SelectTab(TabAppearance);
            }
            else
            {
                UpdateSubTabVisuals();
                RebuildActivePage(false);
            }
        }

        public AppearanceDraftBasket DraftBasket
        {
            get { return _draft; }
        }

        public SystemSettingsSnapshot SystemSnapshot
        {
            get { return _sysSnap; }
        }

        public SettingsWindow(GlassDeskHost host, int initialTab, string initialDockId)
        {
            _host = host;
            _pal = DesignTokens.GetCurrentUiPalette();
            _activeTab = Math.Max(0, Math.Min(2, initialTab));
            _selectedDockId = initialDockId;
            EnsureValidSelectedDock();
            _draft.ResetFromConfig(_host != null ? _host.Config : null);
            try { _draftStartupEnabled = StartupHelper.IsEnabled(); } catch { _draftStartupEnabled = false; }
            _sysSnap.CaptureFrom(_host != null ? _host.Config : null, _draftStartupEnabled);

            Title = L.T("settings_title");
            Width = 980;
            Height = 720;
            MinWidth = 900;
            MinHeight = 640;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = BgWindow;
            FontFamily = UiFont;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Topmost = true;
            ShowInTaskbar = true;
            SizeChanged += delegate { UpdateResponsiveGrids(); };

            _sliderFrameTimer = new DispatcherTimer(DispatcherPriority.Render);
            _sliderFrameTimer.Interval = TimeSpan.FromMilliseconds(16);
            _sliderFrameTimer.Tick += delegate
            {
                _sliderFrameTimer.Stop();
                Action draft = _pendingSliderDraft;
                _pendingSliderDraft = null;
                if (draft != null) draft();
            };

            _sliderSettleTimer = new DispatcherTimer(DispatcherPriority.Background);
            _sliderSettleTimer.Interval = TimeSpan.FromMilliseconds(150);
            _sliderSettleTimer.Tick += delegate
            {
                _sliderSettleTimer.Stop();
                FlushPendingSliderCommit();
            };

            if (_host != null && _host.Updater != null)
            {
                _host.Updater.StatusChanged += OnUpdaterStatusChanged;
            }

            Closing += OnSettingsClosing;
            Closed += delegate
            {
                if (_sliderFrameTimer != null) _sliderFrameTimer.Stop();
                if (_sliderSettleTimer != null) _sliderSettleTimer.Stop();
                if (_host != null && _host.Updater != null)
                {
                    _host.Updater.StatusChanged -= OnUpdaterStatusChanged;
                }
            };

            BuildShellUI();
            SelectTab(_activeTab);
        }

        public void ForceCloseWithoutPrompt()
        {
            _forceCloseWithoutPrompt = true;
            // Revert any unapplied live desktop previews before app shutdown saves Config
            if (HasAnyDirtyChanges())
            {
                try { RevertAllChanges(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
            else
            {
                ClearDesktopVisualPreviewOnly();
            }
            try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
        }

        private bool HasAnyDirtyChanges()
        {
            if (_host == null || _host.Config == null) return false;
            return _draft.HasDirtyChanges(_host.Config) || _sysSnap.CountDirtyItems(_host.Config, _draftStartupEnabled) > 0;
        }

        private int CountTotalDirtyItems()
        {
            if (_host == null || _host.Config == null) return 0;
            return _draft.CountDirtyItems(_host.Config) + _sysSnap.CountDirtyItems(_host.Config, _draftStartupEnabled);
        }

        private void RunSystemLivePreview(Action action)
        {
            if (action == null) return;
            _inInternalLivePreview = true;
            try
            {
                AppDataStore.RunWithoutSaving(action);
            }
            finally
            {
                _inInternalLivePreview = false;
            }
            RefreshDraftIndicators();
        }

        /// <summary>
        /// Pushes current appearance and theme draft live onto desktop widgets WITHOUT mutating committed Config or saving disk!
        /// </summary>
        private void PushLiveDesktopPreview(bool fastDraft)
        {
            if (_host == null || _host.Config == null) return;
            GlassDeskConfig cfg = _host.Config;
            try
            {
                bool festDirty = _draft.IsFestivalDirty(cfg);
                FestivalEngine.PreviewSettings = festDirty ? _draft.Festival.Clone() : null;
                if (!fastDraft) ThemeEngine.ClearStyleCache();

                bool hasAppOrFest = _draft.HasDirtyChanges(cfg);
                for (int i = 0; i < _host.DockWins.Count; i++)
                {
                    ConveyorWindow dw = _host.DockWins[i];
                    if (dw == null || dw.DockCfg == null) continue;
                    if (hasAppOrFest)
                    {
                        DockVisualDraft dv = _draft.GetOrCreateDockDraft(dw.DockCfg);
                        dw.SetLivePreviewDraft(dv, _draft.GlobalTheme, _draft.OverwriteIndependentOnGlobalApply, fastDraft);
                    }
                    else
                    {
                        dw.ClearLivePreviewDraft();
                    }
                }
                if (_host.BoxWin != null)
                {
                    if (hasAppOrFest)
                    {
                        ThemeSettings boxTheme = (_draft.OverwriteIndependentOnGlobalApply || _draft.GlobalTheme.SyncAll)
                            ? _draft.GlobalTheme
                            : _draft.FileBoxTheme;
                        _host.BoxWin.SetLivePreviewDraft(boxTheme, fastDraft);
                    }
                    else
                    {
                        _host.BoxWin.ClearLivePreviewDraft();
                    }
                }
                if (_host.AiQuotaWin != null)
                {
                    if (hasAppOrFest) _host.AiQuotaWin.SetLivePreviewDraft(_draft.GlobalTheme, fastDraft);
                    else _host.AiQuotaWin.ClearLivePreviewDraft();
                }
                if (_host.MusicWin != null)
                {
                    if (hasAppOrFest) _host.MusicWin.SetLivePreviewDraft(_draft.GlobalTheme, fastDraft);
                    else _host.MusicWin.ClearLivePreviewDraft();
                }
                if (_host.ClockWin != null)
                {
                    if (hasAppOrFest) _host.ClockWin.SetLivePreviewDraft(_draft.GlobalTheme, fastDraft);
                    else _host.ClockWin.ClearLivePreviewDraft();
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
        }

        private void ClearDesktopVisualPreviewOnly()
        {
            FestivalEngine.PreviewSettings = null;
            ThemeEngine.ClearStyleCache();
            if (_host == null) return;
            for (int i = 0; i < _host.DockWins.Count; i++)
            {
                try { _host.DockWins[i].ClearLivePreviewDraft(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
            if (_host.BoxWin != null)
            {
                try { _host.BoxWin.ClearLivePreviewDraft(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
            if (_host.AiQuotaWin != null)
            {
                try { _host.AiQuotaWin.ClearLivePreviewDraft(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
            if (_host.MusicWin != null)
            {
                try { _host.MusicWin.ClearLivePreviewDraft(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
            if (_host.ClockWin != null)
            {
                try { _host.ClockWin.ClearLivePreviewDraft(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
        }

        public void ApplyAllChanges()
        {
            if (_host == null || _host.Config == null) return;
            if (_draftStartupEnabled != _sysSnap.StartupEnabled)
            {
                try { StartupHelper.SetEnabled(_draftStartupEnabled); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
            FestivalEngine.PreviewSettings = null;
            for (int i = 0; i < _host.DockWins.Count; i++)
            {
                try { _host.DockWins[i].ClearLivePreviewDraft(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
            if (_host.BoxWin != null)
            {
                try { _host.BoxWin.ClearLivePreviewDraft(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
            _draft.ApplyToLive(_host);
            _sysSnap.CaptureFrom(_host.Config, _draftStartupEnabled);
            _host.TryTriggerBtthFirstIntroIfNeeded();
        }

        public void RevertAllChanges()
        {
            if (_host == null || _host.Config == null) return;
            _inInternalLivePreview = true;
            try
            {
                FestivalEngine.PreviewSettings = null;
                _draftStartupEnabled = _sysSnap.StartupEnabled;
                _sysSnap.RestoreToLive(_host);
                _draft.ResetFromConfig(_host.Config);
                ClearDesktopVisualPreviewOnly();
                _host.RefreshTrayIconPublic();
            }
            finally
            {
                _inInternalLivePreview = false;
            }
        }

        private void OnSettingsClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (_sliderFrameTimer != null) _sliderFrameTimer.Stop();
            if (_sliderSettleTimer != null) _sliderSettleTimer.Stop();
            FlushPendingSliderCommit();

            if (!_forceCloseWithoutPrompt && HasAnyDirtyChanges())
            {
                int dirtyCount = CountTotalDirtyItems();
                int choice = ShowDraftCloseConfirmDialog(dirtyCount);
                if (choice == 1)
                {
                    ApplyAllChanges();
                }
                else if (choice == 2)
                {
                    RevertAllChanges();
                }
                else
                {
                    e.Cancel = true;
                    return;
                }
            }
            else if (HasAnyDirtyChanges())
            {
                RevertAllChanges();
            }
            else
            {
                ClearDesktopVisualPreviewOnly();
            }
        }

        /// <summary>
        /// Returns 1 = Apply, 2 = Discard, 0 = Continue editing.
        /// </summary>
        private int ShowDraftCloseConfirmDialog(int dirtyCount)
        {
            int result = 0;
            Window dlg = new Window
            {
                Title = L.T("set_close_draft_title"),
                Width = 430,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = BgWindow,
                Topmost = true,
                ShowInTaskbar = false
            };
            try { if (IsLoaded && IsVisible) dlg.Owner = this; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }

            StackPanel root = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
            root.Children.Add(new TextBlock
            {
                Text = L.T("set_close_draft_title"),
                FontSize = 15.5,
                FontWeight = FontWeights.Bold,
                FontFamily = UiFont,
                Foreground = TextPrimary
            });
            root.Children.Add(new TextBlock
            {
                Text = L.F("set_close_draft_msg", dirtyCount),
                FontSize = 12.2,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 18)
            });

            StackPanel btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Button contBtn = CreateActionButton(L.T("set_close_draft_continue"), false, null);
            contBtn.IsCancel = true;
            contBtn.Margin = new Thickness(0, 0, 8, 0);
            contBtn.Click += delegate { result = 0; dlg.Close(); };

            Button discBtn = CreateActionButton(L.T("set_close_draft_discard"), false, null, true);
            discBtn.Margin = new Thickness(0, 0, 8, 0);
            discBtn.Click += delegate { result = 2; dlg.Close(); };

            Button applyBtn = CreateActionButton(L.T("set_btn_apply"), true, IconCheck);
            applyBtn.Click += delegate { result = 1; dlg.Close(); };

            btnRow.Children.Add(contBtn);
            btnRow.Children.Add(discBtn);
            btnRow.Children.Add(applyBtn);
            root.Children.Add(btnRow);

            dlg.PreviewKeyDown += delegate(object s, KeyEventArgs ev)
            {
                if (ev.Key == Key.Escape)
                {
                    result = 0;
                    dlg.Close();
                    ev.Handled = true;
                }
            };
            dlg.Content = root;
            dlg.ShowDialog();
            return result;
        }

        private void ScheduleSliderUpdate(Action draftAction, Action commitAction)
        {
            _pendingSliderDraft = draftAction;
            _pendingSliderCommit = commitAction;
            if (!_sliderFrameTimer.IsEnabled)
            {
                _sliderFrameTimer.Start();
            }
            _sliderSettleTimer.Stop();
            _sliderSettleTimer.Start();
        }

        private void FlushPendingSliderCommit()
        {
            if (_sliderFrameTimer != null && _sliderFrameTimer.IsEnabled)
            {
                _sliderFrameTimer.Stop();
            }
            _pendingSliderDraft = null;
            Action commit = _pendingSliderCommit;
            _pendingSliderCommit = null;
            if (commit != null)
            {
                try { commit(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            }
        }

        private void OnUpdaterStatusChanged()
        {
            RefreshUpdaterControls();
        }

        private void RefreshUpdaterControls()
        {
            if (_updMetaText == null && _updStatusText == null && _updCheckBtn == null) return;
            UpdateSettings u = (_host != null && _host.Config != null) ? _host.Config.Update : null;
            string lastStr = AutoUpdater.FormatLastCheckLocal(u != null ? u.LastCheckUtc : "");
            if (_updMetaText != null)
            {
                _updMetaText.Text = L.F("upd_meta_line", AppInfo.Version, lastStr);
            }
            bool busy = (_host != null && _host.Updater != null && _host.Updater.IsChecking);
            if (_updStatusText != null)
            {
                string st = (_host != null && _host.Updater != null) ? _host.Updater.StatusText : "";
                _updStatusText.Text = st;
                _updStatusText.Visibility = string.IsNullOrEmpty(st) ? Visibility.Collapsed : Visibility.Visible;
            }
            if (_updCheckBtn != null)
            {
                _updCheckBtn.IsEnabled = !busy;
                _updCheckBtn.Opacity = busy ? 0.65 : 1.0;
                SetActionButtonLabel(_updCheckBtn, busy ? L.T("upd_btn_checking") : L.T("upd_btn_check"));
            }
        }

        public void SelectDockById(string dockId)
        {
            _selectedDockId = dockId;
            EnsureValidSelectedDock();
        }

        public void SelectEditingTarget(string targetKey)
        {
            if (string.IsNullOrEmpty(targetKey)) return;
            _themeTargetKey = targetKey;
            if (targetKey.StartsWith("dock:", StringComparison.OrdinalIgnoreCase))
            {
                _selectedDockId = targetKey.Substring(5);
                EnsureValidSelectedDock();
            }
            RebuildTargetPills();
            UpdateLivePreviewStrip(false);
            if (_activeTab == TabAppearance || _activeTab == TabThemes)
            {
                RebuildActivePage();
            }
        }

        /// <summary>
        /// Stages a theme pick coming from tray / right-click menu into the preview draft (never commits immediately!).
        /// </summary>
        public void StageThemePreview(string targetKey, ThemeSettings previewTheme, bool syncAll, bool syncTaskbar)
        {
            if (previewTheme == null || _host == null || _host.Config == null) return;
            _draft.SyncDockTopology(_host.Config);
            string tk = string.IsNullOrEmpty(targetKey) ? "global" : targetKey;
            _themeTargetKey = tk;

            if (tk.StartsWith("dock:", StringComparison.OrdinalIgnoreCase))
            {
                string id = tk.Substring(5);
                _selectedDockId = id;
                DockSettings dc = FindLiveDockConfig(id);
                if (dc != null)
                {
                    DockVisualDraft dv = _draft.GetOrCreateDockDraft(dc);
                    if (IsSingleDockMode())
                    {
                        if (_draft.GlobalTheme.SyncAll)
                        {
                            _draft.FileBoxTheme = _draft.GlobalTheme.Clone();
                            _draft.GlobalTheme.SyncAll = false;
                        }
                        ThemeSettings g = previewTheme.Clone();
                        g.SyncAll = false;
                        g.SyncTaskbar = _draft.GlobalTheme.SyncTaskbar;
                        _draft.GlobalTheme = g;
                        dv.UseCustomStyle = false;
                        dv.LocalTheme = g.Clone();
                    }
                    else
                    {
                        dv.UseCustomStyle = true;
                        dv.LocalTheme = previewTheme.Clone();
                    }
                }
            }
            else if (string.Equals(tk, "filebox", StringComparison.OrdinalIgnoreCase))
            {
                _draft.GlobalTheme.SyncAll = false;
                _draft.FileBoxTheme = previewTheme.Clone();
            }
            else
            {
                ThemeSettings g = previewTheme.Clone();
                g.SyncAll = syncAll;
                g.SyncTaskbar = syncTaskbar;
                _draft.GlobalTheme = g;
                if (syncAll)
                {
                    _draft.FileBoxTheme = g.Clone();
                }
                EnsureSingleDockFollowsGlobalDraft();
            }
            SelectTab(TabAppearance);
            PushLiveDesktopPreview(false);
            RefreshDraftIndicators();
        }

        public void StageFestivalPreview(bool enabled, string mode)
        {
            if (_host == null || _host.Config == null) return;
            _draft.Festival.Enabled = enabled;
            if (!string.IsNullOrEmpty(mode)) _draft.Festival.Mode = mode;
            EnsureSingleDockFollowsGlobalDraft();
            _appearanceSubTab = 1;
            SelectTab(TabAppearance);
            PushLiveDesktopPreview(false);
            RefreshDraftIndicators();
        }

        public void StageDockVisualPreview(string dockId, double? cornerRadius, bool? waterReflection, string reflectionQuality)
        {
            if (_host == null || _host.Config == null) return;
            _draft.SyncDockTopology(_host.Config);
            DockSettings dc = FindLiveDockConfig(dockId) ?? _host.Config.Dock;
            if (dc != null)
            {
                _selectedDockId = dc.Id;
                DockVisualDraft dv = _draft.GetOrCreateDockDraft(dc);
                if (cornerRadius.HasValue) dv.CornerRadius = Math.Max(0.0, Math.Min(60.0, cornerRadius.Value));
                if (waterReflection.HasValue) dv.WaterReflection = waterReflection.Value;
                if (!string.IsNullOrEmpty(reflectionQuality)) dv.ReflectionQuality = reflectionQuality;
            }
            SelectTab(TabAppearance);
            PushLiveDesktopPreview(false);
            RefreshDraftIndicators();
        }

        public void RefreshRuntimeStatusOnly()
        {
            UpdatePerfRuntimeBanner();
            UpdateLivePreviewStrip(false);
        }

        private DockSettings FindLiveDockConfig(string dockId)
        {
            if (_host == null || _host.Config == null || _host.Config.Docks == null) return null;
            if (!string.IsNullOrEmpty(dockId))
            {
                for (int i = 0; i < _host.Config.Docks.Count; i++)
                {
                    if (string.Equals(_host.Config.Docks[i].Id, dockId, StringComparison.OrdinalIgnoreCase))
                    {
                        return _host.Config.Docks[i];
                    }
                }
            }
            return _host.Config.Docks.Count > 0 ? _host.Config.Docks[0] : _host.Config.Dock;
        }

        private void EnsureValidSelectedDock()
        {
            if (_host == null) return;
            ConveyorWindow found = _host.FindDockById(_selectedDockId);
            if (found != null)
            {
                _selectedDockId = found.DockCfg.Id;
                return;
            }
            DockSettings dc = FindLiveDockConfig(_selectedDockId);
            if (dc != null) _selectedDockId = dc.Id;
        }

        private ConveyorWindow GetSelectedDockWin()
        {
            if (_host == null) return null;
            EnsureValidSelectedDock();
            return _host.FindDockById(_selectedDockId);
        }

        private DockSettings GetSelectedDockCfg()
        {
            ConveyorWindow w = GetSelectedDockWin();
            if (w != null) return w.DockCfg;
            return FindLiveDockConfig(_selectedDockId);
        }

        public void SelectTab(int idx)
        {
            FlushPendingSliderCommit();
            _activeTab = Math.Max(0, Math.Min(2, idx));
            if (_previewStripBorder != null)
            {
                _previewStripBorder.Visibility = (_activeTab == TabAppearance) ? Visibility.Visible : Visibility.Collapsed;
            }
            UpdateNavVisuals();
            UpdateSubTabVisuals();
            RebuildTargetPills();
            RebuildActivePage(false);
            RefreshDraftIndicators();
            if (_contentScroll != null) _contentScroll.ScrollToTop();
        }

        public void RefreshFromExternalChange()
        {
            if (_host != null && _host.Config != null)
            {
                if (_inInternalLivePreview)
                {
                    _draft.SyncDockTopology(_host.Config);
                    _sysSnap.SyncDockTopology(_host.Config);
                }
                else
                {
                    // Direct switch from tray / right-click menu commits immediately -> sync clean baseline
                    FestivalEngine.PreviewSettings = null;
                    _draft.ResetFromConfig(_host.Config);
                    try { _draftStartupEnabled = StartupHelper.IsEnabled(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
                    _sysSnap.CaptureFrom(_host.Config, _draftStartupEnabled);
                }
            }
            FontFamily = UiFont;
            Title = L.T("settings_title");
            if (_brandTitleText != null) _brandTitleText.Text = L.T("set_brand_title");
            if (_sideStatusText != null) _sideStatusText.Text = L.T("set_side_rule_hint");
            if (_previewCaptionText != null) _previewCaptionText.Text = L.T("set_preview_label");
            if (_revertBtn != null) SetActionButtonLabel(_revertBtn, L.T("set_btn_revert"));
            if (_applyBtn != null) SetActionButtonLabel(_applyBtn, L.T("set_btn_apply"));
            string[] navTitles = GetNavTitles();
            if (_navLabels != null)
            {
                for (int i = 0; i < _navLabels.Length && i < navTitles.Length; i++)
                {
                    _navLabels[i].Text = navTitles[i];
                    _navLabels[i].ToolTip = navTitles[i];
                    if (_navRadios != null && i < _navRadios.Length && _navRadios[i] != null)
                        AutomationProperties.SetName(_navRadios[i], navTitles[i]);
                }
            }
            if (_subTabLabels != null && _subTabLabels.Length >= 2)
            {
                _subTabLabels[0].Text = L.T("set_subtab_widgets_style");
                _subTabLabels[1].Text = L.T("set_subtab_themes_store");
            }
            UpdateNavVisuals();
            UpdateSubTabVisuals();
            RebuildTargetPills();
            RebuildActivePage(true);
            RefreshDraftIndicators();
        }

        private string[] GetNavTitles()
        {
            return new string[]
            {
                L.T("set_nav_sys"),
                L.T("set_nav_app"),
                L.T("set_nav_lang")
            };
        }

        private string[] GetNavSubtitles()
        {
            return new string[]
            {
                L.T("set_nav_sys_sub"),
                L.T("set_nav_app_sub"),
                L.T("set_nav_lang_sub")
            };
        }

        private static string[] GetNavIconPaths()
        {
            return new string[] { IconGear, IconPalette, IconGlobe };
        }

        private static System.Windows.Shapes.Path CreateLinearIcon(string pathData, MediaBrush stroke, double size)
        {
            return new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(pathData),
                Stroke = stroke,
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false
            };
        }

        private void BuildShellUI()
        {
            Grid root = new Grid { UseLayoutRounding = true, SnapsToDevicePixels = true };
            root.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(DesignTokens.SidebarWidth),
                MinWidth = DesignTokens.SidebarMinWidth,
                MaxWidth = DesignTokens.SidebarMaxWidth
            });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            // Left sidebar (strictly 3 top-level RadioButton entries: System / Appearance / Language)
            Border sideBorder = new Border
            {
                Background = BgSidebar,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Padding = new Thickness(DesignTokens.Space3, DesignTokens.Space4, DesignTokens.Space3, DesignTokens.Space4)
            };
            DockPanel sideDock = new DockPanel { LastChildFill = true };

            StackPanel brandPanel = new StackPanel { Margin = new Thickness(DesignTokens.Space2, 0, DesignTokens.Space2, DesignTokens.Space6) };
            StackPanel brandRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _brandTitleText = Txt(L.T("set_brand_title"), DesignTokens.FontTitle, TextPrimary, 1);
            _brandTitleText.FontWeight = FontWeights.SemiBold;
            _brandTitleText.VerticalAlignment = VerticalAlignment.Center;
            brandRow.Children.Add(_brandTitleText);
            Border verBadge = new Border
            {
                Background = AccentBrush,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(DesignTokens.Space2, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            verBadge.Child = new TextBlock
            {
                Text = AppInfo.ShortVersion,
                FontSize = DesignTokens.FontCaption,
                FontWeight = FontWeights.SemiBold,
                FontFamily = MonoFont,
                Foreground = OnAccentBrush
            };
            brandRow.Children.Add(verBadge);
            brandPanel.Children.Add(brandRow);
            TextBlock subBrand = Txt("GlassDesk Widgets", DesignTokens.FontCaption, TextSecondary, 1);
            subBrand.Margin = new Thickness(0, 2, 0, 0);
            brandPanel.Children.Add(subBrand);
            DockPanel.SetDock(brandPanel, Dock.Top);
            sideDock.Children.Add(brandPanel);

            Border ruleChip = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                Padding = new Thickness(DesignTokens.Space3, DesignTokens.Space2, DesignTokens.Space3, DesignTokens.Space2),
                Margin = new Thickness(0, DesignTokens.Space3, 0, 0)
            };
            _sideStatusText = Txt(L.T("set_side_rule_hint"), DesignTokens.FontCaption, TextSecondary, 4);
            ruleChip.Child = _sideStatusText;
            DockPanel.SetDock(ruleChip, Dock.Bottom);
            sideDock.Children.Add(ruleChip);

            StackPanel navStack = new StackPanel();
            KeyboardNavigation.SetTabNavigation(navStack, KeyboardNavigationMode.Once);
            string[] titles = GetNavTitles();
            string[] iconPaths = GetNavIconPaths();
            _navRadios = new RadioButton[titles.Length];
            _navButtons = new Border[titles.Length];
            _navLabels = new TextBlock[titles.Length];
            _navIcons = new System.Windows.Shapes.Path[titles.Length];
            _navDirtyDots = new Border[titles.Length];

            for (int i = 0; i < titles.Length; i++)
            {
                int idx = i;
                Border nb = new Border
                {
                    CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                    Padding = new Thickness(DesignTokens.Space3, DesignTokens.Space2, DesignTokens.Space3, DesignTokens.Space2),
                    MinHeight = DesignTokens.RowSm,
                    Background = MediaBrushes.Transparent,
                    BorderBrush = MediaBrushes.Transparent,
                    BorderThickness = new Thickness(2),
                    SnapsToDevicePixels = true
                };
                Grid nGrid = new Grid();
                nGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                nGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                nGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                System.Windows.Shapes.Path nIcon = CreateLinearIcon(iconPaths[i], TextSecondary, 16.0);
                nIcon.Margin = new Thickness(0, 0, DesignTokens.Space3, 0);
                Grid.SetColumn(nIcon, 0);
                nGrid.Children.Add(nIcon);

                TextBlock nl = Txt(titles[i], DesignTokens.FontLabel, TextPrimary, 1);
                nl.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(nl, 1);
                nGrid.Children.Add(nl);

                Border dirtyDot = new Border
                {
                    Width = 8,
                    Height = 8,
                    CornerRadius = new CornerRadius(4),
                    Background = DraftChipText,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(DesignTokens.Space2, 0, 0, 0),
                    Visibility = Visibility.Collapsed
                };
                Grid.SetColumn(dirtyDot, 2);
                nGrid.Children.Add(dirtyDot);

                nb.Child = nGrid;

                RadioButton rb = new RadioButton
                {
                    GroupName = "SettingsMainNav",
                    Content = nb,
                    Template = BareTemplate(typeof(RadioButton)),
                    Cursor = Cursors.Hand,
                    Margin = new Thickness(0, 0, 0, DesignTokens.Space1),
                    FocusVisualStyle = null,
                    IsChecked = (i == _activeTab)
                };
                AutomationProperties.SetName(rb, titles[i]);
                rb.MouseEnter += delegate { if (_activeTab != idx) nb.Background = NavHoverBg; };
                rb.MouseLeave += delegate { if (_activeTab != idx) nb.Background = MediaBrushes.Transparent; };
                rb.GotKeyboardFocus += delegate { nb.BorderBrush = AccentBrush; };
                rb.LostKeyboardFocus += delegate { nb.BorderBrush = MediaBrushes.Transparent; };
                rb.Checked += delegate { if (_activeTab != idx) SelectTab(idx); };
                rb.PreviewKeyDown += delegate(object s, KeyEventArgs e)
                {
                    int target = -1;
                    if (e.Key == Key.Down) target = (idx + 1) % _navRadios.Length;
                    else if (e.Key == Key.Up) target = (idx + _navRadios.Length - 1) % _navRadios.Length;
                    if (target >= 0)
                    {
                        _navRadios[target].IsChecked = true;
                        _navRadios[target].Focus();
                        e.Handled = true;
                    }
                };

                _navRadios[i] = rb;
                _navButtons[i] = nb;
                _navLabels[i] = nl;
                _navIcons[i] = nIcon;
                _navDirtyDots[i] = dirtyDot;
                navStack.Children.Add(rb);
            }
            sideDock.Children.Add(navStack);
            sideBorder.Child = sideDock;
            Grid.SetColumn(sideBorder, 0);
            root.Children.Add(sideBorder);

            // Right area: fixed Header (64) + Appearance-only Target/Preview + On-Demand Footer (56) + scrollable Middle!
            DockPanel rightDock = new DockPanel { LastChildFill = true };

            Border topBar = new Border
            {
                Background = BgWindow,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                MinHeight = DesignTokens.RowLg,
                Padding = new Thickness(DesignTokens.Space6, DesignTokens.Space3, DesignTokens.Space6, DesignTokens.Space3)
            };
            StackPanel headSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _headerTitle = Txt("", DesignTokens.FontDisplay, TextPrimary, 1);
            _headerTitle.FontWeight = FontWeights.SemiBold;
            _headerSubTitle = Txt("", DesignTokens.FontCaption, TextSecondary, 1);
            _headerSubTitle.Margin = new Thickness(0, 2, 0, 0);
            headSp.Children.Add(_headerTitle);
            headSp.Children.Add(_headerSubTitle);
            topBar.Child = headSp;
            DockPanel.SetDock(topBar, Dock.Top);
            rightDock.Children.Add(topBar);

            // Appearance-only pinned top bar: Target selector + Live Draft Preview + Sub-tab switcher
            _previewStripBorder = BuildPinnedTargetAndPreviewStrip();
            _previewStripBorder.Visibility = (_activeTab == TabAppearance) ? Visibility.Visible : Visibility.Collapsed;
            DockPanel.SetDock(_previewStripBorder, Dock.Top);
            rightDock.Children.Add(_previewStripBorder);

            // On-demand bottom bar: Collapsed when dirty == 0, Visible ONLY when unapplied changes exist!
            _footerBar = BuildPinnedFooterBar();
            _footerBar.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(_footerBar, Dock.Bottom);
            rightDock.Children.Add(_footerBar);

            // Scrollable middle settings area ONLY (MaxWidth 760 left-aligned, 24px page padding)
            _contentHost = new StackPanel
            {
                MaxWidth = DesignTokens.ContentMaxWidth,
                MinWidth = 360,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(DesignTokens.Space6, DesignTokens.Space4, DesignTokens.Space6, DesignTokens.Space6)
            };
            _contentScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = _contentHost
            };
            rightDock.Children.Add(_contentScroll);

            Grid.SetColumn(rightDock, 1);
            root.Children.Add(rightDock);
            Content = root;
        }

        private Border BuildPinnedTargetAndPreviewStrip()
        {
            Border outerWrap = new Border
            {
                Background = BgWindow,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(22, 8, 22, 9)
            };
            StackPanel wrapSp = new StackPanel();

            // Row 1: Editing Target pills (left) + Wallpaper switcher (right)
            Grid ctrlRow = new Grid { Margin = new Thickness(0, 0, 0, 7) };
            ctrlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ctrlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            ctrlRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            TextBlock targetLbl = new TextBlock
            {
                Text = L.T("set_pinned_target_lbl"),
                FontSize = 11.2,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetColumn(targetLbl, 0);
            ctrlRow.Children.Add(targetLbl);

            _targetPillsWrap = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_targetPillsWrap, 1);
            ctrlRow.Children.Add(_targetPillsWrap);

            StackPanel wallBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            string[] wallModes = new string[] { "twilight", "light", "dark" };
            string[] wallLabels = new string[] { L.T("set_wall_twilight"), L.T("set_wall_light"), L.T("set_wall_dark") };
            _wallChips = new Border[wallModes.Length];
            _wallChipTexts = new TextBlock[wallModes.Length];
            for (int i = 0; i < wallModes.Length; i++)
            {
                string wm = wallModes[i];
                Border wb = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(7, 2.5, 7, 2.5),
                    Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    BorderThickness = new Thickness(1)
                };
                TextBlock wt = new TextBlock
                {
                    Text = wallLabels[i],
                    FontSize = 10.2,
                    FontFamily = UiFont
                };
                wb.Child = wt;
                wb.MouseLeftButtonUp += delegate
                {
                    _previewWallpaperMode = wm;
                    ApplyPreviewWallpaperBrush();
                    UpdateLivePreviewStrip(false);
                };
                _wallChips[i] = wb;
                _wallChipTexts[i] = wt;
                wallBar.Children.Add(wb);
            }
            Grid.SetColumn(wallBar, 2);
            ctrlRow.Children.Add(wallBar);
            wrapSp.Children.Add(ctrlRow);

            // Row 2: Live preview stage
            _previewStage = new Border
            {
                Height = 86,
                CornerRadius = new CornerRadius(11),
                BorderBrush = CreateFrozenBrush(65, 255, 255, 255),
                BorderThickness = new Thickness(1),
                ClipToBounds = true
            };
            Grid stageGrid = new Grid();

            stageGrid.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 170, Height = 112,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(56, -30, 0, 0),
                IsHitTestVisible = false,
                Fill = new RadialGradientBrush(MediaColor.FromArgb(105, 255, 214, 165), MediaColor.FromArgb(0, 255, 214, 165))
            });
            stageGrid.Children.Add(new System.Windows.Shapes.Ellipse
            {
                Width = 190, Height = 112,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 44, -34),
                IsHitTestVisible = false,
                Fill = new RadialGradientBrush(MediaColor.FromArgb(95, 126, 228, 255), MediaColor.FromArgb(0, 126, 228, 255))
            });

            StackPanel capRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(10, 5, 0, 0),
                IsHitTestVisible = false
            };
            _previewCaptionText = new TextBlock
            {
                Text = L.T("set_preview_label"),
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                Foreground = CreateFrozenBrush(225, 255, 255, 255),
                VerticalAlignment = VerticalAlignment.Center
            };
            capRow.Children.Add(_previewCaptionText);

            _previewDraftPillText = new TextBlock
            {
                Text = L.T("set_preview_draft_tag"),
                FontSize = 8.8,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                Foreground = CreateFrozenBrush(255, 92, 54, 4)
            };
            _previewDraftPill = new Border
            {
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(5, 0.5, 5, 1),
                Margin = new Thickness(6, 0, 0, 0),
                Background = CreateFrozenBrush(235, 255, 224, 146),
                Visibility = Visibility.Collapsed,
                Child = _previewDraftPillText
            };
            capRow.Children.Add(_previewDraftPill);
            stageGrid.Children.Add(capRow);

            _previewMetaText = new TextBlock
            {
                FontSize = 9.4,
                FontFamily = MonoFont,
                Foreground = CreateFrozenBrush(235, 255, 255, 255),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 5, 10, 0),
                IsHitTestVisible = false
            };
            stageGrid.Children.Add(_previewMetaText);

            Grid centerHost = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 0)
            };
            _previewFestL = new System.Windows.Controls.Image
            {
                Width = 22, Height = 22, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(-14, 0, 0, 0), Visibility = Visibility.Collapsed, IsHitTestVisible = false
            };
            _previewFestR = new System.Windows.Controls.Image
            {
                Width = 22, Height = 22, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, -14, 0), Visibility = Visibility.Collapsed, IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(_previewFestL, BitmapScalingMode.HighQuality);
            RenderOptions.SetBitmapScalingMode(_previewFestR, BitmapScalingMode.HighQuality);
            centerHost.Children.Add(_previewFestL);
            centerHost.Children.Add(_previewFestR);

            // Mini conveyor preview
            _previewDockBorder = new Border { Width = 368, Height = 48, CornerRadius = new CornerRadius(14), ClipToBounds = true };
            Grid dockLayers = new Grid();
            _previewLaceImg = new System.Windows.Controls.Image
            {
                Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            dockLayers.Children.Add(_previewLaceImg);
            _previewIconsRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            dockLayers.Children.Add(_previewIconsRow);
            _previewDockBorder.Child = dockLayers;
            centerHost.Children.Add(_previewDockBorder);

            // Mini FileBox card preview (shown when editing target is "filebox")
            _previewBoxCard = new Border
            {
                Width = 216,
                Height = 58,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 5, 10, 5),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            centerHost.Children.Add(_previewBoxCard);

            stageGrid.Children.Add(centerHost);
            _previewStage.Child = stageGrid;
            wrapSp.Children.Add(_previewStage);

            // Segmented Sub-Tab switcher inside Appearance: Widgets & Style | Themes & Store
            StackPanel subRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, DesignTokens.Space2, 0, 0)
            };
            string[] subNames = new string[] { L.T("set_subtab_widgets_style"), L.T("set_subtab_themes_store") };
            _subTabPills = new Border[2];
            _subTabLabels = new TextBlock[2];
            for (int si = 0; si < 2; si++)
            {
                int subIdx = si;
                Border spPill = new Border
                {
                    CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                    Padding = new Thickness(12, 5, 12, 5),
                    Margin = new Thickness(0, 0, DesignTokens.Space2, 0),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand
                };
                TextBlock spLbl = Txt(subNames[si], DesignTokens.FontBody, TextPrimary, 1);
                spPill.Child = spLbl;
                spPill.MouseLeftButtonUp += delegate { SelectAppearanceSubTab(subIdx); };
                _subTabPills[si] = spPill;
                _subTabLabels[si] = spLbl;
                subRow.Children.Add(spPill);
            }
            wrapSp.Children.Add(subRow);

            ApplyPreviewWallpaperBrush();
            UpdateSubTabVisuals();
            outerWrap.Child = wrapSp;
            return outerWrap;
        }

        private void ApplyPreviewWallpaperBrush()
        {
            if (_previewStage == null) return;
            LinearGradientBrush wall = new LinearGradientBrush
            {
                StartPoint = new System.Windows.Point(0, 0),
                EndPoint = new System.Windows.Point(1, 1)
            };
            bool isLightWall = string.Equals(_previewWallpaperMode, "light", StringComparison.OrdinalIgnoreCase);
            bool isDarkWall = string.Equals(_previewWallpaperMode, "dark", StringComparison.OrdinalIgnoreCase);
            if (isLightWall)
            {
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(220, 232, 248), 0.0));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(242, 232, 248), 0.48));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(214, 240, 238), 1.0));
            }
            else if (isDarkWall)
            {
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(16, 18, 28), 0.0));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(28, 24, 44), 0.52));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(18, 30, 46), 1.0));
            }
            else
            {
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(42, 46, 86), 0.0));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(96, 76, 148), 0.36));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(178, 124, 168), 0.68));
                wall.GradientStops.Add(new GradientStop(MediaColor.FromRgb(78, 136, 178), 1.0));
            }
            wall.Freeze();
            _previewStage.Background = wall;

            MediaBrush metaFg = isLightWall
                ? CreateFrozenBrush(215, 36, 30, 58)
                : CreateFrozenBrush(230, 255, 255, 255);
            if (_previewCaptionText != null) _previewCaptionText.Foreground = metaFg;
            if (_previewMetaText != null) _previewMetaText.Foreground = metaFg;

            string[] wallModes = new string[] { "twilight", "light", "dark" };
            if (_wallChips != null)
            {
                for (int i = 0; i < _wallChips.Length && i < wallModes.Length; i++)
                {
                    bool sel = string.Equals(_previewWallpaperMode, wallModes[i], StringComparison.OrdinalIgnoreCase);
                    _wallChips[i].Background = sel ? AccentSoftBg : BgCard;
                    _wallChips[i].BorderBrush = sel ? AccentBrush : BorderSubtle;
                    _wallChipTexts[i].Foreground = sel ? AccentBrush : TextSecondary;
                    _wallChipTexts[i].FontWeight = sel ? FontWeights.SemiBold : FontWeights.Normal;
                }
            }
        }

        private Border BuildPinnedFooterBar()
        {
            Border bar = new Border
            {
                Background = BgFooter,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(22, 10, 22, 10)
            };
            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _footerStatusPill = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 5, 10, 5),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Background = LiveChipBg,
                BorderBrush = LiveChipBorder
            };
            _footerStatusText = new TextBlock
            {
                FontSize = 11.4,
                FontFamily = UiFont,
                Foreground = LiveChipText,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _footerStatusPill.Child = _footerStatusText;
            Grid.SetColumn(_footerStatusPill, 0);
            g.Children.Add(_footerStatusPill);

            StackPanel btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };
            _revertBtn = CreateActionButton(L.T("set_btn_revert"), false, IconReset);
            _revertBtn.Margin = new Thickness(0, 0, 8, 0);
            _revertBtn.Click += delegate
            {
                FlushPendingSliderCommit();
                RevertAllChanges();
                Title = L.T("settings_title");
                if (_brandTitleText != null) _brandTitleText.Text = L.T("set_brand_title");
                if (_sideStatusText != null) _sideStatusText.Text = L.T("set_side_rule_hint");
                if (_previewCaptionText != null) _previewCaptionText.Text = L.T("set_preview_label");
                SetActionButtonLabel(_revertBtn, L.T("set_btn_revert"));
                SetActionButtonLabel(_applyBtn, L.T("set_btn_apply"));
                string[] navTitles = GetNavTitles();
                if (_navLabels != null)
                    for (int i = 0; i < _navLabels.Length && i < navTitles.Length; i++) _navLabels[i].Text = navTitles[i];
                UpdateNavVisuals();
                RebuildTargetPills();
                RebuildActivePage();
                RefreshDraftIndicators();
            };

            _applyBtn = CreateActionButton(L.T("set_btn_apply"), true, IconCheck);
            _applyBtn.Click += delegate
            {
                FlushPendingSliderCommit();
                ApplyAllChanges();
                RebuildTargetPills();
                RebuildActivePage();
                RefreshDraftIndicators();
            };

            btnRow.Children.Add(_revertBtn);
            btnRow.Children.Add(_applyBtn);
            Grid.SetColumn(btnRow, 1);
            g.Children.Add(btnRow);

            bar.Child = g;
            return bar;
        }

        private void RebuildTargetPills()
        {
            if (_targetPillsWrap == null || _host == null || _host.Config == null) return;
            _draft.SyncDockTopology(_host.Config);
            _targetPillsWrap.Children.Clear();

            List<string> labels = new List<string>();
            List<string> keys = new List<string>();
            List<bool> dirtyFlags = new List<bool>();

            labels.Add(L.T("set_app_target_global"));
            keys.Add("global");
            dirtyFlags.Add(_draft.IsGlobalDirty(_host.Config));

            List<DockSettings> docks = _host.Config.Docks ?? new List<DockSettings>();
            for (int i = 0; i < docks.Count; i++)
            {
                DockSettings dc = docks[i];
                if (dc == null) continue;
                DockVisualDraft dv = _draft.GetOrCreateDockDraft(dc);
                string baseName = string.IsNullOrEmpty(dc.Name) ? L.F("set_dock_fallback_name", i + 1) : dc.Name;
                labels.Add(dv.UseCustomStyle ? (baseName + " · " + L.T("set_tag_custom")) : baseName);
                keys.Add("dock:" + dc.Id);
                dirtyFlags.Add(_draft.IsDockDirty(dc));
            }

            labels.Add(!_draft.GlobalTheme.SyncAll
                ? (L.T("set_grp_box_title") + " · " + L.T("set_tag_custom"))
                : L.T("set_grp_box_title"));
            keys.Add("filebox");
            dirtyFlags.Add(!_draft.GlobalTheme.SyncAll && _draft.IsFileBoxDirty(_host.Config));

            bool keyExists = false;
            for (int i = 0; i < keys.Count; i++)
            {
                if (string.Equals(keys[i], _themeTargetKey, StringComparison.OrdinalIgnoreCase)) { keyExists = true; break; }
            }
            if (!keyExists) _themeTargetKey = "global";

            for (int i = 0; i < keys.Count; i++)
            {
                string tk = keys[i];
                bool sel = string.Equals(tk, _themeTargetKey, StringComparison.OrdinalIgnoreCase);
                bool isDirty = dirtyFlags[i];
                Border pill = new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(9, 3, 9, 3),
                    Margin = new Thickness(0, 0, 5, 2),
                    Cursor = Cursors.Hand,
                    Background = sel ? AccentBrush : BgCard,
                    BorderBrush = sel ? AccentBrush : (isDirty ? DraftChipBorder : BorderSubtle),
                    BorderThickness = new Thickness(1)
                };
                StackPanel pr = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                if (isDirty)
                {
                    pr.Children.Add(new Border
                    {
                        Width = 6, Height = 6, CornerRadius = new CornerRadius(3),
                        Background = sel ? OnAccentBrush : DraftChipText,
                        Margin = new Thickness(0, 0, 5, 0),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                }
                pr.Children.Add(Txt(labels[i], DesignTokens.FontCaption, sel ? OnAccentBrush : TextPrimary, 1));
                pill.Child = pr;
                pill.MouseLeftButtonUp += delegate
                {
                    // Switching editing target NEVER silently applies draft OR forces UseCustomStyle until user edits!
                    FlushPendingSliderCommit();
                    _themeTargetKey = tk;
                    if (tk.StartsWith("dock:", StringComparison.OrdinalIgnoreCase))
                    {
                        _selectedDockId = tk.Substring(5);
                    }
                    RebuildTargetPills();
                    RebuildActivePage();
                    RefreshDraftIndicators();
                };
                _targetPillsWrap.Children.Add(pill);
            }
        }

        private void RefreshDraftIndicators()
        {
            if (_host == null || _host.Config == null) return;
            int sysDirtyCount = _sysSnap.CountDirtyItems(_host.Config, _draftStartupEnabled);
            int dirty = _draft.CountDirtyItems(_host.Config) + sysDirtyCount;
            bool hasDirty = dirty > 0;
            bool appDirty = _draft.IsGlobalDirty(_host.Config)
                || (!_draft.GlobalTheme.SyncAll && _draft.IsFileBoxDirty(_host.Config))
                || _draft.OverwriteIndependentOnGlobalApply;
            if (!appDirty && _host.Config.Docks != null)
            {
                for (int i = 0; i < _host.Config.Docks.Count; i++)
                {
                    if (_draft.IsDockDirty(_host.Config.Docks[i])) { appDirty = true; break; }
                }
            }
            bool festDirty = _draft.IsFestivalDirty(_host.Config);

            if (_navDirtyDots != null && _navDirtyDots.Length >= 3)
            {
                bool langDirty = (_host != null && _host.Config != null)
                    && !string.Equals(_host.Config.Language ?? "", _sysSnap.Language ?? "", StringComparison.OrdinalIgnoreCase);
                _navDirtyDots[0].Visibility = (sysDirtyCount > 0) ? Visibility.Visible : Visibility.Collapsed;
                _navDirtyDots[1].Visibility = (appDirty || festDirty) ? Visibility.Visible : Visibility.Collapsed;
                _navDirtyDots[2].Visibility = langDirty ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_previewDraftPill != null)
            {
                _previewDraftPill.Visibility = hasDirty ? Visibility.Visible : Visibility.Collapsed;
            }
            // Group D2/D5: On-demand footer bar — hidden when clean to maximize scroll viewport!
            if (_footerBar != null)
            {
                _footerBar.Visibility = hasDirty ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_footerStatusPill != null && _footerStatusText != null)
            {
                if (hasDirty)
                {
                    _footerStatusPill.Background = DraftChipBg;
                    _footerStatusPill.BorderBrush = DraftChipBorder;
                    _footerStatusText.Foreground = DraftChipText;
                    _footerStatusText.Text = L.F("set_footer_dirty", dirty);
                }
                else
                {
                    _footerStatusPill.Background = LiveChipBg;
                    _footerStatusPill.BorderBrush = LiveChipBorder;
                    _footerStatusText.Foreground = LiveChipText;
                    _footerStatusText.Text = L.T("set_footer_clean");
                }
            }
            if (_revertBtn != null)
            {
                _revertBtn.IsEnabled = hasDirty;
                _revertBtn.Opacity = hasDirty ? 1.0 : 0.45;
            }
            if (_applyBtn != null)
            {
                _applyBtn.IsEnabled = hasDirty;
                _applyBtn.Opacity = hasDirty ? 1.0 : 0.48;
            }
        }

        private DockSettings GetEditingDockConfig()
        {
            if (!string.IsNullOrEmpty(_themeTargetKey) && _themeTargetKey.StartsWith("dock:", StringComparison.OrdinalIgnoreCase))
            {
                return FindLiveDockConfig(_themeTargetKey.Substring(5));
            }
            return null;
        }

        private ThemeSettings GetEditingThemeDraft()
        {
            if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase))
            {
                return _draft.GlobalTheme.SyncAll ? _draft.GlobalTheme : _draft.FileBoxTheme;
            }
            DockSettings dc = GetEditingDockConfig();
            if (dc != null)
            {
                DockVisualDraft dv = _draft.GetOrCreateDockDraft(dc);
                return dv.UseCustomStyle ? dv.LocalTheme : _draft.GlobalTheme;
            }
            return _draft.GlobalTheme;
        }

        private bool IsSingleDockMode()
        {
            return _host != null && _host.Config != null && _host.Config.Docks != null && _host.Config.Docks.Count == 1;
        }

        private void EnsureSingleDockFollowsGlobalDraft()
        {
            if (!IsSingleDockMode()) return;
            DockSettings onlyDock = _host.Config.Docks[0];
            if (onlyDock == null) return;
            DockVisualDraft dv = _draft.GetOrCreateDockDraft(onlyDock);
            dv.UseCustomStyle = false;
            dv.LocalTheme = _draft.GlobalTheme.Clone();
        }

        private void EnsureAllDocksFollowGlobalDraft()
        {
            if (_host == null || _host.Config == null || _host.Config.Docks == null) return;
            for (int i = 0; i < _host.Config.Docks.Count; i++)
            {
                DockSettings d = _host.Config.Docks[i];
                if (d == null) continue;
                DockVisualDraft dv = _draft.GetOrCreateDockDraft(d);
                dv.UseCustomStyle = false;
                dv.LocalTheme = _draft.GlobalTheme.Clone();
            }
        }

        private void MutateEditingThemeDraft(Action<ThemeSettings> mutator, bool fastDraft, bool rebuildPage)
        {
            if (mutator == null) return;
            DockSettings dc = GetEditingDockConfig();
            if (dc != null)
            {
                DockVisualDraft dv = _draft.GetOrCreateDockDraft(dc);
                if (IsSingleDockMode())
                {
                    // Single Conveyor editing: keep UseCustomStyle=false so Festival & Theme Store decorations stay active,
                    // while detaching FileBox via SyncAll=false so FileBox preserves its own appearance!
                    if (_draft.GlobalTheme.SyncAll)
                    {
                        _draft.FileBoxTheme = _draft.GlobalTheme.Clone();
                        _draft.GlobalTheme.SyncAll = false;
                    }
                    if (dv.UseCustomStyle && dv.LocalTheme != null)
                    {
                        bool keepTb = _draft.GlobalTheme.SyncTaskbar;
                        _draft.GlobalTheme = dv.LocalTheme.Clone();
                        _draft.GlobalTheme.SyncAll = false;
                        _draft.GlobalTheme.SyncTaskbar = keepTb;
                    }
                    mutator(_draft.GlobalTheme);
                    dv.UseCustomStyle = false;
                    dv.LocalTheme = _draft.GlobalTheme.Clone();
                }
                else
                {
                    if (!dv.UseCustomStyle)
                    {
                        dv.UseCustomStyle = true;
                        dv.LocalTheme = _draft.GlobalTheme.Clone();
                    }
                    mutator(dv.LocalTheme);
                }
            }
            else if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase))
            {
                if (_draft.GlobalTheme.SyncAll)
                {
                    _draft.GlobalTheme.SyncAll = false;
                    _draft.FileBoxTheme = _draft.GlobalTheme.Clone();
                }
                mutator(_draft.FileBoxTheme);
            }
            else
            {
                mutator(_draft.GlobalTheme);
                if (_draft.GlobalTheme.SyncAll)
                {
                    _draft.FileBoxTheme = _draft.GlobalTheme.Clone();
                }
                EnsureSingleDockFollowsGlobalDraft();
            }
            UpdateLivePreviewStrip(fastDraft);
            PushLiveDesktopPreview(fastDraft);
            if (!fastDraft)
            {
                RebuildTargetPills();
            }
            RefreshDraftIndicators();
            if (rebuildPage)
            {
                RebuildActivePage();
            }
        }

        private void UpdateLivePreviewStrip(bool fastDraft)
        {
            if (_previewDockBorder == null || _previewIconsRow == null || _host == null || _host.Config == null) return;
            try
            {
                bool isFileBoxTarget = string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase);
                DockSettings dc = GetEditingDockConfig() ?? GetSelectedDockCfg() ?? _host.Config.Dock;
                DockVisualDraft dv = (dc != null) ? _draft.GetOrCreateDockDraft(dc) : null;
                ThemeSettings active = GetEditingThemeDraft();
                bool followsFest = isFileBoxTarget ? _draft.GlobalTheme.SyncAll : (dv == null || !dv.UseCustomStyle);

                // Resolve strictly against DRAFT FestivalSettings (never mutates global FestivalEngine.ActiveSettings!)
                ResolvedGlassStyle style = ThemeEngine.Resolve(active, followsFest, _draft.Festival);
                int opPct = ThemeEngine.GetEffectiveOpacityPercent(active);
                bool isLiquid = ThemeEngine.IsLiquidMaterial(active);
                bool isFeather = string.Equals(active.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
                bool isSideless = ThemeEngine.IsSidelessBorder(active);
                bool isLace = ThemeEngine.IsLaceBorder(active);

                string fKeyPreview = followsFest ? (FestivalEngine.ResolveActiveFestivalKey(_draft.Festival) ?? "none") : "none";
                bool isStarryPrev = StarryThemeRenderer.IsStarryKey(fKeyPreview);
                bool starryDayPrev = isStarryPrev && StarryThemeRenderer.ResolveIsDay(_draft.Festival, DateTime.Now);

                if (isFileBoxTarget && _previewBoxCard != null)
                {
                    _previewDockBorder.Visibility = Visibility.Collapsed;
                    _previewBoxCard.Visibility = Visibility.Visible;
                    _previewBoxCard.Width = 228;
                    _previewBoxCard.Height = 58;
                    _previewBoxCard.CornerRadius = new CornerRadius(starryDayPrev ? 0 : 10);
                    _previewBoxCard.Clip = starryDayPrev ? StarryThemeRenderer.CreateAstrolabeFrameGeometry(0, 0, 228, 58, 7.0) : null;

                    if (isLiquid)
                    {
                        _previewBoxCard.BorderThickness = new Thickness(0);
                        _previewBoxCard.Background = ThemeEngine.BuildLiquidGlassBrush(
                            228, 58, 10, style.R, style.G, style.B, opPct,
                            active.BorderMode, active.FeatherBlend, active.BorderCustomHex, fastDraft);
                    }
                    else
                    {
                        _previewBoxCard.BorderThickness = style.OuterBorderThickness;
                        _previewBoxCard.BorderBrush = style.OuterBorderBrush;
                        _previewBoxCard.Background = style.OuterBackground;
                    }

                    StackPanel bsp = new StackPanel();
                    TextBlock bh = new TextBlock
                    {
                        Text = L.T("set_grp_box_title"),
                        FontSize = 9.2,
                        FontWeight = FontWeights.SemiBold,
                        FontFamily = UiFont,
                        Foreground = style.PrimaryTextBrush,
                        Margin = new Thickness(0, 0, 0, 4)
                    };
                    bsp.Children.Add(bh);
                    StackPanel tilesRow = new StackPanel { Orientation = Orientation.Horizontal };
                    MediaColor[] bCols = new MediaColor[]
                    {
                        MediaColor.FromRgb(242, 186, 84),
                        MediaColor.FromRgb(94, 166, 255),
                        MediaColor.FromRgb(236, 114, 134),
                        MediaColor.FromRgb(86, 206, 152),
                        MediaColor.FromRgb(176, 136, 252)
                    };
                    for (int i = 0; i < bCols.Length; i++)
                    {
                        tilesRow.Children.Add(new Border
                        {
                            Width = 28,
                            Height = 24,
                            CornerRadius = new CornerRadius(5),
                            Margin = new Thickness(0, 0, 7, 0),
                            Background = CreateFrozenBrush(215, bCols[i].R, bCols[i].G, bCols[i].B),
                            BorderBrush = CreateFrozenBrush(110, 255, 255, 255),
                            BorderThickness = new Thickness(0.6)
                        });
                    }
                    bsp.Children.Add(tilesRow);
                    _previewBoxCard.Child = bsp;
                }
                else
                {
                    if (_previewBoxCard != null) _previewBoxCard.Visibility = Visibility.Collapsed;
                    _previewDockBorder.Visibility = Visibility.Visible;

                    bool hideNames = (dc != null && dc.HideAppNames);
                    bool showRefl = (dv != null && dv.WaterReflection);
                    double realH = hideNames ? (showRefl ? 94.0 : 74.0) : (showRefl ? 110.0 : 92.0);
                    double pw = hideNames ? 344.0 : 386.0;
                    double ph = hideNames ? (showRefl ? 50.0 : 42.0) : (showRefl ? 56.0 : 49.0);
                    double realR = (dv != null) ? Math.Max(0.0, Math.Min(realH * 0.5, dv.CornerRadius)) : 23.0;
                    double pr = isSideless ? 0.0 : Math.Min(ph * 0.5, realR * (ph / Math.Max(1.0, realH)));

                    _previewDockBorder.Width = pw;
                    _previewDockBorder.Height = ph;
                    _previewDockBorder.CornerRadius = new CornerRadius(starryDayPrev ? 0 : pr);

                    if (starryDayPrev)
                    {
                        _previewDockBorder.Clip = StarryThemeRenderer.CreateAstrolabeFrameGeometry(0, 0, pw, ph, 8.5);
                    }
                    else if (!isSideless && pr > 0.5)
                    {
                        RectangleGeometry clip = new RectangleGeometry(new Rect(0, 0, pw, ph), pr, pr);
                        clip.Freeze();
                        _previewDockBorder.Clip = clip;
                    }
                    else
                    {
                        _previewDockBorder.Clip = null;
                    }

                    if (isLiquid)
                    {
                        _previewDockBorder.BorderThickness = new Thickness(0);
                        _previewDockBorder.BorderBrush = MediaBrushes.Transparent;
                        _previewDockBorder.Background = ThemeEngine.BuildLiquidGlassBrush(
                            pw, ph, pr, style.R, style.G, style.B, opPct,
                            active.BorderMode, active.FeatherBlend, active.BorderCustomHex, fastDraft);
                    }
                    else if (isSideless)
                    {
                        _previewDockBorder.BorderThickness = new Thickness(0);
                        _previewDockBorder.BorderBrush = MediaBrushes.Transparent;
                        _previewDockBorder.Background = ThemeEngine.BuildSidelessFrostedBrush(
                            pw, ph, style.R, style.G, style.B, opPct, active.FeatherBlend, style.IsDarkBackground, fastDraft);
                    }
                    else if (isFeather)
                    {
                        _previewDockBorder.BorderThickness = new Thickness(0);
                        _previewDockBorder.BorderBrush = MediaBrushes.Transparent;
                        _previewDockBorder.Background = ThemeEngine.BuildFeatheredGlassBrush(
                            pw, ph, pr, style.R, style.G, style.B, opPct, active.FeatherBlend, fastDraft);
                    }
                    else
                    {
                        _previewDockBorder.BorderThickness = style.OuterBorderThickness;
                        _previewDockBorder.BorderBrush = style.OuterBorderBrush;
                        _previewDockBorder.Background = style.OuterBackground;
                    }

                    if (_previewLaceImg != null)
                    {
                        if (isStarryPrev)
                        {
                            _previewLaceImg.Source = StarryThemeRenderer.BuildInnerStarryBorderDrawing(pw, ph, pr, starryDayPrev, false);
                            _previewLaceImg.Visibility = Visibility.Visible;
                        }
                        else if (isLace)
                        {
                            MediaColor lc = ThemeEngine.ResolveLaceColor(active, style, followsFest, _draft.Festival);
                            _previewLaceImg.Source = ThemeEngine.BuildLaceBorderDrawing(
                                pw, ph, pr, active.BorderLaceStyle, lc, style.IsDarkBackground, opPct);
                            _previewLaceImg.Visibility = Visibility.Visible;
                        }
                        else
                        {
                            _previewLaceImg.Visibility = Visibility.Collapsed;
                            _previewLaceImg.Source = null;
                        }
                    }

                    _previewIconsRow.Children.Clear();
                    double iconSz = hideNames ? 24.0 : 20.0;
                    double gapX = hideNames ? 11.0 : 15.0;

                    Border miniNine = new Border
                    {
                        Width = iconSz, Height = iconSz,
                        CornerRadius = new CornerRadius(iconSz * 0.28),
                        Background = style.ButtonRestBgBrush,
                        BorderBrush = style.ButtonRestBorderBrush,
                        BorderThickness = new Thickness(0.8)
                    };
                    Grid ng = new Grid { Width = 10, Height = 10, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    for (int r = 0; r < 3; r++)
                        for (int c = 0; c < 3; c++)
                            ng.Children.Add(new Border
                            {
                                Width = 2.2, Height = 2.2, CornerRadius = new CornerRadius(0.8),
                                Background = style.PrimaryTextBrush,
                                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                                Margin = new Thickness(c * 3.8, r * 3.8, 0, 0)
                            });
                    miniNine.Child = ng;
                    _previewIconsRow.Children.Add(WrapMiniSlot(miniNine, iconSz, 0, hideNames, showRefl, style.PrimaryTextBrush, MediaColor.FromArgb(145, 255, 255, 255)));

                    _previewIconsRow.Children.Add(new Border
                    {
                        Width = 0.9, Height = Math.Max(14, ph - 16),
                        Margin = new Thickness(8, 0, 8, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Background = CreateFrozenBrush(95, 255, 255, 255)
                    });

                    ConveyorWindow srcWin = (dc != null) ? _host.FindDockById(dc.Id) : null;
                    bool usedRealIcons = false;
                    if (_previewUseMyLayout && srcWin != null && dc != null && dc.Items != null && dc.Items.Count > 0)
                    {
                        int count = Math.Min(6, dc.Items.Count);
                        for (int i = 0; i < count; i++)
                        {
                            DockItemConfig it = dc.Items[i];
                            BitmapSource bmp = srcWin.GetCachedIconPublic(it.Path);
                            if (bmp == null) continue;
                            usedRealIcons = true;
                            System.Windows.Controls.Image im = new System.Windows.Controls.Image
                            {
                                Width = iconSz, Height = iconSz, Source = bmp, Stretch = Stretch.Uniform
                            };
                            RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                            Border wrap = new Border { Width = iconSz, Height = iconSz, Child = im };
                            _previewIconsRow.Children.Add(WrapMiniSlot(wrap, iconSz, (i == count - 1) ? 0 : gapX, hideNames, showRefl, style.PrimaryTextBrush, MediaColor.FromRgb(180, 196, 255)));
                        }
                    }

                    if (!usedRealIcons)
                    {
                        MediaColor[] cols = new MediaColor[]
                        {
                            MediaColor.FromRgb(78, 158, 255),
                            MediaColor.FromRgb(255, 118, 146),
                            MediaColor.FromRgb(82, 212, 154),
                            MediaColor.FromRgb(255, 190, 76),
                            MediaColor.FromRgb(166, 124, 255),
                            MediaColor.FromRgb(72, 212, 226)
                        };
                        for (int i = 0; i < cols.Length; i++)
                        {
                            MediaColor c = cols[i];
                            Border tile = new Border
                            {
                                Width = iconSz, Height = iconSz,
                                CornerRadius = new CornerRadius(iconSz * 0.28),
                                Background = CreateFrozenBrush(245, c.R, c.G, c.B),
                                BorderBrush = CreateFrozenBrush(95, 255, 255, 255),
                                BorderThickness = new Thickness(0.7)
                            };
                            _previewIconsRow.Children.Add(WrapMiniSlot(tile, iconSz, (i == cols.Length - 1) ? 0 : gapX, hideNames, showRefl, style.PrimaryTextBrush, c));
                        }
                    }
                }

                // Side festival emblems strictly from draft FestivalSettings
                bool hasFest = !string.Equals(fKeyPreview, "none", StringComparison.OrdinalIgnoreCase);
                if (hasFest)
                {
                    if (isStarryPrev)
                    {
                        _previewFestL.Source = StarryThemeRenderer.GetMiniEmblem(starryDayPrev, false);
                        _previewFestR.Source = StarryThemeRenderer.GetMiniEmblem(starryDayPrev, true);
                    }
                    else
                    {
                        string r1 = FestivalEasterEggBurst.GetPrimaryEmblemResource(fKeyPreview, false);
                        string r2 = FestivalEasterEggBurst.GetPrimaryEmblemResource(fKeyPreview, true);
                        _previewFestL.Source = string.IsNullOrEmpty(r1) ? null : NaiwaAudioPlayer.LoadEmbeddedSprite(r1);
                        _previewFestR.Source = string.IsNullOrEmpty(r2) ? null : NaiwaAudioPlayer.LoadEmbeddedSprite(r2);
                    }
                    _previewFestL.Visibility = (_previewFestL.Source != null) ? Visibility.Visible : Visibility.Collapsed;
                    _previewFestR.Visibility = (_previewFestR.Source != null) ? Visibility.Visible : Visibility.Collapsed;
                }
                else
                {
                    _previewFestL.Visibility = Visibility.Collapsed;
                    _previewFestR.Visibility = Visibility.Collapsed;
                }

                string matTxt = isLiquid ? L.T("mat_liquid") : L.T("mat_frosted");
                int parenIdx = matTxt.IndexOf('（');
                if (parenIdx < 0) parenIdx = matTxt.IndexOf('(');
                if (parenIdx > 0) matTxt = matTxt.Substring(0, parenIdx).Trim();
                string sysTag = active.FollowSystemTheme ? (" · " + L.T("set_tag_follow_sys")) : "";
                if (isFileBoxTarget)
                {
                    _previewMetaText.Text = string.Format("{0} · {1}%{2}", matTxt, opPct, sysTag);
                }
                else
                {
                    double showR = (dv != null) ? dv.CornerRadius : 23.0;
                    string reflTxt = (dv != null && dv.WaterReflection) ? (" · " + L.T("set_preview_refl_on")) : "";
                    _previewMetaText.Text = string.Format("{0} · {1}% · {2}{3}{4}",
                        matTxt, opPct, L.F("set_preview_radius", (int)Math.Round(showR)), reflTxt, sysTag);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
        }

        private static StackPanel WrapMiniSlot(Border tile, double iconSz, double rightMargin, bool hideNames, bool showRefl, MediaBrush textBrush, MediaColor reflCol)
        {
            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, rightMargin, 0)
            };
            sp.Children.Add(tile);
            if (showRefl)
            {
                LinearGradientBrush rf = new LinearGradientBrush(
                    MediaColor.FromArgb(135, reflCol.R, reflCol.G, reflCol.B),
                    MediaColor.FromArgb(0, reflCol.R, reflCol.G, reflCol.B),
                    90);
                rf.Freeze();
                sp.Children.Add(new Border
                {
                    Width = iconSz, Height = 6.5,
                    CornerRadius = new CornerRadius(2.5),
                    Margin = new Thickness(0, 0.5, 0, 0),
                    Background = rf
                });
            }
            if (!hideNames)
            {
                sp.Children.Add(new Border
                {
                    Width = iconSz * 0.85, Height = 2.8,
                    CornerRadius = new CornerRadius(1.4),
                    Margin = new Thickness(0, 2.8, 0, 0),
                    Opacity = 0.78,
                    Background = textBrush
                });
            }
            return sp;
        }

        private void UpdateNavVisuals()
        {
            string[] titles = GetNavTitles();
            string[] subs = GetNavSubtitles();
            for (int i = 0; i < _navButtons.Length; i++)
            {
                bool active = (i == _activeTab);
                _navButtons[i].Background = active ? AccentBrush : MediaBrushes.Transparent;
                _navLabels[i].Foreground = active ? OnAccentBrush : TextPrimary;
                _navLabels[i].FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
                if (_navIcons != null && i < _navIcons.Length && _navIcons[i] != null)
                {
                    _navIcons[i].Stroke = active ? OnAccentBrush : TextSecondary;
                }
                if (_navRadios != null && i < _navRadios.Length && _navRadios[i] != null && _navRadios[i].IsChecked != active)
                {
                    _navRadios[i].IsChecked = active;
                }
            }
            if (_headerTitle != null && _activeTab >= 0 && _activeTab < titles.Length)
            {
                _headerTitle.Text = titles[_activeTab];
            }
            if (_headerSubTitle != null && _activeTab >= 0 && _activeTab < subs.Length)
            {
                _headerSubTitle.Text = subs[_activeTab];
            }
        }

        private void UpdateSubTabVisuals()
        {
            if (_subTabPills == null || _subTabLabels == null) return;
            for (int i = 0; i < _subTabPills.Length; i++)
            {
                bool sel = (i == _appearanceSubTab);
                _subTabPills[i].Background = sel ? AccentBrush : BgCard;
                _subTabPills[i].BorderBrush = sel ? AccentBrush : BorderSubtle;
                _subTabLabels[i].Foreground = sel ? OnAccentBrush : TextPrimary;
            }
        }

        private void UpdateResponsiveGrids()
        {
            if (_perfTierGrid != null)
            {
                double avail = (_contentScroll != null && _contentScroll.ActualWidth > 100) ? _contentScroll.ActualWidth : (ActualWidth - DesignTokens.SidebarWidth);
                _perfTierGrid.Columns = (avail < 660.0) ? 2 : 4;
            }
        }

        private void RebuildActivePage()
        {
            RebuildActivePage(true);
        }

        private void RebuildActivePage(bool preserveScroll)
        {
            if (_contentHost == null) return;
            double savedOffset = (preserveScroll && _contentScroll != null) ? _contentScroll.VerticalOffset : 0.0;
            FlushPendingSliderCommit();
            _updMetaText = null;
            _updStatusText = null;
            _updCheckBtn = null;
            _perfRuntimeBanner = null;
            _perfRuntimeText = null;
            _perfRuntimeActionBtn = null;
            _perfTierGrid = null;
            _contentHost.Children.Clear();

            if (_activeTab == TabSystem) BuildSystemAndSettingsPage();
            else if (_activeTab == TabAppearance)
            {
                if (_appearanceSubTab == 1) BuildThemesAndStorePage();
                else BuildAppearancePage();
            }
            else BuildLanguagePage();

            UpdateLivePreviewStrip(false);
            UpdateResponsiveGrids();
            if (preserveScroll && savedOffset > 0.5 && _contentScroll != null)
            {
                double target = savedOffset;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    try { _contentScroll.ScrollToVerticalOffset(target); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
                }), DispatcherPriority.Loaded);
            }
        }

        // ==================== TAB 0: SYSTEM (8 CRISP CARDS, <=7 ROWS EACH) ====================
        private void BuildSystemAndSettingsPage()
        {
            GlassDeskConfig cfg = _host.Config;
            if (cfg.Performance == null) cfg.Performance = PerformanceSettings.CreateDefault();
            if (cfg.Update == null) cfg.Update = UpdateSettings.CreateDefault();
            ConveyorWindow dockWin = GetSelectedDockWin();
            DockSettings primaryDock = (cfg.Docks != null && cfg.Docks.Count > 0) ? cfg.Docks[0] : cfg.Dock;

            // Card 1: Startup & Background
            StackPanel startupCard = AddCard(L.T("set_card_startup"));
            AddToggleRow(startupCard,
                L.T("set_gen_startup_title") + " · " + L.T("set_apply_effect_hint"),
                L.T("set_gen_startup_desc"),
                _draftStartupEnabled,
                delegate(bool v)
                {
                    _draftStartupEnabled = v;
                    RefreshDraftIndicators();
                });
            AddToggleRow(startupCard, L.T("setup_s3_expand_title"), L.T("setup_s3_expand_desc"), cfg.StartExpandedOnBoot, delegate(bool v)
            {
                RunSystemLivePreview(delegate { cfg.StartExpandedOnBoot = v; });
            });
            ToggleButton autoCollectTb = AddToggleRow(startupCard,
                L.T("set_dock_autocollect_title"),
                L.T("set_dock_autocollect_desc"),
                primaryDock != null && primaryDock.AutoCollectAndRestoreDesktop,
                delegate(bool v)
                {
                    if (primaryDock == null) return;
                    RunSystemLivePreview(delegate
                    {
                        primaryDock.AutoCollectAndRestoreDesktop = v;
                        if (cfg.Dock != null) cfg.Dock.AutoCollectAndRestoreDesktop = v;
                        _host.SyncWatchdogState();
                    });
                });
            ToggleButton watchdogTb = AddToggleRow(startupCard,
                L.T("watchdog_title"),
                L.T("watchdog_desc"),
                primaryDock != null && primaryDock.WatchdogRestoreOnKill,
                delegate(bool v)
                {
                    if (primaryDock == null) return;
                    RunSystemLivePreview(delegate
                    {
                        primaryDock.WatchdogRestoreOnKill = v;
                        if (cfg.Dock != null) cfg.Dock.WatchdogRestoreOnKill = v;
                        _host.SyncWatchdogState();
                    });
                });
            if (primaryDock == null)
            {
                autoCollectTb.IsEnabled = false;
                watchdogTb.IsEnabled = false;
            }

            // Card 1.5: Desktop Widgets (Independent switches & visual style controls for Neon Music Visualizer & Glass Clock!)
            if (cfg.MusicWidget == null) cfg.MusicWidget = MusicWidgetSettings.CreateDefault();
            if (cfg.ClockWidget == null) cfg.ClockWidget = ClockWidgetSettings.CreateDefault();
            StackPanel widgetsCard = AddCard(L.T("set_card_widgets"), L.T("set_card_widgets_sub"), true);

            AddToggleRow(widgetsCard,
                L.T("set_music_enable_title"),
                L.T("set_music_enable_desc"),
                cfg.MusicWidget.Enabled,
                delegate(bool v)
                {
                    _inInternalLivePreview = true;
                    try { _host.SetMusicWidgetEnabled(v); }
                    finally { _inInternalLivePreview = false; }
                    RebuildActivePage(true);
                });
            if (cfg.MusicWidget.Enabled)
            {
                string[] mModes = new string[] { "bars", "wave", "ring" };
                int curMIdx = (cfg.MusicWidget.VisualMode == "wave") ? 1 : ((cfg.MusicWidget.VisualMode == "ring") ? 2 : 0);
                AddPillGroupRow(widgetsCard, L.T("music_menu_mode"),
                    new string[] { L.T("music_mode_bars"), L.T("music_mode_wave"), L.T("music_mode_ring") },
                    curMIdx, delegate(int idx)
                {
                    _inInternalLivePreview = true;
                    try { if (_host.MusicWin != null) _host.MusicWin.SetVisualMode(mModes[Math.Max(0, Math.Min(2, idx))]); }
                    finally { _inInternalLivePreview = false; }
                });

                string[] mCols = new string[] { "auto", "cyber", "btth", "aurora" };
                int curCIdx = 0;
                for (int i = 0; i < mCols.Length; i++) if (string.Equals(cfg.MusicWidget.ColorScheme, mCols[i], StringComparison.OrdinalIgnoreCase)) curCIdx = i;
                AddPillGroupRow(widgetsCard, L.T("music_menu_color"),
                    new string[] { L.T("music_color_auto"), L.T("music_color_cyber"), L.T("music_color_btth"), L.T("music_color_aurora") },
                    curCIdx, delegate(int idx)
                {
                    _inInternalLivePreview = true;
                    try { if (_host.MusicWin != null) _host.MusicWin.SetColorScheme(mCols[Math.Max(0, Math.Min(3, idx))]); }
                    finally { _inInternalLivePreview = false; }
                });
            }

            AddToggleRow(widgetsCard,
                L.T("set_clock_enable_title"),
                L.T("set_clock_enable_desc"),
                cfg.ClockWidget.Enabled,
                delegate(bool v)
                {
                    _inInternalLivePreview = true;
                    try { _host.SetClockWidgetEnabled(v); }
                    finally { _inInternalLivePreview = false; }
                    RebuildActivePage(true);
                });
            if (cfg.ClockWidget.Enabled)
            {
                string[] cStyles = new string[] { "glass", "neon", "minimal" };
                int curSIdx = (cfg.ClockWidget.Style == "neon") ? 1 : ((cfg.ClockWidget.Style == "minimal") ? 2 : 0);
                AddPillGroupRow(widgetsCard, L.T("clock_menu_style"),
                    new string[] { L.T("clock_style_glass"), L.T("clock_style_neon"), L.T("clock_style_minimal") },
                    curSIdx, delegate(int idx)
                {
                    _inInternalLivePreview = true;
                    try { if (_host.ClockWin != null) _host.ClockWin.SetStyle(cStyles[Math.Max(0, Math.Min(2, idx))]); }
                    finally { _inInternalLivePreview = false; }
                });
                AddToggleRow(widgetsCard, L.T("clock_opt_24h"), L.T("clock_opt_24h_desc"), cfg.ClockWidget.Use24Hour, delegate(bool v)
                {
                    cfg.ClockWidget.Use24Hour = v;
                    if (_host.ClockWin != null) _host.ClockWin.ApplyLanguage();
                    AppDataStore.Save(cfg);
                });
                AddToggleRow(widgetsCard, L.T("clock_opt_seconds"), L.T("clock_opt_seconds_desc"), cfg.ClockWidget.ShowSeconds, delegate(bool v)
                {
                    cfg.ClockWidget.ShowSeconds = v;
                    if (_host.ClockWin != null) _host.ClockWin.ApplyLanguage();
                    AppDataStore.Save(cfg);
                });
                AddToggleRow(widgetsCard, L.T("clock_opt_lunar"), L.T("clock_opt_lunar_desc"), cfg.ClockWidget.ShowLunar, delegate(bool v)
                {
                    cfg.ClockWidget.ShowLunar = v;
                    if (_host.ClockWin != null) _host.ClockWin.ApplyLanguage();
                    AppDataStore.Save(cfg);
                });
            }

            // AI Quota Monitor Widget (Claude / Gemini / ChatGPT 5h & 7d rolling quota + reset countdown)
            if (cfg.AiQuotaWidget == null) cfg.AiQuotaWidget = AiQuotaWidgetSettings.CreateDefault();
            AddToggleRow(widgetsCard,
                L.T("set_aiq_enable_title"),
                L.T("set_aiq_enable_desc"),
                cfg.AiQuotaWidget.Enabled,
                delegate(bool v)
                {
                    _inInternalLivePreview = true;
                    try { _host.SetAiQuotaWidgetEnabled(v); }
                    finally { _inInternalLivePreview = false; }
                    RebuildActivePage(true);
                });
            if (cfg.AiQuotaWidget.Enabled)
            {
                AddToggleRow(widgetsCard, L.T("set_aiq_autocli_title"), L.T("set_aiq_autocli_desc"), cfg.AiQuotaWidget.AutoSyncLocalCli, delegate(bool v)
                {
                    cfg.AiQuotaWidget.AutoSyncLocalCli = v;
                    AppDataStore.Save(cfg);
                    if (v && _host.AiQuotaWin != null) _host.AiQuotaWin.TriggerPollNow();
                });
                int[] pollOpts = new int[] { 1, 3, 5, 15 };
                int pollIdx = 1;
                for (int pi = 0; pi < pollOpts.Length; pi++) if (cfg.AiQuotaWidget.RefreshIntervalMinutes == pollOpts[pi]) pollIdx = pi;
                AddPillGroupRow(widgetsCard, L.T("set_aiq_poll_label"),
                    new string[] { "1m", "3m", "5m", "15m" },
                    pollIdx, delegate(int idx)
                {
                    cfg.AiQuotaWidget.RefreshIntervalMinutes = pollOpts[Math.Max(0, Math.Min(3, idx))];
                    AppDataStore.Save(cfg);
                });
                AddToggleRow(widgetsCard, L.T("aiq_menu_compact"), L.T("set_aiq_compact_desc"), cfg.AiQuotaWidget.CompactMode, delegate(bool v)
                {
                    _inInternalLivePreview = true;
                    try { if (_host.AiQuotaWin != null) _host.AiQuotaWin.SetCompactMode(v); }
                    finally { _inInternalLivePreview = false; }
                });
                int curDispIdx = (AiQuotaWidgetSettings.NormalizeDisplayMode(cfg.AiQuotaWidget.DisplayMode) == "tabs") ? 1 : 0;
                AddPillGroupRow(widgetsCard, L.T("aiq_menu_display_mode"),
                    new string[] { L.T("aiq_mode_all"), L.T("aiq_mode_tabs") },
                    curDispIdx, delegate(int idx)
                {
                    _inInternalLivePreview = true;
                    try { if (_host.AiQuotaWin != null) _host.AiQuotaWin.SetDisplayMode(idx == 1 ? "tabs" : "all"); }
                    finally { _inInternalLivePreview = false; }
                });
                AddActionRow(widgetsCard, L.T("aiq_menu_accounts"), L.T("set_aiq_mgr_desc"), L.T("aiq_btn_accounts"), true, false, IconTarget, delegate
                {
                    if (_host.AiQuotaWin != null) _host.AiQuotaWin.OpenAccountManagerDialog("");
                });
            }

            // Card 2: Performance (4-Tier RadioButton Presets + Fixed-Width Mono FPS)
            PerformanceSettings perf = cfg.Performance;
            StackPanel perfCard = AddCard(L.T("set_grp_perf_title"), null, true);

            _perfRuntimeBanner = new Border
            {
                Background = WarnBannerBg,
                BorderBrush = WarnBannerBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                Padding = new Thickness(DesignTokens.Space3, DesignTokens.Space2, DesignTokens.Space3, DesignTokens.Space2),
                Margin = new Thickness(0, 0, 0, DesignTokens.Space3),
                Visibility = Visibility.Collapsed
            };
            Grid bannerGrid = new Grid();
            bannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bannerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _perfRuntimeText = Txt("", DesignTokens.FontCaption, WarnBannerText, 3);
            _perfRuntimeText.VerticalAlignment = VerticalAlignment.Center;
            _perfRuntimeText.Margin = new Thickness(0, 0, DesignTokens.Space3, 0);
            Grid.SetColumn(_perfRuntimeText, 0);
            bannerGrid.Children.Add(_perfRuntimeText);
            _perfRuntimeActionBtn = CreateActionButton("", false, null);
            _perfRuntimeActionBtn.Padding = new Thickness(12, 4, 12, 4);
            _perfRuntimeActionBtn.VerticalAlignment = VerticalAlignment.Center;
            _perfRuntimeActionBtn.Click += delegate
            {
                RenderPerformance.SetBatteryLowPowerBypassedForSession(RenderPerformance.IsTemporaryBatteryLowPowerActive);
                UpdatePerfRuntimeBanner();
            };
            Grid.SetColumn(_perfRuntimeActionBtn, 1);
            bannerGrid.Children.Add(_perfRuntimeActionBtn);
            _perfRuntimeBanner.Child = bannerGrid;
            perfCard.Children.Add(_perfRuntimeBanner);
            UpdatePerfRuntimeBanner();

            string curPreset = RenderPerformance.NormalizePreset(perf.Preset);
            if (string.IsNullOrEmpty(curPreset))
                curPreset = RenderPerformance.InferPresetFromLegacy(perf.TargetFps, perf.SmoothMode);
            bool isCustomPreset = string.Equals(curPreset, RenderPerformance.TierCustom, StringComparison.OrdinalIgnoreCase);

            _perfTierGrid = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, 0, DesignTokens.Space3) };
            KeyboardNavigation.SetTabNavigation(_perfTierGrid, KeyboardNavigationMode.Once);
            string[] tierKeys = new string[] { RenderPerformance.TierLow, RenderPerformance.TierBalanced, RenderPerformance.TierHigh, RenderPerformance.TierUltra };
            string[] tierTitles = new string[] { L.T("perf_tier_low"), L.T("perf_tier_balanced"), L.T("perf_tier_high"), L.T("perf_tier_ultra") };
            string[] tierFpsTags = new string[] { "30 FPS", "60 FPS", "≤120 FPS", L.T("perf_tier_ultra_fps") };
            string[] tierShort = new string[] { L.T("perf_tier_low_short"), L.T("perf_tier_balanced_short"), L.T("perf_tier_high_short"), L.T("perf_tier_ultra_short") };

            RadioButton[] tierRadios = new RadioButton[tierKeys.Length];
            for (int i = 0; i < tierKeys.Length; i++)
            {
                int tierIdx = i;
                string tk = tierKeys[i];
                bool selected = string.Equals(curPreset, tk, StringComparison.OrdinalIgnoreCase);
                bool isBase = isCustomPreset && string.Equals(perf.CustomBasePreset, tk, StringComparison.OrdinalIgnoreCase);

                // Constant 2px border prevents sub-pixel layout jitter at 125%/150% DPI!
                Border tc = new Border
                {
                    CornerRadius = new CornerRadius(DesignTokens.RadiusCard),
                    Padding = new Thickness(DesignTokens.Space3, DesignTokens.Space2, DesignTokens.Space3, DesignTokens.Space2),
                    Margin = new Thickness(DesignTokens.Space1),
                    MinHeight = DesignTokens.RowLg,
                    Background = selected ? AccentSoftBg : BgWindow,
                    BorderBrush = selected ? AccentBrush : (isBase ? DraftChipBorder : BorderSubtle),
                    BorderThickness = new Thickness(2),
                    SnapsToDevicePixels = true
                };
                StackPanel tsp = new StackPanel();
                WrapPanel head = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
                TextBlock tt = Txt(tierTitles[i], DesignTokens.FontBody, selected ? AccentBrush : TextPrimary, 1);
                tt.FontWeight = FontWeights.SemiBold;
                head.Children.Add(tt);
                if (tk == RenderPerformance.TierBalanced)
                {
                    Border recTag = new Border
                    {
                        CornerRadius = new CornerRadius(DesignTokens.RadiusPill),
                        Padding = new Thickness(6, 1, 6, 1),
                        Margin = new Thickness(4, 0, 0, 0),
                        Background = AccentBrush,
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = L.T("perf_rec_badge"),
                            FontSize = DesignTokens.FontCaption,
                            Foreground = OnAccentBrush,
                            FontWeight = FontWeights.SemiBold
                        }
                    };
                    head.Children.Add(recTag);
                }
                tsp.Children.Add(head);
                TextBlock fpsLbl = new TextBlock
                {
                    Text = tierFpsTags[i],
                    FontSize = DesignTokens.FontCaption,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = MonoFont,
                    Foreground = selected ? AccentBrush : TextSecondary,
                    Margin = new Thickness(0, 4, 0, 2)
                };
                tsp.Children.Add(fpsLbl);
                tsp.Children.Add(Txt(tierShort[i], DesignTokens.FontCaption, TextSecondary, 2));
                tc.Child = tsp;

                RadioButton trb = new RadioButton
                {
                    GroupName = "SettingsPerfTier",
                    Content = tc,
                    Template = BareTemplate(typeof(RadioButton)),
                    Cursor = Cursors.Hand,
                    FocusVisualStyle = null,
                    IsChecked = selected
                };
                AutomationProperties.SetName(trb, tierTitles[i] + " " + tierFpsTags[i]);
                trb.MouseEnter += delegate { if (!selected) tc.Background = BgHoverBrush; };
                trb.MouseLeave += delegate { if (!selected) tc.Background = BgWindow; };
                trb.GotKeyboardFocus += delegate { tc.BorderBrush = AccentBrush; };
                trb.LostKeyboardFocus += delegate { tc.BorderBrush = selected ? AccentBrush : (isBase ? DraftChipBorder : BorderSubtle); };
                trb.Checked += delegate
                {
                    if (!string.Equals(RenderPerformance.NormalizePreset(perf.Preset), tk, StringComparison.OrdinalIgnoreCase))
                    {
                        RunSystemLivePreview(delegate { _host.ApplyPerformancePreset(tk); });
                        RebuildActivePage(true);
                    }
                };
                trb.PreviewKeyDown += delegate(object s, KeyEventArgs e)
                {
                    int to = -1;
                    if (e.Key == Key.Right) to = (tierIdx + 1) % tierRadios.Length;
                    else if (e.Key == Key.Left) to = (tierIdx + tierRadios.Length - 1) % tierRadios.Length;
                    if (to >= 0)
                    {
                        tierRadios[to].IsChecked = true;
                        tierRadios[to].Focus();
                        e.Handled = true;
                    }
                };
                tierRadios[i] = trb;
                _perfTierGrid.Children.Add(trb);
            }
            perfCard.Children.Add(_perfTierGrid);

            // Impact summary box (SurfaceAlt)
            string displayTier = isCustomPreset ? RenderPerformance.NormalizeBaseTier(perf.CustomBasePreset) : curPreset;
            Border impactBox = new Border
            {
                Background = BgWindow,
                BorderBrush = isCustomPreset ? DraftChipBorder : BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                Padding = new Thickness(DesignTokens.Space3, DesignTokens.Space2, DesignTokens.Space3, DesignTokens.Space2),
                Margin = new Thickness(0, 0, 0, DesignTokens.Space3)
            };
            StackPanel impSp = new StackPanel();
            string curBadgeTitle = isCustomPreset
                ? L.F("perf_impact_custom_hdr", GetTierDisplayName(displayTier))
                : L.F("perf_impact_hdr", GetTierDisplayName(displayTier));
            TextBlock impHdr = Txt(curBadgeTitle, DesignTokens.FontCaption, isCustomPreset ? DraftChipText : TextPrimary, 1);
            impHdr.FontWeight = FontWeights.SemiBold;
            impHdr.Margin = new Thickness(0, 0, 0, 2);
            impSp.Children.Add(impHdr);
            impSp.Children.Add(Txt(L.T("perf_impact_" + displayTier), DesignTokens.FontCaption, TextSecondary, 3));
            impactBox.Child = impSp;
            perfCard.Children.Add(impactBox);

            BuildFpsControl(perfCard, perf);

            AddToggleRow(perfCard, L.T("perf_lock_pause_title"), L.T("perf_lock_pause_desc"), perf.PauseOnLockScreen, delegate(bool v)
            {
                RunSystemLivePreview(delegate { _host.UpdatePerformanceFlags(v, perf.AvoidFullscreenFocus, perf.BatteryAutoLowPower); });
            });
            AddToggleRow(perfCard, L.T("perf_fs_avoid_title"), L.T("perf_fs_avoid_desc"), perf.AvoidFullscreenFocus, delegate(bool v)
            {
                RunSystemLivePreview(delegate { _host.UpdatePerformanceFlags(perf.PauseOnLockScreen, v, perf.BatteryAutoLowPower); });
            });
            AddToggleRow(perfCard, L.T("perf_batt_low_title"), L.T("perf_batt_low_desc"), perf.BatteryAutoLowPower, delegate(bool v)
            {
                RunSystemLivePreview(delegate { _host.UpdatePerformanceFlags(perf.PauseOnLockScreen, perf.AvoidFullscreenFocus, v); });
                UpdatePerfRuntimeBanner();
            });

            // Card 3: Display & Position (including Windows System Taskbar Keep / Auto-Hide / Off + Multi-Monitor Recovery)
            int screenCount = 1;
            try { screenCount = Forms.Screen.AllScreens.Length; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            double dpiX, dpiY;
            NativeMethods.GetVisualDpiScale(this, out dpiX, out dpiY);
            Rect priWa = NativeMethods.GetPrimaryWorkAreaDip(this);
            string dispSummary = L.F("set_disp_summary", screenCount, (int)Math.Round(priWa.Width), (int)Math.Round(priWa.Height), (int)Math.Round(dpiX * 100.0));
            StackPanel dispCard = AddCard(L.T("set_grp_display_title"), dispSummary, true);

            string[] tbModeKeys = new string[] { SystemTaskbarManager.ModeKeep, SystemTaskbarManager.ModeAutoHide, SystemTaskbarManager.ModeHide };
            string curTbMode = SystemTaskbarManager.NormalizeMode(cfg.SystemTaskbarMode);
            int tbIdx = (curTbMode == SystemTaskbarManager.ModeAutoHide) ? 1 : ((curTbMode == SystemTaskbarManager.ModeHide) ? 2 : 0);
            AddPillGroupRow(dispCard, L.T("set_sys_tb_mode_label"),
                new string[] { L.T("set_sys_tb_keep"), L.T("set_sys_tb_autohide"), L.T("set_sys_tb_hide") },
                tbIdx, delegate(int idx)
            {
                string picked = tbModeKeys[Math.Max(0, Math.Min(2, idx))];
                RunSystemLivePreview(delegate
                {
                    _host.SetSystemTaskbarMode(picked, true, false);
                });
            });
            TextBlock tbHint = Txt(L.T("set_sys_tb_mode_desc") + "\n" + L.T("set_sys_tb_hotkey_hint"), DesignTokens.FontCaption, TextSecondary, 4);
            tbHint.Margin = new Thickness(0, 0, 0, DesignTokens.Space3);
            dispCard.Children.Add(tbHint);

            AddActionRow(dispCard, L.T("tray_move_to_primary"), null, L.T("tray_move_to_primary"), true, false, IconTarget, delegate { _host.MoveAllWidgetsToPrimaryScreen(); });
            AddActionRow(dispCard, L.T("set_dock_center_btn"), null, L.T("set_dock_center_btn"), false, false, IconTarget, delegate { if (dockWin != null) dockWin.ResetPositionToTopCenter(); });
            AddActionRow(dispCard, L.T("set_box_snap_btn"), null, L.T("set_box_snap_btn"), false, false, IconTarget, delegate { if (_host.BoxWin != null) _host.BoxWin.SnapToTopRight(); });
            AddActionRow(dispCard, L.T("set_gen_reset_pos_btn"), null, L.T("set_gen_reset_pos_btn"), false, false, IconReset, delegate { _host.ResetAllPositions(); });

            // Card 4: Sound (Mute disables Volume slider cleanly in place!)
            StackPanel soundCard = AddCard(L.T("set_card_sound"), null, true);
            StackPanel volSliderHost = null;
            AddToggleRow(soundCard, L.T("set_audio_mute_title"), L.T("set_audio_mute_desc"), perf.SoundMuted, delegate(bool v)
            {
                RunSystemLivePreview(delegate { _host.UpdateAudioSettings(perf.AudioVolumePercent, v, false); });
                if (volSliderHost != null)
                {
                    volSliderHost.IsEnabled = !v;
                    volSliderHost.Opacity = v ? 0.45 : 1.0;
                }
            });
            volSliderHost = AddLiveSliderWithPills(
                soundCard, L.T("set_audio_vol_label"),
                0, 100, Math.Max(0, Math.Min(100, perf.AudioVolumePercent)), "%",
                new int[] { 0, 35, 70, 100 },
                delegate(int v) { RunSystemLivePreview(delegate { _host.UpdateAudioSettings(v, perf.SoundMuted, true); }); },
                delegate(int v) { RunSystemLivePreview(delegate { _host.UpdateAudioSettings(v, perf.SoundMuted, false); }); },
                1);
            if (perf.SoundMuted)
            {
                volSliderHost.IsEnabled = false;
                volSliderHost.Opacity = 0.45;
            }

            // Card 5: Updates (Fixed status placeholder preventing layout jump)
            UpdateSettings upd = cfg.Update;
            StackPanel updCard = AddCard(L.T("set_card_update"), null, true);
            AddToggleRow(updCard, L.T("upd_auto_title"), L.T("upd_auto_desc"), upd.AutoUpdateEnabled, delegate(bool v)
            {
                RunSystemLivePreview(delegate { _host.UpdateAutoUpdateSettings(v, upd.CheckIntervalHours, upd.UseMirrorFallback); });
            });
            int[] intVals = new int[] { 24, 48, 168 };
            int curIntIdx = (upd.CheckIntervalHours >= 120) ? 2 : ((upd.CheckIntervalHours >= 36) ? 1 : 0);
            AddPillGroupRow(updCard, L.T("upd_interval_label"),
                new string[] { L.T("upd_int_24"), L.T("upd_int_48"), L.T("upd_int_168") },
                curIntIdx, delegate(int idx)
            {
                RunSystemLivePreview(delegate { _host.UpdateAutoUpdateSettings(upd.AutoUpdateEnabled, intVals[idx], upd.UseMirrorFallback); });
            });
            AddToggleRow(updCard, L.T("upd_mirror_title"), L.T("upd_mirror_desc"), upd.UseMirrorFallback, delegate(bool v)
            {
                RunSystemLivePreview(delegate { _host.UpdateAutoUpdateSettings(upd.AutoUpdateEnabled, upd.CheckIntervalHours, v); });
            });
            _updMetaText = Txt("", DesignTokens.FontCaption, TextSecondary, 2);
            _updMetaText.Margin = new Thickness(0, 4, 0, 2);
            updCard.Children.Add(_updMetaText);
            _updStatusText = Txt("", DesignTokens.FontCaption, AccentBrush, 2);
            _updStatusText.FontWeight = FontWeights.Medium;
            _updStatusText.MinHeight = 18;
            _updStatusText.Margin = new Thickness(0, 0, 0, DesignTokens.Space2);
            updCard.Children.Add(_updStatusText);
            StackPanel updBtnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
            _updCheckBtn = CreateActionButton(L.T("upd_btn_check"), false, IconRefresh);
            _updCheckBtn.Click += delegate
            {
                if (_host.Updater != null) _host.Updater.CheckNowAsync(true);
                RefreshUpdaterControls();
            };
            updBtnRow.Children.Add(_updCheckBtn);

            Button whatsNewBtn = CreateActionButton(L.T("upd_btn_whats_new"), false, IconSparkle);
            whatsNewBtn.Margin = new Thickness(8, 0, 0, 0);
            whatsNewBtn.Click += delegate { _host.OpenWhatsNewDialog(); };
            updBtnRow.Children.Add(whatsNewBtn);

            updCard.Children.Add(updBtnRow);
            RefreshUpdaterControls();

            // Card 6: Recovery & Wizards (Row-style with clear descriptions)
            StackPanel recCard = AddCard(L.T("set_card_recovery"), null, true);
            AddActionRow(recCard, L.T("tray_setup_wizard"), L.T("set_row_setup_wiz_desc"), L.T("tray_setup_wizard"), false, false, IconShield, delegate { _host.OpenSetupWizardDialog(false); });
            AddActionRow(recCard, L.T("set_dock_wizard_btn"), L.T("set_row_import_wiz_desc"), L.T("set_dock_wizard_btn"), false, false, IconDownload, delegate { _host.RunDesktopShortcutImportWizard(false); });
            AddActionRow(recCard, L.T("set_dock_restore_btn"), L.T("set_row_restore_all_desc"), L.T("set_dock_restore_btn"), false, false, IconReset, delegate { _host.RestoreAllHiddenDesktopShortcuts(); });
            AddActionRow(recCard, L.T("tray_recovery_mgr"), L.T("set_row_rec_mgr_desc"), L.T("tray_recovery_mgr"), false, false, IconShield, delegate { _host.OpenRecoveryManagerDialog(); });
            AddActionRow(recCard, L.T("layout_capture_btn"), L.T("set_row_pin_layout_desc"), L.T("layout_capture_btn"), false, false, IconPin, delegate { _host.CaptureAndPinDesktopLayoutInteractive(); });

            // Card 7: Danger Zone (Danger stroke, non-default focus, Warning + No default confirm)
            StackPanel dangerCard = AddCard(L.T("set_card_danger"), L.T("set_card_danger_sub"), true, true);
            AddActionRow(dangerCard, L.T("settings_reset_defaults"), L.T("set_row_reset_desc"), L.T("settings_reset_defaults"), false, true, IconReset, delegate
            {
                if (MessageBox.Show(L.T("set_gen_reset_confirm_msg"), L.T("set_gen_reset_confirm_title"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
                {
                    FestivalEngine.PreviewSettings = null;
                    ClearDesktopVisualPreviewOnly();
                    _host.ResetPreferencesToDefaults();
                    _draft.ResetFromConfig(_host.Config);
                    _sysSnap.CaptureFrom(_host.Config, _draftStartupEnabled);
                    RefreshFromExternalChange();
                }
            });
            AddActionRow(dangerCard, L.T("tray_uninstall"), L.T("set_row_uninst_desc"), L.T("tray_uninstall"), false, true, IconTrash, delegate { _host.OpenUninstallDialog(); });

            // Card 8: About & Support (Star saves ONLY support state — never commits pending drafts!)
            StackPanel aboutCard = AddCard(L.T("set_card_about"), null, true);
            TextBlock modeTb = Txt(
                cfg.InstalledMode
                    ? L.F("set_install_mode_installed_fmt", string.IsNullOrEmpty(cfg.InstallDir) ? SetupInstallerEngine.GetDefaultInstallDir() : cfg.InstallDir)
                    : L.T("set_install_mode_portable_fmt"),
                DesignTokens.FontCaption, TextSecondary, 2);
            modeTb.Margin = new Thickness(0, 0, 0, DesignTokens.Space3);
            aboutCard.Children.Add(modeTb);

            WrapPanel supportRow = new WrapPanel { Margin = new Thickness(0, 0, 0, DesignTokens.Space2) };
            Button starBtn = CreateActionButton(L.T("star_btn_github"), true, IconSparkle);
            starBtn.Margin = new Thickness(0, 0, DesignTokens.Space2, DesignTokens.Space1);
            TextBlock copyStatus = Txt("", DesignTokens.FontCaption, LiveChipText, 1);
            copyStatus.VerticalAlignment = VerticalAlignment.Center;
            copyStatus.Margin = new Thickness(DesignTokens.Space1, 0, 0, DesignTokens.Space1);
            copyStatus.Visibility = Visibility.Collapsed;
            starBtn.Click += delegate
            {
                bool opened;
                bool copied;
                SupportPromptManager.OpenRepoOrCopyLink(out opened, out copied);
                SupportPromptManager.ApplyUserChoice(_host.Config, SupportPromptManager.StateSupported);
                // Persist ONLY support prompt state without flushing unrelated pending Settings drafts!
                AppDataStore.SaveSupportStateOnly(SupportPromptManager.StateSupported);
                if (!opened)
                {
                    copyStatus.Text = copied ? L.T("star_dlg_copied_fallback") : SupportPromptManager.RepoUrl;
                    copyStatus.Visibility = Visibility.Visible;
                }
            };
            supportRow.Children.Add(starBtn);

            Button copyUrlBtn = CreateActionButton(L.T("star_btn_copy_link"), false, IconList);
            copyUrlBtn.Margin = new Thickness(0, 0, DesignTokens.Space2, DesignTokens.Space1);
            copyUrlBtn.Click += delegate
            {
                bool ok = SupportPromptManager.CopyRepoLinkToClipboard();
                copyStatus.Text = ok ? L.T("star_copied_short") : SupportPromptManager.RepoUrl;
                copyStatus.Visibility = Visibility.Visible;
            };
            supportRow.Children.Add(copyUrlBtn);
            supportRow.Children.Add(copyStatus);
            aboutCard.Children.Add(supportRow);

            // Accessible Hyperlink for Icons8 attribution
            TextBlock creditTb = new TextBlock
            {
                FontSize = DesignTokens.FontCaption,
                FontFamily = UiFont,
                Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, DesignTokens.Space2, 0, 0)
            };
            Hyperlink iconsLink = new Hyperlink(new Run(L.F("set_gen_credit", AppInfo.ShortVersion)))
            {
                Foreground = TextSecondary,
                ToolTip = L.T("set_gen_credit_tip")
            };
            iconsLink.Click += delegate { try { Process.Start("https://icons8.com"); } catch (Exception ex) { AppLog.Swallow(ex, "UI.CreditLink"); } };
            creditTb.Inlines.Add(iconsLink);
            aboutCard.Children.Add(creditTb);
        }

        // ==================== TAB 2: LANGUAGE (2 CRISP CARDS, 12-LANG RADIO GRID) ====================
        private void BuildLanguagePage()
        {
            StackPanel langCard = AddCard(L.T("set_card_lang_ui"));
            UniformGrid langGrid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 2, 0, 2) };
            KeyboardNavigation.SetTabNavigation(langGrid, KeyboardNavigationMode.Once);

            RadioButton[] radios = new RadioButton[L.Languages.Length];
            for (int i = 0; i < L.Languages.Length; i++)
            {
                int idx = i;
                LanguageDef ld = L.Languages[i];
                bool isSel = string.Equals(L.CurrentLanguage, ld.Code, StringComparison.OrdinalIgnoreCase);
                string badgeText = ld.IsComplete
                    ? L.T("set_lang_complete_badge")
                    : L.F("set_lang_community_badge", L.GetTranslationCoveragePercent(ld.Code));

                Border rowBd = new Border
                {
                    CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                    Padding = new Thickness(DesignTokens.Space3, DesignTokens.Space2, DesignTokens.Space3, DesignTokens.Space2),
                    Margin = new Thickness(DesignTokens.Space1),
                    MinHeight = DesignTokens.RowSm,
                    Background = isSel ? AccentSoftBg : BgWindow,
                    BorderBrush = isSel ? AccentBrush : BorderSubtle,
                    BorderThickness = new Thickness(isSel ? 2 : 1),
                    SnapsToDevicePixels = true
                };
                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                StackPanel left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                TextBlock nat = Txt(ld.NativeName, DesignTokens.FontLabel, isSel ? AccentBrush : TextPrimary, 1);
                nat.FontFamily = L.GetFontFamilyFor(ld.Code);
                nat.FontWeight = isSel ? FontWeights.SemiBold : FontWeights.Medium;
                left.Children.Add(nat);
                left.Children.Add(Txt(ld.EnglishName + " · " + badgeText, DesignTokens.FontCaption, TextSecondary, 1));
                Grid.SetColumn(left, 0);
                g.Children.Add(left);

                if (isSel)
                {
                    System.Windows.Shapes.Path chk = CreateLinearIcon(IconCheck, AccentBrush, 16.0);
                    chk.Margin = new Thickness(DesignTokens.Space2, 0, 0, 0);
                    Grid.SetColumn(chk, 1);
                    g.Children.Add(chk);
                }
                rowBd.Child = g;

                RadioButton rb = new RadioButton
                {
                    GroupName = "SettingsLanguageRadio",
                    Content = rowBd,
                    Template = BareTemplate(typeof(RadioButton)),
                    Cursor = Cursors.Hand,
                    FocusVisualStyle = null,
                    IsChecked = isSel
                };
                AutomationProperties.SetName(rb, ld.NativeName + " (" + ld.EnglishName + ") " + badgeText);
                rb.MouseEnter += delegate { if (!isSel) rowBd.Background = BgHoverBrush; };
                rb.MouseLeave += delegate { if (!isSel) rowBd.Background = BgWindow; };
                rb.GotKeyboardFocus += delegate { rowBd.BorderBrush = AccentBrush; rowBd.BorderThickness = new Thickness(2); };
                rb.LostKeyboardFocus += delegate { rowBd.BorderBrush = isSel ? AccentBrush : BorderSubtle; rowBd.BorderThickness = new Thickness(isSel ? 2 : 1); };
                string code = ld.Code;
                rb.Checked += delegate
                {
                    if (!string.Equals(L.CurrentLanguage, code, StringComparison.OrdinalIgnoreCase))
                    {
                        RunSystemLivePreview(delegate { _host.ChangeLanguage(code); });
                    }
                };
                rb.PreviewKeyDown += delegate(object s, KeyEventArgs e)
                {
                    int to = -1;
                    if (e.Key == Key.Down) to = (idx + 2 < radios.Length) ? (idx + 2) : (idx % 2);
                    else if (e.Key == Key.Up) to = (idx - 2 >= 0) ? (idx - 2) : idx;
                    else if (e.Key == Key.Right) to = (idx + 1) % radios.Length;
                    else if (e.Key == Key.Left) to = (idx + radios.Length - 1) % radios.Length;
                    if (to >= 0 && to != idx)
                    {
                        radios[to].IsChecked = true;
                        radios[to].Focus();
                        e.Handled = true;
                    }
                };
                radios[i] = rb;
                langGrid.Children.Add(rb);
            }
            langCard.Children.Add(langGrid);

            StackPanel infoCard = AddCard(L.T("set_card_lang_info"), null, true);
            TextBlock hint = Txt(L.T("set_lang_instant_hint"), DesignTokens.FontBody, TextSecondary, 4);
            hint.Margin = new Thickness(0, 0, 0, DesignTokens.Space3);
            infoCard.Children.Add(hint);
            Button contribBtn = CreateActionButton(L.T("set_lang_contribute_btn"), false, IconGlobe);
            contribBtn.HorizontalAlignment = HorizontalAlignment.Left;
            contribBtn.Click += delegate
            {
                try { Process.Start("https://github.com/" + AppInfo.GitHubOwner + "/" + AppInfo.GitHubRepo); }
                catch (Exception ex) { AppLog.Swallow(ex, "UI.LangContribLink"); }
            };
            infoCard.Children.Add(contribBtn);
        }

        private string GetTierDisplayName(string tier)
        {
            string t = RenderPerformance.NormalizeBaseTier(tier);
            return L.T("perf_tier_" + t);
        }

        private void UpdatePerfRuntimeBanner()
        {
            if (_perfRuntimeBanner == null || _perfRuntimeText == null) return;
            string savedName = GetTierDisplayName(
                RenderPerformance.ConfiguredPreset == RenderPerformance.TierCustom
                    ? RenderPerformance.CustomBasePreset
                    : RenderPerformance.ConfiguredPreset);
            if (RenderPerformance.IsTemporaryBatteryLowPowerActive)
            {
                _perfRuntimeBanner.Background = WarnBannerBg;
                _perfRuntimeBanner.BorderBrush = WarnBannerBorder;
                _perfRuntimeText.Foreground = WarnBannerText;
                _perfRuntimeText.Text = L.F("perf_batt_active_banner", savedName);
                if (_perfRuntimeActionBtn != null)
                {
                    SetActionButtonLabel(_perfRuntimeActionBtn, L.F("perf_batt_btn_override", savedName));
                    _perfRuntimeActionBtn.Visibility = Visibility.Visible;
                }
                _perfRuntimeBanner.Visibility = Visibility.Visible;
            }
            else if (RenderPerformance.IsBatteryLowPowerBypassedForSession)
            {
                _perfRuntimeBanner.Background = AccentSoftBg;
                _perfRuntimeBanner.BorderBrush = BorderSubtle;
                _perfRuntimeText.Foreground = TextPrimary;
                _perfRuntimeText.Text = L.F("perf_batt_bypassed_banner", savedName);
                if (_perfRuntimeActionBtn != null)
                {
                    SetActionButtonLabel(_perfRuntimeActionBtn, L.T("perf_batt_btn_resume_low"));
                    _perfRuntimeActionBtn.Visibility = Visibility.Visible;
                }
                _perfRuntimeBanner.Visibility = Visibility.Visible;
            }
            else
            {
                _perfRuntimeBanner.Visibility = Visibility.Collapsed;
            }
        }

        // ==================== TAB 1: APPEARANCE & STYLE (STRICT DRAFT PREVIEW) ====================
        private void BuildAppearancePage()
        {
            GlassDeskConfig cfg = _host.Config;
            _draft.SyncDockTopology(cfg);
            bool isGlobal = string.Equals(_themeTargetKey, "global", StringComparison.OrdinalIgnoreCase);
            bool isFileBox = string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase);
            DockSettings editDock = GetEditingDockConfig();
            if (_themeTargetKey.StartsWith("dock:", StringComparison.OrdinalIgnoreCase) && editDock == null)
            {
                _themeTargetKey = "global";
                isGlobal = true;
            }
            DockSettings visualDock = editDock ?? GetSelectedDockCfg() ?? cfg.Dock;
            DockVisualDraft dv = (visualDock != null) ? _draft.GetOrCreateDockDraft(visualDock) : null;
            ThemeSettings active = GetEditingThemeDraft();

            // Group D3: 5 Crisp Widget Cards (Conveyor Management / Display / Motion + FileBox Display / Behavior)
            ConveyorWindow activeDockWin = (visualDock != null && _host != null) ? _host.FindDockById(visualDock.Id) : GetSelectedDockWin();
            if (!isFileBox)
            {
                // Widget Card 1: Conveyor Management
                string dockTitleSub = (visualDock != null)
                    ? L.F("set_dock_current_prefix", string.IsNullOrEmpty(visualDock.Name) ? L.F("set_dock_fallback_name", 1) : visualDock.Name)
                    : null;
                StackPanel dockMgrCard = AddCard(L.T("set_card_dock_mgr"), dockTitleSub);
                if (visualDock == null || cfg.Docks == null || cfg.Docks.Count == 0)
                {
                    AddActionRow(dockMgrCard, L.T("set_dock_empty_hint"), null, L.T("set_dock_new_btn"), true, false, IconPlus, delegate
                    {
                        ConveyorWindow created = _host.PromptCreateNewConveyor();
                        if (created != null)
                        {
                            _selectedDockId = created.DockCfg.Id;
                            _draft.SyncDockTopology(cfg);
                            _sysSnap.SyncDockTopology(cfg);
                            RebuildTargetPills();
                            RebuildActivePage(true);
                        }
                    });
                }
                else
                {
                    WrapPanel crudRow = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
                    Button newBtn = CreateActionButton(L.T("set_dock_new_btn"), true, IconPlus);
                    newBtn.Margin = new Thickness(0, 0, DesignTokens.Space2, DesignTokens.Space2);
                    newBtn.Click += delegate
                    {
                        ConveyorWindow created = _host.PromptCreateNewConveyor();
                        if (created != null)
                        {
                            _selectedDockId = created.DockCfg.Id;
                            _draft.SyncDockTopology(cfg);
                            _sysSnap.SyncDockTopology(cfg);
                            RebuildTargetPills();
                            RebuildActivePage(true);
                        }
                    };
                    crudRow.Children.Add(newBtn);

                    Button renBtn = CreateActionButton(L.T("set_dock_rename_short"), false, IconEdit);
                    renBtn.Margin = new Thickness(0, 0, DesignTokens.Space2, DesignTokens.Space2);
                    renBtn.Click += delegate
                    {
                        if (activeDockWin != null) _host.PromptRenameConveyor(activeDockWin);
                        RebuildTargetPills();
                        RebuildActivePage(true);
                    };
                    crudRow.Children.Add(renBtn);

                    Button orderBtn = CreateActionButton(L.T("set_dock_order_btn"), false, IconList);
                    orderBtn.Margin = new Thickness(0, 0, DesignTokens.Space2, DesignTokens.Space2);
                    orderBtn.Click += delegate { if (activeDockWin != null) activeDockWin.OpenOrderManager(); };
                    crudRow.Children.Add(orderBtn);

                    if (activeDockWin != null && activeDockWin.CanUndoReorder)
                    {
                        Button undoBtn = CreateActionButton(L.T("menu_undo_reorder"), false, IconReset);
                        undoBtn.Margin = new Thickness(0, 0, DesignTokens.Space2, DesignTokens.Space2);
                        undoBtn.Click += delegate { activeDockWin.UndoLastReorder(); RebuildActivePage(true); };
                        crudRow.Children.Add(undoBtn);
                    }

                    bool canDelete = (_host.DockWins.Count > 1);
                    Button delBtn = CreateActionButton(L.T("set_dock_delete_btn"), false, IconTrash, true);
                    delBtn.Margin = new Thickness(0, 0, 0, DesignTokens.Space2);
                    delBtn.IsEnabled = canDelete;
                    delBtn.Opacity = canDelete ? 1.0 : 0.45;
                    ToolTipService.SetShowOnDisabled(delBtn, true);
                    if (!canDelete) delBtn.ToolTip = L.T("set_dock_del_last_tip");
                    delBtn.Click += delegate
                    {
                        if (activeDockWin != null && _host.DeleteConveyor(activeDockWin, true))
                        {
                            EnsureValidSelectedDock();
                            _draft.SyncDockTopology(cfg);
                            _sysSnap.SyncDockTopology(cfg);
                            RebuildTargetPills();
                            RebuildActivePage(true);
                        }
                    };
                    crudRow.Children.Add(delBtn);
                    dockMgrCard.Children.Add(crudRow);

                    // Widget Card 2: Conveyor Display
                    StackPanel dockDispCard = AddCard(L.T("set_card_dock_disp"));
                    AddToggleRow(dockDispCard, L.T("set_dock_vis_title"), L.T("set_dock_vis_desc"), visualDock.Visible, delegate(bool v)
                    {
                        RunSystemLivePreview(delegate
                        {
                            if (activeDockWin != null) _host.SetDockVisible(activeDockWin, v);
                            else visualDock.Visible = v;
                        });
                    });
                    AddToggleRow(dockDispCard, L.T("dock_hide_names_title"), L.T("set_hide_names_focus_desc"), visualDock.HideAppNames, delegate(bool v)
                    {
                        RunSystemLivePreview(delegate
                        {
                            if (activeDockWin != null) activeDockWin.SetHideAppNames(v);
                            else visualDock.HideAppNames = v;
                            UpdateLivePreviewStrip(false);
                        });
                    });
                    AddToggleRow(dockDispCard, L.T("set_dock_badge_title"), L.T("set_dock_badge_desc"), visualDock.ShowNameBadge, delegate(bool v)
                    {
                        RunSystemLivePreview(delegate
                        {
                            if (activeDockWin != null) activeDockWin.SetShowNameBadge(v);
                            else visualDock.ShowNameBadge = v;
                        });
                    });
                    AddPillGroupRow(dockDispCard, L.T("set_display_mode"),
                        new string[] { L.T("set_dock_mode_float"), L.T("set_dock_mode_drawer") },
                        visualDock.DrawerMode ? 1 : 0, delegate(int idx)
                    {
                        RunSystemLivePreview(delegate
                        {
                            if (activeDockWin != null) activeDockWin.SetDrawerMode(idx == 1, idx == 1);
                            else visualDock.DrawerMode = (idx == 1);
                        });
                    });
                    AddPillGroupRow(dockDispCard, L.T("set_zorder_label") + " · " + L.T("set_dock_pin_tip"),
                        new string[] { L.T("set_zorder_desk"), L.T("set_zorder_top") },
                        visualDock.PinToDesktop ? 0 : 1, delegate(int idx)
                    {
                        RunSystemLivePreview(delegate
                        {
                            visualDock.PinToDesktop = (idx == 0);
                            if (activeDockWin != null) activeDockWin.ApplyPinMode();
                        });
                    });
                    AddToggleRow(dockDispCard, L.T("set_dock_lock_title"), L.T("set_dock_lock_desc"), visualDock.Locked, delegate(bool v)
                    {
                        RunSystemLivePreview(delegate
                        {
                            if (activeDockWin != null) activeDockWin.SetLocked(v);
                            else visualDock.Locked = v;
                        });
                    });

                    // Adaptive Screen Scale + Manual 60%-150% Proportional Scaling
                    int curAutoPct = (activeDockWin != null)
                        ? activeDockWin.ComputeAdaptiveScaleForCurrentScreen()
                        : DisplayPositionHelper.ComputeAdaptiveDockScalePercent(NativeMethods.GetPrimaryWorkAreaDip(this));
                    TextBlock autoScaleHint = Txt(L.F("set_dock_scale_auto_fmt", curAutoPct), DesignTokens.FontCaption, TextSecondary, 2);
                    autoScaleHint.Visibility = visualDock.AutoScaleToScreen ? Visibility.Visible : Visibility.Collapsed;
                    autoScaleHint.Margin = new Thickness(0, 0, 0, DesignTokens.Space2);

                    AddToggleRow(dockDispCard, L.T("set_dock_autoscale_title"), L.T("set_dock_autoscale_desc"), visualDock.AutoScaleToScreen, delegate(bool v)
                    {
                        RunSystemLivePreview(delegate
                        {
                            if (activeDockWin != null) activeDockWin.SetScaleSettings(v, visualDock.ScalePercent, false);
                            else visualDock.AutoScaleToScreen = v;
                        });
                        autoScaleHint.Visibility = v ? Visibility.Visible : Visibility.Collapsed;
                    });
                    dockDispCard.Children.Add(autoScaleHint);

                    AddLiveSliderWithPills(
                        dockDispCard, L.T("set_dock_scale_label"),
                        60, 150, visualDock.AutoScaleToScreen ? curAutoPct : visualDock.ScalePercent, "%",
                        new int[] { 75, 90, 100, 115, 130 },
                        delegate(int v)
                        {
                            autoScaleHint.Visibility = Visibility.Collapsed;
                            RunSystemLivePreview(delegate
                            {
                                if (activeDockWin != null) activeDockWin.SetScaleSettings(false, v, true);
                                else { visualDock.AutoScaleToScreen = false; visualDock.ScalePercent = v; }
                            });
                        },
                        delegate(int v)
                        {
                            autoScaleHint.Visibility = Visibility.Collapsed;
                            RunSystemLivePreview(delegate
                            {
                                if (activeDockWin != null) activeDockWin.SetScaleSettings(false, v, false);
                                else { visualDock.AutoScaleToScreen = false; visualDock.ScalePercent = v; }
                            });
                        },
                        5);

                    AddToggleRow(dockDispCard, L.T("set_dock_genie_title"), L.T("set_dock_genie_desc"), cfg.WindowGenieAnimationEnabled, delegate(bool v)
                    {
                        RunSystemLivePreview(delegate { cfg.WindowGenieAnimationEnabled = v; });
                    });

                    // Widget Card 3: Conveyor Motion (in-place collapsible loop panel — zero full-page rebuild!)
                    StackPanel dockMotionCard = AddCard(L.T("set_card_dock_motion"));
                    StackPanel loopDetailPanel = new StackPanel
                    {
                        Visibility = visualDock.LoopScrolling ? Visibility.Visible : Visibility.Collapsed
                    };
                    int sMode = visualDock.LoopScrolling ? 0 : (visualDock.StaticPagedMode ? 2 : 1);
                    AddPillGroupRow(dockMotionCard, L.T("set_dock_run_mode"),
                        new string[] { L.T("set_dock_run_loop"), L.T("set_dock_run_static"), L.T("set_dock_run_paged") },
                        sMode, delegate(int idx)
                    {
                        RunSystemLivePreview(delegate
                        {
                            if (activeDockWin != null) activeDockWin.SetScrollMode(idx == 0, idx == 2);
                            else { visualDock.LoopScrolling = (idx == 0); visualDock.StaticPagedMode = (idx == 2); }
                        });
                        loopDetailPanel.Visibility = (idx == 0) ? Visibility.Visible : Visibility.Collapsed;
                    });
                    AddToggleRow(loopDetailPanel, L.T("set_dock_pause_title"), L.T("set_dock_pause_desc"), visualDock.Paused, delegate(bool v)
                    {
                        RunSystemLivePreview(delegate
                        {
                            visualDock.Paused = v;
                            if (activeDockWin != null) activeDockWin.UpdateRenderingLoopState();
                        });
                    });
                    AddLiveSliderWithPills(
                        loopDetailPanel, L.T("set_dock_speed_label"),
                        10, 180, (int)Math.Round(visualDock.Speed), " px/s",
                        new int[] { 22, 48, 85, 140 },
                        delegate(int v) { RunSystemLivePreview(delegate { visualDock.Speed = v; }); },
                        delegate(int v) { RunSystemLivePreview(delegate { visualDock.Speed = v; }); },
                        2);
                    AddPillGroupRow(loopDetailPanel, L.T("set_dock_dir_label"),
                        new string[] { L.T("set_dock_dir_left"), L.T("set_dock_dir_right") },
                        visualDock.Direction >= 0 ? 0 : 1, delegate(int idx)
                    {
                        RunSystemLivePreview(delegate { visualDock.Direction = (idx == 0) ? 1 : -1; });
                    });
                    dockMotionCard.Children.Add(loopDetailPanel);
                }
            }

            if (isGlobal || isFileBox)
            {
                // Widget Card 4 & 5: FileBox Display & Behavior (null-safe + inline folder-open error!)
                FileBoxSettings f = cfg.FileBox;
                StackPanel boxDispCard = AddCard(L.T("set_card_box_disp"), null, true);
                if (f == null)
                {
                    boxDispCard.Children.Add(Txt(L.T("set_box_null_hint"), DesignTokens.FontBody, TextSecondary, 2));
                }
                else
                {
                    AddToggleRow(boxDispCard, L.T("set_box_vis_title"), L.T("set_box_vis_desc"), f.Visible, delegate(bool v)
                    {
                        RunSystemLivePreview(delegate { _host.SetFileBoxVisible(v); });
                    });
                    bool isRight = !string.Equals(f.SidebarSide, "left", StringComparison.OrdinalIgnoreCase);
                    int modeIdx = !f.SidebarMode ? 0 : (isRight ? 1 : 2);
                    AddPillGroupRow(boxDispCard, L.T("set_display_mode"),
                        new string[] { L.T("set_box_mode_card"), L.T("set_box_mode_right"), L.T("set_box_mode_left") },
                        modeIdx, delegate(int idx)
                    {
                        RunSystemLivePreview(delegate
                        {
                            if (_host.BoxWin != null)
                            {
                                if (idx == 0) _host.BoxWin.SetSidebarMode(false, f.SidebarSide, false);
                                else if (idx == 1) _host.BoxWin.SetSidebarMode(true, "right", true);
                                else _host.BoxWin.SetSidebarMode(true, "left", true);
                            }
                            else
                            {
                                f.SidebarMode = (idx != 0);
                                if (idx == 1) f.SidebarSide = "right";
                                else if (idx == 2) f.SidebarSide = "left";
                            }
                        });
                    });
                    AddPillGroupRow(boxDispCard, L.T("set_zorder_label"),
                        new string[] { L.T("set_zorder_desk"), L.T("set_zorder_top") },
                        f.PinToDesktop ? 0 : 1, delegate(int idx)
                    {
                        RunSystemLivePreview(delegate
                        {
                            f.PinToDesktop = (idx == 0);
                            if (_host.BoxWin != null) _host.BoxWin.ApplyPinMode();
                        });
                    });
                    AddToggleRow(boxDispCard, L.T("set_box_lock_title"), L.T("set_box_lock_desc"), f.Locked, delegate(bool v)
                    {
                        RunSystemLivePreview(delegate
                        {
                            if (_host.BoxWin != null) _host.BoxWin.SetLocked(v);
                            else f.Locked = v;
                        });
                    });

                    StackPanel boxBehCard = AddCard(L.T("set_card_box_behavior"));
                    string[] sortKeys = new string[] { "folders_recent", "name_asc", "size_desc", "type" };
                    int sIdx = 0;
                    for (int i = 0; i < sortKeys.Length; i++)
                        if (string.Equals(f.SortMode, sortKeys[i], StringComparison.OrdinalIgnoreCase)) { sIdx = i; break; }
                    AddPillGroupRow(boxBehCard, L.T("set_box_sort_label"),
                        new string[] { L.T("set_box_sort_fr"), L.T("set_box_sort_name"), L.T("set_box_sort_size"), L.T("set_box_sort_type") },
                        sIdx, delegate(int idx)
                    {
                        RunSystemLivePreview(delegate
                        {
                            if (_host.BoxWin != null) _host.BoxWin.SetSortMode(sortKeys[idx]);
                            else f.SortMode = sortKeys[idx];
                        });
                    });

                    string[] dropKeys = new string[] { "ask", "copy", "move", "shortcut" };
                    int dropIdx = 0;
                    for (int i = 0; i < dropKeys.Length; i++)
                        if (string.Equals(f.DropActionDefault, dropKeys[i], StringComparison.OrdinalIgnoreCase)) { dropIdx = i; break; }
                    AddPillGroupRow(boxBehCard, L.T("set_box_drop_default_label"),
                        new string[] { L.T("set_box_drop_ask"), L.T("drop_mode_copy"), L.T("drop_mode_move"), L.T("drop_mode_shortcut") },
                        dropIdx, delegate(int idx)
                    {
                        RunSystemLivePreview(delegate { f.DropActionDefault = dropKeys[idx]; });
                    });

                    TextBlock openErrText = Txt("", DesignTokens.FontCaption, DangerBrush, 2);
                    openErrText.Visibility = Visibility.Collapsed;
                    openErrText.Margin = new Thickness(0, 4, 0, 0);
                    AddActionRow(boxBehCard,
                        L.T("set_box_open_dir_btn"),
                        L.F("set_box_path_prefix", f.StoragePath ?? ""),
                        L.T("set_box_open_dir_btn"),
                        false, false, IconFolder,
                        delegate
                        {
                            try
                            {
                                openErrText.Visibility = Visibility.Collapsed;
                                AppDataStore.EnsureDirectory(f.StoragePath);
                                Process.Start("explorer.exe", f.StoragePath);
                            }
                            catch (Exception ex)
                            {
                                AppLog.Warn("FileBox.OpenDir", "Failed to open FileBox folder", ex);
                                openErrText.Text = L.F("set_box_open_err", ex.Message);
                                openErrText.Visibility = Visibility.Visible;
                            }
                        });
                    boxBehCard.Children.Add(openErrText);
                }
            }

            // Style Card 1: Scope & Independent Style Control (explicit opt-in checkbox, zero popup!)
            StackPanel scopeCard = AddCard(L.T("set_app_scope_card"), null, true);
            if (editDock != null && dv != null)
            {
                AddToggleRow(scopeCard, L.F("set_app_custom_dock_title", editDock.Name),
                    L.T("set_app_custom_dock_draft_desc"), dv.UseCustomStyle, delegate(bool v)
                {
                    dv.UseCustomStyle = v;
                    if (v) dv.LocalTheme = _draft.GlobalTheme.Clone();
                    PushLiveDesktopPreview(false);
                    RebuildTargetPills();
                    RebuildActivePage();
                    RefreshDraftIndicators();
                });
            }
            else if (isFileBox)
            {
                bool boxCustom = !_draft.GlobalTheme.SyncAll;
                AddToggleRow(scopeCard, L.T("set_app_custom_box_title"),
                    L.T("set_app_custom_box_desc"), boxCustom, delegate(bool v)
                {
                    _draft.GlobalTheme.SyncAll = !v;
                    if (v) _draft.FileBoxTheme = _draft.GlobalTheme.Clone();
                    PushLiveDesktopPreview(false);
                    RebuildTargetPills();
                    RebuildActivePage();
                    RefreshDraftIndicators();
                });
            }
            else
            {
                AddToggleRow(scopeCard, L.T("set_app_sync_box_title"), L.T("set_app_sync_box_desc"), _draft.GlobalTheme.SyncAll, delegate(bool v)
                {
                    _draft.GlobalTheme.SyncAll = v;
                    if (v) _draft.FileBoxTheme = _draft.GlobalTheme.Clone();
                    PushLiveDesktopPreview(false);
                    RebuildTargetPills();
                    UpdateLivePreviewStrip(false);
                    RefreshDraftIndicators();
                    RebuildActivePage();
                });

                List<string> customNames = _draft.GetIndependentWidgetNames(cfg);
                if (customNames.Count > 0)
                {
                    Border ovBox = new Border
                    {
                        Background = WarnBannerBg,
                        BorderBrush = WarnBannerBorder,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(8),
                        Padding = new Thickness(10, 7, 10, 7),
                        Margin = new Thickness(0, 4, 0, 8)
                    };
                    CheckBox ovChk = new CheckBox
                    {
                        IsChecked = _draft.OverwriteIndependentOnGlobalApply,
                        Content = new TextBlock
                        {
                            Text = L.F("set_app_overwrite_custom_chk", customNames.Count, string.Join("、", customNames.ToArray())),
                            FontSize = 11.4,
                            FontFamily = UiFont,
                            Foreground = WarnBannerText,
                            TextWrapping = TextWrapping.Wrap
                        },
                        VerticalContentAlignment = VerticalAlignment.Center
                    };
                    ovChk.Checked += delegate { _draft.OverwriteIndependentOnGlobalApply = true; PushLiveDesktopPreview(false); RefreshDraftIndicators(); };
                    ovChk.Unchecked += delegate { _draft.OverwriteIndependentOnGlobalApply = false; PushLiveDesktopPreview(false); RefreshDraftIndicators(); };
                    ovBox.Child = ovChk;
                    scopeCard.Children.Add(ovBox);
                }

                // One-click Recommended Minimal Liquid Preset (stages into draft — never bypasses Apply!)
                Grid recRow = new Grid { Margin = new Thickness(0, 4, 0, 0) };
                recRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                recRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                recRow.Children.Add(new TextBlock
                {
                    Text = L.T("set_preview_rec_desc"),
                    FontSize = 11.2, FontFamily = UiFont, Foreground = TextSecondary,
                    VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 12, 0)
                });
                Button recBtn = CreateActionButton(L.T("set_preview_rec_draft_btn"), false, IconSparkle);
                recBtn.Click += delegate
                {
                    bool keepTb = _draft.GlobalTheme.SyncTaskbar;
                    bool keepSyncAll = _draft.GlobalTheme.SyncAll;
                    ThemeSettings rec = ThemeSettings.CreateDefault();
                    rec.SyncTaskbar = keepTb;
                    rec.SyncAll = keepSyncAll;
                    _draft.GlobalTheme = rec.Clone();
                    if (keepSyncAll) _draft.FileBoxTheme = rec.Clone();
                    _draft.Festival.Enabled = false;
                    EnsureSingleDockFollowsGlobalDraft();
                    if (cfg.Docks != null)
                    {
                        bool single = (cfg.Docks.Count == 1);
                        for (int i = 0; i < cfg.Docks.Count; i++)
                        {
                            DockVisualDraft ddv = _draft.GetOrCreateDockDraft(cfg.Docks[i]);
                            if (!ddv.UseCustomStyle || _draft.OverwriteIndependentOnGlobalApply || single)
                            {
                                ddv.CornerRadius = 23.0;
                                ddv.WaterReflection = false;
                            }
                        }
                    }
                    PushLiveDesktopPreview(false);
                    RebuildTargetPills();
                    RebuildActivePage();
                    RefreshDraftIndicators();
                };
                Grid.SetColumn(recBtn, 1);
                recRow.Children.Add(recBtn);
                scopeCard.Children.Add(recRow);
            }

            // Card 2: Glass Material
            StackPanel matCard = AddCard(L.T("mat_card_title"));
            bool isLiq = ThemeEngine.IsLiquidMaterial(active);
            AddPillGroupRow(matCard, L.T("mat_label"),
                new string[] { L.T("mat_frosted"), L.T("mat_liquid") },
                isLiq ? 1 : 0, delegate(int idx)
            {
                MutateEditingThemeDraft(delegate(ThemeSettings t)
                {
                    t.GlassMaterial = (idx == 1) ? "liquid" : "frosted";
                }, false, false);
            });
            matCard.Children.Add(new TextBlock
            {
                Text = L.T("mat_desc"),
                FontSize = 11.0, FontFamily = UiFont, Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, -2, 0, 0)
            });

            // Card 3: Color & Opacity
            StackPanel colorCard = AddCard(L.T("set_grp_color_opacity"));
            AddToggleRow(colorCard, L.T("set_follow_sys_title"), L.T("set_follow_sys_desc"), active.FollowSystemTheme, delegate(bool v)
            {
                MutateEditingThemeDraft(delegate(ThemeSettings t)
                {
                    t.FollowSystemTheme = v;
                }, false, true);
            });

            WrapPanel swatches = new WrapPanel { Margin = new Thickness(0, 4, 0, 8), Opacity = active.FollowSystemTheme ? 0.55 : 1.0 };
            for (int i = 0; i < ThemeEngine.Presets.Length; i++)
            {
                ColorPresetDef preset = ThemeEngine.Presets[i];
                bool selected = !active.FollowSystemTheme && string.Equals(active.ColorPreset, preset.Key, StringComparison.OrdinalIgnoreCase);
                Border chip = new Border
                {
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(10, 6, 12, 6),
                    Margin = new Thickness(0, 0, 8, 8),
                    Cursor = Cursors.Hand,
                    Background = selected ? AccentSoftBg : BgWindow,
                    BorderBrush = selected ? AccentBrush : BorderSubtle,
                    BorderThickness = new Thickness(selected ? 1.6 : 1.0)
                };
                StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(new Border
                {
                    Width = 14, Height = 14, CornerRadius = new CornerRadius(7),
                    Background = CreateFrozenBrush(255, preset.R, preset.G, preset.B),
                    BorderBrush = SwatchBorder, BorderThickness = new Thickness(0.8),
                    Margin = new Thickness(0, 0, 7, 0)
                });
                row.Children.Add(new TextBlock
                {
                    Text = L.T("preset_" + preset.Key),
                    FontSize = 12, FontFamily = UiFont,
                    Foreground = selected ? AccentBrush : TextPrimary,
                    FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal
                });
                chip.Child = row;
                string pKey = preset.Key;
                chip.MouseLeftButtonUp += delegate
                {
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        t.FollowSystemTheme = false;
                        t.ColorPreset = pKey;
                    }, false, true);
                };
                swatches.Children.Add(chip);
            }
            colorCard.Children.Add(swatches);

            Button customColorBtn = CreateActionButton(L.T("set_app_color_picker_btn"), false, IconPalette);
            customColorBtn.HorizontalAlignment = HorizontalAlignment.Left;
            customColorBtn.Margin = new Thickness(0, 0, 0, 10);
            customColorBtn.Click += delegate { OpenDraftColorPicker(false); };
            colorCard.Children.Add(customColorBtn);

            int curOp = ThemeEngine.GetEffectiveOpacityPercent(active);
            AddLiveSliderWithPills(
                colorCard, L.T("set_app_opacity_label"),
                0, 100, curOp, "%",
                new int[] { 0, 18, 27, 43, 68, 100 },
                delegate(int v)
                {
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        t.FrostLevel = "custom";
                        t.CustomOpacity = v;
                    }, true, false);
                },
                delegate(int v)
                {
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        t.FrostLevel = "custom";
                        t.CustomOpacity = v;
                    }, false, false);
                });

            // Card 4: Border & Size
            StackPanel borderCard = AddCard(L.T("set_grp_border_size"));
            string curBMode = active.BorderMode ?? "normal";
            bool isSideless = ThemeEngine.IsSidelessBorder(active);
            bool isLace = ThemeEngine.IsLaceBorder(active);
            int bIdx = string.Equals(curBMode, "custom", StringComparison.OrdinalIgnoreCase) ? 1
                : (string.Equals(curBMode, "feather", StringComparison.OrdinalIgnoreCase) ? 2
                : (isSideless ? 3 : (isLace ? 4 : 0)));
            AddPillGroupRow(borderCard, L.T("set_app_border_label"),
                new string[] { L.T("set_app_border_normal"), L.T("set_app_border_custom"), L.T("set_app_border_feather"), L.T("border_sideless"), L.T("border_lace") },
                bIdx, delegate(int idx)
            {
                string nextMode = (idx == 1) ? "custom"
                    : ((idx == 2) ? "feather"
                    : ((idx == 3) ? "sideless"
                    : ((idx == 4) ? "lace" : "normal")));
                MutateEditingThemeDraft(delegate(ThemeSettings t) { t.BorderMode = nextMode; }, false, true);
            });

            if (bIdx == 1)
            {
                Button borderColBtn = CreateActionButton(L.T("set_app_border_pick_btn"), false, IconDrop);
                borderColBtn.HorizontalAlignment = HorizontalAlignment.Left;
                borderColBtn.Margin = new Thickness(0, 2, 0, 8);
                borderColBtn.Click += delegate { OpenDraftColorPicker(true); };
                borderCard.Children.Add(borderColBtn);
            }
            else if (bIdx == 4)
            {
                string curLace = ThemeEngine.NormalizeLaceStyle(active.BorderLaceStyle);
                string[] laceLabels = new string[ThemeEngine.AllLaceStyleKeys.Length];
                int laceIdx = 0;
                for (int li = 0; li < ThemeEngine.AllLaceStyleKeys.Length; li++)
                {
                    string lk = ThemeEngine.AllLaceStyleKeys[li];
                    laceLabels[li] = L.T("lace_" + lk);
                    if (string.Equals(curLace, lk, StringComparison.OrdinalIgnoreCase)) laceIdx = li;
                }
                AddPillGroupRow(borderCard, L.T("border_lace_menu"), laceLabels, laceIdx, delegate(int li)
                {
                    string lk = ThemeEngine.AllLaceStyleKeys[Math.Max(0, Math.Min(ThemeEngine.AllLaceStyleKeys.Length - 1, li))];
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        t.BorderMode = "lace";
                        t.BorderLaceStyle = lk;
                    }, false, false);
                });

                WrapPanel laceActions = new WrapPanel { Margin = new Thickness(0, 2, 0, 8) };
                Button laceColBtn = CreateActionButton(L.T("border_lace_color"), false, IconDrop);
                laceColBtn.Margin = new Thickness(0, 0, 8, 4);
                laceColBtn.Click += delegate { OpenDraftColorPicker(true); };
                laceActions.Children.Add(laceColBtn);

                Button laceAutoBtn = CreateActionButton(L.T("border_lace_auto_color"), false, IconReset);
                laceAutoBtn.Click += delegate
                {
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        t.BorderMode = "lace";
                        t.BorderCustomHex = "#FFFFFF";
                    }, false, false);
                };
                laceActions.Children.Add(laceAutoBtn);
                borderCard.Children.Add(laceActions);
            }

            AddLiveSliderWithPills(
                borderCard,
                isSideless ? L.T("blend_slider_sideless") : L.T("set_app_feather_label"),
                0, 100, Math.Max(0, Math.Min(100, active.FeatherBlend)), "%",
                new int[] { 0, 25, 50, 75, 100 },
                delegate(int v)
                {
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        if (!ThemeEngine.IsSidelessBorder(t)) t.BorderMode = "feather";
                        t.FeatherBlend = v;
                    }, true, false);
                },
                delegate(int v)
                {
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        if (!ThemeEngine.IsSidelessBorder(t)) t.BorderMode = "feather";
                        t.FeatherBlend = v;
                    }, false, false);
                });

            if (!isFileBox && dv != null)
            {
                int maxScreenW = Math.Max(600, (int)Math.Round(NativeMethods.GetPrimaryWorkAreaDip(this).Width - 40));
                AddLiveSliderWithPills(
                    borderCard, L.T("set_dock_width_label"),
                    300, maxScreenW, Math.Max(300, Math.Min(maxScreenW, (int)Math.Round(dv.Width))), " px",
                    new int[] { 480, 680, 820, 1040, Math.Min(1280, maxScreenW) },
                    delegate(int v)
                    {
                        SetDockGeometryDraft(isGlobal, dv, v, null);
                        UpdateLivePreviewStrip(true);
                        PushLiveDesktopPreview(true);
                        RefreshDraftIndicators();
                    },
                    delegate(int v)
                    {
                        SetDockGeometryDraft(isGlobal, dv, v, null);
                        UpdateLivePreviewStrip(false);
                        PushLiveDesktopPreview(false);
                        RebuildTargetPills();
                        RefreshDraftIndicators();
                    });

                double refH = (visualDock != null && visualDock.HideAppNames)
                    ? (dv.WaterReflection ? 94.0 : 74.0)
                    : (dv.WaterReflection ? 110.0 : 92.0);
                int maxR = Math.Max(20, (int)Math.Floor(refH * 0.5));
                AddLiveSliderWithPills(
                    borderCard, L.T("set_dock_radius_label"),
                    0, maxR, (int)Math.Round(Math.Min(maxR, dv.CornerRadius)), " px",
                    new int[] { 0, 12, Math.Min(23, maxR), maxR },
                    delegate(int v)
                    {
                        SetDockGeometryDraft(isGlobal, dv, null, v);
                        UpdateLivePreviewStrip(true);
                        PushLiveDesktopPreview(true);
                        RefreshDraftIndicators();
                    },
                    delegate(int v)
                    {
                        SetDockGeometryDraft(isGlobal, dv, null, v);
                        UpdateLivePreviewStrip(false);
                        PushLiveDesktopPreview(false);
                        RebuildTargetPills();
                        RefreshDraftIndicators();
                    });
            }

            // Card 5: Reflection (live desktop preview, saved only on Apply)
            if (!isFileBox && dv != null)
            {
                StackPanel reflCard = AddCard(L.T("set_grp_reflection"));
                AddToggleRow(reflCard, L.T("set_dock_refl_title"), L.T("set_dock_refl_desc"), dv.WaterReflection, delegate(bool v)
                {
                    SetDockReflectionDraft(isGlobal, dv, v, dv.ReflectionQuality);
                    PushLiveDesktopPreview(false);
                    RebuildTargetPills();
                    RebuildActivePage();
                    RefreshDraftIndicators();
                });
                if (dv.WaterReflection)
                {
                    string q = dv.ReflectionQuality ?? "medium";
                    int qIdx = string.Equals(q, "low", StringComparison.OrdinalIgnoreCase) ? 0
                        : (string.Equals(q, "high", StringComparison.OrdinalIgnoreCase) ? 2 : 1);
                    AddPillGroupRow(reflCard, L.T("set_dock_refl_quality"),
                        new string[] { L.T("set_dock_refl_low"), L.T("set_dock_refl_med"), L.T("set_dock_refl_high") },
                        qIdx, delegate(int idx)
                    {
                        string qk = (idx == 0) ? "low" : ((idx == 2) ? "high" : "medium");
                        SetDockReflectionDraft(isGlobal, dv, true, qk);
                        PushLiveDesktopPreview(false);
                        RebuildTargetPills();
                        RefreshDraftIndicators();
                    });
                    if (!RenderPerformance.AllowDynamicReflection)
                    {
                        reflCard.Children.Add(new TextBlock
                        {
                            Text = L.F("set_refl_capped_note", GetTierDisplayName(RenderPerformance.EffectiveTier)),
                            FontSize = 10.8, FontFamily = UiFont, Foreground = DraftChipText,
                            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0)
                        });
                    }
                }
            }

            // Card 6: System Taskbar Sync (strictly draft-only until Apply!)
            StackPanel tbCard = AddCard(L.T("set_grp_taskbar"));
            string tbEngine = ThemeEngine.GetTaskbarEngineMode();
            string tbDescKey = "set_app_sync_tb_desc_win11";
            if (string.Equals(tbEngine, "ttb", StringComparison.Ordinal)) tbDescKey = "set_app_sync_tb_desc_ttb";
            else if (string.Equals(tbEngine, "win10_swca", StringComparison.Ordinal)) tbDescKey = "set_app_sync_tb_desc_win10";
            else if (string.Equals(tbEngine, "win11_ttb_stopped", StringComparison.Ordinal)) tbDescKey = "set_app_sync_tb_desc_ttb_stopped";

            AddToggleRow(tbCard, L.T("set_app_sync_tb_title"), L.T(tbDescKey), _draft.GlobalTheme.SyncTaskbar, delegate(bool v)
            {
                _draft.GlobalTheme.SyncTaskbar = v;
                RebuildTargetPills();
                RefreshDraftIndicators();
            });
            if (string.Equals(tbEngine, "win11_accent", StringComparison.Ordinal))
            {
                Button getTtbBtn = CreateActionButton(L.T("set_app_get_ttb_btn"), false, IconDownload);
                getTtbBtn.HorizontalAlignment = HorizontalAlignment.Left;
                getTtbBtn.Margin = new Thickness(0, 4, 0, 0);
                getTtbBtn.Click += delegate { ThemeEngine.LaunchTranslucentTBDownload(); };
                tbCard.Children.Add(getTtbBtn);
            }
        }

        private void SetDockGeometryDraft(bool isGlobal, DockVisualDraft currentDv, double? width, double? cornerRadius)
        {
            if (isGlobal && _host != null && _host.Config != null && _host.Config.Docks != null)
            {
                bool single = (_host.Config.Docks.Count == 1);
                for (int i = 0; i < _host.Config.Docks.Count; i++)
                {
                    DockVisualDraft ddv = _draft.GetOrCreateDockDraft(_host.Config.Docks[i]);
                    if (!ddv.UseCustomStyle || _draft.OverwriteIndependentOnGlobalApply || single)
                    {
                        if (width.HasValue) ddv.Width = width.Value;
                        if (cornerRadius.HasValue) ddv.CornerRadius = cornerRadius.Value;
                    }
                }
            }
            else if (currentDv != null)
            {
                if (width.HasValue) currentDv.Width = width.Value;
                if (cornerRadius.HasValue) currentDv.CornerRadius = cornerRadius.Value;
            }
        }

        private void SetDockReflectionDraft(bool isGlobal, DockVisualDraft currentDv, bool enabled, string quality)
        {
            if (isGlobal && _host != null && _host.Config != null && _host.Config.Docks != null)
            {
                bool single = (_host.Config.Docks.Count == 1);
                for (int i = 0; i < _host.Config.Docks.Count; i++)
                {
                    DockVisualDraft ddv = _draft.GetOrCreateDockDraft(_host.Config.Docks[i]);
                    if (!ddv.UseCustomStyle || _draft.OverwriteIndependentOnGlobalApply || single)
                    {
                        ddv.WaterReflection = enabled;
                        if (!string.IsNullOrEmpty(quality)) ddv.ReflectionQuality = quality;
                    }
                }
            }
            else if (currentDv != null)
            {
                currentDv.WaterReflection = enabled;
                if (!string.IsNullOrEmpty(quality)) currentDv.ReflectionQuality = quality;
            }
        }

        private void OpenDraftColorPicker(bool isBorderColor)
        {
            ThemeSettings active = GetEditingThemeDraft().Clone();
            byte initR, initG, initB;
            if (isBorderColor)
            {
                if (!ThemeEngine.TryParseHexRgb(active.BorderCustomHex, out initR, out initG, out initB))
                {
                    initR = 255; initG = 255; initB = 255;
                }
            }
            else
            {
                ThemeEngine.ResolveRgb(active.ColorPreset, active.CustomHex, out initR, out initG, out initB);
            }

            ThemeSettings backup = GetEditingThemeDraft().Clone();
            ThemeSettings backupGlobal = _draft.GlobalTheme.Clone();
            ThemeSettings backupBox = _draft.FileBoxTheme.Clone();
            bool backupSyncAll = _draft.GlobalTheme.SyncAll;
            DockSettings dc = GetEditingDockConfig();
            bool backupDockCustom = (dc != null) && _draft.GetOrCreateDockDraft(dc).UseCustomStyle;

            LiveColorPickerWindow picker = new LiveColorPickerWindow(
                initR, initG, initB,
                delegate(byte pr, byte pg, byte pb)
                {
                    // Pure draft preview callback — NEVER touches live windows or system taskbar!
                    string hex = string.Format("#{0:X2}{1:X2}{2:X2}", pr, pg, pb);
                    MutateEditingThemeDraft(delegate(ThemeSettings t)
                    {
                        if (isBorderColor)
                        {
                            if (!ThemeEngine.IsLaceBorder(t)) t.BorderMode = "custom";
                            t.BorderCustomHex = hex;
                        }
                        else
                        {
                            t.FollowSystemTheme = false;
                            t.ColorPreset = "custom";
                            t.CustomHex = hex;
                        }
                    }, true, false);
                },
                isBorderColor ? L.T("picker_border_title") : L.T("picker_color_title"),
                L.T("set_picker_draft_sub"));
            try { if (IsLoaded && IsVisible) picker.Owner = this; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            picker.ShowDialog();

            if (picker.Confirmed)
            {
                string hex = string.Format("#{0:X2}{1:X2}{2:X2}", picker.SelectedR, picker.SelectedG, picker.SelectedB);
                MutateEditingThemeDraft(delegate(ThemeSettings t)
                {
                    if (isBorderColor)
                    {
                        if (!ThemeEngine.IsLaceBorder(t)) t.BorderMode = "custom";
                        t.BorderCustomHex = hex;
                    }
                    else
                    {
                        t.FollowSystemTheme = false;
                        t.ColorPreset = "custom";
                        t.CustomHex = hex;
                    }
                }, false, true);
            }
            else
            {
                // Restore draft state to right before opening picker
                if (dc != null)
                {
                    DockVisualDraft dv = _draft.GetOrCreateDockDraft(dc);
                    dv.UseCustomStyle = backupDockCustom;
                    dv.LocalTheme = backup;
                    _draft.GlobalTheme = backupGlobal;
                    _draft.FileBoxTheme = backupBox;
                }
                else if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase))
                {
                    _draft.GlobalTheme.SyncAll = backupSyncAll;
                    _draft.FileBoxTheme = backup;
                }
                else
                {
                    _draft.GlobalTheme = backupGlobal;
                    _draft.FileBoxTheme = backupBox;
                    if (IsSingleDockMode())
                    {
                        DockSettings onlyDock = _host.Config.Docks[0];
                        if (onlyDock != null)
                        {
                            DockVisualDraft dv0 = _draft.GetOrCreateDockDraft(onlyDock);
                            dv0.LocalTheme = backupGlobal.Clone();
                        }
                    }
                }
                RebuildTargetPills();
                UpdateLivePreviewStrip(false);
                PushLiveDesktopPreview(false);
                RefreshDraftIndicators();
            }
        }

        // ==================== TAB 2: THEMES & STORE (STRICT DRAFT PREVIEW) ====================
        private void BuildThemesAndStorePage()
        {
            FestivalSettings fest = _draft.Festival;

            // Group 1: Basic Theme Settings
            StackPanel ctrlCard = AddCard(L.T("set_grp_theme_basic"));
            AddToggleRow(ctrlCard, L.T("set_follow_sys_title"), L.T("set_follow_sys_desc"), _draft.GlobalTheme.FollowSystemTheme, delegate(bool v)
            {
                _draft.GlobalTheme.FollowSystemTheme = v;
                if (_draft.GlobalTheme.SyncAll) _draft.FileBoxTheme.FollowSystemTheme = v;
                EnsureSingleDockFollowsGlobalDraft();
                UpdateLivePreviewStrip(false);
                PushLiveDesktopPreview(false);
                RebuildTargetPills();
                RefreshDraftIndicators();
            });
            AddToggleRow(ctrlCard, L.T("set_fest_enable_title"), L.T("set_fest_enable_desc"), fest.Enabled, delegate(bool v)
            {
                fest.Enabled = v;
                EnsureSingleDockFollowsGlobalDraft();
                PushLiveDesktopPreview(false);
                RebuildActivePage();
                RefreshDraftIndicators();
            });

            string[] regionKeys = new string[] { "auto", "CN", "TW", "JP", "KR", "US" };
            string[] regionNames = new string[]
            {
                L.T("set_fest_reg_auto"), L.T("set_fest_reg_cn"), L.T("set_fest_reg_tw"),
                L.T("set_fest_reg_jp"), L.T("set_fest_reg_kr"), L.T("set_fest_reg_us")
            };
            int rIdx = 0;
            for (int i = 0; i < regionKeys.Length; i++)
                if (string.Equals(fest.RegionOverride, regionKeys[i], StringComparison.OrdinalIgnoreCase)) { rIdx = i; break; }
            AddPillGroupRow(ctrlCard, L.T("set_fest_region_label"), regionNames, rIdx, delegate(int idx)
            {
                fest.RegionOverride = regionKeys[idx];
                UpdateLivePreviewStrip(false);
                PushLiveDesktopPreview(false);
                RefreshDraftIndicators();
            });

            string[] phaseKeys = new string[] { "auto", "day", "night" };
            string[] phaseLabels = new string[] { L.T("starry_mode_auto"), L.T("starry_mode_day"), L.T("starry_mode_night") };
            string curPhaseOv = StarryThemeRenderer.NormalizePhaseOverride(fest.StarryPhaseOverride);
            int pIdx = (curPhaseOv == "day") ? 1 : ((curPhaseOv == "night") ? 2 : 0);
            AddPillGroupRow(ctrlCard, L.T("set_starry_phase_label"), phaseLabels, pIdx, delegate(int idx)
            {
                fest.StarryPhaseOverride = phaseKeys[idx];
                if (!fest.Enabled || !StarryThemeRenderer.IsStarryKey(fest.Mode))
                {
                    fest.Enabled = true;
                    fest.Mode = "starry";
                }
                EnsureSingleDockFollowsGlobalDraft();
                PushLiveDesktopPreview(false);
                RebuildActivePage();
                RefreshDraftIndicators();
            });

            int curDecorScale = FestivalEngine.NormalizeDecorScalePercent(fest.DecorScalePercent);
            AddLiveSliderWithPills(
                ctrlCard, L.T("set_fest_scale_label"),
                60, 150, curDecorScale, "%",
                new int[] { 60, 80, 100, 125, 150 },
                delegate(int v) { fest.DecorScalePercent = v; PushLiveDesktopPreview(true); RefreshDraftIndicators(); },
                delegate(int v) { fest.DecorScalePercent = v; UpdateLivePreviewStrip(false); PushLiveDesktopPreview(false); RefreshDraftIndicators(); });

            AddToggleRow(ctrlCard, L.T("set_easter_enable_title"), L.T("set_easter_enable_desc"), fest.EasterEggsEnabled, delegate(bool v)
            {
                fest.EasterEggsEnabled = v;
                PushLiveDesktopPreview(false);
                RefreshDraftIndicators();
            });
            AddToggleRow(ctrlCard, L.T("set_easter_reduce_flash_title"), L.T("set_easter_reduce_flash_desc"), fest.ReducedFlashMode, delegate(bool v)
            {
                fest.ReducedFlashMode = v;
                PushLiveDesktopPreview(false);
                RefreshDraftIndicators();
            });

            // Group 2: Downloaded (Installed Store Packs + Built-in Offline Themes) & Space Management
            if (!_storeCatalogFetched && !_storeCatalogLoading)
            {
                RefreshStoreCatalogAsync(false);
            }

            StackPanel themeCard = AddCard(L.T("set_grp_theme_downloaded"));
            Grid topInfo = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            topInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topInfo.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            int sc, lc, fc, lqc;
            ThemeEngine.GetCacheCounts(out sc, out lc, out fc, out lqc);
            List<ThemePackManifest> downloadedPacks = ThemeStoreManager.ListDownloadedPacks();
            long themesDisk = ThemeStoreManager.GetDownloadedThemesDiskBytes();
            long previewDisk = ThemeStoreManager.GetPreviewCacheDiskBytes();

            TextBlock cacheInfo = new TextBlock
            {
                Text = L.F("set_theme_disk_meta",
                    downloadedPacks.Count,
                    SetupInstallerEngine.FormatBytes(themesDisk),
                    SetupInstallerEngine.FormatBytes(previewDisk),
                    NaiwaAudioPlayer.SpriteCacheCount,
                    sc + lc + fc + lqc),
                FontSize = 10.9, FontFamily = UiFont, Foreground = TextSecondary,
                VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 12, 0)
            };
            Grid.SetColumn(cacheInfo, 0);
            topInfo.Children.Add(cacheInfo);

            StackPanel topBtns = new StackPanel { Orientation = Orientation.Horizontal };
            CheckBox myLayChk = new CheckBox
            {
                IsChecked = _previewUseMyLayout,
                Content = new TextBlock { Text = L.T("set_theme_my_layout_chk"), FontSize = 11.0, FontFamily = UiFont, Foreground = TextPrimary },
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            myLayChk.Checked += delegate { _previewUseMyLayout = true; UpdateLivePreviewStrip(false); };
            myLayChk.Unchecked += delegate { _previewUseMyLayout = false; UpdateLivePreviewStrip(false); };
            topBtns.Children.Add(myLayChk);

            Button clearCacheBtn = CreateActionButton(L.T("set_theme_clear_cache"), false, IconTrash);
            clearCacheBtn.Click += delegate
            {
                ThemeStoreManager.ClearPreviewCacheOnly();
                RebuildActivePage();
            };
            topBtns.Children.Add(clearCacheBtn);
            Grid.SetColumn(topBtns, 1);
            topInfo.Children.Add(topBtns);
            themeCard.Children.Add(topInfo);

            if (downloadedPacks.Count > 0)
            {
                themeCard.Children.Add(new TextBlock
                {
                    Text = L.T("store_downloaded_subhdr"),
                    FontSize = 11.4, FontWeight = FontWeights.SemiBold, FontFamily = UiFont,
                    Foreground = TextPrimary, Margin = new Thickness(0, 2, 0, 6)
                });
                System.Windows.Controls.Primitives.UniformGrid dlWrap = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 0, 0, 10) };
                for (int i = 0; i < downloadedPacks.Count; i++)
                {
                    dlWrap.Children.Add(BuildDownloadedPackCard(downloadedPacks[i]));
                }
                themeCard.Children.Add(dlWrap);
            }

            WrapPanel grid = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) };
            string[,] items = new string[,]
            {
                { "auto",            L.T("set_fest_tile_auto"),            "",                                 "low",  L.T("set_theme_scope_auto") },
                { "starry",          L.T("set_fest_tile_starry"),          "__starry__",                       "high", L.T("set_theme_scope_starry") },
                { "christmas",       L.T("set_fest_tile_christmas"),       "GlassDesk.fest.xmas_snowman.png",  "high", L.T("set_theme_scope_hero") },
                { "spring_festival", L.T("set_fest_tile_spring_festival"), "GlassDesk.fest.sf_lantern.png",    "high", L.T("set_theme_scope_hero") },
                { "new_year",        L.T("set_fest_tile_new_year"),        "GlassDesk.fest.ny_popper.png",     "med",  L.T("set_theme_scope_std") },
                { "valentine",       L.T("set_fest_tile_valentine"),       "GlassDesk.fest.val_heart.png",     "med",  L.T("set_theme_scope_std") },
                { "sakura",          L.T("set_fest_tile_sakura"),          "GlassDesk.fest.sakura_branch.png", "med",  L.T("set_theme_scope_std") },
                { "mid_autumn",      L.T("set_fest_tile_mid_autumn"),      "GlassDesk.fest.ma_rabbit.png",     "med",  L.T("set_theme_scope_std") },
                { "halloween",       L.T("set_fest_tile_halloween"),       "GlassDesk.fest.hw_pumpkin.png",    "med",  L.T("set_theme_scope_std") },
                { "naiwa",           L.T("set_fest_tile_naiwa"),           "GlassDesk.naiwa_cut_heart.png",    "med",  L.T("set_theme_scope_audio") },
                { "minecraft",       L.T("set_fest_tile_minecraft"),       "GlassDesk.fest.mc_creeper.png",    "high", L.T("set_theme_scope_hero") }
            };

            bool draftStarryDay = StarryThemeRenderer.ResolveIsDay(fest, DateTime.Now);
            for (int i = 0; i < items.GetLength(0); i++)
            {
                string key = items[i, 0];
                string label = items[i, 1];
                string spriteRes = items[i, 2];
                string loadKey = items[i, 3];
                string scopeDesc = items[i, 4];
                bool isSel = fest.Enabled && string.Equals(fest.Mode, key, StringComparison.OrdinalIgnoreCase);

                Border tile = new Border
                {
                    Width = 196,
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 8, 10, 8),
                    Margin = new Thickness(0, 0, 8, 8),
                    Cursor = Cursors.Hand,
                    Background = isSel ? AccentSoftBg : BgWindow,
                    BorderBrush = isSel ? AccentBrush : BorderSubtle,
                    BorderThickness = new Thickness(isSel ? 1.8 : 1.0)
                };
                Grid tg = new Grid();
                tg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                tg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                if (string.Equals(spriteRes, "__starry__", StringComparison.Ordinal))
                {
                    System.Windows.Controls.Image starIm = new System.Windows.Controls.Image
                    {
                        Source = StarryThemeRenderer.GetMiniEmblem(draftStarryDay, false),
                        Width = 30, Height = 30, Stretch = Stretch.Uniform,
                        Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center
                    };
                    RenderOptions.SetBitmapScalingMode(starIm, BitmapScalingMode.HighQuality);
                    Grid.SetColumn(starIm, 0);
                    tg.Children.Add(starIm);
                }
                else if (!string.IsNullOrEmpty(spriteRes))
                {
                    BitmapSource bmp = NaiwaAudioPlayer.LoadEmbeddedSprite(spriteRes);
                    if (bmp != null)
                    {
                        System.Windows.Controls.Image im = new System.Windows.Controls.Image
                        {
                            Source = bmp, Width = 30, Height = 30, Stretch = Stretch.Uniform,
                            Margin = new Thickness(0, 0, 9, 0), VerticalAlignment = VerticalAlignment.Center
                        };
                        RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                        Grid.SetColumn(im, 0);
                        tg.Children.Add(im);
                    }
                }
                else
                {
                    System.Windows.Shapes.Path autoIc = CreateLinearIcon(IconSparkle, isSel ? AccentBrush : TextSecondary, 20.0);
                    autoIc.Margin = new Thickness(5, 0, 12, 0);
                    Grid.SetColumn(autoIc, 0);
                    tg.Children.Add(autoIc);
                }

                StackPanel infoSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                infoSp.Children.Add(new TextBlock
                {
                    Text = label, FontSize = 11.8, FontFamily = UiFont,
                    Foreground = isSel ? AccentBrush : TextPrimary,
                    FontWeight = isSel ? FontWeights.SemiBold : FontWeights.Normal,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                infoSp.Children.Add(new TextBlock
                {
                    Text = scopeDesc + " · " + L.T("set_theme_load_" + loadKey),
                    FontSize = 9.7, FontFamily = UiFont, Foreground = TextSecondary,
                    TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0)
                });
                Grid.SetColumn(infoSp, 1);
                tg.Children.Add(infoSp);
                tile.Child = tg;

                tile.MouseLeftButtonUp += delegate
                {
                    // Live preview on desktop + preview strip; saved only when user clicks Apply!
                    fest.Enabled = true;
                    fest.Mode = key;
                    EnsureSingleDockFollowsGlobalDraft();
                    PushLiveDesktopPreview(false);
                    RebuildActivePage();
                    RefreshDraftIndicators();
                };
                grid.Children.Add(tile);
            }
            themeCard.Children.Add(grid);

            // Naiwa soundboard preview (respects global volume)
            StackPanel audioCard = AddCard(L.T("set_fest_audio_card"));
            Button rndBtn = CreateActionButton(L.T("set_fest_audio_rnd_btn"), false, IconPlay);
            rndBtn.HorizontalAlignment = HorizontalAlignment.Left;
            rndBtn.Margin = new Thickness(0, 0, 0, 8);
            rndBtn.Click += delegate { NaiwaAudioPlayer.PlayThunderLaugh(); };
            audioCard.Children.Add(rndBtn);

            bool isZh = L.CurrentLanguage.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            WrapPanel clipWrap = new WrapPanel();
            for (int i = 0; i < NaiwaAudioPlayer.Clips.Length; i++)
            {
                int clipIdx = i;
                string clipText = isZh ? NaiwaAudioPlayer.Clips[i].Label : L.F("set_fest_clip_fmt", i + 1);
                Button cb = CreateActionButton(clipText, false, IconPlay);
                cb.Margin = new Thickness(0, 0, 6, 6);
                cb.Click += delegate { NaiwaAudioPlayer.PlayClipByIndex(clipIdx); };
                clipWrap.Children.Add(cb);
            }
            audioCard.Children.Add(clipWrap);

            // Group 3: Official Theme Store (GitHub catalog.json + offline fallback, download/apply strictly separated)
            StackPanel storeCard = AddCard(L.T("set_grp_theme_store"));

            Grid storeBar = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            storeBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            storeBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel filterRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            string[,] filters = new string[,]
            {
                { "all",        L.T("store_filter_all") },
                { "available",  L.T("store_filter_avail") },
                { "downloaded", L.T("store_filter_dl") }
            };
            for (int f = 0; f < 3; f++)
            {
                string fk = filters[f, 0];
                bool fSel = string.Equals(_storeFilterMode, fk, StringComparison.OrdinalIgnoreCase);
                Border fp = new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(9, 3.5, 9, 3.5),
                    Margin = new Thickness(0, 0, 6, 0),
                    Cursor = Cursors.Hand,
                    Background = fSel ? AccentBrush : BgWindow,
                    BorderBrush = fSel ? AccentBrush : BorderSubtle,
                    BorderThickness = new Thickness(1)
                };
                fp.Child = Txt(filters[f, 1], DesignTokens.FontCaption, fSel ? OnAccentBrush : TextPrimary, 1);
                fp.MouseLeftButtonUp += delegate
                {
                    _storeFilterMode = fk;
                    RebuildActivePage();
                };
                filterRow.Children.Add(fp);
            }
            Grid.SetColumn(filterRow, 0);
            storeBar.Children.Add(filterRow);

            Button refStoreBtn = CreateActionButton(_storeCatalogLoading ? L.T("store_refreshing") : L.T("store_refresh_btn"), false, IconRefresh);
            refStoreBtn.IsEnabled = !_storeCatalogLoading;
            refStoreBtn.Opacity = _storeCatalogLoading ? 0.6 : 1.0;
            refStoreBtn.Click += delegate { RefreshStoreCatalogAsync(true); };
            Grid.SetColumn(refStoreBtn, 1);
            storeBar.Children.Add(refStoreBtn);
            storeCard.Children.Add(storeBar);

            string statusLine = _storeCatalogOnline
                ? L.T("store_online_hint")
                : (string.IsNullOrEmpty(_storeStatusHint) ? L.T("store_offline_builtin_hint") : _storeStatusHint);
            Border storeBanner = new Border
            {
                Background = _storeCatalogOnline ? LiveChipBg : BgWindow,
                BorderBrush = _storeCatalogOnline ? LiveChipBorder : BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10, 6, 10, 6),
                Margin = new Thickness(0, 0, 0, 10)
            };
            storeBanner.Child = new TextBlock
            {
                Text = statusLine,
                FontSize = 10.8, FontFamily = UiFont,
                Foreground = _storeCatalogOnline ? LiveChipText : TextSecondary,
                TextWrapping = TextWrapping.Wrap
            };
            storeCard.Children.Add(storeBanner);

            System.Windows.Controls.Primitives.UniformGrid storeWrap = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
            int shownCount = 0;
            if (_storeCatalog != null)
            {
                for (int i = 0; i < _storeCatalog.Count; i++)
                {
                    ThemePackManifest pack = _storeCatalog[i];
                    if (pack == null) continue;
                    bool isDl = ThemeStoreManager.IsPackDownloaded(pack.Id);
                    if (string.Equals(_storeFilterMode, "downloaded", StringComparison.OrdinalIgnoreCase) && !isDl) continue;
                    if (string.Equals(_storeFilterMode, "available", StringComparison.OrdinalIgnoreCase) && isDl) continue;
                    storeWrap.Children.Add(BuildStoreCatalogCard(pack, isDl));
                    shownCount++;
                }
            }
            if (shownCount == 0)
            {
                storeCard.Children.Add(new TextBlock
                {
                    Text = L.T("store_filter_empty"),
                    FontSize = 11.4, FontFamily = UiFont, Foreground = TextSecondary, Margin = new Thickness(2, 4, 0, 4)
                });
            }
            else
            {
                storeCard.Children.Add(storeWrap);
            }
        }

        private void RefreshStoreCatalogAsync(bool force)
        {
            if (_storeCatalogLoading) return;
            if (!force && _storeCatalogFetched) return;
            _storeCatalogLoading = true;
            if (_activeTab == TabAppearance && _appearanceSubTab == 1) RebuildActivePage(true);

            bool useMirror = (_host == null || _host.Config == null || _host.Config.Update == null) ? true : _host.Config.Update.UseMirrorFallback;
            ThemeStoreManager.FetchCatalogAsync(useMirror, delegate(List<ThemePackManifest> packs, bool fromOnline, string hint)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _storeCatalogLoading = false;
                    _storeCatalogFetched = true;
                    _storeCatalogOnline = fromOnline;
                    _storeStatusHint = hint ?? "";
                    if (packs != null && packs.Count > 0)
                    {
                        _storeCatalog = packs;
                    }
                    if (IsLoaded && _activeTab == TabAppearance && _appearanceSubTab == 1)
                    {
                        RebuildActivePage(true);
                    }
                }));
            });
        }

        private void StageStorePackPreview(ThemePackManifest pack)
        {
            if (pack == null || _host == null || _host.Config == null) return;
            _draft.SyncDockTopology(_host.Config);

            ThemeSettings t = ThemeStoreManager.BuildThemeSettingsFromPack(pack, GetEditingThemeDraft());
            FestivalSettings f = ThemeStoreManager.BuildFestivalSettingsFromPack(pack, _draft.Festival);

            DockSettings editDock = GetEditingDockConfig();
            if (editDock != null)
            {
                DockVisualDraft dv = _draft.GetOrCreateDockDraft(editDock);
                if (IsSingleDockMode())
                {
                    if (_draft.GlobalTheme.SyncAll)
                    {
                        _draft.FileBoxTheme = _draft.GlobalTheme.Clone();
                        _draft.GlobalTheme.SyncAll = false;
                    }
                    t.SyncAll = false;
                    t.SyncTaskbar = _draft.GlobalTheme.SyncTaskbar;
                    _draft.GlobalTheme = t.Clone();
                    _draft.Festival = f;
                    dv.UseCustomStyle = false;
                    dv.LocalTheme = t.Clone();
                }
                else
                {
                    dv.UseCustomStyle = true;
                    dv.LocalTheme = t.Clone();
                }
            }
            else if (string.Equals(_themeTargetKey, "filebox", StringComparison.OrdinalIgnoreCase))
            {
                _draft.GlobalTheme.SyncAll = false;
                _draft.FileBoxTheme = t.Clone();
            }
            else
            {
                bool keepSyncAll = _draft.GlobalTheme.SyncAll;
                bool keepSyncTb = _draft.GlobalTheme.SyncTaskbar;
                t.SyncAll = keepSyncAll;
                t.SyncTaskbar = keepSyncTb;
                _draft.GlobalTheme = t.Clone();
                if (keepSyncAll || _draft.OverwriteIndependentOnGlobalApply) _draft.FileBoxTheme = t.Clone();
                _draft.Festival = f;
                // Explicitly applying a Theme Store pack globally MUST visibly switch the Conveyor too!
                EnsureAllDocksFollowGlobalDraft();
            }

            UpdateLivePreviewStrip(false);
            PushLiveDesktopPreview(false);
            RebuildTargetPills();
            RebuildActivePage();
            RefreshDraftIndicators();
        }

        private void ApplyStorePackNow(ThemePackManifest pack)
        {
            if (pack == null) return;
            if (!ThemePackSecurityValidator.IsVersionCompatible(pack.MinAppVersion, AppInfo.Version))
            {
                MessageBox.Show(L.F("store_err_incompatible", pack.MinAppVersion ?? "?", AppInfo.Version),
                    L.T("set_grp_theme_store"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            StageStorePackPreview(pack);
            ApplyAllChanges();
            RebuildTargetPills();
            RebuildActivePage();
            RefreshDraftIndicators();
        }

        private void OpenStorePackDetailDialog(ThemePackManifest pack)
        {
            if (pack == null) return;
            ThemePackDetailDialog dlg = new ThemePackDetailDialog(
                _host,
                pack,
                delegate(ThemePackManifest p) { StageStorePackPreview(p); },
                delegate(ThemePackManifest p) { ApplyStorePackNow(p); },
                delegate
                {
                    if (_activeTab == TabAppearance && _appearanceSubTab == 1) RebuildActivePage(true);
                });
            try { if (IsLoaded && IsVisible) dlg.Owner = this; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SettingsWindow"); }
            dlg.ShowDialog();
        }

        private Border BuildDownloadedPackCard(ThemePackManifest pack)
        {
            bool isActive = (_host != null && _host.Config != null && _host.Config.GlobalTheme != null) &&
                string.Equals(_host.Config.GlobalTheme.ActiveStorePackId ?? "", pack.Id, StringComparison.OrdinalIgnoreCase);

            byte ar, ag, ab;
            if (!ThemeEngine.TryParseHexRgb(pack.PreviewAccentHex, out ar, out ag, out ab))
            {
                ar = 122; ag = 82; ab = 210;
            }

            Border card = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(0, 0, 8, 8),
                Background = isActive ? AccentSoftBg : BgWindow,
                BorderBrush = isActive ? AccentBrush : BorderSubtle,
                BorderThickness = new Thickness(isActive ? 1.6 : 1.0)
            };
            StackPanel sp = new StackPanel();
            Grid hdr = new Grid();
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border sw = new Border
            {
                Width = 14, Height = 14, CornerRadius = new CornerRadius(7),
                Background = CreateFrozenBrush(255, ar, ag, ab),
                BorderBrush = SwatchBorder, BorderThickness = new Thickness(0.7),
                Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(sw, 0);
            hdr.Children.Add(sw);

            TextBlock nm = new TextBlock
            {
                Text = pack.GetLocalizedName(),
                FontSize = 12.0, FontWeight = FontWeights.SemiBold, FontFamily = UiFont,
                Foreground = isActive ? AccentBrush : TextPrimary,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(nm, 1);
            hdr.Children.Add(nm);

            TextBlock ver = new TextBlock
            {
                Text = isActive ? L.T("store_in_use_tag") : ("v" + (pack.Version ?? "1.0")),
                FontSize = 10.2, FontFamily = UiFont,
                Foreground = isActive ? AccentBrush : TextSecondary,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0)
            };
            Grid.SetColumn(ver, 2);
            hdr.Children.Add(ver);
            sp.Children.Add(hdr);

            StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 7, 0, 0) };
            Button prevBtn = CreateActionButton(L.T("store_btn_preview_short"), false, null);
            prevBtn.Padding = new Thickness(8, 3.5, 8, 3.5);
            prevBtn.Margin = new Thickness(0, 0, 6, 0);
            prevBtn.Click += delegate { StageStorePackPreview(pack); };
            btnRow.Children.Add(prevBtn);

            Button appBtn = CreateActionButton(L.T("store_btn_apply"), true, null);
            appBtn.Padding = new Thickness(9, 3.5, 9, 3.5);
            appBtn.Margin = new Thickness(0, 0, 6, 0);
            appBtn.Click += delegate { ApplyStorePackNow(pack); };
            btnRow.Children.Add(appBtn);

            Button delBtn = CreateActionButton(L.T("store_btn_delete"), false, null);
            delBtn.Padding = new Thickness(8, 3.5, 8, 3.5);
            delBtn.Foreground = DangerBrush;
            delBtn.Click += delegate
            {
                string msg;
                if (ThemeStoreManager.ConfirmAndDeletePackInteractive(this, _host, pack, out msg))
                {
                    _draft.ResetFromConfig(_host.Config);
                    RebuildTargetPills();
                    RebuildActivePage();
                    RefreshDraftIndicators();
                }
            };
            btnRow.Children.Add(delBtn);
            sp.Children.Add(btnRow);

            card.Child = sp;
            return card;
        }

        private Border BuildStoreCatalogCard(ThemePackManifest pack, bool isDownloaded)
        {
            bool compat = ThemePackSecurityValidator.IsVersionCompatible(pack.MinAppVersion, AppInfo.Version);
            byte ar, ag, ab;
            if (!ThemeEngine.TryParseHexRgb(pack.PreviewAccentHex, out ar, out ag, out ab))
            {
                ar = 122; ag = 82; ab = 210;
            }

            Border card = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 8, 8),
                Background = BgWindow,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1)
            };
            StackPanel sp = new StackPanel();

            Grid hdr = new Grid();
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border swatch = new Border
            {
                Width = 18, Height = 18, CornerRadius = new CornerRadius(6),
                Background = CreateFrozenBrush(255, ar, ag, ab),
                BorderBrush = SwatchBorder, BorderThickness = new Thickness(0.7),
                Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(swatch, 0);
            hdr.Children.Add(swatch);

            TextBlock titleTb = new TextBlock
            {
                Text = pack.GetLocalizedName(),
                FontSize = 12.2, FontWeight = FontWeights.SemiBold, FontFamily = UiFont,
                Foreground = TextPrimary, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(titleTb, 1);
            hdr.Children.Add(titleTb);

            Border verPill = new Border
            {
                Background = compat ? LiveChipBg : WarnBannerBg,
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(6, 1.5, 6, 1.5),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            verPill.Child = new TextBlock
            {
                Text = compat ? ("v" + (pack.MinAppVersion ?? "1.7.0") + "+") : L.F("store_compat_fail", pack.MinAppVersion ?? "?"),
                FontSize = 9.6, FontFamily = UiFont,
                Foreground = compat ? LiveChipText : DangerBrush
            };
            Grid.SetColumn(verPill, 2);
            hdr.Children.Add(verPill);
            sp.Children.Add(hdr);

            sp.Children.Add(new TextBlock
            {
                Text = pack.GetLocalizedDesc(),
                FontSize = 10.7, FontFamily = UiFont, Foreground = TextSecondary,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 5),
                MaxHeight = 32, TextTrimming = TextTrimming.CharacterEllipsis
            });

            List<string> ch = (pack.Changes != null && pack.Changes.Count > 0) ? pack.Changes : new List<string> { "color", "material" };
            List<string> scopeNames = new List<string>();
            for (int c = 0; c < ch.Count; c++) scopeNames.Add(L.T("store_scope_" + ch[c].ToLowerInvariant()));
            string loadKey = string.IsNullOrEmpty(pack.AnimationLoad) ? "low" : pack.AnimationLoad.ToLowerInvariant();
            string loadLblKey = (loadKey == "high") ? "set_theme_load_high" : ((loadKey == "medium" || loadKey == "med") ? "set_theme_load_med" : "set_theme_load_low");

            sp.Children.Add(new TextBlock
            {
                Text = string.Format("{0} · {1} · {2}",
                    string.Join("/", scopeNames.ToArray()),
                    L.T(loadLblKey),
                    SetupInstallerEngine.FormatBytes(Math.Max(1024, pack.SizeBytes))),
                FontSize = 9.9, FontFamily = UiFont, Foreground = TextSecondary,
                TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 7)
            });

            StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal };
            Button detBtn = CreateActionButton(L.T("store_btn_detail"), false, null);
            detBtn.Padding = new Thickness(9, 4, 9, 4);
            detBtn.Margin = new Thickness(0, 0, 6, 0);
            detBtn.Click += delegate { OpenStorePackDetailDialog(pack); };
            btnRow.Children.Add(detBtn);

            if (isDownloaded)
            {
                Button appBtn = CreateActionButton(L.T("store_btn_apply"), true, null);
                appBtn.Padding = new Thickness(10, 4, 10, 4);
                appBtn.IsEnabled = compat;
                appBtn.Opacity = compat ? 1.0 : 0.45;
                appBtn.Click += delegate { ApplyStorePackNow(pack); };
                btnRow.Children.Add(appBtn);
            }
            else
            {
                Button dlBtn = CreateActionButton(L.T("store_btn_download"), false, IconDownload);
                dlBtn.Padding = new Thickness(9, 4, 9, 4);
                dlBtn.IsEnabled = compat;
                dlBtn.Opacity = compat ? 1.0 : 0.45;
                dlBtn.Click += delegate
                {
                    dlBtn.IsEnabled = false;
                    SetActionButtonLabel(dlBtn, L.T("store_status_downloading_short"));
                    bool useMirror = (_host == null || _host.Config == null || _host.Config.Update == null) ? true : _host.Config.Update.UseMirrorFallback;
                    ThemeStoreManager.DownloadPackAsync(pack, useMirror, null, null, delegate(bool ok, string err)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (!ok && !string.IsNullOrEmpty(err))
                            {
                                MessageBox.Show(L.F("store_status_dl_fail", err), L.T("set_grp_theme_store"), MessageBoxButton.OK, MessageBoxImage.Warning);
                            }
                            if (IsLoaded && _activeTab == TabAppearance && _appearanceSubTab == 1) RebuildActivePage(true);
                        }));
                    });
                };
                btnRow.Children.Add(dlBtn);
            }
            sp.Children.Add(btnRow);

            card.Child = sp;
            return card;
        }

        private void BuildFpsControl(StackPanel parent, PerformanceSettings perf)
        {
            const int UnlimitedSliderVal = 250;
            int initSliderVal = (perf.TargetFps <= 0) ? UnlimitedSliderVal : Math.Max(30, Math.Min(240, perf.TargetFps));

            StackPanel block = new StackPanel { Margin = new Thickness(0, 4, 0, DesignTokens.Space3), MinHeight = DesignTokens.RowLg };
            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(Txt(L.T("perf_fps_label"), DesignTokens.FontBody, TextPrimary, 2));

            TextBlock valText = new TextBlock
            {
                Text = L.T("perf_fps_unlimited_long"),
                FontSize = DesignTokens.FontBody,
                FontWeight = FontWeights.SemiBold,
                FontFamily = MonoFont,
                Foreground = AccentBrush,
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(DesignTokens.Space3, 0, 0, 0)
            };
            valText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            valText.MinWidth = Math.Max(78.0, valText.DesiredSize.Width);
            valText.Text = (perf.TargetFps <= 0) ? L.T("perf_fps_unlimited_long") : (perf.TargetFps + " fps");
            Grid.SetColumn(valText, 1);
            header.Children.Add(valText);
            block.Children.Add(header);

            Slider slider = new Slider
            {
                Minimum = 30, Maximum = UnlimitedSliderVal, Value = initSliderVal,
                TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0, 0, 0, 6)
            };
            AttachWheelPassThrough(slider);

            int[] presetVals = new int[] { 30, 60, 90, 120, 144, 240, 0 };
            Border[] chips = new Border[presetVals.Length];
            TextBlock[] chipLabels = new TextBlock[presetVals.Length];
            Action<int> syncChipHighlights = delegate(int activeFps)
            {
                for (int i = 0; i < presetVals.Length; i++)
                {
                    bool sel = (presetVals[i] == activeFps);
                    chips[i].Background = sel ? AccentBrush : BgWindow;
                    chips[i].BorderBrush = sel ? AccentBrush : BorderSubtle;
                    chipLabels[i].Foreground = sel ? OnAccentBrush : TextPrimary;
                }
            };

            WrapPanel pills = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            for (int i = 0; i < presetVals.Length; i++)
            {
                int pv = presetVals[i];
                Border chip = new Border
                {
                    CornerRadius = new CornerRadius(DesignTokens.RadiusPill),
                    Padding = new Thickness(10, 3, 10, 3),
                    Margin = new Thickness(0, 0, 6, 4),
                    Background = BgWindow,
                    BorderBrush = BorderSubtle,
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand
                };
                TextBlock ct = Txt((pv <= 0) ? L.T("perf_fps_unlimited") : (pv + " fps"), DesignTokens.FontCaption, TextPrimary, 1);
                chip.Child = ct;
                chip.MouseLeftButtonUp += delegate { slider.Value = (pv <= 0) ? UnlimitedSliderVal : pv; };
                chips[i] = chip;
                chipLabels[i] = ct;
                pills.Children.Add(chip);
            }
            syncChipHighlights(perf.TargetFps);

            slider.ValueChanged += delegate
            {
                int raw = (int)Math.Round(slider.Value);
                int effectiveFps = (raw > 240) ? 0 : Math.Max(30, raw);
                valText.Text = (effectiveFps <= 0) ? L.T("perf_fps_unlimited_long") : (effectiveFps + " fps");
                syncChipHighlights(effectiveFps);
                ScheduleSliderUpdate(
                    delegate { RunSystemLivePreview(delegate { _host.UpdatePerformanceSettings(effectiveFps, perf.SmoothMode, true); }); },
                    delegate { RunSystemLivePreview(delegate { _host.UpdatePerformanceSettings(effectiveFps, perf.SmoothMode, false); }); RebuildActivePage(true); });
            };

            block.Children.Add(slider);
            block.Children.Add(pills);
            block.Children.Add(Txt(L.T("perf_manual_custom_hint"), DesignTokens.FontCaption, TextSecondary, 2));
            parent.Children.Add(block);
        }

        // ==================== REUSABLE ACCESSIBLE FLUENT UI BUILDERS (GROUP D4) ====================
        private TextBlock Txt(string s, double size, MediaBrush fg, int maxLines)
        {
            string safe = s ?? "";
            double lh = Math.Ceiling(size * 1.4);
            TextBlock tb = new TextBlock
            {
                Text = safe,
                FontSize = size,
                FontFamily = UiFont,
                Foreground = fg,
                TextWrapping = (maxLines > 1) ? TextWrapping.Wrap : TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                LineHeight = lh,
                LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                MaxHeight = lh * Math.Max(1, maxLines)
            };
            if (!string.IsNullOrEmpty(safe)) tb.ToolTip = safe;
            return tb;
        }

        private static ControlTemplate BareTemplate(Type targetType)
        {
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.BackgroundProperty, MediaBrushes.Transparent);
            bd.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            ControlTemplate tpl = new ControlTemplate(targetType) { VisualTree = bd };
            tpl.Seal();
            return tpl;
        }

        private void AttachWheelPassThrough(UIElement element)
        {
            if (element == null) return;
            element.PreviewMouseWheel += delegate(object s, MouseWheelEventArgs e)
            {
                if (_contentScroll == null) return;
                e.Handled = true;
                _contentScroll.ScrollToVerticalOffset(_contentScroll.VerticalOffset - e.Delta * 0.45);
            };
        }

        private StackPanel AddCard(string title)
        {
            return AddCard(title, null, false, false);
        }

        private StackPanel AddCard(string title, string subtitle, bool groupStart = false, bool isDanger = false)
        {
            MediaBrush restBorder = isDanger ? DangerBorderBrush : BorderSubtle;
            MediaBrush hoverBorder = isDanger ? DangerBrush : BorderHoverBrush;
            Border card = new Border
            {
                Background = isDanger ? DangerSoftBrush : BgCard,
                BorderBrush = restBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(DesignTokens.RadiusCard),
                Padding = new Thickness(DesignTokens.Space4, DesignTokens.Space4, DesignTokens.Space4, DesignTokens.Space4),
                SnapsToDevicePixels = true,
                Margin = new Thickness(0, groupStart ? DesignTokens.Space2 : 0, 0, DesignTokens.Space4)
            };
            card.MouseEnter += delegate { card.BorderBrush = hoverBorder; };
            card.MouseLeave += delegate { card.BorderBrush = restBorder; };

            StackPanel root = new StackPanel();
            TextBlock t = Txt(title, DesignTokens.FontTitle, isDanger ? DangerBrush : TextPrimary, 1);
            t.FontWeight = FontWeights.SemiBold;
            root.Children.Add(t);
            if (!string.IsNullOrEmpty(subtitle))
            {
                TextBlock sub = Txt(subtitle, DesignTokens.FontCaption, TextSecondary, 2);
                sub.Margin = new Thickness(0, 2, 0, 0);
                root.Children.Add(sub);
            }
            StackPanel body = new StackPanel { Margin = new Thickness(0, DesignTokens.Space3, 0, 0) };
            root.Children.Add(body);
            card.Child = root;
            _contentHost.Children.Add(card);
            return body;
        }

        private Button AddActionRow(StackPanel parent, string label, string desc, string btnText, bool primary, bool danger, string iconPath, Action onClick)
        {
            Grid row = new Grid
            {
                MinHeight = string.IsNullOrEmpty(desc) ? DesignTokens.RowSm : DesignTokens.RowMd,
                Margin = new Thickness(0, 2, 0, DesignTokens.Space2)
            };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, DesignTokens.Space3, 0) };
            TextBlock lbl = Txt(label, DesignTokens.FontLabel, TextPrimary, 2);
            lbl.FontWeight = FontWeights.Medium;
            left.Children.Add(lbl);
            if (!string.IsNullOrEmpty(desc))
            {
                TextBlock d = Txt(desc, DesignTokens.FontCaption, TextSecondary, 2);
                d.Margin = new Thickness(0, 2, 0, 0);
                left.Children.Add(d);
            }
            Grid.SetColumn(left, 0);
            row.Children.Add(left);

            Button btn = CreateActionButton(btnText, primary, iconPath, danger);
            btn.VerticalAlignment = VerticalAlignment.Center;
            btn.MinWidth = 88;
            if (onClick != null) btn.Click += delegate { onClick(); };
            Grid.SetColumn(btn, 1);
            row.Children.Add(btn);
            parent.Children.Add(row);
            return btn;
        }

        private ToggleButton AddToggleRow(StackPanel parent, string label, string desc, bool initial, Action<bool> onChanged)
        {
            Border focusWrap = new Border
            {
                CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                BorderBrush = MediaBrushes.Transparent,
                BorderThickness = new Thickness(2),
                Padding = new Thickness(4, 3, 4, 3),
                SnapsToDevicePixels = true
            };

            Grid row = new Grid { MinHeight = string.IsNullOrEmpty(desc) ? DesignTokens.RowSm : DesignTokens.RowMd };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, DesignTokens.Space3, 0) };
            TextBlock lbl = Txt(label, DesignTokens.FontLabel, TextPrimary, 2);
            lbl.FontWeight = FontWeights.Medium;
            left.Children.Add(lbl);
            if (!string.IsNullOrEmpty(desc))
            {
                TextBlock d = Txt(desc, DesignTokens.FontCaption, TextSecondary, 3);
                d.Margin = new Thickness(0, 2, 0, 0);
                left.Children.Add(d);
            }
            Grid.SetColumn(left, 0);
            row.Children.Add(left);

            Border track = new Border
            {
                Width = 44, Height = 24, CornerRadius = new CornerRadius(12),
                VerticalAlignment = VerticalAlignment.Center,
                SnapsToDevicePixels = true
            };
            Border thumb = new Border
            {
                Width = 18, Height = 18, CornerRadius = new CornerRadius(9),
                Background = OnAccentBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0, 3, 0)
            };
            track.Child = thumb;
            Grid.SetColumn(track, 1);
            row.Children.Add(track);
            focusWrap.Child = row;

            ToggleButton tb = new ToggleButton
            {
                Content = focusWrap,
                IsChecked = initial,
                Cursor = Cursors.Hand,
                Template = BareTemplate(typeof(ToggleButton)),
                FocusVisualStyle = null,
                Margin = new Thickness(-4, 0, -4, DesignTokens.Space1)
            };
            AutomationProperties.SetName(tb, label);

            Action paint = delegate
            {
                bool on = (tb.IsChecked == true);
                track.Background = on ? AccentBrush : ToggleOffBg;
                track.Opacity = tb.IsMouseOver ? 0.86 : 1.0;
                thumb.Background = on ? OnAccentBrush : MediaBrushes.White;
                thumb.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                row.Opacity = tb.IsEnabled ? 1.0 : 0.45;
            };
            tb.Checked += delegate { paint(); if (onChanged != null) onChanged(true); };
            tb.Unchecked += delegate { paint(); if (onChanged != null) onChanged(false); };
            tb.MouseEnter += delegate { paint(); };
            tb.MouseLeave += delegate { paint(); };
            tb.IsEnabledChanged += delegate { paint(); };
            tb.GotKeyboardFocus += delegate { focusWrap.BorderBrush = AccentBrush; };
            tb.LostKeyboardFocus += delegate { focusWrap.BorderBrush = MediaBrushes.Transparent; };
            paint();
            parent.Children.Add(tb);
            return tb;
        }

        private Panel AddPillGroupRow(StackPanel parent, string label, string[] options, int selectedIdx, Action<int> onSelected, bool scroll = false)
        {
            StackPanel block = new StackPanel { Margin = new Thickness(0, DesignTokens.Space1, 0, DesignTokens.Space3) };
            TextBlock lbl = Txt(label, DesignTokens.FontBody, TextPrimary, 2);
            lbl.FontWeight = FontWeights.Medium;
            lbl.Margin = new Thickness(0, 0, 0, DesignTokens.Space2);
            block.Children.Add(lbl);

            Panel host = scroll
                ? (Panel)new StackPanel { Orientation = Orientation.Horizontal }
                : (Panel)new WrapPanel();
            host.Focusable = true;
            host.FocusVisualStyle = null;
            host.Background = MediaBrushes.Transparent;
            AutomationProperties.SetName(host, label);

            Border focusFrame = new Border
            {
                CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                BorderBrush = MediaBrushes.Transparent,
                BorderThickness = new Thickness(2),
                Padding = new Thickness(2)
            };

            Border[] pills = new Border[options.Length];
            TextBlock[] texts = new TextBlock[options.Length];
            int cur = Math.Max(0, Math.Min(options.Length - 1, selectedIdx));

            Action<int, bool> select = delegate(int to, bool notify)
            {
                if (to < 0 || to >= pills.Length) return;
                cur = to;
                for (int k = 0; k < pills.Length; k++)
                {
                    bool sel = (k == cur);
                    pills[k].Background = sel ? AccentBrush : BgWindow;
                    pills[k].BorderBrush = sel ? AccentBrush : BorderSubtle;
                    texts[k].Foreground = sel ? OnAccentBrush : TextPrimary;
                }
                if (notify)
                {
                    pills[cur].BringIntoView();
                    if (onSelected != null) onSelected(cur);
                }
            };

            for (int i = 0; i < options.Length; i++)
            {
                int idx = i;
                Border b = new Border
                {
                    CornerRadius = new CornerRadius(DesignTokens.RadiusInput),
                    Padding = new Thickness(12, 6, 12, 6),
                    Margin = new Thickness(0, 0, DesignTokens.Space2, DesignTokens.Space1),
                    MaxWidth = 200,
                    Cursor = Cursors.Hand,
                    BorderThickness = new Thickness(1),
                    SnapsToDevicePixels = true
                };
                // Constant FontWeight avoids WrapPanel reflow jitter when selection changes!
                TextBlock t = Txt(options[i], DesignTokens.FontBody, TextPrimary, 1);
                b.Child = t;
                b.MouseEnter += delegate { if (cur != idx) b.Background = BgHoverBrush; };
                b.MouseLeave += delegate { if (cur != idx) b.Background = BgWindow; };
                b.MouseLeftButtonUp += delegate { host.Focus(); select(idx, true); };
                pills[i] = b;
                texts[i] = t;
                host.Children.Add(b);
            }

            host.GotKeyboardFocus += delegate { focusFrame.BorderBrush = AccentBrush; };
            host.LostKeyboardFocus += delegate { focusFrame.BorderBrush = MediaBrushes.Transparent; };
            host.PreviewKeyDown += delegate(object s, KeyEventArgs e)
            {
                int n = pills.Length;
                if (n == 0) return;
                int to = (e.Key == Key.Right) ? ((cur + 1) % n)
                    : (e.Key == Key.Left) ? ((cur + n - 1) % n)
                    : (e.Key == Key.Home) ? 0
                    : (e.Key == Key.End) ? (n - 1) : -1;
                if (to >= 0)
                {
                    select(to, true);
                    e.Handled = true;
                }
            };
            host.IsEnabledChanged += delegate { host.Opacity = host.IsEnabled ? 1.0 : 0.45; };

            select(cur, false);
            UIElement inner = scroll
                ? (UIElement)new ScrollViewer
                {
                    Content = host,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden
                }
                : (UIElement)host;
            focusFrame.Child = inner;
            block.Children.Add(focusFrame);
            parent.Children.Add(block);
            return host;
        }

        private StackPanel AddLiveSliderWithPills(
            StackPanel parent, string label, int minVal, int maxVal, int initVal, string unit,
            int[] quickValues, Action<int> onDraftChanged, Action<int> onCommitFinal, int step = 1)
        {
            if (step < 1) step = 1;
            string safeUnit = unit ?? "";
            Func<double, int> snap = delegate(double x)
            {
                int snapped = minVal + (int)Math.Round((x - minVal) / step) * step;
                if (snapped < minVal) snapped = minVal;
                if (snapped > maxVal) snapped = maxVal;
                return snapped;
            };

            StackPanel block = new StackPanel { Margin = new Thickness(0, DesignTokens.Space1, 0, DesignTokens.Space3), MinHeight = DesignTokens.RowLg };
            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 120 });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.Children.Add(Txt(label, DesignTokens.FontBody, TextPrimary, 2));

            // Pre-measure widest numeric string once so Auto column NEVER jitters during drag!
            int digits = Math.Max(minVal.ToString().Length, maxVal.ToString().Length);
            TextBlock valText = new TextBlock
            {
                Text = new string('0', digits) + safeUnit,
                FontSize = DesignTokens.FontBody,
                FontWeight = FontWeights.SemiBold,
                FontFamily = MonoFont,
                Foreground = AccentBrush,
                TextAlignment = TextAlignment.Right,
                Margin = new Thickness(DesignTokens.Space3, 0, 0, 0)
            };
            valText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            valText.MinWidth = valText.DesiredSize.Width;

            int last = snap(initVal);
            int sent = last;
            bool dragging = false;
            bool suppressCoalesce = false;
            valText.Text = last + safeUnit;
            Grid.SetColumn(valText, 1);
            header.Children.Add(valText);
            block.Children.Add(header);

            Slider slider = new Slider
            {
                Minimum = minVal,
                Maximum = maxVal,
                Value = last,
                TickFrequency = step,
                SmallChange = step,
                LargeChange = step * 5,
                IsSnapToTickEnabled = true,
                Margin = new Thickness(0, 0, 0, 6)
            };
            AutomationProperties.SetName(slider, label);
            AttachWheelPassThrough(slider);

            DispatcherTimer dragTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            dragTick.Tick += delegate
            {
                if (sent != last)
                {
                    sent = last;
                    if (onDraftChanged != null) onDraftChanged(last);
                }
            };

            slider.ValueChanged += delegate
            {
                int v = snap(slider.Value);
                if (v == last) return;
                last = v;
                valText.Text = v + safeUnit;
                if (dragging) return;
                if (suppressCoalesce)
                {
                    sent = v;
                    if (onCommitFinal != null) onCommitFinal(v);
                    return;
                }
                ScheduleSliderUpdate(
                    delegate { if (onDraftChanged != null) onDraftChanged(v); },
                    delegate { if (onCommitFinal != null) onCommitFinal(v); });
            };
            slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(delegate
            {
                dragging = true;
                dragTick.Start();
            }));
            slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(delegate
            {
                dragging = false;
                dragTick.Stop();
                sent = last;
                if (onCommitFinal != null) onCommitFinal(last);
            }));
            block.Children.Add(slider);

            if (quickValues != null && quickValues.Length > 0)
            {
                WrapPanel pills = new WrapPanel();
                for (int i = 0; i < quickValues.Length; i++)
                {
                    int qv = snap(quickValues[i]);
                    Border chip = new Border
                    {
                        CornerRadius = new CornerRadius(DesignTokens.RadiusPill),
                        Padding = new Thickness(10, 3, 10, 3),
                        Margin = new Thickness(0, 0, 6, 4),
                        Background = BgWindow,
                        BorderBrush = BorderSubtle,
                        BorderThickness = new Thickness(1),
                        Cursor = Cursors.Hand
                    };
                    chip.Child = Txt(qv + safeUnit, DesignTokens.FontCaption, TextPrimary, 1);
                    chip.MouseEnter += delegate { chip.Background = BgHoverBrush; };
                    chip.MouseLeave += delegate { chip.Background = BgWindow; };
                    chip.MouseLeftButtonUp += delegate
                    {
                        suppressCoalesce = true;
                        try
                        {
                            if (last == qv)
                            {
                                if (onCommitFinal != null) onCommitFinal(qv);
                            }
                            else
                            {
                                slider.Value = qv;
                            }
                        }
                        finally { suppressCoalesce = false; }
                    };
                    pills.Children.Add(chip);
                }
                block.Children.Add(pills);
            }
            parent.Children.Add(block);
            return block;
        }

        private static ControlTemplate _roundedBtnTemplate;

        private static ControlTemplate GetRoundedButtonTemplate()
        {
            if (_roundedBtnTemplate != null) return _roundedBtnTemplate;
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(DesignTokens.RadiusInput));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            bd.SetValue(Border.SnapsToDevicePixelsProperty, true);

            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            tpl.Seal();
            _roundedBtnTemplate = tpl;
            return tpl;
        }

        private static void SetActionButtonLabel(Button btn, string text)
        {
            if (btn == null) return;
            TextBlock tb = btn.Tag as TextBlock;
            if (tb != null) tb.Text = text;
            else btn.Content = text;
        }

        private Button CreateActionButton(string text, bool primary, string iconPath, bool danger = false)
        {
            MediaBrush restBg = primary ? AccentBrush : (danger ? DangerSoftBrush : BgCard);
            MediaBrush hoverBg = primary ? AccentHoverBrush : (danger ? DangerBorderBrush : SecondaryHoverBrush);
            MediaBrush fg = primary ? OnAccentBrush : (danger ? DangerBrush : TextPrimary);
            MediaBrush restBorder = primary ? AccentBrush : (danger ? DangerBorderBrush : BorderSubtle);
            StackPanel content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (!string.IsNullOrEmpty(iconPath))
            {
                System.Windows.Shapes.Path ic = CreateLinearIcon(iconPath, fg, 14.0);
                ic.Margin = new Thickness(0, 0, 6, 0);
                content.Children.Add(ic);
            }
            TextBlock lbl = Txt(text, DesignTokens.FontBody, fg, 1);
            lbl.FontWeight = primary ? FontWeights.SemiBold : FontWeights.Normal;
            lbl.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(lbl);

            Button btn = new Button
            {
                Content = content,
                Tag = lbl,
                Template = GetRoundedButtonTemplate(),
                Padding = new Thickness(16, 7, 16, 7),
                MinWidth = 88,
                Background = restBg,
                Foreground = fg,
                BorderBrush = restBorder,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand
            };
            AutomationProperties.SetName(btn, text ?? "");
            btn.MouseEnter += delegate { if (btn.IsEnabled) btn.Background = hoverBg; };
            btn.MouseLeave += delegate { btn.Background = restBg; };
            btn.GotKeyboardFocus += delegate { btn.BorderBrush = AccentBrush; btn.BorderThickness = new Thickness(2); };
            btn.LostKeyboardFocus += delegate { btn.BorderBrush = restBorder; btn.BorderThickness = new Thickness(1); };
            return btn;
        }
    }
}
