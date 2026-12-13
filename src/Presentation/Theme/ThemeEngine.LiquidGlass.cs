using System;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MediaBrush = System.Windows.Media.Brush;

namespace GlassDesk
{
    public static partial class ThemeEngine
    {
        /// <summary>
        /// Synthesizes Apple macOS Tahoe / iOS 26 style "Liquid Glass" (high-clarity crystal lens,
        /// Fresnel edge brightening, curved top convex meniscus highlight, inner depth shadow,
        /// and restrained cyan/violet/white prismatic micro-bevel dispersion) in exact DIP space
        /// with a strict 0-alpha outer pixel ring (zero rectangular corner ghosting!).
        /// Supports normal, custom, feather, and sideless (parallel top/bottom glass planes) modes.
        /// </summary>
        public static MediaBrush BuildLiquidGlassBrush(
            double widthDip,
            double heightDip,
            double cornerRadiusDip,
            byte r,
            byte g,
            byte b,
            int opacityPercent,
            string borderMode,
            int featherBlend,
            string borderCustomHex,
            bool fastDraft)
        {
            int pct = Math.Max(0, Math.Min(100, opacityPercent));
            if (pct <= 0)
            {
                return HitTestTransparentBrush;
            }

            double wDip = Math.Max(40.0, widthDip);
            double hDip = Math.Max(24.0, heightDip);
            string bMode = string.IsNullOrEmpty(borderMode) ? "normal" : borderMode;
            bool isFeather = string.Equals(bMode, "feather", StringComparison.OrdinalIgnoreCase);
            bool isSideless = IsSidelessBorder(bMode);
            bool isCustom = string.Equals(bMode, "custom", StringComparison.OrdinalIgnoreCase);
            int clampedBlend = Math.Max(0, Math.Min(100, featherBlend));
            string customHex = isCustom ? (borderCustomHex ?? "#FFFFFF") : "";

            double resScale = (fastDraft || RenderPerformance.AllowStaticGlassOnly)
                ? 0.32
                : (RenderPerformance.AllowGrainAndRefraction
                    ? ((isFeather || isSideless) ? 0.72 : 0.85)
                    : ((isFeather || isSideless) ? 0.56 : 0.66));
            int bw = Math.Max(36, Math.Min(1100, (int)Math.Round(wDip * resScale)));
            int bh = Math.Max(24, Math.Min(680, (int)Math.Round(hDip * resScale)));
            int rKey = isSideless ? 0 : (int)Math.Round(cornerRadiusDip * 2.0);

            string cacheKey = string.Concat(
                "L3|", bw.ToString(), "x", bh.ToString(), "|", rKey.ToString(), "|",
                r.ToString(), ",", g.ToString(), ",", b.ToString(), "|",
                pct.ToString(), "|", bMode, "|", clampedBlend.ToString(), "|", customHex);

            MediaBrush cached;
            if (_liquidBrushCache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            byte cbr = 255, cbg = 255, cbb = 255;
            if (isCustom) TryParseHexRgb(customHex, out cbr, out cbg, out cbb);

            double dipPerPxX = wDip / bw;
            double dipPerPxY = hDip / bh;
            double dipPerPxAvg = (dipPerPxX + dipPerPxY) * 0.5;
            // Strict >=1.25px empty safety margin around the entire bitmap so bilinear filtering NEVER shows a rectangular box!
            double insetDip = Math.Max(1.25 * dipPerPxAvg, 1.2);
            double innerHalfW = Math.Max(1.0, wDip * 0.5 - insetDip);
            double innerHalfH = Math.Max(1.0, hDip * 0.5 - insetDip);
            double radDip = Math.Max(0.0, Math.Min(Math.Min(innerHalfW, innerHalfH), cornerRadiusDip));
            double bx = Math.Max(0.0, innerHalfW - radDip);
            double by = Math.Max(0.0, innerHalfH - radDip);

            double opFrac = pct / 100.0;
            double coreAlpha = Math.Min(232.0, 8.0 + Math.Pow(opFrac, 1.08) * 168.0);
            double specStrength = Math.Min(1.08, 0.52 + opFrac * 0.65);
            double rimBandDip = Math.Max(11.0, Math.Min(26.0, Math.Min(wDip, hDip) * 0.25));
            double invRimBandDip = 1.0 / rimBandDip;

            double bevelWidthDip = Math.Max(1.4 * dipPerPxAvg, 1.85);
            double innerSpecDip = Math.Max(2.8 * dipPerPxAvg, 4.4);
            double prismWidthDip = Math.Max(3.6 * dipPerPxAvg, 6.4);
            double recessEndDip = Math.Max(6.0 * dipPerPxAvg, 12.0);
            double aaDip = Math.Max(1.1 * dipPerPxAvg, 1.0);

            double baseR = r * 0.84 + 255.0 * 0.16;
            double baseG = g * 0.86 + 255.0 * 0.14;
            double baseB = Math.Min(255.0, b * 0.88 + 255.0 * 0.16);
            double invBw = 1.0 / Math.Max(1, bw);

            byte[] pixels = new byte[bw * bh * 4];
            int stride = bw * 4;

            if (isSideless)
            {
                // Open parallel double-plane Liquid Glass ribbon: razor-sharp top & bottom crystal rims,
                // sculpted vertical Fresnel + curved meniscus + delicate prismatic sheen, ZERO vertical side borders!
                double fadeDip = Math.Max(14.0, wDip * GetSidelessFadeFraction(clampedBlend));
                double invFadeDip = 1.0 / fadeDip;
                double[] xFade = new double[bw];
                for (int x = 0; x < bw; x++)
                {
                    double xDip = (x + 0.5) * dipPerPxX;
                    double distSide = Math.Min(xDip, wDip - xDip) - insetDip;
                    if (distSide <= 0.0) { xFade[x] = 0.0; continue; }
                    if (distSide >= fadeDip) { xFade[x] = 1.0; continue; }
                    double t = distSide * invFadeDip;
                    double sm = t * t * (3.0 - 2.0 * t);
                    xFade[x] = sm * Math.Pow(sm, 0.25);
                }

                double spanH = Math.Max(1.0, hDip - insetDip * 2.0);
                for (int y = 0; y < bh; y++)
                {
                    double yDip = (y + 0.5) * dipPerPxY;
                    double dTop = yDip - insetDip;
                    double dBot = (hDip - insetDip) - yDip;
                    if (dTop <= 0.0 || dBot <= 0.0) continue;

                    double distV = (dTop < dBot) ? dTop : dBot;
                    double vEdge = (distV >= aaDip) ? 1.0 : (distV / aaDip);
                    bool nearTop = (dTop <= dBot);
                    double yFrac = dTop / spanH;

                    double skyLift = (1.0 - yFrac) * (1.0 - yFrac) * 0.24;
                    double botBounce = (yFrac > 0.74) ? ((yFrac - 0.74) / 0.26) : 0.0;
                    botBounce = botBounce * botBounce * 0.30;

                    double meniscusY = 0.0;
                    if (yFrac < 0.36)
                    {
                        double mt = 1.0 - (yFrac / 0.36);
                        meniscusY = mt * mt * mt;
                    }

                    double fresnel = 0.0;
                    if (distV < rimBandDip)
                    {
                        double ft = 1.0 - (distV * invRimBandDip);
                        fresnel = ft * ft * ft;
                    }

                    double rimDir = nearTop ? 1.06 : 0.86;
                    double recess = 0.0;
                    if (distV > bevelWidthDip && distV < recessEndDip)
                    {
                        double rt = (distV - bevelWidthDip) / Math.Max(0.5, recessEndDip - bevelWidthDip);
                        double bell = 4.0 * rt * (1.0 - rt);
                        recess = bell * (nearTop ? 0.09 : 0.21) * specStrength;
                    }

                    double bevel = 0.0;
                    double prismMask = 0.0;
                    if (distV < bevelWidthDip)
                    {
                        double bt = 1.0 - (distV / bevelWidthDip);
                        bevel = Math.Sqrt(bt) * 0.96 * rimDir * specStrength;
                    }
                    else if (distV < innerSpecDip)
                    {
                        double it = 1.0 - ((distV - bevelWidthDip) / Math.Max(0.5, innerSpecDip - bevelWidthDip));
                        bevel = it * it * 0.28 * rimDir * specStrength;
                    }
                    if (distV < prismWidthDip)
                    {
                        double pt = 1.0 - (distV / prismWidthDip);
                        prismMask = pt * pt * 0.42 * specStrength;
                    }

                    int rowBase = y * stride;
                    for (int x = 0; x < bw; x++)
                    {
                        double xf = xFade[x];
                        if (xf <= 0.0) continue;

                        double u = x * invBw;
                        double diagPos = u * 0.85 + yFrac * 0.45;
                        double diagBand = 1.0 - Math.Abs(diagPos - 0.36) * 3.8;
                        double diagSheen = (diagBand > 0.0) ? (diagBand * diagBand * 0.12 * specStrength) : 0.0;
                        double meniscus = meniscusY * 0.42 * specStrength;

                        // Gentle iridescent cyan <-> soft violet sweep along the two parallel horizontal glass planes
                        double prismPhase = (nearTop ? 0.48 : -0.44) + (u - 0.5) * 0.85;
                        double cyanLobe = Math.Max(0.0, Math.Min(1.2, prismPhase));
                        double violetLobe = Math.Max(0.0, Math.Min(1.2, -prismPhase));
                        double dispR = (-24.0 * cyanLobe + 40.0 * violetLobe) * prismMask;
                        double dispG = (26.0 * cyanLobe - 5.0 * violetLobe) * prismMask;
                        double dispB = (54.0 * cyanLobe + 48.0 * violetLobe) * prismMask;

                        double whiteMix = Math.Min(0.92, meniscus + diagSheen + fresnel * (0.34 + 0.24 * rimDir) * specStrength + botBounce * 0.36 + skyLift * 0.24);
                        double cr = baseR * (1.0 - whiteMix) + 255.0 * whiteMix;
                        double cg = baseG * (1.0 - whiteMix) + 255.0 * whiteMix;
                        double cb = baseB * (1.0 - whiteMix) + 255.0 * whiteMix;

                        cr = cr * (1.0 - recess) + dispR;
                        cg = cg * (1.0 - recess) + dispG;
                        cb = cb * (1.0 - recess) + dispB;

                        if (bevel > 0.001)
                        {
                            double bMix = Math.Min(0.97, bevel);
                            cr = cr * (1.0 - bMix) + (255.0 + dispR * 0.45) * bMix;
                            cg = cg * (1.0 - bMix) + (255.0 + dispG * 0.45) * bMix;
                            cb = cb * (1.0 - bMix) + (255.0 + dispB * 0.45) * bMix;
                        }

                        double alphaBoost = fresnel * 78.0 * specStrength + meniscus * 56.0 + diagSheen * 46.0 + bevel * 195.0 + botBounce * 32.0;
                        double aOut = Math.Min(253.0, coreAlpha + alphaBoost) * vEdge * xf;
                        double premul = aOut * (1.0 / 255.0);

                        int bv = (int)(cb * premul + 0.5);
                        int gv = (int)(cg * premul + 0.5);
                        int rv = (int)(cr * premul + 0.5);
                        int av = (int)(aOut + 0.5);

                        int idx = rowBase + x * 4;
                        pixels[idx]     = (byte)(bv < 0 ? 0 : (bv > 255 ? 255 : bv));
                        pixels[idx + 1] = (byte)(gv < 0 ? 0 : (gv > 255 ? 255 : gv));
                        pixels[idx + 2] = (byte)(rv < 0 ? 0 : (rv > 255 ? 255 : rv));
                        pixels[idx + 3] = (byte)(av < 0 ? 0 : (av > 255 ? 255 : av));
                    }
                }
            }
            else
            {
                double featherDip = 1.2;
                double invFeatherDip = 1.0 / featherDip;
                double[] featherLut = null;
                if (isFeather)
                {
                    double bFrac = clampedBlend / 100.0;
                    double halfMin = Math.Min(innerHalfW, innerHalfH);
                    featherDip = (clampedBlend <= 0) ? 2.2 : Math.Max(3.2, halfMin * (0.05 + 0.60 * bFrac));
                    invFeatherDip = 1.0 / featherDip;
                    double falloffPow = 1.0 + 0.42 * bFrac;
                    featherLut = new double[257];
                    for (int i = 0; i <= 256; i++)
                    {
                        double tt = i / 256.0;
                        double sm = tt * tt * (3.0 - 2.0 * tt);
                        featherLut[i] = Math.Pow(sm, falloffPow);
                    }
                }

                double[] meniscusXLut = new double[bw];
                double invInnerHalfW = 1.0 / Math.Max(1.0, innerHalfW);
                for (int x = 0; x < bw; x++)
                {
                    double xNorm = Math.Min(1.0, Math.Abs((x + 0.5) * dipPerPxX - wDip * 0.5) * invInnerHalfW);
                    double x2 = xNorm * xNorm;
                    meniscusXLut[x] = Math.Max(0.0, 1.0 - x2 * x2 * 0.58);
                }

                double halfWDip = wDip * 0.5;
                double halfHDip = hDip * 0.5;
                for (int y = 0; y < bh; y++)
                {
                    double sy = (y + 0.5) * dipPerPxY - halfHDip;
                    double py = Math.Abs(sy);
                    double dy = py - by;
                    double qy = (dy > 0.0) ? dy : 0.0;
                    double qySq = qy * qy;
                    double signY = (sy < 0.0) ? -1.0 : 1.0;

                    double yFrac = Math.Max(0.0, Math.Min(1.0, ((y + 0.5) * dipPerPxY - insetDip) / Math.Max(1.0, hDip - insetDip * 2.0)));
                    double skyLift = (1.0 - yFrac) * (1.0 - yFrac) * 0.24;
                    double botBounce = (yFrac > 0.76) ? ((yFrac - 0.76) / 0.24) : 0.0;
                    botBounce = botBounce * botBounce * 0.28;

                    double meniscusY = 0.0;
                    if (yFrac < 0.34)
                    {
                        double mt = 1.0 - (yFrac / 0.34);
                        meniscusY = mt * mt * mt;
                    }

                    int rowBase = y * stride;
                    for (int x = 0; x < bw; x++)
                    {
                        double sx = (x + 0.5) * dipPerPxX - halfWDip;
                        double px = Math.Abs(sx);
                        double dx = px - bx;
                        double signX = (sx < 0.0) ? -1.0 : 1.0;

                        double sdf;
                        double nx, ny;
                        bool isCorner = (dx > 0.0 && qy > 0.0);
                        if (isCorner)
                        {
                            double len = Math.Sqrt(dx * dx + qySq);
                            sdf = len - radDip;
                            double invLen = (len > 1e-5) ? (1.0 / len) : 0.0;
                            nx = signX * dx * invLen;
                            ny = signY * qy * invLen;
                        }
                        else if (dx > dy)
                        {
                            sdf = dx - radDip;
                            nx = signX;
                            ny = 0.0;
                        }
                        else
                        {
                            sdf = dy - radDip;
                            nx = 0.0;
                            ny = signY;
                        }

                        double distInside = -sdf;
                        if (distInside <= 0.0) continue;

                        double edgeMask;
                        if (isFeather)
                        {
                            if (distInside >= featherDip) edgeMask = 1.0;
                            else
                            {
                                int li = (int)(distInside * invFeatherDip * 256.0);
                                if (li < 0) li = 0; else if (li > 256) li = 256;
                                edgeMask = featherLut[li];
                            }
                        }
                        else
                        {
                            edgeMask = (distInside >= aaDip) ? 1.0 : (distInside / aaDip);
                        }

                        double fresnel = 0.0;
                        if (distInside < rimBandDip)
                        {
                            double ft = 1.0 - (distInside * invRimBandDip);
                            fresnel = ft * ft * ft;
                        }

                        double meniscus = meniscusY * meniscusXLut[x] * 0.44 * specStrength;
                        double diagPos = (x * invBw) * 0.85 + yFrac * 0.45;
                        double diagBand = 1.0 - Math.Abs(diagPos - 0.34) * 3.8;
                        double diagSheen = (diagBand > 0.0) ? (diagBand * diagBand * 0.11 * specStrength) : 0.0;

                        double keyLight = Math.Max(0.0, -nx * 0.52 - ny * 0.85);
                        double exitCaustic = Math.Max(0.0, nx * 0.48 + ny * 0.88);
                        double cornerGlint = isCorner ? (Math.Max(keyLight * keyLight, exitCaustic * exitCaustic) * 0.45) : 0.0;
                        double rimDir = 0.30 + 0.78 * keyLight + 0.56 * exitCaustic + cornerGlint;

                        double recess = 0.0;
                        if (distInside > bevelWidthDip && distInside < recessEndDip)
                        {
                            double rt = (distInside - bevelWidthDip) / Math.Max(0.5, recessEndDip - bevelWidthDip);
                            double bell = 4.0 * rt * (1.0 - rt);
                            recess = bell * (0.10 + 0.14 * Math.Max(0.0, ny * 0.65 + nx * 0.35)) * specStrength;
                        }

                        double bevel = 0.0;
                        double prismMask = 0.0;
                        if (isFeather)
                        {
                            double haloCenter = Math.Min(rimBandDip * 0.62, Math.Max(bevelWidthDip * 1.1, featherDip * 0.52));
                            double haloDist = Math.Abs(distInside - haloCenter) / Math.Max(1.8, rimBandDip * 0.28);
                            if (haloDist < 1.0)
                            {
                                double h = 1.0 - haloDist;
                                bevel = h * h * 0.76 * rimDir * specStrength;
                                prismMask = h * h * 0.44 * specStrength;
                            }
                        }
                        else
                        {
                            if (distInside < bevelWidthDip)
                            {
                                double bt = 1.0 - (distInside / bevelWidthDip);
                                bevel = Math.Sqrt(bt) * 0.96 * rimDir * specStrength;
                            }
                            else if (distInside < innerSpecDip)
                            {
                                double it = 1.0 - ((distInside - bevelWidthDip) / Math.Max(0.5, innerSpecDip - bevelWidthDip));
                                bevel = it * it * 0.26 * rimDir * specStrength;
                            }
                            if (distInside < prismWidthDip)
                            {
                                double pt = 1.0 - (distInside / prismWidthDip);
                                prismMask = pt * pt * (isCorner ? 0.62 : 0.36) * specStrength;
                            }
                        }

                        double prismPhase = nx * 0.78 - ny * 0.48 + ((x * invBw) - 0.5) * 0.35;
                        double cyanLobe = Math.Max(0.0, Math.Min(1.2, prismPhase));
                        double violetLobe = Math.Max(0.0, Math.Min(1.2, -prismPhase));
                        double dispR = (-26.0 * cyanLobe + 42.0 * violetLobe) * prismMask;
                        double dispG = (28.0 * cyanLobe - 6.0 * violetLobe) * prismMask;
                        double dispB = (56.0 * cyanLobe + 50.0 * violetLobe) * prismMask;

                        double whiteMix = Math.Min(0.92, meniscus + diagSheen + fresnel * (0.34 + 0.26 * rimDir) * specStrength + botBounce * 0.36 + skyLift * 0.24);
                        double cr = baseR * (1.0 - whiteMix) + 255.0 * whiteMix;
                        double cg = baseG * (1.0 - whiteMix) + 255.0 * whiteMix;
                        double cb = baseB * (1.0 - whiteMix) + 255.0 * whiteMix;

                        cr = cr * (1.0 - recess) + dispR;
                        cg = cg * (1.0 - recess) + dispG;
                        cb = cb * (1.0 - recess) + dispB;

                        if (bevel > 0.001)
                        {
                            double rimR = isCustom ? (cbr * 0.62 + 255.0 * 0.38) : 255.0;
                            double rimG = isCustom ? (cbg * 0.62 + 255.0 * 0.38) : 255.0;
                            double rimB = isCustom ? (cbb * 0.62 + 255.0 * 0.38) : 255.0;
                            double bMix = Math.Min(0.97, bevel);
                            cr = cr * (1.0 - bMix) + (rimR + dispR * 0.45) * bMix;
                            cg = cg * (1.0 - bMix) + (rimG + dispG * 0.45) * bMix;
                            cb = cb * (1.0 - bMix) + (rimB + dispB * 0.45) * bMix;
                        }

                        double alphaBoost = fresnel * 78.0 * specStrength + meniscus * 58.0 + diagSheen * 48.0 + bevel * 195.0 + botBounce * 32.0;
                        double aOut = Math.Min(253.0, coreAlpha + alphaBoost) * edgeMask;
                        double premul = aOut * (1.0 / 255.0);

                        int bv = (int)(cb * premul + 0.5);
                        int gv = (int)(cg * premul + 0.5);
                        int rv = (int)(cr * premul + 0.5);
                        int av = (int)(aOut + 0.5);

                        int idx = rowBase + x * 4;
                        pixels[idx]     = (byte)(bv < 0 ? 0 : (bv > 255 ? 255 : bv));
                        pixels[idx + 1] = (byte)(gv < 0 ? 0 : (gv > 255 ? 255 : gv));
                        pixels[idx + 2] = (byte)(rv < 0 ? 0 : (rv > 255 ? 255 : rv));
                        pixels[idx + 3] = (byte)(av < 0 ? 0 : (av > 255 ? 255 : av));
                    }
                }
            }

            BitmapSource bmp = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            bmp.Freeze();
            ImageBrush brush = new ImageBrush(bmp);
            brush.Stretch = Stretch.Fill;
            brush.Freeze();

            if (!fastDraft)
            {
                if (_liquidBrushCache.Count >= 24 && _liquidCacheOrder.Count > 0)
                {
                    string oldest = _liquidCacheOrder.Dequeue();
                    _liquidBrushCache.Remove(oldest);
                }
                _liquidBrushCache[cacheKey] = brush;
                _liquidCacheOrder.Enqueue(cacheKey);
            }
            return brush;
        }
    }
}
