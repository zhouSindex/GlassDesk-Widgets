using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Windows;
using Microsoft.Win32;

namespace GlassDesk
{
    [DataContract]
    public class InstanceLockInfo
    {
        [DataMember]
        public int Pid { get; set; }

        [DataMember]
        public string ExePath { get; set; }

        [DataMember]
        public bool InstalledMode { get; set; }

        [DataMember]
        public string Version { get; set; }

        [DataMember]
        public string StartedUtc { get; set; }
    }

    public static class DataSafetyManager
    {
        public const string RequestExitEventName = "Local\\GlassDesk_RequestExit_v1";
        private const string UninstallRegSubKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\GlassDesk";

        // Explicit allowlist of GlassDesk's own distributable files.
        // Uninstall NEVER runs blind recursive Directory.Delete so user documents / FileBox inside install dir survive 100%!
        public static readonly string[] OwnedAppFileNames = new string[]
        {
            "GlassDesk.exe",
            "GlassDesk.exe.bak",
            "LICENSE",
            "使用说明.txt"
        };

        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public static void WriteInstanceLock(GlassDeskConfig cfg)
        {
            try
            {
                InstanceLockInfo info = new InstanceLockInfo();
                info.Pid = Process.GetCurrentProcess().Id;
                try { info.ExePath = Process.GetCurrentProcess().MainModule.FileName; } catch { info.ExePath = ""; }
                info.InstalledMode = (cfg != null && cfg.InstalledMode);
                info.Version = AppInfo.Version;
                info.StartedUtc = DateTime.UtcNow.ToString("o");

                using (MemoryStream ms = new MemoryStream())
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(InstanceLockInfo));
                    ser.WriteObject(ms, info);
                    string p = AppDataStore.InstanceLockPath;
                    File.WriteAllText(p, Utf8NoBom.GetString(ms.ToArray()), Utf8NoBom);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }
        }

        public static void ClearInstanceLockIfOwned()
        {
            try
            {
                string p = AppDataStore.InstanceLockPath;
                if (!File.Exists(p)) return;
                InstanceLockInfo cur = ReadInstanceLockRaw();
                int myPid = Process.GetCurrentProcess().Id;
                if (cur == null || cur.Pid == myPid || !IsProcessAlive(cur.Pid))
                {
                    File.Delete(p);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }
        }

        public static InstanceLockInfo ReadActiveInstanceLock()
        {
            InstanceLockInfo info = ReadInstanceLockRaw();
            if (info == null) return null;
            if (info.Pid <= 0 || !IsProcessAlive(info.Pid)) return null;
            return info;
        }

        private static InstanceLockInfo ReadInstanceLockRaw()
        {
            try
            {
                string p = AppDataStore.InstanceLockPath;
                if (!File.Exists(p)) return null;
                byte[] bytes = File.ReadAllBytes(p);
                if (bytes.Length == 0) return null;
                using (MemoryStream ms = new MemoryStream(bytes))
                {
                    DataContractJsonSerializer ser = new DataContractJsonSerializer(typeof(InstanceLockInfo));
                    return ser.ReadObject(ms) as InstanceLockInfo;
                }
            }
            catch { return null; }
        }

        private static bool IsProcessAlive(int pid)
        {
            try
            {
                Process p = Process.GetProcessById(pid);
                if (p == null) return false;
                try { return !p.HasExited; }
                finally { p.Dispose(); }
            }
            catch { return false; }
        }

        public static bool RequestRunningInstanceCleanExit(int timeoutMs)
        {
            try
            {
                EventWaitHandle evt = null;
                try
                {
                    evt = EventWaitHandle.OpenExisting(RequestExitEventName);
                    evt.Set();
                }
                catch
                {
                    return false;
                }
                finally
                {
                    if (evt != null) { try { evt.Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); } }
                }

                Stopwatch sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < timeoutMs)
                {
                    InstanceLockInfo lk = ReadActiveInstanceLock();
                    if (lk == null || lk.Pid == Process.GetCurrentProcess().Id) return true;
                    Thread.Sleep(120);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }
            return false;
        }

        public static string NormalizeDirWithSlash(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return "";
            try
            {
                string full = Path.GetFullPath(dir.Trim());
                return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            }
            catch { return ""; }
        }

