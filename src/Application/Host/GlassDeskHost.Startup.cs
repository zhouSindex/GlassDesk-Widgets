using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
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
            TextStyles.Activate(Config.Typography);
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
                    TextStyles.Activate(Config.Typography);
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
                        TextStyles.Activate(Config.Typography);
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
            else if (Config.Dock.AutoCollectAndRestoreDesktop && !AppDataStore.ConfigReadOnlyBecauseNewerSchema && !AppDataStore.ConfigRecoveryLockActive)
            {
                AutoCollectDesktopShortcutsOnStartup();
            }
            // Resume only links the user explicitly chose to hide. New shortcuts still
            // require the separate auto-collection opt-in above.
            DockShortcuts.Resume(Config);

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
            _sysMonWin = new SystemMonitorWidgetWindow(this);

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
            if (Config.SystemMonitorWidget != null && Config.SystemMonitorWidget.Enabled && !foldOnSilentBoot)
            {
                _sysMonWin.Show();
            }

            for (int i = 0; i < _dockWins.Count; i++) _dockWins[i].ApplyLanguage();
            if (_boxWin != null) _boxWin.ApplyLanguage();
            if (_clockWin != null) _clockWin.ApplyLanguage();
            if (_musicWin != null) _musicWin.ApplyLanguage();
            if (_aiQuotaWin != null) _aiQuotaWin.ApplyLanguage();
            if (_sysMonWin != null) _sysMonWin.ApplyLanguage();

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

            else if (TextStyles.MissingFont)
            {
                ShowTrayBalloon(L.T("type_title"), L.T("type_missing"));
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
    }
}
