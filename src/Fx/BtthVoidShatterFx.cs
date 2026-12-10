using System;
using System.Threading.Tasks;

namespace GlassDesk
{
    /// <summary>
    /// Cinema-grade Spacetime Turbulence &amp; Dimensional Fracture VFX engine (时空紊乱 + 空间碎裂):
    /// 1) Bilinearly-interpolated half-res Voronoi Mirror-Dimension tessellation (36 interlocking reality panes,
    ///    ZERO blocky stair-stepping — razor-fine crystalline glass fracture veins!)
    /// 2) High-speed LUT-driven post-process gravitational wave warp + RGB chromatic prism dispersion + glitch shear
    /// 3) 6 needle-sharp jagged Abyssal Void Tears (虚空裂缝) with ethereal violet/cyan plasma aura &amp; crackling spatial arcs
    /// 4) Click-to-advance dimensional collapse &amp; prismatic burst + Landing shockwave fracture-vein shimmer!
    /// </summary>
    internal sealed class BtthVoidShatterFx
    {
        public const int ShardCount = 36;
        private const int RiftCount = 6;
        private const double PI = Math.PI;
        private const double TAU = 2.0 * Math.PI;

        private struct FacetCell
        {
            public double SeedX, SeedY;
            public double DirX, DirY;
            public double ShiftMag, ShearMag, ChromaMag;
            public double GlintPhase, VoidEdgeWeight, SpawnDelay;
            public int TintRgb;
        }

        private struct VoidRift
        {
            public double Angle, RadiusNorm, LengthNorm, WidthNorm, TiltAngle, Kink1, Kink2, Seed;
            public int EdgeRgb;
        }

        private readonly FacetCell[] _cells = new FacetCell[ShardCount];
        private readonly VoidRift[] _rifts = new VoidRift[RiftCount];
        private readonly double[] _cOffX = new double[ShardCount];
        private readonly double[] _cOffY = new double[ShardCount];
        private readonly double[] _cChroma = new double[ShardCount];
        private readonly double[] _cGlint = new double[ShardCount];
        private readonly double[] _cCrackLit = new double[ShardCount];

        private int _builtCycleIndex = -999;
        private int _gridW, _gridH;
        private byte[] _vorCell;
        private byte[] _vorSeam;
        private int[] _warpSrc;

        private static readonly float[] SinLut = new float[256];
        private static readonly float[] GaussLut = new float[256];

        static BtthVoidShatterFx()
        {
            for (int i = 0; i < 256; i++)
            {
                SinLut[i] = (float)Math.Sin((i / 256.0) * TAU);
                double v = (i / 255.0) * 4.0;
                GaussLut[i] = (float)Math.Exp(-v * v);
            }
        }

        private static double Clamp01(double v) { return v < 0.0 ? 0.0 : (v > 1.0 ? 1.0 : v); }
        private static double Smooth(double a, double b, double x)
        {
            double u = Clamp01((x - a) / (b - a));
            return u * u * (3.0 - 2.0 * u);
        }
        private static double Frac(double v) { return v - Math.Floor(v); }
        private static double FastSin(double rad) { return SinLut[((int)(rad * (256.0 / TAU))) & 255]; }
        private static double FastGauss(double vAbs)
        {
            if (vAbs >= 3.98) return 0.0;
            return GaussLut[(int)(vAbs * (255.0 / 4.0))];
        }

        private static int AddSat(int a, int b)
        {
            int rb = (a & 0xFF00FF) + (b & 0xFF00FF);
            int g = (a & 0x00FF00) + (b & 0x00FF00);
            int over = rb & 0x1000100;
            return ((rb | (over - (over >> 8))) & 0xFF00FF) | (g > 0x00FF00 ? 0x00FF00 : g);
        }

        private static int ScaleRgb(int c, int f)
        {
            if (f <= 0) return 0;
            if (f >= 256) return c & 0xFFFFFF;
            return ((((c & 0xFF00FF) * f) >> 8) & 0xFF00FF) | (((c & 0x00FF00) * f >> 8) & 0x00FF00);
        }

        private static int LerpRgb(int c0, int c1, double t)
        {
            double u = Clamp01(t);
            int r0 = (c0 >> 16) & 255, g0 = (c0 >> 8) & 255, b0 = c0 & 255;
            int r1 = (c1 >> 16) & 255, g1 = (c1 >> 8) & 255, b1 = c1 & 255;
            return ((int)(r0 + (r1 - r0) * u) << 16) | ((int)(g0 + (g1 - g0) * u) << 8) | (int)(b0 + (b1 - b0) * u);
        }

