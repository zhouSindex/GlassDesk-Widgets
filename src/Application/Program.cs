using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;

namespace GlassDesk
{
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
                TextStyles.Activate(cfg.Typography);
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
