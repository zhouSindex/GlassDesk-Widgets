using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public partial class FileBoxWindow : Window
    {
        private const double BoxWidth = 304.0;
        private const double BoxHeight = 384.0;

        private GlassDeskHost _host;
        private GlassDeskConfig _config;
        private FileBoxSettings _boxCfg;
        private HwndSource _hwndSource;
        private IntPtr _hwnd;

        private Border _outerGlassBorder;
        private FestivalVisualLayer _festivalLayer = new FestivalVisualLayer { Surface = OceanSurface.Files };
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
        private Canvas _gridPanel;
        private readonly DispatcherTimer _queryTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(65) };
        private string _lastQuery = "";
        private string _loadError;
        private string _displayPath;
        private string _watchedPath;
        private volatile int _scanVersion;
        private volatile bool _closed;
        private BoxIconQueue _icons;
        private List<StoredEntry> _filtered = new List<StoredEntry>();
        private readonly Dictionary<string, Border> _tiles = new Dictionary<string, Border>(StringComparer.OrdinalIgnoreCase);
        private int _firstRow = -1, _lastRow = -1;
        private double _lastWidth;
        private const double RowHeight = 98;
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
        private readonly IconLru _iconCache = new IconLru(16 * 1024 * 1024);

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

            _icons = new BoxIconQueue(Dispatcher);
            _queryTimer.Tick += delegate { ApplyQuery(); };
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
            RenderFilteredEntries();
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
            _closed = true;
            _scanVersion++;
            _queryTimer.Stop();
            _icons.Dispose();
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
    }
}
