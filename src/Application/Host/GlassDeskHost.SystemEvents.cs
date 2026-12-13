using System;
using Microsoft.Win32;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
        private void StartSystemRuntimeMonitors()
        {
            _lastObservedSysDark = ThemeEngine.IsSystemDarkMode();
            if (!_systemEventsHooked)
            {
                try
                {
                    SystemEvents.SessionSwitch += OnSystemSessionSwitch;
                    SystemEvents.PowerModeChanged += OnSystemPowerModeChanged;
                    SystemEvents.DisplaySettingsChanged += OnSystemDisplaySettingsChanged;
                    SystemEvents.UserPreferenceChanged += OnSystemUserPreferenceChanged;
                    SystemEvents.TimeChanged += OnSystemTimeChanged;
                    _systemEventsHooked = true;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            }

            if (_fullscreenMonitorTimer == null)
            {
                _fullscreenMonitorTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background);
                _fullscreenMonitorTimer.Interval = TimeSpan.FromMilliseconds(1200);
                _fullscreenMonitorTimer.Tick += delegate
                {
                    if (!RenderPerformance.AvoidFullscreenFocus || RenderPerformance.IsPausedForLock)
                    {
                        for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].SetFullscreenSuppressed(false);
                        if (_boxWin != null) _boxWin.SetFullscreenSuppressed(false);
                        if (_musicWin != null) _musicWin.SetFullscreenSuppressed(false);
                        if (_clockWin != null) _clockWin.SetFullscreenSuppressed(false);
                        if (_aiQuotaWin != null) _aiQuotaWin.SetFullscreenSuppressed(false);
                        if (_sysMonWin != null) _sysMonWin.SetFullscreenSuppressed(false);
                        return;
                    }
                    for (int i = 0; i < _dockWins.Count; i++)
                    {
                        ConveyorWindow dw = _dockWins[i];
                        bool fs = dw.DockCfg.Visible && NativeMethods.IsMonitorOccupiedByFullscreenApp(dw.WindowHandlePublic);
                        dw.SetFullscreenSuppressed(fs);
                    }
                    if (_boxWin != null)
                    {
                        bool bfs = Config.FileBox.Visible && NativeMethods.IsMonitorOccupiedByFullscreenApp(_boxWin.WindowHandlePublic);
                        _boxWin.SetFullscreenSuppressed(bfs);
                    }
                    if (_musicWin != null && Config.MusicWidget != null)
                    {
                        bool mfs = Config.MusicWidget.Enabled && NativeMethods.IsMonitorOccupiedByFullscreenApp(_musicWin.WindowHandlePublic);
                        _musicWin.SetFullscreenSuppressed(mfs);
                    }
                    if (_clockWin != null && Config.ClockWidget != null)
                    {
                        bool cfs = Config.ClockWidget.Enabled && NativeMethods.IsMonitorOccupiedByFullscreenApp(_clockWin.WindowHandlePublic);
                        _clockWin.SetFullscreenSuppressed(cfs);
                    }
                    if (_aiQuotaWin != null && Config.AiQuotaWidget != null)
                    {
                        bool afs = Config.AiQuotaWidget.Enabled && NativeMethods.IsMonitorOccupiedByFullscreenApp(_aiQuotaWin.WindowHandlePublic);
                        _aiQuotaWin.SetFullscreenSuppressed(afs);
                    }
                    if (_sysMonWin != null && Config.SystemMonitorWidget != null)
                    {
                        bool sfs = Config.SystemMonitorWidget.Enabled && NativeMethods.IsMonitorOccupiedByFullscreenApp(_sysMonWin.WindowHandlePublic);
                        _sysMonWin.SetFullscreenSuppressed(sfs);
                    }
                };
                _fullscreenMonitorTimer.Start();
            }
        }

        private void StopSystemRuntimeMonitors()
        {
            if (_fullscreenMonitorTimer != null)
            {
                _fullscreenMonitorTimer.Stop();
                _fullscreenMonitorTimer = null;
            }
            if (_displayRecoverTimer != null)
            {
                _displayRecoverTimer.Stop();
                _displayRecoverTimer = null;
            }
            if (_systemEventsHooked)
            {
                try
                {
                    SystemEvents.SessionSwitch -= OnSystemSessionSwitch;
                    SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged;
                    SystemEvents.DisplaySettingsChanged -= OnSystemDisplaySettingsChanged;
                    SystemEvents.UserPreferenceChanged -= OnSystemUserPreferenceChanged;
                    SystemEvents.TimeChanged -= OnSystemTimeChanged;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                _systemEventsHooked = false;
            }
        }

        private void OnSystemSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e == null) return;
            bool lockEvt = (e.Reason == SessionSwitchReason.SessionLock || e.Reason == SessionSwitchReason.ConsoleDisconnect);
            bool unlockEvt = (e.Reason == SessionSwitchReason.SessionUnlock || e.Reason == SessionSwitchReason.ConsoleConnect);
            if (!lockEvt && !unlockEvt) return;
            BeginInvokeUI(delegate
            {
                RenderPerformance.SetSessionLocked(lockEvt);
                if (_sysMonWin != null) _sysMonWin.SyncSchedulerAndLoop();
                if (unlockEvt)
                {
                    ScheduleMonitorRecovery();
                }
            });
        }

        private void OnSystemPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e == null) return;
            if (e.Mode == PowerModes.StatusChange || e.Mode == PowerModes.Resume)
            {
                bool resumed = (e.Mode == PowerModes.Resume);
                BeginInvokeUI(delegate
                {
                    RenderPerformance.RefreshBatteryStatus();
                    if (resumed)
                    {
                        EvaluateStarryAndFestivalBoundary();
                        ScheduleNextDayNightCheck();
                    }
                    if (_settingsWin != null && _settingsWin.IsVisible)
                    {
                        _settingsWin.RefreshRuntimeStatusOnly();
                    }
                });
            }
        }

        private void OnSystemDisplaySettingsChanged(object sender, EventArgs e)
        {
            BeginInvokeUI(ScheduleMonitorRecovery);
        }

        private void OnSystemTimeChanged(object sender, EventArgs e)
        {
            BeginInvokeUI(delegate
            {
                EvaluateStarryAndFestivalBoundary();
                ScheduleNextDayNightCheck();
            });
        }

        private void OnSystemUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e == null) return;
            if (e.Category == UserPreferenceCategory.Desktop || e.Category == UserPreferenceCategory.Window || e.Category == UserPreferenceCategory.General)
            {
                BeginInvokeUI(delegate
                {
                    ScheduleMonitorRecovery();
                    // System theme follow strictly reads APPLIED Config (never unapplied Settings drafts!)
                    bool nowDark = ThemeEngine.IsSystemDarkMode();
                    if (nowDark != _lastObservedSysDark)
                    {
                        _lastObservedSysDark = nowDark;
                        if (HasAnyAppliedFollowSystemTheme())
                        {
                            ThemeEngine.ClearStyleCache();
                            ApplyThemeToAllDocks();
                            if (_boxWin != null) _boxWin.ApplyTheme();
                            if (Config.GlobalTheme != null && Config.GlobalTheme.SyncTaskbar && Config.GlobalTheme.FollowSystemTheme)
                            {
                                ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
                            }
                            UpdateTrayIconColor();
                        }
                    }
                });
            }
        }

        private bool HasAnyAppliedFollowSystemTheme()
        {
            if (Config == null) return false;
            if (Config.GlobalTheme != null && Config.GlobalTheme.FollowSystemTheme) return true;
            if (Config.FileBox != null && Config.FileBox.LocalTheme != null && Config.FileBox.LocalTheme.FollowSystemTheme) return true;
            if (Config.Docks != null)
            {
                for (int i = 0; i < Config.Docks.Count; i++)
                {
                    if (Config.Docks[i] != null && Config.Docks[i].LocalTheme != null && Config.Docks[i].LocalTheme.FollowSystemTheme) return true;
                }
            }
            return false;
        }

        private void ScheduleMonitorRecovery()
        {
            if (_displayRecoverTimer == null)
            {
                _displayRecoverTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background);
                _displayRecoverTimer.Interval = TimeSpan.FromMilliseconds(320);
                _displayRecoverTimer.Tick += delegate
                {
                    _displayRecoverTimer.Stop();
                    EnsureAllWidgetsVisibleOnMonitors(false);
                    SystemTaskbarManager.EnforceHiddenGuardIfNeeded();
                };
            }
            _displayRecoverTimer.Stop();
            _displayRecoverTimer.Start();
        }
    }
}
