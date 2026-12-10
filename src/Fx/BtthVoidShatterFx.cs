using System;

namespace GlassDesk
{
    /// <summary>
    /// Cinema-grade spatial void-glass shatter VFX for the BTTH Flame Lotus Wait shockwave &amp; Click eruption:
    /// - Organic jagged multi-segment branching crystalline glass fissures radiating around the Fire Lotus ring
    /// - 28 razor-sharp faceted 3D-tumbling obsidian void-glass shards (elongated jagged triangles &amp; glass wedges
    ///   with deep velvety obsidian interiors, sharp diagonal glass-prism specular flashes, and bright bevels)
    /// - Sweeping pale-gold surface fire (#FFF8D8 -> #FFE288 -> #E89E30) with soft billowing upward flame plumes
    ///   eroding each shard inward from its fractured edges into shimmering pale-gold ember dust
    /// - Left-click simultaneous detonation: surviving obsidian shards shudder then burst into golden stardust!
    /// </summary>
    internal sealed class BtthVoidShatterFx
    {
        public const int ShardCount = 28;
        private const double PI = Math.PI;
        private const double TAU = 2.0 * Math.PI;

        private struct VoidShard
        {
            public double BaseAngle;
            public double BaseRadiusNorm;
            public double SizePxNorm;
            public double SpawnDelay;
            public double RadialSpeed;
            public double DriftY;
            public double RotZ0, SpinZ;
            public double Pitch0, PitchSpd;
            public double Yaw0, YawSpd;
            public double BurnRate;
            public double Seed;
            public int VertCount;
            public double[] Vx;
            public double[] Vy;
        }

        private struct CrackRay
        {
            public double Angle;
            public double Reach;
            public double Kink1, Kink2, Kink3;
            public double BranchAngle;
            public double BranchPos;
            public double BranchLen;
            public double CrossAngle;
            public bool HasCross;
        }

        private readonly VoidShard[] _shards = new VoidShard[ShardCount];
        private readonly CrackRay[] _cracks = new CrackRay[20];
        private int _builtCycleIndex = -999;

        // Reusable zero-allocation scratch polygon arrays for RasterizeBurningObsidianShard (eliminates 140 heap allocs/frame!)
        private readonly double[] _sPx = new double[4];
        private readonly double[] _sPy = new double[4];
        private readonly double[] _sEx = new double[4];
        private readonly double[] _sEy = new double[4];
        private readonly double[] _sElen = new double[4];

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

        private static double FastSin(double rad)
        {
            int idx = (int)(rad * (256.0 / TAU));
            return SinLut[idx & 255];
        }

        private static double FastCos(double rad)
        {
            int idx = (int)(rad * (256.0 / TAU)) + 64;
            return SinLut[idx & 255];
        }

        private static double FastGauss(double x, double invS)
        {
            double v = Math.Abs(x) * invS;
            if (v >= 3.99) return 0.0;
            return GaussLut[(int)(v * (255.0 / 4.0))];
        }

        private static double Clamp01(double v) { return v < 0.0 ? 0.0 : (v > 1.0 ? 1.0 : v); }
        private static double Smooth(double a, double b, double x)
        {
            double u = Clamp01((x - a) / (b - a));
            return u * u * (3.0 - 2.0 * u);
        }
        private static double Frac(double v) { return v - Math.Floor(v); }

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

        private static int PackRgb(int r, int g, int b)
        {
            if (r < 0) r = 0; else if (r > 255) r = 255;
            if (g < 0) g = 0; else if (g > 255) g = 255;
            if (b < 0) b = 0; else if (b > 255) b = 255;
            return (r << 16) | (g << 8) | b;
        }

