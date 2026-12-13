using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms = System.Windows.Forms;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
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
                    DockShortcuts.KeepVisible(_cfg, captured);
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
}
