using System;
using System.Windows;

namespace GlassDesk
{
    public partial class GlassDeskHost
    {
        public void OpenCustomOpacitySliderDialog(bool fromDock)
        {
            OpenCustomOpacitySliderDialogInternal(fromDock, fromDock ? DockWin : null);
        }

        public void OpenCustomOpacitySliderDialogForDock(ConveyorWindow targetDock)
        {
            OpenCustomOpacitySliderDialogInternal(true, targetDock);
        }

        private void OpenCustomOpacitySliderDialogInternal(bool fromDock, ConveyorWindow targetDock)
        {
            bool singleCustomDock = (targetDock != null && targetDock.DockCfg.UseCustomStyle);
            bool syncAll = !singleCustomDock && Config.GlobalTheme.SyncAll;
            bool syncTb = !singleCustomDock && Config.GlobalTheme.SyncTaskbar;

            ThemeSettings origGlobal = Config.GlobalTheme.Clone();
            ThemeSettings[] origDocks = new ThemeSettings[Config.Docks.Count];
            for (int i = 0; i < Config.Docks.Count; i++) origDocks[i] = Config.Docks[i].LocalTheme.Clone();
            ThemeSettings origBox = Config.FileBox.LocalTheme.Clone();

            ThemeSettings active = singleCustomDock
                ? targetDock.DockCfg.LocalTheme
                : (syncAll ? Config.GlobalTheme : (fromDock && targetDock != null ? targetDock.DockCfg.LocalTheme : Config.FileBox.LocalTheme));
            int initPct = ThemeEngine.GetEffectiveOpacityPercent(active);
            bool confirmed = false;

            if (_taskbarDebounceTimer == null)
            {
                _taskbarDebounceTimer = new System.Windows.Threading.DispatcherTimer();
                _taskbarDebounceTimer.Interval = TimeSpan.FromMilliseconds(260);
                _taskbarDebounceTimer.Tick += delegate
                {
                    _taskbarDebounceTimer.Stop();
                    string hexToWrite = _pendingTaskbarHex;
                    if (!string.IsNullOrEmpty(hexToWrite))
                    {
                        ThemeEngine.SyncTaskbarFromRgbaAsync(hexToWrite, Config.GlobalTheme, true);
                    }
                };
            }

            if (_boxWin != null) _boxWin.SetExternalDialogGuard(true);
            SetExternalGuardAllDocks(true);

            Window dlg = new Window
            {
                Title = L.T("opacity_dlg_title"),
                Width = 370,
                Height = 205,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                Topmost = true,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(250, 248, 255))
            };

            System.Windows.Controls.StackPanel root = new System.Windows.Controls.StackPanel { Margin = new Thickness(20, 16, 20, 16) };

