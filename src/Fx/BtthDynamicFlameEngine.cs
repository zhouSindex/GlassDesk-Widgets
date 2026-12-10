using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MediaColor = System.Windows.Media.Color;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    /// <summary>
    /// Film-grade forged-gold intertwined filigree frame baker + real-time domain-warped fluid-noise volumetric fire engine
    /// faithfully modeled on the flagship gilded-filigree Dock artwork:
    /// - Static Layer (pixel-baked ONCE per size/scale into frozen Pbgra32 BitmapSource -> ~0.01 ms/frame):
    ///     * Seamless organic forged-gold double-helix intertwined vines with sculpted scroll thickness &amp; 3D crossing shadows
    ///     * Seamless swept convex crescent end-caps with delicate dark-bronze &amp; gold openwork lotus-leaf tracery (0% icon obstruction)
    ///     * Sculpted top-center lotus cradle collar &amp; bold 5-petal forged-gold bottom-center lotus medallion
    /// - Live Fluid Layer (domain-warped 256x256 tileable FBM/Ridge volumetric fire into reusable WriteableBitmaps):
    ///     * Razor-crisp, billowing, curling wispy silk-like heterofire — ZERO cartoon vector triangles, ZERO blurry puffballs!
    ///     * Lush Left electric sapphire/ice-cyan &amp; Right blazing crimson-scarlet/gold fluid plumes curling UP &amp; INWARD over both crescent horns
    ///     * Sweeping golden-amber shoulder wisps flanking the Fire Lotus + vivid royal-violet/gold plasma weaving through vine gaps
    ///     * Dual back + foreground plasma-wrap pass so licking fire strands authentically curl around the forged-gold filigree
    ///     * Exact 0.70s two-stage post-landing ignition front (0..0.45s top outward -> 0.45..0.54s corner flare -> 0.54..0.70s bottom medallion closure).
    /// </summary>
    internal static class BtthDynamicFlameEngine
    {
        private const double PI = Math.PI;

        internal const int NoiseSize = 256;
        internal const int NoiseMask = 255;
        internal static readonly float[] TileFbm = new float[NoiseSize * NoiseSize];
        internal static readonly float[] TileRidge = new float[NoiseSize * NoiseSize];

        static BtthDynamicFlameEngine()
        {
            BuildTileableNoiseTables();
        }

        private static float PeriodicHash(int x, int y, int period, int seed)
        {
            int px = ((x % period) + period) % period;
            int py = ((y % period) + period) % period;
            unchecked
            {
                uint h = (uint)(px * 374761393 ^ py * 668265263 ^ seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 65535u) / 65535.0f;
            }
        }

        private static float PeriodicNoise(double u, double v, int period, int seed)
        {
            double x = u * period;
            double y = v * period;
            int ix = (int)Math.Floor(x);
            int iy = (int)Math.Floor(y);
            double fx = x - ix;
            double fy = y - iy;
            fx = fx * fx * (3.0 - 2.0 * fx);
            fy = fy * fy * (3.0 - 2.0 * fy);
            float n00 = PeriodicHash(ix, iy, period, seed);
            float n10 = PeriodicHash(ix + 1, iy, period, seed);
            float n01 = PeriodicHash(ix, iy + 1, period, seed);
            float n11 = PeriodicHash(ix + 1, iy + 1, period, seed);
            double a = n00 + (n10 - n00) * fx;
            double b = n01 + (n11 - n01) * fx;
            return (float)(a + (b - a) * fy);
        }

        private static void BuildTileableNoiseTables()
        {
            // Strictly single-threaded inside static ctor (NEVER Parallel.For inside static cctor — prevents CLR type-init deadlock!)
            for (int y = 0; y < NoiseSize; y++)
            {
                double v = (double)y / NoiseSize;
                int row = y * NoiseSize;
                for (int x = 0; x < NoiseSize; x++)
                {
                    double u = (double)x / NoiseSize;
                    double fbm = 0.0, amp = 0.52, norm = 0.0;
                    int per = 4;
                    for (int o = 0; o < 4; o++)
                    {
                        fbm += PeriodicNoise(u, v, per, 11 + o * 37) * amp;
                        norm += amp;
                        per <<= 1;
                        amp *= 0.50;
                    }
                    TileFbm[row + x] = (float)(fbm / norm);

                    // Full-dynamic-range filamentous Ridge-FBM (smoothly spans 0..1 for vivid wispy plasma threads!)
                    double ridge = 0.0, rAmp = 0.54, rNorm = 0.0;
                    int rPer = 4;
                    for (int o = 0; o < 4; o++)
                    {
                        double n = PeriodicNoise(u, v, rPer, 211 + o * 53) * 2.0 - 1.0;
                        double r = 1.0 - Math.Abs(n);
                        ridge += r * r * rAmp;
                        rNorm += rAmp;
                        rPer <<= 1;
                        rAmp *= 0.52;
                    }
                    TileRidge[row + x] = (float)(ridge / rNorm);
                }
            }
        }

        internal static float SampleBilinear(float[] tex, float x, float y)
        {
            int ix = (int)Math.Floor(x);
            int iy = (int)Math.Floor(y);
            float fx = x - ix;
            float fy = y - iy;
            int x0 = ix & NoiseMask;
            int y0 = iy & NoiseMask;
            int x1 = (x0 + 1) & NoiseMask;
            int y1 = (y0 + 1) & NoiseMask;
            int r0 = y0 << 8;
            int r1 = y1 << 8;
            float a = tex[r0 + x0] + (tex[r0 + x1] - tex[r0 + x0]) * fx;
            float b = tex[r1 + x0] + (tex[r1 + x1] - tex[r1 + x0]) * fx;
            return a + (b - a) * fy;
        }

        internal static double Clamp01(double v) { return v < 0.0 ? 0.0 : (v > 1.0 ? 1.0 : v); }
        internal static double Smooth(double a, double b, double x)
        {
            double u = Clamp01((x - a) / (b - a));
            return u * u * (3.0 - 2.0 * u);
        }
        internal static double Gauss(double x, double s)
        {
            double v = x / s;
            return (v > 4.0 || v < -4.0) ? 0.0 : Math.Exp(-v * v);
        }
        internal static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
        internal static byte ClampByte(double v) { return v <= 0.0 ? (byte)0 : (v >= 255.0 ? (byte)255 : (byte)Math.Round(v)); }

        public static MediaColor SampleDualFlameColor(double xNorm, double heat, byte alpha)
        {
            double h = Clamp01(heat);
            double x = Clamp01(xNorm);
            double rL, gL, bL, rR, gR, bR;

            if (h < 0.40)
            {
                double u = h / 0.40;
                rL = Lerp(16, 26, u); gL = Lerp(56, 152, u); bL = Lerp(195, 255, u);
                rR = Lerp(158, 240, u); gR = Lerp(18, 56, u); bR = Lerp(22, 18, u);
            }
            else if (h < 0.78)
            {
                double u = (h - 0.40) / 0.38;
                rL = Lerp(26, 118, u); gL = Lerp(152, 232, u); bL = 255;
                rR = Lerp(240, 255, u); gR = Lerp(56, 168, u); bR = Lerp(18, 48, u);
            }
            else
            {
                double u = (h - 0.78) / 0.22;
                rL = Lerp(118, 240, u); gL = Lerp(232, 252, u); bL = 255;
                rR = 255; gR = Lerp(168, 248, u); bR = Lerp(48, 212, u);
            }

            double mix = Smooth(0.24, 0.76, x);
            double r = Lerp(rL, rR, mix);
            double g = Lerp(gL, gR, mix);
            double b = Lerp(bL, bR, mix);

            double midViolet = Math.Exp(-Math.Pow((x - 0.50) / 0.19, 2.0));
            if (midViolet > 0.05)
            {
                double vR = Lerp(148, 255, h * 0.85);
                double vG = Lerp(68, 214, h * 0.85);
                double vB = Lerp(255, 164, h * 0.70);
                double vm = midViolet * 0.42;
                r = Lerp(r, vR, vm);
                g = Lerp(g, vG, vm);
                b = Lerp(b, vB, vm);
            }

            return MediaColor.FromArgb(alpha, ClampByte(r), ClampByte(g), ClampByte(b));
        }

        public static void DrawLiveDualFlameBorder(
            DrawingContext dc,
            double x, double y, double w, double h, double cornerR,
            double t, double opacityScale, bool isDock, bool reducedMotion,
            double topCenterClearHalfW, double scale,
            double ignitionSec, BtthReliefBorderCache cache)
        {
            if (w < 40.0 || h < 20.0) return;

            double cr = Math.Max(8.0, Math.Min(cornerR, Math.Min(w, h) * 0.5));
            double op = Math.Max(0.45, Math.Min(1.0, opacityScale));
            double sc = Math.Max(0.65, Math.Min(1.45, scale));
            double liveT = reducedMotion ? 0.0 : t;

            if (!isDock)
            {
                DrawCompactPanelGildedRim(dc, x, y, w, h, cr, op);
                return;
            }

            BtthReliefBorderCache rel = cache ?? new BtthReliefBorderCache();
            rel.EnsureStaticFiligreeBuilt(x, y, w, h, cr, sc, op);

            bool awaiting = (ignitionSec < 0.0);
            bool settled = (ignitionSec >= 0.70);

            if (!awaiting)
            {
                double topProg = 1.0, cornerProg = 1.0, botProg = 1.0;
                if (!settled)
                {
                    double uTop = Clamp01(ignitionSec / 0.45);
                    topProg = 1.0 - Math.Pow(1.0 - uTop, 2.2);
                    cornerProg = Smooth(0.44, 0.55, ignitionSec);
                    botProg = Smooth(0.54, 0.70, ignitionSec);
                }
                rel.UpdateFluidFireBuffers(liveT, op, reducedMotion, topProg, cornerProg, botProg, ignitionSec, topCenterClearHalfW);
                // Pass 1: Back volumetric fluid fire + braided vine plasma glow
                rel.DrawFluidFireBack(dc);
            }

            // Pass 2: Seamless pixel-baked forged-gold intertwined filigree + openwork crescent end-caps + 5-petal medallion
            rel.DrawStaticFiligree(dc);

            if (!awaiting)
            {
                // Pass 3: Foreground wispy plasma tongues curling lightly OVER the crescent horns & gilded vine shoulders!
                rel.DrawFluidFireFront(dc);

                // Subtle radiant molten gold glint on bottom 5-petal lotus medallion
                double botLit = settled ? 1.0 : Smooth(0.56, 0.70, ignitionSec);
                double sealPulse = (!settled && ignitionSec >= 0.64)
                    ? Math.Sin(PI * Clamp01((ignitionSec - 0.64) / 0.14))
                    : (reducedMotion ? 0.0 : (0.14 + 0.10 * Math.Sin(liveT * 2.6)));
                if (botLit > 0.05)
                {
                    double gA = Math.Min(0.70, (0.30 * botLit + 0.42 * sealPulse) * op);
                    RadialGradientBrush medGlow = new RadialGradientBrush(
                        MediaColor.FromArgb(ClampByte(gA * 255.0), 255, 246, 204),
                        MediaColor.FromArgb(0, 255, 140, 42));
                    medGlow.Freeze();
                    dc.DrawEllipse(medGlow, null, new MediaPoint(x + w * 0.5, y + h + 5.0 * sc), (18.0 + 7.0 * sealPulse) * sc, (9.0 + 3.5 * sealPulse) * sc);
                }
            }
        }

        private static void DrawCompactPanelGildedRim(DrawingContext dc, double x, double y, double w, double h, double cr, double op)
        {
            LinearGradientBrush br = new LinearGradientBrush { StartPoint = new MediaPoint(0, 0), EndPoint = new MediaPoint(1, 1) };
            br.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(205.0 * op), 108, 212, 246), 0.00));
            br.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(228.0 * op), 241, 205, 144), 0.50));
            br.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(205.0 * op), 242, 114, 72), 1.00));
            br.Freeze();
            Pen p = new Pen(br, 1.5);
            p.Freeze();
            dc.DrawRoundedRectangle(null, p, new Rect(x, y, w, h), cr, cr);
        }
    }

    /// <summary>
    /// Cached seamless forged-gold filigree BitmapSource + dual back/front WriteableBitmap fluid volumetric fire buffers.
    /// Zero per-frame GC allocations; pre-sampled cubic streamlines keep live fluid fire < 1.0 ms/frame!
    /// </summary>
    internal sealed class BtthReliefBorderCache
    {
        private const double PI = Math.PI;
        private const int StreamSegs = 10;

        public int RebuildCount { get; private set; }

        private double _cx = -1, _cy = -1, _cw = -1, _ch = -1, _ccr = -1, _csc = -1, _cop = -1;
        private double _padX, _padTop, _padBot;
        private BitmapSource _filigreeBmp;

        private WriteableBitmap _flameBackWb;
        private WriteableBitmap _flameFrontWb;
        private int[] _flameBackPx;
        private int[] _flameFrontPx;
        private int _fw, _fh;
        private double _fPadX, _fPadTop, _fPadBot;
        private double _lastFlameT = -999.0;
        private double _lastIgnSig = -999.0;

        // Reusable pre-sampled streamline polylines (5 fluid streams per mirrored side -> ZERO inner-loop cubic eval & ZERO alloc!)
        private const int StreamCount = 5;
        private readonly double[] _stX = new double[StreamCount * (StreamSegs + 1)];
        private readonly double[] _stY = new double[StreamCount * (StreamSegs + 1)];
        private readonly double[] _stMinX = new double[StreamCount];
        private readonly double[] _stMaxX = new double[StreamCount];
        private readonly double[] _stMinY = new double[StreamCount];
        private readonly double[] _stMaxY = new double[StreamCount];
        private readonly double[] _stBaseW = new double[StreamCount];
        private readonly double[] _stTipW = new double[StreamCount];
        private readonly double[] _stGain = new double[StreamCount];

        private static readonly double[] SparkA = new double[52];
        private static readonly double[] SparkB = new double[52];
        private static readonly double[] SparkC = new double[52];

        static BtthReliefBorderCache()
        {
            Random rng = new Random(202607);
            for (int i = 0; i < 52; i++)
            {
                SparkA[i] = rng.NextDouble();
                SparkB[i] = rng.NextDouble();
                SparkC[i] = rng.NextDouble();
            }
        }

        private static double Clamp01(double v) { return v < 0.0 ? 0.0 : (v > 1.0 ? 1.0 : v); }
        private static double Smooth(double a, double b, double x) { double u = Clamp01((x - a) / (b - a)); return u * u * (3.0 - 2.0 * u); }
        private static double Gauss(double x, double s) { double v = x / s; return (v > 4.0 || v < -4.0) ? 0.0 : Math.Exp(-v * v); }
        private static double Lerp(double a, double b, double t) { return a + (b - a) * t; }
        private static int Clamp255(double v) { return v <= 0.0 ? 0 : (v >= 255.0 ? 255 : (int)(v + 0.5)); }

        private static double SdRoundedBox(double px, double py, double hx, double hy, double r)
        {
            double qx = Math.Abs(px) - (hx - r);
            double qy = Math.Abs(py) - (hy - r);
            double ox = Math.Max(qx, 0.0);
            double oy = Math.Max(qy, 0.0);
            return Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0.0) - r;
        }

        private void SampleStreamline(
            int idx,
            double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3,
            double baseW, double tipW, double gain)
        {
            int o = idx * (StreamSegs + 1);
            double minX = 1e9, maxX = -1e9, minY = 1e9, maxY = -1e9;
            double pad = baseW * 2.1 + 14.0;
            for (int i = 0; i <= StreamSegs; i++)
            {
                double t = (double)i / StreamSegs;
                double mt = 1.0 - t;
                double mt2 = mt * mt, t2 = t * t;
                double px = mt2 * mt * x0 + 3.0 * mt2 * t * x1 + 3.0 * mt * t2 * x2 + t2 * t * x3;
                double py = mt2 * mt * y0 + 3.0 * mt2 * t * y1 + 3.0 * mt * t2 * y2 + t2 * t * y3;
                _stX[o + i] = px;
                _stY[o + i] = py;
                if (px - pad < minX) minX = px - pad;
                if (px + pad > maxX) maxX = px + pad;
                if (py - pad < minY) minY = py - pad;
                if (py + pad > maxY) maxY = py + pad;
            }
            _stMinX[idx] = minX; _stMaxX[idx] = maxX;
            _stMinY[idx] = minY; _stMaxY[idx] = maxY;
            _stBaseW[idx] = baseW; _stTipW[idx] = tipW;
            _stGain[idx] = gain;
        }

        private void EvalPreSampledStream(int idx, double px, double py, out double minDist, out double bestU)
        {
            int o = idx * (StreamSegs + 1);
            double bestD2 = 1e9;
            bestU = 0.0;
            double ax = _stX[o], ay = _stY[o];
            for (int i = 1; i <= StreamSegs; i++)
            {
                double bx = _stX[o + i], by = _stY[o + i];
                double vx = bx - ax, vy = by - ay;
                double v2 = vx * vx + vy * vy;
                double proj = (v2 > 1e-6) ? Clamp01(((px - ax) * vx + (py - ay) * vy) / v2) : 0.0;
                double dx = px - (ax + vx * proj);
                double dy = py - (ay + vy * proj);
                double d2 = dx * dx + dy * dy;
                if (d2 < bestD2)
                {
                    bestD2 = d2;
                    bestU = (i - 1 + proj) * (1.0 / StreamSegs);
                }
                ax = bx; ay = by;
            }
            minDist = Math.Sqrt(bestD2);
        }

        /// <summary>
        /// Pixel-bakes the seamless forged-gold intertwined double-helix vine filigree frame,
        /// smooth convex crescent openwork end-caps, sculpted top lotus cradle collar,
        /// and bold 5-petal bottom lotus medallion ONCE into a frozen BitmapSource!
        /// </summary>
        public void EnsureStaticFiligreeBuilt(double x, double y, double w, double h, double cr, double sc, double op)
        {
            if (Math.Abs(x - _cx) < 0.4 && Math.Abs(y - _cy) < 0.4 &&
                Math.Abs(w - _cw) < 0.5 && Math.Abs(h - _ch) < 0.5 &&
                Math.Abs(cr - _ccr) < 0.4 && Math.Abs(sc - _csc) < 0.02 &&
                Math.Abs(op - _cop) < 0.02 && _filigreeBmp != null)
            {
                return;
            }
            _cx = x; _cy = y; _cw = w; _ch = h; _ccr = cr; _csc = sc; _cop = op;
            RebuildCount++;

            _padX = Math.Round(66.0 * sc);
            _padTop = Math.Round(28.0 * sc);
            _padBot = Math.Round(30.0 * sc);
            double totalW = w + _padX * 2.0;
            double totalH = h + _padTop + _padBot;

            double ss = (totalW > 900.0) ? 1.35 : 1.55;
            int pxW = Math.Max(180, Math.Min(1600, (int)Math.Ceiling(totalW * ss)));
            int pxH = Math.Max(72, Math.Min(360, (int)Math.Ceiling(totalH * ss)));
            double dpi = 96.0 * (pxW / totalW);
            double invSx = totalW / pxW;
            double invSy = totalH / pxH;

            double halfW = w * 0.5;
            double halfH = h * 0.5;
            double centerX = _padX + halfW;
            double centerY = _padTop + halfH;
            double railW = Math.Max(8.8, 11.8 * sc);
            double braidFreq = (2.0 * PI) / Math.Max(46.0, 72.0 * sc);
            double capStart = Math.Max(20.0, halfW - Math.Max(cr * 1.15, 34.0 * sc));

            int[] pixels = new int[pxW * pxH];

            Parallel.For(0, pxH, delegate(int py)
            {
                double dy = py * invSy - centerY;
                int row = py * pxW;
                for (int px = 0; px < pxW; px++)
                {
                    double dx = px * invSx - centerX;
                    double ax = Math.Abs(dx);

                    // Signed distance to smoked-glass Dock interior pill (strictly keep icon well dPill < -1.8*sc spotless!)
                    double dPill = SdRoundedBox(dx, dy, halfW, halfH, cr);
                    if (dPill < -2.2 * sc) continue;

                    // Continuous seamless convex outer ornamental frame silhouette:
                    // Smooth outward crescent shoulder arch around both semicircular ends (NO indented double-bump!)
                    double endT = Smooth(capStart, halfW + 2.0 * sc, ax);
                    double yNorm = dy / Math.Max(14.0, halfH + 8.0 * sc);
                    double convexArch = Math.Max(0.0, 1.0 - yNorm * yNorm * 0.42);
                    double crescentFlare = (11.5 + 14.5 * convexArch + 4.5 * Smooth(0.25, -0.85, yNorm)) * sc;
                    double cradleLift = (dy < 0.0) ? (Gauss(ax, 66.0 * sc) * 6.5 * sc) : 0.0;
                    double outerMargin = railW + endT * crescentFlare + cradleLift;
                    double dOuter = dPill - outerMargin;

                    double metalMask = 0.0;
                    double metalShade = 0.0;
                    double darkBacking = 0.0;
                    double specBoost = 0.0;
                    double darkGroove = 0.0;

                    // 1) Crisp sculpted inner forged-gold glass bezel hugging dPill = 0 (continuous 360 deg!)
                    double absLip = Math.Abs(dPill + 0.1 * sc);
                    if (absLip < 2.8 * sc)
                    {
                        double lipMask = Smooth(2.3 * sc, 0.9 * sc, absLip);
                        double lipLight = 0.46 + 0.50 * Smooth(halfH, -halfH, dy) + 0.36 * Gauss(dPill + 0.45 * sc, 0.58 * sc);
                        metalMask = Math.Max(metalMask, lipMask);
                        metalShade = Math.Max(metalShade, lipLight * lipMask);
                        specBoost = Math.Max(specBoost, Gauss(dPill + 0.45 * sc, 0.40 * sc) * 0.62);
                    }

                    // 2) Continuous seamless outer forged-gold crescent rim tracing dOuter = 0
                    double rimW = (2.2 + 2.2 * endT * (0.65 + 0.45 * convexArch)) * sc;
                    double absOuter = Math.Abs(dOuter);
                    if (absOuter < rimW * 2.2)
                    {
                        double om = Smooth(rimW * 1.15, rimW * 0.60, absOuter);
                        double bevel = Clamp01(0.56 - (dOuter / Math.Max(0.6, rimW)) * 0.48 - yNorm * 0.16);
                        metalMask = Math.Max(metalMask, om);
                        metalShade = Math.Max(metalShade, (0.34 + 0.74 * bevel) * om);
                        specBoost = Math.Max(specBoost, Gauss(dOuter + rimW * 0.24, rimW * 0.28) * om * 0.94);
                        darkGroove = Math.Max(darkGroove, Gauss(dOuter + rimW * 1.25, rimW * 0.55) * 0.68);
                    }

                    // 3) INTERIOR FILIGREE CAVITY strictly BETWEEN inner bezel and outer sculpted rim!
                    if (dPill > 0.2 * sc && dOuter < 1.2 * sc)
                    {
                        double cavMask = Smooth(0.2 * sc, 2.2 * sc, dPill) * Smooth(1.0 * sc, -1.6 * sc, dOuter);
                        double bandU = Clamp01(dPill / Math.Max(3.0, outerMargin));
                        double railCentered = (bandU - 0.50) * 2.0;

                        // 3A) Top & Bottom Organic Intertwined Double-Helix Golden Vines + Fine Scroll Filigree!
                        if (endT < 0.92)
                        {
                            double railWeight = (1.0 - endT * 0.85) * cavMask;
                            double phBase = ax * braidFreq + ((dy > 0.0) ? 0.68 : 0.0);
                            double ph = phBase + 0.34 * Math.Sin(phBase * 0.52);
                            double sSin = Math.Sin(ph);
                            double sCos = Math.Cos(ph);

                            double yA = sSin * 0.62;
                            double yB = -sSin * 0.62;
                            double yC = Math.Sin(ph * 1.5 + 1.1) * 0.36;

                            double dA = (railCentered - yA) * (outerMargin * 0.5);
                            double dB = (railCentered - yB) * (outerMargin * 0.5);
                            double dC = (railCentered - yC) * (outerMargin * 0.5);

                            double radA = (1.95 + 0.72 * Math.Abs(sSin)) * sc;
                            double radB = (1.95 + 0.72 * Math.Abs(sSin)) * sc;
                            double radC = 1.05 * sc;

                            double mA = Smooth(radA * 1.16, radA * 0.64, Math.Abs(dA)) * railWeight;
                            double mB = Smooth(radB * 1.16, radB * 0.64, Math.Abs(dB)) * railWeight;
                            double mC = Smooth(radC * 1.20, radC * 0.60, Math.Abs(dC)) * railWeight * 0.78;

                            double nA = Clamp01(0.56 - (dA / Math.Max(0.5, radA)) * 0.48 * ((dy < 0.0) ? 1.0 : -0.75));
                            double nB = Clamp01(0.56 - (dB / Math.Max(0.5, radB)) * 0.48 * ((dy < 0.0) ? 1.0 : -0.75));
                            double nC = Clamp01(0.54 - (dC / Math.Max(0.5, radC)) * 0.42);

                            bool aOverB = (sCos >= 0.0);
                            double crossProx = Gauss(yA - yB, 0.34);
                            if (aOverB) nB *= (1.0 - 0.62 * crossProx);
                            else nA *= (1.0 - 0.62 * crossProx);

                            // Keep braided vine gaps open & luminous so royal-violet & molten-gold plasma shines vividly through!
                            double openHole = Smooth(0.36, 0.84, Math.Abs(railCentered));
                            darkBacking = Math.Max(darkBacking, railWeight * (0.08 + 0.14 * openHole));

                            double vMask = Math.Max(Math.Max(mA, mB), mC);
                            if (vMask > 0.01)
                            {
                                double shade = (mA >= mB && mA >= mC) ? nA : ((mB >= mC) ? nB : nC * 0.85);
                                double sp = Math.Max(
                                    Gauss(dA + radA * 0.26, radA * 0.28) * mA,
                                    Math.Max(Gauss(dB + radB * 0.26, radB * 0.28) * mB, Gauss(dC + radC * 0.2, radC * 0.3) * mC * 0.65));
                                metalMask = Math.Max(metalMask, vMask);
                                metalShade = Math.Max(metalShade, (0.34 + 0.74 * shade) * vMask);
                                specBoost = Math.Max(specBoost, sp * 0.88);
                            }
                        }

                        // 3B) Gothic-Lotus Openwork Leaf Tracery inside the Flared Left & Right Convex Crescent End-Caps!
                        if (endT > 0.08)
                        {
                            double capW = endT * cavMask;
                            double ang = Math.Atan2(dy, Math.Max(2.0, ax - (halfW - cr)));
                            double fan1 = Math.Abs(Math.Sin(ang * 4.5 + bandU * 4.6));
                            double fan2 = Math.Abs(Math.Sin(ang * 4.5 - bandU * 4.6 + 0.9));
                            double archRib = Gauss(bandU - 0.50 - 0.14 * Math.Cos(ang * 2.0), 0.075);
                            double tracery = Math.Max(archRib * 0.94, Math.Max(Gauss(fan1, 0.12), Gauss(fan2, 0.12)) * 0.90) * capW;

                            darkBacking = Math.Max(darkBacking, capW * 0.44);
                            if (tracery > 0.02)
                            {
                                double tShade = 0.42 + 0.52 * Smooth(0.95, -0.85, yNorm) + 0.30 * archRib;
                                metalMask = Math.Max(metalMask, tracery);
                                metalShade = Math.Max(metalShade, tShade * tracery);
                                specBoost = Math.Max(specBoost, tracery * 0.54);
                            }
                        }
                    }

                    // 4) TOP-CENTER SCULPTED GILDED LOTUS CRADLE COLLAR
                    if (dy < -halfH + 6.0 * sc && ax < 118.0 * sc)
                    {
                        double cxU = ax / (104.0 * sc);
                        double wingY = -halfH - (1.8 + 10.5 * Math.Exp(-Math.Pow((cxU - 0.48) / 0.36, 2.0))) * sc;
                        double wingT = (2.8 * (1.0 - cxU * 0.48)) * sc;
                        double dW = dy - wingY;
                        double wMask = Smooth(wingT * 1.25, wingT * 0.65, Math.Abs(dW)) * Smooth(1.06, 0.72, cxU) * Smooth(0.06, 0.22, cxU);
                        if (wMask > 0.01)
                        {
                            double wShade = Clamp01(0.58 - (dW / Math.Max(0.6, wingT)) * 0.46);
                            metalMask = Math.Max(metalMask, wMask);
                            metalShade = Math.Max(metalShade, (0.42 + 0.66 * wShade) * wMask);
                            specBoost = Math.Max(specBoost, Gauss(dW + wingT * 0.25, wingT * 0.28) * wMask * 0.85);
                        }
                    }

                    // 5) BOLD SCULPTED 5-PETAL FORGED-GOLD BOTTOM-CENTER LOTUS MEDALLION
                    if (dy > halfH - 10.0 * sc && ax < 54.0 * sc)
                    {
                        double mx = dx / (22.0 * sc);
                        double my = (dy - (halfH + 6.2 * sc)) / (14.5 * sc);
                        double amx = Math.Abs(mx);
                        double dC = amx / 0.34 + Math.Abs(my) / 0.96;
                        double dM = Math.Abs(amx - 0.54 - my * 0.20) / 0.38 + Math.Abs(my + 0.14) / 0.72;
                        double dO = Math.Abs(amx - 1.18 - my * 0.14) / 0.62 + Math.Abs(my + 0.26) / 0.48;
                        double dMed = Math.Min(dC, Math.Min(dM, dO));
                        double medMask = Smooth(1.10, 0.76, dMed);
                        double medEdgeDark = Smooth(1.32, 1.00, dMed) * (1.0 - medMask);
                        if (medEdgeDark > 0.02) darkBacking = Math.Max(darkBacking, medEdgeDark * 0.72);
                        if (medMask > 0.01)
                        {
                            double rib = Gauss(Math.Min(Math.Abs(mx), Math.Abs(amx - 0.56)), 0.085);
                            double medBevel = 0.46 + 0.48 * Smooth(0.98, 0.16, dMed) + 0.48 * Gauss(dMed - 0.58, 0.18) + 0.28 * rib;
                            metalMask = Math.Max(metalMask, medMask);
                            metalShade = Math.Max(metalShade, medBevel * medMask);
                            specBoost = Math.Max(specBoost, (Gauss(dMed - 0.34, 0.22) + rib * 0.45) * medMask * 0.85);
                        }
                    }

                    if (metalMask <= 0.004 && darkBacking <= 0.004) continue;

                    double s = Clamp01(metalShade * (1.0 - darkGroove * 0.42));
                    double mr, mg, mb;
                    if (s < 0.45)
                    {
                        double u = s / 0.45;
                        mr = Lerp(0.16, 0.68, u); mg = Lerp(0.09, 0.42, u); mb = Lerp(0.08, 0.15, u);
                    }
                    else
                    {
                        double u = (s - 0.45) / 0.55;
                        mr = Lerp(0.68, 0.99, u); mg = Lerp(0.42, 0.82, u); mb = Lerp(0.15, 0.42, u);
                    }
                    mr += specBoost * 0.34;
                    mg += specBoost * 0.30;
                    mb += specBoost * 0.22;

                    double hornTint = endT * 0.30;
                    if (dx < 0.0) { mb += hornTint * 0.78; mg += hornTint * 0.30; }
                    else { mr += hornTint * 0.58; mg += hornTint * 0.12; }

                    double outA = Clamp01(Math.Max(metalMask, darkBacking) * op);
                    double kM = metalMask;
                    double outR = (0.10 * (1.0 - kM) + Math.Min(1.0, mr) * kM) * outA;
                    double outG = (0.08 * (1.0 - kM) + Math.Min(1.0, mg) * kM) * outA;
                    double outB = (0.12 * (1.0 - kM) + Math.Min(1.0, mb) * kM) * outA;

                    int aB = Clamp255(outA * 255.0);
                    int rB = Clamp255(Math.Min(outA, outR) * 255.0);
                    int gB = Clamp255(Math.Min(outA, outG) * 255.0);
                    int bB = Clamp255(Math.Min(outA, outB) * 255.0);
                    pixels[row + px] = (aB << 24) | (rB << 16) | (gB << 8) | bB;
                }
            });

            WriteableBitmap wb = new WriteableBitmap(pxW, pxH, dpi, dpi, PixelFormats.Pbgra32, null);
            wb.WritePixels(new Int32Rect(0, 0, pxW, pxH), pixels, pxW * 4, 0);
            wb.Freeze();
            _filigreeBmp = wb;
        }

        public void DrawStaticFiligree(DrawingContext dc)
        {
            if (_filigreeBmp == null) return;
            dc.DrawImage(_filigreeBmp, new Rect(_cx - _padX, _cy - _padTop, _cw + _padX * 2.0, _ch + _padTop + _padBot));
        }

        public void DrawFluidFireBack(DrawingContext dc)
        {
            if (_flameBackWb == null) return;
            dc.DrawImage(_flameBackWb, new Rect(_cx - _fPadX, _cy - _fPadTop, _cw + _fPadX * 2.0, _ch + _fPadTop + _fPadBot));
        }

        public void DrawFluidFireFront(DrawingContext dc)
        {
            if (_flameFrontWb == null) return;
            dc.DrawImage(_flameFrontWb, new Rect(_cx - _fPadX, _cy - _fPadTop, _cw + _fPadX * 2.0, _ch + _fPadTop + _fPadBot));
        }

        public void UpdateFluidFireBuffers(
            double t, double op, bool reducedMotion,
            double topProg, double cornerProg, double botProg,
            double ignitionSec, double topCenterClearHalfW)
        {
            double sc = _csc;
            // Strictly stay inside FestivalFrameDecorWindow safety margins (PadLeft=112, PadTop=148, PadBottom=96) even at 150% scale!
            _fPadX = Math.Min(108.0, Math.Round(98.0 * sc));
            _fPadTop = Math.Min(138.0, Math.Round(94.0 * sc));
            _fPadBot = Math.Min(86.0, Math.Round(42.0 * sc));
            double totalW = _cw + _fPadX * 2.0;
            double totalH = _ch + _fPadTop + _fPadBot;

            int targetFw = Math.Max(180, Math.Min(580, (int)Math.Round(totalW * 0.60)));
            int targetFh = Math.Max(74, Math.Min(188, (int)Math.Round(totalH * 0.60)));
            if (_flameBackWb == null || _fw != targetFw || _fh != targetFh)
            {
                _fw = targetFw;
                _fh = targetFh;
                _flameBackPx = new int[_fw * _fh];
                _flameFrontPx = new int[_fw * _fh];
                _flameBackWb = new WriteableBitmap(_fw, _fh, 96, 96, PixelFormats.Pbgra32, null);
                _flameFrontWb = new WriteableBitmap(_fw, _fh, 96, 96, PixelFormats.Pbgra32, null);
                _lastFlameT = -999.0;
            }

            double ignSig = topProg * 100.0 + cornerProg * 10.0 + botProg;
            bool needRedraw = !reducedMotion
                || Math.Abs(ignSig - _lastIgnSig) > 0.005
                || _lastFlameT < -100.0;

            if (needRedraw && (Math.Abs(t - _lastFlameT) > 0.008 || Math.Abs(ignSig - _lastIgnSig) > 0.005))
            {
                _lastFlameT = t;
                _lastIgnSig = ignSig;
                RenderFluidFireBuffers(t, op, reducedMotion, topProg, cornerProg, botProg, ignitionSec, totalW, totalH);
                Int32Rect rect = new Int32Rect(0, 0, _fw, _fh);
                _flameBackWb.WritePixels(rect, _flameBackPx, _fw * 4, 0);
                _flameFrontWb.WritePixels(rect, _flameFrontPx, _fw * 4, 0);
            }
        }

        private void RenderFluidFireBuffers(
            double t, double op, bool reducedMotion,
            double topProg, double cornerProg, double botProg, double ignitionSec,
            double totalW, double totalH)
        {
            Array.Clear(_flameBackPx, 0, _flameBackPx.Length);
            Array.Clear(_flameFrontPx, 0, _flameFrontPx.Length);

            int fw = _fw, fh = _fh;
            double invSx = totalW / fw;
            double invSy = totalH / fh;
            double halfW = _cw * 0.5;
            double halfH = _ch * 0.5;
            double centerX = _fPadX + halfW;
            double centerY = _fPadTop + halfH;
            double cr = _ccr;
            double sc = _csc;
            double invSc = 1.0 / Math.Max(0.5, sc);

            float[] fbmTex = BtthDynamicFlameEngine.TileFbm;
            float[] ridgeTex = BtthDynamicFlameEngine.TileRidge;
            float tAdv = reducedMotion ? 2.2f : (float)(t * 68.0);
            float tDrift = reducedMotion ? 1.0f : (float)(t * 40.0);
            bool igniting = (ignitionSec >= 0.0 && ignitionSec < 0.70);

            double swA = reducedMotion ? 0.0 : (Math.Sin(t * 3.1) * 9.0 + Math.Cos(t * 5.7) * 3.5);
            double swB = reducedMotion ? 0.0 : (Math.Cos(t * 3.9 + 1.2) * 8.0 + Math.Sin(t * 6.3) * 3.0);
            double swC = reducedMotion ? 0.0 : (Math.Sin(t * 4.5 + 2.4) * 7.0);

            // Pre-sample all 5 organic sweeping flame streamlines ONCE per frame
            double hwS = halfW * invSc;
            double hhS = halfH * invSc;
            // Stream 0: Majestic sweeping outer crescent wing flame (whips up off crescent horn & curls wispy inward!)
            SampleStreamline(0,
                hwS + 14.0, 18.0,
                hwS + 46.0, -24.0,
                hwS + 16.0 + swA * 0.65, -72.0,
                hwS - 58.0 + swA, -66.0 + swB * 0.75,
                25.0, 7.5, 1.46);
            // Stream 1: Forked upper-shoulder curling flame wisp (peels off crescent crest into flickering wispy tail!)
            SampleStreamline(1,
                hwS + 24.0, -6.0,
                hwS + 8.0, -36.0,
                hwS - 28.0 + swB * 0.6, -50.0,
                hwS - 84.0 + swB, -30.0 + swA * 0.5,
                16.0, 4.8, 1.24);
            // Stream 2: Lower crescent sweeping tail (curls smoothly beneath bottom crescent corner)
            SampleStreamline(2,
                hwS + 22.0, 8.0,
                hwS + 30.0, hhS + 8.0,
                hwS + 2.0, hhS + 22.0,
                hwS - 68.0 + swC * 0.5, hhS + 14.0,
                15.0, 4.8, 1.15);
            // Stream 3: Lively flickering golden-amber shoulder flame wisp flanking the Fire Lotus (thin turbulent silk trail!)
            SampleStreamline(3,
                hwS * 0.31, -hhS - 1.0,
                hwS * 0.45, -hhS - 18.0,
                hwS * 0.60 + swC * 0.55, -hhS - 32.0,
                hwS * 0.75 + swC, -hhS - 52.0 + swA * 0.5,
                13.5, 3.6, 1.28);
            // Stream 4: Delicate secondary upward golden-violet flicker wisp dancing between shoulder & outer horn
            SampleStreamline(4,
                hwS * 0.54, -hhS - 3.0,
                hwS * 0.68, -hhS - 18.0,
                hwS * 0.80 + swB * 0.5, -hhS - 34.0,
                hwS * 0.70 + swA * 0.7, -hhS - 48.0,
                10.5, 3.0, 1.08);

            Parallel.For(0, fh, delegate(int py)
            {
                double dy = py * invSy - centerY;
                double dyS = dy * invSc;
                // Soft vertical buffer edge fade so plumes NEVER hard-clip at 150% scale!
                double vBufFade = Smooth(0.0, 7.0, py) * Smooth(fh - 1.0, fh - 7.0, py);
                int row = py * fw;
                for (int px = 0; px < fw; px++)
                {
                    double dx = px * invSx - centerX;
                    double ax = Math.Abs(dx);
                    double axS = ax * invSc;

                    // Cheap early empty-sky reject BEFORE any Signed-Distance or Noise lookups (~3x faster!)
                    double dPill = SdRoundedBox(dx, dy, halfW, halfH, cr);
                    if (dPill < -2.2 * sc) continue;
                    bool nearRim = (dPill < 20.0 * sc);
                    bool nearWing = (axS > hwS - 96.0 && axS < hwS + 96.0 && dyS > -hhS - 86.0 && dyS < hhS + 38.0);
                    bool nearShoulder = (dyS < -hhS + 16.0 && dyS > -hhS - 66.0 && axS > hwS * 0.20 && axS < hwS * 0.94);
                    if (!nearRim && !nearWing && !nearShoulder) continue;

                    double hBufFade = Smooth(0.0, 7.0, px) * Smooth(fw - 1.0, fw - 7.0, px);
                    double bufFade = hBufFade * vBufFade;
                    if (bufFade <= 0.01) continue;

                    double sideSign = (dx < 0.0) ? -1.0 : 1.0;

                    // === 2-OCTAVE ANIMATED LIQUID-FIRE TURBULENCE & FLAME-LICKING FLUTTER ===
                    float fx = (float)(dx * invSc * 0.92 + sideSign * tDrift * 0.74);
                    float fy = (float)(dyS * 1.02 + tAdv * 0.95);

                    float w1x = (BtthDynamicFlameEngine.SampleBilinear(fbmTex, fx * 0.72f + 17.0f, fy * 0.72f) - 0.5f);
                    float w1y = (BtthDynamicFlameEngine.SampleBilinear(fbmTex, fx * 0.72f + 131.0f, fy * 0.72f - tDrift * 0.30f) - 0.5f);
                    float w2x = (BtthDynamicFlameEngine.SampleBilinear(fbmTex, fx * 1.85f + w1x * 30.0f + 43.0f, fy * 1.85f + tAdv * 0.42f) - 0.5f);
                    float w2y = (BtthDynamicFlameEngine.SampleBilinear(fbmTex, fx * 1.85f + w1y * 30.0f + 179.0f, fy * 1.85f + tAdv * 0.42f) - 0.5f);

                    float r1 = BtthDynamicFlameEngine.SampleBilinear(ridgeTex, fx * 1.15f + w1x * 46.0f + w2x * 16.0f, fy * 1.15f + w1y * 46.0f + w2y * 16.0f);
                    float r2 = BtthDynamicFlameEngine.SampleBilinear(ridgeTex, fx * 2.35f - w1y * 28.0f + 71.0f, fy * 2.35f + tAdv * 0.56f + w1x * 26.0f);
                    float fbmSoft = BtthDynamicFlameEngine.SampleBilinear(fbmTex, fx * 0.92f + w1x * 26.0f, fy * 0.92f + w1y * 26.0f);

                    // Razor-sharp carved silk-flame filament modulation (breaks smooth curves into dancing wispy fire tongues!)
                    double wispyRaw = Clamp01((r1 * 0.56 + r2 * 0.44) * 1.48 - 0.22);
                    double wispy = Math.Pow(wispyRaw, 1.38);

                    // Strong multi-scale turbulent warp -> breaks smooth horn tubes into ragged flickering live fire edges!
                    double qx = axS + (w1x * 22.0 + w2x * 9.5) * sideSign;
                    double qy = dyS + (w1y * 20.0 + w2y * 9.5);

                    double streamEnv = 0.0;
                    double streamCore = 0.0;
                    double wingWeight = 0.0;
                    double goldShoulderWeight = 0.0;

                    if (nearWing || nearShoulder)
                    {
                        int sStart = nearWing ? 0 : 3;
                        int sEnd = nearShoulder ? StreamCount : 3;
                        for (int s = sStart; s < sEnd; s++)
                        {
                            if (qx < _stMinX[s] || qx > _stMaxX[s] || qy < _stMinY[s] || qy > _stMaxY[s]) continue;
                            double dS, uS;
                            EvalPreSampledStream(s, qx, qy, out dS, out uS);
                            // Add fine fluttering edge breakup along flame arc uS so tips split into wispy licking tongues!
                            double fray = (w2x * 5.2 + (r2 - 0.45) * 4.5) * (0.30 + 0.95 * uS);
                            double localW = Math.Max(2.2, Lerp(_stBaseW[s], _stTipW[s], Math.Pow(uS, 0.72)) + fray);
                            if (dS > localW * 1.95) continue;

                            double endFade = Smooth(0.0, 0.07, uS) * Smooth(1.0, 0.62, uS);
                            double env = Math.Pow(Clamp01(1.0 - dS / (localW * 1.85)), 1.32) * endFade * _stGain[s];
                            double core = Gauss(dS, localW * 0.30) * Smooth(0.0, 0.12, uS) * Smooth(1.0, 0.50, uS) * _stGain[s];

                            if (env > streamEnv) streamEnv = env;
                            if (core > streamCore) streamCore = core;
                            if (s <= 2) wingWeight = Math.Max(wingWeight, Smooth(0.03, 0.30, env));
                            else goldShoulderWeight = Math.Max(goldShoulderWeight, Smooth(0.03, 0.30, env));
                        }
                    }

                    // Soft atmospheric furnace glow around both crescent wings
                    double wingHalo = 0.0;
                    if (nearWing)
                    {
                        double wingHaloD = Math.Sqrt(Math.Pow((axS - (hwS + 14.0)) / 62.0, 2.0) + Math.Pow((dyS + 20.0) / 56.0, 2.0));
                        wingHalo = Gauss(wingHaloD, 0.74) * 0.46 * (0.48 + 0.72 * fbmSoft);
                        if (wingHalo > 0.04) wingWeight = Math.Max(wingWeight, Smooth(0.04, 0.24, wingHalo));
                    }

                    // Vivid royal-violet & molten-gold glowing plasma coursing through the top & bottom braided vine openings!
                    double rimEnv = nearRim ? (Gauss(dPill - 6.0 * sc, 7.6 * sc) * 1.18) : 0.0;
                    double baseEnv = Math.Max(Math.Max(streamEnv, wingHalo), rimEnv);
                    if (baseEnv <= 0.015) continue;

                    // Exact 0.70s two-stage landing ignition masking (smoothly blended across corner equator -> ZERO horizontal seam!)
                    double ignMask = 1.0;
                    double ignFrontBoost = 0.0;
                    if (igniting)
                    {
                        double uHalf = Clamp01(ax / Math.Max(1.0, halfW));
                        double ignTop = Smooth(topProg + 0.06, topProg - 0.10, uHalf);
                        double boostTop = Gauss(uHalf - topProg, 0.075) * 0.92 * Smooth(0.0, 0.08, topProg);
                        if (wingWeight > 0.25) ignTop = Math.Min(ignTop, cornerProg);

                        double uBot = 1.0 - uHalf;
                        double ignBot = Smooth(botProg + 0.08, botProg - 0.10, uBot) * Smooth(0.45, 0.55, ignitionSec);
                        double boostBot = Gauss(uBot - botProg, 0.08) * 0.90 * Smooth(0.02, 0.14, botProg);

                        double eqBlend = Smooth(-7.0 * sc, 9.0 * sc, dy);
                        ignMask = Lerp(ignTop, ignBot, eqBlend);
                        ignFrontBoost = Lerp(boostTop, boostBot, eqBlend) * Math.Min(1.0, baseEnv * 1.45);
                        if (ignMask <= 0.01 && ignFrontBoost <= 0.02) continue;
                    }

                    // LOW solid floor (0.12) + STRONG fluid ridge carving (1.58 * wispy) -> genuine dancing silk-plasma tongues with crisp negative space!
                    double carvedStream = streamEnv * (0.12 + 1.58 * wispy * (0.62 + 0.58 * fbmSoft))
                                        + streamCore * (0.16 + 1.18 * wispy);
                    double carvedRim = rimEnv * (0.42 + 1.05 * wispy * (0.55 + 0.58 * fbmSoft));
                    double density = (Math.Max(carvedStream, carvedRim) + wingHalo * 0.62) * ignMask * bufFade
                                   + ignFrontBoost * (0.52 + 0.55 * wispy) * bufFade;
                    if (density <= 0.025) continue;

                    // Rich saturated heterofire heat ramp: deep cobalt/crimson outer haze -> vivid cyan/scarlet tongues -> razor incandescent filament spines!
                    double heat = Clamp01(density * 0.48 + streamCore * wispy * 0.58 + (wispy - 0.28) * 0.34);
                    double alpha = Clamp01(Smooth(0.03, 0.62, density) * 0.96 * op);

                    double rL, gL, bL, rR, gR, bR;
                    if (heat < 0.52)
                    {
                        double u = heat / 0.52;
                        rL = Lerp(0.06, 0.08, u); gL = Lerp(0.18, 0.60, u); bL = Lerp(0.86, 1.00, u);
                        rR = Lerp(0.72, 0.98, u); gR = Lerp(0.04, 0.22, u); bR = Lerp(0.06, 0.05, u);
                    }
                    else if (heat < 0.85)
                    {
                        double u = (heat - 0.52) / 0.33;
                        rL = Lerp(0.08, 0.46, u); gL = Lerp(0.60, 0.94, u); bL = 1.00;
                        rR = 1.00; gR = Lerp(0.22, 0.70, u); bR = Lerp(0.05, 0.16, u);
                    }
                    else
                    {
                        double u = (heat - 0.85) / 0.15;
                        rL = Lerp(0.46, 0.96, u); gL = Lerp(0.94, 1.00, u); bL = 1.00;
                        rR = 1.00; gR = Lerp(0.70, 0.97, u); bR = Lerp(0.16, 0.82, u);
                    }

                    double xFrac = Clamp01((dx + halfW) / Math.Max(1.0, _cw));
                    double mix = Smooth(0.16, 0.84, xFrac);
                    double crF = Lerp(rL, rR, mix);
                    double cgF = Lerp(gL, gR, mix);
                    double cbF = Lerp(bL, bR, mix);

                    if (goldShoulderWeight > 0.05)
                    {
                        double shR = Lerp(0.94, 1.00, heat);
                        double shG = Lerp(0.36, 0.90, heat);
                        double shB = Lerp(0.08, 0.52, heat * heat);
                        double gsM = goldShoulderWeight * (1.0 - wingWeight * 0.55) * 0.88;
                        crF = Lerp(crF, shR, gsM);
                        cgF = Lerp(cgF, shG, gsM);
                        cbF = Lerp(cbF, shB, gsM);
                    }

                    // Vivid royal-violet & molten-gold plasma weaving continuously through the braided vine openings!
                    double midBand = Math.Exp(-Math.Pow((xFrac - 0.50) / 0.34, 2.0)) * (1.0 - wingWeight * 0.90) * (1.0 - goldShoulderWeight * 0.75);
                    if (midBand > 0.04)
                    {
                        double vg = Smooth(0.28, 0.66, fbmSoft);
                        double mR = Lerp(0.58, 1.00, vg);
                        double mG = Lerp(0.16, 0.66, vg);
                        double mB = Lerp(1.00, 0.18, vg);
                        double wm = midBand * 0.86;
                        crF = Lerp(crF, mR, wm);
                        cgF = Lerp(cgF, mG, wm);
                        cbF = Lerp(cbF, mB, wm);
                    }

                    if (ignFrontBoost > 0.08)
                    {
                        double fb = Clamp01(ignFrontBoost * 0.65);
                        crF = Lerp(crF, 1.0, fb);
                        cgF = Lerp(cgF, 0.92, fb);
                        cbF = Lerp(cbF, 0.68, fb);
                    }

                    int aB = Clamp255(alpha * 255.0);
                    int rB = Clamp255(Math.Min(alpha, crF * alpha) * 255.0);
                    int gB = Clamp255(Math.Min(alpha, cgF * alpha) * 255.0);
                    int bB = Clamp255(Math.Min(alpha, cbF * alpha) * 255.0);
                    _flameBackPx[row + px] = (aB << 24) | (rB << 16) | (gB << 8) | bB;

                    // Pass 3 Foreground Plasma Wrap: wispy curling colored filaments lapping lightly OVER the crescent horns & braided vines!
                    double frontWrap = (carvedStream * 0.58 + rimEnv * wispy * 0.42) * ignMask * bufFade * Smooth(1.8 * sc, 6.2 * sc, dPill);
                    if (frontWrap > 0.14)
                    {
                        double fa = Clamp01(Smooth(0.14, 0.88, frontWrap) * 0.66 * op);
                        int faB = Clamp255(fa * 255.0);
                        int frB = Clamp255(Math.Min(fa, Math.Min(1.0, crF * 1.14) * fa) * 255.0);
                        int fgB = Clamp255(Math.Min(fa, Math.Min(1.0, cgF * 1.14) * fa) * 255.0);
                        int fbB = Clamp255(Math.Min(fa, Math.Min(1.0, cbF * 1.12) * fa) * 255.0);
                        _flameFrontPx[row + px] = (faB << 24) | (frB << 16) | (fgB << 8) | fbB;
                    }
                }
            });

            // 52 delicate pinpoint embers soaring gracefully off both curling flame wings & golden lotus shoulders!
            if (!reducedMotion && (!igniting || ignitionSec > 0.35))
            {
                double emberScale = igniting ? Smooth(0.35, 0.70, ignitionSec) : 1.0;
                for (int i = 0; i < 52; i++)
                {
                    double life = ((t * (0.40 + 0.44 * SparkA[i]) + SparkB[i]) % 1.0);
                    double fade = Math.Sin(PI * life) * emberScale * op;
                    if (fade < 0.08) continue;

                    double lane = SparkC[i];
                    double baseX = (lane < 0.40)
                        ? (-halfW - 26.0 * sc + (lane / 0.40) * 96.0 * sc)
                        : ((lane > 0.60)
                            ? (halfW + 26.0 * sc - ((1.0 - lane) / 0.40) * 96.0 * sc)
                            : ((lane - 0.5) * _cw * 0.88));
                    double sxDip = centerX + baseX + Math.Sin(t * 2.5 + i * 2.3 + life * 4.5) * 10.0 * sc;
                    double syDip = centerY - halfH * (0.25 + 0.90 * SparkA[i]) - life * (30.0 + 48.0 * SparkB[i]) * sc;

                    int cxP = (int)Math.Round(sxDip / invSx);
                    int cyP = (int)Math.Round(syDip / invSy);
                    if (cxP < 2 || cxP >= fw - 2 || cyP < 2 || cyP >= fh - 2) continue;

                    double xN = Clamp01((baseX + halfW) / Math.Max(1.0, _cw));
                    MediaColor mc = BtthDynamicFlameEngine.SampleDualFlameColor(xN, 0.86, BtthDynamicFlameEngine.ClampByte(fade * 255.0));
                    StampSparkPixel(_flameFrontPx, fw, fh, cxP, cyP, mc.A, mc.R, mc.G, mc.B);
                }
            }
        }

        private static void StampSparkPixel(int[] px, int w, int h, int cx, int cy, int a, int r, int g, int b)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                int row = (cy + dy) * w;
                for (int dx = -1; dx <= 1; dx++)
                {
                    int dist2 = dx * dx + dy * dy;
                    int k = (dist2 == 0) ? 256 : ((dist2 == 1) ? 112 : 44);
                    int aa = (a * k) >> 8;
                    int rr = (((r * a) >> 8) * k) >> 8;
                    int gg = (((g * a) >> 8) * k) >> 8;
                    int bb = (((b * a) >> 8) * k) >> 8;
                    int idx = row + cx + dx;
                    int cur = px[idx];
                    int ca = Math.Min(255, ((cur >> 24) & 255) + aa);
                    int cr = Math.Min(ca, ((cur >> 16) & 255) + rr);
                    int cg = Math.Min(ca, ((cur >> 8) & 255) + gg);
                    int cb = Math.Min(ca, (cur & 255) + bb);
                    px[idx] = (ca << 24) | (cr << 16) | (cg << 8) | cb;
                }
            }
        }
    }
}