        private void EnsureCycleVoronoi(int cycleIndex, int W, int H, double cx, double cy)
        {
            // Half-resolution (e.g. 576x324) + bilinear seam sampling -> silky anti-aliased hairline glass fissures!
            int gw = Math.Max(160, W >> 1);
            int gh = Math.Max(90, H >> 1);
            if (_builtCycleIndex == cycleIndex && _gridW == gw && _gridH == gh && _vorCell != null) return;

            _builtCycleIndex = cycleIndex;
            _gridW = gw;
            _gridH = gh;
            if (_vorCell == null || _vorCell.Length != gw * gh)
            {
                _vorCell = new byte[gw * gh];
                _vorSeam = new byte[gw * gh];
            }

            Random rng = new Random(202611 + cycleIndex * 9973);
            double aspect = (double)W / Math.Max(1, H);
            double cnx = cx / Math.Max(1, W);
            double cny = cy / Math.Max(1, H);

            int[] palette = new int[] { 0x38D8FF, 0x9C58FF, 0xFFB856, 0x548CFF, 0xD268FF, 0xFF6B3D };
            for (int i = 0; i < ShardCount; i++)
            {
                double ang, rH;
                if (i < 10)
                {
                    ang = (i / 10.0) * TAU + (rng.NextDouble() - 0.5) * 0.44 + cycleIndex * 0.37;
                    rH = 0.16 + 0.14 * rng.NextDouble();
                }
                else if (i < 24)
                {
                    ang = ((i - 10) / 14.0) * TAU + (rng.NextDouble() - 0.5) * 0.36 + 0.21 + cycleIndex * 0.51;
                    rH = 0.34 + 0.22 * rng.NextDouble();
                }
                else
                {
                    ang = ((i - 24) / 12.0) * TAU + (rng.NextDouble() - 0.5) * 0.38 + 0.11 + cycleIndex * 0.67;
                    rH = 0.60 + 0.36 * rng.NextDouble();
                }
                double dx = Math.Cos(ang);
                double dy = Math.Sin(ang);
                _cells[i] = new FacetCell
                {
                    SeedX = Clamp01(cnx + (dx * rH) / Math.Max(0.5, aspect)),
                    SeedY = Clamp01(cny + dy * rH),
                    DirX = dx,
                    DirY = dy,
                    ShiftMag = (i < 10 ? 18.0 : (i < 24 ? 13.0 : 8.5)) * (0.65 + 0.70 * rng.NextDouble()),
                    ShearMag = (rng.NextDouble() - 0.5) * 15.0,
                    ChromaMag = 3.5 + 6.5 * rng.NextDouble(),
                    GlintPhase = rng.NextDouble() * TAU,
                    VoidEdgeWeight = (i < 20) ? (0.55 + 0.45 * rng.NextDouble()) : (0.18 + 0.32 * rng.NextDouble()),
                    SpawnDelay = Math.Max(0.0, (rH - 0.12) * 0.20),
                    TintRgb = palette[i % palette.Length]
                };
            }

            // 6 razor-thin, needle-tipped Abyssal Void Tears around the Fire Lotus
            for (int r = 0; r < RiftCount; r++)
            {
                double ang = (r / (double)RiftCount) * TAU + (rng.NextDouble() - 0.5) * 0.44 + cycleIndex * 0.85;
                _rifts[r] = new VoidRift
                {
                    Angle = ang,
                    RadiusNorm = 0.96 + 0.58 * rng.NextDouble(),
                    LengthNorm = 0.17 + 0.13 * rng.NextDouble(),
                    WidthNorm = 0.0052 + 0.0044 * rng.NextDouble(), // Needle-sharp sleek spatial rift!
                    TiltAngle = ang + 1.38 + (rng.NextDouble() - 0.5) * 0.92,
                    Kink1 = (rng.NextDouble() - 0.5) * 0.22,
                    Kink2 = (rng.NextDouble() - 0.5) * 0.20,
                    Seed = rng.NextDouble() * 50.0,
                    EdgeRgb = (r % 3 == 0) ? 0xA84EFF : ((r % 3 == 1) ? 0x24DEFF : 0xFFC45C)
                };
            }

            // Build half-res jagged crystalline Voronoi fracture field once per cycle (~3.5 ms)
            double invGw = 1.0 / gw;
            double invGh = 1.0 / gh;
            FacetCell[] cells = _cells;
            byte[] vCell = _vorCell;
            byte[] vSeam = _vorSeam;
            Parallel.For(0, gh, delegate(int gy)
            {
                double ny = (gy + 0.5) * invGh;
                int row = gy * gw;
                for (int gx = 0; gx < gw; gx++)
                {
                    double nx = (gx + 0.5) * invGw;
                    double w1 = FastSin(nx * 39.0 + ny * 25.0 + cycleIndex * 1.9) * 0.0075
                              + FastSin(nx * 83.0 - ny * 67.0) * 0.0034;
                    double w2 = FastSin(ny * 43.0 - nx * 31.0 + cycleIndex * 2.7) * 0.0075
                              + FastSin(ny * 89.0 + nx * 57.0) * 0.0034;
                    double qx = nx + w1;
                    double qy = ny + w2;

                    double d1 = 1e9, d2 = 1e9;
                    int bestId = 0;
                    for (int c = 0; c < ShardCount; c++)
                    {
                        double ddx = (qx - cells[c].SeedX) * aspect;
                        double ddy = (qy - cells[c].SeedY);
                        double dd = ddx * ddx + ddy * ddy;
                        if (dd < d1) { d2 = d1; d1 = dd; bestId = c; }
                        else if (dd < d2) { d2 = dd; }
                    }

                    double edge = Math.Sqrt(d2) - Math.Sqrt(d1);
                    int seamByte = (int)(edge * 3400.0);
                    if (seamByte < 0) seamByte = 0; else if (seamByte > 255) seamByte = 255;
                    vCell[row + gx] = (byte)bestId;
                    vSeam[row + gx] = (byte)seamByte;
                }
            });
        }