            System.Windows.Controls.Grid topRow = new System.Windows.Controls.Grid { Margin = new Thickness(0, 0, 0, 10) };
            topRow.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });

            topRow.Children.Add(new System.Windows.Controls.TextBlock
            {
                Text = L.T("opacity_dlg_label"),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(42, 26, 74)),
                VerticalAlignment = VerticalAlignment.Center
            });

            System.Windows.Controls.TextBlock valText = new System.Windows.Controls.TextBlock
            {
                Text = string.Format("{0}%", initPct),
                FontSize = 14.5,
                FontWeight = FontWeights.Bold,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(126, 86, 212)),
                VerticalAlignment = VerticalAlignment.Center
            };
            System.Windows.Controls.Grid.SetColumn(valText, 1);
            topRow.Children.Add(valText);
            root.Children.Add(topRow);

            Action<int> applyLivePercent = delegate(int pct)
            {
                int clamped = Math.Max(0, Math.Min(100, pct));
                if (singleCustomDock)
                {
                    targetDock.DockCfg.LocalTheme.FrostLevel = "custom";
                    targetDock.DockCfg.LocalTheme.CustomOpacity = clamped;
                    targetDock.ApplyTheme();
                }
                else if (syncAll)
                {
                    Config.GlobalTheme.FrostLevel = "custom";
                    Config.GlobalTheme.CustomOpacity = clamped;
                    for (int i = 0; i < Config.Docks.Count; i++)
                    {
                        if (!Config.Docks[i].UseCustomStyle)
                        {
                            Config.Docks[i].LocalTheme.FrostLevel = "custom";
                            Config.Docks[i].LocalTheme.CustomOpacity = clamped;
                        }
                    }
                    Config.FileBox.LocalTheme.FrostLevel = "custom";
                    Config.FileBox.LocalTheme.CustomOpacity = clamped;
                    ApplyThemeToAllDocks();
                    if (_boxWin != null) _boxWin.ApplyTheme();
                    if (syncTb)
                    {
                        _pendingTaskbarHex = ThemeEngine.Resolve(Config.GlobalTheme).TaskbarRgbaHex;
                        _taskbarDebounceTimer.Stop();
                        _taskbarDebounceTimer.Start();
                    }
                }
                else if (fromDock && targetDock != null)
                {
                    targetDock.DockCfg.LocalTheme.FrostLevel = "custom";
                    targetDock.DockCfg.LocalTheme.CustomOpacity = clamped;
                    targetDock.ApplyTheme();
                }
                else
                {
                    Config.FileBox.LocalTheme.FrostLevel = "custom";
                    Config.FileBox.LocalTheme.CustomOpacity = clamped;
                    if (_boxWin != null) _boxWin.ApplyTheme();
                }
            };

            System.Windows.Controls.Slider slider = new System.Windows.Controls.Slider
            {
                Minimum = 0,
                Maximum = 100,
                Value = initPct,
                IsSnapToTickEnabled = true,
                TickFrequency = 1,
                Margin = new Thickness(0, 4, 0, 12)
            };
            slider.ValueChanged += delegate(object s, RoutedPropertyChangedEventArgs<double> ev)
            {
                int v = (int)Math.Round(ev.NewValue);
                valText.Text = string.Format("{0}%", v);
                applyLivePercent(v);
            };
            root.Children.Add(slider);

            // Quick preset pills: 0% / 18% / 30% / 50% / 75% / 100%
            System.Windows.Controls.StackPanel pills = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 16)
            };
            int[] quickVals = new int[] { 0, 18, 30, 50, 75, 100 };
            for (int i = 0; i < quickVals.Length; i++)
            {
                int qv = quickVals[i];
                System.Windows.Controls.Button qb = new System.Windows.Controls.Button
                {
                    Content = qv + "%",
                    Padding = new Thickness(8, 3, 8, 3),
                    Margin = new Thickness(2.5, 0, 2.5, 0),
                    FontSize = 11.5,
                    FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                    Background = System.Windows.Media.Brushes.White,
                    Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(82, 62, 122)),
                    BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(210, 198, 236)),
                    BorderThickness = new Thickness(1),
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                qb.Click += delegate { slider.Value = qv; };
                pills.Children.Add(qb);
            }
            root.Children.Add(pills);

            System.Windows.Controls.StackPanel btnRow = new System.Windows.Controls.StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            System.Windows.Controls.Button cancelBtn = new System.Windows.Controls.Button
            {
                Content = L.T("cancel_restore"),
                Width = 86,
                Height = 30,
                Margin = new Thickness(0, 0, 10, 0),
                Background = System.Windows.Media.Brushes.White,
                Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(90, 74, 120)),
                BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(210, 198, 232)),
                BorderThickness = new Thickness(1),
                IsCancel = true,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            cancelBtn.Click += delegate { confirmed = false; dlg.Close(); };

            System.Windows.Controls.Button okBtn = new System.Windows.Controls.Button
            {
                Content = L.T("apply"),
                Width = 96,
                Height = 30,
                FontWeight = FontWeights.SemiBold,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(138, 96, 224)),
                Foreground = System.Windows.Media.Brushes.White,
                BorderThickness = new Thickness(0),
                IsDefault = true,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            okBtn.Click += delegate
            {
                confirmed = true;
                applyLivePercent((int)Math.Round(slider.Value));
                AppDataStore.Save(Config);
                dlg.Close();
            };

            btnRow.Children.Add(cancelBtn);
            btnRow.Children.Add(okBtn);
            root.Children.Add(btnRow);
            dlg.Content = root;

            dlg.Closed += delegate
            {
                if (_taskbarDebounceTimer != null) _taskbarDebounceTimer.Stop();
                _pendingTaskbarHex = null;
                if (_boxWin != null) _boxWin.SetExternalDialogGuard(false);
                SetExternalGuardAllDocks(false);

                if (!confirmed)
                {
                    Config.GlobalTheme = origGlobal;
                    for (int i = 0; i < origDocks.Length && i < Config.Docks.Count; i++) Config.Docks[i].LocalTheme = origDocks[i];
                    Config.FileBox.LocalTheme = origBox;
                    ApplyThemeToAllDocks();
                    if (_boxWin != null) _boxWin.ApplyTheme();
                    if (syncAll && syncTb)
                    {
                        ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
                    }
                }
                else
                {
                    if (syncAll && syncTb)
                    {
                        ThemeEngine.SyncTaskbarThemeAsync(Config.GlobalTheme, false);
                    }
                    NotifySettingsChanged();
                }
            };

            dlg.ShowDialog();
        }
    }
}
