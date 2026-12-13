using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace GlassDesk
{
    #region Shared Setup Draft & Safe Atomic Installer Engine (PRD §02)

    public class SetupWizardDraft
    {
        public bool UseInstalledMode { get; set; }
        public string InstallDir { get; set; }

        // Step 2: Desktop shortcuts
        public string ShortcutMode { get; set; } // "keep" | "move" | "skip"
        public List<DesktopShortcutCandidate> Candidates { get; set; }
        public bool AutoCollectNewShortcuts { get; set; }
        public bool CreateDesktopEntry { get; set; }
        public bool CreateStartMenuShortcut { get; set; }

        // Step 3: Startup
        public bool EnableStartup { get; set; }
        public bool StartExpandedOnBoot { get; set; }

        // Step 4: Layout & FileBox
        public string ScrollStyle { get; set; } // "loop" | "paged"
        public string FileBoxMode { get; set; } // "pinned" | "drawer" | "off"
        public string FileBoxStoragePath { get; set; }

        // Step 5: Performance
        public string PerformancePreset { get; set; } // "low" | "balanced" | "high" | "ultra"

        // Step 6: Style
        public string StyleChoice { get; set; } // "keep_existing" | "follow_system" | "minimal_liquid" | "sakura_frosted" | "obsidian_glass" | "starry_daynight"

        // Context flags
        public bool IsUpgrade { get; set; }
        public bool IsRepair { get; set; }

        public static SetupWizardDraft CreateFromContext(GlassDeskConfig existingCfg, bool defaultInstalledMode, bool isRepair)
        {
            bool isUpgrade = (existingCfg != null && existingCfg.Initialized);
            SetupWizardDraft d = new SetupWizardDraft();
            d.IsUpgrade = isUpgrade;
            d.IsRepair = isRepair;
            d.UseInstalledMode = isUpgrade ? (existingCfg.InstalledMode || defaultInstalledMode) : defaultInstalledMode;
            d.InstallDir = (!string.IsNullOrWhiteSpace(existingCfg != null ? existingCfg.InstallDir : null))
                ? existingCfg.InstallDir
                : SetupInstallerEngine.GetDefaultInstallDir();

            d.ShortcutMode = isUpgrade ? "skip" : "keep"; // Upgrade never re-imports unless user opts in; fresh defaults to keep on desktop & import
            d.Candidates = new List<DesktopShortcutCandidate>();
            d.AutoCollectNewShortcuts = (isUpgrade && existingCfg.Dock != null) ? existingCfg.Dock.AutoCollectAndRestoreDesktop : false;
            d.CreateDesktopEntry = d.UseInstalledMode;
            d.CreateStartMenuShortcut = d.UseInstalledMode;

            d.EnableStartup = isUpgrade ? StartupHelper.IsEnabled() : false; // Fresh default OFF; upgrade inherits!
            d.StartExpandedOnBoot = isUpgrade ? existingCfg.StartExpandedOnBoot : true;

            if (isUpgrade && existingCfg.Dock != null)
            {
                d.ScrollStyle = existingCfg.Dock.StaticPagedMode ? "paged" : "loop";
            }
            else
            {
                d.ScrollStyle = "loop";
            }

            if (isUpgrade && existingCfg.FileBox != null)
            {
                d.FileBoxMode = !existingCfg.FileBox.Visible ? "off" : (existingCfg.FileBox.SidebarMode ? "drawer" : "pinned");
                d.FileBoxStoragePath = !string.IsNullOrWhiteSpace(existingCfg.FileBox.StoragePath)
                    ? existingCfg.FileBox.StoragePath
                    : FileBoxSettings.CreateDefault().StoragePath;
            }
            else
            {
                d.FileBoxMode = "drawer";
                d.FileBoxStoragePath = FileBoxSettings.CreateDefault().StoragePath;
            }

            string curPerf = (isUpgrade && existingCfg.Performance != null)
                ? RenderPerformance.NormalizeBaseTier(string.IsNullOrEmpty(existingCfg.Performance.Preset) ? existingCfg.Performance.CustomBasePreset : existingCfg.Performance.Preset)
                : RenderPerformance.TierBalanced;
            d.PerformancePreset = curPerf;

            d.StyleChoice = isUpgrade ? "keep_existing" : "follow_system";
            return d;
        }
    }

    public static class SetupInstallerEngine
    {
        private const string UninstallRegSubKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\GlassDesk";

        public static string GetDefaultInstallDir()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
            {
                localAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            }
            return Path.Combine(Path.Combine(localAppData, "Programs"), "GlassDesk");
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) return "0 B";
            if (bytes < 1024L) return bytes + " B";
            if (bytes < 1024L * 1024L) return string.Format("{0:0.0} KB", bytes / 1024.0);
            if (bytes < 1024L * 1024L * 1024L) return string.Format("{0:0.1} MB", bytes / (1024.0 * 1024.0));
            return string.Format("{0:0.2} GB", bytes / (1024.0 * 1024.0 * 1024.0));
        }

        public static bool TryGetFreeDiskSpaceBytes(string dir, out long freeBytes)
        {
            freeBytes = -1;
            if (string.IsNullOrWhiteSpace(dir)) return false;
            try
            {
                string full = Path.GetFullPath(dir.Trim());
                string root = Path.GetPathRoot(full);
                if (string.IsNullOrEmpty(root)) return false;
                DriveInfo di = new DriveInfo(root);
                if (!di.IsReady) return false;
                freeBytes = di.AvailableFreeSpace;
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static bool TryProbeDirectoryWritable(string dir, out string error)
        {
            error = "";
            if (string.IsNullOrWhiteSpace(dir))
            {
                error = L.T("setup_err_path_empty");
                return false;
            }
            string full;
            try
            {
                string trimmed = dir.Trim();
                if (trimmed.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                {
                    error = L.T("setup_err_path_invalid");
                    return false;
                }
                full = Path.GetFullPath(trimmed);
                string root = Path.GetPathRoot(full);
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                {
                    error = L.T("setup_err_drive_missing");
                    return false;
                }
                // Reject Windows system directories to protect OS integrity
                string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                if (!string.IsNullOrEmpty(winDir) && DataSafetyManager.IsPathInsideOrEqual(full, winDir))
                {
                    error = L.T("setup_err_path_protected");
                    return false;
                }
            }
            catch
            {
                error = L.T("setup_err_path_invalid");
                return false;
            }

            // Probe nearest existing directory without leaving empty folders behind
            string probeDir = full;
            while (!string.IsNullOrEmpty(probeDir) && !Directory.Exists(probeDir))
            {
                string parent = Path.GetDirectoryName(probeDir);
                if (string.IsNullOrEmpty(parent) || string.Equals(parent, probeDir, StringComparison.OrdinalIgnoreCase))
                {
                    break;
                }
                probeDir = parent;
            }

            if (string.IsNullOrEmpty(probeDir) || !Directory.Exists(probeDir))
            {
                error = L.T("setup_err_drive_missing");
                return false;
            }

            string probeFile = Path.Combine(probeDir, ".gd_write_probe_" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllText(probeFile, "ok");
                File.Delete(probeFile);
                return true;
            }
            catch
            {
                try { if (File.Exists(probeFile)) File.Delete(probeFile); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SetupWizardWindow"); }
                error = L.T("setup_err_path_unwritable");
                return false;
            }
        }

        public static bool VerifyStagedExecutable(string stagedPath, string expectedSha256, out string error)
        {
            error = "";
            if (string.IsNullOrEmpty(stagedPath) || !File.Exists(stagedPath))
            {
                error = L.T("setup_err_verify_missing");
                return false;
            }
            try
            {
                FileInfo fi = new FileInfo(stagedPath);
                if (fi.Length < 64)
                {
                    error = L.T("setup_err_verify_corrupt");
                    return false;
                }
                byte[] header = new byte[2];
                using (FileStream fs = new FileStream(stagedPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (fs.Read(header, 0, 2) < 2 || header[0] != 0x4D || header[1] != 0x5A) // 'M','Z'
                    {
                        error = L.T("setup_err_verify_pe");
                        return false;
                    }
                }
                if (!string.IsNullOrEmpty(expectedSha256))
                {
                    string actual = AppDataStore.ComputeFileSha256(stagedPath);
                    if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        error = L.T("setup_err_verify_hash");
                        return false;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool CreateWindowsShortcut(string lnkPath, string targetExe, string arguments, string workDir, string description)
        {
            if (string.IsNullOrWhiteSpace(lnkPath) || string.IsNullOrWhiteSpace(targetExe)) return false;
            try
            {
                string parent = Path.GetDirectoryName(lnkPath);
                if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent))
                {
                    Directory.CreateDirectory(parent);
                }
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return false;
                object shell = Activator.CreateInstance(shellType);
                try
                {
                    object sc = shellType.InvokeMember(
                        "CreateShortcut",
                        System.Reflection.BindingFlags.InvokeMethod,
                        null, shell, new object[] { lnkPath });
                    if (sc == null) return false;
                    try
                    {
                        Type st = sc.GetType();
                        st.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { targetExe });
                        if (!string.IsNullOrEmpty(arguments))
                            st.InvokeMember("Arguments", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { arguments });
                        if (!string.IsNullOrEmpty(workDir))
                            st.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { workDir });
                        if (!string.IsNullOrEmpty(description))
                            st.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { description });
                        st.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { targetExe + ",0" });
                        st.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
                        return File.Exists(lnkPath);
                    }
                    finally { Marshal.ReleaseComObject(sc); }
                }
                finally { Marshal.ReleaseComObject(shell); }
            }
            catch
            {
                return false;
            }
        }

        public static void RegisterUninstallEntry(string installedExe, string installDir)
        {
            if (string.IsNullOrWhiteSpace(installedExe)) return;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallRegSubKey))
                {
                    if (key == null) return;
                    key.SetValue("DisplayName", "琉璃桌面 GlassDesk");
                    key.SetValue("DisplayVersion", AppInfo.Version);
                    key.SetValue("Publisher", "zhouSindex");
                    key.SetValue("InstallLocation", installDir ?? "");
                    key.SetValue("DisplayIcon", installedExe);
                    key.SetValue("UninstallString", "\"" + installedExe + "\" --uninstall");
                    key.SetValue("URLInfoAbout", SupportPromptManager.RepoUrl);
                    key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    try
                    {
                        FileInfo fi = new FileInfo(installedExe);
                        int kb = (int)Math.Max(1, fi.Length / 1024L);
                        key.SetValue("EstimatedSize", kb, RegistryValueKind.DWord);
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "SetupWizardWindow"); }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "SetupWizardWindow"); }
        }

        /// <summary>
        /// Executes atomic installation / configuration.
        /// Guarantees: desktop shortcuts, taskbar, startup registry, and config.json are NEVER modified
        /// if path validation, binary copy, SHA-256 verification, or cancellation fails!
        /// </summary>
        public static bool ExecuteSafeInstall(
            SetupWizardDraft draft,
            GlassDeskConfig cfg,
            string sourceExePath,
            bool applyToRealSystem,
            Func<bool> isCancelled,
            Action<string, int> reportProgress,
            out string finalExePath,
            out string error)
        {
            finalExePath = sourceExePath ?? "";
            error = "";

            if (draft == null || cfg == null)
            {
                error = "Invalid setup state.";
                return false;
            }

            if (reportProgress != null) reportProgress(L.T("setup_prog_check"), 10);
            if (isCancelled != null && isCancelled())
            {
                error = L.T("setup_err_cancelled");
                return false;
            }

            string targetExe = sourceExePath ?? "";

            // Phase A: Binary staging & cryptographic verification (zero desktop/config mutations yet!)
            if (draft.UseInstalledMode)
            {
                string probeErr;
                if (!TryProbeDirectoryWritable(draft.InstallDir, out probeErr))
                {
                    error = probeErr;
                    return false;
                }
                if (string.IsNullOrEmpty(sourceExePath) || !File.Exists(sourceExePath))
                {
                    error = L.T("setup_err_src_missing");
                    return false;
                }

                string fullSrc = Path.GetFullPath(sourceExePath);
                string fullDir = Path.GetFullPath(draft.InstallDir.Trim());
                targetExe = Path.Combine(fullDir, "GlassDesk.exe");

                bool sameBinary = string.Equals(fullSrc, Path.GetFullPath(targetExe), StringComparison.OrdinalIgnoreCase);
                if (!sameBinary)
                {
                    if (reportProgress != null) reportProgress(L.T("setup_prog_copy"), 30);

                    string srcHash = AppDataStore.ComputeFileSha256(fullSrc);
                    if (string.IsNullOrEmpty(srcHash))
                    {
                        error = L.T("setup_err_src_missing");
                        return false;
                    }

                    try { Directory.CreateDirectory(fullDir); }
                    catch (Exception ex) { error = ex.Message; return false; }

                    // Ensure no running instance from the destination locks GlassDesk.exe
                    if (applyToRealSystem)
                    {
                        InstanceLockInfo active = DataSafetyManager.ReadActiveInstanceLock();
                        if (active != null && !string.IsNullOrEmpty(active.ExePath) &&
                            string.Equals(Path.GetFullPath(active.ExePath), Path.GetFullPath(targetExe), StringComparison.OrdinalIgnoreCase))
                        {
                            DataSafetyManager.RequestRunningInstanceCleanExit(4000);
                        }
                    }

                    string stagedExe = targetExe + ".staging";
                    string bakExe = targetExe + ".bak";
                    try
                    {
                        if (File.Exists(stagedExe)) File.Delete(stagedExe);
                        byte[] buf = new byte[65536];
                        long totalLen = new FileInfo(fullSrc).Length;
                        long written = 0;
                        using (FileStream inFs = new FileStream(fullSrc, FileMode.Open, FileAccess.Read, FileShare.Read))
                        using (FileStream outFs = new FileStream(stagedExe, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            int read;
                            while ((read = inFs.Read(buf, 0, buf.Length)) > 0)
                            {
                                if (isCancelled != null && isCancelled())
                                {
                                    outFs.Close();
                                    try { File.Delete(stagedExe); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SetupWizardWindow"); }
                                    error = L.T("setup_err_cancelled");
                                    return false;
                                }
                                outFs.Write(buf, 0, read);
                                written += read;
                                if (reportProgress != null && totalLen > 0)
                                {
                                    int pct = 30 + (int)(30.0 * written / totalLen);
                                    reportProgress(L.T("setup_prog_copy"), Math.Min(60, pct));
                                }
                            }
                        }

                        if (reportProgress != null) reportProgress(L.T("setup_prog_verify"), 68);
                        string verifyErr;
                        if (!VerifyStagedExecutable(stagedExe, srcHash, out verifyErr))
                        {
                            try { File.Delete(stagedExe); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SetupWizardWindow"); }
                            error = verifyErr;
                            return false;
                        }

                        if (isCancelled != null && isCancelled())
                        {
                            try { File.Delete(stagedExe); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SetupWizardWindow"); }
                            error = L.T("setup_err_cancelled");
                            return false;
                        }

                        // Atomic swap with full rollback on error
                        if (File.Exists(bakExe)) { try { File.Delete(bakExe); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SetupWizardWindow"); } }
                        bool hadExisting = File.Exists(targetExe);
                        if (hadExisting)
                        {
                            File.Move(targetExe, bakExe);
                        }
                        try
                        {
                            File.Move(stagedExe, targetExe);
                            string finalVerifyErr;
                            if (!VerifyStagedExecutable(targetExe, srcHash, out finalVerifyErr))
                            {
                                throw new IOException(finalVerifyErr);
                            }
                            if (File.Exists(bakExe)) { try { File.Delete(bakExe); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SetupWizardWindow"); } }
                        }
                        catch (Exception swapEx)
                        {
                            try { if (File.Exists(targetExe)) File.Delete(targetExe); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SetupWizardWindow"); }
                            if (hadExisting && File.Exists(bakExe))
                            {
                                try { File.Move(bakExe, targetExe); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SetupWizardWindow"); }
                            }
                            try { if (File.Exists(stagedExe)) File.Delete(stagedExe); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SetupWizardWindow"); }
                            error = swapEx.Message;
                            return false;
                        }
                    }
                    catch (Exception ex)
                    {
                        try { if (File.Exists(stagedExe)) File.Delete(stagedExe); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "SetupWizardWindow"); }
                        error = ex.Message;
                        return false;
                    }
                }
            }

            if (isCancelled != null && isCancelled())
            {
                error = L.T("setup_err_cancelled");
                return false;
            }

            finalExePath = targetExe;

            // Phase B: Binary is verified & runnable -> NOW apply config, shortcuts, and entries!
            if (reportProgress != null) reportProgress(L.T("setup_prog_apply"), 82);

            ApplyDraftToConfig(draft, cfg);

            if (applyToRealSystem)
            {
                if (!string.Equals(draft.ShortcutMode, "skip", StringComparison.OrdinalIgnoreCase)
                    && draft.Candidates != null && draft.Candidates.Count > 0)
                {
                    ImportSelectedShortcutsSafely(draft, cfg);
                }

                StartupHelper.SetEnabledForExe(draft.EnableStartup, finalExePath);

                if (draft.UseInstalledMode)
                {
                    RegisterUninstallEntry(finalExePath, cfg.InstallDir);

                    if (draft.CreateStartMenuShortcut)
                    {
                        string smPrograms = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                        if (!string.IsNullOrEmpty(smPrograms))
                        {
                            string smLnk = Path.Combine(smPrograms, "琉璃桌面 GlassDesk.lnk");
                            if (CreateWindowsShortcut(smLnk, finalExePath, "", cfg.InstallDir, "琉璃桌面 GlassDesk"))
                            {
                                cfg.CreatedStartMenuShortcut = true;
                                cfg.StartMenuShortcutPath = smLnk;
                            }
                        }
                    }

                    if (draft.CreateDesktopEntry)
                    {
                        string uDesk = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                        if (!string.IsNullOrEmpty(uDesk))
                        {
                            string deskLnk = Path.Combine(uDesk, "琉璃桌面 GlassDesk.lnk");
                            if (CreateWindowsShortcut(deskLnk, finalExePath, "", cfg.InstallDir, "琉璃桌面 GlassDesk"))
                            {
                                cfg.CreatedDesktopEntry = true;
                                cfg.DesktopEntryPath = deskLnk;
                            }
                        }
                    }
                }

                cfg.Initialized = true;
                AppDataStore.Save(cfg);
            }
            else
            {
                cfg.Initialized = true;
            }

            if (reportProgress != null) reportProgress(L.T("setup_prog_done"), 100);
            return true;
        }

        public static void ApplyDraftToConfig(SetupWizardDraft draft, GlassDeskConfig cfg)
        {
            if (draft == null || cfg == null) return;

            cfg.InstalledMode = draft.UseInstalledMode;
            cfg.InstallDir = draft.UseInstalledMode && !string.IsNullOrWhiteSpace(draft.InstallDir)
                ? Path.GetFullPath(draft.InstallDir.Trim())
                : "";
            cfg.StartExpandedOnBoot = draft.StartExpandedOnBoot;

            if (cfg.Performance == null) cfg.Performance = PerformanceSettings.CreateDefault();
            RenderPerformance.ApplyPresetToSettings(cfg.Performance, draft.PerformancePreset);
            cfg.PerformancePreset = cfg.Performance.Preset;

            if (cfg.FileBox == null) cfg.FileBox = FileBoxSettings.CreateDefault();
            if (!string.IsNullOrWhiteSpace(draft.FileBoxStoragePath))
            {
                cfg.FileBox.StoragePath = draft.FileBoxStoragePath.Trim();
            }
            if (string.Equals(draft.FileBoxMode, "off", StringComparison.OrdinalIgnoreCase))
            {
                cfg.FileBox.Visible = false;
            }
            else if (string.Equals(draft.FileBoxMode, "pinned", StringComparison.OrdinalIgnoreCase))
            {
                cfg.FileBox.Visible = true;
                cfg.FileBox.SidebarMode = false;
            }
            else
            {
                cfg.FileBox.Visible = true;
                cfg.FileBox.SidebarMode = true;
            }

            if (cfg.Dock == null) cfg.Dock = DockSettings.CreateDefault();
            if (cfg.Docks == null || cfg.Docks.Count == 0) cfg.Docks = new List<DockSettings> { cfg.Dock };
            cfg.Dock.AutoCollectAndRestoreDesktop = draft.AutoCollectNewShortcuts;
            if (string.Equals(draft.ScrollStyle, "paged", StringComparison.OrdinalIgnoreCase))
            {
                cfg.Dock.LoopScrolling = false;
                cfg.Dock.StaticPagedMode = true;
            }
            else
            {
                cfg.Dock.LoopScrolling = true;
                cfg.Dock.StaticPagedMode = false;
            }

            // Style choice: on upgrade with "keep_existing", preserve existing GlobalTheme, independent styles & Festival!
            if (!string.Equals(draft.StyleChoice, "keep_existing", StringComparison.OrdinalIgnoreCase))
            {
                if (cfg.GlobalTheme == null) cfg.GlobalTheme = ThemeSettings.CreateDefault();
                if (cfg.Festival == null) cfg.Festival = FestivalSettings.CreateDefault();
                ThemeSettings t = cfg.GlobalTheme;
                t.ActiveStorePackId = "";
                if (string.Equals(draft.StyleChoice, "follow_system", StringComparison.OrdinalIgnoreCase))
                {
                    t.FollowSystemTheme = true;
                    t.GlassMaterial = "liquid";
                    t.FrostLevel = "custom";
                    t.CustomOpacity = 27;
                    t.BorderMode = "normal";
                    cfg.Festival.Enabled = false;
                }
                else if (string.Equals(draft.StyleChoice, "minimal_liquid", StringComparison.OrdinalIgnoreCase))
                {
                    t.FollowSystemTheme = false;
                    t.ColorPreset = "lavender";
                    t.GlassMaterial = "liquid";
                    t.FrostLevel = "custom";
                    t.CustomOpacity = 27;
                    t.BorderMode = "normal";
                    cfg.Festival.Enabled = false;
                }
                else if (string.Equals(draft.StyleChoice, "sakura_frosted", StringComparison.OrdinalIgnoreCase))
                {
                    t.FollowSystemTheme = false;
                    t.ColorPreset = "sakura_pink";
                    t.GlassMaterial = "frosted";
                    t.FrostLevel = "custom";
                    t.CustomOpacity = 34;
                    t.BorderMode = "lace";
                    t.BorderLaceStyle = "petal";
                    cfg.Festival.Enabled = false;
                }
                else if (string.Equals(draft.StyleChoice, "obsidian_glass", StringComparison.OrdinalIgnoreCase))
                {
                    t.FollowSystemTheme = false;
                    t.ColorPreset = "obsidian_dark";
                    t.GlassMaterial = "liquid";
                    t.FrostLevel = "custom";
                    t.CustomOpacity = 42;
                    t.BorderMode = "normal";
                    cfg.Festival.Enabled = false;
                }
                else if (string.Equals(draft.StyleChoice, "starry_daynight", StringComparison.OrdinalIgnoreCase))
                {
                    t.FollowSystemTheme = false;
                    t.GlassMaterial = "liquid";
                    t.FrostLevel = "custom";
                    t.CustomOpacity = 30;
                    cfg.Festival.Enabled = true;
                    cfg.Festival.Mode = "starry";
                    cfg.Festival.StarryPhaseOverride = "auto";
                }

                // Only sync non-custom docks & synced FileBox (preserves existing independent styles on upgrade!)
                for (int i = 0; i < cfg.Docks.Count; i++)
                {
                    if (cfg.Docks[i] != null && !cfg.Docks[i].UseCustomStyle)
                    {
                        cfg.Docks[i].LocalTheme = t.Clone();
                    }
                }
                if (t.SyncAll && cfg.FileBox != null)
                {
                    cfg.FileBox.LocalTheme = t.Clone();
                }
            }
        }

        private static void ImportSelectedShortcutsSafely(SetupWizardDraft draft, GlassDeskConfig cfg)
        {
            if (cfg.Dock == null) return;
            if (cfg.Dock.Items == null) cfg.Dock.Items = new List<DockItemConfig>();
            if (cfg.Dock.ExcludedShortcutNames == null) cfg.Dock.ExcludedShortcutNames = new List<string>();

            bool moveFromDesktop = string.Equals(draft.ShortcutMode, "move", StringComparison.OrdinalIgnoreCase);

            // Capture desktop layout positions before hiding anything
            int liveCnt;
            DesktopLayoutSnapshot snap = DesktopLayoutManager.CaptureAndMergeSnapshot(false, out liveCnt);
            if (snap == null && moveFromDesktop)
            {
                moveFromDesktop = false;
                DesignTokens.ShowToast(L.T("layout_not_saved"), null, null, 6000);
            }
            Dictionary<string, System.Drawing.Point> posMap = DesktopIconPositioner.CaptureAllDesktopIconPositions();

            // Build deduplication set across ALL docks so upgrades NEVER create duplicate entries
            HashSet<string> existingFullPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (cfg.Docks != null)
            {
                for (int d = 0; d < cfg.Docks.Count; d++)
                {
                    DockSettings ds = cfg.Docks[d];
                    if (ds == null || ds.Items == null) continue;
                    for (int i = 0; i < ds.Items.Count; i++)
                    {
                        DockItemConfig di = ds.Items[i];
                        if (di == null || !di.IsFileSystem) continue;
                        if (di == null) continue;
                        if (!string.IsNullOrEmpty(di.SourceFullPath)) existingFullPaths.Add(di.SourceFullPath);
                        if (!string.IsNullOrEmpty(di.OriginalDesktopPath)) existingFullPaths.Add(di.OriginalDesktopPath);
                        if (!string.IsNullOrEmpty(di.Path)) existingFullPaths.Add(di.Path);
                    }
                }
            }

            var sources = new List<string>();
            for (int i = 0; i < draft.Candidates.Count; i++)
            {
                DesktopShortcutCandidate cand = draft.Candidates[i];
                if (cand == null || string.IsNullOrEmpty(cand.SourcePath)) continue;
                if (!cand.IsSelected)
                {
                    bool hasEx = false;
                    for (int k = 0; k < cfg.Dock.ExcludedShortcutNames.Count; k++)
                    {
                        if (string.Equals(cfg.Dock.ExcludedShortcutNames[k], cand.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            hasEx = true; break;
                        }
                    }
                    if (!hasEx) cfg.Dock.ExcludedShortcutNames.Add(cand.Name);
                    continue;
                }

                if (existingFullPaths.Contains(cand.SourcePath)) continue;

                sources.Add(cand.SourcePath);
            }

            DockShortcuts.Import(cfg, cfg.Dock, sources, moveFromDesktop, false, delegate(DockItemConfig entry)
            {
                DesktopIconRecord rec = DesktopLayoutManager.FindRecordForDockItem(snap, entry);
                if (rec != null && rec.IsPinnedOriginal)
                {
                    entry.OrigDesktopX = rec.X;
                    entry.OrigDesktopY = rec.Y;
                    entry.HasOrigPos = true;
                }
                else
                {
                    System.Drawing.Point pt;
                    if (posMap != null && posMap.TryGetValue(entry.Name, out pt))
                    {
                        entry.OrigDesktopX = pt.X;
                        entry.OrigDesktopY = pt.Y;
                        entry.HasOrigPos = true;
                    }
                }

            }).Notify();
        }
    }

    #endregion
}
