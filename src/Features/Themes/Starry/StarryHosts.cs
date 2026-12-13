using System;
using System.Windows;
using System.Windows.Media;

namespace GlassDesk
{
    // Lightweight OnRender host for real-time animated outer starry frame (armillary 3D spin / crystal shimmer / silk ribbons)
    internal sealed class StarryDecorHostElement : FrameworkElement
    {
        private double _ox, _oy, _w, _h, _corner, _topScale, _decorScale = 1.0, _elapsed, _clickBoost;
        private bool _isDay, _isBox;

        public StarryDecorHostElement()
        {
            IsHitTestVisible = false;
        }

        public void Configure(double ox, double oy, double w, double h, double corner, bool isDay, double topScale, bool isBox, double decorScale)
        {
            _ox = ox; _oy = oy; _w = w; _h = h; _corner = corner;
            _isDay = isDay; _topScale = topScale; _isBox = isBox;
            _decorScale = Math.Max(0.60, Math.Min(1.50, decorScale));
            Width = w + ox * 2.0;
            Height = h + oy + 100.0;
            InvalidateVisual();
        }

        public void UpdateFrame(double elapsed, double clickBoost)
        {
            _elapsed = elapsed;
            _clickBoost = clickBoost;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            StarryThemeRenderer.DrawStarryFrameDecor(dc, _ox, _oy, _w, _h, _corner, _isDay, _elapsed, _topScale, _clickBoost, _isBox, _decorScale);
        }
    }

    // Lightweight OnRender host for inside-glass cosmic ambient particles (drawn strictly below icons)
    internal sealed class StarryAmbientHostElement : FrameworkElement
    {
        private double _w, _h, _elapsed;
        private bool _isDay;

        public StarryAmbientHostElement()
        {
            IsHitTestVisible = false;
        }

        public void Configure(double w, double h, bool isDay)
        {
            _w = w; _h = h; _isDay = isDay;
            Width = w;
            Height = h;
            InvalidateVisual();
        }

        public void UpdateFrame(double elapsed)
        {
            _elapsed = elapsed;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            StarryThemeRenderer.DrawCosmicAmbientScene(dc, _w, _h, _isDay, _elapsed);
        }
    }

    // Reusable signature hover glow overlay for Conveyor slots, 9-dot tile, AllIconsPopup tiles, and FileBox tiles
    internal sealed class StarryHoverOverlayElement : FrameworkElement
    {
        private bool _isDay;
        private bool _isFolder;
        private bool _ocean;
        private bool _active;

        public StarryHoverOverlayElement()
        {
            IsHitTestVisible = false;
            ClipToBounds = false;
            Visibility = Visibility.Collapsed;
        }

        public void SetState(bool active, bool isDay, bool isFolder)
        {
            bool ocean = active && OceanTheme.Active;
            bool changed = (_ocean != ocean) || (_active != active) || (_isDay != isDay) || (_isFolder != isFolder);
            _ocean = ocean;
            _active = active;
            _isDay = isDay;
            _isFolder = isFolder;
            Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            if (active && changed) InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (!_active) return;
            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 16 || h < 16) return;
            if (_ocean) OceanTheme.Hover(dc,w,h);
            else StarryThemeRenderer.DrawStarryHoverEffect(dc, 0.0, 0.0, w, h, _isDay, _isFolder, 0.0);
        }
    }
}
