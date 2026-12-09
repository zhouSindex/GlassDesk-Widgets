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
        private const double TAU = 2.0 * Math.PI;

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

        private static double Hash01(int i, int salt)
        {
            unchecked
            {
                uint h = (uint)(i * 374761393 + salt * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFFu) / 65535.0;
            }
        }

        private static MediaBrush MakeBrush(byte a, byte r, byte g, byte b)
        {
            SolidColorBrush br = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
            br.Freeze();
            return br;
        }

        private static MediaPen MakePen(MediaBrush br, double thickness)
        {
            MediaPen p = new MediaPen(br, thickness);
            p.StartLineCap = PenLineCap.Round;
            p.EndLineCap = PenLineCap.Round;
            p.LineJoin = PenLineJoin.Round;
            p.Freeze();
            return p;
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
        /// Renders a high-burn living 4-color fused heterofire border around (x, y, w, h) with:
        /// 1. Flowing multi-pass 4-color neon heterofire border &amp; inner hot bevel
        /// 2. Soft organic flickering flame tongues hugging all four edges &amp; corners
        /// 3. Rich multi-layer flowing sparks, rising multi-size embers &amp; flame wisps
        /// 4. Optional shimmering underside reflection (Conveyor)
        /// </summary>
        public static void DrawLivingHeterofireBorder(
            DrawingContext dc,
            double x, double y, double w, double h, double cornerR,
            double elapsed, double intensity, bool reducedMotion,
            bool includeBottomReflection, double topCenterClearHalfW,
            double flameScale, bool drawCornerEmblems)
        {
            if (w < 24.0 || h < 20.0 || intensity <= 0.01) return;

            double cr = Math.Max(4.0, Math.Min(cornerR, Math.Min(w, h) * 0.5));
            double phase = reducedMotion ? 0.12 : (elapsed * 0.15);
            double breath = reducedMotion ? 1.0 : (0.90 + 0.10 * Math.Sin(elapsed * 2.4));
            double k = Math.Max(0.15, Math.Min(1.4, intensity)) * breath;
            double fScale = Math.Max(0.65, Math.Min(1.6, flameScale));

            Rect rect = new Rect(x, y, w, h);

            // 1. Optional shimmering 4-color heterofire underside reflection (Conveyor)
            if (includeBottomReflection)
            {
                double refY = y + h + 4.5;
                RadialGradientBrush reflWide = new RadialGradientBrush
                {
                    Center = new MediaPoint(0.5, 0.25),
                    GradientOrigin = new MediaPoint(0.5, 0.15),
                    RadiusX = 0.52,
                    RadiusY = 0.85
                };
                reflWide.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.02, ClampByte(64.0 * k)), 0.00));
                reflWide.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.36, ClampByte(42.0 * k)), 0.45));
                reflWide.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.72, ClampByte(20.0 * k)), 0.78));
                reflWide.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, 16, 25, 38), 1.00));
                reflWide.Freeze();
                dc.DrawEllipse(reflWide, null, new MediaPoint(x + w * 0.5, refY + 4.0), w * 0.48, 12.5 * fScale);
            }

            // 2. Dynamic Flickering Flame Licks around ALL 4 edges (underneath core rim so rim reads razor-crisp!)
            if (!reducedMotion)
            {
                DrawPerimeterFlameLicks(dc, x, y, w, h, cr, elapsed, phase, k, topCenterClearHalfW, fScale);
            }

            // 3. Multi-pass 4-color flowing neon heterofire perimeter
            LinearGradientBrush gradOuter = BuildFlowingHeterofireBrush(phase, ClampByte(86.0 * k), 0.0, 0.12, 1.0, 0.88);
            LinearGradientBrush gradMid = BuildFlowingHeterofireBrush(phase + 0.08, ClampByte(178.0 * k), 0.0, 0.0, 1.0, 1.0);
            LinearGradientBrush gradCore = BuildFlowingHeterofireBrush(phase + 0.16, ClampByte(244.0 * k), 1.0, 0.0, 0.0, 1.0);

            dc.DrawRoundedRectangle(null, MakePen(gradOuter, 7.6 * fScale), rect, cr, cr);
            dc.DrawRoundedRectangle(null, MakePen(gradMid, 3.6 * fScale), rect, cr, cr);
            dc.DrawRoundedRectangle(null, MakePen(gradCore, 1.55 * Math.Min(1.25, fScale)), rect, cr, cr);

            // Hot white-gold incandescent highlight sweep along top & corner arcs
            LinearGradientBrush hotBevel = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0.0, 0.0),
                EndPoint = new MediaPoint(1.0, 1.0)
            };
            double sweepA = 0.5 + 0.42 * Math.Sin(elapsed * 1.15);
            hotBevel.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(62.0 * k), 188, 255, 248), 0.00));
            hotBevel.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(168.0 * k), 255, 248, 224), Math.Max(0.08, Math.Min(0.92, sweepA))));
            hotBevel.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(58.0 * k), 255, 186, 232), 1.00));
            hotBevel.Freeze();
            Rect innerRect = new Rect(x + 1.8, y + 1.8, Math.Max(4.0, w - 3.6), Math.Max(4.0, h - 3.6));
            dc.DrawRoundedRectangle(null, MakePen(hotBevel, 0.85), innerRect, Math.Max(2.0, cr - 1.6), Math.Max(2.0, cr - 1.6));

            // 4. Optional delicate 3-petal heterofire corner flame buds seated cleanly on outer top corners (zero title text overlap!)
            if (drawCornerEmblems)
            {
                DrawMiniCornerLotusEmblem(dc, x + Math.Min(cr, 14.0) * 0.45, y - 2.2, 6.8 * fScale, phase + 0.02, k);
                DrawMiniCornerLotusEmblem(dc, x + w - Math.Min(cr, 14.0) * 0.45, y - 2.2, 6.8 * fScale, phase + 0.54, k);
            }

            // 5. Rich multi-layer flowing rim sparks + rising heterofire embers + corner wisps
            if (!reducedMotion)
            {
                DrawPerimeterHeterofireParticles(dc, x, y, w, h, cr, elapsed, phase, k, topCenterClearHalfW, fScale);
            }
        }

        private static LinearGradientBrush BuildFlowingHeterofireBrush(double phase, byte alpha, double x0, double y0, double x1, double y1)
        {
            LinearGradientBrush br = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(x0, y0),
                EndPoint = new MediaPoint(x1, y1)
            };
            br.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.00, alpha), 0.00));
            br.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.22, alpha), 0.24));
            br.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.46, alpha), 0.50));
            br.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.70, alpha), 0.76));
            br.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.92, alpha), 1.00));
            br.Freeze();
            return br;
        }

        private static void DrawPerimeterFlameLicks(
            DrawingContext dc,
            double x, double y, double w, double h, double cr,
            double elapsed, double phase, double k,
            double topCenterClearHalfW, double fScale)
        {
            double perim = 2.0 * (w + h);
            int tongueCount = Math.Max(22, Math.Min(64, (int)(perim / 24.0)));
            double centerX = x + w * 0.5;

            for (int i = 0; i < tongueCount; i++)
            {
                double baseU = (i + 0.5) / tongueCount;
                double driftU = Frac(baseU + 0.012 * Math.Sin(elapsed * 0.65 + i * 1.3));
                double px, py, nx, ny;
                SampleRoundedRectPoint(x, y, w, h, cr, driftU, out px, out py, out nx, out ny);

                // Leave a tidy breathing gap directly beneath Conveyor's center lotus crown so crown & edge flames complement
                if (topCenterClearHalfW > 1.0 && ny < -0.7 && Math.Abs(px - centerX) < topCenterClearHalfW)
                {
                    continue;
                }

                double h1 = Hash01(i, 17);
                double h2 = Hash01(i, 43);
                double flicker = 0.56
                    + 0.28 * Math.Sin(elapsed * (3.1 + h1 * 2.8) + i * 2.13)
                    + 0.16 * Math.Sin(elapsed * (5.9 + h2 * 3.4) - i * 1.47);
                if (flicker < 0.20) continue;

                // Flames naturally rise upward even along side/bottom edges, blended with outward normal!
                double dirX = nx * 0.62 + 0.28 * Math.Sin(elapsed * (2.6 + h2 * 2.0) + i * 1.7);
                double dirY = (ny < 0.35) ? (ny * 0.58 - 0.68) : (ny * 0.52 - 0.28);
                double dLen = Math.Sqrt(dirX * dirX + dirY * dirY);
                if (dLen > 0.001) { dirX /= dLen; dirY /= dLen; }

                double isBottom = (ny > 0.65) ? 0.72 : 1.0;
                double flameLen = (7.2 + 9.2 * h1) * flicker * fScale * isBottom;
                double halfW = (3.4 + 3.0 * h2) * fScale * (0.74 + 0.26 * flicker);
                double sway = Math.Sin(elapsed * (4.2 + h1 * 2.4) + i * 2.7) * (2.6 * fScale);

                double q = phase + driftU * 1.65 + h2 * 0.12;
                // Outer translucent heterofire flame veil + inner brighter incandescent flame tongue
                MediaColor cVeilBase = BtthPalette.SampleHeterofireColor(q, ClampByte(115.0 * k * flicker));
                MediaColor cVeilMid = BtthPalette.SampleHeterofireColor(q + 0.12, ClampByte(74.0 * k * flicker));
                MediaColor cTip = BtthPalette.SampleHeterofireColor(q + 0.22, 0);
                DrawFlameTongue(dc, px, py, dirX, dirY, flameLen * 1.24, halfW * 1.38, sway * 1.15, cVeilBase, cVeilMid, cTip);

                MediaColor cCore = MediaColor.FromArgb(ClampByte(182.0 * k * flicker), 255, 248, 214);
                MediaColor cMid = BtthPalette.SampleHeterofireColor(q + 0.04, ClampByte(142.0 * k * flicker));
                DrawFlameTongue(dc, px, py, dirX, dirY, flameLen * 0.86, halfW * 0.78, sway * 0.85, cCore, cMid, cTip);
            }
        }

        private static void DrawFlameTongue(
            DrawingContext dc,
            double bx, double by, double dx, double dy,
            double len, double halfW, double sway,
            MediaColor core, MediaColor mid, MediaColor tip)
        {
            double tx = -dy;
            double ty = dx;

            MediaPoint pBaseL = new MediaPoint(bx - tx * halfW, by - ty * halfW);
            MediaPoint pBaseR = new MediaPoint(bx + tx * halfW, by + ty * halfW);
            MediaPoint pCtrlL = new MediaPoint(bx + dx * (len * 0.44) - tx * (halfW * 0.72) + tx * sway * 0.35,
                                               by + dy * (len * 0.44) - ty * (halfW * 0.72) + ty * sway * 0.35);
            MediaPoint pCtrlR = new MediaPoint(bx + dx * (len * 0.44) + tx * (halfW * 0.72) + tx * sway * 0.35,
                                               by + dy * (len * 0.44) + ty * (halfW * 0.72) + ty * sway * 0.35);
            MediaPoint pTip = new MediaPoint(bx + dx * len + tx * sway, by + dy * len + ty * sway);

            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                ctx.BeginFigure(pBaseL, true, true);
                ctx.QuadraticBezierTo(pCtrlL, pTip, true, false);
                ctx.QuadraticBezierTo(pCtrlR, pBaseR, true, false);
            }
            sg.Freeze();

            LinearGradientBrush br = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = new MediaPoint(bx, by),
                EndPoint = pTip
            };
            br.GradientStops.Add(new GradientStop(core, 0.00));
            br.GradientStops.Add(new GradientStop(mid, 0.46));
            br.GradientStops.Add(new GradientStop(tip, 1.00));
            br.Freeze();

            dc.DrawGeometry(br, null, sg);
        }

        private static void DrawPerimeterHeterofireParticles(
            DrawingContext dc,
            double x, double y, double w, double h, double cr,
            double elapsed, double phase, double k,
            double topCenterClearHalfW, double fScale)
        {
            double perim = 2.0 * (w + h);
            double centerX = x + w * 0.5;

            // Layer A: Counter-flowing luminous perimeter sparks hugging the flame rim
            int rimCount = Math.Max(20, Math.Min(46, (int)(perim / 34.0)));
            for (int i = 0; i < rimCount; i++)
            {
                double dir = (i % 2 == 0) ? 1.0 : -1.0;
                double spd = 0.042 + 0.036 * Hash01(i, 7);
                double u = Frac(Hash01(i, 11) + dir * elapsed * spd);
                double px, py, nx, ny;
                SampleRoundedRectPoint(x, y, w, h, cr, u, out px, out py, out nx, out ny);

                double tw = 0.45 + 0.55 * Math.Sin(elapsed * 5.2 + i * 2.3);
                double rad = (1.05 + 1.05 * Hash01(i, 19)) * Math.Min(1.25, fScale);
                MediaColor col = BtthPalette.SampleHeterofireColor(phase + u * 1.4, ClampByte(235.0 * k * tw));

                // Soft glow halo on brighter rim sparks
                if (i % 3 == 0)
                {
                    RadialGradientBrush halo = new RadialGradientBrush(
                        MediaColor.FromArgb(ClampByte(120.0 * k * tw), col.R, col.G, col.B),
                        MediaColor.FromArgb(0, col.R, col.G, col.B));
                    halo.Freeze();
                    dc.DrawEllipse(halo, null, new MediaPoint(px, py), rad * 3.1, rad * 3.1);
                }
                dc.DrawEllipse(MakeBrush(col.A, col.R, col.G, col.B), null, new MediaPoint(px, py), rad, rad);
                dc.DrawEllipse(MakeBrush(ClampByte(220.0 * k * tw), 255, 252, 238), null, new MediaPoint(px, py), rad * 0.45, rad * 0.45);
            }

            // Layer B: Multi-size rising heterofire embers drifting upward from edges & corners
            int emberCount = Math.Max(28, Math.Min(68, (int)(perim / 22.0)));
            for (int i = 0; i < emberCount; i++)
            {
                double lifeSpeed = 0.34 + 0.42 * Hash01(i, 101);
                double life = Frac(Hash01(i, 103) + elapsed * lifeSpeed);
                double spawnU = Hash01(i, 107);
                double px, py, nx, ny;
                SampleRoundedRectPoint(x, y, w, h, cr, spawnU, out px, out py, out nx, out ny);

                if (topCenterClearHalfW > 1.0 && ny < -0.7 && Math.Abs(px - centerX) < topCenterClearHalfW * 0.7)
                {
                    continue;
                }

                double fade = Math.Sin(Math.PI * life);
                double riseDist = (10.0 + 18.0 * Hash01(i, 109)) * fScale * life;
                double outPush = (2.5 + 7.5 * Hash01(i, 113)) * fScale * life;
                double curlX = Math.Sin(life * 5.2 + i * 1.9 + elapsed * 1.8) * (4.2 * fScale);

                double ex = px + nx * outPush + curlX;
                double ey = py + ny * (outPush * 0.42) - riseDist;

                double sz = (0.95 + 1.85 * Hash01(i, 127)) * (0.45 + 0.55 * (1.0 - life)) * Math.Min(1.3, fScale);
                double q = phase + spawnU * 1.3 + life * 0.25;
                MediaColor ec = BtthPalette.SampleHeterofireColor(q, ClampByte(235.0 * k * fade));

                if (sz >= 1.65)
                {
                    RadialGradientBrush glow = new RadialGradientBrush(
                        MediaColor.FromArgb(ClampByte(126.0 * k * fade), ec.R, ec.G, ec.B),
                        MediaColor.FromArgb(0, ec.R, ec.G, ec.B));
                    glow.Freeze();
                    dc.DrawEllipse(glow, null, new MediaPoint(ex, ey), sz * 2.9, sz * 2.9);
                }

                // Subtle ember teardrop / trailing spark streak for fast embers
                if (i % 4 == 0 && fade > 0.28)
                {
                    double tailX = ex - curlX * 0.16;
                    double tailY = ey + (3.2 + 2.8 * Hash01(i, 131)) * fScale;
                    dc.DrawLine(MakePen(MakeBrush(ClampByte(150.0 * k * fade), ec.R, ec.G, ec.B), Math.Max(0.7, sz * 0.68)),
                        new MediaPoint(tailX, tailY), new MediaPoint(ex, ey));
                }

                dc.DrawEllipse(MakeBrush(ec.A, ec.R, ec.G, ec.B), null, new MediaPoint(ex, ey), sz, sz);
                if (sz >= 1.35)
                {
                    dc.DrawEllipse(MakeBrush(ClampByte(215.0 * k * fade), 255, 250, 232), null, new MediaPoint(ex, ey), sz * 0.42, sz * 0.42);
                }
            }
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
