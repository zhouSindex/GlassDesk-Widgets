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
}