        private void EnsureWarpBuffer(int len)
        {
            if (_warpSrc == null || _warpSrc.Length != len) _warpSrc = new int[len];
        }

        public bool RenderWaitVoidShatter(
            int[] light, byte[] shardAlpha, int W, int H,
            double cx, double cy, double lotusR,
            int cycleIndex, double blastElapsedSec, double liveT,
            out int activeDustParticles)
        {
            activeDustParticles = 0;
            if (blastElapsedSec < 0.0 || blastElapsedSec > 2.30) return false;
            EnsureCycleVoronoi(cycleIndex, W, H, cx, cy);
            EnsureWarpBuffer(W * H);

            bool wroteVoid = ApplySpacetimeFracturePass(
                light, shardAlpha, W, H, cx, cy, lotusR,
                blastElapsedSec, liveT, 1.0, false);

            if (blastElapsedSec <= 2.15)
            {
                if (RenderAbyssalVoidRifts(light, shardAlpha, W, H, cx, cy, lotusR, blastElapsedSec, liveT, 1.0))
                {
                    wroteVoid = true;
                }
            }

            activeDustParticles = RenderDimensionalSparks(light, W, H, cx, cy, lotusR, blastElapsedSec, liveT, cycleIndex, 1.0);
            return wroteVoid;
        }

        public bool RenderClickDetonation(
            int[] light, byte[] shardAlpha, int W, int H,
            double cx, double cy, double lotusR,
            int cycleIndex, double blastElapsedAtClick, double vSec, double liveT,
            out int activeDustParticles)
        {
            activeDustParticles = 0;
            if (vSec < 0.0 || vSec > 1.24) return false;
            EnsureCycleVoronoi(cycleIndex, W, H, cx, cy);
            EnsureWarpBuffer(W * H);

            bool wroteVoid = false;
            if (vSec < 0.24)
            {
                double charge = vSec / 0.24;
                wroteVoid = ApplySpacetimeFracturePass(
                    light, shardAlpha, W, H, cx, cy, lotusR,
                    Math.Min(1.2, Math.Max(0.18, blastElapsedAtClick)), liveT, 1.25 + charge * 0.95, true);
                if (RenderAbyssalVoidRifts(light, shardAlpha, W, H, cx, cy, lotusR, Math.Min(0.8, Math.Max(0.2, blastElapsedAtClick)), liveT, 1.15 + charge * 0.85))
                {
                    wroteVoid = true;
                }
                activeDustParticles = RenderDimensionalSparks(light, W, H, cx, cy, lotusR, 0.35, liveT, cycleIndex, 1.35);
            }
            else
            {
                double dp = (vSec - 0.24) / 0.96;
                if (dp >= 1.0) return false;
                double waveFade = Math.Pow(1.0 - dp, 1.35) * Smooth(0.0, 0.05, dp);
                wroteVoid = ApplySpacetimeFracturePass(
                    light, shardAlpha, W, H, cx, cy, lotusR,
                    0.12 + dp * 1.65, liveT * 1.4, waveFade * 1.55, false);

                double ease = 1.0 - Math.Pow(1.0 - dp, 2.2);
                double hScale = H / 648.0;
                const int burstN = 220;
                for (int k = 0; k < burstN; k++)
                {
                    double h1 = Frac(Math.Sin(cycleIndex * 19.3 + k * 12.9898) * 43758.5453);
                    double h2 = Frac(Math.Sin(cycleIndex * 31.7 + k * 78.233) * 24634.6345);
                    double ang = (k / (double)burstN) * TAU + (h1 - 0.5) * 0.28 + (k % 2 == 0 ? 0.22 : -0.22) * dp;
                    double rad = lotusR * 0.45 + (0.16 + 0.86 * h2) * H * ease;
                    double px = cx + Math.Cos(ang) * rad;
                    double py = cy + Math.Sin(ang) * rad * 0.92 - (0.04 + 0.12 * h1) * H * dp * dp;
                    int rgb = (k % 3 == 0) ? 0xFFF8D6 : ((k % 3 == 1) ? 0x36E8FF : 0xB86BFF);
                    int col = ScaleRgb(rgb, Math.Min(256, (int)(waveFade * (0.72 + 0.28 * h1) * 256.0)));
                    if (k < 76)
                    {
                        double len = (14.0 + 26.0 * h2) * hScale * (1.0 - dp * 0.55);
                        DrawSoftLine(light, W, H, px - Math.Cos(ang) * len, py - Math.Sin(ang) * len, px, py, col, ScaleRgb(col, 145));
                    }
                    else
                    {
                        PlotDot(light, W, H, (int)px, (int)py, col, k < 156);
                    }
                }
                activeDustParticles = burstN;
            }
            return wroteVoid;
        }

