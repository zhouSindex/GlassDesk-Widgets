using System;
using System.Windows;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using MediaPen = System.Windows.Media.Pen;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    /// <summary>
    /// Lightweight, tasteful theme-matched corner mini-charms (小饰品) for non-Conveyor widgets
    /// (FileBox, AI Quota, Music, Clock) so the iconic Hero centerpiece ornaments remain exclusive to the Conveyor!
    /// Geometric motifs inspired by MIT-licensed open-source vector libraries (Lucide / Tabler Icons).
    /// Zero per-frame allocations in steady state; respects reduced motion and theme opacity.
    /// </summary>
    public sealed class PanelMiniCharmElement : FrameworkElement
    {
        private string _key = "none";
        private double _ox, _oy, _w, _h;
        private double _opScale = 1.0;
        private bool _isStarryDay = false;
        private bool _reducedMotion = false;
        private double _phase = 0.0;

        // Pre-parsed frozen Lucide/Tabler MIT-style crisp 24x24 geometric charm paths
        private static readonly Geometry GeoFlameDrop = ParseFrozen("M 12,2 C 12,2 6.2,8.4 6.2,13.6 C 6.2,17.2 8.8,20.2 12,20.2 C 15.2,20.2 17.8,17.2 17.8,13.6 C 17.8,10.6 15.6,7.4 14.3,6.0 C 14.2,8.0 13.0,9.4 11.7,9.4 C 12.6,7.4 12.6,4.2 12,2 Z");
        private static readonly Geometry GeoFlameGem = ParseFrozen("M 12,2.4 L 18.6,10.6 L 12,21.2 L 5.4,10.6 Z");
        private static readonly Geometry GeoSparkle4 = ParseFrozen("M 12,2 C 12.6,8.2 15.8,11.4 22,12 C 15.8,12.6 12.6,15.8 12,22 C 11.4,15.8 8.2,12.6 2,12 C 8.2,11.4 11.4,8.2 12,2 Z");
        private static readonly Geometry GeoCrescent = ParseFrozen("M 18.8,14.8 A 7.6,7.6 0 1 1 9.2,5.2 A 6.2,6.2 0 1 0 18.8,14.8 Z");
        private static readonly Geometry GeoSnowflake = ParseFrozen("M 12,2 L 12,22 M 3.3,7 L 20.7,17 M 20.7,7 L 3.3,17 M 9.5,4.2 L 12,6.4 L 14.5,4.2 M 9.5,19.8 L 12,17.6 L 14.5,19.8 M 5.2,10.8 L 7.6,9.5 L 6.4,6.9 M 18.8,13.2 L 16.4,14.5 L 17.6,17.1 M 17.6,6.9 L 16.4,9.5 L 18.8,10.8 M 6.4,17.1 L 7.6,14.5 L 5.2,13.2");
        private static readonly Geometry GeoSakuraPetal = ParseFrozen("M 12,3.5 C 14.6,3.5 16.2,6.4 15.2,9.2 C 18.0,8.2 20.8,9.8 20.8,12.4 C 20.8,14.8 18.2,16.4 15.4,15.4 C 16.4,18.2 14.8,20.8 12,20.8 C 9.2,20.8 7.6,18.2 8.6,15.4 C 5.8,16.4 3.2,14.8 3.2,12.4 C 3.2,9.8 6.0,8.2 8.8,9.2 C 7.8,6.4 9.4,3.5 12,3.5 Z");
        private static readonly Geometry GeoHeart = ParseFrozen("M 12,20.4 C 12,20.4 3.6,14.8 3.6,8.8 C 3.6,5.8 5.9,3.8 8.4,3.8 C 10.1,3.8 11.4,4.8 12,6.1 C 12.6,4.8 13.9,3.8 15.6,3.8 C 18.1,3.8 20.4,5.8 20.4,8.8 C 20.4,14.8 12,20.4 12,20.4 Z");
        private static readonly Geometry GeoKnotDiamond = ParseFrozen("M 12,2.5 L 21.5,12 L 12,21.5 L 2.5,12 Z M 12,7.2 L 16.8,12 L 12,16.8 L 7.2,12 Z");
        private static readonly Geometry GeoBat = ParseFrozen("M 12,10.2 C 10.6,8.4 7.6,7.2 3.2,9.2 C 4.8,11.6 5.4,13.6 4.4,15.4 C 7.2,14.2 9.4,14.8 12,17.2 C 14.6,14.8 16.8,14.2 19.6,15.4 C 18.6,13.6 19.2,11.6 20.8,9.2 C 16.4,7.2 13.4,8.4 12,10.2 Z");
        private static readonly Geometry GeoPixelDiamond = ParseFrozen("M 8,3 L 16,3 L 21,9 L 12,21 L 3,9 Z");
        private static readonly Geometry GeoBolt = ParseFrozen("M 13.5,2 L 4.8,13.2 L 11.4,13.2 L 10.2,22 L 19.2,10.4 L 12.6,10.4 Z");
        private static readonly Geometry GeoMusicNote = ParseFrozen("M 9,18 A 2.6,2.6 0 1 1 9,12.8 A 2.6,2.6 0 1 1 9,18 Z M 11.4,15.2 L 11.4,5.4 L 19.4,3.8 L 19.4,13.2 M 17,15.8 A 2.4,2.4 0 1 1 17,11 A 2.4,2.4 0 1 1 17,15.8 Z");

        private static Geometry ParseFrozen(string data)
        {
            Geometry g = Geometry.Parse(data);
            g.Freeze();
            return g;
        }

        public PanelMiniCharmElement()
        {
            IsHitTestVisible = false;
        }

        public void Configure(string festivalKey, double ox, double oy, double w, double h, double opacityScale, bool isStarryDay, bool reducedMotion)
        {
            _key = (festivalKey ?? "none").ToLowerInvariant();
            _ox = ox;
            _oy = oy;
            _w = w;
            _h = h;
            _opScale = Math.Max(0.35, Math.Min(1.0, opacityScale));
            _isStarryDay = isStarryDay;
            _reducedMotion = reducedMotion;
            InvalidateVisual();
        }

        public void Step(double dt)
        {
            if (_reducedMotion) return;
            _phase += dt;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_key == "none" || _w < 60.0 || _h < 32.0) return;

            double sway = _reducedMotion ? 0.0 : Math.Sin(_phase * 1.9) * 1.4;
            double pulse = _reducedMotion ? 0.85 : (0.76 + 0.24 * Math.Sin(_phase * 2.4));

            // Place tasteful compact corner charms (top-left & bottom-right/top-right), never cluttering the top center!
            MediaPoint tl = new MediaPoint(_ox + 5.0, _oy + 4.0 + sway * 0.5);
            MediaPoint tr = new MediaPoint(_ox + _w - 5.0, _oy + 4.0 - sway * 0.5);
            MediaPoint br = new MediaPoint(_ox + _w - 6.0, _oy + _h - 5.0 + sway * 0.4);

            if (_key == "btth")
            {
                // Subtle cyan twin-flame droplet (top-left) + crimson-gold flame gem (top-right) — NO duplicate Fire Lotus!
                DrawCharm(dc, GeoFlameDrop, tl, 16.0, MediaColor.FromRgb(42, 232, 255), MediaColor.FromRgb(186, 248, 255), pulse, false, -8.0 + sway * 2.0);
                DrawCharm(dc, GeoFlameGem, tr, 15.0, MediaColor.FromRgb(255, 110, 48), MediaColor.FromRgb(255, 224, 128), pulse, false, 10.0 - sway * 2.0);
                DrawCharm(dc, GeoSparkle4, br, 11.0, MediaColor.FromRgb(255, 214, 112), MediaColor.FromRgb(255, 248, 210), pulse * 0.9, false, _phase * 18.0);
            }
            else if (_key == "starry")
            {
                MediaColor c1 = _isStarryDay ? MediaColor.FromRgb(255, 216, 112) : MediaColor.FromRgb(186, 146, 255);
                MediaColor c2 = _isStarryDay ? MediaColor.FromRgb(255, 246, 200) : MediaColor.FromRgb(112, 224, 255);
                DrawCharm(dc, GeoCrescent, tl, 15.0, c1, c2, pulse, false, -10.0 + sway * 2.0);
                DrawCharm(dc, GeoSparkle4, br, 14.0, c2, MediaColor.FromRgb(255, 255, 255), pulse, false, sway * 3.0);
            }
            else if (_key == "christmas")
            {
                DrawCharm(dc, GeoSnowflake, tl, 16.0, MediaColor.FromRgb(172, 234, 255), MediaColor.FromRgb(240, 252, 255), pulse, true, _reducedMotion ? 0.0 : _phase * 10.0);
                DrawCharm(dc, GeoSparkle4, tr, 13.0, MediaColor.FromRgb(255, 214, 88), MediaColor.FromRgb(255, 248, 204), pulse, false, 0.0);
            }
            else if (_key == "sakura")
            {
                DrawCharm(dc, GeoSakuraPetal, tl, 16.0, MediaColor.FromRgb(255, 172, 208), MediaColor.FromRgb(255, 236, 244), pulse, false, -12.0 + sway * 3.0);
                DrawCharm(dc, GeoSakuraPetal, br, 12.5, MediaColor.FromRgb(255, 198, 224), MediaColor.FromRgb(255, 244, 248), pulse * 0.9, false, 24.0 - sway * 3.0);
            }
            else if (_key == "spring_festival")
            {
                DrawCharm(dc, GeoKnotDiamond, tl, 15.5, MediaColor.FromRgb(255, 86, 68), MediaColor.FromRgb(255, 218, 96), pulse, true, 0.0);
                DrawCharm(dc, GeoSparkle4, br, 12.5, MediaColor.FromRgb(255, 214, 78), MediaColor.FromRgb(255, 246, 196), pulse, false, 0.0);
            }
            else if (_key == "mid_autumn")
            {
                DrawCharm(dc, GeoCrescent, tl, 15.5, MediaColor.FromRgb(255, 224, 118), MediaColor.FromRgb(255, 248, 210), pulse, false, -8.0 + sway * 2.0);
                DrawCharm(dc, GeoSakuraPetal, br, 12.0, MediaColor.FromRgb(255, 204, 108), MediaColor.FromRgb(255, 240, 186), pulse * 0.9, false, 15.0);
            }
            else if (_key == "valentine")
            {
                DrawCharm(dc, GeoHeart, tl, 15.0, MediaColor.FromRgb(255, 104, 154), MediaColor.FromRgb(255, 210, 226), pulse, false, -12.0 + sway * 2.5);
                DrawCharm(dc, GeoSparkle4, br, 12.5, MediaColor.FromRgb(255, 172, 204), MediaColor.FromRgb(255, 242, 248), pulse, false, 0.0);
            }
            else if (_key == "new_year")
            {
                DrawCharm(dc, GeoSparkle4, tl, 16.0, MediaColor.FromRgb(255, 214, 84), MediaColor.FromRgb(255, 250, 214), pulse, false, sway * 3.0);
                DrawCharm(dc, GeoFlameGem, br, 13.0, MediaColor.FromRgb(126, 214, 255), MediaColor.FromRgb(236, 248, 255), pulse * 0.9, false, 14.0);
            }
            else if (_key == "halloween")
            {
                DrawCharm(dc, GeoBat, tl, 17.0, MediaColor.FromRgb(176, 112, 255), MediaColor.FromRgb(255, 168, 72), pulse, false, -8.0 + sway * 3.0);
                DrawCharm(dc, GeoSparkle4, br, 12.0, MediaColor.FromRgb(255, 158, 56), MediaColor.FromRgb(255, 230, 164), pulse, false, 0.0);
            }
            else if (_key == "minecraft")
            {
                DrawCharm(dc, GeoPixelDiamond, tl, 15.0, MediaColor.FromRgb(74, 236, 232), MediaColor.FromRgb(208, 255, 252), pulse, false, -6.0);
                DrawCharm(dc, GeoPixelDiamond, br, 12.0, MediaColor.FromRgb(64, 224, 120), MediaColor.FromRgb(204, 255, 220), pulse * 0.9, false, 8.0);
            }
            else if (_key == "naiwa")
            {
                DrawCharm(dc, GeoBolt, tl, 15.0, MediaColor.FromRgb(255, 224, 68), MediaColor.FromRgb(255, 252, 204), pulse, false, -8.0 + sway * 2.5);
                DrawCharm(dc, GeoMusicNote, br, 13.5, MediaColor.FromRgb(118, 236, 176), MediaColor.FromRgb(226, 255, 238), pulse, true, 6.0);
            }
        }

        private void DrawCharm(
            DrawingContext dc,
            Geometry geo24,
            MediaPoint center,
            double sizeDip,
            MediaColor primary,
            MediaColor highlight,
            double pulse,
            bool strokeOnly,
            double angleDeg)
        {
            byte glowA = ClampByte(110.0 * pulse * _opScale);
            RadialGradientBrush glow = new RadialGradientBrush(
                MediaColor.FromArgb(glowA, primary.R, primary.G, primary.B),
                MediaColor.FromArgb(0, primary.R, primary.G, primary.B));
            glow.Freeze();
            dc.DrawEllipse(glow, null, center, sizeDip * 0.95, sizeDip * 0.95);

            double scale = sizeDip / 24.0;
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(new TranslateTransform(-12.0, -12.0));
            tg.Children.Add(new ScaleTransform(scale, scale));
            if (Math.Abs(angleDeg) > 0.1) tg.Children.Add(new RotateTransform(angleDeg));
            tg.Children.Add(new TranslateTransform(center.X, center.Y));
            tg.Freeze();

            dc.PushTransform(tg);
            byte aMain = ClampByte(236.0 * _opScale);
            byte aHi = ClampByte(245.0 * _opScale);
            LinearGradientBrush grad = new LinearGradientBrush(
                MediaColor.FromArgb(aHi, highlight.R, highlight.G, highlight.B),
                MediaColor.FromArgb(aMain, primary.R, primary.G, primary.B),
                new MediaPoint(0, 0), new MediaPoint(1, 1));
            grad.Freeze();

            if (strokeOnly)
            {
                MediaPen pen = new MediaPen(grad, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                pen.Freeze();
                dc.DrawGeometry(null, pen, geo24);
            }
            else
            {
                MediaPen rim = new MediaPen(new SolidColorBrush(MediaColor.FromArgb(ClampByte(180.0 * _opScale), highlight.R, highlight.G, highlight.B)), 1.15);
                rim.Freeze();
                dc.DrawGeometry(grad, rim, geo24);
            }
            dc.Pop();
        }

        private static byte ClampByte(double v)
        {
            if (v <= 0.0) return 0;
            if (v >= 255.0) return 255;
            return (byte)Math.Round(v);
        }
    }
}
