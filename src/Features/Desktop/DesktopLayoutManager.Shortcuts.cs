using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace GlassDesk
{
    public static partial class DesktopLayoutManager
    {
        #region Clean File Restoration & Blank White-Icon Cache Fix

        public static bool IsShortcutExtension(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = Path.GetExtension(path);
            return string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase);
        }

        public static bool FilesAreByteIdentical(string pathA, string pathB)
        {
            if (string.IsNullOrEmpty(pathA) || string.IsNullOrEmpty(pathB)) return false;
            if (!File.Exists(pathA) || !File.Exists(pathB)) return false;
            try
            {
                if (!SameZone(pathA, pathB)) return false;
                FileInfo fa = new FileInfo(pathA);
                FileInfo fb = new FileInfo(pathB);
                if (fa.Length != fb.Length) return false;
                if (fa.Length == 0) return true;
                byte[] bufA = new byte[16384];
                byte[] bufB = new byte[16384];
                using (FileStream sa = new FileStream(pathA, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (FileStream sb = new FileStream(pathB, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    int ra;
                    while ((ra = sa.Read(bufA, 0, bufA.Length)) > 0)
                    {
                        int rb = sb.Read(bufB, 0, ra);
                        if (rb != ra) return false;
                        for (int i = 0; i < ra; i++)
                        {
                            if (bufA[i] != bufB[i]) return false;
                        }
                    }
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string GetUniqueRestorePath(string dir, string fileName)
        {
            string stem = Path.GetFileNameWithoutExtension(fileName);
            string ext = Path.GetExtension(fileName);
            string basePath = Path.Combine(dir, fileName);
            if (!File.Exists(basePath) && !Directory.Exists(basePath)) return basePath;

            for (int n = 1; n <= 999; n++)
            {
                string cand = Path.Combine(dir, string.Format("{0} ({1} {2}){3}", stem, L.T("restore_suffix"), n, ext));
                if (!File.Exists(cand) && !Directory.Exists(cand)) return cand;
            }
            return Path.Combine(dir, string.Format("{0}_{1}{2}", stem, Guid.NewGuid().ToString("N").Substring(0, 6), ext));
        }

        private static string FindExistingIdenticalRestoredCopy(string srcPath, string destDir, string desiredName)
        {
            string preferred = Path.Combine(destDir, desiredName);
            if (File.Exists(preferred))
            {
                try
                {
                    if (string.Equals(Path.GetFullPath(srcPath), Path.GetFullPath(preferred), StringComparison.OrdinalIgnoreCase))
                        return preferred;
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
                if (FilesAreByteIdentical(srcPath, preferred)) return preferred;
            }

            // Scan existing restored suffixes across localized variants ("还原" / "還原" / "Restored")
            // so repeated restores NEVER create extra "(还原 2)", "(还原 3)" duplicate files!
            string stem = Path.GetFileNameWithoutExtension(desiredName);
            string ext = Path.GetExtension(desiredName);
            string[] suffixes = new string[] { L.T("restore_suffix"), "还原", "還原", "Restored" };
            HashSet<string> checkedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int s = 0; s < suffixes.Length; s++)
            {
                string suf = suffixes[s];
                if (string.IsNullOrEmpty(suf)) continue;
                int misses = 0;
                for (int n = 1; n <= 999; n++)
                {
                    string cand = Path.Combine(destDir, string.Format("{0} ({1} {2}){3}", stem, suf, n, ext));
                    if (!checkedPaths.Add(cand)) continue;
                    if (File.Exists(cand))
                    {
                        misses = 0;
                        if (FilesAreByteIdentical(srcPath, cand)) return cand;
                    }
                    else
                    {
                        misses++;
                        if (misses >= 6) break;
                    }
                }
            }
            return null;
        }

        // Optional test/sandbox desktop path overrides (null in production)
        public static string UserDesktopOverride { get; set; }
        public static string PublicDesktopOverride { get; set; }

        internal static string GetLiveUserDesktop()
        {
            if (UserDesktopOverride != null) return UserDesktopOverride;
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        }

        internal static string GetLivePublicDesktop()
        {
            if (PublicDesktopOverride != null) return PublicDesktopOverride;
            return Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        }

        private static bool IsActiveDesktopDirectory(string dir, string userDesktop, string publicDesktop)
        {
            if (string.IsNullOrWhiteSpace(dir)) return false;
            try
            {
                string norm = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!string.IsNullOrWhiteSpace(userDesktop))
                {
                    string uNorm = Path.GetFullPath(userDesktop).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (string.Equals(norm, uNorm, StringComparison.OrdinalIgnoreCase)) return true;
                }
                if (!string.IsNullOrWhiteSpace(publicDesktop))
                {
                    string pNorm = Path.GetFullPath(publicDesktop).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (string.Equals(norm, pNorm, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
            return false;
        }

        public static bool RestoreShortcutFileCleanly(DockItemConfig item, out string actualTargetPath)
        {
            string err;
            return RestoreShortcutFileCleanly(item, out actualTargetPath, out err);
        }

        public static bool RestoreShortcutFileCleanly(DockItemConfig item, out string actualTargetPath, out string errorReason)
        {
            actualTargetPath = null;
            errorReason = "";
            if (item == null || !item.IsFileSystem)
            {
                errorReason = "Missing shortcut record";
                return false;
            }
            if (string.IsNullOrEmpty(item.Path))
            {
                errorReason = "Missing shortcut record path";
                item.RestoreStatus = "failed";
                item.LastRestoreError = errorReason;
                item.CreatedOnLastRestore = false;
                return false;
            }

            // Safety guard: ONLY restore genuine shortcut files (.lnk / .url). Never overwrite ordinary user documents!
            if (!IsShortcutExtension(item.Path))
            {
                errorReason = "Skipped non-shortcut file: " + Path.GetFileName(item.Path);
                item.RestoreStatus = "skipped";
                item.LastRestoreError = errorReason;
                item.CreatedOnLastRestore = false;
                return false;
            }

            string userDesktop = GetLiveUserDesktop();
            string publicDesktop = GetLivePublicDesktop();
            if (string.IsNullOrWhiteSpace(userDesktop) || !Directory.Exists(userDesktop))
            {
                errorReason = "Desktop directory is unavailable or offline";
                item.RestoreStatus = "failed";
                item.LastRestoreError = errorReason;
                item.CreatedOnLastRestore = false;
                return false;
            }

            if (item.ImportMode == DockShortcuts.HiddenMode && item.RemovedFromDesktop)
            {
                try
                {
                    string original;
                    if (DockShortcuts.TryReveal(item, out original))
                    {
                        actualTargetPath = original;
                        return true;
                    }
                    // Never restore a tampered backup or mark an unrelated hidden file as kept.
                    if (string.IsNullOrEmpty(item.CopyId) || !string.Equals(item.CopyId,
                        AppDataStore.ComputeFileSha256(item.Path), StringComparison.OrdinalIgnoreCase))
                        throw new IOException("No verified copy of the hidden shortcut is available.");
                }
                catch (Exception ex)
                {
                    errorReason = ex.Message;
                    item.RestoreStatus = "failed";
                    item.LastRestoreError = errorReason;
                    item.CreatedOnLastRestore = false;
                    return false;
                }
            }

            if (!File.Exists(item.Path))
            {
                // If the user already moved/restored the shortcut manually to the desktop, mark as kept rather than failed!
                string existingCandidate = !string.IsNullOrEmpty(item.OriginalDesktopPath) ? item.OriginalDesktopPath : item.SourceFullPath;
                if (!string.IsNullOrEmpty(existingCandidate) && File.Exists(existingCandidate))
                {
                    item.RemovedFromDesktop = false;
                    item.RestoreStatus = "kept";
                    item.LastRestoreError = "";
                    item.LastRestoredPath = existingCandidate;
                    item.CreatedOnLastRestore = false;
                    actualTargetPath = existingCandidate;
                    return true;
                }
                errorReason = "Managed copy not found: " + item.Path;
                item.RestoreStatus = "failed";
                item.LastRestoreError = errorReason;
                item.CreatedOnLastRestore = false;
                return false;
            }

            try
            {
                string targetPath = !string.IsNullOrEmpty(item.OriginalDesktopPath) ? item.OriginalDesktopPath : item.SourceFullPath;
                string parentDir = "";
                string desiredName = "";
                try
                {
                    if (!string.IsNullOrEmpty(targetPath) && IsShortcutExtension(targetPath))
                    {
                        parentDir = Path.GetDirectoryName(targetPath);
                        desiredName = Path.GetFileName(targetPath);
                    }
                }
                catch
                {
                    parentDir = "";
                    desiredName = "";
                }

                if (string.IsNullOrEmpty(desiredName) || !IsShortcutExtension(desiredName))
                {
                    desiredName = Path.GetFileName(item.Path);
                }

                // Group A7: Only restore into an active desktop directory (prevents invisible restores when OneDrive/Desktop moved)
                if (string.IsNullOrEmpty(parentDir) || !Directory.Exists(parentDir) || !IsActiveDesktopDirectory(parentDir, userDesktop, publicDesktop))
                {
                    parentDir = userDesktop;
                }

                // Note: Saved OrigDesktopX/Y are NOT mutated before restore succeeds;
                // DesktopIconPositioner clamps into live monitor bounds at icon-placement time using ComputeClampedDesktopPosition.

                string writtenPath;
                bool createdNewFile;
                try
                {
                    writtenPath = CopyShortcutNoOverwrite(item.Path, parentDir, desiredName, out createdNewFile);
                }
                catch (UnauthorizedAccessException)
                {
                    // Public Desktop or protected directory requires admin; restore safely to User Desktop without overwriting
                    writtenPath = CopyShortcutNoOverwrite(item.Path, userDesktop, desiredName, out createdNewFile);
                }

                if (string.IsNullOrEmpty(writtenPath))
                {
                    errorReason = "Could not allocate unique destination filename";
                    item.RestoreStatus = "failed";
                    item.LastRestoreError = errorReason;
                    item.CreatedOnLastRestore = false;
                    return false;
                }

                item.RemovedFromDesktop = false;
                item.CreatedOnLastRestore = createdNewFile;
                item.RestoreStatus = createdNewFile ? "restored" : "kept";
                item.LastRestoreError = "";
                item.LastRestoredPath = writtenPath;
                actualTargetPath = writtenPath;
                return true;
            }
            catch (Exception ex)
            {
                errorReason = ex.Message;
                item.RestoreStatus = "failed";
                item.LastRestoreError = errorReason;
                item.CreatedOnLastRestore = false;
                return false;
            }
        }

        public static void ComputeClampedDesktopPosition(int origX, int origY, out int clampedX, out int clampedY)
        {
            clampedX = origX;
            clampedY = origY;
            try
            {
                System.Drawing.Point pt = new System.Drawing.Point(origX, origY);
                Forms.Screen[] all = Forms.Screen.AllScreens;
                for (int i = 0; i < all.Length; i++)
                {
                    System.Drawing.Rectangle wa = all[i].WorkingArea;
                    if (pt.X >= wa.Left - 16 && pt.X <= wa.Right - 24 && pt.Y >= wa.Top - 16 && pt.Y <= wa.Bottom - 24)
                    {
                        return; // already inside a live connected monitor!
                    }
                }
                System.Drawing.Rectangle pri = Forms.Screen.PrimaryScreen.WorkingArea;
                clampedX = Math.Max(pri.Left + 24, Math.Min(pri.Right - 96, pt.X));
                clampedY = Math.Max(pri.Top + 24, Math.Min(pri.Bottom - 110, pt.Y));
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
        }

        public static void ClampPositionToVisibleDesktop(DockItemConfig item)
        {
            if (item == null || !item.HasOrigPos) return;
            int cx, cy;
            ComputeClampedDesktopPosition(item.OrigDesktopX, item.OrigDesktopY, out cx, out cy);
            item.OrigDesktopX = cx;
            item.OrigDesktopY = cy;
        }

        internal static string CopyShortcutNoOverwrite(string srcPath, string destDir, string desiredName, out bool createdNewFile)
        {
            createdNewFile = false;
            // Idempotent check: reuse exact preferred path OR an existing byte-identical "(还原 N)" / "(Restored N)" copy!
            string existingIdentical = FindExistingIdenticalRestoredCopy(srcPath, destDir, desiredName);
            if (!string.IsNullOrEmpty(existingIdentical))
            {
                return existingIdentical;
            }

            for (int attempt = 0; attempt < 32; attempt++)
            {
                string destination = GetUniqueRestorePath(destDir, desiredName);
                try
                {
                    CopyVerified(srcPath, destination);
                    createdNewFile = true;
                    return destination;
                }
                catch (IOException)
                {
                    if (!File.Exists(destination)) throw;
                }
            }
            return null;
        }

        private static void NotifyPath(int eventId, uint flags, string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            IntPtr p = Marshal.StringToHGlobalUni(path);
            try { SHChangeNotify(eventId, flags, p, IntPtr.Zero); }
            finally { Marshal.FreeHGlobal(p); }
        }

        internal static void NotifyShortcutAttributes(string path)
        {
            if (UserDesktopOverride != null) return;
            try { NotifyPath(SHCNE_UPDATEITEM, SHCNF_PATHW | SHCNF_FLUSHNOWAIT, path); }
            catch (Exception ex) { AppLog.Swallow(ex, "Shortcut.Notify"); }
        }

        private static void NotifyFilesCreated(List<string> restoredPaths)
        {
            try
            {
                HashSet<string> dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (restoredPaths != null)
                {
                    for (int i = 0; i < restoredPaths.Count; i++)
                    {
                        string p = restoredPaths[i];
                        if (string.IsNullOrEmpty(p)) continue;
                        NotifyPath(SHCNE_CREATE, SHCNF_PATHW | SHCNF_FLUSHNOWAIT, p);
                        NotifyPath(SHCNE_UPDATEITEM, SHCNF_PATHW | SHCNF_FLUSHNOWAIT, p);
                        string d = Path.GetDirectoryName(p);
                        if (!string.IsNullOrEmpty(d)) dirs.Add(d);
                    }
                }
                dirs.Add(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
                foreach (string dir in dirs)
                {
                    if (Directory.Exists(dir))
                    {
                        NotifyPath(SHCNE_UPDATEDIR, SHCNF_PATHW | SHCNF_FLUSH, dir);
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
        }

        /// <summary>
        /// Forces Windows 10/11 Explorer to extract & display real icons for all restored shortcuts
        /// (eliminates blank white paper icons that survive F5) WITHOUT restarting explorer.exe.
        /// </summary>
        public static void RefreshRestoredShortcutIcons(List<string> restoredPaths)
        {
            try
            {
                // 1. Pre-warm Windows Shell icon extraction for each restored .lnk/.url (large + small)
                if (restoredPaths != null)
                {
                    for (int i = 0; i < restoredPaths.Count; i++)
                    {
                        string p = restoredPaths[i];
                        if (string.IsNullOrEmpty(p) || !File.Exists(p)) continue;

                        SHFILEINFOW sfiLarge = new SHFILEINFOW();
                        SHGetFileInfoW(p, 0, ref sfiLarge, (uint)Marshal.SizeOf(typeof(SHFILEINFOW)), SHGFI_ICON | SHGFI_LARGEICON | SHGFI_SYSICONINDEX);
                        if (sfiLarge.hIcon != IntPtr.Zero) NativeMethods.DestroyIcon(sfiLarge.hIcon);

                        SHFILEINFOW sfiSmall = new SHFILEINFOW();
                        SHGetFileInfoW(p, 0, ref sfiSmall, (uint)Marshal.SizeOf(typeof(SHFILEINFOW)), SHGFI_ICON | SHGFI_SMALLICON | SHGFI_SYSICONINDEX);
                        if (sfiSmall.hIcon != IntPtr.Zero) NativeMethods.DestroyIcon(sfiSmall.hIcon);

                        NotifyPath(SHCNE_UPDATEITEM, SHCNF_PATHW | SHCNF_FLUSHNOWAIT, p);
                    }
                }

                // 2. Broadcast SHCNE_ASSOCCHANGED so Explorer drops any stale blank white-page icon slot
                SHChangeNotify(SHCNE_ASSOCCHANGED, SHCNF_IDLIST | SHCNF_FLUSH, IntPtr.Zero, IntPtr.Zero);

                // 3. Trigger Windows built-in silent desktop icon cache refresh (ie4uinit.exe -show)
                try
                {
                    string sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
                    string ie4 = Path.Combine(sys32, "ie4uinit.exe");
                    if (File.Exists(ie4))
                    {
                        ProcessStartInfo psi = new ProcessStartInfo();
                        psi.FileName = ie4;
                        psi.Arguments = "-show";
                        psi.CreateNoWindow = true;
                        psi.UseShellExecute = false;
                        psi.WindowStyle = ProcessWindowStyle.Hidden;
                        Process proc = Process.Start(psi);
                        if (proc != null) proc.WaitForExit(1500);
                    }
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }

                // 4. Ask desktop SysListView32 to redraw every item image immediately
                IntPtr lv = GetDesktopListViewHandle();
                if (lv != IntPtr.Zero)
                {
                    int cnt = SendMessage(lv, LVM_GETITEMCOUNT, IntPtr.Zero, IntPtr.Zero).ToInt32();
                    if (cnt > 0)
                    {
                        SendMessage(lv, LVM_REDRAWITEMS, IntPtr.Zero, new IntPtr(cnt - 1));
                    }
                    InvalidateRect(lv, IntPtr.Zero, true);
                    UpdateWindow(lv);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DesktopLayoutManager"); }
        }

        #endregion
    }
}