        private bool ApplySpacetimeFracturePass(
            int[] light, byte[] shardAlpha, int W, int H,
            double cx, double cy, double lotusR,
            double blastSec, double liveT, double intensityScale, bool glitchSurge)
        {
            double env = Smooth(0.0, 0.06, blastSec) * (1.0 - Smooth(1.38, 2.28, blastSec)) * intensityScale;
            if (env <= 0.015) return false;

            Array.Copy(light, _warpSrc, W * H);

            int gw = _gridW, gh = _gridH;
            double hScale = H / 648.0;

            double waveEase = 1.0 - Math.Pow(1.0 - Clamp01(blastSec / 1.15), 2.35);
            double waveR = lotusR * 0.42 + H * 1.12 * waveEase;
            double waveBand = H * (0.085 + 0.055 * (1.0 - waveEase));
            double invWaveBand = 1.0 / Math.Max(4.0, waveBand);
            double waveStrength = (1.0 - Smooth(0.42, 1.32, blastSec)) * intensityScale;

            double fractureAmp = Smooth(0.02, 0.18, blastSec) * (1.0 - Smooth(1.20, 2.22, blastSec)) * intensityScale;
            double healFlash = FastGauss(Math.Abs(blastSec - 1.66) * 4.2) * 0.50;
            double glitchEnv = glitchSurge
                ? (0.95 * intensityScale)
                : (Smooth(0.0, 0.03, blastSec) * (1.0 - Smooth(0.16, 0.44, blastSec)) * intensityScale);

            double maxReach = waveR + waveBand * 1.25;
            double maxReach2 = maxReach * maxReach;
            double radialFadeSpan = H * 0.88;

            for (int c = 0; c < ShardCount; c++)
            {
                FacetCell fc = _cells[c];
                double cAge = blastSec - fc.SpawnDelay;
                double cAct = Smooth(0.0, 0.14, cAge) * fractureAmp;
                double vib = FastSin(liveT * (26.0 + (c & 7) * 4.5) + fc.GlintPhase) * (0.14 + 0.25 * glitchEnv);
                double disp = (fc.ShiftMag * cAct * (1.0 + vib)) * hScale;
                double shear = (fc.ShearMag * cAct * FastSin(blastSec * 2.8 + fc.GlintPhase)) * hScale;

                _cOffX[c] = fc.DirX * disp - fc.DirY * shear;
                _cOffY[c] = fc.DirY * disp + fc.DirX * shear;
                _cChroma[c] = (fc.ChromaMag * (0.45 + 0.85 * waveStrength) * cAct + 3.2 * glitchEnv) * hScale;
                _cGlint[c] = (0.5 + 0.5 * FastSin(blastSec * 5.2 + fc.GlintPhase)) * cAct * (0.52 + 0.42 * fc.VoidEdgeWeight);
                _cCrackLit[c] = Clamp01(cAct * (0.95 + 0.52 * waveStrength + healFlash));
            }

            int[] src = _warpSrc;
            byte[] vCell = _vorCell;
            byte[] vSeam = _vorSeam;
            FacetCell[] cells = _cells;
            double[] cOffX = _cOffX, cOffY = _cOffY, cChroma = _cChroma, cGlint = _cGlint, cCrackLit = _cCrackLit;
            bool anyVoid = false;
            int strips = Math.Min(12, Math.Max(4, Environment.ProcessorCount));

            Parallel.For(0, strips, delegate(int st)
            {
                int y0 = (H * st) / strips;
                int y1 = (H * (st + 1)) / strips;
                bool localVoid = false;

                for (int y = y0; y < y1; y++)
                {
                    double dy = y - cy;
                    double dy2 = dy * dy;

                    double rowGlitch = 0.0;
                    if (glitchEnv > 0.05)
                    {
                        double bandN = FastSin(y * 0.21 + liveT * 62.0) * FastSin(y * 0.073 - liveT * 38.0);
                        if (bandN > 0.62 || bandN < -0.62) rowGlitch = bandN * 14.0 * glitchEnv * hScale;
                    }

                    // Fast row span culling when no glitch ribbon is active
                    int xStart = 0, xEnd = W - 1;
                    if (rowGlitch == 0.0)
                    {
                        double rem2 = maxReach2 - dy2;
                        if (rem2 <= 0.0) continue;
                        double spanX = Math.Sqrt(rem2);
                        xStart = Math.Max(0, (int)(cx - spanX));
                        xEnd = Math.Min(W - 1, (int)(cx + spanX));
                    }

                    // Bilinear Y coords on half-res Voronoi grid (0.5x)
                    int gy0 = y >> 1; if (gy0 >= gh - 1) gy0 = gh - 2;
                    int fyOdd = y & 1;
                    int gRow0 = gy0 * gw;
                    int gRow1 = gRow0 + gw;
                    int row = y * W;

                    for (int x = xStart; x <= xEnd; x++)
                    {
                        double dx = x - cx;
                        double d2 = dx * dx + dy2;
                        if (d2 > maxReach2 && rowGlitch == 0.0) continue;
                        double dist = Math.Sqrt(d2);

                        double insideFront = Smooth(waveR + waveBand * 1.15, waveR - waveBand * 0.35, dist);
                        if (insideFront <= 0.01 && rowGlitch == 0.0) continue;

                        int gx0 = x >> 1; if (gx0 >= gw - 1) gx0 = gw - 2;
                        int fxOdd = x & 1;
                        int g00 = gRow0 + gx0;
                        int cid = vCell[g00];

                        // Silky bilinear interpolation of half-res Voronoi seam distance (ZERO 4x4 stair-stepping!)
                        int seam;
                        if (fxOdd == 0 && fyOdd == 0) seam = vSeam[g00];
                        else if (fxOdd == 1 && fyOdd == 0) seam = (vSeam[g00] + vSeam[g00 + 1]) >> 1;
                        else if (fxOdd == 0) seam = (vSeam[g00] + vSeam[gRow1 + gx0]) >> 1;
                        else seam = (vSeam[g00] + vSeam[g00 + 1] + vSeam[gRow1 + gx0] + vSeam[gRow1 + gx0 + 1]) >> 2;

                        double coreShield = Smooth(lotusR * 0.36, lotusR * 0.92, dist);
                        double paneW = insideFront * (0.28 + 0.72 * coreShield);

                        // 1) Fast LUT gravitational wave distortion along shockwave front
                        double dWave = (dist - waveR) * invWaveBand;
                        double lensOffX = 0.0, lensOffY = 0.0, lensChroma = 0.0;
                        if (dWave > -2.4 && dWave < 2.4 && waveStrength > 0.02 && dist > 4.0)
                        {
                            double wProfile = FastGauss(Math.Abs(dWave) * 1.35) * FastSin(dWave * 2.6) * waveStrength;
                            double push = wProfile * 26.0 * hScale;
                            double invD = 1.0 / dist;
                            lensOffX = dx * invD * push;
                            lensOffY = dy * invD * push;
                            lensChroma = Math.Abs(wProfile) * 10.5 * hScale;
                        }

                        // 2) Full-screen Mirror-Dimension facet shift + RGB chromatic prism split!
                        double sx = x - (cOffX[cid] * paneW + lensOffX + rowGlitch);
                        double sy = y - (cOffY[cid] * paneW + lensOffY);
                        double chr = cChroma[cid] * paneW + lensChroma + Math.Abs(rowGlitch) * 0.45;

                        int idx = row + x;
                        int outRgb;
                        if (chr > 0.65)
                        {
                            int rx = (int)(sx + chr); if (rx < 0) rx = 0; else if (rx >= W) rx = W - 1;
                            int gxP = (int)sx;        if (gxP < 0) gxP = 0; else if (gxP >= W) gxP = W - 1;
                            int bx = (int)(sx - chr); if (bx < 0) bx = 0; else if (bx >= W) bx = W - 1;
                            int iy = (int)sy;         if (iy < 0) iy = 0; else if (iy >= H) iy = H - 1;
                            int sRow = iy * W;
                            outRgb = (src[sRow + rx] & 0xFF0000) | (src[sRow + gxP] & 0x00FF00) | (src[sRow + bx] & 0x0000FF);
                        }
                        else
                        {
                            int ix = (int)sx; if (ix < 0) ix = 0; else if (ix >= W) ix = W - 1;
                            int iy = (int)sy; if (iy < 0) iy = 0; else if (iy >= H) iy = H - 1;
                            outRgb = src[iy * W + ix];
                        }

                        // 3) Subtle beveled Mirror-Dimension prism sheen across displaced spatial glass facets
                        double radialAtten = Smooth(radialFadeSpan, lotusR * 0.65, dist);
                        double glint = cGlint[cid] * coreShield * insideFront * (0.25 + 0.75 * radialAtten);
                        if (glint > 0.04)
                        {
                            double diag = FastSin((dx * 0.017 + dy * 0.013) + cells[cid].GlintPhase + blastSec * 2.4);
                            double sheen = (0.18 + 0.82 * Math.Max(0.0, diag)) * glint * 0.22;
                            if (sheen > 0.012) outRgb = AddSat(outRgb, ScaleRgb(cells[cid].TintRgb, (int)(sheen * 256.0)));
                        }

                        // 4) RAZOR-FINE ANTI-ALIASED CRYSTALLINE GLASS FRACTURE VEINS (glowing violet/cyan/gold, tapering cleanly outward!)
                        if (seam < 38)
                        {
                            double wavePulse = FastGauss(Math.Abs(dWave) * 1.1) * 0.75 * waveStrength;
                            double crackPow = cCrackLit[cid] * coreShield * insideFront * (radialAtten * 0.88 + wavePulse);
                            if (crackPow > 0.04)
                            {
                                double voidW = cells[cid].VoidEdgeWeight;
                                int voidThresh = (int)(7.0 * voidW * crackPow * radialAtten);
                                if (seam < voidThresh && shardAlpha != null)
                                {
                                    outRgb = 0x060212;
                                    byte va = (byte)Math.Min(245, (int)(238.0 * crackPow));
                                    if (va > shardAlpha[idx]) shardAlpha[idx] = va;
                                    localVoid = true;
                                }
                                else
                                {
                                    double uEdge = 1.0 - (seam / 38.0);
                                    double u2 = uEdge * uEdge;
                                    double eTot = (u2 * uEdge * 1.08 + u2 * 0.36) * crackPow;
                                    if (eTot > 0.02)
                                    {
                                        int seamRgb = (seam < 11)
                                            ? 0xFFF8E8
                                            : ((x < cx) ? LerpRgb(0x20D6FF, 0xA858FF, uEdge) : LerpRgb(0xFF9838, 0xB460FF, uEdge));
                                        outRgb = AddSat(outRgb, ScaleRgb(seamRgb, Math.Min(256, (int)(eTot * 256.0))));
                                    }
                                }
                            }
                        }

                        light[idx] = outRgb;
                    }
                }
                if (localVoid) anyVoid = true;
            });

            return anyVoid;
        }

