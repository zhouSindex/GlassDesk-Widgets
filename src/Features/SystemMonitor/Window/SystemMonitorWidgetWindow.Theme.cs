using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public sealed partial class SystemMonitorWidgetWindow
    {
        private ThemeSettings ActiveTheme
        {
            get
            {
                if (_previewThemeDraft != null) return _previewThemeDraft;
                return (_host != null && _host.Config != null && _host.Config.GlobalTheme != null)
                    ? _host.Config.GlobalTheme
                    : ThemeSettings.CreateDefault();
            }
        }

        public void SetLivePreviewDraft(ThemeSettings draftTheme, bool fastDraft)
        {
            _previewThemeDraft = (draftTheme != null) ? draftTheme.Clone() : null;
            ApplyTheme(fastDraft);
        }

        public void ClearLivePreviewDraft()
        {
            _previewThemeDraft = null;
            ApplyTheme(false);
        }

        private double ResolveCornerRadius()
        {
            if (_cfg.CornerRadius >= 0.0) return _cfg.CornerRadius;
            if (_host != null && _host.Config != null && _host.Config.Dock != null)
            {
                return Math.Max(0.0, Math.Min(22.0, _host.Config.Dock.CornerRadius));
            }
            return 14.0;
        }

        public void ApplyTheme()
        {
            ApplyTheme(false);
        }

        public void ApplyTheme(bool fastDraft)
        {
            if (_chrome == null || _inApplyTheme) return;
            _inApplyTheme = true;
            try
            {
                ApplyThemeCore(fastDraft);
            }
            finally
            {
                _inApplyTheme = false;
            }
        }

        private void ApplyThemeCore(bool fastDraft)
        {
            ThemeSettings active = ActiveTheme;
            bool isStarry, isStarryDay, isBtth;
            ResolvedGlassStyle style = _chrome.ApplyTheme(
                this, _hwnd, active, _cfg.PinToDesktop, ResolveCornerRadius(),
                _isDragging, false, fastDraft,
                out isStarry, out isStarryDay, out isBtth);

            bool isOcean = OceanTheme.Active;
            bool dark = style.IsDarkBackground || isBtth || isOcean;
            _lastIsDark = dark;
            _lastIsOcean = isOcean;
            _lastIsStarry = isStarry;
            _lastIsBtth = isBtth;

            bool isFeather = string.Equals(active.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(active);
            bool isLiquid = ThemeEngine.IsLiquidMaterial(active);

            if (_themeEmblem != null)
            {
                if (isOcean)
                {
                    _themeEmblem.Source = OceanTheme.Emblem(true);
                    _themeEmblem.Visibility = Visibility.Visible;
                }
                else if (isStarry)
                {
                    _themeEmblem.Source = StarryThemeRenderer.GetMiniEmblem(isStarryDay, false);
                    _themeEmblem.Visibility = Visibility.Visible;
                }
                else if (isBtth)
                {
                    _themeEmblem.Source = BtthFlameBorderRenderer.GetMiniEmblemImage();
                    _themeEmblem.Visibility = Visibility.Visible;
                }
                else
                {
                    _themeEmblem.Visibility = Visibility.Collapsed;
                    _themeEmblem.Source = null;
                }
            }

            if (_headerBar != null)
            {
                _headerBar.Background = (isFeather || isSideless || isLiquid) ? MediaBrushes.Transparent : style.HeaderBgBrush;
                _headerBar.BorderBrush = (isFeather || isSideless || _cfg.CompactMode) ? MediaBrushes.Transparent : style.HeaderBorderBrush;
                _headerBar.Cursor = _cfg.Locked ? Cursors.Arrow : Cursors.SizeAll;
            }

            MediaBrush primaryFg = (isBtth || isOcean) ? new SolidColorBrush(MediaColor.FromRgb(236, 244, 255)) : style.PrimaryTextBrush;
            MediaBrush secondaryFg = (isBtth || isOcean) ? new SolidColorBrush(MediaColor.FromArgb(208, 196, 214, 236)) : style.SecondaryTextBrush;
            if (_titleLabel != null)
            {
                _titleLabel.Foreground = primaryFg;
                _titleLabel.Effect = style.TextShadowEffect;
                _titleLabel.Visibility = _cfg.CompactMode ? Visibility.Collapsed : Visibility.Visible;
            }
            if (_compactSummaryTxt != null)
            {
                _compactSummaryTxt.Foreground = primaryFg;
                _compactSummaryTxt.Effect = style.TextShadowEffect;
                _compactSummaryTxt.Visibility = _cfg.CompactMode ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_bodyPanel != null)
            {
                _bodyPanel.Visibility = _cfg.CompactMode ? Visibility.Collapsed : Visibility.Visible;
            }

            for (int i = 0; i < _headerBtns.Count; i++)
            {
                Button b = _headerBtns[i];
                b.Background = style.ButtonRestBgBrush;
                b.BorderBrush = style.ButtonRestBorderBrush;
                Path ico = b.Content as Path;
                if (ico != null) ico.Stroke = primaryFg;
            }

            ApplyCardThemeBrushes(primaryFg, secondaryFg, dark, isBtth, isOcean);

            if (!isOcean && !isStarry && !isBtth)
            {
                ClearThemeMetricOverlays();
            }
            else if (!_cfg.CompactMode)
            {
                TickThemeMetricOverlays(_fxPhase);
            }
            SyncRenderLoopOnly();
        }

        private void ApplyCardThemeBrushes(MediaBrush primaryFg, MediaBrush secondaryFg, bool dark, bool isBtth, bool isOcean)
        {
            MediaBrush cardBg = dark
                ? new SolidColorBrush(MediaColor.FromArgb(isBtth ? (byte)96 : (isOcean ? (byte)84 : (byte)64), 14, 20, 34))
                : new SolidColorBrush(MediaColor.FromArgb(88, 255, 255, 255));
            MediaBrush cardBorder = dark
                ? new SolidColorBrush(MediaColor.FromArgb(isOcean ? (byte)92 : (byte)58, 196, 232, 255))
                : new SolidColorBrush(MediaColor.FromArgb(92, 34, 42, 66));
            MediaBrush trackBg = dark
                ? new SolidColorBrush(MediaColor.FromArgb(54, 255, 255, 255))
                : new SolidColorBrush(MediaColor.FromArgb(46, 24, 34, 58));
            MediaBrush pillBg = dark
                ? new SolidColorBrush(MediaColor.FromArgb(46, 255, 255, 255))
                : new SolidColorBrush(MediaColor.FromArgb(36, 22, 34, 58));

            MetricCardUi[] cards = new MetricCardUi[] { _cpuCard, _gpuCard, _memCard };
            for (int i = 0; i < cards.Length; i++)
            {
                MetricCardUi u = cards[i];
                if (u == null) continue;
                u.Card.Background = cardBg;
                u.Card.BorderBrush = cardBorder;
                u.NameLbl.Foreground = primaryFg;
                u.PctLbl.Foreground = primaryFg;
                u.SubLbl.Foreground = secondaryFg;
                u.TagPill.Background = pillBg;
                u.TagLbl.Foreground = primaryFg;
                u.GaugeTrack.Background = trackBg;
                if (u.VramLbl != null) u.VramLbl.Foreground = secondaryFg;
                if (u.VramTrack != null) u.VramTrack.Background = trackBg;
            }
            if (_topPanel != null)
            {
                _topPanel.Background = cardBg;
                _topPanel.BorderBrush = cardBorder;
                _topHeaderTxt.Foreground = primaryFg;
            }
        }

        // ==================== LIVE 60FPS COLOR & BORDER PREVIEW ====================

        public void BeginLiveColorPreview() { if (_chrome != null) _chrome.BeginLiveColorPreview(ActiveTheme); }
        public void UpdateLiveColorPreview(byte r, byte g, byte b, byte previewAlpha, bool isDark) { if (_chrome != null) _chrome.UpdateLiveColorPreview(this, ActiveTheme, r, g, b, previewAlpha, isDark); }
        public void EndLiveColorPreview() { if (_chrome != null) _chrome.EndLiveColorPreview(); ApplyTheme(false); }
        public void BeginLiveBorderPreview() { if (_chrome != null) _chrome.BeginLiveBorderPreview(ActiveTheme, _hwnd); }
        public void UpdateLiveBorderPreview(byte r, byte g, byte b) { if (_chrome != null) _chrome.UpdateLiveBorderPreview(this, ActiveTheme, r, g, b); }
        public void EndLiveBorderPreview() { if (_chrome != null) _chrome.EndLiveBorderPreview(); ApplyTheme(false); }
    }
}
