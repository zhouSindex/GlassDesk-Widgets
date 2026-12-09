using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaFontFamily = System.Windows.Media.FontFamily;
using MediaImage = System.Windows.Controls.Image;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    public enum EasterEggShowKind
    {
        CreeperBlast,
        ChristmasTree,
        SpringDragon,
        StarryDayArmillary,
        StarryNightGalaxy,
        BtthLotus
    }

    public enum ShowPhase
    {
        Gather,
        Reveal,
        Build,
        PreClimax,
        Climax,
        Burst,
        Settle,
        Morph,
        Hold,
        Scatter
    }

    internal sealed class BlastIconSnapshot
    {
        public BitmapSource Image;
        public double ScreenX;
        public double ScreenY;
        public double Width;
        public double Height;
    }

    // Zero-dependency procedural 16-bit PCM WAV synthesizer for crisp tactile Easter egg audio.
    // All sounds are lazily cached in memory and fail silently on muted/headless systems.
    internal static class EasterEggSoundSynth
    {
        private const int SampleRate = 22050;
        private static readonly Dictionary<string, byte[]> _cache = new Dictionary<string, byte[]>();
        private static SoundPlayer _player;

        public static void PlayCreeperHiss() { PlayCached("hiss", BuildCreeperHiss); }
        public static void PlayCreeperBoom() { PlayCached("boom", BuildCreeperBoom); }
        public static void PlayIconReturnPop() { PlayCached("pop", BuildReturnPop); }
        public static void PlayChristmasChime() { PlayCached("xmas", BuildChristmasChime); }
        public static void PlayDragonFirework() { PlayCached("dragon", BuildDragonFirework); }
        public static void PlayStarryDayChord() { PlayCached("sday", BuildStarryDayChord); }
        public static void PlayStarryNightChord() { PlayCached("snight", BuildStarryNightChord); }
        public static void PlayMiniSparkle() { PlayCached("spark", BuildMiniSparkle); }

        public static void StopAll()
        {
            try
            {
                if (_player != null) _player.Stop();
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
        }

        private static void PlayCached(string key, Func<byte[]> builder)
        {
            try
            {
                if (ShellNotificationGuard.IsUserBusyOrFullscreen()) return;
                double vol = RenderPerformance.EffectiveAudioVolume;
                if (vol <= 0.001) return;
                byte[] wav;
                if (!_cache.TryGetValue(key, out wav))
                {
                    wav = builder();
                    _cache[key] = wav;
                }
                byte[] playBuf = wav;
                if (vol < 0.995 && wav != null && wav.Length > 44)
                {
                    playBuf = new byte[wav.Length];
                    Buffer.BlockCopy(wav, 0, playBuf, 0, 44);
                    for (int i = 44; i + 1 < wav.Length; i += 2)
                    {
                        short s = (short)(wav[i] | (wav[i + 1] << 8));
                        int scaled = (int)Math.Round(s * vol);
                        if (scaled > 32767) scaled = 32767;
                        else if (scaled < -32768) scaled = -32768;
                        playBuf[i] = (byte)(scaled & 0xFF);
                        playBuf[i + 1] = (byte)((scaled >> 8) & 0xFF);
                    }
                }
                MemoryStream ms = new MemoryStream(playBuf, false);
                if (_player != null)
                {
                    try { _player.Stop(); _player.Dispose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
                }
                _player = new SoundPlayer(ms);
                _player.Play();
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
        }

        private static byte[] EncodeWav(short[] samples)
        {
            int dataBytes = samples.Length * 2;
            byte[] buf = new byte[44 + dataBytes];
            using (MemoryStream ms = new MemoryStream(buf))
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write(new char[] { 'R', 'I', 'F', 'F' });
                bw.Write(36 + dataBytes);
                bw.Write(new char[] { 'W', 'A', 'V', 'E' });
                bw.Write(new char[] { 'f', 'm', 't', ' ' });
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)1); // Mono
                bw.Write(SampleRate);
                bw.Write(SampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(new char[] { 'd', 'a', 't', 'a' });
                bw.Write(dataBytes);
                for (int i = 0; i < samples.Length; i++) bw.Write(samples[i]);
            }
            return buf;
        }

        private static short ClampSample(double v)
        {
            if (v > 0.98) v = 0.98;
            if (v < -0.98) v = -0.98;
            return (short)(v * 32000.0);
        }

        private static byte[] BuildCreeperHiss()
        {
            int n = (int)(SampleRate * 0.68);
            short[] s = new short[n];
            Random rng = new Random(1337);
            double prev = 0.0;
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / n;
                double white = rng.NextDouble() * 2.0 - 1.0;
                // High-pass emphasis for iconic sibilant "Tssss..."
                double hp = white - prev * 0.62;
                prev = white;
                double env = Math.Pow(t, 0.55) * (1.0 - Math.Pow(Math.Max(0.0, (t - 0.90) / 0.10), 2.0));
                double crackle = Math.Sin(i * 0.19 + t * 42.0) * 0.08;
                s[i] = ClampSample((hp * 0.24 + crackle) * env);
            }
            return EncodeWav(s);
        }

        private static byte[] BuildCreeperBoom()
        {
            int n = (int)(SampleRate * 0.92);
            short[] s = new short[n];
            Random rng = new Random(4049);
            double lp = 0.0;
            double phase = 0.0;
            for (int i = 0; i < n; i++)
            {
                double sec = (double)i / SampleRate;
                double t = (double)i / n;
                double freq = 135.0 * Math.Exp(-sec * 5.4) + 26.0;
                phase += (Math.PI * 2.0 * freq) / SampleRate;
                double sub = Math.Sin(phase) * Math.Exp(-sec * 3.8) * 0.58;

                double white = rng.NextDouble() * 2.0 - 1.0;
                double alpha = 0.18 * Math.Exp(-sec * 2.4) + 0.035;
                lp += (white - lp) * alpha;
                double roar = lp * Math.Exp(-sec * 2.7) * 1.35;
                double crack = (sec < 0.045) ? (white * (1.0 - sec / 0.045) * 0.42) : 0.0;
                double tail = (t > 0.85) ? (1.0 - (t - 0.85) / 0.15) : 1.0;
                s[i] = ClampSample((sub + roar + crack) * 0.62 * tail);
            }
            return EncodeWav(s);
        }

        private static byte[] BuildReturnPop()
        {
            int n = (int)(SampleRate * 0.22);
            short[] s = new short[n];
            double[] freqs = new double[] { 440.0, 587.33, 880.0 };
            for (int i = 0; i < n; i++)
            {
                double sec = (double)i / SampleRate;
                double v = 0.0;
                for (int k = 0; k < freqs.Length; k++)
                {
                    double dt = sec - k * 0.042;
                    if (dt < 0) continue;
                    double env = Math.Exp(-dt * 24.0) * Math.Min(1.0, dt * 260.0);
                    v += Math.Sin(Math.PI * 2.0 * freqs[k] * dt) * env * 0.18;
                }
                s[i] = ClampSample(v);
            }
            return EncodeWav(s);
        }

        private static byte[] BuildBellArpeggio(double[] freqs, double stepSec, double totalSec, double decay, double vol)
        {
            int n = (int)(SampleRate * totalSec);
            short[] s = new short[n];
            for (int i = 0; i < n; i++)
            {
                double sec = (double)i / SampleRate;
                double v = 0.0;
                for (int k = 0; k < freqs.Length; k++)
                {
                    double dt = sec - k * stepSec;
                    if (dt < 0) continue;
                    double attack = Math.Min(1.0, dt * 180.0);
                    double env = Math.Exp(-dt * decay) * attack;
                    double f = freqs[k];
                    // Celesta/bell partials (fundamental + 2nd + soft 3rd harmonic shimmer)
                    v += (Math.Sin(Math.PI * 2.0 * f * dt) * 0.68
                        + Math.Sin(Math.PI * 2.0 * f * 2.0 * dt) * Math.Exp(-dt * decay * 1.4) * 0.22
                        + Math.Sin(Math.PI * 2.0 * f * 3.0 * dt) * Math.Exp(-dt * decay * 2.1) * 0.10) * env;
                }
                double fade = (sec > totalSec - 0.12) ? Math.Max(0.0, (totalSec - sec) / 0.12) : 1.0;
                s[i] = ClampSample(v * vol * fade);
            }
            return EncodeWav(s);
        }

        private static byte[] BuildChristmasChime()
        {
            // Shimmering C-major-9 music box arpeggio
            return BuildBellArpeggio(new double[] { 523.25, 659.25, 783.99, 987.77, 1174.66, 1567.98 }, 0.075, 1.35, 3.1, 0.15);
        }

        private static byte[] BuildStarryDayChord()
        {
            // Warm celestial D-major golden fifths
            return BuildBellArpeggio(new double[] { 293.66, 440.00, 587.33, 739.99, 880.00, 1174.66 }, 0.068, 1.35, 2.7, 0.14);
        }

        private static byte[] BuildStarryNightChord()
        {
            // Dreamy crystalline E-minor-9 harp shimmer
            return BuildBellArpeggio(new double[] { 329.63, 493.88, 783.99, 1174.66, 1479.98, 1975.53 }, 0.072, 1.40, 2.6, 0.13);
        }

        private static byte[] BuildDragonFirework()
        {
            int n = (int)(SampleRate * 1.25);
            short[] s = new short[n];
            Random rng = new Random(8888);
            double phase = 0.0;
            double lp = 0.0;
            for (int i = 0; i < n; i++)
            {
                double sec = (double)i / SampleRate;
                double v = 0.0;
                // 0.00 - 0.32s: rising rocket whistle
                if (sec < 0.34)
                {
                    double wt = sec / 0.34;
                    double wf = 360.0 + wt * wt * 1120.0;
                    phase += (Math.PI * 2.0 * wf) / SampleRate;
                    double wenv = Math.Sin(wt * Math.PI) * 0.14;
                    v += Math.Sin(phase) * wenv;
                }
                // 0.30s onward: festive firework boom + sparkling golden crackles
                if (sec >= 0.30)
                {
                    double bt = sec - 0.30;
                    double white = rng.NextDouble() * 2.0 - 1.0;
                    lp += (white - lp) * 0.14;
                    double boom = Math.Sin(bt * Math.PI * 2.0 * (96.0 * Math.Exp(-bt * 5.0) + 32.0)) * Math.Exp(-bt * 4.5) * 0.36;
                    double burst = lp * Math.Exp(-bt * 3.8) * 0.55;
                    double sparkle = (bt > 0.14 && ((i % 780) < 34)) ? (white * Math.Exp(-bt * 2.1) * 0.16) : 0.0;
                    v += boom + burst + sparkle;
                }
                // Festive pentatonic gong chime at burst
                if (sec >= 0.31)
                {
                    double ct = sec - 0.31;
                    v += (Math.Sin(Math.PI * 2.0 * 523.25 * ct) * 0.10
                        + Math.Sin(Math.PI * 2.0 * 659.25 * ct) * 0.08
                        + Math.Sin(Math.PI * 2.0 * 783.99 * ct) * 0.07) * Math.Exp(-ct * 3.0);
                }
                double fade = (sec > 1.12) ? Math.Max(0.0, (1.25 - sec) / 0.13) : 1.0;
                s[i] = ClampSample(v * fade * 0.72);
            }
            return EncodeWav(s);
        }

        private static byte[] BuildMiniSparkle()
        {
            return BuildBellArpeggio(new double[] { 987.77, 1318.51, 1975.53 }, 0.028, 0.24, 16.0, 0.11);
        }
    }

    // Cinema-grade pure C# 5.0 HDR additive-glow WriteableBitmap 3D particle & 9-phase storyboard engine.
    // Features:
    //  - Pure elapsed-driven 9-phase state machine (deterministic 30fps preview & live playback)
    //  - Fixed-point 4.12 HDR accumulator + precomputed LUT tone map + 64x64 blue-noise dithering
    //  - 1/4-res separable Gaussian bloom + 8-tap radial solar god-rays + true negative-alpha Black Sun occlusion
    //  - Text-phase dark scrim + outline/shadow mask + particle avoidance for razor-sharp legibility
    //  - Zero-GC pooled FireworkSpark[] & Meteor[] arrays + 3-tier EMA auto-downgrade (never culls text particles)
    public sealed class ParticleShowEngine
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

        // ==================== Static LUT & Kernel Builders ====================

        private static ushort[] BuildToneScaleLut()
        {
            ushort[] lut = new ushort[4096];
            lut[0] = 32768;
            for (int i = 1; i < 4096; i++)
            {
                // m = i * 16 in 4.12 fixed point -> linear x = m / 4096.0 = i / 256.0
                double x = i / 256.0;
                double mapped = 1.0 - Math.Exp(-x);
                if (mapped > 255.0 / 256.0) mapped = 255.0 / 256.0;
                double ratio = mapped / x;
                int q15 = (int)Math.Round(ratio * 32768.0);
                if (q15 > 32768) q15 = 32768;
                if (q15 < 0) q15 = 0;
                lut[i] = (ushort)q15;
            }
            return lut;
        }

        private static byte[] BuildWhiteMixLut()
        {
            byte[] lut = new byte[4096];
            for (int i = 0; i < 4096; i++)
            {
                double x = i / 256.0;
                // Smooth incandescent desaturation toward white only when linear HDR exceeds 1.75
                double w = (x <= 1.75) ? 0.0 : (0.62 * (1.0 - Math.Exp(-(x - 1.75) * 0.65)));
                int b = (int)Math.Round(w * 255.0);
                if (b > 170) b = 170;
                if (b < 0) b = 0;
                lut[i] = (byte)b;
            }
            return lut;
        }

        private static byte[] BuildBlueNoise64()
        {
            // Fast 64x64 interleaved gradient noise table (0..255) eliminating 8-bit banding rings
            byte[] t = new byte[4096];
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    double v = (52.9829189 * ((0.06711056 * x + 0.00583715 * y) % 1.0)) % 1.0;
                    if (v < 0.0) v += 1.0;
                    t[(y << 6) | x] = (byte)Math.Min(255, (int)(v * 256.0));
                }
            }
            return t;
        }

        private static int[] BuildGaussKernel(int radius, double sigma)
        {
            int side = radius * 2 + 1;
            int[] k = new int[side * side];
            double inv2s2 = 1.0 / (2.0 * sigma * sigma);
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    double d2 = dx * dx + dy * dy;
                    double w = Math.Exp(-d2 * inv2s2);
                    if (d2 > radius * radius + 0.5) w = 0.0;
                    k[(dy + radius) * side + (dx + radius)] = (int)Math.Round(w * 256.0);
                }
            }
            return k;
        }

        private static int[] BuildStarKernel(int radius, double spikeWeight)
        {
            int side = radius * 2 + 1;
            int[] k = new int[side * side];
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    double d = Math.Sqrt(dx * dx + dy * dy);
                    double core = Math.Exp(-(d * d) / 4.2);
                    double spikeH = Math.Exp(-(dy * dy) / 0.72) * Math.Exp(-Math.Abs(dx) / (radius * 0.42)) * spikeWeight;
                    double spikeV = Math.Exp(-(dx * dx) / 0.72) * Math.Exp(-Math.Abs(dy) / (radius * 0.42)) * spikeWeight;
                    double w = Math.Min(1.0, core + spikeH + spikeV);
                    if (d > radius + 0.4) w = 0.0;
                    k[(dy + radius) * side + (dx + radius)] = (int)Math.Round(w * 256.0);
                }
            }
            return k;
        }

        private static int[] BuildStarburstKernel(int radius)
        {
            // Crisp 4-point primary + subtle 45-deg diagonal starburst for Diamond Ring & Star Topper!
            int side = radius * 2 + 1;
            int[] k = new int[side * side];
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    double d = Math.Sqrt(dx * dx + dy * dy);
                    double core = Math.Exp(-(d * d) / 10.5);
                    double spikeH = Math.Exp(-(dy * dy) / 0.85) * Math.Exp(-Math.Abs(dx) / (radius * 0.48)) * 0.96;
                    double spikeV = Math.Exp(-(dx * dx) / 0.85) * Math.Exp(-Math.Abs(dy) / (radius * 0.48)) * 0.96;
                    double u1 = (dx + dy) * 0.70710678;
                    double v1 = (dx - dy) * 0.70710678;
                    double diag1 = Math.Exp(-(v1 * v1) / 1.1) * Math.Exp(-Math.Abs(u1) / (radius * 0.30)) * 0.44;
                    double diag2 = Math.Exp(-(u1 * u1) / 1.1) * Math.Exp(-Math.Abs(v1) / (radius * 0.30)) * 0.44;
                    double w = Math.Min(1.0, core + spikeH + spikeV + diag1 + diag2);
                    if (d > radius + 0.5) w = 0.0;
                    k[(dy + radius) * side + (dx + radius)] = (int)Math.Round(w * 256.0);
                }
            }
            return k;
        }

        // ==================== Pure Elapsed-Driven 9-Phase State Machine (C1) ====================

        public static ShowPhase ResolvePhase(EasterEggShowKind kind, double elapsed, out double phaseLocalT, out double phaseNorm01)
        {
            // Table-driven per-show 9-phase boundaries:
            // [0]=Gather->Reveal, [1]=Reveal->Build, [2]=Build->PreClimax, [3]=PreClimax->Climax,
            // [4]=Climax->Burst, [5]=Burst->Settle, [6]=Settle->Morph, [7]=Morph->Hold, [8]=Hold->Scatter, [9]=Total
            double[] tb;
            if (kind == EasterEggShowKind.StarryDayArmillary)
            {
                tb = new double[] { 0.80, 1.50, 3.00, 3.40, 3.65, 4.65, 6.00, 7.20, 9.00, 10.20 };
            }
            else if (kind == EasterEggShowKind.ChristmasTree)
            {
                tb = new double[] { 0.35, 1.95, 3.80, 4.80, 5.40, 5.75, 6.00, 7.20, 9.00, 10.20 };
            }
            else if (kind == EasterEggShowKind.SpringDragon)
            {
                tb = new double[] { 0.60, 1.40, 3.80, 4.70, 5.20, 5.70, 6.00, 7.20, 9.00, 10.20 };
            }
            else
            {
                tb = new double[] { 0.55, 1.85, 3.90, 4.85, 5.25, 5.75, 6.00, 7.20, 9.00, 10.20 };
            }

            ShowPhase[] phases = new ShowPhase[]
            {
                ShowPhase.Gather, ShowPhase.Reveal, ShowPhase.Build, ShowPhase.PreClimax,
                ShowPhase.Climax, ShowPhase.Burst, ShowPhase.Settle, ShowPhase.Morph,
                ShowPhase.Hold, ShowPhase.Scatter
            };

            double tPrev = 0.0;
            for (int i = 0; i < phases.Length; i++)
            {
                double tEnd = tb[i];
                if (elapsed < tEnd || i == phases.Length - 1)
                {
                    phaseLocalT = Math.Max(0.0, elapsed - tPrev);
                    double dur = Math.Max(0.01, tEnd - tPrev);
                    phaseNorm01 = Math.Max(0.0, Math.Min(1.0, phaseLocalT / dur));
                    return phases[i];
                }
                tPrev = tEnd;
            }
            phaseLocalT = 0.0;
            phaseNorm01 = 1.0;
            return ShowPhase.Scatter;
        }

        /// <summary>
        /// Advances an interactive particle show to the next act on Left-Click:
        /// Act 0 (Main Scenic Show loops indefinitely) -> Act 1 (Signature Climax + Morph into Greeting Text Hold indefinitely)
        /// -> Act 2 (1.1s luminous particle scatter & close).
        /// </summary>
        public bool AdvanceInteractiveAct(double currentElapsed)
        {
            if (!_interactiveMode) return false;
            if (_interactiveAct == 0)
            {
                _interactiveAct = 1;
                _act1StartElapsed = Math.Max(0.0, currentElapsed);
                return true;
            }
            if (_interactiveAct == 1)
            {
                _interactiveAct = 2;
                _act2StartElapsed = Math.Max(0.0, currentElapsed);
                return true;
            }
            return false;
        }

        public double GetInteractiveSubtitleAlpha(double elapsed)
        {
            if (!_interactiveMode)
            {
                return Math.Max(0.0, Math.Min(1.0, (elapsed - (MorphStartTime + 0.55)) / 0.55));
            }
            if (_interactiveAct < 1) return 0.0;
            double morphStartOffset = (_kind == EasterEggShowKind.StarryDayArmillary) ? 1.05 : 0.55;
            double act1T = Math.Max(0.0, elapsed - _act1StartElapsed);
            return Math.Max(0.0, Math.Min(1.0, (act1T - (morphStartOffset + 0.45)) / 0.55));
        }

        public double GetInteractiveVignetteOutFactor(double elapsed)
        {
            if (!_interactiveMode)
            {
                return (elapsed > ScatterStartTime)
                    ? Math.Max(0.0, 1.0 - (elapsed - ScatterStartTime) / Math.Max(0.2, TotalDuration - ScatterStartTime))
                    : 1.0;
            }
            if (_interactiveAct < 2) return 1.0;
            double act2T = Math.Max(0.0, elapsed - _act2StartElapsed);
            return Math.Max(0.0, 1.0 - act2T / 1.10);
        }

        private ShowPhase ResolveInteractivePhase(double elapsed, out double phaseLocalT, out double phaseNorm01)
        {
            if (_interactiveAct == 0)
            {
                // Play Gather -> Reveal -> Build cleanly, then hold in continuous scenic Build forever until Left-Click #1!
                double t0, t1, t2;
                if (_kind == EasterEggShowKind.StarryDayArmillary) { t0 = 0.80; t1 = 1.50; t2 = 3.00; }
                else if (_kind == EasterEggShowKind.ChristmasTree) { t0 = 0.35; t1 = 1.95; t2 = 3.40; }
                else if (_kind == EasterEggShowKind.SpringDragon) { t0 = 0.60; t1 = 1.40; t2 = 3.20; }
                else { t0 = 0.55; t1 = 1.85; t2 = 3.30; }

                if (elapsed < t0)
                {
                    phaseLocalT = Math.Max(0.0, elapsed);
                    phaseNorm01 = Math.Max(0.0, Math.Min(1.0, phaseLocalT / Math.Max(0.01, t0)));
                    return ShowPhase.Gather;
                }
                if (elapsed < t1)
                {
                    phaseLocalT = elapsed - t0;
                    phaseNorm01 = Math.Max(0.0, Math.Min(1.0, phaseLocalT / Math.Max(0.01, t1 - t0)));
                    return ShowPhase.Reveal;
                }
                phaseLocalT = elapsed - t1;
                phaseNorm01 = Math.Max(0.0, Math.Min(1.0, phaseLocalT / Math.Max(0.01, t2 - t1)));
                return ShowPhase.Build;
            }

            if (_interactiveAct == 1)
            {
                // Left-Click #1 -> signature climax transition -> Morph into Greeting Text -> Hold forever until Left-Click #2!
                double t = Math.Max(0.0, elapsed - _act1StartElapsed);
                if (_kind == EasterEggShowKind.StarryDayArmillary)
                {
                    if (t < 0.25)
                    {
                        phaseLocalT = t;
                        phaseNorm01 = Math.Min(1.0, t / 0.25);
                        return ShowPhase.Climax;
                    }
                    if (t < 1.05)
                    {
                        phaseLocalT = t - 0.25;
                        phaseNorm01 = Math.Min(1.0, phaseLocalT / 0.80);
                        return ShowPhase.Burst;
                    }
                    if (t < 2.25)
                    {
                        phaseLocalT = t - 1.05;
                        phaseNorm01 = Math.Min(1.0, phaseLocalT / 1.20);
                        return ShowPhase.Morph;
                    }
                    phaseLocalT = t - 2.25;
                    phaseNorm01 = 1.0;
                    return ShowPhase.Hold;
                }
                else
                {
                    if (t < 0.55)
                    {
                        phaseLocalT = t;
                        phaseNorm01 = Math.Min(1.0, t / 0.55);
                        return ShowPhase.Climax;
                    }
                    if (t < 1.75)
                    {
                        phaseLocalT = t - 0.55;
                        phaseNorm01 = Math.Min(1.0, phaseLocalT / 1.20);
                        return ShowPhase.Morph;
                    }
                    phaseLocalT = t - 1.75;
                    phaseNorm01 = 1.0;
                    return ShowPhase.Hold;
                }
            }

            // Act 2: Left-Click #2 -> 1.1s luminous particle scatter & clean completion
            double st = Math.Max(0.0, elapsed - _act2StartElapsed);
            phaseLocalT = st;
            phaseNorm01 = Math.Max(0.0, Math.Min(1.0, st / 1.10));
            if (st >= 1.10) _scatterComplete = true;
            return ShowPhase.Scatter;
        }

        private static double EaseOutCubic(double t)
        {
            if (t <= 0.0) return 0.0;
            if (t >= 1.0) return 1.0;
            double u = 1.0 - t;
            return 1.0 - u * u * u;
        }

        private static double Smoothstep(double edge0, double edge1, double x)
        {
            if (edge1 <= edge0) return (x >= edge1) ? 1.0 : 0.0;
            double t = (x - edge0) / (edge1 - edge0);
            if (t <= 0.0) return 0.0;
            if (t >= 1.0) return 1.0;
            return t * t * (3.0 - 2.0 * t);
        }

        // Distinct per-show opening geometry (replaces identical pop-from-origin entrance!)
        private void SeedStartPosition(ref Particle p, int mode)
        {
            double cx = _bw * 0.5, cy = _bh * 0.5;
            double scale = Math.Min(_bw, _bh) * 0.46;
            p.Phase = _rng.NextDouble() * Math.PI * 2.0;
            p.Speed = 1.8 + _rng.NextDouble() * 3.0;
            p.Flags = 0;
            p.Heat = 0f;

            if (mode == 1) // ChristmasTree: rise from frosty snow-floor base
            {
                double a = _rng.NextDouble() * Math.PI * 2.0;
                double r = Math.Sqrt(_rng.NextDouble()) * scale * 0.52;
                p.X = cx + Math.Cos(a) * r;
                p.Y = cy + scale * 0.76 + (_rng.NextDouble() - 0.5) * 20.0;
                p.Vx = Math.Cos(a) * 18.0;
                p.Vy = -(25.0 + _rng.NextDouble() * 55.0);
            }
            else if (mode == 2) // SpringDragon: swoop in dynamically from left screen flank
            {
                p.X = -40.0 - _rng.NextDouble() * (_bw * 0.25);
                p.Y = cy + (_rng.NextDouble() - 0.5) * (_bh * 0.58);
                p.Vx = 280.0 + _rng.NextDouble() * 260.0;
                p.Vy = (_rng.NextDouble() - 0.5) * 90.0;
            }
            else if (mode == 3) // StarryDayCorona: sweeping ring vortex spiraling inward to eclipse rim
            {
                double a = _rng.NextDouble() * Math.PI * 2.0;
                double r = scale * (0.45 + _rng.NextDouble() * 0.85);
                p.X = cx + Math.Cos(a) * r;
                p.Y = cy + Math.Sin(a) * r;
                // Tangential swirl + inward pull
                p.Vx = -Math.Sin(a) * 260.0 - Math.Cos(a) * 120.0;
                p.Vy = Math.Cos(a) * 260.0 - Math.Sin(a) * 120.0;
            }
            else // StarryNightGalaxy: wide accretion disc spiraling inward from 2.5x radius
            {
                double a = _rng.NextDouble() * Math.PI * 2.0;
                double r = scale * (0.95 + _rng.NextDouble() * 0.95);
                p.X = cx + Math.Cos(a) * r;
                p.Y = cy + Math.Sin(a) * r * 0.62;
                p.Vx = -Math.Sin(a) * 180.0;
                p.Vy = Math.Cos(a) * 110.0;
            }
        }

        // ==================== Show 1: Christmas Tree (C4) ====================

        private void InitChristmasTree()
        {
            // Ground-up spiral growth, chasing ribbon light pulses, twinkling baubles, star starburst, 260 3-layer snow
            const double goldenAngle = 2.39996322972865;
            int n = _parts.Length;
            for (int i = 0; i < n; i++)
            {
                Particle p = new Particle();
                SeedStartPosition(ref p, 1);

                if (i < 1160)
                {
                    // Role 0: Lush emerald pine needles (P2 = height fraction t: 0=top, 1=bottom)
                    p.Role = 0;
                    double frac = (double)i / 1160.0;
                    double t = Math.Pow(frac, 0.72);
                    double tiers = Math.Sin(t * 7.0 * Math.PI);
                    double tierFlare = 0.80 + 0.26 * (tiers * tiers);
                    double shell = 0.72 + 0.28 * Math.Sqrt(_rng.NextDouble());
                    double r = 0.45 * t * tierFlare * shell;
                    double theta = i * goldenAngle + (_rng.NextDouble() - 0.5) * 0.20;
                    p.Sx = r * Math.Cos(theta);
                    p.Sy = -0.76 + t * 1.44;
                    p.Sz = r * Math.Sin(theta);
                    p.P0 = theta; p.P1 = r; p.P2 = t;

                    int shade = i % 5;
                    if (shade == 0) { p.R = 46; p.G = 236; p.B = 138; }
                    else if (shade == 1) { p.R = 24; p.G = 194; p.B = 104; }
                    else if (shade == 2) { p.R = 114; p.G = 255; p.B = 180; }
                    else if (shade == 3) { p.R = 22; p.G = 168; p.B = 128; }
                    else { p.R = 200; p.G = 255; p.B = 228; }
                    p.SizeKind = (shade == 4 && i % 15 == 0) ? 1 : 0;

                    int mc = i % 6;
                    if (mc <= 2) { p.Tr = 255; p.Tg = 224; p.Tb = 120; }
                    else if (mc == 3) { p.Tr = 255; p.Tg = 252; p.Tb = 236; }
                    else if (mc == 4) { p.Tr = 124; p.Tg = 255; p.Tb = 186; }
                    else { p.Tr = 255; p.Tg = 110; p.Tb = 126; }
                }
                else if (i < 1540)
                {
                    // Role 1: Twin ascending glowing ribbon garlands (380 particles, P2 = height t)
                    p.Role = 1;
                    int idx = i - 1160;
                    bool secondRibbon = (idx % 2 == 1);
                    double t = (double)idx / 380.0;
                    double theta = t * Math.PI * 2.0 * 6.2 + (secondRibbon ? Math.PI : 0.0);
                    double r = 0.465 * Math.Pow(t, 0.92) + 0.022;
                    p.Sx = r * Math.Cos(theta);
                    p.Sy = -0.74 + t * 1.40 + (_rng.NextDouble() - 0.5) * 0.016;
                    p.Sz = r * Math.Sin(theta);
                    p.P0 = t;
                    p.P1 = secondRibbon ? 1.0 : 0.0;
                    p.P2 = t;
                    if (secondRibbon) { p.R = 255; p.G = 244; p.B = 196; }
                    else { p.R = 255; p.G = 198; p.B = 72; }
                    p.Tr = 255; p.Tg = 236; p.Tb = 152;
                    p.SizeKind = (idx % 4 == 0) ? 2 : 1;
                }
                else if (i < 1740)
                {
                    // Role 2: Jewel ornament baubles with stochastic HDR sparkle (200 particles)
                    p.Role = 2;
                    int idx = i - 1540;
                    double t = 0.14 + 0.82 * Math.Sqrt((double)idx / 200.0);
                    double theta = idx * goldenAngle * 1.37;
                    double r = 0.45 * t * (0.94 + 0.10 * Math.Sin(t * 7.0 * Math.PI));
                    p.Sx = r * Math.Cos(theta);
                    p.Sy = -0.75 + t * 1.41;
                    p.Sz = r * Math.Sin(theta);
                    p.P0 = idx;
                    p.P2 = t;
                    int bc = idx % 4;
                    if (bc == 0) { p.R = 255; p.G = 72; p.B = 96; }
                    else if (bc == 1) { p.R = 255; p.G = 216; p.B = 76; }
                    else if (bc == 2) { p.R = 92; p.G = 214; p.B = 255; }
                    else { p.R = 255; p.G = 148; p.B = 224; }
                    p.Tr = p.R; p.Tg = p.G; p.Tb = p.B;
                    p.SizeKind = (idx % 5 == 0) ? 3 : 2;
                }
                else if (i < 1860)
                {
                    // Role 3: Blazing 3D 5-point Star Topper + rotating cross starburst core (120 particles)
                    p.Role = 3;
                    int idx = i - 1740;
                    double u = (double)idx / 120.0;
                    int seg = (int)(u * 10.0) % 10;
                    double localT = (u * 10.0) - Math.Floor(u * 10.0);
                    double a0 = seg * Math.PI / 5.0 - Math.PI * 0.5;
                    double a1 = (seg + 1) * Math.PI / 5.0 - Math.PI * 0.5;
                    double r0 = (seg % 2 == 0) ? 0.125 : 0.052;
                    double r1 = (seg % 2 == 0) ? 0.052 : 0.125;
                    double fill = (idx == 0) ? 0.0 : (0.28 + 0.72 * Math.Sqrt(_rng.NextDouble()));
                    p.Sx = (r0 * Math.Cos(a0) * (1.0 - localT) + r1 * Math.Cos(a1) * localT) * fill;
                    p.Sy = -0.85 + (r0 * Math.Sin(a0) * (1.0 - localT) + r1 * Math.Sin(a1) * localT) * fill;
                    p.Sz = (_rng.NextDouble() - 0.5) * 0.04;
                    p.P0 = idx;
                    p.P2 = 0.0; // apex appears at climax of bottom-up growth!
                    p.R = 255; p.G = 248; p.B = 188;
                    p.Tr = 255; p.Tg = 250; p.Tb = 214;
                    p.SizeKind = (idx == 0) ? 4 : ((idx < 8) ? 3 : 1);
                }
                else if (i < 2090)
                {
                    // Role 4: Warm trunk & golden concentric snow-floor pedestal (230 particles)
                    p.Role = 4;
                    int idx = i - 1860;
                    if (idx < 50)
                    {
                        double a = _rng.NextDouble() * Math.PI * 2.0;
                        double r = 0.055 * Math.Sqrt(_rng.NextDouble());
                        p.Sx = r * Math.Cos(a);
                        p.Sy = 0.66 + ((double)idx / 50.0) * 0.14;
                        p.Sz = r * Math.Sin(a);
                        p.R = 216; p.G = 142; p.B = 68;
                    }
                    else
                    {
                        double ring = ((idx % 3) + 1) * 0.22;
                        double a = ((double)(idx - 50) / 180.0) * Math.PI * 2.0 * 3.0;
                        p.Sx = ring * Math.Cos(a);
                        p.Sy = 0.77 + (_rng.NextDouble() - 0.5) * 0.012;
                        p.Sz = ring * Math.Sin(a);
                        p.R = 166; p.G = 228; p.B = 255;
                    }
                    p.P2 = 1.0; // base appears immediately
                    p.Tr = 255; p.Tg = 224; p.Tb = 136;
                    p.SizeKind = 0;
                }
                else
                {
                    // Role 9: 260 three-layer parallax swaying snowflakes (far=18, mid=34, near=60 px/s)
                    p.Role = 9;
                    int layer = (i - 2090) % 3;
                    p.X = _rng.NextDouble() * _bw;
                    p.Y = _rng.NextDouble() * _bh;
                    p.P0 = (layer == 0) ? 18.0 : ((layer == 1) ? 34.0 : 60.0);
                    p.P1 = (layer == 0) ? 6.0 : ((layer == 1) ? 10.0 : 14.0); // sway amplitude px
                    p.P2 = (layer == 0) ? 0.62 : ((layer == 1) ? 0.85 : 1.10); // sway freq Hz
                    p.R = 220; p.G = 240; p.B = 255;
                    p.SizeKind = (layer == 2) ? 1 : 0;
                }
                _parts[i] = p;
            }
        }

        // ==================== Show 2: Spring Festival Golden Dragon (C5) ====================

        private void InitSpringDragon()
        {
            // Figure-8 roaming dragon with delayed spine follow, fleeing dragon pearl, 5 spiral clouds, rhythmic fireworks & gold breath
            int n = _parts.Length;
            for (int i = 0; i < n; i++)
            {
                Particle p = new Particle();
                SeedStartPosition(ref p, 2);

                if (i < 1520)
                {
                    p.Role = 0;
                    double u = (double)i / 1520.0;
                    p.P0 = u;
                    p.P1 = _rng.NextDouble() * Math.PI * 2.0;
                    p.P2 = Math.Sqrt(_rng.NextDouble());
                    bool dorsalRidge = (i % 7 == 0 && u > 0.05 && u < 0.92);
                    bool headEye = (i >= 18 && i < 36);
                    bool antler = (i >= 36 && i < 96);
                    bool whisker = (i >= 96 && i < 148);
                    if (headEye)
                    {
                        // 18 eye particles distributed across two crisp 5px glowing discs (not collapsed into 2 points!)
                        p.Role = 1;
                        int ei = i - 18;
                        p.P0 = (ei % 2 == 0) ? 1.0 : -1.0;
                        p.P1 = (ei / 2) * (Math.PI * 2.0 / 9.0);
                        p.P2 = (ei < 4) ? 0.0 : (0.5 + 0.5 * Math.Sqrt(_rng.NextDouble()));
                        p.R = 255; p.G = 252; p.B = 216;
                        p.SizeKind = (ei < 4) ? 3 : 1;
                    }
                    else if (antler)
                    {
                        p.Role = 2;
                        p.P0 = ((i - 36) % 2 == 0) ? 1.0 : -1.0;
                        p.P1 = (double)((i - 36) / 2) / 30.0;
                        p.R = 255; p.G = 236; p.B = 148;
                        p.SizeKind = 1;
                    }
                    else if (whisker)
                    {
                        p.Role = 3;
                        p.P0 = ((i - 96) % 2 == 0) ? 1.0 : -1.0;
                        p.P1 = (double)((i - 96) / 2) / 26.0;
                        p.R = 255; p.G = 208; p.B = 96;
                        p.SizeKind = 0;
                    }
                    else if (dorsalRidge)
                    {
                        p.Role = 4;
                        p.R = 255; p.G = 72; p.B = 46;
                        p.SizeKind = 2;
                    }
                    else
                    {
                        int sc = i % 5;
                        if (sc <= 2) { p.R = 255; p.G = 204; p.B = 62; }
                        else if (sc == 3) { p.R = 255; p.G = 242; p.B = 158; }
                        else { p.R = 255; p.G = 104; p.B = 42; }
                        p.SizeKind = (sc == 3 && i % 10 == 0) ? 2 : 1;
                    }
                    int mc = i % 5;
                    if (mc <= 2) { p.Tr = 255; p.Tg = 212; p.Tb = 72; }
                    else if (mc == 3) { p.Tr = 255; p.Tg = 248; p.Tb = 188; }
                    else { p.Tr = 255; p.Tg = 88; p.Tb = 62; }
                }
                else if (i < 1760)
                {
                    // Role 5: Spinning Flaming Dragon Pearl leading & evading dragon jaw
                    p.Role = 5;
                    int idx = i - 1520;
                    p.P0 = (double)idx / 240.0;
                    p.P1 = _rng.NextDouble() * Math.PI * 2.0;
                    p.P2 = Math.Sqrt(_rng.NextDouble());
                    if (idx < 110) { p.R = 255; p.G = 248; p.B = 196; p.SizeKind = (idx < 4) ? 3 : 1; }
                    else { p.R = 255; p.G = 92; p.B = 48; p.SizeKind = 1; }
                    p.Tr = 255; p.Tg = 228; p.Tb = 108;
                }
                else if (i < 2110)
                {
                    // Role 6: 5 distinct logarithmic spiral auspicious clouds (5x70 = 350 particles, r = a*exp(0.18*theta))
                    p.Role = 6;
                    int idx = i - 1760;
                    int cloudId = idx / 70;
                    double u = (double)(idx % 70) / 70.0;
                    p.P0 = cloudId;
                    p.P1 = u * Math.PI * 3.8; // spiral angle
                    p.P2 = (_rng.NextDouble() - 0.5) * 6.0;
                    p.R = 255;
                    p.G = (idx % 3 == 0) ? 108 : 204;
                    p.B = (idx % 3 == 0) ? 68 : 96;
                    p.Tr = 255; p.Tg = 208; p.Tb = 84;
                    p.SizeKind = (idx % 9 == 0) ? 2 : 1;
                }
                else
                {
                    // Role 9: 240 rising golden-vermilion lantern embers & celebration sparks
                    p.Role = 9;
                    p.X = _rng.NextDouble() * _bw;
                    p.Y = _rng.NextDouble() * _bh;
                    p.P0 = -(20.0 + _rng.NextDouble() * 38.0);
                    p.P1 = (_rng.NextDouble() - 0.5) * 22.0;
                    p.R = 255; p.G = (i % 2 == 0) ? 204 : 118; p.B = 64;
                    p.SizeKind = (i % 6 == 0) ? 1 : 0;
                }
                _parts[i] = p;
            }
            // Start first firework rocket cleanly into flight
            _fwCooldown = 0.25;
        }

        // ==================== Show 3: Starry Day Solar Corona / Total Eclipse (C3 Full Rework!) ====================

        private void InitStarryDayCorona()
        {
            // Total Eclipse -> Diamond Ring & Baily's Beads -> Layered Corona & H-alpha Prominence Arches -> Flare & CME -> CARPE DIEM
            int n = _parts.Length;
            for (int i = 0; i < n; i++)
            {
                Particle p = new Particle();
                SeedStartPosition(ref p, 3);

                if (i < 260)
                {
                    // Role 0 (260): Chromosphere razor-thin golden rim + 8 Baily's Beads + Diamond Ring flare anchor
                    p.Role = 0;
                    int idx = i;
                    bool isDiamondCore = (idx == 0);
                    bool isBead = (idx >= 1 && idx <= 8);
                    double ang = isDiamondCore ? _flareAng
                        : (isBead ? (_flareAng + (idx - 4.5) * 0.095) : ((double)idx / 260.0) * Math.PI * 2.0);
                    p.P0 = ang;
                    p.P1 = isDiamondCore ? 2.0 : (isBead ? 1.0 : 0.0); // bead type
                    p.P2 = (_rng.NextDouble() - 0.5) * 0.020; // +/- 2% radial rim thickness
                    p.R = 255; p.G = isDiamondCore ? 255 : (isBead ? 252 : 238); p.B = isDiamondCore ? 248 : (isBead ? 228 : 178);
                    p.Tr = 255; p.Tg = 248; p.Tb = 212;
                    p.SizeKind = isDiamondCore ? 4 : (isBead ? 3 : 1);
                }
                else if (i < 560)
                {
                    // Role 1 (300): Inner corona radially flowing outward (Rmax = 0.30*scale, v = 0.06 scale/s)
                    p.Role = 1;
                    p.P0 = _rng.NextDouble() * Math.PI * 2.0; // theta0
                    p.P1 = _rng.NextDouble();                 // initial radial flow phase s0
                    p.P2 = 0.8 + 0.4 * _rng.NextDouble();     // speed jitter
                    p.R = 255; p.G = 240; p.B = 196;
                    p.Tr = 255; p.Tg = 246; p.Tb = 208;
                    p.SizeKind = (i % 7 == 0) ? 5 : 1;
                }
                else if (i < 920)
                {
                    // Role 2 (360): 6 sculptural Helmet Streamers (Rmax = 0.75*scale, v = 0.16, sigma_theta = 0.05 + 0.10*s)
                    p.Role = 2;
                    int idx = i - 560;
                    int streamer = idx % 6;
                    double baseAng = streamer * (Math.PI * 2.0 / 6.0) + 0.22;
                    p.P0 = baseAng;
                    p.P1 = _rng.NextDouble();                  // flow phase s0
                    p.P2 = (_rng.NextDouble() - 0.5) * 2.0;    // normalized angular offset [-1..1]
                    bool coolEdge = (Math.Abs(p.P2) > 0.68);
                    p.R = coolEdge ? 226 : 255;
                    p.G = coolEdge ? 236 : 226;
                    p.B = coolEdge ? 255 : 158;
                    p.Tr = 255; p.Tg = 232; p.Tb = 148;
                    p.SizeKind = (idx % 6 == 0) ? 2 : 1;
                }
                else if (i < 1160)
                {
                    // Role 3 (240): High-speed Solar Wind radial rays (Rmax = 1.25*scale, v = 0.38)
                    p.Role = 3;
                    p.P0 = _rng.NextDouble() * Math.PI * 2.0;
                    p.P1 = _rng.NextDouble();
                    p.P2 = 0.85 + 0.30 * _rng.NextDouble();
                    p.R = 216; p.G = 232; p.B = 255; // cool champagne-ice contrast against warm gold core!
                    p.Tr = 255; p.Tg = 246; p.Tb = 212;
                    p.SizeKind = 0;
                }
                else if (i < 1520)
                {
                    // Role 4 (360): 6x60 Magnetic Prominence Loops (white-gold footpoints -> H-alpha crimson-magenta apex!)
                    p.Role = 4;
                    int idx = i - 1160;
                    int archId = idx / 60;
                    double s0 = (double)(idx % 60) / 60.0;
                    p.P0 = archId; // arch index 0..5 (arch 0 sits at _flareAng as tallest flaring loop!)
                    p.P1 = s0;     // flow position along arch [0..1]
                    p.P2 = (archId == 0) ? 0.30 : (0.14 + 0.16 * ((archId * 37) % 10) / 10.0); // prominent arch height h
                    p.R = 255; p.G = 56; p.B = 128; // vivid H-alpha magenta-crimson (blended toward white-gold at footpoints!)
                    p.Tr = 255; p.Tg = 216; p.Tb = 132;
                    p.SizeKind = (idx % 4 == 0) ? 2 : 1;
                }
                else if (i < 1940)
                {
                    // Role 5 (420): Prominence / CME Plasma Pool (rides tallest arch -> erupts ballistically at Climax/Burst!)
                    p.Role = 5;
                    int idx = i - 1520;
                    p.P0 = (double)idx / 420.0;
                    p.P1 = _rng.NextDouble();
                    p.P2 = (_rng.NextDouble() - 0.5) * 2.0;
                    int tone = idx % 3;
                    if (tone == 0) { p.R = 255; p.G = 248; p.B = 208; }      // incandescent plasma core
                    else if (tone == 1) { p.R = 255; p.G = 152; p.B = 64; }  // fiery amber
                    else { p.R = 255; p.G = 72; p.B = 128; }                 // H-alpha crimson plume
                    p.Tr = 255; p.Tg = 224; p.Tb = 128;
                    p.SizeKind = (idx % 7 == 0) ? 1 : 0;
                }
                else if (i < 2230)
                {
                    // Role 6 (290): 2 precision-calibrated Astrolabe framing rings (ecliptic R=0.80 & graduated bezel R=0.92)
                    p.Role = 6;
                    int idx = i - 1940;
                    bool outerRing = (idx >= 145);
                    int ri = outerRing ? (idx - 145) : idx;
                    double ang = (ri / 145.0) * Math.PI * 2.0;
                    bool isTick = (ri % 6 == 0);
                    p.P0 = ang;
                    p.P1 = outerRing ? 0.92 : 0.80;
                    p.P2 = isTick ? 1.0 : 0.0;
                    p.R = isTick ? 255 : 232;
                    p.G = isTick ? 246 : 192;
                    p.B = isTick ? 204 : 114;
                    p.Tr = 255; p.Tg = 238; p.Tb = 168;
                    p.SizeKind = isTick ? 1 : 0;
                }
                else
                {
                    // Role 9 (120): Delicate golden cosmic dust motes
                    p.Role = 9;
                    p.X = _rng.NextDouble() * _bw;
                    p.Y = _rng.NextDouble() * _bh;
                    p.P0 = (_rng.NextDouble() - 0.5) * 10.0;
                    p.P1 = 6.0 + _rng.NextDouble() * 14.0;
                    p.R = 255; p.G = (i % 3 == 0) ? 244 : 212; p.B = (i % 3 == 0) ? 210 : 128;
                    p.SizeKind = 0;
                }
                _parts[i] = p;
            }
        }

        // ==================== Show 4: Starry Night Galaxy (C6) ====================

        private void InitStarryNightGalaxy()
        {
            // Offset crystal moon (420), radiant warm-white galactic core (320), tightened 4-arm spiral (1120), volumetric nebula (370), meteor waves + bolide
            int n = _parts.Length;
            for (int i = 0; i < n; i++)
            {
                Particle p = new Particle();
                SeedStartPosition(ref p, 4);

                if (i < 1120)
                {
                    // Role 0: Tightened 4-arm logarithmic spiral galaxy (arm spread tightened 0.48 -> 0.26!)
                    p.Role = 0;
                    int arm = i % 4;
                    double rad = 0.07 + Math.Pow(_rng.NextDouble(), 0.82) * 0.88;
                    double spiralAng = arm * (Math.PI * 0.5) + rad * 4.5 + (_rng.NextDouble() - 0.5) * (0.26 + rad * 0.14);
                    p.P0 = spiralAng;
                    p.P1 = rad;
                    p.P2 = (_rng.NextDouble() - 0.5) * 0.05 * (1.0 - rad * 0.5);
                    int tc = i % 4;
                    if (tc == 0) { p.R = 188; p.G = 122; p.B = 255; }
                    else if (tc == 1) { p.R = 252; p.G = 148; p.B = 238; }
                    else if (tc == 2) { p.R = 130; p.G = 218; p.B = 255; }
                    else { p.R = 248; p.G = 236; p.B = 255; }
                    p.Tr = p.R; p.Tg = p.G; p.Tb = p.B;
                    p.SizeKind = (i % 12 == 0) ? 2 : 0;
                }
                else if (i < 1440)
                {
                    // Role 3 (320): Radiant warm-white galactic nucleus core (r = 0.10*|N(0,1)|, HDR 2.2)
                    p.Role = 3;
                    double u1 = Math.Max(1e-6, _rng.NextDouble());
                    double u2 = _rng.NextDouble();
                    double gauss = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
                    double rad = Math.Min(0.32, 0.10 * Math.Abs(gauss));
                    p.P0 = _rng.NextDouble() * Math.PI * 2.0;
                    p.P1 = rad;
                    p.P2 = (_rng.NextDouble() - 0.5) * 0.04;
                    p.R = 255; p.G = 236; p.B = 200;
                    p.Tr = 255; p.Tg = 242; p.Tb = 214;
                    p.SizeKind = (i < 1126) ? 4 : ((i % 5 == 0) ? 2 : 1);
                }
                else if (i < 1860)
                {
                    // Role 1 (420): Refined smaller offset Crystal Crescent Moon (placed upper-right so galaxy core shines!)
                    p.Role = 1;
                    int idx = i - 1440;
                    double mx = 0.0, my = 0.0;
                    bool onRim = false, onFacet = false;
                    double outerR = 0.48;
                    double cutX = 0.19, cutY = -0.08, cutR = 0.40;
                    for (int tries = 0; tries < 30; tries++)
                    {
                        double a = _rng.NextDouble() * Math.PI * 2.0;
                        double rr = (idx % 3 == 0) ? (outerR * (0.94 + 0.06 * _rng.NextDouble())) : (outerR * Math.Sqrt(_rng.NextDouble()));
                        double tx = rr * Math.Cos(a);
                        double ty = rr * Math.Sin(a);
                        double dCut = Math.Sqrt((tx - cutX) * (tx - cutX) + (ty - cutY) * (ty - cutY));
                        if (dCut >= cutR)
                        {
                            mx = tx; my = ty;
                            onRim = (rr > outerR * 0.94 || dCut < cutR + 0.028);
                            double f1 = Math.Abs(((tx * 7.5 + ty * 4.2) % 1.0 + 1.0) % 1.0 - 0.5);
                            double f2 = Math.Abs(((tx * 4.0 - ty * 7.8) % 1.0 + 1.0) % 1.0 - 0.5);
                            onFacet = (f1 < 0.07 || f2 < 0.07);
                            break;
                        }
                    }
                    p.Sx = mx; p.Sy = my; p.Sz = (_rng.NextDouble() - 0.5) * 0.04;
                    if (onRim || onFacet) { p.R = 255; p.G = 248; p.B = 255; p.SizeKind = (onRim && idx % 6 == 0) ? 3 : 1; }
                    else
                    {
                        int fc = idx % 3;
                        if (fc == 0) { p.R = 212; p.G = 140; p.B = 255; }
                        else if (fc == 1) { p.R = 255; p.G = 166; p.B = 246; }
                        else { p.R = 162; p.G = 210; p.B = 255; }
                        p.SizeKind = 2;
                    }
                    p.Tr = 252; p.Tg = (idx % 2 == 0) ? 244 : 186; p.Tb = 255;
                }
                else if (i < 2230)
                {
                    // Role 2 (370): Thick volumetric nebula mist (Gaussian thickness 0.14 + SizeKind 5 soft cloud!)
                    p.Role = 2;
                    int idx = i - 1860;
                    double u1 = Math.Max(1e-6, _rng.NextDouble());
                    double u2 = _rng.NextDouble();
                    double gOff = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2) * 0.14;
                    p.P0 = (double)idx / 370.0;
                    p.P1 = (idx % 2 == 0) ? 1.0 : -1.0;
                    p.P2 = Math.Max(-0.34, Math.Min(0.34, gOff));
                    p.R = (idx % 2 == 0) ? 228 : 148;
                    p.G = (idx % 2 == 0) ? 156 : 212;
                    p.B = 255;
                    p.Tr = 224; p.Tg = 178; p.Tb = 255;
                    p.SizeKind = (idx % 3 == 0) ? 5 : 2;
                }
                else
                {
                    // Role 9 (120): Deep-space twinkling stars
                    p.Role = 9;
                    p.X = _rng.NextDouble() * _bw;
                    p.Y = _rng.NextDouble() * _bh;
                    p.P0 = (_rng.NextDouble() - 0.5) * 6.0;
                    p.P1 = (_rng.NextDouble() - 0.5) * 6.0;
                    p.R = (i % 3 == 0) ? 174 : 246;
                    p.G = (i % 3 == 0) ? 228 : 232;
                    p.B = 255;
                    p.SizeKind = (i % 9 == 0) ? 1 : 0;
                }
                _parts[i] = p;
            }
            _meteorCooldown = 0.55;
        }

        // ==================== Text Sampling & Pre-Baked Scrim/Shadow Mask (C2) ====================

        private void AssignTextTargets(
            string mainText, string subText, string fontName, FontStyle style,
            double mainSizeFrac, double subSizeFrac, bool preserveSunRoles01)
        {
            List<MediaPoint> pts = SampleTextPointsAndBakeMask(mainText, subText, fontName, style, mainSizeFrac, subSizeFrac);
            if (pts.Count == 0) return;

            for (int i = pts.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                MediaPoint tmp = pts[i];
                pts[i] = pts[j];
                pts[j] = tmp;
            }

            int pIdx = 0;
            for (int i = 0; i < _parts.Length; i++)
            {
                int role = _parts[i].Role;
                if (role == 9) continue;
                if (preserveSunRoles01 && (role == 0 || role == 1))
                {
                    _parts[i].HasTextTarget = false;
                    continue;
                }
                MediaPoint pt = pts[pIdx % pts.Count];
                double jx = (pIdx >= pts.Count) ? ((_rng.NextDouble() - 0.5) * 0.75) : 0.0;
                double jy = (pIdx >= pts.Count) ? ((_rng.NextDouble() - 0.5) * 0.75) : 0.0;
                _parts[i].Tx = pt.X + jx;
                _parts[i].Ty = pt.Y + jy;
                _parts[i].HasTextTarget = true;
                pIdx++;
            }
        }

        private List<MediaPoint> SampleTextPointsAndBakeMask(string mainText, string subText, string fontName, FontStyle style, double mainSizeFrac, double subSizeFrac)
        {
            List<MediaPoint> list = new List<MediaPoint>(2400);
            _textTopY = _bh * 0.36;
            _textBottomY = _bh * 0.64;
            try
            {
                Typeface tfMain = new Typeface(new MediaFontFamily(fontName), style, FontWeights.Bold, FontStretches.Normal);
                double mainPx = Math.Max(36.0, Math.Min(_bw * mainSizeFrac, _bh * 0.28));
                FormattedText ftMain = new FormattedText(
                    mainText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    tfMain, mainPx, MediaBrushes.White, 1.0);
                while (ftMain.Width > _bw * 0.84 && mainPx > 28.0)
                {
                    mainPx *= 0.90;
                    ftMain = new FormattedText(mainText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tfMain, mainPx, MediaBrushes.White, 1.0);
                }

                FormattedText ftSub = null;
                if (!string.IsNullOrEmpty(subText))
                {
                    Typeface tfSub = new Typeface(new MediaFontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
                    double subPx = Math.Max(14.0, _bw * subSizeFrac);
                    ftSub = new FormattedText(subText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tfSub, subPx, MediaBrushes.White, 1.0);
                }

                double totalH = ftMain.Height + ((ftSub != null) ? (ftSub.Height + 18.0) : 0.0);
                // Shift CARPE DIEM slightly downward so backlit eclipsed sun hovers cleanly above!
                double topY = (_kind == EasterEggShowKind.StarryDayArmillary)
                    ? ((_bh - totalH) * 0.57)
                    : ((_bh - totalH) * 0.48);
                double leftX = (_bw - ftMain.Width) * 0.5;
                _textTopY = topY;
                _textBottomY = topY + totalH;

                DrawingVisual dv = new DrawingVisual();
                using (DrawingContext dc = dv.RenderOpen())
                {
                    dc.DrawText(ftMain, new MediaPoint(leftX, topY));
                    if (ftSub != null)
                    {
                        dc.DrawText(ftSub, new MediaPoint((_bw - ftSub.Width) * 0.5, topY + ftMain.Height + 16.0));
                    }
                }

                RenderTargetBitmap rtb = new RenderTargetBitmap(_bw, _bh, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(dv);
                int stride = _bw * 4;
                byte[] bytes = new byte[stride * _bh];
                rtb.CopyPixels(bytes, stride, 0);

                int step = 3;
                int hits = 0;
                for (int y = 0; y < _bh; y += step)
                {
                    int row = y * stride;
                    for (int x = 0; x < _bw; x += step)
                    {
                        if (bytes[row + x * 4 + 3] >= 115) hits++;
                    }
                }
                if (hits > 4200) step = 4;
                else if (hits > 2900) step = 3;
                else if (hits < 1200) step = 2;

                int minX = _bw, maxX = 0, minY = _bh, maxY = 0;
                for (int y = 0; y < _bh; y += step)
                {
                    int row = y * stride;
                    for (int x = 0; x < _bw; x += step)
                    {
                        if (bytes[row + x * 4 + 3] >= 115)
                        {
                            list.Add(new MediaPoint(x, y));
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }

                // Bake feathered bounding scrim + 2px dark glyph outline + (0,+2) soft shadow into _textMask ONCE!
                if (maxX > minX && maxY > minY)
                {
                    int padX = 34, padY = 24;
                    double rx = (maxX - minX) * 0.5 + padX;
                    double ry = (maxY - minY) * 0.5 + padY;
                    double cx = (minX + maxX) * 0.5;
                    double cy = (minY + maxY) * 0.5;
                    int y0 = Math.Max(0, minY - padY - 16);
                    int y1 = Math.Min(_bh - 1, maxY + padY + 16);
                    int x0 = Math.Max(0, minX - padX - 16);
                    int x1 = Math.Min(_bw - 1, maxX + padX + 16);

                    for (int y = y0; y <= y1; y++)
                    {
                        double dy = (y - cy) / Math.Max(1.0, ry);
                        int rowOut = y * _bw;
                        int rowSrc = y * stride;
                        int rowUp2 = Math.Max(0, y - 2) * stride;
                        for (int x = x0; x <= x1; x++)
                        {
                            double dx = (x - cx) / Math.Max(1.0, rx);
                            double d = Math.Sqrt(dx * dx + dy * dy);
                            double scrim = (d < 1.35) ? (0.58 * (1.0 - Smoothstep(0.68, 1.35, d))) : 0.0;

                            // 2px dark glyph outline & +2px drop shadow baked in for crisp readability on bright wallpapers
                            int gA = bytes[rowSrc + x * 4 + 3];
                            int sA = bytes[rowUp2 + x * 4 + 3];
                            double outline = (gA > 40) ? 0.55 : ((sA > 60) ? 0.45 : 0.0);
                            double m = Math.Max(scrim, outline);
                            if (m > 0.004)
                            {
                                _textMask[rowOut + x] = (byte)Math.Min(255, (int)Math.Round(m * 255.0));
                            }
                        }
                    }
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
            return list;
        }

        // ==================== Zero-GC Generalized Burst, Firework & Meteor Pools (C2) ====================

        private void SpawnBurst(double cx, double cy, BurstSpec spec)
        {
            int count = spec.Count;
            if (_quality >= 2) count = Math.Max(12, count / 2);
            double startAng = spec.ConeDir - spec.ConeHalf;
            double spanAng = spec.ConeHalf * 2.0;

            for (int i = 0; i < count; i++)
            {
                if (_fwCount >= _fwPool.Length) break;
                double a = (spanAng >= Math.PI * 1.99)
                    ? ((i / (double)count) * Math.PI * 2.0 + (_rng.NextDouble() - 0.5) * 0.12)
                    : (startAng + _rng.NextDouble() * spanAng);
                double spd = spec.VMin + _rng.NextDouble() * (spec.VMax - spec.VMin);
                double life = spec.LifeMin + _rng.NextDouble() * (spec.LifeMax - spec.LifeMin);

                FireworkSpark s = new FireworkSpark();
                s.X = cx;
                s.Y = cy;
                s.Vx = Math.Cos(a) * spd;
                s.Vy = Math.Sin(a) * spd;
                s.Drag = spec.Drag;
                s.Gravity = spec.Gravity;
                s.R = spec.R;
                s.G = spec.G;
                s.B = spec.B;
                s.Life = life;
                s.MaxLife = Math.Max(0.1, life);
                s.Hdr0 = spec.Hdr0;
                s.IsRocket = false;
                s.IsWillow = spec.IsWillow;
                s.SizeKind = spec.SizeKind;
                _fwPool[_fwCount++] = s;
            }
        }

        private void SpawnFireworkBurst(double cx, double cy, bool goldTheme)
        {
            int[] pal = goldTheme
                ? FireworkPalettes[_rng.Next(0, 4)]
                : FireworkPalettes[_rng.Next(FireworkPalettes.Length)];
            bool willow = (_rng.NextDouble() < 0.42);
            BurstSpec spec = new BurstSpec();
            spec.Count = 86;
            spec.VMin = willow ? 130.0 : 160.0;
            spec.VMax = willow ? 220.0 : 265.0;
            spec.ConeDir = 0.0;
            spec.ConeHalf = Math.PI;
            spec.Drag = willow ? 2.1 : 1.8;
            spec.Gravity = willow ? 115.0 : 90.0;
            spec.LifeMin = 1.05;
            spec.LifeMax = 1.40;
            spec.Hdr0 = 2.6;
            spec.R = pal[0];
            spec.G = pal[1];
            spec.B = pal[2];
            spec.SizeKind = willow ? 1 : 0;
            spec.IsWillow = willow;
            SpawnBurst(cx, cy, spec);
        }

        private void SpawnFireworkRocket(bool avoidTextBand)
        {
            if (_fwCount >= _fwPool.Length - 20) return;
            double ty = _bh * (0.14 + _rng.NextDouble() * 0.28);
            if (avoidTextBand && ty >= _textTopY - 22.0 && ty <= _textBottomY + 22.0)
            {
                ty = Math.Max(_bh * 0.10, _textTopY - 32.0);
            }
            FireworkSpark r = new FireworkSpark();
            r.X = _bw * (0.12 + _rng.NextDouble() * 0.76);
            r.Y = _bh + 4.0;
            r.Vx = (_rng.NextDouble() - 0.5) * 48.0;
            r.Vy = -420.0 - _rng.NextDouble() * 140.0;
            r.Drag = 0.2;
            r.Gravity = 90.0;
            r.R = 255; r.G = 236; r.B = 152;
            r.Life = 1.25;
            r.MaxLife = 1.25;
            r.Hdr0 = 2.0;
            r.IsRocket = true;
            r.TargetY = ty;
            r.SizeKind = 2;
            _fwPool[_fwCount++] = r;
        }

        private void SpawnMeteor(bool isBolide, bool avoidTextBand)
        {
            if (_meteorCount >= _meteorPool.Length) return;
            bool leftToRight = isBolide || (_rng.NextDouble() < 0.78);
            double sx = isBolide ? (_bw * 0.04) : (leftToRight ? (_bw * (-0.04 + _rng.NextDouble() * 0.72)) : (_bw * (0.28 + _rng.NextDouble() * 0.72)));
            double sy = isBolide ? (_bh * 0.14) : (_bh * (-0.03 + _rng.NextDouble() * 0.34));
            if (avoidTextBand && !isBolide && sy >= _textTopY - 20.0 && sy <= _textBottomY + 20.0)
            {
                sy = Math.Max(8.0, _textTopY - 34.0);
            }
            double spd = isBolide ? 1280.0 : (900.0 + _rng.NextDouble() * 500.0);
            double ang = isBolide ? 0.34 : (leftToRight ? (0.36 + _rng.NextDouble() * 0.16) : (Math.PI - 0.36 - _rng.NextDouble() * 0.16));
            bool rose = (_rng.NextDouble() < 0.35);

            Meteor m = new Meteor();
            m.X = sx; m.Y = sy;
            m.Vx = Math.Cos(ang) * spd;
            m.Vy = Math.Sin(ang) * spd;
            m.R = isBolide ? 255 : (rose ? 255 : 196);
            m.G = isBolide ? 246 : (rose ? 174 : 232);
            m.B = isBolide ? 228 : 255;
            m.Life = isBolide ? 0.85 : (0.58 + _rng.NextDouble() * 0.34);
            m.MaxLife = m.Life;
            m.Hdr = isBolide ? (_reducedFlash ? 2.4 : 4.8) : 2.1;
            m.IsBolide = isBolide;
            _meteorPool[_meteorCount++] = m;
        }

        // ==================== HDR Kernel Stamping with Radial Stretch ====================

        private void StampKernelHdr(double fx, double fy, double rLinear, double gLinear, double bLinear, int sizeKind, double dirX, double dirY, double stretch)
        {
            if (rLinear <= 0.001 && gLinear <= 0.001 && bLinear <= 0.001) return;

            int rQ12 = (int)(rLinear * 4096.0);
            int gQ12 = (int)(gLinear * 4096.0);
            int bQ12 = (int)(bLinear * 4096.0);
            if (rQ12 > 65535) rQ12 = 65535;
            if (gQ12 > 65535) gQ12 = 65535;
            if (bQ12 > 65535) bQ12 = 65535;

            if (_quality >= 3 && sizeKind > 1 && sizeKind != 4) sizeKind = 1;
            StampSingleKernel((int)Math.Round(fx), (int)Math.Round(fy), rQ12, gQ12, bQ12, sizeKind);

            // Radial velocity streak 3-tap (L0 only, when flare stretch > 0.05)
            if (stretch > 0.05 && _quality == 0)
            {
                double step = stretch;
                StampSingleKernel((int)Math.Round(fx - dirX * step), (int)Math.Round(fy - dirY * step),
                    (rQ12 * 154) >> 8, (gQ12 * 154) >> 8, (bQ12 * 154) >> 8, 0);
                StampSingleKernel((int)Math.Round(fx - dirX * step * 2.0), (int)Math.Round(fy - dirY * step * 2.0),
                    (rQ12 * 92) >> 8, (gQ12 * 92) >> 8, (bQ12 * 92) >> 8, 0);
                StampSingleKernel((int)Math.Round(fx - dirX * step * 3.0), (int)Math.Round(fy - dirY * step * 3.0),
                    (rQ12 * 51) >> 8, (gQ12 * 51) >> 8, (bQ12 * 51) >> 8, 0);
            }
        }

        private void StampSingleKernel(int cx, int cy, int rQ12, int gQ12, int bQ12, int sizeKind)
        {
            int[] kern;
            int rad;
            if (sizeKind == 0) { kern = _kernSmall; rad = 2; }
            else if (sizeKind == 1) { kern = _kernMed; rad = 3; }
            else if (sizeKind == 2) { kern = _kernLarge; rad = 4; }
            else if (sizeKind == 3) { kern = _kernStar; rad = 6; }
            else if (sizeKind == 4) { kern = _kernBurst; rad = 14; }
            else { kern = _kernMist; rad = 8; }

            if (cx < -rad || cx >= _bw + rad || cy < -rad || cy >= _bh + rad) return;
            int side = rad * 2 + 1;
            int y0 = Math.Max(0, cy - rad);
            int y1 = Math.Min(_bh - 1, cy + rad);
            int x0 = Math.Max(0, cx - rad);
            int x1 = Math.Min(_bw - 1, cx + rad);

            for (int y = y0; y <= y1; y++)
            {
                _rowDirty[y] = true;
                int rowOff = y * _bw;
                int kRow = (y - (cy - rad)) * side - (cx - rad);
                for (int x = x0; x <= x1; x++)
                {
                    int w = kern[kRow + x];
                    if (w <= 0) continue;
                    int idx = rowOff + x;
                    int nr = _accR[idx] + ((rQ12 * w) >> 8);
                    int ng = _accG[idx] + ((gQ12 * w) >> 8);
                    int nb = _accB[idx] + ((bQ12 * w) >> 8);
                    _accR[idx] = (nr > 65535) ? 65535 : nr;
                    _accG[idx] = (ng > 65535) ? 65535 : ng;
                    _accB[idx] = (nb > 65535) ? 65535 : nb;
                }
            }
        }

        private static void Rotate3D(double x, double y, double z, double rx, double ry, double rz, out double ox, out double oy, out double oz)
        {
            double cz = Math.Cos(rz), sz = Math.Sin(rz);
            double x1 = x * cz - y * sz;
            double y1 = x * sz + y * cz;
            double z1 = z;

            double cx = Math.Cos(rx), sx = Math.Sin(rx);
            double x2 = x1;
            double y2 = y1 * cx - z1 * sx;
            double z2 = y1 * sx + z1 * cx;

            double cy = Math.Cos(ry), sy = Math.Sin(ry);
            ox = x2 * cy + z2 * sy;
            oy = y2;
            oz = -x2 * sy + z2 * cy;
        }

        // ==================== Shared Dragon Figure-8 Path (C5) ====================

        private void ComputeDragonHead(double t, double cx, double cy, out double hx, out double hy)
        {
            // Periodic 0.4s sprint every 3.0s
            double mod3 = t % 3.0;
            double sprintBoost = (mod3 > 2.4 && mod3 < 2.8) ? (0.24 * Math.Sin((mod3 - 2.4) / 0.4 * Math.PI)) : 0.0;
            double ts = t + sprintBoost;
            hx = cx + 0.36 * _bw * Math.Sin(0.76 * ts + 0.55);
            hy = cy + 0.23 * _bh * Math.Sin(1.52 * ts + 1.10);
        }

        // ==================== Main Frame Step, Post-Processing & Quality Manager ====================

        public void StepAndRender(double dt, double elapsed, double mouseNormX, double mouseNormY, bool mouseActive, double globalFade, WriteableBitmap targetBitmap)
        {
            Stopwatch frameSw = Stopwatch.StartNew();
            if (dt > 0.05) dt = 0.05;
            if (dt < 0.001) dt = 0.001;
            _frameIdx++;

            double phaseLocalT, phaseNorm01;
            _phase = _interactiveMode
                ? ResolveInteractivePhase(elapsed, out phaseLocalT, out phaseNorm01)
                : ResolvePhase(_kind, elapsed, out phaseLocalT, out phaseNorm01);

            bool inMorph = (_phase == ShowPhase.Morph || _phase == ShowPhase.Hold);
            bool inScatter = (_phase == ShowPhase.Scatter);
            double centerX = _bw * 0.5;
            double centerY = _bh * 0.50;
            double scale = Math.Min(_bw, _bh) * 0.46;
            double mx = mouseNormX * _bw;
            double my = mouseNormY * _bh;

            // Update show-specific storyboard curves (_exposure, _stretch, _rayGain, _shockR, _eclipseR0, one-shot events)
            UpdateStoryboardState(dt, elapsed, phaseLocalT, phaseNorm01, centerX, centerY, scale, mx, my, mouseActive);

            // Frame-rate independent exponential trail decay (identical length at 30/60/120/144Hz!)
            double baseDecay60;
            if (_phase == ShowPhase.Morph)
            {
                baseDecay60 = 0.68 * (1.0 - phaseNorm01) + 0.38 * phaseNorm01;
            }
            else if (_phase == ShowPhase.Hold)
            {
                baseDecay60 = 0.38;
            }
            else if (inScatter)
            {
                baseDecay60 = 0.64;
            }
            else if (_kind == EasterEggShowKind.StarryDayArmillary)
            {
                baseDecay60 = 0.72;
            }
            else if (_kind == EasterEggShowKind.ChristmasTree)
            {
                baseDecay60 = 0.58;
            }
            else
            {
                baseDecay60 = 0.68;
            }

            int decayQ12 = (int)Math.Round(4096.0 * Math.Pow(baseDecay60, dt * 60.0));
            if (decayQ12 < 0) decayQ12 = 0;
            if (decayQ12 > 4000) decayQ12 = 4000;

            for (int y = 0; y < _bh; y++)
            {
                if (!_rowDirty[y]) continue;
                int rowOff = y * _bw;
                bool anyAlive = false;
                for (int x = 0; x < _bw; x++)
                {
                    int idx = rowOff + x;
                    int r = _accR[idx];
                    int g = _accG[idx];
                    int b = _accB[idx];
                    if ((r | g | b) == 0) continue;
                    r = (r * decayQ12) >> 12;
                    g = (g * decayQ12) >> 12;
                    b = (b * decayQ12) >> 12;
                    if (r < 6) r = 0;
                    if (g < 6) g = 0;
                    if (b < 6) b = 0;
                    _accR[idx] = r;
                    _accG[idx] = g;
                    _accB[idx] = b;
                    if ((r | g | b) != 0) anyAlive = true;
                }
                _rowDirty[y] = anyAlive;
            }

            double parallaxX = mouseActive ? ((mouseNormX - 0.5) * 0.34) : 0.0;
            double parallaxY = mouseActive ? ((mouseNormY - 0.5) * 0.18) : 0.0;

            double springK = inMorph ? 12.2 : ((elapsed < 1.2) ? 8.2 : 14.0);
            double damp = Math.Exp(-(inMorph ? 5.4 : 5.8) * dt);
            double scatterDrag = Math.Exp(-1.2 * dt);
            double morphBlend = (_phase == ShowPhase.Hold) ? 1.0 : ((_phase == ShowPhase.Morph) ? Smoothstep(0.0, 0.85, phaseNorm01) : 0.0);
            double formAlpha = Math.Min(1.0, elapsed / 0.36);
            double scatterFade = inScatter ? Math.Max(0.0, 1.0 - phaseNorm01) : 1.0;
            double brightAll = formAlpha * scatterFade * globalFade;
            double cullBoost = (_quality >= 2) ? 1.40 : 1.0;

            // Sweep beam x-coord for Hold phase CARPE DIEM shimmer (every 2.4s, 60px wide, x1.8)
            double holdSweepX = ((elapsed % 2.4) / 2.4) * (_bw + 160.0) - 80.0;

            for (int i = 0; i < _parts.Length; i++)
            {
                Particle p = _parts[i];

                // Role 9: Continuous ambient snow / embers / dust / stars
                if (p.Role == 9)
                {
                    if (_quality >= 2 && (i & 1) == 1) continue; // L2+ halves ambient cost (text particles untouched!)
                    if (_kind == EasterEggShowKind.ChristmasTree)
                    {
                        p.Y += p.P0 * dt;
                        p.X += Math.Sin(elapsed * p.P2 * Math.PI * 2.0 + p.Phase) * p.P1 * dt;
                        if (p.Y > _bh + 8) { p.Y = -6; p.X = _rng.NextDouble() * _bw; }
                        if (p.X < -8) p.X = _bw + 6;
                        if (p.X > _bw + 8) p.X = -6;
                    }
                    else if (_kind == EasterEggShowKind.SpringDragon)
                    {
                        p.Y += p.P0 * dt;
                        p.X += (p.P1 + Math.Sin(elapsed * 2.1 + p.Phase) * 18.0) * dt;
                        if (p.Y < -8) { p.Y = _bh + 6; p.X = _rng.NextDouble() * _bw; }
                    }
                    else
                    {
                        p.X += p.P0 * dt;
                        p.Y += p.P1 * dt;
                        if (p.X < -6) p.X = _bw + 4;
                        if (p.X > _bw + 6) p.X = -4;
                        if (p.Y < -6) p.Y = _bh + 4;
                        if (p.Y > _bh + 6) p.Y = -4;
                    }

                    // Text mask brightness attenuation (70% reduction behind text so letters stay razor sharp!)
                    double textAtten = 1.0;
                    if (morphBlend > 0.01)
                    {
                        int txI = (int)p.X, tyI = (int)p.Y;
                        if (txI >= 0 && txI < _bw && tyI >= 0 && tyI < _bh)
                        {
                            textAtten = 1.0 - 0.70 * (_textMask[tyI * _bw + txI] / 255.0) * morphBlend;
                        }
                    }

                    double sin01 = 0.5 + 0.5 * Math.Sin(elapsed * p.Speed + p.Phase);
                    double twAmb = (0.22 + 0.78 * sin01) * brightAll * 0.42 * textAtten * cullBoost;
                    StampKernelHdr(p.X, p.Y, (p.R / 255.0) * twAmb, (p.G / 255.0) * twAmb, (p.B / 255.0) * twAmb, p.SizeKind, 0, 0, 0);
                    _parts[i] = p;
                    continue;
                }

                // L2+ non-text particle thinning (NEVER culls particles that form the headline text!)
                if (_quality >= 2 && !inMorph && (i & 1) == 1)
                {
                    continue;
                }

                double targetX = centerX, targetY = centerY;
                double hdrGain = 1.0;
                double radDirX = 0.0, radDirY = 0.0, localStretch = 0.0;

                if (inScatter)
                {
                    double dx = p.X - centerX;
                    double dy = p.Y - centerY;
                    double d = Math.Sqrt(dx * dx + dy * dy) + 20.0;
                    p.Vx = (p.Vx + ((dx / d) * 190.0 + Math.Sin(p.Phase + elapsed * 3.0) * 65.0) * dt) * scatterDrag;
                    p.Vy = (p.Vy + ((dy / d) * 150.0 - 95.0) * dt) * scatterDrag;
                    p.X += p.Vx * dt;
                    p.Y += p.Vy * dt;
                }
                else if (inMorph && p.HasTextTarget)
                {
                    // Staggered center-outward arrival delay for CARPE DIEM!
                    double distNorm = Math.Abs(p.Tx - centerX) / Math.Max(1.0, _bw * 0.5);
                    double arriveDelay = (_kind == EasterEggShowKind.StarryDayArmillary) ? (distNorm * 0.48) : 0.0;
                    if (_phase == ShowPhase.Morph && phaseLocalT < arriveDelay)
                    {
                        // Brief outward radial toss before snapping to text
                        p.Vx *= damp;
                        p.Vy *= damp;
                        p.X += p.Vx * dt;
                        p.Y += p.Vy * dt;
                        hdrGain = 1.15;
                    }
                    else
                    {
                        targetX = p.Tx;
                        targetY = p.Ty;
                        p.Vx = (p.Vx + (targetX - p.X) * springK * 4.4 * dt) * damp;
                        p.Vy = (p.Vy + (targetY - p.Y) * springK * 4.4 * dt) * damp;

                        if (mouseActive)
                        {
                            double mdx = p.X - mx;
                            double mdy = p.Y - my;
                            double md2 = mdx * mdx + mdy * mdy;
                            const double repR = 54.0;
                            if (md2 < repR * repR && md2 > 0.5)
                            {
                                double md = Math.Sqrt(md2);
                                double f = (1.0 - md / repR) * 1150.0 * dt;
                                p.Vx += (mdx / md) * f;
                                p.Vy += (mdy / md) * f;
                            }
                        }

                        p.X += p.Vx * dt;
                        p.Y += p.Vy * dt;
                    }
                }
                else if ((p.Flags & FlagBallistic) != 0)
                {
                    // Ballistic CME / Coronal Rain / Dragon Gold Flame mode!
                    p.Life -= (float)dt;
                    if (p.Life <= 0f)
                    {
                        p.Flags = (byte)(p.Flags & ~FlagBallistic);
                    }
                    else if ((p.Flags & FlagCoronalRain) != 0)
                    {
                        // Coronal rain curves gracefully back toward black sun limb
                        double dx = _eclipseCenterX - p.X;
                        double dy = _eclipseCenterY - p.Y;
                        double d = Math.Sqrt(dx * dx + dy * dy) + 8.0;
                        double pull = 0.25 * scale;
                        p.Vx = (p.Vx + (dx / d) * pull * 2.2 * dt) * Math.Exp(-0.8 * dt);
                        p.Vy = (p.Vy + (dy / d) * pull * 2.2 * dt) * Math.Exp(-0.8 * dt);
                        p.X += p.Vx * dt;
                        p.Y += p.Vy * dt;
                        hdrGain = 1.6 * Math.Min(1.0, p.Life / Math.Max(0.1, p.MaxLife));
                    }
                    else
                    {
                        // CME plasma cone: feathery filaments (drag 1.35/s, controlled HDR so filaments stay sculpted!)
                        double bDrag = Math.Exp(-(1.15 + 0.45 * p.P1) * dt);
                        p.Vx *= bDrag;
                        p.Vy *= bDrag;
                        p.X += p.Vx * dt;
                        p.Y += p.Vy * dt;
                        double age = Math.Max(0.0, p.MaxLife - p.Life);
                        double peakHdr = _reducedFlash ? 1.45 : 2.35;
                        hdrGain = peakHdr * Math.Exp(-age / 0.52);
                        double spd = Math.Sqrt(p.Vx * p.Vx + p.Vy * p.Vy) + 1.0;
                        radDirX = p.Vx / spd;
                        radDirY = p.Vy / spd;
                        localStretch = Math.Min(12.0, spd * 0.022);
                    }
                }
                else
                {
                    ComputeShapeTarget(ref p, elapsed, phaseLocalT, phaseNorm01, centerX, centerY, scale, parallaxX, parallaxY,
                        out targetX, out targetY, out hdrGain);
                    if (hdrGain <= 0.001)
                    {
                        // Not yet revealed (e.g. Christmas Tree bottom-up growth delay)
                        p.X = targetX;
                        p.Y = targetY;
                        _parts[i] = p;
                        continue;
                    }
                    p.Vx = (p.Vx + (targetX - p.X) * springK * 4.4 * dt) * damp;
                    p.Vy = (p.Vy + (targetY - p.Y) * springK * 4.4 * dt) * damp;
                    p.X += p.Vx * dt;
                    p.Y += p.Vy * dt;

                    // Radial flare stretch for Starry Day solar corona & wind during CME burst
                    if (_kind == EasterEggShowKind.StarryDayArmillary && _stretch > 0.05 && (p.Role >= 1 && p.Role <= 3))
                    {
                        double dx = p.X - _eclipseCenterX;
                        double dy = p.Y - _eclipseCenterY;
                        double dist = Math.Sqrt(dx * dx + dy * dy) + 1.0;
                        radDirX = dx / dist;
                        radDirY = dy / dist;
                        localStretch = Math.Min(12.0, 0.045 * dist * _stretch);
                    }
                }

                // Dynamic color blending (including H-alpha magnetic arch footpoint white-gold -> magenta apex!)
                double baseR = p.R, baseG = p.G, baseB = p.B;
                if (_kind == EasterEggShowKind.StarryDayArmillary && p.Role == 4 && !inMorph)
                {
                    double archS = (p.P1 + elapsed * 0.30) % 1.0;
                    double apex = Math.Sin(archS * Math.PI); // 0 at footpoints -> 1 at arch top
                    baseR = 255.0;
                    baseG = 236.0 * (1.0 - apex) + 46.0 * apex;
                    baseB = 192.0 * (1.0 - apex) + 128.0 * apex;
                }

                double cr = (baseR * (1.0 - morphBlend) + p.Tr * morphBlend) / 255.0;
                double cg = (baseG * (1.0 - morphBlend) + p.Tg * morphBlend) / 255.0;
                double cb = (baseB * (1.0 - morphBlend) + p.Tb * morphBlend) / 255.0;

                double tw = 0.72 + 0.28 * (0.5 + 0.5 * Math.Sin(elapsed * p.Speed + p.Phase));
                if (inMorph && p.HasTextTarget)
                {
                    // Prevent text overexposure: baseGain 0.62 + subtle shimmer sweep (every 2.4s, 60px wide)
                    double dxSweep = p.X - holdSweepX;
                    double sweepBoost = (_phase == ShowPhase.Hold)
                        ? (0.80 * Math.Exp(-(dxSweep * dxSweep) / (30.0 * 30.0)))
                        : 0.22 * Math.Exp(-Math.Pow(((p.X / _bw) - ((elapsed * 0.42) % 1.4 - 0.2)) * 6.5, 2.0));
                    tw = 0.88 + 0.12 * (0.5 + 0.5 * Math.Sin(elapsed * 2.6 + p.Phase)) + sweepBoost;
                }

                double baseGain = (inMorph && p.HasTextTarget) ? 0.78 : 0.82;
                double lum = Math.Max(0.0, hdrGain * tw * brightAll * baseGain * (_quality >= 2 && !inMorph ? cullBoost : 1.0));
                int sk = (inMorph && p.HasTextTarget) ? ((i % 4 == 0) ? 1 : 0) : p.SizeKind;

                StampKernelHdr(p.X, p.Y, cr * lum, cg * lum, cb * lum, sk, radDirX, radDirY, localStretch);
                _parts[i] = p;
            }

            // Crisp optical Diamond Ring diffraction spikes on solar limb during Reveal & Climax!
            if (_kind == EasterEggShowKind.StarryDayArmillary && (_phase == ShowPhase.Reveal || _phase == ShowPhase.Climax || _phase == ShowPhase.PreClimax))
            {
                double spikeEnv = (_phase == ShowPhase.Reveal)
                    ? Math.Sin(phaseNorm01 * Math.PI)
                    : ((_phase == ShowPhase.PreClimax) ? (0.35 * phaseNorm01) : 1.0);
                double spikeGain = spikeEnv * brightAll * (_reducedFlash ? 1.35 : 2.85);
                if (spikeGain > 0.05)
                {
                    double drX = _eclipseCenterX + Math.Cos(_flareAng) * _eclipseR0;
                    double drY = _eclipseCenterY + Math.Sin(_flareAng) * _eclipseR0;
                    double mainLen = scale * ((_phase == ShowPhase.Climax) ? 0.86 : 0.64) * (0.65 + 0.35 * spikeEnv);
                    double diagLen = mainLen * 0.52;
                    for (int arm = 0; arm < 8; arm++)
                    {
                        bool isMain = (arm < 4);
                        double ang = (isMain ? (arm * Math.PI * 0.5) : ((arm - 4) * Math.PI * 0.5 + Math.PI * 0.25)) + 0.14;
                        double len = isMain ? mainLen : diagLen;
                        int steps = isMain ? 28 : 16;
                        double cd = Math.Cos(ang), sd = Math.Sin(ang);
                        for (int st = 1; st <= steps; st++)
                        {
                            double u = (double)st / steps;
                            double fall = Math.Exp(-u * (isMain ? 3.2 : 3.8)) * (isMain ? 1.0 : 0.52);
                            double gx = drX + cd * (u * len);
                            double gy = drY + sd * (u * len);
                            double gLum = spikeGain * fall;
                            StampKernelHdr(gx, gy, gLum * 1.0, gLum * (0.96 - 0.18 * u), gLum * (0.86 - 0.36 * u), 0, 0, 0, 0);
                        }
                    }
                }
            }

            // Crisp 4-point diffraction star-topper cross on Christmas Tree!
            if (_kind == EasterEggShowKind.ChristmasTree && !inMorph && !inScatter && elapsed > 1.45)
            {
                double topFade = Math.Min(1.0, (elapsed - 1.45) / 0.45) * brightAll;
                double topX = centerX;
                double topY = centerY - 0.84 * scale * 0.96;
                double sLen = scale * 0.20;
                double sGain = topFade * (_reducedFlash ? 1.15 : 1.75);
                for (int arm = 0; arm < 4; arm++)
                {
                    double ang = arm * Math.PI * 0.5 + Math.Sin(elapsed * 1.2) * 0.06;
                    double cd = Math.Cos(ang), sd = Math.Sin(ang);
                    for (int st = 1; st <= 14; st++)
                    {
                        double u = (double)st / 14.0;
                        double fall = Math.Exp(-u * 3.1);
                        StampKernelHdr(topX + cd * u * sLen, topY + sd * u * sLen, sGain * fall, sGain * fall * 0.94, sGain * fall * 0.68, 0, 0, 0, 0);
                    }
                }
            }

            // Starry Day Shockwave Ring sweeping outward across Astrolabe framing rings!
            if (_kind == EasterEggShowKind.StarryDayArmillary && _shockR > 0.0 && _shockR < scale * 1.45)
            {
                double ringAlpha = Math.Max(0.0, 1.0 - _shockR / (scale * 1.45)) * brightAll * (_reducedFlash ? 1.0 : 1.85);
                int segs = (_quality >= 2) ? 64 : 128;
                for (int s = 0; s < segs; s++)
                {
                    double a = (s / (double)segs) * Math.PI * 2.0;
                    double rx = _eclipseCenterX + Math.Cos(a) * _shockR;
                    double ry = _eclipseCenterY + Math.Sin(a) * _shockR;
                    // Ionized golden-ivory shock front with delicate blue-cyan outer rim!
                    StampKernelHdr(rx, ry, ringAlpha * 1.0, ringAlpha * 0.92, ringAlpha * 0.74, 0, 0, 0, 0);
                }
            }

            // Update pooled fireworks & bursts (O(1) swap-remove, zero GC!)
            UpdateFireworkPool(dt, elapsed, brightAll, morphBlend, inScatter);

            // Update pooled meteors & bolide (O(1) swap-remove, zero GC!)
            UpdateMeteorPool(dt, elapsed, brightAll, morphBlend, inScatter);

            // Post-process: 1/4-res Bloom + Radial Solar God-Rays -> Black Sun negative alpha -> Scrim -> LUT Tone Map + Blue Noise
            RenderPostAndToneMap(brightAll, morphBlend, targetBitmap);

            // Track frame render time EMA and update adaptive 3-tier quality (L0..L3)
            frameSw.Stop();
            LastFrameMs = frameSw.Elapsed.TotalMilliseconds;
            UpdateAdaptiveQuality(dt, LastFrameMs);
        }

        private void UpdateStoryboardState(
            double dt, double elapsed, double phaseLocalT, double phaseNorm01,
            double cx, double cy, double scale, double mx, double my, bool mouseActive)
        {
            double maxExpCap = _reducedFlash ? 1.38 : 3.80;
            _exposure = 1.0;
            _stretch = 0.0;
            _rayGain = 0.0;
            _eclipseDarkAlpha = 0.0;

            if (_kind == EasterEggShowKind.StarryDayArmillary)
            {
                if (mouseActive && (_interactiveMode ? (_phase <= ShowPhase.PreClimax) : (elapsed < 3.4)))
                {
                    _flareAng = Math.Atan2(my - cy, mx - cx);
                }
                double baseR0 = 0.15 * scale;

                if (_phase == ShowPhase.Gather)
                {
                    _eclipseCenterX = cx; _eclipseCenterY = cy;
                    _eclipseR0 = baseR0;
                    _eclipseDarkAlpha = 0.88 * EaseOutCubic(phaseNorm01);
                    _rayGain = 0.10 * phaseNorm01;
                }
                else if (_phase == ShowPhase.Reveal)
                {
                    _eclipseCenterX = cx; _eclipseCenterY = cy;
                    _eclipseR0 = baseR0;
                    _eclipseDarkAlpha = 0.88;
                    double dPulse = Math.Sin(phaseNorm01 * Math.PI);
                    _exposure = 1.0 + (_reducedFlash ? 0.25 : 0.95) * dPulse;
                    _rayGain = 0.55 * dPulse + 0.20;
                    if (!_diamondTriggered)
                    {
                        _diamondTriggered = true;
                        BurstSpec sp = new BurstSpec
                        {
                            Count = 42, VMin = 40, VMax = 150, ConeDir = _flareAng, ConeHalf = 0.65,
                            Drag = 2.6, Gravity = 0, LifeMin = 0.35, LifeMax = 0.70, Hdr0 = _reducedFlash ? 1.8 : 3.6,
                            R = 255, G = 250, B = 220, SizeKind = 1
                        };
                        SpawnBurst(cx + Math.Cos(_flareAng) * baseR0, cy + Math.Sin(_flareAng) * baseR0, sp);
                    }
                }
                else if (_phase == ShowPhase.Build)
                {
                    _eclipseCenterX = cx; _eclipseCenterY = cy;
                    _eclipseR0 = baseR0;
                    _eclipseDarkAlpha = 0.88;
                    _rayGain = 0.45 * EaseOutCubic(phaseNorm01);
                }
                else if (_phase == ShowPhase.PreClimax)
                {
                    _eclipseCenterX = cx; _eclipseCenterY = cy;
                    _eclipseR0 = baseR0;
                    _eclipseDarkAlpha = 0.88;
                    _rayGain = 0.45 + 0.35 * phaseNorm01;
                    _exposure = 1.0 + 0.35 * phaseNorm01;
                }
                else if (_phase == ShowPhase.Climax)
                {
                    _eclipseCenterX = cx; _eclipseCenterY = cy;
                    _eclipseR0 = baseR0;
                    _eclipseDarkAlpha = 0.88;
                    // 80ms linear exposure attack -> peak E=3.8 (or 1.38 in reduced flash!)
                    double atk = Math.Min(1.0, phaseLocalT / 0.08);
                    _exposure = 1.0 + (maxExpCap - 1.0) * atk;
                    _rayGain = _reducedFlash ? 0.55 : 1.20;
                    _stretch = Math.Min(1.0, phaseLocalT / 0.12);
                }
                else if (_phase == ShowPhase.Burst)
                {
                    _eclipseCenterX = cx; _eclipseCenterY = cy;
                    _eclipseR0 = baseR0;
                    _eclipseDarkAlpha = 0.88;
                    _exposure = 1.0 + (maxExpCap - 1.0) * Math.Exp(-phaseLocalT / 0.45);
                    _stretch = Math.Exp(-phaseLocalT / 0.55);
                    _rayGain = 0.45 + (_reducedFlash ? 0.20 : 0.75) * Math.Exp(-phaseLocalT / 0.45);

                    if (!_cmeTriggered)
                    {
                        _cmeTriggered = true;
                        _shockR = baseR0 * 1.05;
                        // Launch all 420 Role 5 prominence particles in 5 feathery CME plasma filaments (+-0.46 rad)!
                        for (int i = 0; i < _parts.Length; i++)
                        {
                            if (_parts[i].Role != 5) continue;
                            int fil = i % 5;
                            double filOffset = (fil - 2.0) * 0.19;
                            double a = _flareAng + filOffset + (_rng.NextDouble() - 0.5) * 0.14;
                            double spd = (0.45 + Math.Pow(_rng.NextDouble(), 0.72) * 1.95) * scale;
                            _parts[i].X = cx + Math.Cos(a) * baseR0 * (1.06 + _rng.NextDouble() * 0.25);
                            _parts[i].Y = cy + Math.Sin(a) * baseR0 * (1.06 + _rng.NextDouble() * 0.25);
                            _parts[i].Vx = Math.Cos(a) * spd;
                            _parts[i].Vy = Math.Sin(a) * spd;
                            _parts[i].Life = 0.95f + (float)(_rng.NextDouble() * 0.45);
                            _parts[i].MaxLife = _parts[i].Life;
                            _parts[i].Flags = FlagBallistic;
                        }
                    }
                    if (_shockR > 0.0) _shockR += 1.6 * scale * dt;
                }
                else if (_phase == ShowPhase.Settle)
                {
                    _eclipseCenterX = cx; _eclipseCenterY = cy;
                    _eclipseR0 = baseR0;
                    _eclipseDarkAlpha = 0.88;
                    _exposure = 1.0 + 0.30 * Math.Exp(-phaseLocalT / 0.35);
                    _rayGain = 0.45;
                    if (_shockR > 0.0) _shockR += 1.6 * scale * dt;
                    if (!_rainTriggered)
                    {
                        _rainTriggered = true;
                        for (int i = 0; i < _parts.Length; i++)
                        {
                            if (_parts[i].Role == 5 && (i % 2 == 0))
                            {
                                _parts[i].Flags = (byte)(FlagBallistic | FlagCoronalRain);
                                _parts[i].Life = 1.25f;
                                _parts[i].MaxLife = 1.25f;
                            }
                        }
                    }
                }
                else if (_phase == ShowPhase.Morph)
                {
                    double e = EaseOutCubic(phaseNorm01);
                    _eclipseCenterX = cx;
                    _eclipseCenterY = cy * (1.0 - e) + (_bh * 0.26) * e;
                    _eclipseR0 = baseR0 * (1.0 - 0.45 * e); // shrinks smoothly to 0.55*R0 above CARPE DIEM!
                    _eclipseDarkAlpha = 0.88;
                    _rayGain = 0.35;
                    _shockR = -1.0;

                    if (!_morphBurstTriggered)
                    {
                        _morphBurstTriggered = true;
                        for (int i = 0; i < _parts.Length; i++)
                        {
                            if (!_parts[i].HasTextTarget) continue;
                            _parts[i].Flags = 0;
                            double dx = _parts[i].X - cx;
                            double dy = _parts[i].Y - cy;
                            double d = Math.Sqrt(dx * dx + dy * dy) + 12.0;
                            double kick = 150.0 + _rng.NextDouble() * 190.0;
                            _parts[i].Vx += (dx / d) * kick;
                            _parts[i].Vy += (dy / d) * kick;
                        }
                    }
                }
                else if (_phase == ShowPhase.Hold)
                {
                    _eclipseCenterX = cx;
                    _eclipseCenterY = _bh * 0.26;
                    _eclipseR0 = baseR0 * 0.55;
                    _eclipseDarkAlpha = 0.88;
                    _rayGain = 0.35;
                }
                else
                {
                    _eclipseCenterX = cx;
                    _eclipseCenterY = _bh * 0.26;
                    _eclipseR0 = baseR0 * 0.55;
                    _eclipseDarkAlpha = 0.88 * Math.Max(0.0, 1.0 - phaseNorm01);
                    _rayGain = 0.35 * Math.Max(0.0, 1.0 - phaseNorm01);
                }
                return;
            }

            // Other 3 shows: Climax exposure & one-shot choreography events!
            if (_kind == EasterEggShowKind.ChristmasTree)
            {
                if (_phase == ShowPhase.Climax)
                {
                    _exposure = 1.0 + (_reducedFlash ? 0.25 : 0.80) * Math.Sin(phaseNorm01 * Math.PI);
                    if (!_treeSweepRingTriggered)
                    {
                        _treeSweepRingTriggered = true;
                        BurstSpec sp = new BurstSpec
                        {
                            Count = 60, VMin = 70, VMax = 180, ConeDir = 0, ConeHalf = Math.PI,
                            Drag = 2.0, Gravity = 30, LifeMin = 0.5, LifeMax = 0.9, Hdr0 = 2.4,
                            R = 255, G = 236, B = 152, SizeKind = 1
                        };
                        SpawnBurst(cx, cy - scale * 0.82, sp);
                    }
                }
                else if (_phase == ShowPhase.Morph && !_morphBurstTriggered)
                {
                    TriggerStandardMorphSwirl(cx, cy);
                }
            }
            else if (_kind == EasterEggShowKind.SpringDragon)
            {
                if (_phase == ShowPhase.Climax || _phase == ShowPhase.Burst)
                {
                    double hx, hy;
                    ComputeDragonHead(elapsed, cx, cy, out hx, out hy);
                    _exposure = 1.0 + (_reducedFlash ? 0.30 : 1.00) * Math.Exp(-phaseLocalT / 0.38);
                    if (!_dragonBreathTriggered)
                    {
                        _dragonBreathTriggered = true;
                        double breathAng = Math.Atan2(cy - hy, cx - hx);
                        BurstSpec flame = new BurstSpec
                        {
                            Count = 110, VMin = 360, VMax = 600, ConeDir = breathAng, ConeHalf = 0.28,
                            Drag = 2.4, Gravity = 25, LifeMin = 0.55, LifeMax = 0.95, Hdr0 = _reducedFlash ? 2.0 : 3.2,
                            R = 255, G = 206, B = 78, SizeKind = 2
                        };
                        SpawnBurst(hx, hy, flame);
                        SpawnFireworkBurst(_bw * 0.20, _bh * 0.24, true);
                        SpawnFireworkBurst(_bw * 0.80, _bh * 0.24, false);
                    }
                }
                else if (_phase == ShowPhase.Morph && !_morphBurstTriggered)
                {
                    TriggerStandardMorphSwirl(cx, cy);
                }
            }
            else // StarryNightGalaxy
            {
                if (_phase == ShowPhase.Reveal && phaseNorm01 > 0.72)
                {
                    // Core ignition surge as accretion finishes!
                    double u = (phaseNorm01 - 0.72) / 0.28;
                    _exposure = 1.0 + (_reducedFlash ? 0.30 : 1.20) * Math.Sin(u * Math.PI);
                }
                else if (_phase == ShowPhase.Climax)
                {
                    _exposure = 1.0 + (_reducedFlash ? 0.25 : 0.90) * Math.Exp(-phaseLocalT / 0.35);
                    if (!_bolideTriggered)
                    {
                        _bolideTriggered = true;
                        SpawnMeteor(true, false);
                    }
                }
                else if (_phase == ShowPhase.Morph && !_morphBurstTriggered)
                {
                    TriggerStandardMorphSwirl(cx, cy);
                }
            }
        }

        private void TriggerStandardMorphSwirl(double cx, double cy)
        {
            _morphBurstTriggered = true;
            for (int i = 0; i < _parts.Length; i++)
            {
                if (!_parts[i].HasTextTarget) continue;
                double dx = _parts[i].X - cx;
                double dy = _parts[i].Y - cy;
                double d = Math.Sqrt(dx * dx + dy * dy) + 12.0;
                double kick = 135.0 + _rng.NextDouble() * 195.0;
                _parts[i].Vx += (dx / d) * kick - (dy / d) * kick * 0.45;
                _parts[i].Vy += (dy / d) * kick + (dx / d) * kick * 0.45;
            }
        }

        // ==================== Per-Show Shape Target Formulas (C3, C4, C5, C6) ====================

        private void ComputeShapeTarget(
            ref Particle p, double elapsed, double phaseLocalT, double phaseNorm01,
            double cx, double cy, double scale, double parX, double parY,
            out double tx, out double ty, out double hdrGain)
        {
            if (_kind == EasterEggShowKind.ChristmasTree)
            {
                // C4: Bottom-up spiral growth entrance (delay = 1.6*(1 - P2)); fully revealed once entering Climax+
                double revealT = 1.6 * (1.0 - p.P2);
                if (elapsed < revealT && _phase < ShowPhase.Climax)
                {
                    tx = cx; ty = cy + scale * 0.76; hdrGain = 0.0;
                    return;
                }
                double age = elapsed - revealT;
                double birthFlash = 1.0 + Math.Exp(-age / 0.30); // HDR 2.0 spark on arrival

                double spin = (p.Role == 3) ? (elapsed * 0.45) : (elapsed * 0.58 + parX);
                double tilt = 0.14 + parY;
                double rx, ry, rz;
                Rotate3D(p.Sx, p.Sy, p.Sz, tilt, spin, 0.0, out rx, out ry, out rz);
                double persp = 1.0 / (1.0 - rz * 0.42);
                tx = cx + rx * scale * 1.06 * persp;
                ty = cy + ry * scale * 0.96 * persp;
                double depth = Math.Max(0.42, Math.Min(1.25, 0.78 + rz * 0.52));
                hdrGain = depth * birthFlash;

                if (p.Role == 1)
                {
                    // Chasing golden light pulses ascending twin ribbon garlands!
                    double s = Math.Sin(Math.PI * 2.0 * (3.0 * p.P0 + 0.8 * elapsed));
                    if (s > 0.0)
                    {
                        double s2 = s * s; double s4 = s2 * s2; double s8 = s4 * s4;
                        hdrGain *= (1.0 + 2.2 * s8);
                    }
                }
                else if (p.Role == 2)
                {
                    // Stochastic bauble sparkle every 0.4s (15% flash to HDR 2.4)
                    int bucket = (int)(elapsed / 0.4);
                    int hash = ((bucket * 73 + (int)p.P0 * 197) & 255);
                    if (hash < 38) hdrGain = Math.Max(hdrGain, _reducedFlash ? 1.6 : 2.4);
                }
                else if (p.Role == 3)
                {
                    hdrGain = (p.P0 < 0.5) ? (_reducedFlash ? 1.8 : 3.0) : 1.55;
                }

                // Pre-morph top-to-bottom golden lighting ring sweep (y: -0.85 -> 0.77 over 0.6s in Climax)
                if (_phase == ShowPhase.Climax)
                {
                    double ringY = -0.85 + 1.62 * phaseNorm01;
                    double dyRing = Math.Abs(p.Sy - ringY);
                    if (dyRing < 0.16)
                    {
                        double boost = 1.0 + 1.5 * (1.0 - dyRing / 0.16);
                        hdrGain *= boost;
                    }
                }
                return;
            }

            if (_kind == EasterEggShowKind.SpringDragon)
            {
                double hx, hy;
                ComputeDragonHead(elapsed, cx, cy, out hx, out hy);

                if (p.Role == 5)
                {
                    // Fleeing flaming dragon pearl hovering clearly ahead of the dragon's open jaws!
                    double px, py;
                    ComputeDragonHead(elapsed + 0.72, cx, cy, out px, out py);
                    double ang = p.P1 + elapsed * 4.2;
                    double rad = (p.P0 < 0.46) ? (scale * 0.068 * p.P2) : (scale * (0.095 + 0.048 * Math.Sin(p.P0 * 24.0 + elapsed * 5.2)));
                    tx = px + Math.Cos(ang) * rad;
                    ty = py + Math.Sin(ang) * rad * 0.92;
                    hdrGain = 1.65;
                    return;
                }
                if (p.Role == 6)
                {
                    // 5 distinct logarithmic-spiral auspicious clouds (dragon weaves through!)
                    int cid = (int)p.P0;
                    double[] ccx = new double[] { 0.18, 0.82, 0.22, 0.78, 0.50 };
                    double[] ccy = new double[] { 0.24, 0.26, 0.76, 0.74, 0.16 };
                    double driftX = Math.Sin(elapsed * 0.35 + cid * 1.4) * 26.0;
                    double driftY = Math.Cos(elapsed * 0.28 + cid * 1.1) * 14.0;
                    double ang = p.P1 + elapsed * 0.22 * ((cid % 2 == 0) ? 1.0 : -1.0);
                    double r = 6.5 * Math.Exp(0.18 * p.P1);
                    tx = _bw * ccx[cid % 5] + driftX + Math.Cos(ang) * r;
                    ty = _bh * ccy[cid % 5] + driftY + Math.Sin(ang) * r * 0.62 + p.P2;
                    hdrGain = 0.82;
                    return;
                }

                // Compute dragon head heading tangent for eyes, antlers, whiskers (resolution-proportional!)
                double hxPrev, hyPrev;
                ComputeDragonHead(elapsed - 0.05, cx, cy, out hxPrev, out hyPrev);
                double headAng = Math.Atan2(hy - hyPrev, hx - hxPrev);
                double cosH = Math.Cos(headAng), sinH = Math.Sin(headAng);
                double nxH = -sinH, nyH = cosH;

                if (p.Role == 1)
                {
                    // Two crisp glowing dragon eyes offset perpendicular to head heading!
                    double eyeBaseX = hx + cosH * (scale * 0.045) + nxH * p.P0 * (scale * 0.060);
                    double eyeBaseY = hy + sinH * (scale * 0.045) + nyH * p.P0 * (scale * 0.060);
                    double eyeR = Math.Max(3.0, scale * 0.026);
                    tx = eyeBaseX + Math.Cos(p.P1) * eyeR * p.P2;
                    ty = eyeBaseY + Math.Sin(p.P1) * eyeR * p.P2;
                    hdrGain = 2.0;
                    return;
                }
                if (p.Role == 2)
                {
                    // Sculpted Imperial dragon horns sweeping gracefully back-and-outward
                    double side = p.P0, f = p.P1;
                    double back = -(scale * 0.06) - f * (scale * 0.18);
                    double outW = side * ((scale * 0.05) + f * (scale * 0.15) + Math.Sin(f * Math.PI) * scale * 0.03);
                    tx = hx + cosH * back + nxH * outW;
                    ty = hy + sinH * back + nyH * outW;
                    hdrGain = 1.35;
                    return;
                }
                if (p.Role == 3)
                {
                    // Flowing curled whiskers streaming back alongside the snout!
                    double side = p.P0, f = p.P1;
                    double fwd = (scale * 0.08) - f * (scale * 0.18);
                    double wave = Math.Sin(elapsed * 5.2 + f * 5.5) * (scale * 0.045) * f;
                    double outW = side * ((scale * 0.05) + Math.Sin(f * Math.PI * 0.78) * (scale * 0.17)) + wave;
                    tx = hx + cosH * fwd + nxH * outW;
                    ty = hy + sinH * fwd + nyH * outW;
                    hdrGain = 1.15;
                    return;
                }

                // Delayed-follow figure-8 spine: long majestic S-curve (3.1*u spans full sweeping dragon body!)
                double u = p.P0;
                double sx, sy;
                ComputeDragonHead(elapsed - 3.1 * u, cx, cy, out sx, out sy);
                double sx2, sy2;
                ComputeDragonHead(elapsed - 3.1 * u - 0.05, cx, cy, out sx2, out sy2);
                double segAng = Math.Atan2(sy - sy2, sx - sx2);
                double snx = -Math.Sin(segAng), sny = Math.Cos(segAng);

                // Serpentine sinusoidal dragon body ripple perpendicular to spine
                double bodyRipple = Math.Sin(u * Math.PI * 4.5 - elapsed * 4.2) * scale * 0.048 * Math.Sin(u * Math.PI);
                sx += snx * bodyRipple;
                sy += sny * bodyRipple;

                double taper = (u < 0.07) ? (0.88 + Math.Sin(u / 0.07 * Math.PI) * 0.44)
                    : (u > 0.88 ? (0.24 + (u - 0.88) * 2.4) : (0.94 * Math.Pow(1.0 - u * 0.78, 0.72)));
                double tubeR = scale * 0.105 * taper;
                double angT = p.P1 + elapsed * 2.0 - u * 10.0;
                double offR = (p.Role == 4) ? (tubeR * 1.48) : (tubeR * p.P2);
                double perpOff = (p.Role == 4) ? (tubeR * 1.38) : (Math.Sin(angT) * offR);
                double tangOff = (p.Role == 4) ? (Math.Sin(angT) * 4.0) : (Math.Cos(angT) * offR * 0.35);
                double waveZ = Math.Cos(u * Math.PI * 3.0 - elapsed * 2.2);

                tx = sx + Math.Cos(segAng) * tangOff + snx * perpOff + parX * 26.0 * waveZ;
                ty = sy + Math.Sin(segAng) * tangOff + sny * perpOff + parY * 18.0 * waveZ;
                hdrGain = Math.Max(0.48, Math.Min(1.38, 0.86 + waveZ * 0.34));
                return;
            }

            if (_kind == EasterEggShowKind.StarryDayArmillary)
            {
                // C3: Total Eclipse -> Diamond Ring -> Layered Corona -> Magnetic Arches -> CME -> Backlit Hold!
                double r0 = _eclipseR0;
                double scx = _eclipseCenterX;
                double scy = _eclipseCenterY;
                double breathe = (_phase == ShowPhase.Settle || _phase == ShowPhase.Hold || (_interactiveMode && _phase == ShowPhase.Build && phaseNorm01 >= 0.99))
                    ? (1.0 + 0.08 * Math.Sin(elapsed * Math.PI))
                    : 1.0;

                if (p.Role == 0)
                {
                    // Chromosphere razor-thin golden rim + 8 Baily's Beads + Diamond Ring flare!
                    double gatherSwirl = (_phase == ShowPhase.Gather) ? ((1.0 - phaseNorm01) * 3.2) : 0.0;
                    double a = p.P0 + gatherSwirl;
                    double r = r0 * (1.0 + p.P2 + ((_phase == ShowPhase.Gather) ? (1.0 - EaseOutCubic(phaseNorm01)) * 0.85 : 0.0));
                    tx = scx + Math.Cos(a) * r;
                    ty = scy + Math.Sin(a) * r;

                    if (p.P1 > 1.5) // Primary Diamond Ring Starburst!
                    {
                        if (_phase == ShowPhase.Reveal)
                            hdrGain = (_reducedFlash ? 2.4 : 6.0) * Math.Sin(phaseNorm01 * Math.PI);
                        else if (_phase == ShowPhase.Climax)
                            hdrGain = _reducedFlash ? 2.2 : 5.5;
                        else
                            hdrGain = 1.4;
                    }
                    else if (p.P1 > 0.5) // 8 Baily's Beads flickering @ 12 Hz during Reveal
                    {
                        double flick = (_phase == ShowPhase.Reveal && !_reducedFlash)
                            ? (0.5 + 0.5 * Math.Sin(elapsed * Math.PI * 24.0 + p.Phase))
                            : 0.75;
                        hdrGain = ((_phase == ShowPhase.Reveal) ? (_reducedFlash ? 1.8 : 4.0) : 1.35) * flick;
                    }
                    else
                    {
                        hdrGain = 1.65;
                    }
                    return;
                }

                if (p.Role == 1)
                {
                    // Inner corona radial flow (kept restrained during Reveal so Diamond Ring steals the show!)
                    double bloomF = (_phase == ShowPhase.Gather) ? 0.12
                        : ((_phase == ShowPhase.Reveal) ? 0.22
                        : ((_phase == ShowPhase.Build) ? (0.22 + 0.78 * EaseOutCubic(Math.Min(1.0, phaseLocalT / 1.1))) : 1.0));
                    double rMax = r0 + (0.34 * scale - r0 * 0.4) * bloomF * breathe;
                    double span = Math.Max(4.0, rMax - r0);
                    double s = (p.P1 + elapsed * (0.06 * scale * p.P2) / span) % 1.0;
                    double r = (r0 + span * s) * (1.0 + 0.30 * _stretch);
                    double th = p.P0 + 0.10 * s * Math.Sin(2.3 * p.P0 + 0.6 * elapsed);
                    tx = scx + Math.Cos(th) * r;
                    ty = scy + Math.Sin(th) * r;
                    double ratio = r0 / Math.Max(r0, r);
                    double revScale = (_phase == ShowPhase.Reveal) ? 0.52 : 1.0;
                    hdrGain = 1.45 * revScale * Math.Pow(ratio, 1.8) * Math.Sqrt(Math.Max(0.0, Math.Sin(Math.PI * s)));
                    return;
                }

                if (p.Role == 2)
                {
                    // 6 pointed NASA-style Solar Eclipse Helmet Streamers (wide luminous base tapering to needle spire!)
                    double bT = (_phase == ShowPhase.Build) ? Math.Max(0.0, (phaseLocalT - 0.25) / 1.15)
                        : ((_phase >= ShowPhase.PreClimax) ? 1.0 : 0.04);
                    double bloomF = EaseOutCubic(Math.Min(1.0, bT));
                    double rMax = r0 + (0.94 * scale - r0) * bloomF * breathe;
                    double span = Math.Max(4.0, rMax - r0);
                    double s = (p.P1 + elapsed * (0.18 * scale) / span) % 1.0;
                    double r = (r0 + span * s) * (1.0 + 0.30 * _stretch);
                    // Classic eclipse helmet streamer: wide petal base tapering smoothly to pointed ray tip!
                    double sigma = 0.24 * (1.0 - 0.78 * s) + 0.02;
                    double th = p.P0 + p.P2 * sigma + 0.06 * s * Math.Sin(2.3 * p.P0 + 0.6 * elapsed);
                    tx = scx + Math.Cos(th) * r;
                    ty = scy + Math.Sin(th) * r;
                    double ratio = r0 / Math.Max(r0, r);
                    hdrGain = 1.95 * Math.Pow(ratio, 0.72) * Math.Sqrt(Math.Max(0.0, Math.Sin(Math.PI * s))) * bloomF;
                    return;
                }

                if (p.Role == 3)
                {
                    // Solar Wind (layer delay 0.6s in Build)
                    double bT = (_phase == ShowPhase.Build) ? Math.Max(0.0, (phaseLocalT - 0.60) / 1.20)
                        : ((_phase >= ShowPhase.PreClimax) ? 1.0 : 0.02);
                    double bloomF = EaseOutCubic(Math.Min(1.0, bT));
                    double rMax = r0 + (1.25 * scale - r0) * bloomF * breathe;
                    double span = Math.Max(4.0, rMax - r0);
                    double s = (p.P1 + elapsed * (0.38 * scale * p.P2) / span) % 1.0;
                    double r = (r0 + span * s) * (1.0 + 0.30 * _stretch);
                    double th = p.P0 + 0.10 * s * Math.Sin(2.3 * p.P0 + 0.6 * elapsed);
                    tx = scx + Math.Cos(th) * r;
                    ty = scy + Math.Sin(th) * r;
                    double ratio = r0 / Math.Max(r0, r);
                    hdrGain = 0.85 * Math.Pow(ratio, 1.25) * Math.Sqrt(Math.Max(0.0, Math.Sin(Math.PI * s))) * bloomF;
                    return;
                }

                if (p.Role == 4 || p.Role == 5)
                {
                    // 6 Magnetic Prominence Arches (Role 4) + CME plasma pool riding tallest arch 0 before eruption (Role 5)
                    int archId = (p.Role == 5) ? 0 : (int)p.P0;
                    double archCenterAng = (archId == 0) ? _flareAng : (_flareAng + archId * (Math.PI * 2.0 / 6.0));
                    double halfOpen = (archId == 0) ? 0.24 : (0.11 + 0.025 * archId);
                    double h = ((p.Role == 5) ? 0.24 : p.P2) * scale;
                    double s = (p.P1 + elapsed * 0.30) % 1.0;

                    double buildGrow = (_phase == ShowPhase.Gather || _phase == ShowPhase.Reveal) ? 0.18
                        : ((_phase == ShowPhase.Build) ? (0.18 + 0.82 * EaseOutCubic(Math.Min(1.0, phaseLocalT / 1.1))) : 1.0);

                    double psi = 0.35 * Math.Sin(0.5 * elapsed + archId);
                    double flareBoost = 1.0;
                    if (archId == 0 && _phase == ShowPhase.PreClimax)
                    {
                        // Precursor magnetic kink & footpoint brightening x3 @ 12Hz!
                        psi += 0.50 * Math.Sin(elapsed * Math.PI * 24.0);
                        double foot = 1.0 - Math.Sin(s * Math.PI);
                        flareBoost = 1.0 + 2.0 * foot * phaseNorm01;
                    }

                    double phi = archCenterAng + halfOpen * (2.0 * s - 1.0);
                    double archR = r0 + h * buildGrow * Math.Pow(Math.Max(0.0, Math.Sin(Math.PI * s)), 0.8) * Math.Cos(psi);
                    tx = scx + Math.Cos(phi) * archR;
                    ty = scy + Math.Sin(phi) * archR;
                    hdrGain = (1.35 + 0.50 * Math.Sin(psi)) * flareBoost;
                    return;
                }

                // Role 6: 2 precision Astrolabe framing rings (R = 0.80 / 0.92, crisp calibrated rotation + subtle shock kick!)
                double kickSpin = (_phase == ShowPhase.Burst) ? (phaseLocalT * 0.36) : ((_phase == ShowPhase.Settle) ? (0.36 * Math.Exp(-phaseLocalT / 0.6)) : 0.0);
                double aRing = p.P0 + elapsed * 0.25 * ((p.P1 > 0.85) ? -1.0 : 1.0) + kickSpin;
                double rxA, ryA, rzA;
                Rotate3D(Math.Cos(aRing) * p.P1, Math.Sin(aRing) * p.P1, 0.0,
                    (p.P1 > 0.85 ? 0.36 : 0.58) + parY, parX + elapsed * 0.14, (p.P1 > 0.85 ? -0.18 : 0.24), out rxA, out ryA, out rzA);
                double perspA = 1.0 / (1.0 - rzA * 0.26);
                tx = scx + rxA * scale * perspA;
                ty = scy + ryA * scale * perspA;
                hdrGain = ((p.P2 > 0.5) ? 1.15 : 0.72) * (0.75 + rzA * 0.30);
                return;
            }

            // C6: StarryNightGalaxy — accretion spin-in entrance + radiant core + offset smaller moon + volumetric nebula
            double accretT = Math.Min(1.0, elapsed / 1.80);
            double accretEase = EaseOutCubic(accretT);
            double radMul = 2.4 - 1.4 * accretEase; // sweeps in from 2.4x -> 1.0x!
            double spinBoost = (1.0 - accretEase) * 2.2;

            if (p.Role == 0)
            {
                double a = p.P0 + elapsed * (0.28 + (1.0 - p.P1) * 0.35) + spinBoost;
                double gx = Math.Cos(a) * p.P1 * 1.42 * radMul;
                double gy = Math.Sin(a) * p.P1 * 1.42 * radMul;
                double rx, ry, rz;
                Rotate3D(gx, gy, p.P2, 1.06 + parY, parX, -0.22, out rx, out ry, out rz);
                double perspG = 1.0 / (1.0 - rz * 0.30);
                tx = cx + rx * scale * perspG;
                ty = cy + ry * scale * perspG;
                hdrGain = Math.Max(0.48, Math.Min(1.52, 0.92 + rz * 0.50));
            }
            else if (p.Role == 3)
            {
                // Radiant warm-white galactic core!
                double a = p.P0 + elapsed * 0.85 + spinBoost;
                double gx = Math.Cos(a) * p.P1 * 1.35 * radMul;
                double gy = Math.Sin(a) * p.P1 * 1.35 * radMul;
                double rx, ry, rz;
                Rotate3D(gx, gy, p.P2, 1.06 + parY, parX, -0.22, out rx, out ry, out rz);
                double perspC = 1.0 / (1.0 - rz * 0.28);
                tx = cx + rx * scale * perspC;
                ty = cy + ry * scale * perspC;
                hdrGain = 1.85 + 0.35 * accretEase;
            }
            else if (p.Role == 1)
            {
                // Refined smaller offset crystal crescent moon (upper-right: cx + 0.52*scale, cy - 0.30*scale, scale 0.55)
                double sway = Math.Sin(elapsed * 0.9) * 0.08;
                double bob = Math.Sin(elapsed * 1.3) * 8.0;
                double rx, ry, rz;
                Rotate3D(p.Sx, p.Sy, p.Sz, parY * 0.4, Math.Sin(elapsed * 0.6) * 0.20 + parX, -0.18 + sway, out rx, out ry, out rz);
                double perspM = 1.0 / (1.0 - rz * 0.28);
                tx = (cx + 0.52 * scale) + rx * scale * 0.55 * perspM;
                ty = (cy - 0.30 * scale) + bob + ry * scale * 0.55 * perspM;
                hdrGain = 1.35;
            }
            else
            {
                // Volumetric silk nebula mist (thick Gaussian cloud, lush cosmic veil, slow harmonic drift)
                double u = p.P0;
                double env = Math.Sin(u * Math.PI);
                double wave = Math.Sin(u * Math.PI * 3.8 + elapsed * 0.95 * p.P1) * 0.22 * env
                    + Math.Cos(u * Math.PI * 2.1 - elapsed * 0.65) * 0.10 * env
                    + 0.05 * Math.Sin(elapsed * 1.88 + p.Phase);
                tx = _bw * (0.04 + u * 0.92);
                ty = cy + (wave + p.P2 + p.P1 * 0.06 * env) * scale * 1.22;
                hdrGain = (0.58 * env + 0.14);
            }
        }

        // ==================== Pooled Fireworks & Meteors ====================

        private void UpdateFireworkPool(double dt, double elapsed, double brightAll, double morphBlend, bool inScatter)
        {
            if (_kind == EasterEggShowKind.SpringDragon && !inScatter)
            {
                _fwCooldown -= dt;
                if (_fwCooldown <= 0.0)
                {
                    SpawnFireworkRocket(morphBlend > 0.1);
                    _fwCooldown = (morphBlend > 0.1) ? 1.35 : 1.05;
                }
            }

            for (int i = _fwCount - 1; i >= 0; i--)
            {
                FireworkSpark f = _fwPool[i];
                f.Life -= dt;
                if (f.Life <= 0.0)
                {
                    _fwPool[i] = _fwPool[--_fwCount];
                    continue;
                }

                double px = f.X, py = f.Y;
                f.X += f.Vx * dt;
                f.Y += f.Vy * dt;

                if (f.IsRocket)
                {
                    f.Vy += f.Gravity * dt;
                    double env = brightAll * f.Hdr0;
                    // Luminous rising comet tail (3 segments)
                    for (int s = 0; s < 3; s++)
                    {
                        double tf = s / 2.0;
                        double w = 0.45 + 0.55 * tf;
                        StampKernelHdr(px + (f.X - px) * tf, py + (f.Y - py) * tf,
                            (f.R / 255.0) * env * w, (f.G / 255.0) * env * w, (f.B / 255.0) * env * w, (s == 2) ? 2 : 0, 0, 0, 0);
                    }
                    if (f.Y <= f.TargetY || f.Vy >= -25.0)
                    {
                        double bx = f.X, by = f.Y;
                        _fwPool[i] = _fwPool[--_fwCount];
                        SpawnFireworkBurst(bx, by, (i % 2 == 0));
                        continue;
                    }
                }
                else
                {
                    f.Vy += f.Gravity * dt;
                    double fd = Math.Exp(-f.Drag * dt);
                    f.Vx *= fd; f.Vy *= fd;

                    double textAtten = 1.0;
                    if (morphBlend > 0.01)
                    {
                        int txI = (int)f.X, tyI = (int)f.Y;
                        if (txI >= 0 && txI < _bw && tyI >= 0 && tyI < _bh)
                            textAtten = 1.0 - 0.70 * (_textMask[tyI * _bw + txI] / 255.0) * morphBlend;
                    }
                    double env = Math.Min(1.0, f.Life / f.MaxLife) * f.Hdr0 * brightAll * textAtten;
                    StampKernelHdr(f.X, f.Y, (f.R / 255.0) * env, (f.G / 255.0) * env, (f.B / 255.0) * env, f.SizeKind, 0, 0, 0);
                }
                _fwPool[i] = f;
            }
        }

        private void UpdateMeteorPool(double dt, double elapsed, double brightAll, double morphBlend, bool inScatter)
        {
            if (_kind == EasterEggShowKind.StarryNightGalaxy && !inScatter)
            {
                _meteorCooldown -= dt;
                if (_meteorCooldown <= 0.0)
                {
                    SpawnMeteor(false, morphBlend > 0.1);
                    _meteorCooldown = 0.55 + _rng.NextDouble() * 0.45;
                }
            }

            int trailSegs = (_quality >= 2) ? 6 : 14;
            for (int i = _meteorCount - 1; i >= 0; i--)
            {
                Meteor m = _meteorPool[i];
                m.Life -= dt;
                if (m.Life <= 0.0)
                {
                    _meteorPool[i] = _meteorPool[--_meteorCount];
                    continue;
                }
                m.X += m.Vx * dt;
                m.Y += m.Vy * dt;

                double env = Math.Sin(Math.Min(1.0, m.Life / m.MaxLife) * Math.PI) * m.Hdr * brightAll;
                double textAtten = 1.0;
                if (morphBlend > 0.01 && !m.IsBolide)
                {
                    int txI = (int)m.X, tyI = (int)m.Y;
                    if (txI >= 0 && txI < _bw && tyI >= 0 && tyI < _bh)
                        textAtten = 1.0 - 0.70 * (_textMask[tyI * _bw + txI] / 255.0) * morphBlend;
                }
                env *= textAtten;

                double segStepDt = 0.011;
                double decay = 1.0;
                for (int s = 0; s < trailSegs; s++)
                {
                    double sx = m.X - m.Vx * (s * segStepDt);
                    double sy = m.Y - m.Vy * (s * segStepDt);
                    int sk = (s == 0) ? (m.IsBolide ? 3 : 2) : 0;
                    StampKernelHdr(sx, sy, (m.R / 255.0) * env * decay, (m.G / 255.0) * env * decay, (m.B / 255.0) * env * decay, sk, 0, 0, 0);
                    decay *= 0.82;
                }
                _meteorPool[i] = m;
            }
        }

        // ==================== 1/4-Res Bloom + Radial God-Rays + Black Sun + LUT Tone Map ====================

        private void RenderPostAndToneMap(double brightAll, double morphBlend, WriteableBitmap targetBitmap)
        {
            bool doBloom = (_quality <= 2);
            bool doRays = (_kind == EasterEggShowKind.StarryDayArmillary && _rayGain > 0.04 && _quality == 0);
            int qLen = _qw * _qh;

            if (doBloom)
            {
                // Step 1: 4x4 bright-pass downsample into 1/4-res float buffer (threshold 0.85 linear = 3480 Q12)
                for (int qy = 0; qy < _qh; qy++)
                {
                    int syBase = qy * 4;
                    int qRow = qy * _qw;
                    for (int qx = 0; qx < _qw; qx++)
                    {
                        int sxBase = qx * 4;
                        int sr = 0, sg = 0, sb = 0;
                        for (int dy = 0; dy < 4 && (syBase + dy) < _bh; dy++)
                        {
                            int rOff = (syBase + dy) * _bw + sxBase;
                            for (int dx = 0; dx < 4 && (sxBase + dx) < _bw; dx++)
                            {
                                sr += _accR[rOff + dx];
                                sg += _accG[rOff + dx];
                                sb += _accB[rOff + dx];
                            }
                        }
                        // Average / 16 / 4096 = linear HDR
                        float lr = sr * (1.0f / 65536.0f);
                        float lg = sg * (1.0f / 65536.0f);
                        float lb = sb * (1.0f / 65536.0f);
                        float mx = (lr > lg) ? ((lr > lb) ? lr : lb) : ((lg > lb) ? lg : lb);
                        if (mx > 0.65f)
                        {
                            float excess = (mx - 0.65f) / mx;
                            _qR[qRow + qx] = lr * excess;
                            _qG[qRow + qx] = lg * excess;
                            _qB[qRow + qx] = lb * excess;
                        }
                        else
                        {
                            _qR[qRow + qx] = 0f;
                            _qG[qRow + qx] = 0f;
                            _qB[qRow + qx] = 0f;
                        }
                    }
                }

                // Step 2: Separable horizontal + vertical box-Gaussian blur (2 passes L0, 1 pass L1/L2)
                int blurRadius = (_quality == 0) ? 4 : 2;
                int passes = (_quality == 0) ? 2 : 1;
                for (int p = 0; p < passes; p++)
                {
                    BlurQuarterHorizontal(blurRadius);
                    BlurQuarterVertical(blurRadius);
                }

                // Step 3: 8-tap Radial Solar God-Rays marching toward eclipse center (Show #3, L0 only!)
                if (doRays)
                {
                    float sunQx = (float)(_eclipseCenterX * 0.25);
                    float sunQy = (float)(_eclipseCenterY * 0.25);
                    float gain = (float)_rayGain;
                    for (int qy = 0; qy < _qh; qy++)
                    {
                        int qRow = qy * _qw;
                        for (int qx = 0; qx < _qw; qx++)
                        {
                            float dx = qx - sunQx;
                            float dy = qy - sunQy;
                            float ar = 0f, ag = 0f, ab = 0f;
                            float w = 1.0f;
                            for (int k = 1; k <= 8; k++)
                            {
                                float f = 1.0f - 0.036f * k;
                                int sx = (int)(sunQx + dx * f);
                                int sy = (int)(sunQy + dy * f);
                                if (sx >= 0 && sx < _qw && sy >= 0 && sy < _qh)
                                {
                                    int si = sy * _qw + sx;
                                    ar += _qR[si] * w;
                                    ag += _qG[si] * w;
                                    ab += _qB[si] * w;
                                }
                                w *= 0.85f;
                            }
                            int oi = qRow + qx;
                            _qTmpR[oi] = _qR[oi] + ar * (gain * 0.16f);
                            _qTmpG[oi] = _qG[oi] + ag * (gain * 0.16f);
                            _qTmpB[oi] = _qB[oi] + ab * (gain * 0.16f);
                        }
                    }
                    Buffer.BlockCopy(_qTmpR, 0, _qR, 0, qLen * 4);
                    Buffer.BlockCopy(_qTmpG, 0, _qG, 0, qLen * 4);
                    Buffer.BlockCopy(_qTmpB, 0, _qB, 0, qLen * 4);
                }
            }

            // Step 4: Composite bloom + exposure + LUT tone map + blue-noise dither + Black Sun negative alpha + text scrim!
            int expQ8 = (int)Math.Round(_exposure * 256.0);
            double scrimEnv = (morphBlend > 0.001) ? (0.55 * morphBlend * brightAll) : 0.0;
            bool hasEclipse = (_kind == EasterEggShowKind.StarryDayArmillary && _eclipseDarkAlpha > 0.01 && _eclipseR0 > 2.0);
            double r0Inner2 = Math.Max(0.0, (_eclipseR0 - 2.0) * (_eclipseR0 - 2.0));
            double r0Outer2 = (_eclipseR0 + 1.5) * (_eclipseR0 + 1.5);
            double r0Span = Math.Max(1.0, r0Outer2 - r0Inner2);
            int fShiftY = (_frameIdx * 7) & 63;
            int fShiftX = (_frameIdx * 13) & 63;

            for (int y = 0; y < _bh; y++)
            {
                int rowOff = y * _bw;
                int qy = Math.Min(_qh - 1, y >> 2);
                int qRow = qy * _qw;
                int dRow = ((y + fShiftY) & 63) << 6;
                double edy = y - _eclipseCenterY;
                double edy2 = edy * edy;
                bool rowMayHitEclipse = hasEclipse && (edy2 <= r0Outer2);

                for (int x = 0; x < _bw; x++)
                {
                    int idx = rowOff + x;
                    int r = _accR[idx];
                    int g = _accG[idx];
                    int b = _accB[idx];

                    int tMask = _textMask[idx];
                    if (doBloom)
                    {
                        int qi = qRow + Math.Min(_qw - 1, x >> 2);
                        float brF = _qR[qi];
                        float bgF = _qG[qi];
                        float bbF = _qB[qi];
                        if (brF > 0.001f || bgF > 0.001f || bbF > 0.001f)
                        {
                            // Attenuate bloom to 0.40 over glyph areas so letter counters stay crystal sharp!
                            float bMul = (scrimEnv > 0.05 && tMask > 90) ? 0.38f : 0.88f;
                            r += (int)(brF * (4096.0f * bMul));
                            g += (int)(bgF * (4096.0f * bMul));
                            b += (int)(bbF * (4096.0f * bMul));
                        }
                    }

                    // True Black Sun negative-alpha void (r < R0 -> RGB=0, A=0.88 premultiplied darkening desktop!)
                    int eclipseEdgeA = 0;
                    if (rowMayHitEclipse)
                    {
                        double edx = x - _eclipseCenterX;
                        double d2 = edx * edx + edy2;
                        if (d2 < r0Outer2)
                        {
                            double mask = (d2 <= r0Inner2) ? 1.0 : (1.0 - (d2 - r0Inner2) / r0Span);
                            double darkA = _eclipseDarkAlpha * mask * brightAll;
                            eclipseEdgeA = (int)Math.Round(darkA * 255.0);
                            if (d2 <= r0Inner2)
                            {
                                _pixels[idx] = (eclipseEdgeA << 24);
                                continue;
                            }
                            // Soft anti-aliased edge transition between black moon disc & golden chromosphere
                            double keep = 1.0 - mask;
                            r = (int)(r * keep);
                            g = (int)(g * keep);
                            b = (int)(b * keep);
                        }
                    }

                    if ((r | g | b) == 0)
                    {
                        int bgA = eclipseEdgeA;
                        if (scrimEnv > 0.01 && tMask > 0)
                        {
                            int sa = (int)(tMask * scrimEnv);
                            if (sa > bgA) bgA = sa;
                        }
                        _pixels[idx] = (bgA << 24);
                        continue;
                    }

                    // Apply camera exposure
                    r = (r * expQ8) >> 8;
                    g = (g * expQ8) >> 8;
                    b = (b * expQ8) >> 8;
                    if (r > 65535) r = 65535;
                    if (g > 65535) g = 65535;
                    if (b > 65535) b = 65535;

                    int m = (r > g) ? ((r > b) ? r : b) : ((g > b) ? g : b);
                    int lutIdx = m >> 4;
                    if (lutIdx > 4095) lutIdx = 4095;

                    int sc = _toneScaleLut[lutIdx];
                    int wm = _whiteMixLut[lutIdx];
                    int dither = _dither64[dRow | ((x + fShiftX) & 63)];

                    int or8 = (((r * sc) >> 11) + dither) >> 8;
                    int og8 = (((g * sc) >> 11) + dither) >> 8;
                    int ob8 = (((b * sc) >> 11) + dither) >> 8;
                    if (or8 > 255) or8 = 255;
                    if (og8 > 255) og8 = 255;
                    if (ob8 > 255) ob8 = 255;

                    if (wm > 0)
                    {
                        or8 += ((255 - or8) * wm) >> 8;
                        og8 += ((255 - og8) * wm) >> 8;
                        ob8 += ((255 - ob8) * wm) >> 8;
                    }

                    int a8 = (or8 > og8) ? ((or8 > ob8) ? or8 : ob8) : ((og8 > ob8) ? og8 : ob8);
                    if (eclipseEdgeA > a8) a8 = eclipseEdgeA;
                    if (scrimEnv > 0.01 && tMask > 0)
                    {
                        int sa = (int)(tMask * scrimEnv);
                        if (sa > a8) a8 = sa;
                    }
                    _pixels[idx] = (a8 << 24) | (or8 << 16) | (og8 << 8) | ob8;
                }
            }

            targetBitmap.WritePixels(new Int32Rect(0, 0, _bw, _bh), _pixels, _bw * 4, 0);
        }

        private void BlurQuarterHorizontal(int radius)
        {
            float inv = 1.0f / (radius * 2 + 1);
            for (int y = 0; y < _qh; y++)
            {
                int row = y * _qw;
                for (int x = 0; x < _qw; x++)
                {
                    float sr = 0f, sg = 0f, sb = 0f;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int sx = x + k;
                        if (sx < 0) sx = 0;
                        else if (sx >= _qw) sx = _qw - 1;
                        int si = row + sx;
                        sr += _qR[si]; sg += _qG[si]; sb += _qB[si];
                    }
                    int oi = row + x;
                    _qTmpR[oi] = sr * inv;
                    _qTmpG[oi] = sg * inv;
                    _qTmpB[oi] = sb * inv;
                }
            }
        }

        private void BlurQuarterVertical(int radius)
        {
            float inv = 1.0f / (radius * 2 + 1);
            for (int y = 0; y < _qh; y++)
            {
                int row = y * _qw;
                for (int x = 0; x < _qw; x++)
                {
                    float sr = 0f, sg = 0f, sb = 0f;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int sy = y + k;
                        if (sy < 0) sy = 0;
                        else if (sy >= _qh) sy = _qh - 1;
                        int si = sy * _qw + x;
                        sr += _qTmpR[si]; sg += _qTmpG[si]; sb += _qTmpB[si];
                    }
                    int oi = row + x;
                    _qR[oi] = sr * inv;
                    _qG[oi] = sg * inv;
                    _qB[oi] = sb * inv;
                }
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

    // Full-screen monitor-scoped transparent stage window for flagship hero Easter eggs:
    //  - CreeperBlast: 100% transparent desktop + real app icon 2D rigid-body physics bounce + magnetic spring-back
    //  - ChristmasTree / SpringDragon / StarryDayArmillary / StarryNightGalaxy: ~55% soft vignette + 3D additive particle morph show
    // Supports auto-recovery AND instant graceful exit via Left-Click anywhere or Esc (even if unfocused).
    internal sealed class FestivalEasterEggStageWindow : Window
    {
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
        private const int VK_ESCAPE = 0x1B;

        private sealed class BlastIconBody
        {
            public MediaImage Visual;
            public TranslateTransform Pos;
            public RotateTransform Rot;
            public ScaleTransform Scale;
            public double HomeX, HomeY;
            public double StartRetX, StartRetY, StartRetAngle;
            public double X, Y, W, H;
            public double Vx, Vy;
            public double Angle, Spin;
            public double SquashTimer;
        }

        private sealed class BlastDebris
        {
            public UIElement Visual;
            public TranslateTransform Pos;
            public RotateTransform Rot;
            public double X, Y, Vx, Vy, Angle, Spin, Life, MaxLife;
        }

        private static FestivalEasterEggStageWindow _active;

        private readonly EasterEggShowKind _kind;
        private readonly double _screenLeftDip, _screenTopDip, _screenW, _screenH;
        private readonly double _originLocalX, _originLocalY;
        private readonly Action _onRestoreIcons;
        private readonly List<BlastIconSnapshot> _iconSnaps;
        private readonly Random _rng = new Random();

        private Grid _root;
        private Border _vignetteBg;
        private MediaImage _particleImg;
        private WriteableBitmap _particleWb;
        private ParticleShowEngine _particleEngine;
        private Canvas _physicsCanvas;
        private TextBlock _subtitleBanner;
        private Border _exitPill;
        private TextBlock _exitPillText;
        private Ellipse _shockRing;
        private ScaleTransform _shockScale;
        private Ellipse _blastFlash;

        private readonly List<BlastIconBody> _bodies = new List<BlastIconBody>();
        private readonly List<BlastDebris> _debris = new List<BlastDebris>();

        private Stopwatch _sw;
        private double _lastSec = 0.0;
        private bool _running = false;
        private bool _exiting = false;
        private double _exitElapsed = 0.0;
        private double _exitDuration = 0.34;
        private bool _returnStarted = false;
        private double _returnElapsed = 0.0;
        private double _returnDuration = 0.72;
        private bool _restored = false;
        private bool _escWasDown = false;
        private bool _returnSoundPlayed = false;
        private double _mouseNormX = 0.5, _mouseNormY = 0.5;
        private bool _mouseActive = false;

        public static bool IsAnyActive { get { return _active != null; } }

        public static void CancelActiveImmediately()
        {
            if (_active != null)
            {
                FestivalEasterEggStageWindow cur = _active;
                _active = null;
                try { cur.ForceFinishAndClose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
            }
        }

        private static DateTime _creeperArmExpiryUtc = DateTime.MinValue;

        public static void LaunchCreeperBlast(
            double originScreenXDip, double originScreenYDip,
            List<BlastIconSnapshot> snapshots,
            Action onRestoreIcons)
        {
            FestivalSettings fs = FestivalEngine.EffectiveSettings;
            if (fs != null && !fs.EasterEggsEnabled)
            {
                if (onRestoreIcons != null) { try { onRestoreIcons(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); } }
                return;
            }
            if (ShellNotificationGuard.IsUserBusyOrFullscreen())
            {
                if (onRestoreIcons != null) { try { onRestoreIcons(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); } }
                return;
            }
            // Group E3: First-click misclick confirmation (remembers user confirmation once accepted)
            if (fs != null && !fs.CreeperClickConfirmed)
            {
                DateTime now = DateTime.UtcNow;
                if (now > _creeperArmExpiryUtc)
                {
                    _creeperArmExpiryUtc = now.AddSeconds(6.0);
                    if (onRestoreIcons != null) { try { onRestoreIcons(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); } }
                    DesignTokens.ShowToast(L.T("creeper_confirm_toast"), null, null, 5500);
                    return;
                }
                fs.CreeperClickConfirmed = true;
                _creeperArmExpiryUtc = DateTime.MinValue;
            }
            if (BtthStageWindow.IsAnyActive) return;
            CancelActiveImmediately();
            FestivalEasterEggStageWindow win = new FestivalEasterEggStageWindow(
                EasterEggShowKind.CreeperBlast, originScreenXDip, originScreenYDip, snapshots, onRestoreIcons);
            _active = win;
            win.Show();
            win.TryFocusForEsc();
        }

        public static void LaunchParticleShow(
            EasterEggShowKind kind,
            double originScreenXDip, double originScreenYDip)
        {
            FestivalSettings fs = FestivalEngine.EffectiveSettings;
            if (fs != null && !fs.EasterEggsEnabled) return;
            if (ShellNotificationGuard.IsUserBusyOrFullscreen()) return;
            if (BtthStageWindow.IsAnyActive) return;
            CancelActiveImmediately();
            FestivalEasterEggStageWindow win = new FestivalEasterEggStageWindow(
                kind, originScreenXDip, originScreenYDip, null, null);
            _active = win;
            win.Show();
            win.TryFocusForEsc();
        }

        private FestivalEasterEggStageWindow(
            EasterEggShowKind kind,
            double originScreenXDip,
            double originScreenYDip,
            List<BlastIconSnapshot> snapshots,
            Action onRestoreIcons)
        {
            _kind = kind;
            _iconSnaps = snapshots;
            _onRestoreIcons = onRestoreIcons;

            double dpiX = 1.0, dpiY = 1.0;
            try
            {
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                {
                    dpiX = g.DpiX / 96.0;
                    dpiY = g.DpiY / 96.0;
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }

            System.Drawing.Point ptPx = new System.Drawing.Point(
                (int)Math.Round(originScreenXDip * dpiX),
                (int)Math.Round(originScreenYDip * dpiY));
            Forms.Screen scr = Forms.Screen.FromPoint(ptPx);
            _screenLeftDip = scr.Bounds.Left / dpiX;
            _screenTopDip = scr.Bounds.Top / dpiY;
            _screenW = Math.Max(640.0, scr.Bounds.Width / dpiX);
            _screenH = Math.Max(400.0, scr.Bounds.Height / dpiY);
            _originLocalX = Math.Max(24.0, Math.Min(_screenW - 24.0, originScreenXDip - _screenLeftDip));
            _originLocalY = Math.Max(24.0, Math.Min(_screenH - 24.0, originScreenYDip - _screenTopDip));

            Title = "GlassDesk Easter Egg Stage";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = true;
            Focusable = true;
            Left = _screenLeftDip;
            Top = _screenTopDip;
            Width = _screenW;
            Height = _screenH;

            BuildStageVisuals();

            _escWasDown = ((GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0);
            PreviewMouseLeftButtonDown += OnStageLeftClick;
            PreviewKeyDown += OnStageKeyDown;
            MouseMove += OnStageMouseMove;
            MouseLeave += delegate { _mouseActive = false; };
            Loaded += OnStageLoaded;
            Closed += OnStageClosed;
        }

        private void BuildStageVisuals()
        {
            // Alpha=1 transparent catcher so left-click ANYWHERE on screen exits cleanly even in 100% transparent Creeper mode!
            _root = new Grid
            {
                Background = new SolidColorBrush(MediaColor.FromArgb(1, 0, 0, 0)),
                ClipToBounds = true,
                Cursor = Cursors.Arrow
            };

            if (_kind != EasterEggShowKind.CreeperBlast)
            {
                // Soft ~55% radial dark vignette so glowing 3D particles pop sharply on bright white wallpapers
                RadialGradientBrush vig = new RadialGradientBrush
                {
                    Center = new MediaPoint(0.5, 0.48),
                    GradientOrigin = new MediaPoint(0.5, 0.48),
                    RadiusX = 0.72,
                    RadiusY = 0.72
                };
                if (_kind == EasterEggShowKind.StarryNightGalaxy)
                {
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(128, 14, 9, 28), 0.0));
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(168, 7, 5, 16), 1.0));
                }
                else if (_kind == EasterEggShowKind.SpringDragon)
                {
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(126, 24, 9, 12), 0.0));
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(166, 10, 4, 7), 1.0));
                }
                else if (_kind == EasterEggShowKind.ChristmasTree)
                {
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(126, 8, 16, 26), 0.0));
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(166, 4, 8, 15), 1.0));
                }
                else
                {
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(128, 12, 12, 16), 0.0));
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(168, 5, 6, 9), 1.0));
                }
                vig.Freeze();

                _vignetteBg = new Border { Background = vig, Opacity = 0.0, IsHitTestVisible = false };
                _root.Children.Add(_vignetteBg);

                // Adaptive high-FPS buffer (~960px wide, proportional height) stretched linearly for optical Gaussian bloom
                int bw = (int)Math.Round(Math.Min(960.0, Math.Max(640.0, _screenW * 0.56)));
                int bh = Math.Max(360, (int)Math.Round(bw * (_screenH / _screenW)));
                FestivalSettings festEff = FestivalEngine.EffectiveSettings;
                bool reducedFlash = (festEff != null && festEff.ReducedFlashMode);
                int initQual = RenderPerformance.IsOnBatteryPower ? 1 : 0;
                _particleWb = new WriteableBitmap(bw, bh, 96, 96, PixelFormats.Pbgra32, null);
                _particleEngine = new ParticleShowEngine(_kind, bw, bh, _originLocalX / _screenW, _originLocalY / _screenH,
                    Environment.TickCount, reducedFlash, false, initQual);
                _particleEngine.InteractiveMode = true;
                _particleImg = new MediaImage
                {
                    Source = _particleWb,
                    Stretch = Stretch.Fill,
                    IsHitTestVisible = false
                };
                RenderOptions.SetBitmapScalingMode(_particleImg, BitmapScalingMode.Linear);
                _root.Children.Add(_particleImg);

                // Crisp letter-spaced glowing vector subtitle that fades in smoothly once morph headline settles
                string subLabel = (_kind == EasterEggShowKind.ChristmasTree) ? "★   M E R R Y   &   B R I G H T   ★"
                    : ((_kind == EasterEggShowKind.SpringDragon) ? "✦   H A P P Y   N E W   Y E A R   ✦"
                    : ((_kind == EasterEggShowKind.StarryDayArmillary) ? "✦   S E I Z E   T H E   S T A R S   ✦"
                    : "☾   D R E A M   A M O N G   T H E   S T A R S   ☽"));
                MediaColor subCol = (_kind == EasterEggShowKind.ChristmasTree) ? MediaColor.FromRgb(236, 255, 224)
                    : ((_kind == EasterEggShowKind.SpringDragon) ? MediaColor.FromRgb(255, 232, 168)
                    : ((_kind == EasterEggShowKind.StarryDayArmillary) ? MediaColor.FromRgb(255, 238, 192)
                    : MediaColor.FromRgb(238, 214, 255)));
                _subtitleBanner = new TextBlock
                {
                    Text = subLabel,
                    FontSize = Math.Max(14.0, Math.Min(24.0, _screenH * 0.024)),
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = new MediaFontFamily("Segoe UI"),
                    Foreground = new SolidColorBrush(subCol),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, Math.Round(_screenH * 0.25), 0, 0),
                    Opacity = 0.0,
                    IsHitTestVisible = false,
                    Effect = new DropShadowEffect { Color = subCol, BlurRadius = 18, ShadowDepth = 0, Opacity = 0.85 }
                };
                _root.Children.Add(_subtitleBanner);
            }
            else
            {
                // 100% transparent desktop physics layer for Minecraft Creeper icon explosion!
                _physicsCanvas = new Canvas
                {
                    Width = _screenW,
                    Height = _screenH,
                    Background = null,
                    IsHitTestVisible = false,
                    ClipToBounds = true
                };
                BuildCreeperPhysicsEntities();
                _root.Children.Add(_physicsCanvas);
            }

            // Subtle translucent bottom hint pill (dynamically updates per interactive act)
            _exitPillText = new TextBlock
            {
                Text = (_kind == EasterEggShowKind.CreeperBlast)
                    ? L.T("egg_hint_creeper_esc")
                    : L.T("egg_hint_next_text"),
                FontSize = 12.0,
                FontFamily = L.GetUiFontFamily(),
                Foreground = new SolidColorBrush(MediaColor.FromArgb(232, 244, 246, 255))
            };
            _exitPill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 34),
                Padding = new Thickness(16, 7, 16, 7),
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(MediaColor.FromArgb(148, 18, 20, 30)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(110, 255, 255, 255)),
                BorderThickness = new Thickness(1.0),
                Opacity = 0.0,
                IsHitTestVisible = false,
                Child = _exitPillText
            };
            _root.Children.Add(_exitPill);

            Content = _root;
        }

        private void BuildCreeperPhysicsEntities()
        {
            FestivalSettings festCfg = FestivalEngine.EffectiveSettings;
            bool softFlash = (festCfg != null && festCfg.ReducedFlashMode);
            // Brief local emerald radial flash (softened in ReducedFlashMode for photosensitivity safety)
            RadialGradientBrush flashBr = new RadialGradientBrush(
                MediaColor.FromArgb((byte)(softFlash ? 95 : 225), 245, 255, 224),
                MediaColor.FromArgb(0, 118, 255, 96));
            flashBr.Freeze();
            _blastFlash = new Ellipse { Width = softFlash ? 180 : 320, Height = softFlash ? 180 : 320, Fill = flashBr, Opacity = softFlash ? 0.55 : 0.95 };
            Canvas.SetLeft(_blastFlash, _originLocalX - _blastFlash.Width * 0.5);
            Canvas.SetTop(_blastFlash, _originLocalY - _blastFlash.Height * 0.5);
            _physicsCanvas.Children.Add(_blastFlash);

            _shockRing = new Ellipse
            {
                Width = 96,
                Height = 96,
                Stroke = new SolidColorBrush(MediaColor.FromArgb(225, 198, 255, 144)),
                StrokeThickness = 6.0,
                Fill = null
            };
            _shockScale = new ScaleTransform(0.3, 0.3, 48, 48);
            _shockRing.RenderTransform = _shockScale;
            Canvas.SetLeft(_shockRing, _originLocalX - 48);
            Canvas.SetTop(_shockRing, _originLocalY - 48);
            _physicsCanvas.Children.Add(_shockRing);

            // 54 blocky Minecraft pixel debris chunks + glowing lime/yellow XP orbs
            MediaColor[] blockCols = new MediaColor[]
            {
                MediaColor.FromRgb(102, 212, 74),  // creeper green
                MediaColor.FromRgb(64, 152, 52),   // dark creeper green
                MediaColor.FromRgb(220, 255, 98),  // xp lime
                MediaColor.FromRgb(255, 232, 92),  // xp gold
                MediaColor.FromRgb(76, 240, 255),  // diamond glint
                MediaColor.FromRgb(236, 240, 236), // puff smoke light
                MediaColor.FromRgb(152, 160, 152)  // puff smoke mid
            };
            for (int i = 0; i < 54; i++)
            {
                bool isXpOrb = (i % 4 == 0);
                double sz = isXpOrb ? (7.0 + _rng.NextDouble() * 5.0) : (6.0 + _rng.NextDouble() * 11.0);
                SolidColorBrush br = new SolidColorBrush(blockCols[i % blockCols.Length]);
                br.Freeze();
                UIElement vis;
                if (isXpOrb)
                {
                    vis = new Ellipse { Width = sz, Height = sz, Fill = br };
                }
                else
                {
                    vis = new Rectangle { Width = sz, Height = sz, Fill = br, RadiusX = 1.0, RadiusY = 1.0 };
                }
                TranslateTransform pos = new TranslateTransform(_originLocalX, _originLocalY);
                RotateTransform rot = new RotateTransform(_rng.NextDouble() * 360.0, sz * 0.5, sz * 0.5);
                TransformGroup tg = new TransformGroup();
                tg.Children.Add(rot);
                tg.Children.Add(pos);
                vis.RenderTransform = tg;
                _physicsCanvas.Children.Add(vis);

                double ang = _rng.NextDouble() * Math.PI * 2.0;
                double spd = 240.0 + _rng.NextDouble() * 880.0;
                double life = 1.2 + _rng.NextDouble() * 2.4;
                _debris.Add(new BlastDebris
                {
                    Visual = vis,
                    Pos = pos,
                    Rot = rot,
                    X = _originLocalX - sz * 0.5,
                    Y = _originLocalY - sz * 0.5,
                    Vx = Math.Cos(ang) * spd,
                    Vy = Math.Sin(ang) * spd - (140.0 + _rng.NextDouble() * 360.0),
                    Angle = rot.Angle,
                    Spin = (_rng.NextDouble() - 0.5) * 680.0,
                    Life = life,
                    MaxLife = life
                });
            }

            // Real captured desktop app icons flying off the conveyor / FileBox!
            if (_iconSnaps != null)
            {
                for (int i = 0; i < _iconSnaps.Count; i++)
                {
                    BlastIconSnapshot snap = _iconSnaps[i];
                    if (snap == null || snap.Image == null || snap.Width < 4 || snap.Height < 4) continue;

                    double lx = snap.ScreenX - _screenLeftDip;
                    double ly = snap.ScreenY - _screenTopDip;
                    double icx = lx + snap.Width * 0.5;
                    double icy = ly + snap.Height * 0.5;

                    double dx = icx - _originLocalX;
                    double dy = icy - _originLocalY;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    if (dist < 6.0)
                    {
                        double ra = (i * 1.13) + 0.4;
                        dx = Math.Cos(ra) * 20.0;
                        dy = Math.Sin(ra) * 20.0;
                        dist = 20.0;
                    }

                    // Stronger impulse closer to Creeper + lively varied horizontal & vertical launch across whole desktop
                    double prox = Math.Max(0.42, 1.28 - dist / 650.0);
                    double speed = (480.0 + _rng.NextDouble() * 480.0) * prox;
                    double vx = (dx / dist) * speed + (_rng.NextDouble() - 0.5) * 280.0;
                    double vy = (dy / dist) * speed * 0.65 - (240.0 + _rng.NextDouble() * 440.0);
                    // If dock is very close to top screen edge, launch slightly downward-outward so icons bounce dramatically!
                    if (_originLocalY < _screenH * 0.22)
                    {
                        vy = 180.0 + _rng.NextDouble() * 420.0;
                        vx *= 1.18;
                    }

                    MediaImage img = new MediaImage
                    {
                        Source = snap.Image,
                        Width = snap.Width,
                        Height = snap.Height,
                        Stretch = Stretch.Fill
                    };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

                    ScaleTransform sc = new ScaleTransform(1.0, 1.0, snap.Width * 0.5, snap.Height * 0.5);
                    RotateTransform rot = new RotateTransform(0.0, snap.Width * 0.5, snap.Height * 0.5);
                    TranslateTransform pos = new TranslateTransform(lx, ly);
                    TransformGroup tg = new TransformGroup();
                    tg.Children.Add(sc);
                    tg.Children.Add(rot);
                    tg.Children.Add(pos);
                    img.RenderTransform = tg;
                    _physicsCanvas.Children.Add(img);

                    _bodies.Add(new BlastIconBody
                    {
                        Visual = img,
                        Pos = pos,
                        Rot = rot,
                        Scale = sc,
                        HomeX = lx,
                        HomeY = ly,
                        X = lx,
                        Y = ly,
                        W = snap.Width,
                        H = snap.Height,
                        Vx = vx,
                        Vy = vy,
                        Angle = 0.0,
                        Spin = ((vx >= 0) ? 1.0 : -1.0) * (180.0 + _rng.NextDouble() * 460.0)
                    });
                }
            }
        }

        private void TryFocusForEsc()
        {
            try
            {
                Activate();
                Focus();
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
        }

        private void OnStageLoaded(object sender, RoutedEventArgs e)
        {
            // Keep out of Alt-Tab while remaining interactive for instant click / Esc exit
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int ex = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                ex |= NativeMethods.WS_EX_TOOLWINDOW;
                ex &= ~NativeMethods.WS_EX_APPWINDOW;
                NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, ex);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }

            if (_kind == EasterEggShowKind.CreeperBlast) EasterEggSoundSynth.PlayCreeperBoom();
            else if (_kind == EasterEggShowKind.ChristmasTree) EasterEggSoundSynth.PlayChristmasChime();
            else if (_kind == EasterEggShowKind.SpringDragon) EasterEggSoundSynth.PlayDragonFirework();
            else if (_kind == EasterEggShowKind.StarryDayArmillary) EasterEggSoundSynth.PlayStarryDayChord();
            else EasterEggSoundSynth.PlayStarryNightChord();

            _sw = Stopwatch.StartNew();
            _lastSec = 0.0;
            _running = true;
            FrameClock.Request(this, OnRenderTick);
        }

        private void OnStageMouseMove(object sender, MouseEventArgs e)
        {
            MediaPoint pt = e.GetPosition(_root);
            _mouseNormX = Math.Max(0.0, Math.Min(1.0, pt.X / Math.Max(1.0, _screenW)));
            _mouseNormY = Math.Max(0.0, Math.Min(1.0, pt.Y / Math.Max(1.0, _screenH)));
            _mouseActive = true;
        }

        private void OnStageLeftClick(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (_kind == EasterEggShowKind.CreeperBlast)
            {
                RequestExit();
                return;
            }

            // Guard against stray opening double-clicks skipping Act 1 immediately
            double nowSec = (_sw != null) ? _sw.Elapsed.TotalSeconds : 0.0;
            if (nowSec < 0.28) return;

            if (_exiting)
            {
                ForceFinishAndClose();
                return;
            }

            if (_particleEngine != null && _particleEngine.InteractiveMode)
            {
                if (_particleEngine.AdvanceInteractiveAct(nowSec))
                {
                    if (_particleEngine.InteractiveAct == 1 && _exitPillText != null)
                    {
                        _exitPillText.Text = L.T("egg_hint_next_close");
                    }
                    return;
                }
            }
            RequestExit();
        }

        private void OnStageKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                RequestExit();
            }
        }

        private void RequestExit()
        {
            if (_kind == EasterEggShowKind.CreeperBlast)
            {
                if (_returnStarted)
                {
                    // Second click/Esc snaps home instantly
                    ForceFinishAndClose();
                    return;
                }
                BeginCreeperSpringBack(0.42);
            }
            else
            {
                if (_exiting)
                {
                    ForceFinishAndClose();
                    return;
                }
                _exiting = true;
                _exitElapsed = 0.0;
                _exitDuration = 0.30;
            }
        }

        private void BeginCreeperSpringBack(double durationSec)
        {
            _returnStarted = true;
            _returnElapsed = 0.0;
            _returnDuration = Math.Max(0.22, durationSec);
            for (int i = 0; i < _bodies.Count; i++)
            {
                BlastIconBody b = _bodies[i];
                b.StartRetX = b.X;
                b.StartRetY = b.Y;
                // Wrap angle to shortest path [-180, 180] so icons unwind neatly without dizzy spinning
                double a = b.Angle % 360.0;
                if (a > 180.0) a -= 360.0;
                if (a < -180.0) a += 360.0;
                b.StartRetAngle = a;
            }
        }

        private void OnRenderTick(object sender, EventArgs e)
        {
            if (!_running || _sw == null) return;

            // Reliable global Escape poll so Esc works even if another app grabbed focus!
            bool escDown = ((GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0);
            if (escDown && !_escWasDown)
            {
                _escWasDown = true;
                RequestExit();
                return;
            }
            _escWasDown = escDown;

            double now = _sw.Elapsed.TotalSeconds;
            double dt = now - _lastSec;
            // C7: Hard 60 FPS ceiling on Easter Egg Stage so uncapped/240Hz modes never burn a full CPU core!
            if (dt < (1.0 / 62.0)) return;
            if (dt > 0.05) dt = 0.05;
            _lastSec = now;

            if (_kind == EasterEggShowKind.CreeperBlast)
            {
                TickCreeperBlast(dt, now);
            }
            else
            {
                TickParticleShow(dt, now);
            }
        }

        private void TickParticleShow(double dt, double elapsed)
        {
            double fade = 1.0;
            if (_exiting)
            {
                _exitElapsed += dt;
                fade = Math.Max(0.0, 1.0 - _exitElapsed / _exitDuration);
                if (fade <= 0.001)
                {
                    ForceFinishAndClose();
                    return;
                }
            }
            else if (_particleEngine.InteractiveMode)
            {
                if (_particleEngine.IsScatterComplete)
                {
                    ForceFinishAndClose();
                    return;
                }
            }
            else if (elapsed >= _particleEngine.TotalDuration)
            {
                ForceFinishAndClose();
                return;
            }

            double vigIn = Math.Min(1.0, elapsed / 0.45);
            double vigOut = _particleEngine.GetInteractiveVignetteOutFactor(elapsed);
            if (_vignetteBg != null) _vignetteBg.Opacity = vigIn * vigOut * fade;
            if (_subtitleBanner != null)
            {
                double subIn = _particleEngine.GetInteractiveSubtitleAlpha(elapsed);
                _subtitleBanner.Opacity = subIn * vigOut * fade * 0.92;
            }
            if (_exitPill != null) _exitPill.Opacity = Math.Min(1.0, Math.Max(0.0, (elapsed - 0.45) / 0.40)) * vigOut * fade * 0.90;

            _particleEngine.StepAndRender(dt, elapsed, _mouseNormX, _mouseNormY, _mouseActive, fade, _particleWb);
        }

        private void TickCreeperBlast(double dt, double elapsed)
        {
            // Local flash & shockwave fade (0..0.46s)
            if (_blastFlash != null)
            {
                double fOp = Math.Max(0.0, 1.0 - elapsed / 0.34);
                _blastFlash.Opacity = fOp * fOp * 0.92;
                if (fOp <= 0.01 && _blastFlash.Visibility == Visibility.Visible) _blastFlash.Visibility = Visibility.Collapsed;
            }
            if (_shockRing != null && _shockScale != null)
            {
                double st = Math.Min(1.0, elapsed / 0.46);
                double sc = 0.3 + st * 5.8;
                _shockScale.ScaleX = sc;
                _shockScale.ScaleY = sc;
                _shockRing.Opacity = Math.Max(0.0, (1.0 - st) * (1.0 - st) * 0.92);
                if (st >= 1.0 && _shockRing.Visibility == Visibility.Visible) _shockRing.Visibility = Visibility.Collapsed;
            }

            // Update blocky Minecraft debris & XP orbs
            for (int i = _debris.Count - 1; i >= 0; i--)
            {
                BlastDebris d = _debris[i];
                d.Life -= dt;
                if (d.Life <= 0.0)
                {
                    _physicsCanvas.Children.Remove(d.Visual);
                    _debris.RemoveAt(i);
                    continue;
                }
                d.Vy += 1280.0 * dt;
                d.X += d.Vx * dt;
                d.Y += d.Vy * dt;
                if (d.Y > _screenH - 12.0) { d.Y = _screenH - 12.0; d.Vy = -Math.Abs(d.Vy) * 0.56; d.Vx *= 0.84; }
                if (d.X < 0.0) { d.X = 0.0; d.Vx = Math.Abs(d.Vx) * 0.65; }
                if (d.X > _screenW - 12.0) { d.X = _screenW - 12.0; d.Vx = -Math.Abs(d.Vx) * 0.65; }
                d.Angle += d.Spin * dt;
                d.Pos.X = d.X; d.Pos.Y = d.Y;
                d.Rot.Angle = d.Angle;
                double op = Math.Min(1.0, d.Life / (d.MaxLife * 0.35));
                if (_returnStarted) op *= Math.Max(0.0, 1.0 - _returnElapsed / _returnDuration);
                d.Visual.Opacity = op;
            }

            if (_exitPill != null)
            {
                double pillOp = Math.Min(1.0, Math.Max(0.0, (elapsed - 0.30) / 0.35)) * 0.92;
                if (_returnStarted) pillOp *= Math.Max(0.0, 1.0 - _returnElapsed / (_returnDuration * 0.6));
                _exitPill.Opacity = pillOp;
            }

            // Auto-begin magnetic spring-back after 5.2s of chaotic bouncing (or 1.6s if dock was empty)
            double bounceLimit = (_bodies.Count > 0) ? 5.2 : 1.6;
            if (!_returnStarted && elapsed >= bounceLimit)
            {
                BeginCreeperSpringBack(0.76);
            }

            if (!_returnStarted)
            {
                double gravity = 1580.0;
                double mx = _mouseNormX * _screenW;
                double my = _mouseNormY * _screenH;

                for (int i = 0; i < _bodies.Count; i++)
                {
                    BlastIconBody b = _bodies[i];
                    b.Vy += gravity * dt;
                    double air = Math.Exp(-0.18 * dt);
                    b.Vx *= air;
                    b.X += b.Vx * dt;
                    b.Y += b.Vy * dt;
                    b.Angle += b.Spin * dt;

                    // Playful mouse-cursor bat/nudge if user waves mouse near bouncing icons!
                    if (_mouseActive)
                    {
                        double bcx = b.X + b.W * 0.5;
                        double bcy = b.Y + b.H * 0.5;
                        double mdx = bcx - mx;
                        double mdy = bcy - my;
                        double hitR = Math.Max(b.W, b.H) * 0.62;
                        double md2 = mdx * mdx + mdy * mdy;
                        if (md2 < hitR * hitR && md2 > 1.0)
                        {
                            double md = Math.Sqrt(md2);
                            b.Vx += (mdx / md) * 920.0 * dt;
                            b.Vy += (mdy / md) * 920.0 * dt - 420.0 * dt;
                            b.Spin += ((mdx >= 0) ? 1.0 : -1.0) * 320.0 * dt;
                        }
                    }

                    // Screen edge elastic collisions with subtle squash-and-stretch impact!
                    double maxX = _screenW - b.W;
                    double maxY = _screenH - b.H - 2.0;
                    if (b.Y > maxY)
                    {
                        b.Y = maxY;
                        if (Math.Abs(b.Vy) > 130.0) b.SquashTimer = 0.14;
                        b.Vy = -Math.Abs(b.Vy) * 0.72;
                        b.Vx *= 0.89;
                        b.Spin = b.Vx * 0.52;
                    }
                    else if (b.Y < 0.0)
                    {
                        b.Y = 0.0;
                        b.Vy = Math.Abs(b.Vy) * 0.76;
                        b.SquashTimer = 0.10;
                    }
                    if (b.X < 0.0)
                    {
                        b.X = 0.0;
                        b.Vx = Math.Abs(b.Vx) * 0.78;
                        b.Spin = -b.Spin * 0.72;
                        b.SquashTimer = 0.10;
                    }
                    else if (b.X > maxX)
                    {
                        b.X = maxX;
                        b.Vx = -Math.Abs(b.Vx) * 0.78;
                        b.Spin = -b.Spin * 0.72;
                        b.SquashTimer = 0.10;
                    }
                }

                // Soft pairwise elastic bounce so icons collide with EACH OTHER cleanly!
                for (int i = 0; i < _bodies.Count; i++)
                {
                    BlastIconBody a = _bodies[i];
                    double ar = Math.Min(a.W, a.H) * 0.44;
                    double acx = a.X + a.W * 0.5;
                    double acy = a.Y + a.H * 0.5;
                    for (int j = i + 1; j < _bodies.Count; j++)
                    {
                        BlastIconBody b = _bodies[j];
                        double br = Math.Min(b.W, b.H) * 0.44;
                        double minD = ar + br;
                        double dx = (b.X + b.W * 0.5) - acx;
                        double dy = (b.Y + b.H * 0.5) - acy;
                        double d2 = dx * dx + dy * dy;
                        if (d2 >= minD * minD || d2 < 0.01) continue;
                        double d = Math.Sqrt(d2);
                        double nx = dx / d, ny = dy / d;
                        double overlap = (minD - d) * 0.52;
                        a.X -= nx * overlap; a.Y -= ny * overlap;
                        b.X += nx * overlap; b.Y += ny * overlap;
                        double rvx = b.Vx - a.Vx, rvy = b.Vy - a.Vy;
                        double vn = rvx * nx + rvy * ny;
                        if (vn < 0.0)
                        {
                            double imp = -0.84 * vn;
                            a.Vx -= imp * nx; a.Vy -= imp * ny;
                            b.Vx += imp * nx; b.Vy += imp * ny;
                        }
                    }
                }

                for (int i = 0; i < _bodies.Count; i++)
                {
                    BlastIconBody b = _bodies[i];
                    b.Pos.X = b.X;
                    b.Pos.Y = b.Y;
                    b.Rot.Angle = b.Angle;
                    if (b.SquashTimer > 0.0)
                    {
                        b.SquashTimer = Math.Max(0.0, b.SquashTimer - dt);
                        double sq = Math.Sin((b.SquashTimer / 0.14) * Math.PI) * 0.18;
                        b.Scale.ScaleX = 1.0 + sq;
                        b.Scale.ScaleY = Math.Max(0.78, 1.0 - sq);
                    }
                    else
                    {
                        b.Scale.ScaleX = 1.0;
                        b.Scale.ScaleY = 1.0;
                    }
                }
            }
            else
            {
                // Magnetic spring-back along EaseOutBack curve straight back into exact conveyor slots!
                _returnElapsed += dt;
                double t = Math.Min(1.0, _returnElapsed / _returnDuration);
                if (t >= 0.72 && !_returnSoundPlayed && _bodies.Count > 0)
                {
                    _returnSoundPlayed = true;
                    EasterEggSoundSynth.PlayIconReturnPop();
                }
                const double c1 = 1.35;
                double c3 = c1 + 1.0;
                double u = t - 1.0;
                double ease = 1.0 + c3 * u * u * u + c1 * u * u;
                double rotEase = 1.0 - Math.Pow(1.0 - t, 3.0);

                for (int i = 0; i < _bodies.Count; i++)
                {
                    BlastIconBody b = _bodies[i];
                    b.Pos.X = b.StartRetX + (b.HomeX - b.StartRetX) * ease;
                    b.Pos.Y = b.StartRetY + (b.HomeY - b.StartRetY) * ease;
                    b.Rot.Angle = b.StartRetAngle * (1.0 - rotEase);
                    b.Scale.ScaleX = 1.0;
                    b.Scale.ScaleY = 1.0;
                }

                if (t >= 1.0)
                {
                    ForceFinishAndClose();
                }
            }
        }

        private void RestoreHostIconsOnce()
        {
            if (_restored) return;
            _restored = true;
            if (_onRestoreIcons != null)
            {
                try { _onRestoreIcons(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
            }
        }

        private void ForceFinishAndClose()
        {
            _running = false;
            FrameClock.Release(this);
            RestoreHostIconsOnce();
            if (_active == this) _active = null;
            try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
        }

        private void OnStageClosed(object sender, EventArgs e)
        {
            _running = false;
            FrameClock.Release(this);
            RestoreHostIconsOnce();
            if (_active == this) _active = null;
        }
    }
}
