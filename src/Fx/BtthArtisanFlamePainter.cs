using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    /// <summary>
    /// High-resolution procedural pixel-shader art engine strictly calibrated to the BTTH reference artwork:
    /// - Wide, lush volumetric Fire Lotus with deep velvety sapphire-cobalt outer petals, rich molten
    ///   tangerine-orange inner petals (NO washed-out pale yellow!), dark indigo/crimson petal shadow
    ///   creases, warm apricot underside illumination, sweeping left indigo tail, and a slender S-curved
    ///   molten-tangerine upper-right flame tendril.
    /// - Sleek long-wavelength braided silk-flame border: sculpted swept-back sapphire-cyan flame fin on
    ///   the left cap, whisper-delicate long-stroke braided ribbons along top edge, sweeping twin-forked
    ///   molten-amber flame wing on the right cap, and ultra-thin smoked-glass bottom-center rim.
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
            return (v > 4.2 || v < -4.2) ? 0.0 : Math.Exp(-v * v);
        }
        private static double Lerp(double a, double b, double t) { return a + (b - a) * t; }

        private static double Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 73244475 ^ y * 19349663);
                h = (h ^ (h >> 16)) * 0x7feb352du;
                h = (h ^ (h >> 15)) * 0x846ca68bu;
                return ((h ^ (h >> 16)) & 65535u) / 32768.0 - 1.0;
            }
        }

        private static double Noise(double x, double y)
        {
            int ix = (int)Math.Floor(x);
            int iy = (int)Math.Floor(y);
            double fx = x - ix;
            double fy = y - iy;
            double ux = fx * fx * (3.0 - 2.0 * fx);
            double uy = fy * fy * (3.0 - 2.0 * fy);
            double a = Hash(ix, iy);
            double b = Hash(ix + 1, iy);
            double c = Hash(ix, iy + 1);
            double d = Hash(ix + 1, iy + 1);
            return (a + (b - a) * ux) * (1.0 - uy) + (c + (d - c) * ux) * uy;
        }

        internal static double Fbm(double x, double y, int octaves)
        {
            double sum = 0.0, amp = 0.55;
            for (int i = 0; i < octaves; i++)
            {
                sum += Noise(x, y) * amp;
                double nx = x * 1.82 + y * 0.96 + 19.3;
                double ny = -x * 0.96 + y * 1.82 + 7.7;
                x = nx; y = ny;
                amp *= 0.52;
            }
            return sum;
        }

        private static double RidgeFbm(double x, double y, int octaves)
        {
            double sum = 0.0, amp = 0.55;
            for (int i = 0; i < octaves; i++)
            {
                double n = 1.0 - Math.Abs(Noise(x, y));
                sum += n * n * amp;
                double nx = x * 1.94 + y * 0.88 + 13.7;
                double ny = -x * 0.88 + y * 1.94 + 29.1;
                x = nx; y = ny;
                amp *= 0.52;
            }
            return sum;
        }

        private static int Clamp255(double v) { return v <= 0.0 ? 0 : (v >= 255.0 ? 255 : (int)(v + 0.5)); }

        // Color-preserving luminance tone-map so rich tangerine/sapphire NEVER desaturates to washed-out pale yellow/white!
        private static void FilmicRgb(double r, double g, double b, out double oR, out double oG, out double oB)
        {
            double m = Math.Max(r, Math.Max(g, b));
            if (m <= 0.0001) { oR = 0.0; oG = 0.0; oB = 0.0; return; }
            double targetM = (m <= 0.82) ? m : (0.82 + 0.18 * (1.0 - Math.Exp(-(m - 0.82) / 0.42)));
            double k = targetM / m;
            // Only very intense cores (m > 1.35) gently warm toward incandescent white-gold
            double whiten = Clamp01((m - 1.35) * 0.32);
            oR = Lerp(r * k, targetM, whiten * 0.65);
            oG = Lerp(g * k, targetM * 0.95, whiten * 0.55);
            oB = Lerp(b * k, targetM * 0.80, whiten * 0.40);
        }

        private static void EvalCubic(
            double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3,
            double t, out double px, out double py, out double tx, out double ty)
        {
            double mt = 1.0 - t;
            double mt2 = mt * mt, t2 = t * t;
            px = mt2 * mt * x0 + 3.0 * mt2 * t * x1 + 3.0 * mt * t2 * x2 + t2 * t * x3;
            py = mt2 * mt * y0 + 3.0 * mt2 * t * y1 + 3.0 * mt * t2 * y2 + t2 * t * y3;
            tx = 3.0 * mt2 * (x1 - x0) + 6.0 * mt * t * (x2 - x1) + 3.0 * t2 * (x3 - x2);
            ty = 3.0 * mt2 * (y1 - y0) + 6.0 * mt * t * (y2 - y1) + 3.0 * t2 * (y3 - y2);
            double len = Math.Sqrt(tx * tx + ty * ty);
            if (len > 1e-6) { tx /= len; ty /= len; }
            else { tx = 1.0; ty = 0.0; }
        }

        // ==================== 1. VOLUMETRIC PIXEL-SHADED SIDE-PROFILE FIRE LOTUS ====================

        private struct LotusPetalSpec
        {
            public double X0, Y0, X1, Y1, X2, Y2, X3, Y3;
            public double MaxHalfW;
            public double BellyT;
            public double TipSharp;
            public int Style; // 0=WideOuterSapphire, 1=MidCuppedSapphireTangerine, 2=InnerMoltenTangerine, 3=FrontVelvetHeart
            public double Seed;
            public double Opacity;
        }

        private struct SampledCurve
        {
            public double[] X, Y, Tx, Ty, T;
            public double MinX, MaxX, MinY, MaxY;
            public LotusPetalSpec Spec;
        }

        private static SampledCurve PreSamplePetal(LotusPetalSpec s, int steps)
        {
            SampledCurve sc = new SampledCurve
            {
                X = new double[steps + 1],
                Y = new double[steps + 1],
                Tx = new double[steps + 1],
                Ty = new double[steps + 1],
                T = new double[steps + 1],
                MinX = 1e9, MaxX = -1e9, MinY = 1e9, MaxY = -1e9,
                Spec = s
            };
            double pad = s.MaxHalfW * 1.45 + 0.12;
            for (int i = 0; i <= steps; i++)
            {
                double t = (double)i / steps;
                double px, py, tx, ty;
                EvalCubic(s.X0, s.Y0, s.X1, s.Y1, s.X2, s.Y2, s.X3, s.Y3, t, out px, out py, out tx, out ty);
                sc.X[i] = px; sc.Y[i] = py; sc.Tx[i] = tx; sc.Ty[i] = ty; sc.T[i] = t;
                if (px - pad < sc.MinX) sc.MinX = px - pad;
                if (px + pad > sc.MaxX) sc.MaxX = px + pad;
                if (py - pad < sc.MinY) sc.MinY = py - pad;
                if (py + pad > sc.MaxY) sc.MaxY = py + pad;
            }
            return sc;
        }

        private static double ClosestCurvePoint(SampledCurve sc, double px, double py, out double bestT, out double signedDist)
        {
            double bestD2 = 1e9;
            int bestIdx = 0;
            int n = sc.X.Length;
            for (int i = 0; i < n; i++)
            {
                double dx = px - sc.X[i];
                double dy = py - sc.Y[i];
                double d2 = dx * dx + dy * dy;
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    bestIdx = i;
                }
            }
            double tOut = sc.T[bestIdx];
            double cx = sc.X[bestIdx], cy = sc.Y[bestIdx];
            double tx = sc.Tx[bestIdx], ty = sc.Ty[bestIdx];

            if (bestIdx > 0 && bestIdx < n - 1)
            {
                double vx = sc.X[bestIdx + 1] - sc.X[bestIdx - 1];
                double vy = sc.Y[bestIdx + 1] - sc.Y[bestIdx - 1];
                double v2 = vx * vx + vy * vy;
                if (v2 > 1e-8)
                {
                    double proj = ((px - cx) * vx + (py - cy) * vy) / v2;
                    proj = Math.Max(-0.5, Math.Min(0.5, proj));
                    tOut = Clamp01(tOut + proj * (sc.T[bestIdx + 1] - sc.T[bestIdx - 1]));
                    cx += vx * proj;
                    cy += vy * proj;
                    bestD2 = (px - cx) * (px - cx) + (py - cy) * (py - cy);
                }
            }
            bestT = tOut;
            double cross = (px - cx) * (-ty) + (py - cy) * tx;
            double dist = Math.Sqrt(bestD2);
            signedDist = (cross >= 0.0) ? dist : -dist;
            return dist;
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
            const int segs = 44;
            double[] cx = new double[segs + 1];
            double[] cy = new double[segs + 1];
            double minX = 1e9, maxX = -1e9, minY = 1e9, maxY = -1e9;
            double pad = Math.Max(baseHalfW, tipHalfW) * 4.0 + turbAmp + 0.08;
            for (int i = 0; i <= segs; i++)
            {
                double t = (double)i / segs;
                double px, py, tx, ty;
                EvalCubic(x0, y0, x1, y1, x2, y2, x3, y3, t, out px, out py, out tx, out ty);
                cx[i] = px; cy[i] = py;
                if (px - pad < minX) minX = px - pad;
                if (px + pad > maxX) maxX = px + pad;
                if (py - pad < minY) minY = py - pad;
                if (py + pad > maxY) maxY = py + pad;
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
                    double wx = nx + turbAmp * Fbm(nx * 4.0 + seed, ny * 4.0 + seed * 1.7, 3);
                    double wy = ny + turbAmp * Fbm(nx * 4.0 + seed * 2.3 + 11.0, ny * 4.0 - seed, 3);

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
                        if (d2 < bestD2)
                        {
                            bestD2 = d2;
                            bestU = (i + proj) / segs;
                        }
                    }
                    double u = bestU;
                    double hw = Lerp(baseHalfW, tipHalfW, Math.Pow(u, 0.65));
                    double d = Math.Sqrt(bestD2);
                    if (d > hw * 3.8) continue;

                    double core = Gauss(d, Math.Max(0.003, hw * 0.56));
                    double glow = Gauss(d, Math.Max(0.009, hw * 1.80)) * 0.42;
                    double fadeEnds = Smooth(0.0, 0.08, u) * Smooth(1.0, 0.68, u);
                    double fib = 0.68 + 0.46 * RidgeFbm(wx * 8.2 + seed, wy * 8.2 - u * 3.5, 3);
                    double e = (core * 0.96 + glow) * fadeEnds * intensity * fib;
                    if (e <= 0.004) continue;

                    double cr = Lerp(rBase, rTip, u);
                    double cg = Lerp(gBase, gTip, u);
                    double cb = Lerp(bBase, bTip, u);
                    double hot = core * core * fadeEnds * intensity * 0.24;
                    int idx = row + px;
                    rBuf[idx] += cr * e + Math.Min(1.0, cr * 1.15) * hot;
                    gBuf[idx] += cg * e + Math.Min(1.0, cg * 1.15) * hot;
                    bBuf[idx] += cb * e + Math.Min(1.0, cb * 1.10) * hot;
                    aBuf[idx] = Math.Min(1.0, aBuf[idx] + e * 0.85);
                }
            });
        }

        /// <summary>
        /// Bakes the wide, deeply saturated, velvety volumetric side-profile Fire Lotus matching
        /// the reference artwork 1:1 (rich burnt-orange/tangerine heart, deep twilight cobalt-indigo
        /// outer petals, dark overlapping petal creases, warm underside bounce, sweeping left indigo
        /// wisp, and slender spiraling molten-tangerine upper-right tendril).
        /// </summary>
        public static BitmapSource BakeVolumetricFireLotus(double crownW, double crownH, out double padLeft, out double padTop, out double padBot)
        {
            // Generous horizontal sweep matching wide splayed lotus proportions in reference!
            padLeft = Math.Round(crownW * 0.50);
            padTop = Math.Round(crownH * 0.68);
            padBot = Math.Round(crownH * 0.34);

            double totalW = crownW + padLeft * 2.0;
            double totalH = crownH + padTop + padBot;

            double ss = (totalW > 440.0) ? 1.45 : 1.85;
            int pxW = Math.Max(140, Math.Min(780, (int)Math.Ceiling(totalW * ss)));
            int pxH = Math.Max(90, Math.Min(420, (int)Math.Ceiling(totalH * ss)));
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

            // 1. Subtle moody indigo-sapphire outer atmosphere + focused deep-orange warm glow under core
            Parallel.For(0, pxH, delegate(int py)
            {
                double ny = (oy - py) / scaleY;
                int row = py * pxW;
                for (int px = 0; px < pxW; px++)
                {
                    double nx = (px - ox) / scaleX;
                    double rBlue = Math.Sqrt(nx * nx * 0.42 + (ny - 0.46) * (ny - 0.46) * 1.15);
                    double gBlue = Gauss(rBlue, 0.82) * 0.15 * Smooth(-0.16, 0.16, ny);
                    double rWarm = Math.Sqrt(nx * nx * 1.10 + (ny - 0.14) * (ny - 0.14) * 1.65);
                    double gWarm = Gauss(rWarm, 0.44) * 0.30 * Smooth(-0.26, 0.08, ny);
                    if (gBlue + gWarm > 0.002)
                    {
                        int idx = row + px;
                        rBuf[idx] = 0.12 * gBlue + 0.96 * gWarm;
                        gBuf[idx] = 0.24 * gBlue + 0.38 * gWarm;
                        bBuf[idx] = 0.72 * gBlue + 0.08 * gWarm;
                        aBuf[idx] = Math.Min(0.68, gBlue * 0.65 + gWarm * 0.75);
                    }
                }
            });

            // 2. Wide, splayed, lushly cupped 4-layer Fire Lotus petals (exact reference silhouette!)
            LotusPetalSpec[] specs = new LotusPetalSpec[]
            {
                // Layer 0: Wide horizontal sweeping sapphire-indigo outer wing petals (far-left & far-right!)
                new LotusPetalSpec { X0=-0.08, Y0=0.01, X1=-0.52, Y1=0.05, X2=-1.04, Y2=0.14, X3=-1.36, Y3=0.28, MaxHalfW=0.16, BellyT=0.46, TipSharp=1.35, Style=0, Seed=1.1, Opacity=0.96 },
                new LotusPetalSpec { X0= 0.08, Y0=0.01, X1= 0.52, Y1=0.05, X2= 1.06, Y2=0.13, X3= 1.38, Y3=0.26, MaxHalfW=0.16, BellyT=0.46, TipSharp=1.35, Style=0, Seed=2.3, Opacity=0.96 },
                // Upper-outer wide sweeping sapphire-violet petals
                new LotusPetalSpec { X0=-0.06, Y0=0.02, X1=-0.42, Y1=0.18, X2=-0.86, Y2=0.42, X3=-1.18, Y3=0.72, MaxHalfW=0.21, BellyT=0.44, TipSharp=1.25, Style=0, Seed=3.7, Opacity=0.98 },
                new LotusPetalSpec { X0= 0.06, Y0=0.02, X1= 0.42, Y1=0.18, X2= 0.86, Y2=0.42, X3= 1.18, Y3=0.70, MaxHalfW=0.21, BellyT=0.44, TipSharp=1.25, Style=0, Seed=4.9, Opacity=0.98 },
                // Back-tall sapphire-indigo framing petals
                new LotusPetalSpec { X0=-0.04, Y0=0.03, X1=-0.30, Y1=0.34, X2=-0.58, Y2=0.68, X3=-0.76, Y3=0.96, MaxHalfW=0.20, BellyT=0.44, TipSharp=1.22, Style=0, Seed=5.5, Opacity=0.97 },
                new LotusPetalSpec { X0= 0.04, Y0=0.03, X1= 0.30, Y1=0.34, X2= 0.58, Y2=0.68, X3= 0.78, Y3=1.00, MaxHalfW=0.20, BellyT=0.44, TipSharp=1.22, Style=0, Seed=6.8, Opacity=0.97 },

                // Layer 1: Mid cupped sapphire-tipped / glowing molten-apricot bellied petals
                new LotusPetalSpec { X0=-0.06, Y0=0.02, X1=-0.38, Y1=0.12, X2=-0.78, Y2=0.26, X3=-1.06, Y3=0.44, MaxHalfW=0.18, BellyT=0.46, TipSharp=1.22, Style=1, Seed=7.4, Opacity=0.98 },
                new LotusPetalSpec { X0= 0.06, Y0=0.02, X1= 0.38, Y1=0.12, X2= 0.78, Y2=0.26, X3= 1.08, Y3=0.42, MaxHalfW=0.18, BellyT=0.46, TipSharp=1.22, Style=1, Seed=8.6, Opacity=0.98 },
                new LotusPetalSpec { X0=-0.03, Y0=0.03, X1=-0.26, Y1=0.32, X2=-0.46, Y2=0.68, X3=-0.52, Y3=1.04, MaxHalfW=0.19, BellyT=0.45, TipSharp=1.22, Style=1, Seed=9.2, Opacity=0.99 },
                new LotusPetalSpec { X0= 0.03, Y0=0.03, X1= 0.26, Y1=0.32, X2= 0.46, Y2=0.68, X3= 0.54, Y3=1.08, MaxHalfW=0.19, BellyT=0.45, TipSharp=1.22, Style=1, Seed=10.5, Opacity=0.99 },
                new LotusPetalSpec { X0=-0.01, Y0=0.04, X1=-0.10, Y1=0.40, X2=-0.14, Y2=0.80, X3=-0.12, Y3=1.14, MaxHalfW=0.18, BellyT=0.46, TipSharp=1.30, Style=1, Seed=11.3, Opacity=0.97 },
                new LotusPetalSpec { X0= 0.01, Y0=0.04, X1= 0.11, Y1=0.40, X2= 0.16, Y2=0.80, X3= 0.14, Y3=1.14, MaxHalfW=0.18, BellyT=0.46, TipSharp=1.30, Style=1, Seed=12.1, Opacity=0.97 },

                // Layer 2: Rich molten tangerine-orange & deep amber inner cupped petals!
                new LotusPetalSpec { X0=-0.05, Y0=0.01, X1=-0.28, Y1=0.18, X2=-0.54, Y2=0.40, X3=-0.68, Y3=0.64, MaxHalfW=0.18, BellyT=0.44, TipSharp=1.22, Style=2, Seed=13.7, Opacity=0.99 },
                new LotusPetalSpec { X0= 0.05, Y0=0.01, X1= 0.28, Y1=0.18, X2= 0.54, Y2=0.40, X3= 0.70, Y3=0.64, MaxHalfW=0.18, BellyT=0.44, TipSharp=1.22, Style=2, Seed=14.9, Opacity=0.99 },
                new LotusPetalSpec { X0=-0.02, Y0=0.02, X1=-0.18, Y1=0.30, X2=-0.28, Y2=0.62, X3=-0.28, Y3=0.92, MaxHalfW=0.18, BellyT=0.46, TipSharp=1.26, Style=2, Seed=15.4, Opacity=0.99 },
                new LotusPetalSpec { X0= 0.02, Y0=0.02, X1= 0.18, Y1=0.30, X2= 0.28, Y2=0.62, X3= 0.30, Y3=0.94, MaxHalfW=0.18, BellyT=0.46, TipSharp=1.26, Style=2, Seed=16.8, Opacity=0.99 },
                new LotusPetalSpec { X0= 0.00, Y0=0.02, X1=-0.01, Y1=0.36, X2= 0.01, Y2=0.72, X3= 0.00, Y3=1.02, MaxHalfW=0.20, BellyT=0.44, TipSharp=1.35, Style=2, Seed=17.2, Opacity=1.00 },

                // Layer 3: Signature front-center velvety twilight-violet/burnt-orange heart petal with fiery central crack!
                new LotusPetalSpec { X0= 0.00, Y0=0.00, X1= 0.00, Y1=0.24, X2= 0.00, Y2=0.48, X3= 0.00, Y3=0.72, MaxHalfW=0.22, BellyT=0.42, TipSharp=1.35, Style=3, Seed=18.9, Opacity=0.99 }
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
                        double warpN = Fbm(nx * 4.8 + sp.Seed, ny * 4.8 - sp.Seed * 1.3, 3);
                        double qx = nx + warpN * 0.022;
                        double qy = ny + Fbm(nx * 4.8 - sp.Seed, ny * 4.8 + 9.0, 3) * 0.018;

                        double u, sDist;
                        double dist = ClosestCurvePoint(sc, qx, qy, out u, out sDist);

                        double wProf;
                        if (u < sp.BellyT)
                        {
                            double k = u / Math.Max(0.01, sp.BellyT);
                            wProf = sp.MaxHalfW * (0.18 + 0.82 * Math.Pow(Math.Sin(k * PI * 0.5), 0.78));
                        }
                        else
                        {
                            double k = (u - sp.BellyT) / Math.Max(0.01, 1.0 - sp.BellyT);
                            wProf = sp.MaxHalfW * Math.Pow(Math.Max(0.0, Math.Cos(k * PI * 0.5)), sp.TipSharp);
                        }
                        if (wProf < 0.004 || dist > wProf + 0.075) continue;

                        double b = dist / wProf;
                        double edgeDist = dist - wProf;
                        double mask = Smooth(0.014, -0.012, edgeDist) * Smooth(0.0, 0.04, u) * Smooth(1.0, 0.96, u);
                        // Soft dark ambient occlusion shadow just OUTSIDE each overlapping petal edge -> genuine 3D separation!
                        double dropShadow = Smooth(0.055, 0.005, edgeDist) * Smooth(-0.01, 0.015, edgeDist) * 0.45 * Smooth(0.08, 0.35, u);
                        if (mask <= 0.002 && dropShadow <= 0.004) continue;

                        int idx = row + px;
                        if (dropShadow > 0.004 && aBuf[idx] > 0.05)
                        {
                            double dim = 1.0 - dropShadow * 0.65;
                            rBuf[idx] *= dim;
                            gBuf[idx] *= dim;
                            bBuf[idx] *= dim;
                        }
                        if (mask <= 0.002) continue;

                        // Painterly directional flame veins & velvety petal curvature shading
                        double fLow = Fbm(u * 4.4 + sp.Seed, (sDist / wProf) * 3.2 + sp.Seed * 1.9, 4);
                        double veins = RidgeFbm(u * 3.0 - sp.Seed, b * 6.5 + fLow * 1.10, 3);
                        double midRib = Gauss(b, 0.13) * (0.55 + 0.45 * (1.0 - u));
                        double edgeRim = Gauss(b - 0.91, 0.075) * Smooth(0.10, 0.40, u);
                        double cupDark = 0.44 + 0.56 * Math.Pow(1.0 - Math.Min(1.0, b * 0.72), 0.7);
                        double heartD = Math.Sqrt(nx * nx * 0.78 + (ny - 0.06) * (ny - 0.06));
                        double heartWarmth = Math.Exp(-heartD * heartD * 2.50);

                        double pr, pg, pb;
                        if (sp.Style == 0)
                        {
                            // Outer petals: vivid Cyan-Blue on left petals transitioning to deep Crimson-Violet/Sapphire tips on right!
                            double sideRed = Smooth(-0.15, 0.75, nx);
                            double tipMix = Smooth(0.18, 0.74, u);
                            double coolR = Lerp(0.28, 0.06, tipMix);
                            double coolG = Lerp(0.72, 0.62, tipMix);
                            double coolB = Lerp(0.96, 1.00, tipMix);
                            double warmR = Lerp(0.98, 0.72, tipMix);
                            double warmG = Lerp(0.26, 0.14, tipMix);
                            double warmB = Lerp(0.18, 0.36, tipMix);
                            double baseR = Lerp(coolR, warmR, sideRed * 0.78);
                            double baseG = Lerp(coolG, warmG, sideRed * 0.78);
                            double baseB = Lerp(coolB, warmB, sideRed * 0.78);
                            double shade = (0.50 + 0.50 * Smooth(0.18, 0.90, b)) * (0.80 + 0.36 * veins);
                            pr = baseR * shade + 0.34 * heartWarmth + 0.28 * edgeRim * Lerp(0.32, 1.00, sideRed) + 0.12 * midRib;
                            pg = baseG * shade + 0.18 * heartWarmth + 0.34 * edgeRim * Lerp(0.92, 0.36, sideRed) + 0.18 * midRib;
                            pb = baseB * shade + 0.08 * heartWarmth + 0.44 * edgeRim * Lerp(1.00, 0.28, sideRed) + 0.24 * midRib;
                        }
                        else if (sp.Style == 1)
                        {
                            // Mid-cupped petals: Cyan-Blue sheen on left, fiery Crimson-Red on right!
                            double sideRed = Smooth(-0.35, 0.55, nx);
                            double tipMix = Smooth(0.38, 0.90, u);
                            double shade = (0.58 + 0.44 * veins) * (0.84 + 0.24 * Smooth(0.30, 0.95, b));
                            double baseR = Lerp(Lerp(0.18, 0.08, tipMix), Lerp(1.04, 0.86, tipMix), sideRed);
                            double baseG = Lerp(Lerp(0.68, 0.72, tipMix), Lerp(0.24, 0.16, tipMix), sideRed);
                            double baseB = Lerp(Lerp(0.96, 1.00, tipMix), Lerp(0.12, 0.20, tipMix), sideRed);
                            pr = baseR * shade + 0.44 * heartWarmth + 0.30 * edgeRim * Lerp(0.38, 1.00, sideRed) + 0.16 * midRib;
                            pg = baseG * shade + 0.22 * heartWarmth + 0.26 * edgeRim * Lerp(0.92, 0.42, sideRed) + 0.14 * midRib;
                            pb = baseB * shade + 0.06 * heartWarmth + 0.36 * edgeRim * Lerp(1.00, 0.22, sideRed) + 0.16 * midRib;
                        }
                        else if (sp.Style == 2)
                        {
                            // Inner molten petals: blazing Crimson-Red -> Fiery Scarlet-Orange -> Molten Gold heart!
                            double tipMix = Smooth(0.50, 0.98, u);
                            double fireTex = (0.64 + 0.48 * veins + 0.18 * fLow) * cupDark;
                            pr = Lerp(1.18, 0.92, tipMix) * fireTex + 0.44 * heartWarmth + 0.26 * edgeRim;
                            pg = Lerp(0.46, 0.16, tipMix) * fireTex + 0.30 * heartWarmth + 0.16 * edgeRim + 0.22 * midRib;
                            pb = Lerp(0.08, 0.10, tipMix) * fireTex + 0.08 * heartWarmth + 0.10 * edgeRim;
                        }
                        else
                        {
                            // Front-center velvety crimson-indigo heart petal with blazing molten core crack!
                            double edgeDark = Smooth(0.30, 0.86, b) * Smooth(0.14, 0.78, u);
                            double centerFlame = Gauss(b, 0.36) * (0.76 + 0.58 * veins) * Smooth(0.98, 0.14, u);
                            double fireTex = 0.68 + 0.44 * veins;
                            pr = Lerp(1.06, 0.42, edgeDark) * fireTex + 0.70 * centerFlame + 0.42 * heartWarmth + 0.24 * edgeRim;
                            pg = Lerp(0.36, 0.12, edgeDark) * fireTex + 0.38 * centerFlame + 0.26 * heartWarmth + 0.14 * edgeRim;
                            pb = Lerp(0.10, 0.24, edgeDark) * fireTex + 0.08 * centerFlame + 0.08 * heartWarmth + 0.18 * edgeRim;
                        }

                        // Opaque-leaning painterly over-blend so overlapping petals keep crisp 3D contrast instead of adding to white!
                        double alphaHere = mask * sp.Opacity;
                        double keep = 1.0 - alphaHere * 0.90;
                        rBuf[idx] = rBuf[idx] * keep + pr * alphaHere;
                        gBuf[idx] = gBuf[idx] * keep + pg * alphaHere;
                        bBuf[idx] = bBuf[idx] * keep + pb * alphaHere;
                        aBuf[idx] = Math.Min(1.0, aBuf[idx] * (1.0 - alphaHere) + alphaHere);
                    }
                });
            }

            // 3. Tendrils are now rendered LIVE at 30 FPS in BtthDockedDecorElement so they genuinely writhe & burn!
            // Keep only soft base glow roots on far-left cyan & upper-right red petals to blend seamlessly with live plumes.
            PaintCurvedTendril(rBuf, gBuf, bBuf, aBuf, pxW, pxH, ox, oy, scaleX, scaleY,
                0.48, 0.86, 0.58, 0.98, 0.64, 1.06, 0.60, 1.14,
                0.042, 0.012, 0.75,
                0.98, 0.24, 0.10, 1.00, 0.52, 0.16, 0.024, 31.4);
            PaintCurvedTendril(rBuf, gBuf, bBuf, aBuf, pxW, pxH, ox, oy, scaleX, scaleY,
                -1.24, 0.24, -1.36, 0.28, -1.44, 0.36, -1.50, 0.44,
                0.036, 0.010, 0.75,
                0.08, 0.74, 1.00, 0.38, 0.94, 1.00, 0.022, 42.7);

            // 4. Concentrated incandescent golden star-heart ONLY at the base point (0, 0.03) + gentle downward dock bounce!
            Parallel.For(0, pxH, delegate(int py)
            {
                double ny = (oy - py) / scaleY;
                int row = py * pxW;
                for (int px = 0; px < pxW; px++)
                {
                    double nx = (px - ox) / scaleX;
                    double coreD = Math.Sqrt(nx * nx * 2.80 + (ny - 0.04) * (ny - 0.04) * 3.80);
                    double pinpoint = Gauss(coreD, 0.16) * 1.15 + Gauss(coreD, 0.36) * 0.42;
                    double rimSpread = Gauss(nx, 0.58) * Gauss(ny + 0.01, 0.08) * 0.52;
                    double downBounce = (ny < 0.01) ? (Gauss(nx, 0.42) * Gauss(ny + 0.09, 0.16) * 0.34) : 0.0;

                    double tot = pinpoint + rimSpread + downBounce;
                    if (tot > 0.002)
                    {
                        int idx = row + px;
                        rBuf[idx] += 1.15 * pinpoint + 0.98 * rimSpread + 0.96 * downBounce;
                        gBuf[idx] += 0.86 * pinpoint + 0.52 * rimSpread + 0.46 * downBounce;
                        bBuf[idx] += 0.38 * pinpoint + 0.14 * rimSpread + 0.10 * downBounce;
                        aBuf[idx] = Math.Min(1.0, aBuf[idx] + tot * 0.78);
                    }
                }
            });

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
                    if (a <= 0.002)
                    {
                        pixels[idx] = 0;
                        continue;
                    }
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
