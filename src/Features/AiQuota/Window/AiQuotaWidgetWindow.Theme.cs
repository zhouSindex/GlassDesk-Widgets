using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;

namespace GlassDesk
{
    public sealed partial class AiQuotaWidgetWindow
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
            if (_chrome == null) return;
            ThemeSettings active = ActiveTheme;
            bool isStarry, isStarryDay, isBtth;
            ResolvedGlassStyle style = _chrome.ApplyTheme(
                this, _hwnd, active, _cfg.PinToDesktop, ResolveCornerRadius(),
                _isDragging, false, fastDraft,
                out isStarry, out isStarryDay, out isBtth);
            bool dark = style.IsDarkBackground || isBtth;
            _lastIsDark = dark;

            bool isFeather = string.Equals(active.BorderMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = ThemeEngine.IsSidelessBorder(active);
            bool isLiquid = ThemeEngine.IsLiquidMaterial(active);

            if (_themeEmblem != null)
            {
                if (OceanTheme.Active)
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

            MediaBrush primaryFg = isBtth ? new SolidColorBrush(MediaColor.FromRgb(236, 244, 255)) : style.PrimaryTextBrush;
            MediaBrush secondaryFg = isBtth ? new SolidColorBrush(MediaColor.FromArgb(205, 198, 214, 236)) : style.SecondaryTextBrush;
            if (_titleLabel != null) { _titleLabel.Foreground = primaryFg; _titleLabel.Effect = style.TextShadowEffect; }
            if (_compactSummaryTxt != null) { _compactSummaryTxt.Foreground = primaryFg; _compactSummaryTxt.Effect = style.TextShadowEffect; }

            for (int i = 0; i < _headerBtns.Count; i++)
            {
                Button b = _headerBtns[i];
                b.Background = style.ButtonRestBgBrush;
                b.BorderBrush = style.ButtonRestBorderBrush;
                System.Windows.Shapes.Path ico = b.Content as System.Windows.Shapes.Path;
                if (ico != null) ico.Stroke = primaryFg;
            }

            ApplyCardColors(primaryFg, secondaryFg, dark, isBtth);

            if (_cardsScroller != null) _cardsScroller.Visibility = _cfg.CompactMode ? Visibility.Collapsed : Visibility.Visible;
            if (_compactSummaryTxt != null) _compactSummaryTxt.Visibility = _cfg.CompactMode ? Visibility.Visible : Visibility.Collapsed;
            SyncRenderLoopOnly();
        }

        private void ApplyCardColors(MediaBrush primaryFg, MediaBrush secondaryFg, bool dark, bool isBtth)
        {
            MediaBrush cardBg = dark
                ? new SolidColorBrush(MediaColor.FromArgb(isBtth ? (byte)92 : (byte)64, 14, 18, 30))
                : new SolidColorBrush(MediaColor.FromArgb(82, 255, 255, 255));
            MediaBrush cardBorder = dark
                ? new SolidColorBrush(MediaColor.FromArgb(isBtth ? (byte)86 : (byte)54, 255, 255, 255))
                : new SolidColorBrush(MediaColor.FromArgb(95, 34, 42, 66));
            MediaBrush trackBg = dark
                ? new SolidColorBrush(MediaColor.FromArgb(52, 255, 255, 255))
                : new SolidColorBrush(MediaColor.FromArgb(46, 24, 34, 58));
            MediaBrush pillBg = dark
                ? new SolidColorBrush(MediaColor.FromArgb(42, 255, 255, 255))
                : new SolidColorBrush(MediaColor.FromArgb(36, 22, 34, 58));

            for (int i = 0; i < _cards.Count; i++)
            {
                AccountCardUi u = _cards[i];
                u.Card.Background = cardBg;
                u.Card.BorderBrush = cardBorder;
                u.NameLbl.Foreground = primaryFg;
                u.AliasPill.Background = pillBg;
                u.AliasLbl.Foreground = primaryFg;
                u.FiveLbl.Foreground = secondaryFg;
                u.FivePctLbl.Foreground = primaryFg;
                u.FiveResetLbl.Foreground = secondaryFg;
                u.FiveTrack.Background = trackBg;
                u.SevenLbl.Foreground = secondaryFg;
                u.SevenPctLbl.Foreground = primaryFg;
                u.SevenResetLbl.Foreground = secondaryFg;
                u.SevenTrack.Background = trackBg;
                u.StatusPill.Background = pillBg;
                u.StatusLbl.Foreground = secondaryFg;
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
