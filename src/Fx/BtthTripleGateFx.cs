using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    /// <summary>
    /// Shared per-frame Fire Lotus pose sampled identically by the lotus renderer,
    /// back/front triple-gate occlusion splitter, wake comet resampler, and landing handoff.
    /// All coordinates are in stage buffer pixels (W x H).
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
        public double SideViewBlend; // 0 = full 3D aerial lotus, 1 = seated side-profile crown
        public double Speed;
    }

    /// <summary>
    /// Per-stage frame timing breakdown for performance profiling (Section 09 &amp; 12).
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
    /// Triple Seal Gates (三重焰门法阵), C1 piecewise cubic Hermite homing trajectory,
    /// log-diameter progressive shrinking (0.72 -> 0.46 -> 0.28 D0 -> exact Dock crown),
    /// back/front signed-depth portal occlusion, independent per-gate expanding wavefronts,
    /// and seamless 100ms side-view calyx landing handoff (v = 2.82s .. 6.40s).
    /// Preserves the existing exquisite BtthPolarArt.Sigil double-disc sequence at v = 0..2.82s untouched.
    /// </summary>
    public sealed class BtthTripleGateFx
    {
        public const double EntryVSec = 2.82;
        public const double Gate1VSec = 3.24;
        public const double Gate2VSec = 3.86;
        public const double Gate3VSec = 4.56;
        public const double ArriveVSec = 6.30;
        public const double HandoffEndVSec = 6.40;

        public const int GateCount = 3;
        private const double PI = Math.PI;
        private const double TAU = 2.0 * Math.PI;

        private static readonly double[] GateNominalV = new double[] { Gate1VSec, Gate2VSec, Gate3VSec };
        private static readonly double[] GateTargetRelD = new double[] { 0.72, 0.46, 0.28 };
        private static readonly double[] GateAspect = new double[] { 0.46, 0.43, 0.40 };
        private static readonly double[] GateApertureMul = new double[] { 1.18, 1.16, 1.14 };
        private static readonly double[] WaveLifeSec = new double[] { 1.60, 1.15, 0.76 };
        private static readonly double[] WaveSpreadH = new double[] { 0.43, 0.35, 0.27 };
        private static readonly double[] WaveThickH = new double[] { 0.026, 0.018, 0.011 };
        private static readonly double[] WavePeakAlpha = new double[] { 0.56, 0.58, 0.62 };
        private static readonly int[] GatePrimaryRgb = new int[] { 0x1CE4FF, 0x9B6BFF, 0xFF4C22 };
        private static readonly int[] GateRimGoldRgb = new int[] { 0xFFD678, 0xF5C468, 0xFFE69A };
        private static readonly int[] GateSectionCount = new int[] { 12, 16, 8 };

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

        // Session trajectory & gate state
        private bool _initialized = false;
        private int _W = 1152;
        private int _H = 648;
        private double _p0x, _p0y, _v0x, _v0y;
        private double _d0 = 180.0;
        private double _entryAngle, _entryTilt, _entryRoll;
        private double _destX, _destY;
        private double _targetCrownW = 116.0;
        private double _targetCrownH = 48.0;

        // 5 Hermite knots: [0]=Entry(2.82), [1]=G1(3.24), [2]=G2(3.86), [3]=G3(4.56), [4]=Arrive(6.30)
        private readonly double[] _kx = new double[5];
        private readonly double[] _ky = new double[5];
        private readonly double[] _kvx = new double[5];
        private readonly double[] _kvy = new double[5];
        private readonly double[] _kt = new double[] { EntryVSec, Gate1VSec, Gate2VSec, Gate3VSec, ArriveVSec };

        // Dynamic post-Gate-3 replan state when user drags Dock mid-flight
        private bool _replanActive = false;
        private double _replanStartV = Gate3VSec;
        private double _replanP0x, _replanP0y, _replanV0x, _replanV0y;

        // Gate geometry & once-per-session crossing records
        private readonly double[] _gateNx = new double[GateCount];
        private readonly double[] _gateNy = new double[GateCount];
        private readonly double[] _gateRad = new double[GateCount];
        private readonly double[] _gateTiltAng = new double[GateCount];
        private readonly bool[] _gateHit = new bool[GateCount];
        private readonly double[] _gateHitV = new double[] { -1.0, -1.0, -1.0 };
        private double _lastSampledV = -1.0;

        // Cached side-view docked crown pixel array for seamless final-100ms same-surface blend
        private int[] _cachedCrownBgra;
        private int _cachedCrownBmpW;
        private int _cachedCrownBmpH;
        private double _cachedCrownPadX;
        private double _cachedCrownPadTop;
        private double _cachedCrownPadBot;
        private double _cachedForW = -1.0;
        private double _cachedForH = -1.0;

        public bool IsInitialized { get { return _initialized; } }
        public double EntryDiameter { get { return _d0; } }
        public double TargetCrownW { get { return _targetCrownW; } }
        public double TargetCrownH { get { return _targetCrownH; } }
        public double PostGate3Distance
        {
            get
            {
                double dx = _kx[4] - _kx[3];
                double dy = _ky[4] - _ky[3];
                return Math.Sqrt(dx * dx + dy * dy);
            }
        }

        public bool IsGateHit(int idx) { return (idx >= 0 && idx < GateCount) && _gateHit[idx]; }
        public double GetGateHitTime(int idx) { return (idx >= 0 && idx < GateCount) ? _gateHitV[idx] : -1.0; }
        public Point GetGateCenter(int idx) { return (idx >= 0 && idx < GateCount) ? new Point(_kx[idx + 1], _ky[idx + 1]) : new Point(0, 0); }
        public double GetGateRadius(int idx) { return (idx >= 0 && idx < GateCount) ? _gateRad[idx] : 0.0; }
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
        /// Initializes the 3-gate corridor &amp; C1 Hermite trajectory from exact v=2.82s upstream pose &amp; velocity
        /// to the real Dock top-center calyx anchor (destX, destY) and real cached crown dimensions.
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

            BuildCorridorAndTangents();
            _initialized = true;
        }

        private double _corridorDirX = 1.0;

        private void BuildCorridorAndTangents()
        {
            double dx = _destX - _p0x;
            double dy = _destY - _p0y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            double dirX = (dist > 1.0) ? (dx / dist) : 0.0;
            double dirY = (dist > 1.0) ? (dy / dist) : 1.0;

            // Sweep direction: left-to-right triad matching 三重焰门莲舞.png (auto-mirrors if Dock sits far right!)
            double sweepDir = (_destX > _W * 0.68) ? -1.0 : 1.0;
            _corridorDirX = sweepDir;

            _kx[0] = _p0x;
            _ky[0] = _p0y;
            _kx[4] = _destX;
            _ky[4] = _destY;

            // Three cleanly separated 3D perspective gates stepping monotonically away from P0 so:
            // - All 3 gates are 100% distinct & countable side-by-side with zero overlap and zero edge clipping
            // - Post-Gate-3 return curve always has >= 0.22*H visible scenic homing flight to real Dock anchor A!
            double[] stepXFrac = new double[] { 0.075, 0.235, 0.375 };
            double[] targetYFrac = new double[] { 0.39, 0.45, 0.52 };
            double[] maxRadH = new double[] { 0.245, 0.185, 0.135 };

            for (int i = 0; i < GateCount; i++)
            {
                if (_gateHit[i]) continue; // Never move already-crossed gates on live target update!

                double gx = _p0x + sweepDir * (_W * stepXFrac[i]);
                double gy = _H * targetYFrac[i];
                if (_destY < _H * 0.35)
                {
                    // Top-docked conveyor: drop gate triad slightly lower so final swoop arcs gracefully UP to top Dock!
                    gy = _H * (0.56 - 0.04 * i);
                }

                // Keep gates cleanly inside visible stage with safe margins so finials never clip!
                gx = Math.Max(_W * 0.12, Math.Min(_W * 0.88, gx));
                gy = Math.Max(_H * 0.24, Math.Min(_H * 0.72, gy));

                // Ensure Gate 3 retains >= 0.22*H visible flight distance to real Dock anchor A!
                if (i == 2)
                {
                    double remDx = _destX - gx;
                    double remDy = _destY - gy;
                    double remD = Math.Sqrt(remDx * remDx + remDy * remDy);
                    double minRem = _H * 0.22;
                    if (remD < minRem)
                    {
                        double pushX = (remD > 1.0) ? (-remDx / remD) : sweepDir * 0.65;
                        double pushY = (remD > 1.0) ? (-remDy / remD) : -0.76;
                        if (_destY > _H * 0.5) pushY = Math.Min(pushY, -0.65);
                        double plen = Math.Sqrt(pushX * pushX + pushY * pushY);
                        gx = Math.Max(_W * 0.13, Math.Min(_W * 0.87, _destX + (pushX / plen) * minRem));
                        gy = Math.Max(_H * 0.22, Math.Min(_H * 0.72, _destY + (pushY / plen) * minRem));
                    }
                }

                _kx[i + 1] = gx;
                _ky[i + 1] = gy;
            }

            // Compute C1 continuous Hermite tangents at all 5 knots
            _kvx[0] = _v0x;
            _kvy[0] = _v0y;
            _kvx[4] = 0.0; // Stationary Dock target velocity (V_dock = 0)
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

                // Gate 3 exits with gentle forward-downward arc momentum before sweeping gracefully back to Dock
                if (k == 3)
                {
                    vx = chordPrevX * 0.35 + chordNextX * 0.65;
                    vy = chordPrevY * 0.30 + chordNextY * 0.70;
                }
                else
                {
                    double nx = _kx[k + 1] - _kx[k];
                    double ny = _ky[k + 1] - _ky[k];
                    double nLen = Math.Sqrt(nx * nx + ny * ny);
                    if (nLen > 1.0)
                    {
                        double ux = nx / nLen, uy = ny / nLen;
                        double proj = vx * ux + vy * uy;
                        double minProj = (nLen / dtNext) * 0.48;
                        if (proj < minProj)
                        {
                            vx += (minProj - proj) * ux;
                            vy += (minProj - proj) * uy;
                        }
                        double maxSpd = Math.Max(nLen / dtNext, Math.Sqrt(chordPrevX * chordPrevX + chordPrevY * chordPrevY)) * 1.38;
                        double spd = Math.Sqrt(vx * vx + vy * vy);
                        if (spd > maxSpd && spd > 1e-4)
                        {
                            double s = maxSpd / spd;
                            vx *= s;
                            vy *= s;
                        }
                    }
                }
                _kvx[k] = vx;
                _kvy[k] = vy;

                // Gate plane normal follows forward crossing vector (ensuring strict signed-distance crossing!)
                int gi = k - 1;
                double inDx = _kx[k] - _kx[k - 1];
                double inDy = _ky[k] - _ky[k - 1];
                double inLen = Math.Sqrt(inDx * inDx + inDy * inDy);
                _gateNx[gi] = (inLen > 1e-4) ? (inDx / inLen) : dirX;
                _gateNy[gi] = (inLen > 1e-4) ? (inDy / inLen) : dirY;
                _gateTiltAng[gi] = Math.Atan2(_gateNy[gi], _gateNx[gi]);

                // Inner clear aperture = 1.18 / 1.16 / 1.14 x lotus radius at crossing, capped cleanly inside screen height!
                double midDia = EvalDiameterAtV(GateNominalV[gi]);
                _gateRad[gi] = Math.Min(_H * maxRadH[gi], Math.Max(26.0, (midDia * 0.5) * GateApertureMul[gi]));
            }
        }

        /// <summary>
        /// Dynamically updates live Dock anchor during flight without rewinding crossed gates.
        /// If the Dock moved after Gate 3, cleanly replans the remaining Hermite arc from current (pos, vel).
        /// </summary>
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
                // Capture current exact live pose & velocity, then replan smooth Hermite from currentV -> ArriveVSec!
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
                BuildCorridorAndTangents();
            }
        }

        /// <summary>
        /// Smooth log-diameter progressive shrink across the 3 gates:
        /// 1.00*D0 -> 0.72*D0 (Gate 1 [3.12..3.36]) -> 0.46*D0 (Gate 2 [3.74..3.98]) -> 0.28*D0 (Gate 3 [4.44..4.68])
        /// -> smooth C1 Hermite log-transition down to exact Dock targetCrownW at v=6.30s.
        /// Never multiplies cumulatively; never clamps prematurely at Gate 3!
        /// </summary>
        public double EvalDiameterAtV(double v)
        {
            double l0 = Math.Log(_d0);
            double l1 = Math.Log(_d0 * GateTargetRelD[0]); // 0.72 * D0
            double l2 = Math.Log(_d0 * GateTargetRelD[1]); // 0.46 * D0
            double l3 = Math.Log(_d0 * GateTargetRelD[2]); // 0.28 * D0
            double lEnd = Math.Log(Math.Max(20.0, _targetCrownW));

            double logD;
            if (v <= Gate1VSec - 0.12)
            {
                logD = l0;
            }
            else if (v <= Gate1VSec + 0.12)
            {
                double u = Smooth(Gate1VSec - 0.12, Gate1VSec + 0.12, v);
                logD = l0 + (l1 - l0) * u;
            }
            else if (v <= Gate2VSec - 0.12)
            {
                logD = l1;
            }
            else if (v <= Gate2VSec + 0.12)
            {
                double u = Smooth(Gate2VSec - 0.12, Gate2VSec + 0.12, v);
                logD = l1 + (l2 - l1) * u;
            }
            else if (v <= Gate3VSec - 0.12)
            {
                logD = l2;
            }
            else if (v <= Gate3VSec + 0.12)
            {
                double u = Smooth(Gate3VSec - 0.12, Gate3VSec + 0.12, v);
                logD = l2 + (l3 - l2) * u;
            }
            else if (v < ArriveVSec)
            {
                double u = Smooth(Gate3VSec + 0.12, ArriveVSec, v);
                logD = l3 + (lEnd - l3) * u;
            }
            else
            {
                logD = lEnd;
            }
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
            if (v <= EntryVSec)
            {
                x = _kx[0]; y = _ky[0]; vx = _kvx[0]; vy = _kvy[0];
                return;
            }
            if (v >= ArriveVSec)
            {
                x = _kx[4]; y = _ky[4]; vx = 0.0; vy = 0.0;
                return;
            }
            if (_replanActive && v >= _replanStartV)
            {
                double dt = Math.Max(0.02, ArriveVSec - _replanStartV);
                double u = Clamp01((v - _replanStartV) / dt);
                EvalHermiteSegment(_replanP0x, _replanP0y, _replanV0x, _replanV0y, _kx[4], _ky[4], 0.0, 0.0, dt, u, out x, out y, out vx, out vy);
                return;
            }

            int seg = 0;
            for (int i = 0; i < 4; i++)
            {
                if (v >= _kt[i]) seg = i;
            }
            double segDt = Math.Max(0.01, _kt[seg + 1] - _kt[seg]);
            double segU = Clamp01((v - _kt[seg]) / segDt);
            EvalHermiteSegment(
                _kx[seg], _ky[seg], _kvx[seg], _kvy[seg],
                _kx[seg + 1], _ky[seg + 1], _kvx[seg + 1], _kvy[seg + 1],
                segDt, segU, out x, out y, out vx, out vy);
        }

        /// <summary>
        /// Evaluates the shared Fire Lotus pose at click-relative time v in [2.82..6.40].
        /// Pure deterministic math — safe to call for historical wake resampling or telemetry checks!
        /// </summary>
        public BtthLotusPose SamplePose(double v)
        {
            BtthLotusPose p = new BtthLotusPose();
            double cx, cy, vx, vy;
            EvalCalyxPosVelRaw(v, out cx, out cy, out vx, out vy);

            double dia = EvalDiameterAtV(v);
            double rad = dia * 0.5;
            double sideBlend = Smooth(Gate3VSec + 0.10, ArriveVSec, v);

            // Smoothly transition crown height aspect from circular 3D lotus (1.0) -> seated 2.4:1 side-view crown!
            double dockedAspect = _targetCrownH / Math.Max(1.0, _targetCrownW);
            double curAspect = 1.0 + (dockedAspect - 1.0) * sideBlend;
            double cw = dia;
            double ch = Math.Max(10.0, dia * curAspect);

            // Calyx point lands EXACTLY on A=(destX, destY); lotus center rises smoothly above calyx as it pitches upright!
            double calyxOffset = ch * 0.48 * sideBlend;
            p.CalyxX = cx;
            p.CalyxY = cy;
            p.CenterX = cx;
            p.CenterY = cy - calyxOffset;
            p.Vx = vx;
            p.Vy = vy;
            p.Radius = rad;
            p.CrownW = cw;
            p.CrownH = ch;
            p.SideViewBlend = sideBlend;
            p.Speed = Math.Sqrt(vx * vx + vy * vy);

            // Continuous spin angle + quick pitch relaxation from flat entry disc into lush 3D lotus bloom through all 3 gates!
            double settle = Smooth(Gate3VSec, ArriveVSec, v);
            double bloomPitch = Smooth(EntryVSec, Gate1VSec + 0.08, v);
            p.Angle = _entryAngle + (v - EntryVSec) * 0.92 * (1.0 - 0.65 * settle);
            double midTilt = 0.42 * (1.0 - settle);
            p.Tilt = _entryTilt * (1.0 - bloomPitch) + midTilt * bloomPitch;
            p.Roll = _entryRoll * (1.0 - Smooth(EntryVSec, Gate2VSec, v));
            return p;
        }

        /// <summary>
        /// Advances per-session monotonic signed-distance gate crossing detection between prevV and curV.
        /// Guarantees strict 1->2->3 ordering, once-only firing per gate, and multi-gate catchup if frames drop!
        /// </summary>
        public void AdvanceGateCrossings(double curV)
        {
            if (!_initialized) return;
            double prevV = (_lastSampledV < EntryVSec) ? EntryVSec : _lastSampledV;
            if (curV < prevV)
            {
                _lastSampledV = curV;
                return;
            }

            for (int i = 0; i < GateCount; i++)
            {
                if (_gateHit[i]) continue;
                // Enforce strict 1 -> 2 -> 3 order
                if (i > 0 && !_gateHit[i - 1]) break;

                double sdPrev = SignedDistToGate(i, prevV);
                double sdCur = SignedDistToGate(i, curV);

                if ((sdPrev <= 0.0 && sdCur > 0.0) || curV >= GateNominalV[i])
                {
                    // Exact crossing time via 8-iteration bisection on [prevV, curV]
                    double lo = prevV;
                    double hi = curV;
                    if (sdPrev <= 0.0 && sdCur > 0.0)
                    {
                        for (int b = 0; b < 8; b++)
                        {
                            double mid = 0.5 * (lo + hi);
                            if (SignedDistToGate(i, mid) <= 0.0) lo = mid;
                            else hi = mid;
                        }
                        _gateHitV[i] = 0.5 * (lo + hi);
                    }
                    else
                    {
                        _gateHitV[i] = GateNominalV[i];
                    }
                    _gateHit[i] = true;
                }
            }
            _lastSampledV = curV;
        }

        public double SignedDistToGate(int gateIdx, double v)
        {
            double x, y, vx, vy;
            EvalCalyxPosVelRaw(v, out x, out y, out vx, out vy);
            return (x - _kx[gateIdx + 1]) * _gateNx[gateIdx] + (y - _ky[gateIdx + 1]) * _gateNy[gateIdx];
        }

        /// <summary>
        /// Computes subtle damped camera shake strictly on Gate 1 (2px) &amp; Gate 3 (3px), decay tau=0.045s,
        /// strictly zeroed before landing (v >= 5.20s) and never applied to the real Dock anchor.
        /// </summary>
        public void GetCameraShake(double v, int qualityTier, out double ox, out double oy)
        {
            ox = 0.0;
            oy = 0.0;
            if (qualityTier >= 2 || v >= 5.20) return;

            double scale = _H / 648.0;
            if (_gateHit[0] && _gateHitV[0] > 0.0)
            {
                double dt = v - _gateHitV[0];
                if (dt >= 0.0 && dt < 0.25)
                {
                    double amp = 2.0 * scale * Math.Exp(-dt / 0.045);
                    ox += amp * Math.Sin(dt * 118.0);
                    oy += amp * 0.7 * Math.Cos(dt * 96.0);
                }
            }
            if (_gateHit[2] && _gateHitV[2] > 0.0)
            {
                double dt = v - _gateHitV[2];
                if (dt >= 0.0 && dt < 0.28)
                {
                    double amp = 3.0 * scale * Math.Exp(-dt / 0.045);
                    ox += amp * Math.Sin(dt * 132.0 + 0.9);
                    oy += amp * 0.75 * Math.Cos(dt * 108.0 + 0.4);
                }
            }
        }

        /// <summary>
        /// Renders the 3 carved perspective gates split cleanly by back-half (behind lotus) or front-half (in front of lotus)
        /// so the Fire Lotus visibly passes THROUGH each ring in 3D space (just like 三重焰门莲舞.png)!
        /// </summary>
        public void RenderGatesHalf(
            int[] light, byte[] shardAlpha, int W, int H,
            double v, double liveT, double camOx, double camOy,
            int qualityTier, bool drawFrontHalf, out bool wroteOcclusion)
        {
            wroteOcclusion = false;
            if (!_initialized) return;

            // Gates materialize smoothly from v=2.82..3.20 and dissolve gracefully after their wavefronts fade
            double appear = Smooth(EntryVSec, 3.16, v);
            if (appear <= 0.01) return;

            // Draw far-to-near (Gate 3 -> Gate 2 -> Gate 1) for back half, near-to-far for front half
            for (int step = 0; step < GateCount; step++)
            {
                int i = drawFrontHalf ? step : (GateCount - 1 - step);
                double gx = _kx[i + 1] + camOx;
                double gy = _ky[i + 1] + camOy;
                double rMajor = _gateRad[i];
                double rMinor = rMajor * GateAspect[i];

                // Depth fade: distant gates begin slightly softer, brighten sharply as lotus approaches & crosses, then fade cleanly!
                double distFade = 1.0 - 0.14 * i;
                double hitFade = 1.0;
                double flashBoost = 0.0;
                if (_gateHit[i] && _gateHitV[i] > 0.0)
                {
                    double post = Math.Max(0.0, v - _gateHitV[i]);
                    hitFade = 1.0 - Smooth(WaveLifeSec[i] * 0.55, WaveLifeSec[i] * 1.12, post);
                    flashBoost = Math.Exp(-post * 7.5) * 0.85;
                }
                else
                {
                    // Fade out cleanly before landing if skipped/not hit yet
                    hitFade = 1.0 - Smooth(ArriveVSec - 0.35, ArriveVSec, v);
                }

                double alpha = appear * distFade * hitFade;
                if (alpha <= 0.02) continue;

                // Upright perspective-foreshortened portal ring standing proudly across the horizontal flight corridor
                // (just like 三重焰门莲舞.png: clean vertical symmetry with subtle <= 8 deg perspective tilt!)
                double ringRot = _corridorDirX * (0.06 + 0.03 * i);
                double cr = Math.Cos(ringRot), sr = Math.Sin(ringRot);
                int sections = GateSectionCount[i];
                int primRgb = GatePrimaryRgb[i];
                int goldRgb = GateRimGoldRgb[i];
                double rimThick = Math.Max(3.2, rMajor * (0.068 - 0.008 * i));
                double spin = liveT * (0.48 + 0.18 * i) * ((i % 2 == 0) ? 1.0 : -1.0);

                // Near/foreground half vs far/background half depends cleanly on sweep direction!
                bool rightIsFront = (_corridorDirX >= 0.0);
                double angStart = (drawFrontHalf == rightIsFront) ? (-PI * 0.5) : (PI * 0.5);
                double angEnd = (drawFrontHalf == rightIsFront) ? (PI * 0.5) : (PI * 1.5);
                int segs = (qualityTier >= 2) ? 40 : 64;

                double prevX = 0, prevY = 0;
                double prevInX = 0, prevInY = 0;
                for (int s = 0; s <= segs; s++)
                {
                    double u = (double)s / segs;
                    double th = angStart + (angEnd - angStart) * u;
                    double ct = Math.Cos(th), st = Math.Sin(th);

                    // Sculpted golden flame-petal filigree silhouette along the carved portal rim (12 / 16 / 8 sections!)
                    double flute = Math.Sin(th * sections + spin);
                    double crest = Math.Pow(Math.Max(0.0, flute), 2.0);
                    double localR = 1.0 + (0.055 + 0.042 * crest) * (1.0 - 0.10 * i);
                    double lx = ct * rMinor * localR;
                    double ly = st * rMajor * localR;
                    double sx = gx + lx * cr - ly * sr;
                    double sy = gy + lx * sr + ly * cr;

                    // Inner blazing elemental-fire channel hugging the inner aperture rim (0.88x)
                    double inLx = ct * rMinor * 0.89;
                    double inLy = st * rMajor * 0.89;
                    double inSx = gx + inLx * cr - inLy * sr;
                    double inSy = gy + inLx * sr + inLy * cr;

                    if (s > 0)
                    {
                        // 1) Forged dark bronze backing ring (slimmer so molten gold filigree gleams boldly!)
                        double bodyAlpha = alpha * (drawFrontHalf ? 0.88 : 0.72);
                        int bronzeRgb = ScaleRgb(0x4E3320, (int)(bodyAlpha * 230.0));
                        DrawCarvedArcSegment(light, shardAlpha, W, H, prevX, prevY, sx, sy, rimThick * 0.86, bronzeRgb, (byte)(bodyAlpha * 185.0), out wroteOcclusion);

                        // 2) Blazing elemental fire inner ring (Cyan / Violet / Crimson) right inside the golden metalwork!
                        double elemEnergy = alpha * (0.82 + 0.24 * Math.Cos(th * 3.0 - spin) + flashBoost * 0.9);
                        int elemGlow = ScaleRgb(primRgb, Math.Min(256, (int)(elemEnergy * 246.0)));
                        int elemHot = ScaleRgb(LerpRgb(primRgb, 0xFFF8E6, 0.58), Math.Min(256, (int)(elemEnergy * 238.0)));
                        DrawAdditiveLine(light, W, H, prevInX, prevInY, inSx, inSy, elemGlow, Math.Max(1, (int)(rimThick * 0.62)));
                        DrawAdditiveLine(light, W, H, prevInX, prevInY, inSx, inSy, elemHot, 0);

                        // 3) Ornate luminous molten-gold carved filigree scrollwork wrapping the outer bevel!
                        double highlightGate = 0.82 + 0.26 * Math.Cos(th * 2.0 - 0.5) + flashBoost * 0.85;
                        double breakMask = (flute > -0.60) ? 1.0 : 0.52;
                        double goldEnergy = alpha * highlightGate * breakMask;

                        int goldOuter = ScaleRgb(LerpRgb(0xDFA042, goldRgb, 0.58 + 0.42 * crest), Math.Min(256, (int)(goldEnergy * 255.0)));
                        int goldCore = ScaleRgb(0xFFF8DF, Math.Min(256, (int)(goldEnergy * (0.68 + 0.32 * crest) * 255.0)));
                        DrawAdditiveLine(light, W, H, prevX, prevY, sx, sy, goldOuter, Math.Max(2, (int)(rimThick * 0.60)));
                        DrawAdditiveLine(light, W, H, prevX, prevY, sx, sy, goldCore, 0);

                        // 4) Outward-sweeping sculpted flame-petal barbs at crests (gives rich ornate crown silhouette!)
                        if (qualityTier <= 1 && crest > 0.76 && (s % 2 == 0))
                        {
                            double barbLen = rMajor * (0.095 - 0.012 * i);
                            double outX = ct * rMinor * 1.12;
                            double outY = st * rMajor * 1.12;
                            double bx = gx + outX * cr - outY * sr;
                            double by = gy + outX * sr + outY * cr;
                            double tangX = -st * 0.35 * barbLen;
                            double tangY = ct * 0.35 * barbLen;
                            DrawAdditiveLine(light, W, H, sx, sy, bx + tangX, by + tangY, ScaleRgb(goldRgb, (int)(goldEnergy * 225.0)), 1);
                            DrawAdditiveLine(light, W, H, bx, by, bx + tangX * 1.35, by + tangY * 1.35, ScaleRgb(primRgb, (int)(elemEnergy * 190.0)), 0);
                        }
                    }

                    // Top & Bottom sculpted 3-petal golden lotus finials on each gate (just like 三重焰门莲舞.png!)
                    if ((s == 0 || s == segs) && drawFrontHalf)
                    {
                        double dirYFin = (s == 0) ? -1.0 : 1.0;
                        double fLen = Math.Max(11.0, rMajor * 0.20);
                        StampSoftDisc(light, W, H, sx, sy, fLen * 1.05, ScaleRgb(primRgb, (int)(alpha * 135.0)), 0.85);
                        // Center pointed golden finial petal + 2 flared side petals
                        int fGold = ScaleRgb(goldRgb, (int)(alpha * 248.0));
                        int fHot = ScaleRgb(0xFFF8DF, (int)(alpha * 255.0));
                        DrawAdditiveLine(light, W, H, sx, sy, sx, sy + dirYFin * fLen, fGold, 2);
                        DrawAdditiveLine(light, W, H, sx, sy, sx, sy + dirYFin * fLen * 0.85, fHot, 0);
                        DrawAdditiveLine(light, W, H, sx, sy, sx - fLen * 0.56, sy + dirYFin * fLen * 0.62, fGold, 1);
                        DrawAdditiveLine(light, W, H, sx, sy, sx + fLen * 0.56, sy + dirYFin * fLen * 0.62, fGold, 1);
                        StampSoftDisc(light, W, H, sx, sy, fLen * 0.38, fHot, 0.95);
                    }

                    prevX = sx;
                    prevY = sy;
                    prevInX = inSx;
                    prevInY = inSy;
                }

                // Subtle inner carved rune shimmer ring (reusing our exquisite gold-cyan rune aura inside the aperture!)
                if (!drawFrontHalf && qualityTier <= 1)
                {
                    int runeSegs = 28;
                    double rIn = 0.84;
                    double pRx = 0, pRy = 0;
                    for (int s = 0; s <= runeSegs; s++)
                    {
                        double th = (s / (double)runeSegs) * TAU;
                        double lx = Math.Cos(th) * rMinor * rIn;
                        double ly = Math.Sin(th) * rMajor * rIn;
                        double sx = gx + lx * cr - ly * sr;
                        double sy = gy + lx * sr + ly * cr;
                        if (s > 0 && (s % 2 == 0))
                        {
                            double pulse = 0.40 + 0.38 * Math.Sin(th * sections - spin * 1.6) + flashBoost * 0.6;
                            int rc = ScaleRgb(LerpRgb(primRgb, goldRgb, 0.5), Math.Min(256, (int)(alpha * pulse * 140.0)));
                            DrawAdditiveLine(light, W, H, pRx, pRy, sx, sy, rc, 0);
                        }
                        pRx = sx;
                        pRy = sy;
                    }
                }
            }
        }

        /// <summary>
        /// Renders each gate's independent expanding wavefront (fixed at its gate center with its own age!)
        /// plus up to 48 arc sparks per gate (total <= 144). Uses scanline-split annular band &amp; precomputed LUTs!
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
                double rad = _gateRad[i] * 0.82 + WaveSpreadH[i] * H * spread;
                double bandHalf = WaveThickH[i] * H * (1.0 - 0.42 * age);
                double env = WavePeakAlpha[i] * Smooth(0.0, 0.06, age) * Math.Pow(1.0 - age, 1.5);
                if (env <= 0.01) continue;

                int crestRgb = (i == 0) ? 0xD8F4FF : ((i == 1) ? 0xE2C8FF : 0xFFF4D0);
                int trailRgb = GatePrimaryRgb[i];
                bool chromaSplit = (qualityTier == 0);
                bool narrowBlade = (i == 2); // Gate 3 brightest on 1/3 forward arc!
                double bladeCenterAng = _gateTiltAng[i];

                // Fast scanline-split annular ring (skips interior hole completely!)
                RenderFastAnnularWave(
                    light, W, H, gx, gy,
                    rad, rad * 0.92, bandHalf, env,
                    liveT * (1.2 + 0.3 * i),
                    crestRgb, trailRgb, chromaSplit, narrowBlade, bladeCenterAng);

                // Up to 48 sparks per gate (L0=48, L1=32, L2=16) pushed cleanly outward along wavefront!
                int sCount = (qualityTier == 0) ? 48 : ((qualityTier == 1) ? 32 : 16);
                totalSparks += sCount;
                double invAge = 1.0 - age;
                double sparkFade = 0.78 * invAge * invAge * Smooth(0.0, 0.08, age);
                for (int k = 0; k < sCount; k++)
                {
                    double h1 = Frac(Math.Sin((i * 97.3 + k * 19.7) * 1.37) * 43758.5453);
                    double h2 = Frac(Math.Sin((i * 53.1 + k * 31.3) * 1.91) * 24634.6345);
                    double ang = (k / (double)sCount) * TAU + (h1 - 0.5) * 0.16 + 0.25 * age * ((i % 2 == 0) ? 1.0 : -1.0);
                    double rS = rad * (0.94 + 0.12 * h2);
                    double px = gx + Math.Cos(ang) * rS;
                    double py = gy + Math.Sin(ang) * rS * 0.92;
                    int col = ScaleRgb(LerpRgb(crestRgb, trailRgb, h1 * 0.65), Math.Min(256, (int)(sparkFade * (0.65 + 0.35 * h2) * 256.0)));
                    if (k % 3 == 0 && qualityTier <= 1)
                    {
                        double len = (6.0 + 14.0 * h2) * invAge * (H / 648.0);
                        DrawAdditiveLine(light, W, H, px - Math.Cos(ang) * len, py - Math.Sin(ang) * len * 0.92, px, py, col, 0);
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
        /// Shared by both Wait shockwaves and Triple Gate wavefronts!
        /// </summary>
        public static void RenderFastAnnularWave(
            int[] light, int W, int H,
            double cx, double cy, double rx, double ry, double bandHalf, double intensity,
            double phase, int crestRgb, int trailRgb, bool chromaSplit,
            bool arcFocused, double arcCenterAng)
        {
            if (intensity <= 0.01 || rx < 8.0 || ry < 8.0 || bandHalf < 1.2) return;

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

                    // Compute inner empty hole span to SKIP cleanly!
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

                    // Process either 1 continuous strip (top/bottom caps) or 2 split strips (left & right arcs)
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
                            if (absSharp < 3.99)
                            {
                                int li = (int)(absSharp * (511.0 / 4.0));
                                crest = WaveCrestLut[li];
                            }

                            double trail = 0.0;
                            if (dist <= 0.04)
                            {
                                double absTr = Math.Abs(dist + trailShift) * trailInv;
                                if (absTr < 3.49)
                                {
                                    int ti = (int)(absTr * (511.0 / 3.5));
                                    trail = WaveTrailLut[ti];
                                }
                            }

                            if (crest + trail < 0.014) continue;

                            // Fast octant-approx angle index [0..255] without calling Math.Atan2 per pixel!
                            int aIdx = FastAngle256(dxN, dyN);
                            int wIdx = (aIdx + phaseOff) & 255;
                            double fWave = 0.66 + 0.22 * AzSin12Lut[wIdx] + 0.15 * AzCos7Lut[(aIdx - phaseOff) & 255];

                            if (arcFocused)
                            {
                                int dAng = Math.Abs(((aIdx - arcCenterIdx + 128) & 255) - 128);
                                // Brightest along 1/3 forward arc (dAng <= 42), soft whisper elsewhere
                                double arcMul = (dAng <= 42) ? (1.0 - (dAng / 42.0) * 0.35) : 0.28;
                                fWave *= arcMul;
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
                                    // Subtle 1px cold/warm edge dispersion strictly along wavefront crest!
                                    int shift = (dxN >= 0.0) ? 1 : -1;
                                    int nx = x + shift;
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
            // Accurate ~0.2 deg polynomial atan approximation on [0..1]
            double r = ((-0.0464964749 * s + 0.15931422) * s - 0.327622764) * s * a + a;
            if (ay > ax) r = 1.57079637 - r;
            if (x < 0.0) r = 3.14159274 - r;
            if (y < 0.0) r = -r;
            int idx = (int)((r + PI) * (256.0 / TAU));
            return idx & 255;
        }

        /// <summary>
        /// Renders the same-trajectory wake tail (up to 0.20s historical sampling, smoothly fading out in final 120ms).
        /// </summary>
        public int RenderTrajectoryWake(
            int[] light, int W, int H,
            double v, double liveT, double camOx, double camOy,
            int qualityTier, double[,] rnd)
        {
            if (!_initialized || qualityTier >= 3 || v <= EntryVSec + 0.02 || v >= ArriveVSec) return 0;

            double tailFade = Smooth(EntryVSec, EntryVSec + 0.14, v) * (1.0 - Smooth(ArriveVSec - 0.12, ArriveVSec, v));
            if (tailFade <= 0.01) return 0;

            // Luminous twin golden-cyan trajectory energy thread curving along the exact Hermite wake (like 三重焰门莲舞.png!)
            int ribSteps = (qualityTier == 0) ? 26 : 16;
            double ribSpan = Math.Min(0.46, v - EntryVSec);
            if (ribSpan > 0.03)
            {
                double pxA = 0, pyA = 0, pxB = 0, pyB = 0;
                for (int s = 0; s <= ribSteps; s++)
                {
                    double u = (double)s / ribSteps;
                    double sv = v - ribSpan * u;
                    BtthLotusPose rp = SamplePose(sv);
                    double sway = Math.Sin(u * 9.5 - liveT * 6.5) * Math.Min(10.0, rp.Radius * 0.18) * (0.25 + 0.75 * u);
                    double ax = rp.CenterX + camOx;
                    double ay = rp.CenterY + camOy + sway;
                    double bx = rp.CenterX + camOx - sway * 0.45;
                    double by = rp.CenterY + camOy - sway * 0.85;
                    if (s > 0)
                    {
                        double fade = (1.0 - u) * (1.0 - u * 0.45) * tailFade;
                        int gCol = ScaleRgb(LerpRgb(0xFFF0B8, 0xFF9438, u), Math.Min(256, (int)(fade * 215.0)));
                        int cCol = ScaleRgb(LerpRgb(0x4CE4FF, 0x9B6BFF, u), Math.Min(256, (int)(fade * 175.0)));
                        DrawAdditiveLine(light, W, H, pxA, pyA, ax, ay, gCol, (u < 0.35 && qualityTier == 0) ? 1 : 0);
                        DrawAdditiveLine(light, W, H, pxB, pyB, bx, by, cCol, 0);
                    }
                    pxA = ax; pyA = ay; pxB = bx; pyB = by;
                }
            }

            int count = (qualityTier == 0) ? 220 : ((qualityTier == 1) ? 132 : 64);
            for (int j = 0; j < count; j++)
            {
                double u = Frac(1.85 * liveT + rnd[j, 0]);
                double sampleV = Math.Max(EntryVSec, v - 0.20 * u);
                BtthLotusPose hp = SamplePose(sampleV);
                double spread = hp.Radius * (0.28 + 0.68 * u);
                int dx = (int)(hp.CenterX + camOx + (rnd[j, 1] - 0.5) * spread);
                int dy = (int)(hp.CenterY + camOy + (rnd[j, 2] - 0.5) * spread);
                int col = (j % 3 == 0) ? 0x60CAFF : ((j % 3 == 1) ? 0xF97938 : 0xFFD073);
                double a = (1.0 - u) * (1.0 - u) * tailFade;
                int scaled = ScaleRgb(col, Math.Min(256, (int)(a * 238.0)));
                PlotDot(light, W, H, dx, dy, scaled);
                if (qualityTier == 0 && j % 5 == 0)
                {
                    int soft = ScaleRgb(scaled, 140);
                    PlotDot(light, W, H, dx + 1, dy, soft);
                    PlotDot(light, W, H, dx, dy + 1, soft);
                }
            }
            return count;
        }

        /// <summary>
        /// Stamps the exact cached side-profile volumetric Fire Lotus (BtthArtisanFlamePainter.BakeVolumetricFireLotus)
        /// directly onto the stage buffer at the live pose calyx during final descent &amp; 100ms handoff,
        /// ensuring ZERO double-lotus ghosting and pixel-exact calyx/size alignment with BtthDockedDecorElement!
        /// </summary>
        public bool StampSeatedCrownIntoBuffer(
            int[] light, byte[] shardAlpha, int W, int H,
            BtthLotusPose pose, double camOx, double camOy, double alpha)
        {
            if (alpha <= 0.01 || pose.CrownW < 16.0 || pose.CrownH < 8.0) return false;
            EnsureSeatedCrownRaster();
            if (_cachedCrownBgra == null || _cachedCrownBmpW <= 0 || _cachedCrownBmpH <= 0) return false;

            double scaleX = pose.CrownW / Math.Max(1.0, _targetCrownW);
            double scaleY = pose.CrownH / Math.Max(1.0, _targetCrownH);
            double drawW = (_targetCrownW + _cachedCrownPadX * 2.0) * scaleX;
            double drawH = (_targetCrownH + _cachedCrownPadTop + _cachedCrownPadBot) * scaleY;

            // Exact alignment with BtthDockedDecorElement:
            // Top-left relative to calyx (pose.CalyxX, pose.CalyxY) is (-drawW/2, -(_targetCrownH + padTop)*scaleY)!
            double dstX0 = pose.CalyxX + camOx - drawW * 0.5;
            double dstY0 = pose.CalyxY + camOy - (_targetCrownH + _cachedCrownPadTop) * scaleY;

            int x0 = Math.Max(0, (int)Math.Floor(dstX0));
            int x1 = Math.Min(W - 1, (int)Math.Ceiling(dstX0 + drawW));
            int y0 = Math.Max(0, (int)Math.Floor(dstY0));
            int y1 = Math.Min(H - 1, (int)Math.Ceiling(dstY0 + drawH));
            if (x0 > x1 || y0 > y1) return false;

            int aQ8 = Math.Min(256, Math.Max(0, (int)(alpha * 256.0)));
            double invW = _cachedCrownBmpW / Math.Max(1.0, drawW);
            double invH = _cachedCrownBmpH / Math.Max(1.0, drawH);
            bool wrote = false;

            for (int y = y0; y <= y1; y++)
            {
                int sy = (int)((y - dstY0) * invH);
                if ((uint)sy >= (uint)_cachedCrownBmpH) continue;
                int srcRow = sy * _cachedCrownBmpW;
                int dstRow = y * W;
                for (int x = x0; x <= x1; x++)
                {
                    int sx = (int)((x - dstX0) * invW);
                    if ((uint)sx >= (uint)_cachedCrownBmpW) continue;
                    int px = _cachedCrownBgra[srcRow + sx];
                    int sa = (px >> 24) & 255;
                    if (sa <= 2) continue;

                    int effA = (sa * aQ8) >> 8;
                    if (effA <= 0) continue;
                    int idx = dstRow + x;
                    int under = ScaleRgb(light[idx], 256 - effA);
                    light[idx] = AddSat(under, ScaleRgb(px & 0xFFFFFF, aQ8));
                    if (shardAlpha != null && effA > shardAlpha[idx])
                    {
                        shardAlpha[idx] = (byte)effA;
                        wrote = true;
                    }
                }
            }
            return wrote;
        }

        private void EnsureSeatedCrownRaster()
        {
            if (_cachedCrownBgra != null && Math.Abs(_cachedForW - _targetCrownW) < 1.0 && Math.Abs(_cachedForH - _targetCrownH) < 1.0)
            {
                return;
            }
            _cachedForW = _targetCrownW;
            _cachedForH = _targetCrownH;
            try
            {
                BitmapSource bmp = BtthArtisanFlamePainter.BakeVolumetricFireLotus(
                    _targetCrownW, _targetCrownH,
                    out _cachedCrownPadX, out _cachedCrownPadTop, out _cachedCrownPadBot);
                if (bmp == null) return;
                _cachedCrownBmpW = bmp.PixelWidth;
                _cachedCrownBmpH = bmp.PixelHeight;
                int[] pix = new int[_cachedCrownBmpW * _cachedCrownBmpH];
                bmp.CopyPixels(pix, _cachedCrownBmpW * 4, 0);
                _cachedCrownBgra = pix;
            }
            catch (Exception ex)
            {
                AppLog.Swallow(ex, "BtthTripleGateFx.CrownBake");
            }
        }

        private static void DrawCarvedArcSegment(
            int[] light, byte[] shardAlpha, int W, int H,
            double x0, double y0, double x1, double y1,
            double thickness, int rgb, byte occAlpha, out bool wroteOcc)
        {
            wroteOcc = false;
            double dx = x1 - x0, dy = y1 - y0;
            int steps = (int)Math.Max(Math.Abs(dx), Math.Abs(dy)) + 1;
            if (steps <= 0 || steps > W * 2) return;
            dx /= steps; dy /= steps;
            int rad = Math.Max(1, (int)Math.Round(thickness * 0.5));
            int keepQ8 = 256 - occAlpha;
            for (int s = 0; s <= steps; s++)
            {
                int cx = (int)x0, cy = (int)y0;
                for (int oy = -rad; oy <= rad; oy++)
                {
                    int py = cy + oy;
                    if ((uint)py >= (uint)H) continue;
                    int row = py * W;
                    for (int ox = -rad; ox <= rad; ox++)
                    {
                        if (ox * ox + oy * oy > rad * rad + 1) continue;
                        int px = cx + ox;
                        if ((uint)px >= (uint)W) continue;
                        int idx = row + px;
                        light[idx] = AddSat(ScaleRgb(light[idx], keepQ8), rgb);
                        if (shardAlpha != null && occAlpha > shardAlpha[idx])
                        {
                            shardAlpha[idx] = occAlpha;
                            wroteOcc = true;
                        }
                    }
                }
                x0 += dx; y0 += dy;
            }
        }

        private static void DrawAdditiveLine(int[] light, int W, int H, double ax, double ay, double bx, double by, int col, int wide)
        {
            double u = bx - ax, v = by - ay;
            int n = (int)Math.Max(Math.Abs(u), Math.Abs(v)) + 1;
            if (n <= 0 || n > W * 2) return;
            u /= n; v /= n;
            int half = ScaleRgb(col, 112);
            for (int i = 0; i <= n; i++)
            {
                int x = (int)ax, y = (int)ay;
                PlotDot(light, W, H, x, y, col);
                if (wide > 0)
                {
                    PlotDot(light, W, H, x - 1, y, half);
                    PlotDot(light, W, H, x + 1, y, half);
                    PlotDot(light, W, H, x, y - 1, half);
                    PlotDot(light, W, H, x, y + 1, half);
                }
                ax += u; ay += v;
            }
        }

        private static void StampSoftDisc(int[] light, int W, int H, double cx, double cy, double rad, int col, double intensity)
        {
            if (rad < 1.0 || intensity <= 0.01) return;
            int x0 = Math.Max(0, (int)(cx - rad)), x1 = Math.Min(W - 1, (int)(cx + rad));
            int y0 = Math.Max(0, (int)(cy - rad)), y1 = Math.Min(H - 1, (int)(cy + rad));
            double invR = 1.0 / rad;
            for (int y = y0; y <= y1; y++)
            {
                double dy = (y - cy) * invR;
                double py2 = 1.0 - dy * dy;
                if (py2 <= 0.0) continue;
                int row = y * W;
                for (int x = x0; x <= x1; x++)
                {
                    double dx = (x - cx) * invR;
                    double k = py2 - dx * dx;
                    if (k > 0.0)
                    {
                        int g = Math.Min(256, (int)(256.0 * intensity * k * k));
                        if (g > 0) light[row + x] = AddSat(light[row + x], ScaleRgb(col, g));
                    }
                }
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
    }
}
