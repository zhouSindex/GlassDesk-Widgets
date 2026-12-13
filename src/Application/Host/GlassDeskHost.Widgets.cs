using System;
using System.Windows;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
        public void RefreshAllWidgetsFromConfig()
        {
            ThemeEngine.ClearStyleCache();
            FestivalEngine.ActiveSettings = Config.Festival;
            RenderPerformance.ApplySettings(Config.Performance);
            ApplyThemeToAllDocks();
            if (_boxWin != null) _boxWin.ApplyTheme();
            if (Config.GlobalTheme != null && Config.GlobalTheme.SyncTaskbar)
            {
                ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
            }
            UpdateTrayIconColor();
            NotifySettingsChanged();
        }

        public void SetDockVisible(bool visible)
        {
            SetDockVisible(DockWin, visible);
        }

        public void SetDockVisible(ConveyorWindow win, bool visible)
        {
            if (win == null) return;
            win.DockCfg.Visible = visible;
            AppDataStore.Save(Config);
            win.SetVisibleByHost(visible);
        }

        public void SetFileBoxVisible(bool visible)
        {
            Config.FileBox.Visible = visible;
            AppDataStore.Save(Config);
            if (_boxWin == null) return;
            _boxWin.SetVisibleByHost(visible);
        }

        public void SetMusicWidgetEnabled(bool enabled)
        {
            if (Config.MusicWidget == null) Config.MusicWidget = MusicWidgetSettings.CreateDefault();
            Config.MusicWidget.Enabled = enabled;
            AppDataStore.Save(Config);
            if (_musicWin != null)
            {
                if (enabled)
                {
                    _musicWin.Show();
                    _musicWin.ApplyTheme();
                    _musicWin.ApplyLanguage();
                }
                else
                {
                    _musicWin.Hide();
                }
            }
            NotifySettingsChanged();
        }

        public void SetClockWidgetEnabled(bool enabled)
        {
            if (Config.ClockWidget == null) Config.ClockWidget = ClockWidgetSettings.CreateDefault();
            Config.ClockWidget.Enabled = enabled;
            AppDataStore.Save(Config);
            if (_clockWin != null)
            {
                if (enabled)
                {
                    _clockWin.Show();
                    _clockWin.ApplyTheme();
                    _clockWin.ApplyLanguage();
                }
                else
                {
                    _clockWin.Hide();
                }
            }
            NotifySettingsChanged();
        }

        public void SetAiQuotaWidgetEnabled(bool enabled)
        {
            if (Config.AiQuotaWidget == null) Config.AiQuotaWidget = AiQuotaWidgetSettings.CreateDefault();
            Config.AiQuotaWidget.Enabled = enabled;
            AppDataStore.Save(Config);
            if (_aiQuotaWin != null)
            {
                if (enabled)
                {
                    _aiQuotaWin.Show();
                    _aiQuotaWin.ApplyTheme(false);
                    _aiQuotaWin.ApplyLanguage();
                    if (Config.AiQuotaWidget.AutoSyncLocalCli) _aiQuotaWin.TriggerPollNow();
                }
                else
                {
                    _aiQuotaWin.Hide();
                }
            }
            NotifySettingsChanged();
        }

        public void SetSystemMonitorWidgetEnabled(bool enabled)
        {
            if (Config.SystemMonitorWidget == null) Config.SystemMonitorWidget = SystemMonitorWidgetSettings.CreateDefault();
            Config.SystemMonitorWidget.Enabled = enabled;
            AppDataStore.Save(Config);
            if (_sysMonWin != null)
            {
                if (enabled)
                {
                    _sysMonWin.Show();
                    _sysMonWin.ApplyTheme(false);
                    _sysMonWin.ApplyLanguage();
                    _sysMonWin.SyncSchedulerAndLoop();
                }
                else
                {
                    _sysMonWin.Hide();
                }
            }
            NotifySettingsChanged();
        }

        public void ReleaseIdleCachesForMemoryOptimize()
        {
            ThemeEngine.ClearAllBrushCaches();
        }

        public void SetAllPinMode(bool pinToDesktop)
        {
            for (int i = 0; i < Config.Docks.Count; i++) Config.Docks[i].PinToDesktop = pinToDesktop;
            Config.FileBox.PinToDesktop = pinToDesktop;
            if (Config.MusicWidget != null) Config.MusicWidget.PinToDesktop = pinToDesktop;
            if (Config.ClockWidget != null) Config.ClockWidget.PinToDesktop = pinToDesktop;
            if (Config.AiQuotaWidget != null) Config.AiQuotaWidget.PinToDesktop = pinToDesktop;
            if (Config.SystemMonitorWidget != null) Config.SystemMonitorWidget.PinToDesktop = pinToDesktop;
            AppDataStore.Save(Config);
            for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].ApplyPinMode();
            if (_boxWin != null) _boxWin.ApplyPinMode();
            if (_musicWin != null) _musicWin.ApplyPinMode();
            if (_clockWin != null) _clockWin.ApplyPinMode();
            if (_aiQuotaWin != null) _aiQuotaWin.ApplyPinMode();
            if (_sysMonWin != null) _sysMonWin.ApplyPinMode();
        }

        public void ResetAllPositions()
        {
            Rect wa = SystemParameters.WorkArea;
            for (int i = 0; i < _dockWins.Count; i++)
            {
                ConveyorWindow dw = _dockWins[i];
                if (dw.DockCfg.DrawerMode) dw.SetDrawerMode(false, false);
                dw.Left = Math.Round(wa.Left + (wa.Width - dw.Width) * 0.5);
                dw.Top = Math.Round(wa.Top + 14.0 + (i * 112.0));
                dw.DockCfg.Left = dw.Left;
                dw.DockCfg.Top = dw.Top;
            }
            if (_clockWin != null) _clockWin.PositionFromConfig(true);
            if (_musicWin != null) _musicWin.PositionFromConfig(true);
            if (_aiQuotaWin != null) _aiQuotaWin.PositionFromConfig(true);
            if (_sysMonWin != null) _sysMonWin.PositionFromConfig(true);
            AppDataStore.Save(Config);
            if (_boxWin != null) _boxWin.SnapToTopRight();
        }

        public void BringVisibleToFrontTemporarily()
        {
            SetAllPinMode(false);
            for (int i = 0; i < _dockWins.Count; i++)
            {
                ConveyorWindow dw = _dockWins[i];
                if (!dw.DockCfg.Visible) continue;
                if (dw.DockCfg.DrawerMode) dw.ExpandDrawer(true, false);
                else { dw.Show(); dw.Activate(); }
            }
            if (Config.FileBox.Visible && _boxWin != null)
            {
                if (Config.FileBox.SidebarMode) _boxWin.ExpandSidebar(true, false);
                else { _boxWin.Show(); _boxWin.Activate(); }
            }
            if (Config.ClockWidget != null && Config.ClockWidget.Enabled && _clockWin != null)
            {
                _clockWin.Show();
                _clockWin.Activate();
            }
            if (Config.MusicWidget != null && Config.MusicWidget.Enabled && _musicWin != null)
            {
                _musicWin.Show();
                _musicWin.Activate();
            }
            if (Config.AiQuotaWidget != null && Config.AiQuotaWidget.Enabled && _aiQuotaWin != null)
            {
                _aiQuotaWin.Show();
                _aiQuotaWin.Activate();
            }
            if (Config.SystemMonitorWidget != null && Config.SystemMonitorWidget.Enabled && _sysMonWin != null)
            {
                _sysMonWin.Show();
                _sysMonWin.Activate();
            }
        }
    }
}
