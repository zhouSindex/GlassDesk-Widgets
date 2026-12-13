using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public partial class FileBoxWindow
    {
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
                if (OceanTheme.Active)
                {
                    _starryHeaderEmblem.Source = OceanTheme.Emblem(false);
                    _starryHeaderEmblem.Visibility = Visibility.Visible;
                }
                else if (isStarry)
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
            string nextStarryTag = OceanTheme.Active ? "ocean" : isStarry ? (isStarryDay ? "day" : "night") : "off";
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
    }
}