        /// <summary>
        /// Flashes delicate razor-fine crystalline spacetime fracture veins ONLY inside the sweeping Landing Shockwave bands
        /// (ZERO broom-bristle stick-lines — authentic translucent dimensional shatter ripple over the live desktop!).
        /// </summary>
        public void ApplyLandingWaveFractureShimmer(
            int[] light, int W, int H,
            double ox, double oy,
            double wave1R, double wave1Gain,
            double wave2R, double wave2Gain,
            double liveT)
        {
            if (wave1Gain <= 0.02 && wave2Gain <= 0.02) return;
            EnsureCycleVoronoi(77, W, H, ox, oy);

            int gw = _gridW, gh = _gridH;
            byte[] vSeam = _vorSeam;
            double band1 = H * 0.075;
            double band2 = H * 0.068;
            double invB1 = 1.0 / Math.Max(4.0, band1);
            double invB2 = 1.0 / Math.Max(4.0, band2);
            int strips = Math.Min(10, Math.Max(4, Environment.ProcessorCount));

            Parallel.For(0, strips, delegate(int st)
            {
                int y0 = (H * st) / strips;
                int y1 = (H * (st + 1)) / strips;
                for (int y = y0; y < y1; y++)
                {
                    double dy = y - oy;
                    double dy2 = dy * dy;
                    int gy0 = y >> 1; if (gy0 >= gh - 1) gy0 = gh - 2;
                    int fyOdd = y & 1;
                    int gRow0 = gy0 * gw;
                    int gRow1 = gRow0 + gw;
                    int row = y * W;

                    for (int x = 0; x < W; x++)
                    {
                        int gx0 = x >> 1; if (gx0 >= gw - 1) gx0 = gw - 2;
                        int g00 = gRow0 + gx0;
                        // Ultra-fast reject: skip >82% of pixels immediately if NOT on a Voronoi fracture seam!
                        if (vSeam[g00] > 42 && vSeam[g00 + 1] > 42) continue;

                        double dx = x - ox;
                        double dist = Math.Sqrt(dx * dx + dy2);
                        double e1 = (wave1Gain > 0.02) ? (FastGauss(Math.Abs(dist - wave1R) * invB1 * 1.45) * wave1Gain) : 0.0;
                        double e2 = (wave2Gain > 0.02) ? (FastGauss(Math.Abs(dist - wave2R) * invB2 * 1.45) * wave2Gain) : 0.0;
                        double eBand = (e1 > e2) ? e1 : e2;
                        if (eBand <= 0.04) continue;

                        int fxOdd = x & 1;
                        int seam = (fxOdd == 0 && fyOdd == 0) ? vSeam[g00]
                            : ((fxOdd == 1 && fyOdd == 0) ? ((vSeam[g00] + vSeam[g00 + 1]) >> 1)
                            : ((fxOdd == 0) ? ((vSeam[g00] + vSeam[gRow1 + gx0]) >> 1)
                            : ((vSeam[g00] + vSeam[g00 + 1] + vSeam[gRow1 + gx0] + vSeam[gRow1 + gx0 + 1]) >> 2)));
                        if (seam >= 34) continue;

                        double uEdge = 1.0 - (seam / 34.0);
                        double u2 = uEdge * uEdge;
                        double p = (u2 * uEdge * 1.15 + u2 * 0.35) * eBand;
                        if (p > 0.02)
                        {
                            int col = (seam < 10) ? 0xFFFBE6 : ((e1 >= e2) ? 0xFFB044 : 0x5EE8FF);
                            light[row + x] = AddSat(light[row + x], ScaleRgb(col, Math.Min(256, (int)(p * 256.0))));
                        }
                    }
                }
            });
        }