        private void EnsureCycleLayout(int cycleIndex)
        {
            if (_builtCycleIndex == cycleIndex) return;
            _builtCycleIndex = cycleIndex;

            Random rng = new Random(202609 + cycleIndex * 7919);

            // 20 organic jagged branching glass fissure rays (NO regular geometric outer polygon!)
            for (int c = 0; c < 20; c++)
            {
                _cracks[c] = new CrackRay
                {
                    Angle = (c / 20.0) * TAU + (rng.NextDouble() - 0.5) * 0.26 + cycleIndex * 0.43,
                    Reach = 1.55 + 1.08 * rng.NextDouble(),
                    Kink1 = (rng.NextDouble() - 0.5) * 0.20,
                    Kink2 = (rng.NextDouble() - 0.5) * 0.24,
                    Kink3 = (rng.NextDouble() - 0.5) * 0.20,
                    BranchAngle = ((rng.NextDouble() > 0.5) ? 1.0 : -1.0) * (0.28 + 0.44 * rng.NextDouble()),
                    BranchPos = 0.24 + 0.36 * rng.NextDouble(),
                    BranchLen = 0.34 + 0.48 * rng.NextDouble(),
                    CrossAngle = 0.14 + 0.18 * rng.NextDouble(),
                    HasCross = (rng.NextDouble() > 0.36)
                };
            }

            // 28 razor-sharp faceted obsidian glass triangles & asymmetric spear wedges!
            for (int i = 0; i < ShardCount; i++)
            {
                bool inner = (i < 12);
                double baseAng = inner
                    ? ((i / 12.0) * TAU + (rng.NextDouble() - 0.5) * 0.34 + cycleIndex * 0.55)
                    : (((i - 12) / 16.0) * TAU + (rng.NextDouble() - 0.5) * 0.30 + 0.17 + cycleIndex * 0.55);
                double radNorm = inner
                    ? (0.90 + 0.42 * rng.NextDouble())
                    : (1.28 + 0.78 * rng.NextDouble());

                double szNorm;
                if (i < 6) szNorm = 0.058 + 0.032 * rng.NextDouble();       // 6 heroic dramatic glass blades
                else if (i < 16) szNorm = 0.036 + 0.024 * rng.NextDouble(); // 10 medium sharp glass shards
                else szNorm = 0.020 + 0.018 * rng.NextDouble();             // 12 crisp flying glass splinters

                // Mostly razor-sharp 3-vertex asymmetric glass shards (65%) & jagged 4-vertex wedges (35%)!
                int vCount = (i % 3 == 0) ? 4 : 3;
                double[] vx = new double[vCount];
                double[] vy = new double[vCount];
                if (vCount == 3)
                {
                    // Razor-sharp asymmetric elongated glass triangle!
                    double wSpread = 0.28 + 0.26 * rng.NextDouble();
                    double skew = (rng.NextDouble() - 0.5) * 0.42;
                    vx[0] = 1.08 + 0.22 * rng.NextDouble();      vy[0] = (rng.NextDouble() - 0.5) * 0.18;
                    vx[1] = -0.68 - 0.28 * rng.NextDouble();     vy[1] = wSpread + skew * 0.35;
                    vx[2] = -0.45 - 0.35 * rng.NextDouble();     vy[2] = -wSpread + skew * 0.35;
                }
                else
                {
                    // Sharp asymmetric 4-vertex glass blade / chisel wedge!
                    double w1 = 0.26 + 0.22 * rng.NextDouble();
                    double w2 = 0.20 + 0.24 * rng.NextDouble();
                    vx[0] = 1.05 + 0.20 * rng.NextDouble();      vy[0] = (rng.NextDouble() - 0.5) * 0.14;
                    vx[1] = 0.08 + 0.28 * rng.NextDouble();      vy[1] = w1;
                    vx[2] = -0.92 - 0.20 * rng.NextDouble();     vy[2] = (rng.NextDouble() - 0.5) * 0.24;
                    vx[3] = -0.22 + 0.30 * rng.NextDouble();     vy[3] = -w2;
                }

                _shards[i] = new VoidShard
                {
                    BaseAngle = baseAng,
                    BaseRadiusNorm = radNorm,
                    SizePxNorm = szNorm,
                    SpawnDelay = 0.03 + Math.Max(0.0, (radNorm - 0.84) * 0.13) + rng.NextDouble() * 0.05,
                    RadialSpeed = (inner ? 0.12 : 0.18) + 0.13 * rng.NextDouble(),
                    DriftY = -0.022 - 0.044 * rng.NextDouble(),
                    RotZ0 = baseAng + (rng.NextDouble() - 0.5) * 1.4,
                    SpinZ = (rng.NextDouble() - 0.5) * 1.35,
                    Pitch0 = (rng.NextDouble() - 0.5) * 0.75,
                    PitchSpd = (rng.NextDouble() - 0.5) * 1.65,
                    Yaw0 = (rng.NextDouble() - 0.5) * 0.75,
                    YawSpd = (rng.NextDouble() - 0.5) * 1.75,
                    BurnRate = 0.82 + 0.34 * rng.NextDouble(),
                    Seed = rng.NextDouble() * 40.0,
                    VertCount = vCount,
                    Vx = vx,
                    Vy = vy
                };
            }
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

        /// <summary>
        /// Draws a soft feathered billowing S-curved pale-gold fire tongue directly into the emission buffer
        /// (gives authentic rising liquid-gold flames licking off each burning obsidian glass shard!).
        /// </summary>
        private static void StampFlamePlume(
            int[] light, int W, int H,
            double bx, double by, double tipX, double tipY,
            double baseR, double intensity, int coreRgb, int veilRgb)
        {
            if (intensity <= 0.03 || baseR < 1.2) return;
            const int puffs = 7;
            double dxAll = tipX - bx;
            double dyAll = tipY - by;
            for (int p = 0; p < puffs; p++)
            {
                double u = p / (double)(puffs - 1);
                double sway = Math.Sin(u * PI * 1.45) * (dxAll * 0.36 + (baseR * 0.35));
                double cx = bx + dxAll * u + sway;
                double cy = by + dyAll * u;
                double rad = baseR * (1.18 - 0.78 * Math.Pow(u, 0.85));
                double fade = intensity * (1.0 - 0.58 * u) * (0.72 + 0.28 * Math.Sin(u * PI));
                int col = (u < 0.36) ? coreRgb : veilRgb;

                int x0 = Math.Max(0, (int)(cx - rad));
                int x1 = Math.Min(W - 1, (int)(cx + rad));
                int y0 = Math.Max(0, (int)(cy - rad));
                int y1 = Math.Min(H - 1, (int)(cy + rad));
                double invR = 1.0 / Math.Max(1.0, rad);
                for (int y = y0; y <= y1; y++)
                {
                    double dy = (y - cy) * invR;
                    double py2 = 1.0 - dy * dy;
                    if (py2 <= 0.0) continue;
                    double halfSpan = Math.Sqrt(py2) * rad;
                    int rx0 = Math.Max(x0, (int)Math.Floor(cx - halfSpan));
                    int rx1 = Math.Min(x1, (int)Math.Ceiling(cx + halfSpan));
                    int row = y * W;
                    for (int x = rx0; x <= rx1; x++)
                    {
                        double dx = (x - cx) * invR;
                        double k = py2 - dx * dx;
                        if (k > 0.0)
                        {
                            int g = (int)(256.0 * fade * k * k);
                            if (g > 256) g = 256;
                            if (g > 0) light[row + x] = AddSat(light[row + x], ScaleRgb(col, g));
                        }
                    }
                }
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

        public bool RenderWaitVoidShatter(
            int[] light, byte[] shardAlpha, int W, int H,
            double cx, double cy, double lotusR,
            int cycleIndex, double blastElapsedSec, double liveT,
            out int activeDustParticles)
        {
            activeDustParticles = 0;
            if (blastElapsedSec < 0.0 || blastElapsedSec > 2.28) return false;
            EnsureCycleLayout(cycleIndex);

            // 1. Organic jagged branching glass fissures radiating outward with shockwave (0.00..0.44s)
            if (blastElapsedSec <= 0.44)
            {
                RenderCrackWeb(light, W, H, cx, cy, lotusR, blastElapsedSec);
            }

            // 2. 28 razor-sharp 3D-tumbling obsidian void-glass shards + billowing pale-gold flames + golden dust!
            bool wroteObsidian = false;
            int dustCount = 0;

            for (int i = 0; i < ShardCount; i++)
            {
                VoidShard sh = _shards[i];
                double age = blastElapsedSec - sh.SpawnDelay;
                if (age <= 0.0) continue;

                double maxLife = 2.02 / sh.BurnRate;
                if (age >= maxLife) continue;
                double ageNorm = age / maxLife;

                double sx, sy, rotZ, pitch, yaw;
                EvalShardPose(sh, cx, cy, lotusR, H, age, out sx, out sy, out rotZ, out pitch, out yaw);

                double pxRadius = sh.SizePxNorm * H;
                int embers;
                if (RasterizeBurningObsidianShard(
                    light, shardAlpha, W, H, sh,
                    sx, sy, pxRadius, rotZ, pitch, yaw,
                    ageNorm, liveT, 1.0, out embers))
                {
                    wroteObsidian = true;
                }
                dustCount += embers;
            }

            activeDustParticles = dustCount;
            return wroteObsidian;
        }

        public bool RenderClickDetonation(
            int[] light, byte[] shardAlpha, int W, int H,
            double cx, double cy, double lotusR,
            int cycleIndex, double blastElapsedAtClick, double vSec, double liveT,
            out int activeDustParticles)
        {
            activeDustParticles = 0;
            if (vSec < 0.0 || vSec > 1.24) return false;
            if (blastElapsedAtClick < 0.02 || blastElapsedAtClick > 2.20) return false;
            EnsureCycleLayout(cycleIndex);

            bool wroteObsidian = false;
            int dustTotal = 0;

            for (int i = 0; i < ShardCount; i++)
            {
                VoidShard sh = _shards[i];
                double clickAge = blastElapsedAtClick - sh.SpawnDelay;
                if (clickAge <= 0.0) continue;
                double maxLife = 2.02 / sh.BurnRate;
                if (clickAge >= maxLife) continue;
                double clickAgeNorm = clickAge / maxLife;

                double sx, sy, rotZ, pitch, yaw;
                EvalShardPose(sh, cx, cy, lotusR, H, clickAge, out sx, out sy, out rotZ, out pitch, out yaw);

                if (vSec < 0.24)
                {
                    double charge = vSec / 0.24;
                    double jit = (1.5 + 3.5 * charge) * (H / 648.0);
                    double jx = sx + Math.Sin(vSec * 92.0 + sh.Seed) * jit;
                    double jy = sy + Math.Cos(vSec * 84.0 + sh.Seed * 1.7) * jit;
                    int emb;
                    if (RasterizeBurningObsidianShard(
                        light, shardAlpha, W, H, sh,
                        jx, jy, sh.SizePxNorm * H, rotZ, pitch, yaw,
                        Math.Min(0.92, clickAgeNorm + charge * 0.14), liveT, 1.0 + charge * 1.2, out emb))
                    {
                        wroteObsidian = true;
                    }
                    dustTotal += emb;
                }
                else
                {
                    double dp = (vSec - 0.24) / 0.96;
                    if (dp >= 1.0) continue;
                    double ease = 1.0 - Math.Pow(1.0 - dp, 2.25);
                    double fade = Math.Pow(1.0 - dp, 1.18) * Smooth(0.0, 0.04, dp);
                    double hScale = H / 648.0;

                    // Brief golden burst flash right where each obsidian shard shattered!
                    if (dp < 0.32)
                    {
                        double bFlash = (1.0 - dp / 0.32) * 0.85;
                        StampFlamePlume(light, W, H, sx, sy, sx, sy - 14.0 * hScale, (9.0 + 7.0 * dp) * hScale, bFlash, 0xFFFCE4, 0xF6BE4A);
                    }

                    int subCount = 14;
                    dustTotal += subCount;
                    double outAngBase = Math.Atan2(sy - cy, sx - cx);
                    for (int k = 0; k < subCount; k++)
                    {
                        double h1 = Frac(Math.Sin(sh.Seed * 13.7 + k * 7.3) * 43758.5453);
                        double h2 = Frac(Math.Sin(sh.Seed * 29.1 + k * 11.9) * 24634.6345);
                        double swirl = (k % 2 == 0 ? 1.0 : -1.0) * 0.36 * dp;
                        double ang = outAngBase + (h1 - 0.5) * 1.55 + swirl;
                        double dist = (0.04 + 0.34 * h2) * H * ease;
                        double rise = (0.07 + 0.18 * h1) * H * dp * dp;
                        double px = sx + Math.Cos(ang) * dist;
                        double py = sy + Math.Sin(ang) * dist - rise;

                        int rgb = (k % 3 == 0) ? 0xFFFBE2 : ((k % 3 == 1) ? 0xFFE690 : 0xF8BD4C);
                        int col = ScaleRgb(rgb, Math.Min(256, (int)(fade * (0.76 + 0.24 * h1) * 256.0)));
                        if (k < 6)
                        {
                            double len = (1.0 - dp * 0.62) * (12.0 + 20.0 * h2) * hScale;
                            DrawSoftLine(light, W, H, px - Math.Cos(ang) * len, py - Math.Sin(ang) * len, px, py, col, ScaleRgb(col, 145));
                        }
                        else
                        {
                            PlotDot(light, W, H, (int)px, (int)py, col, k < 11);
                        }
                    }
                }
            }

            activeDustParticles = dustTotal;
            return wroteObsidian;
        }

        private void EvalShardPose(
            VoidShard sh, double cx, double cy, double lotusR, int H, double age,
            out double sx, out double sy, out double rotZ, out double pitch, out double yaw)
        {
            double disp = sh.RadialSpeed * H * (1.0 - Math.Exp(-age * 2.15)) / 2.15;
            double rNow = lotusR * sh.BaseRadiusNorm + disp;
            sx = cx + Math.Cos(sh.BaseAngle) * rNow;
            sy = cy + Math.Sin(sh.BaseAngle) * rNow * 0.94 + sh.DriftY * H * age;
            rotZ = sh.RotZ0 + sh.SpinZ * age;
            pitch = sh.Pitch0 + sh.PitchSpd * age;
            yaw = sh.Yaw0 + sh.YawSpd * age;
        }

        private void RenderCrackWeb(int[] light, int W, int H, double cx, double cy, double r, double blastSec)
        {
            double grow = 1.0 - Math.Pow(1.0 - Math.Min(1.0, blastSec / 0.16), 2.3);
            double fade = Smooth(0.0, 0.035, blastSec) * (1.0 - Smooth(0.18, 0.44, blastSec));
            if (fade <= 0.01) return;

            int coreCol = ScaleRgb(0xFFFCF0, (int)(fade * 255.0));
            int midCol = ScaleRgb(0xFFE8A2, (int)(fade * 220.0));
            int fineCol = ScaleRgb(0xF2BD58, (int)(fade * 165.0));
            int glowCol = ScaleRgb(0xE8AA3E, (int)(fade * 140.0));

            for (int c = 0; c < 20; c++)
            {
                CrackRay cr = _cracks[c];
                double rStart = r * 0.78;
                double span = r * Math.Max(0.45, cr.Reach - 0.78) * grow;

                // 4-segment jagged real broken-glass fracture line shooting cleanly past the shockwave ring!
                double r1 = rStart + span * 0.27;
                double r2 = rStart + span * 0.56;
                double r3 = rStart + span * 0.81;
                double r4 = rStart + span * 1.00;

                double a0 = cr.Angle;
                double a1 = a0 + cr.Kink1 * 0.45;
                double a2 = a1 + cr.Kink2 * 0.55;
                double a3 = a2 - cr.Kink3 * 0.48;
                double a4 = a3 + cr.Kink1 * 0.35;

                double x0 = cx + Math.Cos(a0) * rStart, y0 = cy + Math.Sin(a0) * rStart * 0.94;
                double x1 = cx + Math.Cos(a1) * r1,     y1 = cy + Math.Sin(a1) * r1 * 0.94;
                double x2 = cx + Math.Cos(a2) * r2,     y2 = cy + Math.Sin(a2) * r2 * 0.94;
                double x3 = cx + Math.Cos(a3) * r3,     y3 = cy + Math.Sin(a3) * r3 * 0.94;
                double x4 = cx + Math.Cos(a4) * r4,     y4 = cy + Math.Sin(a4) * r4 * 0.94;

                DrawSoftLine(light, W, H, x0, y0, x1, y1, coreCol, glowCol);
                DrawSoftLine(light, W, H, x1, y1, x2, y2, midCol, ScaleRgb(glowCol, 175));
                if (grow > 0.32)
                {
                    DrawSoftLine(light, W, H, x2, y2, x3, y3, midCol, ScaleRgb(glowCol, 115));
                    DrawSoftLine(light, W, H, x3, y3, x4, y4, fineCol, 0);
                }

                // Organic fork fissure branching sharply off mid-crack (classic broken safety-glass fracture!)
                if (grow > 0.28)
                {
                    double bx0 = x1 + (x2 - x1) * cr.BranchPos;
                    double by0 = y1 + (y2 - y1) * cr.BranchPos;
                    double bLen = r * cr.BranchLen * grow;
                    double ba1 = a2 + cr.BranchAngle;
                    double ba2 = ba1 + cr.Kink3 * 0.75;
                    double bx1 = bx0 + Math.Cos(ba1) * (bLen * 0.55);
                    double by1 = by0 + Math.Sin(ba1) * (bLen * 0.55) * 0.94;
                    double bx2 = bx1 + Math.Cos(ba2) * (bLen * 0.45);
                    double by2 = by1 + Math.Sin(ba2) * (bLen * 0.45) * 0.94;
                    DrawSoftLine(light, W, H, bx0, by0, bx1, by1, midCol, ScaleRgb(glowCol, 110));
                    DrawSoftLine(light, W, H, bx1, by1, bx2, by2, fineCol, 0);
                }

                // Localized short cross-fracture near impact ring ONLY (never long outer spiderweb chords!)
                if (cr.HasCross && grow > 0.20)
                {
                    int next = (c + 1) % 20;
                    double na = _cracks[next].Angle + _cracks[next].Kink1 * 0.4;
                    double nr = rStart + span * (0.20 + 0.14 * Frac(c * 0.37));
                    double nx = cx + Math.Cos(na) * nr;
                    double ny = cy + Math.Sin(na) * nr * 0.94;
                    double mx = (x1 + nx) * 0.5 + (y1 - ny) * 0.10;
                    double my = (y1 + ny) * 0.5 + (nx - x1) * 0.10;
                    DrawSoftLine(light, W, H, x1, y1, mx, my, midCol, ScaleRgb(glowCol, 95));
                    DrawSoftLine(light, W, H, mx, my, nx, ny, fineCol, 0);
                }
            }
        }

        private bool RasterizeBurningObsidianShard(
            int[] light, byte[] shardAlpha, int W, int H,
            VoidShard sh,
            double cx, double cy, double radPx,
            double rotZ, double pitch, double yaw,
            double ageNorm, double liveT, double fireBoost,
            out int emittedEmbers)
        {
            emittedEmbers = 0;
            int n = sh.VertCount;
            double[] px = _sPx;
            double[] py = _sPy;

            double cz = Math.Cos(rotZ), sz = Math.Sin(rotZ);
            double cp = Math.Cos(pitch), sp = Math.Sin(pitch);
            double cyw = Math.Cos(yaw), syw = Math.Sin(yaw);

            double minX = 1e9, maxX = -1e9, minY = 1e9, maxY = -1e9;
            for (int i = 0; i < n; i++)
            {
                double x1 = sh.Vx[i] * cz - sh.Vy[i] * sz;
                double y1 = sh.Vx[i] * sz + sh.Vy[i] * cz;
                double y2 = y1 * cp;
                double z2 = y1 * sp;
                double x3 = x1 * cyw + z2 * syw;
                double z3 = -x1 * syw + z2 * cyw;
                double persp = 1.0 / (1.0 - z3 * 0.22);

                px[i] = cx + x3 * radPx * persp;
                py[i] = cy + y2 * radPx * persp;
                if (px[i] < minX) minX = px[i];
                if (px[i] > maxX) maxX = px[i];
                if (py[i] < minY) minY = py[i];
                if (py[i] > maxY) maxY = py[i];
            }

            double area2 = 0.0;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                area2 += px[i] * py[j] - px[j] * py[i];
            }
            double sign = (area2 >= 0.0) ? 1.0 : -1.0;
            double absArea = Math.Abs(area2) * 0.5;

            double[] ex = _sEx;
            double[] ey = _sEy;
            double[] elen = _sElen;
            double perim = 0.0;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                double dx = px[j] - px[i];
                double dy = py[j] - py[i];
                double l = Math.Sqrt(dx * dx + dy * dy);
                elen[i] = Math.Max(0.5, l);
                perim += l;
                ex[i] = -sign * dy / elen[i];
                ey[i] = sign * dx / elen[i];
            }
            double inRadius = Math.Max(2.2, (2.0 * absArea) / Math.Max(4.0, perim));

            double facing = Math.Abs(cp * cyw);
            double specShift = Math.Sin(pitch * 1.4 + yaw * 1.1) * 0.85;

            // Smooth edge-inward ablation marching across shard lifetime!
            double burnFront = Smooth(0.14, 0.98, ageNorm);
            double enterAlpha = Smooth(0.0, 0.06, ageNorm);
            double invRad = 1.0 / Math.Max(4.0, radPx);

            int ix0 = Math.Max(0, (int)Math.Floor(minX - 2.0));
            int ix1 = Math.Min(W - 1, (int)Math.Ceiling(maxX + 2.0));
            int iy0 = Math.Max(0, (int)Math.Floor(minY - 2.0));
            int iy1 = Math.Min(H - 1, (int)Math.Ceiling(maxY + 2.0));

            bool wroteAny = false;
            if (absArea >= 6.0 && ix0 <= ix1 && iy0 <= iy1)
            {
                double firePhase = liveT * 7.8 + sh.Seed * 2.1;
                double invInRadius = 1.0 / inRadius;
                double liveT48 = liveT * 4.8;
                for (int y = iy0; y <= iy1; y++)
                {
                    int row = y * W;
                    double ly = (y - cy) * invRad;
                    double ly46s = ly * 4.6 + sh.Seed;
                    double ly72t = ly * 7.2 + liveT48;
                    double ly106p = firePhase - ly * 10.6;
                    double ly84p = firePhase - ly * 8.4;
                    double ly60s = ly * 0.60 - specShift;
                    for (int x = ix0; x <= ix1; x++)
                    {
                        double minD = 1e9;
                        for (int e = 0; e < n; e++)
                        {
                            double d = (x - px[e]) * ex[e] + (y - py[e]) * ey[e];
                            if (d < minD) minD = d;
                        }
                        if (minD < -2.0) continue;

                        double lx = (x - cx) * invRad;
                        double inwardNorm = (minD > 0.0) ? (minD * invInRadius) : 0.0;

                        double f1 = FastSin(lx * 6.4 + ly46s) * FastCos(ly72t - lx * 3.8);
                        double f2 = FastSin(lx * 13.0 + ly106p) * 0.5;
                        double flameNoise = 0.5 + 0.34 * f1 + 0.20 * f2;

                        double rem = inwardNorm + (flameNoise - 0.50) * 0.30 - burnFront;

                        if (minD < 0.0)
                        {
                            if (rem > -0.06)
                            {
                                double rimG = FastGauss(minD, 1.0 / 1.55) * enterAlpha * (0.68 + 0.38 * flameNoise) * fireBoost;
                                int idx = row + x;
                                light[idx] = AddSat(light[idx], ScaleRgb(0xF6C65A, Math.Min(256, (int)(rimG * 195.0))));
                            }
                            continue;
                        }

                        if (rem < -0.08) continue;

                        int pIdx = row + x;
                        if (rem < 0.03)
                        {
                            double ashE = Smooth(-0.08, 0.02, rem) * enterAlpha * (0.85 + 0.45 * flameNoise) * fireBoost;
                            light[pIdx] = AddSat(light[pIdx], ScaleRgb(0xFFE68E, Math.Min(256, (int)(ashE * 235.0))));
                            continue;
                        }

                        // === DEEP VELVETY DARK OBSIDIAN VOID-GLASS FACE ===
                        double obsAlpha = Smooth(0.03, 0.14, rem) * enterAlpha * (0.86 + 0.14 * facing);
                        byte oaByte = (byte)Math.Min(255, (int)(obsAlpha * 244.0));
                        if (oaByte > shardAlpha[pIdx]) shardAlpha[pIdx] = oaByte;
                        wroteAny = true;

                        // Deep obsidian occlusion of background light (makes shard silhouette razor-sharp & dramatic!)
                        int keepQ8 = 256 - (int)(obsAlpha * 236.0);
                        int baseUnder = ScaleRgb(light[pIdx], keepQ8);

                        // Subtle dark obsidian crystal + crisp narrow diagonal glassy specular reflection glint!
                        double diag = lx * 0.80 + ly60s;
                        double specBand = FastGauss(diag, 1.0 / 0.12) * (0.36 + 0.52 * facing) + FastGauss(diag + 0.28, 1.0 / 0.045) * 0.32;
                        double bevel = FastGauss(minD, 1.0 / 1.45) * 0.88;

                        int obsR = 10 + (int)(specBand * 125.0 + bevel * 230.0);
                        int obsG = 13 + (int)(specBand * 136.0 + bevel * 196.0);
                        int obsB = 26 + (int)(specBand * 165.0 + bevel * 118.0);
                        int shardCol = PackRgb(obsR, obsG, obsB);

                        // === SWEEPING PALE-GOLD SURFACE FLAMES ENGULFING THE OBSIDIAN ===
                        double burnBand = Smooth(0.76, 0.04, rem);
                        double lickWave = Math.Max(0.0, 0.48 + 0.62 * FastSin(lx * 5.2 + ly84p) + 0.34 * f2);
                        double surfaceWash = Smooth(0.95, 0.15, rem) * Math.Max(0.0, 0.24 + 0.42 * f1) * 0.42;
                        double fireInt = Math.Min(1.32, (burnBand * (0.78 + 0.58 * lickWave) + Smooth(0.28, 0.03, rem) * 0.54 + surfaceWash) * enterAlpha * fireBoost);

                        int fireRgb = 0;
                        if (fireInt > 0.05)
                        {
                            int fCol;
                            if (rem < 0.12) fCol = 0xFFF9DC;      // Blazing pale-gold incandescent burn rim
                            else if (rem < 0.38) fCol = 0xFFDF7E; // Rich luminous pale-gold flame sheet
                            else fCol = 0xE59B2E;                 // Warm translucent pale-gold surface lick
                            fireRgb = ScaleRgb(fCol, Math.Min(256, (int)(fireInt * 238.0)));
                        }

                        light[pIdx] = AddSat(AddSat(baseUnder, ScaleRgb(shardCol, (int)(obsAlpha * 256.0))), fireRgb);
                    }
                }
            }

            // === SOFT BILLOWING RISING PALE-GOLD FLAME PLUMES & INCINERATION GOLD DUST ===
            double emberFade = enterAlpha * (1.0 - Smooth(0.84, 1.0, ageNorm));
            if (emberFade > 0.04)
            {
                int plumeCount = (radPx > 22.0) ? 4 : 3;
                double hScale = H / 648.0;
                for (int f = 0; f < plumeCount; f++)
                {
                    int vIdx = f % n;
                    double blendV = (f == 0) ? 0.35 : 0.68;
                    double fx = px[vIdx] * blendV + cx * (1.0 - blendV);
                    double fy = py[vIdx] * blendV + cy * (1.0 - blendV);
                    double flen = (20.0 + 28.0 * Frac(sh.Seed * 0.37 + f * 0.29)) * (0.58 + 0.68 * (1.0 - ageNorm)) * hScale;
                    double sway = Math.Sin(liveT * 7.6 + sh.Seed + f * 2.1) * (8.5 * hScale);
                    double baseR = (5.4 + 4.0 * Frac(sh.Seed * 0.53 + f * 0.19)) * (0.68 + 0.45 * (1.0 - ageNorm)) * hScale;
                    StampFlamePlume(
                        light, W, H,
                        fx, fy, fx + sway, fy - flen,
                        baseR, emberFade * 0.88 * fireBoost,
                        0xFFF2B6, 0xE59B2E);
                }

                // 8 shimmering pale-gold incineration dust embers drifting upward from each dissolving shard!
                int eCount = 8;
                emittedEmbers = eCount;
                for (int k = 0; k < eCount; k++)
                {
                    double h1 = Frac(sh.Seed * 0.71 + k * 0.37);
                    double h2 = Frac(sh.Seed * 1.13 + k * 0.59);
                    double eLife = Frac(h1 + liveT * (0.85 + 0.55 * h2));
                    double eFade = Math.Sin(PI * eLife) * emberFade;
                    if (eFade < 0.06) continue;

                    double embX = cx + (h1 - 0.5) * radPx * 1.85 + Math.Sin(liveT * 3.8 + k * 2.3 + sh.Seed) * (7.0 * hScale);
                    double embY = cy + (h2 - 0.5) * radPx * 1.10 - eLife * (28.0 + 38.0 * h2) * hScale;
                    int ec = ScaleRgb((k % 2 == 0) ? 0xFFF5CC : 0xF5C254, Math.Min(256, (int)(eFade * 246.0)));
                    PlotDot(light, W, H, (int)embX, (int)embY, ec, k < 3);
                }
            }

            return wroteAny;
        }
    }
}
