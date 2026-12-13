using System;
using System.Drawing;
using System.Threading;
using System.Windows;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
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
            OceanStageWindow.CancelActiveImmediately();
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
            if (_sysMonWin != null) _sysMonWin.Hide();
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
            if (_sysMonWin != null) _sysMonWin.ForceClose();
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
    }
}
