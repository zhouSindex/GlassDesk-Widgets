using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;
using MediaImage = System.Windows.Controls.Image;

namespace GlassDesk
{
    /// <summary>
    /// Shared Conveyor / FileBox-grade visual chrome host for desktop widgets (AI Quota, Music, Clock).
    /// Inherits 100% of GlassDesk's theme engine:
    /// - Color presets + custom colors + opacity/frost levels + live 60fps color &amp; border preview
    /// - Frosted DWM Blur vs Liquid Glass (with mouse-tracking specular glint)
    /// - All 5 border styles: normal, custom, feather, sideless, and ALL Lace borders
    /// - Corner Radius synchronization &amp; Starry Day astrolabe frame clipping
    /// - Internal FestivalVisualLayer particles (snow, sakura, starry, BTTH embers, hover bursts)
    /// - BTTH Flame Lotus corner filigree + WCAG readability backing floor
    /// - External FestivalFrameDecorWindow (live cyan-crimson flames + all holiday frame ornaments)
    /// </summary>
    internal sealed class GlassWidgetChrome
    {
        private readonly Border _outerBorder;
        private readonly Grid _outerStack;
        private readonly Canvas _liquidGlintCanvas;
        private readonly Border _liquidGlintSpot;
        private readonly TranslateTransform _liquidGlintTf;
        private readonly Border _btthBackingTint;
        private readonly FestivalVisualLayer _festivalLayer;
        private readonly MediaImage _laceBorderImg;
        private readonly BtthFileBoxDecorElement _btthDecor;
        private FestivalFrameDecorWindow _frameDecor;

        private bool _liquidGlintActive = false;
        private double _glintCurX = 0.0;
        private double _glintCurY = 0.0;
        private double _glintTargetX = 0.0;
        private double _glintTargetY = 0.0;
        private double _glintOpacity = 0.0;
        private double _glintTargetOpacity = 0.0;

        private bool _inLiveColorPreview = false;
        private SolidColorBrush _livePreviewBgBrush;
        private bool _inLiveBorderPreview = false;
        private SolidColorBrush _livePreviewBorderBrush;
        private double _lastCornerRadius = 14.0;
        private bool _suppressChromeForMinimal = false;
        private bool _allowExternalFrameDecor = true;

        public Border OuterBorder { get { return _outerBorder; } }
        public FestivalVisualLayer FestivalLayer { get { return _festivalLayer; } }
        public BtthFileBoxDecorElement BtthDecor { get { return _btthDecor; } }
        public bool IsInLiveColorPreview { get { return _inLiveColorPreview; } }
        public bool IsInLiveBorderPreview { get { return _inLiveBorderPreview; } }

        public bool AllowExternalFrameDecor
        {
            get { return _allowExternalFrameDecor; }
            set
            {
                _allowExternalFrameDecor = value;
                if (!value && _frameDecor != null) _frameDecor.HideDecor();
            }
        }

