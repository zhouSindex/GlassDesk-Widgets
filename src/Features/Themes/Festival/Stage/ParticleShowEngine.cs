using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    // Cinema-grade pure C# 5.0 HDR additive-glow WriteableBitmap 3D particle & 9-phase storyboard engine.
    // Features:
    //  - Pure elapsed-driven 9-phase state machine (deterministic 30fps preview & live playback)
    //  - Fixed-point 4.12 HDR accumulator + precomputed LUT tone map + 64x64 blue-noise dithering
    //  - 1/4-res separable Gaussian bloom + 8-tap radial solar god-rays + true negative-alpha Black Sun occlusion
    //  - Text-phase dark scrim + outline/shadow mask + particle avoidance for razor-sharp legibility
    //  - Zero-GC pooled FireworkSpark[] & Meteor[] arrays + 3-tier EMA auto-downgrade (never culls text particles)
    public sealed partial class ParticleShowEngine
    {
        private const byte FlagBallistic = 1;
        private const byte FlagRevealed = 2;
        private const byte FlagCoronalRain = 4;

        private struct Particle
        {
            public double X, Y;
            public double Vx, Vy;
            public double Sx, Sy, Sz;
            public double P0, P1, P2;
            public int Role;
            public double Tx, Ty;
            public bool HasTextTarget;
            public int R, G, B;
            public int Tr, Tg, Tb;
            public double Phase;
            public double Speed;
            public int SizeKind; // 0=5x5 small, 1=7x7 med, 2=9x9 orb, 3=13x13 star, 4=29x29 starburst, 5=17x17 soft mist
            public float Life;
            public float MaxLife;
            public float Heat;
            public byte Flags;
        }

        private struct FireworkSpark
        {
            public double X, Y, Vx, Vy;
            public double Drag, Gravity;
            public int R, G, B;
            public double Life, MaxLife;
            public double Hdr0;
            public bool IsRocket;
            public bool IsWillow;
            public double TargetY;
            public int SizeKind;
        }

        private struct Meteor
        {
            public double X, Y, Vx, Vy;
            public int R, G, B;
            public double Life, MaxLife;
            public double Hdr;
            public bool IsBolide;
        }

        private struct BurstSpec
        {
            public int Count;
            public double VMin, VMax;
            public double ConeDir, ConeHalf;
            public double Drag, Gravity;
            public double LifeMin, LifeMax;
            public double Hdr0;
            public int R, G, B;
            public int SizeKind;
            public bool IsWillow;
        }

        private static readonly int[][] FireworkPalettes = new int[][]
        {
            new int[] { 255, 224, 96 },
            new int[] { 255, 86, 68 },
            new int[] { 255, 168, 84 },
            new int[] { 255, 248, 198 },
            new int[] { 255, 118, 178 }
        };

        // Precomputed Q8 optical kernels (0..256)
        private static readonly int[] _kernSmall = BuildGaussKernel(2, 1.02);     // 5x5
        private static readonly int[] _kernMed   = BuildGaussKernel(3, 1.42);     // 7x7
        private static readonly int[] _kernLarge = BuildGaussKernel(4, 1.95);     // 9x9
        private static readonly int[] _kernStar  = BuildStarKernel(6, 0.78);      // 13x13
        private static readonly int[] _kernBurst = BuildStarburstKernel(14);      // 29x29 Diamond Ring / Star Topper
        private static readonly int[] _kernMist  = BuildGaussKernel(8, 4.10);     // 17x17 Volumetric nebula / inner corona

        // Precomputed 4096-entry HDR tone map LUT (index = m >> 4, covering 0..65535 = 0..16x linear HDR)
        // _toneScaleLut[idx]: Q15 multiplier (T(x)/x * 32768) where T(x) = 1 - exp(-x)
        // _whiteMixLut[idx]:  0..256 desaturation toward white on strong overexposure
        private static readonly ushort[] _toneScaleLut = BuildToneScaleLut();
        private static readonly byte[] _whiteMixLut = BuildWhiteMixLut();
        private static readonly byte[] _dither64 = BuildBlueNoise64();

        private readonly EasterEggShowKind _kind;
        private readonly int _bw;
        private readonly int _bh;
        private readonly int _qw;
        private readonly int _qh;
        private readonly double _originX;
        private readonly double _originY;
        private readonly Random _rng;
        private readonly bool _reducedFlash;
        private readonly bool _lockQualityL0;

        private readonly int[] _accR;
        private readonly int[] _accG;
        private readonly int[] _accB;
        private readonly int[] _pixels;
        private readonly bool[] _rowDirty;
        private readonly float[] _qR;
        private readonly float[] _qG;
        private readonly float[] _qB;
        private readonly float[] _qTmpR;
        private readonly float[] _qTmpG;
        private readonly float[] _qTmpB;
        private readonly byte[] _textMask; // 0..255 baked text dark scrim + outline + soft drop shadow

        private readonly Particle[] _parts;
        private readonly FireworkSpark[] _fwPool = new FireworkSpark[600];
        private int _fwCount = 0;
        private readonly Meteor[] _meteorPool = new Meteor[24];
        private int _meteorCount = 0;

        // 9-phase storyboard & HDR camera parameters
        private ShowPhase _phase = ShowPhase.Gather;
        private double _exposure = 1.0;
        private double _stretch = 0.0;
        private double _rayGain = 0.0;
        private double _shockR = -1.0;
        private double _flareAng = -0.66; // -38 deg upper-right Diamond Ring / CME direction
        private double _eclipseCenterX;
        private double _eclipseCenterY;
        private double _eclipseR0 = 0.0;
        private double _eclipseDarkAlpha = 0.0;
        private double _textTopY = 0.0;
        private double _textBottomY = 0.0;

        // Trigger latches (purely latched by elapsed thresholds so each event fires cleanly once)
        private bool _diamondTriggered = false;
        private bool _cmeTriggered = false;
        private bool _rainTriggered = false;
        private bool _morphBurstTriggered = false;
        private bool _treeSweepRingTriggered = false;
        private bool _dragonBreathTriggered = false;
        private bool _bolideTriggered = false;
        private double _fwCooldown = 0.0;
        private double _meteorCooldown = 0.0;
        private int _frameIdx = 0;

        // Adaptive 3-tier quality downgrade (L0=full, L1=light bloom/no rays, L2=half ambient, L3=no bloom)
        private int _quality = 0;
        private double _msEma = 3.0;
        private int _overBudgetFrames = 0;
        private double _underBudgetSec = 0.0;

        // Interactive click-to-advance state machine (off by default for deterministic RenderPreviewFrame)
        private bool _interactiveMode = false;
        private int _interactiveAct = 0; // 0 = Act 1 Scenic Hold, 1 = Act 2 Climax->Morph->Text Hold, 2 = Act 3 Scatter Exit
        private double _act1StartElapsed = 0.0;
        private double _act2StartElapsed = 0.0;
        private bool _scatterComplete = false;

        public bool InteractiveMode
        {
            get { return _interactiveMode; }
            set { _interactiveMode = value; }
        }
        public int InteractiveAct { get { return _interactiveAct; } }
        public bool IsScatterComplete { get { return _scatterComplete; } }

        public double TotalDuration { get; private set; }
        public double MorphStartTime { get; private set; }
        public double HoldStartTime { get; private set; }
        public double ScatterStartTime { get; private set; }
        public int BufferWidth { get { return _bw; } }
        public int BufferHeight { get { return _bh; } }
        public ShowPhase CurrentPhase { get { return _phase; } }
        public int QualityLevel { get { return _quality; } }
        public double LastFrameMs { get; private set; }
        public double CurrentExposure { get { return _exposure; } }

        public ParticleShowEngine(EasterEggShowKind kind, int bufW, int bufH, double originNormX, double originNormY, int seed)
            : this(kind, bufW, bufH, originNormX, originNormY, seed, false, false, 0)
        {
        }

        public ParticleShowEngine(
            EasterEggShowKind kind,
            int bufW,
            int bufH,
            double originNormX,
            double originNormY,
            int seed,
            bool reducedFlash,
            bool lockQualityL0,
            int initialQuality)
        {
            _kind = kind;
            _bw = Math.Max(320, bufW);
            _bh = Math.Max(200, bufH);
            _qw = Math.Max(64, _bw / 4);
            _qh = Math.Max(40, _bh / 4);
            _originX = originNormX * _bw;
            _originY = originNormY * _bh;
            _rng = new Random(seed);
            _reducedFlash = reducedFlash;
            _lockQualityL0 = lockQualityL0;
            _quality = lockQualityL0 ? 0 : Math.Max(0, Math.Min(3, initialQuality));

            int len = _bw * _bh;
            _accR = new int[len];
            _accG = new int[len];
            _accB = new int[len];
            _pixels = new int[len];
            _rowDirty = new bool[_bh];
            _textMask = new byte[len];

            int qLen = _qw * _qh;
            _qR = new float[qLen];
            _qG = new float[qLen];
            _qB = new float[qLen];
            _qTmpR = new float[qLen];
            _qTmpG = new float[qLen];
            _qTmpB = new float[qLen];

            _parts = new Particle[2350];
            _eclipseCenterX = _bw * 0.5;
            _eclipseCenterY = _bh * 0.50;

            TotalDuration = 10.2;
            MorphStartTime = 6.0;
            HoldStartTime = 7.2;
            ScatterStartTime = 9.0;

            if (kind == EasterEggShowKind.ChristmasTree)
            {
                InitChristmasTree();
                AssignTextTargets("Merry Christmas!", null, "Georgia", FontStyles.Italic, 0.112, 0.0, false);
            }
            else if (kind == EasterEggShowKind.SpringDragon)
            {
                InitSpringDragon();
                AssignTextTargets("新春快乐", null, "Microsoft YaHei UI", FontStyles.Normal, 0.220, 0.0, false);
            }
            else if (kind == EasterEggShowKind.StarryDayArmillary)
            {
                InitStarryDayCorona();
                // Keep Role 0 & Role 1 (560 particles) as the glowing backlit eclipsed sun hovering above CARPE DIEM!
                AssignTextTargets("CARPE DIEM", null, "Georgia", FontStyles.Normal, 0.118, 0.0, true);
            }
            else
            {
                InitStarryNightGalaxy();
                AssignTextTargets("STARRY NIGHT", null, "Georgia", FontStyles.Normal, 0.112, 0.0, false);
            }
        }

        // ==================== C7: 3-Tier EMA Auto-Downgrade (L0 / L1 / L2 / L3) ====================

        public void UpdateAdaptiveQuality(double dt, double measuredMs)
        {
            if (_lockQualityL0) return;
            _msEma = _msEma * 0.90 + measuredMs * 0.10;

            double upThreshold = (_quality == 0) ? 7.0 : ((_quality == 1) ? 10.0 : 14.0);
            if (_quality < 3 && _msEma > upThreshold)
            {
                _overBudgetFrames++;
                _underBudgetSec = 0.0;
                if (_overBudgetFrames >= 20)
                {
                    _quality++;
                    _overBudgetFrames = 0;
                }
            }
            else
            {
                _overBudgetFrames = 0;
                if (_quality > 0)
                {
                    double downThreshold = (_quality == 1) ? (7.0 * 0.70) : ((_quality == 2) ? (10.0 * 0.70) : (14.0 * 0.70));
                    if (_msEma < downThreshold)
                    {
                        _underBudgetSec += dt;
                        if (_underBudgetSec >= 2.0)
                        {
                            _quality--;
                            _underBudgetSec = 0.0;
                        }
                    }
                    else
                    {
                        _underBudgetSec = 0.0;
                    }
                }
            }
        }

        // Deterministic off-screen 30fps L0 render helper for verification & keyframe storyboards!
        public static WriteableBitmap RenderPreviewFrame(EasterEggShowKind kind, int width, int height, double targetTimeSec)
        {
            ParticleShowEngine eng = new ParticleShowEngine(kind, width, height, 0.5, 0.62, 2026, false, true, 0);
            WriteableBitmap wb = new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
            double step = 1.0 / 30.0;
            double t = 0.0;
            while (t < targetTimeSec)
            {
                t += step;
                if (t > targetTimeSec) t = targetTimeSec;
                eng.StepAndRender(step, t, 0.5, 0.5, false, 1.0, wb);
            }
            wb.Freeze();
            return wb;
        }
    }
}
