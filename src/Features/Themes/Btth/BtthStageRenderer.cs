using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    /// <summary>
    /// Full 4-tier (L0..L3) transparent premultiplied BGRA software renderer for the 3-act
    /// BTTH Flame Lotus entrance (Enter 3.20s -> Infinite Wait -> Transform &amp; Descend 4.00s).
    /// </summary>
    public sealed class BtthStageRenderer
    {
        public const int MaxStageParticlesL0 = 2480;
        public const int MaxStageParticlesL1 = 1576;
        public const int MaxStageParticlesL2 = 768;
        public const int MaxWaitParticles = 480;
        public const double WaitShockwavePeriodSec = 2.80;

        public readonly int W;
        public readonly int H;
        private int[] _light;       // Additive RGB24 emission buffer
        private byte[] _shardAlpha; // Solid dark obsidian shard & gate occlusion alpha mask
        private bool _hasShardAlpha;
        private readonly BtthVoidShatterFx _voidShatter = new BtthVoidShatterFx();
        private readonly BtthTripleGateFx _tripleGate = new BtthTripleGateFx();
        private double _tripleGateClickSession = -999.0;
        private readonly double[,] _rnd;

        private readonly int _cpuStrips;
        private double _accumPlaneMs;
        private double _accumWaveMs;
        private double _accumShatterMs;

        public BtthTripleGateFx TripleGate { get { return _tripleGate; } }
        public BtthLotusPose LastPose { get; private set; }
        public BtthFrameTimingStats LastTiming { get; private set; }
        public int QualityTier { get; private set; } // 0=L0 (default), 1=L1, 2=L2, 3=L3 ReducedMotion
        public int LastActiveParticleCount { get; private set; }
        public double LastFrameMs { get; private set; }
        public int Over6MsFrameCount { get; private set; }
        public int OverBudgetFrameCount { get; private set; }

        public BtthStageRenderer(int screenPxW, int screenPxH, int initialQuality, int seed)
        {
            // Fixed L0 by default (zero silent downgrade); explicit L1/L2/L3 honored when chosen!
            QualityTier = Math.Max(0, Math.Min(3, initialQuality));
            _cpuStrips = Math.Min(12, Math.Max(4, Environment.ProcessorCount));
            int maxW = (QualityTier == 3) ? 640 : ((QualityTier == 2) ? 640 : ((QualityTier == 1) ? 896 : 1152));
            int maxH = (QualityTier == 3) ? 360 : ((QualityTier == 2) ? 360 : ((QualityTier == 1) ? 504 : 648));
            double sw = Math.Max(320, screenPxW);
            double sh = Math.Max(200, screenPxH);
            double k = Math.Min(1.0, Math.Min(maxW / sw, maxH / sh));
            W = Math.Max(320, (int)Math.Round(sw * k));
            H = Math.Max(180, (int)Math.Round(sh * k));

            _light = new int[W * H];
            _shardAlpha = new byte[W * H];
            _rnd = new double[2600, 5];
            Random rng = new Random(seed);
            for (int i = 0; i < 2600; i++)
            {
                for (int j = 0; j < 5; j++) _rnd[i, j] = rng.NextDouble();
            }
        }

        public static Point ComputeDescentCurve(double c0x, double c0y, double destX, double destY, double h, double v)
        {
            double f = BtthPolarArt.Smooth(BtthTripleGateFx.EntryVSec, BtthEntranceGate.HandoffStartVSec, v);
            double sinP = Math.Sin(Math.PI * f);
            double x = c0x + (destX - c0x) * f + h * 0.115 * sinP;
            double y = c0y + (destY - c0y) * f - h * 0.19 * sinP;
            return new Point(x, y);
        }

        public void ForceQualityTier(int tier)
        {
            QualityTier = Math.Max(0, Math.Min(3, tier));
        }

        public void ReleaseBuffers()
        {
            _light = null;
            _shardAlpha = null;
            _hasShardAlpha = false;
        }

        private static double S(double a, double b, double x) { return BtthPolarArt.Smooth(a, b, x); }
        private static double G(double x, double w) { return BtthPolarArt.Gauss(x, w); }
        private static double Frac(double a) { return a - Math.Floor(a); }
        private static double Lerp(double a, double b, double k) { return a + (b - a) * k; }
        private const double TAU = 2.0 * Math.PI;

        private static int AddSat(int a, int b)
        {
            int rb = (a & 0xFF00FF) + (b & 0xFF00FF);
            int g = (a & 0x00FF00) + (b & 0x00FF00);
            int over = rb & 0x1000100;
            return ((rb | (over - (over >> 8))) & 0xFF00FF) | (g > 0x00FF00 ? 0x00FF00 : g);
        }

        private static int ScaleRgb(int c, int f)
        {
            return ((((c & 0xFF00FF) * f) >> 8) & 0xFF00FF) | (((c & 0x00FF00) * f >> 8) & 0x00FF00);
        }

        private void Dot(int x, int y, int col)
        {
            if ((uint)x < (uint)W && (uint)y < (uint)H)
            {
                int idx = y * W + x;
                _light[idx] = AddSat(_light[idx], col);
            }
        }

        private void Line(double ax, double ay, double bx, double by, int col, int wide)
        {
            double u = bx - ax, v = by - ay;
            int n = (int)Math.Max(Math.Abs(u), Math.Abs(v)) + 1;
            if (n <= 0 || n > W * 4) return;
            u /= n; v /= n;
            int half = ScaleRgb(col, 88);
            for (int i = 0; i < n; i++)
            {
                int x = (int)ax, y = (int)ay;
                Dot(x, y, col);
                if (wide > 0)
                {
                    Dot(x - 1, y, half); Dot(x + 1, y, half);
                    Dot(x, y - 1, half); Dot(x, y + 1, half);
                }
                ax += u; ay += v;
            }
        }

        private void Glow(double x, double y, double rx, double ry, int col, double b)
        {
            if (b <= 0.002 || rx < 0.5 || ry < 0.5) return;
            int x0 = Math.Max(0, (int)(x - rx)), x1 = Math.Min(W - 1, (int)(x + rx));
            int y0 = Math.Max(0, (int)(y - ry)), y1 = Math.Min(H - 1, (int)(y + ry));
            double invRx = 1.0 / rx, invRy = 1.0 / ry;
            int area = (x1 - x0 + 1) * (y1 - y0 + 1);
            // Smooth cubic radial glows use 2x2 stepping + parallel strips for medium+ halos -> 4-8x faster, visually identical!
            if (area > 12000 && rx > 32.0 && ry > 20.0)
            {
                int strips = ((y1 - y0) >= 48) ? _cpuStrips : 1;
                Action<int> gWork = delegate(int st)
                {
                    int ys = y0 + (((y1 - y0 + 1) * st / strips) & ~1);
                    int ye = (st == strips - 1) ? y1 : (y0 + (((y1 - y0 + 1) * (st + 1) / strips) & ~1) - 1);
                    for (int j = ys; j <= ye; j += 2)
                    {
                        double dy = (j - y) * invRy;
                        double p = 1.0 - dy * dy;
                        if (p <= 0.0) continue;
                        double halfW = Math.Sqrt(p) * rx;
                        int rx0 = Math.Max(x0, (int)Math.Floor(x - halfW)) & ~1;
                        int rx1 = Math.Min(x1, (int)Math.Ceiling(x + halfW));
                        int row0 = j * W;
                        int row1 = (j + 1 <= y1) ? ((j + 1) * W) : -1;
                        for (int i = rx0; i <= rx1; i += 2)
                        {
                            double dx = (i - x) * invRx;
                            double k = p - dx * dx;
                            if (k > 0.0)
                            {
                                int gain = (int)(256.0 * b * k * k * k);
                                if (gain > 256) gain = 256;
                                if (gain > 0)
                                {
                                    int addC = ScaleRgb(col, gain);
                                    _light[row0 + i] = AddSat(_light[row0 + i], addC);
                                    if (i + 1 <= x1) _light[row0 + i + 1] = AddSat(_light[row0 + i + 1], addC);
                                    if (row1 >= 0)
                                    {
                                        _light[row1 + i] = AddSat(_light[row1 + i], addC);
                                        if (i + 1 <= x1) _light[row1 + i + 1] = AddSat(_light[row1 + i + 1], addC);
                                    }
                                }
                            }
                        }
                    }
                };
                if (strips == 1) gWork(0);
                else Parallel.For(0, strips, gWork);
                return;
            }
            for (int j = y0; j <= y1; j++)
            {
                double dy = (j - y) * invRy;
                double p = 1.0 - dy * dy;
                if (p <= 0.0) continue;
                double halfW = Math.Sqrt(p) * rx;
                int rx0 = Math.Max(x0, (int)Math.Floor(x - halfW));
                int rx1 = Math.Min(x1, (int)Math.Ceiling(x + halfW));
                int row = j * W;
                for (int i = rx0; i <= rx1; i++)
                {
                    double dx = (i - x) * invRx;
                    double k = p - dx * dx;
                    if (k > 0.0)
                    {
                        int gain = (int)(256.0 * b * k * k * k);
                        if (gain > 256) gain = 256;
                        if (gain > 0)
                        {
                            int h = row + i;
                            _light[h] = AddSat(_light[h], ScaleRgb(col, gain));
                        }
                    }
                }
            }
        }

        private void Plane(BtthPolarArt art, double cx, double cy, double r, double spin, double tilt, double roll, double depth, double energy, bool solid)
        {
            PlaneCore(art, cx, cy, r, spin, tilt, roll, depth, energy, solid, 0, 256, 256, 256);
        }

        private void PlaneTintedHalf(
            BtthPolarArt art, double cx, double cy, double r, double spin, double tilt, double roll,
            double depth, double energy, int halfMode, int tintR, int tintG, int tintB)
        {
            PlaneCore(art, cx, cy, r, spin, tilt, roll, depth, energy, false, halfMode, tintR, tintG, tintB);
        }

        private void PlaneCore(
            BtthPolarArt art, double cx, double cy, double r, double spin, double tilt, double roll,
            double depth, double energy, bool solid, int halfMode, int tintR, int tintG, int tintB)
        {
            if (art == null || r < 0.65 || energy < 0.004) return;
            Stopwatch pSw = Stopwatch.StartNew();
            int n = art.N;
            int[] tex = art.Pixels;
            double ca = Math.Cos(spin), sa = Math.Sin(spin);
            double ct = Math.Cos(tilt), st = Math.Sin(tilt);
            double cb = Math.Cos(roll), sb = Math.Sin(roll);
            double focal = H * 2.05;
            double ratio = 1.0 - depth * ct / focal;
            double ox = cx - depth * st * sb / ratio;
            double oy = cy + depth * st * cb / ratio;
            double ix = n / (2.14 * r) * ratio;
            double sy = st / focal;
            double ext = r * 1.075 / Math.Max(0.42, ratio - r * Math.Abs(st) / focal);
            double ey = ext * (Math.Abs(ct * cb) + Math.Abs(sb));
            int xa = Math.Max(0, (int)(ox - ext - 2.0));
            int xb = Math.Min(W - 1, (int)(ox + ext + 2.0));
            int ya = Math.Max(0, (int)(oy - ey - 2.0));
            int yb = Math.Min(H - 1, (int)(oy + ey + 2.0));
            if (halfMode != 0)
            {
                int rollPad = (int)(ext * Math.Abs(sb)) + 3;
                if (halfMode < 0) yb = Math.Min(yb, (int)Math.Ceiling(oy) + rollPad);
                else ya = Math.Max(ya, (int)Math.Floor(oy) - rollPad);
            }
            if (xa > xb || ya > yb) return;

            bool tinted = (tintR != 256 || tintG != 256 || tintB != 256);
            int power = Math.Min(256, (int)(energy * 256.0));
            int pR = Math.Min(360, (int)(energy * tintR));
            int pG = Math.Min(360, (int)(energy * tintG));
            int pB = Math.Min(360, (int)(energy * tintB));
            int half = n << 15, lim = n << 16;
            double ca16 = ca * 65536.0, sa16 = sa * 65536.0;
            int area = (xb - xa + 1) * (yb - ya + 1);
            int tasks = (area > 18000) ? _cpuStrips : 1;

            Action<int> work = delegate(int strip)
            {
                int begin = ya + (yb + 1 - ya) * strip / tasks;
                int finish = ya + (yb + 1 - ya) * (strip + 1) / tasks;
                for (int y = begin; y < finish; y++)
                {
                    double yy = y - oy, xx = xa - ox;
                    double py = yy * cb - xx * sb, px = xx * cb + yy * sb;
                    for (int x = xa; x <= xb; x += 24)
                    {
                        int len = Math.Min(24, xb - x + 1);
                        double den = ct + py * sy;
                        double newy = py - len * sb, newx = px + len * cb;
                        if (den <= 0.025 || ct + newy * sy <= 0.025) { px = newx; py = newy; continue; }
                        if (halfMode < 0 && py >= 0.0 && newy >= 0.0) { px = newx; py = newy; continue; }
                        if (halfMode > 0 && py < 0.0 && newy < 0.0) { px = newx; py = newy; continue; }
                        double k = ix / den, uu = px * ct * k, vv = py * k;
                        double k2 = ix / (ct + newy * sy), uu2 = newx * ct * k2, vv2 = newy * k2;
                        double sx = ca16 * uu + sa16 * vv, syy = ca16 * vv - sa16 * uu;
                        int su = (int)sx + half, sv = (int)syy + half;
                        int du = (int)((ca16 * uu2 + sa16 * vv2 - sx) / len);
                        int dv = (int)((ca16 * vv2 - sa16 * uu2 - syy) / len);
                        double pyCur = py;
                        px = newx; py = newy;
                        int dst = y * W + x;
                        for (int j = 0; j < len; j++, su += du, sv += dv, pyCur -= sb, dst++)
                        {
                            if (halfMode != 0 && ((halfMode < 0 && pyCur >= 0.0) || (halfMode > 0 && pyCur < 0.0))) continue;
                            if ((uint)su >= (uint)lim || (uint)sv >= (uint)lim) continue;
                            int c = tex[(sv >> 16) * n + (su >> 16)];
                            if (c == 0) continue;
                            if (!tinted)
                            {
                                int under = _light[dst];
                                if (solid) under = ScaleRgb(under, 256 - (int)(((uint)c >> 24) * power >> 8));
                                _light[dst] = AddSat(under, (power == 256) ? (c & 0xFFFFFF) : ScaleRgb(c, power));
                            }
                            else
                            {
                                int cr = (((c >> 16) & 255) * pR) >> 8; if (cr > 255) cr = 255;
                                int cg = (((c >> 8) & 255) * pG) >> 8; if (cg > 255) cg = 255;
                                int cb2 = ((c & 255) * pB) >> 8; if (cb2 > 255) cb2 = 255;
                                _light[dst] = AddSat(_light[dst], (cr << 16) | (cg << 8) | cb2);
                            }
                        }
                    }
                }
            };
            if (tasks == 1) work(0);
            else Parallel.For(0, tasks, work);
            _accumPlaneMs += pSw.Elapsed.TotalMilliseconds;
        }

        private void RenderCelestialArrayHalfPass(double vSec, double liveT, double camOx, double camOy, int q, int halfMode)
        {
            double[] nomV = new double[] { BtthTripleGateFx.Gate1VSec, BtthTripleGateFx.Gate2VSec, BtthTripleGateFx.Gate3VSec };
            // Distinct heterofire celestial palette per array:
            // Array 1 (Upper Sky): Ice-Cyan & Imperial Gold; Array 2 (Mid Sky): Royal Violet & Gold; Array 3 (Dock Cradle): Blazing Molten-Gold & Crimson!
            int[] sigR = new int[] { 155, 240, 298 };
            int[] sigG = new int[] { 248, 175, 198 };
            int[] sigB = new int[] { 296, 298, 108 };
            int[] auxR = new int[] { 130, 265, 296 };
            int[] auxG = new int[] { 252, 212, 138 };
            int[] auxB = new int[] { 295, 162, 78 };

            for (int step = 0; step < BtthTripleGateFx.GateCount; step++)
            {
                int i = (halfMode > 0) ? step : (BtthTripleGateFx.GateCount - 1 - step);
                Point gc = _tripleGate.GetGateCenter(i);
                double gx = gc.X + camOx;
                double gy = gc.Y + camOy;
                double baseR = _tripleGate.GetGateRadius(i);
                double gTilt = _tripleGate.GetGateTilt(i);
                double gRoll = _tripleGate.GetGateRoll(i);

                // Array 1 seamlessly inherits Act 2A's upper disc at v=2.82s; Array 2 & 3 unfold dramatically ahead of the diving lotus!
                double appear = (i == 0)
                    ? S(BtthTripleGateFx.EntryVSec - 0.15, BtthTripleGateFx.EntryVSec + 0.16, vSec)
                    : S(nomV[i] - 0.85, nomV[i] - 0.16, vSec);
                double hitFlash = 0.0;
                double hitExpand = 0.0;
                double fadeOut = 1.0;
                if (_tripleGate.IsGateHit(i))
                {
                    double post = Math.Max(0.0, vSec - _tripleGate.GetGateHitTime(i));
                    hitFlash = Math.Exp(-post * 5.2) * 0.62;
                    hitExpand = 0.18 * (1.0 - Math.Exp(-post * 4.5));
                    if (i < 2)
                    {
                        fadeOut = 1.0 - S(0.75, 1.85, post);
                    }
                    else
                    {
                        // Array 3 cradles the Dock landing & softly yields front half on touchdown so seated lotus shines cleanly!
                        fadeOut = 1.0 - S(BtthTripleGateFx.ArriveVSec - 0.20, BtthTripleGateFx.HandoffEndVSec, vSec);
                        if (halfMode > 0) fadeOut *= (1.0 - 0.62 * S(BtthTripleGateFx.Gate3VSec + 0.25, BtthTripleGateFx.ArriveVSec, vSec));
                    }
                }
                else
                {
                    fadeOut = 1.0 - S(BtthTripleGateFx.ArriveVSec - 0.25, BtthTripleGateFx.ArriveVSec, vSec);
                }

                double alpha = appear * fadeOut;
                if (alpha <= 0.02) continue;

                double r = baseR * (0.86 + 0.14 * appear + hitExpand);
                double spinDir = (i % 2 == 0) ? -1.0 : 1.0;
                double spinMain = liveT * (0.48 + 0.14 * i) * spinDir;
                double spinSub = -liveT * (0.72 + 0.12 * i) * spinDir;
                double energy = alpha * (0.84 + hitFlash);

                // Rear atmospheric glow beneath each horizontal celestial array
                if (halfMode < 0 && q < 2)
                {
                    int haloRgb = (i == 0) ? 0x1E6BA8 : ((i == 1) ? 0x623498 : 0xB84E16);
                    Glow(gx, gy, Math.Min(W, r * 1.15), Math.Min(H, r * 0.44), haloRgb, alpha * (0.46 + hitFlash * 0.45));
                }

                // 768x768 Celestial Mandala Sigil + 640x640 Counter-Rotating Lower Rune Ring + 480x480 Outer Fire Rim!
                PlaneTintedHalf(BtthPolarArt.Sigil, gx, gy, r, spinMain, gTilt, gRoll, 0.0, energy, halfMode, sigR[i], sigG[i], sigB[i]);
                if (q <= 1)
                {
                    BtthPolarArt subArt = (i == 0) ? BtthPolarArt.Blue : BtthPolarArt.Lower;
                    PlaneTintedHalf(subArt, gx, gy, r * 0.82, spinSub, gTilt, gRoll, r * 0.03, energy * 0.78, halfMode, auxR[i], auxG[i], auxB[i]);
                }
                if (q == 0)
                {
                    PlaneTintedHalf(BtthPolarArt.Fire, gx, gy, r * 1.08, spinSub * 1.15, gTilt, gRoll, -r * 0.02, energy * (0.64 + hitFlash * 0.45), halfMode, auxR[i], auxG[i], auxB[i]);
                }
            }
        }

        private void RenderDust(double liveT, double x, double y, double size, double intensity, bool blueBias, int count, double rise, int q)
        {
            if (intensity < 0.01 || count <= 0) return;
            LastActiveParticleCount += count;
            for (int i = 0; i < count; i++)
            {
                double a = _rnd[i, 0] * TAU + liveT * (_rnd[i, 1] - 0.5) * 0.22;
                double u = Frac(_rnd[i, 2] + liveT * (0.42 + 0.85 * _rnd[i, 3]));
                double l = size * (0.39 + 1.34 * u);
                double vx = Math.Cos(a), vy = Math.Sin(a);
                double xx = x + vx * l * 1.32, yy = y + vy * l - rise * u;
                double k = intensity * (0.35 + 0.65 * _rnd[i, 1]) * Math.Sin(Math.PI * u);
                int colRgb = blueBias
                    ? ((i % 3 == 0) ? 0x10D6FF : ((i % 3 == 1) ? 0xFF341A : 0xFFBE46))
                    : ((i % 4 == 0) ? 0x18DCFF : ((i % 4 == 1) ? 0xFF2E18 : BtthPalette.SampleFlameRgb24(0.08 + 0.34 * _rnd[i, 4])));
                int c = ScaleRgb(colRgb, (int)(Math.Min(1.0, k) * 256.0));
                if (i % 7 == 0 && q <= 1)
                {
                    double d = (1.0 - u) * (0.004 + 0.042 * _rnd[i, 4]) * H;
                    Line(xx, yy, xx + vx * d, yy + vy * d, c, 0);
                }
                else
                {
                    Dot((int)xx, (int)yy, c);
                }
                if (i % 53 == 0 && q == 0) Glow(xx, yy, 5.5, 4.5, c, 0.45);
            }
        }

        private void RenderAxialBeam(double x, double y, double length, double roll, double p, double liveT, int q)
        {
            if (p < 0.01 || length < 2.0) return;
            double a = -Math.Sin(roll), b = Math.Cos(roll), nx = b, ny = -a;
            int coreHalf = (q == 0) ? 11 : ((q == 1) ? 8 : 5);
            for (int j = -coreHalf; j <= coreHalf; j++)
            {
                double f = j * H / 1050.0;
                double wt = G(j, 3.5) * 0.82 + 0.16 * G(j, 9.0);
                Line(x + nx * f, y + ny * f, x + a * length, y + b * length, ScaleRgb(0xFFB329, (int)(wt * p * 255.0)), (q <= 1) ? 1 : 0);
            }
            if (q <= 1)
            {
                int strands = (q == 0) ? 11 : 7;
                int segs = (q == 0) ? 38 : 24;
                for (int j = 0; j < strands; j++)
                {
                    double px = x, py = y;
                    for (int k = 1; k <= segs; k++)
                    {
                        double u = (double)k / segs;
                        double z = length * u;
                        double d = (1.0 - u) * H * (0.005 + 0.016 * _rnd[j, 2]) * Math.Sin(14.0 * u + 11.0 * liveT + 3.13 * j);
                        double xx = x + z * a + d * nx, yy = y + z * b + d * ny;
                        Line(px, py, xx, yy, ScaleRgb((j % 4 == 0) ? 0xC199FC : 0xFFD568, (int)(p * 144.0)), 0);
                        px = xx; py = yy;
                    }
                }
            }
            Glow(x + length * a, y + length * b, H * 0.029, H * 0.040, 0xFFDB74, 0.68 * p);
        }

        private void RenderShockwaveRing(
            double cx, double cy, double rx, double ry, double bandHalf,
            double intensity, double phase, int crestRgb, int trailRgb, double hueShift)
        {
            if (intensity <= 0.006 || rx < 4.0 || ry < 4.0 || bandHalf < 1.0) return;
            Stopwatch wSw = Stopwatch.StartNew();
            // Fast scanline-split annular LUT rasterizer (skips empty inner hole & eliminates per-pixel Math.Exp/Atan2!)
            BtthTripleGateFx.RenderFastAnnularWave(
                _light, W, H, cx, cy, rx, ry, bandHalf, intensity, phase,
                crestRgb, trailRgb, false, false, hueShift * TAU);
            _accumWaveMs += wSw.Elapsed.TotalMilliseconds;
        }

        private void RenderGatherStreaks(double cx, double cy, double r, double progress, double intensity, double liveT, int count)
        {
            if (intensity <= 0.01 || count <= 0) return;
            LastActiveParticleCount += count;
            for (int i = 0; i < count; i++)
            {
                double ang = _rnd[i, 0] * TAU + liveT * (0.65 + 0.55 * _rnd[i, 1]) * ((i % 2 == 0) ? 1.0 : -1.0);
                double headU = Math.Max(0.05, (1.0 - progress) * (0.75 + 0.65 * _rnd[i, 2]) + 0.14);
                double tailU = headU + 0.28 + 0.22 * _rnd[i, 3];
                double ca = Math.Cos(ang), sa = Math.Sin(ang);
                double x0 = cx + ca * r * tailU;
                double y0 = cy + sa * r * tailU;
                double x1 = cx + ca * r * headU;
                double y1 = cy + sa * r * headU;
                int rgb = (i % 3 == 0) ? 0x10D8FF : ((i % 3 == 1) ? 0xFF2E1A : 0xFFD262);
                int col = ScaleRgb(rgb, Math.Min(256, (int)(intensity * (0.45 + 0.55 * _rnd[i, 1]) * 235.0)));
                Line(x0, y0, x1, y1, col, 0);
            }
        }

        private void RenderShockwaveBurstSparks(double cx, double cy, double r, double waveProgress, double intensity, double liveT, int count, int q)
        {
            if (intensity <= 0.01 || count <= 0) return;
            LastActiveParticleCount += count;
            double ease = 1.0 - Math.Pow(1.0 - Math.Max(0.0, Math.Min(1.0, waveProgress)), 2.0);
            for (int i = 0; i < count; i++)
            {
                double ang = _rnd[i, 0] * TAU + 0.18 * Math.Sin(liveT * 2.2 + i);
                double rad = r * (0.42 + (1.45 + 0.85 * _rnd[i, 2]) * ease);
                double ca = Math.Cos(ang), sa = Math.Sin(ang);
                double px = cx + ca * rad;
                double py = cy + sa * rad;
                double fade = intensity * (1.0 - 0.82 * waveProgress) * (0.50 + 0.50 * _rnd[i, 1]);
                int rgb = (i % 3 == 0) ? 0x14DAFF : ((i % 3 == 1) ? 0xFF2C18 : 0xFFD464);
                int col = ScaleRgb(rgb, Math.Min(256, (int)(fade * 255.0)));
                if (q <= 1 && (i % 3 == 0))
                {
                    double streak = (1.0 - waveProgress * 0.72) * (10.0 + 26.0 * _rnd[i, 3]) * (H / 540.0);
                    Line(px - ca * streak, py - sa * streak, px, py, col, (q == 0 && i % 9 == 0) ? 1 : 0);
                }
                else
                {
                    Dot((int)px, (int)py, col);
                    if (q == 0 && i % 4 == 0)
                    {
                        int soft = ScaleRgb(col, 145);
                        Dot((int)px + 1, (int)py, soft);
                        Dot((int)px, (int)py + 1, soft);
                    }
                }
            }
        }

        /// <summary>
        /// Renders one frame into targetBitmap (or internal buffer if targetBitmap is null)
        /// for exact gate state, monotonic clock t, and live Dock top-center normalized coordinates.
        /// </summary>
        public void RenderFrame(BtthEntranceGate gate, double t, double anchorNormX, double anchorNormY, bool allowAutoDowngrade, WriteableBitmap targetBitmap)
        {
            double defaultCrownW = H * (192.0 / 1080.0);
            double defaultCrownH = defaultCrownW / 2.4;
            RenderFrame(gate, t, anchorNormX, anchorNormY, defaultCrownW, defaultCrownH, allowAutoDowngrade, targetBitmap);
        }

        public void RenderFrame(
            BtthEntranceGate gate, double t,
            double anchorNormX, double anchorNormY,
            double targetCrownWBuf, double targetCrownHBuf,
            bool allowAutoDowngrade, WriteableBitmap targetBitmap)
        {
            if (_light == null) return;
            if (!BtthPolarArt.IsReady) BtthPolarArt.EnsureLoadedSync();

            Stopwatch sw = Stopwatch.StartNew();
            BtthFrameTimingStats stats = new BtthFrameTimingStats();
            _accumPlaneMs = 0.0;
            _accumWaveMs = 0.0;
            _accumShatterMs = 0.0;
            LastActiveParticleCount = 0;

            int q = QualityTier;
            BtthStagePhase phase = gate.GetPhase(t);
            double tau = gate.GetMaterialTau(t);
            double destX = W * Math.Max(0.02, Math.Min(0.98, anchorNormX));
            double destY = H * Math.Max(0.02, Math.Min(0.98, anchorNormY));
            double crownW = Math.Max(28.0, targetCrownWBuf);
            double crownH = Math.Max(12.0, targetCrownHBuf);

            // Reset TripleGate session if a new ClickSec begins
            if (gate.ClickSec < 0.0 && _tripleGate.IsInitialized)
            {
                _tripleGate.Reset();
                _tripleGateClickSession = -999.0;
            }
            else if (gate.ClickSec >= 0.0 && Math.Abs(gate.ClickSec - _tripleGateClickSession) > 0.0001)
            {
                _tripleGate.Reset();
                _tripleGateClickSession = gate.ClickSec;
            }

            // Clear emission buffer (and dark obsidian shard/gate occlusion alpha mask only if written!)
            Array.Clear(_light, 0, _light.Length);
            if (_hasShardAlpha && _shardAlpha != null)
            {
                Array.Clear(_shardAlpha, 0, _shardAlpha.Length);
                _hasShardAlpha = false;
            }

            double darkVeilAlpha;
            if (phase == BtthStagePhase.Docked)
            {
                darkVeilAlpha = 0.0;
                CompositeAndCommit(darkVeilAlpha, targetBitmap);
                sw.Stop();
                LastFrameMs = sw.Elapsed.TotalMilliseconds;
                stats.TotalMs = LastFrameMs;
                LastTiming = stats;
                return;
            }

            if (q == 3)
            {
                // L3 Reduced Motion / Reduced Flash: zero particles, zero flashes, zero recoil;
                // Wait holds static lotus until left-click, then steps calmly across 3 static gate phases & smooth fade handoff!
                double vLocal = (gate.ClickSec >= 0.0) ? Math.Max(0.0, t - gate.ClickSec) : 0.0;
                darkVeilAlpha = 0.28 * S(0.0, 0.45, t) * (1.0 - S(4.90, BtthEntranceGate.DescentSec, vLocal));
                double lotusA = S(0.25, 1.10, t) * (1.0 - S(2.40, 3.20, vLocal));
                if (lotusA > 0.01)
                {
                    Plane(BtthPolarArt.Gold, W * 0.50, H * 0.47, H * 0.25, 0.12, 0.0, 0.0, 0.0, lotusA, true);
                    Plane(BtthPolarArt.Ice, W * 0.50, H * 0.47, H * 0.155, 0.37, 0.0, 0.0, 0.0, lotusA, true);
                    Plane(BtthPolarArt.Seal, W * 0.50, H * 0.47, H * 0.072, 0.0, 0.0, 0.0, 0.0, lotusA, true);
                }
                if (gate.ClickSec >= 0.0)
                {
                    // Calm static 3-seal phase crossfades (no flashes or camera shake!)
                    double sigilA = S(0.40, 1.30, vLocal) * (1.0 - S(5.05, BtthEntranceGate.HandoffStartVSec, vLocal));
                    if (sigilA > 0.01)
                    {
                        double rSig = (vLocal < BtthTripleGateFx.Gate1VSec) ? (H * 0.30) : ((vLocal < BtthTripleGateFx.Gate2VSec) ? (H * 0.24) : ((vLocal < BtthTripleGateFx.Gate3VSec) ? (H * 0.18) : (H * 0.13)));
                        Plane(BtthPolarArt.Sigil, W * 0.50, H * 0.47, rSig, 0.0, 0.22, 0.0, 0.0, sigilA, false);
                    }
                    if (vLocal > 4.90)
                    {
                        Glow(destX, destY, crownW * 0.55, crownH * 0.35, 0xFF9E49, 0.36 * S(4.90, BtthEntranceGate.HandoffStartVSec, vLocal) * (1.0 - S(BtthEntranceGate.HandoffStartVSec, BtthEntranceGate.DescentSec, vLocal)));
                    }
                }
                CompositeAndCommit(darkVeilAlpha, targetBitmap);
                sw.Stop();
                LastFrameMs = sw.Elapsed.TotalMilliseconds;
                stats.TotalMs = LastFrameMs;
                LastTiming = stats;
                return;
            }

            // Continuous Wait elapsed time (locks cleanly at ClickSec when user triggers Act 2 -> zero rotational snap!)
            double waitElapsed = Math.Max(0.0, ((gate.ClickSec < 0.0) ? t : gate.ClickSec) - BtthEntranceGate.ArrivalSec);
            double waitDecay = (gate.ClickSec < 0.0) ? 1.0 : (1.0 - S(0.0, 0.42, t - gate.ClickSec));
            double drift = Math.Sin((waitElapsed % (TAU / 1.75)) * 1.75) * waitDecay;
            double vSec = (gate.ClickSec >= 0.0) ? Math.Max(0.0, t - gate.ClickSec) : 0.0;

            // Smooth rotational accumulator (C1 continuous from Act 1 end -> infinite Wait spin -> Transform boost!)
            double waitSpin = (waitElapsed > 0.0) ? (waitElapsed - 0.34 * (1.0 - Math.Exp(-waitElapsed / 0.34))) : 0.0;

            double clickRecoil = (gate.ClickSec >= 0.0 && q <= 1)
                ? (G(vSec - 0.26, 0.11) * Math.Sin((vSec - 0.26) * 58.0) * 0.72
                   + G(vSec - 1.84, 0.14) * Math.Sin((vSec - 1.84) * 69.0) * (q == 0 ? 1.0 : 0.35))
                : 0.0;

            darkVeilAlpha = (gate.ClickSec < 0.0)
                ? (0.90 * S(0.0, 0.34, t))
                : (0.90 * S(0.0, 0.34, t) * (1.0 - S(4.65, BtthEntranceGate.HandoffStartVSec - 0.05, vSec)));

            // ===== Wait State: Live Counter-Rotating Fire Lotus + Periodic Gather-and-Release Shockwaves + Void-Glass Shatter! =====
            if (phase == BtthStagePhase.Wait)
            {
                RenderWaitRotatingShockwaveScene(waitElapsed, waitSpin, t, drift, q, ref stats);
                double tCommit0 = sw.Elapsed.TotalMilliseconds;
                CompositeAndCommit(darkVeilAlpha, targetBitmap);
                stats.CommitMs = sw.Elapsed.TotalMilliseconds - tCommit0;
                sw.Stop();
                LastFrameMs = sw.Elapsed.TotalMilliseconds;
                stats.PlaneMs = _accumPlaneMs;
                stats.WaveMs = _accumWaveMs;
                stats.ShatterMs = _accumShatterMs;
                stats.TotalMs = LastFrameMs;
                stats.ActiveParticles = LastActiveParticleCount;
                LastTiming = stats;
                if (allowAutoDowngrade) EvaluateFrameBudgetAndDowngrade(LastFrameMs);
                return;
            }

            // ===== Enter (0..3.20s), Transform (v=0..2.82s), and Triple Seal Gates + Homing (v=2.82..6.40s) =====
            RenderActiveStageScene(tau, t, vSec, waitElapsed, waitSpin, drift, clickRecoil, destX, destY, crownW, crownH, q, ref stats);

            // Stage-end complementary crossfade (1-h) during final 100ms (v = 6.30..6.40s) so Dock takes over with single core!
            double dockXfade = gate.GetDockCrossfadeWeight(t);
            if (dockXfade > 0.001)
            {
                int keepQ8 = (int)Math.Round((1.0 - dockXfade) * 256.0);
                for (int i = 0; i < _light.Length; i++)
                {
                    if (_light[i] != 0) _light[i] = ScaleRgb(_light[i], keepQ8);
                }
                if (_hasShardAlpha && _shardAlpha != null)
                {
                    for (int i = 0; i < _shardAlpha.Length; i++)
                    {
                        if (_shardAlpha[i] != 0) _shardAlpha[i] = (byte)((_shardAlpha[i] * keepQ8) >> 8);
                    }
                }
                darkVeilAlpha *= (1.0 - dockXfade);
            }

            double tc0 = sw.Elapsed.TotalMilliseconds;
            CompositeAndCommit(darkVeilAlpha, targetBitmap);
            stats.CommitMs = sw.Elapsed.TotalMilliseconds - tc0;
            sw.Stop();
            LastFrameMs = sw.Elapsed.TotalMilliseconds;
            stats.PlaneMs = _accumPlaneMs;
            stats.WaveMs = _accumWaveMs;
            stats.ShatterMs = _accumShatterMs;
            stats.TotalMs = LastFrameMs;
            stats.ActiveParticles = LastActiveParticleCount;
            LastTiming = stats;

            if (allowAutoDowngrade)
            {
                EvaluateFrameBudgetAndDowngrade(LastFrameMs);
            }
        }

        private void RenderWaitRotatingShockwaveScene(double waitElapsed, double waitSpin, double liveT, double drift, int q, ref BtthFrameTimingStats stats)
        {
            // Exact C1-continuous base coordinates matching tau = 1.05 at end of Enter!
            double x = W * (0.522 + 0.007 * drift);
            double y = H * (0.451 + 0.009 * drift);
            double baseR = H * 0.305 * (1.0 + 0.022 * drift);
            double roll = -0.05 + 0.018 * Math.Sin(waitElapsed * 1.15);
            double tilt = 0.03 * Math.Sin(waitElapsed * 0.92);

            // Periodic 2.80s Gather-and-Release Shockwave cycle (first pulse begins building at waitElapsed = 0.45s)
            double gatherScale = 0.0;
            double gatherGlow = 0.0;
            double gatherProg = 0.0;
            double waveProg = -1.0;
            double reboundScale = 0.0;
            double pulseFlash = 0.0;
            double cycleTime = waitElapsed - 0.45;
            if (cycleTime >= 0.0)
            {
                double u = (cycleTime % WaitShockwavePeriodSec) / WaitShockwavePeriodSec;
                if (u < 0.22)
                {
                    // Tension gather: compress inward smoothly & charge core
                    gatherProg = u / 0.22;
                    double gCurve = Math.Sin(Math.PI * gatherProg);
                    gatherScale = -0.068 * gCurve;
                    gatherGlow = 0.42 * gatherProg * gatherProg;
                }
                else if (u < 0.78)
                {
                    // Explosive shockwave release + snappy elastic petal bloom!
                    waveProg = (u - 0.22) / 0.56;
                    reboundScale = 0.064 * Math.Exp(-waveProg * 5.2) * Math.Cos(waveProg * 9.5);
                    pulseFlash = G(waveProg - 0.04, 0.085) * 0.68;
                }
            }

            double r = baseR * (1.0 + gatherScale + reboundScale);
            // Crisp damped screen micro-quake on every Wait shockwave blast (enhances spacetime fracture punch!)
            if (waveProg >= 0.0 && waveProg < 0.34 && q <= 1)
            {
                double qAmp = (q == 0 ? 7.8 : 4.2) * (H / 648.0) * Math.Exp(-waveProg * 11.5);
                x += qAmp * Math.Sin(waveProg * 115.0);
                y += qAmp * 0.86 * Math.Cos(waveProg * 96.0);
            }
            double angleBase = 0.025 * drift + 0.05 + 0.18 * Math.Sin(1.05 * 1.5) + 0.32 * S(0.8, 2.1, 1.05);
            double spinOuter = waitSpin * 0.58;
            double spinMid = waitSpin * 0.84;
            double spinInner = -waitSpin * 1.08;
            double spinSeal = waitSpin * 0.46;

            // Deep heterofire atmospheric halo behind rotating Fire Lotus
            if (q < 2)
            {
                double haloBoost = 1.0 + 0.32 * gatherGlow + 0.45 * pulseFlash;
                Glow(x, y, Math.Min(W, r * 2.25), Math.Min(H, r * 1.48), 0x22488E, 0.54 * haloBoost);
                Glow(x, y, Math.Min(W, r * 1.55), Math.Min(H, r * 1.15), 0x7A2E5E, 0.30 * haloBoost);
                Glow(x, y, W * 0.64, Math.Max(1.0, H * 0.026), 0x3CE8D6, 0.44 * haloBoost);

                // Counter-rotating heterofire mist planes (Blue + subtle Fire corona)
                Plane(BtthPolarArt.Blue, x, y, r * (1.92 + 0.10 * Math.Sin(liveT * 3.4)), 0.46 * 1.05 + waitSpin * 0.42, tilt, roll, -r * 0.04, 0.84, false);
                Plane(BtthPolarArt.Blue, x, y, r * 1.54, -1.05 * 0.62 - waitSpin * 0.56, tilt, roll, 0.0, 0.62, false);
                if (q == 0)
                {
                    Plane(BtthPolarArt.Fire, x, y, r * (1.28 + 0.08 * gatherGlow + 0.14 * pulseFlash), -waitSpin * 0.72, tilt, roll, -r * 0.02, 0.34 + 0.32 * gatherGlow + 0.42 * pulseFlash, false);
                }
            }

            // Counter-rotating multi-layered 3D Fire Lotus petals
            Plane(BtthPolarArt.Rose, x, y, r, angleBase + spinOuter, tilt, roll, 0.0, 1.0, true);
            Plane(BtthPolarArt.Gold, x, y, r * 0.69, angleBase + 0.2618 + 0.049 * Math.Sin(3.0 * 1.05) + spinMid, tilt, roll, 0.029 * r, 0.96, true);
            Plane(BtthPolarArt.Ice, x, y, r * 0.38, 0.615 - 0.29 * 1.05 + spinInner, tilt, roll, 0.058 * r, 0.56 + 0.24 * gatherGlow + 0.22 * pulseFlash, true);
            if (q == 0)
            {
                Plane(BtthPolarArt.Ice, x, y, r * 0.31, 0.867 - 0.29 * 1.05 + spinInner * 1.15, tilt, roll, 0.072 * r, 0.38 + 0.24 * gatherGlow, true);
            }
            Plane(BtthPolarArt.Seal, x, y, r * (0.195 + 0.02 * gatherGlow), 0.22 * 1.05 + spinSeal, tilt, roll, 0.092 * r, 0.72 + 0.28 * gatherGlow + 0.25 * pulseFlash, true);

            // Inward gathering heterofire filaments during pre-blast tension
            if (gatherGlow > 0.02 && q <= 1)
            {
                int gatherCount = (q == 0) ? 44 : 26;
                RenderGatherStreaks(x, y, r * 1.45, gatherProg, 0.45 + 0.55 * gatherGlow, liveT, gatherCount);
            }

            // Expanding dual ice-blue & molten-gold silk-flame shockwave rings + burst sparks!
            if (waveProg >= 0.0)
            {
                double pe = 1.0 - Math.Pow(1.0 - waveProg, 2.25);
                double fade = Math.Pow(1.0 - waveProg, 1.32) * S(0.0, 0.06, waveProg);
                double outerRad = r * (0.72 + 1.96 * pe);
                double band = H * (0.015 + 0.022 * (1.0 - waveProg * 0.55));
                RenderShockwaveRing(x, y, outerRad, outerRad * 0.94, band, fade * 0.96, liveT, 0x10D8FF, 0xFF2A18, 0.12 + waveProg * 0.35);

                if (waveProg < 0.88)
                {
                    double p2 = Math.Min(1.0, waveProg * 1.14);
                    double pe2 = 1.0 - Math.Pow(1.0 - p2, 1.95);
                    double fade2 = Math.Pow(1.0 - p2, 1.55) * S(0.0, 0.08, p2);
                    double innerRad = r * (0.58 + 1.48 * pe2);
                    RenderShockwaveRing(x, y, innerRad, innerRad * 0.94, band * 0.68, fade2 * 0.82, -liveT * 1.25, 0xFF421A, 0x00C6FF, 0.0);
                }

                int burstSparks = 96;
                RenderShockwaveBurstSparks(x, y, r, waveProg, fade, liveT, burstSparks, q);
            }

            // Controlled deep-contrast warm-gold core (NEVER bleaches out sculpted outer petal details!)
            double rad = Math.Min(0.40 * H, r);
            double corePulse = 0.28 + 0.16 * Math.Pow(Math.Cos(liveT * 2.4), 2.0) + 0.36 * gatherGlow + 0.42 * pulseFlash;
            Glow(x, y, rad * 0.76, rad * 0.54, 0xFF7B22, Math.Min(0.88, corePulse));
            Glow(x, y, rad * 0.34, rad * 0.34, 0xFFCA6E, 0.56 + 0.30 * gatherGlow + 0.30 * pulseFlash);
            Glow(x, y, rad * 1.80, 2.0, 0x48C2FF, 0.36 + 0.42 * pulseFlash);
            Glow(x, y, rad * (0.12 + 0.04 * pulseFlash), rad * (0.12 + 0.04 * pulseFlash), 0xFFF7E2, 0.96 + 0.32 * pulseFlash);
            if (pulseFlash > 0.02)
            {
                Glow(x, y, H * 0.56, H * 0.42, 0x38A6FF, pulseFlash * 0.28);
                Glow(x, y, H * 0.88, H * 0.026, 0xFFDC8C, pulseFlash * 0.52);
            }

            // Ambient rising Cyan-Blue & Crimson-Red heterofire embers around rotating Fire Lotus
            int ambientDust = (q == 0) ? 136 : ((q == 1) ? 84 : 44);
            RenderDust(liveT, x, y, r * 1.48, 0.78 + 0.20 * gatherGlow, true, ambientDust, H * 0.13, q);

            // Cinematic spatial void-glass shatter after every shockwave blast:
            // Full 360-deg fracture crack web -> 28 tumbling obsidian shards engulfed in pale-gold flames -> burn-dissolve into golden dust!
            double blastClock = waitElapsed - 0.45 - 0.22 * WaitShockwavePeriodSec;
            if (blastClock >= 0.0 && _shardAlpha != null)
            {
                Stopwatch sSw = Stopwatch.StartNew();
                int blastCycle = (int)Math.Floor(blastClock / WaitShockwavePeriodSec);
                double blastElapsed = blastClock - blastCycle * WaitShockwavePeriodSec;
                int shatterDust;
                if (_voidShatter.RenderWaitVoidShatter(_light, _shardAlpha, W, H, x, y, r, blastCycle, blastElapsed, liveT, out shatterDust))
                {
                    _hasShardAlpha = true;
                    stats.ActiveShards = BtthVoidShatterFx.ShardCount;
                }
                LastActiveParticleCount += shatterDust;
                _accumShatterMs += sSw.Elapsed.TotalMilliseconds;
            }
        }

        private void EvalPreGateKinematics(
            double vSec, double waitSpin, double drift, double recoil,
            out double x, out double y, out double r, out double angle, out double tilt, out double roll)
        {
            double tau = (vSec <= BtthTripleGateFx.EntryVSec)
                ? (1.05 + 3.45 * vSec / 4.00)
                : 3.48225;
            double cut = S(2.23, 2.54, tau);
            double pull = 1.0 - Math.Pow(1.0 - S(0.27, 0.97, tau), 2.0);
            double inward = S(1.05, 1.97, tau);

            double clickCharge = (vSec > 0.0 && vSec < 0.28) ? Math.Sin(Math.PI * Math.Min(1.0, vSec / 0.24)) : 0.0;
            double clickRebound = (vSec >= 0.22 && vSec < 1.10)
                ? (0.095 * Math.Exp(-(vSec - 0.22) * 5.2) * Math.Cos((vSec - 0.22) * 14.0))
                : 0.0;

            x = W * (0.477 + 0.045 * pull - 0.038 * inward - 0.087 * cut + 0.093 * S(2.61, 3.44, tau));
            y = H * (0.518 - 0.067 * pull + 0.046 * inward - 0.295 * cut + 0.112 * S(2.59, 3.45, tau));
            r = H * (1.24 - 0.935 * pull + 0.404 * inward - 0.192 * cut - 0.115 * S(2.55, 3.35, tau));
            x += W * (0.009 * drift + 0.0052 * recoil);
            y += H * (0.011 * drift - 0.0036 * recoil);
            r *= (1.0 + 0.024 * drift - 0.092 * clickCharge + clickRebound);

            double clickSpinBoost = (vSec > 0.0) ? (1.55 * S(0.18, 1.35, vSec) + 0.85 * S(1.35, 3.40, vSec)) : 0.0;
            double spinOuter = waitSpin * 0.58 + clickSpinBoost * 0.72;
            angle = 0.025 * drift + 0.05 + 0.18 * Math.Sin(tau * 1.5) + 0.32 * S(0.8, 2.1, tau) + spinOuter;
            tilt = 0.19 * (1.0 - pull) + 0.045 * inward + 1.188 * cut - 0.041 * S(2.54, 3.45, tau);
            roll = -0.05 + 0.07 * inward - 0.32 * cut + 0.081 * S(2.55, 3.45, tau);
        }

        private void RenderActiveStageScene(
            double tau, double liveT, double vSec, double waitElapsedAtClick, double waitSpin, double drift, double recoil,
            double destX, double destY, double targetCrownW, double targetCrownH, int q, ref BtthFrameTimingStats stats)
        {
            if (tau < 0.27)
            {
                double w = S(0.085, 0.27, tau);
                Glow(W * 0.48, H * 0.51, H * (0.057 + 0.23 * w), H * 0.12, 0xF05218, 0.45 * w);
                Glow(W * 0.48, H * 0.51, H * 0.32 * w, 2.0, 0xFFB564, w);
                Glow(W * 0.48, H * 0.51, 7.0, 7.0, 0xFFF7BD, w * 1.4);
                LastActiveParticleCount += 48;
                return;
            }

            // ===== CINEMA ACT 2B (v = 2.82..5.80s): 3 High-Res Horizontal Celestial Arrays + Side-Profile Fire Lotus + Golden Spear-Beam! =====
            if (vSec > BtthTripleGateFx.EntryVSec)
            {
                if (!_tripleGate.IsInitialized)
                {
                    double x0, y0, r0, ang0, tilt0, roll0;
                    double xm, ym, rm, angm, tiltm, rollm;
                    EvalPreGateKinematics(BtthTripleGateFx.EntryVSec, waitSpin, 0.0, 0.0, out x0, out y0, out r0, out ang0, out tilt0, out roll0);
                    EvalPreGateKinematics(BtthTripleGateFx.EntryVSec - 0.002, waitSpin, 0.0, 0.0, out xm, out ym, out rm, out angm, out tiltm, out rollm);
                    double vx0 = (x0 - xm) / 0.002;
                    double vy0 = (y0 - ym) / 0.002;
                    _tripleGate.InitializeFromEntry(W, H, x0, y0, vx0, vy0, r0, ang0, tilt0, roll0, destX, destY, targetCrownW, targetCrownH);
                }

                _tripleGate.UpdateLiveTarget(vSec, destX, destY, targetCrownW, targetCrownH);
                _tripleGate.AdvanceGateCrossings(vSec);
                BtthLotusPose pose = _tripleGate.SamplePose(vSec);
                LastPose = pose;

                double camOx, camOy;
                _tripleGate.GetCameraShake(vSec, q, out camOx, out camOy);

                // 1) REAR HALVES of all 3 high-res 768x768 horizontal celestial mandala arrays (BEHIND lotus & golden spear-beam!)
                RenderCelestialArrayHalfPass(vSec, liveT, camOx, camOy, q, -1);

                // 2) REAR PASS of 6 3D helical spiraling golden & cyan flame ribbons coiling behind the descending axis!
                _tripleGate.RenderHelicalFlameRibbons(_light, W, H, vSec, liveT, pose, camOx, camOy, q, false);

                // 3) BLAZING GOLDEN-WHITE AXIAL FLAME PILLAR / SPEAR-BEAM punching straight down through all 3 celestial arrays!
                _tripleGate.RenderBlazingFlamePillar(_light, W, H, vSec, liveT, pose, camOx, camOy, q);

                // 4) THE HERO: HIGH-RESOLUTION VOLUMETRIC SIDE-PROFILE FIRE LOTUS (exact side perspective -> 1:1 Dock handoff!)
                double cxL = pose.CalyxX + camOx;
                double cyL = pose.CalyxY + camOy;
                double sideAlpha = S(BtthTripleGateFx.EntryVSec, BtthTripleGateFx.EntryVSec + 0.20, vSec);
                double entryFlash = 1.0 - S(BtthTripleGateFx.EntryVSec, BtthTripleGateFx.EntryVSec + 0.30, vSec);
                if (entryFlash > 0.01)
                {
                    Glow(cxL, cyL, pose.CrownW * 0.95, pose.CrownH * 0.72, 0xFFDC82, entryFlash * 0.85);
                    Glow(cxL, cyL, pose.CrownW * 0.45, pose.CrownH * 0.40, 0xFFF9E4, entryFlash * 0.96);
                }
                if (sideAlpha > 0.01)
                {
                    if (q < 2)
                    {
                        // Soft cyan-left / molten-gold-center / crimson-right volumetric fire aura hugging the side-profile lotus
                        Glow(cxL - pose.CrownW * 0.28, cyL - pose.CrownH * 0.36, pose.CrownW * 0.48, pose.CrownH * 0.55, 0x24C8FF, 0.34 * sideAlpha);
                        Glow(cxL + pose.CrownW * 0.28, cyL - pose.CrownH * 0.36, pose.CrownW * 0.48, pose.CrownH * 0.55, 0xFF5624, 0.34 * sideAlpha);
                        Glow(cxL, cyL - pose.CrownH * 0.18, pose.CrownW * 0.58, pose.CrownH * 0.46, 0xFFA238, 0.52 * sideAlpha);
                    }
                    if (_tripleGate.StampSideProfileFireLotus(_light, _shardAlpha, W, H, pose, camOx, camOy, sideAlpha, liveT))
                    {
                        _hasShardAlpha = true;
                    }
                    Glow(cxL, cyL, pose.CrownW * 0.32, pose.CrownH * 0.22, 0xFFE292, 0.48 * sideAlpha);
                }

                // 5) FRONT PASS of 6 3D helical spiraling golden & cyan flame ribbons sweeping IN FRONT OF lotus & pillar!
                LastActiveParticleCount += _tripleGate.RenderHelicalFlameRibbons(_light, W, H, vSec, liveT, pose, camOx, camOy, q, true);

                // 6) FRONT HALVES of all 3 high-res 768x768 horizontal celestial mandala arrays (SWEEPING IN FRONT OF lotus & pillar -> true 3D piercing!)
                RenderCelestialArrayHalfPass(vSec, liveT, camOx, camOy, q, +1);

                // 7) 3D tilted horizontal perspective shockwaves erupting radially in each pierced array's plane + arc sparks!
                Stopwatch wSw = Stopwatch.StartNew();
                LastActiveParticleCount += _tripleGate.RenderGateWavefronts(_light, W, H, vSec, liveT, camOx, camOy, q);
                _accumWaveMs += wSw.Elapsed.TotalMilliseconds;

                // 8) Rising molten-gold & cyan ambient embers around the descending side-profile Fire Lotus
                double dustFade = 1.0 - S(BtthTripleGateFx.ArriveVSec - 0.28, BtthTripleGateFx.ArriveVSec, vSec);
                if (dustFade > 0.02)
                {
                    int dustN = (q == 0) ? 160 : ((q == 1) ? 96 : 44);
                    RenderDust(liveT, cxL, cyL - pose.CrownH * 0.35, Math.Min(0.42 * H, pose.CrownW * 0.95), dustFade * 0.72, false, dustN, 0.11 * H, q);
                }
                return;
            }

            // ===== ORIGINAL ACT 1 (Enter 0..3.20s) & ACT 2A (v = 0..2.82s: Click Burst, Shard Detonation & Exquisite Double-Disc Sigil!) =====
            double cut = S(2.23, 2.54, tau);
            double pull = 1.0 - Math.Pow(1.0 - S(0.27, 0.97, tau), 2.0);
            double inward = S(1.05, 1.97, tau);

            // Click-to-advance implosion charge (v=0..0.24s) followed by explosive shockwave expansion (v=0.24..1.05s)
            double clickCharge = (vSec > 0.0 && vSec < 0.28) ? Math.Sin(Math.PI * Math.Min(1.0, vSec / 0.24)) : 0.0;
            double clickRebound = (vSec >= 0.22 && vSec < 1.10)
                ? (0.095 * Math.Exp(-(vSec - 0.22) * 5.2) * Math.Cos((vSec - 0.22) * 14.0))
                : 0.0;

            double x = W * (0.477 + 0.045 * pull - 0.038 * inward - 0.087 * cut + 0.093 * S(2.61, 3.44, tau));
            double y = H * (0.518 - 0.067 * pull + 0.046 * inward - 0.295 * cut + 0.112 * S(2.59, 3.45, tau));
            double r = H * (1.24 - 0.935 * pull + 0.404 * inward - 0.192 * cut - 0.115 * S(2.55, 3.35, tau));
            x += W * (0.009 * drift + 0.0052 * recoil);
            y += H * (0.011 * drift - 0.0036 * recoil);
            r *= (1.0 + 0.024 * drift - 0.092 * clickCharge + clickRebound);

            // C1 continuous rotation across Enter -> Wait -> Transform!
            double clickSpinBoost = (vSec > 0.0) ? (1.55 * S(0.18, 1.35, vSec) + 0.85 * S(1.35, 3.40, vSec)) : 0.0;
            double spinOuter = waitSpin * 0.58 + clickSpinBoost * 0.72;
            double spinMid = waitSpin * 0.84 + clickSpinBoost * 0.95;
            double spinInner = -waitSpin * 1.08 - clickSpinBoost * 1.15;
            double spinSeal = waitSpin * 0.46 + clickSpinBoost * 0.65;

            double angle = 0.025 * drift + 0.05 + 0.18 * Math.Sin(tau * 1.5) + 0.32 * S(0.8, 2.1, tau) + spinOuter;
            double tilt = 0.19 * (1.0 - pull) + 0.045 * inward + 1.188 * cut - 0.041 * S(2.54, 3.45, tau);
            double roll = -0.05 + 0.07 * inward - 0.32 * cut + 0.081 * S(2.55, 3.45, tau);

            LastPose = new BtthLotusPose
            {
                CalyxX = x, CalyxY = y, CenterX = x, CenterY = y,
                Radius = r, CrownW = r * 2.0, CrownH = r * 2.0,
                Angle = angle, Tilt = tilt, Roll = roll, SideViewBlend = 0.0
            };

            double energy = (0.19 + 0.81 * S(0.27, 0.42, tau)) * (1.0 - 0.56 * G(tau - 2.34, 0.093));
            double front = S(1.06, 1.67, tau);
            double ring = S(1.62, 2.18, tau) * (1.0 - S(3.38, 3.90, tau));
            double flare = G(tau - 0.332, 0.066) + ((vSec > 0.0) ? 0.78 * G(vSec - 0.25, 0.075) : 0.0);
            double bolt = (q == 0) ? G(tau - 2.64, 0.105) : ((q == 1) ? 0.25 * G(tau - 2.64, 0.105) : 0.0);
            double near = S(2.53, 2.96, tau) * (1.0 - S(3.26, 3.66, tau));
            double bloom = S(2.33, 2.73, tau) * (1.0 - S(3.20, 3.60, tau));
            double end = 1.0 - S(3.49, 4.42, tau);

            if (q < 2)
            {
                Glow(x, y, Math.Min(W, r * 2.15), Math.Min(H, r * 1.38), (front < 0.5) ? 0x243F9A : 0x823511, 0.58 * end);
                Glow(x, y, W * 0.62, Math.Max(1.0, H * 0.028), 0x344ACA, 0.58 * end * (1.0 - cut));
                Plane(BtthPolarArt.Blue, x, y, r * (1.96 + 0.11 * Math.Sin(11.0 * tau)), 0.46 * tau + waitSpin * 0.42, tilt, roll, -r * 0.04, energy * (1.0 - 0.76 * front) * end, false);
                Plane(BtthPolarArt.Blue, x, y, r * 1.56, -tau * 0.62 - waitSpin * 0.56, tilt, roll, 0.0, 0.62 * energy * end, false);
            }

            double gateEnergy = ring * energy;
            Plane(BtthPolarArt.Sigil, x, y, r * (1.04 + 0.42 * S(1.77, 2.41, tau)), -0.23 * tau - clickSpinBoost * 0.28, tilt, roll, -0.042 * r, gateEnergy, false);
            if (q == 0)
            {
                Plane(BtthPolarArt.Fire, x, y, r * 1.47, -0.43 * tau - clickSpinBoost * 0.36, tilt, roll, 0.0, gateEnergy * 0.85, false);
            }

            double solid = energy * (1.0 - 0.90 * cut);
            Plane((front < 0.48) ? BtthPolarArt.Rose : BtthPolarArt.Gold, x, y, r, angle, tilt, roll, 0.0, solid, true);
            Plane(BtthPolarArt.Gold, x, y, r * (0.69 + 0.147 * front), angle + 0.2618 + 0.049 * Math.Sin(3.0 * tau) + (spinMid - spinOuter), tilt, roll, 0.029 * r, solid * 0.94, true);
            Plane(BtthPolarArt.Ice, x, y, r * (0.36 + 0.239 * front), 0.615 - 0.29 * tau + spinInner, tilt, roll, 0.058 * r, solid * (0.31 + 0.69 * front), true);
            if (q == 0)
            {
                Plane(BtthPolarArt.Ice, x, y, r * (0.31 + 0.16 * front), 0.867 - 0.29 * tau + spinInner * 1.15, tilt, roll, 0.074 * r, solid * front * 0.65, true);
            }
            if (tau > 1.05)
            {
                Plane(BtthPolarArt.Seal, x, y, r * (0.181 + 0.080 * front), 0.22 * tau + spinSeal, tilt, roll, 0.093 * r, energy * front, true);
            }
            if (tau > 3.38)
            {
                Plane(BtthPolarArt.Sigil, x, y, r * 1.19, -0.23 * tau, tilt, roll, 0.0, S(3.38, 3.65, tau) * (1.0 - S(4.19, 4.46, tau)), false);
            }

            if (cut > 0.0)
            {
                Plane(BtthPolarArt.Lower, x, y, r * 0.865, 0.35 * tau, tilt, roll, 0.143 * r, gateEnergy * 0.87, false);
                RenderAxialBeam(x, y, H * (0.07 + 0.51 * S(2.40, 2.95, tau)), roll, bloom, liveT, q);
                double dz = H * (0.142 + 0.196 * S(2.63, 3.08, tau));
                Plane(BtthPolarArt.Lower, x, y, r * (0.32 + 0.505 * S(2.53, 2.94, tau)), -0.345 * tau, tilt - 0.035, roll, dz, near, false);
                if (q == 0)
                {
                    Plane(BtthPolarArt.Sigil, x, y, r * 0.84, 0.22 * tau, tilt, roll, dz, near * 0.58, false);
                }
                Glow(x - dz * Math.Sin(roll) * Math.Sin(tilt), y + dz * Math.Cos(roll) * Math.Sin(tilt), 0.087 * H, 0.042 * H, 0xFFBA35, 0.92 * near);
            }

            // Arrival ignition shockwave (tau=0.33..0.88) for dramatic Act 1 impact!
            if (tau >= 0.33 && tau <= 0.88 && q <= 1)
            {
                double ap = (tau - 0.33) / 0.55;
                double ape = 1.0 - Math.Pow(1.0 - ap, 2.2);
                double afade = Math.Pow(1.0 - ap, 1.45) * S(0.0, 0.08, ap);
                double arad = H * (0.16 + 0.58 * ape);
                RenderShockwaveRing(x, y, arad, arad * 0.90, H * 0.022, afade * 0.86, liveT, 0xFFE89E, 0x3CE8D6, 0.15 + ap * 0.5);
            }

            // Click-to-advance implosion streaks + massive triple-wave eruption shockwave!
            if (vSec > 0.0 && vSec < 0.25 && q <= 1)
            {
                RenderGatherStreaks(x, y, r * 1.65, vSec / 0.24, 0.95, liveT, (q == 0) ? 68 : 36);
            }
            if (vSec >= 0.22 && vSec <= 1.15)
            {
                double cp = (vSec - 0.22) / 0.93;
                double cpe = 1.0 - Math.Pow(1.0 - cp, 2.35);
                double cfade = Math.Pow(1.0 - cp, 1.25) * S(0.0, 0.05, cp);
                double outerRad = r * (0.52 + 2.80 * cpe);
                double band = H * (0.020 + 0.028 * (1.0 - cp * 0.5));
                RenderShockwaveRing(x, y, outerRad, outerRad * 0.92, band, cfade * 1.06, liveT * 1.3, 0x10D8FF, 0xFF2A18, 0.08 + cp * 0.45);
                if (cp < 0.85)
                {
                    double cp2 = Math.Min(1.0, cp * 1.18);
                    double cpe2 = 1.0 - Math.Pow(1.0 - cp2, 2.0);
                    double cfade2 = Math.Pow(1.0 - cp2, 1.45) * S(0.0, 0.07, cp2);
                    RenderShockwaveRing(x, y, r * (0.38 + 2.05 * cpe2), r * (0.38 + 2.05 * cpe2) * 0.92, band * 0.74, cfade2 * 0.96, -liveT * 1.5, 0xFF3A18, 0x00C8FF, 0.0);
                }
                RenderShockwaveBurstSparks(x, y, r, cp, cfade, liveT, 152, q);
            }

            double rad = Math.Min(0.40 * H, r);
            if (q < 2)
            {
                Glow(x, y, rad * 0.99, rad * 0.61, 0xFF8241, (0.36 + 0.34 * Math.Pow(Math.Cos(tau * 5.0), 2.0) + 0.45 * clickCharge) * energy * end);
                Glow(x, y, rad * 0.44, rad * 0.44, 0xFFCD8D, (0.68 * (1.0 - 0.71 * front) + 0.42 * clickCharge) * end);
                Glow(x, y, rad * 1.70, 2.0, 0xFFBC81, 0.46 * (1.0 - cut) * end);
            }
            Glow(x, y, rad * 0.14, rad * 0.14, 0xFFF3DD, (0.99 + 0.35 * clickCharge) * energy);

            if (q < 2)
            {
                double fz = flare + 0.58 * bolt;
                if (fz > 0.005)
                {
                    Glow(x, y, H * 0.88, H * 0.66, 0xFFBA61, fz * 0.92);
                    Glow(x, y, H * 0.42, H * 0.27, 0xFFF4F0, fz * 1.05);
                    Glow(x, y, H * 1.24, H * 0.042, 0xFFDEB2, fz * 0.88);
                }
            }

            int dustCount = (q == 0) ? 1080 : ((q == 1) ? 680 : 320);
            RenderDust(liveT, x, y, Math.Min(0.48 * H, r * 1.47), end * energy, front < 0.54, dustCount, 0.143 * H, q);

            if (vSec > 0.0 && vSec <= 1.24 && _shardAlpha != null)
            {
                // Click-to-advance simultaneous shard detonation: surviving Wait shards shudder, then shatter into swirling golden dust!
                double blastClockAtClick = waitElapsedAtClick - 0.45 - 0.22 * WaitShockwavePeriodSec;
                if (blastClockAtClick >= 0.0)
                {
                    int clickCycle = (int)Math.Floor(blastClockAtClick / WaitShockwavePeriodSec);
                    double blastAtClick = blastClockAtClick - clickCycle * WaitShockwavePeriodSec;
                    int detDust;
                    if (_voidShatter.RenderClickDetonation(_light, _shardAlpha, W, H, x, y, r, clickCycle, blastAtClick, vSec, liveT, out detDust))
                    {
                        _hasShardAlpha = true;
                    }
                    LastActiveParticleCount += detDust;
                }
            }
        }

        /// <summary>
        /// Renders the 1.15s transparent Cataclysmic Landing Shockwave &amp; Full-Screen Earthquake Aftermath
        /// right after the Fire Lotus slams into its Docked calyx seat (v = 5.80s .. 6.95s):
        /// - Heavy multi-axis seismic screen shake decaying cleanly over 0.75s
        /// - 3 colossal full-screen shockwave fronts (Molten-Gold/Crimson blast + Electric Cyan/Violet spacetime ring + Dock rail pressure wave)
        /// - 22 jagged branching spacetime fracture cracks spider-webbing out from touchdown across the desktop
        /// - Supernova touchdown core flash + edge-to-edge horizontal anamorphic flare + 280 supersonic streaking embers!
        /// </summary>
        public void RenderLandingAftermath(
            double aftermathSec, double liveT,
            double anchorNormX, double anchorNormY,
            double targetCrownWBuf, double targetCrownHBuf,
            WriteableBitmap targetBitmap)
        {
            if (_light == null) return;
            Array.Clear(_light, 0, _light.Length);
            if (_hasShardAlpha && _shardAlpha != null)
            {
                Array.Clear(_shardAlpha, 0, _shardAlpha.Length);
                _hasShardAlpha = false;
            }

            int q = QualityTier;
            if (q >= 3 || aftermathSec < 0.0 || aftermathSec > 1.20)
            {
                CompositeAndCommit(0.0, targetBitmap);
                return;
            }

            double hScale = H / 648.0;
            double destX = W * Math.Max(0.02, Math.Min(0.98, anchorNormX));
            double destY = H * Math.Max(0.02, Math.Min(0.98, anchorNormY));
            double crownW = Math.Max(42.0, targetCrownWBuf);

            // 1) Heavy multi-axis damped seismic earthquake camera shake (downward slam + roaring horizontal/vertical tremor!)
            double shakeOx = 0.0, shakeOy = 0.0;
            if (aftermathSec < 0.78)
            {
                double decay = Math.Exp(-aftermathSec * 5.0);
                double amp = (q == 0 ? 22.0 : 12.0) * hScale * decay;
                double slamDrop = (q == 0 ? 14.0 : 8.0) * hScale * Math.Exp(-aftermathSec * 14.0);
                shakeOx = amp * (Math.Sin(aftermathSec * 136.0) * 0.72 + Math.Cos(aftermathSec * 218.0) * 0.34);
                shakeOy = amp * (Math.Cos(aftermathSec * 114.0) * 0.68 + Math.Sin(aftermathSec * 192.0) * 0.32) + slamDrop;
            }

            double ox = destX + shakeOx;
            double oy = destY + shakeOy;
            double diagSpan = Math.Sqrt((double)W * W + (double)H * H);

            // 2) Blinding Touchdown Supernova Core + Full-Width Anamorphic Cyan-Gold Flare + Volumetric Radial Burst Cones (0.00..0.48s)
            double flashEnv = Math.Exp(-aftermathSec * 6.8) * S(0.0, 0.015, aftermathSec + 0.015);
            if (flashEnv > 0.01)
            {
                Glow(ox, oy, H * (0.30 + 0.56 * aftermathSec), H * (0.22 + 0.36 * aftermathSec), 0xFF8A22, flashEnv * 1.18);
                Glow(ox, oy, H * (0.15 + 0.25 * aftermathSec), H * (0.13 + 0.19 * aftermathSec), 0xFFFCE8, flashEnv * 1.48);
                // Edge-to-edge horizontal anamorphic impact flare streaking full-width along the Dock rail!
                Glow(ox, oy, W * (0.60 + 0.78 * Math.Min(1.0, aftermathSec * 5.0)), Math.Max(2.5, H * 0.024 * flashEnv), 0xFFE294, flashEnv * 1.34);
                Glow(ox, oy, W * (0.46 + 0.56 * Math.Min(1.0, aftermathSec * 4.2)), Math.Max(1.8, H * 0.012 * flashEnv), 0x42EAFF, flashEnv * 0.98);
                // Vertical fiery recoil plume kicking high upward out of the lotus seat!
                Glow(ox, oy - H * 0.18 * Math.Min(1.0, aftermathSec * 3.8), crownW * 0.40, H * (0.36 + 0.38 * aftermathSec), 0xFFBA52, flashEnv * 0.85);
            }

            // 3) WAVE 1 — Colossal Primary Molten-Gold -> Blazing Crimson Supersonic Blast Ring sweeping smoothly across ENTIRE monitor (0.00..1.02s)!
            double r1 = 0.0, fade1 = 0.0;
            if (aftermathSec <= 1.02)
            {
                double u1 = aftermathSec / 1.02;
                double e1 = 1.0 - Math.Pow(1.0 - u1, 2.05);
                fade1 = Math.Pow(1.0 - u1, 1.15) * S(0.0, 0.02, u1);
                r1 = crownW * 0.20 + diagSpan * 1.06 * e1;
                double th1 = H * (0.038 + 0.034 * (1.0 - u1 * 0.50));
                BtthTripleGateFx.RenderFastAnnularWave(
                    _light, W, H, ox, oy, r1, r1 * 0.92, th1, fade1 * 1.22,
                    liveT * 2.2, 0xFFF7DA, 0xFF4C18, true, false, 0.0);
            }

            // 4) WAVE 2 — Secondary Electric Ice-Cyan & Royal-Violet Spacetime Distortion Shockwave trailing across the whole monitor (0.07..1.14s)!
            double r2 = 0.0, fade2 = 0.0;
            if (aftermathSec >= 0.07 && aftermathSec <= 1.14)
            {
                double u2 = (aftermathSec - 0.07) / 1.07;
                double e2 = 1.0 - Math.Pow(1.0 - u2, 1.95);
                fade2 = Math.Pow(1.0 - u2, 1.20) * S(0.0, 0.035, u2);
                r2 = crownW * 0.16 + diagSpan * 0.98 * e2;
                double th2 = H * (0.028 + 0.028 * (1.0 - u2 * 0.50));
                BtthTripleGateFx.RenderFastAnnularWave(
                    _light, W, H, ox, oy, r2, r2 * 0.90, th2, fade2 * 1.12,
                    -liveT * 2.6, 0x7CF4FF, 0x9C4EFF, true, false, 0.0);
            }

            // 5) WAVE 3 — Ground-Skimming Horizontal Perspective Dock-Rail Blast ripping left & right across the Dock (0.00..0.86s)!
            if (aftermathSec <= 0.86)
            {
                double u3 = aftermathSec / 0.86;
                double e3 = 1.0 - Math.Pow(1.0 - u3, 2.05);
                double fade3 = Math.Pow(1.0 - u3, 1.12) * S(0.0, 0.025, u3);
                double rx3 = crownW * 0.24 + W * 0.96 * e3;
                double ry3 = rx3 * 0.21;
                double th3 = H * (0.030 * (1.0 - u3 * 0.42));
                BtthTripleGateFx.RenderFastAnnularWave(
                    _light, W, H, ox, oy + H * 0.010, rx3, ry3, th3, fade3 * 1.16,
                    liveT * 3.1, 0xFFF5CC, 0x26D8FF, true, false, 0.0);
            }

            // 6) WAVE 4 — Delayed Golden-Violet Aftershock Reverberation Wave pulsing out from seated Fire Lotus (0.20..1.14s)!
            if (aftermathSec >= 0.20 && aftermathSec <= 1.14)
            {
                double u4 = (aftermathSec - 0.20) / 0.94;
                double e4 = 1.0 - Math.Pow(1.0 - u4, 1.90);
                double fade4 = Math.Pow(1.0 - u4, 1.25) * S(0.0, 0.05, u4);
                double r4 = crownW * 0.14 + diagSpan * 0.78 * e4;
                double th4 = H * (0.022 * (1.0 - u4 * 0.45));
                BtthTripleGateFx.RenderFastAnnularWave(
                    _light, W, H, ox, oy, r4, r4 * 0.92, th4, fade4 * 0.95,
                    liveT * 2.8, 0xFFE8A4, 0xB86BFF, true, false, 0.0);
            }

            // 7) Translucent Razor-Fine Crystalline Spacetime Fracture Veins flashing ONLY inside the sweeping Wave 1 & Wave 2 rims (ZERO stick-lines!)
            if (q <= 1 && (fade1 > 0.04 || fade2 > 0.04))
            {
                _voidShatter.ApplyLandingWaveFractureShimmer(_light, W, H, ox, oy, r1, fade1 * 0.92, r2, fade2 * 0.88, liveT);
            }

            // 7) 280 Supersonic Impact Shockwave Sparks & Streaking Embers exploding across the entire monitor (0.00..1.14s)!
            if (aftermathSec <= 1.14)
            {
                double uP = aftermathSec / 1.14;
                double easeP = 1.0 - Math.Pow(1.0 - uP, 2.35);
                double fadeP = Math.Pow(1.0 - uP, 1.15) * S(0.0, 0.03, uP);
                int sparkN = (q == 0) ? 280 : ((q == 1) ? 160 : 80);
                for (int i = 0; i < sparkN; i++)
                {
                    double h1 = Frac(Math.Sin(i * 12.9898 + 19.3) * 43758.5453);
                    double h2 = Frac(Math.Sin(i * 78.233 + 7.7) * 24634.6345);
                    // Fan across upper sky & horizontally along Dock edges
                    double ang = -Math.PI * 0.06 - (i / (double)sparkN) * (Math.PI * 1.08) + (h1 - 0.5) * 0.24;
                    if (i % 6 == 0) ang = (i % 12 == 0) ? (0.04 + 0.14 * h2) : (Math.PI - 0.04 - 0.14 * h2);

                    double dist = crownW * 0.12 + diagSpan * (0.24 + 0.86 * h2) * easeP;
                    double px = ox + Math.Cos(ang) * dist;
                    double py = oy + Math.Sin(ang) * dist * 0.88 - H * 0.05 * uP * uP;
                    int rgb = (i % 4 == 0) ? 0xFFFCE2 : ((i % 4 == 1) ? 0x36E8FF : ((i % 4 == 2) ? 0xFF6B24 : 0xB86BFF));
                    int col = ScaleRgb(rgb, Math.Min(256, (int)(fadeP * (0.72 + 0.28 * h1) * 256.0)));

                    if (i < (sparkN * 2) / 5)
                    {
                        double len = (14.0 + 30.0 * h2) * hScale * (1.0 - uP * 0.58);
                        double x0 = px - Math.Cos(ang) * len;
                        double y0 = py - Math.Sin(ang) * len;
                        int steps = (int)Math.Max(Math.Abs(px - x0), Math.Abs(py - y0)) + 1;
                        if (steps > 0 && steps < W)
                        {
                            double sxStep = (px - x0) / steps;
                            double syStep = (py - y0) / steps;
                            double cxS = x0, cyS = y0;
                            for (int s = 0; s <= steps; s++)
                            {
                                int ix = (int)cxS, iy = (int)cyS;
                                if ((uint)ix < (uint)W && (uint)iy < (uint)H)
                                {
                                    int idx = iy * W + ix;
                                    _light[idx] = AddSat(_light[idx], col);
                                }
                                cxS += sxStep; cyS += syStep;
                            }
                        }
                    }
                    else
                    {
                        int ix = (int)px, iy = (int)py;
                        if ((uint)ix < (uint)W && (uint)iy < (uint)H)
                        {
                            int idx = iy * W + ix;
                            _light[idx] = AddSat(_light[idx], col);
                            if (ix > 0) _light[idx - 1] = AddSat(_light[idx - 1], ScaleRgb(col, 132));
                            if (ix + 1 < W) _light[idx + 1] = AddSat(_light[idx + 1], ScaleRgb(col, 132));
                            if (iy > 0) _light[idx - W] = AddSat(_light[idx - W], ScaleRgb(col, 132));
                            if (iy + 1 < H) _light[idx + W] = AddSat(_light[idx + W], ScaleRgb(col, 132));
                        }
                    }
                }
            }

            // Strictly transparent over live desktop (darkVeilAlpha = 0.0) so the newly-ignited Dock shines right beneath!
            CompositeAndCommit(0.0, targetBitmap);
        }

        /// <summary>
        /// Converts emission RGB24 + dark backdrop veil (#020409) into strictly valid premultiplied Pbgra32.
        /// Applies smooth exponential highlight compression above 208 so bright cores keep delicate detail.
        /// </summary>
        private void CompositeAndCommit(double darkVeilAlpha, WriteableBitmap targetBitmap)
        {
            int veilA = BtthPolarArt.Clamp255(darkVeilAlpha * 255.0);
            int veilR = (2 * veilA) >> 8;
            int veilG = (4 * veilA) >> 8;
            int veilB = (9 * veilA) >> 8;
            int veilPixel = (veilA << 24) | (veilR << 16) | (veilG << 8) | veilB;

            // Each strip reads and overwrites its own pixels. The next frame clears emission first.
            bool useShardAlpha = _hasShardAlpha && _shardAlpha != null;
            int strips = _cpuStrips;
            Parallel.For(0, strips, delegate(int st)
            {
                int yStart = (H * st) / strips;
                int yEnd = (H * (st + 1)) / strips;
                int idxStart = yStart * W;
                int idxEnd = yEnd * W;
                for (int i = idxStart; i < idxEnd; i++)
                {
                    int lit = _light[i];
                    int sa = useShardAlpha ? _shardAlpha[i] : 0;
                    if (lit == 0 && sa == 0)
                    {
                        _light[i] = veilPixel;
                        continue;
                    }

                    int r = (lit >> 16) & 255;
                    int g = (lit >> 8) & 255;
                    int b = lit & 255;
                    int m = (r > g) ? ((r > b) ? r : b) : ((g > b) ? g : b);
                    if (m > 208)
                    {
                        int q12 = BtthPalette.CompressRatioQ12[m];
                        r = (r * q12) >> 12;
                        g = (g * q12) >> 12;
                        b = (b * q12) >> 12;
                        m = (r > g) ? ((r > b) ? r : b) : ((g > b) ? g : b);
                    }

                    int outA = (m > veilA) ? m : veilA;
                    if (sa > outA) outA = sa;
                    int outR = veilR + r; if (outR > outA) outR = outA;
                    int outG = veilG + g; if (outG > outA) outG = outA;
                    int outB = veilB + b; if (outB > outA) outB = outA;
                    _light[i] = (outA << 24) | (outR << 16) | (outG << 8) | outB;
                }
            });

            if (targetBitmap != null)
            {
                targetBitmap.WritePixels(new Int32Rect(0, 0, W, H), _light, W * 4, 0);
            }
        }

        private void EvaluateFrameBudgetAndDowngrade(double ms)
        {
            // Fixed L0 never silently downgrades; record both 6 ms VFX budget & 16.67 ms display budget telemetry!
            if (ms > 6.0) Over6MsFrameCount++;
            if (ms > 16.67) OverBudgetFrameCount++;
        }
    }
}
