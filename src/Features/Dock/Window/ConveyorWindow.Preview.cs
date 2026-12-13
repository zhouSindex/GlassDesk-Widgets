using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public partial class ConveyorWindow
    {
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
    }
}
