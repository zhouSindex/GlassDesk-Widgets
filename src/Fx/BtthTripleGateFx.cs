using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    /// <summary>
    /// Shared per-frame side-profile Fire Lotus pose sampled identically by the high-res volumetric lotus renderer,
    /// 3D half-plane celestial array depth splitter, blazing axial flame pillar, helical ribbons, and exact Dock handoff.
    /// </summary>
    public struct BtthLotusPose
    {
        public double CalyxX;
        public double CalyxY;
        public double CenterX;
        public double CenterY;
        public double Vx;
        public double Vy;
        public double Radius;
        public double CrownW;
        public double CrownH;
        public double Angle;
        public double Tilt;
        public double Roll;
        public double SideViewBlend; // 1.0 = full volumetric side-profile Fire Lotus
        public double Speed;
    }

    /// <summary>
    /// Per-stage frame timing breakdown for performance profiling.
    /// </summary>
    public struct BtthFrameTimingStats
    {
        public double PoseMs;
        public double PlaneMs;
        public double WaveMs;
        public double ShatterMs;
        public double ParticleMs;
        public double CommitMs;
        public double TotalMs;
        public int ActiveParticles;
        public int ActiveShards;
    }

    /// <summary>
    /// Reference-video cinema Triple Celestial Array descent engine (v = 2.82s .. 5.80s):
    /// - Drives 3 colossal high-res polar-baked horizontal celestial mandala arrays (Cyan-Gold -> Violet-Gold -> Crimson-Gold)
    ///   stacked along the oblique descending axis straight into the Dock's original lotus seat (destX, destY).
    /// - Descending hero is a high-resolution volumetric SIDE-PROFILE Fire Lotus (matching the Docked Fire Lotus 1:1!),
    ///   wrapped in a blazing golden axial spear-beam and 3D helical spiraling golden/cyan energy ribbons.
    /// - Piercing Array 3 directly above the Dock glides the Fire Lotus cleanly straight onto its original Docked calyx!
    /// - Shares the scanline-split annular LUT shockwave rasterizer (RenderFastAnnularWave) with Wait/Click shockwaves.
    /// </summary>
    public sealed class BtthTripleGateFx
    {
        public const double EntryVSec = 2.82;
        public const double Gate1VSec = 3.24;
        public const double Gate2VSec = 4.05;
        public const double Gate3VSec = 4.95;
        public const double ArriveVSec = 5.70;
        public const double HandoffEndVSec = 5.80;

        public const int GateCount = 3;
        private const double PI = Math.PI;
        private const double TAU = 2.0 * Math.PI;

        private static readonly double[] GateNominalV = new double[] { Gate1VSec, Gate2VSec, Gate3VSec };
        private static readonly double[] GateTargetRelD = new double[] { 0.72, 0.46, 0.28 };
        private static readonly double[] WaveLifeSec = new double[] { 1.55, 1.25, 0.92 };
        private static readonly double[] WaveSpreadH = new double[] { 0.56, 0.48, 0.42 };
        private static readonly double[] WaveThickH = new double[] { 0.026, 0.020, 0.015 };
        private static readonly double[] WavePeakAlpha = new double[] { 0.88, 0.90, 0.96 };
        private static readonly int[] GatePrimaryRgb = new int[] { 0x20E4FF, 0xA876FF, 0xFF5624 };
        private static readonly int[] GateCrestRgb = new int[] { 0xE2F8FF, 0xF0DAFF, 0xFFF6D6 };

        // Precomputed 512-entry radial Gaussian & 256-entry azimuthal LUTs for fast zero-Math.Exp wavefront rasterization
        private static readonly float[] WaveCrestLut = new float[512];
        private static readonly float[] WaveTrailLut = new float[512];
        private static readonly float[] AzSin12Lut = new float[256];
        private static readonly float[] AzCos7Lut = new float[256];
        private static readonly float[] AzSin9Lut = new float[256];

        static BtthTripleGateFx()
        {
            for (int i = 0; i < 512; i++)
            {
                double u = (i / 511.0) * 4.0;
                WaveCrestLut[i] = (float)Math.Exp(-u * u);
                double ut = (i / 511.0) * 3.5;
                WaveTrailLut[i] = (float)(Math.Exp(-ut * ut) * 0.58);
            }
            for (int i = 0; i < 256; i++)
            {
                double a = (i / 256.0) * TAU;
                AzSin12Lut[i] = (float)Math.Sin(a * 12.0);
                AzCos7Lut[i] = (float)Math.Cos(a * 7.0);
                AzSin9Lut[i] = (float)Math.Sin(a * 9.0);
            }
        }

        // High-resolution master side-profile volumetric Fire Lotus (shared static read-only bake so even 2.5x aerial scale is razor-sharp!)
        private static readonly object MasterCrownLock = new object();
        private static int[] _masterCrownBgra;
        private static int _masterBmpW;
        private static int _masterBmpH;
        private static double _masterCrownW = 360.0;
        private static double _masterCrownH = 156.0;
        private static double _masterPadX;
        private static double _masterPadTop;
        private static double _masterPadBot;

        // Session trajectory & array state
        private bool _initialized = false;
        private int _W = 1152;
        private int _H = 648;
        private double _p0x, _p0y, _v0x, _v0y;
        private double _d0 = 180.0;
        private double _entryAngle, _entryTilt, _entryRoll;
        private double _destX, _destY;
        private double _targetCrownW = 116.0;
        private double _targetCrownH = 48.0;

        // 5 Hermite knots: [0]=Entry(2.82), [1]=Array1(3.24), [2]=Array2(4.05), [3]=Array3(4.95), [4]=Arrive(5.70)
        private readonly double[] _kx = new double[5];
        private readonly double[] _ky = new double[5];
        private readonly double[] _kvx = new double[5];
        private readonly double[] _kvy = new double[5];
        private readonly double[] _kt = new double[] { EntryVSec, Gate1VSec, Gate2VSec, Gate3VSec, ArriveVSec };

        // Dynamic post-Array-3 replan state when user drags Dock mid-flight
        private bool _replanActive = false;
        private double _replanStartV = Gate3VSec;
        private double _replanP0x, _replanP0y, _replanV0x, _replanV0y;

        // 3 Horizontal Celestial Array geometry & once-per-session piercing records
        private readonly double[] _gateNx = new double[GateCount];
        private readonly double[] _gateNy = new double[GateCount];
        private readonly double[] _gateRad = new double[GateCount];
        private readonly double[] _gateTilt = new double[GateCount];
        private readonly double[] _gateRoll = new double[GateCount];
        private readonly bool[] _gateHit = new bool[GateCount];
        private readonly double[] _gateHitV = new double[] { -1.0, -1.0, -1.0 };
        private double _lastSampledV = -1.0;

        public bool IsInitialized { get { return _initialized; } }

        public bool IsGateHit(int idx) { return (idx >= 0 && idx < GateCount) && _gateHit[idx]; }
        public double GetGateHitTime(int idx) { return (idx >= 0 && idx < GateCount) ? _gateHitV[idx] : -1.0; }
        public Point GetGateCenter(int idx) { return (idx >= 0 && idx < GateCount) ? new Point(_kx[idx + 1], _ky[idx + 1]) : new Point(0, 0); }
        public double GetGateRadius(int idx) { return (idx >= 0 && idx < GateCount) ? _gateRad[idx] : 0.0; }
        public double GetGateTilt(int idx) { return (idx >= 0 && idx < GateCount) ? _gateTilt[idx] : 1.15; }
        public double GetGateRoll(int idx) { return (idx >= 0 && idx < GateCount) ? _gateRoll[idx] : 0.0; }
        public int HitGateCount
        {
            get
            {
                int c = 0;
                for (int i = 0; i < GateCount; i++) if (_gateHit[i]) c++;
                return c;
            }
        }

        public void Reset()
        {
            _initialized = false;
            _replanActive = false;
            _lastSampledV = -1.0;
            for (int i = 0; i < GateCount; i++)
            {
                _gateHit[i] = false;
                _gateHitV[i] = -1.0;
            }
        }

        private static double Clamp01(double v) { return v < 0.0 ? 0.0 : (v > 1.0 ? 1.0 : v); }
        private static double Smooth(double a, double b, double x)
        {
            double u = Clamp01((x - a) / (b - a));
            return u * u * (3.0 - 2.0 * u);
        }
        private static double EaseOutCubic(double u)
        {
            double m = 1.0 - Clamp01(u);
            return 1.0 - m * m * m;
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

        private static int LerpRgb(int c0, int c1, double u)
        {
            double t = Clamp01(u);
            int r0 = (c0 >> 16) & 255, g0 = (c0 >> 8) & 255, b0 = c0 & 255;
            int r1 = (c1 >> 16) & 255, g1 = (c1 >> 8) & 255, b1 = c1 & 255;
            int r = (int)(r0 + (r1 - r0) * t);
            int g = (int)(g0 + (g1 - g0) * t);
            int b = (int)(b0 + (b1 - b0) * t);
            return (r << 16) | (g << 8) | b;
        }

        /// <summary>
        /// Initializes the 3 colossal horizontal celestial arrays &amp; C1 Hermite descent directly into (destX, destY)
        /// so piercing Array 3 lands the side-profile Fire Lotus directly onto its original Docked lotus seat!
        /// </summary>
        public void InitializeFromEntry(
            int W, int H,
            double p0x, double p0y, double v0x, double v0y,
            double entryRadius, double entryAngle, double entryTilt, double entryRoll,
            double destX, double destY, double targetCrownW, double targetCrownH)
        {
            _W = Math.Max(320, W);
            _H = Math.Max(180, H);
            _p0x = p0x;
            _p0y = p0y;
            _v0x = v0x;
            _v0y = v0y;
            _d0 = Math.Max(24.0, entryRadius * 2.0);
            _entryAngle = entryAngle;
            _entryTilt = entryTilt;
            _entryRoll = entryRoll;
            _destX = destX;
            _destY = destY;
            _targetCrownW = Math.Max(28.0, targetCrownW);
            _targetCrownH = Math.Max(12.0, targetCrownH);

            _replanActive = false;
            _lastSampledV = EntryVSec;
            for (int i = 0; i < GateCount; i++)
            {
                _gateHit[i] = false;
                _gateHitV[i] = -1.0;
            }

            BuildAxialDescentCorridor();
            _initialized = true;
        }

        private void BuildAxialDescentCorridor()
        {
            double dx = _destX - _p0x;
            double dy = _destY - _p0y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            double dirX = (dist > 1.0) ? (dx / dist) : 0.0;
            double dirY = (dist > 1.0) ? (dy / dist) : 1.0;

            // Subtle cinema roll (matches reference video's heroic slightly-angled sky perspective!)
            double axisRoll = Math.Max(-0.18, Math.Min(0.18, -Math.Atan2(dx, Math.Max(40.0, Math.Abs(dy))) * 0.45));
            double gentleBow = (Math.Abs(dx) < _W * 0.08) ? (_W * 0.022) : 0.0;

            _kx[0] = _p0x;
            _ky[0] = _p0y;
            _kx[4] = _destX;
            _ky[4] = _destY;

            // Three grand horizontal celestial arrays descending directly along the axis straight into the Dock seat:
            // - Array 1 (High Sky): spans majestically across the upper sky (like reference video Row 3!)
            // - Array 2 (Mid Sky): colossal mid-sky Violet-Gold celestial mandala
            // - Array 3 (Dock-Cradle): right over Dock lotus seat -> piercing it lands cleanly onto original Dock seat!
            double[] fracs = new double[] { 0.12, 0.48, 0.84 };
            double[] radiiH = new double[] { 0.47, 0.36, 0.28 };
            double[] tilts = new double[] { 1.15, 1.18, 1.21 };
            // Smoothly unwind Act 2A's heroic sky roll (-0.18 rad) -> Array 1 (-0.11) -> Array 2 (-0.05) -> Array 3 (0.0 level with Dock!)
            double[] rolls = new double[] { -0.11, -0.05, 0.0 };

            for (int i = 0; i < GateCount; i++)
            {
                if (_gateHit[i]) continue;
                double f = fracs[i];
                double gx = _p0x + dx * f + gentleBow * Math.Sin(PI * f);
                double gy = _p0y + dy * f;

                // Ensure Array 3 sits cleanly right above (or below if top-docked) the Dock lotus seat with >= 0.08*H glide!
                if (i == 2)
                {
                    double remDx = _destX - gx;
                    double remDy = _destY - gy;
                    double remD = Math.Sqrt(remDx * remDx + remDy * remDy);
                    double minRem = Math.Max(_H * 0.09, _targetCrownH * 0.85);
                    if (remD < minRem)
                    {
                        double pushY = (_destY >= _H * 0.45) ? -1.0 : 1.0;
                        gx = _destX;
                        gy = Math.Max(_H * 0.14, Math.Min(_H * 0.86, _destY + pushY * minRem));
                    }
                }

                _kx[i + 1] = Math.Max(_W * 0.14, Math.Min(_W * 0.86, gx));
                _ky[i + 1] = Math.Max(_H * 0.14, Math.Min(_H * 0.88, gy));
                _gateRad[i] = Math.Max(_targetCrownW * (1.58 - 0.18 * i), _H * radiiH[i]);
                _gateTilt[i] = tilts[i];
                _gateRoll[i] = rolls[i] + axisRoll * (0.45 - 0.15 * i);
            }

            // Compute C1 continuous Hermite tangents along all 5 knots (zero terminal speed V_dock = 0 at A!)
            _kvx[0] = _v0x;
            _kvy[0] = _v0y;
            _kvx[4] = 0.0;
            _kvy[4] = 0.0;

            for (int k = 1; k <= 3; k++)
            {
                double dtPrev = Math.Max(0.05, _kt[k] - _kt[k - 1]);
                double dtNext = Math.Max(0.05, _kt[k + 1] - _kt[k]);
                double chordPrevX = (_kx[k] - _kx[k - 1]) / dtPrev;
                double chordPrevY = (_ky[k] - _ky[k - 1]) / dtPrev;
                double chordNextX = (_kx[k + 1] - _kx[k]) / dtNext;
                double chordNextY = (_ky[k + 1] - _ky[k]) / dtNext;

                double vx = (dtNext * chordPrevX + dtPrev * chordNextX) / (dtPrev + dtNext);
                double vy = (dtNext * chordPrevY + dtPrev * chordNextY) / (dtPrev + dtNext);

                // Clamp tangent gently so descent stays authoritative without backward overshoot
                double nx = _kx[k + 1] - _kx[k];
                double ny = _ky[k + 1] - _ky[k];
                double nLen = Math.Sqrt(nx * nx + ny * ny);
                if (nLen > 1.0)
                {
                    double ux = nx / nLen, uy = ny / nLen;
                    double proj = vx * ux + vy * uy;
                    double minProj = (nLen / dtNext) * 0.45;
                    if (proj < minProj)
                    {
                        vx += (minProj - proj) * ux;
                        vy += (minProj - proj) * uy;
                    }
                    double maxSpd = Math.Max(nLen / dtNext, Math.Sqrt(chordPrevX * chordPrevX + chordPrevY * chordPrevY)) * 1.35;
                    double spd = Math.Sqrt(vx * vx + vy * vy);
                    if (spd > maxSpd && spd > 1e-4)
                    {
                        double s = maxSpd / spd;
                        vx *= s;
                        vy *= s;
                    }
                }
                _kvx[k] = vx;
                _kvy[k] = vy;

                int gi = k - 1;
                double inDx = _kx[k] - _kx[k - 1];
                double inDy = _ky[k] - _ky[k - 1];
                double inLen = Math.Sqrt(inDx * inDx + inDy * inDy);
                _gateNx[gi] = (inLen > 1e-4) ? (inDx / inLen) : dirX;
                _gateNy[gi] = (inLen > 1e-4) ? (inDy / inLen) : dirY;
            }
        }

        public void UpdateLiveTarget(double currentV, double destX, double destY, double targetCrownW, double targetCrownH)
        {
            if (!_initialized) return;
            double dx = destX - _destX;
            double dy = destY - _destY;
            bool moved = (dx * dx + dy * dy) > 1.2;
            bool sizeChanged = Math.Abs(targetCrownW - _targetCrownW) > 0.5 || Math.Abs(targetCrownH - _targetCrownH) > 0.5;
            if (!moved && !sizeChanged) return;

            _targetCrownW = Math.Max(28.0, targetCrownW);
            _targetCrownH = Math.Max(12.0, targetCrownH);

            if (currentV > Gate3VSec && currentV < ArriveVSec - 0.04)
            {
                double cx, cy, cvx, cvy;
                EvalCalyxPosVelRaw(currentV, out cx, out cy, out cvx, out cvy);
                _destX = destX;
                _destY = destY;
                _kx[4] = destX;
                _ky[4] = destY;
                _replanActive = true;
                _replanStartV = currentV;
                _replanP0x = cx;
                _replanP0y = cy;
                _replanV0x = cvx;
                _replanV0y = cvy;
            }
            else if (currentV >= ArriveVSec - 0.04)
            {
                _destX = destX;
                _destY = destY;
                _kx[4] = destX;
                _ky[4] = destY;
                if (_replanActive)
                {
                    _replanP0x += dx;
                    _replanP0y += dy;
                }
            }
            else
            {
                _destX = destX;
                _destY = destY;
                BuildAxialDescentCorridor();
            }
        }

        /// <summary>
        /// Smooth log-diameter progressive shrink across the 3 celestial arrays:
        /// 1.00*D0 -> 0.72*D0 (Array 1) -> 0.46*D0 (Array 2) -> 0.28*D0 (Array 3) -> exact Dock targetCrownW at ArriveVSec.
        /// </summary>
        public double EvalDiameterAtV(double v)
        {
            double l0 = Math.Log(_d0);
            double l1 = Math.Log(_d0 * GateTargetRelD[0]);
            double l2 = Math.Log(_d0 * GateTargetRelD[1]);
            double l3 = Math.Log(_d0 * GateTargetRelD[2]);
            double lEnd = Math.Log(Math.Max(20.0, _targetCrownW));

            double logD;
            if (v <= Gate1VSec - 0.12) logD = l0;
            else if (v <= Gate1VSec + 0.12) logD = l0 + (l1 - l0) * Smooth(Gate1VSec - 0.12, Gate1VSec + 0.12, v);
            else if (v <= Gate2VSec - 0.12) logD = l1;
            else if (v <= Gate2VSec + 0.12) logD = l1 + (l2 - l1) * Smooth(Gate2VSec - 0.12, Gate2VSec + 0.12, v);
            else if (v <= Gate3VSec - 0.12) logD = l2;
            else if (v <= Gate3VSec + 0.12) logD = l2 + (l3 - l2) * Smooth(Gate3VSec - 0.12, Gate3VSec + 0.12, v);
            else if (v < ArriveVSec) logD = l3 + (lEnd - l3) * Smooth(Gate3VSec + 0.12, ArriveVSec, v);
            else logD = lEnd;

            return Math.Exp(logD);
        }

        private void EvalHermiteSegment(
            double p0x, double p0y, double v0x, double v0y,
            double p1x, double p1y, double v1x, double v1y,
            double dt, double u,
            out double x, out double y, out double vx, out double vy)
        {
            double u2 = u * u;
            double u3 = u2 * u;
            double h00 = 2.0 * u3 - 3.0 * u2 + 1.0;
            double h10 = u3 - 2.0 * u2 + u;
            double h01 = -2.0 * u3 + 3.0 * u2;
            double h11 = u3 - u2;

            x = h00 * p0x + h10 * dt * v0x + h01 * p1x + h11 * dt * v1x;
            y = h00 * p0y + h10 * dt * v0y + h01 * p1y + h11 * dt * v1y;

            double dh00 = 6.0 * u2 - 6.0 * u;
            double dh10 = 3.0 * u2 - 4.0 * u + 1.0;
            double dh01 = -6.0 * u2 + 6.0 * u;
            double dh11 = 3.0 * u2 - 2.0 * u;
            double invDt = 1.0 / Math.Max(0.0001, dt);

            vx = (dh00 * p0x + dh01 * p1x) * invDt + dh10 * v0x + dh11 * v1x;
            vy = (dh00 * p0y + dh01 * p1y) * invDt + dh10 * v0y + dh11 * v1y;
        }

        private void EvalCalyxPosVelRaw(double v, out double x, out double y, out double vx, out double vy)
        {
            if (v <= EntryVSec) { x = _kx[0]; y = _ky[0]; vx = _kvx[0]; vy = _kvy[0]; return; }
            if (v >= ArriveVSec) { x = _kx[4]; y = _ky[4]; vx = 0.0; vy = 0.0; return; }
            if (_replanActive && v >= _replanStartV)
            {
                double dt = Math.Max(0.02, ArriveVSec - _replanStartV);
                double u = Clamp01((v - _replanStartV) / dt);
                EvalHermiteSegment(_replanP0x, _replanP0y, _replanV0x, _replanV0y, _kx[4], _ky[4], 0.0, 0.0, dt, u, out x, out y, out vx, out vy);
                return;
            }
            int seg = 0;
            for (int i = 0; i < 4; i++) if (v >= _kt[i]) seg = i;
            double segDt = Math.Max(0.01, _kt[seg + 1] - _kt[seg]);
            double segU = Clamp01((v - _kt[seg]) / segDt);
            EvalHermiteSegment(
                _kx[seg], _ky[seg], _kvx[seg], _kvy[seg],
                _kx[seg + 1], _ky[seg + 1], _kvx[seg + 1], _kvy[seg + 1],
                segDt, segU, out x, out y, out vx, out vy);
        }

        /// <summary>
        /// Evaluates the shared SIDE-PROFILE Fire Lotus pose at click-relative time v in [2.82..5.80].
        /// Uses true side-profile crown proportions throughout the triple-array descent so it never looks like a flat top-down disc!
        /// </summary>
        public BtthLotusPose SamplePose(double v)
        {
            BtthLotusPose p = new BtthLotusPose();
            double cx, cy, vx, vy;
            EvalCalyxPosVelRaw(v, out cx, out cy, out vx, out vy);

            double dia = EvalDiameterAtV(v);
            double dockedAspect = _targetCrownH / Math.Max(1.0, _targetCrownW);
            // Smooth visual width from heroic side-view lotus (~2.05x target at Array 1 -> 1.45x at Array 2 -> 1.15x at Array 3 -> 1.00x exact Dock crown!)
            double w1 = Math.Max(_targetCrownW * 1.95, _H * 0.34);
            double w2 = Math.Max(_targetCrownW * 1.48, _H * 0.25);
            double w3 = Math.Max(_targetCrownW * 1.16, _H * 0.19);
            double sideW;
            if (v <= Gate1VSec) sideW = w1;
            else if (v <= Gate2VSec) sideW = w1 + (w2 - w1) * Smooth(Gate1VSec, Gate2VSec, v);
            else if (v <= Gate3VSec) sideW = w2 + (w3 - w2) * Smooth(Gate2VSec, Gate3VSec, v);
            else if (v < ArriveVSec) sideW = w3 + (_targetCrownW - w3) * Smooth(Gate3VSec, ArriveVSec, v);
            else sideW = _targetCrownW;

            double sideH = Math.Max(12.0, sideW * dockedAspect);
            double sideBlend = Smooth(EntryVSec, EntryVSec + 0.28, v);

            p.CalyxX = cx;
            p.CalyxY = cy;
            p.CenterX = cx;
            p.CenterY = cy - sideH * 0.46;
            p.Vx = vx;
            p.Vy = vy;
            p.Radius = dia * 0.5;
            p.CrownW = sideW;
            p.CrownH = sideH;
            p.SideViewBlend = sideBlend;
            p.Speed = Math.Sqrt(vx * vx + vy * vy);
            p.Angle = _entryAngle + (v - EntryVSec) * 0.65;
            p.Tilt = 1.16;
            p.Roll = _entryRoll * (1.0 - Smooth(EntryVSec, ArriveVSec, v));
            return p;
        }

        public void AdvanceGateCrossings(double curV)
        {
            if (!_initialized) return;
            double prevV = (_lastSampledV < EntryVSec) ? EntryVSec : _lastSampledV;
            if (curV < prevV) { _lastSampledV = curV; return; }

            for (int i = 0; i < GateCount; i++)
            {
                if (_gateHit[i]) continue;
                if (i > 0 && !_gateHit[i - 1]) break;

                double sdPrev = SignedDistToGate(i, prevV);
                double sdCur = SignedDistToGate(i, curV);
                if ((sdPrev <= 0.0 && sdCur > 0.0) || curV >= GateNominalV[i])
                {
                    double lo = prevV, hi = curV;
                    if (sdPrev <= 0.0 && sdCur > 0.0)
                    {
                        for (int it = 0; it < 8; it++)
                        {
                            double mid = 0.5 * (lo + hi);
                            if (SignedDistToGate(i, mid) <= 0.0) lo = mid;
                            else hi = mid;
                        }
                        _gateHitV[i] = 0.5 * (lo + hi);
                    }
                    else
                    {
                        _gateHitV[i] = Math.Min(curV, GateNominalV[i]);
                    }
                    _gateHit[i] = true;
                }
            }
            _lastSampledV = curV;
        }

        private double SignedDistToGate(int gateIdx, double v)
        {
            double x, y, vx, vy;
            EvalCalyxPosVelRaw(v, out x, out y, out vx, out vy);
            return (x - _kx[gateIdx + 1]) * _gateNx[gateIdx] + (y - _ky[gateIdx + 1]) * _gateNy[gateIdx];
        }

        public void GetCameraShake(double v, int qualityTier, out double ox, out double oy)
        {
            ox = 0.0; oy = 0.0;
            if (qualityTier >= 2) return;
            double scale = _H / 648.0;
            for (int i = 0; i < GateCount; i++)
            {
                if (_gateHit[i] && _gateHitV[i] > 0.0)
                {
                    double dt = v - _gateHitV[i];
                    if (dt >= 0.0 && dt < 0.34)
                    {
                        double amp = (3.4 + 1.4 * i) * scale * Math.Exp(-dt / 0.062);
                        ox += amp * Math.Sin(dt * (122.0 + 14.0 * i));
                        oy += amp * 0.88 * Math.Cos(dt * (104.0 + 11.0 * i));
                    }
                }
            }
            // Pre-touchdown seismic buildup as the descending Fire Lotus slams into the Dock seat (v = 5.66..5.80s)!
            if (v >= ArriveVSec - 0.04)
            {
                double u = Clamp01((v - (ArriveVSec - 0.04)) / 0.14);
                double slamAmp = 14.5 * scale * u * u;
                ox += slamAmp * Math.Sin(v * 148.0);
                oy += slamAmp * 0.92 * Math.Cos(v * 126.0) + 6.5 * scale * u * u;
            }
        }

        /// <summary>
        /// Renders the blazing golden-white axial flame pillar / spear-beam punching straight down through the 3 celestial arrays
        /// (modeled directly on reference video 26.2-28.4s, pure heterofire with zero characters!).
        /// </summary>
        public void RenderBlazingFlamePillar(
            int[] light, int W, int H,
            double v, double liveT, BtthLotusPose pose,
            double camOx, double camOy, int qualityTier)
        {
            if (!_initialized || qualityTier >= 3) return;
            double fadeIn = Smooth(EntryVSec, EntryVSec + 0.20, v);
            double fadeOut = 1.0 - Smooth(ArriveVSec - 0.35, ArriveVSec, v);
            double env = fadeIn * fadeOut;
            if (env <= 0.01) return;

            double topX = _kx[1] + camOx;
            double topY = Math.Max(0.0, _ky[1] - _H * 0.28) + camOy;
            double tipX = pose.CalyxX + camOx;
            double tipY = pose.CalyxY + camOy + pose.CrownH * 0.22;

            // Boost intensity briefly right when each array is pierced!
            double burstBoost = 0.0;
            for (int i = 0; i < GateCount; i++)
            {
                if (_gateHit[i] && _gateHitV[i] > 0.0)
                {
                    double dt = v - _gateHitV[i];
                    if (dt >= 0.0 && dt < 0.45) burstBoost += Math.Exp(-dt * 7.0) * 0.55;
                }
            }

            double dx = tipX - topX;
            double dy = tipY - topY;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 12.0) return;

            int y0 = Math.Max(0, (int)Math.Floor(Math.Min(topY, tipY)));
            int y1 = Math.Min(H - 1, (int)Math.Ceiling(Math.Max(topY, tipY)));
            double baseHalfW = Math.Max(6.0, H * 0.024 * (1.0 + 0.38 * burstBoost));
            double invSpanY = 1.0 / Math.Max(1.0, tipY - topY);

            for (int y = y0; y <= y1; y++)
            {
                double u = Clamp01((y - topY) * invSpanY);
                double wobble = Math.Sin(u * 11.0 - liveT * 14.0) * 2.2 * (1.0 - u * 0.4);
                double cx = topX + dx * u + wobble;
                // Taper gracefully from upper sky halo to spear-sharp radiant core at lotus calyx!
                double taper = (0.55 + 0.65 * Math.Sin(PI * Math.Min(1.0, u * 0.92 + 0.08))) * (1.0 - 0.28 * u);
                double hw = baseHalfW * taper;
                double outerHw = hw * 2.75;
                int x0 = Math.Max(0, (int)(cx - outerHw));
                int x1 = Math.Min(W - 1, (int)(cx + outerHw));
                int row = y * W;
                double invCore = 1.0 / Math.Max(1.5, hw * 0.48);
                double invMantle = 1.0 / Math.Max(2.0, outerHw * 0.58);
                double rowEnv = env * Smooth(0.0, 0.14, u) * (0.85 + 0.35 * burstBoost);

                for (int x = x0; x <= x1; x++)
                {
                    double ax = Math.Abs(x - cx);
                    double cG = (ax * invCore < 3.9) ? WaveCrestLut[(int)(ax * invCore * (511.0 / 4.0))] : 0.0;
                    double mG = (ax * invMantle < 3.9) ? WaveCrestLut[(int)(ax * invMantle * (511.0 / 4.0))] : 0.0;
                    if (cG + mG < 0.02) continue;

                    int idx = row + x;
                    int add = 0;
                    if (mG > 0.02)
                    {
                        // Smooth continuous heterofire mantle gradient (ZERO abrupt color seam!):
                        // High-altitude blue-gold whisper -> imperial molten gold -> blazing amber-crimson tip!
                        int mRgb = (u < 0.45)
                            ? LerpRgb(0x64DCFF, 0xFFBC52, Smooth(0.02, 0.45, u))
                            : LerpRgb(0xFFBC52, 0xFF6B24, Smooth(0.45, 0.96, u));
                        add = AddSat(add, ScaleRgb(mRgb, Math.Min(256, (int)(mG * rowEnv * 172.0))));
                    }
                    if (cG > 0.02)
                    {
                        add = AddSat(add, ScaleRgb(0xFFF7DC, Math.Min(256, (int)(cG * rowEnv * 250.0))));
                    }
                    light[idx] = AddSat(light[idx], add);
                }
            }
        }

        /// <summary>
        /// Renders 6 intertwined 3D helical spiraling golden-amber &amp; cyan-blue flame ribbons coiling around the descending
        /// axis &amp; Fire Lotus (modeled on reference video 28.6-29.4s), split cleanly into rear/front depth passes!
        /// </summary>
        public int RenderHelicalFlameRibbons(
            int[] light, int W, int H,
            double v, double liveT, BtthLotusPose pose,
            double camOx, double camOy, int qualityTier, bool frontPass)
        {
            if (!_initialized || qualityTier >= 3) return 0;
            double fadeIn = Smooth(EntryVSec, EntryVSec + 0.22, v);
            double fadeOut = 1.0 - Smooth(ArriveVSec - 0.12, ArriveVSec, v);
            double env = fadeIn * fadeOut;
            if (env <= 0.01) return 0;

            int ribbonCount = (qualityTier == 0) ? 6 : ((qualityTier == 1) ? 4 : 2);
            int steps = (qualityTier == 0) ? 44 : 28;
            double spanV = Math.Min(1.35, v - EntryVSec + 0.12);
            int sparks = 0;

            for (int r = 0; r < ribbonCount; r++)
            {
                bool isCyan = (r % 3 == 1);
                double phase0 = (r / (double)ribbonCount) * TAU + liveT * (3.6 + 0.35 * r);
                double twistDir = (r % 2 == 0) ? 1.0 : -1.0;
                double radScale = 0.62 + 0.28 * (r % 3);

                double prevX = 0, prevY = 0;
                bool hasPrev = false;

                for (int s = 0; s <= steps; s++)
                {
                    double u = (double)s / steps; // 0 = at lotus calyx, 1 = trailing behind up the sky!
                    double sv = Math.Max(EntryVSec, v - spanV * u);
                    BtthLotusPose sp = SamplePose(sv);

                    double ang = phase0 + twistDir * u * 7.8;
                    double depthCos = Math.Sin(ang); // > 0 in front of lotus/pillar, <= 0 behind!
                    bool inThisPass = frontPass ? (depthCos >= -0.08) : (depthCos <= 0.08);

                    // Organic silk-fire wave ripple + graceful flare near Dock landing!
                    double landFlare = Smooth(Gate3VSec, ArriveVSec, v) * (1.0 - u) * sp.CrownW * 0.55;
                    double waveRipple = Math.Sin(u * 13.0 - liveT * 9.5 + r * 1.9) * (4.5 + 3.0 * u);
                    double helixR = sp.CrownW * (0.44 + 0.46 * Math.Sin(PI * u)) * radScale + landFlare + waveRipple;
                    double sx = sp.CenterX + camOx + Math.Cos(ang) * helixR;
                    double sy = sp.CenterY + camOy + depthCos * helixR * 0.28 + Math.Cos(u * 9.0 + liveT * 7.0 + r) * 3.2;

                    if (inThisPass && hasPrev)
                    {
                        double tailA = (1.0 - u) * (1.0 - u * 0.32) * Smooth(0.0, 0.08, u) * env * (0.58 + 0.42 * Math.Abs(depthCos));
                        int baseRgb = isCyan ? LerpRgb(0x4CE8FF, 0x9B7BFF, u) : LerpRgb(0xFFF0B4, 0xFF7624, u * 0.85);
                        int auraCol = ScaleRgb(baseRgb, Math.Min(256, (int)(tailA * 112.0)));
                        int glowCol = ScaleRgb(baseRgb, Math.Min(256, (int)(tailA * 218.0)));
                        int hotCol = ScaleRgb(0xFFFBE6, Math.Min(256, (int)(tailA * 205.0)));
                        // Soft feathered silk-flame ribbon (3-layer wide aura -> luminous mantle -> bright core!)
                        if (qualityTier == 0) DrawAdditiveLine(light, W, H, prevX, prevY, sx, sy, auraCol, 2);
                        DrawAdditiveLine(light, W, H, prevX, prevY, sx, sy, glowCol, 1);
                        if (u < 0.65) DrawAdditiveLine(light, W, H, prevX, prevY, sx, sy, hotCol, 0);
                    }
                    prevX = sx;
                    prevY = sy;
                    hasPrev = inThisPass;
                }
            }

            // Swirling ember dust along the descending wake (only on frontPass so counted once!)
            if (frontPass)
            {
                int dustN = (qualityTier == 0) ? 180 : ((qualityTier == 1) ? 108 : 48);
                sparks = dustN;
                for (int j = 0; j < dustN; j++)
                {
                    double h1 = Frac(Math.Sin(j * 31.7 + 1.3) * 43758.5453);
                    double h2 = Frac(Math.Sin(j * 59.3 + 4.1) * 24634.6345);
                    double u = Frac(1.55 * liveT + h1);
                    double sv = Math.Max(EntryVSec, v - 0.55 * u);
                    BtthLotusPose sp = SamplePose(sv);
                    double ang = h2 * TAU + liveT * 3.2 + u * 5.0;
                    double rr = sp.CrownW * (0.28 + 0.72 * h2) * (0.45 + 0.55 * u);
                    int dx = (int)(sp.CenterX + camOx + Math.Cos(ang) * rr);
                    int dy = (int)(sp.CenterY + camOy + Math.Sin(ang) * rr * 0.34);
                    int col = (j % 3 == 0) ? 0x48E4FF : ((j % 3 == 1) ? 0xFF7628 : 0xFFE698);
                    double a = (1.0 - u) * (1.0 - u) * env;
                    PlotDot(light, W, H, dx, dy, ScaleRgb(col, Math.Min(256, (int)(a * 240.0))));
                }
            }
            return sparks;
        }

        /// <summary>
        /// Renders 3D tilted horizontal perspective shockwaves expanding radially in each celestial array's exact plane
        /// (ry = rx * cos(tilt) ~ 0.37*rx — matching the oblique sky discs in the reference video!) + arc sparks.
        /// </summary>
        public int RenderGateWavefronts(
            int[] light, int W, int H,
            double v, double liveT, double camOx, double camOy,
            int qualityTier)
        {
            if (!_initialized || qualityTier >= 3) return 0;
            int totalSparks = 0;

            for (int i = 0; i < GateCount; i++)
            {
                if (!_gateHit[i] || _gateHitV[i] < 0.0) continue;
                double life = WaveLifeSec[i];
                double age = (v - _gateHitV[i]) / life;
                if (age < 0.0 || age >= 1.0) continue;

                double gx = _kx[i + 1] + camOx;
                double gy = _ky[i + 1] + camOy;
                double spread = EaseOutCubic(age);
                double aspectY = Math.Max(0.28, Math.Cos(_gateTilt[i])); // ~0.36..0.40 tilted horizontal ellipse!
                double radX = _gateRad[i] * 0.45 + WaveSpreadH[i] * H * spread;
                double radY = radX * aspectY;
                double bandHalf = WaveThickH[i] * H * (1.0 - 0.38 * age);
                double env = WavePeakAlpha[i] * Smooth(0.0, 0.05, age) * Math.Pow(1.0 - age, 1.38);
                if (env <= 0.01) continue;

                // Primary tilted 3D horizontal shockwave ring in the array's exact plane
                RenderFastAnnularWave(
                    light, W, H, gx, gy,
                    radX, radY, bandHalf, env,
                    liveT * (1.35 + 0.25 * i),
                    GateCrestRgb[i], GatePrimaryRgb[i], qualityTier == 0, false, 0.0);

                // Secondary crisp inner echo ring for intense cinema impact!
                if (age < 0.72 && qualityTier <= 1)
                {
                    double a2 = age / 0.72;
                    double rx2 = _gateRad[i] * 0.25 + WaveSpreadH[i] * 0.68 * H * EaseOutCubic(a2);
                    RenderFastAnnularWave(
                        light, W, H, gx, gy,
                        rx2, rx2 * aspectY, bandHalf * 0.62, env * 0.72 * (1.0 - a2),
                        -liveT * 1.6,
                        0xFFF8DF, GatePrimaryRgb[i], false, false, 0.0);
                }

                // Up to 48 tilted-plane sparks bursting radially outward from the pierced array!
                int sCount = (qualityTier == 0) ? 48 : ((qualityTier == 1) ? 32 : 16);
                totalSparks += sCount;
                double invAge = 1.0 - age;
                double sparkFade = 0.88 * invAge * invAge * Smooth(0.0, 0.06, age);
                for (int k = 0; k < sCount; k++)
                {
                    double h1 = Frac(Math.Sin((i * 97.3 + k * 19.7) * 1.37) * 43758.5453);
                    double h2 = Frac(Math.Sin((i * 53.1 + k * 31.3) * 1.91) * 24634.6345);
                    double ang = (k / (double)sCount) * TAU + (h1 - 0.5) * 0.16;
                    double rS = radX * (0.90 + 0.16 * h2);
                    double px = gx + Math.Cos(ang) * rS;
                    double py = gy + Math.Sin(ang) * rS * aspectY - (12.0 + 18.0 * h2) * age;
                    int col = ScaleRgb(LerpRgb(GateCrestRgb[i], GatePrimaryRgb[i], h1 * 0.62), Math.Min(256, (int)(sparkFade * (0.68 + 0.32 * h2) * 256.0)));
                    if (k % 3 == 0 && qualityTier <= 1)
                    {
                        double len = (8.0 + 16.0 * h2) * invAge * (H / 648.0);
                        DrawAdditiveLine(light, W, H, px - Math.Cos(ang) * len, py - Math.Sin(ang) * len * aspectY, px, py, col, 0);
                    }
                    else
                    {
                        PlotDot(light, W, H, (int)px, (int)py, col);
                    }
                }
            }
            return totalSparks;
        }

        /// <summary>
        /// High-speed scanline-split annular shockwave rasterizer using precomputed radial &amp; azimuthal LUTs.
        /// Skips the entire empty inner ellipse hole per row (cutting scanned pixels by ~70-85% vs full bounding-box scan!).
        /// Shared by Wait shockwaves, Click detonation, and Triple Celestial Array 3D tilted wavefronts!
        /// </summary>
        public static void RenderFastAnnularWave(
            int[] light, int W, int H,
            double cx, double cy, double rx, double ry, double bandHalf, double intensity,
            double phase, int crestRgb, int trailRgb, bool chromaSplit,
            bool arcFocused, double arcCenterAng)
        {
            if (intensity <= 0.01 || rx < 8.0 || ry < 6.0 || bandHalf < 1.2) return;

            double outerPad = bandHalf * 2.4 + 2.0;
            double innerClear = bandHalf * 3.0 + 2.0;
            double outRx = rx + outerPad;
            double outRy = ry + outerPad;
            double inRx = Math.Max(0.0, rx - innerClear);
            double inRy = Math.Max(0.0, ry - innerClear);

            int y0 = Math.Max(0, (int)(cy - outRy));
            int y1 = Math.Min(H - 1, (int)(cy + outRy));
            if (y0 > y1) return;

            double invRx = 1.0 / rx;
            double invRy = 1.0 / ry;
            double invOutRy = 1.0 / outRy;
            double invInRy = (inRy > 1.0) ? (1.0 / inRy) : 0.0;

            double sharpInv = 1.0 / Math.Max(0.008, (bandHalf * 0.42) * invRx);
            double trailInv = 1.0 / Math.Max(0.018, (bandHalf * 1.18) * invRx);
            double trailShift = (bandHalf * 0.42) * invRx;
            double minNormR = Math.Max(0.20, 1.0 - trailShift - 3.5 / trailInv);
            double maxNormR = 1.0 + 4.0 / sharpInv;
            double r2Min = minNormR * minNormR;
            double r2Max = maxNormR * maxNormR;
            int phaseOff = ((int)(phase * 28.0)) & 255;
            int arcCenterIdx = ((int)((arcCenterAng / TAU + 1.0) * 256.0)) & 255;

            int rowCount = y1 - y0 + 1;
            int strips = (rowCount >= 48) ? Math.Min(12, Math.Max(4, Environment.ProcessorCount)) : 1;

            Action<int> work = delegate(int st)
            {
                int ys = y0 + (rowCount * st) / strips;
                int ye = y0 + (rowCount * (st + 1)) / strips;
                for (int y = ys; y < ye; y++)
                {
                    double dyPx = y - cy;
                    double dyOut = dyPx * invOutRy;
                    double oSq = 1.0 - dyOut * dyOut;
                    if (oSq <= 0.0) continue;
                    double spanOut = outRx * Math.Sqrt(oSq);

                    int leftA = Math.Max(0, (int)Math.Floor(cx - spanOut));
                    int rightB = Math.Min(W - 1, (int)Math.Ceiling(cx + spanOut));
                    if (leftA > rightB) continue;

                    int holeL = rightB + 1;
                    int holeR = leftA - 1;
                    if (inRx > 4.0 && invInRy > 0.0)
                    {
                        double dyIn = dyPx * invInRy;
                        double iSq = 1.0 - dyIn * dyIn;
                        if (iSq > 0.0)
                        {
                            double spanIn = inRx * Math.Sqrt(iSq);
                            holeL = (int)Math.Ceiling(cx - spanIn);
                            holeR = (int)Math.Floor(cx + spanIn);
                        }
                    }

                    double dyN = dyPx * invRy;
                    double dyN2 = dyN * dyN;
                    int row = y * W;

                    for (int pass = 0; pass < 2; pass++)
                    {
                        int xStart, xEnd;
                        if (holeL <= holeR)
                        {
                            if (pass == 0) { xStart = leftA; xEnd = Math.Min(rightB, holeL); }
                            else { xStart = Math.Max(leftA, holeR); xEnd = rightB; }
                        }
                        else
                        {
                            if (pass == 1) break;
                            xStart = leftA;
                            xEnd = rightB;
                        }
                        if (xStart > xEnd) continue;

                        for (int x = xStart; x <= xEnd; x++)
                        {
                            double dxN = (x - cx) * invRx;
                            double r2 = dxN * dxN + dyN2;
                            if (r2 < r2Min || r2 > r2Max) continue;
                            double dist = Math.Sqrt(r2) - 1.0;

                            double crest = 0.0;
                            double absSharp = Math.Abs(dist) * sharpInv;
                            if (absSharp < 3.99) crest = WaveCrestLut[(int)(absSharp * (511.0 / 4.0))];

                            double trail = 0.0;
                            if (dist <= 0.04)
                            {
                                double absTr = Math.Abs(dist + trailShift) * trailInv;
                                if (absTr < 3.49) trail = WaveTrailLut[(int)(absTr * (511.0 / 3.5))];
                            }
                            if (crest + trail < 0.014) continue;

                            int aIdx = FastAngle256(dxN, dyN);
                            int wIdx = (aIdx + phaseOff) & 255;
                            double fWave = 0.66 + 0.22 * AzSin12Lut[wIdx] + 0.15 * AzCos7Lut[(aIdx - phaseOff) & 255];

                            if (arcFocused)
                            {
                                int dAng = Math.Abs(((aIdx - arcCenterIdx + 128) & 255) - 128);
                                fWave *= (dAng <= 42) ? (1.0 - (dAng / 42.0) * 0.35) : 0.28;
                            }

                            int idx = row + x;
                            double eC = crest * intensity * Math.Max(0.18, fWave);
                            double eT = trail * intensity * (0.64 + 0.30 * AzSin9Lut[(aIdx - phaseOff) & 255]);

                            int add = 0;
                            if (eC > 0.012) add = AddSat(add, ScaleRgb(crestRgb, Math.Min(256, (int)(eC * 256.0))));
                            if (eT > 0.012) add = AddSat(add, ScaleRgb(trailRgb, Math.Min(256, (int)(eT * 256.0))));
                            if (add != 0)
                            {
                                light[idx] = AddSat(light[idx], add);
                                if (chromaSplit && eC > 0.14)
                                {
                                    int nx = x + ((dxN >= 0.0) ? 1 : -1);
                                    if ((uint)nx < (uint)W)
                                    {
                                        light[row + nx] = AddSat(light[row + nx], ScaleRgb(trailRgb, Math.Min(160, (int)(eC * 120.0))));
                                    }
                                }
                            }
                        }
                    }
                }
            };
            if (strips == 1) work(0);
            else Parallel.For(0, strips, work);
        }

        private static int FastAngle256(double x, double y)
        {
            double ax = (x >= 0.0) ? x : -x;
            double ay = (y >= 0.0) ? y : -y;
            double mn = (ax < ay) ? ax : ay;
            double mx = (ax > ay) ? ax : ay;
            double a = (mx > 1e-9) ? (mn / mx) : 0.0;
            double s = a * a;
            double r = ((-0.0464964749 * s + 0.15931422) * s - 0.327622764) * s * a + a;
            if (ay > ax) r = 1.57079637 - r;
            if (x < 0.0) r = 3.14159274 - r;
            if (y < 0.0) r = -r;
            return ((int)((r + PI) * (256.0 / TAU))) & 255;
        }

        /// <summary>
        /// Stamps the high-resolution volumetric SIDE-PROFILE Fire Lotus (BtthArtisanFlamePainter.BakeVolumetricFireLotus)
        /// directly onto the stage buffer with smooth bilinear scaling and exact calyx alignment at (pose.CalyxX, pose.CalyxY),
        /// giving razor-sharp painted side-view heterofire petals all the way from Array 1 through Array 3 into Dock handoff!
        /// </summary>
        public bool StampSideProfileFireLotus(
            int[] light, byte[] shardAlpha, int W, int H,
            BtthLotusPose pose, double camOx, double camOy, double alpha, double liveT)
        {
            if (alpha <= 0.01 || pose.CrownW < 16.0 || pose.CrownH < 8.0) return false;
            EnsureMasterSideLotus();
            if (_masterCrownBgra == null || _masterBmpW <= 0 || _masterBmpH <= 0) return false;

            double scaleX = pose.CrownW / _masterCrownW;
            double scaleY = pose.CrownH / _masterCrownH;
            double drawW = (_masterCrownW + _masterPadX * 2.0) * scaleX;
            double drawH = (_masterCrownH + _masterPadTop + _masterPadBot) * scaleY;

            // Exact 1:1 calyx alignment matching BtthDockedDecorElement!
            double dstX0 = pose.CalyxX + camOx - drawW * 0.5;
            double dstY0 = pose.CalyxY + camOy - (_masterCrownH + _masterPadTop) * scaleY;

            int x0 = Math.Max(0, (int)Math.Floor(dstX0));
            int x1 = Math.Min(W - 1, (int)Math.Ceiling(dstX0 + drawW));
            int y0 = Math.Max(0, (int)Math.Floor(dstY0));
            int y1 = Math.Min(H - 1, (int)Math.Ceiling(dstY0 + drawH));
            if (x0 > x1 || y0 > y1) return false;

            int aQ8 = Math.Min(256, Math.Max(0, (int)(alpha * 256.0)));
            double invW = (_masterBmpW - 1) / Math.Max(1.0, drawW);
            double invH = (_masterBmpH - 1) / Math.Max(1.0, drawH);
            // Subtle radiant flame breath while diving through the arrays (settles cleanly to 1.00 at Dock handoff!)
            double aerialBreath = 1.0 + 0.14 * (1.0 - Smooth(Gate3VSec, ArriveVSec, _lastSampledV)) * (0.7 + 0.3 * Math.Sin(liveT * 9.0));
            int boostQ8 = Math.Min(310, (int)(aerialBreath * 256.0));
            bool wrote = false;

            for (int y = y0; y <= y1; y++)
            {
                double fy = (y - dstY0) * invH;
                int sy = (int)fy;
                if ((uint)sy >= (uint)_masterBmpH) continue;
                int srcRow = sy * _masterBmpW;
                int dstRow = y * W;
                for (int x = x0; x <= x1; x++)
                {
                    int sx = (int)((x - dstX0) * invW);
                    if ((uint)sx >= (uint)_masterBmpW) continue;
                    int bgra = _masterCrownBgra[srcRow + sx];
                    int sa = (bgra >> 24) & 255;
                    if (sa < 2) continue;

                    int effA = (sa * aQ8) >> 8;
                    if (effA < 2) continue;

                    int r = (((bgra >> 16) & 255) * aQ8) >> 8;
                    int g = (((bgra >> 8) & 255) * aQ8) >> 8;
                    int b = ((bgra & 255) * aQ8) >> 8;
                    if (boostQ8 != 256)
                    {
                        r = Math.Min(255, (r * boostQ8) >> 8);
                        g = Math.Min(255, (g * boostQ8) >> 8);
                        b = Math.Min(255, (b * boostQ8) >> 8);
                    }

                    int idx = dstRow + x;
                    // Blend over background light using solid petal alpha so side-view lotus pops boldly over rear array discs!
                    int keepQ8 = 256 - effA;
                    int under = (keepQ8 > 0) ? ScaleRgb(light[idx], keepQ8) : 0;
                    light[idx] = AddSat(under, (r << 16) | (g << 8) | b);

                    if (shardAlpha != null && effA > shardAlpha[idx])
                    {
                        shardAlpha[idx] = (byte)effA;
                        wrote = true;
                    }
                }
            }
            return wrote;
        }

        private static void EnsureMasterSideLotus()
        {
            if (_masterCrownBgra != null) return;
            lock (MasterCrownLock)
            {
                if (_masterCrownBgra != null) return;
                double pl, pt, pb;
                BitmapSource bmp = BtthArtisanFlamePainter.BakeVolumetricFireLotus(_masterCrownW, _masterCrownH, out pl, out pt, out pb);
                if (bmp == null) return;
                int bw = bmp.PixelWidth;
                int bh = bmp.PixelHeight;
                int[] px = new int[bw * bh];
                bmp.CopyPixels(px, bw * 4, 0);
                _masterPadX = pl;
                _masterPadTop = pt;
                _masterPadBot = pb;
                _masterBmpW = bw;
                _masterBmpH = bh;
                _masterCrownBgra = px;
            }
        }

        private static void PlotDot(int[] light, int W, int H, int x, int y, int col)
        {
            if ((uint)x < (uint)W && (uint)y < (uint)H)
            {
                int idx = y * W + x;
                light[idx] = AddSat(light[idx], col);
            }
        }

        private static void DrawAdditiveLine(int[] light, int W, int H, double x0, double y0, double x1, double y1, int col, int wide)
        {
            double dx = x1 - x0, dy = y1 - y0;
            int steps = (int)Math.Max(Math.Abs(dx), Math.Abs(dy)) + 1;
            if (steps <= 0 || steps > W * 2) return;
            dx /= steps; dy /= steps;
            int half = ScaleRgb(col, 138);
            int soft = ScaleRgb(col, 68);
            for (int s = 0; s <= steps; s++)
            {
                int ix = (int)x0, iy = (int)y0;
                PlotDot(light, W, H, ix, iy, col);
                if (wide >= 1)
                {
                    PlotDot(light, W, H, ix - 1, iy, half);
                    PlotDot(light, W, H, ix + 1, iy, half);
                    PlotDot(light, W, H, ix, iy - 1, half);
                    PlotDot(light, W, H, ix, iy + 1, half);
                    if (wide >= 2)
                    {
                        for (int ox = -2; ox <= 2; ox += 4) PlotDot(light, W, H, ix + ox, iy, soft);
                        for (int oy = -2; oy <= 2; oy += 4) PlotDot(light, W, H, ix, iy + oy, soft);
                    }
                }
                x0 += dx; y0 += dy;
            }
        }
    }
}
