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
    /// <summary>
    /// Captures all non-appearance settings so changes can preview live on desktop immediately
    /// without writing config.json, and cleanly roll back on Revert or Discard (leaving shortcut Items untouched).
    /// </summary>
    public sealed class SystemSettingsSnapshot : IConfigurationPreviewBaseline
    {
        void IConfigurationPreviewBaseline.RestoreData(GlassDeskConfig cfg) { RestoreData(cfg); }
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

        internal void RestoreData(GlassDeskConfig cfg)
        {
            cfg.StartExpandedOnBoot = StartExpandedOnBoot;
            cfg.WindowGenieAnimationEnabled = WindowGenieAnimationEnabled;
            if (!string.Equals(cfg.SystemTaskbarMode ?? "keep", SystemTaskbarMode ?? "keep", StringComparison.OrdinalIgnoreCase))
            {
                cfg.SystemTaskbarMode = SystemTaskbarMode;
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

            if (cfg.Update == null) cfg.Update = UpdateSettings.CreateDefault();
            cfg.Update.AutoUpdateEnabled = UpdAuto;
            cfg.Update.CheckIntervalHours = UpdIntervalHours;
            cfg.Update.UseMirrorFallback = UpdUseMirror;

            cfg.Language = Language;
            if (cfg.FileBox != null)
            {
                cfg.FileBox.Visible = BoxVisible;
                cfg.FileBox.SidebarMode = BoxSidebarMode;
                cfg.FileBox.SidebarSide = BoxSidebarSide;
                cfg.FileBox.PinToDesktop = BoxPinToDesktop;
                cfg.FileBox.Locked = BoxLocked;
                cfg.FileBox.SortMode = BoxSortMode;
                cfg.FileBox.DropActionDefault = BoxDropActionDefault;
            }
            if (cfg.Docks == null) return;
            foreach (var d in cfg.Docks)
            {
                DockBehaviorSnapshot s;
                if (d == null || d.Id == null || !Docks.TryGetValue(d.Id, out s)) continue;
                d.Visible = s.Visible;
                d.DrawerMode = s.DrawerMode;
                d.PinToDesktop = s.PinToDesktop;
                d.Locked = s.Locked;
                d.HideAppNames = s.HideAppNames;
                d.ShowNameBadge = s.ShowNameBadge;
                d.LoopScrolling = s.LoopScrolling;
                d.StaticPagedMode = s.StaticPagedMode;
                d.Paused = s.Paused;
                d.Speed = s.Speed;
                d.Direction = s.Direction;
                d.AutoCollectAndRestoreDesktop = s.AutoCollectAndRestoreDesktop;
                d.WatchdogRestoreOnKill = s.WatchdogRestoreOnKill;
                d.AutoScaleToScreen = s.AutoScaleToScreen;
                d.ScalePercent = s.ScalePercent;
            }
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
}
