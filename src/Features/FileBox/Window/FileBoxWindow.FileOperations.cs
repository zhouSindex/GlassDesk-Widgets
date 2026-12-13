using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using Microsoft.VisualBasic.FileIO;

namespace GlassDesk
{
    public partial class FileBoxWindow
    {
        private void OpenEntry(StoredEntry entry)
        {
            if (entry == null || string.IsNullOrEmpty(entry.FullPath)) return;
            try
            {
                Process.Start(new ProcessStartInfo { FileName = entry.FullPath, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(L.F("dlg_open_fail_msg", entry.Name, ex.Message), L.T("msg_tip"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private bool IsInsideStorage(string path)
        {
            try
            {
                string storageRoot = Path.GetFullPath(_boxCfg.StoragePath).TrimEnd('\\') + "\\";
                string candidate = Path.GetFullPath(path).TrimEnd('\\');
                if (string.Equals(candidate + "\\", storageRoot, StringComparison.OrdinalIgnoreCase)) return true;
                string parent = Path.GetDirectoryName(candidate);
                if (!string.IsNullOrEmpty(parent) &&
                    string.Equals(parent.TrimEnd('\\') + "\\", storageRoot, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); }
            return false;
        }

        private string GetUniqueDestPath(string targetDir, string name, bool isDir)
        {
            string dest = Path.Combine(targetDir, name);
            if (!File.Exists(dest) && !Directory.Exists(dest)) return dest;

            string baseName = isDir ? name : Path.GetFileNameWithoutExtension(name);
            string ext = isDir ? "" : Path.GetExtension(name);
            int idx = 2;
            while (true)
            {
                string candidate = Path.Combine(targetDir, string.Format("{0} ({1}){2}", baseName, idx, ext));
                if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
                idx++;
            }
        }

        private void ImportPathsIntoStorage(string[] paths, bool copyMode)
        {
            ImportPathsIntoStorage(paths, copyMode ? "copy" : "move");
        }

        private void ImportPathsIntoStorage(string[] paths, string actionMode)
        {
            bool shortcutMode = string.Equals(actionMode, "shortcut", StringComparison.OrdinalIgnoreCase);
            bool copyMode = string.Equals(actionMode, "copy", StringComparison.OrdinalIgnoreCase);
            AppDataStore.EnsureDirectory(_boxCfg.StoragePath);
            List<string> errors = new List<string>();
            int skipped = 0, completed = 0;

            for (int i = 0; i < paths.Length; i++)
            {
                string src = paths[i];
                if (string.IsNullOrEmpty(src) || IsInsideStorage(src))
                { skipped++; errors.Add(src + " — " + L.T("box_already")); continue; }
                try
                {
                    bool isDir = Directory.Exists(src);
                    bool isFile = !isDir && File.Exists(src);
                    if (!isDir && !isFile) { skipped++; errors.Add(src + " — " + L.T("box_gone")); continue; }

                    string name = Path.GetFileName(src.TrimEnd('\\', '/'));
                    if (shortcutMode)
                    {
                        string lnkBase = isDir ? name : Path.GetFileNameWithoutExtension(name);
                        if (string.IsNullOrEmpty(lnkBase)) lnkBase = name;
                        string lnkDest = GetUniqueDestPath(_boxCfg.StoragePath, lnkBase + ".lnk", false);
                        if (!AppDataStore.CreateShortcutLink(lnkDest, src, "GlassDesk FileBox Entry"))
                        {
                            errors.Add(name + "：无法创建快捷方式入口");
                        }
                        else completed++;
                        continue;
                    }

                    if (isDir)
                    {
                        string srcFull = Path.GetFullPath(src).TrimEnd('\\') + "\\";
                        string dstRoot = Path.GetFullPath(_boxCfg.StoragePath).TrimEnd('\\') + "\\";
                        if (dstRoot.StartsWith(srcFull, StringComparison.OrdinalIgnoreCase))
                        { skipped++; errors.Add(src + " — " + L.T("box_self")); continue; }
                    }

                    string dest = GetUniqueDestPath(_boxCfg.StoragePath, name, isDir);

                    if (isDir)
                    {
                        if (copyMode) FileSystem.CopyDirectory(src, dest, UIOption.OnlyErrorDialogs);
                        else FileSystem.MoveDirectory(src, dest, UIOption.OnlyErrorDialogs);
                    }
                    else
                    {
                        if (copyMode) FileSystem.CopyFile(src, dest, UIOption.OnlyErrorDialogs);
                        else FileSystem.MoveFile(src, dest, UIOption.OnlyErrorDialogs);
                    }
                    completed++;
                }
                catch (Exception ex)
                {
                    errors.Add(Path.GetFileName(src) + "：" + ex.Message);
                }
            }

            QueueLocalRefresh();
            if (errors.Count == 0 && completed > 1) DesignTokens.ShowToast(L.F("box_result", completed, 0, 0), null, null, 2200);
            if (errors.Count > 0)
            {
                MessageBox.Show(L.F("box_result", completed, skipped, paths.Length - completed - skipped) + "\n" + string.Join("\n", errors.ToArray()), L.T("box_import_partial_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void CreateNewFolderPrompt()
        {
            _isModalDialogOpen = true;
            try
            {
                SimpleInputDialog dlg = new SimpleInputDialog(L.T("box_new_folder_title"), L.T("box_new_folder_prompt"), L.T("box_new_folder_title"));
                if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.InputText))
                {
                    try
                    {
                        string safeName = SanitizeFileName(dlg.InputText);
                        if (string.IsNullOrEmpty(safeName)) return;
                        Directory.CreateDirectory(GetUniqueDestPath(_boxCfg.StoragePath, safeName, true));
                        QueueLocalRefresh();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(L.F("box_new_folder_err", ex.Message), L.T("msg_error"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
            }
            finally
            {
                _isModalDialogOpen = false;
            }
        }

        private void RenameEntryPrompt(StoredEntry entry)
        {
            if (entry == null) return;
            _isModalDialogOpen = true;
            try
            {
                SimpleInputDialog dlg = new SimpleInputDialog(L.T("box_rename_title"), L.T("box_rename_prompt"), entry.Name);
                if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.InputText))
                {
                    string safeName = SanitizeFileName(dlg.InputText);
                    if (string.IsNullOrEmpty(safeName) || string.Equals(safeName, entry.Name, StringComparison.Ordinal)) return;
                    try
                    {
                        string newPath = Path.Combine(Path.GetDirectoryName(entry.FullPath), safeName);
                        if (entry.IsDirectory) Directory.Move(entry.FullPath, newPath);
                        else File.Move(entry.FullPath, newPath);
                        QueueLocalRefresh();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(L.F("box_rename_err", ex.Message), L.T("msg_error"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
            }
            finally
            {
                _isModalDialogOpen = false;
            }
        }

        private void MoveEntryBackToDesktop(StoredEntry entry)
        {
            if (entry == null) return;
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string dest = GetUniqueDestPath(desktop, entry.Name, entry.IsDirectory);
                if (entry.IsDirectory) FileSystem.MoveDirectory(entry.FullPath, dest, UIOption.OnlyErrorDialogs);
                else FileSystem.MoveFile(entry.FullPath, dest, UIOption.OnlyErrorDialogs);
                QueueLocalRefresh();
            }
            catch (Exception ex)
            {
                MessageBox.Show(L.F("box_move_back_err", ex.Message), L.T("msg_error"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void RecycleEntry(StoredEntry entry)
        {
            if (entry == null) return;
            if (MessageBox.Show(L.F("box_recycle_msg", entry.Name), L.T("box_recycle_title"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

            try
            {
                if (entry.IsDirectory) FileSystem.DeleteDirectory(entry.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                else FileSystem.DeleteFile(entry.FullPath, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                QueueLocalRefresh();
            }
            catch (Exception ex)
            {
                MessageBox.Show(L.F("box_recycle_err", ex.Message), L.T("msg_error"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void SweepDesktopFilesIntoBox()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            List<string> candidates = new List<string>();

            try
            {
                string[] dirs = Directory.GetDirectories(desktop);
                for (int i = 0; i < dirs.Length; i++) candidates.Add(dirs[i]);

                string[] files = Directory.GetFiles(desktop);
                for (int i = 0; i < files.Length; i++)
                {
                    string ext = Path.GetExtension(files[i]);
                    string name = Path.GetFileName(files[i]);
                    if (string.Equals(ext, ".lnk", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ext, ".url", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase) ||
                        AppDataStore.IsSelfName(name))
                    {
                        continue;
                    }
                    candidates.Add(files[i]);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); }

            if (candidates.Count == 0)
            {
                MessageBox.Show(L.T("box_sweep_none"), L.T("box_sweep_title"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine(L.F("box_sweep_found", candidates.Count));
            for (int i = 0; i < Math.Min(candidates.Count, 8); i++) sb.AppendLine("• " + Path.GetFileName(candidates[i]));
            if (candidates.Count > 8) sb.AppendLine(L.F("box_sweep_more", candidates.Count));
            sb.AppendLine(L.T("box_sweep_confirm"));

            if (MessageBox.Show(sb.ToString(), L.T("box_sweep_title"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                ImportPathsIntoStorage(candidates.ToArray(), false);
            }
        }

        private static string SanitizeFileName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            for (int i = 0; i < invalid.Length; i++) name = name.Replace(invalid[i].ToString(), "");
            return name.Trim();
        }
    }
}
