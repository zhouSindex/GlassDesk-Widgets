using System;
using System.Windows;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public partial class FileBoxWindow
    {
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
    }
}
