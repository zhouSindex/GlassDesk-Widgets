using System;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
        internal void OpenWidgetSettings(string sectionKey)
        {
            OpenSettingsWindow(SettingsWindow.TabWidgets);
            if (_settingsWin != null) _settingsWin.RevealSetting(L.T(sectionKey));
        }

        public void OpenSettingsWindow(int initialTab)
        {
            OpenSettingsWindow(initialTab, null);
        }

        public void OpenSettingsWindow(int initialTab, string dockId)
        {
            OpenSettingsWindowForTarget(initialTab, null, dockId);
        }

        public void OpenSettingsWindowForTarget(int initialTab, string targetKey, string dockId)
        {
            if (_settingsWin != null && _settingsWin.IsLoaded)
            {
                if (!string.IsNullOrEmpty(dockId)) _settingsWin.SelectDockById(dockId);
                if (!string.IsNullOrEmpty(targetKey)) _settingsWin.SelectEditingTarget(targetKey);
                _settingsWin.SelectTab(initialTab);
                if (!_settingsWin.IsVisible) _settingsWin.Show();
                try { _settingsWin.Activate(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                return;
            }

            SetExternalGuardAllDocks(true);
            if (_boxWin != null) _boxWin.SetExternalDialogGuard(true);

            _settingsWin = new SettingsWindow(this, initialTab, dockId);
            if (!string.IsNullOrEmpty(targetKey)) _settingsWin.SelectEditingTarget(targetKey);
            _settingsWin.Closed += delegate
            {
                _settingsWin = null;
                SetExternalGuardAllDocks(false);
                if (_boxWin != null) _boxWin.SetExternalDialogGuard(false);
            };
            _settingsWin.Show();
            try { _settingsWin.Activate(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
        }

        public void OpenSettingsWithThemePreview(string targetKey, ThemeSettings previewTheme, bool syncAll, bool syncTaskbar)
        {
            string tk = string.IsNullOrEmpty(targetKey) ? "global" : targetKey;
            string dockId = tk.StartsWith("dock:", StringComparison.OrdinalIgnoreCase) ? tk.Substring(5) : null;
            OpenSettingsWindowForTarget(SettingsWindow.TabAppearance, tk, dockId);
            if (_settingsWin != null)
            {
                _settingsWin.StageThemePreview(tk, previewTheme, syncAll, syncTaskbar);
            }
        }

        public void OpenSettingsWithFestivalPreview(bool enabled, string mode)
        {
            OpenSettingsWindowForTarget(SettingsWindow.TabAppearance, "global", null);
            if (_settingsWin != null)
            {
                _settingsWin.StageFestivalPreview(enabled, mode);
            }
        }

        public void OpenSettingsWithDockVisualPreview(string dockId, double? cornerRadius, bool? waterReflection, string reflectionQuality)
        {
            ConveyorWindow dw = FindDockById(dockId) ?? DockWin;
            string tk = (dw != null && dw.DockCfg.UseCustomStyle) ? ("dock:" + dw.DockCfg.Id) : "global";
            OpenSettingsWindowForTarget(SettingsWindow.TabAppearance, tk, dw != null ? dw.DockCfg.Id : dockId);
            if (_settingsWin != null)
            {
                _settingsWin.StageDockVisualPreview(dw != null ? dw.DockCfg.Id : dockId, cornerRadius, waterReflection, reflectionQuality);
            }
        }

        public void ApplyRecommendedMinimalStyle()
        {
            bool keepSyncTb = (Config.GlobalTheme == null) ? true : Config.GlobalTheme.SyncTaskbar;
            ThemeSettings rec = ThemeSettings.CreateDefault();
            rec.SyncTaskbar = keepSyncTb;
            Config.GlobalTheme = rec.Clone();
            Config.FileBox.LocalTheme = rec.Clone();
            if (Config.Festival == null) Config.Festival = FestivalSettings.CreateDefault();
            Config.Festival.Enabled = false;
            FestivalEngine.ActiveSettings = Config.Festival;

            for (int i = 0; i < Config.Docks.Count; i++)
            {
                DockSettings d = Config.Docks[i];
                d.UseCustomStyle = false;
                d.LocalTheme = rec.Clone();
                d.HideAppNames = true;
                d.WaterReflection = false;
                d.CornerRadius = 23.0;
            }
            AppDataStore.Save(Config);

            for (int i = 0; i < _dockWins.Count; i++)
            {
                ConveyorWindow dw = _dockWins[i];
                dw.SetHideAppNames(true);
                dw.ApplyReflectionSettings(false, dw.DockCfg.ReflectionQuality);
                dw.SetCornerRadius(23.0, false);
                dw.ApplyTheme();
            }
            if (_boxWin != null) _boxWin.ApplyTheme();
            if (Config.GlobalTheme.SyncTaskbar)
            {
                ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
            }
            UpdateTrayIconColor();
            NotifySettingsChanged();
        }

        public void ResetPreferencesToDefaults()
        {
            ThemeSettings defTheme = ThemeSettings.CreateDefault();
            Config.GlobalTheme = defTheme.Clone();
            Config.FileBox.LocalTheme = defTheme.Clone();
            Config.Festival = FestivalSettings.CreateDefault();
            FestivalEngine.ActiveSettings = Config.Festival;

            for (int i = 0; i < Config.Docks.Count; i++)
            {
                DockSettings d = Config.Docks[i];
                d.UseCustomStyle = false;
                d.ShowNameBadge = false;
                d.HideAppNames = true;
                d.LocalTheme = defTheme.Clone();
                d.Width = (i == 0) ? 879 : 680;
                d.Speed = 48.0;
                d.Direction = 1;
                d.CornerRadius = 23.0;
                d.WaterReflection = false;
                d.ReflectionQuality = "high";
                d.LoopScrolling = false;
                d.StaticPagedMode = false;
                d.Paused = false;
                d.Locked = true;
                d.PinToDesktop = true;
            }

            Config.FileBox.Locked = false;
            Config.FileBox.PinToDesktop = true;
            Config.FileBox.SortMode = "folders_recent";
            Config.Performance = PerformanceSettings.CreateDefault();
            Config.PerformancePreset = Config.Performance.Preset;
            RenderPerformance.ApplySettings(Config.Performance);

            AppDataStore.Save(Config);

            for (int i = 0; i < _dockWins.Count; i++)
            {
                ConveyorWindow dw = _dockWins[i];
                dw.SetDrawerMode(false, false);
                dw.SetHideAppNames(true);
                dw.SetDockWidth(dw.DockCfg.Width);
                dw.ApplyReflectionSettings(false, "high");
                dw.SetCornerRadius(23.0, false);
                dw.SetScrollMode(false, false);
                dw.SetLocked(true);
                dw.RefreshNameBadge();
                dw.ApplyPinMode();
                dw.ApplyTheme();
            }
            if (_boxWin != null)
            {
                _boxWin.SetSidebarMode(true, "right", false);
                _boxWin.SetSortMode("folders_recent");
                _boxWin.ApplyPinMode();
                _boxWin.ApplyTheme();
            }
            if (Config.GlobalTheme.SyncTaskbar)
            {
                ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
            }
            UpdateTrayIconColor();
        }
    }
}
