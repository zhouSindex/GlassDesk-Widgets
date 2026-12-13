using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public sealed partial class SystemMonitorWidgetWindow
    {
        private static bool IsInsideInteractiveChild(DependencyObject src)
        {
            DependencyObject cur = src;
            while (cur != null)
            {
                if (cur is Button) return true;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        private void OnWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || _cfg.Locked) return;
            if (IsInsideInteractiveChild(e.OriginalSource as DependencyObject)) return;
            // Allow dragging from header or empty chrome; avoid hijacking direct clicks on metric cards unless dragged
            Point downPos = e.GetPosition(this);
            bool inHeader = (downPos.Y <= BaseHeaderH * Math.Max(0.75, _cfg.ScalePercent / 100.0));
            if (!inHeader && !_cfg.CompactMode) return;

            _isDragging = true;
            try
            {
                if (_chrome != null) _chrome.HideDecor();
                if (_hwnd != IntPtr.Zero) NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                DragMove();
                Rect wa = DisplayPositionHelper.GetWorkAreaForRectDip(Left, Top, Width, Height, this);
                bool shiftBypass = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                double sL, sT;
                DisplayPositionHelper.SnapToWorkAreaEdges(Left, Top, Width, Height, wa, shiftBypass, DisplayPositionHelper.IsTaskbarAutoHideEnabled(), out sL, out sT);
                Left = sL; Top = sT;
                _cfg.Left = Left; _cfg.Top = Top;
                double rx, ry;
                DisplayPositionHelper.ComputeRelativePosition(Left, Top, Width, Height, wa, out rx, out ry);
                _cfg.MonitorDeviceName = DisplayPositionHelper.GetMonitorDeviceNameForRect(Left, Top, Width, Height, this);
                _cfg.RelWorkX = rx; _cfg.RelWorkY = ry;
                if (_host != null) AppDataStore.SaveDeferred(_host.Config, 150);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemMonitorWidgetWindow"); }
            finally
            {
                _isDragging = false;
                ApplyTheme(false);
            }
        }

        // ==================== TOP-5 PROCESS LEADERBOARD ====================

        private void ToggleTopLeaderboard(string metricKey)
        {
            if (string.IsNullOrEmpty(metricKey) || string.Equals(_expandedTopMetric, metricKey, StringComparison.OrdinalIgnoreCase))
            {
                _expandedTopMetric = "";
                if (_topPanel != null) _topPanel.Visibility = Visibility.Collapsed;
                ApplyScaledDimensions();
                SyncSchedulerAndLoop();
                return;
            }

            _expandedTopMetric = metricKey.ToLowerInvariant();
            string mLabel = (_expandedTopMetric == "cpu") ? L.T("sysmon_cpu")
                : ((_expandedTopMetric == "gpu") ? L.T("sysmon_gpu") : L.T("sysmon_ram"));
            _topHeaderTxt.Text = L.F("sysmon_top5_title_fmt", mLabel);
            _topRowsStack.Children.Clear();
            _topRowsStack.Children.Add(new TextBlock
            {
                Text = L.T("sysmon_top5_loading"),
                FontSize = 10.2,
                Foreground = new SolidColorBrush(_lastIsDark ? MediaColor.FromRgb(186, 200, 224) : MediaColor.FromRgb(64, 76, 102)),
                Margin = new Thickness(0, 2, 0, 2)
            });
            _topPanel.Visibility = Visibility.Visible;
            ApplyScaledDimensions();
            SyncSchedulerAndLoop();
            RefreshTopProcessPanelAsync(_expandedTopMetric);
        }

        private void RefreshTopProcessPanelAsync(string metricKey)
        {
            string requested = metricKey;
            _metrics.QueryTopProcessesAsync(requested, delegate(List<ProcessUsageEntry> rows)
            {
                try
                {
                    if (_disposed || Dispatcher == null) return;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_disposed || !string.Equals(_expandedTopMetric, requested, StringComparison.OrdinalIgnoreCase)) return;
                        RenderTopProcessRows(requested, rows);
                    }), DispatcherPriority.Background);
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemMonitorWidgetWindow.Top5"); }
            });
        }

        private void RenderTopProcessRows(string metricKey, List<ProcessUsageEntry> rows)
        {
            _topRowsStack.Children.Clear();
            MediaColor fg = _lastIsDark ? MediaColor.FromRgb(230, 238, 252) : MediaColor.FromRgb(28, 36, 56);
            MediaColor subFg = _lastIsDark ? MediaColor.FromRgb(166, 184, 212) : MediaColor.FromRgb(74, 88, 114);

            if (rows == null || rows.Count == 0)
            {
                _topRowsStack.Children.Add(new TextBlock
                {
                    Text = L.T("sysmon_top5_empty"),
                    FontSize = 10.0,
                    Foreground = new SolidColorBrush(subFg),
                    Margin = new Thickness(0, 2, 0, 2)
                });
                ApplyScaledDimensions();
                return;
            }

            for (int i = 0; i < rows.Count; i++)
            {
                ProcessUsageEntry r = rows[i];
                Grid row = new Grid { Margin = new Thickness(0, 1.5, 0, 1.5) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                TextBlock rank = new TextBlock
                {
                    Text = (i + 1).ToString(CultureInfo.InvariantCulture) + ".",
                    FontSize = 10.0,
                    Foreground = new SolidColorBrush(subFg),
                    VerticalAlignment = VerticalAlignment.Center
                };
                TextStyles.Role(rank, 2);
                Grid.SetColumn(rank, 0);
                row.Children.Add(rank);

                TextBlock name = new TextBlock
                {
                    Text = r.Name ?? "",
                    FontSize = 10.4,
                    Foreground = new SolidColorBrush(fg),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                TextStyles.Role(name, 0);
                Grid.SetColumn(name, 1);
                row.Children.Add(name);

                string valTxt;
                if (metricKey == "cpu") valTxt = string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", r.CpuPercent);
                else if (metricKey == "gpu") valTxt = string.Format(CultureInfo.InvariantCulture, "{0:0.0}%", r.GpuPercent);
                else valTxt = MemorySampler.FormatBytes(r.WorkingSetBytes);

                TextBlock val = new TextBlock
                {
                    Text = valTxt,
                    FontSize = 10.4,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(fg),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                TextStyles.Role(val, 2);
                Grid.SetColumn(val, 2);
                row.Children.Add(val);

                _topRowsStack.Children.Add(row);
            }
            ApplyScaledDimensions();
        }

        // ==================== SAFE MEMORY OPTIMIZATION (LIGHT & STANDARD) ====================

        public void TriggerLightOptimize()
        {
            int rem = _optimizer.GetCooldownRemainingSeconds(DateTime.UtcNow);
            if (rem > 0)
            {
                ShowStatusStrip(L.F("sysmon_opt_cooldown_fmt", rem), true);
                return;
            }

            ShowStatusStrip(L.T("sysmon_opt_running"), false);
            Action hostTrim = BuildHostTrimCallback();
            ThreadPool.QueueUserWorkItem(delegate
            {
                MemoryOptimizeResult res = _optimizer.RunLightOptimize(hostTrim, DateTime.UtcNow);
                try
                {
                    if (_disposed || Dispatcher == null) return;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_disposed) return;
                        HandleOptimizeResult(res);
                    }));
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemMonitorWidgetWindow.Opt"); }
            });
        }

        public void OpenStandardOptimizeDialog()
        {
            int rem = _optimizer.GetCooldownRemainingSeconds(DateTime.UtcNow);
            if (rem > 0)
            {
                ShowStatusStrip(L.F("sysmon_opt_cooldown_fmt", rem), true);
                return;
            }

            List<ProcessUsageEntry> candidates = _optimizer.ListStandardOptimizeCandidates(24);

            Window dlg = new Window
            {
                Title = L.T("sysmon_std_dlg_title"),
                Width = 420,
                Height = 450,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                Background = new SolidColorBrush(MediaColor.FromRgb(18, 22, 36)),
                Foreground = MediaBrushes.White,
                FontFamily = L.GetUiFontFamily(),
                Topmost = true
            };

            Grid root = new Grid { Margin = new Thickness(16, 14, 16, 14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            TextBlock desc = new TextBlock
            {
                Text = L.T("sysmon_std_dlg_desc"),
                FontSize = 11.4,
                Foreground = new SolidColorBrush(MediaColor.FromRgb(184, 198, 222)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            Grid.SetRow(desc, 0);
            root.Children.Add(desc);

            Border listBorder = new Border
            {
                Background = new SolidColorBrush(MediaColor.FromRgb(25, 30, 48)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(72, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6)
            };
            ScrollViewer sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            StackPanel listStack = new StackPanel();
            List<KeyValuePair<CheckBox, int>> checks = new List<KeyValuePair<CheckBox, int>>();

            if (candidates.Count == 0)
            {
                listStack.Children.Add(new TextBlock
                {
                    Text = L.T("sysmon_std_dlg_empty"),
                    FontSize = 11.2,
                    Foreground = new SolidColorBrush(MediaColor.FromRgb(160, 174, 200)),
                    Margin = new Thickness(8)
                });
            }
            else
            {
                for (int i = 0; i < candidates.Count; i++)
                {
                    ProcessUsageEntry c = candidates[i];
                    CheckBox cb = new CheckBox
                    {
                        Content = string.Format(CultureInfo.InvariantCulture, "{0}  ({1}, PID {2})", c.Name, MemorySampler.FormatBytes(c.WorkingSetBytes), c.Pid),
                        Foreground = MediaBrushes.White,
                        FontSize = 11.4,
                        Margin = new Thickness(4, 4, 4, 4)
                    };
                    checks.Add(new KeyValuePair<CheckBox, int>(cb, c.Pid));
                    listStack.Children.Add(cb);
                }
            }
            sv.Content = listStack;
            listBorder.Child = sv;
            Grid.SetRow(listBorder, 1);
            root.Children.Add(listBorder);

            StackPanel foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            Button btnRun = new Button
            {
                Content = L.T("sysmon_std_dlg_run"),
                Padding = new Thickness(14, 6, 14, 6),
                Margin = new Thickness(0, 0, 8, 0),
                Background = new SolidColorBrush(MediaColor.FromRgb(34, 150, 116)),
                Foreground = MediaBrushes.White,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            Button btnCancel = new Button { Content = L.T("btn_cancel"), Padding = new Thickness(12, 6, 12, 6), Cursor = Cursors.Hand };
            btnCancel.Click += delegate { dlg.Close(); };

            List<int> chosenPids = null;
            btnRun.Click += delegate
            {
                chosenPids = new List<int>();
                for (int i = 0; i < checks.Count; i++)
                {
                    if (checks[i].Key.IsChecked == true) chosenPids.Add(checks[i].Value);
                }
                if (chosenPids.Count == 0)
                {
                    MessageBox.Show(L.T("sysmon_std_dlg_none_sel"), L.T("sysmon_std_dlg_title"), MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }
                dlg.Close();
            };
            foot.Children.Add(btnRun);
            foot.Children.Add(btnCancel);
            Grid.SetRow(foot, 2);
            root.Children.Add(foot);

            dlg.Content = root;
            dlg.ShowDialog();

            if (chosenPids != null && chosenPids.Count > 0)
            {
                ShowStatusStrip(L.T("sysmon_opt_running"), false);
                Action hostTrim = BuildHostTrimCallback();
                List<int> pidsCopy = chosenPids;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    MemoryOptimizeResult res = _optimizer.RunStandardOptimize(pidsCopy, hostTrim, DateTime.UtcNow);
                    try
                    {
                        if (_disposed || Dispatcher == null) return;
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (_disposed) return;
                            HandleOptimizeResult(res);
                        }));
                    }
                    catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemMonitorWidgetWindow.StdOpt"); }
                });
            }
        }

        private Action BuildHostTrimCallback()
        {
            return delegate
            {
                if (_host == null || Dispatcher == null) return;
                try
                {
                    Dispatcher.Invoke(new Action(delegate
                    {
                        if (!_disposed && _host != null) _host.ReleaseIdleCachesForMemoryOptimize();
                    }));
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "SystemMonitorWidgetWindow.TrimHost"); }
            };
        }

        private void HandleOptimizeResult(MemoryOptimizeResult res)
        {
            if (res == null) return;
            if (res.BlockedByCooldown)
            {
                ShowStatusStrip(L.F("sysmon_opt_cooldown_fmt", res.CooldownRemainingSeconds), true);
                return;
            }
            if (!res.Succeeded)
            {
                ShowStatusStrip(L.F("sysmon_opt_fail_fmt", res.ErrorMessage ?? ""), true);
                return;
            }

            string msg = (res.AvailableGainBytes > 1048576L)
                ? L.F("sysmon_opt_gain_fmt", MemorySampler.FormatSignedDeltaBytes(res.AvailableGainBytes))
                : L.T("sysmon_opt_gain_minimal");
            ShowStatusStrip(msg, false);

            // Schedule 30-second memory rebound check via shared AppScheduler (zero extra timer!)
            AppScheduler.ScheduleOnce(SchedReboundKey, TimeSpan.FromSeconds(MemoryOptimizerService.ReboundCheckDelaySeconds), delegate
            {
                if (_disposed) return;
                MemoryReboundSnapshot rb = _optimizer.EvaluatePendingRebound(DateTime.UtcNow);
                if (rb == null || !IsVisible) return;
                string rbMsg = (rb.NetAvailableGainBytes > 1048576L)
                    ? L.F("sysmon_opt_rebound_net_fmt", MemorySampler.FormatSignedDeltaBytes(rb.NetAvailableGainBytes), Math.Round(rb.ReboundRatioPercent))
                    : L.T("sysmon_opt_rebound_flat");
                ShowStatusStrip(rbMsg, false);
                AppScheduler.ScheduleOnce(SchedStatusClearKey, TimeSpan.FromSeconds(10), ClearStatusStrip);
            });

            // Trigger an immediate fresh sample so the memory bar updates promptly
            OnScheduledSampleTick();
        }

        private void ShowStatusStrip(string text, bool isWarning)
        {
            if (_statusStrip == null || _statusStripTxt == null) return;
            _statusStripTxt.Text = text ?? "";
            _statusStrip.Background = new SolidColorBrush(isWarning
                ? MediaColor.FromArgb(62, 255, 168, 64)
                : MediaColor.FromArgb(52, 46, 212, 168));
            _statusStrip.BorderBrush = new SolidColorBrush(isWarning
                ? MediaColor.FromArgb(148, 255, 196, 94)
                : MediaColor.FromArgb(128, 72, 232, 192));
            bool wasHidden = (_statusStrip.Visibility != Visibility.Visible);
            _statusStrip.Visibility = Visibility.Visible;
            if (wasHidden) ApplyScaledDimensions();
            AppScheduler.ScheduleOnce(SchedStatusClearKey, TimeSpan.FromSeconds(35), ClearStatusStrip);
        }

        private void ClearStatusStrip()
        {
            if (_disposed || _statusStrip == null) return;
            if (_statusStrip.Visibility != Visibility.Collapsed)
            {
                _statusStrip.Visibility = Visibility.Collapsed;
                ApplyScaledDimensions();
            }
        }

        // ==================== RIGHT-CLICK CONTEXT MENU ====================

        private void OnWindowRightClick(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            ContextMenu cm = new ContextMenu();

            MenuItem miLight = new MenuItem { Header = L.T("sysmon_menu_opt_light"), FontWeight = FontWeights.SemiBold };
            miLight.Click += delegate { TriggerLightOptimize(); };
            cm.Items.Add(miLight);

            MenuItem miStd = new MenuItem { Header = L.T("sysmon_menu_opt_std") };
            miStd.Click += delegate { OpenStandardOptimizeDialog(); };
            cm.Items.Add(miStd);

            cm.Items.Add(new Separator());

            MenuItem gpuSub = new MenuItem { Header = L.T("sysmon_menu_gpu_mode") };
            string gMode = SystemMonitorWidgetSettings.NormalizeGpuSelectionMode(_cfg.GpuSelectionMode);
            MenuItem gAuto = new MenuItem { Header = L.T("sysmon_gpu_auto"), IsChecked = (gMode == "auto") };
            gAuto.Click += delegate { SetGpuSelectionMode("auto"); };
            MenuItem gDisc = new MenuItem { Header = L.T("sysmon_gpu_discrete"), IsChecked = (gMode == "discrete") };
            gDisc.Click += delegate { SetGpuSelectionMode("discrete"); };
            MenuItem gInt = new MenuItem { Header = L.T("sysmon_gpu_integrated"), IsChecked = (gMode == "integrated") };
            gInt.Click += delegate { SetGpuSelectionMode("integrated"); };
            gpuSub.Items.Add(gAuto);
            gpuSub.Items.Add(gDisc);
            gpuSub.Items.Add(gInt);
            cm.Items.Add(gpuSub);

            MenuItem miCurves = new MenuItem { Header = L.T("sysmon_opt_curves"), IsChecked = _cfg.ShowSparklines };
            miCurves.Click += delegate { SetShowSparklines(!_cfg.ShowSparklines); };
            cm.Items.Add(miCurves);

            MenuItem miVram = new MenuItem { Header = L.T("sysmon_opt_vram"), IsChecked = _cfg.ShowVram };
            miVram.Click += delegate { SetShowVram(!_cfg.ShowVram); };
            cm.Items.Add(miVram);

            MenuItem miAlerts = new MenuItem { Header = L.T("sysmon_opt_alerts"), IsChecked = _cfg.SmartAlertsEnabled };
            miAlerts.Click += delegate { SetSmartAlertsEnabled(!_cfg.SmartAlertsEnabled); };
            cm.Items.Add(miAlerts);

            MenuItem miCompact = new MenuItem { Header = L.T("sysmon_menu_compact"), IsChecked = _cfg.CompactMode };
            miCompact.Click += delegate { SetCompactMode(!_cfg.CompactMode); };
            cm.Items.Add(miCompact);

            cm.Items.Add(new Separator());

            MenuItem scaleSub = new MenuItem { Header = L.T("widget_menu_scale") };
            int[] scales = new int[] { 80, 90, 100, 115, 130 };
            for (int i = 0; i < scales.Length; i++)
            {
                int sp = scales[i];
                MenuItem si = new MenuItem { Header = sp + "%", IsChecked = (_cfg.ScalePercent == sp) };
                si.Click += delegate
                {
                    _cfg.ScalePercent = sp;
                    ApplyScaledDimensions();
                    SaveAndNotify();
                };
                scaleSub.Items.Add(si);
            }
            cm.Items.Add(scaleSub);

            MenuItem miPin = new MenuItem { Header = L.T("pin_desktop"), IsChecked = _cfg.PinToDesktop };
            miPin.Click += delegate
            {
                _cfg.PinToDesktop = !_cfg.PinToDesktop;
                ApplyPinMode();
                SaveAndNotify();
            };
            cm.Items.Add(miPin);

            MenuItem miLock = new MenuItem { Header = L.T("lock_pos"), IsChecked = _cfg.Locked };
            miLock.Click += delegate
            {
                _cfg.Locked = !_cfg.Locked;
                ApplyTheme(false);
                SaveAndNotify();
            };
            cm.Items.Add(miLock);

            MenuItem miSettings = new MenuItem { Header = L.T("tray_open_settings") };
            miSettings.Click += delegate { if (_host != null) _host.OpenSettingsWindow(SettingsWindow.TabWidgets); };
            cm.Items.Add(miSettings);

            MenuItem miHide = new MenuItem { Header = L.T("sysmon_menu_hide") };
            miHide.Click += delegate { if (_host != null) _host.SetSystemMonitorWidgetEnabled(false); };
            cm.Items.Add(miHide);

            cm.PlacementTarget = this;
            cm.IsOpen = true;
        }
    }
}
