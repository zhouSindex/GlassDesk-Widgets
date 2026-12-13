using System;
using System.Diagnostics;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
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
    }
}
