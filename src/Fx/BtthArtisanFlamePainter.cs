using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    /// <summary>
    /// High-craft procedural pixel-shaded volumetric Fire Lotus baker (shared by both the Docked Fire Lotus
    /// and the Cinema Triple Celestial Array side-profile Fire Lotus descent):
    /// - 23 layered recurved S-curved flame petals with sharp crystal venation (RidgeFBM + harmonic mid-ribs)
    /// - Blazing incandescent white-gold chalice heart with 18 luminous golden stamen filaments &amp; floating pollen sparks
    /// - Radiant molten-gold inner bellies transitioning into electric royal-violet &amp; sapphire curling flame tips
    /// - Swept turbulent violet-blue &amp; molten-gold side flame tendrils + sculpted forged-gold 3-petal calyx clasp
    /// - Filmic ACES-style highlight compression into strictly valid premultiplied Pbgra32 (zero external assets).
    /// </summary>
    internal static class BtthArtisanFlamePainter
    {
        private const double PI = Math.PI;

        private static double Clamp01(double v) { return v < 0.0 ? 0.0 : (v > 1.0 ? 1.0 : v); }
        private static double Smooth(double a, double b, double x)
        {
            double u = Clamp01((x - a) / (b - a));
            return u * u * (3.0 - 2.0 * u);
        }
        private static double Gauss(double x, double s)
        {
            double v = x / s;
            return (v > 4.0 || v < -4.0) ? 0.0 : Math.Exp(-v * v);
        }
        private static double Lerp(double a, double b, double t) { return a + (b - a) * t; }

        private static double Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 ^ y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                h = h ^ (h >> 16);
                return (h & 65535u) / 32768.0 - 1.0;
            }
        }

        private static double Noise(double x, double y)
        {
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
            double fx = x - i, fy = y - j;
            fx = fx * fx * (3.0 - 2.0 * fx);
            fy = fy * fy * (3.0 - 2.0 * fy);
            double n00 = Hash(i, j);
            double n10 = Hash(i + 1, j);
            double n01 = Hash(i, j + 1);
            double n11 = Hash(i + 1, j + 1);
            return (n00 * (1.0 - fx) + n10 * fx) * (1.0 - fy) + (n01 * (1.0 - fx) + n11 * fx) * fy;
        }

        private static double Fbm(double x, double y, int octaves)
        {
            double sum = 0.0, amp = 0.55;
            for (int i = 0; i < octaves; i++)
            {
                sum += Noise(x, y) * amp;
                double nx = x * 1.82 + y * 0.94 + 19.3;
                double ny = -x * 0.94 + y * 1.82 + 7.7;
                x = nx; y = ny;
                amp *= 0.52;
            }
            return sum;
        }

        private static double RidgeFbm(double x, double y, int octaves)
        {
            double sum = 0.0, amp = 0.56, norm = 0.0;
            for (int i = 0; i < octaves; i++)
            {
                double r = 1.0 - Math.Abs(Noise(x, y));
                sum += r * r * amp;
                norm += amp;
                double nx = x * 1.94 + y * 0.88 + 13.7;
                double ny = -x * 0.88 + y * 1.94 + 29.1;
                x = nx; y = ny;
                amp *= 0.52;
            }
            return sum / Math.Max(0.001, norm);
        }

        private static int Clamp255(double v) { return v <= 0.0 ? 0 : (v >= 255.0 ? 255 : (int)(v + 0.5)); }

        private static void FilmicRgb(double r, double g, double b, out double oR, out double oG, out double oB)
        {
            r = Math.Max(0.0, r); g = Math.Max(0.0, g); b = Math.Max(0.0, b);
            double peak = Math.Max(r, Math.Max(g, b));
            if (peak > 0.88)
            {
                double compressed = 0.88 + 0.12 * Math.Tanh((peak - 0.88) * 1.55);
                double k = compressed / peak;
                r *= k; g *= k; b *= k;
            }
            oR = Clamp01(r); oG = Clamp01(g); oB = Clamp01(b);
        }

        private struct LotusPetalSpec
        {
            public double X0, Y0, X1, Y1, X2, Y2, X3, Y3;
            public double MaxHalfW;
            public double BellyT;
            public double TipSharp;
            public int Style; // 0=outer violet-sapphire wing, 1=mid violet-tipped gold, 2=inner molten gold, 3=front chalice heart
            public double Seed;
            public double Opacity;
        }

        private struct SampledCurve
        {
            public double[] X;
            public double[] Y;
            public double MinX, MaxX, MinY, MaxY;
        }

        private static void EvalCubic(
            double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3,
            double t, out double ox, out double oy)
        {
            double mt = 1.0 - t;
            double mt2 = mt * mt, t2 = t * t;
            ox = mt2 * mt * x0 + 3.0 * mt2 * t * x1 + 3.0 * mt * t2 * x2 + t2 * t * x3;
            oy = mt2 * mt * y0 + 3.0 * mt2 * t * y1 + 3.0 * mt * t2 * y2 + t2 * t * y3;
        }

        private static SampledCurve PreSamplePetal(LotusPetalSpec s, int steps)
        {
            SampledCurve sc = new SampledCurve
            {
                X = new double[steps + 1],
                Y = new double[steps + 1],
                MinX = 1e9, MaxX = -1e9, MinY = 1e9, MaxY = -1e9
            };
            double pad = s.MaxHalfW + 0.14;
            for (int i = 0; i <= steps; i++)
            {
                double t = (double)i / steps;
                double px, py;
                EvalCubic(s.X0, s.Y0, s.X1, s.Y1, s.X2, s.Y2, s.X3, s.Y3, t, out px, out py);
                sc.X[i] = px; sc.Y[i] = py;
                if (px - pad < sc.MinX) sc.MinX = px - pad;
                if (px + pad > sc.MaxX) sc.MaxX = px + pad;
                if (py - pad < sc.MinY) sc.MinY = py - pad;
                if (py + pad > sc.MaxY) sc.MaxY = py + pad;
            }
            return sc;
        }

        private static double ClosestCurvePoint(SampledCurve sc, double px, double py, out double bestT, out double signedDist)
        {
            int segs = sc.X.Length - 1;
            double bestD2 = 1e9;
            bestT = 0.0;
            signedDist = 0.0;
            for (int i = 0; i < segs; i++)
            {
                double ax = sc.X[i], ay = sc.Y[i];
                double vx = sc.X[i + 1] - ax, vy = sc.Y[i + 1] - ay;
                double v2 = vx * vx + vy * vy;
                double proj = (v2 > 1e-8) ? Clamp01(((px - ax) * vx + (py - ay) * vy) / v2) : 0.0;
                double cx = ax + vx * proj;
                double cy = ay + vy * proj;
                double dx = px - cx, dy = py - cy;
                double d2 = dx * dx + dy * dy;
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    bestT = (i + proj) / segs;
                    double cross = vx * dy - vy * dx;
                    signedDist = (cross >= 0.0) ? Math.Sqrt(d2) : -Math.Sqrt(d2);
                }
            }
            return Math.Sqrt(bestD2);
        }

        private static void PaintCurvedTendril(
            double[] rBuf, double[] gBuf, double[] bBuf, double[] aBuf,
            int pxW, int pxH, double ox, double oy, double scaleX, double scaleY,
            double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3,
            double baseHalfW, double tipHalfW, double intensity,
            double rBase, double gBase, double bBase,
            double rTip, double gTip, double bTip,
            double turbAmp, double seed)
        {
            const int segs = 28;
            double[] cx = new double[segs + 1];
            double[] cy = new double[segs + 1];
            double minX = 1e9, maxX = -1e9, minY = 1e9, maxY = -1e9;
            double pad = baseHalfW * 4.2 + turbAmp * 2.5 + 0.08;
            for (int i = 0; i <= segs; i++)
            {
                double t = (double)i / segs;
                EvalCubic(x0, y0, x1, y1, x2, y2, x3, y3, t, out cx[i], out cy[i]);
                if (cx[i] - pad < minX) minX = cx[i] - pad;
                if (cx[i] + pad > maxX) maxX = cx[i] + pad;
                if (cy[i] - pad < minY) minY = cy[i] - pad;
                if (cy[i] + pad > maxY) maxY = cy[i] + pad;
            }
            int ix0 = Math.Max(0, (int)Math.Floor(ox + minX * scaleX));
            int ix1 = Math.Min(pxW - 1, (int)Math.Ceiling(ox + maxX * scaleX));
            int iy0 = Math.Max(0, (int)Math.Floor(oy - maxY * scaleY));
            int iy1 = Math.Min(pxH - 1, (int)Math.Ceiling(oy - minY * scaleY));
            if (ix0 > ix1 || iy0 > iy1) return;

            Parallel.For(iy0, iy1 + 1, delegate(int py)
            {
                double ny = (oy - py) / scaleY;
                int row = py * pxW;
                for (int px = ix0; px <= ix1; px++)
                {
                    double nx = (px - ox) / scaleX;
                    double wx = nx + turbAmp * Fbm(nx * 4.2 + seed, ny * 4.2 + seed * 1.7, 3);
                    double wy = ny + turbAmp * Fbm(nx * 4.2 + seed * 2.3 + 11.0, ny * 4.2 - seed, 3);

                    double bestD2 = 1e9;
                    double bestU = 0.0;
                    for (int i = 0; i < segs; i++)
                    {
                        double ax = cx[i], ay = cy[i];
                        double vx = cx[i + 1] - ax, vy = cy[i + 1] - ay;
                        double v2 = vx * vx + vy * vy;
                        double proj = (v2 > 1e-8) ? Clamp01(((wx - ax) * vx + (wy - ay) * vy) / v2) : 0.0;
                        double dx = wx - (ax + vx * proj);
                        double dy = wy - (ay + vy * proj);
                        double d2 = dx * dx + dy * dy;
                        if (d2 < bestD2) { bestD2 = d2; bestU = (i + proj) / segs; }
                    }
                    double u = bestU;
                    double hw = Lerp(baseHalfW, tipHalfW, Math.Pow(u, 0.62));
                    double d = Math.Sqrt(bestD2);
                    if (d > hw * 4.0) continue;

                    double core = Gauss(d, Math.Max(0.0025, hw * 0.52));
                    double glow = Gauss(d, Math.Max(0.009, hw * 1.95)) * 0.44;
                    double fadeEnds = Smooth(0.0, 0.08, u) * Smooth(1.0, 0.64, u);
                    double fib = 0.64 + 0.52 * RidgeFbm(wx * 9.0 + seed, wy * 9.0 - u * 4.0, 3);
                    double e = (core * 0.98 + glow) * fadeEnds * intensity * fib;
                    if (e <= 0.004) continue;

                    double cr = Lerp(rBase, rTip, u);
                    double cg = Lerp(gBase, gTip, u);
                    double cb = Lerp(bBase, bTip, u);
                    double hot = core * core * fadeEnds * intensity * 0.30;
                    int idx = row + px;
                    rBuf[idx] += cr * e + Math.Min(1.0, cr * 1.18) * hot;
                    gBuf[idx] += cg * e + Math.Min(1.0, cg * 1.18) * hot;
                    bBuf[idx] += cb * e + Math.Min(1.0, cb * 1.12) * hot;
                    aBuf[idx] = Math.Min(1.0, aBuf[idx] + e * 0.88);
                }
            });
        }

        private static void PaintGoldenStamensAndClasp(
            double[] rBuf, double[] gBuf, double[] bBuf, double[] aBuf,
            int pxW, int pxH, double ox, double oy, double scaleX, double scaleY)
        {
            // 1) 22 crisp luminous white-gold stamen filaments & diamond-bright pollen orbs rising from the open chalice heart!
            for (int i = 0; i < 22; i++)
            {
                double frac = (i / 21.0) * 2.0 - 1.0; // -1..+1
                double arch = Math.Sqrt(Math.Max(0.0, 1.0 - frac * frac * 0.88));
                double hVar = 0.24 + 0.30 * arch + 0.06 * Math.Sin(i * 4.3);
                double tipX = frac * (0.36 + 0.04 * Math.Cos(i * 2.7));
                double tipY = 0.16 + hVar;
                double baseX = frac * 0.07;
                double baseY = 0.14;

                int steps = 22;
                for (int s = 0; s <= steps; s++)
                {
                    double u = (double)s / steps;
                    double sx = Lerp(baseX, tipX, u) + Math.Sin(u * PI) * frac * 0.045;
                    double sy = Lerp(baseY, tipY, Math.Pow(u, 0.82));
                    int cx = (int)Math.Round(ox + sx * scaleX);
                    int cy = (int)Math.Round(oy - sy * scaleY);
                    double e = (0.38 + 0.62 * u) * 0.78;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int py = cy + dy;
                        if ((uint)py >= (uint)pxH) continue;
                        int row = py * pxW;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int px = cx + dx;
                            if ((uint)px >= (uint)pxW) continue;
                            double w = (dx == 0 && dy == 0) ? e : (e * 0.28);
                            int idx = row + px;
                            rBuf[idx] += 1.30 * w;
                            gBuf[idx] += 1.12 * w;
                            bBuf[idx] += 0.68 * w;
                            aBuf[idx] = Math.Min(1.0, aBuf[idx] + w * 0.85);
                        }
                    }
                }

                // Crisp jewel-bright pollen star orb at each stamen tip + floating micro-sparks drifting above!
                double[] orbX = new double[] { tipX, tipX * 1.15 + Math.Sin(i * 5.1) * 0.06, tipX * 1.35 + Math.Cos(i * 3.9) * 0.08 };
                double[] orbY = new double[] { tipY, tipY + 0.09 + 0.12 * Math.Abs(Math.Cos(i * 2.9)), tipY + 0.22 + 0.16 * Math.Abs(Math.Sin(i * 4.1)) };
                double[] orbR = new double[] { 2.6, 1.7, 1.2 };
                for (int o = 0; o < 3; o++)
                {
                    if (o == 2 && (i % 2 != 0)) continue;
                    double fx = ox + orbX[o] * scaleX;
                    double fy = oy - orbY[o] * scaleY;
                    int rad = (int)Math.Ceiling(orbR[o] * 2.5);
                    int x0 = Math.Max(0, (int)fx - rad), x1 = Math.Min(pxW - 1, (int)fx + rad);
                    int y0 = Math.Max(0, (int)fy - rad), y1 = Math.Min(pxH - 1, (int)fy + rad);
                    for (int py = y0; py <= y1; py++)
                    {
                        int row = py * pxW;
                        for (int px = x0; px <= x1; px++)
                        {
                            double d = Math.Sqrt((px - fx) * (px - fx) + (py - fy) * (py - fy));
                            double g = Gauss(d, orbR[o] * 0.48) * (o == 0 ? 1.35 : 1.05) + Gauss(d, orbR[o] * 1.45) * 0.36;
                            if (g <= 0.01) continue;
                            int idx = row + px;
                            rBuf[idx] += 1.32 * g;
                            gBuf[idx] += 1.16 * g;
                            bBuf[idx] += 0.76 * g;
                            aBuf[idx] = Math.Min(1.0, aBuf[idx] + g * 0.90);
                        }
                    }
                }
            }

            // 2) Sculpted forged-gold 3-petal lotus calyx clasp directly beneath (0, -0.02) with crisp dark-bronze outline!
            int cy0 = Math.Max(0, (int)(oy - 0.16 * scaleY));
            int cy1 = Math.Min(pxH - 1, (int)(oy + 0.28 * scaleY));
            int cx0 = Math.Max(0, (int)(ox - 0.50 * scaleX));
            int cx1 = Math.Min(pxW - 1, (int)(ox + 0.50 * scaleX));
            for (int py = cy0; py <= cy1; py++)
            {
                double ny = (oy - py) / scaleY;
                int row = py * pxW;
                for (int px = cx0; px <= cx1; px++)
                {
                    double nx = (px - ox) / scaleX;
                    double ax = Math.Abs(nx);
                    // Pointed downward center diamond jewel + two sweeping sculpted golden wing sepals embracing lotus base
                    double cDiamond = (ax / 0.13) + Math.Abs(ny + 0.055) / 0.155;
                    double wingY = -0.025 + 0.16 * Smooth(0.06, 0.42, ax) - 0.05 * (ax * ax * 2.4);
                    double wingD = Math.Abs(ny - wingY) / Math.Max(0.012, 0.066 * (1.0 - Smooth(0.16, 0.46, ax)));
                    double wingMask = Smooth(1.14, 0.72, wingD) * Smooth(0.46, 0.30, ax) * Smooth(0.02, 0.09, ax);
                    double centerMask = Smooth(1.12, 0.76, cDiamond);
                    double m = Math.Max(centerMask, wingMask);
                    double outline = Smooth(1.38, 1.05, Math.Min(cDiamond, wingD)) * Smooth(0.48, 0.32, ax) * (1.0 - m);
                    if (m <= 0.01 && outline <= 0.02) continue;

                    int idx = row + px;
                    if (outline > 0.02 && aBuf[idx] > 0.05)
                    {
                        double dk = 1.0 - outline * 0.65;
                        rBuf[idx] *= dk; gBuf[idx] *= dk; bBuf[idx] *= dk;
                    }
                    if (m <= 0.01) continue;

                    double minD = Math.Min(cDiamond, wingD);
                    double ridge = Gauss(minD - 0.48, 0.22);
                    double bevel = 0.46 + 0.46 * Smooth(-0.16, 0.08, ny) + 0.52 * ridge;
                    double gr = 1.02 * bevel;
                    double gg = 0.76 * bevel;
                    double gb = 0.32 * bevel;
                    double keep = 1.0 - m * 0.94;
                    rBuf[idx] = rBuf[idx] * keep + gr * m;
                    gBuf[idx] = gBuf[idx] * keep + gg * m;
                    bBuf[idx] = bBuf[idx] * keep + gb * m;
                    aBuf[idx] = Math.Min(1.0, aBuf[idx] * (1.0 - m) + m);
                }
            }
        }

        /// <summary>
        /// Bakes the 23-petal crystalline violet-gold-sapphire side-profile Fire Lotus matching the flagship reference artwork:
        /// blazing incandescent white-gold chalice heart + 18 luminous golden stamens + intricate crystal petal veins
        /// + electric royal-violet &amp; sapphire curling flame tips + swept outer flame tendrils + forged-gold calyx clasp!
        /// </summary>
        public static BitmapSource BakeVolumetricFireLotus(double crownW, double crownH, out double padLeft, out double padTop, out double padBot)
        {
            padLeft = Math.Round(crownW * 0.56);
            padTop = Math.Round(crownH * 0.66);
            padBot = Math.Round(crownH * 0.32);

            double totalW = crownW + padLeft * 2.0;
            double totalH = crownH + padTop + padBot;

            double ss = (totalW > 460.0) ? 1.50 : 1.95;
            int pxW = Math.Max(160, Math.Min(820, (int)Math.Ceiling(totalW * ss)));
            int pxH = Math.Max(100, Math.Min(440, (int)Math.Ceiling(totalH * ss)));
            double dpi = 96.0 * (pxW / totalW);

            double ox = pxW * 0.5;
            double oy = pxH * ((crownH + padTop) / totalH);
            double scaleX = pxW * ((crownW * 0.5) / totalW);
            double scaleY = pxH * (crownH / totalH);

            int len = pxW * pxH;
            double[] rBuf = new double[len];
            double[] gBuf = new double[len];
            double[] bBuf = new double[len];
            double[] aBuf = new double[len];

            // 1. Ethereal royal-violet outer aura & rich molten-gold furnace heart radiance (strict radial fade to ZERO before bitmap border!)
            Parallel.For(0, pxH, delegate(int py)
            {
                double ny = (oy - py) / scaleY;
                double vEdge = Smooth(0.0, 0.14, (double)py / pxH) * Smooth(1.0, 0.86, (double)py / pxH);
                int row = py * pxW;
                for (int px = 0; px < pxW; px++)
                {
                    double hEdge = Smooth(0.0, 0.12, (double)px / pxW) * Smooth(1.0, 0.88, (double)px / pxW);
                    double edgeFade = hEdge * vEdge;
                    if (edgeFade <= 0.002) continue;

                    double nx = (px - ox) / scaleX;
                    double rAura = Math.Sqrt(nx * nx * 0.46 + (ny - 0.46) * (ny - 0.46) * 1.25);
                    double gAura = Gauss(rAura, 0.72) * 0.24 * Smooth(-0.16, 0.16, ny) * edgeFade;
                    double rWarm = Math.Sqrt(nx * nx * 0.96 + (ny - 0.24) * (ny - 0.24) * 1.48);
                    double gWarm = Gauss(rWarm, 0.46) * 0.46 * Smooth(-0.18, 0.08, ny) * edgeFade;
                    if (gAura + gWarm > 0.002)
                    {
                        int idx = row + px;
                        double sideCyan = Smooth(0.4, -1.1, nx);
                        rBuf[idx] = Lerp(0.50, 0.14, sideCyan) * gAura + 1.05 * gWarm;
                        gBuf[idx] = Lerp(0.16, 0.46, sideCyan) * gAura + 0.56 * gWarm;
                        bBuf[idx] = Lerp(0.96, 1.04, sideCyan) * gAura + 0.14 * gWarm;
                        aBuf[idx] = Math.Min(0.76, gAura * 0.74 + gWarm * 0.80);
                    }
                }
            });

            // 2. Sweeping outer turbulent royal-violet/sapphire & molten-gold curling flame tendrils (matching reference lotus flanks!)
            PaintCurvedTendril(rBuf, gBuf, bBuf, aBuf, pxW, pxH, ox, oy, scaleX, scaleY,
                -0.66, 0.14, -1.18, 0.28, -1.52, 0.58, -1.42, 1.02,
                0.086, 0.009, 1.02,
                0.72, 0.22, 1.00, 0.18, 0.62, 1.00, 0.038, 17.3);
            PaintCurvedTendril(rBuf, gBuf, bBuf, aBuf, pxW, pxH, ox, oy, scaleX, scaleY,
                -0.88, 0.08, -1.28, 0.16, -1.58, 0.34, -1.72, 0.62,
                0.056, 0.007, 0.86,
                0.48, 0.20, 1.00, 0.16, 0.80, 1.00, 0.030, 29.1);
            PaintCurvedTendril(rBuf, gBuf, bBuf, aBuf, pxW, pxH, ox, oy, scaleX, scaleY,
                0.66, 0.14, 1.18, 0.28, 1.50, 0.60, 1.40, 1.04,
                0.086, 0.009, 1.02,
                0.86, 0.24, 1.00, 0.36, 0.54, 1.00, 0.038, 37.9);
            PaintCurvedTendril(rBuf, gBuf, bBuf, aBuf, pxW, pxH, ox, oy, scaleX, scaleY,
                0.86, 0.06, 1.28, 0.18, 1.56, 0.38, 1.72, 0.66,
                0.056, 0.007, 0.88,
                1.00, 0.54, 0.16, 0.98, 0.80, 0.34, 0.028, 48.2);
            PaintCurvedTendril(rBuf, gBuf, bBuf, aBuf, pxW, pxH, ox, oy, scaleX, scaleY,
                -0.18, 0.86, -0.36, 1.08, -0.48, 1.24, -0.34, 1.42,
                0.044, 0.006, 0.88,
                0.96, 0.42, 0.96, 0.42, 0.42, 1.00, 0.026, 61.5);
            PaintCurvedTendril(rBuf, gBuf, bBuf, aBuf, pxW, pxH, ox, oy, scaleX, scaleY,
                0.24, 0.86, 0.46, 1.06, 0.62, 1.22, 0.50, 1.40,
                0.042, 0.006, 0.88,
                1.00, 0.62, 0.24, 0.66, 0.30, 1.00, 0.026, 73.4);

            // 3. 23-petal 4-tier crystalline Fire Lotus with sharp recurved S-flame tips & open blazing stamen chalice!
            LotusPetalSpec[] specs = new LotusPetalSpec[]
            {
                // Tier 0 (8 wide recurved outer royal-violet / electric-sapphire petals!)
                new LotusPetalSpec { X0=-0.10, Y0=0.01, X1=-0.58, Y1=0.04, X2=-1.14, Y2=0.14, X3=-1.52, Y3=0.44, MaxHalfW=0.15, BellyT=0.44, TipSharp=1.45, Style=0, Seed=1.1, Opacity=0.98 },
                new LotusPetalSpec { X0= 0.10, Y0=0.01, X1= 0.58, Y1=0.04, X2= 1.14, Y2=0.14, X3= 1.52, Y3=0.44, MaxHalfW=0.15, BellyT=0.44, TipSharp=1.45, Style=0, Seed=2.3, Opacity=0.98 },
                new LotusPetalSpec { X0=-0.08, Y0=0.02, X1=-0.50, Y1=0.16, X2=-0.98, Y2=0.42, X3=-1.30, Y3=0.84, MaxHalfW=0.18, BellyT=0.44, TipSharp=1.38, Style=0, Seed=3.7, Opacity=0.98 },
                new LotusPetalSpec { X0= 0.08, Y0=0.02, X1= 0.50, Y1=0.16, X2= 0.98, Y2=0.42, X3= 1.30, Y3=0.84, MaxHalfW=0.18, BellyT=0.44, TipSharp=1.38, Style=0, Seed=4.9, Opacity=0.98 },
                new LotusPetalSpec { X0=-0.05, Y0=0.03, X1=-0.36, Y1=0.34, X2=-0.68, Y2=0.72, X3=-0.86, Y3=1.14, MaxHalfW=0.18, BellyT=0.43, TipSharp=1.36, Style=0, Seed=5.5, Opacity=0.98 },
                new LotusPetalSpec { X0= 0.05, Y0=0.03, X1= 0.36, Y1=0.34, X2= 0.68, Y2=0.72, X3= 0.86, Y3=1.14, MaxHalfW=0.18, BellyT=0.43, TipSharp=1.36, Style=0, Seed=6.8, Opacity=0.98 },
                new LotusPetalSpec { X0=-0.02, Y0=0.04, X1=-0.18, Y1=0.48, X2=-0.32, Y2=0.94, X3=-0.36, Y3=1.28, MaxHalfW=0.17, BellyT=0.44, TipSharp=1.40, Style=0, Seed=7.1, Opacity=0.97 },
                new LotusPetalSpec { X0= 0.02, Y0=0.04, X1= 0.18, Y1=0.48, X2= 0.32, Y2=0.94, X3= 0.36, Y3=1.28, MaxHalfW=0.17, BellyT=0.44, TipSharp=1.40, Style=0, Seed=8.4, Opacity=0.97 },

                // Tier 1 (7 mid sculpted molten-amber petals with crisp royal-violet curling flame tips!)
                new LotusPetalSpec { X0=-0.07, Y0=0.01, X1=-0.44, Y1=0.10, X2=-0.86, Y2=0.26, X3=-1.16, Y3=0.56, MaxHalfW=0.17, BellyT=0.45, TipSharp=1.36, Style=1, Seed=9.2, Opacity=0.99 },
                new LotusPetalSpec { X0= 0.07, Y0=0.01, X1= 0.44, Y1=0.10, X2= 0.86, Y2=0.26, X3= 1.16, Y3=0.56, MaxHalfW=0.17, BellyT=0.45, TipSharp=1.36, Style=1, Seed=10.5, Opacity=0.99 },
                new LotusPetalSpec { X0=-0.04, Y0=0.02, X1=-0.32, Y1=0.30, X2=-0.60, Y2=0.62, X3=-0.72, Y3=1.00, MaxHalfW=0.18, BellyT=0.44, TipSharp=1.34, Style=1, Seed=11.3, Opacity=0.99 },
                new LotusPetalSpec { X0= 0.04, Y0=0.02, X1= 0.32, Y1=0.30, X2= 0.60, Y2=0.62, X3= 0.72, Y3=1.00, MaxHalfW=0.18, BellyT=0.44, TipSharp=1.34, Style=1, Seed=12.1, Opacity=0.99 },
                new LotusPetalSpec { X0=-0.02, Y0=0.03, X1=-0.18, Y1=0.38, X2=-0.30, Y2=0.80, X3=-0.24, Y3=1.18, MaxHalfW=0.16, BellyT=0.45, TipSharp=1.38, Style=1, Seed=13.7, Opacity=0.99 },
                new LotusPetalSpec { X0= 0.02, Y0=0.03, X1= 0.18, Y1=0.38, X2= 0.30, Y2=0.80, X3= 0.24, Y3=1.18, MaxHalfW=0.16, BellyT=0.45, TipSharp=1.38, Style=1, Seed=14.9, Opacity=0.99 },
                new LotusPetalSpec { X0= 0.00, Y0=0.04, X1=-0.02, Y1=0.48, X2= 0.02, Y2=0.94, X3= 0.00, Y3=1.32, MaxHalfW=0.18, BellyT=0.44, TipSharp=1.44, Style=1, Seed=15.4, Opacity=0.99 },

                // Tier 2 (4 flanking golden-orange chalice wall petals framing the open blazing center cup!)
                new LotusPetalSpec { X0=-0.06, Y0=0.01, X1=-0.32, Y1=0.14, X2=-0.62, Y2=0.36, X3=-0.82, Y3=0.68, MaxHalfW=0.16, BellyT=0.44, TipSharp=1.34, Style=2, Seed=16.8, Opacity=0.99 },
                new LotusPetalSpec { X0= 0.06, Y0=0.01, X1= 0.32, Y1=0.14, X2= 0.62, Y2=0.36, X3= 0.82, Y3=0.68, MaxHalfW=0.16, BellyT=0.44, TipSharp=1.34, Style=2, Seed=17.2, Opacity=0.99 },
                new LotusPetalSpec { X0=-0.04, Y0=0.02, X1=-0.22, Y1=0.26, X2=-0.42, Y2=0.58, X3=-0.46, Y3=0.90, MaxHalfW=0.16, BellyT=0.45, TipSharp=1.36, Style=2, Seed=18.5, Opacity=0.99 },
                new LotusPetalSpec { X0= 0.04, Y0=0.02, X1= 0.22, Y1=0.26, X2= 0.42, Y2=0.58, X3= 0.46, Y3=0.90, MaxHalfW=0.16, BellyT=0.45, TipSharp=1.36, Style=2, Seed=19.1, Opacity=0.99 },

                // Tier 3 (4 low parted foreground sculpted golden-amber calyx petals — leaving the glowing white-gold stamen chalice WIDE OPEN!)
                new LotusPetalSpec { X0=-0.05, Y0=0.00, X1=-0.26, Y1=0.10, X2=-0.50, Y2=0.24, X3=-0.64, Y3=0.44, MaxHalfW=0.14, BellyT=0.43, TipSharp=1.36, Style=3, Seed=20.4, Opacity=0.97 },
                new LotusPetalSpec { X0= 0.05, Y0=0.00, X1= 0.26, Y1=0.10, X2= 0.50, Y2=0.24, X3= 0.64, Y3=0.44, MaxHalfW=0.14, BellyT=0.43, TipSharp=1.36, Style=3, Seed=21.2, Opacity=0.97 },
                new LotusPetalSpec { X0=-0.03, Y0=0.00, X1=-0.16, Y1=0.12, X2=-0.30, Y2=0.24, X3=-0.34, Y3=0.42, MaxHalfW=0.13, BellyT=0.42, TipSharp=1.38, Style=3, Seed=22.7, Opacity=0.95 },
                new LotusPetalSpec { X0= 0.03, Y0=0.00, X1= 0.16, Y1=0.12, X2= 0.30, Y2=0.24, X3= 0.34, Y3=0.42, MaxHalfW=0.13, BellyT=0.42, TipSharp=1.38, Style=3, Seed=23.9, Opacity=0.95 }
            };

            for (int pIdx = 0; pIdx < specs.Length; pIdx++)
            {
                SampledCurve sc = PreSamplePetal(specs[pIdx], 28);
                int ix0 = Math.Max(0, (int)Math.Floor(ox + sc.MinX * scaleX));
                int ix1 = Math.Min(pxW - 1, (int)Math.Ceiling(ox + sc.MaxX * scaleX));
                int iy0 = Math.Max(0, (int)Math.Floor(oy - sc.MaxY * scaleY));
                int iy1 = Math.Min(pxH - 1, (int)Math.Ceiling(oy - sc.MinY * scaleY));
                if (ix0 > ix1 || iy0 > iy1) continue;

                LotusPetalSpec sp = specs[pIdx];
                Parallel.For(iy0, iy1 + 1, delegate(int py)
                {
                    double ny = (oy - py) / scaleY;
                    int row = py * pxW;
                    for (int px = ix0; px <= ix1; px++)
                    {
                        double nx = (px - ox) / scaleX;
                        double warpN = Fbm(nx * 5.2 + sp.Seed, ny * 5.2 - sp.Seed * 1.3, 3);
                        double qx = nx + warpN * 0.020;
                        double qy = ny + Fbm(nx * 5.2 - sp.Seed, ny * 5.2 + 9.0, 3) * 0.016;

                        double u, sDist;
                        double dist = ClosestCurvePoint(sc, qx, qy, out u, out sDist);

                        double wProf;
                        if (u < sp.BellyT)
                        {
                            double k = u / Math.Max(0.01, sp.BellyT);
                            wProf = sp.MaxHalfW * (0.16 + 0.84 * Math.Pow(Math.Sin(k * PI * 0.5), 0.78));
                        }
                        else
                        {
                            double k = (u - sp.BellyT) / Math.Max(0.01, 1.0 - sp.BellyT);
                            wProf = sp.MaxHalfW * Math.Pow(Math.Max(0.0, Math.Cos(k * PI * 0.5)), sp.TipSharp);
                        }
                        if (wProf < 0.003 || dist > wProf + 0.068) continue;

                        double b = dist / wProf;
                        double edgeDist = dist - wProf;
                        double mask = Smooth(0.012, -0.010, edgeDist) * Smooth(0.0, 0.04, u) * Smooth(1.0, 0.96, u);
                        double dropShadow = Smooth(0.056, 0.002, edgeDist) * Smooth(-0.010, 0.016, edgeDist) * 0.68 * Smooth(0.06, 0.30, u);
                        if (mask <= 0.002 && dropShadow <= 0.004) continue;

                        int idx = row + px;
                        if (dropShadow > 0.004 && aBuf[idx] > 0.05)
                        {
                            double dim = 1.0 - dropShadow * 0.78;
                            rBuf[idx] *= dim; gBuf[idx] *= dim; bBuf[idx] *= dim;
                        }
                        if (mask <= 0.002) continue;

                        // Intricate crystalline petal venation + sculpted 3D concave-cup crevice contrast!
                        double fLow = Fbm(u * 4.8 + sp.Seed, (sDist / wProf) * 3.6 + sp.Seed * 1.9, 4);
                        double veins = RidgeFbm(u * 3.6 - sp.Seed, b * 8.6 + fLow * 1.15, 3);
                        double fineVeins = Gauss(Math.Sin(PI * (6.0 * b + 1.5 * u + 0.25 * fLow)), 0.16) * 0.56;
                        double midRib = Gauss(b, 0.082) * (0.72 + 0.36 * (1.0 - u));
                        double edgeRim = Gauss(b - 0.90, 0.062) * Smooth(0.06, 0.32, u);
                        double valleyDepth = 0.42 + 0.58 * Smooth(0.10, 0.85, u) * (0.55 + 0.45 * Smooth(0.15, 0.88, b));
                        double heartD = Math.Sqrt(nx * nx * 0.82 + (ny - 0.24) * (ny - 0.24) * 1.35);
                        double heartWarmth = Math.Exp(-heartD * heartD * 2.85);
                        double crystal = (0.42 + 0.52 * veins + 0.36 * fineVeins) * valleyDepth;

                        double pr, pg, pb;
                        if (sp.Style == 0)
                        {
                            // Outer wing petals: deep burnt-amber base -> rich electric royal-violet -> glowing cobalt-sapphire curled tips!
                            double tipMix = Smooth(0.14, 0.74, u);
                            double outerBlue = Smooth(0.55, 0.98, u) * 0.52;
                            double baseR = Lerp(0.88, Lerp(0.52, 0.18, outerBlue), tipMix);
                            double baseG = Lerp(0.36, Lerp(0.16, 0.42, outerBlue), tipMix);
                            double baseB = Lerp(0.24, Lerp(0.96, 1.08, outerBlue), tipMix);
                            pr = baseR * crystal + 0.36 * heartWarmth + 0.50 * edgeRim * Lerp(0.96, 0.70, tipMix) + 0.28 * midRib;
                            pg = baseG * crystal + 0.22 * heartWarmth + 0.36 * edgeRim * Lerp(0.68, 0.50, tipMix) + 0.18 * midRib;
                            pb = baseB * crystal + 0.08 * heartWarmth + 0.64 * edgeRim + 0.34 * midRib;
                        }
                        else if (sp.Style == 1)
                        {
                            // Mid sculpted petals: deep molten copper-orange valley -> luminous gold belly -> electric royal-violet curled tips!
                            double tipMix = Smooth(0.42, 0.88, u);
                            double baseR = Lerp(1.06, 0.62, tipMix);
                            double baseG = Lerp(0.44, 0.18, tipMix);
                            double baseB = Lerp(0.08, 0.98, tipMix);
                            pr = baseR * crystal + 0.42 * heartWarmth + 0.58 * edgeRim + 0.38 * midRib;
                            pg = baseG * crystal + 0.28 * heartWarmth + 0.42 * edgeRim * (1.0 - 0.35 * tipMix) + 0.26 * midRib;
                            pb = baseB * crystal + 0.08 * heartWarmth + 0.48 * edgeRim * tipMix + 0.14 * midRib;
                        }
                        else if (sp.Style == 2)
                        {
                            // Inner chalice wall petals: rich burnt-amber base crevices -> blazing molten gold & bright champagne-gold veins!
                            double tipMix = Smooth(0.56, 0.96, u);
                            double baseR = Lerp(1.12, 0.98, tipMix);
                            double baseG = Lerp(0.54, 0.32, tipMix);
                            double baseB = Lerp(0.10, 0.26, tipMix);
                            pr = baseR * crystal + 0.44 * heartWarmth + 0.56 * edgeRim + 0.44 * midRib;
                            pg = baseG * crystal + 0.34 * heartWarmth + 0.44 * edgeRim + 0.34 * midRib;
                            pb = baseB * crystal + 0.14 * heartWarmth + 0.20 * edgeRim + 0.14 * midRib;
                        }
                        else
                        {
                            // Foreground low parted chalice petals: crisp sculpted dark-amber/gold separation with bright gilded edges!
                            double cupGlow = Gauss(b, 0.38) * (0.55 + 0.50 * veins) * Smooth(0.95, 0.10, u);
                            pr = 0.96 * crystal + 0.46 * cupGlow + 0.32 * heartWarmth + 0.58 * edgeRim + 0.34 * midRib;
                            pg = 0.42 * crystal + 0.30 * cupGlow + 0.22 * heartWarmth + 0.42 * edgeRim + 0.24 * midRib;
                            pb = 0.08 * crystal + 0.10 * cupGlow + 0.08 * heartWarmth + 0.18 * edgeRim + 0.08 * midRib;
                        }

                        double alphaHere = mask * sp.Opacity;
                        double keep = 1.0 - alphaHere * 0.88;
                        rBuf[idx] = rBuf[idx] * keep + pr * alphaHere;
                        gBuf[idx] = gBuf[idx] * keep + pg * alphaHere;
                        bBuf[idx] = bBuf[idx] * keep + pb * alphaHere;
                        aBuf[idx] = Math.Min(1.0, aBuf[idx] * (1.0 - alphaHere) + alphaHere);
                    }
                });
            }

            // 4. Blazing white-gold incandescent lotus chalice furnace heart (center (0, 0.30) right inside open stamen cup!)
            Parallel.For(0, pxH, delegate(int py)
            {
                double ny = (oy - py) / scaleY;
                int row = py * pxW;
                for (int px = 0; px < pxW; px++)
                {
                    double nx = (px - ox) / scaleX;
                    double chaliceD = Math.Sqrt(nx * nx * 2.40 + (ny - 0.30) * (ny - 0.30) * 3.00);
                    double chaliceCore = Gauss(chaliceD, 0.16) * 1.45;
                    double chaliceGlow = Gauss(chaliceD, 0.40) * 0.58;
                    double calyxD = Math.Sqrt(nx * nx * 2.80 + (ny - 0.04) * (ny - 0.04) * 4.40);
                    double calyxPt = Gauss(calyxD, 0.16) * 0.88;
                    double rimSpread = Gauss(nx, 0.58) * Gauss(ny + 0.01, 0.08) * 0.42;

                    double tot = chaliceCore + chaliceGlow + calyxPt + rimSpread;
                    if (tot > 0.002)
                    {
                        int idx = row + px;
                        rBuf[idx] += 1.38 * chaliceCore + 1.16 * chaliceGlow + 1.10 * calyxPt + 0.96 * rimSpread;
                        gBuf[idx] += 1.24 * chaliceCore + 0.94 * chaliceGlow + 0.82 * calyxPt + 0.54 * rimSpread;
                        bBuf[idx] += 0.86 * chaliceCore + 0.44 * chaliceGlow + 0.32 * calyxPt + 0.14 * rimSpread;
                        aBuf[idx] = Math.Min(1.0, aBuf[idx] + tot * 0.78);
                    }
                }
            });

            // 5. Luminous golden stamen crown + sculpted forged-gold 3-petal calyx clasp!
            PaintGoldenStamensAndClasp(rBuf, gBuf, bBuf, aBuf, pxW, pxH, ox, oy, scaleX, scaleY);

            return CommitPremultipliedBitmap(rBuf, gBuf, bBuf, aBuf, pxW, pxH, dpi);
        }

        private static BitmapSource CommitPremultipliedBitmap(
            double[] rBuf, double[] gBuf, double[] bBuf, double[] aBuf, int pxW, int pxH, double dpi)
        {
            int[] pixels = new int[pxW * pxH];
            Parallel.For(0, pxH, delegate(int py)
            {
                int row = py * pxW;
                for (int px = 0; px < pxW; px++)
                {
                    int idx = row + px;
                    double r, g, b;
                    FilmicRgb(rBuf[idx], gBuf[idx], bBuf[idx], out r, out g, out b);
                    double lumMax = Math.Max(r, Math.Max(g, b));
                    double a = Clamp01(Math.Max(aBuf[idx], lumMax));
                    if (a <= 0.002) { pixels[idx] = 0; continue; }
                    int aByte = Clamp255(a * 255.0);
                    int rByte = Clamp255(Math.Min(a, r) * 255.0);
                    int gByte = Clamp255(Math.Min(a, g) * 255.0);
                    int bByte = Clamp255(Math.Min(a, b) * 255.0);
                    pixels[idx] = (aByte << 24) | (rByte << 16) | (gByte << 8) | bByte;
                }
            });

            WriteableBitmap wb = new WriteableBitmap(pxW, pxH, dpi, dpi, PixelFormats.Pbgra32, null);
            wb.WritePixels(new Int32Rect(0, 0, pxW, pxH), pixels, pxW * 4, 0);
            wb.Freeze();
            return wb;
        }
    }
}