        /// <summary>
        /// Renders 6 needle-sharp, jagged Abyssal Void Tears (虚空裂缝) in parallel with ethereal plasma glow &amp; crackling arcs!
        /// </summary>
        private bool RenderAbyssalVoidRifts(
            int[] light, byte[] shardAlpha, int W, int H,
            double cx, double cy, double lotusR,
            double blastSec, double liveT, double gain)
        {
            double openEnv = Smooth(0.04, 0.22, blastSec) * (1.0 - Smooth(1.30, 2.12, blastSec)) * gain;
            if (openEnv <= 0.02) return false;

            bool anyWrote = false;
            double hScale = H / 648.0;

            Parallel.For(0, RiftCount, delegate(int r)
            {
                VoidRift rf = _rifts[r];
                double rAge = blastSec - 0.04 - r * 0.028;
                if (rAge <= 0.0) return;
                double rEnv = Smooth(0.0, 0.16, rAge) * (1.0 - Smooth(1.22, 2.05, rAge)) * gain;
                if (rEnv <= 0.02) return;

                double rad = lotusR * rf.RadiusNorm + H * 0.06 * (1.0 - Math.Exp(-rAge * 2.2));
                double rx = cx + Math.Cos(rf.Angle) * rad;
                double ry = cy + Math.Sin(rf.Angle) * rad * 0.90;
                double halfLen = rf.LengthNorm * H * (0.42 + 0.58 * Math.Min(1.0, rAge / 0.22));
                double maxHalfW = rf.WidthNorm * H * rEnv * (0.86 + 0.22 * FastSin(liveT * 18.0 + rf.Seed));

                double dirX = Math.Cos(rf.TiltAngle);
                double dirY = Math.Sin(rf.TiltAngle);
                double normX = -dirY;
                double normY = dirX;

                const int segs = 10;
                double[] spX = new double[segs + 1];
                double[] spY = new double[segs + 1];
                double[] spW = new double[segs + 1];
                double minX = 1e9, maxX = -1e9, minY = 1e9, maxY = -1e9;
                double pad = maxHalfW * 3.0 + 7.5 * hScale;

                for (int i = 0; i <= segs; i++)
                {
                    double u = (i / (double)segs) * 2.0 - 1.0;
                    double jagged = (rf.Kink1 * Math.Sin(u * PI * 2.0) + rf.Kink2 * Math.Sin(u * PI * 4.5 + rf.Seed)) * halfLen * 0.36;
                    double px = rx + dirX * (u * halfLen) + normX * jagged;
                    double py = ry + dirY * (u * halfLen) + normY * jagged;
                    spX[i] = px; spY[i] = py;
                    double t1 = Math.Max(0.0, 1.0 - u * u);
                    spW[i] = maxHalfW * t1 * t1; // Needle-sharp pointed rift tips!
                    if (px - pad < minX) minX = px - pad;
                    if (px + pad > maxX) maxX = px + pad;
                    if (py - pad < minY) minY = py - pad;
                    if (py + pad > maxY) maxY = py + pad;
                }

                int ix0 = Math.Max(0, (int)Math.Floor(minX));
                int ix1 = Math.Min(W - 1, (int)Math.Ceiling(maxX));
                int iy0 = Math.Max(0, (int)Math.Floor(minY));
                int iy1 = Math.Min(H - 1, (int)Math.Ceiling(maxY));
                if (ix0 > ix1 || iy0 > iy1) return;

                double invLip = 1.0 / Math.Max(1.0, 1.5 * hScale);
                double invAura = 1.0 / Math.Max(2.0, 5.2 * hScale);
                double rimPad = 6.8 * hScale;
                bool localWrote = false;

                for (int y = iy0; y <= iy1; y++)
                {
                    int row = y * W;
                    for (int x = ix0; x <= ix1; x++)
                    {
                        double bestD2 = 1e9;
                        double localW = 0.0;
                        for (int i = 0; i < segs; i++)
                        {
                            double ax = spX[i], ay = spY[i];
                            double bx = spX[i + 1], by = spY[i + 1];
                            double vx = bx - ax, vy = by - ay;
                            double v2 = vx * vx + vy * vy;
                            double proj = (v2 > 1e-6) ? Clamp01(((x - ax) * vx + (y - ay) * vy) / v2) : 0.0;
                            double ddx = x - (ax + vx * proj);
                            double ddy = y - (ay + vy * proj);
                            double d2 = ddx * ddx + ddy * ddy;
                            if (d2 < bestD2)
                            {
                                bestD2 = d2;
                                localW = spW[i] + (spW[i + 1] - spW[i]) * proj;
                            }
                        }
                        double maxR = localW + rimPad;
                        if (bestD2 > maxR * maxR) continue;
                        double d = Math.Sqrt(bestD2);

                        int idx = row + x;
                        if (d < localW * 0.84 && localW > 0.8)
                        {
                            double innerRim = Smooth(localW * 0.25, localW * 0.84, d);
                            light[idx] = ScaleRgb(rf.EdgeRgb, (int)(innerRim * 72.0 * rEnv));
                            if (shardAlpha != null)
                            {
                                byte va = (byte)Math.Min(252, (int)(248.0 * Smooth(0.02, 0.20, rEnv)));
                                if (va > shardAlpha[idx]) shardAlpha[idx] = va;
                                localWrote = true;
                            }
                        }
                        else
                        {
                            double ed = Math.Abs(d - localW);
                            double coreLip = FastGauss(ed * invLip);
                            double outerGlow = FastGauss(ed * invAura) * 0.58;
                            double p = (coreLip * 1.12 + outerGlow) * rEnv;
                            if (p > 0.02)
                            {
                                int c = (coreLip > 0.55) ? 0xFFFBF0 : rf.EdgeRgb;
                                light[idx] = AddSat(light[idx], ScaleRgb(c, Math.Min(256, (int)(p * 256.0))));
                            }
                        }
                    }
                }

                double arcPulse = 0.5 + 0.5 * FastSin(liveT * 34.0 + rf.Seed * 3.1);
                if (arcPulse > 0.35 && rEnv > 0.15)
                {
                    int arcCore = ScaleRgb(0xFFFDF6, Math.Min(256, (int)(rEnv * arcPulse * 240.0)));
                    int arcGlow = ScaleRgb(rf.EdgeRgb, Math.Min(256, (int)(rEnv * arcPulse * 185.0)));
                    double px0 = spX[1], py0 = spY[1];
                    for (int k = 1; k <= 4; k++)
                    {
                        int si = 1 + k * 2;
                        double jit = FastSin(liveT * 75.0 + k * 4.3 + rf.Seed) * (maxHalfW * 2.0 + 3.2 * hScale);
                        double px1 = spX[si] + normX * jit;
                        double py1 = spY[si] + normY * jit;
                        DrawSoftLine(light, W, H, px0, py0, px1, py1, arcCore, arcGlow);
                        px0 = px1; py0 = py1;
                    }
                }
                if (localWrote) anyWrote = true;
            });
            return anyWrote;
        }

