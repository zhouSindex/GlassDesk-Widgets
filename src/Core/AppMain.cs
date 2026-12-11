using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Threading;
using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace GlassDesk
{
    public class GlassDeskHost
    {
        public GlassDeskConfig Config { get; private set; }
        private List<ConveyorWindow> _dockWins = new List<ConveyorWindow>();
        private FileBoxWindow _boxWin;
        private MusicWidgetWindow _musicWin;
        private ClockWidgetWindow _clockWin;
        private AiQuotaWidgetWindow _aiQuotaWin;
        private SettingsWindow _settingsWin;
        private Forms.NotifyIcon _trayIcon;

        internal List<ConveyorWindow> DockWins { get { return _dockWins; } }
        internal ConveyorWindow DockWin { get { return (_dockWins.Count > 0) ? _dockWins[0] : null; } }
        internal FileBoxWindow BoxWin { get { return _boxWin; } }
        internal MusicWidgetWindow MusicWin { get { return _musicWin; } }
        internal ClockWidgetWindow ClockWin { get { return _clockWin; } }
        internal AiQuotaWidgetWindow AiQuotaWin { get { return _aiQuotaWin; } }

        internal ConveyorWindow FindDockById(string dockId)
        {
            if (string.IsNullOrEmpty(dockId)) return DockWin;
            for (int i = 0; i < _dockWins.Count; i++)
            {
                if (string.Equals(_dockWins[i].DockCfg.Id, dockId, StringComparison.OrdinalIgnoreCase))
                {
                    return _dockWins[i];
                }
            }
            return DockWin;
        }

        private void ApplyThemeToAllDocks()
        {
            for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].ApplyTheme();
            if (_musicWin != null) _musicWin.ApplyTheme();
            if (_clockWin != null) _clockWin.ApplyTheme();
            if (_aiQuotaWin != null) _aiQuotaWin.ApplyTheme();
        }

        private void SetExternalGuardAllDocks(bool active)
        {
            for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].SetExternalDialogGuard(active);
        }

        public void NotifySettingsChanged()
        {
            if (_settingsWin != null && _settingsWin.IsVisible)
            {
                _settingsWin.RefreshFromExternalChange();
            }
        }
        private Forms.ContextMenuStrip _trayMenu;
        private System.Windows.Threading.DispatcherTimer _taskbarDebounceTimer;
        private string _pendingTaskbarHex = null;
        private System.Windows.Threading.DispatcherTimer _fullscreenMonitorTimer;
        private System.Windows.Threading.DispatcherTimer _displayRecoverTimer;
        private bool _systemEventsHooked = false;
        private bool _lastObservedStarryDay = false;
        private string _lastObservedAutoFestKey = "";
        private bool _lastObservedSysDark = false;
        private IntPtr _lastTrayHIcon = IntPtr.Zero;
        private uint _lastTrayRgbKey = 0xFFFFFFFFu;

        private bool _hasRestoredOnExit = false;
        private bool _suppressRestoreOnExit = false;
        public AutoUpdater Updater { get; private set; }

        public void Start()
        {
            Start(null);
        }

        public void Start(string[] args)
        {
            string updatedFrom = null;
            string updatedTo = null;
            bool updateFailed = false;
            bool isFirstInstallDone = false;
            bool isRepairDone = false;
            bool isSilentAutostart = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    if (string.Equals(args[i], "--updated-from", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        updatedFrom = args[++i];
                    }
                    else if (string.Equals(args[i], "--updated-to", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    {
                        updatedTo = args[++i];
                    }
                    else if (string.Equals(args[i], "--update-failed", StringComparison.OrdinalIgnoreCase))
                    {
                        updateFailed = true;
                    }
                    else if (string.Equals(args[i], "--first-install-done", StringComparison.OrdinalIgnoreCase))
                    {
                        isFirstInstallDone = true;
                    }
                    else if (string.Equals(args[i], "--repair-done", StringComparison.OrdinalIgnoreCase))
                    {
                        isRepairDone = true;
                    }
                    else if (string.Equals(args[i], "--autostart", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(args[i], "--silent", StringComparison.OrdinalIgnoreCase))
                    {
                        isSilentAutostart = true;
                    }
                }
            }

            // Group B2: Do NOT delete .bak until full healthy initialization finishes!
            string curExeAtBoot = "";
            try { curExeAtBoot = Process.GetCurrentProcess().MainModule.FileName; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            PendingUpdateHealthRecord pendingUpd;
            if (!updateFailed && AutoUpdater.RecordStartupAttemptAndCheckRollbackNeeded(curExeAtBoot, out pendingUpd))
            {
                string rbErr;
                if (AutoUpdater.RollbackFromBackup(curExeAtBoot, out rbErr))
                {
                    try
                    {
                        ProcessStartInfo rbPsi = new ProcessStartInfo(curExeAtBoot, "--update-failed");
                        rbPsi.UseShellExecute = true;
                        Process.Start(rbPsi);
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                    if (Application.Current != null) Application.Current.Shutdown();
                    return;
                }
            }

            // Group E4: Self-repair HKCU Run startup path if portable exe was moved to a new directory
            DisplayPositionHelper.EnsureAutostartRegistryPathUpToDate(curExeAtBoot);

            Config = AppDataStore.Load();
            FestivalEngine.ActiveSettings = Config.Festival;
            RenderPerformance.ApplySettings(Config.Performance);
            bool wasFreshInstall = !Config.Initialized;

            if (!Config.Initialized)
            {
                string curExe = "";
                try { curExe = Process.GetCurrentProcess().MainModule.FileName; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                QuickFirstRunWizardWindow quickWiz = new QuickFirstRunWizardWindow(Config);
                bool? qRes = quickWiz.ShowDialog();
                if (qRes == true && quickWiz.CompletedSuccessfully)
                {
                    // Group E4: Self-repair HKCU Run startup path if portable exe was moved to a new directory
            DisplayPositionHelper.EnsureAutostartRegistryPathUpToDate(curExeAtBoot);

            Config = AppDataStore.Load();
                    FestivalEngine.ActiveSettings = Config.Festival;
                    RenderPerformance.ApplySettings(Config.Performance);
                    isFirstInstallDone = true;
                }
                else if (quickWiz.RequestedFullWizard)
                {
                    SetupWizardWindow wiz = new SetupWizardWindow(Config, curExe, false, false);
                    bool? wizRes = wiz.ShowDialog();
                    if (wizRes == true && wiz.CompletedSuccessfully)
                    {
                        if (wiz.ShouldLaunchInstalledTarget && !string.IsNullOrEmpty(wiz.InstalledTargetExePath))
                        {
                            try
                            {
                                ProcessStartInfo psi = new ProcessStartInfo(wiz.InstalledTargetExePath, "--first-install-done");
                                psi.UseShellExecute = true;
                                Process.Start(psi);
                            }
                            catch (Exception ex) { AppLog.Swallow(ex, "App.LaunchInstalled"); }
                            if (Application.Current != null) Application.Current.Shutdown();
                            return;
                        }
                        // Group E4: Self-repair HKCU Run startup path if portable exe was moved to a new directory
            DisplayPositionHelper.EnsureAutostartRegistryPathUpToDate(curExeAtBoot);

            Config = AppDataStore.Load();
                        FestivalEngine.ActiveSettings = Config.Festival;
                        RenderPerformance.ApplySettings(Config.Performance);
                        isFirstInstallDone = true;
                    }
                    else
                    {
                        QuickFirstRunWizardWindow.ApplySkippedDefaultPreset(Config);
                        AppDataStore.Save(Config);
                        FestivalEngine.ActiveSettings = Config.Festival;
                        RenderPerformance.ApplySettings(Config.Performance);
                    }
                }
                else
                {
                    // Cancelled / skipped first-run wizard: apply curated BTTH Flame Lotus default preset cleanly without touching desktop icons
                    QuickFirstRunWizardWindow.ApplySkippedDefaultPreset(Config);
                    AppDataStore.Save(Config);
                    FestivalEngine.ActiveSettings = Config.Festival;
                    RenderPerformance.ApplySettings(Config.Performance);
                }
            }
            else if (Config.Dock.AutoCollectAndRestoreDesktop)
            {
                AutoCollectDesktopShortcutsOnStartup();
            }

            if (Application.Current != null)
            {
                Application.Current.SessionEnding += delegate
                {
                    DesktopWatchdog.SignalCleanExit();
                    if (!_suppressRestoreOnExit)
                    {
                        SystemTaskbarManager.RestoreOriginalTaskbarState();
                        ThemeEngine.RestoreTaskbar(false, false);
                    }
                    AppDataStore.FlushSave();
                    RestoreCollectedShortcutsOnExit();
                };
                Application.Current.Exit += delegate
                {
                    DesktopWatchdog.SignalCleanExit();
                    if (!_suppressRestoreOnExit)
                    {
                        SystemTaskbarManager.RestoreOriginalTaskbarState();
                        ThemeEngine.RestoreTaskbar(false, true);
                    }
                    AppDataStore.FlushSave();
                    RestoreCollectedShortcutsOnExit();
                };
            }

            DataSafetyManager.WriteInstanceLock(Config);
            StartExternalExitListener();
            AppWindowTracker.StartForegroundHook();
            // Apply saved Windows System Taskbar mode (or clean up any orphan backup if mode == keep)
            SystemTaskbarManager.ApplyMode(Config.SystemTaskbarMode);
            SystemTaskbarManager.RegisterEmergencyRestoreHotkey(delegate
            {
                BeginInvokeUI(delegate
                {
                    if (Config != null)
                    {
                        Config.SystemTaskbarMode = SystemTaskbarManager.ModeKeep;
                        AppDataStore.Save(Config);
                    }
                    SyncWatchdogState();
                    NotifySettingsChanged();
                    DesignTokens.ShowToast(L.T("sys_tb_restored_toast"), null, null, 4500);
                });
            });
            SyncWatchdogState();

            _dockWins.Clear();
            if (Config.Docks == null || Config.Docks.Count == 0)
            {
                Config.Docks = new List<DockSettings> { Config.Dock ?? DockSettings.CreateDefault() };
            }
            for (int i = 0; i < Config.Docks.Count; i++)
            {
                DockSettings dCfg = Config.Docks[i];
                ConveyorWindow dw = new ConveyorWindow(this, dCfg);
                _dockWins.Add(dw);
            }
            _boxWin = new FileBoxWindow(this);
            _clockWin = new ClockWidgetWindow(this);
            _musicWin = new MusicWidgetWindow(this);
            _aiQuotaWin = new AiQuotaWidgetWindow(this);

            bool foldOnSilentBoot = isSilentAutostart && !Config.StartExpandedOnBoot;
            for (int i = 0; i < _dockWins.Count; i++)
            {
                ConveyorWindow dw = _dockWins[i];
                if (dw.DockCfg.Visible)
                {
                    if (dw.DockCfg.DrawerMode || foldOnSilentBoot) dw.StartInDrawerCollapsed();
                    else dw.Show();
                }
            }
            if (Config.FileBox.Visible)
            {
                if (Config.FileBox.SidebarMode || foldOnSilentBoot) _boxWin.StartInSidebarCollapsed();
                else _boxWin.Show();
            }
            if (Config.ClockWidget != null && Config.ClockWidget.Enabled && !foldOnSilentBoot)
            {
                _clockWin.Show();
            }
            if (Config.MusicWidget != null && Config.MusicWidget.Enabled && !foldOnSilentBoot)
            {
                _musicWin.Show();
            }
            if (Config.AiQuotaWidget != null && Config.AiQuotaWidget.Enabled && !foldOnSilentBoot)
            {
                _aiQuotaWin.Show();
            }

            for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].ApplyLanguage();
            if (_boxWin != null) _boxWin.ApplyLanguage();
            if (_clockWin != null) _clockWin.ApplyLanguage();
            if (_musicWin != null) _musicWin.ApplyLanguage();
            if (_aiQuotaWin != null) _aiQuotaWin.ApplyLanguage();

            SetupTrayIcon();

            // Sync bottom Windows taskbar immediately on startup (or clean up any stale native backup if disabled)
            if (Config.GlobalTheme != null && Config.GlobalTheme.SyncTaskbar)
            {
                ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
            }
            else
            {
                ThemeEngine.RestoreTaskbarAsync(false);
            }

            Updater = new AutoUpdater(this);
            Updater.StartScheduler();
            RenderPerformance.RefreshBatteryStatus();
            StartStarryPhaseMonitor();
            StartSystemRuntimeMonitors();

            if (AppDataStore.ConfigRecoveredFromBackup)
            {
                ShowTrayBalloon(L.T("cfg_warn_title"), L.T("cfg_warn_recovered_bak"));
            }
            else if (AppDataStore.ConfigRecoveryLockActive)
            {
                ShowTrayBalloon(L.T("cfg_warn_title"), L.F("cfg_warn_corrupt_locked", Path.GetFileName(AppDataStore.ConfigCorruptQuarantinePath ?? "")));
            }
            else if (AppDataStore.ConfigReadOnlyBecauseNewerSchema)
            {
                ShowTrayBalloon(L.T("cfg_warn_title"), L.T("cfg_warn_newer_schema"));
            }

            // Show concise What's New dialog once right after upgrading from an older version
            bool freshBoot = wasFreshInstall || isFirstInstallDone;
            if (freshBoot)
            {
                if (Config != null && Config.Update != null && string.IsNullOrEmpty(Config.Update.LastSeenWhatsNewVersion))
                {
                    Config.Update.LastSeenWhatsNewVersion = AppInfo.Version;
                    AppDataStore.Save(Config);
                }
            }
            else if (!isSilentAutostart && WhatsNewWindow.ShouldAutoShowOnStartup(Config, false, AppInfo.Version))
            {
                AppScheduler.ScheduleOnce("whats_new_upgrade", TimeSpan.FromMilliseconds(950), delegate
                {
                    OpenWhatsNewDialog();
                });
            }
            else if (!string.IsNullOrEmpty(updatedFrom))
            {
                string showVer = !string.IsNullOrEmpty(updatedTo) ? updatedTo : AppInfo.Version;
                ShowTrayBalloon(L.T("upd_balloon_title"), L.F("upd_balloon_success", showVer));
            }
            else if (updateFailed)
            {
                ShowTrayBalloon(L.T("upd_balloon_title"), L.T("upd_balloon_rollback"));
            }
            else if (!isSilentAutostart)
            {
                ShowTrayBalloon(L.T("balloon_title"), L.T("balloon_text"));
            }

            bool isUpdateRestart = !string.IsNullOrEmpty(updatedFrom) || updateFailed;
            if (!updateFailed)
            {
                // B2: Only mark update healthy & remove .bak AFTER config, widgets, and tray are fully up!
                AutoUpdater.MarkUpdateHealthyAndCleanupBackup(Config);
            }
            if (!isSilentAutostart && Config != null && Config.Festival != null
                && !Config.Festival.BtthIntroSeen && Config.Festival.EasterEggsEnabled
                && FestivalEngine.IsBtthKey(FestivalEngine.ResolveActiveFestivalKey(Config.Festival)))
            {
                AppScheduler.ScheduleOnce("btth_first_intro", TimeSpan.FromMilliseconds(650), delegate
                {
                    TryTriggerBtthFirstIntroIfNeeded();
                });
            }
            ScheduleSupportPromptEvaluation(isFirstInstallDone, isRepairDone, isUpdateRestart, isSilentAutostart);
        }

        private void ScheduleSupportPromptEvaluation(bool isFirstInstallDone, bool isRepair, bool isUpdateRestart, bool isSilentAutostart)
        {
            System.Windows.Threading.DispatcherTimer t = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background);
            t.Interval = TimeSpan.FromMilliseconds(2400);
            t.Tick += delegate
            {
                t.Stop();
                try
                {
                    bool fsOccupied = NativeMethods.IsAnyMonitorOccupiedByFullscreenApp();
                    string reason;
                    bool shouldShow = SupportPromptManager.EvaluateLaunchPrompt(
                        Config,
                        isFirstInstallDone,
                        isRepair,
                        isUpdateRestart,
                        isSilentAutostart,
                        fsOccupied,
                        out reason);
                    AppDataStore.Save(Config);
                    if (shouldShow)
                    {
                        SetExternalGuardAllDocks(true);
                        if (_boxWin != null) _boxWin.SetExternalDialogGuard(true);
                        try
                        {
                            SupportInviteDialog dlg = new SupportInviteDialog(reason, Config.SessionLaunchCount);
                            dlg.ShowDialog();
                            SupportPromptManager.ApplyUserChoice(Config, dlg.SelectedState);
                            AppDataStore.Save(Config);
                        }
                        finally
                        {
                            SetExternalGuardAllDocks(false);
                            if (_boxWin != null) _boxWin.SetExternalDialogGuard(false);
                        }
                    }
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            };
            t.Start();
        }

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

        public void OpenSetupWizardDialog(bool isRepair)
        {
            string curExe = "";
            try { curExe = Process.GetCurrentProcess().MainModule.FileName; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            SetExternalGuardAllDocks(true);
            if (_boxWin != null) _boxWin.SetExternalDialogGuard(true);
            try
            {
                SetupWizardWindow wiz = new SetupWizardWindow(Config, curExe, Config.InstalledMode, isRepair);
                bool? res = wiz.ShowDialog();
                if (res == true && wiz.CompletedSuccessfully)
                {
                    if (wiz.ShouldLaunchInstalledTarget && !string.IsNullOrEmpty(wiz.InstalledTargetExePath))
                    {
                        string target = wiz.InstalledTargetExePath;
                        string flag = (isRepair || wiz.Draft.IsUpgrade) ? "--repair-done" : "--first-install-done";
                        ShutdownInternal(true);
                        try
                        {
                            ProcessStartInfo psi = new ProcessStartInfo(target, flag);
                            psi.UseShellExecute = true;
                            Process.Start(psi);
                        }
                        catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                        return;
                    }
                    SyncWatchdogState();
                    RefreshAllWidgetsFromConfig();
                    if (DockWin != null) DockWin.ReloadDockItems();
                }
            }
            finally
            {
                SetExternalGuardAllDocks(false);
                if (_boxWin != null) _boxWin.SetExternalDialogGuard(false);
            }
        }

        public void ShowTrayBalloon(string title, string text)
        {
            if (_trayIcon == null) return;
            try
            {
                _trayIcon.BalloonTipTitle = title ?? AppInfo.ShortVersion;
                _trayIcon.BalloonTipText = text ?? "";
                _trayIcon.BalloonTipIcon = Forms.ToolTipIcon.Info;
                _trayIcon.ShowBalloonTip(4000);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
        }

        public void UpdatePerformanceSettings(int targetFps, bool smoothMode, bool deferredSave)
        {
            if (Config.Performance == null) Config.Performance = PerformanceSettings.CreateDefault();
            Config.Performance.TargetFps = RenderPerformance.NormalizeTargetFps(targetFps);
            Config.Performance.SmoothMode = smoothMode;
            RenderPerformance.ApplyManualFpsToSettings(Config.Performance, Config.Performance.TargetFps);
            Config.PerformancePreset = Config.Performance.Preset;
            // Honor explicit manual FPS change during current battery session instead of leaving user stuck in 30 FPS
            if (RenderPerformance.IsOnBatteryPower && (Config.Performance.TargetFps == 0 || Config.Performance.TargetFps > 30))
            {
                RenderPerformance.SetBatteryLowPowerBypassedForSession(true);
            }
            RenderPerformance.ApplySettings(Config.Performance);
            if (deferredSave) AppDataStore.SaveDeferred(Config, 300);
            else AppDataStore.Save(Config);
        }

        public void ApplyPerformancePreset(string presetKey)
        {
            if (Config.Performance == null) Config.Performance = PerformanceSettings.CreateDefault();
            RenderPerformance.ApplyPresetToSettings(Config.Performance, presetKey);
            Config.PerformancePreset = Config.Performance.Preset;
            // Honor user's explicit tier click immediately on battery; re-arms automatically on next AC plug/unplug
            bool isLow = string.Equals(Config.Performance.Preset, RenderPerformance.TierLow, StringComparison.OrdinalIgnoreCase);
            if (RenderPerformance.IsOnBatteryPower)
            {
                RenderPerformance.SetBatteryLowPowerBypassedForSession(!isLow);
            }
            RenderPerformance.ApplySettings(Config.Performance);
            AppDataStore.Save(Config);
        }

        public void UpdatePerformanceFlags(bool pauseOnLock, bool avoidFullscreen, bool batteryAutoLow)
        {
            if (Config.Performance == null) Config.Performance = PerformanceSettings.CreateDefault();
            bool reEnabledBattery = !Config.Performance.BatteryAutoLowPower && batteryAutoLow;
            Config.Performance.PauseOnLockScreen = pauseOnLock;
            Config.Performance.AvoidFullscreenFocus = avoidFullscreen;
            Config.Performance.BatteryAutoLowPower = batteryAutoLow;
            if (reEnabledBattery || !batteryAutoLow)
            {
                RenderPerformance.SetBatteryLowPowerBypassedForSession(false);
            }
            RenderPerformance.ApplySettings(Config.Performance);
            RenderPerformance.RefreshBatteryStatus();
            if (!avoidFullscreen)
            {
                for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].SetFullscreenSuppressed(false);
                if (_boxWin != null) _boxWin.SetFullscreenSuppressed(false);
                if (_musicWin != null) _musicWin.SetFullscreenSuppressed(false);
                if (_clockWin != null) _clockWin.SetFullscreenSuppressed(false);
                if (_aiQuotaWin != null) _aiQuotaWin.SetFullscreenSuppressed(false);
            }
            AppDataStore.SaveDeferred(Config, 250);
        }

        public void UpdateAudioSettings(int volumePercent, bool muted, bool deferredSave)
        {
            if (Config.Performance == null) Config.Performance = PerformanceSettings.CreateDefault();
            Config.Performance.AudioVolumePercent = Math.Max(0, Math.Min(100, volumePercent));
            Config.Performance.SoundMuted = muted;
            RenderPerformance.ApplySettings(Config.Performance);
            NaiwaAudioPlayer.ApplyVolumeLive();
            if (deferredSave) AppDataStore.SaveDeferred(Config, 250);
            else AppDataStore.Save(Config);
        }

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

        public void EnsureAllWidgetsVisibleOnMonitors(bool forcePrimary)
        {
            for (int i = 0; i < _dockWins.Count; i++)
            {
                try { _dockWins[i].EnsureVisibleOnConnectedMonitors(forcePrimary); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            }
            if (_boxWin != null)
            {
                try { _boxWin.EnsureVisibleOnConnectedMonitors(forcePrimary); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            }
            if (_musicWin != null)
            {
                try { _musicWin.EnsureVisibleOnConnectedMonitors(forcePrimary); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            }
            if (_clockWin != null)
            {
                try { _clockWin.EnsureVisibleOnConnectedMonitors(forcePrimary); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            }
            if (_aiQuotaWin != null)
            {
                try { _aiQuotaWin.EnsureVisibleOnConnectedMonitors(forcePrimary); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            }
            if (_settingsWin != null && _settingsWin.IsVisible)
            {
                try
                {
                    Rect sc = NativeMethods.ClampRectToConnectedWorkArea(
                        _settingsWin.Left, _settingsWin.Top, _settingsWin.Width, _settingsWin.Height, _settingsWin, 120.0);
                    _settingsWin.Left = sc.Left;
                    _settingsWin.Top = sc.Top;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            }
        }

        public void MoveAllWidgetsToPrimaryScreen()
        {
            Rect pri = NativeMethods.GetPrimaryWorkAreaDip(DockWin);
            for (int i = 0; i < _dockWins.Count; i++)
            {
                ConveyorWindow dw = _dockWins[i];
                if (dw.DockCfg.DrawerMode)
                {
                    dw.EnsureVisibleOnConnectedMonitors(true);
                }
                else
                {
                    double maxW = Math.Max(300.0, pri.Width - 24.0);
                    if (dw.Width > maxW)
                    {
                        dw.SetDockWidth(Math.Round(maxW));
                    }
                    dw.Left = Math.Round(pri.Left + Math.Max(0.0, (pri.Width - dw.Width) * 0.5));
                    dw.Top = Math.Round(Math.Min(pri.Bottom - dw.Height - 16.0, pri.Top + 22.0 + i * 108.0));
                    dw.DockCfg.Left = dw.Left;
                    dw.DockCfg.Top = dw.Top;
                    dw.SyncFrameDecor();
                }
            }
            if (_boxWin != null)
            {
                _boxWin.EnsureVisibleOnConnectedMonitors(true);
            }
            if (_clockWin != null)
            {
                _clockWin.EnsureVisibleOnConnectedMonitors(true);
            }
            if (_musicWin != null)
            {
                _musicWin.EnsureVisibleOnConnectedMonitors(true);
            }
            if (_aiQuotaWin != null)
            {
                _aiQuotaWin.EnsureVisibleOnConnectedMonitors(true);
            }
            AppDataStore.Save(Config);
        }

        private void BeginInvokeUI(Action action)
        {
            try
            {
                if (Application.Current != null && Application.Current.Dispatcher != null)
                {
                    Application.Current.Dispatcher.BeginInvoke(action);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
        }

        public void UpdateAutoUpdateSettings(bool enabled, int intervalHours, bool useMirror)
        {
            if (Config.Update == null) Config.Update = UpdateSettings.CreateDefault();
            Config.Update.AutoUpdateEnabled = enabled;
            Config.Update.CheckIntervalHours = Math.Max(1, Math.Min(720, intervalHours));
            Config.Update.UseMirrorFallback = useMirror;
            AppDataStore.SaveDeferred(Config, 250);
        }

        private EventWaitHandle _externalExitEvent;
        private volatile bool _stopExitListener = false;

        private void StartExternalExitListener()
        {
            try
            {
                bool created;
                _externalExitEvent = new EventWaitHandle(false, EventResetMode.ManualReset, DataSafetyManager.RequestExitEventName, out created);
                _externalExitEvent.Reset();
                Thread t = new Thread(delegate()
                {
                    try
                    {
                        while (!_stopExitListener && _externalExitEvent != null)
                        {
                            if (_externalExitEvent.WaitOne(500))
                            {
                                if (_stopExitListener) break;
                                // Graceful shutdown requested by `GlassDesk.exe --uninstall` (skip duplicate restore; uninstaller handles it atomically!)
                                InvokeUI(delegate { ShutdownInternal(true); });
                                break;
                            }
                        }
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                });
                t.IsBackground = true;
                t.Name = "GlassDeskExitListener";
                t.Start();
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
        }

        public void SyncWatchdogState()
        {
            bool watchAllowed = (Config != null && Config.Dock != null && Config.Dock.WatchdogRestoreOnKill);
            bool taskbarHidden = SystemTaskbarManager.IsTaskbarModifiedOrBackedUp
                || (Config != null && !string.Equals(SystemTaskbarManager.NormalizeMode(Config.SystemTaskbarMode), SystemTaskbarManager.ModeKeep, StringComparison.OrdinalIgnoreCase));
            // Force watchdog whenever Windows system taskbar visibility is modified so crash/kill 100% restores it
            bool needWatch = taskbarHidden || (watchAllowed && (
                Config.Dock.AutoCollectAndRestoreDesktop ||
                AppDataStore.HasAnyHiddenDesktopShortcut(Config) ||
                ThemeEngine.HasAnyTaskbarBackup()));
            DesktopWatchdog.EnsureStarted(needWatch);
        }

        public void SetSystemTaskbarMode(string mode, bool showNoticeIfFirstHide, bool saveConfig)
        {
            string norm = SystemTaskbarManager.NormalizeMode(mode);
            if (Config != null)
            {
                Config.SystemTaskbarMode = norm;
            }
            SystemTaskbarManager.ApplyMode(norm);
            SyncWatchdogState();
            ScheduleMonitorRecovery();

            if (norm == SystemTaskbarManager.ModeHide && showNoticeIfFirstHide && Config != null && !Config.TaskbarHideNoticeShown)
            {
                Config.TaskbarHideNoticeShown = true;
                AppDataStore.Save(Config);
                BeginInvokeUI(delegate
                {
                    MessageBox.Show(
                        L.T("sys_tb_hide_notice_msg"),
                        L.T("sys_tb_hide_notice_title"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                });
            }
            else if (saveConfig && Config != null)
            {
                AppDataStore.Save(Config);
            }
        }

        public void CaptureAndPinDesktopLayoutInteractive()
        {
            int liveCount;
            DesktopLayoutSnapshot snap = DesktopLayoutManager.CaptureAndMergeSnapshot(true, out liveCount);
            DesktopLayoutManager.SyncDockItemsFromSnapshot(Config, snap);
            AppDataStore.Save(Config);

            int hiddenCount = 0;
            for (int d = 0; d < Config.Docks.Count; d++)
            {
                List<DockItemConfig> items = Config.Docks[d].Items;
                if (items == null) continue;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].RemovedFromDesktop) hiddenCount++;
                }
            }

            if (liveCount <= 0)
            {
                MessageBox.Show(L.T("layout_capture_empty"), L.T("layout_capture_title"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else if (hiddenCount > 0)
            {
                MessageBox.Show(L.F("layout_capture_partial", liveCount, hiddenCount), L.T("layout_capture_title"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show(L.F("layout_capture_ok", liveCount), L.T("layout_capture_title"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void AutoCollectDesktopShortcutsOnStartup()
        {
            // Capture authoritative full-desktop layout snapshot via official IFolderView2 COM (SysListView32 fallback)
            int liveDesktopCount;
            DesktopLayoutSnapshot snap = DesktopLayoutManager.CaptureAndMergeSnapshot(false, out liveDesktopCount);

            List<DesktopShortcutCandidate> candidates = AppDataStore.ScanRawDesktopShortcuts();
            if (candidates.Count == 0)
            {
                DesktopLayoutManager.SyncDockItemsFromSnapshot(Config, snap);
                return;
            }

            Dictionary<string, System.Drawing.Point> posMap = DesktopIconPositioner.CaptureAllDesktopIconPositions();
            HashSet<string> excluded = new HashSet<string>(
                Config.Dock.ExcludedShortcutNames ?? new List<string>(),
                StringComparer.OrdinalIgnoreCase);

            List<string> verifiedPathsToHide = new List<string>();
            Dictionary<string, DockItemConfig> byOrigPath = new Dictionary<string, DockItemConfig>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < candidates.Count; i++)
            {
                DesktopShortcutCandidate cand = candidates[i];
                // Never auto-remove unselected Public Desktop shortcuts silently on startup!
                if (cand.IsPublicDesktop) continue;
                if (excluded.Contains(cand.Name)) continue;

                string managedPath = AppDataStore.ImportIfShortcut(cand.SourcePath);
                string copyId;
                bool copyVerified = AppDataStore.VerifyManagedCopyIntegrity(cand.SourcePath, managedPath, out copyId);

                DockItemConfig entry = null;
                for (int dIdx = 0; dIdx < Config.Docks.Count && entry == null; dIdx++)
                {
                    List<DockItemConfig> dItems = Config.Docks[dIdx].Items;
                    if (dItems == null) continue;
                    for (int j = 0; j < dItems.Count; j++)
                    {
                        DockItemConfig di = dItems[j];
                        if (string.Equals(di.Path, managedPath, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(di.SourceFullPath, cand.SourcePath, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(di.OriginalDesktopPath, cand.SourcePath, StringComparison.OrdinalIgnoreCase))
                        {
                            entry = di;
                            break;
                        }
                    }
                }

                if (entry == null)
                {
                    if (!copyVerified) continue; // skip invalid/broken shortcuts instead of polluting dock
                    entry = new DockItemConfig();
                    entry.Name = cand.Name;
                    entry.Path = managedPath;
                    Config.Dock.Items.Add(entry);
                }
                else
                {
                    entry.Path = managedPath;
                }

                entry.OriginalDesktopPath = cand.SourcePath;
                entry.SourceFullPath = cand.SourcePath;
                entry.SourceOriginKind = cand.IsPublicDesktop ? "public_desktop" : "user_desktop";
                if (!string.IsNullOrEmpty(copyId)) entry.CopyId = copyId;
                DesktopIconRecord snapRec = DesktopLayoutManager.FindRecordForDockItem(snap, entry);
                if (snapRec != null && snapRec.IsPinnedOriginal)
                {
                    entry.OrigDesktopX = snapRec.X;
                    entry.OrigDesktopY = snapRec.Y;
                    entry.HasOrigPos = true;
                }
                else
                {
                    System.Drawing.Point pt;
                    if (TryFindIconPos(posMap, cand.Name, cand.SourcePath, out pt))
                    {
                        entry.OrigDesktopX = pt.X;
                        entry.OrigDesktopY = pt.Y;
                        entry.HasOrigPos = true;
                    }
                }

                if (copyVerified && !string.Equals(managedPath, cand.SourcePath, StringComparison.OrdinalIgnoreCase))
                {
                    verifiedPathsToHide.Add(cand.SourcePath);
                    byOrigPath[cand.SourcePath] = entry;
                }
            }

            if (verifiedPathsToHide.Count > 0)
            {
                AppDataStore.RemoveDesktopShortcutsSafely(verifiedPathsToHide);
                for (int i = 0; i < verifiedPathsToHide.Count; i++)
                {
                    string orig = verifiedPathsToHide[i];
                    if (!File.Exists(orig))
                    {
                        DockItemConfig entry;
                        if (byOrigPath.TryGetValue(orig, out entry))
                        {
                            entry.RemovedFromDesktop = true;
                            entry.ImportMode = "move_to_dock";
                            entry.RestoreStatus = "managed";
                            entry.LastRestoreError = "";
                        }
                    }
                }
            }

            DesktopLayoutManager.SyncDockItemsFromSnapshot(Config, snap);
            AppDataStore.Save(Config);
        }

        private static bool TryFindIconPos(Dictionary<string, System.Drawing.Point> posMap, string cleanName, string fullPath, out System.Drawing.Point pt)
        {
            pt = new System.Drawing.Point();
            if (posMap == null || posMap.Count == 0) return false;
            if (!string.IsNullOrEmpty(cleanName) && posMap.TryGetValue(cleanName, out pt)) return true;
            if (!string.IsNullOrEmpty(cleanName) && posMap.TryGetValue(cleanName + ".exe", out pt)) return true;
            string rawNoExt = Path.GetFileNameWithoutExtension(fullPath ?? "");
            if (!string.IsNullOrEmpty(rawNoExt) && posMap.TryGetValue(rawNoExt, out pt)) return true;
            string rawFile = Path.GetFileName(fullPath ?? "");
            if (!string.IsNullOrEmpty(rawFile) && posMap.TryGetValue(rawFile, out pt)) return true;
            return false;
        }

        private void RestoreCollectedShortcutsOnExit()
        {
            if (_suppressRestoreOnExit) return;
            if (_hasRestoredOnExit) return;
            _hasRestoredOnExit = true;
            // IMPORTANT: Always restore already-collected shortcuts (RemovedFromDesktop == true)
            // even when the user later turned OFF "auto-collect new desktop shortcuts"!
            List<DockItemConfig> restoredList;
            List<string> actualPaths;
            List<DockItemConfig> failedList;
            DataSafetyManager.RestoreAllManagedShortcuts(Config, true, out restoredList, out actualPaths, out failedList);
        }

        public void RunDesktopShortcutImportWizard(bool isFirstRun)
        {
            List<DesktopShortcutCandidate> candidates = AppDataStore.ScanRawDesktopShortcuts();
            if (candidates.Count == 0)
            {
                if (!isFirstRun)
                {
                    MessageBox.Show(L.T("msg_no_new_shortcuts"), L.T("msg_pick_shortcuts_title"), MessageBoxButton.OK, MessageBoxImage.Information);
                }
                return;
            }

            // Capture current exact desktop icon coordinates before hiding anything (COM snapshot + fallback)
            int wizardLiveCount;
            DesktopLayoutSnapshot wizardSnap = DesktopLayoutManager.CaptureAndMergeSnapshot(false, out wizardLiveCount);
            Dictionary<string, System.Drawing.Point> posMap = DesktopIconPositioner.CaptureAllDesktopIconPositions();

            FirstRunPickerWindow picker = new FirstRunPickerWindow(candidates);
            bool? res = picker.ShowDialog();
            if (res != true || !picker.Confirmed)
            {
                // Respect user's first-run "Skip / Do not import" decision on future launches!
                if (isFirstRun)
                {
                    Config.Dock.AutoCollectAndRestoreDesktop = false;
                    AppDataStore.Save(Config);
                    SyncWatchdogState();
                }
                return;
            }
            // Strictly respect the separate "auto-collect new desktop shortcuts" checkbox!
            if (isFirstRun || picker.AutoCollectNewShortcuts)
            {
                Config.Dock.AutoCollectAndRestoreDesktop = picker.AutoCollectNewShortcuts;
            }
            SyncWatchdogState();

            HashSet<string> selectedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < picker.SelectedCandidates.Count; i++)
            {
                selectedNames.Add(picker.SelectedCandidates[i].Name);
            }

            // Remember explicitly unchecked items so startup auto-collect respects the user's choice
            if (Config.Dock.ExcludedShortcutNames == null) Config.Dock.ExcludedShortcutNames = new List<string>();
            for (int i = 0; i < candidates.Count; i++)
            {
                string nm = candidates[i].Name;
                if (selectedNames.Contains(nm))
                {
                    Config.Dock.ExcludedShortcutNames.RemoveAll(delegate(string s) { return string.Equals(s, nm, StringComparison.OrdinalIgnoreCase); });
                }
                else
                {
                    bool alreadyExcl = false;
                    for (int k = 0; k < Config.Dock.ExcludedShortcutNames.Count; k++)
                    {
                        if (string.Equals(Config.Dock.ExcludedShortcutNames[k], nm, StringComparison.OrdinalIgnoreCase)) { alreadyExcl = true; break; }
                    }
                    if (!alreadyExcl) Config.Dock.ExcludedShortcutNames.Add(nm);
                }
            }

            List<string> verifiedPathsToHide = new List<string>();
            Dictionary<string, DockItemConfig> addedByOrigPath = new Dictionary<string, DockItemConfig>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < picker.SelectedCandidates.Count; i++)
            {
                DesktopShortcutCandidate cand = picker.SelectedCandidates[i];
                string managedPath = AppDataStore.ImportIfShortcut(cand.SourcePath);

                // Strictly verify byte-identical copy + SHA-256 + usability BEFORE removing any desktop shortcut!
                string copyId;
                bool copyVerified = AppDataStore.VerifyManagedCopyIntegrity(cand.SourcePath, managedPath, out copyId);
                bool usable = copyVerified || AppDataStore.VerifyShortcutUsable(managedPath);
                if (!usable) continue;

                DockItemConfig existing = null;
                for (int j = 0; j < Config.Dock.Items.Count; j++)
                {
                    DockItemConfig di = Config.Dock.Items[j];
                    if (string.Equals(di.Path, managedPath, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(di.SourceFullPath, cand.SourcePath, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(di.OriginalDesktopPath, cand.SourcePath, StringComparison.OrdinalIgnoreCase))
                    {
                        existing = di;
                        break;
                    }
                }

                DockItemConfig entry;
                if (existing != null)
                {
                    existing.Path = managedPath;
                    existing.OriginalDesktopPath = cand.SourcePath;
                    entry = existing;
                }
                else
                {
                    entry = new DockItemConfig();
                    entry.Name = cand.Name;
                    entry.Path = managedPath;
                    entry.OriginalDesktopPath = cand.SourcePath;
                    entry.RemovedFromDesktop = false;
                    Config.Dock.Items.Add(entry);
                }
                entry.SourceFullPath = cand.SourcePath;
                entry.SourceOriginKind = cand.IsPublicDesktop ? "public_desktop" : "user_desktop";
                entry.CopyId = !string.IsNullOrEmpty(copyId) ? copyId : AppDataStore.ComputeFileSha256(managedPath);
                entry.ImportMode = picker.HideSelectedFromDesktop ? "move_to_dock" : "keep_on_desktop";
                if (!entry.RemovedFromDesktop) entry.RestoreStatus = "kept";

                DesktopIconRecord wRec = DesktopLayoutManager.FindRecordForDockItem(wizardSnap, entry);
                if (wRec != null && wRec.IsPinnedOriginal)
                {
                    entry.OrigDesktopX = wRec.X;
                    entry.OrigDesktopY = wRec.Y;
                    entry.HasOrigPos = true;
                }
                else
                {
                    System.Drawing.Point pt;
                    if (TryFindIconPos(posMap, cand.Name, cand.SourcePath, out pt))
                    {
                        entry.OrigDesktopX = pt.X;
                        entry.OrigDesktopY = pt.Y;
                        entry.HasOrigPos = true;
                    }
                }

                if (picker.HideSelectedFromDesktop && copyVerified &&
                    !string.Equals(managedPath, cand.SourcePath, StringComparison.OrdinalIgnoreCase))
                {
                    verifiedPathsToHide.Add(cand.SourcePath);
                    addedByOrigPath[cand.SourcePath] = entry;
                }
            }

            if (verifiedPathsToHide.Count > 0)
            {
                AppDataStore.RemoveDesktopShortcutsSafely(verifiedPathsToHide);
                for (int i = 0; i < verifiedPathsToHide.Count; i++)
                {
                    string orig = verifiedPathsToHide[i];
                    if (!File.Exists(orig))
                    {
                        DockItemConfig entry;
                        if (addedByOrigPath.TryGetValue(orig, out entry))
                        {
                            entry.RemovedFromDesktop = true;
                            entry.ImportMode = "move_to_dock";
                            entry.RestoreStatus = "managed";
                            entry.LastRestoreError = "";
                        }
                    }
                }
            }

            AppDataStore.Save(Config);
            SyncWatchdogState();
            if (DockWin != null) DockWin.ReloadDockItems();
        }

        public void OpenWhatsNewDialog()
        {
            WhatsNewWindow.ShowCurrentVersion(Config);
        }

        public void TryTriggerBtthFirstIntroIfNeeded()
        {
            if (Config == null || Config.Festival == null) return;
            if (Config.Festival.BtthIntroSeen) return;
            if (!Config.Festival.EasterEggsEnabled) return;
            string activeKey = FestivalEngine.ResolveActiveFestivalKey(Config.Festival);
            if (!FestivalEngine.IsBtthKey(activeKey)) return;

            ConveyorWindow target = null;
            for (int i = 0; i < _dockWins.Count; i++)
            {
                if (_dockWins[i] != null && _dockWins[i].IsVisible)
                {
                    target = _dockWins[i];
                    break;
                }
            }
            if (target == null) return;

            target.LaunchBtthEntrance(false, delegate(bool completedOrSkipped)
            {
                if (completedOrSkipped && Config != null && Config.Festival != null && !Config.Festival.BtthIntroSeen)
                {
                    Config.Festival.BtthIntroSeen = true;
                    AppDataStore.Save(Config);
                }
            });
        }

        public void OpenRecoveryManagerDialog()
        {
            RecoveryManagerWindow rw = new RecoveryManagerWindow(Config);
            rw.ShowDialog();
            SyncWatchdogState();
        }

        public void OpenUninstallDialog()
        {
            // Restore Windows system taskbar immediately so user sees standard taskbar during uninstall
            SystemTaskbarManager.RestoreOriginalTaskbarState();
            string curExe = "";
            try { curExe = Process.GetCurrentProcess().MainModule.FileName; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            bool uninstallCommitted = false;
            UninstallWindow uw = new UninstallWindow(Config, curExe, true, delegate { uninstallCommitted = true; ShutdownInternal(true); });
            uw.ShowDialog();
            if (!uninstallCommitted && Config != null)
            {
                SystemTaskbarManager.ApplyMode(Config.SystemTaskbarMode);
            }
            SyncWatchdogState();
        }

        public void RestoreAllHiddenDesktopShortcuts()
        {
            List<DockItemConfig> restoredList;
            List<string> actualPaths;
            List<DockItemConfig> failedList;
            DataSafetyManager.RestoreAllManagedShortcuts(Config, true, out restoredList, out actualPaths, out failedList);
            SyncWatchdogState();

            if (failedList.Count > 0)
            {
                MessageBox.Show(L.F("rec_batch_partial", restoredList.Count, failedList.Count), L.T("rec_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                OpenRecoveryManagerDialog();
            }
            else if (restoredList.Count > 0)
            {
                MessageBox.Show(L.F("dlg_restore_done_msg", restoredList.Count), L.T("dlg_restore_done_title"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show(L.T("dlg_restore_none_msg"), L.T("msg_tip"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        public void ChangeLanguage(string langCode)
        {
            L.CurrentLanguage = langCode;
            Config.Language = L.CurrentLanguage;
            AppDataStore.Save(Config);

            for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].ApplyLanguage();
            if (_boxWin != null) _boxWin.ApplyLanguage();
            if (_clockWin != null) _clockWin.ApplyLanguage();
            if (_musicWin != null) _musicWin.ApplyLanguage();
            if (_aiQuotaWin != null) _aiQuotaWin.ApplyLanguage();
            if (_settingsWin != null && _settingsWin.IsVisible) _settingsWin.RefreshFromExternalChange();
            if (_trayIcon != null)
            {
                string tip = L.T("tray_tip");
                if (tip.Length > 63) tip = tip.Substring(0, 63);
                _trayIcon.Text = tip;
            }
        }

        public void UpdateTheme(bool fromDock, ThemeSettings nextTheme, bool syncAll, bool syncTaskbar)
        {
            bool wasSyncTaskbar = Config.GlobalTheme.SyncTaskbar;
            Config.GlobalTheme.SyncAll = syncAll;
            Config.GlobalTheme.SyncTaskbar = syncTaskbar;

            if (syncAll)
            {
                Config.GlobalTheme.ColorPreset = nextTheme.ColorPreset;
                Config.GlobalTheme.CustomHex = nextTheme.CustomHex;
                Config.GlobalTheme.FrostLevel = nextTheme.FrostLevel;
                Config.GlobalTheme.CustomOpacity = nextTheme.CustomOpacity;
                Config.GlobalTheme.BorderMode = nextTheme.BorderMode;
                Config.GlobalTheme.BorderCustomHex = nextTheme.BorderCustomHex;
                Config.GlobalTheme.BorderLaceStyle = ThemeEngine.NormalizeLaceStyle(nextTheme.BorderLaceStyle);
                Config.GlobalTheme.FeatherBlend = nextTheme.FeatherBlend;
                Config.GlobalTheme.GlassMaterial = string.IsNullOrEmpty(nextTheme.GlassMaterial) ? "frosted" : nextTheme.GlassMaterial;

                for (int i = 0; i < Config.Docks.Count; i++)
                {
                    if (!Config.Docks[i].UseCustomStyle)
                    {
                        Config.Docks[i].LocalTheme = nextTheme.Clone();
                    }
                }
                Config.FileBox.LocalTheme = nextTheme.Clone();
            }
            else
            {
                if (fromDock)
                {
                    Config.Dock.LocalTheme = nextTheme.Clone();
                    Config.GlobalTheme.ColorPreset = nextTheme.ColorPreset;
                    Config.GlobalTheme.CustomHex = nextTheme.CustomHex;
                    Config.GlobalTheme.FrostLevel = nextTheme.FrostLevel;
                    Config.GlobalTheme.CustomOpacity = nextTheme.CustomOpacity;
                    Config.GlobalTheme.BorderMode = nextTheme.BorderMode;
                    Config.GlobalTheme.BorderCustomHex = nextTheme.BorderCustomHex;
                    Config.GlobalTheme.BorderLaceStyle = ThemeEngine.NormalizeLaceStyle(nextTheme.BorderLaceStyle);
                    Config.GlobalTheme.FeatherBlend = nextTheme.FeatherBlend;
                    Config.GlobalTheme.GlassMaterial = string.IsNullOrEmpty(nextTheme.GlassMaterial) ? "frosted" : nextTheme.GlassMaterial;
                }
                else
                {
                    Config.FileBox.LocalTheme = nextTheme.Clone();
                }
            }

            if (syncTaskbar && (syncAll || fromDock || !wasSyncTaskbar))
            {
                ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
            }
            else if (wasSyncTaskbar && !syncTaskbar)
            {
                ThemeEngine.RestoreTaskbarAsync(true);
            }

            AppDataStore.Save(Config);

            ApplyThemeToAllDocks();
            if (_boxWin != null) _boxWin.ApplyTheme();
            UpdateTrayIconColor();
        }

        public void UpdateDockTheme(ConveyorWindow targetDock, ThemeSettings nextTheme, bool syncAll, bool syncTaskbar)
        {
            if (targetDock != null && targetDock.DockCfg.UseCustomStyle)
            {
                if (Config.Docks != null && Config.Docks.Count <= 1)
                {
                    targetDock.DockCfg.UseCustomStyle = false;
                    UpdateTheme(true, nextTheme, syncAll, syncTaskbar);
                    NotifySettingsChanged();
                    return;
                }
                targetDock.DockCfg.LocalTheme = nextTheme.Clone();
                AppDataStore.Save(Config);
                targetDock.ApplyTheme();
                NotifySettingsChanged();
                return;
            }
            UpdateTheme(true, nextTheme, syncAll, syncTaskbar);
            NotifySettingsChanged();
        }

        public ConveyorWindow CreateNewConveyor(string name)
        {
            string cleanName = string.IsNullOrEmpty(name) ? L.F("set_dock_fallback_name", Config.Docks.Count + 1) : name.Trim();
            if (string.IsNullOrEmpty(cleanName)) cleanName = L.F("set_dock_fallback_name", Config.Docks.Count + 1);

            Rect wa = SystemParameters.WorkArea;
            DockSettings dCfg = DockSettings.CreateDefault();
            dCfg.Id = "dock-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            dCfg.Name = cleanName;
            dCfg.ShowNameBadge = true;
            dCfg.UseCustomStyle = false;
            dCfg.AutoCollectAndRestoreDesktop = false;
            dCfg.Width = 680;
            dCfg.Left = Math.Round(wa.Left + (wa.Width - dCfg.Width) * 0.5);
            dCfg.Top = Math.Round(wa.Top + 14.0 + ((Config.Docks.Count % 5) * 112.0));
            if (dCfg.Top + 104.0 > wa.Bottom) dCfg.Top = wa.Top + 120.0;
            dCfg.LocalTheme = Config.GlobalTheme.Clone();

            Config.Docks.Add(dCfg);
            AppDataStore.Save(Config);

            ConveyorWindow win = new ConveyorWindow(this, dCfg);
            _dockWins.Add(win);
            win.Show();
            win.ApplyLanguage();
            win.ApplyTheme();
            win.ApplyPinMode();
            NotifySettingsChanged();
            return win;
        }

        public ConveyorWindow PromptCreateNewConveyor()
        {
            SetExternalGuardAllDocks(true);
            if (_boxWin != null) _boxWin.SetExternalDialogGuard(true);
            try
            {
                string defName = L.F("set_dock_fallback_name", Config.Docks.Count + 1);
                SimpleInputDialog dlg = new SimpleInputDialog(L.T("dlg_new_dock_title"), L.T("dlg_new_dock_prompt"), defName);
                if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.InputText))
                {
                    return CreateNewConveyor(dlg.InputText);
                }
            }
            finally
            {
                SetExternalGuardAllDocks(false);
                if (_boxWin != null) _boxWin.SetExternalDialogGuard(false);
            }
            return null;
        }

        public void PromptRenameConveyor(ConveyorWindow win)
        {
            if (win == null) return;
            SetExternalGuardAllDocks(true);
            if (_boxWin != null) _boxWin.SetExternalDialogGuard(true);
            try
            {
                SimpleInputDialog dlg = new SimpleInputDialog(L.T("dlg_rename_dock_title"), L.T("dlg_rename_dock_prompt"), win.DockCfg.Name ?? L.T("dock_default_name"));
                if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.InputText))
                {
                    string nm = dlg.InputText.Trim();
                    if (!string.IsNullOrEmpty(nm))
                    {
                        win.DockCfg.Name = nm;
                        win.RefreshNameBadge();
                        AppDataStore.Save(Config);
                        NotifySettingsChanged();
                    }
                }
            }
            finally
            {
                SetExternalGuardAllDocks(false);
                if (_boxWin != null) _boxWin.SetExternalDialogGuard(false);
            }
        }

        public bool DeleteConveyor(ConveyorWindow win, bool promptUser)
        {
            if (win == null || Config.Docks.Count <= 1)
            {
                if (promptUser)
                {
                    MessageBox.Show(L.T("dlg_del_dock_min_msg"), L.T("msg_tip"), MessageBoxButton.OK, MessageBoxImage.Information);
                }
                return false;
            }

            List<DockItemConfig> desktopItems = new List<DockItemConfig>();
            if (win.DockCfg.Items != null)
            {
                for (int i = 0; i < win.DockCfg.Items.Count; i++)
                {
                    if (win.DockCfg.Items[i].RemovedFromDesktop) desktopItems.Add(win.DockCfg.Items[i]);
                }
            }

            if (promptUser)
            {
                string msg = (desktopItems.Count > 0)
                    ? L.F("dlg_del_dock_msg_items", win.DockCfg.Name, desktopItems.Count)
                    : L.F("dlg_del_dock_msg", win.DockCfg.Name);
                if (MessageBox.Show(msg, L.T("dlg_del_dock_title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                {
                    return false;
                }
            }

            if (desktopItems.Count > 0)
            {
                List<DockItemConfig> restored = new List<DockItemConfig>();
                List<string> restoredPaths = new List<string>();
                int failedCount = 0;
                for (int i = 0; i < desktopItems.Count; i++)
                {
                    string wp;
                    if (AppDataStore.RestoreShortcutToDesktop(desktopItems[i], out wp))
                    {
                        restored.Add(desktopItems[i]);
                        restoredPaths.Add(wp);
                    }
                    else
                    {
                        failedCount++;
                    }
                }
                if (restored.Count > 0)
                {
                    DesktopIconPositioner.RestorePositionsOnDesktop(restored, restoredPaths);
                }
                if (failedCount > 0)
                {
                    AppDataStore.Save(Config);
                    MessageBox.Show(
                        L.F("restore_fail_delete_dock", failedCount),
                        L.T("msg_warn_title"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return false;
                }
            }

            win.ForceClose();
            _dockWins.Remove(win);
            Config.Docks.Remove(win.DockCfg);
            if (Config.Docks.Count > 0) Config.Dock = Config.Docks[0];
            AppDataStore.Save(Config);
            NotifySettingsChanged();
            return true;
        }

        public void ToggleConveyorCustomStyle(ConveyorWindow win, bool useCustom)
        {
            if (win == null) return;
            if (useCustom && !win.DockCfg.UseCustomStyle)
            {
                win.DockCfg.LocalTheme = Config.GlobalTheme.Clone();
            }
            win.DockCfg.UseCustomStyle = useCustom;
            AppDataStore.Save(Config);
            win.ApplyTheme();
            NotifySettingsChanged();
        }

        public void UpdateFestivalSettings(bool enabled, string mode)
        {
            if (Config.Festival == null) Config.Festival = FestivalSettings.CreateDefault();
            Config.Festival.Enabled = enabled;
            if (!string.IsNullOrEmpty(mode)) Config.Festival.Mode = mode;
            FestivalEngine.ActiveSettings = Config.Festival;

            AppDataStore.Save(Config);

            ApplyThemeToAllDocks();
            if (_boxWin != null) _boxWin.ApplyTheme();
            if (Config.GlobalTheme.SyncTaskbar)
            {
                ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
            }
            UpdateTrayIconColor();
        }

        public void UpdateFestivalRegion(string regionCode)
        {
            if (Config.Festival == null) Config.Festival = FestivalSettings.CreateDefault();
            Config.Festival.RegionOverride = string.IsNullOrEmpty(regionCode) ? "auto" : regionCode;
            FestivalEngine.ActiveSettings = Config.Festival;
            AppDataStore.Save(Config);
            ApplyThemeToAllDocks();
            if (_boxWin != null) _boxWin.ApplyTheme();
            if (Config.GlobalTheme.SyncTaskbar)
            {
                ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
            }
            UpdateTrayIconColor();
        }

        public void UpdateStarryPhaseOverride(string phaseOverride)
        {
            if (Config.Festival == null) Config.Festival = FestivalSettings.CreateDefault();
            Config.Festival.StarryPhaseOverride = StarryThemeRenderer.NormalizePhaseOverride(phaseOverride);
            FestivalEngine.ActiveSettings = Config.Festival;
            _lastObservedStarryDay = StarryThemeRenderer.IsCurrentDay();
            ThemeEngine.ClearStyleCache();
            AppDataStore.Save(Config);
            ApplyThemeToAllDocks();
            if (_boxWin != null) _boxWin.ApplyTheme();
            if (Config.GlobalTheme.SyncTaskbar)
            {
                ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
            }
            UpdateTrayIconColor();
            NotifySettingsChanged();
        }

        public void UpdateFestivalDecorScale(int percent, bool deferredSave)
        {
            if (Config.Festival == null) Config.Festival = FestivalSettings.CreateDefault();
            int normalized = FestivalEngine.NormalizeDecorScalePercent(percent);
            if (Config.Festival.DecorScalePercent == normalized && deferredSave) return;
            Config.Festival.DecorScalePercent = normalized;
            FestivalEngine.ActiveSettings = Config.Festival;
            if (deferredSave) AppDataStore.SaveDeferred(Config, 250);
            else AppDataStore.Save(Config);
            ApplyThemeToAllDocks();
            if (_boxWin != null) _boxWin.ApplyTheme();
        }

        private void StartStarryPhaseMonitor()
        {
            _lastObservedStarryDay = StarryThemeRenderer.IsCurrentDay();
            _lastObservedAutoFestKey = FestivalEngine.ResolveActiveFestivalKey(Config != null ? Config.Festival : null) ?? "none";
            // Group E5: Exact 06:00 / 18:00 wall-clock alarm via unified AppScheduler (replaces 60s polling!)
            ScheduleNextDayNightCheck();
        }

        private void ScheduleNextDayNightCheck()
        {
            TimeSpan delay = AppScheduler.ComputeNextDayNightDelay(DateTime.Now);
            AppScheduler.ScheduleOnce("starry_day_night", delay, delegate
            {
                EvaluateStarryAndFestivalBoundary();
                ScheduleNextDayNightCheck();
            });
        }

        private void EvaluateStarryAndFestivalBoundary()
        {
            if (Config == null || FestivalEngine.PreviewSettings != null) return;
            FestivalEngine.ActiveSettings = Config.Festival;
            bool changed = false;
            if (StarryThemeRenderer.IsStarryActive())
            {
                bool nowDay = StarryThemeRenderer.IsCurrentDay();
                if (nowDay != _lastObservedStarryDay)
                {
                    _lastObservedStarryDay = nowDay;
                    changed = true;
                }
            }
            string curAutoKey = FestivalEngine.ResolveActiveFestivalKey(Config.Festival) ?? "none";
            if (!string.Equals(curAutoKey, _lastObservedAutoFestKey, StringComparison.OrdinalIgnoreCase))
            {
                _lastObservedAutoFestKey = curAutoKey;
                changed = true;
            }
            if (!changed) return;
            ThemeEngine.ClearStyleCache();
            ApplyThemeToAllDocks();
            if (_boxWin != null) _boxWin.ApplyTheme();
            if (Config.GlobalTheme != null && Config.GlobalTheme.SyncTaskbar)
            {
                ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
            }
            UpdateTrayIconColor();
            if (_settingsWin != null && _settingsWin.IsVisible) _settingsWin.RefreshRuntimeStatusOnly();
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
            OpenSettingsWindowForTarget(1, tk, dockId);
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
            OpenSettingsWindowForTarget(1, tk, dw != null ? dw.DockCfg.Id : dockId);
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

        public void RefreshTrayIconPublic()
        {
            UpdateTrayIconColor();
        }

        public void OpenCustomOpacitySliderDialog(bool fromDock)
        {
            OpenCustomOpacitySliderDialogInternal(fromDock, fromDock ? DockWin : null);
        }

        public void OpenCustomOpacitySliderDialogForDock(ConveyorWindow targetDock)
        {
            OpenCustomOpacitySliderDialogInternal(true, targetDock);
        }

        private void OpenCustomOpacitySliderDialogInternal(bool fromDock, ConveyorWindow targetDock)
        {
            bool singleCustomDock = (targetDock != null && targetDock.DockCfg.UseCustomStyle);
            bool syncAll = !singleCustomDock && Config.GlobalTheme.SyncAll;
            bool syncTb = !singleCustomDock && Config.GlobalTheme.SyncTaskbar;

            ThemeSettings origGlobal = Config.GlobalTheme.Clone();
            ThemeSettings[] origDocks = new ThemeSettings[Config.Docks.Count];
            for (int i = 0; i < Config.Docks.Count; i++) origDocks[i] = Config.Docks[i].LocalTheme.Clone();
            ThemeSettings origBox = Config.FileBox.LocalTheme.Clone();

            ThemeSettings active = singleCustomDock
                ? targetDock.DockCfg.LocalTheme
                : (syncAll ? Config.GlobalTheme : (fromDock && targetDock != null ? targetDock.DockCfg.LocalTheme : Config.FileBox.LocalTheme));
            int initPct = ThemeEngine.GetEffectiveOpacityPercent(active);
            bool confirmed = false;

            if (_taskbarDebounceTimer == null)
            {
                _taskbarDebounceTimer = new System.Windows.Threading.DispatcherTimer();
                _taskbarDebounceTimer.Interval = TimeSpan.FromMilliseconds(260);
                _taskbarDebounceTimer.Tick += delegate
                {
                    _taskbarDebounceTimer.Stop();
                    string hexToWrite = _pendingTaskbarHex;
                    if (!string.IsNullOrEmpty(hexToWrite))
                    {
                        ThemeEngine.SyncTaskbarFromRgbaAsync(hexToWrite, Config.GlobalTheme, true);
                    }
                };
            }

            if (_boxWin != null) _boxWin.SetExternalDialogGuard(true);
            SetExternalGuardAllDocks(true);

            Window dlg = new Window
            {
                Title = L.T("opacity_dlg_title"),
                Width = 370,
                Height = 205,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                Topmost = true,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(250, 248, 255))
            };

            System.Windows.Controls.StackPanel root = new System.Windows.Controls.StackPanel { Margin = new Thickness(20, 16, 20, 16) };

            System.Windows.Controls.Grid topRow = new System.Windows.Controls.Grid { Margin = new Thickness(0, 0, 0, 10) };
            topRow.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });

            topRow.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = L.T("opacity_dlg_label"),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(42, 26, 74)),
                VerticalAlignment = VerticalAlignment.Center
            });

            System.Windows.Controls.TextBlock valText = new System.Windows.Controls.TextBlock
            {
                Text = string.Format("{0}%", initPct),
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(126, 86, 212)),
                VerticalAlignment = VerticalAlignment.Center
            };
            System.Windows.Controls.Grid.SetColumn(valText, 1);
            topRow.Children.Add(valText);
            root.Children.Add(topRow);

            Action<int> applyLivePercent = delegate(int pct)
            {
                int clamped = Math.Max(0, Math.Min(100, pct));
                if (singleCustomDock)
                {
                    targetDock.DockCfg.LocalTheme.FrostLevel = "custom";
                    targetDock.DockCfg.LocalTheme.CustomOpacity = clamped;
                    targetDock.ApplyTheme();
                }
                else if (syncAll)
                {
                    Config.GlobalTheme.FrostLevel = "custom";
                    Config.GlobalTheme.CustomOpacity = clamped;
                    for (int i = 0; i < Config.Docks.Count; i++)
                    {
                        if (!Config.Docks[i].UseCustomStyle)
                        {
                            Config.Docks[i].LocalTheme.FrostLevel = "custom";
                            Config.Docks[i].LocalTheme.CustomOpacity = clamped;
                        }
                    }
                    Config.FileBox.LocalTheme.FrostLevel = "custom";
                    Config.FileBox.LocalTheme.CustomOpacity = clamped;
                    ApplyThemeToAllDocks();
                    if (_boxWin != null) _boxWin.ApplyTheme();
                    if (syncTb)
                    {
                        _pendingTaskbarHex = ThemeEngine.Resolve(Config.GlobalTheme).TaskbarRgbaHex;
                        _taskbarDebounceTimer.Stop();
                        _taskbarDebounceTimer.Start();
                    }
                }
                else if (fromDock && targetDock != null)
                {
                    targetDock.DockCfg.LocalTheme.FrostLevel = "custom";
                    targetDock.DockCfg.LocalTheme.CustomOpacity = clamped;
                    targetDock.ApplyTheme();
                }
                else
                {
                    Config.FileBox.LocalTheme.FrostLevel = "custom";
                    Config.FileBox.LocalTheme.CustomOpacity = clamped;
                    if (_boxWin != null) _boxWin.ApplyTheme();
                }
            };

            System.Windows.Controls.Slider slider = new System.Windows.Controls.Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = initPct,
                IsSnapToTickEnabled = true,
                TickFrequency = 1,
                Margin = new Thickness(0, 4, 0, 12)
            };
            slider.ValueChanged += delegate(object s, RoutedPropertyChangedEventArgs<double> ev)
            {
                int v = (int)Math.Round(ev.NewValue);
                valText.Text = string.Format("{0}%", v);
                applyLivePercent(v);
            };
            root.Children.Add(slider);

            // Quick preset pills: 0% / 18% / 30% / 50% / 75% / 100%
            System.Windows.Controls.StackPanel pills = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 16)
            };
            int[] quickVals = new int[] { 0, 18, 30, 50, 75, 100 };
            for (int i = 0; i < quickVals.Length; i++)
            {
                int qv = quickVals[i];
                System.Windows.Controls.Button qb = new System.Windows.Controls.Button
                {
                    Content = qv + "%",
                    Padding = new Thickness(8, 3, 8, 3),
                    Margin = new Thickness(2.5, 0, 2.5, 0),
                    FontSize = 11.5,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    Background = System.Windows.Media.Brushes.White,
                    Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(82, 62, 122)),
                    BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(210, 198, 236)),
                    BorderThickness = new Thickness(1),
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                qb.Click += delegate { slider.Value = qv; };
                pills.Children.Add(qb);
            }
            root.Children.Add(pills);

            System.Windows.Controls.StackPanel btnRow = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            System.Windows.Controls.Button cancelBtn = new System.Windows.Controls.Button
            {
                Content = L.T("cancel_restore"),
                Width = 86,
                Height = 30,
                Margin = new Thickness(0, 0, 10, 0),
                Background = System.Windows.Media.Brushes.White,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(90, 74, 120)),
                BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(210, 198, 232)),
                BorderThickness = new Thickness(1),
                IsCancel = true,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            cancelBtn.Click += delegate { confirmed = false; dlg.Close(); };

            System.Windows.Controls.Button okBtn = new System.Windows.Controls.Button
            {
                Content = L.T("apply"),
                Width = 96,
                Height = 30,
                FontWeight = FontWeights.SemiBold,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(138, 96, 224)),
                Foreground = System.Windows.Media.Brushes.White,
                BorderThickness = new Thickness(0),
                IsDefault = true,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            okBtn.Click += delegate
            {
                confirmed = true;
                applyLivePercent((int)Math.Round(slider.Value));
                AppDataStore.Save(Config);
                dlg.Close();
            };

            btnRow.Children.Add(cancelBtn);
            btnRow.Children.Add(okBtn);
            root.Children.Add(btnRow);
            dlg.Content = root;

            dlg.Closed += delegate
            {
                if (_taskbarDebounceTimer != null) _taskbarDebounceTimer.Stop();
                _pendingTaskbarHex = null;
                if (_boxWin != null) _boxWin.SetExternalDialogGuard(false);
                SetExternalGuardAllDocks(false);

                if (!confirmed)
                {
                    Config.GlobalTheme = origGlobal;
                    for (int i = 0; i < origDocks.Length && i < Config.Docks.Count; i++) Config.Docks[i].LocalTheme = origDocks[i];
                    Config.FileBox.LocalTheme = origBox;
                    ApplyThemeToAllDocks();
                    if (_boxWin != null) _boxWin.ApplyTheme();
                    if (syncAll && syncTb)
                    {
                        ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
                    }
                }
                else
                {
                    if (syncAll && syncTb)
                    {
                        ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
                    }
                    NotifySettingsChanged();
                }
            };

            dlg.ShowDialog();
        }

        public void OpenCustomFeatherSliderDialog(bool fromDock)
        {
            OpenCustomFeatherSliderDialogInternal(fromDock, fromDock ? DockWin : null);
        }

        public void OpenCustomFeatherSliderDialogForDock(ConveyorWindow targetDock)
        {
            OpenCustomFeatherSliderDialogInternal(true, targetDock);
        }

        private void OpenCustomFeatherSliderDialogInternal(bool fromDock, ConveyorWindow targetDock)
        {
            bool singleCustomDock = (targetDock != null && targetDock.DockCfg.UseCustomStyle);
            bool syncAll = !singleCustomDock && Config.GlobalTheme.SyncAll;

            ThemeSettings origGlobal = Config.GlobalTheme.Clone();
            ThemeSettings[] origDocks = new ThemeSettings[Config.Docks.Count];
            for (int i = 0; i < Config.Docks.Count; i++) origDocks[i] = Config.Docks[i].LocalTheme.Clone();
            ThemeSettings origBox = Config.FileBox.LocalTheme.Clone();

            ThemeSettings active = singleCustomDock
                ? targetDock.DockCfg.LocalTheme
                : (syncAll ? Config.GlobalTheme : (fromDock && targetDock != null ? targetDock.DockCfg.LocalTheme : Config.FileBox.LocalTheme));
            int initBlend = Math.Max(0, Math.Min(100, active.FeatherBlend));
            bool keepSideless = ThemeEngine.IsSidelessBorder(active);
            string targetBorderMode = keepSideless ? "sideless" : "feather";
            bool confirmed = false;

            if (_boxWin != null) _boxWin.SetExternalDialogGuard(true);
            SetExternalGuardAllDocks(true);

            Window dlg = new Window
            {
                Title = L.T("feather_dlg_title"),
                Width = 370,
                Height = 205,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                Topmost = true,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(250, 248, 255))
            };

            System.Windows.Controls.StackPanel root = new System.Windows.Controls.StackPanel { Margin = new Thickness(20, 16, 20, 16) };

            System.Windows.Controls.Grid topRow = new System.Windows.Controls.Grid { Margin = new Thickness(0, 0, 0, 10) };
            topRow.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });

            topRow.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = keepSideless ? L.T("blend_slider_sideless") : L.T("feather_dlg_label"),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(42, 26, 74)),
                VerticalAlignment = VerticalAlignment.Center
            });

            System.Windows.Controls.TextBlock valText = new System.Windows.Controls.TextBlock
            {
                Text = string.Format("{0}%", initBlend),
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(126, 86, 212)),
                VerticalAlignment = VerticalAlignment.Center
            };
            System.Windows.Controls.Grid.SetColumn(valText, 1);
            topRow.Children.Add(valText);
            root.Children.Add(topRow);

            Action<int> applyLiveBlend = delegate(int bVal)
            {
                int clamped = Math.Max(0, Math.Min(100, bVal));
                if (singleCustomDock)
                {
                    targetDock.DockCfg.LocalTheme.BorderMode = targetBorderMode;
                    targetDock.DockCfg.LocalTheme.FeatherBlend = clamped;
                    targetDock.ApplyTheme();
                }
                else if (syncAll)
                {
                    Config.GlobalTheme.BorderMode = targetBorderMode;
                    Config.GlobalTheme.FeatherBlend = clamped;
                    for (int i = 0; i < Config.Docks.Count; i++)
                    {
                        if (!Config.Docks[i].UseCustomStyle)
                        {
                            Config.Docks[i].LocalTheme.BorderMode = targetBorderMode;
                            Config.Docks[i].LocalTheme.FeatherBlend = clamped;
                        }
                    }
                    Config.FileBox.LocalTheme.BorderMode = targetBorderMode;
                    Config.FileBox.LocalTheme.FeatherBlend = clamped;
                    ApplyThemeToAllDocks();
                    if (_boxWin != null) _boxWin.ApplyTheme();
                }
                else if (fromDock && targetDock != null)
                {
                    targetDock.DockCfg.LocalTheme.BorderMode = targetBorderMode;
                    targetDock.DockCfg.LocalTheme.FeatherBlend = clamped;
                    targetDock.ApplyTheme();
                }
                else
                {
                    Config.FileBox.LocalTheme.BorderMode = targetBorderMode;
                    Config.FileBox.LocalTheme.FeatherBlend = clamped;
                    if (_boxWin != null) _boxWin.ApplyTheme();
                }
            };

            // Preview immediately so user sees feathered effect right away
            applyLiveBlend(initBlend);

            System.Windows.Controls.Slider slider = new System.Windows.Controls.Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = initBlend,
                IsSnapToTickEnabled = true,
                TickFrequency = 1,
                Margin = new Thickness(0, 4, 0, 12)
            };
            slider.ValueChanged += delegate(object s, RoutedPropertyChangedEventArgs<double> ev)
            {
                int v = (int)Math.Round(ev.NewValue);
                valText.Text = string.Format("{0}%", v);
                applyLiveBlend(v);
            };
            root.Children.Add(slider);

            System.Windows.Controls.StackPanel pills = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 16)
            };
            int[] quickVals = new int[] { 0, 25, 50, 75, 100 };
            for (int i = 0; i < quickVals.Length; i++)
            {
                int qv = quickVals[i];
                System.Windows.Controls.Button qb = new System.Windows.Controls.Button
                {
                    Content = qv + "%",
                    Padding = new Thickness(10, 3, 10, 3),
                    Margin = new Thickness(3, 0, 3, 0),
                    FontSize = 11.5,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    Background = System.Windows.Media.Brushes.White,
                    Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(82, 62, 122)),
                    BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(210, 198, 236)),
                    BorderThickness = new Thickness(1),
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                qb.Click += delegate { slider.Value = qv; };
                pills.Children.Add(qb);
            }
            root.Children.Add(pills);

            System.Windows.Controls.StackPanel btnRow = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            System.Windows.Controls.Button cancelBtn = new System.Windows.Controls.Button
            {
                Content = L.T("cancel_restore"),
                Width = 86,
                Height = 30,
                Margin = new Thickness(0, 0, 10, 0),
                Background = System.Windows.Media.Brushes.White,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(90, 74, 120)),
                BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(210, 198, 232)),
                BorderThickness = new Thickness(1),
                IsCancel = true,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            cancelBtn.Click += delegate { confirmed = false; dlg.Close(); };

            System.Windows.Controls.Button okBtn = new System.Windows.Controls.Button
            {
                Content = L.T("apply"),
                Width = 96,
                Height = 30,
                FontWeight = FontWeights.SemiBold,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(138, 96, 224)),
                Foreground = System.Windows.Media.Brushes.White,
                BorderThickness = new Thickness(0),
                IsDefault = true,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            okBtn.Click += delegate
            {
                confirmed = true;
                applyLiveBlend((int)Math.Round(slider.Value));
                AppDataStore.Save(Config);
                dlg.Close();
            };

            btnRow.Children.Add(cancelBtn);
            btnRow.Children.Add(okBtn);
            root.Children.Add(btnRow);
            dlg.Content = root;

            dlg.Closed += delegate
            {
                if (_boxWin != null) _boxWin.SetExternalDialogGuard(false);
                SetExternalGuardAllDocks(false);
                if (!confirmed)
                {
                    Config.GlobalTheme = origGlobal;
                    for (int i = 0; i < origDocks.Length && i < Config.Docks.Count; i++) Config.Docks[i].LocalTheme = origDocks[i];
                    Config.FileBox.LocalTheme = origBox;
                    ApplyThemeToAllDocks();
                    if (_boxWin != null) _boxWin.ApplyTheme();
                }
                else
                {
                    NotifySettingsChanged();
                }
            };

            dlg.ShowDialog();
        }

        public void OpenLiveCustomColorPicker(bool fromDock)
        {
            OpenLiveCustomColorPickerInternal(fromDock, fromDock ? DockWin : null);
        }

        public void OpenLiveCustomColorPickerForDock(ConveyorWindow targetDock)
        {
            OpenLiveCustomColorPickerInternal(true, targetDock);
        }

        private void OpenLiveCustomColorPickerInternal(bool fromDock, ConveyorWindow targetDock)
        {
            bool singleCustomDock = (targetDock != null && targetDock.DockCfg.UseCustomStyle);
            bool syncAll = !singleCustomDock && Config.GlobalTheme.SyncAll;
            bool syncTb = !singleCustomDock && Config.GlobalTheme.SyncTaskbar;

            ThemeSettings origGlobal = Config.GlobalTheme.Clone();
            ThemeSettings[] origDocks = new ThemeSettings[Config.Docks.Count];
            for (int i = 0; i < Config.Docks.Count; i++) origDocks[i] = Config.Docks[i].LocalTheme.Clone();
            ThemeSettings origBox = Config.FileBox.LocalTheme.Clone();

            ThemeSettings active = singleCustomDock
                ? targetDock.DockCfg.LocalTheme
                : (syncAll ? Config.GlobalTheme : (fromDock && targetDock != null ? targetDock.DockCfg.LocalTheme : Config.FileBox.LocalTheme));
            byte initR, initG, initB;
            ThemeEngine.ResolveRgb(active.ColorPreset, active.CustomHex, out initR, out initG, out initB);

            int effPct = ThemeEngine.GetEffectiveOpacityPercent(active);
            byte previewAlpha = (byte)Math.Max(0, Math.Min(255, Math.Round(effPct * 2.55)));
            byte tbAlpha = previewAlpha;

            if (singleCustomDock)
            {
                targetDock.BeginLiveColorPreview();
            }
            else if (syncAll)
            {
                for (int i = 0; i < _dockWins.Count; i++) if (!_dockWins[i].DockCfg.UseCustomStyle) _dockWins[i].BeginLiveColorPreview();
                if (_boxWin != null) _boxWin.BeginLiveColorPreview();
                if (_aiQuotaWin != null) _aiQuotaWin.BeginLiveColorPreview();
                if (_musicWin != null) _musicWin.BeginLiveColorPreview();
                if (_clockWin != null) _clockWin.BeginLiveColorPreview();
            }
            else if (fromDock && targetDock != null)
            {
                targetDock.BeginLiveColorPreview();
            }
            else
            {
                if (_boxWin != null) _boxWin.BeginLiveColorPreview();
            }

            if (_taskbarDebounceTimer == null)
            {
                _taskbarDebounceTimer = new System.Windows.Threading.DispatcherTimer();
                _taskbarDebounceTimer.Interval = TimeSpan.FromMilliseconds(280);
                _taskbarDebounceTimer.Tick += delegate
                {
                    _taskbarDebounceTimer.Stop();
                    string hexToWrite = _pendingTaskbarHex;
                    if (!string.IsNullOrEmpty(hexToWrite))
                    {
                        ThemeEngine.SyncTaskbarFromRgbaAsync(hexToWrite, Config.GlobalTheme, true);
                    }
                };
            }

            Action<byte, byte, byte> pushLiveColor = delegate(byte r, byte g, byte b)
            {
                bool isDark = (previewAlpha <= 56) || ((0.299 * r + 0.587 * g + 0.114 * b) < 118.0);
                if (singleCustomDock)
                {
                    targetDock.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                }
                else if (syncAll)
                {
                    for (int i = 0; i < _dockWins.Count; i++) if (!_dockWins[i].DockCfg.UseCustomStyle) _dockWins[i].UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                    if (_boxWin != null) _boxWin.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                    if (_aiQuotaWin != null) _aiQuotaWin.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                    if (_musicWin != null) _musicWin.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                    if (_clockWin != null) _clockWin.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                    if (syncTb)
                    {
                        _pendingTaskbarHex = string.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", r, g, b, tbAlpha);
                        _taskbarDebounceTimer.Stop();
                        _taskbarDebounceTimer.Start();
                    }
                }
                else if (fromDock && targetDock != null)
                {
                    targetDock.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                }
                else
                {
                    if (_boxWin != null) _boxWin.UpdateLiveColorPreview(r, g, b, previewAlpha, isDark);
                }
            };

            LiveColorPickerWindow picker = new LiveColorPickerWindow(initR, initG, initB, pushLiveColor);
            pushLiveColor(initR, initG, initB);

            bool? res = picker.ShowDialog();

            if (_taskbarDebounceTimer != null) _taskbarDebounceTimer.Stop();
            _pendingTaskbarHex = null;

            if (res == true && picker.Confirmed)
            {
                ThemeSettings committed = active.Clone();
                committed.ColorPreset = "custom";
                committed.CustomHex = string.Format("#{0:X2}{1:X2}{2:X2}", picker.SelectedR, picker.SelectedG, picker.SelectedB);

                if (singleCustomDock)
                {
                    targetDock.DockCfg.LocalTheme = committed.Clone();
                }
                else if (syncAll)
                {
                    Config.GlobalTheme.ColorPreset = committed.ColorPreset;
                    Config.GlobalTheme.CustomHex = committed.CustomHex;
                    for (int i = 0; i < Config.Docks.Count; i++) if (!Config.Docks[i].UseCustomStyle) Config.Docks[i].LocalTheme = committed.Clone();
                    Config.FileBox.LocalTheme = committed.Clone();
                }
                else if (fromDock && targetDock != null) targetDock.DockCfg.LocalTheme = committed.Clone();
                else Config.FileBox.LocalTheme = committed.Clone();

                AppDataStore.Save(Config);
                for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].EndLiveColorPreview();
                if (_boxWin != null) _boxWin.EndLiveColorPreview();
                if (_aiQuotaWin != null) _aiQuotaWin.EndLiveColorPreview();
                if (_musicWin != null) _musicWin.EndLiveColorPreview();
                if (_clockWin != null) _clockWin.EndLiveColorPreview();
                if (syncAll && syncTb)
                {
                    ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
                }
                UpdateTrayIconColor();
                NotifySettingsChanged();
            }
            else
            {
                Config.GlobalTheme = origGlobal;
                for (int i = 0; i < origDocks.Length && i < Config.Docks.Count; i++) Config.Docks[i].LocalTheme = origDocks[i];
                Config.FileBox.LocalTheme = origBox;
                for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].EndLiveColorPreview();
                if (_boxWin != null) _boxWin.EndLiveColorPreview();
                if (_aiQuotaWin != null) _aiQuotaWin.EndLiveColorPreview();
                if (_musicWin != null) _musicWin.EndLiveColorPreview();
                if (_clockWin != null) _clockWin.EndLiveColorPreview();
                if (syncAll && syncTb)
                {
                    ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
                }
                UpdateTrayIconColor();
            }
        }

        public void OpenLiveCustomBorderPicker(bool fromDock)
        {
            OpenLiveCustomBorderPickerInternal(fromDock, fromDock ? DockWin : null);
        }

        public void OpenLiveCustomBorderPickerForDock(ConveyorWindow targetDock)
        {
            OpenLiveCustomBorderPickerInternal(true, targetDock);
        }

        private void OpenLiveCustomBorderPickerInternal(bool fromDock, ConveyorWindow targetDock)
        {
            bool singleCustomDock = (targetDock != null && targetDock.DockCfg.UseCustomStyle);
            bool syncAll = !singleCustomDock && Config.GlobalTheme.SyncAll;

            ThemeSettings active = singleCustomDock
                ? targetDock.DockCfg.LocalTheme
                : (syncAll ? Config.GlobalTheme : (fromDock && targetDock != null ? targetDock.DockCfg.LocalTheme : Config.FileBox.LocalTheme));
            byte initR, initG, initB;
            if (!ThemeEngine.TryParseHexRgb(active.BorderCustomHex, out initR, out initG, out initB))
            {
                initR = 255; initG = 255; initB = 255;
            }

            if (singleCustomDock) targetDock.BeginLiveBorderPreview();
            else if (syncAll)
            {
                for (int i = 0; i < _dockWins.Count; i++) if (!_dockWins[i].DockCfg.UseCustomStyle) _dockWins[i].BeginLiveBorderPreview();
                if (_boxWin != null) _boxWin.BeginLiveBorderPreview();
                if (_aiQuotaWin != null) _aiQuotaWin.BeginLiveBorderPreview();
                if (_musicWin != null) _musicWin.BeginLiveBorderPreview();
                if (_clockWin != null) _clockWin.BeginLiveBorderPreview();
            }
            else if (fromDock && targetDock != null) targetDock.BeginLiveBorderPreview();
            else if (_boxWin != null) _boxWin.BeginLiveBorderPreview();

            Action<byte, byte, byte> pushLiveBorder = delegate(byte r, byte g, byte b)
            {
                if (singleCustomDock) targetDock.UpdateLiveBorderPreview(r, g, b);
                else if (syncAll)
                {
                    for (int i = 0; i < _dockWins.Count; i++) if (!_dockWins[i].DockCfg.UseCustomStyle) _dockWins[i].UpdateLiveBorderPreview(r, g, b);
                    if (_boxWin != null) _boxWin.UpdateLiveBorderPreview(r, g, b);
                    if (_aiQuotaWin != null) _aiQuotaWin.UpdateLiveBorderPreview(r, g, b);
                    if (_musicWin != null) _musicWin.UpdateLiveBorderPreview(r, g, b);
                    if (_clockWin != null) _clockWin.UpdateLiveBorderPreview(r, g, b);
                }
                else if (fromDock && targetDock != null) targetDock.UpdateLiveBorderPreview(r, g, b);
                else if (_boxWin != null) _boxWin.UpdateLiveBorderPreview(r, g, b);
            };

            LiveColorPickerWindow picker = new LiveColorPickerWindow(
                initR, initG, initB,
                pushLiveBorder,
                L.T("picker_border_title"),
                L.T("picker_border_sub"));

            pushLiveBorder(initR, initG, initB);

            bool? res = picker.ShowDialog();
            if (res == true && picker.Confirmed)
            {
                ThemeSettings committed = active.Clone();
                committed.BorderMode = ThemeEngine.IsLaceBorder(active) ? "lace" : "custom";
                committed.BorderCustomHex = string.Format("#{0:X2}{1:X2}{2:X2}", picker.SelectedR, picker.SelectedG, picker.SelectedB);

                if (singleCustomDock) targetDock.DockCfg.LocalTheme = committed.Clone();
                else if (syncAll)
                {
                    Config.GlobalTheme.BorderMode = committed.BorderMode;
                    Config.GlobalTheme.BorderCustomHex = committed.BorderCustomHex;
                    for (int i = 0; i < Config.Docks.Count; i++) if (!Config.Docks[i].UseCustomStyle) Config.Docks[i].LocalTheme = committed.Clone();
                    Config.FileBox.LocalTheme = committed.Clone();
                }
                else if (fromDock && targetDock != null) targetDock.DockCfg.LocalTheme = committed.Clone();
                else Config.FileBox.LocalTheme = committed.Clone();

                AppDataStore.Save(Config);
                NotifySettingsChanged();
            }

            for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].EndLiveBorderPreview();
            if (_boxWin != null) _boxWin.EndLiveBorderPreview();
            if (_aiQuotaWin != null) _aiQuotaWin.EndLiveBorderPreview();
            if (_musicWin != null) _musicWin.EndLiveBorderPreview();
            if (_clockWin != null) _clockWin.EndLiveBorderPreview();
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

        public void SetAllPinMode(bool pinToDesktop)
        {
            for (int i = 0; i < Config.Docks.Count; i++) Config.Docks[i].PinToDesktop = pinToDesktop;
            Config.FileBox.PinToDesktop = pinToDesktop;
            if (Config.MusicWidget != null) Config.MusicWidget.PinToDesktop = pinToDesktop;
            if (Config.ClockWidget != null) Config.ClockWidget.PinToDesktop = pinToDesktop;
            if (Config.AiQuotaWidget != null) Config.AiQuotaWidget.PinToDesktop = pinToDesktop;
            AppDataStore.Save(Config);
            for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].ApplyPinMode();
            if (_boxWin != null) _boxWin.ApplyPinMode();
            if (_musicWin != null) _musicWin.ApplyPinMode();
            if (_clockWin != null) _clockWin.ApplyPinMode();
            if (_aiQuotaWin != null) _aiQuotaWin.ApplyPinMode();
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
        }

        public void ExitAll()
        {
            ShutdownInternal(false);
        }

        public void ExitForSeamlessUpdate()
        {
            // Keep collected desktop shortcuts collected across a 2-second silent update restart
            ShutdownInternal(true);
        }

        private void ShutdownInternal(bool forUpdateRestart)
        {
            DesktopWatchdog.SignalCleanExit();
            if (Updater != null)
            {
                Updater.StopScheduler();
            }
            AppScheduler.CancelAll();
            StopSystemRuntimeMonitors();
            if (forUpdateRestart)
            {
                _suppressRestoreOnExit = true;
            }
            if (_settingsWin != null)
            {
                try { _settingsWin.ForceCloseWithoutPrompt(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                _settingsWin = null;
            }
            WhatsNewWindow.CloseIfOpen();
            BtthStageWindow.CancelActiveImmediately();
            for (int i = 0; i < _dockWins.Count; i++)
            {
                _dockWins[i].DismissAllIconsPopup(false);
                _dockWins[i].Hide();
            }
            if (_boxWin != null) _boxWin.Hide();
            if (_musicWin != null) _musicWin.Hide();
            if (_clockWin != null) _clockWin.Hide();
            if (_aiQuotaWin != null) _aiQuotaWin.Hide();
            if (!forUpdateRestart)
            {
                SystemTaskbarManager.RestoreOriginalTaskbarState();
                ThemeEngine.RestoreTaskbar(false, true);
                RestoreCollectedShortcutsOnExit();
            }
            SystemTaskbarManager.UnregisterEmergencyRestoreHotkey();
            AppWindowTracker.StopForegroundHook();
            AppDataStore.FlushSave();
            AppDataStore.Save(Config);
            for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].ForceClose();
            _dockWins.Clear();
            if (_boxWin != null) _boxWin.ForceClose();
            if (_musicWin != null) _musicWin.ForceClose();
            if (_clockWin != null) _clockWin.ForceClose();
            if (_aiQuotaWin != null) _aiQuotaWin.ForceClose();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                Icon old = _trayIcon.Icon;
                _trayIcon.Icon = null;
                if (old != null) old.Dispose();
                if (_lastTrayHIcon != IntPtr.Zero)
                {
                    try { NativeMethods.DestroyIcon(_lastTrayHIcon); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                    _lastTrayHIcon = IntPtr.Zero;
                }
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            _stopExitListener = true;
            if (_externalExitEvent != null)
            {
                try { _externalExitEvent.Set(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                try { _externalExitEvent.Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                _externalExitEvent = null;
            }
            DataSafetyManager.ClearInstanceLockIfOwned();
            Application.Current.Shutdown();
        }

        private void SetupTrayIcon()
        {
            _trayIcon = new Forms.NotifyIcon();
            string trayTip = L.T("tray_tip");
            if (trayTip.Length > 63) trayTip = trayTip.Substring(0, 63);
            _trayIcon.Text = trayTip;
            UpdateTrayIconColor();
            _trayIcon.Visible = true;

            _trayMenu = new Forms.ContextMenuStrip();
            _trayMenu.Opening += delegate { RebuildTrayMenu(); };
            _trayIcon.ContextMenuStrip = _trayMenu;

            _trayIcon.DoubleClick += delegate
            {
                Application.Current.Dispatcher.Invoke(new Action(BringVisibleToFrontTemporarily));
            };
        }

        private void UpdateTrayIconColor()
        {
            if (_trayIcon == null) return;
            try
            {
                byte r, g, b;
                ThemeEngine.ResolveRgb(Config.GlobalTheme.ColorPreset, Config.GlobalTheme.CustomHex, out r, out g, out b);
                uint rgbKey = ((uint)r << 16) | ((uint)g << 8) | (uint)b;
                if (rgbKey == _lastTrayRgbKey && _trayIcon.Icon != null)
                {
                    return;
                }
                _lastTrayRgbKey = rgbKey;

                IntPtr newHIcon;
                Icon nextIcon = CreateTrayIcon(r, g, b, out newHIcon);
                Icon old = _trayIcon.Icon;
                IntPtr oldHIcon = _lastTrayHIcon;
                _trayIcon.Icon = nextIcon;
                _lastTrayHIcon = newHIcon;
                if (old != null) old.Dispose();
                if (oldHIcon != IntPtr.Zero)
                {
                    try { NativeMethods.DestroyIcon(oldHIcon); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
        }

        private void RebuildTrayMenu()
        {
            _trayMenu.Items.Clear();

            Forms.ToolStripMenuItem openSettings = new Forms.ToolStripMenuItem(L.T("tray_open_settings"));
            openSettings.Font = new Font(openSettings.Font, System.Drawing.FontStyle.Bold);
            openSettings.Click += delegate { InvokeUI(delegate { OpenSettingsWindow(0); }); };
            _trayMenu.Items.Add(openSettings);
            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            for (int i = 0; i < _dockWins.Count; i++)
            {
                ConveyorWindow dw = _dockWins[i];
                string dLabel = (_dockWins.Count == 1)
                    ? L.T("tray_show_dock")
                    : (dw.DockCfg.Name ?? L.F("set_dock_fallback_name", i + 1));
                Forms.ToolStripMenuItem dVis = new Forms.ToolStripMenuItem(dLabel);
                dVis.Checked = dw.DockCfg.Visible;
                dVis.Click += delegate { InvokeUI(delegate { SetDockVisible(dw, !dw.DockCfg.Visible); }); };
                _trayMenu.Items.Add(dVis);
            }

            Forms.ToolStripMenuItem newDockTray = new Forms.ToolStripMenuItem(L.T("dock_new"));
            newDockTray.Click += delegate { InvokeUI(delegate { PromptCreateNewConveyor(); }); };
            _trayMenu.Items.Add(newDockTray);

            Forms.ToolStripMenuItem dockModeSub = new Forms.ToolStripMenuItem(L.T("dock_display_menu"));
            Forms.ToolStripMenuItem dmNormal = new Forms.ToolStripMenuItem(L.T("dock_mode_normal"));
            dmNormal.Checked = !Config.Dock.DrawerMode;
            dmNormal.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.SetDrawerMode(false, false); }); };
            Forms.ToolStripMenuItem dmDrawer = new Forms.ToolStripMenuItem(L.T("dock_mode_drawer"));
            dmDrawer.Checked = Config.Dock.DrawerMode;
            dmDrawer.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.SetDrawerMode(true, true); }); };
            dockModeSub.DropDownItems.Add(dmNormal);
            dockModeSub.DropDownItems.Add(dmDrawer);
            _trayMenu.Items.Add(dockModeSub);

            Forms.ToolStripMenuItem boxVis = new Forms.ToolStripMenuItem(L.T("tray_show_box"));
            boxVis.Checked = Config.FileBox.Visible;
            boxVis.Click += delegate { InvokeUI(delegate { SetFileBoxVisible(!Config.FileBox.Visible); }); };
            _trayMenu.Items.Add(boxVis);

            Forms.ToolStripMenuItem boxModeSub = new Forms.ToolStripMenuItem(L.T("box_mode_menu"));
            bool boxIsRight = !string.Equals(Config.FileBox.SidebarSide, "left", StringComparison.OrdinalIgnoreCase);
            Forms.ToolStripMenuItem bmCard = new Forms.ToolStripMenuItem(L.T("box_mode_card"));
            bmCard.Checked = !Config.FileBox.SidebarMode;
            bmCard.Click += delegate { InvokeUI(delegate { if (_boxWin != null) _boxWin.SetSidebarMode(false, Config.FileBox.SidebarSide, false); }); };
            Forms.ToolStripMenuItem bmRight = new Forms.ToolStripMenuItem(L.T("box_mode_sidebar_right"));
            bmRight.Checked = Config.FileBox.SidebarMode && boxIsRight;
            bmRight.Click += delegate { InvokeUI(delegate { if (_boxWin != null) _boxWin.SetSidebarMode(true, "right", true); }); };
            Forms.ToolStripMenuItem bmLeft = new Forms.ToolStripMenuItem(L.T("box_mode_sidebar_left"));
            bmLeft.Checked = Config.FileBox.SidebarMode && !boxIsRight;
            bmLeft.Click += delegate { InvokeUI(delegate { if (_boxWin != null) _boxWin.SetSidebarMode(true, "left", true); }); };
            boxModeSub.DropDownItems.Add(bmCard);
            boxModeSub.DropDownItems.Add(bmRight);
            boxModeSub.DropDownItems.Add(bmLeft);
            _trayMenu.Items.Add(boxModeSub);

            Forms.ToolStripMenuItem musicVis = new Forms.ToolStripMenuItem(L.T("tray_show_music"));
            musicVis.Checked = (Config.MusicWidget != null && Config.MusicWidget.Enabled);
            musicVis.Click += delegate { InvokeUI(delegate { SetMusicWidgetEnabled(!(Config.MusicWidget != null && Config.MusicWidget.Enabled)); }); };
            _trayMenu.Items.Add(musicVis);

            Forms.ToolStripMenuItem clockVis = new Forms.ToolStripMenuItem(L.T("tray_show_clock"));
            clockVis.Checked = (Config.ClockWidget != null && Config.ClockWidget.Enabled);
            clockVis.Click += delegate { InvokeUI(delegate { SetClockWidgetEnabled(!(Config.ClockWidget != null && Config.ClockWidget.Enabled)); }); };
            _trayMenu.Items.Add(clockVis);

            Forms.ToolStripMenuItem aiqVis = new Forms.ToolStripMenuItem(L.T("tray_show_aiq"));
            aiqVis.Checked = (Config.AiQuotaWidget != null && Config.AiQuotaWidget.Enabled);
            aiqVis.Click += delegate { InvokeUI(delegate { SetAiQuotaWidgetEnabled(!(Config.AiQuotaWidget != null && Config.AiQuotaWidget.Enabled)); }); };
            _trayMenu.Items.Add(aiqVis);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            // Scroll mode + App order manager
            Forms.ToolStripMenuItem scrollSub = new Forms.ToolStripMenuItem(L.T("menu_scroll_mode"));
            Forms.ToolStripMenuItem modeLoop = new Forms.ToolStripMenuItem(L.T("mode_loop"));
            modeLoop.Checked = Config.Dock.LoopScrolling;
            modeLoop.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.SetScrollMode(true, false); }); };
            Forms.ToolStripMenuItem modeStatic = new Forms.ToolStripMenuItem(L.T("mode_static"));
            modeStatic.Checked = !Config.Dock.LoopScrolling && !Config.Dock.StaticPagedMode;
            modeStatic.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.SetScrollMode(false, false); }); };
            Forms.ToolStripMenuItem modePaged = new Forms.ToolStripMenuItem(L.T("mode_paged"));
            modePaged.Checked = !Config.Dock.LoopScrolling && Config.Dock.StaticPagedMode;
            modePaged.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.SetScrollMode(false, true); }); };
            scrollSub.DropDownItems.Add(modeLoop);
            scrollSub.DropDownItems.Add(modeStatic);
            scrollSub.DropDownItems.Add(modePaged);
            _trayMenu.Items.Add(scrollSub);

            Forms.ToolStripMenuItem orderMi = new Forms.ToolStripMenuItem(L.T("menu_manage_order"));
            orderMi.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.OpenOrderManager(); }); };
            _trayMenu.Items.Add(orderMi);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            // Color submenu (direct immediate switch from tray menu)
            Forms.ToolStripMenuItem colorSub = new Forms.ToolStripMenuItem(L.T("menu_color"));
            for (int i = 0; i < ThemeEngine.Presets.Length; i++)
            {
                ColorPresetDef preset = ThemeEngine.Presets[i];
                Forms.ToolStripMenuItem ci = new Forms.ToolStripMenuItem(L.T("preset_" + preset.Key));
                ci.Checked = string.Equals(Config.GlobalTheme.ColorPreset, preset.Key, StringComparison.OrdinalIgnoreCase);
                ci.Image = CreateSwatchBitmap(preset.R, preset.G, preset.B);
                ci.Click += delegate
                {
                    InvokeUI(delegate
                    {
                        ThemeSettings next = Config.GlobalTheme.Clone();
                        next.FollowSystemTheme = false;
                        next.ColorPreset = preset.Key;
                        UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                        NotifySettingsChanged();
                    });
                };
                colorSub.DropDownItems.Add(ci);
            }
            colorSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem customCi = new Forms.ToolStripMenuItem(L.T("custom_color"));
            customCi.Checked = string.Equals(Config.GlobalTheme.ColorPreset, "custom", StringComparison.OrdinalIgnoreCase);
            customCi.Click += delegate
            {
                InvokeUI(delegate { OpenLiveCustomColorPicker(true); });
            };
            colorSub.DropDownItems.Add(customCi);
            colorSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem syncTbTray = new Forms.ToolStripMenuItem(L.T("sync_taskbar"));
            syncTbTray.Checked = Config.GlobalTheme.SyncTaskbar;
            syncTbTray.Click += delegate
            {
                InvokeUI(delegate
                {
                    UpdateTheme(true, Config.GlobalTheme.Clone(), Config.GlobalTheme.SyncAll, !Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
                });
            };
            colorSub.DropDownItems.Add(syncTbTray);
            _trayMenu.Items.Add(colorSub);

            // Frost submenu (direct immediate switch)
            Forms.ToolStripMenuItem frostSub = new Forms.ToolStripMenuItem(L.T("menu_frost"));
            AddTrayFrostItem(frostSub, L.T("frost_ice"), "ice");
            AddTrayFrostItem(frostSub, L.T("frost_clear"), "clear");
            AddTrayFrostItem(frostSub, L.T("frost_soft"), "soft");
            AddTrayFrostItem(frostSub, L.T("frost_rich"), "rich");
            AddTrayFrostItem(frostSub, L.T("frost_none"), "none");
            frostSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem customOpMi = new Forms.ToolStripMenuItem(
                L.F("frost_custom_slider", ThemeEngine.GetEffectiveOpacityPercent(Config.GlobalTheme)));
            customOpMi.Checked = string.Equals(Config.GlobalTheme.FrostLevel, "custom", StringComparison.OrdinalIgnoreCase);
            customOpMi.Click += delegate { InvokeUI(delegate { OpenCustomOpacitySliderDialog(true); }); };
            frostSub.DropDownItems.Add(customOpMi);
            _trayMenu.Items.Add(frostSub);

            // Border style submenu (direct immediate switch)
            Forms.ToolStripMenuItem borderSub = new Forms.ToolStripMenuItem(L.T("menu_border"));
            string curBMode = Config.GlobalTheme.BorderMode ?? "normal";

            Forms.ToolStripMenuItem bNormal = new Forms.ToolStripMenuItem(L.T("border_normal"));
            bNormal.Checked = string.Equals(curBMode, "normal", StringComparison.OrdinalIgnoreCase);
            bNormal.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    next.BorderMode = "normal";
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
                });
            };
            borderSub.DropDownItems.Add(bNormal);

            Forms.ToolStripMenuItem bCustom = new Forms.ToolStripMenuItem(L.T("border_custom"));
            bCustom.Checked = string.Equals(curBMode, "custom", StringComparison.OrdinalIgnoreCase);
            bCustom.Click += delegate { InvokeUI(delegate { OpenLiveCustomBorderPicker(true); }); };
            borderSub.DropDownItems.Add(bCustom);

            Forms.ToolStripMenuItem bFeather = new Forms.ToolStripMenuItem(L.T("border_feather"));
            bFeather.Checked = string.Equals(curBMode, "feather", StringComparison.OrdinalIgnoreCase);
            bFeather.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    next.BorderMode = "feather";
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
                });
            };
            borderSub.DropDownItems.Add(bFeather);

            Forms.ToolStripMenuItem bSideless = new Forms.ToolStripMenuItem(L.T("border_sideless"));
            bSideless.Checked = ThemeEngine.IsSidelessBorder(Config.GlobalTheme);
            bSideless.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    next.BorderMode = "sideless";
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
                });
            };
            borderSub.DropDownItems.Add(bSideless);

            Forms.ToolStripMenuItem bLaceSub = new Forms.ToolStripMenuItem(L.T("border_lace_menu"));
            bool isLaceTray = ThemeEngine.IsLaceBorder(Config.GlobalTheme);
            string curLaceTray = ThemeEngine.NormalizeLaceStyle(Config.GlobalTheme.BorderLaceStyle);
            for (int li = 0; li < ThemeEngine.AllLaceStyleKeys.Length; li++)
            {
                string lk = ThemeEngine.AllLaceStyleKeys[li];
                Forms.ToolStripMenuItem lItem = new Forms.ToolStripMenuItem(L.T("lace_" + lk));
                lItem.Checked = isLaceTray && string.Equals(curLaceTray, lk, StringComparison.OrdinalIgnoreCase);
                lItem.Click += delegate
                {
                    InvokeUI(delegate
                    {
                        ThemeSettings next = Config.GlobalTheme.Clone();
                        next.BorderMode = "lace";
                        next.BorderLaceStyle = lk;
                        UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                        NotifySettingsChanged();
                    });
                };
                bLaceSub.DropDownItems.Add(lItem);
            }
            bLaceSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem lCol = new Forms.ToolStripMenuItem(L.T("border_lace_color"));
            lCol.Click += delegate
            {
                InvokeUI(delegate
                {
                    if (!ThemeEngine.IsLaceBorder(Config.GlobalTheme))
                    {
                        ThemeSettings next = Config.GlobalTheme.Clone();
                        next.BorderMode = "lace";
                        UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    }
                    OpenLiveCustomBorderPicker(true);
                });
            };
            bLaceSub.DropDownItems.Add(lCol);
            Forms.ToolStripMenuItem lAuto = new Forms.ToolStripMenuItem(L.T("border_lace_auto_color"));
            lAuto.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    next.BorderMode = "lace";
                    next.BorderCustomHex = "#FFFFFF";
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
                });
            };
            bLaceSub.DropDownItems.Add(lAuto);
            borderSub.DropDownItems.Add(bLaceSub);

            borderSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            AddTrayFeatherItem(borderSub, L.T("blend_30"), 30);
            AddTrayFeatherItem(borderSub, L.T("blend_55"), 55);
            AddTrayFeatherItem(borderSub, L.T("blend_80"), 80);
            AddTrayFeatherItem(borderSub, L.T("blend_100"), 100);
            borderSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem customBlendMi = new Forms.ToolStripMenuItem(
                L.F("blend_custom_slider", Math.Max(0, Math.Min(100, Config.GlobalTheme.FeatherBlend))));
            customBlendMi.Checked = string.Equals(curBMode, "feather", StringComparison.OrdinalIgnoreCase)
                || ThemeEngine.IsSidelessBorder(Config.GlobalTheme);
            customBlendMi.Click += delegate { InvokeUI(delegate { OpenCustomFeatherSliderDialog(true); }); };
            borderSub.DropDownItems.Add(customBlendMi);
            _trayMenu.Items.Add(borderSub);

            // Glass Material submenu (direct immediate switch)
            Forms.ToolStripMenuItem matSub = new Forms.ToolStripMenuItem(L.T("menu_material"));
            bool isLiq = ThemeEngine.IsLiquidMaterial(Config.GlobalTheme);
            Forms.ToolStripMenuItem mFrosted = new Forms.ToolStripMenuItem(L.T("mat_frosted"));
            mFrosted.Checked = !isLiq;
            mFrosted.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    next.GlassMaterial = "frosted";
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
                });
            };
            Forms.ToolStripMenuItem mLiquid = new Forms.ToolStripMenuItem(L.T("mat_liquid"));
            mLiquid.Checked = isLiq;
            mLiquid.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    next.GlassMaterial = "liquid";
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
                });
            };
            matSub.DropDownItems.Add(mFrosted);
            matSub.DropDownItems.Add(mLiquid);
            _trayMenu.Items.Add(matSub);

            // Festival atmosphere theme submenu (direct immediate switch)
            Forms.ToolStripMenuItem festSub = new Forms.ToolStripMenuItem(L.T("menu_festival"));
            bool festEn = (Config.Festival != null && Config.Festival.Enabled);
            string festMode = (Config.Festival != null && !string.IsNullOrEmpty(Config.Festival.Mode)) ? Config.Festival.Mode : "auto";

            Forms.ToolStripMenuItem fEnable = new Forms.ToolStripMenuItem(L.T("fest_enable"));
            fEnable.Checked = festEn;
            fEnable.Click += delegate { InvokeUI(delegate { UpdateFestivalSettings(!festEn, festMode); }); };
            festSub.DropDownItems.Add(fEnable);

            festSub.DropDownItems.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem fAuto = new Forms.ToolStripMenuItem(L.F("fest_mode_auto", FestivalEngine.GetAutoDetectionSummary(Config.Festival)));
            fAuto.Checked = festEn && string.Equals(festMode, "auto", StringComparison.OrdinalIgnoreCase);
            fAuto.Click += delegate { InvokeUI(delegate { UpdateFestivalSettings(true, "auto"); }); };
            festSub.DropDownItems.Add(fAuto);

            festSub.DropDownItems.Add(new Forms.ToolStripSeparator());

            for (int i = 0; i < FestivalEngine.AllFestivalKeys.Length; i++)
            {
                string fk = FestivalEngine.AllFestivalKeys[i];
                if (i == 7) festSub.DropDownItems.Add(new Forms.ToolStripSeparator());
                FestivalPalette fp = FestivalEngine.GetPalette(fk);
                Forms.ToolStripMenuItem fItem = new Forms.ToolStripMenuItem(L.T("fest_mode_" + fk));
                fItem.Checked = festEn && string.Equals(festMode, fk, StringComparison.OrdinalIgnoreCase);
                if (fp != null) fItem.Image = CreateSwatchBitmap(fp.BaseR, fp.BaseG, fp.BaseB);
                fItem.Click += delegate { InvokeUI(delegate { UpdateFestivalSettings(true, fk); }); };
                festSub.DropDownItems.Add(fItem);
            }

            if (festEn && string.Equals(festMode, "naiwa", StringComparison.OrdinalIgnoreCase))
            {
                festSub.DropDownItems.Add(new Forms.ToolStripSeparator());
                Forms.ToolStripMenuItem fLaugh = new Forms.ToolStripMenuItem(L.T("fest_naiwa_trigger"));
                fLaugh.Click += delegate { InvokeUI(delegate { NaiwaAudioPlayer.PlayThunderLaugh(); }); };
                festSub.DropDownItems.Add(fLaugh);

                Forms.ToolStripMenuItem packSub = new Forms.ToolStripMenuItem(L.T("fest_naiwa_pack"));
                for (int c = 0; c < NaiwaAudioPlayer.Clips.Length; c++)
                {
                    int clipIdx = c;
                    Forms.ToolStripMenuItem cItem = new Forms.ToolStripMenuItem(NaiwaAudioPlayer.Clips[c].Label);
                    cItem.Click += delegate { InvokeUI(delegate { NaiwaAudioPlayer.PlayClipByIndex(clipIdx); }); };
                    packSub.DropDownItems.Add(cItem);
                }
                festSub.DropDownItems.Add(packSub);
            }

            festSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem fNote = new Forms.ToolStripMenuItem(L.T("fest_note_opacity"));
            fNote.Enabled = false;
            festSub.DropDownItems.Add(fNote);
            _trayMenu.Items.Add(festSub);

            // Water reflection submenu (direct immediate switch)
            Forms.ToolStripMenuItem reflSub = new Forms.ToolStripMenuItem(L.T("menu_tray_refl"));
            Forms.ToolStripMenuItem reflOn = new Forms.ToolStripMenuItem(L.T("refl_enable"));
            reflOn.Checked = Config.Dock.WaterReflection;
            reflOn.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.ApplyReflectionSettings(!Config.Dock.WaterReflection, Config.Dock.ReflectionQuality); }); };
            reflSub.DropDownItems.Add(reflOn);
            reflSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            AddTrayReflItem(reflSub, L.T("refl_low"), "low");
            AddTrayReflItem(reflSub, L.T("refl_med"), "medium");
            AddTrayReflItem(reflSub, L.T("refl_high"), "high");
            _trayMenu.Items.Add(reflSub);

            // Conveyor corner radius submenu (direct immediate switch)
            Forms.ToolStripMenuItem cornerSub = new Forms.ToolStripMenuItem(L.T("menu_tray_corner"));
            double pillR = (DockWin != null)
                ? Math.Floor(DockWin.CurrentDockHeightPublic * 0.5)
                : (Config.Dock.HideAppNames ? (Config.Dock.WaterReflection ? 47.0 : 37.0) : (Config.Dock.WaterReflection ? 55.0 : 46.0));
            AddTrayCornerItem(cornerSub, L.T("corner_0"), 0);
            AddTrayCornerItem(cornerSub, L.T("corner_4"), 4);
            AddTrayCornerItem(cornerSub, L.T("corner_10"), 10);
            AddTrayCornerItem(cornerSub, L.T("corner_20"), 20);
            AddTrayCornerItem(cornerSub, L.T("corner_32"), 32);
            AddTrayCornerItem(cornerSub, L.T("corner_pill"), pillR);
            cornerSub.DropDownItems.Add(new Forms.ToolStripSeparator());
            Forms.ToolStripMenuItem cornerSliderMi = new Forms.ToolStripMenuItem(L.T("corner_slider"));
            cornerSliderMi.Click += delegate { InvokeUI(delegate { if (DockWin != null) DockWin.OpenCornerRadiusSliderDialog(); }); };
            cornerSub.DropDownItems.Add(cornerSliderMi);
            _trayMenu.Items.Add(cornerSub);

            // Windows System Taskbar mode submenu (keep / autohide / hide)
            Forms.ToolStripMenuItem sysTbSub = new Forms.ToolStripMenuItem(L.T("menu_sys_tb_mode"));
            string curSysTb = SystemTaskbarManager.NormalizeMode(Config.SystemTaskbarMode);
            string[,] sysTbOpts = new string[,]
            {
                { SystemTaskbarManager.ModeKeep, L.T("set_sys_tb_keep") },
                { SystemTaskbarManager.ModeAutoHide, L.T("set_sys_tb_autohide") },
                { SystemTaskbarManager.ModeHide, L.T("set_sys_tb_hide") }
            };
            for (int ti = 0; ti < 3; ti++)
            {
                string mk = sysTbOpts[ti, 0];
                Forms.ToolStripMenuItem tmi = new Forms.ToolStripMenuItem(sysTbOpts[ti, 1]);
                tmi.Checked = string.Equals(curSysTb, mk, StringComparison.OrdinalIgnoreCase);
                tmi.Click += delegate
                {
                    InvokeUI(delegate
                    {
                        SetSystemTaskbarMode(mk, true, true);
                        NotifySettingsChanged();
                    });
                };
                sysTbSub.DropDownItems.Add(tmi);
            }
            _trayMenu.Items.Add(sysTbSub);

            // Language submenu (12 languages)
            Forms.ToolStripMenuItem langSub = new Forms.ToolStripMenuItem(L.T("menu_language"));
            for (int i = 0; i < L.Languages.Length; i++)
            {
                LanguageDef lang = L.Languages[i];
                Forms.ToolStripMenuItem lmi = new Forms.ToolStripMenuItem(lang.NativeName);
                lmi.Checked = string.Equals(L.CurrentLanguage, lang.Code, StringComparison.OrdinalIgnoreCase);
                lmi.Click += delegate { InvokeUI(delegate { ChangeLanguage(lang.Code); }); };
                langSub.DropDownItems.Add(lmi);
            }
            _trayMenu.Items.Add(langSub);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem pinDesk = new Forms.ToolStripMenuItem(L.T("tray_pin_all_desk"));
            pinDesk.Checked = Config.Dock.PinToDesktop && Config.FileBox.PinToDesktop;
            pinDesk.Click += delegate { InvokeUI(delegate { SetAllPinMode(true); }); };
            _trayMenu.Items.Add(pinDesk);

            Forms.ToolStripMenuItem pinTop = new Forms.ToolStripMenuItem(L.T("tray_pin_all_top"));
            pinTop.Checked = !Config.Dock.PinToDesktop && !Config.FileBox.PinToDesktop;
            pinTop.Click += delegate { InvokeUI(delegate { SetAllPinMode(false); }); };
            _trayMenu.Items.Add(pinTop);

            Forms.ToolStripMenuItem movePrimary = new Forms.ToolStripMenuItem(L.T("tray_move_to_primary"));
            movePrimary.Click += delegate { InvokeUI(MoveAllWidgetsToPrimaryScreen); };
            _trayMenu.Items.Add(movePrimary);

            Forms.ToolStripMenuItem resetPos = new Forms.ToolStripMenuItem(L.T("tray_reset_all"));
            resetPos.Click += delegate { InvokeUI(ResetAllPositions); };
            _trayMenu.Items.Add(resetPos);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem openBoxDir = new Forms.ToolStripMenuItem(L.T("open_storage_dir"));
            openBoxDir.Click += delegate
            {
                try { Process.Start("explorer.exe", "\"" + Config.FileBox.StoragePath + "\""); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            };
            _trayMenu.Items.Add(openBoxDir);

            Forms.ToolStripMenuItem autoCollectMi = new Forms.ToolStripMenuItem(L.T("auto_collect"));
            autoCollectMi.Checked = Config.Dock.AutoCollectAndRestoreDesktop;
            autoCollectMi.Click += delegate
            {
                InvokeUI(delegate
                {
                    Config.Dock.AutoCollectAndRestoreDesktop = !Config.Dock.AutoCollectAndRestoreDesktop;
                    SyncWatchdogState();
                    AppDataStore.Save(Config);
                });
            };
            _trayMenu.Items.Add(autoCollectMi);

            Forms.ToolStripMenuItem importShortcuts = new Forms.ToolStripMenuItem(L.T("import_wizard"));
            importShortcuts.Click += delegate { InvokeUI(delegate { RunDesktopShortcutImportWizard(false); }); };
            _trayMenu.Items.Add(importShortcuts);

            Forms.ToolStripMenuItem restoreShortcuts = new Forms.ToolStripMenuItem(L.T("restore_all"));
            restoreShortcuts.Click += delegate { InvokeUI(RestoreAllHiddenDesktopShortcuts); };
            _trayMenu.Items.Add(restoreShortcuts);

            Forms.ToolStripMenuItem recMgrMi = new Forms.ToolStripMenuItem(L.T("tray_recovery_mgr"));
            recMgrMi.Click += delegate { InvokeUI(OpenRecoveryManagerDialog); };
            _trayMenu.Items.Add(recMgrMi);

            Forms.ToolStripMenuItem setupWizMi = new Forms.ToolStripMenuItem(L.T("tray_setup_wizard"));
            setupWizMi.Click += delegate { InvokeUI(delegate { OpenSetupWizardDialog(false); }); };
            _trayMenu.Items.Add(setupWizMi);

            Forms.ToolStripMenuItem pinLayoutMi = new Forms.ToolStripMenuItem(L.T("layout_capture_menu"));
            pinLayoutMi.Click += delegate { InvokeUI(CaptureAndPinDesktopLayoutInteractive); };
            _trayMenu.Items.Add(pinLayoutMi);

            Forms.ToolStripMenuItem openCfgDir = new Forms.ToolStripMenuItem(L.T("tray_open_cfg"));
            openCfgDir.Click += delegate
            {
                try { Process.Start("explorer.exe", "\"" + AppDataStore.DataDir + "\""); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
            };
            _trayMenu.Items.Add(openCfgDir);

            Forms.ToolStripMenuItem startupMi = new Forms.ToolStripMenuItem(L.T("startup"));
            startupMi.Checked = StartupHelper.IsEnabled();
            startupMi.Click += delegate { StartupHelper.SetEnabled(!StartupHelper.IsEnabled()); };
            _trayMenu.Items.Add(startupMi);

            Forms.ToolStripMenuItem checkUpdMi = new Forms.ToolStripMenuItem(L.T("tray_check_update"));
            checkUpdMi.Click += delegate
            {
                InvokeUI(delegate
                {
                    if (Updater != null) Updater.CheckNowAsync(true);
                });
            };
            _trayMenu.Items.Add(checkUpdMi);

            Forms.ToolStripMenuItem whatsNewMi = new Forms.ToolStripMenuItem(L.T("tray_whats_new"));
            whatsNewMi.Click += delegate
            {
                InvokeUI(OpenWhatsNewDialog);
            };
            _trayMenu.Items.Add(whatsNewMi);

            _trayMenu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem uninstallMi = new Forms.ToolStripMenuItem(L.T("tray_uninstall"));
            uninstallMi.Click += delegate { InvokeUI(OpenUninstallDialog); };
            _trayMenu.Items.Add(uninstallMi);

            Forms.ToolStripMenuItem exitMi = new Forms.ToolStripMenuItem(L.T("exit_app"));
            exitMi.Click += delegate { InvokeUI(ExitAll); };
            _trayMenu.Items.Add(exitMi);
        }

        private void AddTrayFrostItem(Forms.ToolStripMenuItem parent, string label, string key)
        {
            Forms.ToolStripMenuItem mi = new Forms.ToolStripMenuItem(label);
            mi.Checked = string.Equals(Config.GlobalTheme.FrostLevel, key, StringComparison.OrdinalIgnoreCase);
            mi.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    next.FrostLevel = key;
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
                });
            };
            parent.DropDownItems.Add(mi);
        }

        private void AddTrayReflItem(Forms.ToolStripMenuItem parent, string label, string qualityKey)
        {
            string cur = Config.Dock.ReflectionQuality ?? "medium";
            Forms.ToolStripMenuItem mi = new Forms.ToolStripMenuItem(label);
            mi.Checked = Config.Dock.WaterReflection && string.Equals(cur, qualityKey, StringComparison.OrdinalIgnoreCase);
            mi.Click += delegate
            {
                InvokeUI(delegate
                {
                    if (DockWin != null) DockWin.ApplyReflectionSettings(true, qualityKey);
                });
            };
            parent.DropDownItems.Add(mi);
        }

        private void AddTrayFeatherItem(Forms.ToolStripMenuItem parent, string label, int blend)
        {
            bool isFeather = string.Equals(Config.GlobalTheme.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(Config.GlobalTheme);
            Forms.ToolStripMenuItem mi = new Forms.ToolStripMenuItem(label);
            mi.Checked = (isFeather || isSideless) && Config.GlobalTheme.FeatherBlend == blend;
            mi.Click += delegate
            {
                InvokeUI(delegate
                {
                    ThemeSettings next = Config.GlobalTheme.Clone();
                    if (!ThemeEngine.IsSidelessBorder(next)) next.BorderMode = "feather";
                    next.FeatherBlend = blend;
                    UpdateTheme(true, next, Config.GlobalTheme.SyncAll, Config.GlobalTheme.SyncTaskbar);
                    NotifySettingsChanged();
                });
            };
            parent.DropDownItems.Add(mi);
        }

        private void AddTrayCornerItem(Forms.ToolStripMenuItem parent, string label, double targetRadius)
        {
            Forms.ToolStripMenuItem mi = new Forms.ToolStripMenuItem(label);
            mi.Checked = Math.Abs(Config.Dock.CornerRadius - targetRadius) < 1.5;
            mi.Click += delegate
            {
                InvokeUI(delegate
                {
                    if (DockWin != null) DockWin.SetCornerRadius(targetRadius, true);
                });
            };
            parent.DropDownItems.Add(mi);
        }

        private void InvokeUI(Action action)
        {
            if (Application.Current != null)
            {
                Application.Current.Dispatcher.Invoke(action);
            }
        }

        private static Bitmap CreateSwatchBitmap(byte r, byte g, byte b)
        {
            Bitmap bmp = new Bitmap(14, 14);
            using (Graphics gr = Graphics.FromImage(bmp))
            {
                gr.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush br = new SolidBrush(Color.FromArgb(r, g, b)))
                {
                    gr.FillRectangle(br, 1, 1, 12, 12);
                }
                using (Pen pen = new Pen(Color.FromArgb(140, 110, 110, 120), 1f))
                {
                    gr.DrawRectangle(pen, 1, 1, 11, 11);
                }
            }
            return bmp;
        }

        private static Icon CreateTrayIcon(ThemeSettings theme)
        {
            byte r, g, b;
            ThemeEngine.ResolveRgb(theme.ColorPreset, theme.CustomHex, out r, out g, out b);
            IntPtr hIcon;
            return CreateTrayIcon(r, g, b, out hIcon);
        }

        private static Icon CreateTrayIcon(byte r, byte g, byte b, out IntPtr hIcon)
        {
            Color c1 = Color.FromArgb(245, Math.Min(255, r + 28), Math.Min(255, g + 28), Math.Min(255, b + 28));
            Color c2 = Color.FromArgb(255, Math.Max(0, r - 30), Math.Max(0, g - 30), Math.Max(0, b - 30));

            using (Bitmap bmp = new Bitmap(32, 32))
            {
                using (Graphics gr = Graphics.FromImage(bmp))
                {
                    gr.SmoothingMode = SmoothingMode.AntiAlias;
                    using (LinearGradientBrush br = new LinearGradientBrush(new Rectangle(2, 2, 28, 28), c1, c2, 45f))
                    {
                        gr.FillRectangle(br, 2, 2, 28, 28);
                    }
                    using (SolidBrush w = new SolidBrush(Color.FromArgb(235, 255, 255, 255)))
                    {
                        gr.FillRectangle(w, 6, 7, 20, 4);
                        for (int row = 0; row < 2; row++)
                        {
                            for (int col = 0; col < 3; col++)
                            {
                                gr.FillRectangle(w, 7 + col * 7, 15 + row * 6, 4, 4);
                            }
                        }
                    }
                }
                hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }
    }

    public static class Program
    {
        private static Mutex _singleInstanceMutex;

        [STAThread]
        public static void Main(string[] args)
        {
            // Self-executable atomic update helper mode (--apply-update): avoids fragile .cmd batch scripts & TOCTOU!
            if (args != null && args.Length >= 1 && string.Equals(args[0], "--apply-update", StringComparison.OrdinalIgnoreCase))
            {
                AutoUpdater.RunSelfApplyUpdateHelper(args);
                return;
            }

            // Zero-CPU single-file kernel watchdog mode (loads NO WPF assemblies, exits on clean shutdown)
            if (args != null && args.Length >= 2 && string.Equals(args[0], "--watchdog", StringComparison.OrdinalIgnoreCase))
            {
                int mainPid;
                if (int.TryParse(args[1], out mainPid) && mainPid > 0)
                {
                    DesktopWatchdog.RunWatchdogLoop(mainPid);
                }
                return;
            }

            bool isUpdateRestart = false;
            bool isUninstallMode = false;
            bool isRestoreOnlyMode = false;
            bool isSetupMode = false;
            bool isRepairMode = false;
            bool isSilentStart = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i] ?? "";
                    if (string.Equals(a, "--updated-from", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "--update-failed", StringComparison.OrdinalIgnoreCase))
                    {
                        isUpdateRestart = true;
                    }
                    else if (string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase))
                    {
                        isUninstallMode = true;
                    }
                    else if (string.Equals(a, "--restore-only", StringComparison.OrdinalIgnoreCase))
                    {
                        isRestoreOnlyMode = true;
                    }
                    else if (string.Equals(a, "--setup", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(a, "--install", StringComparison.OrdinalIgnoreCase))
                    {
                        isSetupMode = true;
                    }
                    else if (string.Equals(a, "--repair", StringComparison.OrdinalIgnoreCase))
                    {
                        isSetupMode = true;
                        isRepairMode = true;
                    }
                    else if (string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(a, "--autostart", StringComparison.OrdinalIgnoreCase))
                    {
                        isSilentStart = true;
                    }
                }
            }

            if (isUninstallMode || isRestoreOnlyMode || isSetupMode)
            {
                GlassDeskConfig cfg = AppDataStore.Load();
                L.CurrentLanguage = (cfg != null && !string.IsNullOrEmpty(cfg.Language)) ? cfg.Language : "zh-CN";
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                try
                {
                    if (isRestoreOnlyMode)
                    {
                        RecoveryManagerWindow rw = new RecoveryManagerWindow(cfg);
                        rw.ShowDialog();
                    }
                    else if (isSetupMode)
                    {
                        string curExe = "";
                        try { curExe = Process.GetCurrentProcess().MainModule.FileName; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                        SetupWizardWindow sw = new SetupWizardWindow(cfg, curExe, true, isRepairMode);
                        bool? res = sw.ShowDialog();
                        if (res == true && sw.CompletedSuccessfully && !string.IsNullOrEmpty(sw.InstalledTargetExePath))
                        {
                            string flag = (isRepairMode || sw.Draft.IsUpgrade) ? "--repair-done" : "--first-install-done";
                            try
                            {
                                ProcessStartInfo psi = new ProcessStartInfo(sw.InstalledTargetExePath, flag);
                                psi.UseShellExecute = true;
                                Process.Start(psi);
                            }
                            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                        }
                    }
                    else
                    {
                        string curExe = "";
                        try { curExe = Process.GetCurrentProcess().MainModule.FileName; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                        UninstallWindow uw = new UninstallWindow(cfg, curExe, false, null);
                        uw.ShowDialog();
                    }
                }
                finally
                {
                    app.Shutdown();
                }
                return;
            }

            bool createdNew = false;
            int attempts = isUpdateRestart ? 12 : 1;
            for (int a = 0; a < attempts; a++)
            {
                _singleInstanceMutex = new Mutex(true, "GlassDesk_AllInOne_SingleInstance_Mutex", out createdNew);
                if (createdNew) break;
                _singleInstanceMutex.Dispose();
                _singleInstanceMutex = null;
                if (a + 1 < attempts) Thread.Sleep(250);
            }
            if (!createdNew)
            {
                // Portable vs Installed cross-mode protection: warn clearly if another exe path already owns the desktop!
                if (!isUpdateRestart && !isSilentStart)
                {
                    try
                    {
                        GlassDeskConfig curCfg = AppDataStore.Load();
                        L.CurrentLanguage = (curCfg != null && !string.IsNullOrEmpty(curCfg.Language)) ? curCfg.Language : "zh-CN";
                        InstanceLockInfo active = DataSafetyManager.ReadActiveInstanceLock();
                        string myExe = "";
                        try { myExe = Process.GetCurrentProcess().MainModule.FileName; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                        if (active != null && !string.IsNullOrEmpty(active.ExePath) &&
                            !string.Equals(Path.GetFullPath(active.ExePath), Path.GetFullPath(myExe), StringComparison.OrdinalIgnoreCase))
                        {
                            string modeLbl = L.T(active.InstalledMode ? "inst_mode_installed" : "inst_mode_portable");
                            MessageBox.Show(L.F("inst_conflict_msg", modeLbl, active.ExePath), L.T("inst_conflict_title"), MessageBoxButton.OK, MessageBoxImage.Information);
                        }
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                }
                return;
            }

            try
            {
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                GlassDeskHost host = new GlassDeskHost();
                host.Start(args);
                app.Run();
            }
            finally
            {
                if (_singleInstanceMutex != null)
                {
                    try { _singleInstanceMutex.ReleaseMutex(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AppMain"); }
                    _singleInstanceMutex.Dispose();
                }
            }
        }
    }
}
