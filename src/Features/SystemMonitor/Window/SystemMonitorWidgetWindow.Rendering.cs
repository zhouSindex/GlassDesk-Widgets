using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public sealed partial class SystemMonitorWidgetWindow
    {
        private void BuildUi()
        {
            _rootGrid = new Grid { Width = BaseWidth };
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(BaseHeaderH) });
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ==================== HEADER BAR ====================
            _headerBar = new Border
            {
                Padding = new Thickness(12, 4, 10, 4),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            Grid hdrGrid = new Grid();
            hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdrGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _themeEmblem = new MediaImage
            {
                Width = 18, Height = 18,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            Grid.SetColumn(_themeEmblem, 0);
            hdrGrid.Children.Add(_themeEmblem);

            StackPanel titleArea = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _titleLabel = new TextBlock
            {
                Text = L.T("sysmon_title"),
                FontSize = 12.2,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            TextStyles.Role(_titleLabel, 0);
            _compactSummaryTxt = new TextBlock
            {
                Text = "CPU --% · GPU --% · RAM --%",
                FontSize = 11.4,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            TextStyles.Role(_compactSummaryTxt, 2);
            titleArea.Children.Add(_titleLabel);
            titleArea.Children.Add(_compactSummaryTxt);
            Grid.SetColumn(titleArea, 1);
            hdrGrid.Children.Add(titleArea);

            StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            // Light Optimize icon (lightning bolt)
            _btnOptimize = CreateHeaderIconButton("M 8,1 L 2.5,8 L 6.5,8 L 5.2,13 L 11,5.8 L 7,5.8 Z", L.T("sysmon_tip_opt_light"), delegate { TriggerLightOptimize(); });
            // Standard Optimize icon (checklist / sliders)
            _btnStdOpt = CreateHeaderIconButton("M 2,3.5 H 12 M 2,7 H 12 M 2,10.5 H 12 M 5,2 V 5 M 9,5.5 V 8.5 M 6,9 V 12", L.T("sysmon_tip_opt_std"), delegate { OpenStandardOptimizeDialog(); });
            // Fold / compact icon
            _btnFold = CreateHeaderIconButton("M 3,5 L 7,9.5 L 11,5", L.T("sysmon_tip_fold"), delegate { SetCompactMode(!_cfg.CompactMode); });
            btnRow.Children.Add(_btnOptimize);
            btnRow.Children.Add(_btnStdOpt);
            btnRow.Children.Add(_btnFold);
            Grid.SetColumn(btnRow, 2);
            hdrGrid.Children.Add(btnRow);

            _headerBar.Child = hdrGrid;
            Grid.SetRow(_headerBar, 0);
            _rootGrid.Children.Add(_headerBar);

            // ==================== BODY PANEL ====================
            _bodyPanel = new StackPanel { Margin = new Thickness(10, 6, 10, 8) };

            _cpuCard = BuildMetricCard("cpu", L.T("sysmon_cpu"), MediaColor.FromRgb(64, 196, 255), false);
            _gpuCard = BuildMetricCard("gpu", L.T("sysmon_gpu"), MediaColor.FromRgb(168, 124, 255), true);
            _memCard = BuildMetricCard("memory", L.T("sysmon_ram"), MediaColor.FromRgb(54, 224, 176), false);

            _bodyPanel.Children.Add(_cpuCard.Card);
            _bodyPanel.Children.Add(_gpuCard.Card);
            _bodyPanel.Children.Add(_memCard.Card);

            // Inline Top-5 Process Leaderboard (hidden until a metric card is clicked)
            _topPanel = new Border
            {
                CornerRadius = new CornerRadius(9),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 7, 9, 7),
                Margin = new Thickness(0, 2, 0, 5),
                Visibility = Visibility.Collapsed
            };
            StackPanel topInner = new StackPanel();
            Grid topHdr = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            topHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _topHeaderTxt = new TextBlock { FontSize = 10.6, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            TextStyles.Role(_topHeaderTxt, 0);
            Grid.SetColumn(_topHeaderTxt, 0);
            topHdr.Children.Add(_topHeaderTxt);

            Button topCloseBtn = CreateTinyPillButton("×", delegate { ToggleTopLeaderboard(""); });
            Grid.SetColumn(topCloseBtn, 1);
            topHdr.Children.Add(topCloseBtn);
            topInner.Children.Add(topHdr);

            _topRowsStack = new StackPanel();
            topInner.Children.Add(_topRowsStack);
            _topPanel.Child = topInner;
            _bodyPanel.Children.Add(_topPanel);

            // Smart sustained high-load reminder banner
            _alertBanner = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 5, 7, 5),
                Margin = new Thickness(0, 1, 0, 4),
                Background = new SolidColorBrush(MediaColor.FromArgb(62, 255, 118, 64)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(145, 255, 146, 86)),
                Visibility = Visibility.Collapsed
            };
            Grid abGrid = new Grid();
            abGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            abGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            abGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _alertBannerTxt = new TextBlock
            {
                FontSize = 10.4,
                Foreground = MediaBrushes.White,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(_alertBannerTxt, 0);
            abGrid.Children.Add(_alertBannerTxt);

            _alertActionBtn = CreateTinyPillButton(L.T("sysmon_opt_light_short"), delegate { TriggerLightOptimize(); });
            _alertActionBtn.Margin = new Thickness(6, 0, 4, 0);
            Grid.SetColumn(_alertActionBtn, 1);
            abGrid.Children.Add(_alertActionBtn);

            Button abClose = CreateTinyPillButton("×", delegate
            {
                _alertBanner.Visibility = Visibility.Collapsed;
                ApplyScaledDimensions();
            });
            Grid.SetColumn(abClose, 2);
            abGrid.Children.Add(abClose);
            _alertBanner.Child = abGrid;
            _bodyPanel.Children.Add(_alertBanner);

            // Memory optimize result & 30s rebound strip
            _statusStrip = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 5, 9, 5),
                Margin = new Thickness(0, 1, 0, 2),
                Background = new SolidColorBrush(MediaColor.FromArgb(52, 46, 212, 168)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(128, 72, 232, 192)),
                Visibility = Visibility.Collapsed
            };
            _statusStripTxt = new TextBlock
            {
                FontSize = 10.3,
                Foreground = MediaBrushes.White,
                TextWrapping = TextWrapping.NoWrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            _statusStrip.Child = _statusStripTxt;
            _bodyPanel.Children.Add(_statusStrip);

            Grid.SetRow(_bodyPanel, 1);
            _rootGrid.Children.Add(_bodyPanel);

            _chrome = new GlassWidgetChrome(_rootGrid, ResolveCornerRadius());
            _chrome.FestivalLayer.Surface = OceanSurface.Quota;
            Content = _chrome.OuterBorder;
            ApplySparklineVisibility();
        }

        private MetricCardUi BuildMetricCard(string key, string label, MediaColor normalColor, bool includeVram)
        {
            MetricCardUi u = new MetricCardUi
            {
                MetricKey = key,
                NormalColor = normalColor,
                LastPercent = -1.0
            };

            u.Card = new Border
            {
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 6),
                ClipToBounds = true,
                Cursor = Cursors.Hand,
                ToolTip = L.T("sysmon_card_click_tip")
            };

            Grid layerHost = new Grid();

            // Theme-specific live ambient FX overlay (Ocean water level / Starry star-trails / BTTH flame intensity)
            u.FxCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true, Opacity = 0.92 };
            u.FxPathSecondary = new Path { IsHitTestVisible = false };
            u.FxPathPrimary = new Path { IsHitTestVisible = false };
            u.FxCanvas.Children.Add(u.FxPathSecondary);
            u.FxCanvas.Children.Add(u.FxPathPrimary);
            layerHost.Children.Add(u.FxCanvas);

            StackPanel content = new StackPanel { Margin = new Thickness(10, 7, 10, 7) };

            // Top row: Name + optional tag pill + Sub detail + Big percentage
            Grid top = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            u.NameLbl = new TextBlock { Text = label, FontSize = 11.4, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            TextStyles.Role(u.NameLbl, 0);
            Grid.SetColumn(u.NameLbl, 0);
            top.Children.Add(u.NameLbl);

            u.TagPill = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(5, 1, 5, 1),
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            u.TagLbl = new TextBlock { FontSize = 9.2, FontWeight = FontWeights.SemiBold };
            u.TagPill.Child = u.TagLbl;
            Grid.SetColumn(u.TagPill, 1);
            top.Children.Add(u.TagPill);

            u.SubLbl = new TextBlock
            {
                Text = "",
                FontSize = 9.8,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 8, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            TextStyles.Role(u.SubLbl, 2);
            Grid.SetColumn(u.SubLbl, 2);
            top.Children.Add(u.SubLbl);

            u.PctLbl = new TextBlock
            {
                Text = "--%",
                FontSize = 13.0,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 40,
                TextAlignment = TextAlignment.Right
            };
            TextStyles.Role(u.PctLbl, 2);
            Grid.SetColumn(u.PctLbl, 3);
            top.Children.Add(u.PctLbl);
            content.Children.Add(top);

            // Primary gauge track + fill
            u.GaugeTrack = new Border
            {
                Height = 5.5,
                CornerRadius = new CornerRadius(2.75),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ClipToBounds = true
            };
            u.GaugeFill = new Border
            {
                Height = 5.5,
                Width = 0.0,
                CornerRadius = new CornerRadius(2.75),
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(normalColor)
            };
            u.GaugeTrack.Child = u.GaugeFill;
            content.Children.Add(u.GaugeTrack);

            // Optional VRAM mini-bar on GPU card
            if (includeVram)
            {
                u.VramRow = new Grid { Margin = new Thickness(0, 5, 0, 0) };
                u.VramRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                u.VramRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                u.VramLbl = new TextBlock
                {
                    Text = "VRAM --",
                    FontSize = 9.6,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 0)
                };
                TextStyles.Role(u.VramLbl, 2);
                Grid.SetColumn(u.VramLbl, 0);
                u.VramRow.Children.Add(u.VramLbl);

                u.VramTrack = new Border
                {
                    Height = 4.0,
                    CornerRadius = new CornerRadius(2.0),
                    VerticalAlignment = VerticalAlignment.Center,
                    ClipToBounds = true
                };
                u.VramFill = new Border
                {
                    Height = 4.0,
                    Width = 0.0,
                    CornerRadius = new CornerRadius(2.0),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Background = new SolidColorBrush(MediaColor.FromRgb(126, 178, 255))
                };
                u.VramTrack.Child = u.VramFill;
                Grid.SetColumn(u.VramTrack, 1);
                u.VramRow.Children.Add(u.VramTrack);
                content.Children.Add(u.VramRow);
            }

            // 60-second sparkline canvas (reuses Polygon + Polyline points in-place — zero WPF visual churn)
            u.SparkCanvas = new Canvas
            {
                Height = 24.0,
                Margin = new Thickness(0, 5, 0, 0),
                ClipToBounds = true,
                IsHitTestVisible = false
            };
            u.SparkArea = new Polygon
            {
                Points = new PointCollection(),
                Fill = new SolidColorBrush(MediaColor.FromArgb(46, normalColor.R, normalColor.G, normalColor.B)),
                IsHitTestVisible = false
            };
            u.SparkLine = new Polyline
            {
                Points = new PointCollection(),
                Stroke = new SolidColorBrush(MediaColor.FromArgb(220, normalColor.R, normalColor.G, normalColor.B)),
                StrokeThickness = 1.4,
                StrokeLineJoin = PenLineJoin.Round,
                IsHitTestVisible = false
            };
            u.SparkCanvas.Children.Add(u.SparkArea);
            u.SparkCanvas.Children.Add(u.SparkLine);
            content.Children.Add(u.SparkCanvas);

            layerHost.Children.Add(content);
            u.Card.Child = layerHost;

            string clickedKey = key;
            u.Card.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                if (_isDragging) return;
                ev.Handled = true;
                ToggleTopLeaderboard(clickedKey);
            };
            return u;
        }

        private Button CreateHeaderIconButton(string pathData, string tooltip, Action onClick)
        {
            Path ico = new Path
            {
                Data = Geometry.Parse(pathData),
                Width = 13, Height = 13,
                Stretch = Stretch.Uniform,
                StrokeThickness = 1.45,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Fill = MediaBrushes.Transparent
            };
            Button b = new Button
            {
                Content = ico,
                ToolTip = tooltip,
                Width = 24, Height = 24,
                Margin = new Thickness(4, 0, 0, 0),
                Padding = new Thickness(4),
                Cursor = Cursors.Hand,
                Focusable = false,
                BorderThickness = new Thickness(0.8)
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            b.Template = tpl;
            b.Click += delegate(object s, RoutedEventArgs ev) { ev.Handled = true; if (onClick != null) onClick(); };
            _headerBtns.Add(b);
            return b;
        }

        private static Button CreateTinyPillButton(string text, Action onClick)
        {
            Button b = new Button
            {
                Content = text,
                FontSize = 9.8,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(6, 1.5, 6, 1.5),
                Cursor = Cursors.Hand,
                Focusable = false,
                Foreground = MediaBrushes.White,
                Background = new SolidColorBrush(MediaColor.FromArgb(62, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(100, 255, 255, 255)),
                BorderThickness = new Thickness(0.8)
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border));
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            b.Template = tpl;
            b.Click += delegate(object s, RoutedEventArgs ev) { ev.Handled = true; if (onClick != null) onClick(); };
            return b;
        }

        private void ApplySparklineVisibility()
        {
            Visibility vis = _cfg.ShowSparklines ? Visibility.Visible : Visibility.Collapsed;
            if (_cpuCard != null) _cpuCard.SparkCanvas.Visibility = vis;
            if (_gpuCard != null) _gpuCard.SparkCanvas.Visibility = vis;
            if (_memCard != null) _memCard.SparkCanvas.Visibility = vis;
        }

        internal void SetSimulatedPreview(SystemMetricsSnapshot snap, double[] cpuHist, double[] gpuHist, double[] memHist)
        {
            _previewOverrideSnapshot = snap;
            _lastRenderedSnapshot = snap ?? SystemMetricsSnapshot.CreateEmpty(DateTime.UtcNow);
            _metrics.History.Clear();
            if (cpuHist != null && gpuHist != null && memHist != null)
            {
                int n = Math.Min(cpuHist.Length, Math.Min(gpuHist.Length, memHist.Length));
                for (int i = 0; i < n; i++) _metrics.History.Push(cpuHist[i], gpuHist[i], memHist[i], snap != null ? snap.VramPercent : -1.0);
            }
            ApplyTheme(false);
            RenderSnapshot(_lastRenderedSnapshot);
            ApplyScaledDimensions();
            RedrawAllSparklines();
            if (!_cfg.CompactMode && (_lastIsOcean || _lastIsStarry || _lastIsBtth))
            {
                TickThemeMetricOverlays(_fxPhase);
            }
        }

        private void RenderSnapshot(SystemMetricsSnapshot snap)
        {
            if (snap == null) snap = SystemMetricsSnapshot.CreateEmpty(DateTime.UtcNow);
            double trackW = Math.Max(140.0, BaseWidth - 44.0);

            // 1) CPU Card
            UpdateMetricCard(_cpuCard, snap.CpuPercent, snap.CpuAlert,
                string.Format(CultureInfo.InvariantCulture, "{0}T", Environment.ProcessorCount),
                "", trackW);

            // 2) GPU + VRAM Card
            string gpuKindTag = "";
            if (snap.ActiveGpuKind == GpuAdapterKind.Discrete) gpuKindTag = L.T("sysmon_gpu_discrete_short");
            else if (snap.ActiveGpuKind == GpuAdapterKind.Integrated) gpuKindTag = L.T("sysmon_gpu_integrated_short");

            string gpuSub = !string.IsNullOrEmpty(snap.ActiveGpuName) ? ShortenGpuName(snap.ActiveGpuName) : L.T("sysmon_gpu_na");
            if (!string.IsNullOrEmpty(snap.ActiveGpuBusiestEngine) && snap.GpuPercent >= 0.0)
            {
                gpuSub = gpuSub + " · " + snap.ActiveGpuBusiestEngine;
            }
            UpdateMetricCard(_gpuCard, snap.GpuPercent, snap.GpuAlert, gpuSub, gpuKindTag, trackW);

            bool needResize = false;
            if (_gpuCard.VramRow != null)
            {
                bool showVram = _cfg.ShowVram && snap.VramTotalBytes > 0UL;
                bool prevVram = (_gpuCard.VramRow.Visibility == Visibility.Visible);
                _gpuCard.VramRow.Visibility = showVram ? Visibility.Visible : Visibility.Collapsed;
                if (prevVram != showVram) needResize = true;
                if (showVram)
                {
                    _gpuCard.VramLbl.Text = string.Format(CultureInfo.InvariantCulture, "{0} {1} / {2}",
                        L.T("sysmon_vram"),
                        MemorySampler.FormatBytes(snap.VramUsedBytes),
                        MemorySampler.FormatBytes(snap.VramTotalBytes));
                    double vw = (_gpuCard.VramTrack.ActualWidth > 20.0) ? _gpuCard.VramTrack.ActualWidth : (trackW - 110.0);
                    double vp = Math.Max(0.0, Math.Min(100.0, snap.VramPercent));
                    _gpuCard.VramFill.Width = (vp > 0.5) ? Math.Max(4.0, vw * (vp / 100.0)) : 0.0;
                    _gpuCard.VramFill.Background = BuildAlertBrush(MediaColor.FromRgb(126, 178, 255),
                        vp >= 90.0 ? MetricAlertLevel.Critical : (vp >= 78.0 ? MetricAlertLevel.Warning : MetricAlertLevel.Normal));
                }
            }

            // 3) Memory Card
            string memSub = (snap.MemoryTotalBytes > 0UL)
                ? string.Format(CultureInfo.InvariantCulture, "{0} / {1}",
                    MemorySampler.FormatBytes(snap.MemoryUsedBytes),
                    MemorySampler.FormatBytes(snap.MemoryTotalBytes))
                : "";
            UpdateMetricCard(_memCard, snap.MemoryPercent, snap.MemoryAlert, memSub, "", trackW);

            // 4) Compact 1-line summary
            if (_compactSummaryTxt != null)
            {
                string cStr = (snap.CpuPercent >= 0.0) ? string.Format(CultureInfo.InvariantCulture, "{0:0}%", Math.Round(snap.CpuPercent)) : "--%";
                string gStr = (snap.GpuPercent >= 0.0) ? string.Format(CultureInfo.InvariantCulture, "{0:0}%", Math.Round(snap.GpuPercent)) : "--%";
                string mStr = (snap.MemoryPercent >= 0.0) ? string.Format(CultureInfo.InvariantCulture, "{0:0}%", Math.Round(snap.MemoryPercent)) : "--%";
                _compactSummaryTxt.Text = "CPU " + cStr + " · GPU " + gStr + " · RAM " + mStr;
            }

            // 5) Smart sustained high-load reminder
            if (!string.IsNullOrEmpty(snap.SmartReminderMetric) && _cfg.SmartAlertsEnabled && !_cfg.CompactMode && _alertBanner != null)
            {
                string mName = (snap.SmartReminderMetric == "memory") ? L.T("sysmon_ram")
                    : ((snap.SmartReminderMetric == "gpu") ? L.T("sysmon_gpu") : L.T("sysmon_cpu"));
                _alertBannerTxt.Text = L.F("sysmon_smart_alert_fmt", mName, Math.Round(snap.SmartReminderPercent));
                _alertActionBtn.Visibility = (snap.SmartReminderMetric == "memory") ? Visibility.Visible : Visibility.Collapsed;
                if (_alertBanner.Visibility != Visibility.Visible)
                {
                    _alertBanner.Visibility = Visibility.Visible;
                    needResize = true;
                }
            }
            if (needResize) ApplyScaledDimensions();

            RedrawAllSparklines();
            if (!_cfg.CompactMode && (_lastIsOcean || _lastIsStarry || _lastIsBtth))
            {
                TickThemeMetricOverlays(_fxPhase);
            }
        }

        private void UpdateMetricCard(MetricCardUi u, double pct, MetricAlertLevel alert, string subText, string tagText, double fallbackTrackW)
        {
            if (u == null) return;
            u.LastPercent = pct;
            u.PctLbl.Text = (pct >= 0.0) ? string.Format(CultureInfo.InvariantCulture, "{0:0}%", Math.Round(pct)) : "--%";
            u.SubLbl.Text = subText ?? "";

            if (!string.IsNullOrEmpty(tagText))
            {
                u.TagLbl.Text = tagText;
                u.TagPill.Visibility = Visibility.Visible;
            }
            else
            {
                u.TagPill.Visibility = Visibility.Collapsed;
            }

            MediaColor accent = ResolveAlertColor(u.NormalColor, alert);
            double w = (u.GaugeTrack.ActualWidth > 20.0) ? u.GaugeTrack.ActualWidth : fallbackTrackW;
            u.GaugeFill.Width = (pct >= 0.0) ? Math.Max(pct > 0.5 ? 4.0 : 0.0, w * (Math.Min(100.0, pct) / 100.0)) : 0.0;
            u.GaugeFill.Background = BuildAlertBrush(u.NormalColor, alert);
            u.SparkLine.Stroke = new SolidColorBrush(MediaColor.FromArgb(224, accent.R, accent.G, accent.B));
            u.SparkArea.Fill = new SolidColorBrush(MediaColor.FromArgb(44, accent.R, accent.G, accent.B));
        }

        private void RedrawAllSparklines()
        {
            if (!_cfg.ShowSparklines || _cfg.CompactMode) return;
            int n = _metrics.History.CopyChronological(_histCpu, _histGpu, _histMem, _histVram);
            if (n < 2) return;
            RedrawSingleSparkline(_cpuCard, _histCpu, n);
            RedrawSingleSparkline(_gpuCard, _histGpu, n);
            RedrawSingleSparkline(_memCard, _histMem, n);
        }

        private static void RedrawSingleSparkline(MetricCardUi u, double[] values, int count)
        {
            if (u == null || u.SparkCanvas == null) return;
            double w = (u.SparkCanvas.ActualWidth > 24.0) ? u.SparkCanvas.ActualWidth : (BaseWidth - 44.0);
            double h = (u.SparkCanvas.ActualHeight > 8.0) ? u.SparkCanvas.ActualHeight : 24.0;

            PointCollection linePts = u.SparkLine.Points;
            PointCollection areaPts = u.SparkArea.Points;
            linePts.Clear();
            areaPts.Clear();

            double stepX = w / Math.Max(1, MetricsHistory.DefaultCapacity - 1);
            double startX = w - stepX * (count - 1);

            bool anyValid = false;
            double firstX = startX;
            double lastX = w;
            for (int i = 0; i < count; i++)
            {
                double v = values[i];
                if (v < 0.0) v = 0.0;
                if (v > 100.0) v = 100.0;
                double x = startX + i * stepX;
                double y = (h - 2.0) - (v / 100.0) * (h - 4.0);
                if (!anyValid) { firstX = x; anyValid = true; }
                lastX = x;
                MediaPoint pt = new MediaPoint(x, y);
                linePts.Add(pt);
                areaPts.Add(pt);
            }
            if (anyValid)
            {
                areaPts.Add(new MediaPoint(lastX, h));
                areaPts.Add(new MediaPoint(firstX, h));
            }
        }

        // ==================== THEME-SPECIFIC AMBIENT FX (OCEAN / STARRY / BTTH) ====================

        private void TickThemeMetricOverlays(double phaseSec)
        {
            TickSingleCardFx(_cpuCard, phaseSec, 0.0);
            TickSingleCardFx(_gpuCard, phaseSec, 1.9);
            TickSingleCardFx(_memCard, phaseSec, 3.7);
        }

        private void ClearThemeMetricOverlays()
        {
            ClearSingleCardFx(_cpuCard);
            ClearSingleCardFx(_gpuCard);
            ClearSingleCardFx(_memCard);
        }

        private static void ClearSingleCardFx(MetricCardUi u)
        {
            if (u == null || u.FxCanvas == null) return;
            u.FxPathPrimary.Data = null;
            u.FxPathSecondary.Data = null;
        }

        private void TickSingleCardFx(MetricCardUi u, double phase, double offset)
        {
            if (u == null || u.FxCanvas == null) return;
            double w = (u.Card.ActualWidth > 30.0) ? u.Card.ActualWidth : (BaseWidth - 22.0);
            double h = (u.Card.ActualHeight > 20.0) ? u.Card.ActualHeight : 78.0;
            double ratio = (u.LastPercent >= 0.0) ? Math.Max(0.04, Math.Min(1.0, u.LastPercent / 100.0)) : 0.08;

            if (_lastIsOcean)
            {
                // Ocean theme: rising bioluminescent water-level wave proportional to occupancy %
                double waterTop = h * (1.0 - ratio * 0.86);
                double amp = 2.0 + ratio * 3.6;
                StreamGeometry g1 = new StreamGeometry();
                using (StreamGeometryContext ctx = g1.Open())
                {
                    ctx.BeginFigure(new MediaPoint(0.0, h), true, true);
                    for (int i = 0; i <= 14; i++)
                    {
                        double x = w * (i / 14.0);
                        double y = waterTop + Math.Sin((i * 0.55) + phase * 2.1 + offset) * amp;
                        ctx.LineTo(new MediaPoint(x, y), true, false);
                    }
                    ctx.LineTo(new MediaPoint(w, h), true, false);
                }
                g1.Freeze();
                u.FxPathPrimary.Data = g1;
                u.FxPathPrimary.Fill = new SolidColorBrush(MediaColor.FromArgb((byte)(34 + ratio * 36), 36, 186, 232));
                u.FxPathPrimary.Stroke = new SolidColorBrush(MediaColor.FromArgb(115, 134, 238, 255));
                u.FxPathPrimary.StrokeThickness = 1.0;

                // Secondary subtle deep wave crest
                StreamGeometry g2 = new StreamGeometry();
                using (StreamGeometryContext ctx = g2.Open())
                {
                    ctx.BeginFigure(new MediaPoint(0.0, h), true, true);
                    for (int i = 0; i <= 12; i++)
                    {
                        double x = w * (i / 12.0);
                        double y = waterTop + 3.0 + Math.Cos((i * 0.65) - phase * 1.5 + offset) * (amp * 0.7);
                        ctx.LineTo(new MediaPoint(x, y), true, false);
                    }
                    ctx.LineTo(new MediaPoint(w, h), true, false);
                }
                g2.Freeze();
                u.FxPathSecondary.Data = g2;
                u.FxPathSecondary.Fill = new SolidColorBrush(MediaColor.FromArgb((byte)(22 + ratio * 24), 18, 128, 196));
                u.FxPathSecondary.Stroke = null;
            }
            else if (_lastIsStarry)
            {
                // Starry theme: orbital star-trail arcs & gliding starlight proportional to load
                double speed = 0.45 + ratio * 1.45;
                double arcSpan = w * (0.22 + ratio * 0.66);
                double startX = ((phase * 38.0 * speed + offset * 44.0) % (w + arcSpan)) - arcSpan;
                double yBase = h * 0.76 - ratio * h * 0.42;
                StreamGeometry g1 = new StreamGeometry();
                using (StreamGeometryContext ctx = g1.Open())
                {
                    ctx.BeginFigure(new MediaPoint(startX, yBase + 6.0), false, false);
                    ctx.QuadraticBezierTo(
                        new MediaPoint(startX + arcSpan * 0.5, yBase - 8.0 - ratio * 8.0),
                        new MediaPoint(startX + arcSpan, yBase + 2.0), true, false);
                }
                g1.Freeze();
                u.FxPathPrimary.Data = g1;
                u.FxPathPrimary.Fill = null;
                u.FxPathPrimary.Stroke = new SolidColorBrush(MediaColor.FromArgb((byte)(70 + ratio * 120), 178, 214, 255));
                u.FxPathPrimary.StrokeThickness = 1.4 + ratio * 0.9;

                // Companion faint constellation arc
                double startX2 = ((phase * 22.0 * speed + offset * 78.0 + w * 0.5) % (w + arcSpan)) - arcSpan;
                StreamGeometry g2 = new StreamGeometry();
                using (StreamGeometryContext ctx = g2.Open())
                {
                    ctx.BeginFigure(new MediaPoint(startX2, h * 0.34), false, false);
                    ctx.QuadraticBezierTo(
                        new MediaPoint(startX2 + arcSpan * 0.45, h * 0.16),
                        new MediaPoint(startX2 + arcSpan * 0.9, h * 0.42), true, false);
                }
                g2.Freeze();
                u.FxPathSecondary.Data = g2;
                u.FxPathSecondary.Fill = null;
                u.FxPathSecondary.Stroke = new SolidColorBrush(MediaColor.FromArgb((byte)(42 + ratio * 64), 224, 198, 255));
                u.FxPathSecondary.StrokeThickness = 1.0;
            }
            else if (_lastIsBtth)
            {
                // BTTH Flame Lotus theme: refined multi-tongue cyan-to-crimson heterofire ribbon along lower card edge
                double reach = w * (0.24 + ratio * 0.76);
                double flameH = h * (0.14 + ratio * 0.34);
                StreamGeometry g1 = new StreamGeometry();
                using (StreamGeometryContext ctx = g1.Open())
                {
                    ctx.BeginFigure(new MediaPoint(0.0, h), true, true);
                    for (int i = 0; i <= 22; i++)
                    {
                        double t = i / 22.0;
                        double x = reach * t;
                        double env = Math.Sin(t * Math.PI);
                        double tongue = 0.55
                            + 0.28 * Math.Sin(t * 16.0 - phase * (4.2 + ratio * 3.2) + offset)
                            + 0.17 * Math.Cos(t * 27.0 + phase * 5.6 - offset * 1.3);
                        double y = h - (flameH * env * Math.Max(0.15, tongue));
                        ctx.LineTo(new MediaPoint(x, y), true, false);
                    }
                    ctx.LineTo(new MediaPoint(reach, h), true, false);
                }
                g1.Freeze();
                u.FxPathPrimary.Data = g1;
                LinearGradientBrush fb = new LinearGradientBrush(
                    MediaColor.FromArgb((byte)(34 + ratio * 46), 44, 224, 214),
                    MediaColor.FromArgb((byte)(44 + ratio * 64), 255, 108, 46),
                    new MediaPoint(0, 0.5), new MediaPoint(1, 0.5));
                fb.Freeze();
                u.FxPathPrimary.Fill = fb;
                u.FxPathPrimary.Stroke = new SolidColorBrush(MediaColor.FromArgb((byte)(68 + ratio * 92), 255, 206, 118));
                u.FxPathPrimary.StrokeThickness = 0.85;
                u.FxPathSecondary.Data = null;
            }
        }

        private static MediaColor ResolveAlertColor(MediaColor normalColor, MetricAlertLevel alert)
        {
            if (alert == MetricAlertLevel.Critical) return MediaColor.FromRgb(255, 76, 98);
            if (alert == MetricAlertLevel.Warning) return MediaColor.FromRgb(255, 184, 66);
            return normalColor;
        }

        private static MediaBrush BuildAlertBrush(MediaColor normalColor, MetricAlertLevel alert)
        {
            MediaColor c1, c2;
            if (alert == MetricAlertLevel.Critical)
            {
                c1 = MediaColor.FromRgb(255, 118, 66);
                c2 = MediaColor.FromRgb(255, 52, 92);
            }
            else if (alert == MetricAlertLevel.Warning)
            {
                c1 = MediaColor.FromRgb(255, 210, 82);
                c2 = MediaColor.FromRgb(255, 134, 54);
            }
            else
            {
                c1 = MediaColor.FromRgb(
                    (byte)Math.Min(255, normalColor.R + 28),
                    (byte)Math.Min(255, normalColor.G + 28),
                    (byte)Math.Min(255, normalColor.B + 28));
                c2 = normalColor;
            }
            LinearGradientBrush lg = new LinearGradientBrush(c1, c2, new MediaPoint(0, 0.5), new MediaPoint(1, 0.5));
            lg.Freeze();
            return lg;
        }

        private static string ShortenGpuName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "GPU";
            string s = name.Trim()
                .Replace("NVIDIA GeForce ", "")
                .Replace("Intel(R) ", "Intel ")
                .Replace("AMD Radeon(TM) ", "Radeon ")
                .Replace(" Laptop GPU", "");
            return (s.Length > 20) ? (s.Substring(0, 19) + "…") : s;
        }
    }
}