        private int RenderDimensionalSparks(
            int[] light, int W, int H,
            double cx, double cy, double lotusR,
            double blastSec, double liveT, int cycleIndex, double gain)
        {
            double fade = Smooth(0.0, 0.08, blastSec) * (1.0 - Smooth(1.45, 2.28, blastSec)) * gain;
            if (fade <= 0.02) return 0;

            double hScale = H / 648.0;
            const int count = 188;
            for (int i = 0; i < count; i++)
            {
                double h1 = Frac(Math.Sin(cycleIndex * 17.1 + i * 12.9898) * 43758.5453);
                double h2 = Frac(Math.Sin(cycleIndex * 29.3 + i * 78.233) * 24634.6345);
                double h3 = Frac(Math.Sin(cycleIndex * 43.7 + i * 37.719) * 19384.2317);

                double ang = (i / (double)count) * TAU + (h1 - 0.5) * 0.25 + (i % 2 == 0 ? 0.18 : -0.18) * blastSec;
                double expand = 1.0 - Math.Exp(-blastSec * (1.6 + 1.4 * h2));
                double rad = lotusR * (0.78 + 0.85 * h3) + H * (0.14 + 0.42 * h2) * expand;
                double px = cx + Math.Cos(ang) * rad;
                double py = cy + Math.Sin(ang) * rad * 0.92 - (0.04 + 0.12 * h1) * H * blastSec * 0.45;

                int rgb = (i % 4 == 0) ? 0xFFF8DC : ((i % 4 == 1) ? 0x36E8FF : ((i % 4 == 2) ? 0xB86BFF : 0xFFA842));
                double tw = 0.65 + 0.35 * FastSin(liveT * 11.0 + i * 2.1);
                int col = ScaleRgb(rgb, Math.Min(256, (int)(fade * tw * 250.0)));
                if (i < 44)
                {
                    double len = (7.0 + 16.0 * h2) * hScale * (1.0 - blastSec * 0.32);
                    DrawSoftLine(light, W, H, px - Math.Cos(ang) * len, py - Math.Sin(ang) * len, px, py, col, ScaleRgb(col, 130));
                }
                else
                {
                    PlotDot(light, W, H, (int)px, (int)py, col, i < 120);
                }
            }
            return count;
        }