        public static bool IsPathInsideOrEqual(string candidatePath, string rootDir)
        {
            if (string.IsNullOrWhiteSpace(candidatePath) || string.IsNullOrWhiteSpace(rootDir)) return false;
            try
            {
                string cNorm = NormalizeDirWithSlash(candidatePath);
                string rNorm = NormalizeDirWithSlash(rootDir);
                if (string.IsNullOrEmpty(cNorm) || string.IsNullOrEmpty(rNorm)) return false;
                return cNorm.StartsWith(rNorm, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static bool IsFileInsideDir(string filePath, string dirPath)
        {
            if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(dirPath)) return false;
            try
            {
                string fFull = Path.GetFullPath(filePath.Trim());
                string dNorm = NormalizeDirWithSlash(dirPath);
                if (string.IsNullOrEmpty(dNorm)) return false;
                return fFull.StartsWith(dNorm, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        public static List<string> PlanOwnedAppFileDeletions(string installDir, string protectedFileBoxDir, out bool fileBoxInsideInstall)
        {
            List<string> toDelete = new List<string>();
            fileBoxInsideInstall = false;
            if (string.IsNullOrWhiteSpace(installDir) || !Directory.Exists(installDir)) return toDelete;

            fileBoxInsideInstall = IsPathInsideOrEqual(protectedFileBoxDir, installDir);

            // Never delete files if the user's FileBox IS literally the install root directory itself
            string instNorm = NormalizeDirWithSlash(installDir);
            string boxNorm = NormalizeDirWithSlash(protectedFileBoxDir);
            bool sameRoot = !string.IsNullOrEmpty(boxNorm) && string.Equals(instNorm, boxNorm, StringComparison.OrdinalIgnoreCase);

            for (int i = 0; i < OwnedAppFileNames.Length; i++)
            {
                string candidate = Path.Combine(installDir, OwnedAppFileNames[i]);
                if (!File.Exists(candidate)) continue;
                if (!sameRoot && !string.IsNullOrEmpty(protectedFileBoxDir) && IsFileInsideDir(candidate, protectedFileBoxDir))
                {
                    continue;
                }
                toDelete.Add(candidate);
            }
            return toDelete;
        }

        public static bool IsDirectoryEmpty(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return false;
            try
            {
                if (Directory.GetFiles(dir).Length > 0) return false;
                if (Directory.GetDirectories(dir).Length > 0) return false;
                return true;
            }
            catch { return false; }
        }

        public static int DeleteOwnedAppFilesSafe(string installDir, string protectedFileBoxDir, string skipRunningExePath, out bool fileBoxInsideInstall, out bool removedEmptyDir)
        {
            removedEmptyDir = false;
            List<string> files = PlanOwnedAppFileDeletions(installDir, protectedFileBoxDir, out fileBoxInsideInstall);
            int deleted = 0;
            string skipNorm = "";
            if (!string.IsNullOrEmpty(skipRunningExePath))
            {
                try { skipNorm = Path.GetFullPath(skipRunningExePath); } catch { skipNorm = skipRunningExePath; }
            }

            for (int i = 0; i < files.Count; i++)
            {
                string f = files[i];
                try
                {
                    if (!string.IsNullOrEmpty(skipNorm) &&
                        string.Equals(Path.GetFullPath(f), skipNorm, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    File.SetAttributes(f, FileAttributes.Normal);
                    File.Delete(f);
                    if (!File.Exists(f)) deleted++;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }
            }

            // ONLY remove installDir if completely empty AND NOT equal to protectedFileBoxDir!
            if (!fileBoxInsideInstall && IsDirectoryEmpty(installDir))
            {
                try
                {
                    Directory.Delete(installDir, false);
                    removedEmptyDir = !Directory.Exists(installDir);
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }
            }
            return deleted;
        }

        public static void ScheduleSelfExeDelete(string runningExePath, string installDirIfSafeToRmdir)
        {
            if (string.IsNullOrWhiteSpace(runningExePath) || !File.Exists(runningExePath)) return;
            try
            {
                string safeExe = Path.GetFullPath(runningExePath).Replace("\"", "");
                StringBuilder cmd = new StringBuilder();
                cmd.Append("ping 127.0.0.1 -n 3 >nul & del /f /q \"").Append(safeExe).Append("\"");
                if (!string.IsNullOrWhiteSpace(installDirIfSafeToRmdir))
                {
                    // `rd` WITHOUT /s ONLY succeeds if the directory is 100% empty (never deletes user files!)
                    string safeDir = Path.GetFullPath(installDirIfSafeToRmdir).TrimEnd('\\').Replace("\"", "");
                    cmd.Append(" & rd \"").Append(safeDir).Append("\" >nul 2>nul");
                }
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "cmd.exe";
                psi.Arguments = "/c " + cmd.ToString();
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }
        }

        public static void RemoveOwnedStartupAndEntries(GlassDeskConfig cfg)
        {
            // Only removes HKCU\...\Run\GlassDeskSuite if value genuinely references GlassDesk
            try { StartupHelper.RemoveIfOwned(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }

            // Remove optional Add/Remove Programs uninstall registration if created by GlassDesk
            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallRegSubKey, false); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }

            if (cfg != null)
            {
                if (cfg.CreatedStartMenuShortcut && !string.IsNullOrEmpty(cfg.StartMenuShortcutPath))
                {
                    TryDeleteOwnedShortcut(cfg.StartMenuShortcutPath);
                    cfg.CreatedStartMenuShortcut = false;
                }
                if (cfg.CreatedDesktopEntry && !string.IsNullOrEmpty(cfg.DesktopEntryPath))
                {
                    TryDeleteOwnedShortcut(cfg.DesktopEntryPath);
                    cfg.CreatedDesktopEntry = false;
                }
            }
        }

        private static void TryDeleteOwnedShortcut(string lnkPath)
        {
            try
            {
                if (string.IsNullOrEmpty(lnkPath) || !File.Exists(lnkPath)) return;
                if (!string.Equals(Path.GetExtension(lnkPath), ".lnk", StringComparison.OrdinalIgnoreCase)) return;
                string name = Path.GetFileNameWithoutExtension(lnkPath);
                if (!AppDataStore.IsSelfName(name)) return;
                File.Delete(lnkPath);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }
        }

        public static List<DockItemConfig> CollectManagedShortcutRecords(GlassDeskConfig cfg)
        {
            List<DockItemConfig> list = new List<DockItemConfig>();
            if (cfg == null || cfg.Docks == null) return list;
            for (int d = 0; d < cfg.Docks.Count; d++)
            {
                DockSettings ds = cfg.Docks[d];
                if (ds == null || ds.Items == null) continue;
                for (int i = 0; i < ds.Items.Count; i++)
                {
                    DockItemConfig it = ds.Items[i];
                    if (it == null || !it.IsFileSystem) continue;
                    AppDataStore.BackfillItemProvenance(it);
                    if (it.RemovedFromDesktop ||
                        string.Equals(it.RestoreStatus, "failed", StringComparison.OrdinalIgnoreCase) ||
                        DesktopLayoutManager.IsShortcutExtension(it.Path))
                    {
                        list.Add(it);
                    }
                }
            }
            return list;
        }

        public static void RestoreAllManagedShortcuts(
            GlassDeskConfig cfg,
            bool onlyHiddenOrFailed,
            out List<DockItemConfig> restored,
            out List<string> actualPaths,
            out List<DockItemConfig> failed,
            bool resumeOnNextLaunch = false)
        {
            restored = new List<DockItemConfig>();
            actualPaths = new List<string>();
            failed = new List<DockItemConfig>();
            if (cfg == null || cfg.Docks == null) return;

            for (int d = 0; d < cfg.Docks.Count; d++)
            {
                DockSettings ds = cfg.Docks[d];
                if (ds == null || ds.Items == null) continue;
                for (int i = 0; i < ds.Items.Count; i++)
                {
                    DockItemConfig it = ds.Items[i];
                    if (it == null || !it.IsFileSystem) continue;
                    bool shouldTry = onlyHiddenOrFailed
                        ? (it.RemovedFromDesktop || string.Equals(it.RestoreStatus, "failed", StringComparison.OrdinalIgnoreCase))
                        : (it.RemovedFromDesktop || !string.IsNullOrEmpty(it.OriginalDesktopPath) || !string.IsNullOrEmpty(it.SourceFullPath));
                    if (!shouldTry) continue;
                    if (!DesktopLayoutManager.IsShortcutExtension(it.Path) && !it.RemovedFromDesktop) continue;

                    string written;
                    string err;
                    if (DesktopLayoutManager.RestoreShortcutFileCleanly(it, out written, out err))
                    {
                        if (!resumeOnNextLaunch) DockShortcuts.KeepVisible(cfg, it);
                        restored.Add(it);
                        actualPaths.Add(written);
                    }
                    else
                    {
                        failed.Add(it);
                    }
                }
            }

            AppDataStore.Save(cfg);
            if (restored.Count > 0)
            {
                try { DesktopIconPositioner.RestorePositionsOnDesktop(restored, actualPaths); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }
            }
        }

        public static bool ExportShortcutToFolder(DockItemConfig item, string destDir, out string exportedPath, out string error)
        {
            exportedPath = null;
            error = "";
            if (item == null || !item.IsFileSystem || string.IsNullOrEmpty(item.Path) || !File.Exists(item.Path))
            {
                error = "Managed copy missing";
                return false;
            }
            if (!DesktopLayoutManager.IsShortcutExtension(item.Path))
            {
                error = "Not a shortcut file (.lnk / .url)";
                return false;
            }
            if (string.IsNullOrWhiteSpace(destDir) || !Directory.Exists(destDir))
            {
                error = "Destination folder does not exist";
                return false;
            }
            try
            {
                string desired = !string.IsNullOrEmpty(item.OriginalDesktopPath)
                    ? Path.GetFileName(item.OriginalDesktopPath)
                    : Path.GetFileName(item.Path);
                if (string.IsNullOrEmpty(desired) || !DesktopLayoutManager.IsShortcutExtension(desired))
                    desired = Path.GetFileName(item.Path);

                string stem = Path.GetFileNameWithoutExtension(desired);
                string ext = Path.GetExtension(desired);
                string dst = Path.Combine(destDir, desired);
                if (File.Exists(dst))
                {
                    if (DesktopLayoutManager.FilesAreByteIdentical(item.Path, dst))
                    {
                        exportedPath = dst;
                        return true;
                    }
                    for (int n = 1; n <= 999; n++)
                    {
                        string cand = Path.Combine(destDir, string.Format("{0} ({1} {2}){3}", stem, L.T("restore_suffix"), n, ext));
                        if (File.Exists(cand))
                        {
                            if (DesktopLayoutManager.FilesAreByteIdentical(item.Path, cand)) { exportedPath = cand; return true; }
                            continue;
                        }
                        dst = cand;
                        break;
                    }
                }
                DesktopLayoutManager.CopyVerified(item.Path, dst);
                exportedPath = dst;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
