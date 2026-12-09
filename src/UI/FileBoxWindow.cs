using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    internal class StoredEntry
    {
        public string FullPath { get; set; }
        public string Name { get; set; }
        public bool IsDirectory { get; set; }
        public DateTime LastWriteTime { get; set; }
        public long FileSize { get; set; }
    }

    public class FileBoxWindow : Window
    {
        private const double BoxWidth = 304.0;
        private const double BoxHeight = 384.0;

        private GlassDeskHost _host;
        private GlassDeskConfig _config;
        private FileBoxSettings _boxCfg;
        private HwndSource _hwndSource;
        private IntPtr _hwnd;

        private Border _outerGlassBorder;
        private FestivalVisualLayer _festivalLayer = new FestivalVisualLayer();
        private Grid _rootGrid;
        private Border _headerBar;
        private TextBlock _titleLabel;
        private Border _badgePill;
        private TextBlock _countBadge;
        private Border _searchBarBorder;
        private TextBlock _searchIconLbl;
        private TextBox _searchBox;
        private TextBlock _searchPlaceholder;
        private Border _searchClearBtn;
        private TextBlock _searchClearText;
        private string _searchQuery = "";
        private ScrollViewer _scrollViewer;
        private UniformGrid _gridPanel;
        private Border _dropOverlay;
        private TextBlock _dropHintText;
        private TextBlock _dropTargetText;
        private Border _dropPillMove;
        private Border _dropPillCopy;
        private Border _dropPillLink;
        private StackPanel _emptyPanel;
        private TextBlock _emptyIconLbl;
        private TextBlock _emptyLine1Lbl;
        private TextBlock _emptyLine2Lbl;

        private List<StoredEntry> _entries = new List<StoredEntry>();
        private List<TextBlock> _tileLabels = new List<TextBlock>();
        private List<TextBlock> _headerBtnLabels = new List<TextBlock>();
        private List<Border> _headerBtns = new List<Border>();
        private MediaBrush _btnRestBg = new SolidColorBrush(MediaColor.FromArgb(115, 255, 255, 255));
        private MediaBrush _btnRestBorder = new SolidColorBrush(MediaColor.FromArgb(165, 255, 255, 255));
        private Dictionary<string, BitmapSource> _iconCache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);

        private string _selectedPath = null;
        private Border _selectedTileBorder = null;
        private MediaBrush _currentAccentBrush;
        private MediaPoint _dragStartPoint;
        private bool _isPotentialDragOut = false;
        private StoredEntry _dragOutEntry = null;

        private FileWatcherCoalescer _watcherCoalescer;
        private DispatcherTimer _zOrderTimer;
        private bool _isContextMenuOpen = false;
        private bool _allowClose = false;
        private SolidColorBrush _livePreviewBgBrush;
        private SolidColorBrush _livePreviewBorderBrush;
        private bool _inLivePreview = false;
        private bool _inLiveBorderPreview = false;
        private int _lastPreviewDarkFlag = -1;

        private double _targetScrollY = 0;
        private double _currentScrollY = 0;
        private bool _isSmoothScrolling = false;
        private Stopwatch _stopwatch = new Stopwatch();
        private double _lastFrameTime = 0;

        // Sidebar drawer mode state
        private SidebarHandleWindow _sidebarHandle;
        private FestivalFrameDecorWindow _frameDecor;
        private System.Windows.Controls.Image _laceBorderImg;
        private DispatcherTimer _edgeMonitorTimer;
        private bool _sidebarExpanded = false;
        private bool _sidebarAnimating = false;
        private double _sidebarSlideProgress = 1.0;
        private double _sidebarSlideTarget = 1.0;
        private double _sidebarOpenedAt = -10.0;
        private bool _openedByFileDrag = false;
        private int _edgeDragHoldTicks = 0;
        private int _dragReleaseOutsideTicks = 0;
        private bool _wasMouseBtnDownOutside = false;
        private bool _isDraggingOut = false;
        private bool _isModalDialogOpen = false;
        private bool _renderingHooked = false;

        private bool IsRightSidebar
        {
            get { return !string.Equals(_boxCfg.SidebarSide, "left", StringComparison.OrdinalIgnoreCase); }
        }

        public FileBoxWindow(GlassDeskHost host)
        {
            _host = host;
            _config = host.Config;
            _boxCfg = _config.FileBox;

            Title = L.T("app_name") + " · " + L.T("box_title");
            Width = BoxWidth;
            Height = BoxHeight;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            AllowDrop = true;
            Topmost = !_boxCfg.PinToDesktop;

            BuildUI();
            PositionWindow();
            SetupWatcher();

            SourceInitialized += OnWindowSourceInitialized;
            Loaded += OnWindowLoaded;
            Closing += OnWindowClosing;
            Deactivated += OnWindowDeactivated;
            PreviewDragEnter += OnBoxDragEnter;
            PreviewDragOver += OnBoxDragOver;
            PreviewDragLeave += OnBoxDragLeave;
            PreviewDrop += OnBoxDrop;
            MouseRightButtonUp += OnBoxRightClick;
            LocationChanged += OnBoxLocationChanged;
            PreviewKeyDown += OnBoxPreviewKeyDown;
            MouseEnter += OnBoxMouseEnter;
            MouseLeave += OnBoxMouseLeave;
            PreviewMouseMove += OnBoxMouseMove;
            RenderPerformance.SettingsChanged += OnPerformanceSettingsChanged;
        }

        private static readonly CubicEase SharedBoxEaseOut = CreateFrozenBoxEase();
        private bool _isDraggingBox = false;
        private bool _isMouseOverBox = false;
        private bool _isFullscreenSuppressed = false;
        private bool _themeDirtyWhileHidden = false;
        private Canvas _liquidGlintCanvas;
        private Border _liquidGlintSpot;
        private TranslateTransform _liquidGlintTf;
        private bool _liquidGlintActive = false;
        private double _glintCurX = 0, _glintCurY = 0;
        private double _glintTargetX = 0, _glintTargetY = 0;
        private double _glintOpacity = 0.0;
        private double _glintTargetOpacity = 0.0;

        private static CubicEase CreateFrozenBoxEase()
        {
            CubicEase e = new CubicEase { EasingMode = EasingMode.EaseOut };
            e.Freeze();
            return e;
        }

        private void OnPerformanceSettingsChanged()
        {
            ApplyTheme(false);
            UpdateRenderingLoopState();
        }

        public IntPtr WindowHandlePublic
        {
            get { return _hwnd; }
        }

        public void SetFullscreenSuppressed(bool suppressed)
        {
            if (_isFullscreenSuppressed == suppressed) return;
            _isFullscreenSuppressed = suppressed;
            ApplyPinMode();
            UpdateRenderingLoopState();
        }

        public void EnsureVisibleOnConnectedMonitors(bool forcePrimary)
        {
            if (_boxCfg == null) return;
            if (_boxCfg.SidebarMode)
            {
                Rect wa;
                double dh, dTop;
                ComputeSidebarGeometry(out wa, out dh, out dTop);
                if (_sidebarHandle != null)
                {
                    _sidebarHandle.ConfigureSide(IsRightSidebar, wa, dTop, dh);
                }
                if (_sidebarExpanded && IsVisible)
                {
                    Height = dh;
                    Top = dTop;
                    Left = IsRightSidebar ? (wa.Right - Width) : wa.Left;
                    SyncFrameDecor();
                }
                return;
            }
            if (forcePrimary)
            {
                Rect pri = NativeMethods.GetPrimaryWorkAreaDip(this);
                Left = Math.Round(Math.Max(pri.Left + 8.0, pri.Right - Width - 18.0));
                Top = Math.Round(pri.Top + 14.0);
                _boxCfg.Left = Left;
                _boxCfg.Top = Top;
                AppDataStore.SaveDeferred(_config, 200);
                SyncFrameDecor();
                return;
            }
            Rect clamped = NativeMethods.ClampRectToConnectedWorkArea(Left, Top, Width, Height, this, 64.0);
            if (Math.Abs(clamped.Left - Left) > 1.0 || Math.Abs(clamped.Top - Top) > 1.0)
            {
                Left = clamped.Left;
                Top = clamped.Top;
                _boxCfg.Left = Left;
                _boxCfg.Top = Top;
                AppDataStore.SaveDeferred(_config, 250);
                SyncFrameDecor();
            }
        }

        private bool ShouldTickThemeAnimations()
        {
            if (_isFullscreenSuppressed || RenderPerformance.IsPausedForLock) return false;
            if (FestivalEngine.IsBtthActive() && !RenderPerformance.AllowStaticGlassOnly) return true;
            if (RenderPerformance.AllowAmbientParticles) return true;
            if (RenderPerformance.AllowInteractiveThemeAnim)
            {
                return _isMouseOverBox || _isSmoothScrolling || _sidebarAnimating;
            }
            return false;
        }

        private bool NeedsRenderingLoop()
        {
            if (RenderPerformance.IsPausedForLock) return false;
            if (_sidebarAnimating) return true;
            if (!IsVisible) return false;
            if (_isSmoothScrolling) return true;
            bool themeTick = ShouldTickThemeAnimations();
            if (themeTick && _festivalLayer != null && _festivalLayer.IsActive) return true;
            if (_frameDecor != null && _frameDecor.IsVisible && (themeTick || _frameDecor.HasActiveBurst)) return true;
            if (!_isFullscreenSuppressed && _liquidGlintActive &&
                (Math.Abs(_glintTargetOpacity - _glintOpacity) > 0.008 ||
                 (_glintOpacity > 0.01 && (Math.Abs(_glintTargetX - _glintCurX) > 0.4 || Math.Abs(_glintTargetY - _glintCurY) > 0.4))))
            {
                return true;
            }
            return false;
        }

        private void OnBoxMouseEnter(object sender, MouseEventArgs e)
        {
            _isMouseOverBox = true;
            if (_liquidGlintActive)
            {
                MediaPoint p = e.GetPosition(_outerGlassBorder);
                _glintTargetX = p.X; _glintTargetY = p.Y;
                if (_glintOpacity <= 0.01) { _glintCurX = p.X; _glintCurY = p.Y; }
                _glintTargetOpacity = 0.68;
            }
            UpdateRenderingLoopState();
        }

        private void OnBoxMouseLeave(object sender, MouseEventArgs e)
        {
            _isMouseOverBox = false;
            if (_liquidGlintActive)
            {
                _glintTargetOpacity = 0.0;
            }
            UpdateRenderingLoopState();
        }

        private void OnBoxMouseMove(object sender, MouseEventArgs e)
        {
            if (!_liquidGlintActive) return;
            MediaPoint p = e.GetPosition(_outerGlassBorder);
            _glintTargetX = p.X; _glintTargetY = p.Y;
            _glintTargetOpacity = 0.68;
            UpdateRenderingLoopState();
        }

        private void UpdateRenderingLoopState()
        {
            bool need = NeedsRenderingLoop();
            if (need && !_renderingHooked)
            {
                if (!_stopwatch.IsRunning) _stopwatch.Start();
                _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
                FrameClock.Request(this, OnCompositionRendering);
                _renderingHooked = true;
            }
            else if (!need && _renderingHooked)
            {
                FrameClock.Release(this);
                _renderingHooked = false;
            }
        }

        private void OnBoxPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (_searchBox != null)
                {
                    _searchBox.Focus();
                    _searchBox.SelectAll();
                    e.Handled = true;
                }
            }
        }

        private Border _newFolderBtn;
        private Border _settingsBtn;
        private Border _menuBtn;
        private Border _collapseBtn;
        private TextBlock _collapseBtnText;
        private Border _closeBtn;
        private MediaImage _starryHeaderEmblem;
        private BtthFileBoxDecorElement _btthDecor;
        private Border _btthBackingTint;
        private Grid _bodyHost;
        private string _lastStarryTileTag = "";

        public void ApplyLanguage()
        {
            Title = L.T("box_title");
            if (_titleLabel != null) _titleLabel.Text = L.T("box_title");
            if (_headerBar != null) _headerBar.ToolTip = L.T("box_header_tip");
            if (_emptyLine1Lbl != null && string.IsNullOrEmpty(_searchQuery)) _emptyLine1Lbl.Text = L.T("box_empty_1");
            if (_emptyLine2Lbl != null && string.IsNullOrEmpty(_searchQuery)) _emptyLine2Lbl.Text = L.T("box_empty_2");
            if (_searchPlaceholder != null) _searchPlaceholder.Text = L.T("box_search_placeholder");
            if (_searchClearBtn != null) _searchClearBtn.ToolTip = L.T("box_search_clear_tip");
            if (_newFolderBtn != null) _newFolderBtn.ToolTip = L.T("box_btn_new_folder");
            if (_settingsBtn != null) _settingsBtn.ToolTip = L.T("btn_settings_tip");
            if (_menuBtn != null) _menuBtn.ToolTip = L.T("box_btn_menu");
            if (_collapseBtn != null) _collapseBtn.ToolTip = L.T("box_btn_collapse");
            if (_closeBtn != null) _closeBtn.ToolTip = L.T("box_btn_close");
            if (_sidebarHandle != null) _sidebarHandle.ApplyLanguage();
        }

        public void ForceClose()
        {
            _allowClose = true;
            if (_btthDecor != null) _btthDecor.StopSeamImmediately();
            RenderPerformance.SettingsChanged -= OnPerformanceSettingsChanged;
            if (_edgeMonitorTimer != null)
            {
                _edgeMonitorTimer.Stop();
                _edgeMonitorTimer = null;
            }
            if (_sidebarHandle != null)
            {
                _sidebarHandle.ForceClose();
                _sidebarHandle = null;
            }
            if (_frameDecor != null)
            {
                _frameDecor.ForceClose();
                _frameDecor = null;
            }
            Close();
        }

        private ThemeSettings _liveThemePreview = null;

        public void SetLivePreviewDraft(ThemeSettings previewTheme, bool fastDraft)
        {
            _liveThemePreview = (previewTheme != null) ? previewTheme.Clone() : null;
            ApplyTheme(fastDraft);
            UpdateRenderingLoopState();
        }

        public void ClearLivePreviewDraft()
        {
            bool had = (_liveThemePreview != null);
            _liveThemePreview = null;
            if (had || FestivalEngine.PreviewSettings == null)
            {
                ApplyTheme(false);
                UpdateRenderingLoopState();
            }
        }

        private ThemeSettings ActiveTheme
        {
            get
            {
                if (_liveThemePreview != null) return _liveThemePreview;
                return _config.GlobalTheme.SyncAll ? _config.GlobalTheme : _boxCfg.LocalTheme;
            }
        }

        private void BuildUI()
        {
            _outerGlassBorder = new Border();
            _outerGlassBorder.CornerRadius = new CornerRadius(10);
            _outerGlassBorder.BorderThickness = new Thickness(1);
            _outerGlassBorder.ClipToBounds = true;

            _rootGrid = new Grid();
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });
            _rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _headerBar = new Border();
            _headerBar.BorderThickness = new Thickness(0, 0, 0, 1);
            _headerBar.Padding = new Thickness(12, 0, 8, 0);
            _headerBar.Cursor = _boxCfg.Locked ? Cursors.Arrow : Cursors.SizeAll;
            _headerBar.ToolTip = L.T("box_header_tip");
            _headerBar.MouseLeftButtonDown += OnHeaderMouseDown;

            Grid headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleLeft = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };

            _starryHeaderEmblem = new MediaImage
            {
                Width = 18,
                Height = 18,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            RenderOptions.SetBitmapScalingMode(_starryHeaderEmblem, BitmapScalingMode.HighQuality);
            titleLeft.Children.Add(_starryHeaderEmblem);

            _titleLabel = new TextBlock
            {
                Text = L.T("box_title"),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                VerticalAlignment = VerticalAlignment.Center
            };
            titleLeft.Children.Add(_titleLabel);

            _badgePill = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(6, 1, 6, 1),
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _countBadge = new TextBlock
            {
                Text = "0",
                FontSize = 10.5,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI")
            };
            _badgePill.Child = _countBadge;
            titleLeft.Children.Add(_badgePill);

            Grid.SetColumn(titleLeft, 0);
            headerGrid.Children.Add(titleLeft);

            StackPanel headerActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _newFolderBtn = CreateHeaderIconButton("+", L.T("box_btn_new_folder"), delegate { CreateNewFolderPrompt(); }, false);
            _settingsBtn = CreateHeaderIconButton("⚙", L.T("btn_settings_tip"), delegate { _host.OpenSettingsWindow(0); }, false);
            _settingsBtn.Margin = new Thickness(4, 0, 0, 0);
            _menuBtn = CreateHeaderIconButton("···", L.T("box_btn_menu"), delegate { ShowContextMenu(null); }, false);
            _menuBtn.Margin = new Thickness(4, 0, 0, 0);
            _collapseBtn = CreateHeaderIconButton(IsRightSidebar ? "›" : "‹", L.T("box_btn_collapse"), delegate { CollapseSidebar(); }, false);
            _collapseBtn.Margin = new Thickness(4, 0, 0, 0);
            _collapseBtn.Visibility = _boxCfg.SidebarMode ? Visibility.Visible : Visibility.Collapsed;
            _collapseBtnText = _collapseBtn.Child as TextBlock;
            _closeBtn = CreateHeaderIconButton("×", L.T("box_btn_close"), delegate { _host.SetFileBoxVisible(false); }, true);
            _closeBtn.Margin = new Thickness(4, 0, 0, 0);

            headerActions.Children.Add(_newFolderBtn);
            headerActions.Children.Add(_settingsBtn);
            headerActions.Children.Add(_menuBtn);
            headerActions.Children.Add(_collapseBtn);
            headerActions.Children.Add(_closeBtn);
            Grid.SetColumn(headerActions, 1);
            headerGrid.Children.Add(headerActions);

            _headerBar.Child = headerGrid;
            Grid.SetRow(_headerBar, 0);
            _rootGrid.Children.Add(_headerBar);

            // Row 1: Crisp real-time file search bar
            Border searchWrap = new Border
            {
                Padding = new Thickness(8, 4, 8, 2),
                Background = MediaBrushes.Transparent
            };
            _searchBarBorder = new Border
            {
                Height = 26,
                CornerRadius = new CornerRadius(9),
                Background = _btnRestBg,
                BorderBrush = _btnRestBorder,
                BorderThickness = new Thickness(1.0),
                Padding = new Thickness(7, 0, 5, 0)
            };
            _searchBarBorder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                if (_searchBox != null) _searchBox.Focus();
            };

            Grid searchGrid = new Grid();
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            searchGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _searchIconLbl = new TextBlock
            {
                Text = "🔍",
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 5, 0),
                IsHitTestVisible = false
            };
            Grid.SetColumn(_searchIconLbl, 0);
            searchGrid.Children.Add(_searchIconLbl);

            Grid inputHost = new Grid { VerticalAlignment = VerticalAlignment.Center };
            _searchPlaceholder = new TextBlock
            {
                Text = L.T("box_search_placeholder"),
                FontSize = 11.5,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.72,
                IsHitTestVisible = false
            };
            _searchBox = new TextBox
            {
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Background = MediaBrushes.Transparent,
                BorderThickness = new Thickness(0),
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(0)
            };
            _searchBox.TextChanged += delegate
            {
                _searchQuery = (_searchBox.Text ?? "").Trim();
                bool hasText = !string.IsNullOrEmpty(_searchBox.Text);
                _searchPlaceholder.Visibility = hasText ? Visibility.Collapsed : Visibility.Visible;
                _searchClearBtn.Visibility = hasText ? Visibility.Visible : Visibility.Collapsed;
                RenderFilteredEntries();
            };
            _searchBox.PreviewKeyDown += delegate(object s, KeyEventArgs ev)
            {
                if (ev.Key == Key.Escape && !string.IsNullOrEmpty(_searchBox.Text))
                {
                    _searchBox.Text = "";
                    ev.Handled = true;
                }
            };
            inputHost.Children.Add(_searchPlaceholder);
            inputHost.Children.Add(_searchBox);
            Grid.SetColumn(inputHost, 1);
            searchGrid.Children.Add(inputHost);

            _searchClearBtn = new Border
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(MediaColor.FromArgb(45, 255, 255, 255)),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Visibility = Visibility.Collapsed,
                ToolTip = L.T("box_search_clear_tip"),
                Margin = new Thickness(4, 0, 0, 0)
            };
            _searchClearText = new TextBlock
            {
                Text = "×",
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0)
            };
            _searchClearBtn.Child = _searchClearText;
            _searchClearBtn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            _searchClearBtn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                _searchBox.Text = "";
                _searchBox.Focus();
            };
            Grid.SetColumn(_searchClearBtn, 2);
            searchGrid.Children.Add(_searchClearBtn);

            _searchBarBorder.Child = searchGrid;
            searchWrap.Child = _searchBarBorder;
            Grid.SetRow(searchWrap, 1);
            _rootGrid.Children.Add(searchWrap);

            _bodyHost = new Grid { Background = MediaBrushes.Transparent };
            _bodyHost.MouseLeftButtonDown += OnHeaderMouseDown;

            _scrollViewer = new ScrollViewer();
            _scrollViewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _scrollViewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            _scrollViewer.PanningMode = PanningMode.VerticalOnly;
            _scrollViewer.Padding = new Thickness(7, 6, 4, 6);
            _scrollViewer.Background = MediaBrushes.Transparent;
            _scrollViewer.PreviewMouseWheel += OnScrollPreviewMouseWheel;
            _scrollViewer.ScrollChanged += OnScrollViewerScrollChanged;
            ApplyThinScrollBarStyle(_scrollViewer);

            _gridPanel = new UniformGrid();
            _gridPanel.Columns = 3;
            _gridPanel.VerticalAlignment = VerticalAlignment.Top;
            _gridPanel.Background = MediaBrushes.Transparent;
            _scrollViewer.Content = _gridPanel;
            _bodyHost.Children.Add(_scrollViewer);

            _emptyPanel = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            _emptyIconLbl = new TextBlock
            {
                Text = "＋",
                FontSize = 26,
                FontWeight = FontWeights.Light,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 6)
            };
            _emptyLine1Lbl = new TextBlock
            {
                Text = L.T("box_empty_1"),
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _emptyLine2Lbl = new TextBlock
            {
                Text = L.T("box_empty_2"),
                FontSize = 11,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 0)
            };
            _emptyPanel.Children.Add(_emptyIconLbl);
            _emptyPanel.Children.Add(_emptyLine1Lbl);
            _emptyPanel.Children.Add(_emptyLine2Lbl);
            _bodyHost.Children.Add(_emptyPanel);

            Grid.SetRow(_bodyHost, 2);
            _rootGrid.Children.Add(_bodyHost);

            _dropOverlay = new Border();
            _dropOverlay.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(230, 255, 255, 255));
            _dropOverlay.BorderThickness = new Thickness(2);
            _dropOverlay.CornerRadius = new CornerRadius(8);
            _dropOverlay.Margin = new Thickness(6);
            _dropOverlay.Visibility = Visibility.Collapsed;
            _dropOverlay.IsHitTestVisible = false;

            StackPanel dropStack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(14, 10, 14, 10)
            };
            _dropHintText = new TextBlock
            {
                Text = L.T("box_drop_ask_hint"),
                Foreground = MediaBrushes.White,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            dropStack.Children.Add(_dropHintText);

            WrapPanel pillRow = new WrapPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 10, 0, 8)
            };
            _dropPillMove = MakeDropModePill(L.T("box_drop_btn_move"));
            _dropPillCopy = MakeDropModePill(L.T("box_drop_btn_copy"));
            _dropPillLink = MakeDropModePill(L.T("box_drop_btn_link"));
            pillRow.Children.Add(_dropPillMove);
            pillRow.Children.Add(_dropPillCopy);
            pillRow.Children.Add(_dropPillLink);
            dropStack.Children.Add(pillRow);

            dropStack.Children.Add(new TextBlock
            {
                Text = L.T("box_drop_mod_hint"),
                Foreground = new SolidColorBrush(MediaColor.FromArgb(218, 240, 236, 255)),
                FontSize = 10.5,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center
            });

            _dropTargetText = new TextBlock
            {
                Foreground = new SolidColorBrush(MediaColor.FromArgb(205, 224, 220, 246)),
                FontSize = 10.2,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 260,
                Margin = new Thickness(0, 6, 0, 0)
            };
            dropStack.Children.Add(_dropTargetText);

            _dropOverlay.Child = dropStack;
            Grid.SetRowSpan(_dropOverlay, 3);
            _rootGrid.Children.Add(_dropOverlay);

            Grid outerStack = new Grid();
            _liquidGlintCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true, Visibility = Visibility.Collapsed };
            _liquidGlintTf = new TranslateTransform(0, 0);
            _liquidGlintSpot = new Border
            {
                Width = 260,
                Height = 240,
                IsHitTestVisible = false,
                Opacity = 0.0,
                RenderTransform = _liquidGlintTf
            };
            _liquidGlintCanvas.Children.Add(_liquidGlintSpot);
            outerStack.Children.Add(_liquidGlintCanvas);
            _btthBackingTint = new Border
            {
                IsHitTestVisible = false,
                Background = MediaBrushes.Transparent,
                Visibility = Visibility.Collapsed
            };
            outerStack.Children.Add(_btthBackingTint);
            // Place ALL festival ambient layers STRICTLY BELOW _rootGrid so file tiles are never occluded!
            outerStack.Children.Add(_festivalLayer.BgCanvas);
            outerStack.Children.Add(_festivalLayer.FgCanvas);

            _laceBorderImg = new System.Windows.Controls.Image
            {
                Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            outerStack.Children.Add(_laceBorderImg);

            _btthDecor = new BtthFileBoxDecorElement();
            outerStack.Children.Add(_btthDecor);

            IsVisibleChanged += delegate
            {
                if (_btthDecor != null)
                {
                    if (IsVisible && FestivalEngine.IsBtthActive()) _btthDecor.TriggerOpenSeam();
                    else if (!IsVisible) _btthDecor.StopSeamImmediately();
                }
            };

            outerStack.Children.Add(_rootGrid);
            outerStack.Children.Add(_festivalLayer.InteractiveCanvas);
            _outerGlassBorder.Child = outerStack;
            Content = _outerGlassBorder;
        }

        private Border CreateHeaderIconButton(string text, string tooltip, Action onClick, bool isDangerHover)
        {
            Border btn = new Border
            {
                Width = 24,
                Height = 23,
                CornerRadius = new CornerRadius(7),
                Background = _btnRestBg,
                BorderBrush = _btnRestBorder,
                BorderThickness = new Thickness(0.9),
                Cursor = Cursors.Hand,
                ToolTip = tooltip
            };
            TextBlock tb = new TextBlock
            {
                Text = text,
                FontSize = isDangerHover ? 14 : 13,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, -1, 0, 0)
            };
            btn.Child = tb;
            _headerBtnLabels.Add(tb);
            _headerBtns.Add(btn);

            btn.MouseEnter += delegate
            {
                btn.Background = isDangerHover
                    ? new SolidColorBrush(MediaColor.FromArgb(205, 232, 72, 86))
                    : new SolidColorBrush(MediaColor.FromArgb(195, 255, 255, 255));
            };
            btn.MouseLeave += delegate { btn.Background = _btnRestBg; };
            btn.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            btn.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; onClick(); };
            return btn;
        }

        private void ApplyThinScrollBarStyle(ScrollViewer sv)
        {
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ScrollBar}'>" +
                "<Setter Property='Width' Value='5'/>" +
                "<Setter Property='MinWidth' Value='5'/>" +
                "<Setter Property='Background' Value='Transparent'/>" +
                "<Setter Property='Template'>" +
                "<Setter.Value>" +
                "<ControlTemplate TargetType='{x:Type ScrollBar}'>" +
                "<Grid Background='Transparent' Margin='0,4,2,4'>" +
                "<Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                "<Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>" +
                "<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='{x:Type Thumb}'>" +
                "<Border CornerRadius='2.5' Background='#78706880'/>" +
                "</ControlTemplate></Thumb.Template></Thumb></Track.Thumb>" +
                "<Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>" +
                "</Track></Grid></ControlTemplate></Setter.Value></Setter></Style>";

            try
            {
                Style sbStyle = XamlReader.Parse(xaml) as Style;
                if (sbStyle != null) sv.Resources.Add(typeof(ScrollBar), sbStyle);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); }
        }

        private void PositionWindow()
        {
            Rect workArea = NativeMethods.GetPrimaryWorkAreaDip(this);
            if (_boxCfg.Left < -90000 || _boxCfg.Top < -90000)
            {
                Left = workArea.Right - Width - 18.0;
                Top = workArea.Top + 14.0;
            }
            else
            {
                Rect clamped = NativeMethods.ClampRectToConnectedWorkArea(_boxCfg.Left, _boxCfg.Top, Width, Height, this, 64.0);
                Left = clamped.Left;
                Top = clamped.Top;
            }
        }

        public void SnapToTopRight()
        {
            if (_boxCfg.SidebarMode)
            {
                SetSidebarMode(false, _boxCfg.SidebarSide, false);
            }
            Rect workArea = SystemParameters.WorkArea;
            Left = workArea.Right - Width - 18.0;
            Top = workArea.Top + 14.0;
            _boxCfg.Left = Left;
            _boxCfg.Top = Top;
            AppDataStore.Save(_config);
        }

        private void ComputeSidebarGeometry(out Rect workArea, out double drawerHeight, out double drawerTop)
        {
            workArea = SystemParameters.WorkArea;
            drawerHeight = Math.Max(360.0, Math.Round(workArea.Height * 0.65));
            drawerTop = Math.Round(workArea.Top + (workArea.Height - drawerHeight) * 0.5);
        }

        private void GetMonitorDpi(out double dpiX, out double dpiY)
        {
            dpiX = 1.0;
            dpiY = 1.0;
            PresentationSource ps = PresentationSource.FromVisual(this);
            if (ps == null && _sidebarHandle != null) ps = PresentationSource.FromVisual(_sidebarHandle);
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
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); }
        }

        private void EnsureSidebarRuntimeStarted()
        {
            if (!_stopwatch.IsRunning)
            {
                _stopwatch.Start();
                _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
            }
            if (_sidebarHandle == null)
            {
                _sidebarHandle = new SidebarHandleWindow(this);
                _sidebarHandle.ApplyTheme(ThemeEngine.Resolve(ActiveTheme));
                _sidebarHandle.ApplyPinMode(_boxCfg.PinToDesktop);
            }
            if (_edgeMonitorTimer == null)
            {
                _edgeMonitorTimer = new DispatcherTimer();
                _edgeMonitorTimer.Interval = TimeSpan.FromMilliseconds(50);
                _edgeMonitorTimer.Tick += OnEdgeMonitorTick;
            }
        }

        public void StartInSidebarCollapsed()
        {
            EnsureSidebarRuntimeStarted();
            Rect wa;
            double dh, dTop;
            ComputeSidebarGeometry(out wa, out dh, out dTop);
            Width = BoxWidth;
            Height = dh;
            Top = dTop;
            Left = IsRightSidebar ? wa.Right : (wa.Left - Width);
            Opacity = 0.0;
            _sidebarExpanded = false;
            _sidebarAnimating = false;
            _sidebarSlideProgress = 0.0;
            _sidebarSlideTarget = 0.0;
            _sidebarHandle.ConfigureSide(IsRightSidebar, wa, dTop, dh);
            _sidebarHandle.ApplyTheme(ThemeEngine.Resolve(ActiveTheme));
            _sidebarHandle.ApplyPinMode(_boxCfg.PinToDesktop);
            _sidebarHandle.HideImmediately();
            if (_frameDecor != null) _frameDecor.HideDecor();
            if (_collapseBtn != null) _collapseBtn.Visibility = Visibility.Visible;
            if (_collapseBtnText != null) _collapseBtnText.Text = IsRightSidebar ? "›" : "‹";
            if (_headerBar != null) _headerBar.Cursor = Cursors.Arrow;
            _edgeMonitorTimer.Start();
        }

        public void SetSidebarMode(bool enableSidebar, string side, bool expandNow)
        {
            _boxCfg.SidebarMode = enableSidebar;
            if (!string.IsNullOrEmpty(side)) _boxCfg.SidebarSide = side;
            AppDataStore.Save(_config);

            if (_collapseBtn != null) _collapseBtn.Visibility = enableSidebar ? Visibility.Visible : Visibility.Collapsed;
            if (_collapseBtnText != null) _collapseBtnText.Text = IsRightSidebar ? "›" : "‹";
            if (_headerBar != null) _headerBar.Cursor = (enableSidebar || _boxCfg.Locked) ? Cursors.Arrow : Cursors.SizeAll;

            if (enableSidebar)
            {
                EnsureSidebarRuntimeStarted();
                Rect wa;
                double dh, dTop;
                ComputeSidebarGeometry(out wa, out dh, out dTop);
                Width = BoxWidth;
                Height = dh;
                Top = dTop;
                _sidebarHandle.ConfigureSide(IsRightSidebar, wa, dTop, dh);
                _sidebarHandle.ApplyTheme(ThemeEngine.Resolve(ActiveTheme));
                _sidebarHandle.ApplyPinMode(_boxCfg.PinToDesktop);
                _sidebarHandle.HideImmediately();

                if (!_boxCfg.Visible)
                {
                    _edgeMonitorTimer.Stop();
                    _sidebarExpanded = false;
                    _sidebarAnimating = false;
                    Hide();
                    if (_frameDecor != null) _frameDecor.HideDecor();
                    return;
                }

                _edgeMonitorTimer.Start();
                if (expandNow)
                {
                    ExpandSidebar(true, false);
                }
                else
                {
                    _sidebarExpanded = false;
                    _sidebarAnimating = false;
                    _sidebarSlideProgress = 0.0;
                    _sidebarSlideTarget = 0.0;
                    Opacity = 0.0;
                    Hide();
                    if (_frameDecor != null) _frameDecor.HideDecor();
                }
            }
            else
            {
                if (_edgeMonitorTimer != null) _edgeMonitorTimer.Stop();
                if (_sidebarHandle != null) _sidebarHandle.HideImmediately();
                _sidebarExpanded = false;
                _sidebarAnimating = false;
                _sidebarSlideProgress = 1.0;
                _sidebarSlideTarget = 1.0;
                _openedByFileDrag = false;
                Opacity = 1.0;
                Width = BoxWidth;
                Height = BoxHeight;
                PositionWindow();
                if (_boxCfg.Visible)
                {
                    Show();
                    ApplyTheme();
                    ApplyPinMode();
                }
                UpdateRenderingLoopState();
            }
        }

        public void SetVisibleByHost(bool visible)
        {
            if (visible)
            {
                if (_boxCfg.SidebarMode)
                {
                    SetSidebarMode(true, _boxCfg.SidebarSide, true);
                }
                else
                {
                    Opacity = 1.0;
                    Show();
                    ApplyTheme();
                    ApplyPinMode();
                    UpdateRenderingLoopState();
                }
            }
            else
            {
                if (_edgeMonitorTimer != null) _edgeMonitorTimer.Stop();
                if (_sidebarHandle != null) _sidebarHandle.HideImmediately();
                _sidebarExpanded = false;
                _sidebarAnimating = false;
                _openedByFileDrag = false;
                Hide();
                if (_frameDecor != null) _frameDecor.HideDecor();
                UpdateRenderingLoopState();
            }
        }

        public void ExpandSidebar(bool activateWindow, bool openedByFileDrag)
        {
            if (!_boxCfg.SidebarMode || !_boxCfg.Visible) return;
            EnsureSidebarRuntimeStarted();
            if (_btthDecor != null && FestivalEngine.IsBtthActive()) _btthDecor.TriggerOpenSeam();

            if (_sidebarHandle != null) _sidebarHandle.HideImmediately();

            Rect wa;
            double dh, dTop;
            ComputeSidebarGeometry(out wa, out dh, out dTop);
            Width = BoxWidth;
            Height = dh;
            Top = dTop;

            _openedByFileDrag = openedByFileDrag;
            _dragReleaseOutsideTicks = 0;
            _edgeDragHoldTicks = 0;
            _sidebarOpenedAt = _stopwatch.Elapsed.TotalSeconds;

            if (!IsVisible)
            {
                _sidebarSlideProgress = 0.0;
                Left = IsRightSidebar ? wa.Right : (wa.Left - Width);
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

            _sidebarExpanded = true;
            _sidebarSlideTarget = 1.0;
            _sidebarAnimating = true;
            _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
            UpdateRenderingLoopState();

            if (activateWindow)
            {
                try { Activate(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); }
            }
        }

        public void CollapseSidebar()
        {
            if (!_boxCfg.SidebarMode) return;
            if (_btthDecor != null) _btthDecor.StopSeamImmediately();
            if (!_sidebarExpanded && !_sidebarAnimating) return;
            _sidebarExpanded = false;
            _openedByFileDrag = false;
            _sidebarSlideTarget = 0.0;
            _sidebarAnimating = true;
            _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
            UpdateRenderingLoopState();
        }

        public void ShowContextMenuFromHandle()
        {
            ShowContextMenu(null);
        }

        private void OnWindowDeactivated(object sender, EventArgs e)
        {
            if (!_boxCfg.SidebarMode || !_sidebarExpanded) return;
            if (_isContextMenuOpen || _isModalDialogOpen || _isDraggingOut || _inLivePreview || _inLiveBorderPreview) return;
            if ((_stopwatch.Elapsed.TotalSeconds - _sidebarOpenedAt) < 0.25) return;
            CollapseSidebar();
        }

        private void OnEdgeMonitorTick(object sender, EventArgs e)
        {
            if (!_boxCfg.SidebarMode || !_boxCfg.Visible) return;
            if (_isFullscreenSuppressed && !_sidebarExpanded) return;

            NativeMethods.WIN32_POINT pt;
            if (!NativeMethods.GetCursorPos(out pt)) return;

            double dpiX, dpiY;
            GetMonitorDpi(out dpiX, out dpiY);
            double dipX = pt.X / dpiX;
            double dipY = pt.Y / dpiY;

            Rect wa;
            double dh, dTop;
            ComputeSidebarGeometry(out wa, out dh, out dTop);

            bool lmbDown = NativeMethods.IsMouseButtonDown(0x01);
            bool rmbDown = NativeMethods.IsMouseButtonDown(0x02);

            if (_sidebarExpanded)
            {
                bool outside = (dipX < Left || dipX > Left + Width || dipY < Top || dipY > Top + Height);
                bool anyBtn = lmbDown || rmbDown;

                if (!_isContextMenuOpen && !_isModalDialogOpen && !_isDraggingOut && !_inLivePreview && !_inLiveBorderPreview &&
                    (_stopwatch.Elapsed.TotalSeconds - _sidebarOpenedAt) > 0.25)
                {
                    if (outside && anyBtn && !_wasMouseBtnDownOutside)
                    {
                        CollapseSidebar();
                    }
                    else if (_openedByFileDrag && !lmbDown && outside)
                    {
                        _dragReleaseOutsideTicks++;
                        if (_dragReleaseOutsideTicks >= 6)
                        {
                            CollapseSidebar();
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
            if (_sidebarAnimating) return;

            // Collapsed state: watch screen edge proximity
            bool inVertBand = (dipY >= dTop - 20.0 && dipY <= dTop + dh + 20.0);
            double distFromEdge = IsRightSidebar ? (wa.Right - dipX) : (dipX - wa.Left);
            IntPtr handleHwnd = (_sidebarHandle != null) ? _sidebarHandle.Handle : IntPtr.Zero;
            bool layerAllowed = !_boxCfg.PinToDesktop || NativeMethods.IsPointOnDesktopOrWindows(pt, _hwnd, handleHwnd);

            if (layerAllowed && inVertBand && distFromEdge >= -4.0)
            {
                if (lmbDown && distFromEdge <= 14.0)
                {
                    // Dragging a file near the edge -> briefly verify hold then auto-open drawer for drop!
                    _edgeDragHoldTicks++;
                    if (_edgeDragHoldTicks >= 3)
                    {
                        _edgeDragHoldTicks = 0;
                        ExpandSidebar(false, true);
                    }
                    return;
                }
                else
                {
                    _edgeDragHoldTicks = 0;
                }

                if (!lmbDown && distFromEdge <= 26.0)
                {
                    if (_sidebarHandle != null)
                    {
                        _sidebarHandle.ConfigureSide(IsRightSidebar, wa, dTop, dh);
                        _sidebarHandle.SlideOutHandle();
                    }
                    return;
                }
            }
            else
            {
                _edgeDragHoldTicks = 0;
            }

            if (_sidebarHandle != null && _sidebarHandle.IsHandleShown && !_isContextMenuOpen)
            {
                if (!inVertBand || distFromEdge > 54.0 || !layerAllowed)
                {
                    _sidebarHandle.SlideInHandle();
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
            ReloadItems();
            ApplyTheme();
            ApplyPinMode();

            _stopwatch.Start();
            _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
            UpdateRenderingLoopState();

            _zOrderTimer = new DispatcherTimer();
            _zOrderTimer.Interval = TimeSpan.FromMilliseconds(900);
            _zOrderTimer.Tick += delegate
            {
                if (IsVisible && _boxCfg.PinToDesktop && !_isContextMenuOpen && _hwnd != IntPtr.Zero)
                {
                    IntPtr targetAfter;
                    if (NativeMethods.NeedsDesktopZOrderFix(_hwnd, out targetAfter))
                    {
                        NativeMethods.SetWindowPos(
                            _hwnd, targetAfter, 0, 0, 0, 0,
                            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
                    }
                }
                if (_sidebarHandle != null && _sidebarHandle.IsVisible && _boxCfg.PinToDesktop && _sidebarHandle.Handle != IntPtr.Zero)
                {
                    IntPtr hAfter;
                    if (NativeMethods.NeedsDesktopZOrderFix(_sidebarHandle.Handle, out hAfter))
                    {
                        NativeMethods.SetWindowPos(
                            _sidebarHandle.Handle, hAfter, 0, 0, 0, 0,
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
            if (_watcherCoalescer != null)
            {
                _watcherCoalescer.Dispose();
                _watcherCoalescer = null;
            }
            if (_renderingHooked)
            {
                FrameClock.Release(this);
                _renderingHooked = false;
            }
            if (_hwnd != IntPtr.Zero)
            {
                NativeMethods.InvalidateWindowCache(_hwnd);
            }
            if (!_boxCfg.SidebarMode)
            {
                _boxCfg.Left = Left;
                _boxCfg.Top = Top;
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_WINDOWPOSCHANGING && _boxCfg.PinToDesktop)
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

        public void SetExternalDialogGuard(bool active)
        {
            _isModalDialogOpen = active;
        }

        public void ApplyTheme()
        {
            ApplyTheme(false);
        }

        public void ApplyTheme(bool fastDraft)
        {
            // Skip heavy 60,000px SDF feathered brush generation while sidebar drawer is collapsed & invisible!
            if (!IsVisible && !_sidebarAnimating)
            {
                _themeDirtyWhileHidden = true;
                if (_sidebarHandle != null && !fastDraft)
                {
                    _sidebarHandle.ApplyTheme(ThemeEngine.Resolve(ActiveTheme));
                }
                return;
            }
            _themeDirtyWhileHidden = false;

            ThemeSettings active = ActiveTheme;
            ResolvedGlassStyle style = ThemeEngine.Resolve(active);
            _currentAccentBrush = style.AccentSolidBrush;

            int opPct = ThemeEngine.GetEffectiveOpacityPercent(active);
            bool isFeather = string.Equals(active.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(active);
            bool isLiquid = ThemeEngine.IsLiquidMaterial(active);
            double boxVisualR = isSideless ? 0.0 : (isLiquid ? (isFeather ? 26.0 : 14.0) : (isFeather ? 0.0 : 10.0));

            if (isLiquid)
            {
                _outerGlassBorder.CornerRadius = new CornerRadius(isFeather || isSideless ? 0 : boxVisualR);
                _outerGlassBorder.BorderBrush = MediaBrushes.Transparent;
                _outerGlassBorder.BorderThickness = new Thickness(0);
                _outerGlassBorder.Background = ThemeEngine.BuildLiquidGlassBrush(
                    Width, Height, boxVisualR, style.R, style.G, style.B, opPct,
                    active.BorderMode, active.FeatherBlend, active.BorderCustomHex, fastDraft);
            }
            else if (isSideless)
            {
                _outerGlassBorder.CornerRadius = new CornerRadius(0);
                _outerGlassBorder.BorderBrush = MediaBrushes.Transparent;
                _outerGlassBorder.BorderThickness = new Thickness(0);
                _outerGlassBorder.Background = ThemeEngine.BuildSidelessFrostedBrush(
                    Width, Height, style.R, style.G, style.B, opPct, active.FeatherBlend, style.IsDarkBackground, fastDraft);
            }
            else if (isFeather)
            {
                _outerGlassBorder.CornerRadius = new CornerRadius(0);
                _outerGlassBorder.Background = ThemeEngine.BuildFeatheredGlassBrush(
                    Width, Height, 44.0, style.R, style.G, style.B, opPct, active.FeatherBlend, fastDraft);
                _outerGlassBorder.BorderBrush = style.OuterBorderBrush;
                _outerGlassBorder.BorderThickness = style.OuterBorderThickness;
            }
            else
            {
                _outerGlassBorder.CornerRadius = new CornerRadius(10);
                _outerGlassBorder.Background = style.OuterBackground;
                _outerGlassBorder.BorderBrush = style.OuterBorderBrush;
                _outerGlassBorder.BorderThickness = style.OuterBorderThickness;
            }

            bool isStarry = StarryThemeRenderer.IsStarryActive();
            bool isStarryDay = isStarry && StarryThemeRenderer.IsCurrentDay();

            if (isStarryDay && Width > 20.0 && Height > 20.0)
            {
                _outerGlassBorder.CornerRadius = new CornerRadius(0);
                _outerGlassBorder.Clip = StarryThemeRenderer.CreateAstrolabeFrameGeometry(0, 0, Width, Height, 14.0);
            }
            else if (!isSideless && boxVisualR > 0.5 && Width > 4.0 && Height > 4.0)
            {
                RectangleGeometry oc = new RectangleGeometry(new Rect(0, 0, Width, Height), boxVisualR, boxVisualR);
                oc.Freeze();
                _outerGlassBorder.Clip = oc;
            }
            else
            {
                _outerGlassBorder.Clip = null;
            }

            if (_laceBorderImg != null)
            {
                bool isLace = ThemeEngine.IsLaceBorder(active);
                if (isStarry && Width > 20.0 && Height > 20.0)
                {
                    _laceBorderImg.Source = StarryThemeRenderer.BuildInnerStarryBorderDrawing(Width, Height, 14.0, isStarryDay, true);
                    _laceBorderImg.Visibility = Visibility.Visible;
                }
                else if (isLace && Width > 20.0 && Height > 20.0)
                {
                    MediaColor lc = ThemeEngine.ResolveLaceColor(active, style, true);
                    _laceBorderImg.Source = ThemeEngine.BuildLaceBorderDrawing(
                        Width, Height, boxVisualR, active.BorderLaceStyle, lc, style.IsDarkBackground, opPct);
                    _laceBorderImg.Visibility = Visibility.Visible;
                }
                else
                {
                    _laceBorderImg.Visibility = Visibility.Collapsed;
                    _laceBorderImg.Source = null;
                }
            }

            if (_starryHeaderEmblem != null)
            {
                if (isStarry)
                {
                    _starryHeaderEmblem.Source = StarryThemeRenderer.GetMiniEmblem(isStarryDay, false);
                    _starryHeaderEmblem.Visibility = Visibility.Visible;
                }
                else if (FestivalEngine.IsBtthActive())
                {
                    _starryHeaderEmblem.Source = BtthFlameBorderRenderer.GetMiniEmblemImage();
                    _starryHeaderEmblem.Visibility = Visibility.Visible;
                }
                else
                {
                    _starryHeaderEmblem.Visibility = Visibility.Collapsed;
                    _starryHeaderEmblem.Source = null;
                }
            }

            if (_liquidGlintCanvas != null && Width > 4.0 && Height > 4.0)
            {
                double inset = 1.4;
                double gw = Math.Max(1.0, Width - inset * 2.0);
                double gh = Math.Max(1.0, Height - inset * 2.0);
                if (isSideless)
                {
                    RectangleGeometry sc = new RectangleGeometry(new Rect(0, inset, Width, gh));
                    sc.Freeze();
                    _liquidGlintCanvas.Clip = sc;
                    _liquidGlintCanvas.OpacityMask = ThemeEngine.BuildSidelessHorizontalFadeMask(active.FeatherBlend);
                }
                else
                {
                    double gr = Math.Max(0.0, Math.Min(Math.Min(gw, gh) * 0.5, boxVisualR));
                    RectangleGeometry rc = new RectangleGeometry(new Rect(inset, inset, gw, gh), gr, gr);
                    rc.Freeze();
                    _liquidGlintCanvas.Clip = rc;
                    _liquidGlintCanvas.OpacityMask = null;
                }
            }

            _liquidGlintActive = isLiquid && opPct > 0 && RenderPerformance.AllowLiquidGlint;
            if (_liquidGlintCanvas != null)
            {
                _liquidGlintCanvas.Visibility = _liquidGlintActive ? Visibility.Visible : Visibility.Collapsed;
                if (_liquidGlintActive && _liquidGlintSpot != null)
                {
                    _liquidGlintSpot.Background = ThemeEngine.GetLiquidGlintBrush(style.IsDarkBackground);
                }
                else
                {
                    _glintOpacity = 0.0;
                    _glintTargetOpacity = 0.0;
                    if (_liquidGlintSpot != null) _liquidGlintSpot.Opacity = 0.0;
                }
            }

            _headerBar.Background = (isFeather || isSideless || isLiquid) ? MediaBrushes.Transparent : style.HeaderBgBrush;
            _headerBar.BorderBrush = (isFeather || isSideless) ? MediaBrushes.Transparent : style.HeaderBorderBrush;
            _badgePill.Background = style.BadgeBgBrush;
            _dropOverlay.Background = style.DropOverlayBgBrush;

            _btnRestBg = style.ButtonRestBgBrush;
            _btnRestBorder = style.ButtonRestBorderBrush;

            _titleLabel.Foreground = style.PrimaryTextBrush;
            _titleLabel.Effect = style.TextShadowEffect;
            _countBadge.Foreground = style.PrimaryTextBrush;
            _countBadge.FontWeight = FontWeights.SemiBold;
            if (_emptyIconLbl != null) { _emptyIconLbl.Foreground = style.PrimaryTextBrush; _emptyIconLbl.Effect = style.TextShadowEffect; }
            if (_emptyLine1Lbl != null) { _emptyLine1Lbl.Foreground = style.PrimaryTextBrush; _emptyLine1Lbl.Effect = style.TextShadowEffect; }
            if (_emptyLine2Lbl != null) { _emptyLine2Lbl.Foreground = style.SecondaryTextBrush; _emptyLine2Lbl.Effect = style.TextShadowEffect; }

            if (_searchBarBorder != null)
            {
                _searchBarBorder.Background = isStarry
                    ? new SolidColorBrush(isStarryDay ? MediaColor.FromArgb(115, 22, 20, 22) : MediaColor.FromArgb(110, 38, 26, 62))
                    : _btnRestBg;
                _searchBarBorder.BorderBrush = isStarry
                    ? new SolidColorBrush(isStarryDay ? MediaColor.FromArgb(185, 232, 194, 118) : MediaColor.FromArgb(180, 214, 168, 255))
                    : _btnRestBorder;
            }
            if (_searchBox != null) { _searchBox.Foreground = style.PrimaryTextBrush; _searchBox.CaretBrush = style.PrimaryTextBrush; }
            if (_searchPlaceholder != null) _searchPlaceholder.Foreground = style.SecondaryTextBrush;
            if (_searchClearText != null) _searchClearText.Foreground = style.PrimaryTextBrush;
            for (int i = 0; i < _headerBtns.Count; i++) { _headerBtns[i].Background = _btnRestBg; _headerBtns[i].BorderBrush = _btnRestBorder; }
            for (int i = 0; i < _headerBtnLabels.Count; i++) { _headerBtnLabels[i].Foreground = style.PrimaryTextBrush; _headerBtnLabels[i].Effect = style.TextShadowEffect; }
            for (int i = 0; i < _tileLabels.Count; i++) { _tileLabels[i].Foreground = style.PrimaryTextBrush; _tileLabels[i].Effect = style.TextShadowEffect; }
            if (_selectedTileBorder != null) ApplySelectedVisual(_selectedTileBorder, true);

            if (_hwnd != IntPtr.Zero)
            {
                double dpiX, dpiY;
                GetMonitorDpi(out dpiX, out dpiY);
                if (style.IsTransparentMode || isFeather || isSideless || isLiquid)
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                    NativeMethods.ApplyWindowCornerRadius(_hwnd, 0.0, Width, Height, dpiX, dpiY, false);
                }
                else
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_ENABLE_BLURBEHIND, 0x00000000, style.UseDwmRoundCorner, style.DwmBorderBgr);
                    NativeMethods.ApplyWindowCornerRadius(_hwnd, 10.0, Width, Height, dpiX, dpiY, true);
                }
            }
            if (_sidebarHandle != null && !fastDraft)
            {
                _sidebarHandle.ApplyTheme(style);
            }
            string nextStarryTag = isStarry ? (isStarryDay ? "day" : "night") : "off";
            if (!fastDraft && !string.Equals(_lastStarryTileTag, nextStarryTag, StringComparison.Ordinal))
            {
                _lastStarryTileTag = nextStarryTag;
                RenderFilteredEntries();
            }

            if (_festivalLayer != null && !fastDraft)
            {
                string fKey = FestivalEngine.GetCurrentActiveKey();
                _festivalLayer.Configure(
                    fKey,
                    opPct,
                    Width,
                    Height,
                    isFeather ? 44.0 : 10.0,
                    isFeather);
            }
            bool isBtth = FestivalEngine.IsBtthActive();
            if (_btthDecor != null)
            {
                FestivalSettings fset = FestivalEngine.EffectiveSettings;
                bool redM = (fset != null && fset.ReducedFlashMode);
                _btthDecor.SetThemeState(isBtth, Math.Max(0.40, Math.Min(1.0, 0.45 + 0.55 * (opPct / 100.0))), redM);
            }
            if (_btthBackingTint != null)
            {
                if (isBtth)
                {
                    // WCAG >= 4.5:1 readability floor placed strictly below BgCanvas so glass-interior embers shine brightly!
                    double safeA = BtthPalette.ComputeSafeBackingAlpha(
                        MediaColor.FromRgb(0xE8, 0xF0, 0xF8),
                        MediaColor.FromRgb(0x10, 0x19, 0x26),
                        opPct / 100.0,
                        4.5);
                    _btthBackingTint.Background = new SolidColorBrush(MediaColor.FromArgb(BtthPalette.ClampByte(safeA * 255.0), 0x10, 0x19, 0x26));
                    _btthBackingTint.Visibility = Visibility.Visible;
                }
                else
                {
                    _btthBackingTint.Background = MediaBrushes.Transparent;
                    _btthBackingTint.Visibility = Visibility.Collapsed;
                }
            }
            if (_bodyHost != null)
            {
                _bodyHost.Background = MediaBrushes.Transparent;
            }
            if (!fastDraft) SyncFrameDecor();
            UpdateRenderingLoopState();
        }

        private void SyncFrameDecor()
        {
            string key = FestivalEngine.GetCurrentActiveKey();
            bool active = !string.Equals(key, "none", StringComparison.OrdinalIgnoreCase);
            if (!active || !IsVisible || Opacity <= 0.02)
            {
                if (_frameDecor != null) _frameDecor.HideDecor();
                return;
            }
            if (_frameDecor == null)
            {
                _frameDecor = new FestivalFrameDecorWindow();
                _frameDecor.SetForcePanelMode(true);
                _frameDecor.SetBlastTargetCallbacks(CaptureVisibleIconsForBlast, RestoreIconsAfterBlast, UpdateRenderingLoopState);
            }
            ThemeSettings activeTheme = ActiveTheme;
            int opPct = ThemeEngine.GetEffectiveOpacityPercent(activeTheme);
            bool isFeather = string.Equals(activeTheme.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            _frameDecor.SyncToHost(
                Left, Top, Width, Height,
                isFeather ? 44.0 : 10.0,
                IsVisible, Opacity, _boxCfg.PinToDesktop, _hwnd,
                key, opPct, isFeather);
        }

        private List<BlastIconSnapshot> CaptureVisibleIconsForBlast()
        {
            List<BlastIconSnapshot> list = new List<BlastIconSnapshot>();
            if (_gridPanel == null || !IsVisible) return list;
            double dpiX = 1.0, dpiY = 1.0;
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                dpiX = src.CompositionTarget.TransformToDevice.M11;
                dpiY = src.CompositionTarget.TransformToDevice.M22;
            }
            _gridPanel.Opacity = 1.0;
            for (int i = 0; i < _gridPanel.Children.Count; i++)
            {
                FrameworkElement fe = _gridPanel.Children[i] as FrameworkElement;
                if (fe == null || fe.Visibility != Visibility.Visible) continue;
                double sw = fe.ActualWidth, sh = fe.ActualHeight;
                if (sw < 6 || sh < 6) continue;
                try
                {
                    MediaPoint screenPx = fe.PointToScreen(new MediaPoint(0, 0));
                    int pw = Math.Max(1, (int)Math.Ceiling(sw * dpiX));
                    int ph = Math.Max(1, (int)Math.Ceiling(sh * dpiY));
                    DrawingVisual dv = new DrawingVisual();
                    using (DrawingContext dc = dv.RenderOpen())
                    {
                        VisualBrush vb = new VisualBrush(fe) { Stretch = Stretch.Fill };
                        dc.DrawRectangle(vb, null, new Rect(0, 0, sw, sh));
                    }
                    RenderTargetBitmap rtb = new RenderTargetBitmap(pw, ph, 96.0 * dpiX, 96.0 * dpiY, PixelFormats.Pbgra32);
                    rtb.Render(dv);
                    rtb.Freeze();
                    list.Add(new BlastIconSnapshot
                    {
                        Image = rtb,
                        ScreenX = screenPx.X / dpiX,
                        ScreenY = screenPx.Y / dpiY,
                        Width = sw,
                        Height = sh
                    });
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); }
            }
            if (list.Count > 0)
            {
                _gridPanel.Opacity = 0.0;
                _gridPanel.IsHitTestVisible = false;
            }
            return list;
        }

        private void RestoreIconsAfterBlast()
        {
            if (_gridPanel != null)
            {
                _gridPanel.Opacity = 1.0;
                _gridPanel.IsHitTestVisible = true;
            }
            UpdateRenderingLoopState();
        }

        public void BeginLiveBorderPreview()
        {
            if (_inLiveBorderPreview) return;
            _inLiveBorderPreview = true;
            if (!ThemeEngine.IsLaceBorder(ActiveTheme))
            {
                if (_livePreviewBorderBrush == null) _livePreviewBorderBrush = new SolidColorBrush(Colors.White);
                _outerGlassBorder.BorderThickness = new Thickness(1.5);
                _outerGlassBorder.BorderBrush = _livePreviewBorderBrush;
            }
            if (_hwnd != IntPtr.Zero)
            {
                // Disable DWM outer edge briefly during hover drag so pure WPF GPU border previews at 60fps
                uint none = NativeMethods.DWMWA_COLOR_NONE;
                try { NativeMethods.DwmSetWindowAttribute(_hwnd, NativeMethods.DWMWA_BORDER_COLOR, ref none, sizeof(uint)); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); }
            }
        }

        public void UpdateLiveBorderPreview(byte r, byte g, byte b)
        {
            if (!_inLiveBorderPreview) BeginLiveBorderPreview();
            ThemeSettings activeT = ActiveTheme;
            if (ThemeEngine.IsLaceBorder(activeT) && _laceBorderImg != null)
            {
                ResolvedGlassStyle ls = ThemeEngine.Resolve(activeT, true);
                _laceBorderImg.Source = ThemeEngine.BuildLaceBorderDrawing(
                    Width, Height, 12.0, activeT.BorderLaceStyle,
                    MediaColor.FromRgb(r, g, b), ls.IsDarkBackground, ThemeEngine.GetEffectiveOpacityPercent(activeT));
                _laceBorderImg.Visibility = Visibility.Visible;
                return;
            }
            if (_livePreviewBorderBrush == null) _livePreviewBorderBrush = new SolidColorBrush(Colors.White);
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
            if (FestivalEngine.GetCurrentActivePalette() != null) return;
            if (_inLivePreview) return;
            _inLivePreview = true;
            _lastPreviewDarkFlag = -1;

            ThemeSettings t = ActiveTheme;
            bool isNone = (ThemeEngine.GetEffectiveOpacityPercent(t) <= 0);
            bool isFeather = string.Equals(t.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(t);
            bool isLiquid = ThemeEngine.IsLiquidMaterial(t);
            if (!isNone && !isFeather && !isSideless && !isLiquid && _hwnd != IntPtr.Zero)
            {
                // Single DWM call for neutral blur (never turns dark at low alpha); every hover/drag frame runs pure-GPU in WPF
                NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_ENABLE_BLURBEHIND, 0x00000000, true, 0x00E4DCE8);
            }
            if (!isFeather && !isSideless && !isLiquid)
            {
                if (_livePreviewBgBrush == null)
                {
                    _livePreviewBgBrush = new SolidColorBrush(Colors.Transparent);
                }
                _outerGlassBorder.Background = _livePreviewBgBrush;
            }
        }

        public void UpdateLiveColorPreview(byte r, byte g, byte b, byte previewAlpha, bool isDark)
        {
            if (FestivalEngine.GetCurrentActivePalette() != null) return;
            if (!_inLivePreview) BeginLiveColorPreview();
            ThemeSettings t = ActiveTheme;
            bool isFeather = string.Equals(t.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(t);
            bool isLiquid = ThemeEngine.IsLiquidMaterial(t);
            if (isLiquid)
            {
                _outerGlassBorder.Background = ThemeEngine.BuildLiquidGlassBrush(
                    Width, Height, isSideless ? 0.0 : (isFeather ? 26.0 : 14.0), r, g, b, ThemeEngine.GetEffectiveOpacityPercent(t),
                    t.BorderMode, t.FeatherBlend, t.BorderCustomHex, true);
            }
            else if (isSideless)
            {
                _outerGlassBorder.Background = ThemeEngine.BuildSidelessFrostedBrush(
                    Width, Height, r, g, b, ThemeEngine.GetEffectiveOpacityPercent(t), t.FeatherBlend, isDark, true);
            }
            else if (isFeather)
            {
                _outerGlassBorder.Background = ThemeEngine.BuildFeatheredGlassBrush(
                    Width, Height, 44.0, r, g, b, ThemeEngine.GetEffectiveOpacityPercent(t), t.FeatherBlend, true);
            }
            else
            {
                _livePreviewBgBrush.Color = MediaColor.FromArgb(previewAlpha, r, g, b);
            }

            int darkFlag = isDark ? 1 : 0;
            if (darkFlag != _lastPreviewDarkFlag)
            {
                _lastPreviewDarkFlag = darkFlag;
                MediaBrush fg = isDark
                    ? new SolidColorBrush(MediaColor.FromArgb(245, 250, 250, 255))
                    : new SolidColorBrush(MediaColor.FromArgb(242, 34, 24, 48));
                fg.Freeze();
                _titleLabel.Foreground = fg;
                for (int i = 0; i < _headerBtnLabels.Count; i++) _headerBtnLabels[i].Foreground = fg;
                for (int i = 0; i < _tileLabels.Count; i++) _tileLabels[i].Foreground = fg;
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
            bool effectivePinDesktop = _boxCfg.PinToDesktop || (_isFullscreenSuppressed && RenderPerformance.AvoidFullscreenFocus);
            if (_sidebarHandle != null)
            {
                _sidebarHandle.ApplyPinMode(effectivePinDesktop);
            }
            if (_hwnd == IntPtr.Zero) return;

            if (effectivePinDesktop)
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

        private void SetupWatcher()
        {
            // Group E5: 300ms debounced FileSystemWatcher batch coalescer (64KB buffer + overflow full rescan)
            if (_watcherCoalescer != null)
            {
                _watcherCoalescer.Dispose();
                _watcherCoalescer = null;
            }
            _watcherCoalescer = new FileWatcherCoalescer(300, delegate(bool fullRescan, int count)
            {
                ScheduleReload();
            });
            _watcherCoalescer.StartWatching(_boxCfg.StoragePath);
        }

        private void ScheduleReload()
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                ReloadItems();
            }));
        }

        public void ReloadItems()
        {
            AppDataStore.EnsureDirectory(_boxCfg.StoragePath);
            List<StoredEntry> list = new List<StoredEntry>();

            try
            {
                DirectoryInfo root = new DirectoryInfo(_boxCfg.StoragePath);
                DirectoryInfo[] dirs = root.GetDirectories();
                for (int i = 0; i < dirs.Length; i++)
                {
                    if ((dirs[i].Attributes & FileAttributes.Hidden) != 0) continue;
                    list.Add(new StoredEntry
                    {
                        FullPath = dirs[i].FullName,
                        Name = dirs[i].Name,
                        IsDirectory = true,
                        LastWriteTime = dirs[i].LastWriteTime
                    });
                }

                FileInfo[] files = root.GetFiles();
                for (int i = 0; i < files.Length; i++)
                {
                    if ((files[i].Attributes & FileAttributes.Hidden) != 0) continue;
                    if (string.Equals(files[i].Name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(new StoredEntry
                    {
                        FullPath = files[i].FullName,
                        Name = files[i].Name,
                        IsDirectory = false,
                        LastWriteTime = files[i].LastWriteTime,
                        FileSize = files[i].Length
                    });
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); }

            string mode = _boxCfg.SortMode ?? "folders_recent";
            list.Sort(delegate(StoredEntry a, StoredEntry b)
            {
                if (mode == "name" || mode == "name_asc")
                {
                    if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
                    return StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);
                }
                else if (mode == "size_desc")
                {
                    if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
                    return b.FileSize.CompareTo(a.FileSize);
                }
                else if (mode == "type")
                {
                    if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
                    int extCmp = StringComparer.OrdinalIgnoreCase.Compare(Path.GetExtension(a.Name), Path.GetExtension(b.Name));
                    if (extCmp != 0) return extCmp;
                    return StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);
                }
                else if (mode == "recent")
                {
                    return b.LastWriteTime.CompareTo(a.LastWriteTime);
                }
                else
                {
                    if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
                    return b.LastWriteTime.CompareTo(a.LastWriteTime);
                }
            });

            _entries = list;
            RenderFilteredEntries();
        }

        private void RenderFilteredEntries()
        {
            string query = (_searchQuery ?? "").Trim();
            bool filtering = !string.IsNullOrEmpty(query);
            string[] terms = filtering ? query.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries) : null;

            List<StoredEntry> visible = new List<StoredEntry>();
            for (int i = 0; i < _entries.Count; i++)
            {
                StoredEntry entry = _entries[i];
                if (!filtering)
                {
                    visible.Add(entry);
                }
                else
                {
                    bool allMatch = true;
                    for (int t = 0; t < terms.Length; t++)
                    {
                        if (entry.Name.IndexOf(terms[t], StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            allMatch = false;
                            break;
                        }
                    }
                    if (allMatch) visible.Add(entry);
                }
            }

            _countBadge.Text = filtering
                ? string.Format("{0}/{1}", visible.Count, _entries.Count)
                : _entries.Count.ToString();

            _gridPanel.Children.Clear();
            _tileLabels.Clear();
            _selectedTileBorder = null;

            if (visible.Count == 0)
            {
                if (filtering)
                {
                    if (_emptyIconLbl != null) _emptyIconLbl.Text = "🔍";
                    if (_emptyLine1Lbl != null) _emptyLine1Lbl.Text = L.F("box_search_empty", query);
                    if (_emptyLine2Lbl != null) _emptyLine2Lbl.Text = L.T("box_search_clear_tip");
                }
                else
                {
                    if (_emptyIconLbl != null) _emptyIconLbl.Text = "＋";
                    if (_emptyLine1Lbl != null) _emptyLine1Lbl.Text = L.T("box_empty_1");
                    if (_emptyLine2Lbl != null) _emptyLine2Lbl.Text = L.T("box_empty_2");
                }
                _emptyPanel.Visibility = Visibility.Visible;
                return;
            }

            _emptyPanel.Visibility = Visibility.Collapsed;
            ResolvedGlassStyle curStyle = ThemeEngine.Resolve(ActiveTheme);

            int folderIdx = 0;
            for (int i = 0; i < visible.Count; i++)
            {
                int fv = visible[i].IsDirectory ? (folderIdx++) : 0;
                _gridPanel.Children.Add(CreateTileVisual(visible[i], curStyle.PrimaryTextBrush, fv));
            }

            if (filtering && _scrollViewer != null)
            {
                _isSmoothScrolling = false;
                _currentScrollY = 0;
                _targetScrollY = 0;
                _scrollViewer.ScrollToVerticalOffset(0);
            }
        }

        private BitmapSource GetCachedIcon(StoredEntry entry)
        {
            string key = entry.FullPath + "|" + entry.LastWriteTime.Ticks;
            BitmapSource cached;
            if (_iconCache.TryGetValue(key, out cached)) return cached;
            BitmapSource bmp = NativeMethods.ExtractVisual(entry.FullPath, 96, entry.IsDirectory, entry.IsDirectory);
            if (_iconCache.Count > 250) _iconCache.Clear();
            _iconCache[key] = bmp;
            return bmp;
        }

        private UIElement CreateTileVisual(StoredEntry entry, MediaBrush labelFg, int folderVariant)
        {
            bool isStarry = StarryThemeRenderer.IsStarryActive();
            bool isStarryDay = isStarry && StarryThemeRenderer.IsCurrentDay();
            bool useGlassFolder = isStarry && entry.IsDirectory;

            Border tile = new Border
            {
                Height = 92,
                Margin = new Thickness(3),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                ClipToBounds = false,
                Cursor = Cursors.Hand,
                ToolTip = entry.IsDirectory
                    ? L.F("box_tile_tip_dir", entry.Name, entry.LastWriteTime.ToString("yyyy-MM-dd HH:mm"))
                    : L.F("box_tile_tip_file", entry.Name, FormatFileSize(entry.FileSize), entry.LastWriteTime.ToString("yyyy-MM-dd HH:mm"))
            };

            Grid tileHost = new Grid { ClipToBounds = false };
            StarryHoverOverlayElement starryHover = new StarryHoverOverlayElement
            {
                Margin = new Thickness(1, 1, 1, 2)
            };
            tileHost.Children.Add(starryHover);

            BtthHoverRingElement btthHover = new BtthHoverRingElement
            {
                Margin = new Thickness(1, 1, 1, 2)
            };
            tileHost.Children.Add(btthHover);

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 4, 3, 2)
            };

            ImageSource restIcon = useGlassFolder
                ? StarryThemeRenderer.GetStarryFolderIcon(isStarryDay, folderVariant, false)
                : (ImageSource)GetCachedIcon(entry);
            MediaImage img = new MediaImage
            {
                Width = useGlassFolder ? 48 : 44,
                Height = useGlassFolder ? 48 : 44,
                Margin = useGlassFolder ? new Thickness(0, 0, 0, 2) : new Thickness(0, 2, 0, 4),
                Source = restIcon,
                RenderTransformOrigin = new MediaPoint(0.5, 0.5)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            ScaleTransform scale = new ScaleTransform(1.0, 1.0);
            img.RenderTransform = scale;
            sp.Children.Add(img);

            TextBlock lbl = new TextBlock
            {
                Text = entry.Name,
                FontSize = 11.2,
                FontWeight = FontWeights.Medium,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = labelFg,
                Effect = ThemeEngine.Resolve(ActiveTheme).TextShadowEffect,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 80,
                MaxHeight = 30,
                LineHeight = 14.5,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            _tileLabels.Add(lbl);
            sp.Children.Add(lbl);
            tileHost.Children.Add(sp);
            tile.Child = tileHost;

            if (string.Equals(_selectedPath, entry.FullPath, StringComparison.OrdinalIgnoreCase))
            {
                ApplySelectedVisual(tile, true);
                _selectedTileBorder = tile;
            }

            tile.MouseEnter += delegate
            {
                AnimateScale(scale, 1.12, 130);
                if (FestivalEngine.IsBtthActive())
                {
                    starryHover.SetState(false, false, false);
                    FestivalSettings fset = FestivalEngine.EffectiveSettings;
                    btthHover.SetActive(true, fset != null && fset.ReducedFlashMode);
                    if (_selectedTileBorder != tile)
                    {
                        tile.Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                        tile.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                    }
                }
                else if (StarryThemeRenderer.IsStarryActive())
                {
                    btthHover.SetActive(false, false);
                    bool curDay = StarryThemeRenderer.IsCurrentDay();
                    if (useGlassFolder) img.Source = StarryThemeRenderer.GetStarryFolderIcon(curDay, folderVariant, true);
                    starryHover.SetState(true, curDay, entry.IsDirectory);
                    if (_selectedTileBorder != tile)
                    {
                        tile.Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                        tile.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                    }
                }
                else if (_selectedTileBorder != tile)
                {
                    btthHover.SetActive(false, false);
                    tile.Background = new SolidColorBrush(MediaColor.FromArgb(72, 255, 255, 255));
                    tile.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(120, 255, 255, 255));
                }
            };

            tile.MouseLeave += delegate
            {
                AnimateScale(scale, 1.0, 150);
                btthHover.SetActive(false, false);
                starryHover.SetState(false, false, false);
                if (useGlassFolder) img.Source = restIcon;
                if (_selectedTileBorder != tile)
                {
                    tile.Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                    tile.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                }
            };

            tile.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                SelectTile(tile, entry.FullPath);
                if (FestivalEngine.IsBtthActive()) btthHover.TriggerClickBurst();
                if (ev.ClickCount == 2)
                {
                    _isPotentialDragOut = false;
                    OpenEntry(entry);
                    ev.Handled = true;
                    return;
                }
                _dragStartPoint = ev.GetPosition(this);
                _isPotentialDragOut = true;
                _dragOutEntry = entry;
                ev.Handled = true;
            };

            tile.MouseMove += delegate(object s, MouseEventArgs ev)
            {
                if (_isPotentialDragOut && ev.LeftButton == MouseButtonState.Pressed && _dragOutEntry == entry)
                {
                    MediaPoint cur = ev.GetPosition(this);
                    if (Math.Abs(cur.X - _dragStartPoint.X) > SystemParameters.MinimumHorizontalDragDistance ||
                        Math.Abs(cur.Y - _dragStartPoint.Y) > SystemParameters.MinimumVerticalDragDistance)
                    {
                        _isPotentialDragOut = false;
                        _isDraggingOut = true;
                        try
                        {
                            DataObject dobj = new DataObject(DataFormats.FileDrop, new string[] { entry.FullPath });
                            DragDrop.DoDragDrop(tile, dobj, DragDropEffects.Copy | DragDropEffects.Move);
                        }
                        catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); }
                        finally
                        {
                            _isDraggingOut = false;
                        }
                    }
                }
            };

            tile.MouseLeftButtonUp += delegate
            {
                _isPotentialDragOut = false;
                _dragOutEntry = null;
            };

            tile.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                SelectTile(tile, entry.FullPath);
                ev.Handled = true;
                ShowContextMenu(entry);
            };

            return tile;
        }

        private void SelectTile(Border tile, string fullPath)
        {
            if (_selectedTileBorder != null && _selectedTileBorder != tile)
            {
                ApplySelectedVisual(_selectedTileBorder, false);
            }
            _selectedTileBorder = tile;
            _selectedPath = fullPath;
            ApplySelectedVisual(tile, true);
        }

        private void ApplySelectedVisual(Border tile, bool selected)
        {
            if (selected)
            {
                tile.Background = new SolidColorBrush(MediaColor.FromArgb(105, 255, 255, 255));
                tile.BorderBrush = _currentAccentBrush ?? new SolidColorBrush(MediaColor.FromArgb(185, 168, 126, 240));
            }
            else
            {
                tile.Background = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
                tile.BorderBrush = new SolidColorBrush(MediaColor.FromArgb(0, 255, 255, 255));
            }
        }

        private void AnimateScale(ScaleTransform transform, double target, int durationMs)
        {
            DoubleAnimation ax = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = SharedBoxEaseOut };
            DoubleAnimation ay = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = SharedBoxEaseOut };
            RenderPerformance.ApplyAnimationFrameRate(ax);
            RenderPerformance.ApplyAnimationFrameRate(ay);
            transform.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }

        private static string FormatFileSize(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " KB";
            if (bytes < 1024L * 1024L * 1024L) return (bytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";
            return (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.00") + " GB";
        }

        private void OnScrollPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (!_isSmoothScrolling)
            {
                _currentScrollY = _scrollViewer.VerticalOffset;
                _targetScrollY = _currentScrollY;
            }
            _targetScrollY += (e.Delta > 0 ? -74.0 : 74.0);
            double maxOffset = _scrollViewer.ScrollableHeight;
            if (_targetScrollY < 0) _targetScrollY = 0;
            if (_targetScrollY > maxOffset) _targetScrollY = maxOffset;
            _isSmoothScrolling = true;
            UpdateRenderingLoopState();
            e.Handled = true;
        }

        private void OnScrollViewerScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            if (!_isSmoothScrolling)
            {
                _currentScrollY = _scrollViewer.VerticalOffset;
                _targetScrollY = _currentScrollY;
            }
        }

        private void OnCompositionRendering(object sender, EventArgs e)
        {
            if (_isDraggingBox) return;
            bool needScroll = IsVisible && _isSmoothScrolling;
            bool needSlide = _sidebarAnimating;
            bool themeTick = ShouldTickThemeAnimations();
            bool needFest = IsVisible && themeTick && _festivalLayer != null && _festivalLayer.IsActive;
            bool needDecor = _frameDecor != null && _frameDecor.IsVisible && (themeTick || _frameDecor.HasActiveBurst);
            bool needGlint = IsVisible && !_isFullscreenSuppressed && _liquidGlintActive &&
                (Math.Abs(_glintTargetOpacity - _glintOpacity) > 0.008 ||
                 (_glintOpacity > 0.01 && (Math.Abs(_glintTargetX - _glintCurX) > 0.4 || Math.Abs(_glintTargetY - _glintCurY) > 0.4)));
            if (!needScroll && !needSlide && !needFest && !needDecor && !needGlint)
            {
                UpdateRenderingLoopState();
                return;
            }

            double now = _stopwatch.Elapsed.TotalSeconds;
            double dt;
            if (!RenderPerformance.ShouldRenderFrame(now, ref _lastFrameTime, out dt)) return;

            if (IsVisible && _themeDirtyWhileHidden)
            {
                ApplyTheme(false);
            }

            if (needFest)
            {
                _festivalLayer.Tick(dt, now);
            }
            if (needDecor)
            {
                _frameDecor.Tick(dt, now);
            }

            if (needSlide)
            {
                _sidebarSlideProgress += (_sidebarSlideTarget - _sidebarSlideProgress) * (1.0 - Math.Exp(-19.0 * dt));
                if (Math.Abs(_sidebarSlideTarget - _sidebarSlideProgress) < 0.008)
                {
                    _sidebarSlideProgress = _sidebarSlideTarget;
                    _sidebarAnimating = false;
                }

                Rect wa;
                double dh, dTop;
                ComputeSidebarGeometry(out wa, out dh, out dTop);
                Top = dTop;
                Left = IsRightSidebar
                    ? (wa.Right - Width * _sidebarSlideProgress)
                    : (wa.Left - Width * (1.0 - _sidebarSlideProgress));
                Opacity = Math.Max(0.0, Math.Min(1.0, _sidebarSlideProgress * 1.45));

                if (!_sidebarAnimating && _sidebarSlideTarget <= 0.001)
                {
                    _sidebarExpanded = false;
                    _openedByFileDrag = false;
                    Hide();
                    if (_frameDecor != null) _frameDecor.HideDecor();
                }
                else if (_frameDecor != null)
                {
                    _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
                }
            }

            if (needScroll)
            {
                double diff = _targetScrollY - _currentScrollY;
                if (Math.Abs(diff) < 0.4)
                {
                    _currentScrollY = _targetScrollY;
                    _scrollViewer.ScrollToVerticalOffset(_currentScrollY);
                    _isSmoothScrolling = false;
                }
                else
                {
                    _currentScrollY += diff * (1.0 - Math.Exp(-18.0 * dt));
                    _scrollViewer.ScrollToVerticalOffset(_currentScrollY);
                }
            }

            if (needGlint && _liquidGlintSpot != null)
            {
                double opDiff = _glintTargetOpacity - _glintOpacity;
                if (Math.Abs(opDiff) > 0.004)
                {
                    _glintOpacity += opDiff * (1.0 - Math.Exp(-14.0 * dt));
                    if (Math.Abs(_glintTargetOpacity - _glintOpacity) <= 0.004) _glintOpacity = _glintTargetOpacity;
                    _liquidGlintSpot.Opacity = _glintOpacity;
                }
                if (_glintOpacity > 0.005)
                {
                    double follow = 1.0 - Math.Exp(-18.0 * dt);
                    _glintCurX += (_glintTargetX - _glintCurX) * follow;
                    _glintCurY += (_glintTargetY - _glintCurY) * follow;
                    _liquidGlintTf.X = _glintCurX - 130.0;
                    _liquidGlintTf.Y = _glintCurY - 120.0;
                }
            }

            UpdateRenderingLoopState();
        }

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

        private void OnBoxDragEnter(object sender, DragEventArgs e) { UpdateDropFeedback(e); e.Handled = true; }
        private void OnBoxDragOver(object sender, DragEventArgs e) { UpdateDropFeedback(e); e.Handled = true; }
        private void OnBoxDragLeave(object sender, DragEventArgs e) { _dropOverlay.Visibility = Visibility.Collapsed; }

        private static Border MakeDropModePill(string label)
        {
            return new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(3, 2, 3, 2),
                Background = new SolidColorBrush(MediaColor.FromArgb(80, 18, 16, 30)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(145, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = label,
                    FontSize = 10.5,
                    FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                    Foreground = MediaBrushes.White
                }
            };
        }

        private void HighlightDropPill(string activeMode)
        {
            SolidColorBrush actBg = new SolidColorBrush(MediaColor.FromArgb(228, 126, 86, 216));
            SolidColorBrush idleBg = new SolidColorBrush(MediaColor.FromArgb(82, 18, 16, 30));
            if (_dropPillMove != null) _dropPillMove.Background = (activeMode == "move") ? actBg : idleBg;
            if (_dropPillCopy != null) _dropPillCopy.Background = (activeMode == "copy") ? actBg : idleBg;
            if (_dropPillLink != null) _dropPillLink.Background = (activeMode == "shortcut") ? actBg : idleBg;
        }

        private string ResolveDropModeFromKeys(DragEventArgs e, out bool hasExplicitModifier)
        {
            bool isAlt = (e.KeyStates & DragDropKeyStates.AltKey) == DragDropKeyStates.AltKey;
            bool isCtrl = (e.KeyStates & DragDropKeyStates.ControlKey) == DragDropKeyStates.ControlKey;
            bool isShift = (e.KeyStates & DragDropKeyStates.ShiftKey) == DragDropKeyStates.ShiftKey;
            if (isAlt || (isCtrl && isShift)) { hasExplicitModifier = true; return "shortcut"; }
            if (isCtrl) { hasExplicitModifier = true; return "copy"; }
            if (isShift) { hasExplicitModifier = true; return "move"; }
            hasExplicitModifier = false;
            return (_boxCfg != null && !string.IsNullOrEmpty(_boxCfg.DropActionDefault)) ? _boxCfg.DropActionDefault : "ask";
        }

        private void UpdateDropFeedback(DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0 && IsInsideStorage(files[0]))
                {
                    e.Effects = DragDropEffects.None;
                    _dropOverlay.Visibility = Visibility.Collapsed;
                    return;
                }
                bool explicitMod;
                string mode = ResolveDropModeFromKeys(e, out explicitMod);
                if (mode == "shortcut")
                {
                    e.Effects = DragDropEffects.Link;
                    _dropHintText.Text = L.T("box_drop_link");
                }
                else if (mode == "copy")
                {
                    e.Effects = DragDropEffects.Copy;
                    _dropHintText.Text = L.T("box_drop_copy");
                }
                else if (mode == "move")
                {
                    e.Effects = DragDropEffects.Move;
                    _dropHintText.Text = L.T("box_drop_move");
                }
                else
                {
                    e.Effects = DragDropEffects.Copy;
                    _dropHintText.Text = L.T("box_drop_ask_hint");
                }
                HighlightDropPill(mode);
                if (_dropTargetText != null)
                {
                    _dropTargetText.Text = L.F("box_drop_target_fmt", _boxCfg.StoragePath ?? "");
                }
                _dropOverlay.Visibility = Visibility.Visible;
            }
            else
            {
                e.Effects = DragDropEffects.None;
                _dropOverlay.Visibility = Visibility.Collapsed;
            }
        }

        private void OnBoxDrop(object sender, DragEventArgs e)
        {
            _dropOverlay.Visibility = Visibility.Collapsed;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;

            bool explicitMod;
            string mode = ResolveDropModeFromKeys(e, out explicitMod);
            e.Handled = true;

            // Defer modal choice slightly outside OLE DoDragDrop callback so Explorer cursor unlocks immediately
            string[] capturedFiles = (string[])files.Clone();
            if (mode == "ask" && !explicitMod)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _isModalDialogOpen = true;
                    try
                    {
                        FileBoxDropChoiceDialog dlg = new FileBoxDropChoiceDialog(capturedFiles, _boxCfg.StoragePath);
                        if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.ChosenAction))
                        {
                            if (dlg.RememberChoice)
                            {
                                _boxCfg.DropActionDefault = dlg.ChosenAction;
                                AppDataStore.Save(_config);
                            }
                            ImportPathsIntoStorage(capturedFiles, dlg.ChosenAction);
                        }
                    }
                    finally
                    {
                        _isModalDialogOpen = false;
                        _openedByFileDrag = false;
                    }
                }));
                return;
            }

            ImportPathsIntoStorage(capturedFiles, mode);
            _openedByFileDrag = false;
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

            for (int i = 0; i < paths.Length; i++)
            {
                string src = paths[i];
                if (string.IsNullOrEmpty(src) || IsInsideStorage(src)) continue;
                try
                {
                    bool isDir = Directory.Exists(src);
                    bool isFile = !isDir && File.Exists(src);
                    if (!isDir && !isFile) continue;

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
                        continue;
                    }

                    if (isDir)
                    {
                        string srcFull = Path.GetFullPath(src).TrimEnd('\\') + "\\";
                        string dstRoot = Path.GetFullPath(_boxCfg.StoragePath).TrimEnd('\\') + "\\";
                        if (dstRoot.StartsWith(srcFull, StringComparison.OrdinalIgnoreCase)) continue;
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
                }
                catch (Exception ex)
                {
                    errors.Add(Path.GetFileName(src) + "：" + ex.Message);
                }
            }

            ReloadItems();
            if (errors.Count > 0)
            {
                MessageBox.Show(L.F("box_import_partial_msg", string.Join("\n", errors.ToArray())), L.T("box_import_partial_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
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
                        ReloadItems();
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
                        ReloadItems();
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
                ReloadItems();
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
                ReloadItems();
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

        private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (_boxCfg.SidebarMode) return;
            if (e.LeftButton == MouseButtonState.Pressed && !_boxCfg.Locked)
            {
                _isDraggingBox = true;
                try
                {
                    if (_hwnd != IntPtr.Zero)
                    {
                        NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                    }
                    DragMove();
                    _boxCfg.Left = Left;
                    _boxCfg.Top = Top;
                    AppDataStore.SaveDeferred(_config, 150);
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); }
                finally
                {
                    _isDraggingBox = false;
                    ApplyTheme(false);
                    if (_boxCfg.PinToDesktop) ApplyPinMode();
                }
                e.Handled = true;
            }
        }

        private void OnBoxLocationChanged(object sender, EventArgs e)
        {
            if (IsLoaded && !_boxCfg.SidebarMode)
            {
                _boxCfg.Left = Left;
                _boxCfg.Top = Top;
            }
            if (_frameDecor != null)
            {
                _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
            }
        }

        private void OnBoxRightClick(object sender, MouseButtonEventArgs e)
        {
            ShowContextMenu(null);
            e.Handled = true;
        }

        private void ShowContextMenu(StoredEntry target)
        {
            ContextMenu menu = new ContextMenu();
            menu.Closed += delegate { _isContextMenuOpen = false; };
            _isContextMenuOpen = true;

            if (target != null)
            {
                MenuItem openMi = new MenuItem { Header = L.F("menu_open_item", target.Name) };
                openMi.Click += delegate { OpenEntry(target); };
                menu.Items.Add(openMi);

                MenuItem revealMi = new MenuItem { Header = L.T("reveal_explorer") };
                revealMi.Click += delegate { try { Process.Start("explorer.exe", "/select,\"" + target.FullPath + "\""); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); } };
                menu.Items.Add(revealMi);

                MenuItem renameMi = new MenuItem { Header = L.T("rename") };
                renameMi.Click += delegate { RenameEntryPrompt(target); };
                menu.Items.Add(renameMi);

                MenuItem moveBackMi = new MenuItem { Header = L.T("move_desktop") };
                moveBackMi.Click += delegate { MoveEntryBackToDesktop(target); };
                menu.Items.Add(moveBackMi);

                MenuItem deleteMi = new MenuItem { Header = L.T("recycle") };
                deleteMi.Click += delegate { RecycleEntry(target); };
                menu.Items.Add(deleteMi);

                menu.Items.Add(new Separator());
            }

            MenuItem newFolderMi = new MenuItem { Header = L.T("new_folder_menu") };
            newFolderMi.Click += delegate { CreateNewFolderPrompt(); };
            menu.Items.Add(newFolderMi);

            MenuItem sweepMi = new MenuItem { Header = L.T("sweep_desktop") };
            sweepMi.Click += delegate { SweepDesktopFilesIntoBox(); };
            menu.Items.Add(sweepMi);

            MenuItem openRootMi = new MenuItem { Header = L.T("open_storage_dir") };
            openRootMi.Click += delegate { try { Process.Start("explorer.exe", "\"" + _boxCfg.StoragePath + "\""); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FileBoxWindow"); } };
            menu.Items.Add(openRootMi);

            menu.Items.Add(new Separator());

            MenuItem sortMenu = new MenuItem { Header = L.T("sort_mode") };
            AddSortChoice(sortMenu, L.T("sort_folders_recent"), "folders_recent");
            AddSortChoice(sortMenu, L.T("sort_recent"), "recent");
            AddSortChoice(sortMenu, L.T("sort_name"), "name");
            menu.Items.Add(sortMenu);

            MenuItem boxModeMenu = new MenuItem { Header = L.T("box_mode_menu") };
            MenuItem modeCardMi = new MenuItem
            {
                Header = L.T("box_mode_card"),
                IsCheckable = true,
                IsChecked = !_boxCfg.SidebarMode
            };
            modeCardMi.Click += delegate { SetSidebarMode(false, _boxCfg.SidebarSide, false); };
            MenuItem modeSideRightMi = new MenuItem
            {
                Header = L.T("box_mode_sidebar_right"),
                IsCheckable = true,
                IsChecked = _boxCfg.SidebarMode && IsRightSidebar
            };
            modeSideRightMi.Click += delegate { SetSidebarMode(true, "right", true); };
            MenuItem modeSideLeftMi = new MenuItem
            {
                Header = L.T("box_mode_sidebar_left"),
                IsCheckable = true,
                IsChecked = _boxCfg.SidebarMode && !IsRightSidebar
            };
            modeSideLeftMi.Click += delegate { SetSidebarMode(true, "left", true); };
            boxModeMenu.Items.Add(modeCardMi);
            boxModeMenu.Items.Add(modeSideRightMi);
            boxModeMenu.Items.Add(modeSideLeftMi);
            menu.Items.Add(boxModeMenu);

            MenuItem colorMenu = new MenuItem { Header = L.T("menu_color") };
            MenuItem frostMenu = new MenuItem { Header = L.T("menu_frost") };
            MenuItem borderMenu = new MenuItem { Header = L.T("menu_border") };
            ThemeEngine.PopulateWpfThemeMenus(
                colorMenu, frostMenu, ActiveTheme, _config.GlobalTheme.SyncAll, _config.GlobalTheme.SyncTaskbar,
                delegate(ThemeSettings next, bool syncAll, bool syncTb)
                {
                    _host.UpdateTheme(false, next, syncAll, syncTb);
                },
                delegate
                {
                    _host.OpenLiveCustomColorPicker(false);
                },
                delegate
                {
                    _host.OpenCustomOpacitySliderDialog(false);
                });
            ThemeEngine.PopulateWpfBorderMenu(
                borderMenu, ActiveTheme, _config.GlobalTheme.SyncAll, _config.GlobalTheme.SyncTaskbar,
                delegate(ThemeSettings next, bool syncAll, bool syncTb)
                {
                    _host.UpdateTheme(false, next, syncAll, syncTb);
                },
                delegate
                {
                    _host.OpenLiveCustomBorderPicker(false);
                },
                delegate
                {
                    _host.OpenCustomFeatherSliderDialog(false);
                });
            MenuItem materialMenu = new MenuItem { Header = L.T("menu_material") };
            ThemeEngine.PopulateWpfMaterialMenu(
                materialMenu, ActiveTheme, _config.GlobalTheme.SyncAll, _config.GlobalTheme.SyncTaskbar,
                delegate(ThemeSettings next, bool syncAll, bool syncTb)
                {
                    _host.UpdateTheme(false, next, syncAll, syncTb);
                });
            menu.Items.Add(materialMenu);
            menu.Items.Add(colorMenu);
            menu.Items.Add(frostMenu);
            menu.Items.Add(borderMenu);

            MenuItem festMenu = new MenuItem { Header = L.T("menu_festival") };
            FestivalEngine.PopulateWpfFestivalMenu(festMenu, _config.Festival, delegate(bool en, string mode)
            {
                _host.UpdateFestivalSettings(en, mode);
            });
            menu.Items.Add(festMenu);

            menu.Items.Add(new Separator());

            MenuItem pinDesktopMi = new MenuItem { Header = L.T("pin_desktop"), IsCheckable = true, IsChecked = _boxCfg.PinToDesktop };
            pinDesktopMi.Click += delegate { _boxCfg.PinToDesktop = true; AppDataStore.Save(_config); ApplyPinMode(); };
            menu.Items.Add(pinDesktopMi);

            MenuItem topmostMi = new MenuItem { Header = L.T("pin_top"), IsCheckable = true, IsChecked = !_boxCfg.PinToDesktop };
            topmostMi.Click += delegate { _boxCfg.PinToDesktop = false; AppDataStore.Save(_config); ApplyPinMode(); };
            menu.Items.Add(topmostMi);

            MenuItem lockMi = new MenuItem { Header = L.T("lock_pos"), IsCheckable = true, IsChecked = _boxCfg.Locked };
            lockMi.Click += delegate
            {
                _boxCfg.Locked = !_boxCfg.Locked;
                _headerBar.Cursor = _boxCfg.Locked ? Cursors.Arrow : Cursors.SizeAll;
                AppDataStore.Save(_config);
            };
            menu.Items.Add(lockMi);

            MenuItem snapMi = new MenuItem { Header = L.T("reset_box_pos") };
            snapMi.Click += delegate { SnapToTopRight(); };
            menu.Items.Add(snapMi);

            MenuItem hideMi = new MenuItem { Header = L.T("close_filebox_hint") };
            hideMi.Click += delegate { _host.SetFileBoxVisible(false); };
            menu.Items.Add(hideMi);

            MenuItem langMenu = new MenuItem { Header = L.T("menu_language") };
            ThemeEngine.PopulateWpfLanguageMenu(langMenu, delegate(string code) { _host.ChangeLanguage(code); });
            menu.Items.Add(langMenu);

            MenuItem startupMi = new MenuItem { Header = L.T("startup"), IsCheckable = true, IsChecked = StartupHelper.IsEnabled() };
            startupMi.Click += delegate { StartupHelper.SetEnabled(!StartupHelper.IsEnabled()); };
            menu.Items.Add(startupMi);

            MenuItem refreshMi = new MenuItem { Header = L.T("refresh") };
            refreshMi.Click += delegate { _iconCache.Clear(); ReloadItems(); };
            menu.Items.Add(refreshMi);

            menu.Items.Add(new Separator());

            MenuItem settingsMi = new MenuItem { Header = L.T("tray_open_settings") };
            settingsMi.Click += delegate { _host.OpenSettingsWindow(0); };
            menu.Items.Add(settingsMi);

            MenuItem exitMi = new MenuItem { Header = L.T("exit_app") };
            exitMi.Click += delegate { _host.ExitAll(); };
            menu.Items.Add(exitMi);

            menu.PlacementTarget = IsVisible ? (UIElement)this : null;
            menu.IsOpen = true;
        }

        public void SetLocked(bool locked)
        {
            _boxCfg.Locked = locked;
            if (_headerBar != null) _headerBar.Cursor = (_boxCfg.SidebarMode || _boxCfg.Locked) ? Cursors.Arrow : Cursors.SizeAll;
            AppDataStore.Save(_config);
        }

        public void SetSortMode(string mode)
        {
            _boxCfg.SortMode = mode;
            AppDataStore.Save(_config);
            ReloadItems();
        }

        private void AddSortChoice(MenuItem parent, string label, string mode)
        {
            MenuItem mi = new MenuItem { Header = label, IsCheckable = true, IsChecked = string.Equals(_boxCfg.SortMode, mode, StringComparison.OrdinalIgnoreCase) };
            mi.Click += delegate { SetSortMode(mode); };
            parent.Items.Add(mi);
        }
    }
}