        private static void DrawSoftLine(int[] light, int W, int H, double x0, double y0, double x1, double y1, int coreRgb, int glowRgb)
        {
            double dx = x1 - x0, dy = y1 - y0;
            int steps = (int)Math.Max(Math.Abs(dx), Math.Abs(dy)) + 1;
            if (steps <= 0 || steps > W * 2) return;
            dx /= steps; dy /= steps;
            for (int s = 0; s <= steps; s++)
            {
                int ix = (int)x0, iy = (int)y0;
                if ((uint)ix < (uint)W && (uint)iy < (uint)H)
                {
                    int idx = iy * W + ix;
                    light[idx] = AddSat(light[idx], coreRgb);
                    if (glowRgb != 0)
                    {
                        if (ix > 0) light[idx - 1] = AddSat(light[idx - 1], glowRgb);
                        if (ix + 1 < W) light[idx + 1] = AddSat(light[idx + 1], glowRgb);
                        if (iy > 0) light[idx - W] = AddSat(light[idx - W], glowRgb);
                        if (iy + 1 < H) light[idx + W] = AddSat(light[idx + W], glowRgb);
                    }
                }
                x0 += dx; y0 += dy;
            }
        }

        private static void PlotDot(int[] light, int W, int H, int x, int y, int col, bool halo)
        {
            if ((uint)x >= (uint)W || (uint)y >= (uint)H) return;
            int idx = y * W + x;
            light[idx] = AddSat(light[idx], col);
            if (halo)
            {
                int h1 = ScaleRgb(col, 138);
                int h2 = ScaleRgb(col, 68);
                if (x > 0) light[idx - 1] = AddSat(light[idx - 1], h1);
                if (x + 1 < W) light[idx + 1] = AddSat(light[idx + 1], h1);
                if (y > 0) light[idx - W] = AddSat(light[idx - W], h1);
                if (y + 1 < H) light[idx + W] = AddSat(light[idx + W], h1);
                if (x > 1) light[idx - 2] = AddSat(light[idx - 2], h2);
                if (x + 2 < W) light[idx + 2] = AddSat(light[idx + 2], h2);
                if (y > 1) light[idx - 2 * W] = AddSat(light[idx - 2 * W], h2);
                if (y + 2 < H) light[idx + 2 * W] = AddSat(light[idx + 2 * W], h2);
            }
        }
    }
}
