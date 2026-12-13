using System;
using System.Windows;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using MediaPen = System.Windows.Media.Pen;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    internal static partial class StarryThemeRenderer
    {
        // ==================== INNER GLASS BORDER OVERLAY (SHARP DOUBLE BEVEL) ====================

        public static DrawingImage BuildInnerStarryBorderDrawing(double w, double h, double cornerRadius, bool isDay, bool isBox)
        {
            if (w < 24 || h < 20) return null;
            DrawingGroup dg = new DrawingGroup();
            using (DrawingContext dc = dg.Open())
            {
                if (isDay)
                {
                    // Triple-tier precision Baroque astrolabe inner frame with engraved astronomical scale ticks!
                    double notch = isBox ? 14.0 : Math.Max(9.0, Math.Min(15.0, h * 0.20));
                    Geometry outer = CreateAstrolabeFrameGeometry(0.8, 0.8, w - 1.6, h - 1.6, notch);
                    Geometry groove = CreateAstrolabeFrameGeometry(2.7, 2.7, Math.Max(4.0, w - 5.4), Math.Max(4.0, h - 5.4), Math.Max(3.0, notch - 1.2));
                    Geometry inner = CreateAstrolabeFrameGeometry(5.0, 5.0, Math.Max(4.0, w - 10.0), Math.Max(4.0, h - 10.0), Math.Max(3.0, notch - 2.6));

                    // Top & bottom subtle warm metallic sheen gradients for luxury depth
                    LinearGradientBrush topSheen = new LinearGradientBrush(
                        MediaColor.FromArgb(42, 255, 236, 186),
                        MediaColor.FromArgb(0, 255, 224, 156), 90);
                    topSheen.Freeze();
                    dc.DrawGeometry(topSheen, null, CreateAstrolabeFrameGeometry(1.0, 1.0, w - 2.0, Math.Min(h * 0.44, 34.0), Math.Min(notch, 10.0)));

                    LinearGradientBrush botSheen = new LinearGradientBrush(
                        MediaColor.FromArgb(0, 255, 214, 132),
                        MediaColor.FromArgb(26, 255, 214, 132), 90);
                    botSheen.Freeze();
                    dc.DrawRectangle(botSheen, null, new Rect(notch, Math.Max(1.0, h - 18.0), Math.Max(2.0, w - notch * 2.0), 17.0));

                    LinearGradientBrush outerBr = new LinearGradientBrush
                    {
                        StartPoint = new MediaPoint(0, 0),
                        EndPoint = new MediaPoint(1, 1)
                    };
                    outerBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(250, 255, 244, 206), 0.00));
                    outerBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(222, 194, 148, 76), 0.30));
                    outerBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(252, 255, 248, 226), 0.56));
                    outerBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(218, 180, 136, 66), 0.82));
                    outerBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(248, 255, 238, 186), 1.00));
                    outerBr.Freeze();

                    dc.DrawGeometry(null, MakePen(outerBr, 1.6, true), outer);
                    dc.DrawGeometry(null, MakePen(MakeBrush(135, 62, 42, 16), 1.25, true), groove);
                    dc.DrawGeometry(null, MakePen(MakeBrush(132, 255, 236, 182), 0.82, true), inner);

                    // Fine etched watchmaker astronomical degree ticks inside the top & bottom straight rails
                    double txStart = notch + 14.0;
                    double txEnd = w - notch - 14.0;
                    if (txEnd > txStart + 40.0)
                    {
                        double step = 9.0;
                        int idx = 0;
                        MediaPen minorTick = MakePen(MakeBrush(54, 255, 228, 160), 0.55, false);
                        MediaPen majorTick = MakePen(MakeBrush(112, 255, 240, 192), 0.78, false);
                        for (double tx = txStart; tx <= txEnd; tx += step)
                        {
                            // Leave clean breathing gap around top/bottom center compass crest
                            if (Math.Abs(tx - w * 0.5) < 20.0) { idx++; continue; }
                            bool major = (idx % 4 == 0);
                            double tl = major ? 4.2 : 2.1;
                            MediaPen tp = major ? majorTick : minorTick;
                            dc.DrawLine(tp, new MediaPoint(tx, 1.6), new MediaPoint(tx, 1.6 + tl));
                            dc.DrawLine(tp, new MediaPoint(tx, h - 1.6), new MediaPoint(tx, h - 1.6 - tl));
                            idx++;
                        }
                    }

                    // On tall FileBox/Popup: delicate vertical side graduation ticks too
                    if (isBox && h > 160.0)
                    {
                        double tyStart = notch + 18.0;
                        double tyEnd = h - notch - 18.0;
                        MediaPen sMinor = MakePen(MakeBrush(46, 255, 228, 160), 0.55, false);
                        MediaPen sMajor = MakePen(MakeBrush(96, 255, 240, 192), 0.75, false);
                        int syIdx = 0;
                        for (double ty = tyStart; ty <= tyEnd; ty += 11.0)
                        {
                            if (Math.Abs(ty - h * 0.5) < 20.0) { syIdx++; continue; }
                            bool maj = (syIdx % 4 == 0);
                            double tl = maj ? 3.8 : 1.9;
                            dc.DrawLine(maj ? sMajor : sMinor, new MediaPoint(1.6, ty), new MediaPoint(1.6 + tl, ty));
                            dc.DrawLine(maj ? sMajor : sMinor, new MediaPoint(w - 1.6, ty), new MediaPoint(w - 1.6 - tl, ty));
                            syIdx++;
                        }
                    }

                    // Delicate inner corner diamond pins accenting the 4 concave notches
                    double pinOff = notch + 2.5;
                    MediaColor pFill = MediaColor.FromArgb(215, 255, 246, 212);
                    MediaColor pRim = MediaColor.FromArgb(165, 212, 166, 82);
                    DrawDiamondStud(dc, pinOff, 5.0, 2.2, 1.5, pFill, pRim);
                    DrawDiamondStud(dc, w - pinOff, 5.0, 2.2, 1.5, pFill, pRim);
                    DrawDiamondStud(dc, pinOff, h - 5.0, 2.2, 1.5, pFill, pRim);
                    DrawDiamondStud(dc, w - pinOff, h - 5.0, 2.2, 1.5, pFill, pRim);

                    // Subtle side-rail gold micro accent caps (conveyor left & right vertical faces)
                    if (!isBox && h >= 52.0)
                    {
                        DrawDiamondStud(dc, 5.0, h * 0.5, 1.6, 3.2, pFill, pRim);
                        DrawDiamondStud(dc, w - 5.0, h * 0.5, 1.6, 3.2, pFill, pRim);
                    }
                }
                else
                {
                    double r = isBox ? 14.0 : Math.Max(14.0, Math.Min(cornerRadius, h * 0.5));
                    Rect ro = new Rect(0.8, 0.8, w - 1.6, h - 1.6);
                    Rect ri = new Rect(3.4, 3.4, Math.Max(4.0, w - 6.8), Math.Max(4.0, h - 6.8));

                    // Luminous lilac-violet inner rim bloom + double crystalline hairline
                    dc.DrawRoundedRectangle(null, MakePen(MakeBrush(78, 198, 132, 255), 4.4, true), ro, r, r);
                    LinearGradientBrush neon = new LinearGradientBrush(
                        MediaColor.FromArgb(248, 255, 248, 255),
                        MediaColor.FromArgb(222, 198, 140, 255), 35);
                    neon.Freeze();
                    dc.DrawRoundedRectangle(null, MakePen(neon, 1.45, true), ro, r, r);
                    dc.DrawRoundedRectangle(null, MakePen(MakeBrush(100, 242, 212, 255), 0.78, true), ri, Math.Max(2.0, r - 2.6), Math.Max(2.0, r - 2.6));
                }
            }
            dg.Freeze();
            DrawingImage di = new DrawingImage(dg);
            di.Freeze();
            return di;
        }

        // ==================== SIGNATURE SPECIAL HOVER GLOW FRAME ====================

        public static DrawingImage GetStarryHoverDrawing(double w, double h, bool isDay, bool isFolder)
        {
            int iw = Math.Max(24, (int)Math.Round(w));
            int ih = Math.Max(24, (int)Math.Round(h));
            string key = string.Format("{0}|{1}|{2}|{3}", iw, ih, isDay ? "D" : "N", isFolder ? "F" : "A");
            DrawingImage cached;
            if (_staticHoverCache.TryGetValue(key, out cached)) return cached;

            DrawingGroup dg = new DrawingGroup();
            using (DrawingContext dc = dg.Open())
            {
                DrawStarryHoverEffect(dc, 0, 0, iw, ih, isDay, isFolder, 0.0);
            }
            dg.Freeze();
            DrawingImage di = new DrawingImage(dg);
            di.Freeze();
            if (_staticHoverCache.Count > 48) _staticHoverCache.Clear();
            _staticHoverCache[key] = di;
            return di;
        }

        public static void DrawStarryHoverEffect(
            DrawingContext dc, double x, double y, double w, double h, bool isDay, bool isFolder, double phaseRad)
        {
            double cr = Math.Max(9.0, Math.Min(13.0, Math.Min(w, h) * 0.22));
            Rect r = new Rect(x, y, w, h);
            double pulse = 0.88 + 0.12 * Math.Sin(phaseRad * 3.0);

            if (isDay)
            {
                // ---- DAY HOVER: Obsidian Gold double frame + 4 crisp white-gold L-brackets + orbital dust + bottom starburst (Image 1!) ----
                RadialGradientBrush backGlow = new RadialGradientBrush
                {
                    Center = new MediaPoint(0.5, 0.56),
                    GradientOrigin = new MediaPoint(0.5, 0.72),
                    RadiusX = 0.78,
                    RadiusY = 0.78
                };
                backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(118, 255, 212, 122), 0.0));
                backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(46, 212, 158, 66), 0.62));
                backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(18, 120, 86, 36), 1.0));
                backGlow.Freeze();
                dc.DrawRoundedRectangle(backGlow, null, r, cr, cr);

                // Multi-pass warm champagne-gold glowing frame
                dc.DrawRoundedRectangle(null, MakePen(MakeBrush(62, 255, 206, 108), 5.6, true), r, cr, cr);
                dc.DrawRoundedRectangle(null, MakePen(MakeBrush(135, 255, 224, 146), 2.8, true), r, cr, cr);

                LinearGradientBrush rimGrad = new LinearGradientBrush(
                    MediaColor.FromArgb(250, 255, 246, 212),
                    MediaColor.FromArgb(230, 220, 174, 88), 45);
                rimGrad.Freeze();
                dc.DrawRoundedRectangle(null, MakePen(rimGrad, 1.35, true), r, cr, cr);

                // Recessed inner fine metallic ring
                Rect rIn = new Rect(x + 2.8, y + 2.8, Math.Max(4.0, w - 5.6), Math.Max(4.0, h - 5.6));
                double crIn = Math.Max(6.0, cr - 2.6);
                dc.DrawRoundedRectangle(null, MakePen(MakeBrush(120, 255, 236, 184), 0.7, true), rIn, crIn, crIn);

                // 4 signature razor-sharp white-gold inner corner L-bracket accents (Image 1 VS Code close-up!)
                double ins = Math.Max(4.0, Math.Min(7.0, Math.Min(w, h) * 0.055));
                double arm = Math.Max(9.0, Math.Min(22.0, Math.Min(w, h) * 0.18));
                double br = Math.Max(4.0, cr - ins);
                MediaPen bracketPen = MakePen(MakeBrush(244, 255, 251, 234), Math.Max(1.25, Math.Min(2.2, Math.Min(w, h) * 0.018)), true);
                DrawCornerBracket(dc, x + ins, y + ins, arm, br, 1, 1, bracketPen);
                DrawCornerBracket(dc, x + w - ins, y + ins, arm, br, -1, 1, bracketPen);
                DrawCornerBracket(dc, x + ins, y + h - ins, arm, br, 1, -1, bracketPen);
                DrawCornerBracket(dc, x + w - ins, y + h - ins, arm, br, -1, -1, bracketPen);

                // Twin sweeping golden orbital ellipses + tiny planet beads + gold dust at bottom edge
                double cx = x + w * 0.5;
                double by = y + h + 0.5;
                double orbRy = Math.Max(5.2, Math.Min(11.0, h * 0.075));
                dc.DrawEllipse(null, MakePen(MakeBrush(145, 255, 222, 142), 0.85, true), new MediaPoint(cx, by), w * 0.56, orbRy);
                dc.DrawEllipse(null, MakePen(MakeBrush(92, 255, 206, 118), 0.65, true), new MediaPoint(cx, by + 1.2), w * 0.68, orbRy * 1.38);

                double o1 = phaseRad * 1.15 + 0.35;
                double o2 = -phaseRad * 0.85 + 2.55;
                double beadBase = Math.Max(1.9, Math.Min(3.4, Math.Min(w, h) * 0.025));
                DrawGoldOrb(dc, cx + Math.Cos(o1) * (w * 0.52), by + Math.Sin(o1) * (orbRy * 0.92), beadBase, 0.78);
                DrawGoldOrb(dc, cx + Math.Cos(o2) * (w * 0.62), by + 1.2 + Math.Sin(o2) * (orbRy * 1.22), beadBase * 0.76, 0.62);

                // Glittering fine gold dust speckles under the frame
                for (int d = 0; d < 16; d++)
                {
                    double dt = (d - 7.5) / 7.5;
                    double dx = cx + dt * (w * 0.60);
                    double dy = by - 2.0 + Math.Sin(d * 2.4 + phaseRad) * (orbRy * 0.92) + (1.0 - Math.Abs(dt)) * 1.5;
                    byte da = ClampByte((1.0 - Math.Abs(dt) * 0.62) * 212.0);
                    double dr = (d % 3 == 0) ? 1.2 : 0.75;
                    dc.DrawEllipse(MakeBrush(da, 255, 238, 186), null, new MediaPoint(dx, dy), dr, dr);
                }

                // Bottom-center blazing golden 4-point faceted starburst (+ micro diagonal spikes!)
                double srBase = Math.Max(8.6, Math.Min(21.0, Math.Min(w, h) * (isFolder ? 0.115 : 0.145)));
                double sr = srBase * pulse;
                DrawFourPointStar(dc, cx, by - 0.5, sr * 0.50, sr * 0.50, 0.25,
                    MediaColor.FromArgb(215, 255, 246, 208), MediaColor.FromArgb(175, 255, 198, 92), 45, false);
                DrawFourPointStar(dc, cx, by - 0.5, sr * 0.96, sr * 1.14, 0.22,
                    MediaColor.FromArgb(255, 255, 253, 242), MediaColor.FromArgb(242, 255, 206, 104), 0, true);
            }
            else
            {
                // ---- NIGHT HOVER: Amethyst-white double neon frame + upward stardust wing arcs + bottom diamond star (Image 2!) ----
                RadialGradientBrush backGlow = new RadialGradientBrush
                {
                    Center = new MediaPoint(0.5, 0.54),
                    GradientOrigin = new MediaPoint(0.5, 0.66),
                    RadiusX = 0.80,
                    RadiusY = 0.80
                };
                if (isFolder)
                {
                    backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(132, 238, 138, 255), 0.0));
                    backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(62, 166, 92, 246), 0.60));
                    backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(22, 92, 46, 178), 1.0));
                }
                else
                {
                    backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(118, 204, 136, 255), 0.0));
                    backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(52, 146, 82, 240), 0.60));
                    backGlow.GradientStops.Add(new GradientStop(MediaColor.FromArgb(18, 86, 42, 166), 1.0));
                }
                backGlow.Freeze();
                dc.DrawRoundedRectangle(backGlow, null, r, cr, cr);

                // Multi-pass luminous lilac-white neon border
                dc.DrawRoundedRectangle(null, MakePen(MakeBrush(68, 186, 108, 255), 6.2, true), r, cr, cr);
                dc.DrawRoundedRectangle(null, MakePen(MakeBrush(142, 224, 172, 255), 2.9, true), r, cr, cr);

                LinearGradientBrush rimGrad = new LinearGradientBrush
                {
                    StartPoint = new MediaPoint(0.0, 0.0),
                    EndPoint = new MediaPoint(1.0, 1.0)
                };
                rimGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(252, 255, 250, 255), 0.00));
                rimGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(215, 206, 146, 255), 0.35));
                rimGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(250, 255, 232, 255), 0.70));
                rimGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(255, 255, 252, 255), 1.00));
                rimGrad.Freeze();
                dc.DrawRoundedRectangle(null, MakePen(rimGrad, 1.45, true), r, cr, cr);

                // Subtle inner crystal bevel
                Rect rIn = new Rect(x + 2.4, y + 2.4, Math.Max(4.0, w - 4.8), Math.Max(4.0, h - 4.8));
                dc.DrawRoundedRectangle(null, MakePen(MakeBrush(110, 255, 240, 255), 0.7, true), rIn, Math.Max(6.0, cr - 2.2), Math.Max(6.0, cr - 2.2));

                // Sweeping upward twin translucent stardust wing arcs hugging bottom edge (Image 2 close-up!)
                double cx = x + w * 0.5;
                double by = y + h + 0.5;
                StreamGeometry leftWing = new StreamGeometry();
                using (StreamGeometryContext ctx = leftWing.Open())
                {
                    ctx.BeginFigure(new MediaPoint(cx, by + 1.0), false, false);
                    ctx.QuadraticBezierTo(new MediaPoint(x + 2.0, by + 4.5), new MediaPoint(x - 7.0, y + h - 10.0), true, false);
                }
                leftWing.Freeze();
                StreamGeometry rightWing = new StreamGeometry();
                using (StreamGeometryContext ctx = rightWing.Open())
                {
                    ctx.BeginFigure(new MediaPoint(cx, by + 1.0), false, false);
                    ctx.QuadraticBezierTo(new MediaPoint(x + w - 2.0, by + 4.5), new MediaPoint(x + w + 7.0, y + h - 10.0), true, false);
                }
                rightWing.Freeze();
                MediaPen wingGlow = MakePen(MakeBrush(90, 220, 152, 255), 3.0, true);
                MediaPen wingCore = MakePen(MakeBrush(195, 255, 242, 255), 0.9, true);
                dc.DrawGeometry(null, wingGlow, leftWing);
                dc.DrawGeometry(null, wingCore, leftWing);
                dc.DrawGeometry(null, wingGlow, rightWing);
                dc.DrawGeometry(null, wingCore, rightWing);

                // Swirling lilac-pink micro-sparkles around bottom stardust wings
                for (int d = 0; d < 14; d++)
                {
                    double dt = (d - 6.5) / 6.5;
                    double dx = cx + dt * (w * 0.62);
                    double lift = dt * dt * 10.5;
                    double dy = by + 2.5 - lift + Math.Sin(d * 3.1 + phaseRad) * 3.2;
                    byte da = ClampByte((1.0 - Math.Abs(dt) * 0.55) * 215.0);
                    double dr = (d % 3 == 0) ? 1.15 : 0.72;
                    MediaColor sc = (d % 2 == 0) ? MediaColor.FromArgb(da, 255, 248, 255) : MediaColor.FromArgb(da, 242, 168, 255);
                    dc.DrawEllipse(MakeBrush(sc.A, sc.R, sc.G, sc.B), null, new MediaPoint(dx, dy), dr, dr);
                }

                // Bottom-center radiant faceted diamond 4-point star
                double srBase = Math.Max(8.6, Math.Min(22.0, Math.Min(w, h) * (isFolder ? 0.11 : 0.145)));
                double sr = srBase * pulse;
                DrawFourPointStar(dc, cx, by, sr * 0.78, sr * 1.18, 0.24,
                    MediaColor.FromArgb(255, 255, 252, 255), MediaColor.FromArgb(242, 208, 138, 255), 0, true);

                // Extra crisp top-right corner sparkle glint on hovered FileBox folder (matches "设计" in Image 2!)
                if (isFolder)
                {
                    double topS = Math.Max(4.8, Math.Min(9.0, Math.Min(w, h) * 0.055)) * pulse;
                    DrawFourPointStar(dc, x + w - 9.0, y + 8.0, topS * 0.80, topS * 1.08, 0.20,
                        MediaColor.FromArgb(255, 255, 252, 255), MediaColor.FromArgb(232, 248, 172, 255), 0, true);
                }
            }
        }

        private static void DrawCornerBracket(DrawingContext dc, double cx, double cy, double arm, double r, double sx, double sy, MediaPen pen)
        {
            double rr = Math.Min(r, arm * 0.85);
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                ctx.BeginFigure(new MediaPoint(cx + sx * arm, cy), false, false);
                ctx.LineTo(new MediaPoint(cx + sx * rr, cy), true, false);
                SweepDirection sweep = (sx * sy > 0) ? SweepDirection.Counterclockwise : SweepDirection.Clockwise;
                ctx.ArcTo(new MediaPoint(cx, cy + sy * rr), new System.Windows.Size(rr, rr), 0, false, sweep, true, false);
                ctx.LineTo(new MediaPoint(cx, cy + sy * arm), true, false);
            }
            sg.Freeze();
            dc.DrawGeometry(null, pen, sg);
        }
    }
}
