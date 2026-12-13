using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaImage = System.Windows.Controls.Image;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public class AllIconsPopupWindow : Window
    {
        private const int MaxVisibleRows = 4;
        private const double DockGap = 8.0;

        private bool HideNames
        {
            get { return _ownerDock != null && _ownerDock.DockCfg != null && _ownerDock.DockCfg.HideAppNames; }
        }

        private double TileWidth
        {
            get { return HideNames ? 68.0 : 78.0; }
        }

        private double TileHeight
        {
            get { return HideNames ? 68.0 : 82.0; }
        }

        private static readonly SolidColorBrush TileRestBg = CreateFrozenBrush(0, 255, 255, 255);
        private static readonly SolidColorBrush TileHoverBg = CreateFrozenBrush(88, 255, 255, 255);
        private static readonly SolidColorBrush TileHoverBorder = CreateFrozenBrush(155, 255, 255, 255);
        private static readonly SolidColorBrush TileDragBg = CreateFrozenBrush(140, 255, 255, 255);
        private static readonly SolidColorBrush TileDragBorder = CreateFrozenBrush(230, 255, 255, 255);
        private static readonly SolidColorBrush ScrollHintBg = CreateFrozenBrush(95, 255, 255, 255);
        private static readonly System.Windows.Media.FontFamily UiFont = L.GetUiFontFamily();
        private static readonly CubicEase SharedEaseOut = CreateFrozenEase();

        private readonly ConveyorWindow _ownerDock;
        private IntPtr _hwnd = IntPtr.Zero;
        private bool _allowClose = false;

        private Border _outerGlassBorder;
        private Border _noiseLayer;
        private Canvas _liquidGlintCanvas;
        private Border _liquidGlintSpot;
        private TranslateTransform _liquidGlintTf;
        private bool _liquidGlintActive = false;
        private double _glintCurX = 0, _glintCurY = 0;
        private double _glintTargetX = 0, _glintTargetY = 0;
        private double _glintOpacity = 0.0;
        private double _glintTargetOpacity = 0.0;
        private ScrollViewer _scrollViewer;
        private Canvas _gridCanvas;
        private TextBlock _emptyHint;
        private Border _dropOverlay;
        private TextBlock _dropOverlayText;
        private Border _scrollThumbTrack;
        private Border _scrollThumb;
        private System.Windows.Controls.Image _laceBorderImg;
        private FestivalVisualLayer _festivalLayer = new FestivalVisualLayer { Surface = OceanSurface.Library };
        private FestivalFrameDecorWindow _frameDecor;
        private Border _festHeaderBar;
        private System.Windows.Controls.Image _festEmblemL;
        private System.Windows.Controls.Image _festEmblemR;
        private ScaleTransform _festScaleL;
        private ScaleTransform _festScaleR;
        private Border _festPill;
        private TextBlock _festTitleText;
        private Border _festDivider;
        private Canvas _burstCanvas;
        private readonly List<FestivalBurstParticle> _burstParticles = new List<FestivalBurstParticle>();
        private string _activeFestKey = "none";
        private double _festHeaderH = 0.0;

        private readonly List<PopupTile> _tiles = new List<PopupTile>();
        private int _cols = 1;
        private double _padX = 12.0;
        private double _padY = 12.0;
        private double _gridOffsetX = 0.0;
        private double _popupCornerR = 20.0;
        private bool _expandBelow = true;
        private double _targetTop = 0.0;

        // Open/close & smooth scroll rendering loop (auto-sleeps when idle!)
        private bool _renderingHooked = false;
        private double _lastRenderTime = 0.0;
        private bool _isPopupShown = false;
        private bool _animatingOpen = false;
        private bool _animatingClose = false;
        private double _animProgress = 0.0;
        private double _openedAtSeconds = -10.0;
        private double _lastClosedAtSeconds = -10.0;

        private bool _isSmoothScrolling = false;
        private double _currentScrollY = 0.0;
        private double _targetScrollY = 0.0;

        // Drag-to-reorder inside multi-row grid
        private PopupTile _dragTile = null;
        private MediaPoint _dragStartCanvasPt;
        private double _dragOrigX = 0.0;
        private double _dragOrigY = 0.0;
        private bool _isReordering = false;
        private bool _isContextMenuOpen = false;

        private class PopupTile
        {
            public DockItemConfig Item;
            public Border Root;
            public Border HighlightBg;
            public ScaleTransform IconScale;
            public TranslateTransform Translate;
            public TextBlock Label;
        }

        public bool IsPopupOpenOrOpening
        {
            get { return _isPopupShown || _animatingOpen; }
        }

        public double LastClosedAtSeconds
        {
            get { return _lastClosedAtSeconds; }
        }

        public IntPtr Handle
        {
            get { return _hwnd; }
        }

        private static SolidColorBrush CreateFrozenBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        private static CubicEase CreateFrozenEase()
        {
            CubicEase e = new CubicEase { EasingMode = EasingMode.EaseOut };
            e.Freeze();
            return e;
        }

        public AllIconsPopupWindow(ConveyorWindow ownerDock)
        {
            _ownerDock = ownerDock;

            Title = "GlassDesk All Icons";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            Topmost = true;
            AllowDrop = true;
            Opacity = 0.0;

            BuildUI();

            SourceInitialized += OnSourceInitialized;
            Deactivated += OnPopupDeactivated;
            PreviewKeyDown += OnPopupPreviewKeyDown;
            Closing += OnPopupClosing;
            PreviewDragEnter += OnPopupDragEnter;
            PreviewDragOver += OnPopupDragOver;
            PreviewDragLeave += OnPopupDragLeave;
            PreviewDrop += OnPopupDrop;
            MouseRightButtonUp += OnPopupRightClick;
            MouseEnter += OnPopupMouseEnter;
            MouseLeave += OnPopupMouseLeave;
            PreviewMouseMove += OnPopupMouseMove;
        }

        private void BuildUI()
        {
            _outerGlassBorder = new Border
            {
                CornerRadius = new CornerRadius(20),
                BorderThickness = new Thickness(0),
                ClipToBounds = true
            };

            Grid outerStack = new Grid();

            _noiseLayer = new Border
            {
                CornerRadius = new CornerRadius(20),
                Background = ThemeEngine.GetFrostedNoiseBrush(),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            outerStack.Children.Add(_noiseLayer);

            _liquidGlintCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true, Visibility = Visibility.Collapsed };
            _liquidGlintTf = new TranslateTransform(0, 0);
            _liquidGlintSpot = new Border
            {
                Width = 260,
                Height = 190,
                IsHitTestVisible = false,
                Opacity = 0.0,
                RenderTransform = _liquidGlintTf
            };
            _liquidGlintCanvas.Children.Add(_liquidGlintSpot);
            outerStack.Children.Add(_liquidGlintCanvas);

            // Keep ALL festival ambient layers STRICTLY BELOW icons so nothing obscures any app!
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

            // Sleek interactive festival header ribbon (shown only when a festival theme is active)
            _festHeaderBar = new Border
            {
                Height = 30,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(14, 7, 14, 0),
                Background = MediaBrushes.Transparent,
                Visibility = Visibility.Collapsed
            };
            Grid fhGrid = new Grid();
            StackPanel fhCenter = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _festScaleL = new ScaleTransform(1.0, 1.0);
            _festEmblemL = new System.Windows.Controls.Image
            {
                Width = 23,
                Height = 23,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(0, 0, 7, 0),
                Cursor = Cursors.Hand,
                ToolTip = L.T("fest_easter_tip"),
                RenderTransformOrigin = new MediaPoint(0.5, 0.5),
                RenderTransform = _festScaleL
            };
            RenderOptions.SetBitmapScalingMode(_festEmblemL, BitmapScalingMode.HighQuality);
            _festEmblemL.MouseEnter += delegate { AnimatePopupEmblem(_festScaleL, 1.24); };
            _festEmblemL.MouseLeave += delegate { AnimatePopupEmblem(_festScaleL, 1.0); };
            _festEmblemL.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            _festEmblemL.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                TriggerPopupFestivalBurst(_festEmblemL, _festScaleL);
            };

            _festTitleText = new TextBlock
            {
                FontSize = 11.2,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                VerticalAlignment = VerticalAlignment.Center
            };
            _festPill = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 2.5, 10, 2.5),
                BorderThickness = new Thickness(0.9),
                Cursor = Cursors.Hand,
                ToolTip = L.T("fest_easter_tip"),
                Child = _festTitleText
            };
            _festPill.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            _festPill.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                TriggerPopupFestivalBurst(_festPill, _festScaleL);
            };

            _festScaleR = new ScaleTransform(1.0, 1.0);
            _festEmblemR = new System.Windows.Controls.Image
            {
                Width = 23,
                Height = 23,
                Stretch = Stretch.Uniform,
                Margin = new Thickness(7, 0, 0, 0),
                Cursor = Cursors.Hand,
                ToolTip = L.T("fest_easter_tip"),
                RenderTransformOrigin = new MediaPoint(0.5, 0.5),
                RenderTransform = _festScaleR
            };
            RenderOptions.SetBitmapScalingMode(_festEmblemR, BitmapScalingMode.HighQuality);
            _festEmblemR.MouseEnter += delegate { AnimatePopupEmblem(_festScaleR, 1.24); };
            _festEmblemR.MouseLeave += delegate { AnimatePopupEmblem(_festScaleR, 1.0); };
            _festEmblemR.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            _festEmblemR.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                TriggerPopupFestivalBurst(_festEmblemR, _festScaleR);
            };

            fhCenter.Children.Add(_festEmblemL);
            fhCenter.Children.Add(_festPill);
            fhCenter.Children.Add(_festEmblemR);
            fhGrid.Children.Add(fhCenter);

            _festDivider = new Border
            {
                Height = 1.0,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(18, 0, 18, 0),
                IsHitTestVisible = false
            };
            fhGrid.Children.Add(_festDivider);
            _festHeaderBar.Child = fhGrid;
            outerStack.Children.Add(_festHeaderBar);

            _gridCanvas = new Canvas
            {
                Background = MediaBrushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top
            };

            _scrollViewer = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                CanContentScroll = false,
                Background = MediaBrushes.Transparent,
                Content = _gridCanvas
            };
            _scrollViewer.PreviewMouseWheel += OnScrollPreviewMouseWheel;
            _scrollViewer.ScrollChanged += OnScrollViewerChanged;
            outerStack.Children.Add(_scrollViewer);

            // Subtle floating minimalist scrollbar indicator (shown only when content exceeds viewport)
            _scrollThumbTrack = new Border
            {
                Width = 4,
                CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Stretch,
                Margin = new Thickness(0, 14, 5, 14),
                Background = CreateFrozenBrush(36, 255, 255, 255),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            _scrollThumb = new Border
            {
                Width = 4,
                Height = 32,
                CornerRadius = new CornerRadius(2),
                VerticalAlignment = VerticalAlignment.Top,
                Background = ScrollHintBg,
                RenderTransform = new TranslateTransform(0, 0)
            };
            _scrollThumbTrack.Child = _scrollThumb;
            outerStack.Children.Add(_scrollThumbTrack);

            _emptyHint = new TextBlock
            {
                Text = L.T("popup_empty"),
                FontSize = 12.5,
                FontFamily = UiFont,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            outerStack.Children.Add(_emptyHint);

            _dropOverlay = new Border
            {
                BorderBrush = CreateFrozenBrush(230, 255, 255, 255),
                BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(14),
                Margin = new Thickness(6),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            _dropOverlayText = new TextBlock
            {
                Text = L.T("dock_drop_hint"),
                Foreground = MediaBrushes.White,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                FontFamily = UiFont,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _dropOverlay.Child = _dropOverlayText;
            outerStack.Children.Add(_dropOverlay);

            _burstCanvas = new Canvas
            {
                Background = null,
                IsHitTestVisible = false,
                ClipToBounds = true
            };
            outerStack.Children.Add(_burstCanvas);

            _outerGlassBorder.Child = outerStack;
            Content = _outerGlassBorder;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            exStyle |= NativeMethods.WS_EX_TOOLWINDOW;
            exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, exStyle);
            ApplyTheme(false);
        }

        private void OnPopupClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                HideImmediately();
                return;
            }
            UnhookRendering();
            if (_frameDecor != null)
            {
                _frameDecor.ForceClose();
                _frameDecor = null;
            }
            if (_hwnd != IntPtr.Zero)
            {
                NativeMethods.InvalidateWindowCache(_hwnd);
                _hwnd = IntPtr.Zero;
            }
        }

        public void ForceClose()
        {
            _allowClose = true;
            UnhookRendering();
            try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AllIconsPopupWindow"); }
        }

        public void OpenForDock()
        {
            _animatingClose = false;
            _isSmoothScrolling = false;
            _currentScrollY = 0.0;
            _targetScrollY = 0.0;

            RecalcGeometryAndPosition();
            RebuildGrid();
            if (_scrollViewer != null) _scrollViewer.ScrollToVerticalOffset(0.0);
            ApplyTheme(false);
            UpdateScrollIndicator();

            double slideDist = _expandBelow ? -10.0 : 10.0;
            _isPopupShown = true;
            _animatingOpen = true;
            _animProgress = 0.0;
            _openedAtSeconds = RenderPerformance.NowSeconds;

            Top = _targetTop + slideDist;
            Opacity = 0.0;

            if (!IsVisible) Show();
            try { Activate(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AllIconsPopupWindow"); }
            ApplyTheme(false);

            UpdateRenderingLoopState();
            _ownerDock.OnAllIconsPopupStateChanged(true);
        }

        public void Dismiss(bool animated)
        {
            if (!_isPopupShown && !_animatingOpen && !IsVisible) return;
            _isPopupShown = false;
            _animatingOpen = false;
            _isSmoothScrolling = false;
            _lastClosedAtSeconds = RenderPerformance.NowSeconds;

            if (_dragTile != null && _dragTile.Root.IsMouseCaptured)
            {
                try { _dragTile.Root.ReleaseMouseCapture(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "AllIconsPopupWindow"); }
            }
            _dragTile = null;
            _isReordering = false;

            _ownerDock.OnAllIconsPopupStateChanged(false);

            if (!animated || !IsVisible)
            {
                HideImmediately();
                return;
            }

            _animatingClose = true;
            UpdateRenderingLoopState();
        }

        public void HideImmediately()
        {
            _isPopupShown = false;
            _animatingOpen = false;
            _animatingClose = false;
            _isSmoothScrolling = false;
            _animProgress = 0.0;
            Opacity = 0.0;
            if (_frameDecor != null) _frameDecor.HideDecor();
            if (IsVisible) Hide();
            UnhookRendering();
        }

        public void RefreshIfOpen()
        {
            if (!IsPopupOpenOrOpening || !IsVisible) return;
            double savedScroll = (_scrollViewer != null) ? _scrollViewer.VerticalOffset : 0.0;
            RecalcGeometryAndPosition();
            Top = _targetTop;
            RebuildGrid();
            ApplyTheme(false);
            if (_scrollViewer != null)
            {
                double maxY = Math.Max(0.0, _gridCanvas.Height - Math.Max(0.0, Height - _padY * 2.0 - _festHeaderH));
                double clamped = Math.Max(0.0, Math.Min(maxY, savedScroll));
                _currentScrollY = clamped;
                _targetScrollY = clamped;
                _scrollViewer.ScrollToVerticalOffset(clamped);
            }
            UpdateScrollIndicator();
        }

        public void ApplyTheme(bool fastDraft)
        {
            ThemeSettings active = _ownerDock.GetActiveThemeForPopup();
            bool followsFest = _ownerDock.FollowsFestivalForPopup;
            ResolvedGlassStyle style = ThemeEngine.Resolve(active, followsFest);
            int opPct = ThemeEngine.GetEffectiveOpacityPercent(active);
            bool isFeather = string.Equals(active.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(active);

            double dockR = Math.Max(0.0, _ownerDock.DockCfg.CornerRadius);
            _popupCornerR = isSideless ? 0.0 : Math.Min(dockR, 28.0);
            bool useCustomCapsule = (_popupCornerR > 10.5);

            _outerGlassBorder.CornerRadius = new CornerRadius(_popupCornerR);
            _outerGlassBorder.BorderBrush = style.OuterBorderBrush;
            _outerGlassBorder.BorderThickness = style.OuterBorderThickness;
            _noiseLayer.CornerRadius = new CornerRadius(_popupCornerR);
            _dropOverlay.CornerRadius = new CornerRadius(Math.Max(4.0, _popupCornerR - 4.0));
            _dropOverlay.Background = style.DropOverlayBgBrush;

            double w = Math.Max(120.0, Width);
            double h = Math.Max(68.0, Height);

            if (!isFeather && !isSideless && _popupCornerR > 0.5)
            {
                RectangleGeometry outerClip = new RectangleGeometry(new Rect(0, 0, w, h), _popupCornerR, _popupCornerR);
                outerClip.Freeze();
                _outerGlassBorder.Clip = outerClip;
            }
            else
            {
                _outerGlassBorder.Clip = null;
            }

            if (_liquidGlintCanvas != null)
            {
                double inset = 1.4;
                double gw = Math.Max(1.0, w - inset * 2.0);
                double gh = Math.Max(1.0, h - inset * 2.0);
                if (isSideless)
                {
                    RectangleGeometry sc = new RectangleGeometry(new Rect(0, inset, w, gh));
                    sc.Freeze();
                    _liquidGlintCanvas.Clip = sc;
                    _liquidGlintCanvas.OpacityMask = ThemeEngine.BuildSidelessHorizontalFadeMask(active.FeatherBlend);
                }
                else
                {
                    double gr = Math.Max(0.0, Math.Min(Math.Min(gw, gh) * 0.5, _popupCornerR));
                    RectangleGeometry rc = new RectangleGeometry(new Rect(inset, inset, gw, gh), gr, gr);
                    rc.Freeze();
                    _liquidGlintCanvas.Clip = rc;
                    _liquidGlintCanvas.OpacityMask = null;
                }
            }

            bool isLiquid = ThemeEngine.IsLiquidMaterial(active);
            if (isLiquid)
            {
                _outerGlassBorder.BorderThickness = new Thickness(0);
                _outerGlassBorder.BorderBrush = MediaBrushes.Transparent;
                _outerGlassBorder.Background = ThemeEngine.BuildLiquidGlassBrush(
                    w, h, _popupCornerR, style.R, style.G, style.B, opPct,
                    active.BorderMode, active.FeatherBlend, active.BorderCustomHex, fastDraft);
                _noiseLayer.Visibility = Visibility.Collapsed;
                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                }
            }
            else if (isSideless)
            {
                _outerGlassBorder.BorderThickness = new Thickness(0);
                _outerGlassBorder.BorderBrush = MediaBrushes.Transparent;
                _outerGlassBorder.Background = ThemeEngine.BuildSidelessFrostedBrush(
                    w, h, style.R, style.G, style.B, opPct, active.FeatherBlend, style.IsDarkBackground, fastDraft);
                _noiseLayer.Visibility = Visibility.Collapsed;
                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                }
            }
            else if (isFeather)
            {
                _outerGlassBorder.Background = ThemeEngine.BuildFeatheredGlassBrush(
                    w, h, _popupCornerR, style.R, style.G, style.B, opPct, active.FeatherBlend, fastDraft);
                _noiseLayer.Visibility = Visibility.Collapsed;
                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                }
            }
            else if (useCustomCapsule)
            {
                _outerGlassBorder.Background = ThemeEngine.BuildCustomRadiusGlassBackground(
                    style.R, style.G, style.B, opPct, active.BorderMode, active.FeatherBlend);
                _noiseLayer.Visibility = (opPct > 0 && !RenderPerformance.SmoothMode) ? Visibility.Visible : Visibility.Collapsed;
                if (_hwnd != IntPtr.Zero)
                {
                    NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                }
            }
            else
            {
                _outerGlassBorder.Background = style.OuterBackground;
                _noiseLayer.Visibility = Visibility.Collapsed;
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

            _liquidGlintActive = isLiquid && opPct > 0 && !RenderPerformance.SmoothMode;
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

            if (_hwnd != IntPtr.Zero)
            {
                double dpiX, dpiY;
                _ownerDock.GetMonitorDpiPublic(out dpiX, out dpiY);
                NativeMethods.ApplyWindowCornerRadius(
                    _hwnd,
                    _popupCornerR,
                    w,
                    h,
                    dpiX,
                    dpiY,
                    !isFeather && !isSideless && !isLiquid && !style.IsTransparentMode && _popupCornerR <= 10.5);
            }

            _emptyHint.Foreground = style.PrimaryTextBrush;
            _emptyHint.Effect = style.TextShadowEffect;
            for (int i = 0; i < _tiles.Count; i++)
            {
                _tiles[i].Label.Foreground = style.PrimaryTextBrush;
                _tiles[i].Label.Effect = style.TextShadowEffect;
            }
            _scrollThumb.Background = style.IsDarkBackground
                ? CreateFrozenBrush(125, 255, 255, 255)
                : CreateFrozenBrush(115, 70, 56, 102);

            string fKey = followsFest ? (FestivalEngine.GetCurrentActiveKey() ?? "none") : "none";
            bool isStarry = StarryThemeRenderer.IsStarryKey(fKey);
            bool starryDay = isStarry && StarryThemeRenderer.IsCurrentDay();
            if (_outerGlassBorder != null && starryDay && w > 20.0 && h > 20.0)
            {
                _outerGlassBorder.Clip = StarryThemeRenderer.CreateAstrolabeFrameGeometry(0, 0, w, h, 14.0);
            }

            if (_laceBorderImg != null)
            {
                bool isLace = ThemeEngine.IsLaceBorder(active);
                if (isStarry && w > 20.0 && h > 20.0)
                {
                    _laceBorderImg.Source = StarryThemeRenderer.BuildInnerStarryBorderDrawing(w, h, _popupCornerR, starryDay, true);
                    _laceBorderImg.Visibility = Visibility.Visible;
                }
                else if (isLace && w > 20.0 && h > 20.0)
                {
                    MediaColor lc = ThemeEngine.ResolveLaceColor(active, style, followsFest);
                    _laceBorderImg.Source = ThemeEngine.BuildLaceBorderDrawing(
                        w, h, _popupCornerR, active.BorderLaceStyle, lc, style.IsDarkBackground, opPct);
                    _laceBorderImg.Visibility = Visibility.Visible;
                }
                else
                {
                    _laceBorderImg.Visibility = Visibility.Collapsed;
                    _laceBorderImg.Source = null;
                }
            }

            bool hasFest = !string.Equals(fKey, "none", StringComparison.OrdinalIgnoreCase);
            _activeFestKey = hasFest ? fKey : "none";
            if (!fastDraft)
            {
                _festivalLayer.Configure(_activeFestKey, opPct, w, h, _popupCornerR, isFeather);
            }
            if (_festHeaderBar != null)
            {
                if (hasFest)
                {
                    _festHeaderBar.Visibility = Visibility.Visible;
                    int itemCount = (_ownerDock.DockCfg.Items != null) ? _ownerDock.DockCfg.Items.Count : 0;
                    string fName = L.T("fest_name_" + fKey);
                    if (isStarry)
                    {
                        fName = fName + " · " + L.T(starryDay ? "starry_phase_day_short" : "starry_phase_night_short");
                    }
                    _festTitleText.Text = string.Format("{0}  ·  {1}", fName, L.F("popup_app_count", itemCount));
                    _festTitleText.Foreground = style.PrimaryTextBrush;
                    _festTitleText.Effect = style.TextShadowEffect;
                    _festPill.Background = style.ButtonRestBgBrush;
                    _festPill.BorderBrush = style.ButtonRestBorderBrush;

                    if (OceanTheme.Is(fKey))
                    {
                        _festEmblemL.Source = OceanTheme.Emblem(false);
                        _festEmblemR.Source = OceanTheme.Emblem(true);
                    }
                    else if (isStarry)
                    {
                        _festEmblemL.Source = StarryThemeRenderer.GetMiniEmblem(starryDay, false);
                        _festEmblemR.Source = StarryThemeRenderer.GetMiniEmblem(starryDay, true);
                    }
                    else if (FestivalEngine.IsBtthKey(fKey))
                    {
                        DrawingImage btthEm = BtthFlameBorderRenderer.GetMiniEmblemImage();
                        _festEmblemL.Source = btthEm;
                        _festEmblemR.Source = btthEm;
                    }
                    else
                    {
                        string r1 = FestivalEasterEggBurst.GetPrimaryEmblemResource(fKey, false);
                        string r2 = FestivalEasterEggBurst.GetPrimaryEmblemResource(fKey, true);
                        _festEmblemL.Source = string.IsNullOrEmpty(r1) ? null : NaiwaAudioPlayer.LoadEmbeddedSprite(r1);
                        _festEmblemR.Source = string.IsNullOrEmpty(r2) ? null : NaiwaAudioPlayer.LoadEmbeddedSprite(r2);
                    }

                    FestivalPalette fp = FestivalEngine.GetPalette(fKey);
                    MediaColor dc = (fp != null)
                        ? MediaColor.FromArgb(115, fp.BorderR, fp.BorderG, fp.BorderB)
                        : MediaColor.FromArgb(80, 255, 255, 255);
                    LinearGradientBrush divBr = new LinearGradientBrush
                    {
                        StartPoint = new MediaPoint(0, 0.5),
                        EndPoint = new MediaPoint(1, 0.5)
                    };
                    divBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, dc.R, dc.G, dc.B), 0.0));
                    divBr.GradientStops.Add(new GradientStop(dc, 0.5));
                    divBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, dc.R, dc.G, dc.B), 1.0));
                    divBr.Freeze();
                    _festDivider.Background = divBr;
                }
                else
                {
                    _festHeaderBar.Visibility = Visibility.Collapsed;
                }
            }
            if (!fastDraft) SyncFrameDecor();
            UpdateRenderingLoopState();
        }

        private void SyncFrameDecor()
        {
            bool useBtthFrame = FestivalEngine.IsBtthKey(_activeFestKey);
            if (!useBtthFrame || !IsVisible || Opacity <= 0.02)
            {
                if (_frameDecor != null) _frameDecor.HideDecor();
                return;
            }
            if (_frameDecor == null)
            {
                _frameDecor = new FestivalFrameDecorWindow();
                _frameDecor.SetForcePanelMode(true);
            }
            ThemeSettings active = _ownerDock.GetActiveThemeForPopup();
            int opPct = ThemeEngine.GetEffectiveOpacityPercent(active);
            bool isFeather = string.Equals(active.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            _frameDecor.SyncToHost(
                Left, Top, Math.Max(120.0, Width), Math.Max(68.0, Height),
                _popupCornerR,
                IsVisible, Opacity, false, _hwnd,
                _activeFestKey, opPct, isFeather);
        }

        private void AnimatePopupEmblem(ScaleTransform st, double target)
        {
            if (st == null) return;
            DoubleAnimation ax = new DoubleAnimation(target, TimeSpan.FromMilliseconds(130)) { EasingFunction = SharedEaseOut };
            DoubleAnimation ay = new DoubleAnimation(target, TimeSpan.FromMilliseconds(130)) { EasingFunction = SharedEaseOut };
            RenderPerformance.ApplyAnimationFrameRate(ax);
            RenderPerformance.ApplyAnimationFrameRate(ay);
            st.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }

        private void TriggerPopupFestivalBurst(UIElement anchor, ScaleTransform popScale)
        {
            if (_burstCanvas == null || string.Equals(_activeFestKey, "none", StringComparison.OrdinalIgnoreCase)) return;
            MediaPoint pt = new MediaPoint(Width * 0.5, 22.0);
            try
            {
                FrameworkElement fe = anchor as FrameworkElement;
                if (fe != null)
                {
                    pt = fe.TranslatePoint(new MediaPoint(fe.ActualWidth * 0.5, fe.ActualHeight * 0.5), _burstCanvas);
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "AllIconsPopupWindow"); }
            FestivalEasterEggBurst.Spawn(_burstCanvas, _burstParticles, _activeFestKey, pt.X, pt.Y, "popup", true);
            if (popScale != null)
            {
                DoubleAnimation pulse = new DoubleAnimation(1.38, 1.0, TimeSpan.FromMilliseconds(260)) { EasingFunction = SharedEaseOut };
                RenderPerformance.ApplyAnimationFrameRate(pulse);
                popScale.BeginAnimation(ScaleTransform.ScaleXProperty, pulse);
                popScale.BeginAnimation(ScaleTransform.ScaleYProperty, pulse);
            }
            UpdateRenderingLoopState();
        }

        public void ApplyLanguage()
        {
            if (_emptyHint != null) _emptyHint.Text = L.T("popup_empty");
            if (_dropOverlayText != null) _dropOverlayText.Text = L.T("dock_drop_hint");
            if (_festEmblemL != null) _festEmblemL.ToolTip = L.T("fest_easter_tip");
            if (_festEmblemR != null) _festEmblemR.ToolTip = L.T("fest_easter_tip");
            if (_festPill != null) _festPill.ToolTip = L.T("fest_easter_tip");
            for (int i = 0; i < _tiles.Count; i++)
            {
                _tiles[i].Root.ToolTip = L.F("popup_icon_tip", _tiles[i].Item.DisplayName);
            }
        }

        public bool ContainsDipPoint(double dipX, double dipY)
        {
            if (!IsVisible) return false;
            return dipX >= Left && dipX <= Left + Width && dipY >= Top && dipY <= Top + Height;
        }

        private Rect GetDockMonitorWorkAreaDip()
        {
            try
            {
                double dpiX, dpiY;
                _ownerDock.GetMonitorDpiPublic(out dpiX, out dpiY);
                System.Drawing.Rectangle rPx = new System.Drawing.Rectangle(
                    (int)Math.Round(_ownerDock.Left * dpiX),
                    (int)Math.Round(_ownerDock.Top * dpiY),
                    Math.Max(1, (int)Math.Round(_ownerDock.Width * dpiX)),
                    Math.Max(1, (int)Math.Round(_ownerDock.Height * dpiY)));
                Forms.Screen scr = Forms.Screen.FromRectangle(rPx);
                System.Drawing.Rectangle wa = scr.WorkingArea;
                return new Rect(wa.Left / dpiX, wa.Top / dpiY, wa.Width / dpiX, wa.Height / dpiY);
            }
            catch
            {
                return SystemParameters.WorkArea;
            }
        }

        private void RecalcGeometryAndPosition()
        {
            Rect wa = GetDockMonitorWorkAreaDip();
            ThemeSettings active = _ownerDock.GetActiveThemeForPopup();
            bool isFeather = string.Equals(active.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(active);

            double dockW = Math.Max(280.0, Math.Round(_ownerDock.Width));
            double dockH = _ownerDock.Height;
            double dockL = _ownerDock.Left;
            double dockT = _ownerDock.Top;

            _popupCornerR = isSideless ? 0.0 : Math.Min(Math.Max(0.0, _ownerDock.DockCfg.CornerRadius), 28.0);
            _padX = isSideless
                ? 18.0
                : (isFeather ? Math.Max(16.0, Math.Round(12.0 + _popupCornerR * 0.35)) : Math.Max(12.0, Math.Round(8.0 + _popupCornerR * 0.32)));
            _padY = isFeather ? 16.0 : 12.0;

            double innerW = Math.Max(TileWidth, dockW - _padX * 2.0);
            _cols = Math.Max(1, (int)Math.Floor(innerW / TileWidth));
            _gridOffsetX = Math.Floor((innerW - _cols * TileWidth) * 0.5);

            int itemCount = (_ownerDock.DockCfg.Items != null) ? _ownerDock.DockCfg.Items.Count : 0;
            int totalRows = (itemCount == 0) ? 1 : (int)Math.Ceiling((double)itemCount / _cols);
            int visibleRows = Math.Max(1, Math.Min(MaxVisibleRows, totalRows));

            double dockCenterY = dockT + dockH * 0.5;
            double waCenterY = wa.Top + wa.Height * 0.5;
            _expandBelow = (dockCenterY <= waCenterY);

            string festKey = _ownerDock.FollowsFestivalForPopup ? (FestivalEngine.GetCurrentActiveKey() ?? "none") : "none";
            _festHeaderH = (!string.Equals(festKey, "none", StringComparison.OrdinalIgnoreCase)) ? 32.0 : 0.0;

            double availBelow = Math.Max(TileHeight + _padY * 2.0 + _festHeaderH, wa.Bottom - (dockT + dockH + DockGap) - 8.0);
            double availAbove = Math.Max(TileHeight + _padY * 2.0 + _festHeaderH, (dockT - DockGap) - wa.Top - 8.0);

            // Flip automatically if chosen side is too cramped and the opposite side has substantially more space
            double desiredH = visibleRows * TileHeight + _padY * 2.0 + _festHeaderH;
            if (_expandBelow && availBelow < desiredH && availAbove > availBelow + TileHeight * 0.6)
            {
                _expandBelow = false;
            }
            else if (!_expandBelow && availAbove < desiredH && availBelow > availAbove + TileHeight * 0.6)
            {
                _expandBelow = true;
            }

            double maxAvailH = _expandBelow ? availBelow : availAbove;
            double finalH = Math.Round(Math.Min(desiredH, maxAvailH));
            finalH = Math.Max(Math.Round(TileHeight + _padY * 2.0 + _festHeaderH), finalH);

            Width = dockW;
            Height = finalH;

            // Align exactly with parent conveyor width/left, clamping only if conveyor itself protrudes past screen
            double clampedL = dockL;
            if (clampedL + dockW > wa.Right - 4.0) clampedL = wa.Right - dockW - 4.0;
            if (clampedL < wa.Left + 4.0) clampedL = wa.Left + 4.0;
            Left = Math.Round(clampedL);

            if (_expandBelow)
            {
                _targetTop = Math.Round(Math.Min(wa.Bottom - finalH - 4.0, dockT + dockH + DockGap));
            }
            else
            {
                _targetTop = Math.Round(Math.Max(wa.Top + 4.0, dockT - DockGap - finalH));
            }

            _scrollViewer.Margin = new Thickness(_padX, _padY + _festHeaderH, _padX, _padY);
            if (_scrollThumbTrack != null)
            {
                _scrollThumbTrack.Margin = new Thickness(0, 14 + _festHeaderH, 5, 14);
            }
        }

        private void RebuildGrid()
        {
            _gridCanvas.Children.Clear();
            _tiles.Clear();

            List<DockItemConfig> items = _ownerDock.DockCfg.Items;
            if (items == null || items.Count == 0)
            {
                _emptyHint.Visibility = Visibility.Visible;
                _gridCanvas.Width = Math.Max(1.0, Width - _padX * 2.0);
                _gridCanvas.Height = TileHeight;
                UpdateScrollIndicator();
                return;
            }

            _emptyHint.Visibility = Visibility.Collapsed;
            ResolvedGlassStyle style = ThemeEngine.Resolve(_ownerDock.GetActiveThemeForPopup(), _ownerDock.FollowsFestivalForPopup);

            int count = items.Count;
            int totalRows = (int)Math.Ceiling((double)count / _cols);
            _gridCanvas.Width = Math.Max(1.0, Width - _padX * 2.0);
            _gridCanvas.Height = totalRows * TileHeight;

            for (int i = 0; i < count; i++)
            {
                DockItemConfig item = items[i];
                PopupTile tile = CreateTile(item, style);
                _tiles.Add(tile);
                _gridCanvas.Children.Add(tile.Root);
            }

            LayoutTiles(null);
            UpdateScrollIndicator();
        }

        private PopupTile CreateTile(DockItemConfig item, ResolvedGlassStyle style)
        {
            PopupTile tile = new PopupTile { Item = item };

            Border root = new Border
            {
                Width = TileWidth - 4.0,
                Height = TileHeight - 4.0,
                Background = MediaBrushes.Transparent,
                Cursor = Cursors.Hand,
                IsEnabled = item.CanOperate,
                ToolTip = L.F("popup_icon_tip", item.DisplayName)
            };
            TranslateTransform tf = new TranslateTransform(0, 0);
            root.RenderTransform = tf;

            Grid inner = new Grid { ClipToBounds = false };
            Border highlight = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = TileRestBg,
                BorderBrush = TileRestBg,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(1)
            };
            inner.Children.Add(highlight);

            StarryHoverOverlayElement starryHover = new StarryHoverOverlayElement
            {
                Margin = new Thickness(2, 2, 2, 6)
            };
            inner.Children.Add(starryHover);

            BtthHoverRingElement btthHover = new BtthHoverRingElement
            {
                Margin = new Thickness(2, 2, 2, 6)
            };
            inner.Children.Add(btthHover);

            StackPanel sp = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            bool hideNames = HideNames;
            MediaImage img = new MediaImage
            {
                Width = hideNames ? 46 : 42,
                Height = hideNames ? 46 : 42,
                Margin = hideNames ? new Thickness(0) : new Thickness(0, 2, 0, 4),
                Source = _ownerDock.GetCachedIconPublic(item),
                RenderTransformOrigin = new MediaPoint(0.5, 0.5)
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            ScaleTransform scale = new ScaleTransform(1.0, 1.0);
            img.RenderTransform = scale;
            sp.Children.Add(img);

            TextBlock lbl = new TextBlock
            {
                Text = item.DisplayName,
                FontSize = 11.2,
                FontWeight = FontWeights.Medium,
                FontFamily = UiFont,
                Foreground = style.PrimaryTextBrush,
                Effect = style.TextShadowEffect,
                MaxWidth = TileWidth - 10.0,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Visibility = hideNames ? Visibility.Collapsed : Visibility.Visible
            };
            TextStyles.Role(lbl, 1);
            lbl.ToolTip = lbl.Text;
            sp.Children.Add(lbl);

            inner.Children.Add(sp);
            root.Child = inner;

            tile.Root = root;
            tile.HighlightBg = highlight;
            tile.IconScale = scale;
            tile.Translate = tf;
            tile.Label = lbl;

            root.MouseEnter += delegate
            {
                if (_isReordering && _dragTile != tile) return;
                AnimateScale(scale, 1.15, 130);
                if (FestivalEngine.IsBtthKey(_activeFestKey))
                {
                    highlight.Background = TileRestBg;
                    highlight.BorderBrush = TileRestBg;
                    starryHover.SetState(false, false, false);
                    FestivalSettings fset = FestivalEngine.EffectiveSettings;
                    btthHover.SetActive(true, fset != null && fset.ReducedFlashMode);
                }
                else if (StarryThemeRenderer.IsStarryKey(_activeFestKey) || OceanTheme.Is(_activeFestKey))
                {
                    highlight.Background = TileRestBg;
                    highlight.BorderBrush = TileRestBg;
                    btthHover.SetActive(false, false);
                    starryHover.SetState(true, StarryThemeRenderer.IsCurrentDay(), false);
                }
                else
                {
                    btthHover.SetActive(false, false);
                    starryHover.SetState(false, false, false);
                    highlight.Background = TileHoverBg;
                    highlight.BorderBrush = TileHoverBorder;
                }
            };
            root.MouseLeave += delegate
            {
                if (_isReordering && _dragTile == tile) return;
                AnimateScale(scale, 1.0, 150);
                btthHover.SetActive(false, false);
                starryHover.SetState(false, false, false);
                highlight.Background = TileRestBg;
                highlight.BorderBrush = TileRestBg;
            };
            root.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                AnimateScale(scale, 0.92, 65);
                _dragTile = tile;
                _dragStartCanvasPt = ev.GetPosition(_gridCanvas);
                _dragOrigX = tile.Translate.X;
                _dragOrigY = tile.Translate.Y;
                _isReordering = false;
                root.CaptureMouse();
                ev.Handled = true;
            };
            root.MouseMove += delegate(object s, MouseEventArgs ev)
            {
                if (_dragTile != tile || ev.LeftButton != MouseButtonState.Pressed || !root.IsMouseCaptured) return;
                MediaPoint curPt = ev.GetPosition(_gridCanvas);
                double dx = curPt.X - _dragStartCanvasPt.X;
                double dy = curPt.Y - _dragStartCanvasPt.Y;

                if (!_isReordering && (dx * dx + dy * dy) > 64.0 && _ownerDock.DockCfg.Items.Count > 1)
                {
                    _isReordering = true;
                    Panel.SetZIndex(root, 100);
                    AnimateScale(scale, 1.10, 90);
                    highlight.Background = TileDragBg;
                    highlight.BorderBrush = TileDragBorder;
                }

                if (_isReordering)
                {
                    tile.Translate.X = _dragOrigX + dx;
                    tile.Translate.Y = _dragOrigY + dy;

                    int targetCol = (int)Math.Floor((curPt.X - _gridOffsetX) / TileWidth);
                    int targetRow = (int)Math.Floor(curPt.Y / TileHeight);
                    if (targetCol < 0) targetCol = 0;
                    if (targetCol >= _cols) targetCol = _cols - 1;
                    if (targetRow < 0) targetRow = 0;

                    List<DockItemConfig> items = _ownerDock.DockCfg.Items;
                    int targetIdx = targetRow * _cols + targetCol;
                    if (targetIdx >= items.Count) targetIdx = items.Count - 1;
                    if (targetIdx < 0) targetIdx = 0;

                    int curIdx = items.IndexOf(tile.Item);
                    if (curIdx >= 0 && targetIdx != curIdx)
                    {
                        DockItemConfig moving = items[curIdx];
                        items.RemoveAt(curIdx);
                        items.Insert(targetIdx, moving);
                        LayoutTiles(tile);
                    }
                    ev.Handled = true;
                }
            };
            root.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                bool wasCaptured = root.IsMouseCaptured;
                bool wasReordering = _isReordering && _dragTile == tile;
                if (wasCaptured) root.ReleaseMouseCapture();
                _dragTile = null;
                _isReordering = false;
                Panel.SetZIndex(root, 0);
                highlight.Background = TileRestBg;
                highlight.BorderBrush = TileRestBg;
                AnimateScale(scale, 1.0, 110);

                if (wasReordering)
                {
                    LayoutTiles(null);
                    _ownerDock.OnItemsReorderedFromPopup();
                }
                else if (wasCaptured)
                {
                    if (FestivalEngine.IsBtthKey(_activeFestKey)) btthHover.TriggerClickBurst();
                    Dismiss(false);
                    _ownerDock.LaunchItemFromPopup(item);
                }
                ev.Handled = true;
            };
            root.MouseRightButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                ShowItemContextMenu(item);
            };

            return tile;
        }

        private void LayoutTiles(PopupTile skipTile)
        {
            List<DockItemConfig> items = _ownerDock.DockCfg.Items;
            if (items == null) return;

            for (int i = 0; i < _tiles.Count; i++)
            {
                PopupTile tile = _tiles[i];
                if (tile == skipTile) continue;
                int idx = items.IndexOf(tile.Item);
                if (idx < 0) continue;
                int row = idx / _cols;
                int col = idx % _cols;
                tile.Translate.X = _gridOffsetX + col * TileWidth + 2.0;
                tile.Translate.Y = row * TileHeight + 2.0;
            }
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

        private void ShowItemContextMenu(DockItemConfig targetItem)
        {
            ContextMenu menu = new ContextMenu();
            _isContextMenuOpen = true;
            menu.Closed += delegate { _isContextMenuOpen = false; };

            if (targetItem != null && targetItem.CanOperate)
            {
                MenuItem openMi = new MenuItem { Header = L.F("menu_open_item", targetItem.DisplayName) };
                openMi.Click += delegate
                {
                    Dismiss(false);
                    _ownerDock.LaunchItemFromPopup(targetItem);
                };
                menu.Items.Add(openMi);
                _ownerDock.AddLaunchActions(menu,targetItem,delegate { Dismiss(false); });

                MenuItem restoreMi = new MenuItem { Header = L.F("menu_restore_one", targetItem.DisplayName) };
                restoreMi.Click += delegate
                {
                    _ownerDock.RestoreSingleItemFromPopup(targetItem);
                };
                if (targetItem.IsFileSystem && DesktopLayoutManager.IsShortcutExtension(targetItem.Path)) menu.Items.Add(restoreMi);
                var pinMi = new MenuItem { Header = L.T(targetItem.IsPinned ? "menu_unpin_item" : "menu_pin_item") };
                pinMi.Click += delegate { _ownerDock.ToggleItemPinned(targetItem); RefreshIfOpen(); };
                menu.Items.Add(pinMi);

                MenuItem removeMi = new MenuItem { Header = L.F("menu_remove_one", targetItem.DisplayName) };
                removeMi.Click += delegate
                {
                    _ownerDock.RemoveSingleItemFromPopup(targetItem);
                    RefreshIfOpen();
                };
                menu.Items.Add(removeMi);
                menu.Items.Add(new Separator());
            }

            MenuItem addMi = new MenuItem { Header = L.T("add_app") };
            addMi.Click += delegate
            {
                Dismiss(false);
                _ownerDock.BrowseAndAddItemFromPopup();
            };
            menu.Items.Add(addMi);

            MenuItem orderMi = new MenuItem { Header = L.T("menu_manage_order") };
            orderMi.Click += delegate
            {
                Dismiss(false);
                _ownerDock.OpenOrderManager();
            };
            menu.Items.Add(orderMi);

            menu.PlacementTarget = this;
            menu.IsOpen = true;
        }

        private void OnPopupRightClick(object sender, MouseButtonEventArgs e)
        {
            ShowItemContextMenu(null);
            e.Handled = true;
        }

        private void OnPopupDeactivated(object sender, EventArgs e)
        {
            if (!_isPopupShown || _isContextMenuOpen || _isReordering) return;
            if ((RenderPerformance.NowSeconds - _openedAtSeconds) < 0.16) return;
            Dismiss(true);
        }

        private void OnPopupPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Dismiss(true);
                e.Handled = true;
            }
        }

        private void OnScrollPreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            double maxY = _scrollViewer.ScrollableHeight;
            if (maxY <= 0.5)
            {
                e.Handled = true;
                return;
            }
            if (!_isSmoothScrolling)
            {
                _currentScrollY = _scrollViewer.VerticalOffset;
                _targetScrollY = _currentScrollY;
            }
            double step = (e.Delta > 0 ? -1.0 : 1.0) * (TileHeight * 1.15);
            _targetScrollY = Math.Max(0.0, Math.Min(maxY, _targetScrollY + step));
            _isSmoothScrolling = true;
            UpdateRenderingLoopState();
            e.Handled = true;
        }

        private void OnScrollViewerChanged(object sender, ScrollChangedEventArgs e)
        {
            if (!_isSmoothScrolling)
            {
                _currentScrollY = _scrollViewer.VerticalOffset;
                _targetScrollY = _currentScrollY;
            }
            UpdateScrollIndicator();
        }

        private void UpdateScrollIndicator()
        {
            if (_scrollViewer == null || _scrollThumbTrack == null || _scrollThumb == null) return;
            double viewH = Math.Max(1.0, Height - _padY * 2.0 - _festHeaderH);
            double contentH = Math.Max(viewH, _gridCanvas.Height);
            double maxScroll = contentH - viewH;
            if (maxScroll <= 2.0)
            {
                _scrollThumbTrack.Visibility = Visibility.Collapsed;
                return;
            }

            _scrollThumbTrack.Visibility = Visibility.Visible;
            double trackH = Math.Max(20.0, Height - 28.0 - _festHeaderH);
            double thumbH = Math.Max(22.0, Math.Round(trackH * (viewH / contentH)));
            _scrollThumb.Height = thumbH;

            double frac = Math.Max(0.0, Math.Min(1.0, _scrollViewer.VerticalOffset / maxScroll));
            TranslateTransform tf = _scrollThumb.RenderTransform as TranslateTransform;
            if (tf != null) tf.Y = frac * (trackH - thumbH);
        }

        private void OnPopupMouseEnter(object sender, MouseEventArgs e)
        {
            if (!_liquidGlintActive) return;
            MediaPoint p = e.GetPosition(_outerGlassBorder);
            _glintTargetX = p.X; _glintTargetY = p.Y;
            if (_glintOpacity <= 0.01) { _glintCurX = p.X; _glintCurY = p.Y; }
            _glintTargetOpacity = 0.72;
            UpdateRenderingLoopState();
        }

        private void OnPopupMouseLeave(object sender, MouseEventArgs e)
        {
            if (!_liquidGlintActive) return;
            _glintTargetOpacity = 0.0;
            UpdateRenderingLoopState();
        }

        private void OnPopupMouseMove(object sender, MouseEventArgs e)
        {
            if (!_liquidGlintActive) return;
            MediaPoint p = e.GetPosition(_outerGlassBorder);
            _glintTargetX = p.X; _glintTargetY = p.Y;
            _glintTargetOpacity = 0.72;
            UpdateRenderingLoopState();
        }

        private void UpdateRenderingLoopState()
        {
            bool needGlint = IsVisible && _liquidGlintActive &&
                (Math.Abs(_glintTargetOpacity - _glintOpacity) > 0.008 ||
                 (_glintOpacity > 0.01 && (Math.Abs(_glintTargetX - _glintCurX) > 0.4 || Math.Abs(_glintTargetY - _glintCurY) > 0.4)));
            bool needFest = IsVisible && !RenderPerformance.IsPausedForLock && RenderPerformance.AllowInteractiveThemeAnim && _festivalLayer != null && _festivalLayer.IsActive;
            bool needFrameDecor = IsVisible && !RenderPerformance.IsPausedForLock && _frameDecor != null && _frameDecor.IsVisible;
            bool needBurst = IsVisible && !RenderPerformance.IsPausedForLock && _burstParticles.Count > 0;
            bool needLoop = !RenderPerformance.IsPausedForLock && (_animatingOpen || _animatingClose || (IsVisible && _isSmoothScrolling) || needGlint || needFest || needFrameDecor || needBurst);
            if (needLoop && !_renderingHooked)
            {
                _lastRenderTime = RenderPerformance.NowSeconds;
                FrameClock.Request(this, OnCompositionRendering);
                _renderingHooked = true;
            }
            else if (!needLoop && _renderingHooked)
            {
                UnhookRendering();
            }
        }

        private void UnhookRendering()
        {
            if (_renderingHooked)
            {
                FrameClock.Release(this);
                _renderingHooked = false;
            }
        }

        private void OnCompositionRendering(object sender, EventArgs e)
        {
            double now = RenderPerformance.NowSeconds;
            double dt;
            if (!RenderPerformance.ShouldRenderFrame(now, ref _lastRenderTime, out dt)) return;

            if (_animatingOpen)
            {
                _animProgress += (1.0 - _animProgress) * (1.0 - Math.Exp(-24.0 * dt));
                if (_animProgress >= 0.992)
                {
                    _animProgress = 1.0;
                    _animatingOpen = false;
                }
                double slideDist = (_expandBelow ? -10.0 : 10.0) * (1.0 - _animProgress);
                Top = _targetTop + slideDist;
                Opacity = Math.Max(0.0, Math.Min(1.0, _animProgress));
                SyncFrameDecor();
            }
            else if (_animatingClose)
            {
                _animProgress += (0.0 - _animProgress) * (1.0 - Math.Exp(-28.0 * dt));
                if (_animProgress <= 0.02)
                {
                    HideImmediately();
                    return;
                }
                double slideDist = (_expandBelow ? -8.0 : 8.0) * (1.0 - _animProgress);
                Top = _targetTop + slideDist;
                Opacity = Math.Max(0.0, Math.Min(1.0, _animProgress));
                SyncFrameDecor();
            }

            if (_isSmoothScrolling && IsVisible)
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
                    _currentScrollY += diff * (1.0 - Math.Exp(-20.0 * dt));
                    _scrollViewer.ScrollToVerticalOffset(_currentScrollY);
                }
                UpdateScrollIndicator();
            }

            if (_liquidGlintActive && IsVisible && _liquidGlintSpot != null)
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
                    _liquidGlintTf.Y = _glintCurY - 95.0;
                }
            }

            if (IsVisible && _festivalLayer != null && _festivalLayer.IsActive)
            {
                _festivalLayer.Tick(dt, now);
            }
            if (IsVisible && _frameDecor != null && _frameDecor.IsVisible)
            {
                _frameDecor.Tick(dt, now);
            }
            if (IsVisible && _burstParticles.Count > 0)
            {
                FestivalEasterEggBurst.TickPool(_burstCanvas, _burstParticles, dt);
            }

            UpdateRenderingLoopState();
        }

        private void OnPopupDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                _dropOverlay.Visibility = Visibility.Visible;
            }
            else e.Effects = DragDropEffects.None;
            e.Handled = true;
        }

        private void OnPopupDragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void OnPopupDragLeave(object sender, DragEventArgs e)
        {
            _dropOverlay.Visibility = Visibility.Collapsed;
        }

        private void OnPopupDrop(object sender, DragEventArgs e)
        {
            _dropOverlay.Visibility = Visibility.Collapsed;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            _ownerDock.AddDroppedFilesFromPopup(files);
            e.Handled = true;
        }
    }
}
