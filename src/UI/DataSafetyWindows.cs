using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaFontFamily = System.Windows.Media.FontFamily;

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
                    if (it == null) continue;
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
            out List<DockItemConfig> failed)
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
                    if (it == null) continue;
                    bool shouldTry = onlyHiddenOrFailed
                        ? (it.RemovedFromDesktop || string.Equals(it.RestoreStatus, "failed", StringComparison.OrdinalIgnoreCase))
                        : (it.RemovedFromDesktop || !string.IsNullOrEmpty(it.OriginalDesktopPath) || !string.IsNullOrEmpty(it.SourceFullPath));
                    if (!shouldTry) continue;
                    if (!DesktopLayoutManager.IsShortcutExtension(it.Path) && !it.RemovedFromDesktop) continue;

                    string written;
                    string err;
                    if (DesktopLayoutManager.RestoreShortcutFileCleanly(it, out written, out err))
                    {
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
            if (item == null || string.IsNullOrEmpty(item.Path) || !File.Exists(item.Path))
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
                byte[] raw = File.ReadAllBytes(item.Path);
                using (FileStream fs = new FileStream(dst, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                {
                    fs.Write(raw, 0, raw.Length);
                    fs.Flush();
                }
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

    internal static class SafetyUiFactory
    {
        public static readonly MediaFontFamily UiFont = new MediaFontFamily("Microsoft YaHei UI");
        public static readonly SolidColorBrush BgWindow = new SolidColorBrush(MediaColor.FromRgb(248, 246, 253));
        public static readonly SolidColorBrush CardBg = new SolidColorBrush(MediaColor.FromRgb(255, 255, 255));
        public static readonly SolidColorBrush CardBorder = new SolidColorBrush(MediaColor.FromRgb(226, 218, 244));
        public static readonly SolidColorBrush Accent = new SolidColorBrush(MediaColor.FromRgb(126, 86, 216));
        public static readonly SolidColorBrush Danger = new SolidColorBrush(MediaColor.FromRgb(204, 62, 74));
        public static readonly SolidColorBrush TextPrimary = new SolidColorBrush(MediaColor.FromRgb(34, 24, 58));
        public static readonly SolidColorBrush TextSecondary = new SolidColorBrush(MediaColor.FromRgb(104, 92, 132));
        public static readonly SolidColorBrush WarnBg = new SolidColorBrush(MediaColor.FromRgb(255, 246, 224));
        public static readonly SolidColorBrush WarnBorder = new SolidColorBrush(MediaColor.FromRgb(236, 186, 84));
        public static readonly SolidColorBrush WarnText = new SolidColorBrush(MediaColor.FromRgb(128, 78, 12));
        public static readonly SolidColorBrush OkBg = new SolidColorBrush(MediaColor.FromRgb(232, 248, 238));
        public static readonly SolidColorBrush OkText = new SolidColorBrush(MediaColor.FromRgb(28, 124, 68));
        public static readonly SolidColorBrush ErrBg = new SolidColorBrush(MediaColor.FromRgb(254, 234, 236));
        public static readonly SolidColorBrush ErrText = new SolidColorBrush(MediaColor.FromRgb(178, 38, 52));

        public static Button MakeRoundedButton(string text, SolidColorBrush bg, SolidColorBrush fg, SolidColorBrush border, double height, double padX, RoutedEventHandler onClick)
        {
            Button btn = new Button
            {
                Content = text,
                Height = height,
                Padding = new Thickness(padX, 0, padX, 0),
                FontSize = 12.5,
                FontWeight = (bg == Accent || bg == Danger) ? FontWeights.SemiBold : FontWeights.Normal,
                FontFamily = UiFont,
                Background = bg,
                Foreground = fg,
                BorderBrush = border ?? bg,
                BorderThickness = new Thickness(border != null ? 1 : 0),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            bd.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            bd.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent) });
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            btn.Template = tpl;
            if (onClick != null) btn.Click += onClick;
            return btn;
        }
    }

    // Compact 3-way drop choice dialog so users never accidentally move real documents into FileBox!
    public sealed class FileBoxDropChoiceDialog : Window
    {
        public string ChosenAction { get; private set; } // "" (cancel) | "move" | "copy" | "shortcut"
        public bool RememberChoice { get; private set; }

        private CheckBox _rememberCb;

        public FileBoxDropChoiceDialog(string[] droppedPaths, string targetFolder)
        {
            ChosenAction = "";
            RememberChoice = false;
            int count = (droppedPaths != null) ? droppedPaths.Length : 0;

            Title = L.T("box_drop_dlg_title");
            Width = 456;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Background = SafetyUiFactory.BgWindow;

            StackPanel root = new StackPanel { Margin = new Thickness(20, 18, 20, 18) };
            root.Children.Add(new TextBlock
            {
                Text = L.F("box_drop_dlg_h1", count),
                FontSize = 15.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextPrimary
            });
            root.Children.Add(new TextBlock
            {
                Text = L.T("box_drop_dlg_note"),
                FontSize = 11.8,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 12)
            });

            // Sample filenames + exact target directory card
            Border infoCard = new Border
            {
                Background = SafetyUiFactory.CardBg,
                BorderBrush = SafetyUiFactory.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel infoStack = new StackPanel();
            if (count > 0)
            {
                StringBuilder sample = new StringBuilder();
                int show = Math.Min(3, count);
                for (int i = 0; i < show; i++)
                {
                    if (i > 0) sample.Append(" · ");
                    sample.Append(Path.GetFileName((droppedPaths[i] ?? "").TrimEnd('\\', '/')));
                }
                if (count > show) sample.Append(" ...");
                infoStack.Children.Add(new TextBlock
                {
                    Text = sample.ToString(),
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = SafetyUiFactory.UiFont,
                    Foreground = SafetyUiFactory.TextPrimary,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            infoStack.Children.Add(new TextBlock
            {
                Text = L.F("box_drop_target_fmt", targetFolder ?? ""),
                FontSize = 11.2,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
            infoCard.Child = infoStack;
            root.Children.Add(infoCard);

            // 3 prominent action buttons
            Grid btnGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            btnGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Button bCopy = SafetyUiFactory.MakeRoundedButton(L.T("box_drop_btn_copy"), SafetyUiFactory.Accent, MediaBrushes.White, null, 36, 8, delegate { Pick("copy"); });
            Button bMove = SafetyUiFactory.MakeRoundedButton(L.T("box_drop_btn_move"), SafetyUiFactory.CardBg, SafetyUiFactory.TextPrimary, SafetyUiFactory.CardBorder, 36, 8, delegate { Pick("move"); });
            Button bLink = SafetyUiFactory.MakeRoundedButton(L.T("box_drop_btn_link"), SafetyUiFactory.CardBg, SafetyUiFactory.TextPrimary, SafetyUiFactory.CardBorder, 36, 8, delegate { Pick("shortcut"); });
            bCopy.IsDefault = true;
            Grid.SetColumn(bCopy, 0);
            Grid.SetColumn(bMove, 2);
            Grid.SetColumn(bLink, 4);
            btnGrid.Children.Add(bCopy);
            btnGrid.Children.Add(bMove);
            btnGrid.Children.Add(bLink);
            root.Children.Add(btnGrid);

            Grid foot = new Grid();
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _rememberCb = new CheckBox
            {
                Content = L.T("box_drop_remember_cb"),
                FontSize = 11.2,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextSecondary,
                VerticalAlignment = VerticalAlignment.Center
            };
            Button bCancel = SafetyUiFactory.MakeRoundedButton(L.T("btn_cancel"), SafetyUiFactory.CardBg, SafetyUiFactory.TextSecondary, SafetyUiFactory.CardBorder, 28, 14, delegate
            {
                ChosenAction = "";
                DialogResult = false;
                Close();
            });
            bCancel.IsCancel = true;
            Grid.SetColumn(_rememberCb, 0);
            Grid.SetColumn(bCancel, 1);
            foot.Children.Add(_rememberCb);
            foot.Children.Add(bCancel);
            root.Children.Add(foot);

            Content = root;
        }

        private void Pick(string action)
        {
            ChosenAction = action;
            RememberChoice = (_rememberCb != null && _rememberCb.IsChecked == true);
            DialogResult = true;
            Close();
        }
    }

    // Independent Recovery Manager for viewing provenance, retrying failed restores, exporting copies, and locating backups
    public sealed class RecoveryManagerWindow : Window
    {
        private readonly GlassDeskConfig _cfg;
        private StackPanel _listPanel;
        private TextBlock _summaryLbl;

        public RecoveryManagerWindow(GlassDeskConfig cfg)
        {
            _cfg = cfg ?? AppDataStore.Load();
            Title = L.T("rec_title");
            Width = 680;
            Height = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            MinWidth = 560;
            MinHeight = 380;
            Background = SafetyUiFactory.BgWindow;

            BuildUI();
            RefreshList();
        }

        private void BuildUI()
        {
            Grid root = new Grid { Margin = new Thickness(20, 16, 20, 16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            StackPanel hdr = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            hdr.Children.Add(new TextBlock
            {
                Text = L.T("rec_h1"),
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextPrimary
            });
            _summaryLbl = new TextBlock
            {
                FontSize = 12,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextSecondary,
                Margin = new Thickness(0, 3, 0, 0)
            };
            hdr.Children.Add(_summaryLbl);
            Grid.SetRow(hdr, 0);
            root.Children.Add(hdr);

            Border frame = new Border
            {
                Background = SafetyUiFactory.CardBg,
                BorderBrush = SafetyUiFactory.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(8)
            };
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            _listPanel = new StackPanel();
            sv.Content = _listPanel;
            frame.Child = sv;
            Grid.SetRow(frame, 1);
            root.Children.Add(frame);

            Grid foot = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel leftBtns = new StackPanel { Orientation = Orientation.Horizontal };
            Button openBoxBtn = SafetyUiFactory.MakeRoundedButton(L.T("rec_open_box"), SafetyUiFactory.CardBg, SafetyUiFactory.TextPrimary, SafetyUiFactory.CardBorder, 32, 12, delegate
            {
                string boxDir = (_cfg.FileBox != null) ? _cfg.FileBox.StoragePath : "";
                if (!string.IsNullOrEmpty(boxDir))
                {
                    AppDataStore.EnsureDirectory(boxDir);
                    try { Process.Start("explorer.exe", "\"" + boxDir + "\""); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }
                }
            });
            Button openIdxBtn = SafetyUiFactory.MakeRoundedButton(L.T("rec_open_idx"), SafetyUiFactory.CardBg, SafetyUiFactory.TextPrimary, SafetyUiFactory.CardBorder, 32, 12, delegate
            {
                AppDataStore.WriteRecoveryIndexAtomic(_cfg);
                try { Process.Start("explorer.exe", "/select,\"" + AppDataStore.RecoveryIndexPath + "\""); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }
            });
            openIdxBtn.Margin = new Thickness(8, 0, 0, 0);
            leftBtns.Children.Add(openBoxBtn);
            leftBtns.Children.Add(openIdxBtn);
            Grid.SetColumn(leftBtns, 0);
            foot.Children.Add(leftBtns);

            StackPanel rightBtns = new StackPanel { Orientation = Orientation.Horizontal };
            Button restoreAllBtn = SafetyUiFactory.MakeRoundedButton(L.T("rec_restore_all"), SafetyUiFactory.Accent, MediaBrushes.White, null, 32, 14, delegate
            {
                List<DockItemConfig> ok, fail;
                List<string> paths;
                DataSafetyManager.RestoreAllManagedShortcuts(_cfg, true, out ok, out paths, out fail);
                RefreshList();
                if (fail.Count > 0)
                    MessageBox.Show(L.F("rec_batch_partial", ok.Count, fail.Count), L.T("rec_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                else if (ok.Count > 0)
                    MessageBox.Show(L.F("dlg_restore_done_msg", ok.Count), L.T("dlg_restore_done_title"), MessageBoxButton.OK, MessageBoxImage.Information);
                else
                    MessageBox.Show(L.T("dlg_restore_none_msg"), L.T("msg_tip"), MessageBoxButton.OK, MessageBoxImage.Information);
            });
            Button closeBtn = SafetyUiFactory.MakeRoundedButton(L.T("btn_close"), SafetyUiFactory.CardBg, SafetyUiFactory.TextPrimary, SafetyUiFactory.CardBorder, 32, 14, delegate { Close(); });
            closeBtn.Margin = new Thickness(8, 0, 0, 0);
            rightBtns.Children.Add(restoreAllBtn);
            rightBtns.Children.Add(closeBtn);
            Grid.SetColumn(rightBtns, 1);
            foot.Children.Add(rightBtns);

            Grid.SetRow(foot, 2);
            root.Children.Add(foot);
            Content = root;
        }

        private void RefreshList()
        {
            _listPanel.Children.Clear();
            List<DockItemConfig> items = DataSafetyManager.CollectManagedShortcutRecords(_cfg);
            int hiddenCnt = 0, failCnt = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].RemovedFromDesktop) hiddenCnt++;
                if (string.Equals(items[i].RestoreStatus, "failed", StringComparison.OrdinalIgnoreCase)) failCnt++;
            }
            _summaryLbl.Text = L.F("rec_summary_fmt", items.Count, hiddenCnt, failCnt);

            if (items.Count == 0)
            {
                _listPanel.Children.Add(new TextBlock
                {
                    Text = L.T("rec_empty"),
                    FontSize = 13,
                    FontFamily = SafetyUiFactory.UiFont,
                    Foreground = SafetyUiFactory.TextSecondary,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 60, 0, 0)
                });
                return;
            }

            for (int i = 0; i < items.Count; i++)
            {
                _listPanel.Children.Add(CreateItemRow(items[i]));
            }
        }

        private UIElement CreateItemRow(DockItemConfig item)
        {
            bool isFailed = string.Equals(item.RestoreStatus, "failed", StringComparison.OrdinalIgnoreCase);
            bool isHidden = item.RemovedFromDesktop;
            bool isRestored = string.Equals(item.RestoreStatus, "restored", StringComparison.OrdinalIgnoreCase);

            Border row = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = isFailed ? SafetyUiFactory.ErrBg : SafetyUiFactory.BgWindow,
                BorderBrush = isFailed ? new SolidColorBrush(MediaColor.FromRgb(242, 174, 180)) : SafetyUiFactory.CardBorder,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(11, 8, 11, 8),
                Margin = new Thickness(0, 0, 0, 6)
            };

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel();
            StackPanel topLine = new StackPanel { Orientation = Orientation.Horizontal };
            topLine.Children.Add(new TextBlock
            {
                Text = item.Name ?? "(unnamed)",
                FontSize = 12.8,
                FontWeight = FontWeights.SemiBold,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextPrimary,
                VerticalAlignment = VerticalAlignment.Center
            });

            string statusTxt = isFailed ? L.T("rec_st_failed") : (isHidden ? L.T("rec_st_managed") : (isRestored ? L.T("rec_st_restored") : L.T("rec_st_kept")));
            SolidColorBrush stBg = isFailed ? SafetyUiFactory.ErrBg : (isHidden ? SafetyUiFactory.WarnBg : SafetyUiFactory.OkBg);
            SolidColorBrush stFg = isFailed ? SafetyUiFactory.ErrText : (isHidden ? SafetyUiFactory.WarnText : SafetyUiFactory.OkText);
            Border pill = new Border
            {
                CornerRadius = new CornerRadius(7),
                Background = stBg,
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(8, 0, 0, 0),
                Child = new TextBlock { Text = statusTxt, FontSize = 10.5, FontFamily = SafetyUiFactory.UiFont, Foreground = stFg, FontWeight = FontWeights.SemiBold }
            };
            topLine.Children.Add(pill);

            if (string.Equals(item.SourceOriginKind, "public_desktop", StringComparison.OrdinalIgnoreCase))
            {
                topLine.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Background = SafetyUiFactory.CardBg,
                    BorderBrush = SafetyUiFactory.CardBorder,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(5, 0.5, 5, 0.5),
                    Margin = new Thickness(5, 0, 0, 0),
                    Child = new TextBlock { Text = L.T("rec_origin_public"), FontSize = 10, FontFamily = SafetyUiFactory.UiFont, Foreground = SafetyUiFactory.TextSecondary }
                });
            }
            left.Children.Add(topLine);

            string src = !string.IsNullOrEmpty(item.SourceFullPath) ? item.SourceFullPath : (item.OriginalDesktopPath ?? item.Path ?? "");
            string shortId = (!string.IsNullOrEmpty(item.CopyId) && item.CopyId.Length >= 8) ? item.CopyId.Substring(0, 8) : "-";
            string posStr = item.HasOrigPos ? string.Format("({0},{1})", item.OrigDesktopX, item.OrigDesktopY) : "-";
            left.Children.Add(new TextBlock
            {
                Text = L.F("rec_meta_fmt", src, shortId, posStr),
                FontSize = 10.8,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextSecondary,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 10, 0)
            });

            if (isFailed && !string.IsNullOrEmpty(item.LastRestoreError))
            {
                left.Children.Add(new TextBlock
                {
                    Text = L.F("rec_err_fmt", item.LastRestoreError),
                    FontSize = 10.8,
                    FontFamily = SafetyUiFactory.UiFont,
                    Foreground = SafetyUiFactory.ErrText,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 10, 0)
                });
            }

            Grid.SetColumn(left, 0);
            g.Children.Add(left);

            DockItemConfig captured = item;
            StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Button retryBtn = SafetyUiFactory.MakeRoundedButton(L.T("rec_btn_retry"), SafetyUiFactory.Accent, MediaBrushes.White, null, 27, 9, delegate
            {
                string written, err;
                if (DesktopLayoutManager.RestoreShortcutFileCleanly(captured, out written, out err))
                {
                    AppDataStore.Save(_cfg);
                    try { DesktopIconPositioner.RestorePositionsOnDesktop(new List<DockItemConfig> { captured }, new List<string> { written }); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }
                    RefreshList();
                }
                else
                {
                    AppDataStore.Save(_cfg);
                    RefreshList();
                    MessageBox.Show(L.F("rec_err_fmt", err), L.T("rec_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            });
            Button exportBtn = SafetyUiFactory.MakeRoundedButton(L.T("rec_btn_export"), SafetyUiFactory.CardBg, SafetyUiFactory.TextPrimary, SafetyUiFactory.CardBorder, 27, 9, delegate
            {
                using (Forms.FolderBrowserDialog fbd = new Forms.FolderBrowserDialog())
                {
                    fbd.SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    if (fbd.ShowDialog() == Forms.DialogResult.OK)
                    {
                        string exp, err;
                        if (DataSafetyManager.ExportShortcutToFolder(captured, fbd.SelectedPath, out exp, out err))
                        {
                            MessageBox.Show(L.F("rec_export_ok", exp), L.T("rec_title"), MessageBoxButton.OK, MessageBoxImage.Information);
                        }
                        else
                        {
                            MessageBox.Show(L.F("rec_err_fmt", err), L.T("rec_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                        }
                    }
                }
            });
            Button locateBtn = SafetyUiFactory.MakeRoundedButton(L.T("rec_btn_locate"), SafetyUiFactory.CardBg, SafetyUiFactory.TextPrimary, SafetyUiFactory.CardBorder, 27, 9, delegate
            {
                if (!string.IsNullOrEmpty(captured.Path) && File.Exists(captured.Path))
                {
                    try { Process.Start("explorer.exe", "/select,\"" + captured.Path + "\""); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }
                }
                else
                {
                    try { Process.Start("explorer.exe", "\"" + AppDataStore.ManagedShortcutsDir + "\""); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }
                }
            });
            exportBtn.Margin = new Thickness(5, 0, 0, 0);
            locateBtn.Margin = new Thickness(5, 0, 0, 0);
            actions.Children.Add(retryBtn);
            actions.Children.Add(exportBtn);
            actions.Children.Add(locateBtn);
            Grid.SetColumn(actions, 1);
            g.Children.Add(actions);

            row.Child = g;
            return row;
        }
    }

    // Safe single-file Uninstaller Wizard (`GlassDesk.exe --uninstall` or Tray Menu -> Uninstall)
    // Implements the exact 3-button PRD workflow: Restore Desktop First | Continue Uninstall | Cancel
    public sealed class UninstallWindow : Window
    {
        private readonly GlassDeskConfig _cfg;
        private readonly string _targetExePath;
        private readonly string _installDir;
        private readonly bool _isFromRunningHost;
        private readonly Action _stopHostBeforeUninstall;

        private TextBox _feedbackBox;
        private RadioButton _tbRestoreRadio;
        private RadioButton _tbKeepRadio;
        private TextBlock _statusLbl;
        private bool _hasTbConflict;
        private string _tbConflictKind;

        public bool DidUninstall { get; private set; }

        public UninstallWindow(GlassDeskConfig cfg, string targetExePath, bool isFromRunningHost, Action stopHostBeforeUninstall)
        {
            _cfg = cfg ?? AppDataStore.Load();
            _targetExePath = !string.IsNullOrEmpty(targetExePath) ? targetExePath : GetCurrentExePath();
            _installDir = !string.IsNullOrEmpty(_cfg.InstallDir) && Directory.Exists(_cfg.InstallDir)
                ? _cfg.InstallDir
                : Path.GetDirectoryName(_targetExePath);
            _isFromRunningHost = isFromRunningHost;
            _stopHostBeforeUninstall = stopHostBeforeUninstall;
            _hasTbConflict = ThemeEngine.DetectTaskbarManualConflict(out _tbConflictKind);

            Title = L.T("uninst_win_title");
            Width = 532;
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Background = SafetyUiFactory.BgWindow;

            BuildUI();
        }

        private static string GetCurrentExePath()
        {
            try { return Process.GetCurrentProcess().MainModule.FileName; } catch { return ""; }
        }

        private void BuildUI()
        {
            StackPanel root = new StackPanel { Margin = new Thickness(24, 22, 24, 20) };

            root.Children.Add(new TextBlock
            {
                Text = L.T("uninst_h1"),
                FontSize = 18.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextPrimary
            });
            root.Children.Add(new TextBlock
            {
                Text = L.T("uninst_body"),
                FontSize = 12.8,
                LineHeight = 20,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 7, 0, 14)
            });

            // Protection & state summary card
            string boxDir = (_cfg.FileBox != null && !string.IsNullOrEmpty(_cfg.FileBox.StoragePath))
                ? _cfg.FileBox.StoragePath
                : FileBoxSettings.CreateDefault().StoragePath;
            bool boxInsideInstall = DataSafetyManager.IsPathInsideOrEqual(boxDir, _installDir);
            int hiddenCount = CountHiddenShortcuts(_cfg);

            Border card = new Border
            {
                Background = SafetyUiFactory.CardBg,
                BorderBrush = SafetyUiFactory.CardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(14, 11, 14, 11),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel cs = new StackPanel();
            _statusLbl = new TextBlock
            {
                Text = L.F("uninst_stat_shortcuts", hiddenCount),
                FontSize = 12.2,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextPrimary
            };
            cs.Children.Add(_statusLbl);

            Grid boxRow = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            boxRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            boxRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel boxInfo = new StackPanel();
            boxInfo.Children.Add(new TextBlock
            {
                Text = L.T("uninst_box_keep_title"),
                FontSize = 12.2,
                FontWeight = FontWeights.SemiBold,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.OkText
            });
            boxInfo.Children.Add(new TextBlock
            {
                Text = boxDir,
                FontSize = 11,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextSecondary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 10, 0)
            });
            Button openFolderBtn = SafetyUiFactory.MakeRoundedButton(L.T("uninst_open_folder"), SafetyUiFactory.CardBg, SafetyUiFactory.TextPrimary, SafetyUiFactory.CardBorder, 28, 11, delegate
            {
                AppDataStore.EnsureDirectory(boxDir);
                try { Process.Start("explorer.exe", "\"" + boxDir + "\""); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }
            });
            openFolderBtn.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(boxInfo, 0);
            Grid.SetColumn(openFolderBtn, 1);
            boxRow.Children.Add(boxInfo);
            boxRow.Children.Add(openFolderBtn);
            cs.Children.Add(boxRow);

            if (boxInsideInstall)
            {
                cs.Children.Add(new Border
                {
                    Background = SafetyUiFactory.WarnBg,
                    BorderBrush = SafetyUiFactory.WarnBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(7),
                    Padding = new Thickness(9, 5, 9, 5),
                    Margin = new Thickness(0, 8, 0, 0),
                    Child = new TextBlock
                    {
                        Text = L.T("uninst_box_inside_warn"),
                        FontSize = 11.2,
                        FontFamily = SafetyUiFactory.UiFont,
                        Foreground = SafetyUiFactory.WarnText,
                        TextWrapping = TextWrapping.Wrap
                    }
                });
            }

            cs.Children.Add(new TextBlock
            {
                Text = L.F("uninst_stat_startup", StartupHelper.IsOwnedByGlassDesk() ? L.T("uninst_yes_remove") : L.T("uninst_none")),
                FontSize = 11.4,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextSecondary,
                Margin = new Thickness(0, 8, 0, 0)
            });
            card.Child = cs;
            root.Children.Add(card);

            // Taskbar manual-edit conflict selector (only appears if user modified taskbar after GlassDesk!)
            if (_hasTbConflict)
            {
                Border cf = new Border
                {
                    Background = SafetyUiFactory.WarnBg,
                    BorderBrush = SafetyUiFactory.WarnBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(12, 9, 12, 9),
                    Margin = new Thickness(0, 0, 0, 12)
                };
                StackPanel cfs = new StackPanel();
                cfs.Children.Add(new TextBlock
                {
                    Text = L.F("uninst_tb_conflict_h", _tbConflictKind),
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = SafetyUiFactory.UiFont,
                    Foreground = SafetyUiFactory.WarnText,
                    TextWrapping = TextWrapping.Wrap
                });
                _tbKeepRadio = new RadioButton
                {
                    Content = L.T("uninst_tb_keep_manual"),
                    IsChecked = true,
                    FontSize = 11.6,
                    FontFamily = SafetyUiFactory.UiFont,
                    Foreground = SafetyUiFactory.TextPrimary,
                    Margin = new Thickness(0, 6, 0, 2)
                };
                _tbRestoreRadio = new RadioButton
                {
                    Content = L.T("uninst_tb_restore_orig"),
                    FontSize = 11.6,
                    FontFamily = SafetyUiFactory.UiFont,
                    Foreground = SafetyUiFactory.TextPrimary,
                    Margin = new Thickness(0, 2, 0, 0)
                };
                cfs.Children.Add(_tbKeepRadio);
                cfs.Children.Add(_tbRestoreRadio);
                cf.Child = cfs;
                root.Children.Add(cf);
            }

            // Optional feedback input (local only — zero telemetry!)
            root.Children.Add(new TextBlock
            {
                Text = L.T("uninst_feedback_lbl"),
                FontSize = 11.8,
                FontFamily = SafetyUiFactory.UiFont,
                Foreground = SafetyUiFactory.TextSecondary,
                Margin = new Thickness(0, 0, 0, 5)
            });
            _feedbackBox = new TextBox
            {
                Height = 56,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 12,
                FontFamily = SafetyUiFactory.UiFont,
                Padding = new Thickness(8, 6, 8, 6),
                Background = SafetyUiFactory.CardBg,
                BorderBrush = SafetyUiFactory.CardBorder,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 16)
            };
            root.Children.Add(_feedbackBox);

            // Exact 3-button row: 先恢复桌面 | 继续卸载 | 取消
            Grid foot = new Grid();
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
            foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button btnRestoreFirst = SafetyUiFactory.MakeRoundedButton(L.T("uninst_btn_restore"), SafetyUiFactory.Accent, MediaBrushes.White, null, 36, 15, OnRestoreFirstClick);
            Button btnContinue = SafetyUiFactory.MakeRoundedButton(L.T("uninst_btn_continue"), SafetyUiFactory.Danger, MediaBrushes.White, null, 36, 15, OnContinueUninstallClick);
            Button btnCancel = SafetyUiFactory.MakeRoundedButton(L.T("btn_cancel"), SafetyUiFactory.CardBg, SafetyUiFactory.TextPrimary, SafetyUiFactory.CardBorder, 36, 16, delegate
            {
                DialogResult = false;
                Close();
            });
            btnCancel.IsCancel = true;

            Grid.SetColumn(btnRestoreFirst, 0);
            Grid.SetColumn(btnContinue, 2);
            Grid.SetColumn(btnCancel, 4);
            foot.Children.Add(btnRestoreFirst);
            foot.Children.Add(btnContinue);
            foot.Children.Add(btnCancel);
            root.Children.Add(foot);

            Content = root;
        }

        private static int CountHiddenShortcuts(GlassDeskConfig cfg)
        {
            int c = 0;
            if (cfg == null || cfg.Docks == null) return 0;
            for (int d = 0; d < cfg.Docks.Count; d++)
            {
                List<DockItemConfig> items = cfg.Docks[d] != null ? cfg.Docks[d].Items : null;
                if (items == null) continue;
                for (int i = 0; i < items.Count; i++)
                    if (items[i] != null && items[i].RemovedFromDesktop) c++;
            }
            return c;
        }

        private void OnRestoreFirstClick(object sender, RoutedEventArgs e)
        {
            if (_cfg.Dock != null) _cfg.Dock.AutoCollectAndRestoreDesktop = false;
            List<DockItemConfig> ok, fail;
            List<string> paths;
            DataSafetyManager.RestoreAllManagedShortcuts(_cfg, true, out ok, out paths, out fail);
            _statusLbl.Text = L.F("uninst_stat_shortcuts", CountHiddenShortcuts(_cfg));

            if (fail.Count > 0)
            {
                MessageBox.Show(L.F("rec_batch_partial", ok.Count, fail.Count), L.T("uninst_win_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                RecoveryManagerWindow rw = new RecoveryManagerWindow(_cfg);
                rw.Owner = this;
                rw.ShowDialog();
                _statusLbl.Text = L.F("uninst_stat_shortcuts", CountHiddenShortcuts(_cfg));
            }
            else
            {
                MessageBox.Show(L.F("uninst_restored_keep_app", ok.Count), L.T("uninst_win_title"), MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }

        private void OnContinueUninstallClick(object sender, RoutedEventArgs e)
        {
            // Save optional feedback locally only (zero hidden network call)
            try
            {
                string fb = (_feedbackBox != null) ? (_feedbackBox.Text ?? "").Trim() : "";
                if (fb.Length > 0)
                {
                    string fbPath = Path.Combine(AppDataStore.DataDir, "uninstall_feedback.txt");
                    File.AppendAllText(fbPath, string.Format("[{0}] v{1}\r\n{2}\r\n\r\n", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), AppInfo.Version, fb), new UTF8Encoding(false));
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }

            // Step 1: Stop auto-collection & disable watchdog BEFORE touching desktop/files
            if (_cfg.Dock != null)
            {
                _cfg.Dock.AutoCollectAndRestoreDesktop = false;
                _cfg.Dock.WatchdogRestoreOnKill = false;
            }
            DesktopWatchdog.SignalCleanExit();
            AppDataStore.Save(_cfg);

            if (!_isFromRunningHost)
            {
                DataSafetyManager.RequestRunningInstanceCleanExit(4500);
            }

            // Step 2: Restore all managed shortcuts safely with idempotent zero-overwrite engine
            List<DockItemConfig> ok, fail;
            List<string> paths;
            DataSafetyManager.RestoreAllManagedShortcuts(_cfg, true, out ok, out paths, out fail);
            if (fail.Count > 0)
            {
                MessageBox.Show(L.F("uninst_restore_failed_halt", fail.Count), L.T("uninst_win_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                RecoveryManagerWindow rw = new RecoveryManagerWindow(_cfg);
                rw.Owner = this;
                rw.ShowDialog();
                _statusLbl.Text = L.F("uninst_stat_shortcuts", CountHiddenShortcuts(_cfg));
                if (CountHiddenShortcuts(_cfg) > 0)
                {
                    // Halt binary deletion if user still has unrecovered shortcuts so nothing is lost!
                    return;
                }
            }

            // Step 3: Restore taskbar respecting user's conflict choice
            if (_hasTbConflict && _tbKeepRadio != null && _tbKeepRadio.IsChecked == true)
            {
                ThemeEngine.DiscardTaskbarBackupsKeepingCurrent();
            }
            else if (ThemeEngine.HasAnyTaskbarBackup())
            {
                ThemeEngine.RestoreTaskbar(true, true);
            }

            // Step 4: Remove ONLY startup entries & Start Menu/Desktop shortcuts created by GlassDesk
            DataSafetyManager.RemoveOwnedStartupAndEntries(_cfg);
            AppDataStore.Save(_cfg);

            // Step 5: Remove ONLY owned app files, strictly protecting FileBox even if inside installDir!
            string boxDir = (_cfg.FileBox != null) ? _cfg.FileBox.StoragePath : "";
            string curExe = GetCurrentExePath();
            bool boxInsideInstall, removedDir;
            DataSafetyManager.DeleteOwnedAppFilesSafe(_installDir, boxDir, curExe, out boxInsideInstall, out removedDir);

            // Defer removing the running GlassDesk.exe only when inside an explicit install directory (or confirmed uninstall)
            bool sameRoot = !string.IsNullOrEmpty(boxDir) &&
                string.Equals(DataSafetyManager.NormalizeDirWithSlash(_installDir), DataSafetyManager.NormalizeDirWithSlash(boxDir), StringComparison.OrdinalIgnoreCase);
            bool selfInInstall = !string.IsNullOrEmpty(curExe) && DataSafetyManager.IsFileInsideDir(curExe, _installDir);
            bool selfIsProtected = !sameRoot && DataSafetyManager.IsFileInsideDir(curExe, boxDir);
            if (_cfg.InstalledMode && selfInInstall && !selfIsProtected)
            {
                DataSafetyManager.ScheduleSelfExeDelete(curExe, boxInsideInstall ? null : _installDir);
            }

            DidUninstall = true;
            string doneMsg = _cfg.InstalledMode
                ? L.F("uninst_done_installed", ok.Count, boxDir)
                : L.F("uninst_done_portable", ok.Count, boxDir);
            MessageBox.Show(doneMsg, L.T("uninst_win_title"), MessageBoxButton.OK, MessageBoxImage.Information);

            DialogResult = true;
            Close();
            if (_stopHostBeforeUninstall != null)
            {
                try { _stopHostBeforeUninstall(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "DataSafetyWindows"); }
            }
        }
    }
}