        public GlassWidgetChrome(UIElement innerContent, double initialCornerRadius)
        {
            _lastCornerRadius = Math.Max(0.0, initialCornerRadius);
            _outerBorder = new Border
            {
                CornerRadius = new CornerRadius(_lastCornerRadius),
                BorderThickness = new Thickness(1.0),
                ClipToBounds = true,
                SnapsToDevicePixels = true
            };

            _outerStack = new Grid();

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
            _outerStack.Children.Add(_liquidGlintCanvas);

            _btthBackingTint = new Border
            {
                IsHitTestVisible = false,
                Background = MediaBrushes.Transparent,
                Visibility = Visibility.Collapsed
            };
            _outerStack.Children.Add(_btthBackingTint);

            _festivalLayer = new FestivalVisualLayer();
            _outerStack.Children.Add(_festivalLayer.BgCanvas);
            _outerStack.Children.Add(_festivalLayer.FgCanvas);

            _laceBorderImg = new MediaImage
            {
                Stretch = Stretch.None,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            _outerStack.Children.Add(_laceBorderImg);

            _btthDecor = new BtthFileBoxDecorElement();
            _outerStack.Children.Add(_btthDecor);

            if (innerContent != null)
            {
                _outerStack.Children.Add(innerContent);
            }
            _outerStack.Children.Add(_festivalLayer.InteractiveCanvas);

            _outerBorder.Child = _outerStack;
        }

        public void SetMinimalOverride(bool minimal, IntPtr hwnd)
        {
            _suppressChromeForMinimal = minimal;
            if (minimal)
            {
                _outerBorder.Background = new SolidColorBrush(MediaColor.FromArgb(1, 0, 0, 0));
                _outerBorder.BorderBrush = MediaBrushes.Transparent;
                _outerBorder.BorderThickness = new Thickness(0);
                _outerBorder.Clip = null;
                _laceBorderImg.Visibility = Visibility.Collapsed;
                _btthBackingTint.Visibility = Visibility.Collapsed;
                _btthDecor.SetThemeState(false, 1.0, true);
                _liquidGlintCanvas.Visibility = Visibility.Collapsed;
                _liquidGlintActive = false;
                _festivalLayer.Configure("none", 0, 0, 0, 0, false);
                if (_frameDecor != null) _frameDecor.HideDecor();
                if (hwnd != IntPtr.Zero)
                {
                    NativeMethods.ApplyBlurEffect(hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                }
            }
        }

        public ResolvedGlassStyle ApplyTheme(
            Window hostWin,
            IntPtr hwnd,
            ThemeSettings activeTheme,
            bool pinToDesktop,
            double cornerRadius,
            bool isDragging,
            bool forceDarkSmokedGlass,
            bool fastDraft,
            out bool isStarry,
            out bool isStarryDay,
            out bool isBtth)
        {
            ThemeSettings active = activeTheme ?? ThemeSettings.CreateDefault();
            ResolvedGlassStyle style = ThemeEngine.Resolve(active, true);
            isStarry = StarryThemeRenderer.IsStarryActive();
            isStarryDay = isStarry && StarryThemeRenderer.IsCurrentDay();
            isBtth = FestivalEngine.IsBtthActive();

            if (_suppressChromeForMinimal)
            {
                return style;
            }

            double w = (hostWin != null && hostWin.Width > 20.0) ? hostWin.Width : Math.Max(40.0, _outerBorder.ActualWidth);
            double h = (hostWin != null && hostWin.Height > 20.0) ? hostWin.Height : Math.Max(40.0, _outerBorder.ActualHeight);

            int opPct = ThemeEngine.GetEffectiveOpacityPercent(active);
            bool isFeather = string.Equals(active.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(active);
            bool isLiquid = ThemeEngine.IsLiquidMaterial(active);

            double maxSafeR = Math.Max(4.0, Math.Min(w, h) * 0.28);
            double clampedR = Math.Max(0.0, Math.Min(maxSafeR, cornerRadius));
            double visualR = isSideless ? 0.0 : (isLiquid ? (isFeather ? Math.Min(26.0, maxSafeR) : Math.Max(12.0, clampedR)) : (isFeather ? 0.0 : clampedR));
            _lastCornerRadius = visualR;

            byte bgR = style.R;
            byte bgG = style.G;
            byte bgB = style.B;
            int effOp = opPct;
            if (forceDarkSmokedGlass)
            {
                // Preserve hue tint while keeping smoked-dark backdrop for high-contrast neon spectrum legibility
                bgR = isBtth ? (byte)14 : (byte)Math.Min(42, (int)(style.R * 0.26 + 10));
                bgG = isBtth ? (byte)16 : (byte)Math.Min(46, (int)(style.G * 0.26 + 12));
                bgB = isBtth ? (byte)28 : (byte)Math.Min(60, (int)(style.B * 0.30 + 20));
                effOp = Math.Max(44, Math.Min(82, opPct + 16));
            }

            if (isLiquid)
            {
                _outerBorder.CornerRadius = new CornerRadius(isFeather || isSideless ? 0 : visualR);
                _outerBorder.BorderBrush = MediaBrushes.Transparent;
                _outerBorder.BorderThickness = new Thickness(0);
                _outerBorder.Background = ThemeEngine.BuildLiquidGlassBrush(
                    w, h, visualR, bgR, bgG, bgB, effOp,
                    active.BorderMode, active.FeatherBlend, active.BorderCustomHex, fastDraft);
            }
            else if (isSideless)
            {
                _outerBorder.CornerRadius = new CornerRadius(0);
                _outerBorder.BorderBrush = MediaBrushes.Transparent;
                _outerBorder.BorderThickness = new Thickness(0);
                _outerBorder.Background = ThemeEngine.BuildSidelessFrostedBrush(
                    w, h, bgR, bgG, bgB, effOp, active.FeatherBlend, forceDarkSmokedGlass || style.IsDarkBackground, fastDraft);
            }
            else if (isFeather)
            {
                _outerBorder.CornerRadius = new CornerRadius(0);
                _outerBorder.Background = ThemeEngine.BuildFeatheredGlassBrush(
                    w, h, 36.0, bgR, bgG, bgB, effOp, active.FeatherBlend, fastDraft);
                _outerBorder.BorderBrush = style.OuterBorderBrush;
                _outerBorder.BorderThickness = style.OuterBorderThickness;
            }
            else
            {
                _outerBorder.CornerRadius = new CornerRadius(visualR);
                if (forceDarkSmokedGlass)
                {
                    byte a = (byte)Math.Round(effOp * 2.55);
                    SolidColorBrush sb = new SolidColorBrush(MediaColor.FromArgb(a, bgR, bgG, bgB));
                    sb.Freeze();
                    _outerBorder.Background = sb;
                }
                else
                {
                    _outerBorder.Background = style.OuterBackground;
                }
                _outerBorder.BorderBrush = style.OuterBorderBrush;
                _outerBorder.BorderThickness = style.OuterBorderThickness;
            }

            // Starry Day astrolabe frame geometry or crisp rounded clip
            if (isStarryDay && w > 24.0 && h > 24.0)
            {
                _outerBorder.CornerRadius = new CornerRadius(0);
                _outerBorder.Clip = StarryThemeRenderer.CreateAstrolabeFrameGeometry(0, 0, w, h, Math.Min(14.0, maxSafeR));
            }
            else if (!isSideless && visualR > 0.5 && w > 4.0 && h > 4.0)
            {
                RectangleGeometry oc = new RectangleGeometry(new Rect(0, 0, w, h), visualR, visualR);
                oc.Freeze();
                _outerBorder.Clip = oc;
            }
            else
            {
                _outerBorder.Clip = null;
            }

            // Lace borders & Starry inner gold/violet border
            if (_laceBorderImg != null)
            {
                bool isLace = ThemeEngine.IsLaceBorder(active);
                if (isStarry && w > 24.0 && h > 24.0)
                {
                    _laceBorderImg.Source = StarryThemeRenderer.BuildInnerStarryBorderDrawing(w, h, Math.Min(14.0, maxSafeR), isStarryDay, true);
                    _laceBorderImg.Visibility = Visibility.Visible;
                }
                else if (isLace && w > 24.0 && h > 24.0)
                {
                    MediaColor lc = ThemeEngine.ResolveLaceColor(active, style, true);
                    _laceBorderImg.Source = ThemeEngine.BuildLaceBorderDrawing(
                        w, h, Math.Max(6.0, visualR), active.BorderLaceStyle, lc, forceDarkSmokedGlass || style.IsDarkBackground, effOp);
                    _laceBorderImg.Visibility = Visibility.Visible;
                }
                else
                {
                    _laceBorderImg.Visibility = Visibility.Collapsed;
                    _laceBorderImg.Source = null;
                }
            }

            // Liquid Glass specular mouse-follow glint
            if (_liquidGlintCanvas != null && w > 4.0 && h > 4.0)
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
                    double gr = Math.Max(0.0, Math.Min(Math.Min(gw, gh) * 0.5, visualR));
                    RectangleGeometry rc = new RectangleGeometry(new Rect(inset, inset, gw, gh), gr, gr);
                    rc.Freeze();
                    _liquidGlintCanvas.Clip = rc;
                    _liquidGlintCanvas.OpacityMask = null;
                }
            }
            _liquidGlintActive = isLiquid && effOp > 0 && RenderPerformance.AllowLiquidGlint;
            _liquidGlintCanvas.Visibility = _liquidGlintActive ? Visibility.Visible : Visibility.Collapsed;
            if (_liquidGlintActive)
            {
                _liquidGlintSpot.Background = ThemeEngine.GetLiquidGlintBrush(forceDarkSmokedGlass || style.IsDarkBackground);
            }
            else
            {
                _glintOpacity = 0.0;
                _glintTargetOpacity = 0.0;
                _liquidGlintSpot.Opacity = 0.0;
            }

            // DWM blur & rounded corner synchronization
            if (hwnd != IntPtr.Zero && !isDragging)
            {
                double dpiX = 1.0, dpiY = 1.0;
                if (hostWin != null) NativeMethods.GetVisualDpiScale(hostWin, out dpiX, out dpiY);
                if (style.IsTransparentMode || isFeather || isSideless || isLiquid || isStarryDay)
                {
                    NativeMethods.ApplyBlurEffect(hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                    NativeMethods.ApplyWindowCornerRadius(hwnd, 0.0, w, h, dpiX, dpiY, false);
                }
                else
                {
                    NativeMethods.ApplyBlurEffect(hwnd, NativeMethods.AccentState.ACCENT_ENABLE_BLURBEHIND, 0x00000000, style.UseDwmRoundCorner, style.DwmBorderBgr);
                    NativeMethods.ApplyWindowCornerRadius(hwnd, visualR, w, h, dpiX, dpiY, true);
                }
            }

            // Internal festival particles (snow, sakura, starry, BTTH embers, etc.)
            if (!fastDraft)
            {
                string fKey = FestivalEngine.GetCurrentActiveKey();
                _festivalLayer.Configure(fKey, effOp, w, h, isFeather ? 36.0 : visualR, isFeather);
            }

            // Secondary widgets use PanelMiniCharmElement (via FrameDecor) instead of duplicating heavy bronze reliefs;
            // keep BTTH WCAG >= 4.5:1 dark obsidian readability floor active when BTTH theme is enabled.
            _btthDecor.SetThemeState(false, 1.0, true);
            if (isBtth && !forceDarkSmokedGlass)
            {
                double safeA = BtthPalette.ComputeSafeBackingAlpha(
                    MediaColor.FromRgb(0xE8, 0xF0, 0xF8),
                    MediaColor.FromRgb(0x10, 0x19, 0x26),
                    effOp / 100.0,
                    4.5);
                _btthBackingTint.Background = new SolidColorBrush(MediaColor.FromArgb(BtthPalette.ClampByte(safeA * 255.0), 0x10, 0x19, 0x26));
                _btthBackingTint.Visibility = Visibility.Visible;
            }
            else
            {
                _btthBackingTint.Background = MediaBrushes.Transparent;
                _btthBackingTint.Visibility = Visibility.Collapsed;
            }

            if (!fastDraft && hostWin != null)
            {
                SyncFrameDecor(hostWin, hwnd, active, pinToDesktop, isDragging);
            }

            return style;
        }

        public void SyncFrameDecor(Window hostWin, IntPtr hwnd, ThemeSettings activeTheme, bool pinToDesktop, bool isDragging)
        {
            if (_suppressChromeForMinimal || !_allowExternalFrameDecor || hostWin == null || isDragging)
            {
                if (_frameDecor != null) _frameDecor.HideDecor();
                return;
            }
            string key = FestivalEngine.GetCurrentActiveKey();
            bool active = !string.Equals(key, "none", StringComparison.OrdinalIgnoreCase);
            if (!active || !hostWin.IsVisible || hostWin.Opacity <= 0.02)
            {
                if (_frameDecor != null) _frameDecor.HideDecor();
                return;
            }
            if (_frameDecor == null)
            {
                _frameDecor = new FestivalFrameDecorWindow();
                _frameDecor.SetForcePanelMode(true);
                _frameDecor.Surface = _festivalLayer.Surface;
            }
            ThemeSettings t = activeTheme ?? ThemeSettings.CreateDefault();
            int opPct = ThemeEngine.GetEffectiveOpacityPercent(t);
            bool isFeather = string.Equals(t.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            _frameDecor.SyncToHost(
                hostWin.Left, hostWin.Top, hostWin.Width, hostWin.Height,
                isFeather ? 36.0 : _lastCornerRadius,
                hostWin.IsVisible, hostWin.Opacity, pinToDesktop, hwnd,
                key, opPct, isFeather);
        }

        public void SyncPositionOnly(Window hostWin)
        {
            if (_frameDecor != null && hostWin != null)
            {
                _frameDecor.SyncPositionOnly(hostWin.Left, hostWin.Top, hostWin.IsVisible && !_suppressChromeForMinimal, hostWin.Opacity);
            }
        }

        public void OnVisibilityChanged(bool isVisible)
        {
            if (_btthDecor != null)
            {
                if (isVisible && !_suppressChromeForMinimal && FestivalEngine.IsBtthActive()) _btthDecor.TriggerOpenSeam();
                else if (!isVisible) _btthDecor.StopSeamImmediately();
            }
            if (!isVisible && _frameDecor != null)
            {
                _frameDecor.HideDecor();
            }
        }

        public void OnMouseMove(MediaPoint localPos)
        {
            if (!_liquidGlintActive) return;
            _glintTargetX = localPos.X;
            _glintTargetY = localPos.Y;
            _glintTargetOpacity = 0.88;
        }

        public void OnMouseLeave()
        {
            _glintTargetOpacity = 0.0;
        }

        public bool NeedsAnimationTick(bool isVisible, bool isFullscreenSuppressed, bool isMouseOver)
        {
            if (_suppressChromeForMinimal || !isVisible || isFullscreenSuppressed || RenderPerformance.IsPausedForLock) return false;
            bool themeTick = ((FestivalEngine.IsBtthActive() || OceanTheme.Active) && !RenderPerformance.AllowStaticGlassOnly)
                || RenderPerformance.AllowAmbientParticles
                || (RenderPerformance.AllowInteractiveThemeAnim && isMouseOver);
            if (themeTick && _festivalLayer != null && _festivalLayer.IsActive) return true;
            if (_frameDecor != null && _frameDecor.IsVisible && (themeTick || _frameDecor.HasActiveBurst)) return true;
            if (_liquidGlintActive &&
                (Math.Abs(_glintTargetOpacity - _glintOpacity) > 0.008 ||
                 (_glintOpacity > 0.01 && (Math.Abs(_glintTargetX - _glintCurX) > 0.4 || Math.Abs(_glintTargetY - _glintCurY) > 0.4))))
            {
                return true;
            }
            return false;
        }

        public void Tick(double dt, double nowSec, bool isMouseOver)
        {
            if (_suppressChromeForMinimal) return;
            bool themeTick = ((FestivalEngine.IsBtthActive() || OceanTheme.Active) && !RenderPerformance.AllowStaticGlassOnly)
                || RenderPerformance.AllowAmbientParticles
                || (RenderPerformance.AllowInteractiveThemeAnim && isMouseOver);
            if (themeTick && _festivalLayer != null && _festivalLayer.IsActive)
            {
                _festivalLayer.Tick(dt, nowSec);
            }
            if (_frameDecor != null && _frameDecor.IsVisible && (themeTick || _frameDecor.HasActiveBurst))
            {
                _frameDecor.Tick(dt, nowSec);
            }
            if (_liquidGlintActive && _liquidGlintSpot != null)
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
        }

        // ==================== LIVE 60FPS COLOR & BORDER PICKER PREVIEW ====================

        public void BeginLiveColorPreview(ThemeSettings activeTheme)
        {
            if (_suppressChromeForMinimal || _inLiveColorPreview) return;
            _inLiveColorPreview = true;
            ThemeSettings t = activeTheme ?? ThemeSettings.CreateDefault();
            bool isFeather = string.Equals(t.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(t);
            bool isLiquid = ThemeEngine.IsLiquidMaterial(t);
            if (!isFeather && !isSideless && !isLiquid)
            {
                if (_livePreviewBgBrush == null) _livePreviewBgBrush = new SolidColorBrush(Colors.Transparent);
                _outerBorder.Background = _livePreviewBgBrush;
            }
        }

        public void UpdateLiveColorPreview(Window hostWin, ThemeSettings activeTheme, byte r, byte g, byte b, byte previewAlpha, bool isDark)
        {
            if (_suppressChromeForMinimal) return;
            if (!_inLiveColorPreview) BeginLiveColorPreview(activeTheme);
            ThemeSettings t = activeTheme ?? ThemeSettings.CreateDefault();
            double w = (hostWin != null) ? hostWin.Width : Math.Max(40.0, _outerBorder.ActualWidth);
            double h = (hostWin != null) ? hostWin.Height : Math.Max(40.0, _outerBorder.ActualHeight);
            bool isFeather = string.Equals(t.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(t);
            bool isLiquid = ThemeEngine.IsLiquidMaterial(t);
            if (isLiquid)
            {
                _outerBorder.Background = ThemeEngine.BuildLiquidGlassBrush(
                    w, h, _lastCornerRadius, r, g, b, ThemeEngine.GetEffectiveOpacityPercent(t),
                    t.BorderMode, t.FeatherBlend, t.BorderCustomHex, true);
            }
            else if (isSideless)
            {
                _outerBorder.Background = ThemeEngine.BuildSidelessFrostedBrush(
                    w, h, r, g, b, ThemeEngine.GetEffectiveOpacityPercent(t), t.FeatherBlend, isDark, true);
            }
            else if (isFeather)
            {
                _outerBorder.Background = ThemeEngine.BuildFeatheredGlassBrush(
                    w, h, 36.0, r, g, b, ThemeEngine.GetEffectiveOpacityPercent(t), t.FeatherBlend, true);
            }
            else if (_livePreviewBgBrush != null)
            {
                _livePreviewBgBrush.Color = MediaColor.FromArgb(previewAlpha, r, g, b);
            }
        }

        public void EndLiveColorPreview()
        {
            _inLiveColorPreview = false;
        }

        public void BeginLiveBorderPreview(ThemeSettings activeTheme, IntPtr hwnd)
        {
            if (_suppressChromeForMinimal || _inLiveBorderPreview) return;
            _inLiveBorderPreview = true;
            ThemeSettings t = activeTheme ?? ThemeSettings.CreateDefault();
            if (!ThemeEngine.IsLaceBorder(t))
            {
                if (_livePreviewBorderBrush == null) _livePreviewBorderBrush = new SolidColorBrush(Colors.White);
                _outerBorder.BorderThickness = new Thickness(1.5);
                _outerBorder.BorderBrush = _livePreviewBorderBrush;
            }
            if (hwnd != IntPtr.Zero)
            {
                uint none = NativeMethods.DWMWA_COLOR_NONE;
                try { NativeMethods.DwmSetWindowAttribute(hwnd, NativeMethods.DWMWA_BORDER_COLOR, ref none, sizeof(uint)); }
                catch (Exception _swEx) { AppLog.Swallow(_swEx, "GlassWidgetChrome"); }
            }
        }

        public void UpdateLiveBorderPreview(Window hostWin, ThemeSettings activeTheme, byte r, byte g, byte b)
        {
            if (_suppressChromeForMinimal) return;
            if (!_inLiveBorderPreview) BeginLiveBorderPreview(activeTheme, IntPtr.Zero);
            ThemeSettings t = activeTheme ?? ThemeSettings.CreateDefault();
            double w = (hostWin != null) ? hostWin.Width : Math.Max(40.0, _outerBorder.ActualWidth);
            double h = (hostWin != null) ? hostWin.Height : Math.Max(40.0, _outerBorder.ActualHeight);
            if (ThemeEngine.IsLaceBorder(t) && _laceBorderImg != null)
            {
                ResolvedGlassStyle ls = ThemeEngine.Resolve(t, true);
                _laceBorderImg.Source = ThemeEngine.BuildLaceBorderDrawing(
                    w, h, Math.Max(6.0, _lastCornerRadius), t.BorderLaceStyle,
                    MediaColor.FromRgb(r, g, b), ls.IsDarkBackground, ThemeEngine.GetEffectiveOpacityPercent(t));
                _laceBorderImg.Visibility = Visibility.Visible;
                return;
            }
            if (_livePreviewBorderBrush == null) _livePreviewBorderBrush = new SolidColorBrush(Colors.White);
            _livePreviewBorderBrush.Color = MediaColor.FromArgb(230, r, g, b);
        }

        public void EndLiveBorderPreview()
        {
            _inLiveBorderPreview = false;
        }

        public void HideDecor()
        {
            if (_frameDecor != null) _frameDecor.HideDecor();
        }

        public void Dispose()
        {
            if (_btthDecor != null) _btthDecor.StopSeamImmediately();
            if (_frameDecor != null)
            {
                try { _frameDecor.ForceClose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "GlassWidgetChrome"); }
                _frameDecor = null;
            }
        }
    }
}
