using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    internal class ConveyorSlot
    {
        public int SlotIndex { get; set; }
        public DockItemConfig Item { get; set; }
        public Border Root { get; set; }
        public TranslateTransform Translate { get; set; }
        public ScaleTransform IconScale { get; set; }
        public Border HighlightBg { get; set; }
        public TextBlock Label { get; set; }
        public UIElement ReflectionHost { get; set; }
        public TranslateTransform MediumWaveTransform { get; set; }
        public TranslateTransform[] RippleSliceTransforms { get; set; }
        public double BaseX { get; set; }
    }

    public class ConveyorWindow : Window
    {
        private const double SlotPitch = 78.0;
        private const double BaseDockHeight = 92.0;
        private const double ReflectionDockHeight = 104.0;
        private const double ReflectionVisualHeight = 14.0;

        private GlassDeskHost _host;
        private GlassDeskConfig _config;
        private DockSettings _dockCfg;
        private HwndSource _hwndSource;
        private IntPtr _hwnd;

        private Border _outerGlassBorder;
        private Border _noiseLayer;
        private FestivalVisualLayer _festivalLayer = new FestivalVisualLayer();
        private Grid _mainGrid;
        private ColumnDefinition _leftGripCol;
        private ColumnDefinition _prevBtnCol;
        private ColumnDefinition _nextBtnCol;
        private ColumnDefinition _rightPadCol;
        private Border _dragGrip;
        private Grid _dragDots;
        private Border _collapseDrawerBtn;
        private TextBlock _collapseDrawerText;
        private Border _settingsBtn;
        private TextBlock _settingsBtnText;
        private Border _nameBadgeBorder;
        private TextBlock _nameBadgeText;
        private Border _leftResizeEdge;
        private Border _rightResizeEdge;
        private Border _prevPageBtn;
        private TextBlock _prevPageText;
        private StackPanel _nextPagePanel;
        private Border _nextPageBtn;
        private TextBlock _nextPageText;
        private TextBlock _pageIndicatorText;
        private Grid _conveyorHost;
        private Canvas _trackCanvas;
        private Border _dropOverlay;
        private TextBlock _dropOverlayText;
        private TextBlock _emptyHint;

        private List<ConveyorSlot> _slots = new List<ConveyorSlot>();
        private Dictionary<string, BitmapSource> _iconCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, BitmapSource> _reflectionCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);

        private double _totalTrackWidth = 0;
        private double _scrollOffset = 0;
        private double _currentSpeed = 0;
        private double _wheelBoost = 0;
        private int _currentPage = 0;
        private int _itemsPerPage = 1;
        private int _totalPages = 1;
        private double _pageSlideOffset = 0;
        private double _pageFadeProgress = 1.0;
        private double _lastWheelPageTime = -10.0;
        private bool _isMouseOverDock = false;
        private bool _isContextMenuOpen = false;
        private Stopwatch _stopwatch = new Stopwatch();
        private double _lastFrameTime = 0;
        private double _lastMediumWaveUpdate = 0;

        // Direct drag-to-reorder state
        private ConveyorSlot _reorderSlot = null;
        private double _reorderStartWinX = 0;
        private double _reorderOrigSlotX = 0;
        private bool _isReorderingIcon = false;

        private DispatcherTimer _zOrderTimer;
        private DateTime _lastLaunchTime = DateTime.MinValue;
        private string _lastLaunchPath = null;
        private bool _allowClose = false;
        private SolidColorBrush _livePreviewBgBrush;
        private SolidColorBrush _livePreviewBorderBrush;
        private bool _inLivePreview = false;
        private bool _inLiveBorderPreview = false;
        private int _lastPreviewDarkFlag = -1;

        // Top drawer mode & out-of-frame festival decor state
        private ConveyorDrawerHandleWindow _drawerHandle;
        private FestivalFrameDecorWindow _frameDecor;
        private DispatcherTimer _edgeMonitorTimer;
        private bool _drawerExpanded = false;
        private bool _drawerAnimating = false;
        private double _drawerSlideProgress = 1.0;
        private double _drawerSlideTarget = 1.0;
        private double _drawerOpenedAt = -10.0;
        private bool _openedByFileDrag = false;
        private int _edgeDragHoldTicks = 0;
        private int _dragReleaseOutsideTicks = 0;
        private bool _wasMouseBtnDownOutside = false;
        private bool _isModalDialogOpen = false;
        private bool _renderingHooked = false;

        // Horizontal edge-drag width resize state
        private bool _isResizingWidth = false;
        private bool _resizeIsLeft = true;
        private double _resizeStartDipX = 0;
        private double _resizeOrigLeft = 0;
        private double _resizeOrigWidth = 820;

        public DockSettings DockCfg { get { return _dockCfg; } }

        private bool FollowsFestival
        {
            get { return !_dockCfg.UseCustomStyle; }
        }

        private MediaBrush _btnRestBg = new SolidColorBrush(MediaColor.FromArgb(115, 255, 255, 255));
        private MediaBrush _btnRestBorder = new SolidColorBrush(MediaColor.FromArgb(165, 255, 255, 255));

        private double CurrentDockHeight
        {
            get { return _dockCfg.WaterReflection ? ReflectionDockHeight : BaseDockHeight; }
        }

        private bool IsPagedMode
        {
            get { return !_dockCfg.LoopScrolling && _dockCfg.StaticPagedMode; }
        }

        public ConveyorWindow(GlassDeskHost host, DockSettings dockCfg)
        {
            _host = host;
            _config = host.Config;
            _dockCfg = dockCfg ?? _config.Dock;

            Title = "琉璃桌面 · " + (_dockCfg.Name ?? "应用传送带");
            Height = CurrentDockHeight;
            Width = _dockCfg.Width;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            AllowDrop = true;
            Topmost = !_dockCfg.PinToDesktop;

            BuildUI();
            PositionWindow();

            SourceInitialized += OnWindowSourceInitialized;
            Loaded += OnWindowLoaded;
            Closing += OnWindowClosing;
            Deactivated += OnWindowDeactivated;
            MouseEnter += OnDockMouseEnter;
            MouseLeave += OnDockMouseLeave;
            PreviewMouseWheel += OnDockMouseWheel;
            PreviewDragEnter += OnDockDragEnter;
            PreviewDragOver += OnDockDragOver;
            PreviewDragLeave += OnDockDragLeave;
            PreviewDrop += OnDockDrop;
            MouseRightButtonUp += OnDockRightClick;
            LocationChanged += OnDockLocationChanged;
            SizeChanged += delegate { ApplyCornerRadius(); SyncFrameDecor(); };
        }

        public void ForceClose()
        {
            _allowClose = true;
            if (_edgeMonitorTimer != null)
            {
                _edgeMonitorTimer.Stop();
                _edgeMonitorTimer = null;
            }
            if (_drawerHandle != null)
            {
                _drawerHandle.ForceClose();
                _drawerHandle = null;
            }
            if (_frameDecor != null)
            {
                _frameDecor.ForceClose();
                _frameDecor = null;
            }
            Close();
        }

        private ThemeSettings ActiveTheme
        {
            get
            {
                if (_dockCfg.UseCustomStyle) return _dockCfg.LocalTheme;
                return _config.GlobalTheme.SyncAll ? _config.GlobalTheme : _dockCfg.LocalTheme;
            }
        }

        private void BuildUI()
        {
            _outerGlassBorder = new Border();
            _outerGlassBorder.CornerRadius = new CornerRadius(10);
            _outerGlassBorder.BorderThickness = new Thickness(1);
            _outerGlassBorder.ClipToBounds = true;

            _mainGrid = new Grid();
            _leftGripCol = new ColumnDefinition { Width = new GridLength(22) };
            _prevBtnCol = new ColumnDefinition { Width = new GridLength(0) };
            _nextBtnCol = new ColumnDefinition { Width = new GridLength(0) };
            _rightPadCol = new ColumnDefinition { Width = new GridLength(10) };
            _mainGrid.ColumnDefinitions.Add(_leftGripCol);
            _mainGrid.ColumnDefinitions.Add(_prevBtnCol);
            _mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _mainGrid.ColumnDefinitions.Add(_nextBtnCol);
            _mainGrid.ColumnDefinitions.Add(_rightPadCol);

            _dragGrip = new Border();
            _dragGrip.Background = MediaBrushes.Transparent;
            _dragGrip.Cursor = (_dockCfg.Locked || _dockCfg.DrawerMode) ? Cursors.Arrow : Cursors.SizeAll;
            _dragGrip.ToolTip = "按住拖动位置（右键可换色、调速度或隐藏）";
            _dragGrip.MouseLeftButtonDown += OnGripMouseDown;

            Grid gripHost = new Grid();

            _dragDots = new Grid();
            _dragDots.Width = 10;
            _dragDots.Height = 26;
            _dragDots.HorizontalAlignment = HorizontalAlignment.Center;
            _dragDots.VerticalAlignment = VerticalAlignment.Center;
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 2; c++)
                {
                    Border dot = new Border();
                    dot.Width = 3;
                    dot.Height = 3;
                    dot.CornerRadius = new CornerRadius(1.5);
                    dot.Background = new SolidColorBrush(MediaColor.FromArgb(225, 255, 255, 255));
                    dot.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, ShadowDepth = 0, BlurRadius = 3, Opacity = 0.65 };
                    dot.HorizontalAlignment = HorizontalAlignment.Left;
                    dot.VerticalAlignment = VerticalAlignment.Top;
                    dot.Margin = new Thickness(c * 6 + 1, r * 9 + 2, 0, 0);
                    _dragDots.Children.Add(dot);
                }
            }
            gripHost.Children.Add(_dragDots);

            _collapseDrawerBtn = new Border
            {
                Width = 19,
                Height = 28,
                CornerRadius = new CornerRadius(7),
                Background = _btnRestBg,
                BorderBrush = _btnRestBorder,
                BorderThickness = new Thickness(1.0),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                ToolTip = L.T("dock_btn_collapse"),
                Visibility = Visibility.Collapsed
            };
            _collapseDrawerText = new TextBlock
            {
                Text = "⌃",
                FontSize = 13.5,
                FontWeight = FontWeights.Bold,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI Symbol"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 1, 0, 0)
            };
            _collapseDrawerBtn.Child = _collapseDrawerText;
            _collapseDrawerBtn.MouseEnter += delegate
            {
                _collapseDrawerBtn.Background = new SolidColorBrush(MediaColor.FromArgb(185, 255, 255, 255));
            };
            _collapseDrawerBtn.MouseLeave += delegate
            {
                _collapseDrawerBtn.Background = _btnRestBg;
            };
            _collapseDrawerBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            _collapseDrawerBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; CollapseDrawer(); };
            gripHost.Children.Add(_collapseDrawerBtn);

            _dragGrip.Child = gripHost;
            UpdateLeftGripModeVisual();
            Grid.SetColumn(_dragGrip, 0);
            _mainGrid.Children.Add(_dragGrip);

            // Cyclic pagination buttons (visible in Non-Looping Paged Mode)
            _prevPageBtn = CreatePageButton("‹", L.T("page_prev_tip"), out _prevPageText, delegate { GoToPrevPage(); });
            _prevPageBtn.Visibility = Visibility.Collapsed;
            Grid.SetColumn(_prevPageBtn, 1);
            _mainGrid.Children.Add(_prevPageBtn);

            _conveyorHost = new Grid();
            _conveyorHost.ClipToBounds = true;
            _conveyorHost.Background = MediaBrushes.Transparent;
            _conveyorHost.MouseLeftButtonDown += OnBackgroundMouseDown;

            _trackCanvas = new Canvas();
            _trackCanvas.Background = MediaBrushes.Transparent;
            _conveyorHost.Children.Add(_trackCanvas);

            _emptyHint = new TextBlock();
            _emptyHint.Text = "将应用快捷方式或程序拖到这里，即可开始循环滚动";
            _emptyHint.FontSize = 13;
            _emptyHint.FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI");
            _emptyHint.HorizontalAlignment = HorizontalAlignment.Center;
            _emptyHint.VerticalAlignment = VerticalAlignment.Center;
            _emptyHint.Visibility = Visibility.Collapsed;
            _conveyorHost.Children.Add(_emptyHint);

            Grid.SetColumn(_conveyorHost, 2);
            _mainGrid.Children.Add(_conveyorHost);

            _nextPagePanel = new StackPanel
            {
                Orientation = Orientation.Vertical,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Visibility = Visibility.Collapsed
            };
            _nextPageBtn = CreatePageButton("›", L.T("page_next_tip"), out _nextPageText, delegate { GoToNextPage(); });
            _pageIndicatorText = new TextBlock
            {
                Text = "1/1",
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 0),
                Opacity = 0.85,
                Cursor = Cursors.Hand,
                ToolTip = L.T("page_next_tip")
            };
            _pageIndicatorText.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            _pageIndicatorText.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; GoToNextPage(); };
            _nextPagePanel.Children.Add(_nextPageBtn);
            _nextPagePanel.Children.Add(_pageIndicatorText);
            Grid.SetColumn(_nextPagePanel, 3);
            _mainGrid.Children.Add(_nextPagePanel);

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
            _dropOverlayText.FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI");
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
            outerStack.Children.Add(_festivalLayer.BgCanvas);
            outerStack.Children.Add(_mainGrid);
            outerStack.Children.Add(_festivalLayer.FgCanvas);
            outerStack.Children.Add(_festivalLayer.InteractiveCanvas);

            // Crisp gear settings button at top-right (clearly visible at any opacity, brightens on hover)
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
                Opacity = 0.90,
                Cursor = Cursors.Hand,
                ToolTip = L.T("btn_settings_tip")
            };
            _settingsBtnText = new TextBlock
            {
                Text = "⚙",
                FontSize = 13,
                FontWeight = FontWeights.Bold,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI Symbol"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0)
            };
            _settingsBtn.Child = _settingsBtnText;
            _settingsBtn.MouseEnter += delegate
            {
                _settingsBtn.Opacity = 1.0;
                _settingsBtn.Background = new SolidColorBrush(MediaColor.FromArgb(205, 255, 255, 255));
                _settingsBtn.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(230, 126, 86, 212));
            };
            _settingsBtn.MouseLeave += delegate
            {
                _settingsBtn.Opacity = 0.90;
                _settingsBtn.Background = _btnRestBg;
                _settingsBtn.BorderBrush = _btnRestBorder;
            };
            _settingsBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            _settingsBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                _host.OpenSettingsWindow(1, _dockCfg.Id);
            };
            outerStack.Children.Add(_settingsBtn);

            // Minimalist top-left glass nameplate pill (toggleable per conveyor, double-click to rename)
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
                Margin = new Thickness(24, 4, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = L.T("dock_badge_tip"),
                Visibility = _dockCfg.ShowNameBadge ? Visibility.Visible : Visibility.Collapsed
            };
            _nameBadgeText = new TextBlock
            {
                Text = _dockCfg.Name ?? "默认传送带",
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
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

        private Border CreateEdgeResizeHandle(bool isLeft)
        {
            Border edge = new Border
            {
                Width = 9,
                Background = new SolidColorBrush(MediaColor.FromArgb(1, 255, 255, 255)),
                HorizontalAlignment = isLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Stretch,
                Cursor = Cursors.SizeWE,
                ToolTip = L.T("dock_resize_tip")
            };
            edge.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                NativeMethods.WIN32_POINT pt;
                if (!NativeMethods.GetCursorPos(out pt)) return;
                double dpiX, dpiY;
                GetMonitorDpi(out dpiX, out dpiY);
                _isResizingWidth = true;
                _resizeIsLeft = isLeft;
                _resizeStartDipX = pt.X / dpiX;
                _resizeOrigLeft = Left;
                _resizeOrigWidth = Width;
                edge.CaptureMouse();
                ev.Handled = true;
            };
            edge.MouseMove += delegate(object s, MouseEventArgs ev)
            {
                if (!_isResizingWidth || !edge.IsMouseCaptured) return;
                NativeMethods.WIN32_POINT pt;
                if (!NativeMethods.GetCursorPos(out pt)) return;
                double dpiX, dpiY;
                GetMonitorDpi(out dpiX, out dpiY);
                double curDipX = pt.X / dpiX;
                double delta = curDipX - _resizeStartDipX;

                Rect wa = SystemParameters.WorkArea;
                double minW = 300.0;
                double maxW = Math.Max(420.0, wa.Width - 40.0);

                double newW;
                double newL;
                if (_dockCfg.DrawerMode)
                {
                    newW = _resizeOrigWidth + (_resizeIsLeft ? -2.0 * delta : 2.0 * delta);
                    newW = Math.Max(minW, Math.Min(maxW, Math.Round(newW)));
                    newL = Math.Round(wa.Left + (wa.Width - newW) * 0.5);
                }
                else if (_resizeIsLeft)
                {
                    double rightAnchor = _resizeOrigLeft + _resizeOrigWidth;
                    newW = Math.Max(minW, Math.Min(maxW, Math.Round(_resizeOrigWidth - delta)));
                    newL = Math.Round(rightAnchor - newW);
                }
                else
                {
                    newW = Math.Max(minW, Math.Min(maxW, Math.Round(_resizeOrigWidth + delta)));
                    newL = _resizeOrigLeft;
                }

                if (Math.Abs(Width - newW) >= 1.0 || Math.Abs(Left - newL) >= 1.0)
                {
                    Width = newW;
                    Left = newL;
                    LayoutSlots();
                    ApplyCornerRadius();
                    SyncFrameDecor();
                }
                ev.Handled = true;
            };
            MouseButtonEventHandler finishResize = delegate(object s, MouseButtonEventArgs ev)
            {
                if (!_isResizingWidth) return;
                _isResizingWidth = false;
                if (edge.IsMouseCaptured) edge.ReleaseMouseCapture();
                _dockCfg.Width = Math.Round(Width);
                if (!_dockCfg.DrawerMode) _dockCfg.Left = Left;
                AppDataStore.Save(_config);
                RebuildTrack();
                ApplyTheme();
                _host.NotifySettingsChanged();
                ev.Handled = true;
            };
            edge.MouseLeftButtonUp += finishResize;
            edge.LostMouseCapture += delegate
            {
                if (_isResizingWidth)
                {
                    _isResizingWidth = false;
                    _dockCfg.Width = Math.Round(Width);
                    if (!_dockCfg.DrawerMode) _dockCfg.Left = Left;
                    AppDataStore.Save(_config);
                    RebuildTrack();
                    ApplyTheme();
                    _host.NotifySettingsChanged();
                }
            };
            return edge;
        }

        public void RefreshNameBadge()
        {
            Title = "琉璃桌面 · " + (_dockCfg.Name ?? "应用传送带");
            if (_nameBadgeText != null) _nameBadgeText.Text = _dockCfg.Name ?? "默认传送带";
            if (_nameBadgeBorder != null)
            {
                _nameBadgeBorder.Visibility = _dockCfg.ShowNameBadge ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        public void SetShowNameBadge(bool show)
        {
            _dockCfg.ShowNameBadge = show;
            AppDataStore.Save(_config);
            RefreshNameBadge();
        }

        private Border CreatePageButton(string glyph, string tooltip, out TextBlock glyphText, Action onClick)
        {
            Border btn = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(MediaColor.FromArgb(34, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(64, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Cursor = Cursors.Hand,
                ToolTip = tooltip
            };
            glyphText = new TextBlock
            {
                Text = glyph,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -3, 0, 0)
            };
            btn.Child = glyphText;

            btn.MouseEnter += delegate
            {
                btn.Background = new SolidColorBrush(MediaColor.FromArgb(185, 255, 255, 255));
                btn.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(225, 255, 255, 255));
            };
            btn.MouseLeave += delegate
            {
                btn.Background = _btnRestBg;
                btn.BorderBrush = _btnRestBorder;
            };
            btn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            btn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; onClick(); };
            return btn;
        }

        private void PositionWindow()
        {
            Rect workArea = SystemParameters.WorkArea;
            if (_dockCfg.Left < -90000 || _dockCfg.Top < -90000)
            {
                Left = Math.Round(workArea.Left + (workArea.Width - Width) / 2.0);
                Top = workArea.Top + 34.0;
            }
            else
            {
                double maxLeft = workArea.Right - 80;
                double minLeft = workArea.Left - Width + 80;
                double maxTop = workArea.Bottom - 40;
                double minTop = workArea.Top;

                Left = Math.Max(minLeft, Math.Min(maxLeft, _dockCfg.Left));
                Top = Math.Max(minTop, Math.Min(maxTop, _dockCfg.Top));
            }
        }

        public void ResetPositionToTopCenter()
        {
            if (_dockCfg.DrawerMode)
            {
                SetDrawerMode(false, false);
            }
            Rect workArea = SystemParameters.WorkArea;
            Left = Math.Round(workArea.Left + (workArea.Width - Width) / 2.0);
            Top = workArea.Top + 34.0;
            _dockCfg.Left = Left;
            _dockCfg.Top = Top;
            AppDataStore.Save(_config);
            SyncFrameDecor();
        }

        private void UpdateLeftGripModeVisual()
        {
            if (_dragDots != null) _dragDots.Visibility = _dockCfg.DrawerMode ? Visibility.Collapsed : Visibility.Visible;
            if (_collapseDrawerBtn != null) _collapseDrawerBtn.Visibility = _dockCfg.DrawerMode ? Visibility.Visible : Visibility.Collapsed;
            if (_dragGrip != null) _dragGrip.Cursor = (_dockCfg.DrawerMode || _dockCfg.Locked) ? Cursors.Arrow : Cursors.SizeAll;
        }

        private double GetDrawerExpandedTop(Rect wa)
        {
            string festKey = FollowsFestival ? FestivalEngine.GetCurrentActiveKey() : "none";
            bool hasFest = !string.Equals(festKey, "none", StringComparison.OrdinalIgnoreCase);
            return wa.Top + (hasFest ? 34.0 : 10.0);
        }

        private void GetMonitorDpi(out double dpiX, out double dpiY)
        {
            dpiX = 1.0;
            dpiY = 1.0;
            PresentationSource ps = PresentationSource.FromVisual(this);
            if (ps == null && _drawerHandle != null) ps = PresentationSource.FromVisual(_drawerHandle);
            if (ps != null && ps.CompositionTarget != null)
            {
                dpiX = ps.CompositionTarget.TransformToDevice.M11;
                dpiY = ps.CompositionTarget.TransformToDevice.M22;
                return;
            }
            try
            {
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                {
                    dpiX = g.DpiX / 96.0;
                    dpiY = g.DpiY / 96.0;
                }
            }
            catch
            {
            }
        }

        private void EnsureDrawerRuntimeStarted()
        {
            if (!_stopwatch.IsRunning)
            {
                _stopwatch.Start();
                _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
            }
            if (!_renderingHooked)
            {
                CompositionTarget.Rendering += OnCompositionRendering;
                _renderingHooked = true;
            }
            if (_drawerHandle == null)
            {
                _drawerHandle = new ConveyorDrawerHandleWindow(this);
                _drawerHandle.ApplyTheme(ThemeEngine.Resolve(ActiveTheme, FollowsFestival));
                _drawerHandle.ApplyPinMode(_dockCfg.PinToDesktop);
            }
            if (_edgeMonitorTimer == null)
            {
                _edgeMonitorTimer = new DispatcherTimer();
                _edgeMonitorTimer.Interval = TimeSpan.FromMilliseconds(50);
                _edgeMonitorTimer.Tick += OnTopEdgeMonitorTick;
            }
        }

        public void SetExternalDialogGuard(bool active)
        {
            _isModalDialogOpen = active;
        }

        public void StartInDrawerCollapsed()
        {
            EnsureDrawerRuntimeStarted();
            Rect wa = SystemParameters.WorkArea;
            Height = CurrentDockHeight;
            Width = _dockCfg.Width;
            Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);
            Top = wa.Top - Height;
            Opacity = 0.0;
            _drawerExpanded = false;
            _drawerAnimating = false;
            _drawerSlideProgress = 0.0;
            _drawerSlideTarget = 0.0;
            _drawerHandle.ConfigurePosition(wa);
            _drawerHandle.ApplyTheme(ThemeEngine.Resolve(ActiveTheme, FollowsFestival));
            _drawerHandle.ApplyPinMode(_dockCfg.PinToDesktop);
            _drawerHandle.HideImmediately();
            if (_frameDecor != null) _frameDecor.HideDecor();
            UpdateLeftGripModeVisual();
            _edgeMonitorTimer.Start();
        }

        public void SetDrawerMode(bool enableDrawer, bool expandNow)
        {
            _dockCfg.DrawerMode = enableDrawer;
            AppDataStore.Save(_config);
            UpdateLeftGripModeVisual();

            if (enableDrawer)
            {
                EnsureDrawerRuntimeStarted();
                Rect wa = SystemParameters.WorkArea;
                Height = CurrentDockHeight;
                Width = _dockCfg.Width;
                Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);
                _drawerHandle.ConfigurePosition(wa);
                _drawerHandle.ApplyTheme(ThemeEngine.Resolve(ActiveTheme, FollowsFestival));
                _drawerHandle.ApplyPinMode(_dockCfg.PinToDesktop);
                _drawerHandle.HideImmediately();

                if (!_dockCfg.Visible)
                {
                    _edgeMonitorTimer.Stop();
                    _drawerExpanded = false;
                    _drawerAnimating = false;
                    Hide();
                    if (_frameDecor != null) _frameDecor.HideDecor();
                    return;
                }

                _edgeMonitorTimer.Start();
                if (expandNow)
                {
                    ExpandDrawer(true, false);
                }
                else
                {
                    _drawerExpanded = false;
                    _drawerAnimating = false;
                    _drawerSlideProgress = 0.0;
                    _drawerSlideTarget = 0.0;
                    Opacity = 0.0;
                    Hide();
                    if (_frameDecor != null) _frameDecor.HideDecor();
                }
            }
            else
            {
                if (_edgeMonitorTimer != null) _edgeMonitorTimer.Stop();
                if (_drawerHandle != null) _drawerHandle.HideImmediately();
                _drawerExpanded = false;
                _drawerAnimating = false;
                _drawerSlideProgress = 1.0;
                _drawerSlideTarget = 1.0;
                _openedByFileDrag = false;
                Opacity = 1.0;
                Height = CurrentDockHeight;
                Width = _dockCfg.Width;
                PositionWindow();
                if (_dockCfg.Visible)
                {
                    Show();
                    ApplyTheme();
                    ApplyPinMode();
                }
            }
        }

        public void SetVisibleByHost(bool visible)
        {
            if (visible)
            {
                if (_dockCfg.DrawerMode)
                {
                    SetDrawerMode(true, true);
                }
                else
                {
                    Opacity = 1.0;
                    Show();
                    ApplyTheme();
                    ApplyPinMode();
                }
            }
            else
            {
                if (_edgeMonitorTimer != null) _edgeMonitorTimer.Stop();
                if (_drawerHandle != null) _drawerHandle.HideImmediately();
                _drawerExpanded = false;
                _drawerAnimating = false;
                _openedByFileDrag = false;
                Hide();
                if (_frameDecor != null) _frameDecor.HideDecor();
            }
        }

        public void ExpandDrawer(bool activateWindow, bool openedByFileDrag)
        {
            if (!_dockCfg.DrawerMode || !_dockCfg.Visible) return;
            EnsureDrawerRuntimeStarted();

            if (_drawerHandle != null) _drawerHandle.HideImmediately();

            Rect wa = SystemParameters.WorkArea;
            Height = CurrentDockHeight;
            Width = _dockCfg.Width;
            Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);

            _openedByFileDrag = openedByFileDrag;
            _dragReleaseOutsideTicks = 0;
            _edgeDragHoldTicks = 0;
            _drawerOpenedAt = _stopwatch.Elapsed.TotalSeconds;

            if (!IsVisible)
            {
                _drawerSlideProgress = 0.0;
                Top = wa.Top - Height;
                Opacity = 0.0;
                Show();
                ApplyTheme();
                ApplyPinMode();
            }
            else
            {
                ApplyTheme();
                ApplyPinMode();
            }

            _drawerExpanded = true;
            _drawerSlideTarget = 1.0;
            _drawerAnimating = true;
            _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;

            if (activateWindow)
            {
                try { Activate(); } catch { }
            }
        }

        public void CollapseDrawer()
        {
            if (!_dockCfg.DrawerMode) return;
            if (!_drawerExpanded && !_drawerAnimating) return;
            _drawerExpanded = false;
            _openedByFileDrag = false;
            _drawerSlideTarget = 0.0;
            _drawerAnimating = true;
            _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
        }

        public void ShowContextMenuFromHandle()
        {
            ShowContextMenu(null);
        }

        private void OnWindowDeactivated(object sender, EventArgs e)
        {
            if (!_dockCfg.DrawerMode || !_drawerExpanded) return;
            if (_isContextMenuOpen || _isModalDialogOpen || _isReorderingIcon || _isResizingWidth || _inLivePreview || _inLiveBorderPreview) return;
            if ((_stopwatch.Elapsed.TotalSeconds - _drawerOpenedAt) < 0.25) return;
            CollapseDrawer();
        }

        private void OnTopEdgeMonitorTick(object sender, EventArgs e)
        {
            if (!_dockCfg.DrawerMode || !_dockCfg.Visible) return;

            NativeMethods.WIN32_POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;

            double dpiX, dpiY;
            GetMonitorDpi(out dpiX, out dpiY);
            double dipX = pt.X / dpiX;
            double dipY = pt.Y / dpiY;

            Rect wa = SystemParameters.WorkArea;
            bool lmbDown = NativeMethods.IsMouseButtonDown(0x01);
            bool rmbDown = NativeMethods.IsMouseButtonDown(0x02);

            if (_drawerExpanded)
            {
                bool outside = (dipX < Left || dipX > Left + Width || dipY < Top - 38.0 || dipY > Top + Height);
                bool anyBtn = lmbDown || rmbDown;

                if (!_isContextMenuOpen && !_isModalDialogOpen && !_isReorderingIcon && !_isResizingWidth && !_inLivePreview && !_inLiveBorderPreview &&
                    (_stopwatch.Elapsed.TotalSeconds - _drawerOpenedAt) > 0.25)
                {
                    if (outside && anyBtn && !_wasMouseBtnDownOutside)
                    {
                        CollapseDrawer();
                    }
                    else if (_openedByFileDrag && !lmbDown && outside)
                    {
                        _dragReleaseOutsideTicks++;
                        if (_dragReleaseOutsideTicks >= 6)
                        {
                            CollapseDrawer();
                        }
                    }
                    else
                    {
                        _dragReleaseOutsideTicks = 0;
                    }
                }
                _wasMouseBtnDownOutside = outside && anyBtn;
                return;
            }

            _wasMouseBtnDownOutside = false;
            if (_drawerAnimating) return;

            double bandHalfW = Math.Max(Width * 0.36, 180.0);
            double centerX = wa.Left + wa.Width * 0.5;
            bool inHorizBand = (dipX >= centerX - bandHalfW && dipX <= centerX + bandHalfW);
            double distFromTop = dipY - wa.Top;
            IntPtr handleHwnd = (_drawerHandle != null) ? _drawerHandle.Handle : IntPtr.Zero;
            bool layerAllowed = !_dockCfg.PinToDesktop || NativeMethods.IsPointOnDesktopOrWindows(pt, _hwnd, handleHwnd);

            if (layerAllowed && inHorizBand && distFromTop >= -4.0)
            {
                if (lmbDown && distFromTop <= 14.0)
                {
                    _edgeDragHoldTicks++;
                    if (_edgeDragHoldTicks >= 3)
                    {
                        _edgeDragHoldTicks = 0;
                        ExpandDrawer(false, true);
                    }
                    return;
                }
                else
                {
                    _edgeDragHoldTicks = 0;
                }

                if (!lmbDown && distFromTop <= 24.0)
                {
                    if (_drawerHandle != null)
                    {
                        _drawerHandle.ConfigurePosition(wa);
                        _drawerHandle.SlideOutHandle();
                    }
                    return;
                }
            }
            else
            {
                _edgeDragHoldTicks = 0;
            }

            if (_drawerHandle != null && _drawerHandle.IsHandleShown && !_isContextMenuOpen)
            {
                if (!inHorizBand || distFromTop > 54.0 || !layerAllowed)
                {
                    _drawerHandle.SlideInHandle();
                }
            }
        }

        private void OnWindowSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            _hwndSource = HwndSource.FromHwnd(_hwnd);
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProc);
            }

            int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            exStyle |= NativeMethods.WS_EX_TOOLWINDOW;
            exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, exStyle);

            ApplyTheme();
            ApplyPinMode();
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            RebuildTrack();
            ApplyTheme();
            ApplyPinMode();

            _stopwatch.Start();
            _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
            if (!_renderingHooked)
            {
                CompositionTarget.Rendering += OnCompositionRendering;
                _renderingHooked = true;
            }

            _zOrderTimer = new DispatcherTimer();
            _zOrderTimer.Interval = TimeSpan.FromMilliseconds(900);
            _zOrderTimer.Tick += delegate
            {
                if (IsVisible && _dockCfg.PinToDesktop && !_isContextMenuOpen && _hwnd != IntPtr.Zero)
                {
                    IntPtr targetAfter;
                    if (NativeMethods.NeedsDesktopZOrderFix(_hwnd, out targetAfter))
                    {
                        NativeMethods.SetWindowPos(
                            _hwnd,
                            targetAfter,
                            0, 0, 0, 0,
                            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                    }
                }
                if (_drawerHandle != null && _drawerHandle.IsVisible && _dockCfg.PinToDesktop && _drawerHandle.Handle != IntPtr.Zero)
                {
                    IntPtr hAfter;
                    if (NativeMethods.NeedsDesktopZOrderFix(_drawerHandle.Handle, out hAfter))
                    {
                        NativeMethods.SetWindowPos(
                            _drawerHandle.Handle, hAfter, 0, 0, 0, 0,
                            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                    }
                }
                if (_frameDecor != null && _frameDecor.IsVisible)
                {
                    _frameDecor.ApplyZOrder();
                }
            };
            _zOrderTimer.Start();
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            if (_zOrderTimer != null)
            {
                _zOrderTimer.Stop();
                _zOrderTimer = null;
            }
            if (_edgeMonitorTimer != null)
            {
                _edgeMonitorTimer.Stop();
                _edgeMonitorTimer = null;
            }
            if (_renderingHooked)
            {
                CompositionTarget.Rendering -= OnCompositionRendering;
                _renderingHooked = false;
            }
            if (!_dockCfg.DrawerMode)
            {
                _dockCfg.Left = Left;
                _dockCfg.Top = Top;
            }
            _dockCfg.Width = Width;
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_WINDOWPOSCHANGING && _dockCfg.PinToDesktop)
            {
                NativeMethods.WINDOWPOS pos = (NativeMethods.WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(NativeMethods.WINDOWPOS));
                if ((pos.flags & NativeMethods.SWP_NOZORDER) == 0)
                {
                    IntPtr defHost = NativeMethods.GetDesktopDefViewHost();
                    IntPtr insertAfter = (defHost != IntPtr.Zero)
                        ? NativeMethods.GetWindow(defHost, NativeMethods.GW_HWNDPREV)
                        : NativeMethods.HWND_NOTOPMOST;
                    if (insertAfter == _hwnd || insertAfter == IntPtr.Zero)
                    {
                        pos.flags |= NativeMethods.SWP_NOZORDER;
                    }
                    else
                    {
                        pos.hwndInsertAfter = insertAfter;
                    }
                    Marshal.StructureToPtr(pos, lParam, true);
                }
            }
            else if (msg == NativeMethods.WM_SYSCOMMAND)
            {
                int cmd = wParam.ToInt32() & 0xFFF0;
                if (cmd == NativeMethods.SC_MINIMIZE) handled = true;
            }
            return IntPtr.Zero;
        }

        public void ApplyTheme()
        {
            ThemeSettings active = ActiveTheme;
            ResolvedGlassStyle style = ThemeEngine.Resolve(active, FollowsFestival);
            double maxR = CurrentDockHeight * 0.5;
            double r = Math.Max(0.0, Math.Min(maxR, _dockCfg.CornerRadius));
            bool isFeather = string.Equals(active.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool useCustomCapsuleEngine = (r > 10.5);

            _outerGlassBorder.BorderBrush = style.OuterBorderBrush;
            _outerGlassBorder.BorderThickness = style.OuterBorderThickness;
            _dropOverlay.Background = style.DropOverlayBgBrush;
            _emptyHint.Foreground = style.PrimaryTextBrush;

            int opPct = ThemeEngine.GetEffectiveOpacityPercent(active);
            if (isFeather)
            {
                // True inside-out SDF feathered gradient fading smoothly down to 0% at all edges & corners
                _outerGlassBorder.Background = ThemeEngine.BuildFeatheredGlassBrush(
                    Width, CurrentDockHeight, r, style.R, style.G, style.B, opPct, active.FeatherBlend);
                if (_noiseLayer != null) _noiseLayer.Visibility = Visibility.Collapsed;
                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                }
            }
            else if (useCustomCapsuleEngine)
            {
                // Disable rectangular Win11 DWM acrylic backdrop so corners outside the pill/capsule are 100% transparent!
                _outerGlassBorder.Background = ThemeEngine.BuildCustomRadiusGlassBackground(
                    style.R, style.G, style.B, opPct, active.BorderMode, active.FeatherBlend);
                if (_noiseLayer != null)
                {
                    bool showNoise = (opPct > 0);
                    _noiseLayer.Visibility = showNoise ? Visibility.Visible : Visibility.Collapsed;
                }
                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                }
            }
            else
            {
                _outerGlassBorder.Background = style.OuterBackground;
                if (_noiseLayer != null) _noiseLayer.Visibility = Visibility.Collapsed;
                if (_hwnd != IntPtr.Zero)
                {
                    if (style.IsTransparentMode)
                    {
                        NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, style.UseDwmRoundCorner, NativeMethods.DWMWA_COLOR_NONE);
                    }
                    else
                    {
                        NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_ENABLE_BLURBEHIND, 0x00000000, style.UseDwmRoundCorner, style.DwmBorderBgr);
                    }
                }
            }

            _btnRestBg = style.ButtonRestBgBrush;
            _btnRestBorder = style.ButtonRestBorderBrush;
            for (int i = 0; i < _slots.Count; i++)
            {
                _slots[i].Label.Foreground = style.PrimaryTextBrush;
                _slots[i].Label.Effect = style.TextShadowEffect;
            }
            if (_emptyHint != null) _emptyHint.Effect = style.TextShadowEffect;
            if (_prevPageBtn != null) { _prevPageBtn.Background = _btnRestBg; _prevPageBtn.BorderBrush = _btnRestBorder; }
            if (_nextPageBtn != null) { _nextPageBtn.Background = _btnRestBg; _nextPageBtn.BorderBrush = _btnRestBorder; }
            if (_collapseDrawerBtn != null) { _collapseDrawerBtn.Background = _btnRestBg; _collapseDrawerBtn.BorderBrush = _btnRestBorder; }
            if (_settingsBtn != null) { _settingsBtn.Background = _btnRestBg; _settingsBtn.BorderBrush = _btnRestBorder; }
            if (_prevPageText != null) { _prevPageText.Foreground = style.PrimaryTextBrush; _prevPageText.Effect = style.TextShadowEffect; }
            if (_nextPageText != null) { _nextPageText.Foreground = style.PrimaryTextBrush; _nextPageText.Effect = style.TextShadowEffect; }
            if (_pageIndicatorText != null) { _pageIndicatorText.Foreground = style.PrimaryTextBrush; _pageIndicatorText.Effect = style.TextShadowEffect; _pageIndicatorText.Opacity = 1.0; }
            if (_collapseDrawerText != null) { _collapseDrawerText.Foreground = style.PrimaryTextBrush; _collapseDrawerText.Effect = style.TextShadowEffect; }
            if (_settingsBtnText != null) { _settingsBtnText.Foreground = style.PrimaryTextBrush; _settingsBtnText.Effect = style.TextShadowEffect; }
            if (_nameBadgeBorder != null) { _nameBadgeBorder.Background = _btnRestBg; _nameBadgeBorder.BorderBrush = _btnRestBorder; }
            if (_nameBadgeText != null) { _nameBadgeText.Foreground = style.PrimaryTextBrush; _nameBadgeText.Effect = style.TextShadowEffect; }
            if (_drawerHandle != null) _drawerHandle.ApplyTheme(style);

            _festivalLayer.Configure(
                FollowsFestival ? FestivalEngine.GetCurrentActiveKey() : "none",
                opPct,
                Width,
                CurrentDockHeight,
                r,
                isFeather);

            if (_dockCfg.DrawerMode && _drawerExpanded && !_drawerAnimating && IsVisible)
            {
                Rect wa = SystemParameters.WorkArea;
                Top = GetDrawerExpandedTop(wa);
                Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);
            }

            ApplyCornerRadius();
            SyncFrameDecor();
            if (IsPagedMode) LayoutSlots();
        }

        private void SyncFrameDecor()
        {
            string key = FollowsFestival ? FestivalEngine.GetCurrentActiveKey() : "none";
            bool active = !string.Equals(key, "none", StringComparison.OrdinalIgnoreCase);
            if (!active || !IsVisible || Opacity <= 0.02)
            {
                if (_frameDecor != null) _frameDecor.HideDecor();
                return;
            }
            if (_frameDecor == null)
            {
                _frameDecor = new FestivalFrameDecorWindow();
            }
            ThemeSettings activeTheme = ActiveTheme;
            int opPct = ThemeEngine.GetEffectiveOpacityPercent(activeTheme);
            bool isFeather = string.Equals(activeTheme.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            double maxR = CurrentDockHeight * 0.5;
            double r = Math.Max(0.0, Math.Min(maxR, _dockCfg.CornerRadius));
            _frameDecor.SyncToHost(
                Left, Top, Width, CurrentDockHeight,
                r,
                IsVisible, Opacity, _dockCfg.PinToDesktop, _hwnd,
                key, opPct, isFeather);
        }

        public void SetCornerRadius(double radius, bool persist)
        {
            double maxR = CurrentDockHeight * 0.5;
            _dockCfg.CornerRadius = Math.Max(0.0, Math.Min(maxR, radius));
            if (persist) AppDataStore.Save(_config);
            ApplyTheme();
            LayoutSlots();
        }

        public void ApplyCornerRadius()
        {
            double maxR = CurrentDockHeight * 0.5;
            double r = Math.Max(0.0, Math.Min(maxR, _dockCfg.CornerRadius));

            if (_outerGlassBorder != null)
            {
                _outerGlassBorder.CornerRadius = new CornerRadius(r);
            }
            if (_noiseLayer != null)
            {
                _noiseLayer.CornerRadius = new CornerRadius(r);
            }
            if (_dropOverlay != null)
            {
                _dropOverlay.CornerRadius = new CornerRadius(Math.Max(0.0, r - 3.0));
            }
            if (_leftGripCol != null && _rightPadCol != null)
            {
                // Auto-expand subtle end padding for large capsule corners so icons/grip never get clipped
                _leftGripCol.Width = new GridLength(Math.Max(22.0, Math.Round(14.0 + r * 0.45)));
                _rightPadCol.Width = new GridLength(Math.Max(10.0, Math.Round(6.0 + r * 0.40)));
            }
            if (_settingsBtn != null)
            {
                _settingsBtn.Margin = new Thickness(0, 5, Math.Max(7.0, Math.Round(4.0 + r * 0.42)), 0);
            }
            if (_nameBadgeBorder != null)
            {
                _nameBadgeBorder.Margin = new Thickness(Math.Max(24.0, Math.Round(16.0 + r * 0.48)), 4, 0, 0);
            }

            if (_hwnd != IntPtr.Zero)
            {
                double dpiX = 1.0, dpiY = 1.0;
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    dpiX = src.CompositionTarget.TransformToDevice.M11;
                    dpiY = src.CompositionTarget.TransformToDevice.M22;
                }
                ThemeSettings activeT = ActiveTheme;
                ResolvedGlassStyle style = ThemeEngine.Resolve(activeT, FollowsFestival);
                bool isFeather = string.Equals(activeT.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
                NativeMethods.ApplyWindowCornerRadius(_hwnd, r, Width, CurrentDockHeight, dpiX, dpiY, !isFeather && !style.IsTransparentMode && r <= 10.5);
            }
        }

        public void OpenCornerRadiusSliderDialog()
        {
            double origR = _dockCfg.CornerRadius;
            double maxR = Math.Floor(CurrentDockHeight * 0.5);
            bool confirmed = false;

            Window dlg = new Window
            {
                Title = L.T("corner_dlg_title"),
                Width = 340,
                Height = 200,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                ResizeMode = ResizeMode.NoResize,
                Topmost = true,
                Background = new SolidColorBrush(MediaColor.FromRgb(250, 248, 255))
            };

            StackPanel root = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };

            Grid topRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            topRow.Children.Add(new TextBlock
            {
                Text = L.T("corner_dlg_label"),
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(42, 26, 74)),
                VerticalAlignment = VerticalAlignment.Center
            });

            TextBlock valText = new TextBlock
            {
                Text = string.Format("{0:0} px", Math.Min(maxR, origR)),
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Consolas"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(126, 86, 212)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(valText, 1);
            topRow.Children.Add(valText);
            root.Children.Add(topRow);

            Slider slider = new Slider
            {
                Minimum = 0,
                Maximum = maxR,
                Value = Math.Max(0, Math.Min(maxR, origR)),
                IsSnapToTickEnabled = true,
                TickFrequency = 1,
                Margin = new Thickness(0, 4, 0, 12)
            };
            slider.ValueChanged += delegate(object s, RoutedPropertyChangedEventArgs<double> ev)
            {
                double v = Math.Round(ev.NewValue);
                valText.Text = (v >= maxR - 0.5) ? string.Format("{0:0} px ({1})", v, L.T("pill_tag")) : string.Format("{0:0} px", v);
                SetCornerRadius(v, false);
            };
            root.Children.Add(slider);

            // Quick preset pills
            StackPanel pills = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 16) };
            double[] quickVals = new double[] { 0, 4, 10, 22, maxR };
            string[] quickNames = new string[] { L.T("quick_square"), L.T("quick_micro"), L.T("quick_std"), L.T("quick_round"), L.T("quick_pill") };
            for (int i = 0; i < quickVals.Length; i++)
            {
                double qv = quickVals[i];
                Button qb = new Button
                {
                    Content = quickNames[i],
                    Padding = new Thickness(10, 3, 10, 3),
                    Margin = new Thickness(3, 0, 3, 0),
                    FontSize = 11.5,
                    FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                    Background = MediaBrushes.White,
                    Foreground = new SolidColorBrush(MediaColor.FromRgb(82, 62, 122)),
                    BorderBrush = new SolidColorBrush(MediaColor.FromRgb(210, 198, 236)),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand
                };
                qb.Click += delegate { slider.Value = qv; };
                pills.Children.Add(qb);
            }
            root.Children.Add(pills);

            StackPanel btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button cancelBtn = new Button
            {
                Content = L.T("cancel_restore"),
                Width = 84,
                Height = 30,
                Margin = new Thickness(0, 0, 10, 0),
                Background = MediaBrushes.White,
                Foreground = new SolidColorBrush(MediaColor.FromRgb(90, 74, 120)),
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(210, 198, 232)),
                BorderThickness = new Thickness(1),
                IsCancel = true,
                Cursor = Cursors.Hand
            };
            cancelBtn.Click += delegate { confirmed = false; dlg.Close(); };

            Button okBtn = new Button
            {
                Content = L.T("apply"),
                Width = 96,
                Height = 30,
                FontWeight = FontWeights.SemiBold,
                Background = new SolidColorBrush(MediaColor.FromRgb(138, 96, 224)),
                Foreground = MediaBrushes.White,
                BorderThickness = new Thickness(0),
                IsDefault = true,
                Cursor = Cursors.Hand
            };
            okBtn.Click += delegate
            {
                confirmed = true;
                SetCornerRadius(Math.Round(slider.Value), true);
                dlg.Close();
            };

            btnRow.Children.Add(cancelBtn);
            btnRow.Children.Add(okBtn);
            root.Children.Add(btnRow);
            dlg.Content = root;

            dlg.Closed += delegate
            {
                if (!confirmed)
                {
                    SetCornerRadius(origR, false);
                }
            };

            _isModalDialogOpen = true;
            try
            {
                dlg.ShowDialog();
            }
            finally
            {
                _isModalDialogOpen = false;
            }
        }

        public void BeginLiveBorderPreview()
        {
            if (_inLiveBorderPreview) return;
            _inLiveBorderPreview = true;
            if (_livePreviewBorderBrush == null) _livePreviewBorderBrush = new SolidColorBrush(Colors.White);
            _outerGlassBorder.BorderThickness = new Thickness(1.5);
            _outerGlassBorder.BorderBrush = _livePreviewBorderBrush;
            if (_hwnd != IntPtr.Zero)
            {
                uint none = NativeMethods.DWMWA_COLOR_NONE;
                try { NativeMethods.DwmSetWindowAttribute(_hwnd, NativeMethods.DWMWA_BORDER_COLOR, ref none, sizeof(uint)); } catch { }
            }
        }

        public void UpdateLiveBorderPreview(byte r, byte g, byte b)
        {
            if (!_inLiveBorderPreview) BeginLiveBorderPreview();
            _livePreviewBorderBrush.Color = MediaColor.FromArgb(230, r, g, b);
        }

        public void EndLiveBorderPreview()
        {
            if (!_inLiveBorderPreview) return;
            _inLiveBorderPreview = false;
            ApplyTheme();
        }

        public void BeginLiveColorPreview()
        {
            if (FollowsFestival && FestivalEngine.GetCurrentActivePalette() != null) return;
            if (_inLivePreview) return;
            _inLivePreview = true;
            _lastPreviewDarkFlag = -1;

            ThemeSettings t = ActiveTheme;
            bool isNone = (ThemeEngine.GetEffectiveOpacityPercent(t) <= 0);
            bool isFeather = string.Equals(t.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool useCustomCapsule = (_dockCfg.CornerRadius > 10.5);
            if (!isNone && !isFeather && !useCustomCapsule && _hwnd != IntPtr.Zero)
            {
                // Call DWM only ONCE for neutral blur (zero dark fallback at low alpha); all color frames happen pure-GPU in WPF!
                NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_ENABLE_BLURBEHIND, 0x00000000, true, 0x00E4DCE8);
            }
            if (!isFeather)
            {
                if (_livePreviewBgBrush == null)
                {
                    _livePreviewBgBrush = new SolidColorBrush(Colors.Transparent);
                }
                _outerGlassBorder.Background = _livePreviewBgBrush;
            }
            ApplyCornerRadius();
        }

        public void UpdateLiveColorPreview(byte r, byte g, byte b, byte previewAlpha, bool isDark)
        {
            if (FollowsFestival && FestivalEngine.GetCurrentActivePalette() != null) return;
            if (!_inLivePreview) BeginLiveColorPreview();
            ThemeSettings t = ActiveTheme;
            bool isFeather = string.Equals(t.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            if (isFeather)
            {
                double maxR = CurrentDockHeight * 0.5;
                double rad = Math.Max(0.0, Math.Min(maxR, _dockCfg.CornerRadius));
                _outerGlassBorder.Background = ThemeEngine.BuildFeatheredGlassBrush(
                    Width, CurrentDockHeight, rad, r, g, b, ThemeEngine.GetEffectiveOpacityPercent(t), t.FeatherBlend);
            }
            else
            {
                _livePreviewBgBrush.Color = MediaColor.FromArgb(previewAlpha, r, g, b);
            }

            int darkFlag = isDark ? 1 : 0;
            if (darkFlag != _lastPreviewDarkFlag)
            {
                _lastPreviewDarkFlag = darkFlag;
                MediaBrush textBrush = isDark
                    ? new SolidColorBrush(MediaColor.FromArgb(245, 250, 250, 255))
                    : new SolidColorBrush(MediaColor.FromArgb(242, 34, 24, 48));
                textBrush.Freeze();
                for (int i = 0; i < _slots.Count; i++)
                {
                    _slots[i].Label.Foreground = textBrush;
                }
                if (_prevPageText != null) _prevPageText.Foreground = textBrush;
                if (_nextPageText != null) _nextPageText.Foreground = textBrush;
                if (_pageIndicatorText != null) _pageIndicatorText.Foreground = textBrush;
            }
        }

        public void EndLiveColorPreview()
        {
            if (!_inLivePreview) return;
            _inLivePreview = false;
            _lastPreviewDarkFlag = -1;
            ApplyTheme();
        }

        public void ApplyPinMode()
        {
            if (_drawerHandle != null)
            {
                _drawerHandle.ApplyPinMode(_dockCfg.PinToDesktop);
            }
            if (_hwnd == IntPtr.Zero) return;

            if (_dockCfg.PinToDesktop)
            {
                Topmost = false;
                IntPtr defHost = NativeMethods.GetDesktopDefViewHost();
                IntPtr insertAfter = (defHost != IntPtr.Zero)
                    ? NativeMethods.GetWindow(defHost, NativeMethods.GW_HWNDPREV)
                    : NativeMethods.HWND_NOTOPMOST;
                if (insertAfter == _hwnd || insertAfter == IntPtr.Zero) insertAfter = NativeMethods.HWND_NOTOPMOST;
                NativeMethods.SetWindowPos(
                    _hwnd, insertAfter, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }
            else
            {
                Topmost = true;
                NativeMethods.SetWindowPos(
                    _hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }
            SyncFrameDecor();
        }

        private BitmapSource GetCachedIcon(string path)
        {
            BitmapSource cached;
            if (_iconCache.TryGetValue(path, out cached)) return cached;
            BitmapSource bmp = NativeMethods.ExtractVisual(path, 96, true, false);
            _iconCache[path] = bmp;
            return bmp;
        }

        public void ApplyLanguage()
        {
            Title = L.T("dock_title");
            if (_dragGrip != null) _dragGrip.ToolTip = L.T("dock_grip_tip");
            if (_emptyHint != null) _emptyHint.Text = L.T("dock_empty");
            if (_dropOverlayText != null) _dropOverlayText.Text = L.T("dock_drop_hint");
            if (_prevPageBtn != null) _prevPageBtn.ToolTip = L.T("page_prev_tip");
            if (_nextPageBtn != null) _nextPageBtn.ToolTip = L.T("page_next_tip");
            if (_pageIndicatorText != null) _pageIndicatorText.ToolTip = L.T("page_next_tip");
            if (_collapseDrawerBtn != null) _collapseDrawerBtn.ToolTip = L.T("dock_btn_collapse");
            if (_settingsBtn != null) _settingsBtn.ToolTip = L.T("btn_settings_tip");
            if (_nameBadgeBorder != null) _nameBadgeBorder.ToolTip = L.T("dock_badge_tip");
            if (_leftResizeEdge != null) _leftResizeEdge.ToolTip = L.T("dock_resize_tip");
            if (_rightResizeEdge != null) _rightResizeEdge.ToolTip = L.T("dock_resize_tip");
            if (_drawerHandle != null) _drawerHandle.ApplyLanguage();
            for (int i = 0; i < _slots.Count; i++)
            {
                _slots[i].Root.ToolTip = L.F("dock_icon_tip", _slots[i].Item.Name);
            }
        }

        public void SetLoopScrolling(bool loop)
        {
            SetScrollMode(loop, false);
        }

        public void SetScrollMode(bool loopScrolling, bool staticPagedMode)
        {
            _dockCfg.LoopScrolling = loopScrolling;
            _dockCfg.StaticPagedMode = !loopScrolling && staticPagedMode;
            _scrollOffset = 0;
            _currentSpeed = 0;
            _wheelBoost = 0;
            _currentPage = 0;
            _pageSlideOffset = 0;
            _pageFadeProgress = 1.0;
            AppDataStore.Save(_config);
            RebuildTrack();
        }

        private double GetExpectedViewportWidth()
        {
            double leftW = (_leftGripCol != null) ? _leftGripCol.Width.Value : 22.0;
            double rightW = (_rightPadCol != null) ? _rightPadCol.Width.Value : 10.0;
            double btnW = IsPagedMode ? 60.0 : 0.0;
            return Math.Max(160.0, Width - leftW - rightW - btnW);
        }

        private void RecalcPagination()
        {
            double viewW = GetExpectedViewportWidth();
            _itemsPerPage = Math.Max(1, (int)Math.Floor(viewW / SlotPitch));
            int itemCount = (_dockCfg.Items != null) ? _dockCfg.Items.Count : 0;
            _totalPages = Math.Max(1, (int)Math.Ceiling((double)itemCount / _itemsPerPage));
            _currentPage = ((_currentPage % _totalPages) + _totalPages) % _totalPages;
            UpdatePageControlsUI();
        }

        private void UpdatePageControlsUI()
        {
            if (_prevBtnCol == null || _nextBtnCol == null) return;
            if (IsPagedMode)
            {
                _prevBtnCol.Width = new GridLength(28);
                _nextBtnCol.Width = new GridLength(32);
                if (_prevPageBtn != null)
                {
                    _prevPageBtn.Visibility = Visibility.Visible;
                    _prevPageBtn.Opacity = (_totalPages > 1) ? 1.0 : 0.42;
                }
                if (_nextPagePanel != null)
                {
                    _nextPagePanel.Visibility = Visibility.Visible;
                    _nextPagePanel.Opacity = (_totalPages > 1) ? 1.0 : 0.42;
                }
                if (_pageIndicatorText != null)
                {
                    _pageIndicatorText.Text = string.Format("{0}/{1}", _currentPage + 1, _totalPages);
                }
            }
            else
            {
                _prevBtnCol.Width = new GridLength(0);
                _nextBtnCol.Width = new GridLength(0);
                if (_prevPageBtn != null) _prevPageBtn.Visibility = Visibility.Collapsed;
                if (_nextPagePanel != null) _nextPagePanel.Visibility = Visibility.Collapsed;
            }
        }

        public void GoToNextPage()
        {
            if (!IsPagedMode) return;
            RecalcPagination();
            if (_totalPages <= 1) return;
            _currentPage = (_currentPage + 1) % _totalPages;
            _pageSlideOffset = 68.0;
            _pageFadeProgress = 0.0;
            UpdatePageControlsUI();
            LayoutSlots();
        }

        public void GoToPrevPage()
        {
            if (!IsPagedMode) return;
            RecalcPagination();
            if (_totalPages <= 1) return;
            _currentPage = (_currentPage - 1 + _totalPages) % _totalPages;
            _pageSlideOffset = -68.0;
            _pageFadeProgress = 0.0;
            UpdatePageControlsUI();
            LayoutSlots();
        }

        public void OpenOrderManager()
        {
            OrderManagerWindow dlg = new OrderManagerWindow(
                _dockCfg.Items,
                delegate
                {
                    AppDataStore.Save(_config);
                    RebuildTrackPreservingScroll();
                },
                delegate(DockItemConfig item)
                {
                    if (item.RemovedFromDesktop)
                    {
                        AppDataStore.RestoreShortcutToDesktop(item);
                        DesktopIconPositioner.RestorePositionsOnDesktop(new List<DockItemConfig> { item });
                    }
                    if (!_dockCfg.ExcludedShortcutNames.Contains(item.Name))
                    {
                        _dockCfg.ExcludedShortcutNames.Add(item.Name);
                    }
                    _dockCfg.Items.Remove(item);
                    AppDataStore.Save(_config);
                    RebuildTrackPreservingScroll();
                });
            _isModalDialogOpen = true;
            try
            {
                dlg.ShowDialog();
            }
            finally
            {
                _isModalDialogOpen = false;
            }
        }

        public void ReloadDockItems()
        {
            _iconCache.Clear();
            _reflectionCache.Clear();
            Height = CurrentDockHeight;
            RebuildTrack();
        }

        private void RebuildTrackPreservingScroll()
        {
            double prevOffset = _scrollOffset;
            RebuildTrack();
            if (_totalTrackWidth > 0)
            {
                if (_dockCfg.LoopScrolling)
                {
                    _scrollOffset = ((prevOffset % _totalTrackWidth) + _totalTrackWidth) % _totalTrackWidth;
                }
                else
                {
                    double viewW = _conveyorHost.ActualWidth;
                    if (viewW <= 0) viewW = Math.Max(300.0, Width - 32.0);
                    double maxScroll = Math.Max(0.0, _totalTrackWidth - viewW);
                    _scrollOffset = Math.Max(0.0, Math.Min(maxScroll, prevOffset));
                }
                LayoutSlots();
            }
        }

        private BitmapSource GetCachedReflection(string path, string quality)
        {
            string key = path + "|" + (quality ?? "medium");
            BitmapSource cached;
            if (_reflectionCache.TryGetValue(key, out cached)) return cached;
            BitmapSource icon = GetCachedIcon(path);
            BitmapSource refl = NativeMethods.BuildWaterReflectionBitmap(icon, quality);
            _reflectionCache[key] = refl;
            return refl;
        }

        public void ApplyReflectionSettings(bool enabled, string quality)
        {
            _dockCfg.WaterReflection = enabled;
            if (!string.IsNullOrEmpty(quality)) _dockCfg.ReflectionQuality = quality;
            AppDataStore.Save(_config);
            Height = CurrentDockHeight;
            RebuildTrack();
            ApplyTheme();
        }

        private void RebuildTrack()
        {
            _trackCanvas.Children.Clear();
            _slots.Clear();
            _scrollOffset = 0;
            Height = CurrentDockHeight;
            RecalcPagination();

            if (_dockCfg.Items == null || _dockCfg.Items.Count == 0)
            {
                _emptyHint.Visibility = Visibility.Visible;
                _totalTrackWidth = 0;
                return;
            }

            _emptyHint.Visibility = Visibility.Collapsed;

            double viewportW = Math.Max(300.0, Width - 32.0);
            int baseCount = _dockCfg.Items.Count;
            int repeatCount = 1;
            if (_dockCfg.LoopScrolling)
            {
                while (baseCount * repeatCount * SlotPitch < viewportW + SlotPitch * 2)
                {
                    repeatCount++;
                }
            }

            int totalSlots = baseCount * repeatCount;
            _totalTrackWidth = totalSlots * SlotPitch;

            ResolvedGlassStyle curStyle = ThemeEngine.Resolve(ActiveTheme, FollowsFestival);
            for (int i = 0; i < totalSlots; i++)
            {
                DockItemConfig item = _dockCfg.Items[i % baseCount];
                ConveyorSlot slot = CreateSlotVisual(item, i, i * SlotPitch, curStyle.PrimaryTextBrush);
                _slots.Add(slot);
                _trackCanvas.Children.Add(slot.Root);
            }

            LayoutSlots();
        }

        private ConveyorSlot CreateSlotVisual(DockItemConfig item, int slotIndex, double baseX, MediaBrush labelBrush)
        {
            ConveyorSlot slot = new ConveyorSlot { SlotIndex = slotIndex, Item = item, BaseX = baseX };
            bool showRefl = _dockCfg.WaterReflection;
            string quality = _dockCfg.ReflectionQuality ?? "medium";
            double slotH = CurrentDockHeight - 10;

            Border root = new Border
            {
                Width = SlotPitch - 6,
                Height = slotH,
                Background = MediaBrushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = L.F("dock_icon_tip", item.Name)
            };

            TranslateTransform translate = new TranslateTransform(baseX, 4);
            root.RenderTransform = translate;

            Grid inner = new Grid();
            Border highlight = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(1, 2, 1, 2)
            };
            inner.Children.Add(highlight);

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            MediaImage img = new MediaImage
            {
                Width = 40,
                Height = 40,
                Margin = showRefl ? new Thickness(0, 3, 0, 0) : new Thickness(0, 4, 0, 3),
                Source = GetCachedIcon(item.Path),
                RenderTransformOrigin = new MediaPoint(0.5, 0.5)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            ScaleTransform scale = new ScaleTransform(1.0, 1.0);
            img.RenderTransform = scale;
            sp.Children.Add(img);

            if (showRefl)
            {
                BitmapSource reflBmp = GetCachedReflection(item.Path, quality);
                if (reflBmp != null)
                {
                    Grid reflBox = new Grid
                    {
                        Width = 44,
                        Height = ReflectionVisualHeight,
                        Margin = new Thickness(0, -1, 0, 1),
                        ClipToBounds = true,
                        IsHitTestVisible = false
                    };

                    // Subtle glassy waterline shimmer
                    LinearGradientBrush lineBrush = new LinearGradientBrush
                    {
                        StartPoint = new MediaPoint(0, 0.5),
                        EndPoint = new MediaPoint(1, 0.5)
                    };
                    lineBrush.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 0.0));
                    lineBrush.GradientStops.Add(new GradientStop(MediaColor.FromArgb(95, 255, 255, 255), 0.5));
                    lineBrush.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 1.0));
                    Border waterLine = new Border
                    {
                        Height = 1,
                        Width = 34,
                        VerticalAlignment = VerticalAlignment.Top,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Background = lineBrush
                    };
                    reflBox.Children.Add(waterLine);

                    if (string.Equals(quality, "high", StringComparison.OrdinalIgnoreCase))
                    {
                        // High quality: 5 horizontal ripple slices animated independently at 60fps
                        int sliceCount = 5;
                        StackPanel slicesPanel = new StackPanel
                        {
                            Orientation = Orientation.Vertical,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Top
                        };
                        TranslateTransform[] sliceTfs = new TranslateTransform[sliceCount];
                        int pxW = reflBmp.PixelWidth;
                        int pxH = reflBmp.PixelHeight;
                        double sliceDisplayH = ReflectionVisualHeight / sliceCount;

                        for (int sIdx = 0; sIdx < sliceCount; sIdx++)
                        {
                            int y0 = (int)Math.Floor((double)sIdx * pxH / sliceCount);
                            int y1 = (int)Math.Floor((double)(sIdx + 1) * pxH / sliceCount);
                            int sh = Math.Max(1, y1 - y0);
                            if (y0 + sh > pxH) sh = pxH - y0;
                            if (sh <= 0) continue;

                            CroppedBitmap sliceBmp = new CroppedBitmap(reflBmp, new Int32Rect(0, y0, pxW, sh));
                            sliceBmp.Freeze();

                            TranslateTransform tf = new TranslateTransform(0, 0);
                            sliceTfs[sIdx] = tf;

                            MediaImage sliceImg = new MediaImage
                            {
                                Width = 40,
                                Height = sliceDisplayH,
                                Stretch = Stretch.Fill,
                                Source = sliceBmp,
                                RenderTransform = tf
                            };
                            RenderOptions.SetBitmapScalingMode(sliceImg, BitmapScalingMode.HighQuality);
                            slicesPanel.Children.Add(sliceImg);
                        }

                        slot.RippleSliceTransforms = sliceTfs;
                        reflBox.Children.Add(slicesPanel);
                    }
                    else
                    {
                        // Low (static) or Medium (gentle wave)
                        MediaImage reflImg = new MediaImage
                        {
                            Width = 40,
                            Height = ReflectionVisualHeight,
                            Stretch = Stretch.Fill,
                            Source = reflBmp,
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Top
                        };
                        bool isLow = string.Equals(quality, "low", StringComparison.OrdinalIgnoreCase);
                        RenderOptions.SetBitmapScalingMode(reflImg, isLow ? BitmapScalingMode.LowQuality : BitmapScalingMode.HighQuality);

                        if (!isLow)
                        {
                            TranslateTransform waveTf = new TranslateTransform(0, 0);
                            reflImg.RenderTransform = waveTf;
                            slot.MediumWaveTransform = waveTf;
                        }
                        reflBox.Children.Add(reflImg);
                    }

                    slot.ReflectionHost = reflBox;
                    sp.Children.Add(reflBox);
                }
            }

            TextBlock lbl = new TextBlock
            {
                Text = item.Name,
                FontSize = 11.2,
                FontWeight = FontWeights.Medium,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = labelBrush,
                Effect = ThemeEngine.Resolve(ActiveTheme, FollowsFestival).TextShadowEffect,
                MaxWidth = SlotPitch - 10,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            sp.Children.Add(lbl);

            inner.Children.Add(sp);
            root.Child = inner;

            slot.Root = root;
            slot.Translate = translate;
            slot.IconScale = scale;
            slot.HighlightBg = highlight;
            slot.Label = lbl;

            root.MouseEnter += delegate
            {
                AnimateScale(scale, 1.18, 150);
                highlight.Background = new SolidColorBrush(MediaColor.FromArgb(88, 255, 255, 255));
                highlight.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(145, 255, 255, 255));
            };

            root.MouseLeave += delegate
            {
                AnimateScale(scale, 1.0, 180);
                highlight.Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                highlight.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
            };

            root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                if (Keyboard.Modifiers == ModifierKeys.Alt && !_dockCfg.Locked)
                {
                    StartWindowDrag();
                    ev.Handled = true;
                    return;
                }
                AnimateScale(scale, 0.92, 70);
                _reorderSlot = slot;
                _reorderStartWinX = ev.GetPosition(this).X;
                _reorderOrigSlotX = slot.Translate.X;
                _isReorderingIcon = false;
                root.CaptureMouse();
                ev.Handled = true;
            };

            root.MouseMove += delegate(object s, MouseEventArgs ev)
            {
                if (_reorderSlot == slot && ev.LeftButton == MouseButtonState.Pressed && root.IsMouseCaptured)
                {
                    double curX = ev.GetPosition(this).X;
                    double dx = curX - _reorderStartWinX;
                    if (!_isReorderingIcon && Math.Abs(dx) > 9.0 && _dockCfg.Items.Count > 1)
                    {
                        _isReorderingIcon = true;
                        Panel.SetZIndex(root, 100);
                        AnimateScale(scale, 1.12, 100);
                        highlight.Background = new SolidColorBrush(MediaColor.FromArgb(135, 255, 255, 255));
                        highlight.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(220, 255, 255, 255));
                    }

                    if (_isReorderingIcon)
                    {
                        double newX = _reorderOrigSlotX + dx;
                        slot.Translate.X = newX;

                        // Check if dragged past a neighbor's center and swap order live!
                        int curItemIdx = _dockCfg.Items.IndexOf(slot.Item);
                        if (curItemIdx >= 0)
                        {
                            double shiftSlots = Math.Round(dx / SlotPitch);
                            if (Math.Abs(shiftSlots) >= 1.0)
                            {
                                int step = shiftSlots > 0 ? 1 : -1;
                                int nextIdx = curItemIdx + step;
                                if (_dockCfg.LoopScrolling)
                                {
                                    nextIdx = ((nextIdx % _dockCfg.Items.Count) + _dockCfg.Items.Count) % _dockCfg.Items.Count;
                                }
                                else if (IsPagedMode)
                                {
                                    int pStart = _currentPage * _itemsPerPage;
                                    int pEnd = Math.Min(_dockCfg.Items.Count - 1, pStart + _itemsPerPage - 1);
                                    if (nextIdx < pStart || nextIdx > pEnd) nextIdx = curItemIdx;
                                }
                                if (nextIdx >= 0 && nextIdx < _dockCfg.Items.Count && nextIdx != curItemIdx)
                                {
                                    DockItemConfig moving = _dockCfg.Items[curItemIdx];
                                    _dockCfg.Items.RemoveAt(curItemIdx);
                                    _dockCfg.Items.Insert(nextIdx, moving);

                                    // Update anchor smoothly so continued dragging feels natural
                                    _reorderStartWinX += step * SlotPitch;
                                    _reorderOrigSlotX += step * SlotPitch;

                                    // Update BaseX of matching slots visually on the fly
                                    SyncSlotsOrderDuringDrag(slot);
                                }
                            }
                        }
                        ev.Handled = true;
                    }
                }
            };

            root.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                bool wasCaptured = root.IsMouseCaptured;
                bool wasReordering = _isReorderingIcon && _reorderSlot == slot;
                if (wasCaptured) root.ReleaseMouseCapture();
                _reorderSlot = null;
                _isReorderingIcon = false;
                Panel.SetZIndex(root, 0);
                AnimateScale(scale, 1.18, 120);

                if (wasReordering)
                {
                    AppDataStore.Save(_config);
                    RebuildTrackPreservingScroll();
                }
                else if (wasCaptured)
                {
                    LaunchItem(item);
                }
                ev.Handled = true;
            };

            root.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                ShowContextMenu(item);
            };

            return slot;
        }

        private void AnimateScale(ScaleTransform transform, double target, int durationMs)
        {
            CubicEase ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            DoubleAnimation ax = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = ease };
            DoubleAnimation ay = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = ease };
            transform.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }

        private void SyncSlotsOrderDuringDrag(ConveyorSlot draggedSlot)
        {
            // Reassign BaseX according to updated _dockCfg.Items order so neighbors glide aside immediately
            int baseCount = _dockCfg.Items.Count;
            if (baseCount <= 0) return;

            for (int i = 0; i < _slots.Count; i++)
            {
                ConveyorSlot s = _slots[i];
                int itemIdx = _dockCfg.Items.IndexOf(s.Item);
                if (itemIdx < 0) continue;
                int copyBlock = s.SlotIndex / baseCount;
                s.BaseX = (copyBlock * baseCount + itemIdx) * SlotPitch;
            }
            LayoutSlots();
        }

        private void OnCompositionRendering(object sender, EventArgs e)
        {
            if (!IsVisible && !_drawerAnimating) return;

            double now = _stopwatch.Elapsed.TotalSeconds;
            double dt = now - _lastFrameTime;
            _lastFrameTime = now;
            if (dt <= 0) return;
            if (dt > 0.05) dt = 0.05;

            if (_drawerAnimating)
            {
                _drawerSlideProgress += (_drawerSlideTarget - _drawerSlideProgress) * (1.0 - Math.Exp(-19.0 * dt));
                if (Math.Abs(_drawerSlideTarget - _drawerSlideProgress) < 0.008)
                {
                    _drawerSlideProgress = _drawerSlideTarget;
                    _drawerAnimating = false;
                }

                Rect wa = SystemParameters.WorkArea;
                double collapsedTop = wa.Top - Height;
                double expandedTop = GetDrawerExpandedTop(wa);
                Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);
                Top = collapsedTop + (expandedTop - collapsedTop) * _drawerSlideProgress;
                Opacity = Math.Max(0.0, Math.Min(1.0, _drawerSlideProgress * 1.45));

                if (!_drawerAnimating && _drawerSlideTarget <= 0.001)
                {
                    _drawerExpanded = false;
                    _openedByFileDrag = false;
                    Hide();
                    if (_frameDecor != null) _frameDecor.HideDecor();
                }
                else if (_frameDecor != null)
                {
                    _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
                }
            }

            if (!IsVisible) return;

            if (_festivalLayer != null && _festivalLayer.IsActive)
            {
                _festivalLayer.Tick(dt, now);
            }
            if (_frameDecor != null && _frameDecor.IsVisible)
            {
                _frameDecor.Tick(dt, now);
            }

            if (_totalTrackWidth <= 0 || _slots.Count == 0) return;

            if (_dockCfg.LoopScrolling)
            {
                bool shouldPause = _dockCfg.Paused || _isMouseOverDock || _isContextMenuOpen || _isReorderingIcon;
                double targetSpeed = shouldPause ? 0.0 : (_dockCfg.Speed * _dockCfg.Direction);

                double dampRate = shouldPause ? 26.0 : 10.0;
                _currentSpeed += (targetSpeed - _currentSpeed) * (1.0 - Math.Exp(-dampRate * dt));

                if (Math.Abs(_wheelBoost) > 0.2)
                {
                    _scrollOffset += _wheelBoost * dt;
                    _wheelBoost *= Math.Exp(-8.5 * dt);
                }
                else
                {
                    _wheelBoost = 0;
                }

                if (Math.Abs(_currentSpeed) > 0.05 || Math.Abs(_wheelBoost) > 0.05)
                {
                    _scrollOffset += _currentSpeed * dt;
                    _scrollOffset = ((_scrollOffset % _totalTrackWidth) + _totalTrackWidth) % _totalTrackWidth;
                    LayoutSlots();
                }
            }
            else if (IsPagedMode)
            {
                // Cyclic paged mode: smooth slide & fade transition between pages
                _currentSpeed = 0;
                _wheelBoost = 0;
                if (Math.Abs(_pageSlideOffset) > 0.25 || _pageFadeProgress < 0.999)
                {
                    _pageSlideOffset *= Math.Exp(-18.0 * dt);
                    if (Math.Abs(_pageSlideOffset) <= 0.25) _pageSlideOffset = 0.0;
                    _pageFadeProgress = Math.Min(1.0, _pageFadeProgress + dt * 6.8);
                    LayoutSlots();
                }
            }
            else
            {
                // Static non-looping mode: completely still, smooth mouse-wheel horizontal scroll clamped to [0, maxScroll]
                _currentSpeed = 0;
                if (Math.Abs(_wheelBoost) > 0.2)
                {
                    double viewW = _conveyorHost.ActualWidth;
                    if (viewW <= 0) viewW = Math.Max(300.0, Width - 32.0);
                    double maxScroll = Math.Max(0.0, _totalTrackWidth - viewW);

                    _scrollOffset += _wheelBoost * dt;
                    if (_scrollOffset < 0.0) { _scrollOffset = 0.0; _wheelBoost = 0; }
                    else if (_scrollOffset > maxScroll) { _scrollOffset = maxScroll; _wheelBoost = 0; }
                    else { _wheelBoost *= Math.Exp(-9.5 * dt); }

                    LayoutSlots();
                }
                else
                {
                    _wheelBoost = 0;
                }
            }

            // Animate water reflections according to quality preset (zero cost when disabled or Low)
            if (_dockCfg.WaterReflection)
            {
                string quality = _dockCfg.ReflectionQuality ?? "medium";
                if (string.Equals(quality, "high", StringComparison.OrdinalIgnoreCase))
                {
                    for (int i = 0; i < _slots.Count; i++)
                    {
                        ConveyorSlot slot = _slots[i];
                        if (slot.Root.Opacity <= 0.02 || slot.RippleSliceTransforms == null) continue;
                        double phaseBase = now * 3.1 + slot.SlotIndex * 0.72;
                        for (int s = 0; s < slot.RippleSliceTransforms.Length; s++)
                        {
                            TranslateTransform tf = slot.RippleSliceTransforms[s];
                            if (tf == null) continue;
                            double amp = 0.35 + s * 0.44;
                            tf.X = Math.Sin(phaseBase + s * 1.15) * amp;
                        }
                    }
                }
                else if (string.Equals(quality, "medium", StringComparison.OrdinalIgnoreCase))
                {
                    // Throttled ~20fps gentle water shimmer to keep CPU usage minimal
                    if (now - _lastMediumWaveUpdate >= 0.05)
                    {
                        _lastMediumWaveUpdate = now;
                        for (int i = 0; i < _slots.Count; i++)
                        {
                            ConveyorSlot slot = _slots[i];
                            if (slot.Root.Opacity <= 0.02 || slot.MediumWaveTransform == null) continue;
                            double wave = Math.Sin(now * 2.1 + slot.SlotIndex * 0.85);
                            slot.MediumWaveTransform.X = wave * 1.05;
                            if (slot.ReflectionHost != null)
                            {
                                slot.ReflectionHost.Opacity = 0.88 + 0.12 * wave;
                            }
                        }
                    }
                }
            }
        }

        private void LayoutSlots()
        {
            double trackW = _totalTrackWidth;
            if (trackW <= 0) return;

            double viewW = _conveyorHost.ActualWidth;
            if (viewW <= 0) viewW = Math.Max(300.0, Width - 32.0);
            double fadeZone = 44.0;
            double slotCenterOffset = (SlotPitch - 6.0) * 0.5;

            if (_dockCfg.LoopScrolling)
            {
                for (int i = 0; i < _slots.Count; i++)
                {
                    ConveyorSlot slot = _slots[i];
                    slot.Root.Visibility = Visibility.Visible;
                    slot.Root.IsHitTestVisible = true;
                    if (_isReorderingIcon && slot == _reorderSlot)
                    {
                        slot.Root.Opacity = 0.92;
                        continue;
                    }
                    double rawX = slot.BaseX - _scrollOffset;
                    double wrappedX = ((rawX % trackW) + trackW) % trackW;
                    if (wrappedX > trackW - SlotPitch) wrappedX -= trackW;
                    slot.Translate.X = wrappedX;

                    double center = wrappedX + slotCenterOffset;
                    double op = 1.0;
                    if (center < fadeZone) op = center / fadeZone;
                    else if (center > viewW - fadeZone) op = (viewW - center) / fadeZone;
                    if (op < 0.0) op = 0.0;
                    if (op > 1.0) op = 1.0;
                    slot.Root.Opacity = op;
                }
            }
            else if (IsPagedMode)
            {
                RecalcPagination();
                double pageViewW = GetExpectedViewportWidth();
                int startIdx = _currentPage * _itemsPerPage;
                int endIdx = Math.Min(_dockCfg.Items.Count, startIdx + _itemsPerPage);
                int countOnPage = Math.Max(0, endIdx - startIdx);
                double pageContentW = countOnPage * SlotPitch;
                double centerPad = Math.Max(0.0, (pageViewW - pageContentW) * 0.5);
                double pageOpacity = 0.35 + 0.65 * _pageFadeProgress;

                for (int i = 0; i < _slots.Count; i++)
                {
                    ConveyorSlot slot = _slots[i];
                    if (_isReorderingIcon && slot == _reorderSlot)
                    {
                        slot.Root.Visibility = Visibility.Visible;
                        slot.Root.IsHitTestVisible = true;
                        slot.Root.Opacity = 0.92;
                        continue;
                    }

                    int itemIdx = _dockCfg.Items.IndexOf(slot.Item);
                    if (itemIdx < 0) itemIdx = i;

                    if (itemIdx >= startIdx && itemIdx < endIdx)
                    {
                        int posInPage = itemIdx - startIdx;
                        slot.Translate.X = centerPad + posInPage * SlotPitch + _pageSlideOffset;
                        slot.Root.Visibility = Visibility.Visible;
                        slot.Root.IsHitTestVisible = true;
                        slot.Root.Opacity = pageOpacity;
                    }
                    else
                    {
                        slot.Root.Visibility = Visibility.Collapsed;
                        slot.Root.IsHitTestVisible = false;
                        slot.Root.Opacity = 0.0;
                    }
                }
            }
            else
            {
                double maxScroll = Math.Max(0.0, trackW - viewW);
                if (_scrollOffset < 0.0) _scrollOffset = 0.0;
                if (_scrollOffset > maxScroll) _scrollOffset = maxScroll;

                double centerPad = (maxScroll <= 0.5) ? (viewW - trackW) * 0.5 : 0.0;
                bool canScrollLeft = _scrollOffset > 2.0;
                bool canScrollRight = _scrollOffset < maxScroll - 2.0;

                for (int i = 0; i < _slots.Count; i++)
                {
                    ConveyorSlot slot = _slots[i];
                    slot.Root.Visibility = Visibility.Visible;
                    slot.Root.IsHitTestVisible = true;
                    if (_isReorderingIcon && slot == _reorderSlot)
                    {
                        slot.Root.Opacity = 0.92;
                        continue;
                    }
                    double x = centerPad + slot.BaseX - _scrollOffset;
                    slot.Translate.X = x;

                    double center = x + slotCenterOffset;
                    double op = 1.0;
                    if (canScrollLeft && center < fadeZone) op = center / fadeZone;
                    else if (canScrollRight && center > viewW - fadeZone) op = (viewW - center) / fadeZone;
                    if (x + SlotPitch < 0 || x > viewW) op = 0.0;
                    if (op < 0.0) op = 0.0;
                    if (op > 1.0) op = 1.0;
                    slot.Root.Opacity = op;
                }
            }
        }

        private void LaunchItem(DockItemConfig item)
        {
            if (item == null || string.IsNullOrEmpty(item.Path)) return;

            DateTime now = DateTime.UtcNow;
            if (string.Equals(_lastLaunchPath, item.Path, StringComparison.OrdinalIgnoreCase) &&
                (now - _lastLaunchTime).TotalMilliseconds < 450)
            {
                return;
            }
            _lastLaunchTime = now;
            _lastLaunchPath = item.Path;

            try
            {
                if (!File.Exists(item.Path) && !Directory.Exists(item.Path))
                {
                    MessageBox.Show("找不到目标文件：\n" + item.Path + "\n\n可右键移除该图标后重新拖入。", "快捷方式已失效", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                ProcessStartInfo psi = new ProcessStartInfo { FileName = item.Path, UseShellExecute = true };
                string dir = Path.GetDirectoryName(item.Path);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) psi.WorkingDirectory = dir;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开 " + item.Name + "：\n" + ex.Message, "启动提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnDockMouseEnter(object sender, MouseEventArgs e) { _isMouseOverDock = true; }
        private void OnDockMouseLeave(object sender, MouseEventArgs e) { _isMouseOverDock = false; }

        private void OnDockMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (IsPagedMode)
            {
                double now = _stopwatch.Elapsed.TotalSeconds;
                if (now - _lastWheelPageTime >= 0.14)
                {
                    _lastWheelPageTime = now;
                    if (e.Delta < 0) GoToNextPage();
                    else if (e.Delta > 0) GoToPrevPage();
                }
                e.Handled = true;
                return;
            }
            _wheelBoost += (e.Delta > 0 ? -420.0 : 420.0);
            e.Handled = true;
        }

        private void OnGripMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && !_dockCfg.Locked && !_dockCfg.DrawerMode)
            {
                StartWindowDrag();
                e.Handled = true;
            }
        }

        private void OnBackgroundMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed && !_dockCfg.Locked && !_dockCfg.DrawerMode)
            {
                StartWindowDrag();
                e.Handled = true;
            }
        }

        private void StartWindowDrag()
        {
            try
            {
                DragMove();
                _dockCfg.Left = Left;
                _dockCfg.Top = Top;
                AppDataStore.Save(_config);
                if (_dockCfg.PinToDesktop) ApplyPinMode();
                SyncFrameDecor();
            }
            catch
            {
            }
        }

        private void OnDockLocationChanged(object sender, EventArgs e)
        {
            if (IsLoaded && !_dockCfg.DrawerMode)
            {
                _dockCfg.Left = Left;
                _dockCfg.Top = Top;
            }
            if (_frameDecor != null)
            {
                _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
            }
        }

        private void OnDockDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                _dropOverlay.Visibility = Visibility.Visible;
            }
            else e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        private void OnDockDragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void OnDockDragLeave(object sender, DragEventArgs e)
        {
            _dropOverlay.Visibility = Visibility.Collapsed;
        }

        private void OnDockDrop(object sender, DragEventArgs e)
        {
            _dropOverlay.Visibility = Visibility.Collapsed;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;

            bool addedAny = false;
            for (int i = 0; i < files.Length; i++)
            {
                string f = files[i];
                if (string.IsNullOrEmpty(f)) continue;
                string managedPath = AppDataStore.ImportIfShortcut(f);
                bool exists = false;
                for (int j = 0; j < _dockCfg.Items.Count; j++)
                {
                    if (string.Equals(_dockCfg.Items[j].Path, managedPath, StringComparison.OrdinalIgnoreCase))
                    {
                        exists = true;
                        break;
                    }
                }
                if (exists) continue;

                _dockCfg.Items.Add(new DockItemConfig { Path = managedPath, Name = AppDataStore.CleanDisplayName(f) });
                addedAny = true;
            }

            if (addedAny)
            {
                AppDataStore.Save(_config);
                RebuildTrack();
            }
            _openedByFileDrag = false;
            e.Handled = true;
        }

        private void OnDockRightClick(object sender, MouseButtonEventArgs e)
        {
            ShowContextMenu(null);
            e.Handled = true;
        }

        private void ShowContextMenu(DockItemConfig targetItem)
        {
            ContextMenu menu = new ContextMenu();
            menu.Closed += delegate { _isContextMenuOpen = false; };
            _isContextMenuOpen = true;

            if (targetItem != null)
            {
                MenuItem openItem = new MenuItem { Header = L.F("menu_open_item", targetItem.Name) };
                openItem.Click += delegate { LaunchItem(targetItem); };
                menu.Items.Add(openItem);

                MenuItem restoreOneItem = new MenuItem { Header = L.F("menu_restore_one", targetItem.Name) };
                restoreOneItem.Click += delegate
                {
                    if (AppDataStore.RestoreShortcutToDesktop(targetItem))
                    {
                        AppDataStore.Save(_config);
                        DesktopIconPositioner.RestorePositionsOnDesktop(new List<DockItemConfig> { targetItem });
                    }
                };
                menu.Items.Add(restoreOneItem);

                MenuItem removeItem = new MenuItem { Header = L.F("menu_remove_one", targetItem.Name) };
                removeItem.Click += delegate
                {
                    if (targetItem.RemovedFromDesktop)
                    {
                        AppDataStore.RestoreShortcutToDesktop(targetItem);
                        DesktopIconPositioner.RestorePositionsOnDesktop(new List<DockItemConfig> { targetItem });
                    }
                    if (!_dockCfg.ExcludedShortcutNames.Contains(targetItem.Name))
                    {
                        _dockCfg.ExcludedShortcutNames.Add(targetItem.Name);
                    }
                    _dockCfg.Items.Remove(targetItem);
                    AppDataStore.Save(_config);
                    RebuildTrackPreservingScroll();
                };
                menu.Items.Add(removeItem);
                menu.Items.Add(new Separator());
            }

            // Multi-conveyor management submenu
            MenuItem manageDockMenu = new MenuItem { Header = L.F("dock_manage_menu", _dockCfg.Name ?? "默认传送带") };
            MenuItem newDockMi = new MenuItem { Header = L.T("dock_new") };
            newDockMi.Click += delegate { _host.PromptCreateNewConveyor(); };
            MenuItem renameDockMi = new MenuItem { Header = L.T("dock_rename") };
            renameDockMi.Click += delegate { _host.PromptRenameConveyor(this); };
            MenuItem badgeMi = new MenuItem { Header = L.T("dock_show_name_badge"), IsCheckable = true, IsChecked = _dockCfg.ShowNameBadge };
            badgeMi.Click += delegate { SetShowNameBadge(!_dockCfg.ShowNameBadge); _host.NotifySettingsChanged(); };
            MenuItem customStyleMi = new MenuItem { Header = L.T("dock_use_custom_style"), IsCheckable = true, IsChecked = _dockCfg.UseCustomStyle };
            customStyleMi.Click += delegate { _host.ToggleConveyorCustomStyle(this, !_dockCfg.UseCustomStyle); };
            MenuItem delDockMi = new MenuItem { Header = L.T("dock_delete"), IsEnabled = (_config.Docks != null && _config.Docks.Count > 1) };
            delDockMi.Click += delegate { _host.DeleteConveyor(this, true); };
            manageDockMenu.Items.Add(newDockMi);
            manageDockMenu.Items.Add(renameDockMi);
            manageDockMenu.Items.Add(new Separator());
            manageDockMenu.Items.Add(badgeMi);
            manageDockMenu.Items.Add(customStyleMi);
            manageDockMenu.Items.Add(new Separator());
            manageDockMenu.Items.Add(delDockMi);
            menu.Items.Add(manageDockMenu);
            menu.Items.Add(new Separator());

            // Scroll mode (Looping conveyor vs Static wheel scroll vs Cyclic paged mode)
            MenuItem modeMenu = new MenuItem { Header = L.T("menu_scroll_mode") };
            MenuItem modeLoop = new MenuItem { Header = L.T("mode_loop"), IsCheckable = true, IsChecked = _dockCfg.LoopScrolling };
            modeLoop.Click += delegate { SetScrollMode(true, false); };
            MenuItem modeStatic = new MenuItem { Header = L.T("mode_static"), IsCheckable = true, IsChecked = !_dockCfg.LoopScrolling && !_dockCfg.StaticPagedMode };
            modeStatic.Click += delegate { SetScrollMode(false, false); };
            MenuItem modePaged = new MenuItem { Header = L.T("mode_paged"), IsCheckable = true, IsChecked = !_dockCfg.LoopScrolling && _dockCfg.StaticPagedMode };
            modePaged.Click += delegate { SetScrollMode(false, true); };
            modeMenu.Items.Add(modeLoop);
            modeMenu.Items.Add(modeStatic);
            modeMenu.Items.Add(modePaged);
            menu.Items.Add(modeMenu);

            if (_dockCfg.LoopScrolling)
            {
                MenuItem pauseItem = new MenuItem { Header = _dockCfg.Paused ? L.T("menu_resume") : L.T("menu_pause") };
                pauseItem.Click += delegate { _dockCfg.Paused = !_dockCfg.Paused; AppDataStore.Save(_config); };
                menu.Items.Add(pauseItem);

                MenuItem speedMenu = new MenuItem { Header = L.T("menu_speed") };
                AddSpeedChoice(speedMenu, L.T("menu_speed_slow"), 22.0);
                AddSpeedChoice(speedMenu, L.T("menu_speed_med"), 48.0);
                AddSpeedChoice(speedMenu, L.T("menu_speed_fast"), 85.0);
                AddSpeedChoice(speedMenu, L.T("menu_speed_turbo"), 140.0);
                menu.Items.Add(speedMenu);

                MenuItem dirMenu = new MenuItem { Header = L.T("menu_direction") };
                MenuItem dirLeft = new MenuItem { Header = L.T("menu_dir_left"), IsCheckable = true, IsChecked = (_dockCfg.Direction == 1) };
                dirLeft.Click += delegate { _dockCfg.Direction = 1; AppDataStore.Save(_config); };
                MenuItem dirRight = new MenuItem { Header = L.T("menu_dir_right"), IsCheckable = true, IsChecked = (_dockCfg.Direction == -1) };
                dirRight.Click += delegate { _dockCfg.Direction = -1; AppDataStore.Save(_config); };
                dirMenu.Items.Add(dirLeft);
                dirMenu.Items.Add(dirRight);
                menu.Items.Add(dirMenu);
            }

            MenuItem orderMenu = new MenuItem { Header = L.T("menu_manage_order") };
            orderMenu.Click += delegate { OpenOrderManager(); };
            menu.Items.Add(orderMenu);

            MenuItem displayMenu = new MenuItem { Header = L.T("dock_display_menu") };
            MenuItem modeNormal = new MenuItem { Header = L.T("dock_mode_normal"), IsCheckable = true, IsChecked = !_dockCfg.DrawerMode };
            modeNormal.Click += delegate { SetDrawerMode(false, false); };
            MenuItem modeDrawer = new MenuItem { Header = L.T("dock_mode_drawer"), IsCheckable = true, IsChecked = _dockCfg.DrawerMode };
            modeDrawer.Click += delegate { SetDrawerMode(true, true); };
            displayMenu.Items.Add(modeNormal);
            displayMenu.Items.Add(modeDrawer);
            menu.Items.Add(displayMenu);

            menu.Items.Add(new Separator());

            MenuItem colorMenu = new MenuItem { Header = L.T("menu_color") };
            MenuItem frostMenu = new MenuItem { Header = L.T("menu_frost") };
            MenuItem borderMenu = new MenuItem { Header = L.T("menu_border") };
            bool effectiveSyncAll = !_dockCfg.UseCustomStyle && _config.GlobalTheme.SyncAll;
            ThemeEngine.PopulateWpfThemeMenus(
                colorMenu, frostMenu, ActiveTheme, effectiveSyncAll, _config.GlobalTheme.SyncTaskbar,
                delegate(ThemeSettings next, bool syncAll, bool syncTb)
                {
                    _host.UpdateDockTheme(this, next, syncAll, syncTb);
                },
                delegate
                {
                    _host.OpenLiveCustomColorPickerForDock(this);
                },
                delegate
                {
                    _host.OpenCustomOpacitySliderDialogForDock(this);
                });
            ThemeEngine.PopulateWpfBorderMenu(
                borderMenu, ActiveTheme, effectiveSyncAll, _config.GlobalTheme.SyncTaskbar,
                delegate(ThemeSettings next, bool syncAll, bool syncTb)
                {
                    _host.UpdateDockTheme(this, next, syncAll, syncTb);
                },
                delegate
                {
                    _host.OpenLiveCustomBorderPickerForDock(this);
                },
                delegate
                {
                    _host.OpenCustomFeatherSliderDialogForDock(this);
                });
            menu.Items.Add(colorMenu);
            menu.Items.Add(frostMenu);
            menu.Items.Add(borderMenu);

            MenuItem festMenu = new MenuItem { Header = L.T("menu_festival") };
            FestivalEngine.PopulateWpfFestivalMenu(festMenu, _config.Festival, delegate(bool en, string mode)
            {
                _host.UpdateFestivalSettings(en, mode);
            });
            menu.Items.Add(festMenu);

            MenuItem widthMenu = new MenuItem { Header = L.T("menu_width") };
            AddWidthChoice(widthMenu, L.T("menu_width_s"), 580);
            AddWidthChoice(widthMenu, L.T("menu_width_m"), 820);
            AddWidthChoice(widthMenu, L.T("menu_width_l"), 1040);
            AddWidthChoice(widthMenu, L.T("menu_width_xl"), 1280);
            menu.Items.Add(widthMenu);

            MenuItem cornerMenu = new MenuItem { Header = L.T("menu_corner") };
            double pillR = Math.Floor(CurrentDockHeight * 0.5);
            AddCornerChoice(cornerMenu, L.T("corner_0"), 0);
            AddCornerChoice(cornerMenu, L.T("corner_4"), 4);
            AddCornerChoice(cornerMenu, L.T("corner_10"), 10);
            AddCornerChoice(cornerMenu, L.T("corner_20"), 20);
            AddCornerChoice(cornerMenu, L.T("corner_32"), 32);
            AddCornerChoice(cornerMenu, L.T("corner_pill"), pillR);
            cornerMenu.Items.Add(new Separator());
            MenuItem customCornerMi = new MenuItem { Header = L.T("corner_slider") };
            customCornerMi.Click += delegate { OpenCornerRadiusSliderDialog(); };
            cornerMenu.Items.Add(customCornerMi);
            menu.Items.Add(cornerMenu);

            MenuItem reflMenu = new MenuItem { Header = L.T("menu_reflection") };
            MenuItem reflToggle = new MenuItem
            {
                Header = L.T("refl_enable"),
                IsCheckable = true,
                IsChecked = _dockCfg.WaterReflection
            };
            reflToggle.Click += delegate { ApplyReflectionSettings(!_dockCfg.WaterReflection, _dockCfg.ReflectionQuality); };
            reflMenu.Items.Add(reflToggle);
            reflMenu.Items.Add(new Separator());
            AddReflectionQualityChoice(reflMenu, L.T("refl_low"), "low");
            AddReflectionQualityChoice(reflMenu, L.T("refl_med"), "medium");
            AddReflectionQualityChoice(reflMenu, L.T("refl_high"), "high");
            menu.Items.Add(reflMenu);

            menu.Items.Add(new Separator());

            MenuItem pinDesktopItem = new MenuItem { Header = L.T("pin_desktop"), IsCheckable = true, IsChecked = _dockCfg.PinToDesktop };
            pinDesktopItem.Click += delegate { _dockCfg.PinToDesktop = true; AppDataStore.Save(_config); ApplyPinMode(); };
            menu.Items.Add(pinDesktopItem);

            MenuItem topmostItem = new MenuItem { Header = L.T("pin_top"), IsCheckable = true, IsChecked = !_dockCfg.PinToDesktop };
            topmostItem.Click += delegate { _dockCfg.PinToDesktop = false; AppDataStore.Save(_config); ApplyPinMode(); };
            menu.Items.Add(topmostItem);

            MenuItem lockItem = new MenuItem { Header = L.T("lock_pos"), IsCheckable = true, IsChecked = _dockCfg.Locked };
            lockItem.Click += delegate
            {
                _dockCfg.Locked = !_dockCfg.Locked;
                UpdateLeftGripModeVisual();
                AppDataStore.Save(_config);
            };
            menu.Items.Add(lockItem);

            menu.Items.Add(new Separator());

            MenuItem addItem = new MenuItem { Header = L.T("add_app") };
            addItem.Click += delegate { BrowseAndAddItem(); };
            menu.Items.Add(addItem);

            MenuItem autoSyncDesktopItem = new MenuItem
            {
                Header = L.T("auto_collect"),
                IsCheckable = true,
                IsChecked = _dockCfg.AutoCollectAndRestoreDesktop
            };
            autoSyncDesktopItem.Click += delegate
            {
                _dockCfg.AutoCollectAndRestoreDesktop = !_dockCfg.AutoCollectAndRestoreDesktop;
                AppDataStore.Save(_config);
            };
            menu.Items.Add(autoSyncDesktopItem);

            MenuItem rescanItem = new MenuItem { Header = L.T("import_wizard") };
            rescanItem.Click += delegate { _host.RunDesktopShortcutImportWizard(false); };
            menu.Items.Add(rescanItem);

            MenuItem restoreAllItem = new MenuItem { Header = L.T("restore_all") };
            restoreAllItem.Click += delegate { _host.RestoreAllHiddenDesktopShortcuts(); };
            menu.Items.Add(restoreAllItem);

            MenuItem resetPosItem = new MenuItem { Header = L.T("reset_dock_pos") };
            resetPosItem.Click += delegate { ResetPositionToTopCenter(); };
            menu.Items.Add(resetPosItem);

            MenuItem toggleFileBoxItem = new MenuItem
            {
                Header = _config.FileBox.Visible ? L.T("close_filebox") : L.T("open_filebox")
            };
            toggleFileBoxItem.Click += delegate { _host.SetFileBoxVisible(!_config.FileBox.Visible); };
            menu.Items.Add(toggleFileBoxItem);

            MenuItem hideItem = new MenuItem { Header = L.T("hide_dock") };
            hideItem.Click += delegate { _host.SetDockVisible(this, false); };
            menu.Items.Add(hideItem);

            MenuItem langMenu = new MenuItem { Header = L.T("menu_language") };
            ThemeEngine.PopulateWpfLanguageMenu(langMenu, delegate(string code) { _host.ChangeLanguage(code); });
            menu.Items.Add(langMenu);

            MenuItem startupItem = new MenuItem { Header = L.T("startup"), IsCheckable = true, IsChecked = StartupHelper.IsEnabled() };
            startupItem.Click += delegate { StartupHelper.SetEnabled(!StartupHelper.IsEnabled()); };
            menu.Items.Add(startupItem);

            menu.Items.Add(new Separator());

            MenuItem settingsAllItem = new MenuItem { Header = L.T("tray_open_settings") };
            settingsAllItem.Click += delegate { _host.OpenSettingsWindow(1, _dockCfg.Id); };
            menu.Items.Add(settingsAllItem);

            MenuItem exitItem = new MenuItem { Header = L.T("exit_app") };
            exitItem.Click += delegate { _host.ExitAll(); };
            menu.Items.Add(exitItem);

            menu.PlacementTarget = IsVisible ? (UIElement)this : null;
            menu.IsOpen = true;
        }

        private void AddSpeedChoice(MenuItem parent, string label, double speed)
        {
            MenuItem mi = new MenuItem { Header = label, IsCheckable = true, IsChecked = Math.Abs(_dockCfg.Speed - speed) < 1.0 };
            mi.Click += delegate { _dockCfg.Speed = speed; AppDataStore.Save(_config); };
            parent.Items.Add(mi);
        }

        private void AddReflectionQualityChoice(MenuItem parent, string label, string qualityKey)
        {
            string cur = _dockCfg.ReflectionQuality ?? "medium";
            MenuItem mi = new MenuItem
            {
                Header = label,
                IsCheckable = true,
                IsChecked = _dockCfg.WaterReflection && string.Equals(cur, qualityKey, StringComparison.OrdinalIgnoreCase)
            };
            mi.Click += delegate { ApplyReflectionSettings(true, qualityKey); };
            parent.Items.Add(mi);
        }

        public void SetLocked(bool locked)
        {
            _dockCfg.Locked = locked;
            UpdateLeftGripModeVisual();
            AppDataStore.Save(_config);
        }

        public void SetDockWidth(double newWidth)
        {
            double center = Left + Width / 2.0;
            Width = newWidth;
            if (_dockCfg.DrawerMode)
            {
                Rect wa = SystemParameters.WorkArea;
                Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);
            }
            else
            {
                Left = center - Width / 2.0;
                _dockCfg.Left = Left;
            }
            _dockCfg.Width = Width;
            AppDataStore.Save(_config);
            RebuildTrack();
            ApplyTheme();
        }

        private void AddWidthChoice(MenuItem parent, string label, double newWidth)
        {
            MenuItem mi = new MenuItem { Header = label, IsCheckable = true, IsChecked = Math.Abs(Width - newWidth) < 10 };
            mi.Click += delegate { SetDockWidth(newWidth); };
            parent.Items.Add(mi);
        }

        private void AddCornerChoice(MenuItem parent, string label, double targetRadius)
        {
            MenuItem mi = new MenuItem
            {
                Header = label,
                IsCheckable = true,
                IsChecked = Math.Abs(_dockCfg.CornerRadius - targetRadius) < 1.5
            };
            mi.Click += delegate { SetCornerRadius(targetRadius, true); };
            parent.Items.Add(mi);
        }

        private void BrowseAndAddItem()
        {
            _isModalDialogOpen = true;
            try
            {
                OpenFileDialog dlg = new OpenFileDialog
                {
                    Title = "选择要添加到传送带的应用或快捷方式",
                    Filter = "应用与快捷方式 (*.lnk;*.exe;*.url)|*.lnk;*.exe;*.url|所有文件 (*.*)|*.*",
                    Multiselect = true
                };
                if (dlg.ShowDialog() == true)
                {
                    bool changed = false;
                    for (int i = 0; i < dlg.FileNames.Length; i++)
                    {
                        string f = dlg.FileNames[i];
                        _dockCfg.Items.Add(new DockItemConfig
                        {
                            Path = AppDataStore.ImportIfShortcut(f),
                            Name = AppDataStore.CleanDisplayName(f)
                        });
                        changed = true;
                    }
                    if (changed)
                    {
                        AppDataStore.Save(_config);
                        RebuildTrack();
                    }
                }
            }
            finally
            {
                _isModalDialogOpen = false;
            }
        }
    }
}
