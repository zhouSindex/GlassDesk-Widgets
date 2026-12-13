using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using MediaPen = System.Windows.Media.Pen;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    internal static partial class StarryThemeRenderer
    {
        // ==================== FULL FRAME BORDER OVERLAYS (FOR OUTER DECOR WINDOW) ====================

        public static void DrawStarryFrameDecor(
            DrawingContext dc, double ox, double oy, double w, double h, double cornerRadius,
            bool isDay, double elapsed, double topScale, double clickBoost, bool isBox)
        {
            DrawStarryFrameDecor(dc, ox, oy, w, h, cornerRadius, isDay, elapsed, topScale, clickBoost, isBox, 1.0);
        }

        public static void DrawStarryFrameDecor(
            DrawingContext dc, double ox, double oy, double w, double h, double cornerRadius,
            bool isDay, double elapsed, double topScale, double clickBoost, bool isBox, double decorScale)
        {
            if (w < 40 || h < 28) return;
            double ds = Math.Max(0.60, Math.Min(1.50, decorScale));
            if (isDay)
            {
                DrawDayAstrolabeOuterDecor(dc, ox, oy, w, h, elapsed, topScale, clickBoost, isBox, ds);
            }
            else
            {
                DrawNightNebulaOuterDecor(dc, ox, oy, w, h, cornerRadius, elapsed, topScale, clickBoost, isBox, ds);
            }
        }

        private static void DrawDiamondStud(DrawingContext dc, double cx, double cy, double rx, double ry, MediaColor fillCol, MediaColor rimCol)
        {
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                ctx.BeginFigure(new MediaPoint(cx, cy - ry), true, true);
                ctx.LineTo(new MediaPoint(cx + rx, cy), true, false);
                ctx.LineTo(new MediaPoint(cx, cy + ry), true, false);
                ctx.LineTo(new MediaPoint(cx - rx, cy), true, false);
            }
            sg.Freeze();
            dc.DrawGeometry(MakeBrush(fillCol.A, fillCol.R, fillCol.G, fillCol.B),
                MakePen(MakeBrush(rimCol.A, rimCol.R, rimCol.G, rimCol.B), 0.65, true), sg);
        }

        private static void DrawCompassFinial(DrawingContext dc, double cx, double cy, bool horizontal, double scale, byte alpha)
        {
            MediaColor core = MediaColor.FromArgb(alpha, 255, 250, 230);
            MediaColor gold = MediaColor.FromArgb(ClampByte(alpha * 0.85), 240, 198, 114);
            double span = 18.0 * scale;
            MediaPen whisk = MakePen(MakeBrush(ClampByte(alpha * 0.72), 255, 228, 158), 0.85, true);
            if (horizontal)
            {
                dc.DrawLine(whisk, new MediaPoint(cx - span, cy), new MediaPoint(cx + span, cy));
                DrawDiamondStud(dc, cx, cy, 5.2 * scale, 2.7 * scale, core, gold);
                dc.DrawEllipse(MakeBrush(alpha, 255, 236, 178), null, new MediaPoint(cx - 9.2 * scale, cy), 1.35 * scale, 1.35 * scale);
                dc.DrawEllipse(MakeBrush(alpha, 255, 236, 178), null, new MediaPoint(cx + 9.2 * scale, cy), 1.35 * scale, 1.35 * scale);
                dc.DrawEllipse(MakeBrush(ClampByte(alpha * 0.75), 248, 212, 134), null, new MediaPoint(cx - 14.5 * scale, cy), 0.9 * scale, 0.9 * scale);
                dc.DrawEllipse(MakeBrush(ClampByte(alpha * 0.75), 248, 212, 134), null, new MediaPoint(cx + 14.5 * scale, cy), 0.9 * scale, 0.9 * scale);
            }
            else
            {
                dc.DrawLine(whisk, new MediaPoint(cx, cy - span), new MediaPoint(cx, cy + span));
                DrawDiamondStud(dc, cx, cy, 2.7 * scale, 5.2 * scale, core, gold);
                dc.DrawEllipse(MakeBrush(alpha, 255, 236, 178), null, new MediaPoint(cx, cy - 9.2 * scale), 1.35 * scale, 1.35 * scale);
                dc.DrawEllipse(MakeBrush(alpha, 255, 236, 178), null, new MediaPoint(cx, cy + 9.2 * scale), 1.35 * scale, 1.35 * scale);
            }
        }

        private static void DrawAstrolabeArcWithTicks(
            DrawingContext dc, double x0, double y0, double ctrlX, double ctrlY, double x1, double y1,
            int ticks, double tickDirY, double tickScale, double alphaScale)
        {
            StreamGeometry arcG = new StreamGeometry();
            using (StreamGeometryContext ctx = arcG.Open())
            {
                ctx.BeginFigure(new MediaPoint(x0, y0), false, false);
                ctx.QuadraticBezierTo(new MediaPoint(ctrlX, ctrlY), new MediaPoint(x1, y1), true, false);
            }
            arcG.Freeze();
            dc.DrawGeometry(null, MakePen(MakeBrush(ClampByte(55 * alphaScale), 255, 212, 120), 3.0, true), arcG);
            dc.DrawGeometry(null, MakePen(MakeBrush(ClampByte(165 * alphaScale), 248, 212, 134), 0.95, true), arcG);

            for (int i = 2; i < ticks; i++)
            {
                double t = (double)i / ticks;
                double omt = 1.0 - t;
                double px = omt * omt * x0 + 2 * omt * t * ctrlX + t * t * x1;
                double py = omt * omt * y0 + 2 * omt * t * ctrlY + t * t * y1;
                double tl = (i % 5 == 0) ? 5.6 : 2.7;
                double env = Math.Sin(t * Math.PI);
                byte ta = ClampByte(env * 168.0 * alphaScale);
                if (ta > 14)
                {
                    dc.DrawLine(MakePen(MakeBrush(ta, 252, 224, 154), (i % 5 == 0) ? 0.8 : 0.55, true),
                        new MediaPoint(px, py), new MediaPoint(px, py + tickDirY * tl * tickScale));
                }
            }
        }

        private static void DrawBokehOrb(DrawingContext dc, double cx, double cy, double r, byte a, byte cr, byte cg, byte cb)
        {
            if (a < 8 || r < 0.8) return;
            RadialGradientBrush rb = new RadialGradientBrush
            {
                Center = new MediaPoint(0.5, 0.5),
                GradientOrigin = new MediaPoint(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            rb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(a, 255, 252, 245), 0.0));
            rb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(a * 0.58), cr, cg, cb), 0.42));
            rb.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, cr, cg, cb), 1.0));
            rb.Freeze();
            dc.DrawEllipse(rb, null, new MediaPoint(cx, cy), r, r);
        }

        private static void DrawShootingStar(
            DrawingContext dc, double headX, double headY, double dxTail, double dyTail,
            double env, MediaColor tailCol, MediaColor headCol, double thickness)
        {
            if (env <= 0.02) return;
            LinearGradientBrush sb = new LinearGradientBrush(
                MediaColor.FromArgb(0, tailCol.R, tailCol.G, tailCol.B),
                MediaColor.FromArgb(ClampByte(205 * env), headCol.R, headCol.G, headCol.B),
                new MediaPoint(dxTail > 0 ? 1 : 0, dyTail > 0 ? 1 : 0),
                new MediaPoint(dxTail > 0 ? 0 : 1, dyTail > 0 ? 0 : 1));
            sb.Freeze();
            dc.DrawLine(MakePen(MakeBrush(ClampByte(55 * env), tailCol.R, tailCol.G, tailCol.B), thickness * 3.0, true),
                new MediaPoint(headX + dxTail * 0.65, headY + dyTail * 0.65), new MediaPoint(headX, headY));
            dc.DrawLine(MakePen(sb, thickness, true),
                new MediaPoint(headX + dxTail, headY + dyTail), new MediaPoint(headX, headY));
            // Trailing micro-spark droplets
            for (int k = 1; k <= 3; k++)
            {
                double tf = k * 0.24;
                double jx = Math.Sin(k * 5.1) * 2.2;
                double jy = Math.Cos(k * 4.3) * 2.2;
                dc.DrawEllipse(MakeBrush(ClampByte((150 - k * 36) * env), headCol.R, headCol.G, headCol.B), null,
                    new MediaPoint(headX + dxTail * tf + jx, headY + dyTail * tf + jy), 1.15 - k * 0.2, 1.15 - k * 0.2);
            }
            DrawBokehOrb(dc, headX, headY, thickness * 4.2, ClampByte(175 * env), tailCol.R, tailCol.G, tailCol.B);
            dc.DrawEllipse(MakeBrush(ClampByte(245 * env), 255, 253, 248), null, new MediaPoint(headX, headY), thickness * 1.15, thickness * 1.15);
        }

        private static void DrawDayAstrolabeOuterDecor(
            DrawingContext dc, double ox, double oy, double w, double h,
            double elapsed, double topScale, double clickBoost, bool isBox, double decorScale)
        {
            double notch = isBox ? 14.0 : Math.Max(9.0, Math.Min(15.0, h * 0.20));
            Geometry glowG = CreateAstrolabeFrameGeometry(ox - 2.4, oy - 2.4, w + 4.8, h + 4.8, notch + 1.5);
            Geometry outerG = CreateAstrolabeFrameGeometry(ox - 1.5, oy - 1.5, w + 3.0, h + 3.0, notch + 1.0);
            Geometry midG = CreateAstrolabeFrameGeometry(ox, oy, w, h, notch);

            // Multi-layered soft outer obsidian-gold halo around the astrolabe edge
            dc.DrawGeometry(null, MakePen(MakeBrush(38, 255, 206, 108), 8.5, true), glowG);
            dc.DrawGeometry(null, MakePen(MakeBrush(74, 255, 222, 140), 3.6, true), outerG);
            // Delicate recessed bronze filigree outer hairline
            dc.DrawGeometry(null, MakePen(MakeBrush(135, 198, 152, 78), 0.9, true), glowG);

            // Primary metallic champagne-gold perimeter sweep
            LinearGradientBrush goldRim = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0.0, 0.0),
                EndPoint = new MediaPoint(1.0, 1.0)
            };
            goldRim.GradientStops.Add(new GradientStop(MediaColor.FromArgb(248, 255, 244, 204), 0.00));
            goldRim.GradientStops.Add(new GradientStop(MediaColor.FromArgb(228, 194, 148, 72), 0.24));
            goldRim.GradientStops.Add(new GradientStop(MediaColor.FromArgb(255, 255, 250, 228), 0.48));
            goldRim.GradientStops.Add(new GradientStop(MediaColor.FromArgb(222, 182, 134, 62), 0.72));
            goldRim.GradientStops.Add(new GradientStop(MediaColor.FromArgb(248, 255, 238, 184), 1.00));
            goldRim.Freeze();
            dc.DrawGeometry(null, MakePen(goldRim, 1.65, true), midG);

            // Ornamental corner filigree: bright beads on all 8 notch vertices + nested diamond studs outside all 4 concave notches!
            double[] vx = new double[] { ox + notch, ox + w - notch, ox + notch, ox + w - notch, ox, ox + w, ox, ox + w };
            double[] vy = new double[] { oy, oy, oy + h, oy + h, oy + notch, oy + notch, oy + h - notch, oy + h - notch };
            for (int i = 0; i < 8; i++)
            {
                dc.DrawEllipse(MakeBrush(235, 255, 248, 218), null, new MediaPoint(vx[i], vy[i]), 1.65, 1.65);
            }
            double cOff = notch * 0.24;
            MediaColor studFill = MediaColor.FromArgb(240, 255, 246, 208);
            MediaColor studRim = MediaColor.FromArgb(220, 188, 138, 58);
            DrawDiamondStud(dc, ox + cOff, oy + cOff, 2.9, 2.9, studFill, studRim);
            DrawDiamondStud(dc, ox + w - cOff, oy + cOff, 2.9, 2.9, studFill, studRim);
            DrawDiamondStud(dc, ox + cOff, oy + h - cOff, 2.9, 2.9, studFill, studRim);
            DrawDiamondStud(dc, ox + w - cOff, oy + h - cOff, 2.9, 2.9, studFill, studRim);

            // Symmetrical mid-span filigree compass crests (top & bottom center; plus left & right on tall FileBox)
            if (w >= 180.0)
            {
                DrawCompassFinial(dc, ox + w * 0.5, oy - 1.2, true, isBox ? 1.05 : 1.15, 232);
                DrawCompassFinial(dc, ox + w * 0.5, oy + h + 1.2, true, isBox ? 1.0 : 1.05, 215);
            }
            if (isBox && h >= 200.0)
            {
                DrawCompassFinial(dc, ox - 1.2, oy + h * 0.5, false, 0.95, 212);
                DrawCompassFinial(dc, ox + w + 1.2, oy + h * 0.5, false, 0.95, 212);
            }

            // Moving metallic specular sheen gliding gently across the top rim like polished jewelry
            double topGlintT = (elapsed * 0.085 + 0.18) % 1.0;
            double gx = ox + notch + 18.0 + topGlintT * Math.Max(20.0, w - notch * 2.0 - 36.0);
            double gSpan = Math.Min(92.0, w * 0.16);
            LinearGradientBrush glintBr = CreateRibbonGradient(220, 255, 252, 236);
            dc.DrawLine(MakePen(glintBr, 2.1, true),
                new MediaPoint(Math.Max(ox + notch, gx - gSpan * 0.5), oy),
                new MediaPoint(Math.Min(ox + w - notch, gx + gSpan * 0.5), oy));

            if (!isBox)
            {
                double starScale = 0.78 + 0.24 * decorScale;
                double arcScale = topScale * Math.Min(1.25, 0.45 + 0.55 * decorScale);

                // Left sweeping golden astrolabe graduation arc (refined compact supporting arc)
                if (topScale > 0.05)
                {
                    double arcX0 = ox + 38.0;
                    double arcX1 = ox + Math.Min(w * 0.44, 285.0);
                    double arcCtrlX = (arcX0 + arcX1) * 0.46;
                    double leftPeak = Math.Min(oy - 10.0, 24.0 * arcScale);
                    double arcPeakY = oy - leftPeak;
                    DrawAstrolabeArcWithTicks(dc, arcX0, oy + 1.0, arcCtrlX, arcPeakY, arcX1, oy + 0.5, 24, -1.0, Math.Min(1.20, Math.Max(0.45, arcScale)), 1.0);

                    // Sliding gold planet bead + companion bead on left arc
                    double bt = 0.22 + 0.58 * (0.5 + 0.5 * Math.Sin(elapsed * 0.36));
                    double bomt = 1.0 - bt;
                    double bpx = bomt * bomt * arcX0 + 2 * bomt * bt * arcCtrlX + bt * bt * arcX1;
                    double bpy = bomt * bomt * (oy + 1.0) + 2 * bomt * bt * arcPeakY + bt * bt * (oy + 0.5);
                    DrawGoldOrb(dc, bpx, bpy, 3.1 * Math.Max(0.58, topScale) * starScale, 0.78);
                    DrawGoldOrb(dc, ox + Math.Min(w * 0.30, 196.0), oy - Math.Min(oy - 14.0, 12.0 * arcScale), 2.2 * Math.Max(0.58, topScale) * starScale, 0.58);
                }

                // Balancing right-side delicate astrolabe counter-arc + orbiting micro-bead + 4-point star
                if (topScale > 0.05 && w >= 440.0)
                {
                    double rx0 = ox + w - Math.Min(w * 0.34, 235.0);
                    double rx1 = ox + w - 26.0;
                    double rCtrlX = (rx0 + rx1) * 0.54;
                    double rightPeak = Math.Min(oy - 12.0, 17.5 * arcScale);
                    double rPeakY = oy - rightPeak;
                    DrawAstrolabeArcWithTicks(dc, rx0, oy + 0.5, rCtrlX, rPeakY, rx1, oy + 1.0, 16, -1.0, Math.Min(1.15, Math.Max(0.42, arcScale * 0.85)), 0.82);

                    double rbt = 0.25 + 0.55 * (0.5 + 0.5 * Math.Cos(elapsed * 0.31 + 1.2));
                    double romt = 1.0 - rbt;
                    double rbx = romt * romt * rx0 + 2 * romt * rbt * rCtrlX + rbt * rbt * rx1;
                    double rby = romt * romt * (oy + 0.5) + 2 * romt * rbt * rPeakY + rbt * rbt * (oy + 1.0);
                    DrawGoldOrb(dc, rbx, rby, 2.35 * Math.Max(0.55, topScale) * starScale, 0.65);

                    double rp = 0.70 + 0.30 * Math.Sin(elapsed * 2.1 + 0.8);
                    DrawFourPointStar(dc, ox + w - 54.0, oy - Math.Min(oy - 16.0, 10.5 * arcScale), 6.2 * rp * Math.Max(0.45, topScale) * starScale, 7.6 * rp * Math.Max(0.45, topScale) * starScale, 0.21,
                        MediaColor.FromArgb(245, 255, 252, 236), MediaColor.FromArgb(205, 255, 208, 112), 0, true);
                }

                // Bottom twin delicate interlaced golden orbital curves hugging the lower rim
                StreamGeometry bArc1 = new StreamGeometry();
                using (StreamGeometryContext ctx = bArc1.Open())
                {
                    ctx.BeginFigure(new MediaPoint(ox + notch + 18.0, oy + h + 0.5), false, false);
                    ctx.QuadraticBezierTo(new MediaPoint(ox + w * 0.35, oy + h + 11.5), new MediaPoint(ox + w * 0.74, oy + h + 0.5), true, false);
                }
                bArc1.Freeze();
                dc.DrawGeometry(null, MakePen(CreateRibbonGradient(115, 248, 208, 126), 0.9, true), bArc1);

                StreamGeometry bArc2 = new StreamGeometry();
                using (StreamGeometryContext ctx = bArc2.Open())
                {
                    ctx.BeginFigure(new MediaPoint(ox + w * 0.28, oy + h + 0.5), false, false);
                    ctx.QuadraticBezierTo(new MediaPoint(ox + w * 0.68, oy + h + 9.5), new MediaPoint(ox + w - notch - 14.0, oy + h + 0.5), true, false);
                }
                bArc2.Freeze();
                dc.DrawGeometry(null, MakePen(CreateRibbonGradient(95, 255, 232, 168), 0.75, true), bArc2);

                // Animated primary golden comet tail gliding along bottom edge + micro-spark trail!
                double cometT = (elapsed * 0.11 + 0.68) % 1.0;
                double headX = ox + notch + 24.0 + cometT * Math.Max(40.0, w - notch * 2.0 - 48.0);
                double headY = oy + h + 1.0;
                double tailLen = Math.Min(235.0, w * 0.36);
                double tailX = Math.Max(ox + notch, headX - tailLen);
                LinearGradientBrush tailBr = new LinearGradientBrush(
                    MediaColor.FromArgb(0, 255, 210, 110),
                    MediaColor.FromArgb(245, 255, 248, 214),
                    new MediaPoint(0, 0.5), new MediaPoint(1, 0.5));
                tailBr.Freeze();
                dc.DrawLine(MakePen(MakeBrush(65, 255, 206, 104), 5.2, true),
                    new MediaPoint(tailX + (headX - tailX) * 0.45, headY + 1.6), new MediaPoint(headX, headY));
                dc.DrawLine(MakePen(tailBr, 2.3, true), new MediaPoint(tailX, headY + 2.4), new MediaPoint(headX, headY));
                for (int sp = 0; sp < 9; sp++)
                {
                    double st = (sp + 0.5) / 9.0;
                    double sx = headX - st * (headX - tailX) * 0.88;
                    double sy = headY + st * 2.4 + Math.Sin(elapsed * 4.5 + sp * 2.3) * 4.8;
                    byte sa = ClampByte((1.0 - st) * 205.0);
                    dc.DrawEllipse(MakeBrush(sa, 255, 240, 188), null, new MediaPoint(sx, sy), (sp % 3 == 0) ? 1.3 : 0.8, (sp % 3 == 0) ? 1.3 : 0.8);
                }
                DrawBokehOrb(dc, headX, headY, 16.0, 178, 255, 218, 128);
                dc.DrawEllipse(MakeBrush(252, 255, 253, 238), null, new MediaPoint(headX, headY), 3.6, 2.1);

                // Floating golden star motes & subtle bokeh around outer conveyor perimeter (rich atmospheric depth!)
                for (int i = 0; i < 14; i++)
                {
                    double frac = (i + 0.45) / 14.0;
                    bool topSide = (i % 2 == 0);
                    double fx = ox + 16.0 + frac * Math.Max(20.0, w - 32.0) + Math.Sin(elapsed * 0.45 + i * 1.9) * 6.0;
                    double fy = topSide
                        ? (oy - (6.0 + (i % 4) * 5.2) * topScale + Math.Cos(elapsed * 0.8 + i) * 2.5)
                        : (oy + h + 5.0 + (i % 3) * 4.8 + Math.Sin(elapsed * 0.75 + i) * 2.2);
                    double tw = 0.42 + 0.58 * Math.Sin(elapsed * (1.7 + (i % 4) * 0.4) + i * 1.43);
                    if (i == 3 || i == 8 || i == 11)
                    {
                        double sr = (i == 8 ? 7.6 : 5.8) * tw * starScale * (topSide ? Math.Max(0.45, topScale) : 1.0);
                        DrawFourPointStar(dc, fx, fy, sr * 0.82, sr, 0.22,
                            MediaColor.FromArgb(ClampByte(235 * tw), 255, 251, 234),
                            MediaColor.FromArgb(ClampByte(185 * tw), 255, 206, 110), 0, i == 8);
                    }
                    else if (i % 5 == 0)
                    {
                        DrawBokehOrb(dc, fx, fy, (4.8 + (i % 2) * 2.0) * starScale, ClampByte(115 * tw), 255, 214, 130);
                    }
                    else
                    {
                        byte da = ClampByte(185 * tw);
                        MediaColor mc = (i % 4 == 1) ? MediaColor.FromArgb(da, 245, 190, 146)
                            : ((i % 6 == 2) ? MediaColor.FromArgb(da, 224, 236, 255) : MediaColor.FromArgb(da, 255, 236, 178));
                        double mr = ((i % 3 == 0) ? 1.55 : 1.05) * starScale;
                        dc.DrawEllipse(MakeBrush(mc.A, mc.R, mc.G, mc.B), null, new MediaPoint(fx, fy), mr, mr);
                    }
                }

                // Hero 3D Rotating Gold Armillary Sphere (~1.4x hero emphasis; compact supporting rim!)
                if (topScale > 0.05)
                {
                    double armScale = Math.Max(0.38, topScale) * decorScale;
                    double armR = Math.Min(60.0, 38.0 * armScale);
                    double armX = ox + 46.0;
                    double armY = oy - armR * 0.40;
                    DrawGoldArmillarySphere(dc, armX, armY, armR, elapsed + clickBoost * 2.8, false, clickBoost);
                }
            }
            else
            {
                double starScale = 0.78 + 0.24 * decorScale;
                // FileBox top delicate astrolabe tiara arc with ticks + gliding bead (compact)
                if (topScale > 0.25)
                {
                    double tx0 = ox + 34.0, tx1 = ox + w - 34.0;
                    double tPeak = oy - Math.Min(oy - 12.0, 14.0 * topScale * starScale);
                    DrawAstrolabeArcWithTicks(dc, tx0, oy, ox + w * 0.5, tPeak, tx1, oy, 20, -1.0, Math.Min(1.15, topScale * starScale * 0.85), 0.82);
                    double tbt = 0.2 + 0.6 * (0.5 + 0.5 * Math.Sin(elapsed * 0.34));
                    double omt = 1.0 - tbt;
                    double tbx = omt * omt * tx0 + 2 * omt * tbt * (ox + w * 0.5) + tbt * tbt * tx1;
                    double tby = omt * omt * oy + 2 * omt * tbt * tPeak + tbt * tbt * oy;
                    DrawGoldOrb(dc, tbx, tby, 2.4 * Math.Max(0.65, topScale) * starScale, 0.68);
                }

                // FileBox bottom twin interlaced orbital curves + sparkling stardust
                double arcY = oy + h + 2.0;
                StreamGeometry botArc = new StreamGeometry();
                using (StreamGeometryContext ctx = botArc.Open())
                {
                    ctx.BeginFigure(new MediaPoint(ox + 20.0, arcY), false, false);
                    ctx.QuadraticBezierTo(new MediaPoint(ox + w * 0.48, arcY + 13.0), new MediaPoint(ox + w - 18.0, arcY - 2.0), true, false);
                }
                botArc.Freeze();
                dc.DrawGeometry(null, MakePen(MakeBrush(160, 248, 212, 134), 1.05, true), botArc);

                StreamGeometry botArc2 = new StreamGeometry();
                using (StreamGeometryContext ctx = botArc2.Open())
                {
                    ctx.BeginFigure(new MediaPoint(ox + 56.0, arcY - 0.5), false, false);
                    ctx.QuadraticBezierTo(new MediaPoint(ox + w * 0.62, arcY + 8.5), new MediaPoint(ox + w - 28.0, arcY - 1.0), true, false);
                }
                botArc2.Freeze();
                dc.DrawGeometry(null, MakePen(MakeBrush(102, 255, 232, 172), 0.75, true), botArc2);

                // Subtle floating golden motes around FileBox top/bottom/sides
                for (int i = 0; i < 12; i++)
                {
                    double tw = 0.45 + 0.55 * Math.Sin(elapsed * (1.6 + (i % 3) * 0.45) + i * 1.7);
                    double mx, my;
                    if (i < 4) { mx = ox - 7.0 - (i % 2) * 5.0; my = oy + h * (0.20 + i * 0.20) + Math.Sin(elapsed + i) * 4.0; }
                    else if (i < 8) { mx = ox + w + 7.0 + (i % 2) * 5.0; my = oy + h * (0.18 + (i - 4) * 0.20) + Math.Cos(elapsed + i) * 4.0; }
                    else { mx = ox + 32.0 + (i - 8) * ((w - 64.0) / 3.0); my = oy + h + 8.0 + (i % 2) * 4.5; }
                    if (i % 4 == 1) DrawBokehOrb(dc, mx, my, 4.0, ClampByte(112 * tw), 255, 216, 132);
                    else dc.DrawEllipse(MakeBrush(ClampByte(188 * tw), 255, 238, 184), null, new MediaPoint(mx, my), 1.2, 1.2);
                }

                // Crisply pulsing 4-point golden starbursts framing FileBox corners
                double p = 0.76 + 0.24 * Math.Sin(elapsed * 2.0);
                double p2 = 0.72 + 0.28 * Math.Sin(elapsed * 2.4 + 1.4);
                DrawFourPointStar(dc, ox + w * 0.66, oy + h + 2.0, 9.6 * p * starScale, 11.4 * p * starScale, 0.20,
                    MediaColor.FromArgb(248, 255, 252, 234), MediaColor.FromArgb(215, 255, 206, 108), 0, true);
                DrawFourPointStar(dc, ox + w * 0.22, oy + h + 4.5, 5.8 * p2 * starScale, 7.0 * p2 * starScale, 0.22,
                    MediaColor.FromArgb(220, 255, 248, 224), MediaColor.FromArgb(180, 248, 204, 114), 0, false);
                DrawFourPointStar(dc, ox + 26.0, oy - 4.0 * topScale, 6.6 * p2 * starScale, 8.0 * p2 * starScale, 0.20,
                    MediaColor.FromArgb(230, 255, 250, 228), MediaColor.FromArgb(185, 250, 208, 116), 0, true);

                // Bottom-right perched hero 3D Gold Armillary Sphere (~1.4x emphasis)
                double boxArmR = Math.Min(48.0, 30.0 * decorScale);
                DrawGoldArmillarySphere(dc, ox + w - 1.0, oy + h - 1.0, boxArmR, elapsed + clickBoost * 2.8, false, clickBoost);
            }
        }

        private static void DrawNightNebulaOuterDecor(
            DrawingContext dc, double ox, double oy, double w, double h, double cornerRadius,
            double elapsed, double topScale, double clickBoost, bool isBox, double decorScale)
        {
            double r = isBox ? 14.0 : Math.Max(14.0, Math.Min(cornerRadius, h * 0.5));

            // Soft layered amethyst-violet outer nebula glow hugging the border
            Rect frameRect = new Rect(ox, oy, w, h);
            dc.DrawRoundedRectangle(null, MakePen(MakeBrush(46, 168, 92, 255), 12.0, true), frameRect, r, r);
            dc.DrawRoundedRectangle(null, MakePen(MakeBrush(92, 208, 150, 255), 4.8, true), frameRect, r, r);
            dc.DrawRoundedRectangle(null, MakePen(MakeBrush(234, 246, 230, 255), 1.45, true), frameRect, r, r);

            // Moving crystal specular highlight gliding along top neon rim
            double glintT = (elapsed * 0.095 + 0.42) % 1.0;
            double gx = ox + r + glintT * Math.Max(16.0, w - r * 2.0);
            double gSpan = Math.Min(88.0, w * 0.16);
            dc.DrawLine(MakePen(CreateRibbonGradient(230, 255, 250, 255), 2.2, true),
                new MediaPoint(Math.Max(ox + r, gx - gSpan * 0.5), oy),
                new MediaPoint(Math.Min(ox + w - r, gx + gSpan * 0.5), oy));

            // Flowing translucent silk nebula ribbons undulating along top & bottom edges (refined compact supporting ribbons)
            double waveBoost = Math.Min(1.18, 0.55 + 0.45 * decorScale);
            double starScale = 0.78 + 0.24 * decorScale;
            double maxWaveTop = (isBox ? 9.5 : 16.5) * Math.Max(0.45, topScale) * waveBoost;
            double maxWaveBot = (isBox ? 10.5 : 12.0) * waveBoost;

            DrawSilkNebulaRibbon(dc, ox - 8.0, ox + w + 8.0, oy - 3.5 * topScale, maxWaveTop, 2.2, elapsed * 0.85, 0.0, 1.0);
            DrawSilkNebulaRibbon(dc, ox + 6.0, ox + w - 4.0, oy - 1.8 * topScale, maxWaveTop * 0.72, 2.9, -elapsed * 0.65, 1.8, 0.82);
            DrawSilkNebulaRibbon(dc, ox - 4.0, ox + w + 6.0, oy + h + 2.0, maxWaveBot, 2.4, elapsed * 0.72, 2.7, 0.92);
            DrawSilkNebulaRibbon(dc, ox + 16.0, ox + w - 16.0, oy + h + 1.0, maxWaveBot * 0.62, 3.2, -elapsed * 0.58, 0.9, isBox ? 0.55 : 0.70);

            // Denser twinkling faceted 4-point crystal stars along the perimeter
            int starCount = isBox ? 11 : 16;
            for (int i = 0; i < starCount; i++)
            {
                double frac = (i + 0.45) / starCount;
                bool topSide = (i % 2 == 0);
                double sx = ox + 16.0 + frac * Math.Max(20.0, w - 32.0);
                double sy = topSide
                    ? (oy - (6.5 + (i % 4) * 5.6) * topScale * waveBoost)
                    : (oy + h + 4.5 + (i % 3) * 5.2 * waveBoost);
                double pulse = 0.55 + 0.45 * Math.Sin(elapsed * (1.8 + (i % 5) * 0.42) + i * 1.29);
                double sz = ((i % 5 == 2) ? 9.6 : ((i % 3 == 0) ? 6.8 : 4.8)) * starScale;
                MediaColor rimC = (i % 4 == 1)
                    ? MediaColor.FromArgb(ClampByte(205 * pulse), 255, 166, 240)
                    : ((i % 5 == 0) ? MediaColor.FromArgb(ClampByte(195 * pulse), 162, 218, 255)
                        : MediaColor.FromArgb(ClampByte(208 * pulse), 210, 148, 255));
                DrawFourPointStar(dc, sx, sy, sz * 0.75 * pulse, sz * pulse, 0.22,
                    MediaColor.FromArgb(ClampByte(245 * pulse), 255, 250, 255), rimC, 0, sz >= 6.0);
            }

            // Extra outer floating cosmic bokeh orbs & drifting stardust around left/right/top/bottom aura
            int outerMotes = isBox ? 16 : 18;
            for (int m = 0; m < outerMotes; m++)
            {
                double tw = 0.38 + 0.62 * Math.Sin(elapsed * (1.4 + (m % 4) * 0.45) + m * 2.13);
                double mx, my;
                if (isBox && m < 8)
                {
                    bool leftS = (m < 4);
                    mx = leftS ? (ox - 8.0 - (m % 3) * 5.0) : (ox + w + 8.0 + (m % 3) * 5.0);
                    my = oy + h * (0.16 + (m % 4) * 0.22) + Math.Sin(elapsed * 0.7 + m) * 5.5;
                }
                else
                {
                    double f = ((m * 37 + 13) % 100) / 100.0;
                    bool topS = (m % 2 == 0);
                    mx = ox - 6.0 + f * (w + 12.0) + Math.Sin(elapsed * 0.42 + m) * 5.0;
                    my = topS
                        ? (oy - (10.0 + (m % 4) * 6.0) * topScale)
                        : (oy + h + 8.0 + (m % 3) * 5.5);
                }
                if (m % 3 == 0)
                {
                    byte cr = (m % 6 == 0) ? (byte)248 : (byte)176;
                    byte cg = (m % 6 == 0) ? (byte)154 : (byte)204;
                    byte cb = (byte)255;
                    DrawBokehOrb(dc, mx, my, 4.4 + (m % 3) * 1.4, ClampByte(118 * tw), cr, cg, cb);
                }
                else
                {
                    byte da = ClampByte(205 * tw);
                    MediaColor mc = (m % 4 == 1) ? MediaColor.FromArgb(da, 255, 192, 248)
                        : ((m % 4 == 2) ? MediaColor.FromArgb(da, 174, 224, 255) : MediaColor.FromArgb(da, 255, 250, 255));
                    dc.DrawEllipse(MakeBrush(mc.A, mc.R, mc.G, mc.B), null, new MediaPoint(mx, my), (m % 2 == 0) ? 1.3 : 0.85, (m % 2 == 0) ? 1.3 : 0.85);
                }
            }

            // Hero Multi-Faceted Amethyst Crystal Crescent Moon (~1.4x hero emphasis)
            if (!isBox)
            {
                if (topScale > 0.05)
                {
                    double moonScale = Math.Max(0.38, topScale) * decorScale;
                    double moonR = Math.Min(56.0, 35.0 * moonScale);
                    DrawCrystalCrescentMoon(dc, ox + 34.0, oy - moonR * 0.38, moonR, elapsed, false, false, clickBoost);
                }
            }
            else
            {
                // Bottom-right mirrored hero crystal crescent matching Image 2 FileBox (~1.4x emphasis)
                double boxMoonR = Math.Min(48.0, 31.0 * decorScale);
                DrawCrystalCrescentMoon(dc, ox + w - 1.0, oy + h - 3.0, boxMoonR, elapsed, true, false, clickBoost);
            }
        }

        private static void DrawSilkNebulaRibbon(
            DrawingContext dc, double x0, double x1, double baseY, double amp, double cycles,
            double phase, double seedOffset, double alphaScale)
        {
            double span = x1 - x0;
            if (span < 20.0) return;
            int segs = 36;
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                for (int i = 0; i <= segs; i++)
                {
                    double t = (double)i / segs;
                    double env = Math.Sin(t * Math.PI); // taper smoothly at ends
                    double y = baseY
                        - Math.Sin(t * Math.PI * 2.0 * cycles + phase + seedOffset) * amp * env
                        - Math.Cos(t * Math.PI * 2.0 * (cycles * 0.55) - phase * 0.7 + seedOffset) * (amp * 0.38) * env;
                    MediaPoint pt = new MediaPoint(x0 + t * span, y);
                    if (i == 0) ctx.BeginFigure(pt, false, false);
                    else ctx.LineTo(pt, true, false);
                }
            }
            sg.Freeze();

            // Multi-pass additive-look silk veil: diffuse violet fog -> orchid glow -> bright lilac -> razor white filament
            LinearGradientBrush fogBr = CreateRibbonGradient(ClampByte(46 * alphaScale), 168, 92, 255);
            LinearGradientBrush midBr = CreateRibbonGradient(ClampByte(98 * alphaScale), 214, 146, 255);
            LinearGradientBrush coreBr = CreateRibbonGradient(ClampByte(185 * alphaScale), 248, 224, 255);
            LinearGradientBrush wireBr = CreateRibbonGradient(ClampByte(235 * alphaScale), 255, 252, 255);

            dc.DrawGeometry(null, MakePen(fogBr, 8.5, true), sg);
            dc.DrawGeometry(null, MakePen(midBr, 3.8, true), sg);
            dc.DrawGeometry(null, MakePen(coreBr, 1.5, true), sg);
            dc.DrawGeometry(null, MakePen(wireBr, 0.65, true), sg);

            // Denser multi-hue glowing stardust specks clinging around the silk wave
            int dust = 26;
            for (int d = 1; d < dust; d++)
            {
                double t = (double)d / dust;
                double env = Math.Sin(t * Math.PI);
                double y = baseY
                    - Math.Sin(t * Math.PI * 2.0 * cycles + phase + seedOffset) * amp * env
                    - Math.Cos(t * Math.PI * 2.0 * (cycles * 0.55) - phase * 0.7 + seedOffset) * (amp * 0.38) * env;
                double dy = Math.Sin(d * 7.3 + seedOffset) * 8.5 * env;
                double tw = 0.40 + 0.60 * Math.Sin(phase * 2.4 + d * 1.65);
                byte da = ClampByte(232 * alphaScale * env * tw);
                if (da > 18)
                {
                    double dr = (d % 4 == 0) ? 1.55 : ((d % 2 == 0) ? 1.05 : 0.75);
                    MediaColor dcCol = (d % 5 == 0) ? MediaColor.FromArgb(da, 255, 186, 246)
                        : ((d % 5 == 2) ? MediaColor.FromArgb(da, 174, 226, 255) : MediaColor.FromArgb(da, 255, 250, 255));
                    dc.DrawEllipse(MakeBrush(dcCol.A, dcCol.R, dcCol.G, dcCol.B), null, new MediaPoint(x0 + t * span, y + dy), dr, dr);
                }
            }
        }

        private static LinearGradientBrush CreateRibbonGradient(byte peakA, byte r, byte g, byte b)
        {
            uint key = (uint)(peakA << 24 | r << 16 | g << 8 | b);
            if (_ribbons == null) _ribbons = new Dictionary<uint,LinearGradientBrush>();
            LinearGradientBrush lg;
            if (_ribbons.TryGetValue(key,out lg)) return lg;
            lg = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0.0, 0.5),
                EndPoint = new MediaPoint(1.0, 0.5)
            };
            lg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, r, g, b), 0.0));
            lg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(peakA, r, g, b), 0.16));
            lg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(peakA, r, g, b), 0.84));
            lg.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, r, g, b), 1.0));
            lg.Freeze();
            if (_ribbons.Count < 64) _ribbons[key] = lg;
            return lg;
        }
    }
}
