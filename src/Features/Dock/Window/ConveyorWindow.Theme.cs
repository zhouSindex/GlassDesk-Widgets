using System;
using System.Windows;
using System.Windows.Controls;
using MediaBrushes = System.Windows.Media.Brushes;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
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
    }
}
