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
        public Border RunningDot { get; set; }
        public BtthHoverRingElement BtthHover { get; set; }
        public double BaseX { get; set; }
    }

    public class ConveyorWindow : Window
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
        private List<DockItemConfig> _unpinnedItems = new List<DockItemConfig>();
        private List<DockItemConfig> _pinnedItems = new List<DockItemConfig>();
        private Stack<List<ReorderSnapshotEntry>> _reorderUndoStack = new Stack<List<ReorderSnapshotEntry>>();
        private List<ReorderSnapshotEntry> _reorderPreDragSnapshot = null;
        private bool _reorderChangedDuringDrag = false;
        private bool _isFullscreenSuppressed = false;
        private bool _lastEffectiveReflVisible = false;
        private string _lastEffectiveReflQuality = "medium";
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

        private DockSettings EffectiveVisualDock
        {
            get
            {
                if (_livePreviewDraft == null) return _dockCfg;
                _previewScratchDock.WaterReflection = _livePreviewDraft.WaterReflection;
                _previewScratchDock.ReflectionQuality = _livePreviewDraft.ReflectionQuality;
                _previewScratchDock.CornerRadius = _livePreviewDraft.CornerRadius;
                return _previewScratchDock;
            }
        }

        private double EffectiveCornerRadius
        {
            get
            {
                double raw = (_livePreviewDraft != null) ? _livePreviewDraft.CornerRadius : _dockCfg.CornerRadius;
                return Math.Round(raw * EffectiveScale, 1);
            }
        }

        public void SetLivePreviewDraft(DockVisualDraft dv, ThemeSettings globalTheme, bool overwriteAll, bool fastDraft)
        {
            if (dv == null)
            {
                ClearLivePreviewDraft();
                return;
            }
            bool prevReflVis = RenderPerformance.IsReflectionVisibleForDock(EffectiveVisualDock);
            string prevReflQ = RenderPerformance.GetEffectiveReflectionQuality(EffectiveVisualDock);
            double prevW = Width;

            _livePreviewDraft = new DockVisualDraft
            {
                DockId = dv.DockId,
                UseCustomStyle = overwriteAll ? false : dv.UseCustomStyle,
                LocalTheme = (dv.LocalTheme != null) ? dv.LocalTheme.Clone() : null,
                CornerRadius = dv.CornerRadius,
                Width = dv.Width,
                WaterReflection = dv.WaterReflection,
                ReflectionQuality = dv.ReflectionQuality
            };
            _liveGlobalThemePreview = (globalTheme != null) ? globalTheme.Clone() : null;
            _livePreviewOverwriteAll = overwriteAll;

            double targetW = Math.Max(300.0, Math.Round(dv.Width));
            bool widthChanged = Math.Abs(targetW - prevW) > 0.5;
            if (widthChanged)
            {
                double center = Left + Width * 0.5;
                bool prevResize = _isResizingWidth;
                _isResizingWidth = true;
                try
                {
                    Width = targetW;
                    if (_dockCfg.DrawerMode)
                    {
                        Rect wa = NativeMethods.GetPrimaryWorkAreaDip(this);
                        Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);
                    }
                    else
                    {
                        Left = Math.Round(center - Width * 0.5);
                    }
                }
                finally { _isResizingWidth = prevResize; }
            }

            bool nextReflVis = RenderPerformance.IsReflectionVisibleForDock(EffectiveVisualDock);
            string nextReflQ = RenderPerformance.GetEffectiveReflectionQuality(EffectiveVisualDock);
            bool needRebuild = (nextReflVis != prevReflVis)
                || (nextReflVis && !string.Equals(nextReflQ, prevReflQ, StringComparison.OrdinalIgnoreCase))
                || (widthChanged && !fastDraft);

            if (needRebuild)
            {
                Height = CurrentDockHeight;
                RebuildTrackPreservingScroll();
            }
            else if (widthChanged)
            {
                LayoutSlots();
            }

            ApplyTheme(fastDraft);
            UpdateRenderingLoopState();
        }

        public void ClearLivePreviewDraft()
        {
            if (_livePreviewDraft == null && _liveGlobalThemePreview == null)
            {
                // Still refresh theme when festival preview ends
                ApplyTheme(false);
                UpdateRenderingLoopState();
                return;
            }
            bool prevReflVis = RenderPerformance.IsReflectionVisibleForDock(EffectiveVisualDock);
            string prevReflQ = RenderPerformance.GetEffectiveReflectionQuality(EffectiveVisualDock);
            double prevW = Width;

            _livePreviewDraft = null;
            _liveGlobalThemePreview = null;
            _livePreviewOverwriteAll = false;

            double origW = Math.Max(300.0, Math.Round(_dockCfg.Width));
            bool widthChanged = Math.Abs(origW - prevW) > 0.5;
            if (widthChanged)
            {
                bool prevResize = _isResizingWidth;
                _isResizingWidth = true;
                try
                {
                    Width = origW;
                    if (_dockCfg.DrawerMode)
                    {
                        Rect wa = NativeMethods.GetPrimaryWorkAreaDip(this);
                        Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);
                    }
                    else if (_dockCfg.Left > -90000)
                    {
                        Left = _dockCfg.Left;
                    }
                }
                finally { _isResizingWidth = prevResize; }
            }

            bool nextReflVis = RenderPerformance.IsReflectionVisibleForDock(_dockCfg);
            string nextReflQ = RenderPerformance.GetEffectiveReflectionQuality(_dockCfg);
            if (widthChanged || nextReflVis != prevReflVis ||
                (nextReflVis && !string.Equals(nextReflQ, prevReflQ, StringComparison.OrdinalIgnoreCase)))
            {
                Height = CurrentDockHeight;
                RebuildTrackPreservingScroll();
            }
            ApplyTheme(false);
            UpdateRenderingLoopState();
        }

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

        public double CurrentDockHeightPublic
        {
            get { return CurrentDockHeight; }
        }

        private double CurrentDockHeight
        {
            get
            {
                bool effRefl = RenderPerformance.IsReflectionVisibleForDock(EffectiveVisualDock);
                double baseH;
                if (_dockCfg != null && _dockCfg.HideAppNames)
                {
                    baseH = effRefl ? 94.0 : 74.0;
                }
                else
                {
                    baseH = effRefl ? ReflectionDockHeight : BaseDockHeight;
                }
                return Math.Max(48.0, Math.Round(baseH * EffectiveScale));
            }
        }

        public int ComputeAdaptiveScaleForCurrentScreen()
        {
            Rect wa;
            try
            {
                wa = IsLoaded
                    ? DisplayPositionHelper.GetWorkAreaForRectDip(Left, Top, Width, Height, this)
                    : NativeMethods.GetPrimaryWorkAreaDip(this);
            }
            catch
            {
                wa = SystemParameters.WorkArea;
            }
            return DisplayPositionHelper.ComputeAdaptiveDockScalePercent(wa);
        }

        public void RefreshAdaptiveScaleIfNeeded()
        {
            if (_dockCfg == null) return;
            int nextAuto = ComputeAdaptiveScaleForCurrentScreen();
            bool changed = (nextAuto != _cachedAdaptiveScalePercent);
            _cachedAdaptiveScalePercent = nextAuto;
            if (changed && _dockCfg.AutoScaleToScreen)
            {
                ApplyScaleVisuals(false);
            }
        }

        public void SetScaleSettings(bool autoScale, int scalePercent, bool fastDraft)
        {
            if (_dockCfg == null) return;
            _dockCfg.AutoScaleToScreen = autoScale;
            _dockCfg.ScalePercent = Math.Max(60, Math.Min(150, scalePercent));
            _cachedAdaptiveScalePercent = ComputeAdaptiveScaleForCurrentScreen();
            ApplyScaleVisuals(fastDraft);
            if (!fastDraft) AppDataStore.SaveDeferred(_config, 180);
        }

        private void ApplyScaleVisuals(bool fastDraft)
        {
            double sc = EffectiveScale;
            double oldH = Height;
            double newH = CurrentDockHeight;
            Height = newH;
            if (IsLoaded && !_dockCfg.DrawerMode && Math.Abs(newH - oldH) > 0.5)
            {
                // Keep bottom-anchored or center-anchored cleanly inside work area when height changes
                Rect wa = DisplayPositionHelper.GetWorkAreaForRectDip(Left, Top, Width, newH, this);
                if (Top + newH > wa.Bottom)
                {
                    Top = Math.Max(wa.Top, wa.Bottom - newH);
                    _dockCfg.Top = Top;
                }
            }
            double btnScale = Math.Max(0.82, Math.Min(1.25, sc));
            double btnSz = Math.Round(23.0 * btnScale);
            if (_settingsBtn != null)
            {
                _settingsBtn.Width = btnSz;
                _settingsBtn.Height = btnSz;
                _settingsBtn.CornerRadius = new CornerRadius(btnSz * 0.5);
            }
            if (_collapseDrawerBtn != null)
            {
                _collapseDrawerBtn.Width = btnSz;
                _collapseDrawerBtn.Height = btnSz;
                _collapseDrawerBtn.CornerRadius = new CornerRadius(btnSz * 0.5);
                _collapseDrawerBtn.Margin = new Thickness(0, 5, Math.Round(btnSz + 11.0), 0);
            }
            // Keep left 9-grid Launchpad column and icon proportionally scaled in real time (even during fastDraft drag!)
            if (_leftGripCol != null)
            {
                double visualR = EffectiveCornerRadius;
                bool isSideless = (ActiveTheme != null && string.Equals(ActiveTheme.BorderMode, "sideless", StringComparison.OrdinalIgnoreCase));
                double extraLeft = isSideless ? 8.0 : Math.Max(4.0, Math.Round(visualR * 0.34));
                _leftGripCol.Width = new GridLength(Math.Round(SlotPitch + extraLeft));
            }
            UpdateNineDotSlotLayout();
            if (!fastDraft)
            {
                RebuildTrackPreservingScroll();
                ApplyTheme(false);
                SyncFrameDecor();
            }
            else
            {
                RebuildTrackPreservingScroll();
                SyncFrameDecor();
            }
        }

        public void SetHideAppNames(bool hide)
        {
            if (_dockCfg.HideAppNames == hide) return;
            _dockCfg.HideAppNames = hide;
            AppDataStore.SaveDeferred(_config, 200);
            Height = CurrentDockHeight;
            RebuildTrackPreservingScroll();
            ApplyTheme(false);
            if (_allIconsPopup != null && _allIconsPopup.IsPopupOpenOrOpening)
            {
                _allIconsPopup.RefreshIfOpen();
            }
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

        public void EnsureVisibleOnConnectedMonitors(bool forcePrimary)
        {
            if (_dockCfg == null) return;
            RefreshAdaptiveScaleIfNeeded();
            if (_dockCfg.DrawerMode)
            {
                Rect wa = NativeMethods.GetPrimaryWorkAreaDip(this);
                double maxW = Math.Max(300.0, wa.Width - 24.0);
                if (Width > maxW)
                {
                    Width = Math.Round(maxW);
                    _dockCfg.Width = Width;
                    RebuildTrackPreservingScroll();
                }
                Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);
                if (_drawerExpanded && IsVisible)
                {
                    Top = GetDrawerExpandedTop(wa);
                    SyncFrameDecor();
                }
                if (_drawerHandle != null)
                {
                    _drawerHandle.ConfigurePosition(wa);
                }
                return;
            }

            if (forcePrimary)
            {
                Rect pri = NativeMethods.GetPrimaryWorkAreaDip(this);
                double maxW = Math.Max(300.0, pri.Width - 24.0);
                if (Width > maxW)
                {
                    Width = Math.Round(maxW);
                    _dockCfg.Width = Width;
                    RebuildTrackPreservingScroll();
                }
                Left = Math.Round(pri.Left + Math.Max(0.0, (pri.Width - Width) * 0.5));
                Top = Math.Round(Math.Max(pri.Top + 14.0, Math.Min(pri.Bottom - Height - 14.0, Top)));
                if (Top < pri.Top || Top + Height > pri.Bottom) Top = pri.Top + 34.0;
                _dockCfg.Left = Left;
                _dockCfg.Top = Top;
                AppDataStore.SaveDeferred(_config, 200);
                SyncFrameDecor();
                return;
            }

            Rect clamped = NativeMethods.ClampRectToConnectedWorkArea(Left, Top, Width, Height, this, 80.0);
            bool sizeChanged = Math.Abs(clamped.Width - Width) > 2.0 && clamped.Width >= 300.0;
            bool posChanged = Math.Abs(clamped.Left - Left) > 1.0 || Math.Abs(clamped.Top - Top) > 1.0;
            if (sizeChanged)
            {
                Width = Math.Round(clamped.Width);
                _dockCfg.Width = Width;
                RebuildTrackPreservingScroll();
            }
            if (posChanged)
            {
                Left = clamped.Left;
                Top = clamped.Top;
                _dockCfg.Left = Left;
                _dockCfg.Top = Top;
                AppDataStore.SaveDeferred(_config, 250);
                SyncFrameDecor();
            }
        }

        private List<ReorderSnapshotEntry> CaptureOrderSnapshot()
        {
            List<ReorderSnapshotEntry> snap = new List<ReorderSnapshotEntry>();
            if (_dockCfg == null || _dockCfg.Items == null) return snap;
            for (int i = 0; i < _dockCfg.Items.Count; i++)
            {
                DockItemConfig it = _dockCfg.Items[i];
                if (it == null) continue;
                snap.Add(new ReorderSnapshotEntry { Item = it, IsPinned = it.IsPinned });
            }
            return snap;
        }

        private void PushReorderUndoSnapshot(List<ReorderSnapshotEntry> snapshot)
        {
            if (snapshot == null || snapshot.Count == 0) return;
            if (_reorderUndoStack.Count >= 20)
            {
                List<List<ReorderSnapshotEntry>> keep = new List<List<ReorderSnapshotEntry>>(_reorderUndoStack);
                keep.Reverse();
                while (keep.Count >= 20) keep.RemoveAt(0);
                _reorderUndoStack.Clear();
                for (int i = 0; i < keep.Count; i++) _reorderUndoStack.Push(keep[i]);
            }
            _reorderUndoStack.Push(snapshot);
        }

        public bool UndoLastReorder()
        {
            if (_reorderUndoStack.Count == 0 || _dockCfg == null || _dockCfg.Items == null) return false;
            List<ReorderSnapshotEntry> snap = _reorderUndoStack.Pop();
            List<DockItemConfig> restored = new List<DockItemConfig>();
            for (int i = 0; i < snap.Count; i++)
            {
                ReorderSnapshotEntry e = snap[i];
                if (e.Item != null && _dockCfg.Items.Contains(e.Item))
                {
                    e.Item.IsPinned = e.IsPinned;
                    restored.Add(e.Item);
                }
            }
            // Keep any item added after the snapshot at the tail so nothing is ever lost
            for (int i = 0; i < _dockCfg.Items.Count; i++)
            {
                DockItemConfig cur = _dockCfg.Items[i];
                if (cur != null && !restored.Contains(cur))
                {
                    restored.Add(cur);
                }
            }
            _dockCfg.Items.Clear();
            _dockCfg.Items.AddRange(restored);
            AppDataStore.Save(_config);
            HideUndoReorderPill();
            RebuildTrackPreservingScroll();
            return true;
        }

        public void ToggleItemPinned(DockItemConfig item)
        {
            if (item == null || _dockCfg == null || _dockCfg.Items == null) return;
            PushReorderUndoSnapshot(CaptureOrderSnapshot());
            item.IsPinned = !item.IsPinned;
            NormalizePinnedOrdering();
            AppDataStore.Save(_config);
            RebuildTrackPreservingScroll();
            FlashUndoReorderPill();
        }

        private void NormalizePinnedOrdering()
        {
            if (_dockCfg == null || _dockCfg.Items == null) return;
            List<DockItemConfig> pinned = new List<DockItemConfig>();
            List<DockItemConfig> unpinned = new List<DockItemConfig>();
            for (int i = 0; i < _dockCfg.Items.Count; i++)
            {
                DockItemConfig it = _dockCfg.Items[i];
                if (it == null) continue;
                if (it.IsPinned) pinned.Add(it);
                else unpinned.Add(it);
            }
            _dockCfg.Items.Clear();
            _dockCfg.Items.AddRange(pinned);
            _dockCfg.Items.AddRange(unpinned);
        }

        private void OnDockPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Z && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                if (UndoLastReorder())
                {
                    e.Handled = true;
                }
            }
        }

        private void FlashUndoReorderPill()
        {
            if (_undoReorderPill == null || _reorderUndoStack.Count == 0) return;
            if (_undoReorderText != null) _undoReorderText.Text = L.T("dock_reorder_undo_toast");
            _undoReorderPill.Visibility = Visibility.Visible;
            _undoReorderPill.IsHitTestVisible = true;
            DoubleAnimation fadeIn = new DoubleAnimation(0.95, TimeSpan.FromMilliseconds(130)) { EasingFunction = SharedEaseOut };
            RenderPerformance.ApplyAnimationFrameRate(fadeIn);
            _undoReorderPill.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            if (_undoPillHideTimer == null)
            {
                _undoPillHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.5) };
                _undoPillHideTimer.Tick += delegate
                {
                    _undoPillHideTimer.Stop();
                    HideUndoReorderPill();
                };
            }
            _undoPillHideTimer.Stop();
            _undoPillHideTimer.Start();
        }

        private void HideUndoReorderPill()
        {
            if (_undoPillHideTimer != null) _undoPillHideTimer.Stop();
            if (_undoReorderPill == null) return;
            _undoReorderPill.IsHitTestVisible = false;
            _undoReorderPill.BeginAnimation(UIElement.OpacityProperty, null);
            _undoReorderPill.Opacity = 0.0;
            _undoReorderPill.Visibility = Visibility.Collapsed;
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

        private ThemeSettings ActiveTheme
        {
            get
            {
                if (_livePreviewDraft != null)
                {
                    if (!_livePreviewOverwriteAll && _livePreviewDraft.UseCustomStyle && _livePreviewDraft.LocalTheme != null)
                    {
                        return _livePreviewDraft.LocalTheme;
                    }
                    if (_liveGlobalThemePreview != null) return _liveGlobalThemePreview;
                }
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
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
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
            _emptyHint.FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI");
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
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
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
                _host.OpenSettingsWindow(0, _dockCfg.Id);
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

        private Border CreateEdgeResizeHandle(bool isLeft)
        {
            Border edge = new Border
            {
                Width = 9,
                Background = EdgeHitBrush,
                HorizontalAlignment = isLeft ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Stretch,
                Cursor = Cursors.SizeWE,
                ToolTip = L.T("dock_resize_tip")
            };
            edge.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                NativeMethods.WIN32_POINT pt;
                if (!NativeMethods.GetCursorPos(out pt)) return;
                DismissAllIconsPopup(false);
                double dpiX, dpiY;
                GetMonitorDpi(out dpiX, out dpiY);
                _isResizingWidth = true;
                _resizeIsLeft = isLeft;
                _resizeStartDipX = pt.X / dpiX;
                _resizeOrigLeft = Left;
                _resizeOrigWidth = Width;
                // Temporarily disable DWM rectangular blur-behind during resize to prevent Win11 rubber-band lag
                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                }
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
                    // Existing frozen brush GPU-stretches smoothly during drag; full SDF/DWM crisp rebuild runs on release!
                    if (_frameDecor != null && _frameDecor.IsVisible)
                    {
                        _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
                    }
                }
                ev.Handled = true;
            };
            Action completeResize = delegate
            {
                if (!_isResizingWidth) return;
                _isResizingWidth = false;
                _dockCfg.Width = Math.Round(Width);
                if (!_dockCfg.DrawerMode) _dockCfg.Left = Left;
                AppDataStore.SaveDeferred(_config, 150);
                RebuildTrack();
                ApplyTheme(false);
                _host.NotifySettingsChanged();
            };
            edge.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                if (edge.IsMouseCaptured) edge.ReleaseMouseCapture();
                completeResize();
                ev.Handled = true;
            };
            edge.LostMouseCapture += delegate
            {
                completeResize();
            };
            return edge;
        }

        public void RefreshNameBadge()
        {
            Title = L.T("app_name") + " · " + (_dockCfg.Name ?? L.T("dock_title"));
            if (_nameBadgeText != null) _nameBadgeText.Text = _dockCfg.Name ?? L.T("dock_default_name");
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

        private void PositionWindow()
        {
            Rect workArea = NativeMethods.GetPrimaryWorkAreaDip(this);
            if (_dockCfg.Left < -90000 || _dockCfg.Top < -90000)
            {
                double maxW = Math.Max(420.0, workArea.Width - 48.0);
                if (Width > maxW)
                {
                    Width = Math.Round(maxW);
                    _dockCfg.Width = Width;
                }
                if (_dockCfg.RelWorkX >= 0.0 && _dockCfg.RelWorkY >= 0.0)
                {
                    double rx, ry;
                    DisplayPositionHelper.RestoreFromRelative(_dockCfg.RelWorkX, _dockCfg.RelWorkY, Width, Height, workArea, out rx, out ry);
                    Left = Math.Round(rx);
                    Top = Math.Round(ry);
                }
                else
                {
                    Left = Math.Round(workArea.Left + (workArea.Width - Width) / 2.0);
                    Top = workArea.Top + 34.0;
                }
            }
            else
            {
                Rect clamped = NativeMethods.ClampRectToConnectedWorkArea(_dockCfg.Left, _dockCfg.Top, Width, Height, this, 80.0);
                Left = clamped.Left;
                Top = clamped.Top;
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
            if (_collapseDrawerBtn != null) _collapseDrawerBtn.Visibility = _dockCfg.DrawerMode ? Visibility.Visible : Visibility.Collapsed;
            if (_dragGrip != null)
            {
                _dragGrip.Cursor = Cursors.Hand;
                _dragGrip.ToolTip = (_dockCfg.DrawerMode || _dockCfg.Locked)
                    ? L.T("dock_grip_tip_locked")
                    : L.T("dock_grip_tip");
            }
            UpdateNineDotVisualState();
        }

        private void AnimateNineDotScale(double target)
        {
            if (_nineDotScale == null) return;
            DoubleAnimation ax = new DoubleAnimation(target, TimeSpan.FromMilliseconds(130)) { EasingFunction = SharedEaseOut };
            DoubleAnimation ay = new DoubleAnimation(target, TimeSpan.FromMilliseconds(130)) { EasingFunction = SharedEaseOut };
            RenderPerformance.ApplyAnimationFrameRate(ax);
            RenderPerformance.ApplyAnimationFrameRate(ay);
            _nineDotScale.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            _nineDotScale.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }

        private void UpdateNineDotSlotLayout()
        {
            if (_nineDotBtn == null) return;
            bool hideNames = (_dockCfg != null && _dockCfg.HideAppNames);
            bool showRefl = RenderPerformance.IsReflectionVisibleForDock(EffectiveVisualDock);
            double sc = EffectiveScale;
            double iconPx = Math.Round((hideNames ? 46.0 : 40.0) * sc);
            double cornerPx = Math.Max(4.0, Math.Round((hideNames ? 12.5 : 11.0) * sc, 1));
            double dotSz = Math.Max(2.2, Math.Round((hideNames ? 5.2 : 4.6) * sc, 2));
            double dotPitch = Math.Max(3.6, Math.Round((hideNames ? 8.1 : 7.2) * sc, 2));
            double gridSz = dotPitch * 2.0 + dotSz;

            _nineDotBtn.Width = iconPx;
            _nineDotBtn.Height = iconPx;
            _nineDotBtn.CornerRadius = new CornerRadius(cornerPx);
            _nineDotBtn.BorderThickness = new Thickness(Math.Max(0.8, Math.Round(1.2 * sc, 2)));
            _nineDotBtn.Margin = hideNames
                ? (showRefl ? new Thickness(0, Math.Round(3.0 * sc), 0, 0) : new Thickness(0))
                : (showRefl ? new Thickness(0, Math.Round(3.0 * sc), 0, 0) : new Thickness(0, Math.Round(4.0 * sc), 0, Math.Round(3.0 * sc)));

            if (_nineDotSlotHighlight != null)
            {
                _nineDotSlotHighlight.CornerRadius = new CornerRadius(Math.Round(12.0 * sc));
                _nineDotSlotHighlight.Margin = new Thickness(Math.Round(4.0 * sc), Math.Round(6.0 * sc), Math.Round(8.0 * sc), Math.Round(6.0 * sc));
            }
            if (_nineDotGrid != null)
            {
                _nineDotGrid.Width = gridSz;
                _nineDotGrid.Height = gridSz;
            }
            for (int r = 0; r < 3; r++)
            {
                for (int c = 0; c < 3; c++)
                {
                    int idx = r * 3 + c;
                    if (_nineDotCells[idx] != null)
                    {
                        _nineDotCells[idx].Width = dotSz;
                        _nineDotCells[idx].Height = dotSz;
                        _nineDotCells[idx].CornerRadius = new CornerRadius(dotSz * 0.34);
                        _nineDotCells[idx].Margin = new Thickness(c * dotPitch, r * dotPitch, 0, 0);
                    }
                    if (_nineDotReflCells[idx] != null)
                    {
                        _nineDotReflCells[idx].Width = dotSz;
                        _nineDotReflCells[idx].Height = dotSz;
                        _nineDotReflCells[idx].CornerRadius = new CornerRadius(dotSz * 0.34);
                        _nineDotReflCells[idx].Margin = new Thickness(c * dotPitch, r * dotPitch, 0, 0);
                    }
                }
            }

            if (_nineDotReflBox != null)
            {
                _nineDotReflBox.Width = iconPx + Math.Round(4.0 * sc);
                _nineDotReflBox.Height = ScaledReflectionVisualHeight;
                _nineDotReflBox.Margin = hideNames ? new Thickness(0, -1, 0, 0) : new Thickness(0, -1, 0, 1);
                _nineDotReflBox.Visibility = showRefl ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_nineDotReflTile != null)
            {
                _nineDotReflTile.Width = iconPx;
                _nineDotReflTile.Height = iconPx;
                _nineDotReflTile.CornerRadius = new CornerRadius(cornerPx);
                Grid rg = _nineDotReflTile.Child as Grid;
                if (rg != null) { rg.Width = gridSz; rg.Height = gridSz; }
            }
            if (_nineDotWaterLine != null)
            {
                _nineDotWaterLine.Width = Math.Round(iconPx * 0.88);
            }
            if (_nineDotLabel != null)
            {
                _nineDotLabel.Text = L.T("dock_all_apps");
                _nineDotLabel.FontSize = Math.Max(9.0, Math.Round(11.2 * sc, 1));
                _nineDotLabel.FontFamily = L.GetUiFontFamily();
                _nineDotLabel.MaxWidth = SlotPitch - Math.Round(10.0 * sc);
                _nineDotLabel.Visibility = hideNames ? Visibility.Collapsed : Visibility.Visible;
            }
            if (_nineDotDivider != null)
            {
                _nineDotDivider.Height = Math.Max(22.0, CurrentDockHeight - Math.Round(36.0 * sc));
            }
        }

        private void UpdateNineDotVisualState()
        {
            if (_nineDotBtn == null) return;
            MediaBrush dotBrush;
            if (_isAllIconsPopupOpen)
            {
                _nineDotBtn.Background = NineDotActiveBg;
                _nineDotBtn.BorderBrush = NineDotActiveBorder;
                dotBrush = MediaBrushes.White;
            }
            else if (_nineDotHovered)
            {
                _nineDotBtn.Background = BtnHoverBg;
                _nineDotBtn.BorderBrush = SettingsHoverBorder;
                dotBrush = _currentPrimaryTextBrush;
            }
            else
            {
                _nineDotBtn.Background = _btnRestBg;
                _nineDotBtn.BorderBrush = _btnRestBorder;
                dotBrush = _currentPrimaryTextBrush;
            }
            if (_nineDotSlotHighlight != null)
            {
                bool useStarry = _nineDotHovered && FollowsFestival && StarryThemeRenderer.IsStarryActive();
                bool useBtth = _nineDotHovered && FollowsFestival && FestivalEngine.IsBtthActive();
                if (_nineDotStarryHover != null)
                {
                    _nineDotStarryHover.SetState(useStarry, StarryThemeRenderer.IsCurrentDay(), false);
                }
                if (_nineDotBtthHover != null)
                {
                    FestivalSettings fset = FestivalEngine.EffectiveSettings;
                    bool redM = (fset != null && fset.ReducedFlashMode);
                    _nineDotBtthHover.SetActive(useBtth, redM);
                }
                _nineDotSlotHighlight.Background = (_nineDotHovered && !useStarry && !useBtth) ? SlotHoverBg : SlotRestBg;
                _nineDotSlotHighlight.BorderBrush = (_nineDotHovered && !useStarry && !useBtth) ? SlotHoverBorder : SlotRestBg;
            }
            if (_nineDotReflTile != null)
            {
                _nineDotReflTile.Background = _nineDotBtn.Background;
                _nineDotReflTile.BorderBrush = _nineDotBtn.BorderBrush;
            }
            for (int i = 0; i < _nineDotCells.Length; i++)
            {
                if (_nineDotCells[i] != null) _nineDotCells[i].Background = dotBrush;
                if (_nineDotReflCells[i] != null) _nineDotReflCells[i].Background = dotBrush;
            }
        }

        public void ToggleAllIconsPopup()
        {
            if (FollowsFestival && FestivalEngine.IsBtthActive() && _nineDotBtthHover != null)
            {
                _nineDotBtthHover.TriggerClickBurst();
            }
            if (_allIconsPopup != null && _allIconsPopup.IsPopupOpenOrOpening)
            {
                _allIconsPopup.Dismiss(true);
                return;
            }
            if (_allIconsPopup == null)
            {
                _allIconsPopup = new AllIconsPopupWindow(this);
            }
            _allIconsPopup.OpenForDock();
        }

        public void DismissAllIconsPopup(bool animated)
        {
            if (_allIconsPopup != null && (_allIconsPopup.IsPopupOpenOrOpening || _allIconsPopup.IsVisible))
            {
                _allIconsPopup.Dismiss(animated);
            }
        }

        internal ThemeSettings GetActiveThemeForPopup()
        {
            return ActiveTheme;
        }

        internal bool FollowsFestivalForPopup
        {
            get { return FollowsFestival; }
        }

        internal void GetMonitorDpiPublic(out double dpiX, out double dpiY)
        {
            GetMonitorDpi(out dpiX, out dpiY);
        }

        internal BitmapSource GetCachedIconPublic(string path)
        {
            return GetCachedIcon(path);
        }

        internal void OnAllIconsPopupStateChanged(bool isOpen)
        {
            _isAllIconsPopupOpen = isOpen;
            UpdateNineDotVisualState();
        }

        internal void LaunchItemFromPopup(DockItemConfig item)
        {
            LaunchItem(item);
        }

        internal void RestoreSingleItemFromPopup(DockItemConfig item)
        {
            if (item == null) return;
            string actualPath;
            if (AppDataStore.RestoreShortcutToDesktop(item, out actualPath))
            {
                AppDataStore.Save(_config);
                DesktopIconPositioner.RestorePositionsOnDesktop(
                    new List<DockItemConfig> { item },
                    new List<string> { actualPath });
            }
        }

        private bool TryRestoreBeforeRemove(DockItemConfig item)
        {
            if (item == null || !item.RemovedFromDesktop) return true;
            string actualPath;
            if (AppDataStore.RestoreShortcutToDesktop(item, out actualPath))
            {
                DesktopIconPositioner.RestorePositionsOnDesktop(
                    new List<DockItemConfig> { item },
                    new List<string> { actualPath });
                return true;
            }
            MessageBox.Show(
                L.F("restore_fail_keep_msg", item.Name ?? ""),
                L.T("msg_warn_title"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return false;
        }

        internal void RemoveSingleItemFromPopup(DockItemConfig item)
        {
            if (item == null) return;
            if (!TryRestoreBeforeRemove(item)) return;
            if (!_dockCfg.ExcludedShortcutNames.Contains(item.Name))
            {
                _dockCfg.ExcludedShortcutNames.Add(item.Name);
            }
            _dockCfg.Items.Remove(item);
            AppDataStore.Save(_config);
            RebuildTrackPreservingScroll();
        }

        internal void BrowseAndAddItemFromPopup()
        {
            BrowseAndAddItem();
        }

        internal void OnItemsReorderedFromPopup()
        {
            AppDataStore.SaveDeferred(_config, 200);
            RebuildTrackPreservingScroll();
        }

        internal void AddDroppedFilesFromPopup(string[] files)
        {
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
                RebuildTrackPreservingScroll();
            }
        }

        private bool IsInteractiveActivityPresent()
        {
            if (_isMouseOverDock || _isReorderingIcon || _drawerAnimating || _isAllIconsPopupOpen) return true;
            if (_dockCfg != null && _dockCfg.LoopScrolling && !_dockCfg.Paused && !_isContextMenuOpen && _unpinnedItems.Count > 0) return true;
            if (Math.Abs(_currentSpeed) > 0.05 || Math.Abs(_wheelBoost) > 0.2) return true;
            if (IsPagedMode && (Math.Abs(_pageSlideOffset) > 0.25 || _pageFadeProgress < 0.999)) return true;
            return false;
        }

        private bool ShouldTickThemeAnimations()
        {
            if (_isFullscreenSuppressed || RenderPerformance.IsPausedForLock) return false;
            if (FollowsFestival && FestivalEngine.IsBtthActive() && !RenderPerformance.AllowStaticGlassOnly) return true;
            if (RenderPerformance.AllowAmbientParticles) return true;
            if (RenderPerformance.AllowInteractiveThemeAnim) return IsInteractiveActivityPresent();
            return false;
        }

        private bool NeedsRenderingLoop()
        {
            if (RenderPerformance.IsPausedForLock) return false;
            if (_drawerAnimating || _btthQuakeActive) return true;
            if (!IsVisible) return false;
            bool themeTick = ShouldTickThemeAnimations();
            if (themeTick && _festivalLayer != null && _festivalLayer.IsActive) return true;
            if (_frameDecor != null && _frameDecor.IsVisible && (themeTick || _frameDecor.HasActiveBurst)) return true;
            if (!_isFullscreenSuppressed && _liquidGlintActive &&
                (Math.Abs(_glintTargetOpacity - _glintOpacity) > 0.008 ||
                 (_glintOpacity > 0.01 && (Math.Abs(_glintTargetX - _glintCurX) > 0.4 || Math.Abs(_glintTargetY - _glintCurY) > 0.4))))
            {
                return true;
            }
            if (_totalTrackWidth <= 0 || _slots.Count == 0)
            {
                if (_pinnedSlots.Count > 0 && !_isFullscreenSuppressed && RenderPerformance.IsDynamicReflectionEnabledForDock(EffectiveVisualDock))
                {
                    return true;
                }
                return false;
            }

            if (_dockCfg.LoopScrolling)
            {
                bool activeScroll = !_isFullscreenSuppressed && !_dockCfg.Paused && !_isMouseOverDock && !_isContextMenuOpen && !_isReorderingIcon && !_isAllIconsPopupOpen;
                if (activeScroll || Math.Abs(_currentSpeed) > 0.05 || Math.Abs(_wheelBoost) > 0.2) return true;
            }
            else if (IsPagedMode)
            {
                if (Math.Abs(_pageSlideOffset) > 0.25 || _pageFadeProgress < 0.999) return true;
            }
            else
            {
                if (Math.Abs(_wheelBoost) > 0.2) return true;
            }

            if (!_isFullscreenSuppressed && RenderPerformance.IsDynamicReflectionEnabledForDock(EffectiveVisualDock))
            {
                return true;
            }
            return false;
        }

        public void UpdateRenderingLoopState()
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
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
        }

        private void EnsureDrawerRuntimeStarted()
        {
            if (!_stopwatch.IsRunning)
            {
                _stopwatch.Start();
                _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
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
            DismissAllIconsPopup(false);
            UpdateLeftGripModeVisual();
            UpdateRenderingLoopState();
            _edgeMonitorTimer.Start();
        }

        public void SetDrawerMode(bool enableDrawer, bool expandNow)
        {
            DismissAllIconsPopup(false);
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
                UpdateRenderingLoopState();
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
                    UpdateRenderingLoopState();
                }
            }
            else
            {
                DismissAllIconsPopup(false);
                if (_edgeMonitorTimer != null) _edgeMonitorTimer.Stop();
                if (_drawerHandle != null) _drawerHandle.HideImmediately();
                _drawerExpanded = false;
                _drawerAnimating = false;
                _openedByFileDrag = false;
                Hide();
                if (_frameDecor != null) _frameDecor.HideDecor();
                UpdateRenderingLoopState();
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
            UpdateRenderingLoopState();

            if (activateWindow)
            {
                try { Activate(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
            }
        }

        public void CollapseDrawer()
        {
            DismissAllIconsPopup(false);
            if (!_dockCfg.DrawerMode) return;
            if (!_drawerExpanded && !_drawerAnimating) return;
            _drawerExpanded = false;
            _openedByFileDrag = false;
            _drawerSlideTarget = 0.0;
            _drawerAnimating = true;
            _lastFrameTime = _stopwatch.Elapsed.TotalSeconds;
            UpdateRenderingLoopState();
        }

        public void ShowContextMenuFromHandle()
        {
            ShowContextMenu(null);
        }

        private void OnWindowDeactivated(object sender, EventArgs e)
        {
            if (!_dockCfg.DrawerMode || !_drawerExpanded) return;
            if (_isContextMenuOpen || _isModalDialogOpen || _isReorderingIcon || _isResizingWidth || _inLivePreview || _inLiveBorderPreview || _isAllIconsPopupOpen) return;
            if (_allIconsPopup != null && (_allIconsPopup.IsPopupOpenOrOpening || (RenderPerformance.NowSeconds - _allIconsPopup.LastClosedAtSeconds) < 0.2)) return;
            if ((_stopwatch.Elapsed.TotalSeconds - _drawerOpenedAt) < 0.25) return;
            CollapseDrawer();
        }

        private void OnTopEdgeMonitorTick(object sender, EventArgs e)
        {
            if (!_dockCfg.DrawerMode || !_dockCfg.Visible) return;
            if (_isFullscreenSuppressed && !_drawerExpanded) return;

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
                bool inPopup = (_allIconsPopup != null && _allIconsPopup.ContainsDipPoint(dipX, dipY));
                bool outside = !inPopup && (dipX < Left || dipX > Left + Width || dipY < Top - 38.0 || dipY > Top + Height);
                bool anyBtn = lmbDown || rmbDown;

                if (!_isContextMenuOpen && !_isModalDialogOpen && !_isReorderingIcon && !_isResizingWidth && !_inLivePreview && !_inLiveBorderPreview && !_isAllIconsPopupOpen &&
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

        public void ApplyTheme()
        {
            ApplyTheme(false);
        }

        public void ApplyTheme(bool fastDraft)
        {
            if (fastDraft && !IsVisible && !_drawerAnimating)
            {
                _themeDirtyWhileHidden = true;
                return;
            }
            _themeDirtyWhileHidden = false;

            ThemeSettings active = ActiveTheme;
            ResolvedGlassStyle style = ThemeEngine.Resolve(active, FollowsFestival);
            double maxR = CurrentDockHeight * 0.5;
            double r = Math.Max(0.0, Math.Min(maxR, EffectiveCornerRadius));
            bool isFeather = string.Equals(active.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(active);
            bool useCustomCapsuleEngine = (r > 10.5);

            _outerGlassBorder.BorderBrush = style.OuterBorderBrush;
            _outerGlassBorder.BorderThickness = style.OuterBorderThickness;
            _dropOverlay.Background = style.DropOverlayBgBrush;
            _emptyHint.Foreground = style.PrimaryTextBrush;

            int opPct = ThemeEngine.GetEffectiveOpacityPercent(active);
            bool isLiquid = ThemeEngine.IsLiquidMaterial(active);
            if (isLiquid)
            {
                // Apple macOS Tahoe / iOS 26 style crystal Liquid Glass (specular bevel baked into DIP-exact SDF).
                // Always keep DWM blur-behind DISABLED so Win11 never renders a faint rectangular frame around rounded corners!
                _outerGlassBorder.BorderThickness = new Thickness(0);
                _outerGlassBorder.BorderBrush = MediaBrushes.Transparent;
                _outerGlassBorder.Background = ThemeEngine.BuildLiquidGlassBrush(
                    Width, CurrentDockHeight, r, style.R, style.G, style.B, opPct,
                    active.BorderMode, active.FeatherBlend, active.BorderCustomHex, fastDraft);
                if (_noiseLayer != null) _noiseLayer.Visibility = Visibility.Collapsed;
                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                }
            }
            else if (isSideless)
            {
                // Frosted open horizontal ribbon: crisp parallel top & bottom glass rims, zero vertical left/right borders
                _outerGlassBorder.BorderThickness = new Thickness(0);
                _outerGlassBorder.BorderBrush = MediaBrushes.Transparent;
                _outerGlassBorder.Background = ThemeEngine.BuildSidelessFrostedBrush(
                    Width, CurrentDockHeight, style.R, style.G, style.B, opPct, active.FeatherBlend, style.IsDarkBackground, fastDraft);
                if (_noiseLayer != null) _noiseLayer.Visibility = Visibility.Collapsed;
                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                }
            }
            else if (isFeather)
            {
                // True inside-out SDF feathered gradient fading smoothly down to 0% at all edges & corners
                _outerGlassBorder.Background = ThemeEngine.BuildFeatheredGlassBrush(
                    Width, CurrentDockHeight, r, style.R, style.G, style.B, opPct, active.FeatherBlend, fastDraft);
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
                    bool showNoise = (opPct > 0) && !RenderPerformance.SmoothMode;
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

            _liquidGlintActive = isLiquid && opPct > 0 && RenderPerformance.AllowLiquidGlint;
            if (_liquidGlintCanvas != null)
            {
                _liquidGlintCanvas.Visibility = _liquidGlintActive ? Visibility.Visible : Visibility.Collapsed;
                if (_liquidGlintActive && _liquidGlintSpot != null)
                {
                    _liquidGlintSpot.Background = ThemeEngine.GetLiquidGlintBrush(style.IsDarkBackground);
                    if (_liquidTopCaustic != null)
                    {
                        _liquidTopCaustic.Visibility = isFeather ? Visibility.Collapsed : Visibility.Visible;
                    }
                }
                else
                {
                    _glintOpacity = 0.0;
                    _glintTargetOpacity = 0.0;
                    if (_liquidGlintSpot != null) _liquidGlintSpot.Opacity = 0.0;
                    if (_liquidTopCaustic != null) _liquidTopCaustic.Opacity = 0.0;
                }
            }

            _btnRestBg = style.ButtonRestBgBrush;
            _btnRestBorder = style.ButtonRestBorderBrush;
            _currentPrimaryTextBrush = style.PrimaryTextBrush;
            UpdateNineDotSlotLayout();
            UpdateNineDotVisualState();
            if (_nineDotLabel != null)
            {
                _nineDotLabel.Foreground = style.PrimaryTextBrush;
                _nineDotLabel.Effect = style.TextShadowEffect;
            }
            if (_nineDotDivider != null)
            {
                _nineDotDivider.Background = style.IsDarkBackground
                    ? CreateFrozenBrush(92, 255, 255, 255)
                    : CreateFrozenBrush(82, 84, 72, 118);
            }
            if (_pinnedDivider != null)
            {
                _pinnedDivider.Height = Math.Max(26.0, CurrentDockHeight - 36.0);
                _pinnedDivider.Background = style.IsDarkBackground
                    ? CreateFrozenBrush(115, 255, 255, 255)
                    : CreateFrozenBrush(96, 84, 72, 118);
            }

            for (int i = 0; i < _pinnedSlots.Count; i++)
            {
                _pinnedSlots[i].Label.Foreground = style.PrimaryTextBrush;
                _pinnedSlots[i].Label.Effect = style.TextShadowEffect;
            }
            for (int i = 0; i < _slots.Count; i++)
            {
                _slots[i].Label.Foreground = style.PrimaryTextBrush;
                _slots[i].Label.Effect = style.TextShadowEffect;
            }
            if (_emptyHint != null) _emptyHint.Effect = style.TextShadowEffect;
            if (_collapseDrawerBtn != null) { _collapseDrawerBtn.Background = _btnRestBg; _collapseDrawerBtn.BorderBrush = _btnRestBorder; }
            if (_settingsBtn != null) { _settingsBtn.Background = _btnRestBg; _settingsBtn.BorderBrush = _btnRestBorder; }
            if (_pageIndicatorPill != null) { _pageIndicatorPill.Background = _btnRestBg; _pageIndicatorPill.BorderBrush = _btnRestBorder; _pageIndicatorPill.BorderThickness = new Thickness(0.7); }
            if (_pageIndicatorText != null) { _pageIndicatorText.Foreground = style.PrimaryTextBrush; _pageIndicatorText.Effect = style.TextShadowEffect; _pageIndicatorText.Opacity = 1.0; }
            if (_collapseDrawerIcon != null) { _collapseDrawerIcon.Stroke = style.PrimaryTextBrush; _collapseDrawerIcon.Effect = style.TextShadowEffect; }
            if (_settingsBtnIcon != null) { _settingsBtnIcon.Stroke = style.PrimaryTextBrush; _settingsBtnIcon.Effect = style.TextShadowEffect; }
            if (_nameBadgeBorder != null) { _nameBadgeBorder.Background = _btnRestBg; _nameBadgeBorder.BorderBrush = _btnRestBorder; }
            if (_nameBadgeText != null) { _nameBadgeText.Foreground = style.PrimaryTextBrush; _nameBadgeText.Effect = style.TextShadowEffect; }
            if (_drawerHandle != null && !fastDraft) _drawerHandle.ApplyTheme(style);

            if (!fastDraft)
            {
                string activeFestKey = FollowsFestival ? FestivalEngine.GetCurrentActiveKey() : "none";
                if (!FestivalEngine.IsBtthKey(activeFestKey))
                {
                    ClearBtthSelectedSlot();
                }
                _festivalLayer.Configure(
                    activeFestKey,
                    opPct,
                    Width,
                    CurrentDockHeight,
                    r,
                    isFeather);
            }

            if (_dockCfg.DrawerMode && _drawerExpanded && !_drawerAnimating && IsVisible)
            {
                Rect wa = SystemParameters.WorkArea;
                Top = GetDrawerExpandedTop(wa);
                Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);
            }

            ApplyCornerRadius();
            if (!fastDraft) SyncFrameDecor();
            if (_allIconsPopup != null && _allIconsPopup.IsVisible)
            {
                _allIconsPopup.ApplyTheme(fastDraft);
            }
            if (IsPagedMode) LayoutSlots();
            UpdateRenderingLoopState();
        }

        public void SyncFrameDecor()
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
                _frameDecor.SetBlastTargetCallbacks(CaptureVisibleIconsForBlast, RestoreIconsAfterBlast, UpdateRenderingLoopState);
            }
            _frameDecor.SetBtthHooks(EffectiveScale, delegate { LaunchBtthEntrance(true, null); });
            ThemeSettings activeTheme = ActiveTheme;
            int opPct = ThemeEngine.GetEffectiveOpacityPercent(activeTheme);
            bool isFeather = string.Equals(activeTheme.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            double maxR = CurrentDockHeight * 0.5;
            double r = Math.Max(0.0, Math.Min(maxR, EffectiveCornerRadius));
            _frameDecor.SyncToHost(
                Left, Top, Width, CurrentDockHeight,
                r,
                IsVisible, Opacity, _dockCfg.PinToDesktop, _hwnd,
                key, opPct, isFeather);
        }

        public bool LaunchBtthEntrance(bool fromLongPress, Action<bool> onFinished)
        {
            if (!IsVisible) return false;
            bool landedTriggered = false;
            if (_frameDecor != null) _frameDecor.SetBtthAwaitingLanding(true);
            bool launched = BtthStageWindow.TryLaunch(
                this,
                delegate
                {
                    double sx, sy;
                    NativeMethods.GetVisualDpiScale(this, out sx, out sy);
                    if (sx <= 0.1) sx = 1.0;
                    if (sy <= 0.1) sy = 1.0;
                    // Visible top-center calyx anchor (D/2, 0) in physical screen pixels (handles negative secondary monitors & reflection!)
                    return new MediaPoint((Left + Width * 0.5) * sx, Top * sy);
                },
                delegate
                {
                    if (_frameDecor == null) return Size.Empty;
                    Size dip = _frameDecor.GetBtthCrownSizeDip();
                    if (dip.IsEmpty) return Size.Empty;
                    double sx, sy;
                    NativeMethods.GetVisualDpiScale(this, out sx, out sy);
                    if (sx <= 0.1) sx = 1.0;
                    if (sy <= 0.1) sy = 1.0;
                    return new Size(dip.Width * sx, dip.Height * sy);
                },
                delegate(double crossfadeAlpha)
                {
                    if (_frameDecor != null) _frameDecor.SetBtthCrossfadeAlpha(crossfadeAlpha);
                },
                delegate(int sessionId)
                {
                    landedTriggered = true;
                    if (_frameDecor != null) _frameDecor.TriggerBtthLandingIgnition();
                    StartBtthLandingQuake();
                    UpdateRenderingLoopState();
                },
                delegate(bool completedOrSkipped)
                {
                    if (!landedTriggered && _frameDecor != null)
                    {
                        _frameDecor.SetBtthSettledFullState();
                    }
                    if (onFinished != null) onFinished(completedOrSkipped);
                },
                fromLongPress);
            if (!launched && _frameDecor != null)
            {
                _frameDecor.SetBtthSettledFullState();
            }
            return launched;
        }

        private List<BlastIconSnapshot> CaptureVisibleIconsForBlast()
        {
            List<BlastIconSnapshot> list = new List<BlastIconSnapshot>();
            if (_trackCanvas == null || _conveyorHost == null || !IsVisible) return list;
            double dpiX = 1.0, dpiY = 1.0;
            PresentationSource src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null)
            {
                dpiX = src.CompositionTarget.TransformToDevice.M11;
                dpiY = src.CompositionTarget.TransformToDevice.M22;
            }
            double viewW = _conveyorHost.ActualWidth;
            double viewH = _conveyorHost.ActualHeight;
            if (viewW < 10 || viewH < 10) return list;

            // Freeze scroll immediately so every icon's return coordinate stays exact!
            _currentSpeed = 0.0;
            _wheelBoost = 0.0;
            _trackCanvas.Opacity = 1.0;

            for (int i = 0; i < _slots.Count; i++)
            {
                ConveyorSlot slot = _slots[i];
                if (slot == null || slot.Root == null || slot.Root.Visibility != Visibility.Visible) continue;
                double sw = slot.Root.ActualWidth > 1 ? slot.Root.ActualWidth : slot.Root.Width;
                double sh = slot.Root.ActualHeight > 1 ? slot.Root.ActualHeight : slot.Root.Height;
                if (double.IsNaN(sw) || double.IsNaN(sh) || sw < 6 || sh < 6) continue;
                double sx = (slot.Translate != null) ? slot.Translate.X : 0.0;
                // Only blast icons actually visible inside the conveyor viewport
                if (sx + sw < 4.0 || sx > viewW - 4.0) continue;

                try
                {
                    MediaPoint screenPx = slot.Root.PointToScreen(new MediaPoint(0, 0));
                    int pw = Math.Max(1, (int)Math.Ceiling(sw * dpiX));
                    int ph = Math.Max(1, (int)Math.Ceiling(sh * dpiY));
                    DrawingVisual dv = new DrawingVisual();
                    using (DrawingContext dc = dv.RenderOpen())
                    {
                        VisualBrush vb = new VisualBrush(slot.Root) { Stretch = Stretch.Fill };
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
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
            }

            if (list.Count > 0)
            {
                _easterIconsHidden = true;
                _trackCanvas.Opacity = 0.0;
                _trackCanvas.IsHitTestVisible = false;
            }
            return list;
        }

        private void RestoreIconsAfterBlast()
        {
            _easterIconsHidden = false;
            if (_trackCanvas != null)
            {
                _trackCanvas.Opacity = 1.0;
                _trackCanvas.IsHitTestVisible = true;
            }
            UpdateRenderingLoopState();
        }

        public void SetCornerRadius(double radius, bool persist)
        {
            SetCornerRadius(radius, persist, false);
        }

        public void SetCornerRadius(double radius, bool persist, bool fastDraft)
        {
            double maxR = CurrentDockHeight * 0.5;
            _dockCfg.CornerRadius = Math.Max(0.0, Math.Min(maxR, radius));
            if (persist)
            {
                if (fastDraft) AppDataStore.SaveDeferred(_config, 300);
                else AppDataStore.Save(_config);
            }
            ApplyTheme(fastDraft);
            LayoutSlots();
        }

        public void ApplyCornerRadius()
        {
            double maxR = CurrentDockHeight * 0.5;
            double r = Math.Max(0.0, Math.Min(maxR, EffectiveCornerRadius));
            ThemeSettings activeT = ActiveTheme;
            bool isFeather = string.Equals(activeT.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(activeT);
            bool isLiquid = ThemeEngine.IsLiquidMaterial(activeT);
            double visualR = isSideless ? 0.0 : r;

            bool isStarry = FollowsFestival && StarryThemeRenderer.IsStarryActive();
            bool isStarryDay = isStarry && StarryThemeRenderer.IsCurrentDay();

            if (_outerGlassBorder != null)
            {
                _outerGlassBorder.CornerRadius = new CornerRadius(isStarryDay ? 0.0 : visualR);
                // Clip outer border cleanly to exact geometry (astrolabe notch for Starry Day, rounded for normal/custom/feather)
                if (isStarryDay && Width > 20.0 && CurrentDockHeight > 20.0)
                {
                    double notch = Math.Max(9.0, Math.Min(15.0, CurrentDockHeight * 0.20));
                    _outerGlassBorder.Clip = StarryThemeRenderer.CreateAstrolabeFrameGeometry(0, 0, Width, CurrentDockHeight, notch);
                }
                else if (!isSideless && visualR > 0.5 && Width > 2.0 && CurrentDockHeight > 2.0)
                {
                    RectangleGeometry outerClip = new RectangleGeometry(new Rect(0, 0, Width, CurrentDockHeight), visualR, visualR);
                    outerClip.Freeze();
                    _outerGlassBorder.Clip = outerClip;
                }
                else
                {
                    _outerGlassBorder.Clip = null;
                }
            }
            if (_liquidGlintCanvas != null && Width > 4.0 && CurrentDockHeight > 4.0)
            {
                double inset = 1.4;
                double gw = Math.Max(1.0, Width - inset * 2.0);
                double gh = Math.Max(1.0, CurrentDockHeight - inset * 2.0);
                if (isSideless)
                {
                    RectangleGeometry sc = new RectangleGeometry(new Rect(0, inset, Width, gh));
                    sc.Freeze();
                    _liquidGlintCanvas.Clip = sc;
                    _liquidGlintCanvas.OpacityMask = ThemeEngine.BuildSidelessHorizontalFadeMask(activeT.FeatherBlend);
                }
                else
                {
                    double gr = Math.Max(0.0, Math.Min(Math.Min(gw, gh) * 0.5, visualR));
                    RectangleGeometry rc = new RectangleGeometry(new Rect(inset, inset, gw, gh), gr, gr);
                    rc.Freeze();
                    _liquidGlintCanvas.Clip = rc;
                    _liquidGlintCanvas.OpacityMask = null;
                }
                if (_liquidCausticTf != null)
                {
                    _liquidCausticTf.Y = inset + 0.2;
                }
            }
            if (_noiseLayer != null)
            {
                _noiseLayer.CornerRadius = new CornerRadius(visualR);
            }
            if (_dropOverlay != null)
            {
                _dropOverlay.CornerRadius = new CornerRadius(Math.Max(0.0, visualR - 3.0));
            }
            if (_leftGripCol != null && _rightPadCol != null)
            {
                // Left column matches a full normal app slot (40px/46px Launchpad icon + subtle divider + corner cushion)
                double extraLeft = isSideless ? 8.0 : Math.Max(4.0, Math.Round(visualR * 0.34));
                double gripW = Math.Round(SlotPitch + extraLeft);
                _leftGripCol.Width = new GridLength(gripW);
                _rightPadCol.Width = isSideless
                    ? new GridLength(14.0)
                    : new GridLength(Math.Max(10.0, Math.Round(6.0 + visualR * 0.40)));
            }
            if (_laceBorderImg != null)
            {
                bool isLace = ThemeEngine.IsLaceBorder(activeT);
                if (isStarry && Width > 20.0 && CurrentDockHeight > 20.0)
                {
                    _laceBorderImg.Source = StarryThemeRenderer.BuildInnerStarryBorderDrawing(
                        Width, CurrentDockHeight, visualR, isStarryDay, false);
                    _laceBorderImg.Visibility = Visibility.Visible;
                }
                else if (isLace && Width > 20.0 && CurrentDockHeight > 20.0)
                {
                    ResolvedGlassStyle lStyle = ThemeEngine.Resolve(activeT, FollowsFestival);
                    MediaColor lCol = ThemeEngine.ResolveLaceColor(activeT, lStyle, FollowsFestival);
                    int opPct = ThemeEngine.GetEffectiveOpacityPercent(activeT);
                    _laceBorderImg.Source = ThemeEngine.BuildLaceBorderDrawing(
                        Width, CurrentDockHeight, visualR, activeT.BorderLaceStyle, lCol, lStyle.IsDarkBackground, opPct);
                    _laceBorderImg.Visibility = Visibility.Visible;
                }
                else
                {
                    _laceBorderImg.Visibility = Visibility.Collapsed;
                    _laceBorderImg.Source = null;
                }
            }
            double rightBtnMargin = isSideless ? 12.0 : Math.Max(7.0, Math.Round(4.0 + visualR * 0.42));
            if (_settingsBtn != null)
            {
                _settingsBtn.Margin = new Thickness(0, 5, rightBtnMargin, 0);
            }
            if (_collapseDrawerBtn != null)
            {
                _collapseDrawerBtn.Margin = new Thickness(0, 5, rightBtnMargin + 27.0, 0);
            }
            if (_nameBadgeBorder != null)
            {
                double badgeLeft = (_leftGripCol != null) ? (_leftGripCol.Width.Value + 4.0) : 78.0;
                _nameBadgeBorder.Margin = new Thickness(badgeLeft, 4, 0, 0);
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
                ResolvedGlassStyle style = ThemeEngine.Resolve(activeT, FollowsFestival);
                bool useDwm = !isFeather && !isSideless && !isLiquid && !style.IsTransparentMode && visualR <= 10.5;
                NativeMethods.ApplyWindowCornerRadius(_hwnd, visualR, Width, CurrentDockHeight, dpiX, dpiY, useDwm);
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
                SetCornerRadius(v, false, true);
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
            if (!ThemeEngine.IsLaceBorder(ActiveTheme))
            {
                if (_livePreviewBorderBrush == null) _livePreviewBorderBrush = new SolidColorBrush(Colors.White);
                _outerGlassBorder.BorderThickness = new Thickness(1.5);
                _outerGlassBorder.BorderBrush = _livePreviewBorderBrush;
            }
            if (_hwnd != IntPtr.Zero)
            {
                uint none = NativeMethods.DWMWA_COLOR_NONE;
                try { NativeMethods.DwmSetWindowAttribute(_hwnd, NativeMethods.DWMWA_BORDER_COLOR, ref none, sizeof(uint)); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
            }
        }

        public void UpdateLiveBorderPreview(byte r, byte g, byte b)
        {
            if (!_inLiveBorderPreview) BeginLiveBorderPreview();
            ThemeSettings activeT = ActiveTheme;
            if (ThemeEngine.IsLaceBorder(activeT) && _laceBorderImg != null)
            {
                double maxR = CurrentDockHeight * 0.5;
                double rad = Math.Max(0.0, Math.Min(maxR, _dockCfg.CornerRadius));
                ResolvedGlassStyle ls = ThemeEngine.Resolve(activeT, FollowsFestival);
                _laceBorderImg.Source = ThemeEngine.BuildLaceBorderDrawing(
                    Width, CurrentDockHeight, rad, activeT.BorderLaceStyle,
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
            if (FollowsFestival && FestivalEngine.GetCurrentActivePalette() != null) return;
            if (_inLivePreview) return;
            _inLivePreview = true;
            _lastPreviewDarkFlag = -1;

            ThemeSettings t = ActiveTheme;
            bool isNone = (ThemeEngine.GetEffectiveOpacityPercent(t) <= 0);
            bool isFeather = string.Equals(t.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(t);
            bool isLiquid = ThemeEngine.IsLiquidMaterial(t);
            bool useCustomCapsule = (_dockCfg.CornerRadius > 10.5);
            if (!isNone && !isFeather && !isSideless && !isLiquid && !useCustomCapsule && _hwnd != IntPtr.Zero)
            {
                // Call DWM only ONCE for neutral blur (zero dark fallback at low alpha); all color frames happen pure-GPU in WPF!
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
            ApplyCornerRadius();
        }

        public void UpdateLiveColorPreview(byte r, byte g, byte b, byte previewAlpha, bool isDark)
        {
            if (FollowsFestival && FestivalEngine.GetCurrentActivePalette() != null) return;
            if (!_inLivePreview) BeginLiveColorPreview();
            ThemeSettings t = ActiveTheme;
            bool isFeather = string.Equals(t.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(t);
            bool isLiquid = ThemeEngine.IsLiquidMaterial(t);
            if (isLiquid)
            {
                double maxR = CurrentDockHeight * 0.5;
                double rad = Math.Max(0.0, Math.Min(maxR, _dockCfg.CornerRadius));
                _outerGlassBorder.Background = ThemeEngine.BuildLiquidGlassBrush(
                    Width, CurrentDockHeight, rad, r, g, b, ThemeEngine.GetEffectiveOpacityPercent(t),
                    t.BorderMode, t.FeatherBlend, t.BorderCustomHex, true);
            }
            else if (isSideless)
            {
                _outerGlassBorder.Background = ThemeEngine.BuildSidelessFrostedBrush(
                    Width, CurrentDockHeight, r, g, b, ThemeEngine.GetEffectiveOpacityPercent(t), t.FeatherBlend, isDark, true);
            }
            else if (isFeather)
            {
                double maxR = CurrentDockHeight * 0.5;
                double rad = Math.Max(0.0, Math.Min(maxR, _dockCfg.CornerRadius));
                _outerGlassBorder.Background = ThemeEngine.BuildFeatheredGlassBrush(
                    Width, CurrentDockHeight, rad, r, g, b, ThemeEngine.GetEffectiveOpacityPercent(t), t.FeatherBlend, true);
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
                if (_nineDotLabel != null) _nineDotLabel.Foreground = textBrush;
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
            if (_allIconsPopup != null) _allIconsPopup.ApplyLanguage();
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

        private double GetPinnedZoneReserveWidth()
        {
            if (_pinnedItems == null || _pinnedItems.Count == 0) return 0.0;
            double divW = (_unpinnedItems != null && _unpinnedItems.Count > 0) ? 11.0 : 0.0;
            return _pinnedItems.Count * SlotPitch + divW;
        }

        private double GetExpectedViewportWidth()
        {
            double leftW = (_leftGripCol != null) ? _leftGripCol.Width.Value : (SlotPitch + 6.0);
            double rightW = (_rightPadCol != null) ? _rightPadCol.Width.Value : 10.0;
            double fullW = Math.Max(140.0, Width - leftW - rightW);
            double pinW = GetPinnedZoneReserveWidth();
            return Math.Max(SlotPitch, fullW - pinW);
        }

        private void RecalcPagination()
        {
            double viewW = GetExpectedViewportWidth();
            _itemsPerPage = Math.Max(1, (int)Math.Floor(viewW / SlotPitch));
            int itemCount = (_unpinnedItems != null) ? _unpinnedItems.Count : 0;
            _totalPages = Math.Max(1, (int)Math.Ceiling((double)Math.Max(1, itemCount) / _itemsPerPage));
            _currentPage = ((_currentPage % _totalPages) + _totalPages) % _totalPages;
            UpdatePageControlsUI();
        }

        private void SetHoverChromeVisible(bool show)
        {
            if (_chromeHideTimer != null && show) _chromeHideTimer.Stop();
            if (_chromeVisible == show) return;
            _chromeVisible = show;

            double targetOp = show ? 0.92 : 0.0;
            TimeSpan dur = TimeSpan.FromMilliseconds(show ? 160 : 240);
            if (_settingsBtn != null)
            {
                _settingsBtn.IsHitTestVisible = show;
                DoubleAnimation a = new DoubleAnimation(targetOp, dur) { EasingFunction = SharedEaseOut };
                RenderPerformance.ApplyAnimationFrameRate(a);
                _settingsBtn.BeginAnimation(UIElement.OpacityProperty, a);
            }
            if (_collapseDrawerBtn != null)
            {
                _collapseDrawerBtn.IsHitTestVisible = show && _dockCfg.DrawerMode;
                DoubleAnimation a2 = new DoubleAnimation(targetOp, dur) { EasingFunction = SharedEaseOut };
                RenderPerformance.ApplyAnimationFrameRate(a2);
                _collapseDrawerBtn.BeginAnimation(UIElement.OpacityProperty, a2);
            }
        }

        private void FlashPageIndicatorBriefly()
        {
            if (_pageIndicatorPill == null || !IsPagedMode || _totalPages <= 1) return;
            if (_pageIndicatorText != null)
            {
                _pageIndicatorText.Text = string.Format("{0}/{1}", _currentPage + 1, _totalPages);
            }
            _pageIndicatorPill.Visibility = Visibility.Visible;
            _pageIndicatorPill.IsHitTestVisible = true;
            DoubleAnimation fadeIn = new DoubleAnimation(0.88, TimeSpan.FromMilliseconds(120)) { EasingFunction = SharedEaseOut };
            RenderPerformance.ApplyAnimationFrameRate(fadeIn);
            _pageIndicatorPill.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            if (_pagePillHideTimer != null)
            {
                _pagePillHideTimer.Stop();
                _pagePillHideTimer.Start();
            }
        }

        private void FadeOutPageIndicator()
        {
            if (_pageIndicatorPill == null) return;
            _pageIndicatorPill.IsHitTestVisible = false;
            DoubleAnimation fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(320)) { EasingFunction = SharedEaseOut };
            RenderPerformance.ApplyAnimationFrameRate(fadeOut);
            fadeOut.Completed += delegate
            {
                if (_pageIndicatorPill != null && !_pageIndicatorPill.IsHitTestVisible)
                {
                    _pageIndicatorPill.Visibility = Visibility.Collapsed;
                }
            };
            _pageIndicatorPill.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        private void UpdatePageControlsUI()
        {
            if (_prevBtnCol != null) _prevBtnCol.Width = new GridLength(0);
            if (_nextBtnCol != null) _nextBtnCol.Width = new GridLength(0);
            if (_pageIndicatorPill == null) return;

            if (IsPagedMode && _totalPages > 1)
            {
                if (_pageIndicatorText != null)
                {
                    _pageIndicatorText.Text = string.Format("{0}/{1}", _currentPage + 1, _totalPages);
                }
                // Keep desktop ultra-clean at rest; indicator flashes briefly only when user flips pages!
                if (!_pageIndicatorPill.IsHitTestVisible)
                {
                    _pageIndicatorPill.Opacity = 0.0;
                    _pageIndicatorPill.Visibility = Visibility.Collapsed;
                }
            }
            else
            {
                if (_pagePillHideTimer != null) _pagePillHideTimer.Stop();
                _pageIndicatorPill.IsHitTestVisible = false;
                _pageIndicatorPill.BeginAnimation(UIElement.OpacityProperty, null);
                _pageIndicatorPill.Opacity = 0.0;
                _pageIndicatorPill.Visibility = Visibility.Collapsed;
            }
        }

        public void GoToNextPage()
        {
            if (!IsPagedMode) return;
            RecalcPagination();
            if (_totalPages <= 1) return;
            _currentPage = (_currentPage + 1) % _totalPages;
            ClearBtthSelectedSlot();
            _pageSlideOffset = 68.0;
            _pageFadeProgress = 0.0;
            UpdatePageControlsUI();
            FlashPageIndicatorBriefly();
            LayoutSlots();
            UpdateRenderingLoopState();
        }

        public void GoToPrevPage()
        {
            if (!IsPagedMode) return;
            RecalcPagination();
            if (_totalPages <= 1) return;
            _currentPage = (_currentPage - 1 + _totalPages) % _totalPages;
            ClearBtthSelectedSlot();
            _pageSlideOffset = -68.0;
            _pageFadeProgress = 0.0;
            UpdatePageControlsUI();
            FlashPageIndicatorBriefly();
            LayoutSlots();
            UpdateRenderingLoopState();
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
                    if (!TryRestoreBeforeRemove(item)) return;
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
                    double viewW = (_scrollViewport != null && _scrollViewport.ActualWidth > 0)
                        ? _scrollViewport.ActualWidth : GetExpectedViewportWidth();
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
            if (_pinnedCanvas != null) _pinnedCanvas.Children.Clear();
            _pinnedSlots.Clear();
            _pinnedItems.Clear();
            _unpinnedItems.Clear();
            _trackCanvas.Children.Clear();
            _slots.Clear();
            _scrollOffset = 0;
            _lastEffectiveReflVisible = RenderPerformance.IsReflectionVisibleForDock(EffectiveVisualDock);
            _lastEffectiveReflQuality = RenderPerformance.GetEffectiveReflectionQuality(EffectiveVisualDock);
            Height = CurrentDockHeight;

            if (_dockCfg.Items == null || _dockCfg.Items.Count == 0)
            {
                if (_pinnedCanvas != null) { _pinnedCanvas.Width = 0; _pinnedCanvas.Visibility = Visibility.Collapsed; }
                if (_pinnedDivider != null) _pinnedDivider.Visibility = Visibility.Collapsed;
                RecalcPagination();
                _emptyHint.Visibility = Visibility.Visible;
                _totalTrackWidth = 0;
                return;
            }

            _emptyHint.Visibility = Visibility.Collapsed;
            for (int i = 0; i < _dockCfg.Items.Count; i++)
            {
                DockItemConfig it = _dockCfg.Items[i];
                if (it == null) continue;
                if (it.IsPinned) _pinnedItems.Add(it);
                else _unpinnedItems.Add(it);
            }
            RecalcPagination();

            ResolvedGlassStyle curStyle = ThemeEngine.Resolve(ActiveTheme, FollowsFestival);

            // Build fixed left pinned zone (never moves during loop scroll or wheel paging!)
            if (_pinnedCanvas != null && _pinnedItems.Count > 0)
            {
                _pinnedCanvas.Width = _pinnedItems.Count * SlotPitch;
                _pinnedCanvas.Height = CurrentDockHeight;
                _pinnedCanvas.Visibility = Visibility.Visible;
                for (int pi = 0; pi < _pinnedItems.Count; pi++)
                {
                    DockItemConfig pItem = _pinnedItems[pi];
                    ConveyorSlot pSlot = CreateSlotVisual(pItem, pi, pi * SlotPitch, curStyle);
                    _pinnedSlots.Add(pSlot);
                    _pinnedCanvas.Children.Add(pSlot.Root);
                }
            }
            else if (_pinnedCanvas != null)
            {
                _pinnedCanvas.Width = 0;
                _pinnedCanvas.Visibility = Visibility.Collapsed;
            }
            if (_pinnedDivider != null)
            {
                _pinnedDivider.Height = Math.Max(26.0, CurrentDockHeight - 36.0);
                _pinnedDivider.Visibility = (_pinnedItems.Count > 0 && _unpinnedItems.Count > 0)
                    ? Visibility.Visible : Visibility.Collapsed;
            }

            // Build scrollable/paginated unpinned track
            int baseCount = _unpinnedItems.Count;
            if (baseCount > 0)
            {
                double viewportW = Math.Max(SlotPitch, GetExpectedViewportWidth());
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

                for (int i = 0; i < totalSlots; i++)
                {
                    DockItemConfig item = _unpinnedItems[i % baseCount];
                    ConveyorSlot slot = CreateSlotVisual(item, i, i * SlotPitch, curStyle);
                    _slots.Add(slot);
                    _trackCanvas.Children.Add(slot.Root);
                }
            }
            else
            {
                _totalTrackWidth = 0;
            }

            LayoutSlots();
            UpdateRenderingLoopState();
            RefreshRunningIndicatorDots();
            if (_allIconsPopup != null && _allIconsPopup.IsPopupOpenOrOpening)
            {
                _allIconsPopup.RefreshIfOpen();
            }
        }

        private void MoveSlotKeyboardFocus(ConveyorSlot current, int delta)
        {
            List<ConveyorSlot> visible = new List<ConveyorSlot>();
            for (int i = 0; i < _pinnedSlots.Count; i++)
            {
                if (_pinnedSlots[i].Root != null && _pinnedSlots[i].Root.Visibility == Visibility.Visible)
                {
                    visible.Add(_pinnedSlots[i]);
                }
            }
            for (int i = 0; i < _slots.Count; i++)
            {
                ConveyorSlot s = _slots[i];
                if (s.Root != null && s.Root.Visibility == Visibility.Visible && s.Root.Opacity > 0.15)
                {
                    visible.Add(s);
                }
            }
            if (visible.Count == 0) return;
            int idx = visible.IndexOf(current);
            if (idx < 0) idx = 0;
            int next = ((idx + delta) % visible.Count + visible.Count) % visible.Count;
            try { visible[next].Root.Focus(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
        }

        private ConveyorSlot CreateSlotVisual(DockItemConfig item, int slotIndex, double baseX, ResolvedGlassStyle curStyle)
        {
            ConveyorSlot slot = new ConveyorSlot { SlotIndex = slotIndex, Item = item, BaseX = baseX };
            bool showRefl = RenderPerformance.IsReflectionVisibleForDock(EffectiveVisualDock);
            string quality = RenderPerformance.GetEffectiveReflectionQuality(EffectiveVisualDock);
            double sc = EffectiveScale;
            double slotH = CurrentDockHeight - Math.Round(10.0 * sc);
            double slotPad = Math.Max(4.0, Math.Round(6.0 * sc));

            Border root = new Border
            {
                Width = SlotPitch - slotPad,
                Height = slotH,
                Background = MediaBrushes.Transparent,
                Cursor = Cursors.Hand,
                Focusable = true,
                FocusVisualStyle = null,
                ToolTip = L.F("dock_icon_tip", item.Name)
            };
            ToolTipService.SetInitialShowDelay(root, 120);

            TranslateTransform translate = new TranslateTransform(baseX, Math.Round(4.0 * sc));
            root.RenderTransform = translate;

            Grid inner = new Grid { ClipToBounds = false };
            Border highlight = new Border
            {
                CornerRadius = new CornerRadius(Math.Round(12.0 * sc)),
                Background = SlotRestBg,
                BorderBrush = SlotRestBg,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(1, 2, 1, 2)
            };
            inner.Children.Add(highlight);

            StarryHoverOverlayElement starryHover = new StarryHoverOverlayElement
            {
                Margin = new Thickness(2, 4, 2, 8)
            };
            inner.Children.Add(starryHover);

            bool hideNames = _dockCfg.HideAppNames;
            double iconPx = Math.Round((hideNames ? 46.0 : 40.0) * sc);

            BtthHoverRingElement btthHover = new BtthHoverRingElement
            {
                Margin = new Thickness(2, 4, 2, 4)
            };
            btthHover.SetIconMetrics(iconPx, hideNames);
            inner.Children.Add(btthHover);

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            double reflH = ScaledReflectionVisualHeight;
            MediaImage img = new MediaImage
            {
                Width = iconPx,
                Height = iconPx,
                Margin = hideNames
                    ? (showRefl ? new Thickness(0, Math.Round(3.0 * sc), 0, 0) : new Thickness(0))
                    : (showRefl ? new Thickness(0, Math.Round(3.0 * sc), 0, 0) : new Thickness(0, Math.Round(4.0 * sc), 0, Math.Round(3.0 * sc))),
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
                        Width = iconPx + Math.Round(4.0 * sc),
                        Height = reflH,
                        Margin = hideNames ? new Thickness(0, -1, 0, 0) : new Thickness(0, -1, 0, 1),
                        ClipToBounds = true,
                        IsHitTestVisible = false
                    };

                    // Subtle glassy waterline shimmer (shared frozen brush - zero per-slot allocation!)
                    Border waterLine = new Border
                    {
                        Height = 1,
                        Width = Math.Round(iconPx * 0.88),
                        VerticalAlignment = VerticalAlignment.Top,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Background = SharedWaterLineBrush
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
                        double sliceDisplayH = reflH / sliceCount;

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
                                Width = iconPx,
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
                            Width = iconPx,
                            Height = reflH,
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
                FontSize = Math.Max(9.0, Math.Round(11.2 * sc, 1)),
                FontWeight = FontWeights.Medium,
                FontFamily = L.GetUiFontFamily(),
                Foreground = curStyle.PrimaryTextBrush,
                Effect = curStyle.TextShadowEffect,
                MaxWidth = SlotPitch - Math.Round(10.0 * sc),
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Visibility = hideNames ? Visibility.Collapsed : Visibility.Visible
            };
            sp.Children.Add(lbl);

            inner.Children.Add(sp);

            // Subtle corner pin dot for pinned favorite applications
            if (item.IsPinned)
            {
                inner.Children.Add(new Border
                {
                    Width = 6,
                    Height = 6,
                    CornerRadius = new CornerRadius(3),
                    Background = CreateFrozenBrush(235, 168, 134, 255),
                    BorderBrush = CreateFrozenBrush(215, 255, 255, 255),
                    BorderThickness = new Thickness(0.9),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top,
                    Margin = new Thickness(0, 5, 6, 0),
                    IsHitTestVisible = false
                });
            }

            // Subtle glowing running indicator pill at the bottom of the slot
            Border runningDot = new Border
            {
                Width = Math.Max(5.0, Math.Round(6.0 * sc)),
                Height = Math.Max(3.0, Math.Round(3.4 * sc)),
                CornerRadius = new CornerRadius(Math.Max(1.5, Math.Round(2.0 * sc))),
                Background = RunningDotBg,
                BorderBrush = RunningDotBorder,
                BorderThickness = new Thickness(0.6),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, Math.Max(0.5, Math.Round(1.0 * sc))),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            inner.Children.Add(runningDot);

            // Floating compact caption shown on mouse hover OR keyboard focus whenever app names are hidden
            Border hoverNamePill = null;
            if (hideNames)
            {
                hoverNamePill = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(4, 0.5, 4, 1),
                    Background = CreateFrozenBrush(212, 24, 18, 42),
                    BorderBrush = CreateFrozenBrush(115, 255, 255, 255),
                    BorderThickness = new Thickness(0.6),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, 1.5),
                    MaxWidth = SlotPitch - 6,
                    Visibility = Visibility.Collapsed,
                    IsHitTestVisible = false,
                    Child = new TextBlock
                    {
                        Text = item.Name ?? "",
                        FontSize = 9.0,
                        FontWeight = FontWeights.Medium,
                        FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                        Foreground = MediaBrushes.White,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        TextAlignment = TextAlignment.Center
                    }
                };
                inner.Children.Add(hoverNamePill);
            }

            root.Child = inner;

            slot.Root = root;
            slot.Translate = translate;
            slot.IconScale = scale;
            slot.HighlightBg = highlight;
            slot.Label = lbl;
            slot.RunningDot = runningDot;
            slot.BtthHover = btthHover;
            if (FollowsFestival && FestivalEngine.IsBtthActive()
                && !string.IsNullOrEmpty(_btthSelectedItemPath)
                && string.Equals(_btthSelectedItemPath, item.Path, StringComparison.OrdinalIgnoreCase))
            {
                FestivalSettings fsetInit = FestivalEngine.EffectiveSettings;
                btthHover.SetSelected(true, fsetInit != null && fsetInit.ReducedFlashMode);
            }

            bool slotHovered = false;
            bool slotFocused = false;
            Action refreshSlotHoverFocus = delegate
            {
                bool active = slotHovered || slotFocused;
                AnimateScale(scale, active ? 1.18 : 1.0, active ? 150 : 180);
                if (active)
                {
                    if (FollowsFestival && FestivalEngine.IsBtthActive())
                    {
                        starryHover.SetState(false, false, false);
                        FestivalSettings fset = FestivalEngine.EffectiveSettings;
                        bool redM = (fset != null && fset.ReducedFlashMode);
                        btthHover.SetActive(true, redM);
                        highlight.Background = SlotRestBg;
                        highlight.BorderBrush = slotFocused ? CreateFrozenBrush(240, 255, 215, 160) : SlotRestBg;
                        highlight.BorderThickness = new Thickness(slotFocused ? 1.4 : 1.0);
                    }
                    else if (FollowsFestival && StarryThemeRenderer.IsStarryActive() && !slotFocused)
                    {
                        btthHover.SetActive(false, false);
                        highlight.Background = SlotRestBg;
                        highlight.BorderBrush = SlotRestBg;
                        starryHover.SetState(true, StarryThemeRenderer.IsCurrentDay(), false);
                    }
                    else
                    {
                        btthHover.SetActive(false, false);
                        starryHover.SetState(false, false, false);
                        highlight.Background = SlotHoverBg;
                        highlight.BorderBrush = slotFocused ? CreateFrozenBrush(240, 184, 146, 255) : SlotHoverBorder;
                        highlight.BorderThickness = new Thickness(slotFocused ? 1.8 : 1.0);
                    }
                }
                else
                {
                    btthHover.SetActive(false, false);
                    starryHover.SetState(false, false, false);
                    highlight.Background = SlotRestBg;
                    highlight.BorderBrush = SlotRestBg;
                    highlight.BorderThickness = new Thickness(1.0);
                }
                if (hoverNamePill != null)
                {
                    hoverNamePill.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                }
            };

            root.MouseEnter += delegate
            {
                slotHovered = true;
                refreshSlotHoverFocus();
            };

            root.MouseLeave += delegate
            {
                slotHovered = false;
                refreshSlotHoverFocus();
            };

            root.GotKeyboardFocus += delegate
            {
                slotFocused = true;
                refreshSlotHoverFocus();
            };

            root.LostKeyboardFocus += delegate
            {
                slotFocused = false;
                refreshSlotHoverFocus();
            };

            root.PreviewKeyDown += delegate(object s, KeyEventArgs ev)
            {
                if (ev.Key == Key.Enter || ev.Key == Key.Space)
                {
                    if (FollowsFestival && FestivalEngine.IsBtthActive()) btthHover.TriggerClickBurst();
                    LaunchItem(item, slot);
                    ev.Handled = true;
                }
                else if (ev.Key == Key.Right)
                {
                    MoveSlotKeyboardFocus(slot, 1);
                    ev.Handled = true;
                }
                else if (ev.Key == Key.Left)
                {
                    MoveSlotKeyboardFocus(slot, -1);
                    ev.Handled = true;
                }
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
                _reorderPreDragSnapshot = null;
                _reorderChangedDuringDrag = false;
                root.CaptureMouse();
                ev.Handled = true;
            };

            root.MouseMove += delegate(object s, MouseEventArgs ev)
            {
                if (_reorderSlot == slot && ev.LeftButton == MouseButtonState.Pressed && root.IsMouseCaptured)
                {
                    List<DockItemConfig> groupList = slot.Item.IsPinned ? _pinnedItems : _unpinnedItems;
                    double curX = ev.GetPosition(this).X;
                    double dx = curX - _reorderStartWinX;
                    if (!_isReorderingIcon && Math.Abs(dx) > 9.0 && groupList.Count > 1)
                    {
                        _isReorderingIcon = true;
                        _reorderPreDragSnapshot = CaptureOrderSnapshot();
                        _reorderChangedDuringDrag = false;
                        Panel.SetZIndex(root, 100);
                        AnimateScale(scale, 1.12, 100);
                        highlight.Background = SlotDragBg;
                        highlight.BorderBrush = SlotDragBorder;
                    }

                    if (_isReorderingIcon)
                    {
                        double newX = _reorderOrigSlotX + dx;
                        slot.Translate.X = newX;

                        // Check if dragged past a neighbor's center within same pinned/unpinned group and swap order live!
                        int curItemIdx = groupList.IndexOf(slot.Item);
                        if (curItemIdx >= 0)
                        {
                            double shiftSlots = Math.Round(dx / SlotPitch);
                            if (Math.Abs(shiftSlots) >= 1.0)
                            {
                                int step = shiftSlots > 0 ? 1 : -1;
                                int nextIdx = curItemIdx + step;
                                if (!slot.Item.IsPinned && _dockCfg.LoopScrolling)
                                {
                                    nextIdx = ((nextIdx % groupList.Count) + groupList.Count) % groupList.Count;
                                }
                                else if (!slot.Item.IsPinned && IsPagedMode)
                                {
                                    int pStart = _currentPage * _itemsPerPage;
                                    int pEnd = Math.Min(groupList.Count - 1, pStart + _itemsPerPage - 1);
                                    if (nextIdx < pStart || nextIdx > pEnd) nextIdx = curItemIdx;
                                }
                                if (nextIdx >= 0 && nextIdx < groupList.Count && nextIdx != curItemIdx)
                                {
                                    DockItemConfig moving = groupList[curItemIdx];
                                    groupList.RemoveAt(curItemIdx);
                                    groupList.Insert(nextIdx, moving);
                                    _dockCfg.Items.Clear();
                                    _dockCfg.Items.AddRange(_pinnedItems);
                                    _dockCfg.Items.AddRange(_unpinnedItems);
                                    _reorderChangedDuringDrag = true;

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
                bool changedOrder = _reorderChangedDuringDrag;
                List<ReorderSnapshotEntry> preSnap = _reorderPreDragSnapshot;
                if (wasCaptured) root.ReleaseMouseCapture();
                _reorderSlot = null;
                _isReorderingIcon = false;
                _reorderPreDragSnapshot = null;
                _reorderChangedDuringDrag = false;
                Panel.SetZIndex(root, 0);
                AnimateScale(scale, 1.18, 120);

                if (wasReordering)
                {
                    if (changedOrder && preSnap != null)
                    {
                        PushReorderUndoSnapshot(preSnap);
                        AppDataStore.Save(_config);
                        FlashUndoReorderPill();
                    }
                    RebuildTrackPreservingScroll();
                }
                else if (wasCaptured)
                {
                    if (FollowsFestival && FestivalEngine.IsBtthActive()) btthHover.TriggerClickBurst();
                    LaunchItem(item, slot);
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
            DoubleAnimation ax = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = SharedEaseOut };
            DoubleAnimation ay = new DoubleAnimation(target, TimeSpan.FromMilliseconds(durationMs)) { EasingFunction = SharedEaseOut };
            RenderPerformance.ApplyAnimationFrameRate(ax);
            RenderPerformance.ApplyAnimationFrameRate(ay);
            transform.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            transform.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }

        private void SyncSlotsOrderDuringDrag(ConveyorSlot draggedSlot)
        {
            if (draggedSlot != null && draggedSlot.Item != null && draggedSlot.Item.IsPinned)
            {
                for (int i = 0; i < _pinnedSlots.Count; i++)
                {
                    ConveyorSlot ps = _pinnedSlots[i];
                    int pi = _pinnedItems.IndexOf(ps.Item);
                    if (pi < 0) continue;
                    ps.BaseX = pi * SlotPitch;
                    if (!(_isReorderingIcon && ps == _reorderSlot))
                    {
                        ps.Translate.X = ps.BaseX;
                    }
                }
                return;
            }
            // Reassign BaseX according to updated _unpinnedItems order so neighbors glide aside immediately
            int baseCount = _unpinnedItems.Count;
            if (baseCount <= 0) return;

            for (int i = 0; i < _slots.Count; i++)
            {
                ConveyorSlot s = _slots[i];
                int itemIdx = _unpinnedItems.IndexOf(s.Item);
                if (itemIdx < 0) continue;
                int copyBlock = s.SlotIndex / baseCount;
                s.BaseX = (copyBlock * baseCount + itemIdx) * SlotPitch;
            }
            LayoutSlots();
        }

        private void StartBtthLandingQuake()
        {
            if (RenderPerformance.AllowStaticGlassOnly || _isDraggingWindow || _isResizingWidth || _drawerAnimating || !IsVisible) return;
            _btthQuakeBaseLeft = Left;
            _btthQuakeBaseTop = Top;
            _btthQuakeElapsed = 0.0;
            _btthQuakeActive = true;
        }

        private void OnCompositionRendering(object sender, EventArgs e)
        {
            if (_isDraggingWindow || _isResizingWidth) return;
            if (!IsVisible && !_drawerAnimating)
            {
                UpdateRenderingLoopState();
                return;
            }

            double now = _stopwatch.Elapsed.TotalSeconds;
            double dt;
            if (!RenderPerformance.ShouldRenderFrame(now, ref _lastFrameTime, out dt)) return;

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
                    UpdateRenderingLoopState();
                    return;
                }
                else if (_frameDecor != null)
                {
                    _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
                }
            }

            if (!IsVisible)
            {
                UpdateRenderingLoopState();
                return;
            }

            if (_btthQuakeActive)
            {
                const double QuakeDur = 0.62;
                _btthQuakeElapsed += dt;
                if (_btthQuakeElapsed >= QuakeDur || _drawerAnimating)
                {
                    _btthQuakeActive = false;
                    Left = _btthQuakeBaseLeft;
                    Top = _btthQuakeBaseTop;
                    if (_frameDecor != null && _frameDecor.IsVisible)
                    {
                        _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
                    }
                }
                else
                {
                    double qt = _btthQuakeElapsed;
                    double dScale = Math.Max(0.70, Math.Min(1.45, EffectiveScalePercent / 100.0));
                    double decay = Math.Exp(-qt * 6.4);
                    double amp = 9.0 * dScale * decay;
                    double slamDrop = 10.5 * dScale * Math.Exp(-qt * 15.5) * Math.Cos(qt * 28.0);
                    double qx = Math.Round(amp * (Math.Sin(qt * 142.0) * 0.72 + Math.Cos(qt * 224.0) * 0.32));
                    double qy = Math.Round(amp * (Math.Cos(qt * 118.0) * 0.65 + Math.Sin(qt * 196.0) * 0.30) + slamDrop);
                    Left = _btthQuakeBaseLeft + qx;
                    Top = _btthQuakeBaseTop + qy;
                    if (_frameDecor != null && _frameDecor.IsVisible)
                    {
                        _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
                    }
                }
            }

            if (_themeDirtyWhileHidden)
            {
                ApplyTheme(false);
            }

            bool themeTick = ShouldTickThemeAnimations();
            if (themeTick && _festivalLayer != null && _festivalLayer.IsActive)
            {
                _festivalLayer.Tick(dt, now);
            }
            if (_frameDecor != null && _frameDecor.IsVisible && (themeTick || _frameDecor.HasActiveBurst))
            {
                _frameDecor.Tick(dt, now);
            }

            // Smooth interactive Liquid Glass cursor specular glint (auto-sleeps when cursor leaves!)
            if (_liquidGlintActive && _liquidGlintSpot != null)
            {
                double opDiff = _glintTargetOpacity - _glintOpacity;
                if (Math.Abs(opDiff) > 0.004)
                {
                    _glintOpacity += opDiff * (1.0 - Math.Exp(-14.0 * dt));
                    if (Math.Abs(_glintTargetOpacity - _glintOpacity) <= 0.004) _glintOpacity = _glintTargetOpacity;
                    _liquidGlintSpot.Opacity = _glintOpacity;
                    if (_liquidTopCaustic != null) _liquidTopCaustic.Opacity = _glintOpacity * 0.85;
                }
                if (_glintOpacity > 0.005)
                {
                    double follow = 1.0 - Math.Exp(-18.0 * dt);
                    _glintCurX += (_glintTargetX - _glintCurX) * follow;
                    _glintCurY += (_glintTargetY - _glintCurY) * follow;
                    _liquidGlintTf.X = _glintCurX - 110.0;
                    _liquidGlintTf.Y = _glintCurY - 64.0;
                    if (_liquidCausticTf != null) _liquidCausticTf.X = _glintCurX - 68.0;
                }
            }

            if (_totalTrackWidth <= 0 || _slots.Count == 0)
            {
                UpdateRenderingLoopState();
                return;
            }

            bool activelyMoving = false;
            if (_dockCfg.LoopScrolling)
            {
                bool shouldPause = _isFullscreenSuppressed || _dockCfg.Paused || _isMouseOverDock || _isContextMenuOpen || _isReorderingIcon || _isAllIconsPopupOpen || _easterIconsHidden;
                double targetSpeed = shouldPause ? 0.0 : (_dockCfg.Speed * _dockCfg.Direction);

                double dampRate = shouldPause ? 26.0 : 10.0;
                _currentSpeed += (targetSpeed - _currentSpeed) * (1.0 - Math.Exp(-dampRate * dt));
                if (shouldPause && Math.Abs(_currentSpeed) <= 0.05) _currentSpeed = 0.0;

                if (Math.Abs(_wheelBoost) > 0.2)
                {
                    _scrollOffset += _wheelBoost * dt;
                    _wheelBoost *= Math.Exp(-8.5 * dt);
                    activelyMoving = true;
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
                    activelyMoving = true;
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
                    activelyMoving = true;
                }
            }
            else
            {
                // Static non-looping mode: completely still, smooth mouse-wheel horizontal scroll clamped to [0, maxScroll]
                _currentSpeed = 0;
                if (Math.Abs(_wheelBoost) > 0.2)
                {
                    double viewW = (_scrollViewport != null && _scrollViewport.ActualWidth > 0)
                        ? _scrollViewport.ActualWidth : GetExpectedViewportWidth();
                    double maxScroll = Math.Max(0.0, _totalTrackWidth - viewW);

                    _scrollOffset += _wheelBoost * dt;
                    if (_scrollOffset < 0.0) { _scrollOffset = 0.0; _wheelBoost = 0; }
                    else if (_scrollOffset > maxScroll) { _scrollOffset = maxScroll; _wheelBoost = 0; }
                    else { _wheelBoost *= Math.Exp(-9.5 * dt); }

                    LayoutSlots();
                    activelyMoving = true;
                }
                else
                {
                    _wheelBoost = 0;
                }
            }

            // Animate water reflections according to effective runtime performance tier (non-destructive!)
            if (!_isFullscreenSuppressed && RenderPerformance.IsDynamicReflectionEnabledForDock(EffectiveVisualDock))
            {
                string quality = RenderPerformance.GetEffectiveReflectionQuality(EffectiveVisualDock);
                if (string.Equals(quality, "high", StringComparison.OrdinalIgnoreCase))
                {
                    // Full target FPS while hovering/scrolling; gentle 30Hz pacing when untouched to cut WS_EX_LAYERED readback in half
                    double highInterval = (_isMouseOverDock || activelyMoving) ? 0.0 : 0.032;
                    if (now - _lastHighWaveUpdate >= highInterval)
                    {
                        _lastHighWaveUpdate = now;
                        for (int pass = 0; pass < 2; pass++)
                        {
                            List<ConveyorSlot> list = (pass == 0) ? _pinnedSlots : _slots;
                            for (int i = 0; i < list.Count; i++)
                            {
                                ConveyorSlot slot = list[i];
                                if (slot.Root.Visibility != Visibility.Visible || slot.Root.Opacity <= 0.02 || slot.RippleSliceTransforms == null) continue;
                                double phaseBase = now * 3.1 + (pass * 13 + slot.SlotIndex) * 0.72;
                                for (int s = 0; s < slot.RippleSliceTransforms.Length; s++)
                                {
                                    TranslateTransform tf = slot.RippleSliceTransforms[s];
                                    if (tf == null) continue;
                                    double amp = 0.35 + s * 0.44;
                                    tf.X = Math.Sin(phaseBase + s * 1.15) * amp;
                                }
                            }
                        }
                    }
                }
                else if (string.Equals(quality, "medium", StringComparison.OrdinalIgnoreCase))
                {
                    // Throttled ~20fps gentle water shimmer to keep CPU usage minimal
                    if (now - _lastMediumWaveUpdate >= 0.05)
                    {
                        _lastMediumWaveUpdate = now;
                        for (int pass = 0; pass < 2; pass++)
                        {
                            List<ConveyorSlot> list = (pass == 0) ? _pinnedSlots : _slots;
                            for (int i = 0; i < list.Count; i++)
                            {
                                ConveyorSlot slot = list[i];
                                if (slot.Root.Visibility != Visibility.Visible || slot.Root.Opacity <= 0.02 || slot.MediumWaveTransform == null) continue;
                                double wave = Math.Sin(now * 2.1 + (pass * 13 + slot.SlotIndex) * 0.85);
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

            UpdateRenderingLoopState();
        }

        private void LayoutSlots()
        {
            double trackW = _totalTrackWidth;
            if (trackW <= 0) return;

            double viewW = (_scrollViewport != null && _scrollViewport.ActualWidth > 0)
                ? _scrollViewport.ActualWidth : GetExpectedViewportWidth();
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
                int endIdx = Math.Min(_unpinnedItems.Count, startIdx + _itemsPerPage);
                int countOnPage = Math.Max(0, endIdx - startIdx);
                double pageContentW = countOnPage * SlotPitch;
                double centerPad = (_pinnedItems.Count > 0) ? 0.0 : Math.Max(0.0, (pageViewW - pageContentW) * 0.5);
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

                    int itemIdx = _unpinnedItems.IndexOf(slot.Item);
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

        private void SetBtthSelectedSlot(ConveyorSlot selectedSlot)
        {
            if (!(FollowsFestival && FestivalEngine.IsBtthActive()) || selectedSlot == null || selectedSlot.Item == null)
            {
                ClearBtthSelectedSlot();
                return;
            }
            FestivalSettings fset = FestivalEngine.EffectiveSettings;
            bool redM = (fset != null && fset.ReducedFlashMode);
            _btthSelectedItemPath = selectedSlot.Item.Path;
            for (int i = 0; i < _pinnedSlots.Count; i++)
            {
                if (_pinnedSlots[i].BtthHover != null)
                {
                    _pinnedSlots[i].BtthHover.SetSelected(_pinnedSlots[i] == selectedSlot, redM);
                }
            }
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].BtthHover != null)
                {
                    _slots[i].BtthHover.SetSelected(_slots[i] == selectedSlot, redM);
                }
            }
        }

        private void ClearBtthSelectedSlot()
        {
            _btthSelectedItemPath = null;
            FestivalSettings fset = FestivalEngine.EffectiveSettings;
            bool redM = (fset != null && fset.ReducedFlashMode);
            for (int i = 0; i < _pinnedSlots.Count; i++)
            {
                if (_pinnedSlots[i].BtthHover != null) _pinnedSlots[i].BtthHover.SetSelected(false, redM);
            }
            for (int i = 0; i < _slots.Count; i++)
            {
                if (_slots[i].BtthHover != null) _slots[i].BtthHover.SetSelected(false, redM);
            }
        }

        private void LaunchItem(DockItemConfig item)
        {
            LaunchItem(item, null);
        }

        private void LaunchItem(DockItemConfig item, ConveyorSlot clickedSlot)
        {
            if (item == null || string.IsNullOrEmpty(item.Path)) return;

            DateTime now = DateTime.UtcNow;
            if (string.Equals(_lastLaunchPath, item.Path, StringComparison.OrdinalIgnoreCase) &&
                (now - _lastLaunchTime).TotalMilliseconds < 280)
            {
                return;
            }
            _lastLaunchTime = now;
            _lastLaunchPath = item.Path;

            if (_activeWindowPicker != null)
            {
                _activeWindowPicker.CloseSafely();
                _activeWindowPicker = null;
            }

            // Hold Shift while clicking an icon to always launch a brand-new instance directly
            bool shiftHeld = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (shiftHeld)
            {
                PlayIconBounce(clickedSlot);
                if (LaunchProcessDirect(item)) SetBtthSelectedSlot(clickedSlot);
                return;
            }

            // Check if this shortcut already has running external window(s)
            List<TrackedAppWindow> runningWins = AppWindowTracker.FindWindowsForShortcut(item.Path, item.Name, null);
            if (runningWins.Count == 0)
            {
                PlayIconBounce(clickedSlot);
                if (LaunchProcessDirect(item)) SetBtthSelectedSlot(clickedSlot);
                return;
            }

            if (runningWins.Count == 1)
            {
                SetBtthSelectedSlot(clickedSlot);
                HandleSingleWindowToggle(item, runningWins[0], clickedSlot);
                return;
            }

            // Multiple windows (>= 2): pop up our sleek glass mini window preview picker near this icon!
            Rect anchorDip = GetSlotScreenRectDip(clickedSlot);
            BitmapSource appIcon = GetCachedIcon(item.Path);
            _activeWindowPicker = new AppWindowPickerPopup(
                item.Name,
                appIcon,
                runningWins,
                anchorDip,
                this,
                delegate(TrackedAppWindow picked)
                {
                    SetBtthSelectedSlot(clickedSlot);
                    HandleSingleWindowToggle(item, picked, clickedSlot);
                },
                delegate
                {
                    PlayIconBounce(clickedSlot);
                    if (LaunchProcessDirect(item)) SetBtthSelectedSlot(clickedSlot);
                },
                delegate
                {
                    MinimizeAllAppWindows(item, runningWins, clickedSlot);
                });
            _activeWindowPicker.Show();
        }

        private bool LaunchProcessDirect(DockItemConfig item)
        {
            try
            {
                if (!File.Exists(item.Path) && !Directory.Exists(item.Path))
                {
                    MessageBox.Show(L.F("dlg_shortcut_missing_msg", item.Path), L.T("dlg_shortcut_missing_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }
                ProcessStartInfo psi = new ProcessStartInfo { FileName = item.Path, UseShellExecute = true };
                string dir = Path.GetDirectoryName(item.Path);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) psi.WorkingDirectory = dir;
                Process.Start(psi);
                ScheduleRunningDotRefreshSoon(650);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show(L.F("dlg_open_fail_msg", item.Name, ex.Message), L.T("dlg_launch_fail_title"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
        }

        private bool ShouldPlayGenieAnimation()
        {
            if (_config != null && !_config.WindowGenieAnimationEnabled) return false;
            if (RenderPerformance.AllowStaticGlassOnly) return false;
            try { if (!SystemParameters.ClientAreaAnimation) return false; } catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
            return true;
        }

        private Rect GetSlotScreenRectDip(ConveyorSlot slot)
        {
            double sx, sy;
            NativeMethods.GetVisualDpiScale(this, out sx, out sy);
            if (sx <= 0.1) sx = 1.0;
            if (sy <= 0.1) sy = 1.0;

            if (slot != null && slot.Root != null && slot.Root.IsLoaded)
            {
                try
                {
                    MediaPoint tlPx = slot.Root.PointToScreen(new MediaPoint(0, 0));
                    double w = Math.Max(24.0, slot.Root.ActualWidth > 1 ? slot.Root.ActualWidth : slot.Root.Width);
                    double h = Math.Max(24.0, slot.Root.ActualHeight > 1 ? slot.Root.ActualHeight : slot.Root.Height);
                    return new Rect(tlPx.X / sx, tlPx.Y / sy, w, h);
                }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
            }
            double cx = Left + Math.Max(40.0, Width * 0.5) - 24.0;
            double cy = Top + Math.Max(20.0, Height * 0.5) - 24.0;
            return new Rect(cx, cy, 48.0, 48.0);
        }

        private void PlayIconBounce(ConveyorSlot slot)
        {
            if (slot == null || slot.IconScale == null) return;
            try
            {
                DoubleAnimationUsingKeyFrames kf = new DoubleAnimationUsingKeyFrames();
                kf.KeyFrames.Add(new EasingDoubleKeyFrame(0.84, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(70))));
                kf.KeyFrames.Add(new EasingDoubleKeyFrame(1.16, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(185))));
                kf.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(280))));
                RenderPerformance.ApplyAnimationFrameRate(kf);
                slot.IconScale.BeginAnimation(ScaleTransform.ScaleXProperty, kf);
                slot.IconScale.BeginAnimation(ScaleTransform.ScaleYProperty, kf);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
        }

        private void HandleSingleWindowToggle(DockItemConfig item, TrackedAppWindow win, ConveyorSlot slot)
        {
            if (win == null) return;
            bool useGenie = ShouldPlayGenieAnimation();
            Rect iconDip = GetSlotScreenRectDip(slot);

            if (win.IsMinimized)
            {
                // Minimized -> reverse Genie pop-out from icon & restore to foreground!
                PlayIconBounce(slot);
                if (useGenie)
                {
                    Rect targetPx = AppWindowTracker.GetWindowTargetBoundsPx(win.Hwnd);
                    BitmapSource bmp = AppWindowTracker.TryGetCachedWindowSnapshot(win.Hwnd);
                    if (bmp == null)
                    {
                        bmp = AppWindowTracker.CreateFallbackCardBitmap(GetCachedIcon(item.Path), win.Title, 440, 270);
                    }
                    if (!targetPx.IsEmpty && bmp != null)
                    {
                        WindowGenieStageWindow.Play(
                            this, bmp, targetPx, iconDip, true,
                            null,
                            delegate
                            {
                                AppWindowTracker.ActivateOrRestoreWindow(win.Hwnd);
                                ScheduleRunningDotRefreshSoon(160);
                            });
                        return;
                    }
                }
                AppWindowTracker.ActivateOrRestoreWindow(win.Hwnd);
                ScheduleRunningDotRefreshSoon(160);
                return;
            }

            if (win.IsForeground)
            {
                // Active foreground -> smooth Genie suction into icon + clean minimize!
                PlayIconBounce(slot);
                if (useGenie)
                {
                    Rect boundsPx;
                    BitmapSource bmp = AppWindowTracker.CaptureWindowBitmap(win.Hwnd, 1280, out boundsPx);
                    if (bmp != null && !boundsPx.IsEmpty)
                    {
                        AppWindowTracker.CacheWindowSnapshot(win.Hwnd, bmp);
                        WindowGenieStageWindow.Play(
                            this, bmp, boundsPx, iconDip, false,
                            delegate { AppWindowTracker.MinimizeWindowInstant(win.Hwnd); },
                            delegate { ScheduleRunningDotRefreshSoon(160); });
                        return;
                    }
                }
                AppWindowTracker.MinimizeWindowInstant(win.Hwnd);
                ScheduleRunningDotRefreshSoon(160);
                return;
            }

            // Running in background -> activate cleanly to foreground!
            PlayIconBounce(slot);
            AppWindowTracker.ActivateOrRestoreWindow(win.Hwnd);
            ScheduleRunningDotRefreshSoon(160);
        }

        private void MinimizeAllAppWindows(DockItemConfig item, List<TrackedAppWindow> wins, ConveyorSlot slot)
        {
            if (wins == null || wins.Count == 0) return;
            TrackedAppWindow hero = null;
            List<TrackedAppWindow> others = new List<TrackedAppWindow>();
            for (int i = 0; i < wins.Count; i++)
            {
                TrackedAppWindow w = wins[i];
                if (w.IsMinimized) continue;
                if (hero == null && w.IsForeground) hero = w;
                else others.Add(w);
            }
            if (hero == null && others.Count > 0)
            {
                hero = others[0];
                others.RemoveAt(0);
            }

            for (int i = 0; i < others.Count; i++)
            {
                AppWindowTracker.MinimizeWindowInstant(others[i].Hwnd);
            }
            if (hero != null)
            {
                hero.IsForeground = true;
                HandleSingleWindowToggle(item, hero, slot);
            }
            else
            {
                ScheduleRunningDotRefreshSoon(160);
            }
        }

        private void ScheduleRunningDotRefreshSoon(int delayMs)
        {
            AppScheduler.ScheduleOnce("dock_rundot_" + _dockCfg.Id, TimeSpan.FromMilliseconds(delayMs), delegate
            {
                if (_allowClose) return;
                RefreshRunningIndicatorDots();
            });
        }

        private void RefreshRunningIndicatorDots()
        {
            if (_allowClose || !IsVisible) return;
            if (RenderPerformance.IsPausedForLock || (_hwnd != IntPtr.Zero && NativeMethods.IsMonitorOccupiedByFullscreenApp(_hwnd))) return;
            if (_pinnedSlots.Count == 0 && _slots.Count == 0) return;

            try
            {
                List<TrackedAppWindow> snap = AppWindowTracker.TakeRunningWindowSnapshot();
                double sc = EffectiveScale;
                double dotWRun = Math.Max(5.0, Math.Round(6.0 * sc));
                double dotWFg = Math.Max(10.0, Math.Round(15.0 * sc));

                // Avoid repeated shortcut matching for duplicate wrapped conveyor slots by memoizing per path
                Dictionary<string, int> stateByPath = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                Action<List<ConveyorSlot>> applyList = delegate(List<ConveyorSlot> list)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        ConveyorSlot s = list[i];
                        if (s == null || s.RunningDot == null || s.Item == null || string.IsNullOrEmpty(s.Item.Path)) continue;
                        int state; // 0 = not running, 1 = running, 2 = foreground
                        if (!stateByPath.TryGetValue(s.Item.Path, out state))
                        {
                            List<TrackedAppWindow> matches = AppWindowTracker.FindWindowsForShortcut(s.Item.Path, s.Item.Name, snap);
                            state = 0;
                            if (matches.Count > 0)
                            {
                                state = 1;
                                for (int m = 0; m < matches.Count; m++)
                                {
                                    if (matches[m].IsForeground) { state = 2; break; }
                                }
                            }
                            stateByPath[s.Item.Path] = state;
                        }

                        if (state == 0)
                        {
                            if (s.RunningDot.Visibility != Visibility.Collapsed)
                            {
                                s.RunningDot.Visibility = Visibility.Collapsed;
                            }
                        }
                        else
                        {
                            if (s.RunningDot.Visibility != Visibility.Visible)
                            {
                                s.RunningDot.Visibility = Visibility.Visible;
                            }
                            double wantW = (state == 2) ? dotWFg : dotWRun;
                            if (Math.Abs(s.RunningDot.Width - wantW) > 0.4) s.RunningDot.Width = wantW;
                            SolidColorBrush wantBrush = (state == 2) ? RunningDotFg : RunningDotBg;
                            if (s.RunningDot.Background != wantBrush) s.RunningDot.Background = wantBrush;
                        }
                    }
                };

                applyList(_pinnedSlots);
                applyList(_slots);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
        }

        private void OnDockMouseEnter(object sender, MouseEventArgs e)
        {
            _isMouseOverDock = true;
            SetHoverChromeVisible(true);
            if (_liquidGlintActive)
            {
                MediaPoint p = e.GetPosition(_outerGlassBorder);
                _glintTargetX = p.X;
                _glintTargetY = p.Y;
                if (_glintOpacity <= 0.01) { _glintCurX = p.X; _glintCurY = p.Y; }
                _glintTargetOpacity = 0.82;
            }
            UpdateRenderingLoopState();
        }

        private void OnDockMouseLeave(object sender, MouseEventArgs e)
        {
            _isMouseOverDock = false;
            if (_chromeHideTimer != null)
            {
                _chromeHideTimer.Stop();
                _chromeHideTimer.Start();
            }
            if (_liquidGlintActive)
            {
                _glintTargetOpacity = 0.0;
            }
            UpdateRenderingLoopState();
        }

        private void OnDockPreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_liquidGlintActive) return;
            MediaPoint p = e.GetPosition(_outerGlassBorder);
            _glintTargetX = p.X;
            _glintTargetY = p.Y;
            _glintTargetOpacity = 0.82;
            UpdateRenderingLoopState();
        }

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
            UpdateRenderingLoopState();
            e.Handled = true;
        }

        private void OnGripMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            _suppressNextNineDotClick = (_allIconsPopup != null &&
                (_allIconsPopup.IsPopupOpenOrOpening || (RenderPerformance.NowSeconds - _allIconsPopup.LastClosedAtSeconds) < 0.25));
            if (_allIconsPopup != null && _allIconsPopup.IsPopupOpenOrOpening)
            {
                _allIconsPopup.Dismiss(true);
            }
            NativeMethods.GetCursorPos(out _gripDownCursorPx);
            _gripPointerDown = true;
            _gripDraggedWindow = false;
            _dragGrip.CaptureMouse();
            e.Handled = true;
        }

        private void OnGripMouseMove(object sender, MouseEventArgs e)
        {
            if (!_gripPointerDown || e.LeftButton != MouseButtonState.Pressed) return;
            if (_dockCfg.Locked || _dockCfg.DrawerMode) return;

            NativeMethods.WIN32_POINT cur;
            if (!NativeMethods.GetCursorPos(out cur)) return;
            double dx = cur.X - _gripDownCursorPx.X;
            double dy = cur.Y - _gripDownCursorPx.Y;
            if ((dx * dx + dy * dy) > 36.0)
            {
                _gripPointerDown = false;
                _gripDraggedWindow = true;
                if (_dragGrip.IsMouseCaptured) _dragGrip.ReleaseMouseCapture();
                StartWindowDrag();
                e.Handled = true;
            }
        }

        private void OnGripMouseUp(object sender, MouseButtonEventArgs e)
        {
            bool wasDown = _gripPointerDown;
            bool dragged = _gripDraggedWindow;
            bool suppress = _suppressNextNineDotClick;
            _gripPointerDown = false;
            _gripDraggedWindow = false;
            _suppressNextNineDotClick = false;
            if (_dragGrip.IsMouseCaptured) _dragGrip.ReleaseMouseCapture();

            if (wasDown && !dragged && !suppress)
            {
                ToggleAllIconsPopup();
            }
            e.Handled = true;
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
            if (_btthQuakeActive)
            {
                _btthQuakeActive = false;
                Left = _btthQuakeBaseLeft;
                Top = _btthQuakeBaseTop;
            }
            DismissAllIconsPopup(false);
            _isDraggingWindow = true;
            try
            {
                // Suspend rectangular DWM blur-behind during DragMove to eliminate Windows 11 rubber-band drag lag
                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                }
                DragMove();
                // Group E4: 12 DIP edge/centerline magnetic snap (hold Shift to disable) + auto-hide taskbar clearance + relative pos
                Rect curWa = DisplayPositionHelper.GetWorkAreaForRectDip(Left, Top, Width, Height, this);
                bool shiftBypass = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                double sLeft, sTop;
                DisplayPositionHelper.SnapToWorkAreaEdges(
                    Left, Top, Width, Height, curWa, shiftBypass, DisplayPositionHelper.IsTaskbarAutoHideEnabled(),
                    out sLeft, out sTop);
                Left = sLeft;
                Top = sTop;
                _dockCfg.Left = Left;
                _dockCfg.Top = Top;
                double relX, relY;
                DisplayPositionHelper.ComputeRelativePosition(Left, Top, Width, Height, curWa, out relX, out relY);
                _dockCfg.MonitorDeviceName = DisplayPositionHelper.GetMonitorDeviceNameForRect(Left, Top, Width, Height, this);
                _dockCfg.RelWorkX = relX;
                _dockCfg.RelWorkY = relY;
                RefreshAdaptiveScaleIfNeeded();
                AppDataStore.SaveDeferred(_config, 150);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "ConveyorWindow"); }
            finally
            {
                _isDraggingWindow = false;
                ApplyTheme(false);
                if (_dockCfg.PinToDesktop) ApplyPinMode();
                SyncFrameDecor();
                UpdateRenderingLoopState();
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
                string activeKey = FollowsFestival ? FestivalEngine.GetCurrentActiveKey() : "none";
                if (!string.Equals(activeKey, "none", StringComparison.OrdinalIgnoreCase) && IsVisible && Opacity > 0.02)
                {
                    _frameDecor.SyncPositionOnly(Left, Top, IsVisible, Opacity);
                }
                else
                {
                    _frameDecor.HideDecor();
                }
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
            menu.Closed += delegate { _isContextMenuOpen = false; UpdateRenderingLoopState(); };
            _isContextMenuOpen = true;

            if (targetItem != null)
            {
                MenuItem openItem = new MenuItem { Header = L.F("menu_open_item", targetItem.Name) };
                openItem.Click += delegate { LaunchItem(targetItem); };
                menu.Items.Add(openItem);

                MenuItem pinAppItem = new MenuItem
                {
                    Header = targetItem.IsPinned ? L.T("menu_unpin_item") : L.T("menu_pin_item"),
                    IsCheckable = true,
                    IsChecked = targetItem.IsPinned
                };
                pinAppItem.Click += delegate { ToggleItemPinned(targetItem); };
                menu.Items.Add(pinAppItem);

                MenuItem restoreOneItem = new MenuItem { Header = L.F("menu_restore_one", targetItem.Name) };
                restoreOneItem.Click += delegate
                {
                    string actualPath;
                    if (AppDataStore.RestoreShortcutToDesktop(targetItem, out actualPath))
                    {
                        AppDataStore.Save(_config);
                        DesktopIconPositioner.RestorePositionsOnDesktop(
                            new List<DockItemConfig> { targetItem },
                            new List<string> { actualPath });
                    }
                };
                menu.Items.Add(restoreOneItem);

                MenuItem removeItem = new MenuItem { Header = L.F("menu_remove_one", targetItem.Name) };
                removeItem.Click += delegate
                {
                    if (!TryRestoreBeforeRemove(targetItem)) return;
                    int removedIdx = _dockCfg.Items.IndexOf(targetItem);
                    string removedName = targetItem.Name ?? "";
                    bool addedExcluded = !_dockCfg.ExcludedShortcutNames.Contains(removedName);
                    if (addedExcluded)
                    {
                        _dockCfg.ExcludedShortcutNames.Add(removedName);
                    }
                    _dockCfg.Items.Remove(targetItem);
                    AppDataStore.Save(_config);
                    RebuildTrackPreservingScroll();

                    // Group E3: 5-second G4 Undo Toast after removing an icon from Conveyor!
                    DesignTokens.ShowToast(
                        L.F("undo_toast_removed", removedName),
                        L.T("undo_toast_btn"),
                        delegate
                        {
                            if (!_dockCfg.Items.Contains(targetItem))
                            {
                                int ins = Math.Max(0, Math.Min(_dockCfg.Items.Count, removedIdx));
                                _dockCfg.Items.Insert(ins, targetItem);
                                if (addedExcluded) _dockCfg.ExcludedShortcutNames.Remove(removedName);
                                AppDataStore.Save(_config);
                                RebuildTrackPreservingScroll();
                            }
                        },
                        5000);
                };
                menu.Items.Add(removeItem);
                menu.Items.Add(new Separator());
            }

            // Multi-conveyor management submenu
            MenuItem manageDockMenu = new MenuItem { Header = L.F("dock_manage_menu", _dockCfg.Name ?? L.T("dock_default_name")) };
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
                pauseItem.Click += delegate { _dockCfg.Paused = !_dockCfg.Paused; AppDataStore.Save(_config); UpdateRenderingLoopState(); };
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

            if (FollowsFestival && FestivalEngine.IsBtthActive())
            {
                MenuItem btthReplayMi = new MenuItem { Header = L.T("btth_menu_replay") };
                btthReplayMi.Click += delegate { LaunchBtthEntrance(false, null); };
                menu.Items.Add(btthReplayMi);
            }

            MenuItem orderMenu = new MenuItem { Header = L.T("menu_manage_order") };
            orderMenu.Click += delegate { OpenOrderManager(); };
            menu.Items.Add(orderMenu);

            // Proportional overall scale submenu (Auto-Fit Screen + 60%..150% instant switch)
            MenuItem scaleMenu = new MenuItem { Header = L.T("menu_dock_scale") };
            int autoPct = ComputeAdaptiveScaleForCurrentScreen();
            MenuItem autoScaleMi = new MenuItem
            {
                Header = L.F("menu_dock_scale_auto", autoPct),
                IsCheckable = true,
                IsChecked = _dockCfg.AutoScaleToScreen
            };
            autoScaleMi.Click += delegate
            {
                SetScaleSettings(true, _dockCfg.ScalePercent, false);
                AppDataStore.Save(_config);
                _host.NotifySettingsChanged();
            };
            scaleMenu.Items.Add(autoScaleMi);
            scaleMenu.Items.Add(new Separator());
            int[] quickScales = new int[] { 70, 85, 100, 115, 130, 150 };
            for (int qi = 0; qi < quickScales.Length; qi++)
            {
                int qs = quickScales[qi];
                MenuItem smi = new MenuItem
                {
                    Header = qs + "%",
                    IsCheckable = true,
                    IsChecked = (!_dockCfg.AutoScaleToScreen && _dockCfg.ScalePercent == qs)
                };
                smi.Click += delegate
                {
                    SetScaleSettings(false, qs, false);
                    AppDataStore.Save(_config);
                    _host.NotifySettingsChanged();
                };
                scaleMenu.Items.Add(smi);
            }
            menu.Items.Add(scaleMenu);

            // Windows System Taskbar mode submenu (Keep / Auto-Hide / Fully Off — instant save)
            MenuItem sysTbMenu = new MenuItem { Header = L.T("menu_sys_tb_mode") };
            string curSysTb = SystemTaskbarManager.NormalizeMode(_config != null ? _config.SystemTaskbarMode : "keep");
            string[,] tbOpts = new string[,]
            {
                { SystemTaskbarManager.ModeKeep,     L.T("set_sys_tb_keep") },
                { SystemTaskbarManager.ModeAutoHide, L.T("set_sys_tb_autohide") },
                { SystemTaskbarManager.ModeHide,     L.T("set_sys_tb_hide") }
            };
            for (int ti = 0; ti < 3; ti++)
            {
                string mk = tbOpts[ti, 0];
                MenuItem tmi = new MenuItem
                {
                    Header = tbOpts[ti, 1],
                    IsCheckable = true,
                    IsChecked = string.Equals(curSysTb, mk, StringComparison.OrdinalIgnoreCase)
                };
                tmi.Click += delegate
                {
                    _host.SetSystemTaskbarMode(mk, true, true);
                    _host.NotifySettingsChanged();
                };
                sysTbMenu.Items.Add(tmi);
            }
            menu.Items.Add(sysTbMenu);

            if (CanUndoReorder)
            {
                MenuItem undoOrderMi = new MenuItem { Header = L.T("menu_undo_reorder") };
                undoOrderMi.Click += delegate { UndoLastReorder(); };
                menu.Items.Add(undoOrderMi);
            }

            MenuItem hideNamesMi = new MenuItem
            {
                Header = L.T("dock_hide_names"),
                IsCheckable = true,
                IsChecked = _dockCfg.HideAppNames
            };
            hideNamesMi.Click += delegate
            {
                SetHideAppNames(!_dockCfg.HideAppNames);
                _host.NotifySettingsChanged();
            };
            menu.Items.Add(hideNamesMi);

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
            MenuItem materialMenu = new MenuItem { Header = L.T("menu_material") };
            ThemeEngine.PopulateWpfMaterialMenu(
                materialMenu, ActiveTheme, effectiveSyncAll, _config.GlobalTheme.SyncTaskbar,
                delegate(ThemeSettings next, bool syncAll, bool syncTb)
                {
                    _host.UpdateDockTheme(this, next, syncAll, syncTb);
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
                _host.SyncWatchdogState();
                AppDataStore.Save(_config);
            };
            menu.Items.Add(autoSyncDesktopItem);

            MenuItem rescanItem = new MenuItem { Header = L.T("import_wizard") };
            rescanItem.Click += delegate { _host.RunDesktopShortcutImportWizard(false); };
            menu.Items.Add(rescanItem);

            MenuItem restoreAllItem = new MenuItem { Header = L.T("restore_all") };
            restoreAllItem.Click += delegate { _host.RestoreAllHiddenDesktopShortcuts(); };
            menu.Items.Add(restoreAllItem);

            MenuItem pinLayoutItem = new MenuItem { Header = L.T("layout_capture_menu") };
            pinLayoutItem.Click += delegate { _host.CaptureAndPinDesktopLayoutInteractive(); };
            menu.Items.Add(pinLayoutItem);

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
            settingsAllItem.Click += delegate { _host.OpenSettingsWindow(0, _dockCfg.Id); };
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

        public void SetDockWidthLive(double newWidth, bool isFinal)
        {
            double targetW = Math.Max(300.0, Math.Round(newWidth));
            double center = Left + Width / 2.0;
            bool prevResize = _isResizingWidth;
            if (!isFinal) _isResizingWidth = true;
            try
            {
                Width = targetW;
                if (_dockCfg.DrawerMode)
                {
                    Rect wa = SystemParameters.WorkArea;
                    Left = Math.Round(wa.Left + (wa.Width - Width) * 0.5);
                }
                else
                {
                    Left = Math.Round(center - Width / 2.0);
                    _dockCfg.Left = Left;
                }
                _dockCfg.Width = Width;
            }
            finally
            {
                _isResizingWidth = prevResize;
            }

            if (isFinal)
            {
                AppDataStore.SaveDeferred(_config, 250);
                RebuildTrack();
                ApplyTheme(false);
            }
            else
            {
                LayoutSlots();
                if (_allIconsPopup != null && _allIconsPopup.IsPopupOpenOrOpening)
                {
                    _allIconsPopup.RefreshIfOpen();
                }
            }
        }

        public void SetDockWidth(double newWidth)
        {
            SetDockWidthLive(newWidth, true);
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
                    Title = L.T("dlg_browse_app_title"),
                    Filter = L.T("dlg_browse_app_filter"),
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
