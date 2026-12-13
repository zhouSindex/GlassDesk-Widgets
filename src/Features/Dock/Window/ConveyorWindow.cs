using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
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
    public partial class ConveyorWindow : Window
    {
        private const double BaseDockHeight = 92.0;
        private const double ReflectionDockHeight = 110.0;
        private const double ReflectionVisualHeight = 20.0;
        private int _cachedAdaptiveScalePercent = 100;

        public int EffectiveScalePercent
        {
            get
            {
                if (_dockCfg == null) return 100;
                int pct = _dockCfg.AutoScaleToScreen ? _cachedAdaptiveScalePercent : _dockCfg.ScalePercent;
                return Math.Max(60, Math.Min(150, pct));
            }
        }

        public double EffectiveScale
        {
            get { return EffectiveScalePercent / 100.0; }
        }

        private double ScaledReflectionVisualHeight
        {
            get { return Math.Max(10.0, Math.Round(ReflectionVisualHeight * EffectiveScale)); }
        }

        private double SlotPitch
        {
            get
            {
                double basePitch = (_dockCfg != null && _dockCfg.HideAppNames) ? 66.0 : 78.0;
                return Math.Max(42.0, Math.Round(basePitch * EffectiveScale));
            }
        }

        private static readonly SolidColorBrush SlotRestBg = CreateFrozenBrush(0, 255, 255, 255);
        private static readonly SolidColorBrush RunningDotBg = CreateFrozenBrush(225, 136, 214, 255);
        private static readonly SolidColorBrush RunningDotFg = CreateFrozenBrush(255, 96, 224, 255);
        private static readonly SolidColorBrush RunningDotBorder = CreateFrozenBrush(165, 255, 255, 255);
        private static readonly SolidColorBrush SlotHoverBg = CreateFrozenBrush(88, 255, 255, 255);
        private static readonly SolidColorBrush SlotHoverBorder = CreateFrozenBrush(145, 255, 255, 255);
        private static readonly SolidColorBrush SlotDragBg = CreateFrozenBrush(135, 255, 255, 255);
        private static readonly SolidColorBrush SlotDragBorder = CreateFrozenBrush(220, 255, 255, 255);
        private static readonly SolidColorBrush BtnHoverBg = CreateFrozenBrush(195, 255, 255, 255);
        private static readonly SolidColorBrush BtnHoverBorder = CreateFrozenBrush(230, 255, 255, 255);
        private static readonly SolidColorBrush SettingsHoverBg = CreateFrozenBrush(205, 255, 255, 255);
        private static readonly SolidColorBrush SettingsHoverBorder = CreateFrozenBrush(230, 126, 86, 212);
        private static readonly SolidColorBrush NineDotActiveBg = CreateFrozenBrush(215, 138, 102, 226);
        private static readonly SolidColorBrush NineDotActiveBorder = CreateFrozenBrush(240, 255, 255, 255);
        // 1/255 alpha with zero RGB (premultiplied 0x01000000): 100% hit-testable yet casts zero brightness on dark/OLED wallpapers
        private static readonly SolidColorBrush EdgeHitBrush = CreateFrozenBrush(1, 0, 0, 0);
        private static readonly LinearGradientBrush SharedWaterLineBrush = CreateFrozenWaterLineBrush();
        private static readonly CubicEase SharedEaseOut = CreateFrozenEase();

        private static SolidColorBrush CreateFrozenBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        private static LinearGradientBrush CreateFrozenWaterLineBrush()
        {
            LinearGradientBrush lb = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0, 0.5),
                EndPoint = new MediaPoint(1, 0.5)
            };
            lb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 0.0));
            lb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(148, 255, 255, 255), 0.5));
            lb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 255, 255, 255), 1.0));
            lb.Freeze();
            return lb;
        }

        private static CubicEase CreateFrozenEase()
        {
            CubicEase e = new CubicEase { EasingMode = EasingMode.EaseOut };
            e.Freeze();
            return e;
        }

        private GlassDeskHost _host;
        private GlassDeskConfig _config;
        private DockSettings _dockCfg;
        private HwndSource _hwndSource;
        private IntPtr _hwnd;

        private Border _outerGlassBorder;
        private Border _noiseLayer;
        private MediaImage _laceBorderImg;
        private Canvas _liquidGlintCanvas;
        private Border _liquidGlintSpot;
        private TranslateTransform _liquidGlintTf;
        private Border _liquidTopCaustic;
        private TranslateTransform _liquidCausticTf;
        private bool _liquidGlintActive = false;
        private double _glintCurX = 0, _glintCurY = 0;
        private double _glintTargetX = 0, _glintTargetY = 0;
        private double _glintOpacity = 0.0;
        private double _glintTargetOpacity = 0.0;
        private FestivalVisualLayer _festivalLayer = new FestivalVisualLayer();
        private Grid _mainGrid;
        private ColumnDefinition _leftGripCol;
        private ColumnDefinition _prevBtnCol;
        private ColumnDefinition _nextBtnCol;
        private ColumnDefinition _rightPadCol;
        private Border _dragGrip;
        private Border _nineDotSlotHighlight;
        private StarryHoverOverlayElement _nineDotStarryHover;
        private BtthHoverRingElement _nineDotBtthHover;
        private Border _nineDotBtn;
        private ScaleTransform _nineDotScale;
        private Grid _nineDotGrid;
        private Grid _nineDotReflBox;
        private Border _nineDotReflTile;
        private readonly Border[] _nineDotReflCells = new Border[9];
        private Border _nineDotWaterLine;
        private TextBlock _nineDotLabel;
        private Border _nineDotDivider;
        private bool _nineDotHovered = false;
        private readonly Border[] _nineDotCells = new Border[9];
        private bool _gripPointerDown = false;
        private bool _gripDraggedWindow = false;
        private bool _suppressNextNineDotClick = false;
        private NativeMethods.WIN32_POINT _gripDownCursorPx;
        private bool _isAllIconsPopupOpen = false;
        private AllIconsPopupWindow _allIconsPopup;
        private Border _collapseDrawerBtn;
        private System.Windows.Shapes.Path _collapseDrawerIcon;
        private Border _settingsBtn;
        private System.Windows.Shapes.Path _settingsBtnIcon;
        private DispatcherTimer _chromeHideTimer;
        private DispatcherTimer _pagePillHideTimer;
        private DispatcherTimer _runningDotTimer;
        private AppWindowPickerPopup _activeWindowPicker;
        private bool _chromeVisible = false;
        private Border _nameBadgeBorder;
        private TextBlock _nameBadgeText;
        private Border _leftResizeEdge;
        private Border _rightResizeEdge;
        private sealed class ReorderSnapshotEntry
        {
            public DockItemConfig Item;
            public bool IsPinned;
        }

        private Border _pageIndicatorPill;
        private TextBlock _pageIndicatorText;
        private Border _undoReorderPill;
        private TextBlock _undoReorderText;
        private DispatcherTimer _undoPillHideTimer;
        private Grid _conveyorHost;
        private Canvas _pinnedCanvas;
        private Border _pinnedDivider;
        private Grid _scrollViewport;
        private Canvas _trackCanvas;
        private Border _dropOverlay;
        private TextBlock _dropOverlayText;
        private TextBlock _emptyHint;

        private List<ConveyorSlot> _pinnedSlots = new List<ConveyorSlot>();
        private List<ConveyorSlot> _slots = new List<ConveyorSlot>();
        private readonly DockOrderIndex _unpinnedOrder = new DockOrderIndex();
        private readonly DockOrderIndex _pinnedOrder = new DockOrderIndex();
        private List<DockItemConfig> _unpinnedItems = new List<DockItemConfig>();
        private List<DockItemConfig> _pinnedItems = new List<DockItemConfig>();
        private Stack<List<ReorderSnapshotEntry>> _reorderUndoStack = new Stack<List<ReorderSnapshotEntry>>();
        private List<ReorderSnapshotEntry> _reorderPreDragSnapshot = null;
        private bool _reorderChangedDuringDrag = false;
        private bool _isFullscreenSuppressed = false;
        private bool _lastEffectiveReflVisible = false;
        private string _lastEffectiveReflQuality = "medium";
        private readonly IconLru _iconCache = new IconLru(4 * 1024 * 1024);
        private readonly IconLru _reflectionCache = new IconLru(2 * 1024 * 1024);

        private double _totalTrackWidth = 0;
        private double _scrollOffset = 0;
        private double _currentSpeed = 0;
        private double _wheelBoost = 0;
        private int _realizedStart = -1;
        private int _currentPage = 0;
        private int _itemsPerPage = 1;
        private int _totalPages = 1;
        private double _pageSlideOffset = 0;
        private string _btthSelectedItemPath = null;
        private double _pageFadeProgress = 1.0;
        private double _lastWheelPageTime = -10.0;
        private bool _isMouseOverDock = false;
        private bool _isContextMenuOpen = false;
        private Stopwatch _stopwatch = new Stopwatch();
        private double _lastFrameTime = 0;
        private double _lastHighWaveUpdate = 0;
        private double _lastMediumWaveUpdate = 0;
        private bool _isDraggingWindow = false;
        private bool _btthQuakeActive = false;
        private double _btthQuakeElapsed = 0.0;
        private double _btthQuakeBaseLeft = 0.0;
        private double _btthQuakeBaseTop = 0.0;
        private bool _themeDirtyWhileHidden = false;
        private MediaBrush _currentPrimaryTextBrush = MediaBrushes.White;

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
        private bool _easterIconsHidden = false;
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

        private DockVisualDraft _livePreviewDraft = null;
        private ThemeSettings _liveGlobalThemePreview = null;
        private bool _livePreviewOverwriteAll = false;
        private readonly DockSettings _previewScratchDock = new DockSettings();

        public DockSettings DockCfg { get { return _dockCfg; } }

        private bool FollowsFestival
        {
            get
            {
                if (_livePreviewDraft != null) return _livePreviewOverwriteAll || !_livePreviewDraft.UseCustomStyle;
                return !_dockCfg.UseCustomStyle;
            }
        }

        private MediaBrush _btnRestBg = new SolidColorBrush(MediaColor.FromArgb(115, 255, 255, 255));
        private MediaBrush _btnRestBorder = new SolidColorBrush(MediaColor.FromArgb(165, 255, 255, 255));

        private bool IsPagedMode
        {
            get { return !_dockCfg.LoopScrolling && _dockCfg.StaticPagedMode; }
        }

        public ConveyorWindow(GlassDeskHost host, DockSettings dockCfg)
        {
            _host = host;
            _config = host.Config;
            _dockCfg = dockCfg ?? _config.Dock;

            Title = L.T("app_name") + " · " + (_dockCfg.Name ?? L.T("dock_title"));
            _cachedAdaptiveScalePercent = DisplayPositionHelper.ComputeAdaptiveDockScalePercent(SystemParameters.WorkArea);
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
            PreviewMouseMove += OnDockPreviewMouseMove;
            PreviewMouseWheel += OnDockMouseWheel;
            PreviewKeyDown += OnDockPreviewKeyDown;
            PreviewDragEnter += OnDockDragEnter;
            PreviewDragOver += OnDockDragOver;
            PreviewDragLeave += OnDockDragLeave;
            PreviewDrop += OnDockDrop;
            MouseRightButtonUp += OnDockRightClick;
            LocationChanged += OnDockLocationChanged;
            SizeChanged += delegate
            {
                if (_isResizingWidth) return;
                ApplyCornerRadius();
                SyncFrameDecor();
            };
            RenderPerformance.SettingsChanged += OnPerformanceSettingsChanged;
        }

        public IntPtr WindowHandlePublic
        {
            get { return _hwnd; }
        }

        public bool CanUndoReorder
        {
            get { return _reorderUndoStack.Count > 0; }
        }

        public void SetFullscreenSuppressed(bool suppressed)
        {
            if (_isFullscreenSuppressed == suppressed) return;
            _isFullscreenSuppressed = suppressed;
            ApplyPinMode();
            UpdateRenderingLoopState();
        }

        private void OnPerformanceSettingsChanged()
        {
            bool effVis = RenderPerformance.IsReflectionVisibleForDock(EffectiveVisualDock);
            string effQ = RenderPerformance.GetEffectiveReflectionQuality(EffectiveVisualDock);
            bool needRebuild = (effVis != _lastEffectiveReflVisible) ||
                (effVis && !string.Equals(effQ, _lastEffectiveReflQuality, StringComparison.OrdinalIgnoreCase));
            if (needRebuild)
            {
                Height = CurrentDockHeight;
                RebuildTrackPreservingScroll();
            }
            ApplyTheme(false);
            UpdateRenderingLoopState();
        }

        public void ForceClose()
        {
            _allowClose = true;
            RenderPerformance.SettingsChanged -= OnPerformanceSettingsChanged;
            if (_allIconsPopup != null)
            {
                _allIconsPopup.ForceClose();
                _allIconsPopup = null;
            }
            if (_activeWindowPicker != null)
            {
                _activeWindowPicker.CloseSafely();
                _activeWindowPicker = null;
            }
            if (_runningDotTimer != null)
            {
                _runningDotTimer.Stop();
                _runningDotTimer = null;
            }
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
            if (BtthStageWindow.IsAnyActive) BtthStageWindow.CancelActiveImmediately();
            Close();
        }

        private void OnWindowSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            _hwndSource = HwndSource.FromHwnd(_hwnd);
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProc);
                UpdateBinWatcher();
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
            UpdateRenderingLoopState();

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
            if (_reorderSlot != null) CancelReorder();
            if (_binWatcher != null) { _binWatcher.Dispose(); _binWatcher = null; }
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
                FrameClock.Release(this);
                _renderingHooked = false;
            }
            if (_hwnd != IntPtr.Zero)
            {
                NativeMethods.InvalidateWindowCache(_hwnd);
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

        public void ApplyPinMode()
        {
            bool effectivePinDesktop = _dockCfg.PinToDesktop || (_isFullscreenSuppressed && RenderPerformance.AvoidFullscreenFocus);
            if (_drawerHandle != null)
            {
                _drawerHandle.ApplyPinMode(effectivePinDesktop);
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

        public void ApplyLanguage()
        {
            Title = L.T("dock_title");
            UpdateLeftGripModeVisual();
            if (_emptyHint != null) _emptyHint.Text = L.T("dock_empty");
            if (_dropOverlayText != null) _dropOverlayText.Text = L.T("dock_drop_hint");
            if (_nineDotLabel != null) _nineDotLabel.Text = L.T("dock_all_apps");
            if (_pageIndicatorPill != null) _pageIndicatorPill.ToolTip = L.T("paged_wheel_tip");
            if (_collapseDrawerBtn != null) _collapseDrawerBtn.ToolTip = L.T("dock_btn_collapse");
            if (_settingsBtn != null) _settingsBtn.ToolTip = L.T("btn_settings_tip");
            if (_nameBadgeBorder != null) _nameBadgeBorder.ToolTip = L.T("dock_badge_tip");
            if (_leftResizeEdge != null) _leftResizeEdge.ToolTip = L.T("dock_resize_tip");
            if (_rightResizeEdge != null) _rightResizeEdge.ToolTip = L.T("dock_resize_tip");
            if (_drawerHandle != null) _drawerHandle.ApplyLanguage();
            RebuildTrackPreservingScroll();
            if (_allIconsPopup != null) _allIconsPopup.ApplyLanguage();
            for (int i = 0; i < _slots.Count; i++)
            {
                _slots[i].Root.ToolTip = L.F("dock_icon_tip", _slots[i].Item.DisplayName);
            }
        }
    }
}
