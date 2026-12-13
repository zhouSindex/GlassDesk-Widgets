using System;
using System.Windows;
using System.Windows.Media;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public static partial class ThemeEngine
    {
        public static readonly string[] AllLaceStyleKeys = new string[]
        {
            "scallop",
            "vine",
            "cloud",
            "starlight",
            "petal",
            "cyber"
        };

        public static bool IsLaceBorder(ThemeSettings state)
        {
            return state != null && IsLaceBorder(state.BorderMode);
        }

        public static bool IsLaceBorder(string borderMode)
        {
            return string.Equals(borderMode, "lace", StringComparison.OrdinalIgnoreCase);
        }

        public static string NormalizeLaceStyle(string key)
        {
            if (string.IsNullOrEmpty(key)) return "vine";
            for (int i = 0; i < AllLaceStyleKeys.Length; i++)
            {
                if (string.Equals(AllLaceStyleKeys[i], key, StringComparison.OrdinalIgnoreCase))
                {
                    return AllLaceStyleKeys[i];
                }
            }
            return "vine";
        }

        public static MediaColor ResolveLaceColor(ThemeSettings state, ResolvedGlassStyle style, bool allowFestival)
        {
            return ResolveLaceColor(state, style, allowFestival, null);
        }

        public static MediaColor ResolveLaceColor(ThemeSettings state, ResolvedGlassStyle style, bool allowFestival, FestivalSettings previewFestivalOverride)
        {
            if (state != null && !string.IsNullOrEmpty(state.BorderCustomHex))
            {
                string trimmed = state.BorderCustomHex.Trim();
                if (!string.Equals(trimmed, "#FFFFFF", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(trimmed, "FFFFFF", StringComparison.OrdinalIgnoreCase))
                {
                    byte cr, cg, cb;
                    if (TryParseHexRgb(trimmed, out cr, out cg, out cb))
                    {
                        return MediaColor.FromRgb(cr, cg, cb);
                    }
                }
            }
            if (allowFestival)
            {
                FestivalPalette fp;
                if (previewFestivalOverride != null)
                {
                    string pk = FestivalEngine.ResolveActiveFestivalKey(previewFestivalOverride);
                    bool pDay = StarryThemeRenderer.ResolveIsDay(previewFestivalOverride, DateTime.Now);
                    fp = FestivalEngine.GetPalette(pk, pDay);
                }
                else
                {
                    fp = FestivalEngine.GetCurrentActivePalette();
                }
                if (fp != null)
                {
                    return MediaColor.FromRgb(
                        (byte)Math.Min(255, fp.BorderR + 28),
                        (byte)Math.Min(255, fp.BorderG + 24),
                        (byte)Math.Min(255, fp.BorderB + 22));
                }
            }
            string lk = NormalizeLaceStyle(state != null ? state.BorderLaceStyle : "vine");
            if (string.Equals(lk, "cloud", StringComparison.OrdinalIgnoreCase))
            {
                return MediaColor.FromRgb(255, 232, 168); // warm champagne antique gold
            }
            if (string.Equals(lk, "petal", StringComparison.OrdinalIgnoreCase))
            {
                return MediaColor.FromRgb(255, 214, 232); // soft pearl sakura blush
            }
            if (string.Equals(lk, "cyber", StringComparison.OrdinalIgnoreCase))
            {
                return (style != null && style.IsDarkBackground)
                    ? MediaColor.FromRgb(126, 238, 255)
                    : MediaColor.FromRgb(220, 248, 255);
            }
            return MediaColor.FromRgb(255, 253, 255); // luminous pearl frost white
        }

        /// <summary>
        /// Builds a razor-sharp DPI-independent frozen vector DrawingImage ornamental lace border
        /// hugging ANY rounded-rectangle / capsule geometry seamlessly across frosted &amp; liquid glass.
        /// </summary>
        public static DrawingImage BuildLaceBorderDrawing(
            double widthDip,
            double heightDip,
            double cornerRadiusDip,
            string laceStyleKey,
            MediaColor baseCol,
            bool isDark,
            int opacityPercent)
        {
            double w = Math.Max(40.0, Math.Round(widthDip));
            double h = Math.Max(24.0, Math.Round(heightDip));
            double r = Math.Max(0.0, Math.Min(Math.Min(w, h) * 0.5, cornerRadiusDip));
            string style = NormalizeLaceStyle(laceStyleKey);
            int opBucket = Math.Max(0, Math.Min(100, (opacityPercent / 5) * 5));

            string key = string.Concat(
                "LACE|", style, "|", ((int)w).ToString(), "x", ((int)h).ToString(), "|",
                ((int)Math.Round(r * 2.0)).ToString(), "|",
                baseCol.R.ToString(), ",", baseCol.G.ToString(), ",", baseCol.B.ToString(), "|",
                isDark ? "D" : "L", "|", opBucket.ToString());

            DrawingImage cached;
            if (_laceDrawingCache.TryGetValue(key, out cached)) return cached;

            byte mainA = (byte)Math.Min(248, (isDark ? 214 : 228) + (int)Math.Round(opBucket * 0.18));
            byte softA = (byte)Math.Min(215, (int)Math.Round(mainA * 0.62));
            byte hiA = 250;
            byte shadowA = isDark ? (byte)64 : (byte)52;

            MediaColor mainCol = MediaColor.FromArgb(mainA, baseCol.R, baseCol.G, baseCol.B);
            MediaColor softCol = MediaColor.FromArgb(softA, baseCol.R, baseCol.G, baseCol.B);
            MediaColor hiCol = MediaColor.FromArgb(hiA,
                (byte)Math.Min(255, baseCol.R + 42),
                (byte)Math.Min(255, baseCol.G + 42),
                (byte)Math.Min(255, baseCol.B + 42));
            MediaColor shadowCol = MediaColor.FromArgb(shadowA,
                isDark ? (byte)8 : (byte)42,
                isDark ? (byte)10 : (byte)32,
                isDark ? (byte)22 : (byte)66);

            System.Windows.Media.Pen mainPen = CreateFrozenPen(mainCol, 1.28, false);
            System.Windows.Media.Pen finePen = CreateFrozenPen(softCol, 0.82, false);
            System.Windows.Media.Pen boldPen = CreateFrozenPen(hiCol, 1.75, false);
            System.Windows.Media.Pen dashPen = CreateFrozenPen(softCol, 0.90, true);
            System.Windows.Media.Pen shadowPen = CreateFrozenPen(shadowCol, 2.35, false);
            System.Windows.Media.Pen microShadowPen = CreateFrozenPen(MediaColor.FromArgb((byte)(shadowA / 2), shadowCol.R, shadowCol.G, shadowCol.B), 0.75, false);

            SolidColorBrush mainFill = CreateFrozenBrush(mainA, baseCol.R, baseCol.G, baseCol.B);
            SolidColorBrush softFill = CreateFrozenBrush(softA, baseCol.R, baseCol.G, baseCol.B);
            SolidColorBrush hiFill = CreateFrozenBrush(hiA, hiCol.R, hiCol.G, hiCol.B);
            SolidColorBrush shadowFill = CreateFrozenBrush(shadowA, shadowCol.R, shadowCol.G, shadowCol.B);

            DrawingGroup group = new DrawingGroup();
            using (DrawingContext dc = group.Open())
            {
                // Lock exact 1:1 DIP coordinate bounds so zero offset drift occurs when drawn with Stretch.None
                dc.DrawRectangle(MediaBrushes.Transparent, null, new Rect(0, 0, w, h));

                double inset = 2.2;
                double rw = Math.Max(8.0, w - inset * 2.0);
                double rh = Math.Max(8.0, h - inset * 2.0);
                double rr = Math.Max(0.0, Math.Min(Math.Min(rw, rh) * 0.5, r - inset * 0.55));
                double perim = GetRoundedRectPerimeter(rw, rh, rr);

                if (string.Equals(style, "scallop", StringComparison.OrdinalIgnoreCase))
                {
                    // 1. French Lace Scallop — repeating pearl arches hugging full perimeter + eyelet pearls + dashed inner thread
                    double archInset = 2.4;
                    double aw = Math.Max(8.0, w - archInset * 2.0);
                    double ah = Math.Max(8.0, h - archInset * 2.0);
                    double ar = Math.Max(0.0, Math.Min(Math.Min(aw, ah) * 0.5, r - archInset * 0.5));
                    double ap = GetRoundedRectPerimeter(aw, ah, ar);
                    int count = Math.Max(12, (int)Math.Round(ap / 12.8));
                    double step = ap / count;

                    StreamGeometry laceSg = new StreamGeometry();
                    using (StreamGeometryContext g = laceSg.Open())
                    {
                        for (int i = 0; i < count; i++)
                        {
                            double s0 = i * step;
                            double sm = (i + 0.5) * step;
                            double s1 = (i + 1) * step;
                            double x0p, y0p, n0x, n0y, t0x, t0y;
                            double xmp, ymp, nmx, nmy, tmx, tmy;
                            double x1p, y1p, n1x, n1y, t1x, t1y;
                            EvalRoundedRectAt(archInset, archInset, aw, ah, ar, s0, out x0p, out y0p, out n0x, out n0y, out t0x, out t0y);
                            EvalRoundedRectAt(archInset, archInset, aw, ah, ar, sm, out xmp, out ymp, out nmx, out nmy, out tmx, out tmy);
                            EvalRoundedRectAt(archInset, archInset, aw, ah, ar, s1, out x1p, out y1p, out n1x, out n1y, out t1x, out t1y);

                            double depth = 4.6;
                            MediaPoint pStart = new MediaPoint(x0p + n0x * depth, y0p + n0y * depth);
                            MediaPoint pCtrl = new MediaPoint(xmp - nmx * 1.85, ymp - nmy * 1.85);
                            MediaPoint pEnd = new MediaPoint(x1p + n1x * depth, y1p + n1y * depth);
                            if (i == 0) g.BeginFigure(pStart, false, true);
                            g.QuadraticBezierTo(pCtrl, pEnd, true, true);
                        }
                    }
                    laceSg.Freeze();
                    dc.DrawGeometry(null, shadowPen, laceSg);
                    dc.DrawGeometry(null, mainPen, laceSg);

                    // Subtle beaded inner thread line
                    double inOff = 7.4;
                    if (w > inOff * 2 + 12 && h > inOff * 2 + 12)
                    {
                        double ir = Math.Max(0.0, rr - 4.8);
                        dc.DrawRoundedRectangle(null, dashPen, new Rect(inOff, inOff, w - inOff * 2, h - inOff * 2), ir, ir);
                    }

                    // Pearl eyelet dot centered inside each scallop arch
                    for (int i = 0; i < count; i++)
                    {
                        double sm = (i + 0.5) * step;
                        double xmp, ymp, nmx, nmy, tmx, tmy;
                        EvalRoundedRectAt(archInset, archInset, aw, ah, ar, sm, out xmp, out ymp, out nmx, out nmy, out tmx, out tmy);
                        double dx = xmp + nmx * 3.1;
                        double dy = ymp + nmy * 3.1;
                        dc.DrawEllipse(shadowFill, null, new MediaPoint(dx, dy + 0.4), 1.45, 1.45);
                        dc.DrawEllipse((i % 2 == 0) ? hiFill : mainFill, null, new MediaPoint(dx, dy), (i % 2 == 0) ? 1.25 : 0.95, (i % 2 == 0) ? 1.25 : 0.95);
                    }
                }
                else if (string.Equals(style, "vine", StringComparison.OrdinalIgnoreCase))
                {
                    // 2. Botanical Filigree Vine — double fine hairline + alternating graceful scrolling leaf tendrils + corner diamonds
                    Rect outerR = new Rect(inset, inset, rw, rh);
                    dc.DrawRoundedRectangle(null, shadowPen, outerR, rr, rr);
                    dc.DrawRoundedRectangle(null, mainPen, outerR, rr, rr);

                    double inOff = 6.0;
                    if (w > inOff * 2 + 14 && h > inOff * 2 + 14)
                    {
                        double ir = Math.Max(0.0, rr - 3.4);
                        dc.DrawRoundedRectangle(null, finePen, new Rect(inOff, inOff, w - inOff * 2, h - inOff * 2), ir, ir);
                    }

                    // Continuous wavy vine filament + alternating botanical leaf curls between outer & inner rails
                    int segs = Math.Max(16, (int)Math.Round(perim / 17.0));
                    double step = perim / segs;
                    StreamGeometry waveSg = new StreamGeometry();
                    using (StreamGeometryContext g = waveSg.Open())
                    {
                        for (int i = 0; i < segs; i++)
                        {
                            double s0 = i * step;
                            double sm = (i + 0.5) * step;
                            double s1 = (i + 1) * step;
                            double x0p, y0p, n0x, n0y, t0x, t0y;
                            double xmp, ymp, nmx, nmy, tmx, tmy;
                            double x1p, y1p, n1x, n1y, t1x, t1y;
                            EvalRoundedRectAt(inset, inset, rw, rh, rr, s0, out x0p, out y0p, out n0x, out n0y, out t0x, out t0y);
                            EvalRoundedRectAt(inset, inset, rw, rh, rr, sm, out xmp, out ymp, out nmx, out nmy, out tmx, out tmy);
                            EvalRoundedRectAt(inset, inset, rw, rh, rr, s1, out x1p, out y1p, out n1x, out n1y, out t1x, out t1y);

                            double dMid = (i % 2 == 0) ? 0.55 : 4.25;
                            MediaPoint p0 = new MediaPoint(x0p + n0x * 2.1, y0p + n0y * 2.1);
                            MediaPoint pc = new MediaPoint(xmp + nmx * dMid, ymp + nmy * dMid);
                            MediaPoint p1 = new MediaPoint(x1p + n1x * 2.1, y1p + n1y * 2.1);
                            if (i == 0) g.BeginFigure(p0, false, true);
                            g.QuadraticBezierTo(pc, p1, true, true);
                        }
                    }
                    waveSg.Freeze();
                    dc.DrawGeometry(null, finePen, waveSg);

                    for (int i = 0; i < segs; i++)
                    {
                        double sm = (i + 0.5) * step;
                        double px, py, nx, ny, tx, ty;
                        EvalRoundedRectAt(inset, inset, rw, rh, rr, sm, out px, out py, out nx, out ny, out tx, out ty);
                        double side = (i % 2 == 0) ? 1.0 : -1.0;
                        double bx = px + nx * 2.2;
                        double by = py + ny * 2.2;
                        double lx = bx + tx * (4.1 * side) + nx * (1.85 * (i % 2 == 0 ? 1.0 : -0.35));
                        double ly = by + ty * (4.1 * side) + ny * (1.85 * (i % 2 == 0 ? 1.0 : -0.35));
                        StreamGeometry leaf = new StreamGeometry();
                        using (StreamGeometryContext g = leaf.Open())
                        {
                            MediaPoint pA = new MediaPoint(bx, by);
                            MediaPoint pB = new MediaPoint(lx, ly);
                            MediaPoint c1 = new MediaPoint((bx + lx) * 0.5 + nx * 1.9, (by + ly) * 0.5 + ny * 1.9);
                            MediaPoint c2 = new MediaPoint((bx + lx) * 0.5 - nx * 1.1, (by + ly) * 0.5 - ny * 1.1);
                            g.BeginFigure(pA, true, true);
                            g.QuadraticBezierTo(c1, pB, true, true);
                            g.QuadraticBezierTo(c2, pA, true, true);
                        }
                        leaf.Freeze();
                        dc.DrawGeometry(softFill, null, leaf);

                        if (i % 4 == 0)
                        {
                            DrawFourPointStar(dc, hiFill, microShadowPen, px + nx * 1.9, py + ny * 1.9, 3.3, 1.15);
                        }
                    }

                    // Corner baroque scroll accent jewels
                    double swL = Math.Max(0.0, rw - 2.0 * rr);
                    double shL = Math.Max(0.0, rh - 2.0 * rr);
                    double arcL = 0.5 * Math.PI * rr;
                    double[] cornerS = new double[]
                    {
                        swL + arcL * 0.5,
                        swL + arcL + shL + arcL * 0.5,
                        2.0 * swL + 2.0 * arcL + shL + arcL * 0.5,
                        2.0 * (swL + shL) + 3.5 * arcL
                    };
                    for (int ci = 0; ci < cornerS.Length; ci++)
                    {
                        double cx, cy, nx, ny, tx, ty;
                        EvalRoundedRectAt(inset, inset, rw, rh, rr, cornerS[ci], out cx, out cy, out nx, out ny, out tx, out ty);
                        DrawFourPointStar(dc, hiFill, microShadowPen, cx + nx * 2.2, cy + ny * 2.2, 4.6, 1.65);
                    }
                }
                else if (string.Equals(style, "cloud", StringComparison.OrdinalIgnoreCase))
                {
                    // 3. Oriental Cloud & Fret (古风回纹祥云) — regal antique double rim + stepped huiwen corners + cloud curls
                    Rect outerR = new Rect(inset, inset, rw, rh);
                    dc.DrawRoundedRectangle(null, shadowPen, outerR, rr, rr);
                    dc.DrawRoundedRectangle(null, boldPen, outerR, rr, rr);

                    double inOff = 6.2;
                    if (w > inOff * 2 + 16 && h > inOff * 2 + 16)
                    {
                        double ir = Math.Max(0.0, rr - 3.6);
                        dc.DrawRoundedRectangle(null, finePen, new Rect(inOff, inOff, w - inOff * 2, h - inOff * 2), ir, ir);
                    }

                    // Repeating key-fret (回纹) & auspicious gold beads between double rails
                    int count = Math.Max(14, (int)Math.Round(perim / 16.0));
                    double step = perim / count;
                    StreamGeometry fretSg = new StreamGeometry();
                    using (StreamGeometryContext g = fretSg.Open())
                    {
                        for (int i = 0; i < count; i++)
                        {
                            double sA = i * step + step * 0.14;
                            double sB = i * step + step * 0.86;
                            double sM = i * step + step * 0.50;
                            double xa, ya, nax, nay, tax, tay;
                            double xb, yb, nbx, nby, tbx, tby;
                            double xm, ym, nmx, nmy, tmx, tmy;
                            EvalRoundedRectAt(inset, inset, rw, rh, rr, sA, out xa, out ya, out nax, out nay, out tax, out tay);
                            EvalRoundedRectAt(inset, inset, rw, rh, rr, sB, out xb, out yb, out nbx, out nby, out tbx, out tby);
                            EvalRoundedRectAt(inset, inset, rw, rh, rr, sM, out xm, out ym, out nmx, out nmy, out tmx, out tmy);

                            if (i % 2 == 0)
                            {
                                // Crisp geometric stepped huiwen arch
                                g.BeginFigure(new MediaPoint(xa + nax * 3.8, ya + nay * 3.8), false, false);
                                g.LineTo(new MediaPoint(xa + nax * 1.1, ya + nay * 1.1), true, false);
                                g.LineTo(new MediaPoint(xb + nbx * 1.1, yb + nby * 1.1), true, false);
                                g.LineTo(new MediaPoint(xb + nbx * 3.8, yb + nby * 3.8), true, false);
                                g.LineTo(new MediaPoint(xm + nmx * 3.8 - tmx * 1.8, ym + nmy * 3.8 - tmy * 1.8), true, false);
                                g.LineTo(new MediaPoint(xm + nmx * 2.2 - tmx * 1.8, ym + nmy * 2.2 - tmy * 1.8), true, false);
                                g.LineTo(new MediaPoint(xm + nmx * 2.2 + tmx * 1.8, ym + nmy * 2.2 + tmy * 1.8), true, false);
                            }
                            else
                            {
                                // Smooth swirling xiangyun cloud S-curve
                                g.BeginFigure(new MediaPoint(xa + nax * 2.6, ya + nay * 2.6), false, false);
                                g.BezierTo(
                                    new MediaPoint(xm + nmx * 0.2 - tmx * 2.4, ym + nmy * 0.2 - tmy * 2.4),
                                    new MediaPoint(xm + nmx * 4.4 + tmx * 2.4, ym + nmy * 4.4 + tmy * 2.4),
                                    new MediaPoint(xb + nbx * 2.6, yb + nby * 2.6),
                                    true, true);
                            }
                        }
                    }
                    fretSg.Freeze();
                    dc.DrawGeometry(null, finePen, fretSg);

                    // Top/bottom & left/right midpoint auspicious cloud medallions
                    double[] midPts = new double[] { Math.Max(0.0, rw - 2.0 * rr) * 0.5, perim * 0.5 + Math.Max(0.0, rw - 2.0 * rr) * 0.5 };
                    for (int m = 0; m < midPts.Length; m++)
                    {
                        double mx, my, nx, ny, tx, ty;
                        EvalRoundedRectAt(inset, inset, rw, rh, rr, midPts[m], out mx, out my, out nx, out ny, out tx, out ty);
                        dc.DrawEllipse(shadowFill, null, new MediaPoint(mx + nx * 2.0, my + ny * 2.0), 3.1, 3.1);
                        dc.DrawEllipse(hiFill, null, new MediaPoint(mx + nx * 2.0, my + ny * 2.0), 2.1, 2.1);
                        dc.DrawEllipse(mainFill, null, new MediaPoint(mx + nx * 2.0 - tx * 5.2, my + ny * 2.0 - ty * 5.2), 1.35, 1.35);
                        dc.DrawEllipse(mainFill, null, new MediaPoint(mx + nx * 2.0 + tx * 5.2, my + ny * 2.0 + ty * 5.2), 1.35, 1.35);
                    }
                }
                else if (string.Equals(style, "starlight", StringComparison.OrdinalIgnoreCase))
                {
                    // 4. Celestial Starlight (星月星尘) — delicate constellation rail + sharp 4-point stars + crescent moons + stardust
                    double starOff = inset + 2.8;
                    Rect outerR = new Rect(starOff, starOff, Math.Max(6.0, w - starOff * 2.0), Math.Max(6.0, h - starOff * 2.0));
                    double sr = Math.Max(0.0, Math.Min(Math.Min(outerR.Width, outerR.Height) * 0.5, r - starOff * 0.65));
                    dc.DrawRoundedRectangle(null, shadowPen, outerR, sr, sr);
                    dc.DrawRoundedRectangle(null, finePen, outerR, sr, sr);

                    double sp = GetRoundedRectPerimeter(outerR.Width, outerR.Height, sr);
                    int dustCount = Math.Max(20, (int)Math.Round(sp / 13.5));
                    double step = sp / dustCount;
                    for (int i = 0; i < dustCount; i++)
                    {
                        double s = i * step;
                        double px, py, nx, ny, tx, ty;
                        EvalRoundedRectAt(outerR.X, outerR.Y, outerR.Width, outerR.Height, sr, s, out px, out py, out nx, out ny, out tx, out ty);
                        if (i % 9 == 0)
                        {
                            DrawMiniCrescent(dc, shadowFill, px + nx * 0.4, py + ny * 0.4 + 0.4, 4.3, -0.55);
                            DrawMiniCrescent(dc, hiFill, px + nx * 0.4, py + ny * 0.4, 4.0, -0.55);
                        }
                        else if (i % 3 == 0)
                        {
                            bool big = (i % 6 == 3);
                            DrawFourPointStar(dc, hiFill, microShadowPen, px, py, big ? 4.8 : 3.1, big ? 1.25 : 0.9);
                        }
                        else
                        {
                            double drift = ((i % 2 == 0) ? 2.2 : -0.6);
                            dc.DrawEllipse(softFill, null, new MediaPoint(px + nx * drift, py + ny * drift), (i % 2 == 0) ? 1.15 : 0.85, (i % 2 == 0) ? 1.15 : 0.85);
                        }
                    }
                }
                else if (string.Equals(style, "petal", StringComparison.OrdinalIgnoreCase))
                {
                    // 5. Sakura Blossom Trim (樱花花瓣花边) — silky twin strand dotted with sculpted 5-petal mini blossoms & petals
                    double petOff = inset + 2.8;
                    Rect outerR = new Rect(petOff, petOff, Math.Max(6.0, w - petOff * 2.0), Math.Max(6.0, h - petOff * 2.0));
                    double sr = Math.Max(0.0, Math.Min(Math.Min(outerR.Width, outerR.Height) * 0.5, r - petOff * 0.65));
                    dc.DrawRoundedRectangle(null, shadowPen, outerR, sr, sr);
                    dc.DrawRoundedRectangle(null, mainPen, outerR, sr, sr);

                    double inOff = petOff + 4.4;
                    if (w > inOff * 2 + 12 && h > inOff * 2 + 12)
                    {
                        double ir = Math.Max(0.0, sr - 4.0);
                        dc.DrawRoundedRectangle(null, dashPen, new Rect(inOff, inOff, w - inOff * 2, h - inOff * 2), ir, ir);
                    }

                    SolidColorBrush coreGold = CreateFrozenBrush(242, 255, 224, 138);
                    double sp = GetRoundedRectPerimeter(outerR.Width, outerR.Height, sr);
                    int count = Math.Max(10, (int)Math.Round(sp / 32.0));
                    double step = sp / count;
                    for (int i = 0; i < count; i++)
                    {
                        double s = (i + 0.5) * step;
                        double px, py, nx, ny, tx, ty;
                        EvalRoundedRectAt(outerR.X, outerR.Y, outerR.Width, outerR.Height, sr, s, out px, out py, out nx, out ny, out tx, out ty);
                        double br = (i % 2 == 0) ? 4.3 : 3.3;
                        DrawMiniBlossom(dc, hiFill, coreGold, microShadowPen, px + nx * 1.1, py + ny * 1.1, br, i * 0.55);

                        // Drifting single petal halfway to next blossom
                        double sm = (i + 1.0) * step;
                        double mx, my, mnx, mny, mtx, mty;
                        EvalRoundedRectAt(outerR.X, outerR.Y, outerR.Width, outerR.Height, sr, sm, out mx, out my, out mnx, out mny, out mtx, out mty);
                        dc.DrawEllipse(softFill, null, new MediaPoint(mx + mnx * 2.1, my + mny * 2.1), 2.1, 1.2);
                    }
                }
                else
                {
                    // 6. Cyber Tech Brackets (赛博切角光纹) — twin precision guide rails + luminous corner brackets + micro ticks
                    Rect outerR = new Rect(inset, inset, rw, rh);
                    dc.DrawRoundedRectangle(null, shadowPen, outerR, rr, rr);
                    dc.DrawRoundedRectangle(null, finePen, outerR, rr, rr);

                    double inOff = 5.4;
                    if (w > inOff * 2 + 16 && h > inOff * 2 + 16)
                    {
                        double ir = Math.Max(0.0, rr - 3.0);
                        dc.DrawRoundedRectangle(null, dashPen, new Rect(inOff, inOff, w - inOff * 2, h - inOff * 2), ir, ir);
                    }

                    // Luminous bold corner arc brackets around all 4 corners
                    double swL = Math.Max(0.0, rw - 2.0 * rr);
                    double shL = Math.Max(0.0, rh - 2.0 * rr);
                    double arcL = 0.5 * Math.PI * rr;
                    double bracketHalf = Math.Min(26.0, Math.Max(14.0, arcL * 0.65 + 11.0));
                    double[] cornerMid = new double[]
                    {
                        swL + arcL * 0.5,
                        swL + arcL + shL + arcL * 0.5,
                        2.0 * swL + 2.0 * arcL + shL + arcL * 0.5,
                        2.0 * (swL + shL) + 3.5 * arcL
                    };
                    System.Windows.Media.Pen glowPen = CreateFrozenPen(MediaColor.FromArgb(95, hiCol.R, hiCol.G, hiCol.B), 4.0, false);
                    System.Windows.Media.Pen cyberBold = CreateFrozenPen(hiCol, 2.2, false);
                    for (int ci = 0; ci < cornerMid.Length; ci++)
                    {
                        StreamGeometry bSg = new StreamGeometry();
                        using (StreamGeometryContext g = bSg.Open())
                        {
                            int steps = 16;
                            for (int k = 0; k <= steps; k++)
                            {
                                double sk = cornerMid[ci] - bracketHalf + (2.0 * bracketHalf) * k / steps;
                                double px, py, nx, ny, tx, ty;
                                EvalRoundedRectAt(inset, inset, rw, rh, rr, sk, out px, out py, out nx, out ny, out tx, out ty);
                                MediaPoint pt = new MediaPoint(px + nx * 0.3, py + ny * 0.3);
                                if (k == 0) g.BeginFigure(pt, false, false);
                                else g.LineTo(pt, true, true);
                            }
                        }
                        bSg.Freeze();
                        dc.DrawGeometry(null, glowPen, bSg);
                        dc.DrawGeometry(null, cyberBold, bSg);
                    }

                    // Laser calibration ticks along straight top & bottom segments
                    int tickCount = Math.Max(8, (int)Math.Round(perim / 22.0));
                    double tStep = perim / tickCount;
                    for (int i = 0; i < tickCount; i++)
                    {
                        double s = i * tStep;
                        double px, py, nx, ny, tx, ty;
                        EvalRoundedRectAt(inset, inset, rw, rh, rr, s, out px, out py, out nx, out ny, out tx, out ty);
                        double tLen = (i % 3 == 0) ? 4.4 : 2.5;
                        dc.DrawLine((i % 3 == 0) ? mainPen : finePen,
                            new MediaPoint(px, py),
                            new MediaPoint(px + nx * tLen, py + ny * tLen));
                    }
                }
            }

            group.Freeze();
            DrawingImage di = new DrawingImage(group);
            di.Freeze();
            if (_laceDrawingCache.Count >= 32) _laceDrawingCache.Clear();
            _laceDrawingCache[key] = di;
            return di;
        }
    }
}
