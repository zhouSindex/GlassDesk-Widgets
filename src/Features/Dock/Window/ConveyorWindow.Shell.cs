using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
        private void BuildUI()
        {
            _outerGlassBorder = new Border();
            _outerGlassBorder.CornerRadius = new CornerRadius(10);
            _outerGlassBorder.BorderThickness = new Thickness(1);
            _outerGlassBorder.ClipToBounds = true;

            _mainGrid = new Grid();
            _leftGripCol = new ColumnDefinition { Width = new GridLength(32) };
            _prevBtnCol = new ColumnDefinition { Width = new GridLength(0) };
            _nextBtnCol = new ColumnDefinition { Width = new GridLength(0) };
            _rightPadCol = new ColumnDefinition { Width = new GridLength(10) };
            _mainGrid.ColumnDefinitions.Add(_leftGripCol);
            _mainGrid.ColumnDefinitions.Add(_prevBtnCol);
            _mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _mainGrid.ColumnDefinitions.Add(_nextBtnCol);
            _mainGrid.ColumnDefinitions.Add(_rightPadCol);

            // Left functional 3x3 nine-dot Launchpad slot — exact same size, proportions, label & reflection as normal app icons!
            //   - Single click: toggle same-style all-icons popup window
            //   - Hold & drag (>6px when unlocked & floating): drag conveyor position
            _dragGrip = new Border
            {
                Background = MediaBrushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = L.T("dock_grip_tip")
            };
            _dragGrip.MouseLeftButtonDown += OnGripMouseDown;
            _dragGrip.MouseMove += OnGripMouseMove;
            _dragGrip.MouseLeftButtonUp += OnGripMouseUp;
            _dragGrip.LostMouseCapture += delegate
            {
                _gripPointerDown = false;
            };

            Grid gripOuter = new Grid();
            _nineDotSlotHighlight = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = SlotRestBg,
                BorderBrush = SlotRestBg,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(4, 6, 8, 6),
                IsHitTestVisible = false
            };
            gripOuter.Children.Add(_nineDotSlotHighlight);

            _nineDotStarryHover = new StarryHoverOverlayElement
            {
                Margin = new Thickness(4, 6, 8, 8)
            };
            gripOuter.Children.Add(_nineDotStarryHover);

            _nineDotBtthHover = new BtthHoverRingElement
            {
                Margin = new Thickness(4, 6, 8, 6)
            };
            gripOuter.Children.Add(_nineDotBtthHover);

            StackPanel nineStack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0),
                IsHitTestVisible = false
            };

            _nineDotScale = new ScaleTransform(1.0, 1.0);
            _nineDotBtn = new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(11),
                Background = _btnRestBg,
                BorderBrush = _btnRestBorder,
                BorderThickness = new Thickness(1.2),
                HorizontalAlignment = HorizontalAlignment.Center,
                RenderTransformOrigin = new MediaPoint(0.5, 0.5),
                RenderTransform = _nineDotScale
            };

            _nineDotGrid = new Grid
            {
                Width = 19,
                Height = 19,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            int dotIdx = 0;
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    Border dot = new Border
                    {
                        Width = 4.6,
                        Height = 4.6,
                        CornerRadius = new CornerRadius(1.5),
                        Background = _currentPrimaryTextBrush,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(c * 7.2, r * 7.2, 0, 0)
                    };
                    _nineDotCells[dotIdx++] = dot;
                    _nineDotGrid.Children.Add(dot);
                }
            }
            _nineDotBtn.Child = _nineDotGrid;
            nineStack.Children.Add(_nineDotBtn);

            // Matching glossy water reflection directly beneath the 9-dot Launchpad tile
            _nineDotReflBox = new Grid
            {
                Width = 44,
                Height = ReflectionVisualHeight,
                Margin = new Thickness(0, -1, 0, 1),
                ClipToBounds = true,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            _nineDotWaterLine = new Border
            {
                Height = 1,
                Width = 36,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = SharedWaterLineBrush
            };
            _nineDotReflTile = new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(11),
                BorderThickness = new Thickness(1.1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                RenderTransformOrigin = new MediaPoint(0.5, 0.5),
                RenderTransform = new ScaleTransform(1.0, -1.0)
            };
            LinearGradientBrush reflMask = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0, 0),
                EndPoint = new MediaPoint(0, 1)
            };
            reflMask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(168, 255, 255, 255), 0.0));
            reflMask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(72, 255, 255, 255), 0.55));
            reflMask.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 1.0));
            reflMask.Freeze();
            _nineDotReflBox.OpacityMask = reflMask;

            Grid reflDotsGrid = new Grid
            {
                Width = 19,
                Height = 19,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            int rDotIdx = 0;
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    Border rd = new Border
                    {
                        Width = 4.6,
                        Height = 4.6,
                        CornerRadius = new CornerRadius(1.5),
                        Background = _currentPrimaryTextBrush,
                        HorizontalAlignment = HorizontalAlignment.Left,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(c * 7.2, r * 7.2, 0, 0)
                    };
                    _nineDotReflCells[rDotIdx++] = rd;
                    reflDotsGrid.Children.Add(rd);
                }
            }
            _nineDotReflTile.Child = reflDotsGrid;
            _nineDotReflBox.Children.Add(_nineDotReflTile);
            _nineDotReflBox.Children.Add(_nineDotWaterLine);
            nineStack.Children.Add(_nineDotReflBox);

            _nineDotLabel = new TextBlock
            {
                Text = L.T("dock_all_apps"),
                FontSize = 11.2,
                FontWeight = FontWeights.Medium,
                FontFamily = L.GetUiFontFamily(),
                MaxWidth = 66,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            nineStack.Children.Add(_nineDotLabel);
            gripOuter.Children.Add(nineStack);

            // Delicate hairline glass divider separating fixed Launchpad icon from scrollable conveyor track
            _nineDotDivider = new Border
            {
                Width = 1.0,
                Height = 36,
                CornerRadius = new CornerRadius(0.5),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 2, 0),
                Background = CreateFrozenBrush(95, 255, 255, 255),
                IsHitTestVisible = false
            };
            gripOuter.Children.Add(_nineDotDivider);

            _dragGrip.MouseEnter += delegate
            {
                _nineDotHovered = true;
                UpdateNineDotVisualState();
                AnimateNineDotScale(1.10);
            };
            _dragGrip.MouseLeave += delegate
            {
                _nineDotHovered = false;
                UpdateNineDotVisualState();
                AnimateNineDotScale(1.0);
            };

            _dragGrip.Child = gripOuter;
            Grid.SetColumn(_dragGrip, 0);
            _mainGrid.Children.Add(_dragGrip);

            // Paged mode now uses smooth mouse-wheel paging without bulky left/right arrow buttons

            _conveyorHost = new Grid();
            _conveyorHost.ClipToBounds = true;
            _conveyorHost.Background = MediaBrushes.Transparent;
            _conveyorHost.MouseLeftButtonDown += OnBackgroundMouseDown;
            _conveyorHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _conveyorHost.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _conveyorHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            _pinnedCanvas = new Canvas
            {
                Background = MediaBrushes.Transparent,
                ClipToBounds = false,
                Width = 0,
                Visibility = Visibility.Collapsed
            };
            Grid.SetColumn(_pinnedCanvas, 0);
            _conveyorHost.Children.Add(_pinnedCanvas);

            _pinnedDivider = new Border
            {
                Width = 1.0,
                Height = Math.Max(26.0, CurrentDockHeight - 36.0),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 6, 0),
                Background = CreateFrozenBrush(92, 255, 255, 255),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            Grid.SetColumn(_pinnedDivider, 1);
            _conveyorHost.Children.Add(_pinnedDivider);

            _scrollViewport = new Grid
            {
                ClipToBounds = true,
                Background = MediaBrushes.Transparent
            };
            _trackCanvas = new Canvas();
            _trackCanvas.Background = MediaBrushes.Transparent;
            _scrollViewport.Children.Add(_trackCanvas);
            Grid.SetColumn(_scrollViewport, 2);
            _conveyorHost.Children.Add(_scrollViewport);

            _emptyHint = new TextBlock();
            _emptyHint.Text = L.T("dock_empty");
            _emptyHint.FontSize = 13;
            _emptyHint.FontFamily = L.GetUiFontFamily();
            _emptyHint.HorizontalAlignment = HorizontalAlignment.Center;
            _emptyHint.VerticalAlignment = VerticalAlignment.Center;
            _emptyHint.Visibility = Visibility.Collapsed;
            Grid.SetColumnSpan(_emptyHint, 3);
            _conveyorHost.Children.Add(_emptyHint);

            Grid.SetColumn(_conveyorHost, 2);
            _mainGrid.Children.Add(_conveyorHost);

            // Subtle transient bottom-center undo pill after drag-to-reorder or pin toggle
            _undoReorderText = new TextBlock
            {
                Text = L.T("dock_reorder_undo_toast"),
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = L.GetUiFontFamily(),
                Foreground = MediaBrushes.White,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _undoReorderPill = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(9, 2, 9, 2),
                Background = CreateFrozenBrush(225, 114, 76, 198),
                BorderBrush = CreateFrozenBrush(170, 255, 255, 255),
                BorderThickness = new Thickness(0.8),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 2.5),
                Opacity = 0.0,
                IsHitTestVisible = false,
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed,
                Child = _undoReorderText
            };
            _undoReorderPill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            _undoReorderPill.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; UndoLastReorder(); };

            // Subtle minimalist bottom-center page indicator pill (wheel-paging hint, shown only when paged & >1 page)
            _pageIndicatorText = new TextBlock
            {
                Text = "1/1",
                FontSize = 9.0,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _pageIndicatorPill = new Border
            {
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7, 1, 7, 1),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 2.5),
                Opacity = 0.0,
                IsHitTestVisible = false,
                Cursor = Cursors.Hand,
                ToolTip = L.T("paged_wheel_tip"),
                Visibility = Visibility.Collapsed,
                Child = _pageIndicatorText
            };
            _pageIndicatorPill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            _pageIndicatorPill.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; GoToNextPage(); };

            _dropOverlay = new Border();
            _dropOverlay.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(230, 255, 255, 255));
            _dropOverlay.BorderThickness = new Thickness(2);
            _dropOverlay.CornerRadius = new CornerRadius(8);
            _dropOverlay.Margin = new Thickness(4);
            _dropOverlay.Visibility = Visibility.Collapsed;
            _dropOverlay.IsHitTestVisible = false;

            _dropOverlayText = new TextBlock();
            _dropOverlayText.Text = L.T("dock_drop_hint");
            _dropOverlayText.Foreground = MediaBrushes.White;
            _dropOverlayText.FontSize = 15;
            _dropOverlayText.FontWeight = FontWeights.SemiBold;
            _dropOverlayText.FontFamily = L.GetUiFontFamily();
            _dropOverlayText.HorizontalAlignment = HorizontalAlignment.Center;
            _dropOverlayText.VerticalAlignment = VerticalAlignment.Center;
            _dropOverlay.Child = _dropOverlayText;

            Grid.SetColumnSpan(_dropOverlay, 5);
            _mainGrid.Children.Add(_dropOverlay);

            Grid outerStack = new Grid();
            _noiseLayer = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = ThemeEngine.GetFrostedNoiseBrush(),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            outerStack.Children.Add(_noiseLayer);

            // Interactive Liquid Glass specular cursor glint (zero-cost & hidden in Frosted or Smooth mode; sleeps when idle!)
            _liquidGlintCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true, Visibility = Visibility.Collapsed };
            _liquidGlintTf = new TranslateTransform(0, 0);
            _liquidGlintSpot = new Border
            {
                Width = 220,
                Height = 128,
                IsHitTestVisible = false,
                Opacity = 0.0,
                RenderTransform = _liquidGlintTf
            };
            _liquidGlintCanvas.Children.Add(_liquidGlintSpot);

            LinearGradientBrush causticBrush = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0, 0.5),
                EndPoint = new MediaPoint(1, 0.5)
            };
            causticBrush.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 0.0));
            causticBrush.GradientStops.Add(new GradientStop(MediaColor.FromArgb(140, 210, 245, 255), 0.28));
            causticBrush.GradientStops.Add(new GradientStop(MediaColor.FromArgb(245, 255, 255, 255), 0.50));
            causticBrush.GradientStops.Add(new GradientStop(MediaColor.FromArgb(135, 236, 218, 255), 0.72));
            causticBrush.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 1.0));
            causticBrush.Freeze();
            _liquidCausticTf = new TranslateTransform(0, 0.5);
            _liquidTopCaustic = new Border
            {
                Width = 136,
                Height = 2.0,
                CornerRadius = new CornerRadius(1.0),
                Background = causticBrush,
                IsHitTestVisible = false,
                Opacity = 0.0,
                RenderTransform = _liquidCausticTf
            };
            _liquidGlintCanvas.Children.Add(_liquidTopCaustic);
            outerStack.Children.Add(_liquidGlintCanvas);

            // Keep ALL festival ambient layers STRICTLY BELOW _mainGrid so decorations NEVER cover app icons!
            outerStack.Children.Add(_festivalLayer.BgCanvas);
            outerStack.Children.Add(_festivalLayer.FgCanvas);

            // DPI-independent vector ornamental lace border overlay (visible only when BorderMode == "lace")
            _laceBorderImg = new MediaImage
            {
                Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            outerStack.Children.Add(_laceBorderImg);

            outerStack.Children.Add(_mainGrid);
            outerStack.Children.Add(_festivalLayer.InteractiveCanvas);
            outerStack.Children.Add(_pageIndicatorPill);
            outerStack.Children.Add(_undoReorderPill);

            // Top-right drawer collapse button (linear vector chevron; auto-hides when cursor leaves dock)
            _collapseDrawerBtn = new Border
            {
                Width = 23,
                Height = 23,
                CornerRadius = new CornerRadius(11.5),
                Background = _btnRestBg,
                BorderBrush = _btnRestBorder,
                BorderThickness = new Thickness(1.0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 5, 34, 0),
                Opacity = 0.0,
                IsHitTestVisible = false,
                Cursor = Cursors.Hand,
                ToolTip = L.T("dock_btn_collapse"),
                Visibility = Visibility.Collapsed
            };
            _collapseDrawerIcon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 6,15 L 12,9 L 18,15"),
                Stroke = _currentPrimaryTextBrush,
                StrokeThickness = 2.1,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 12,
                Height = 12,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            _collapseDrawerBtn.Child = _collapseDrawerIcon;
            _collapseDrawerBtn.MouseEnter += delegate
            {
                SetHoverChromeVisible(true);
                _collapseDrawerBtn.Background = SettingsHoverBg;
                _collapseDrawerBtn.BorderBrush = SettingsHoverBorder;
            };
            _collapseDrawerBtn.MouseLeave += delegate
            {
                _collapseDrawerBtn.Background = _btnRestBg;
                _collapseDrawerBtn.BorderBrush = _btnRestBorder;
            };
            _collapseDrawerBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            _collapseDrawerBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; CollapseDrawer(); };
            outerStack.Children.Add(_collapseDrawerBtn);

            // Minimalist top-right settings button (linear vector gear; auto-fades in on dock hover!)
            _settingsBtn = new Border
            {
                Width = 23,
                Height = 23,
                CornerRadius = new CornerRadius(11.5),
                Background = _btnRestBg,
                BorderBrush = _btnRestBorder,
                BorderThickness = new Thickness(1.0),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 5, 7, 0),
                Opacity = 0.0,
                IsHitTestVisible = false,
                Cursor = Cursors.Hand,
                ToolTip = L.T("btn_settings_tip")
            };
            _settingsBtnIcon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 12,15 A 3,3 0 1 0 12,9 A 3,3 0 1 0 12,15 Z M 19.4,15 A 1.65,1.65 0 0 0 19.73,16.82 L 19.79,16.88 A 2,2 0 1 1 16.96,19.71 L 16.9,19.65 A 1.65,1.65 0 0 0 15.08,19.32 A 1.65,1.65 0 0 0 14,20.85 L 14,21 A 2,2 0 1 1 10,21 L 10,20.91 A 1.65,1.65 0 0 0 8.92,19.38 A 1.65,1.65 0 0 0 7.1,19.71 L 7.04,19.77 A 2,2 0 1 1 4.21,16.94 L 4.27,16.88 A 1.65,1.65 0 0 0 4.6,15.06 A 1.65,1.65 0 0 0 3.07,14 L 3,14 A 2,2 0 1 1 3,10 L 3.09,10 A 1.65,1.65 0 0 0 4.62,8.92 A 1.65,1.65 0 0 0 4.29,7.1 L 4.23,7.04 A 2,2 0 1 1 7.06,4.21 L 7.12,4.27 A 1.65,1.65 0 0 0 8.94,4.6 L 9,4.6 A 1.65,1.65 0 0 0 10,3.09 L 10,3 A 2,2 0 1 1 14,3 L 14,3.09 A 1.65,1.65 0 0 0 15,4.6 A 1.65,1.65 0 0 0 16.82,4.27 L 16.88,4.21 A 2,2 0 1 1 19.71,7.04 L 19.65,7.1 A 1.65,1.65 0 0 0 19.32,8.92 L 19.32,9 A 1.65,1.65 0 0 0 20.85,10 L 21,10 A 2,2 0 1 1 21,14 L 20.91,14 A 1.65,1.65 0 0 0 19.4,15 Z"),
                Stroke = _currentPrimaryTextBrush,
                StrokeThickness = 1.75,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 12.5,
                Height = 12.5,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            _settingsBtn.Child = _settingsBtnIcon;
            _settingsBtn.MouseEnter += delegate
            {
                SetHoverChromeVisible(true);
                _settingsBtn.Background = SettingsHoverBg;
                _settingsBtn.BorderBrush = SettingsHoverBorder;
            };
            _settingsBtn.MouseLeave += delegate
            {
                _settingsBtn.Background = _btnRestBg;
                _settingsBtn.BorderBrush = _btnRestBorder;
            };
            _settingsBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            _settingsBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                DismissAllIconsPopup(false);
                _host.OpenSettingsWindow(SettingsWindow.TabDock, _dockCfg.Id);
            };
            outerStack.Children.Add(_settingsBtn);

            _chromeHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(DesignTokens.MotionSlowMs) };
            _chromeHideTimer.Tick += delegate
            {
                _chromeHideTimer.Stop();
                if (!_isMouseOverDock) SetHoverChromeVisible(false);
            };

            _runningDotTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(1250)
            };
            _runningDotTimer.Tick += delegate
            {
                RefreshRunningIndicatorDots();
            };
            _runningDotTimer.Start();
            _pagePillHideTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(DesignTokens.AutoHideDelayMs) };
            _pagePillHideTimer.Tick += delegate
            {
                _pagePillHideTimer.Stop();
                FadeOutPageIndicator();
            };
            UpdateLeftGripModeVisual();

            // Minimalist top-left glass nameplate pill (toggleable per conveyor, double-click to rename, drag to move when unlocked)
            _nameBadgeBorder = new Border
            {
                Height = 18,
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(7, 0, 7, 0),
                Background = _btnRestBg,
                BorderBrush = _btnRestBorder,
                BorderThickness = new Thickness(0.9),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(35, 4, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = L.T("dock_badge_tip"),
                Visibility = _dockCfg.ShowNameBadge ? Visibility.Visible : Visibility.Collapsed
            };
            _nameBadgeText = new TextBlock
            {
                Text = _dockCfg.Name ?? L.T("dock_default_name"),
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                FontFamily = L.GetUiFontFamily(),
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 140,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _nameBadgeBorder.Child = _nameBadgeText;
            _nameBadgeBorder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                if (ev.ClickCount == 2)
                {
                    ev.Handled = true;
                    _host.PromptRenameConveyor(this);
                }
                else if (!_dockCfg.Locked && !_dockCfg.DrawerMode)
                {
                    ev.Handled = true;
                    StartWindowDrag();
                }
            };
            outerStack.Children.Add(_nameBadgeBorder);

            // Left & right edge horizontal drag-to-resize handles (smooth 60fps width adjustment)
            _leftResizeEdge = CreateEdgeResizeHandle(true);
            _rightResizeEdge = CreateEdgeResizeHandle(false);
            outerStack.Children.Add(_leftResizeEdge);
            outerStack.Children.Add(_rightResizeEdge);

            _outerGlassBorder.Child = outerStack;
            Content = _outerGlassBorder;
        }
    }
}
