using System;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using MediaPen = System.Windows.Media.Pen;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    internal static partial class StarryThemeRenderer
    {
        // ==================== INSIDE-GLASS COSMIC AMBIENT SCENE (BELOW APP ICONS) ====================

        public static void DrawCosmicAmbientScene(
            DrawingContext dc, double w, double h, bool isDay, double elapsed)
        {
            if (w < 40 || h < 28) return;

            if (isDay)
            {
                // Multi-tone warm obsidian-gold, subtle rose-bronze & soft amber atmospheric washes
                double d1 = Math.Sin(elapsed * 0.24) * 14.0;
                double d2 = Math.Cos(elapsed * 0.19) * 10.0;
                RadialGradientBrush gWarm = new RadialGradientBrush(
                    MediaColor.FromArgb(56, 255, 212, 122), MediaColor.FromArgb(0, 255, 196, 92));
                gWarm.Freeze();
                RadialGradientBrush gCopper = new RadialGradientBrush(
                    MediaColor.FromArgb(36, 242, 168, 118), MediaColor.FromArgb(0, 212, 128, 72));
                gCopper.Freeze();
                RadialGradientBrush gPlat = new RadialGradientBrush(
                    MediaColor.FromArgb(24, 214, 228, 255), MediaColor.FromArgb(0, 162, 182, 232));
                gPlat.Freeze();

                dc.DrawEllipse(gWarm, null, new MediaPoint(w * 0.12 + d1 * 0.5, h * 0.22), Math.Min(155, w * 0.30), Math.Max(48, h * 0.62));
                dc.DrawEllipse(gCopper, null, new MediaPoint(w * 0.52 + d2, h * 0.74), Math.Min(180, w * 0.32), Math.Max(44, h * 0.56));
                dc.DrawEllipse(gWarm, null, new MediaPoint(w * 0.86 - d1 * 0.4, h * 0.76), Math.Min(165, w * 0.30), Math.Max(46, h * 0.58));
                dc.DrawEllipse(gPlat, null, new MediaPoint(w * 0.72, h * 0.20), Math.Min(110, w * 0.22), Math.Max(34, h * 0.45));

                // Faint slowly rotating engraved celestial astrolabe compass rings inside the glass
                double dialR = (h > 140) ? Math.Min(w, h) * 0.28 : h * 0.62;
                double dialCx = (h > 140) ? (w * 0.52) : (w * 0.34);
                double dialCy = (h > 140) ? (h * 0.48) : (h * 0.58);
                dc.PushTransform(new RotateTransform(elapsed * 2.2, dialCx, dialCy));
                dc.DrawEllipse(null, MakePen(MakeBrush(26, 255, 224, 152), 0.75, true), new MediaPoint(dialCx, dialCy), dialR, dialR);
                dc.DrawEllipse(null, MakePen(MakeBrush(18, 255, 214, 134), 0.65, true), new MediaPoint(dialCx, dialCy), dialR * 0.74, dialR * 0.74);
                for (int t = 0; t < 16; t++)
                {
                    double a = t * (Math.PI * 2.0 / 16.0);
                    double r0 = dialR * ((t % 4 == 0) ? 0.84 : 0.92);
                    dc.DrawLine(MakePen(MakeBrush(t % 4 == 0 ? (byte)32 : (byte)18, 255, 228, 162), 0.6, false),
                        new MediaPoint(dialCx + Math.Cos(a) * r0, dialCy + Math.Sin(a) * r0),
                        new MediaPoint(dialCx + Math.Cos(a) * dialR, dialCy + Math.Sin(a) * dialR));
                }
                dc.Pop();

                // Secondary subtle partial meridian arc on right flank (balances wide conveyor)
                if (w > 420.0)
                {
                    double rx = w * 0.78, ry = h * 0.52, rr = dialR * 0.82;
                    dc.PushTransform(new RotateTransform(-elapsed * 1.6, rx, ry));
                    dc.DrawEllipse(null, MakePen(MakeBrush(20, 255, 222, 148), 0.65, true), new MediaPoint(rx, ry), rr, rr);
                    dc.Pop();
                }

                // Multi-branch refined constellations (with subtle node halos + varied star brightness)
                double[,] cPts = new double[,]
                {
                    { 0.13, 0.30 }, { 0.20, 0.58 }, { 0.27, 0.34 }, { 0.34, 0.60 }, { 0.41, 0.38 },
                    { 0.60, 0.28 }, { 0.67, 0.52 }, { 0.74, 0.30 }, { 0.82, 0.54 }, { 0.89, 0.26 }
                };
                MediaPen linePen = MakePen(MakeBrush(42, 255, 224, 152), 0.75, true);
                for (int c = 0; c < 4; c++)
                {
                    dc.DrawLine(linePen,
                        new MediaPoint(w * cPts[c, 0], h * cPts[c, 1]),
                        new MediaPoint(w * cPts[c + 1, 0], h * cPts[c + 1, 1]));
                    dc.DrawLine(linePen,
                        new MediaPoint(w * cPts[c + 5, 0], h * cPts[c + 5, 1]),
                        new MediaPoint(w * cPts[c + 6, 0], h * cPts[c + 6, 1]));
                }
                // Delicate cross-branch line for authentic star-chart character
                dc.DrawLine(MakePen(MakeBrush(26, 255, 220, 148), 0.6, true),
                    new MediaPoint(w * cPts[2, 0], h * cPts[2, 1]), new MediaPoint(w * cPts[4, 0], h * cPts[4, 1]));
                dc.DrawLine(MakePen(MakeBrush(26, 255, 220, 148), 0.6, true),
                    new MediaPoint(w * cPts[6, 0], h * cPts[6, 1]), new MediaPoint(w * cPts[9, 0], h * cPts[9, 1]));

                for (int i = 0; i < 10; i++)
                {
                    double tw = 0.45 + 0.55 * Math.Sin(elapsed * (1.35 + (i % 3) * 0.35) + i * 1.13);
                    double nx = w * cPts[i, 0], ny = h * cPts[i, 1];
                    DrawBokehOrb(dc, nx, ny, 4.4, ClampByte(95 * tw), 255, 222, 142);
                    dc.DrawEllipse(MakeBrush(ClampByte(195 * tw), 255, 246, 212), null, new MediaPoint(nx, ny), 1.45, 1.45);
                }

                // Distant golden ringed Saturn + miniature orbiting moonlet
                double px = w * 0.84, py = h * 0.34;
                double pr = Math.Min(9.5, Math.Max(4.8, Math.Min(w, h) * 0.085));
                DrawBokehOrb(dc, px, py, pr * 2.4, 52, 255, 214, 128);
                dc.DrawEllipse(MakeBrush(58, 255, 220, 142), null, new MediaPoint(px, py), pr, pr);
                dc.PushTransform(new RotateTransform(-22, px, py));
                dc.DrawEllipse(null, MakePen(MakeBrush(92, 255, 232, 168), 0.95, true), new MediaPoint(px, py), pr * 2.2, pr * 0.52);
                dc.DrawEllipse(null, MakePen(MakeBrush(46, 255, 218, 140), 0.55, true), new MediaPoint(px, py), pr * 2.65, pr * 0.64);
                double ma = elapsed * 0.65;
                dc.DrawEllipse(MakeBrush(195, 255, 248, 218), null,
                    new MediaPoint(px + Math.Cos(ma) * pr * 2.45, py + Math.Sin(ma) * pr * 0.60), 1.35, 1.35);
                dc.Pop();

                // Tiny subtle distant solar-eclipse ring on left flank
                double ex = w * 0.14, ey = h * 0.68;
                double er = Math.Min(6.5, Math.Max(3.6, Math.Min(w, h) * 0.055));
                dc.DrawEllipse(null, MakePen(MakeBrush(62, 255, 228, 162), 0.9, true), new MediaPoint(ex, ey), er, er);
                dc.DrawEllipse(MakeBrush(28, 255, 214, 128), null, new MediaPoint(ex, ey), er * 0.72, er * 0.72);

                // Rich 3-layer parallax particle field: bokeh orbs, twinkling 4-point stars, diamond specks & multi-tone gold dust!
                int nDust = (h > 140) ? 58 : 36;
                for (int i = 0; i < nDust; i++)
                {
                    double seedX = ((i * 73 + 19) % 100) / 100.0;
                    double seedY = ((i * 41 + 11) % 100) / 100.0;
                    int layer = i % 3; // 0=far slow, 1=mid, 2=near faster
                    double spd = (layer == 0) ? 0.005 : ((layer == 1) ? 0.010 : 0.017);
                    double dx = ((seedX + elapsed * (spd + (i % 5) * 0.0012)) % 1.0) * w;
                    double dy = ((seedY - elapsed * (layer == 2 ? 0.0045 : 0.0018) + 10.0) % 1.0) * h
                        + Math.Sin(elapsed * (0.75 + layer * 0.3) + i * 1.73) * (3.5 + layer * 1.6);
                    double tw = 0.32 + 0.68 * Math.Sin(elapsed * (1.45 + (i % 4) * 0.52) + i * 2.17);

                    if (i % 6 == 0)
                    {
                        // Twinkling miniature golden/cream 4-point star
                        double sr = (layer == 2 ? 4.4 : 3.1) * (0.65 + 0.35 * tw);
                        byte sa = ClampByte(205 * tw);
                        DrawFourPointStar(dc, dx, dy, sr * 0.82, sr * 1.05, 0.22,
                            MediaColor.FromArgb(sa, 255, 252, 238),
                            MediaColor.FromArgb(ClampByte(sa * 0.8), 255, 206, 108), (i % 12 == 0) ? 45 : 0, layer == 2);
                    }
                    else if (i % 7 == 2)
                    {
                        // Dreamy warm soft-glow golden/rose-copper bokeh orb
                        bool rose = (i % 14 == 2);
                        DrawBokehOrb(dc, dx, dy, 3.6 + layer * 1.6, ClampByte(92 * tw),
                            255, rose ? (byte)192 : (byte)220, rose ? (byte)146 : (byte)132);
                    }
                    else if (i % 9 == 4)
                    {
                        // Tiny gleaming rotated diamond fleck
                        byte da = ClampByte(168 * tw);
                        DrawDiamondStud(dc, dx, dy, 1.5, 2.0,
                            MediaColor.FromArgb(da, 255, 248, 224), MediaColor.FromArgb(ClampByte(da * 0.7), 245, 198, 108));
                    }
                    else
                    {
                        // Harmonious 4-tone astronomical dust: cream-white, champagne gold, rose-copper, faint platinum-blue
                        byte a = ClampByte((125 + layer * 30) * tw);
                        MediaColor col;
                        int tone = i % 5;
                        if (tone == 0) col = MediaColor.FromArgb(a, 255, 252, 238);
                        else if (tone == 1 || tone == 2) col = MediaColor.FromArgb(a, 255, 226, 152);
                        else if (tone == 3) col = MediaColor.FromArgb(a, 246, 186, 142);
                        else col = MediaColor.FromArgb(ClampByte(a * 0.88), 220, 234, 255);
                        double r = (layer == 2) ? 1.45 : ((layer == 1) ? 1.05 : 0.72);
                        dc.DrawEllipse(MakeBrush(col.A, col.R, col.G, col.B), null, new MediaPoint(dx, dy), r, r);
                    }
                }

                // 2 staggered golden shooting-star comets (delicate meteor glides across every ~3.4s!)
                double c1 = (elapsed * 0.145 + 0.35) % 1.0;
                if (c1 < 0.18)
                {
                    double st = c1 / 0.18;
                    DrawShootingStar(dc, w * (0.18 + st * 0.44), h * (0.12 + st * 0.68), -44.0, -18.0,
                        Math.Sin(st * Math.PI), MediaColor.FromRgb(255, 208, 112), MediaColor.FromRgb(255, 250, 224), 1.55);
                }
                double c2 = (elapsed * 0.132 + 0.82) % 1.0;
                if (c2 < 0.16)
                {
                    double st = c2 / 0.16;
                    DrawShootingStar(dc, w * (0.82 - st * 0.38), h * (0.16 + st * 0.58), 36.0, -14.0,
                        Math.Sin(st * Math.PI) * 0.85, MediaColor.FromRgb(246, 186, 138), MediaColor.FromRgb(255, 248, 228), 1.25);
                }
            }
            else
            {
                // 4 drifting overlapping multi-hue deep-space nebula clouds (amethyst / rose / indigo / aurora cyan)
                double drift1 = Math.Sin(elapsed * 0.25) * 16.0;
                double drift2 = Math.Cos(elapsed * 0.21) * 14.0;
                RadialGradientBrush neb1 = new RadialGradientBrush(
                    MediaColor.FromArgb(62, 168, 92, 255), MediaColor.FromArgb(0, 128, 56, 224));
                neb1.Freeze();
                RadialGradientBrush neb2 = new RadialGradientBrush(
                    MediaColor.FromArgb(46, 242, 118, 228), MediaColor.FromArgb(0, 186, 68, 198));
                neb2.Freeze();
                RadialGradientBrush neb3 = new RadialGradientBrush(
                    MediaColor.FromArgb(42, 98, 152, 255), MediaColor.FromArgb(0, 62, 92, 212));
                neb3.Freeze();
                RadialGradientBrush neb4 = new RadialGradientBrush(
                    MediaColor.FromArgb(28, 126, 222, 255), MediaColor.FromArgb(0, 82, 164, 232));
                neb4.Freeze();

                dc.DrawEllipse(neb1, null, new MediaPoint(w * 0.20 + drift1, h * 0.36), Math.Max(78, w * 0.29), Math.Max(46, h * 0.68));
                dc.DrawEllipse(neb2, null, new MediaPoint(w * 0.54 + drift2, h * 0.64), Math.Max(86, w * 0.28), Math.Max(44, h * 0.64));
                dc.DrawEllipse(neb3, null, new MediaPoint(w * 0.84 - drift1 * 0.6, h * 0.32), Math.Max(74, w * 0.26), Math.Max(42, h * 0.60));
                dc.DrawEllipse(neb4, null, new MediaPoint(w * 0.38 - drift2 * 0.5, h * 0.22), Math.Max(62, w * 0.20), Math.Max(34, h * 0.48));

                // Faint dreamy amethyst-silver constellation thread weaving through deep space
                double[,] nPts = new double[,]
                {
                    { 0.16, 0.32 }, { 0.26, 0.56 }, { 0.37, 0.28 }, { 0.48, 0.52 },
                    { 0.64, 0.36 }, { 0.75, 0.58 }, { 0.87, 0.28 }
                };
                MediaPen nPen = MakePen(MakeBrush(28, 222, 192, 255), 0.68, true);
                for (int c = 0; c < 3; c++)
                {
                    dc.DrawLine(nPen, new MediaPoint(w * nPts[c, 0], h * nPts[c, 1]), new MediaPoint(w * nPts[c + 1, 0], h * nPts[c + 1, 1]));
                }
                for (int c = 4; c < 6; c++)
                {
                    dc.DrawLine(nPen, new MediaPoint(w * nPts[c, 0], h * nPts[c, 1]), new MediaPoint(w * nPts[c + 1, 0], h * nPts[c + 1, 1]));
                }

                // Distant violet ringed Saturn + orbiting icy-white crystal moonlet
                double px = w * 0.78, py = h * 0.32;
                double pr = Math.Min(9.2, Math.Max(4.5, Math.Min(w, h) * 0.08));
                DrawBokehOrb(dc, px, py, pr * 2.5, 58, 196, 134, 255);
                dc.DrawEllipse(MakeBrush(56, 208, 156, 255), null, new MediaPoint(px, py), pr, pr);
                dc.PushTransform(new RotateTransform(18, px, py));
                dc.DrawEllipse(null, MakePen(MakeBrush(92, 238, 200, 255), 0.92, true), new MediaPoint(px, py), pr * 2.2, pr * 0.50);
                double ma = -elapsed * 0.58 + 1.1;
                dc.DrawEllipse(MakeBrush(215, 255, 250, 255), null,
                    new MediaPoint(px + Math.Cos(ma) * pr * 2.35, py + Math.Sin(ma) * pr * 0.56), 1.3, 1.3);
                dc.Pop();

                // Denser 3-layer parallax cosmic stardust, bokeh orbs & twinkling 4-point mini crystal stars!
                int nDust = (h > 140) ? 72 : 42;
                for (int i = 0; i < nDust; i++)
                {
                    double seedX = ((i * 67 + 23) % 100) / 100.0;
                    double seedY = ((i * 53 + 7) % 100) / 100.0;
                    int layer = i % 3;
                    double spd = (layer == 0) ? 0.0045 : ((layer == 1) ? 0.009 : 0.015);
                    double dx = ((seedX + elapsed * (spd + (i % 4) * 0.0014)) % 1.0) * w;
                    double dy = ((seedY - elapsed * (layer == 2 ? 0.0038 : 0.0014) + 10.0) % 1.0) * h
                        + Math.Sin(elapsed * (0.8 + layer * 0.25) + i * 1.47) * (3.8 + layer * 1.8);
                    double tw = 0.30 + 0.70 * Math.Sin(elapsed * (1.65 + (i % 5) * 0.45) + i * 1.93);

                    if (i % 5 == 0)
                    {
                        byte a = ClampByte(218 * tw);
                        double sr = (layer == 2 ? 4.3 : 3.0) * (0.62 + 0.38 * tw);
                        MediaColor rCol = (i % 10 == 0) ? MediaColor.FromArgb(ClampByte(a * 0.85), 255, 168, 242)
                            : ((i % 15 == 5) ? MediaColor.FromArgb(ClampByte(a * 0.85), 162, 224, 255)
                                : MediaColor.FromArgb(ClampByte(a * 0.85), 212, 148, 255));
                        DrawFourPointStar(dc, dx, dy, sr * 0.76, sr * 1.08, 0.22,
                            MediaColor.FromArgb(a, 255, 250, 255), rCol, 0, layer == 2);
                    }
                    else if (i % 8 == 3)
                    {
                        // Soft dreamy lilac / rose / aurora-cyan nebula bokeh orb
                        int bt = (i / 8) % 3;
                        byte br = (bt == 0) ? (byte)214 : ((bt == 1) ? (byte)255 : (byte)154);
                        byte bg = (bt == 0) ? (byte)148 : ((bt == 1) ? (byte)162 : (byte)218);
                        DrawBokehOrb(dc, dx, dy, 3.8 + layer * 1.8, ClampByte(96 * tw), br, bg, 255);
                    }
                    else
                    {
                        byte a = ClampByte((138 + layer * 32) * tw);
                        int tone = i % 5;
                        MediaColor sc = (tone == 0) ? MediaColor.FromArgb(a, 255, 250, 255)
                            : ((tone == 1) ? MediaColor.FromArgb(a, 252, 182, 248)
                            : ((tone == 2) ? MediaColor.FromArgb(a, 214, 168, 255)
                            : ((tone == 3) ? MediaColor.FromArgb(a, 168, 224, 255)
                            : MediaColor.FromArgb(a, 194, 212, 255))));
                        double r = (layer == 2) ? 1.48 : ((layer == 1) ? 1.05 : 0.72);
                        dc.DrawEllipse(MakeBrush(sc.A, sc.R, sc.G, sc.B), null, new MediaPoint(dx, dy), r, r);
                    }
                }

                // 2 staggered glowing cosmic shooting stars (lavender-white + rose-pink, ~2.9s cadence!)
                double c1 = (elapsed * 0.165 + 0.12) % 1.0;
                if (c1 < 0.18)
                {
                    double st = c1 / 0.18;
                    DrawShootingStar(dc, w * (0.80 - st * 0.46), h * (0.12 + st * 0.64), 46.0, -18.0,
                        Math.Sin(st * Math.PI), MediaColor.FromRgb(198, 134, 255), MediaColor.FromRgb(255, 248, 255), 1.6);
                }
                double c2 = (elapsed * 0.148 + 0.62) % 1.0;
                if (c2 < 0.16)
                {
                    double st = c2 / 0.16;
                    DrawShootingStar(dc, w * (0.20 + st * 0.40), h * (0.16 + st * 0.56), -38.0, -15.0,
                        Math.Sin(st * Math.PI) * 0.88, MediaColor.FromRgb(255, 152, 238), MediaColor.FromRgb(255, 246, 255), 1.3);
                }
            }
        }
    }
}
