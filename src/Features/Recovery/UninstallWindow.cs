using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MediaBrushes = System.Windows.Media.Brushes;

namespace GlassDesk
{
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
                    if (items[i] != null && items[i].IsFileSystem && items[i].RemovedFromDesktop) c++;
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
