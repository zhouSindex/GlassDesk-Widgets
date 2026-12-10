using System;
using System.Windows;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaPen = System.Windows.Media.Pen;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    /// <summary>
    /// Shared 4-color fused Heterofire (青莲地心火/骨灵冷火/陨落心炎-净莲妖火/帝炎炽金)
    /// procedural border flame burner &amp; multi-layer particle renderer used uniformly across
    /// Conveyor, FileBox, and AllIconsPopupWindow (9-grid Launchpad).
    /// </summary>
    internal static class BtthFlameBorderRenderer
    {
        private static byte ClampByte(double v)
        {
            if (v <= 0.0) return 0;
            if (v >= 255.0) return 255;
            return (byte)Math.Round(v);
        }

        private static double Frac(double v)
        {
            return v - Math.Floor(v);
        }

        private static MediaBrush MakeBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        /// <summary>
        /// Evaluates position and outward unit normal along a rounded rectangle perimeter for normalized u in [0, 1).
        /// Perimeter order: top edge -> TR arc -> right edge -> BR arc -> bottom edge -> BL arc -> left edge -> TL arc.
        /// </summary>
        public static void SampleRoundedRectPoint(
            double x, double y, double w, double h, double r, double u,
            out double px, out double py, out double nx, out double ny)
        {
            double cr = Math.Max(0.0, Math.Min(r, Math.Min(w, h) * 0.5));
            double topLen = Math.Max(0.0, w - 2.0 * cr);
            double sideLen = Math.Max(0.0, h - 2.0 * cr);
            double arcLen = 0.5 * Math.PI * cr;
            double total = 2.0 * topLen + 2.0 * sideLen + 4.0 * arcLen;
            if (total < 1.0)
            {
                px = x; py = y; nx = 0.0; ny = -1.0;
                return;
            }

            double d = Frac(u) * total;

            // 1. Top edge (left -> right)
            if (d <= topLen)
            {
                px = x + cr + d; py = y; nx = 0.0; ny = -1.0; return;
            }
            d -= topLen;

            // 2. Top-right arc (-PI/2 -> 0)
            if (d <= arcLen && arcLen > 0.001)
            {
                double a = -Math.PI * 0.5 + (d / arcLen) * (Math.PI * 0.5);
                nx = Math.Cos(a); ny = Math.Sin(a);
                px = x + w - cr + nx * cr; py = y + cr + ny * cr; return;
            }
            d -= arcLen;

            // 3. Right edge (top -> bottom)
            if (d <= sideLen)
            {
                px = x + w; py = y + cr + d; nx = 1.0; ny = 0.0; return;
            }
            d -= sideLen;

            // 4. Bottom-right arc (0 -> PI/2)
            if (d <= arcLen && arcLen > 0.001)
            {
                double a = (d / arcLen) * (Math.PI * 0.5);
                nx = Math.Cos(a); ny = Math.Sin(a);
                px = x + w - cr + nx * cr; py = y + h - cr + ny * cr; return;
            }
            d -= arcLen;

            // 5. Bottom edge (right -> left)
            if (d <= topLen)
            {
                px = x + w - cr - d; py = y + h; nx = 0.0; ny = 1.0; return;
            }
            d -= topLen;

            // 6. Bottom-left arc (PI/2 -> PI)
            if (d <= arcLen && arcLen > 0.001)
            {
                double a = Math.PI * 0.5 + (d / arcLen) * (Math.PI * 0.5);
                nx = Math.Cos(a); ny = Math.Sin(a);
                px = x + cr + nx * cr; py = y + h - cr + ny * cr; return;
            }
            d -= arcLen;

            // 7. Left edge (bottom -> top)
            if (d <= sideLen)
            {
                px = x; py = y + h - cr - d; nx = -1.0; ny = 0.0; return;
            }
            d -= sideLen;

            // 8. Top-left arc (PI -> 3*PI/2)
            if (arcLen > 0.001)
            {
                double a = Math.PI + Math.Min(1.0, d / arcLen) * (Math.PI * 0.5);
                nx = Math.Cos(a); ny = Math.Sin(a);
                px = x + cr + nx * cr; py = y + cr + ny * cr; return;
            }
            px = x; py = y; nx = 0.0; ny = -1.0;
        }

        /// <summary>
        /// Draws a delicate miniature 3-petal heterofire lotus star emblem (used at panel corners &amp; hover ring base).
        /// </summary>
        public static void DrawMiniCornerLotusEmblem(DrawingContext dc, double cx, double cy, double r, double huePhase, double intensity)
        {
            if (r < 2.0 || intensity <= 0.02) return;
            MediaColor outerC = BtthPalette.SampleHeterofireColor(huePhase, ClampByte(188.0 * intensity));
            MediaColor midC = BtthPalette.SampleHeterofireColor(huePhase + 0.32, ClampByte(228.0 * intensity));
            MediaColor coreC = MediaColor.FromArgb(ClampByte(248.0 * intensity), 255, 248, 214);

            // Soft radial aura behind mini lotus
            RadialGradientBrush aura = new RadialGradientBrush(
                MediaColor.FromArgb(ClampByte(130.0 * intensity), outerC.R, outerC.G, outerC.B),
                MediaColor.FromArgb(0, outerC.R, outerC.G, outerC.B));
            aura.Freeze();
            dc.DrawEllipse(aura, null, new MediaPoint(cx, cy), r * 1.95, r * 1.65);

            // Left & right angled heterofire petals
            DrawMiniPetal(dc, cx, cy + r * 0.18, -0.58, r * 0.92, r * 0.36, outerC, midC);
            DrawMiniPetal(dc, cx, cy + r * 0.18, 0.58, r * 0.92, r * 0.36, outerC, midC);
            // Central upright golden-white lotus petal
            DrawMiniPetal(dc, cx, cy + r * 0.24, 0.0, r * 1.15, r * 0.42, midC, coreC);

            // Crisp 4-point star glint at lotus heart
            dc.DrawEllipse(MakeBrush(ClampByte(240.0 * intensity), 255, 252, 236), null,
                new MediaPoint(cx, cy - r * 0.06), Math.Max(1.0, r * 0.22), Math.Max(1.0, r * 0.22));
        }

        private static void DrawMiniPetal(DrawingContext dc, double ox, double oy, double tiltRad, double len, double halfW, MediaColor edgeC, MediaColor coreC)
        {
            double dx = Math.Sin(tiltRad);
            double dy = -Math.Cos(tiltRad);
            double tx = -dy;
            double ty = dx;

            MediaPoint basePt = new MediaPoint(ox, oy);
            MediaPoint tipPt = new MediaPoint(ox + dx * len, oy + dy * len);
            MediaPoint cL = new MediaPoint(ox + dx * (len * 0.52) - tx * halfW, oy + dy * (len * 0.52) - ty * halfW);
            MediaPoint cR = new MediaPoint(ox + dx * (len * 0.52) + tx * halfW, oy + dy * (len * 0.52) + ty * halfW);

            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                ctx.BeginFigure(basePt, true, true);
                ctx.QuadraticBezierTo(cL, tipPt, true, false);
                ctx.QuadraticBezierTo(cR, basePt, true, false);
            }
            sg.Freeze();

            LinearGradientBrush br = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = basePt,
                EndPoint = tipPt
            };
            br.GradientStops.Add(new GradientStop(coreC, 0.00));
            br.GradientStops.Add(new GradientStop(edgeC, 0.72));
            br.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(edgeC.A * 0.45), edgeC.R, edgeC.G, edgeC.B), 1.00));
            br.Freeze();
            dc.DrawGeometry(br, null, sg);
        }

        private static DrawingImage _cachedMiniEmblem;

        public static DrawingImage GetMiniEmblemImage()
        {
            if (_cachedMiniEmblem != null) return _cachedMiniEmblem;
            DrawingGroup dg = new DrawingGroup();
            using (DrawingContext dc = dg.Open())
            {
                DrawMiniCornerLotusEmblem(dc, 12.0, 13.0, 8.6, 0.08, 1.0);
            }
            dg.Freeze();
            DrawingImage di = new DrawingImage(dg);
            di.Freeze();
            _cachedMiniEmblem = di;
            return di;
        }
    }

    /// <summary>
    /// Internal frosted-glass "Heterofire Mist &amp; Floating Embers" ambient visual layer
    /// mounted inside FestivalVisualLayer.BgCanvas for Conveyor, FileBox, and AllIconsPopupWindow.
    /// Strictly non-interactive and kept gently translucent so icons and filenames stay razor-clear.
    /// </summary>
    internal sealed class BtthAmbientFlameHostElement : FrameworkElement
    {
        private double _w;
        private double _h;
        private double _elapsed;
        private bool _reducedMotion;

        public BtthAmbientFlameHostElement()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;
        }

        public void Configure(double w, double h, bool reducedMotion)
        {
            _w = Math.Max(1.0, w);
            _h = Math.Max(1.0, h);
            _reducedMotion = reducedMotion;
            Width = _w;
            Height = _h;
            InvalidateVisual();
        }

        public void UpdateFrame(double elapsedSeconds, bool reducedMotion)
        {
            _elapsed = elapsedSeconds;
            _reducedMotion = reducedMotion;
            InvalidateVisual();
        }

        private static byte ClampByte(double v)
        {
            if (v <= 0.0) return 0;
            if (v >= 255.0) return 255;
            return (byte)Math.Round(v);
        }

        private static double Hash01(int i, int salt)
        {
            unchecked
            {
                uint h = (uint)(i * 374761393 + salt * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFu) / 65535.0;
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_w < 20.0 || _h < 20.0) return;

            double t = _reducedMotion ? 0.0 : _elapsed;

            // 1. Live pulsing Cyan-Blue Left <-> Crimson-Red Right smoked-glass ambient fire wash!
            double lp = _reducedMotion ? 1.0 : (0.85 + 0.15 * Math.Sin(t * 2.8));
            double rp = _reducedMotion ? 1.0 : (0.85 + 0.15 * Math.Cos(t * 3.1));
            DrawAmbientGlowSpot(dc, _w * (0.12 + 0.04 * Math.Sin(t * 0.72)), _h * 0.44,
                _w * 0.42, Math.Max(_h * 0.78, 52.0),
                MediaColor.FromArgb(ClampByte(64.0 * lp), 0, 186, 255)); // Left Cyan-Blue fire wash
            DrawAmbientGlowSpot(dc, _w * 0.50, _h * 0.14,
                _w * 0.30, Math.Max(_h * 0.62, 48.0),
                MediaColor.FromArgb(ClampByte(46.0 * lp), 255, 112, 32)); // Center warm molten wash
            DrawAmbientGlowSpot(dc, _w * (0.88 + 0.04 * Math.Cos(t * 0.78)), _h * 0.46,
                _w * 0.42, Math.Max(_h * 0.78, 52.0),
                MediaColor.FromArgb(ClampByte(68.0 * rp), 246, 38, 22)); // Right Crimson-Red fire wash

            if (_reducedMotion) return;

            // 2. Abundant lively rising Cyan-Blue (left) & Crimson-Red (right) glowing embers inside smoked glass!
            double area = _w * _h;
            int count = Math.Max(28, Math.Min(56, (int)(area / 2800.0)));
            for (int i = 0; i < count; i++)
            {
                double spd = 0.18 + 0.24 * Hash01(i, 31);
                double life = (Hash01(i, 37) + t * spd) % 1.0;
                double fade = Math.Sin(Math.PI * life);
                if (fade <= 0.05) continue;

                double normX = Hash01(i, 41);
                double baseX = normX * _w;
                double sway = Math.Sin(t * (2.2 + Hash01(i, 43) * 2.0) + i * 2.1 + life * 5.0) * (7.0 + 9.0 * Hash01(i, 47));
                double px = baseX + sway;
                double py = _h * (1.06 - 1.12 * life);

                double r = 0.90 + 1.55 * Hash01(i, 53);
                MediaColor c = BtthDynamicFlameEngine.SampleDualFlameColor(normX, 0.52 + 0.36 * (1.0 - life), ClampByte(205.0 * fade));

                if (r >= 1.45)
                {
                    RadialGradientBrush halo = new RadialGradientBrush(
                        MediaColor.FromArgb(ClampByte(115.0 * fade), c.R, c.G, c.B),
                        MediaColor.FromArgb(0, c.R, c.G, c.B));
                    halo.Freeze();
                    dc.DrawEllipse(halo, null, new MediaPoint(px, py), r * 3.2, r * 3.2);
                }

                SolidColorBrush coreBr = new SolidColorBrush(c);
                coreBr.Freeze();
                dc.DrawEllipse(coreBr, null, new MediaPoint(px, py), r, r);
                if (i % 3 == 0 && r >= 1.2)
                {
                    MediaColor hot = BtthDynamicFlameEngine.SampleDualFlameColor(normX, 0.96, ClampByte(180.0 * fade));
                    SolidColorBrush hotBr = new SolidColorBrush(hot);
                    hotBr.Freeze();
                    dc.DrawEllipse(hotBr, null, new MediaPoint(px, py), r * 0.45, r * 0.45);
                }
            }
        }

        private static void DrawAmbientGlowSpot(DrawingContext dc, double cx, double cy, double rx, double ry, MediaColor color)
        {
            RadialGradientBrush br = new RadialGradientBrush
            {
                Center = new MediaPoint(0.5, 0.5),
                GradientOrigin = new MediaPoint(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            br.GradientStops.Add(new GradientStop(color, 0.0));
            br.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, color.R, color.G, color.B), 1.0));
            br.Freeze();
            dc.DrawEllipse(br, null, new MediaPoint(cx, cy), rx, ry);
        }
    }
}
