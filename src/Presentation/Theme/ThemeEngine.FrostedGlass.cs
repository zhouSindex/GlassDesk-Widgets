using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MediaBrush = System.Windows.Media.Brush;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public static partial class ThemeEngine
    {

        public static ImageBrush GetFrostedNoiseBrush()
        {
            if (_cachedNoiseBrush != null) return _cachedNoiseBrush;
            try
            {
                int w = 64, h = 64;
                byte[] pixels = new byte[w * h * 4];
                Random rng = new Random(20261206);
                for (int i = 0; i < w * h; i++)
                {
                    byte lum = (byte)rng.Next(215, 256);
                    byte alpha = (byte)rng.Next(4, 15);
                    double p = alpha / 255.0;
                    int idx = i * 4;
                    pixels[idx] = (byte)(lum * p);
                    pixels[idx + 1] = (byte)(lum * p);
                    pixels[idx + 2] = (byte)(lum * p);
                    pixels[idx + 3] = alpha;
                }
                BitmapSource bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, pixels, w * 4);
                bmp.Freeze();
                ImageBrush ib = new ImageBrush(bmp);
                ib.TileMode = TileMode.Tile;
                ib.Viewport = new Rect(0, 0, 64, 64);
                ib.ViewportUnits = BrushMappingMode.Absolute;
                ib.Freeze();
                _cachedNoiseBrush = ib;
                return ib;
            }
            catch
            {
                return null;
            }
        }

        public static MediaBrush BuildFeatheredGlassBrush(
            double widthDip,
            double heightDip,
            double cornerRadiusDip,
            byte r,
            byte g,
            byte b,
            int opacityPercent,
            int featherBlend)
        {
            return BuildFeatheredGlassBrush(widthDip, heightDip, cornerRadiusDip, r, g, b, opacityPercent, featherBlend, false);
        }

        public static MediaBrush BuildFeatheredGlassBrush(
            double widthDip,
            double heightDip,
            double cornerRadiusDip,
            byte r,
            byte g,
            byte b,
            int opacityPercent,
            int featherBlend,
            bool fastDraft)
        {
            int pct = Math.Max(0, Math.Min(100, opacityPercent));
            if (pct <= 0)
            {
                return HitTestTransparentBrush;
            }

            double wDip = Math.Max(40.0, widthDip);
            double hDip = Math.Max(40.0, heightDip);
            int clampedBlend = Math.Max(0, Math.Min(100, featherBlend));
            double resScale = (fastDraft || RenderPerformance.SmoothMode) ? 0.28 : 0.45;
            int bw = Math.Max(28, (int)Math.Round(wDip * resScale));
            int bh = Math.Max(20, (int)Math.Round(hDip * resScale));
            int rKey = (int)Math.Round(cornerRadiusDip * 2.0);

            string cacheKey = string.Concat(
                bw.ToString(), "x", bh.ToString(), "|", rKey.ToString(), "|",
                r.ToString(), ",", g.ToString(), ",", b.ToString(), "|",
                pct.ToString(), "|", clampedBlend.ToString());

            MediaBrush cached;
            if (_featherBrushCache.TryGetValue(cacheKey, out cached))
            {
                return cached;
            }

            // Smooth continuous core opacity spanning 1%..100%
            double maxAlpha = Math.Min(255.0, Math.Round(pct * 2.65));
            double minDim = Math.Min(wDip, hDip);

            // Smooth continuous feather blend spanning 0%..100% proportionally to component size!
            double bFrac = clampedBlend / 100.0;
            double halfMin = minDim * 0.5;
            double featherDip = (clampedBlend <= 0) ? 1.5 : Math.Max(2.0, halfMin * (0.08 + 0.92 * bFrac));
            double falloffPow = 1.0 + 0.56 * bFrac;
            double peakScale = (bFrac > 0.78) ? (1.0 - 0.10 * ((bFrac - 0.78) / 0.22)) : 1.0;
            maxAlpha *= peakScale;

            // Precompute 256-entry smoothstep^falloffPow LUT (~10x faster than per-pixel Math.Pow!)
            double[] alphaLut = new double[257];
            for (int i = 0; i <= 256; i++)
            {
                double tt = i / 256.0;
                double sm = tt * tt * (3.0 - 2.0 * tt);
                alphaLut[i] = Math.Pow(sm, falloffPow);
            }

            double scaleX = bw / wDip;
            double scaleY = bh / hDip;
            double scaleAvg = (scaleX + scaleY) * 0.5;

            double halfW = bw * 0.5;
            double halfH = bh * 0.5;
            double radPx = Math.Max(0.0, Math.Min(Math.Min(halfW, halfH), cornerRadiusDip * scaleAvg));
            double featherPx = Math.Max(2.0, featherDip * scaleAvg);
            double invFeatherPx = 1.0 / featherPx;
            double bx = Math.Max(0.0, halfW - radPx);
            double by = Math.Max(0.0, halfH - radPx);
            bool addGrain = !fastDraft && RenderPerformance.AllowGrainAndRefraction;

            byte[] pixels = new byte[bw * bh * 4];
            int stride = bw * 4;
            for (int y = 0; y < bh; y++)
            {
                double py = Math.Abs((y + 0.5) - halfH);
                double dy = py - by;
                double topFactor = 1.0 - (double)y / bh;
                double vGrad = 1.0 + 0.10 * topFactor; // gentle top glass highlight
                double cr = Math.Min(255.0, r * vGrad + 8.0 * topFactor);
                double cg = Math.Min(255.0, g * vGrad + 8.0 * topFactor);
                double cb = Math.Min(255.0, b * vGrad + 8.0 * topFactor);
                double qy = (dy > 0.0) ? dy : 0.0;
                double qySq = qy * qy;

                int rowBase = y * stride;
                for (int x = 0; x < bw; x++)
                {
                    double px = Math.Abs((x + 0.5) - halfW);
                    double dx = px - bx;

                    double sdf;
                    if (dx > 0.0 && qy > 0.0)
                    {
                        sdf = Math.Sqrt(dx * dx + qySq) - radPx;
                    }
                    else
                    {
                        sdf = (dx > dy ? dx : dy) - radPx;
                    }

                    // Inset by 0.75px so the very outermost pixel ring is strictly 0% alpha (zero seam)
                    double distInside = -sdf - 0.75;
                    if (distInside <= 0.0) continue;

                    double alphaFactor;
                    if (distInside >= featherPx)
                    {
                        alphaFactor = 1.0;
                    }
                    else
                    {
                        int lutIdx = (int)(distInside * invFeatherPx * 256.0);
                        if (lutIdx < 0) lutIdx = 0;
                        else if (lutIdx > 256) lutIdx = 256;
                        alphaFactor = alphaLut[lutIdx];
                    }

                    double grain = 0.0;
                    if (addGrain)
                    {
                        int hash = ((x * 73856093) ^ (y * 19349663)) & 255;
                        grain = ((hash * (1.0 / 255.0)) - 0.5) * 10.0 * alphaFactor;
                    }

                    double aOut = maxAlpha * alphaFactor;
                    double premul = aOut * (1.0 / 255.0);

                    int bv = (int)((cb + grain) * premul + 0.5);
                    int gv = (int)((cg + grain) * premul + 0.5);
                    int rv = (int)((cr + grain) * premul + 0.5);
                    int av = (int)(aOut + 0.5);

                    int idx = rowBase + x * 4;
                    pixels[idx]     = (byte)(bv < 0 ? 0 : (bv > 255 ? 255 : bv));
                    pixels[idx + 1] = (byte)(gv < 0 ? 0 : (gv > 255 ? 255 : gv));
                    pixels[idx + 2] = (byte)(rv < 0 ? 0 : (rv > 255 ? 255 : rv));
                    pixels[idx + 3] = (byte)(av < 0 ? 0 : (av > 255 ? 255 : av));
                }
            }

            BitmapSource bmp = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            bmp.Freeze();
            ImageBrush brush = new ImageBrush(bmp);
            brush.Stretch = Stretch.Fill;
            brush.Freeze();

            if (!fastDraft)
            {
                if (_featherBrushCache.Count >= 24 && _featherCacheOrder.Count > 0)
                {
                    string oldest = _featherCacheOrder.Dequeue();
                    _featherBrushCache.Remove(oldest);
                }
                _featherBrushCache[cacheKey] = brush;
                _featherCacheOrder.Enqueue(cacheKey);
            }
            return brush;
        }

        public static MediaBrush BuildCustomRadiusGlassBackground(byte r, byte g, byte b, int opacityPercent, string borderMode, int featherBlend)
        {
            int pct = Math.Max(0, Math.Min(100, opacityPercent));
            if (pct <= 0)
            {
                return HitTestTransparentBrush;
            }

            byte baseAlpha = (byte)Math.Max(1, Math.Min(255, Math.Round(pct * 2.55)));

            byte hiR = (byte)Math.Min(255, r + 34);
            byte hiG = (byte)Math.Min(255, g + 34);
            byte hiB = (byte)Math.Min(255, b + 34);

            bool isFeather = string.Equals(borderMode, "feather", StringComparison.OrdinalIgnoreCase);
            if (isFeather)
            {
                double edgeScale = (featherBlend == 30) ? 0.55 : ((featherBlend == 55) ? 0.25 : ((featherBlend == 80) ? 0.08 : 0.0));
                byte centerA = (byte)Math.Min(205, Math.Round(baseAlpha * 1.12));
                byte edgeA = (byte)Math.Round(baseAlpha * edgeScale);
                RadialGradientBrush rad = new RadialGradientBrush
                {
                    Center = new MediaPoint(0.5, 0.5),
                    GradientOrigin = new MediaPoint(0.5, 0.45),
                    RadiusX = 0.58,
                    RadiusY = 0.64
                };
                rad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(centerA, hiR, hiG, hiB), 0.0));
                rad.GradientStops.Add(new GradientStop(MediaColor.FromArgb((byte)Math.Round((centerA + edgeA) * 0.55), r, g, b), 0.66));
                rad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(edgeA, r, g, b), 1.0));
                rad.Freeze();
                return rad;
            }

            LinearGradientBrush grad = new LinearGradientBrush
            {
                StartPoint = new MediaPoint(0, 0),
                EndPoint = new MediaPoint(0, 1)
            };
            grad.GradientStops.Add(new GradientStop(MediaColor.FromArgb((byte)Math.Min(230, baseAlpha + 20), hiR, hiG, hiB), 0.0));
            grad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(baseAlpha, r, g, b), 0.55));
            grad.GradientStops.Add(new GradientStop(MediaColor.FromArgb((byte)Math.Min(230, baseAlpha + 10), (byte)(r * 0.92), (byte)(g * 0.92), (byte)(b * 0.95)), 1.0));
            grad.Freeze();
            return grad;
        }

        /// <summary>
        /// Renders a frosted-glass open horizontal ribbon ("sideless" border mode):
        /// two crisp parallel top &amp; bottom glass rims with ZERO left/right vertical walls,
        /// smoothly fading out into the wallpaper at both horizontal ends.
        /// </summary>
        public static MediaBrush BuildSidelessFrostedBrush(
            double widthDip,
            double heightDip,
            byte r,
            byte g,
            byte b,
            int opacityPercent,
            int featherBlend,
            bool isDark,
            bool fastDraft)
        {
            int pct = Math.Max(0, Math.Min(100, opacityPercent));
            if (pct <= 0) return HitTestTransparentBrush;

            double wDip = Math.Max(40.0, widthDip);
            double hDip = Math.Max(24.0, heightDip);
            int clampedBlend = Math.Max(0, Math.Min(100, featherBlend));
            double resScale = (fastDraft || RenderPerformance.SmoothMode) ? 0.34 : 0.70;
            int bw = Math.Max(36, Math.Min(1100, (int)Math.Round(wDip * resScale)));
            int bh = Math.Max(24, Math.Min(680, (int)Math.Round(hDip * resScale)));

            string cacheKey = string.Concat(
                "SF|", bw.ToString(), "x", bh.ToString(), "|",
                r.ToString(), ",", g.ToString(), ",", b.ToString(), "|",
                pct.ToString(), "|", clampedBlend.ToString(), "|", isDark ? "1" : "0");

            MediaBrush cached;
            if (_featherBrushCache.TryGetValue(cacheKey, out cached)) return cached;

            double opFrac = pct / 100.0;
            double baseAlpha = Math.Min(235.0, Math.Round(pct * 2.48));
            double fadeDip = Math.Max(14.0, wDip * GetSidelessFadeFraction(clampedBlend));
            double scaleX = bw / wDip;
            double scaleY = bh / hDip;
            double fadePx = Math.Max(4.0, fadeDip * scaleX);
            double invFadePx = 1.0 / fadePx;
            double rimTopPx = Math.Max(2.35, 2.55 * scaleY);
            double rimBotPx = Math.Max(2.15, 2.30 * scaleY);
            double padY = 1.0; // strict 0-alpha top/bottom outermost pixel ring for silky AA
            bool addGrain = !fastDraft && RenderPerformance.AllowGrainAndRefraction;

            // Precompute horizontal smoothstep fade LUT (x=0 and x=bw-1 strictly 0 alpha!)
            double[] xFade = new double[bw];
            for (int x = 0; x < bw; x++)
            {
                double distEdge = Math.Min(x + 0.5, bw - (x + 0.5)) - 1.0;
                if (distEdge <= 0.0) { xFade[x] = 0.0; continue; }
                if (distEdge >= fadePx) { xFade[x] = 1.0; continue; }
                double t = distEdge * invFadePx;
                double sm = t * t * (3.0 - 2.0 * t);
                xFade[x] = sm * Math.Pow(sm, 0.25);
            }

            double hiR = Math.Min(255.0, r + 30.0);
            double hiG = Math.Min(255.0, g + 30.0);
            double hiB = Math.Min(255.0, b + 32.0);
            double rimBaseA = isDark ? (95.0 + opFrac * 110.0) : (120.0 + opFrac * 115.0);

            byte[] pixels = new byte[bw * bh * 4];
            int stride = bw * 4;
            for (int y = 0; y < bh; y++)
            {
                double yc = y + 0.5;
                double dTop = yc - padY;
                double dBot = (bh - padY) - yc;
                if (dTop <= 0.0 || dBot <= 0.0) continue;

                double vAA = 1.0;
                if (dTop < 1.0) vAA = dTop;
                else if (dBot < 1.0) vAA = dBot;

                double yFrac = dTop / Math.Max(1.0, bh - padY * 2.0);
                double cr = hiR * (1.0 - yFrac * 0.85) + r * (yFrac * 0.85);
                double cg = hiG * (1.0 - yFrac * 0.85) + g * (yFrac * 0.85);
                double cb = hiB * (1.0 - yFrac * 0.85) + b * (yFrac * 0.85);
                double rowAlpha = baseAlpha * (1.06 - 0.10 * yFrac);

                // Crisp parallel top & bottom glass edge hairlines (zero vertical side borders!)
                double rimMix = 0.0;
                double rimAlphaBoost = 0.0;
                if (dTop < rimTopPx)
                {
                    double rt = 1.0 - (dTop / rimTopPx);
                    rimMix = Math.Sqrt(rt) * 0.84;
                    rimAlphaBoost = rimBaseA * Math.Sqrt(rt);
                }
                else if (dBot < rimBotPx)
                {
                    double rb = 1.0 - (dBot / rimBotPx);
                    rimMix = Math.Sqrt(rb) * 0.68;
                    rimAlphaBoost = rimBaseA * 0.82 * Math.Sqrt(rb);
                }
                // Subtle soft inner reflection band just below top line
                else if (dTop < rimTopPx * 6.0)
                {
                    double gt = 1.0 - ((dTop - rimTopPx) / (rimTopPx * 5.0));
                    rimMix = gt * gt * 0.16;
                }

                double rr = cr * (1.0 - rimMix) + 255.0 * rimMix;
                double gg = cg * (1.0 - rimMix) + 255.0 * rimMix;
                double bb = cb * (1.0 - rimMix) + 255.0 * rimMix;
                double ra = Math.Min(250.0, rowAlpha + rimAlphaBoost) * vAA;

                int rowBase = y * stride;
                for (int x = 0; x < bw; x++)
                {
                    double xf = xFade[x];
                    if (xf <= 0.0) continue;

                    double grain = 0.0;
                    if (addGrain && rimMix < 0.25)
                    {
                        int hash = ((x * 73856093) ^ (y * 19349663)) & 255;
                        grain = ((hash * (1.0 / 255.0)) - 0.5) * 9.0 * xf;
                    }

                    double aOut = ra * xf;
                    double premul = aOut * (1.0 / 255.0);
                    int bv = (int)((bb + grain) * premul + 0.5);
                    int gv = (int)((gg + grain) * premul + 0.5);
                    int rv = (int)((rr + grain) * premul + 0.5);
                    int av = (int)(aOut + 0.5);

                    int idx = rowBase + x * 4;
                    pixels[idx]     = (byte)(bv < 0 ? 0 : (bv > 255 ? 255 : bv));
                    pixels[idx + 1] = (byte)(gv < 0 ? 0 : (gv > 255 ? 255 : gv));
                    pixels[idx + 2] = (byte)(rv < 0 ? 0 : (rv > 255 ? 255 : rv));
                    pixels[idx + 3] = (byte)(av < 0 ? 0 : (av > 255 ? 255 : av));
                }
            }

            BitmapSource bmp = BitmapSource.Create(bw, bh, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
            bmp.Freeze();
            ImageBrush brush = new ImageBrush(bmp);
            brush.Stretch = Stretch.Fill;
            brush.Freeze();

            if (!fastDraft)
            {
                if (_featherBrushCache.Count >= 24 && _featherCacheOrder.Count > 0)
                {
                    _featherBrushCache.Remove(_featherCacheOrder.Dequeue());
                }
                _featherBrushCache[cacheKey] = brush;
                _featherCacheOrder.Enqueue(cacheKey);
            }
            return brush;
        }
    }
}
