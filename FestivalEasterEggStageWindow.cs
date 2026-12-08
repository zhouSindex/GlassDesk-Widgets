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
    internal enum EasterEggShowKind
    {
        CreeperBlast,
        ChristmasTree,
        SpringDragon,
        StarryDayArmillary,
        StarryNightGalaxy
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
            catch { }
        }

        private static void PlayCached(string key, Func<byte[]> builder)
        {
            try
            {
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
                    try { _player.Stop(); _player.Dispose(); } catch { }
                }
                _player = new SoundPlayer(ms);
                _player.Play();
            }
            catch { }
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

    // Native WPF additive-glow WriteableBitmap 3D particle & text-morph engine (C# 5.0, zero external deps).
    // Algorithms inspired by MIT open-source creative-coding patterns:
    //  - 3D Fibonacci spiral/cone particle Christmas tree (cf. Timo8848/gesture-Christmas_tree-3d_with_photo)
    //  - Off-screen glyph pixel sampling + Hooke spring morphing + pointer repulsion (cf. phani06041/particletext-reimagined)
    //  - Multi-layer firework shell & snow simulation (cf. basmilius/sparkle)
    internal sealed class ParticleShowEngine
    {
        private struct Particle
        {
            public double X, Y;
            public double Vx, Vy;
            // Shape-space descriptors (3D cylindrical/parametric coordinates)
            public double Sx, Sy, Sz;
            public double P0, P1, P2;
            public int Role; // theme-specific group
            // Morph text destination (in normalized pixel coords)
            public double Tx, Ty;
            public bool HasTextTarget;
            // Base RGB (0..255) & morph RGB
            public int R, G, B;
            public int Tr, Tg, Tb;
            public double Phase;
            public double Speed;
            public int SizeKind; // 0=small, 1=med, 2=large bokeh, 3=star flare
        }

        private struct FireworkSpark
        {
            public double X, Y, Vx, Vy;
            public int R, G, B;
            public double Life, MaxLife;
            public bool IsRocket;
            public double TargetY;
            public int SizeKind;
        }

        private struct Meteor
        {
            public double X, Y, Vx, Vy;
            public int R, G, B;
            public double Life, MaxLife;
        }

        private readonly EasterEggShowKind _kind;
        private readonly int _bw;
        private readonly int _bh;
        private readonly double _originX;
        private readonly double _originY;
        private readonly Random _rng;

        private readonly int[] _accR;
        private readonly int[] _accG;
        private readonly int[] _accB;
        private readonly int[] _pixels;
        private readonly Particle[] _parts;
        private readonly List<FireworkSpark> _fwSparks = new List<FireworkSpark>(600);
        private readonly List<Meteor> _meteors = new List<Meteor>(16);

        private double _fwCooldown = 0.0;
        private double _meteorCooldown = 0.0;
        private bool _burstTriggered = false;

        // Precomputed radial Gaussian + 4-point star flare LUTs (0..256 fixed point)
        private static readonly int[] _kernSmall = BuildGaussKernel(2, 1.05);   // 5x5
        private static readonly int[] _kernMed = BuildGaussKernel(3, 1.48);     // 7x7
        private static readonly int[] _kernLarge = BuildGaussKernel(6, 2.55);   // 13x13
        private static readonly int[] _kernStar = BuildStarKernel(8);           // 17x17

        public double TotalDuration { get; private set; }
        public double MorphStartTime { get; private set; }
        public double ScatterStartTime { get; private set; }
        public int BufferWidth { get { return _bw; } }
        public int BufferHeight { get { return _bh; } }

        public ParticleShowEngine(EasterEggShowKind kind, int bufW, int bufH, double originNormX, double originNormY, int seed)
        {
            _kind = kind;
            _bw = Math.Max(320, bufW);
            _bh = Math.Max(200, bufH);
            _originX = originNormX * _bw;
            _originY = originNormY * _bh;
            _rng = new Random(seed);

            int len = _bw * _bh;
            _accR = new int[len];
            _accG = new int[len];
            _accB = new int[len];
            _pixels = new int[len];

            int count = 2350;
            _parts = new Particle[count];

            if (kind == EasterEggShowKind.ChristmasTree)
            {
                TotalDuration = 9.6;
                MorphStartTime = 4.6;
                ScatterStartTime = 8.4;
                InitChristmasTree();
                AssignTextTargets("Merry Christmas!", null, "Georgia", FontStyles.Italic, 0.112, 0.0);
            }
            else if (kind == EasterEggShowKind.SpringDragon)
            {
                TotalDuration = 9.8;
                MorphStartTime = 4.7;
                ScatterStartTime = 8.6;
                InitSpringDragon();
                AssignTextTargets("新春快乐", null, "Microsoft YaHei UI", FontStyles.Normal, 0.225, 0.0);
            }
            else if (kind == EasterEggShowKind.StarryDayArmillary)
            {
                TotalDuration = 9.4;
                MorphStartTime = 4.5;
                ScatterStartTime = 8.2;
                InitStarryDayArmillary();
                AssignTextTargets("CARPE DIEM", null, "Georgia", FontStyles.Normal, 0.124, 0.0);
            }
            else
            {
                TotalDuration = 9.6;
                MorphStartTime = 4.6;
                ScatterStartTime = 8.4;
                InitStarryNightGalaxy();
                AssignTextTargets("STARRY NIGHT", null, "Georgia", FontStyles.Normal, 0.114, 0.0);
            }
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

        private static int[] BuildStarKernel(int radius)
        {
            int side = radius * 2 + 1;
            int[] k = new int[side * side];
            for (int dy = -radius; dy <= radius; dy++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    double d = Math.Sqrt(dx * dx + dy * dy);
                    double core = Math.Exp(-(d * d) / 6.2);
                    double spikeH = Math.Exp(-(dy * dy) / 0.85) * Math.Exp(-Math.Abs(dx) / 3.4) * 0.88;
                    double spikeV = Math.Exp(-(dx * dx) / 0.85) * Math.Exp(-Math.Abs(dy) / 3.4) * 0.88;
                    double w = Math.Min(1.0, core + spikeH + spikeV);
                    if (d > radius + 0.4) w = 0.0;
                    k[(dy + radius) * side + (dx + radius)] = (int)Math.Round(w * 256.0);
                }
            }
            return k;
        }

        private void SeedStartPosition(ref Particle p, double spread)
        {
            double ang = _rng.NextDouble() * Math.PI * 2.0;
            double dist = Math.Pow(_rng.NextDouble(), 0.55) * spread;
            p.X = _originX + Math.Cos(ang) * dist;
            p.Y = _originY + Math.Sin(ang) * dist;
            p.Vx = Math.Cos(ang) * (40.0 + _rng.NextDouble() * 140.0);
            p.Vy = Math.Sin(ang) * (40.0 + _rng.NextDouble() * 140.0) - 60.0;
            p.Phase = _rng.NextDouble() * Math.PI * 2.0;
            p.Speed = 1.6 + _rng.NextDouble() * 3.0;
        }

        private void InitChristmasTree()
        {
            // Golden-angle Fibonacci spiral layered conical Christmas tree + twin gold garland + baubles + 3D star topper + pedestal + snow
            const double goldenAngle = 2.39996322972865;
            int n = _parts.Length;
            for (int i = 0; i < n; i++)
            {
                Particle p = new Particle();
                SeedStartPosition(ref p, Math.Min(_bw, _bh) * 0.22);

                if (i < 1300)
                {
                    // Role 0: Tiered lush emerald pine needles
                    p.Role = 0;
                    double frac = (double)i / 1300.0;
                    double t = Math.Pow(frac, 0.72); // denser near wide lower skirt
                    double tiers = Math.Sin(t * 7.0 * Math.PI);
                    double tierFlare = 0.80 + 0.26 * (tiers * tiers);
                    double shell = 0.72 + 0.28 * Math.Sqrt(_rng.NextDouble());
                    double r = 0.44 * t * tierFlare * shell;
                    double theta = i * goldenAngle + (_rng.NextDouble() - 0.5) * 0.22;
                    p.Sx = r * Math.Cos(theta);
                    p.Sy = -0.76 + t * 1.44;
                    p.Sz = r * Math.Sin(theta);
                    p.P0 = theta; p.P1 = r; p.P2 = t;

                    int shade = i % 5;
                    if (shade == 0) { p.R = 46; p.G = 232; p.B = 136; }
                    else if (shade == 1) { p.R = 26; p.G = 192; p.B = 104; }
                    else if (shade == 2) { p.R = 112; p.G = 255; p.B = 178; }
                    else if (shade == 3) { p.R = 24; p.G = 166; p.B = 128; }
                    else { p.R = 192; p.G = 255; p.B = 224; } // frost-dusted tip
                    p.SizeKind = (shade == 4 && i % 15 == 0) ? 1 : 0;

                    // Morph text palette: sparkling gold / warm ivory / festive mint-red accents
                    int mc = i % 6;
                    if (mc <= 2) { p.Tr = 255; p.Tg = 224; p.Tb = 120; }
                    else if (mc == 3) { p.Tr = 255; p.Tg = 252; p.Tb = 236; }
                    else if (mc == 4) { p.Tr = 124; p.Tg = 255; p.Tb = 186; }
                    else { p.Tr = 255; p.Tg = 110; p.Tb = 126; }
                }
                else if (i < 1680)
                {
                    // Role 1: Twin ascending glowing golden & champagne spiral ribbon garlands
                    p.Role = 1;
                    int idx = i - 1300;
                    bool secondRibbon = (idx % 2 == 1);
                    double t = (double)idx / 380.0;
                    double theta = t * Math.PI * 2.0 * 6.2 + (secondRibbon ? Math.PI : 0.0);
                    double r = 0.455 * Math.Pow(t, 0.92) + 0.022;
                    p.Sx = r * Math.Cos(theta);
                    p.Sy = -0.74 + t * 1.40 + (_rng.NextDouble() - 0.5) * 0.018;
                    p.Sz = r * Math.Sin(theta);
                    if (secondRibbon) { p.R = 255; p.G = 244; p.B = 196; }
                    else { p.R = 255; p.G = 198; p.B = 72; }
                    p.Tr = 255; p.Tg = 236; p.Tb = 152;
                    p.SizeKind = (idx % 4 == 0) ? 2 : 1;
                }
                else if (i < 1880)
                {
                    // Role 2: Bright jewel ornament baubles along outer pine silhouette
                    p.Role = 2;
                    int idx = i - 1680;
                    double t = 0.14 + 0.82 * Math.Sqrt((double)idx / 200.0);
                    double theta = idx * goldenAngle * 1.37;
                    double r = 0.44 * t * (0.94 + 0.10 * Math.Sin(t * 7.0 * Math.PI));
                    p.Sx = r * Math.Cos(theta);
                    p.Sy = -0.75 + t * 1.41;
                    p.Sz = r * Math.Sin(theta);
                    int bc = idx % 4;
                    if (bc == 0) { p.R = 255; p.G = 74; p.B = 96; }       // ruby
                    else if (bc == 1) { p.R = 255; p.G = 216; p.B = 76; } // gold
                    else if (bc == 2) { p.R = 96; p.G = 214; p.B = 255; } // ice blue
                    else { p.R = 255; p.G = 148; p.B = 224; }             // rose pearl
                    p.Tr = p.R; p.Tg = p.G; p.Tb = p.B;
                    p.SizeKind = (idx % 5 == 0) ? 3 : 2;
                }
                else if (i < 2000)
                {
                    // Role 3: Blazing 3D 5-point Star Topper at apex (y = -0.84)
                    p.Role = 3;
                    int idx = i - 1880;
                    double u = (double)idx / 120.0;
                    double ang = u * Math.PI * 2.0 * 5.0;
                    int seg = (int)(u * 10.0) % 10;
                    double localT = (u * 10.0) - Math.Floor(u * 10.0);
                    double a0 = seg * Math.PI / 5.0 - Math.PI * 0.5;
                    double a1 = (seg + 1) * Math.PI / 5.0 - Math.PI * 0.5;
                    double r0 = (seg % 2 == 0) ? 0.125 : 0.052;
                    double r1 = (seg % 2 == 0) ? 0.052 : 0.125;
                    double fill = 0.30 + 0.70 * Math.Sqrt(_rng.NextDouble());
                    double px = (r0 * Math.Cos(a0) * (1.0 - localT) + r1 * Math.Cos(a1) * localT) * fill;
                    double py = (r0 * Math.Sin(a0) * (1.0 - localT) + r1 * Math.Sin(a1) * localT) * fill;
                    p.Sx = px;
                    p.Sy = -0.85 + py;
                    p.Sz = (_rng.NextDouble() - 0.5) * 0.045 * (1.0 - fill * 0.6) + Math.Sin(ang) * 0.008;
                    p.R = 255; p.G = 248; p.B = 186;
                    p.Tr = 255; p.Tg = 250; p.Tb = 210;
                    p.SizeKind = (idx < 6) ? 3 : 1;
                }
                else if (i < 2230)
                {
                    // Role 4: Glowing golden concentric snow-floor rings + warm trunk
                    p.Role = 4;
                    int idx = i - 2000;
                    if (idx < 50)
                    {
                        double a = _rng.NextDouble() * Math.PI * 2.0;
                        double r = 0.055 * Math.Sqrt(_rng.NextDouble());
                        p.Sx = r * Math.Cos(a);
                        p.Sy = 0.66 + ((double)idx / 50.0) * 0.14;
                        p.Sz = r * Math.Sin(a);
                        p.R = 210; p.G = 138; p.B = 64;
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
                    p.Tr = 255; p.Tg = 224; p.Tb = 136;
                    p.SizeKind = 0;
                }
                else
                {
                    // Role 9: Delicate falling ambient snowflakes across full screen
                    p.Role = 9;
                    p.X = _rng.NextDouble() * _bw;
                    p.Y = _rng.NextDouble() * _bh;
                    p.P0 = 18.0 + _rng.NextDouble() * 34.0; // fall speed
                    p.P1 = (_rng.NextDouble() - 0.5) * 18.0; // drift
                    p.R = 216; p.G = 238; p.B = 255;
                    p.SizeKind = (i % 5 == 0) ? 1 : 0;
                }

                _parts[i] = p;
            }
        }

        private void InitSpringDragon()
        {
            // Dynamic undulating 3D Golden Chinese Dragon chasing a flaming dragon pearl + chrysanthemum fireworks
            int n = _parts.Length;
            for (int i = 0; i < n; i++)
            {
                Particle p = new Particle();
                SeedStartPosition(ref p, Math.Min(_bw, _bh) * 0.24);

                if (i < 1520)
                {
                    // Role 0: Dragon body spine parameter u in [0, 1] (0 = head, 1 = tail tip)
                    p.Role = 0;
                    double u = (double)i / 1520.0;
                    p.P0 = u;
                    p.P1 = _rng.NextDouble() * Math.PI * 2.0; // tube radial angle
                    p.P2 = Math.Sqrt(_rng.NextDouble());      // tube radial fill
                    bool dorsalRidge = (i % 7 == 0 && u > 0.06 && u < 0.92);
                    bool headEye = (i >= 18 && i < 36);
                    bool antler = (i >= 36 && i < 96);
                    bool whisker = (i >= 96 && i < 148);
                    if (headEye)
                    {
                        p.Role = 1; // glowing ruby/ivory dragon eyes
                        p.P0 = (i % 2 == 0) ? 1.0 : -1.0;
                        p.R = 255; p.G = 252; p.B = 210;
                        p.SizeKind = 3;
                    }
                    else if (antler)
                    {
                        p.Role = 2; // golden forked antlers
                        p.P0 = ((i - 36) % 2 == 0) ? 1.0 : -1.0;
                        p.P1 = (double)((i - 36) / 2) / 30.0;
                        p.R = 255; p.G = 236; p.B = 148;
                        p.SizeKind = 1;
                    }
                    else if (whisker)
                    {
                        p.Role = 3; // flowing dragon whiskers
                        p.P0 = ((i - 96) % 2 == 0) ? 1.0 : -1.0;
                        p.P1 = (double)((i - 96) / 2) / 26.0;
                        p.R = 255; p.G = 208; p.B = 96;
                        p.SizeKind = 0;
                    }
                    else if (dorsalRidge)
                    {
                        p.Role = 4; // fiery crimson-gold dorsal mane/crest
                        p.R = 255; p.G = 72; p.B = 46;
                        p.SizeKind = 2;
                    }
                    else
                    {
                        int sc = i % 5;
                        if (sc <= 2) { p.R = 255; p.G = 204; p.B = 62; }      // imperial gold
                        else if (sc == 3) { p.R = 255; p.G = 242; p.B = 158; } // bright scale glint
                        else { p.R = 255; p.G = 104; p.B = 42; }               // vermilion belly
                        p.SizeKind = (sc == 3 && i % 10 == 0) ? 2 : 1;
                    }
                    // Morph text palette: blazing imperial gold + warm red bottom accent
                    int mc = i % 5;
                    if (mc <= 2) { p.Tr = 255; p.Tg = 212; p.Tb = 72; }
                    else if (mc == 3) { p.Tr = 255; p.Tg = 248; p.Tb = 188; }
                    else { p.Tr = 255; p.Tg = 88; p.Tb = 62; }
                }
                else if (i < 1760)
                {
                    // Role 5: Spinning Flaming Dragon Pearl (龙珠) in front of the dragon head
                    p.Role = 5;
                    int idx = i - 1520;
                    p.P0 = (double)idx / 240.0;
                    p.P1 = _rng.NextDouble() * Math.PI * 2.0;
                    p.P2 = Math.Sqrt(_rng.NextDouble());
                    if (idx < 110) { p.R = 255; p.G = 248; p.B = 196; p.SizeKind = (idx < 6) ? 3 : 1; }
                    else { p.R = 255; p.G = 92; p.B = 48; p.SizeKind = 1; }
                    p.Tr = 255; p.Tg = 228; p.Tb = 108;
                }
                else if (i < 2240)
                {
                    // Role 6: Golden auspicious cloud swirl halo framing the dragon
                    p.Role = 6;
                    int idx = i - 1760;
                    double a = ((double)idx / 480.0) * Math.PI * 2.0;
                    p.P0 = a;
                    p.P1 = 0.56 + 0.16 * Math.Sin(a * 5.0) + (_rng.NextDouble() - 0.5) * 0.08;
                    p.R = 255;
                    p.G = (idx % 3 == 0) ? 96 : 196;
                    p.B = (idx % 3 == 0) ? 64 : 84;
                    p.Tr = 255; p.Tg = 208; p.Tb = 84;
                    p.SizeKind = (idx % 12 == 0) ? 1 : 0;
                }
                else
                {
                    // Role 9: Delicate rising floating lantern embers
                    p.Role = 9;
                    p.X = _rng.NextDouble() * _bw;
                    p.Y = _rng.NextDouble() * _bh;
                    p.P0 = -(18.0 + _rng.NextDouble() * 34.0); // float UP
                    p.P1 = (_rng.NextDouble() - 0.5) * 20.0;
                    p.R = 255; p.G = (i % 2 == 0) ? 204 : 118; p.B = 64;
                    p.SizeKind = (i % 6 == 0) ? 1 : 0;
                }

                _parts[i] = p;
            }
            // Seed 2 immediate opening firework bursts for instant spectacle!
            SpawnFireworkBurst(_bw * 0.24, _bh * 0.28, true);
            SpawnFireworkBurst(_bw * 0.78, _bh * 0.25, false);
        }

        private void InitStarryDayArmillary()
        {
            // Grand 3D intersecting rotating brass armillary rings + calibrated tick marks + blazing solar eclipse + orbiting planets
            int n = _parts.Length;
            for (int i = 0; i < n; i++)
            {
                Particle p = new Particle();
                SeedStartPosition(ref p, Math.Min(_bw, _bh) * 0.22);

                if (i < 1540)
                {
                    // Role 0..4: 5 grand 3D tilted armillary rings with band thickness & tick clusters
                    int ring = i % 5;
                    p.Role = ring;
                    double u = (double)(i / 5) / 308.0;
                    double ang = u * Math.PI * 2.0;
                    double baseR = (ring == 0) ? 0.66 : ((ring == 1) ? 0.58 : ((ring == 2) ? 0.49 : ((ring == 3) ? 0.39 : 0.80)));
                    bool isTick = (ring <= 1 && (i / 5) % 8 == 0);
                    double bandOff = isTick ? ((_rng.NextDouble() - 0.5) * 0.085) : ((_rng.NextDouble() - 0.5) * 0.024);
                    p.P0 = ang;
                    p.P1 = baseR + (isTick ? ((_rng.NextDouble() - 0.5) * 0.02) : 0.0);
                    p.P2 = bandOff;
                    if (ring == 1 || isTick) { p.R = 255; p.G = 246; p.B = 204; }
                    else if (ring == 4) { p.R = 246; p.G = 198; p.B = 112; }
                    else if (ring == 2) { p.R = 255; p.G = 216; p.B = 128; }
                    else { p.R = 228; p.G = 178; p.B = 88; }
                    p.Tr = (i % 3 == 0) ? 255 : 252;
                    p.Tg = (i % 3 == 0) ? 248 : 218;
                    p.Tb = (i % 3 == 0) ? 216 : 132;
                    p.SizeKind = isTick ? 2 : ((ring == 4) ? 0 : 1);
                }
                else if (i < 1880)
                {
                    // Role 5: Central glowing golden sun sphere & corona flare rays
                    p.Role = 5;
                    int idx = i - 1540;
                    double a = _rng.NextDouble() * Math.PI * 2.0;
                    bool ray = (idx >= 190);
                    double r = ray ? (0.14 + Math.Pow(_rng.NextDouble(), 1.6) * 0.24) : (0.135 * (0.35 + 0.65 * Math.Sqrt(_rng.NextDouble())));
                    p.P0 = a;
                    p.P1 = r;
                    p.P2 = ray ? 1.0 : 0.0;
                    p.R = 255; p.G = ray ? 214 : 250; p.B = ray ? 116 : 214;
                    p.Tr = 255; p.Tg = 250; p.Tb = 224;
                    p.SizeKind = (!ray && idx < 10) ? 3 : (ray ? 0 : 2);
                }
                else if (i < 2230)
                {
                    // Role 6: 6 orbiting golden planet orbs & crisp outer compass bezel dots
                    p.Role = 6;
                    int idx = i - 1880;
                    p.P0 = idx % 6; // planet index
                    p.P1 = _rng.NextDouble() * Math.PI * 2.0;
                    p.P2 = Math.Sqrt(_rng.NextDouble());
                    p.R = 255; p.G = 236; p.B = 168;
                    p.Tr = 248; p.Tg = 208; p.Tb = 118;
                    p.SizeKind = (idx < 6) ? 2 : 0;
                }
                else
                {
                    // Role 9: Delicate parallax champagne-gold cosmic motes
                    p.Role = 9;
                    p.X = _rng.NextDouble() * _bw;
                    p.Y = _rng.NextDouble() * _bh;
                    p.P0 = (_rng.NextDouble() - 0.5) * 12.0;
                    p.P1 = 8.0 + _rng.NextDouble() * 16.0;
                    p.R = 255; p.G = (i % 3 == 0) ? 244 : 212; p.B = (i % 3 == 0) ? 210 : 128;
                    p.SizeKind = (i % 8 == 0) ? 1 : 0;
                }
                _parts[i] = p;
            }
        }

        private void InitStarryNightGalaxy()
        {
            // Tilted 3D 4-arm logarithmic spiral galaxy + giant faceted amethyst crystal crescent moon + silk nebula ribbons + meteor shower
            int n = _parts.Length;
            for (int i = 0; i < n; i++)
            {
                Particle p = new Particle();
                SeedStartPosition(ref p, Math.Min(_bw, _bh) * 0.24);

                if (i < 1120)
                {
                    // Role 0: 4-arm swirling logarithmic spiral galaxy disc tilted in 3D
                    p.Role = 0;
                    int arm = i % 4;
                    double rad = 0.08 + Math.Pow(_rng.NextDouble(), 0.78) * 0.88;
                    double spiralAng = arm * (Math.PI * 0.5) + rad * 4.4 + (_rng.NextDouble() - 0.5) * (0.48 + rad * 0.25);
                    p.P0 = spiralAng;
                    p.P1 = rad;
                    p.P2 = (_rng.NextDouble() - 0.5) * 0.06 * (1.0 - rad * 0.5);
                    int tc = i % 4;
                    if (tc == 0) { p.R = 188; p.G = 122; p.B = 255; }      // amethyst
                    else if (tc == 1) { p.R = 252; p.G = 148; p.B = 238; } // orchid pink
                    else if (tc == 2) { p.R = 134; p.G = 216; p.B = 255; } // aurora cyan
                    else { p.R = 248; p.G = 236; p.B = 255; }              // diamond white
                    p.Tr = p.R; p.Tg = p.G; p.Tb = p.B;
                    p.SizeKind = (i % 13 == 0) ? 2 : 0;
                }
                else if (i < 1860)
                {
                    // Role 1: Giant multi-faceted Amethyst Crystal Crescent Moon at center!
                    p.Role = 1;
                    int idx = i - 1120;
                    double mx = 0.0, my = 0.0;
                    bool onRim = false;
                    bool onFacet = false;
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
                            // Diamond crystal facet grid lines
                            double f1 = Math.Abs(((tx * 7.5 + ty * 4.2) % 1.0 + 1.0) % 1.0 - 0.5);
                            double f2 = Math.Abs(((tx * 4.0 - ty * 7.8) % 1.0 + 1.0) % 1.0 - 0.5);
                            onFacet = (f1 < 0.07 || f2 < 0.07);
                            break;
                        }
                    }
                    p.Sx = mx;
                    p.Sy = my;
                    p.Sz = (_rng.NextDouble() - 0.5) * 0.05;
                    if (onRim || onFacet)
                    {
                        p.R = 255; p.G = 248; p.B = 255;
                        p.SizeKind = (onRim && idx % 6 == 0) ? 3 : 1;
                    }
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
                    // Role 2: Twin sweeping translucent silk nebula ribbons across the full width
                    p.Role = 2;
                    int idx = i - 1860;
                    p.P0 = (double)idx / 370.0;
                    p.P1 = (idx % 2 == 0) ? 1.0 : -1.0;
                    p.P2 = (_rng.NextDouble() - 0.5) * 0.032;
                    p.R = (idx % 2 == 0) ? 236 : 164;
                    p.G = (idx % 2 == 0) ? 182 : 218;
                    p.B = 255;
                    p.Tr = 224; p.Tg = 178; p.Tb = 255;
                    p.SizeKind = (idx % 6 == 0) ? 1 : 0;
                }
                else
                {
                    // Role 9: Delicate deep-space twinkling stars
                    p.Role = 9;
                    p.X = _rng.NextDouble() * _bw;
                    p.Y = _rng.NextDouble() * _bh;
                    p.P0 = (_rng.NextDouble() - 0.5) * 8.0;
                    p.P1 = (_rng.NextDouble() - 0.5) * 8.0;
                    p.R = (i % 3 == 0) ? 174 : 246;
                    p.G = (i % 3 == 0) ? 228 : 232;
                    p.B = 255;
                    p.SizeKind = (i % 9 == 0) ? 1 : 0;
                }
                _parts[i] = p;
            }
            SpawnMeteor();
            SpawnMeteor();
        }

        private void AssignTextTargets(string mainText, string subText, string fontName, FontStyle style, double mainSizeFrac, double subSizeFrac)
        {
            List<MediaPoint> pts = SampleTextPoints(mainText, subText, fontName, style, mainSizeFrac, subSizeFrac);
            if (pts.Count == 0) return;

            // Fisher-Yates shuffle so particles arrive organically from every angle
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
                if (_parts[i].Role == 9) continue; // ambient snow / embers / stars stay floating freely!
                MediaPoint pt = pts[pIdx % pts.Count];
                // Tiny sub-pixel jitter only when wrapping duplicates for lush thick glowing strokes
                double jx = (pIdx >= pts.Count) ? ((_rng.NextDouble() - 0.5) * 1.4) : 0.0;
                double jy = (pIdx >= pts.Count) ? ((_rng.NextDouble() - 0.5) * 1.4) : 0.0;
                _parts[i].Tx = pt.X + jx;
                _parts[i].Ty = pt.Y + jy;
                _parts[i].HasTextTarget = true;
                pIdx++;
            }
        }

        private List<MediaPoint> SampleTextPoints(string mainText, string subText, string fontName, FontStyle style, double mainSizeFrac, double subSizeFrac)
        {
            List<MediaPoint> list = new List<MediaPoint>(2400);
            try
            {
                Typeface tfMain = new Typeface(new MediaFontFamily(fontName), style, FontWeights.Bold, FontStretches.Normal);
                double mainPx = Math.Max(36.0, Math.Min(_bw * mainSizeFrac, _bh * 0.28));
                FormattedText ftMain = new FormattedText(
                    mainText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    tfMain, mainPx, MediaBrushes.White, 1.0);
                // Auto-fit horizontally with clean 10% margins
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

                DrawingVisual dv = new DrawingVisual();
                using (DrawingContext dc = dv.RenderOpen())
                {
                    double totalH = ftMain.Height + ((ftSub != null) ? (ftSub.Height + 18.0) : 0.0);
                    double topY = (_bh - totalH) * 0.48;
                    dc.DrawText(ftMain, new MediaPoint((_bw - ftMain.Width) * 0.5, topY));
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

                // First count pixels on step=2, then adapt stride to land cleanly near ~1,800-2,200 crisp samples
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

                for (int y = 0; y < _bh; y += step)
                {
                    int row = y * stride;
                    for (int x = 0; x < _bw; x += step)
                    {
                        if (bytes[row + x * 4 + 3] >= 115)
                        {
                            list.Add(new MediaPoint(x, y));
                        }
                    }
                }
            }
            catch { }
            return list;
        }

        private void SpawnFireworkBurst(double cx, double cy, bool goldTheme)
        {
            int[][] palettes = new int[][]
            {
                new int[] { 255, 224, 96 },
                new int[] { 255, 86, 68 },
                new int[] { 255, 168, 84 },
                new int[] { 255, 248, 198 },
                new int[] { 255, 118, 178 }
            };
            int[] pal = goldTheme ? palettes[_rng.Next(0, 4)] : palettes[_rng.Next(palettes.Length)];
            int count = 68;
            for (int i = 0; i < count; i++)
            {
                if (_fwSparks.Count > 520) break;
                double a = (i / (double)count) * Math.PI * 2.0 + (_rng.NextDouble() - 0.5) * 0.14;
                double ring = (i % 3 == 0) ? 0.58 : 1.0;
                double spd = (72.0 + _rng.NextDouble() * 145.0) * ring;
                _fwSparks.Add(new FireworkSpark
                {
                    X = cx,
                    Y = cy,
                    Vx = Math.Cos(a) * spd,
                    Vy = Math.Sin(a) * spd - 16.0,
                    R = pal[0],
                    G = pal[1],
                    B = pal[2],
                    Life = 1.05 + _rng.NextDouble() * 0.55,
                    MaxLife = 1.55,
                    IsRocket = false,
                    SizeKind = (i % 8 == 0) ? 2 : 0
                });
            }
        }

        private void SpawnFireworkRocket()
        {
            if (_fwSparks.Count > 480) return;
            _fwSparks.Add(new FireworkSpark
            {
                X = _bw * (0.12 + _rng.NextDouble() * 0.76),
                Y = _bh + 6.0,
                Vx = (_rng.NextDouble() - 0.5) * 55.0,
                Vy = -(_bh * (0.68 + _rng.NextDouble() * 0.32)),
                R = 255,
                G = 236,
                B = 152,
                Life = 1.4,
                MaxLife = 1.4,
                IsRocket = true,
                TargetY = _bh * (0.14 + _rng.NextDouble() * 0.34),
                SizeKind = 2
            });
        }

        private void SpawnMeteor()
        {
            if (_meteors.Count > 12) return;
            bool leftToRight = (_rng.NextDouble() < 0.75);
            double sx = leftToRight ? (_bw * (-0.05 + _rng.NextDouble() * 0.75)) : (_bw * (0.30 + _rng.NextDouble() * 0.75));
            double sy = _bh * (-0.04 + _rng.NextDouble() * 0.36);
            double spd = _bw * (0.48 + _rng.NextDouble() * 0.32);
            double ang = leftToRight ? (0.38 + _rng.NextDouble() * 0.16) : (Math.PI - 0.38 - _rng.NextDouble() * 0.16);
            bool rose = (_rng.NextDouble() < 0.35);
            _meteors.Add(new Meteor
            {
                X = sx,
                Y = sy,
                Vx = Math.Cos(ang) * spd,
                Vy = Math.Sin(ang) * spd,
                R = rose ? 255 : 196,
                G = rose ? 174 : 232,
                B = 255,
                Life = 0.72 + _rng.NextDouble() * 0.45,
                MaxLife = 1.15
            });
        }

        private void StampKernel(int cx, int cy, int r, int g, int b, int sizeKind)
        {
            if (r < 0) r = 0;
            if (g < 0) g = 0;
            if (b < 0) b = 0;
            if ((r | g | b) == 0) return;

            int[] kern;
            int rad;
            if (sizeKind == 0) { kern = _kernSmall; rad = 2; }
            else if (sizeKind == 1) { kern = _kernMed; rad = 3; }
            else if (sizeKind == 2) { kern = _kernLarge; rad = 6; }
            else { kern = _kernStar; rad = 8; }

            if (cx < -rad || cx >= _bw + rad || cy < -rad || cy >= _bh + rad) return;
            int side = rad * 2 + 1;
            int y0 = Math.Max(0, cy - rad);
            int y1 = Math.Min(_bh - 1, cy + rad);
            int x0 = Math.Max(0, cx - rad);
            int x1 = Math.Min(_bw - 1, cx + rad);

            for (int y = y0; y <= y1; y++)
            {
                int rowOff = y * _bw;
                int kRow = (y - (cy - rad)) * side - (cx - rad);
                for (int x = x0; x <= x1; x++)
                {
                    int w = kern[kRow + x];
                    if (w <= 0) continue;
                    int idx = rowOff + x;
                    _accR[idx] += (r * w) >> 8;
                    _accG[idx] += (g * w) >> 8;
                    _accB[idx] += (b * w) >> 8;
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

        public void StepAndRender(double dt, double elapsed, double mouseNormX, double mouseNormY, bool mouseActive, double globalFade, WriteableBitmap targetBitmap)
        {
            if (dt > 0.05) dt = 0.05;
            if (dt < 0.001) dt = 0.001;

            bool inMorph = (elapsed >= MorphStartTime && elapsed < ScatterStartTime);
            bool inScatter = (elapsed >= ScatterStartTime);

            // Trigger energetic outward sparkle wave right when switching from 3D sculpture to text!
            if (inMorph && !_burstTriggered)
            {
                _burstTriggered = true;
                double cx = _bw * 0.5, cy = _bh * 0.5;
                for (int i = 0; i < _parts.Length; i++)
                {
                    if (_parts[i].Role == 9) continue;
                    double dx = _parts[i].X - cx;
                    double dy = _parts[i].Y - cy;
                    double d = Math.Sqrt(dx * dx + dy * dy) + 12.0;
                    double kick = 140.0 + _rng.NextDouble() * 210.0;
                    // Swirl + radial pop
                    _parts[i].Vx += (dx / d) * kick - (dy / d) * kick * 0.48;
                    _parts[i].Vy += (dy / d) * kick + (dx / d) * kick * 0.48;
                }
                if (_kind == EasterEggShowKind.SpringDragon)
                {
                    SpawnFireworkBurst(_bw * 0.22, _bh * 0.26, true);
                    SpawnFireworkBurst(_bw * 0.78, _bh * 0.28, false);
                    SpawnFireworkBurst(_bw * 0.50, _bh * 0.18, true);
                }
            }

            // Exponential trail persistence: creamy silk tails in 3D sculpture mode, razor-sharp crisp text once settled!
            int decay;
            if (inMorph)
            {
                double mt = Math.Min(1.0, (elapsed - MorphStartTime) / 1.15);
                decay = (int)Math.Round(176.0 * (1.0 - mt) + 102.0 * mt);
            }
            else if (inScatter)
            {
                decay = 165;
            }
            else
            {
                decay = (_kind == EasterEggShowKind.ChristmasTree) ? 148 : 172;
            }

            int total = _bw * _bh;
            for (int i = 0; i < total; i++)
            {
                if (_accR[i] != 0) _accR[i] = (_accR[i] * decay) >> 8;
                if (_accG[i] != 0) _accG[i] = (_accG[i] * decay) >> 8;
                if (_accB[i] != 0) _accB[i] = (_accB[i] * decay) >> 8;
            }

            double centerX = _bw * 0.5;
            double centerY = _bh * 0.51;
            double scale = Math.Min(_bw, _bh) * 0.46;
            double mx = mouseNormX * _bw;
            double my = mouseNormY * _bh;
            double parallaxX = mouseActive ? ((mouseNormX - 0.5) * 0.36) : 0.0;
            double parallaxY = mouseActive ? ((mouseNormY - 0.5) * 0.20) : 0.0;

            double springK = inMorph ? 11.5 : ((elapsed < 1.35) ? 7.8 : 13.5);
            double damp = Math.Exp(-(inMorph ? 5.2 : 5.8) * dt);
            double morphBlend = inMorph ? Math.Min(1.0, (elapsed - MorphStartTime) / 0.85) : 0.0;
            double formAlpha = Math.Min(1.0, elapsed / 0.42);
            double scatterFade = inScatter ? Math.Max(0.0, 1.0 - (elapsed - ScatterStartTime) / Math.Max(0.2, TotalDuration - ScatterStartTime)) : 1.0;
            double brightAll = formAlpha * scatterFade * globalFade;

            for (int i = 0; i < _parts.Length; i++)
            {
                Particle p = _parts[i];

                // Role 9: Continuous ambient snow / embers / stars
                if (p.Role == 9)
                {
                    if (_kind == EasterEggShowKind.ChristmasTree)
                    {
                        p.Y += p.P0 * dt;
                        p.X += (p.P1 + Math.Sin(elapsed * 1.4 + p.Phase) * 14.0) * dt;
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
                    // Always strictly positive [0.18..1.0] soft twinkle so ambient stars/snow stay delicate & never overflow!
                    double sin01 = 0.5 + 0.5 * Math.Sin(elapsed * p.Speed + p.Phase);
                    double twAmb = (0.18 + 0.82 * sin01) * brightAll * 0.34;
                    StampKernel((int)p.X, (int)p.Y, (int)(p.R * twAmb), (int)(p.G * twAmb), (int)(p.B * twAmb), p.SizeKind);
                    _parts[i] = p;
                    continue;
                }

                double targetX = centerX, targetY = centerY;
                double depthShade = 1.0;

                if (inScatter)
                {
                    // Drift gracefully upward & outward like dissolving stardust
                    double dx = p.X - centerX;
                    double dy = p.Y - centerY;
                    double d = Math.Sqrt(dx * dx + dy * dy) + 20.0;
                    p.Vx += ((dx / d) * 190.0 + Math.Sin(p.Phase + elapsed * 3.0) * 65.0) * dt;
                    p.Vy += ((dy / d) * 150.0 - 95.0) * dt;
                    p.Vx *= Math.Exp(-1.2 * dt);
                    p.Vy *= Math.Exp(-1.2 * dt);
                    p.X += p.Vx * dt;
                    p.Y += p.Vy * dt;
                }
                else if (inMorph && p.HasTextTarget)
                {
                    targetX = p.Tx;
                    targetY = p.Ty;
                    // Hooke spring steering toward crisp glyph dot-matrix
                    p.Vx = (p.Vx + (targetX - p.X) * springK * 4.2 * dt) * damp;
                    p.Vy = (p.Vy + (targetY - p.Y) * springK * 4.2 * dt) * damp;

                    // Interactive mouse pointer repulsion over particle text (MIT particletext-reimagined touch!)
                    if (mouseActive)
                    {
                        double mdx = p.X - mx;
                        double mdy = p.Y - my;
                        double md2 = mdx * mdx + mdy * mdy;
                        double repR = 54.0;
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
                else
                {
                    ComputeShapeTarget(ref p, elapsed, centerX, centerY, scale, parallaxX, parallaxY, out targetX, out targetY, out depthShade);
                    p.Vx = (p.Vx + (targetX - p.X) * springK * 4.4 * dt) * damp;
                    p.Vy = (p.Vy + (targetY - p.Y) * springK * 4.4 * dt) * damp;
                    p.X += p.Vx * dt;
                    p.Y += p.Vy * dt;
                }

                // Dynamic color blending + travelling shimmer wave during text phase
                double cr = p.R * (1.0 - morphBlend) + p.Tr * morphBlend;
                double cg = p.G * (1.0 - morphBlend) + p.Tg * morphBlend;
                double cb = p.B * (1.0 - morphBlend) + p.Tb * morphBlend;

                double tw = 0.62 + 0.38 * (0.5 + 0.5 * Math.Sin(elapsed * p.Speed + p.Phase));
                if (inMorph)
                {
                    double wave = Math.Exp(-Math.Pow(((p.X / _bw) - ((elapsed * 0.42) % 1.4 - 0.2)) * 6.5, 2.0));
                    tw = 0.84 + 0.16 * (0.5 + 0.5 * Math.Sin(elapsed * 2.8 + p.Phase)) + wave * 0.48;
                }

                double baseGain = inMorph ? 0.88 : ((_kind == EasterEggShowKind.StarryDayArmillary) ? 0.54 : 0.64);
                double lum = Math.Max(0.0, depthShade * tw * brightAll * baseGain);
                int sk = inMorph ? ((i % 3 == 0) ? 1 : 0) : p.SizeKind;
                StampKernel((int)p.X, (int)p.Y, (int)(cr * lum), (int)(cg * lum), (int)(cb * lum), sk);
                _parts[i] = p;
            }

            // Spring Festival background fireworks physics
            if (_kind == EasterEggShowKind.SpringDragon && !inScatter)
            {
                _fwCooldown -= dt;
                if (_fwCooldown <= 0.0)
                {
                    SpawnFireworkRocket();
                    _fwCooldown = inMorph ? 0.95 : 0.62;
                }
            }
            for (int i = _fwSparks.Count - 1; i >= 0; i--)
            {
                FireworkSpark f = _fwSparks[i];
                f.Life -= dt;
                if (f.Life <= 0.0) { _fwSparks.RemoveAt(i); continue; }
                f.X += f.Vx * dt;
                f.Y += f.Vy * dt;
                if (f.IsRocket)
                {
                    f.Vy += 110.0 * dt;
                    StampKernel((int)f.X, (int)f.Y, (int)(255 * brightAll), (int)(232 * brightAll), (int)(150 * brightAll), 2);
                    if (f.Y <= f.TargetY || f.Vy >= -20.0)
                    {
                        SpawnFireworkBurst(f.X, f.Y, (i % 2 == 0));
                        _fwSparks.RemoveAt(i);
                        continue;
                    }
                }
                else
                {
                    f.Vy += 135.0 * dt;
                    double fd = Math.Exp(-1.35 * dt);
                    f.Vx *= fd; f.Vy *= fd;
                    double env = Math.Min(1.0, f.Life / f.MaxLife) * brightAll * 0.92;
                    StampKernel((int)f.X, (int)f.Y, (int)(f.R * env), (int)(f.G * env), (int)(f.B * env), f.SizeKind);
                }
                _fwSparks[i] = f;
            }

            // Starry Night & Day shooting star meteors
            if ((_kind == EasterEggShowKind.StarryNightGalaxy || _kind == EasterEggShowKind.StarryDayArmillary) && !inScatter)
            {
                _meteorCooldown -= dt;
                if (_meteorCooldown <= 0.0)
                {
                    SpawnMeteor();
                    _meteorCooldown = (_kind == EasterEggShowKind.StarryNightGalaxy) ? 0.58 : 1.15;
                }
            }
            for (int i = _meteors.Count - 1; i >= 0; i--)
            {
                Meteor m = _meteors[i];
                m.Life -= dt;
                if (m.Life <= 0.0) { _meteors.RemoveAt(i); continue; }
                double px = m.X, py = m.Y;
                m.X += m.Vx * dt;
                m.Y += m.Vy * dt;
                double env = Math.Sin(Math.Min(1.0, m.Life / m.MaxLife) * Math.PI) * brightAll;
                int cr = (_kind == EasterEggShowKind.StarryDayArmillary) ? 255 : m.R;
                int cg = (_kind == EasterEggShowKind.StarryDayArmillary) ? 236 : m.G;
                int cb = (_kind == EasterEggShowKind.StarryDayArmillary) ? 166 : m.B;
                for (int s = 0; s <= 4; s++)
                {
                    double tf = s / 4.0;
                    int sx = (int)(px + (m.X - px) * tf);
                    int sy = (int)(py + (m.Y - py) * tf);
                    StampKernel(sx, sy, (int)(cr * env * (0.45 + 0.55 * tf)), (int)(cg * env * (0.45 + 0.55 * tf)), (int)(cb * env * (0.45 + 0.55 * tf)), (s == 4) ? 2 : 0);
                }
                _meteors[i] = m;
            }

            // Pack HDR linear accumulator -> premultiplied Pbgra32 (incandescent core overflow + strict clamp >= 0!)
            for (int i = 0; i < total; i++)
            {
                int r = _accR[i];
                int g = _accG[i];
                int b = _accB[i];
                if (r < 0) r = 0;
                if (g < 0) g = 0;
                if (b < 0) b = 0;
                if ((r | g | b) == 0)
                {
                    _pixels[i] = 0;
                    continue;
                }
                // Soft optical bloom bleed into sibling channels when overdriven > 255 (preserves rich hue saturation!)
                if (r > 255) { int ov = (r - 255) >> 3; g += ov; b += ov; r = 255; }
                if (g > 255) { int ov = (g - 255) >> 3; r += ov; b += ov; g = 255; }
                if (b > 255) { int ov = (b - 255) >> 3; r += ov; g += ov; b = 255; }
                if (r > 255) r = 255;
                if (g > 255) g = 255;
                if (b > 255) b = 255;

                int a = r;
                if (g > a) a = g;
                if (b > a) a = b;
                _pixels[i] = (a << 24) | (r << 16) | (g << 8) | b;
            }

            targetBitmap.WritePixels(new Int32Rect(0, 0, _bw, _bh), _pixels, _bw * 4, 0);
        }

        private void ComputeShapeTarget(
            ref Particle p, double elapsed, double cx, double cy, double scale,
            double parX, double parY, out double tx, out double ty, out double depthShade)
        {
            if (_kind == EasterEggShowKind.ChristmasTree)
            {
                double spin = (p.Role == 3) ? (elapsed * 1.45) : (elapsed * 0.62 + parX);
                double tilt = 0.14 + parY;
                double rx, ry, rz;
                Rotate3D(p.Sx, p.Sy, p.Sz, tilt, spin, 0.0, out rx, out ry, out rz);
                double persp = 1.0 / (1.0 - rz * 0.42);
                tx = cx + rx * scale * 1.06 * persp;
                ty = cy + ry * scale * 0.96 * persp;
                depthShade = Math.Max(0.36, Math.Min(1.25, 0.74 + rz * 0.58));
                if (p.Role == 3) depthShade = 1.30; // radiant star topper
                return;
            }

            if (_kind == EasterEggShowKind.SpringDragon)
            {
                double xSpan = _bw * 0.37;
                double ySpan = _bh * 0.25;
                double headX = cx - xSpan * 0.72 + Math.Sin(elapsed * 1.5) * 18.0;
                double headY = cy - ySpan * 0.16 + Math.Sin(elapsed * 2.6) * ySpan * 0.48;

                if (p.Role == 5)
                {
                    // Spinning flaming dragon pearl hovering in front of dragon jaw
                    double pearlX = headX - scale * 0.30;
                    double pearlY = headY - Math.Cos(elapsed * 2.6) * 24.0;
                    double ang = p.P1 + elapsed * 3.8;
                    double rad = (p.P0 < 0.46) ? (scale * 0.105 * p.P2) : (scale * (0.14 + 0.07 * Math.Sin(p.P0 * 24.0 + elapsed * 5.0)));
                    tx = pearlX + Math.Cos(ang) * rad;
                    ty = pearlY + Math.Sin(ang) * rad * 0.92;
                    depthShade = 1.25;
                    return;
                }
                if (p.Role == 6)
                {
                    // Golden auspicious cloud halo
                    double a = p.P0 + elapsed * 0.24;
                    tx = cx + Math.Cos(a) * _bw * 0.41 * p.P1;
                    ty = cy + Math.Sin(a) * _bh * 0.42 * p.P1;
                    depthShade = 0.52;
                    return;
                }
                if (p.Role == 1)
                {
                    tx = headX - 6.0;
                    ty = headY + p.P0 * 14.0;
                    depthShade = 1.45;
                    return;
                }
                if (p.Role == 2)
                {
                    double side = p.P0;
                    double f = p.P1;
                    double fork = (f > 0.55) ? ((f - 0.55) * 26.0) : 0.0;
                    tx = headX + 12.0 + f * 52.0;
                    ty = headY + side * (16.0 + f * 48.0) - f * 18.0 + ((f > 0.55 && (int)(f * 10) % 2 == 0) ? -fork : 0.0);
                    depthShade = 1.15;
                    return;
                }
                if (p.Role == 3)
                {
                    double side = p.P0;
                    double f = p.P1;
                    tx = headX - 18.0 - f * 58.0;
                    ty = headY + side * (12.0 + f * 24.0) + Math.Sin(elapsed * 5.5 + f * 6.0) * 11.0 * f;
                    depthShade = 0.95;
                    return;
                }

                // Dragon spine S-curve in 3D space
                double u = p.P0;
                double waveY = Math.Sin(u * Math.PI * 3.3 - elapsed * 2.6);
                double waveZ = Math.Cos(u * Math.PI * 2.6 - elapsed * 2.1);
                double sx = -0.72 + u * 1.56;
                double sy = waveY * (0.72 - u * 0.14) - 0.08 * Math.Cos(u * Math.PI);
                double taper = (u < 0.08) ? (0.88 + Math.Sin(u / 0.08 * Math.PI) * 0.55)
                    : (u > 0.88 ? (0.24 + (u - 0.88) * 3.2) : (1.08 * Math.Pow(1.0 - u * 0.78, 0.72)));
                double tubeR = scale * 0.135 * taper;
                double angT = p.P1 + elapsed * 1.8 - u * 10.0;
                double offR = (p.Role == 4) ? (tubeR * 1.48) : (tubeR * p.P2);
                double ox = (p.Role == 4) ? (Math.Sin(angT) * 6.0) : (Math.Cos(angT) * offR * 0.45);
                double oy = (p.Role == 4) ? (-tubeR * 1.35) : (Math.Sin(angT) * offR);
                double perspD = 1.0 / (1.0 - waveZ * 0.24);
                tx = cx + (sx * xSpan + ox) * perspD + parX * 42.0 * waveZ;
                ty = cy + (sy * ySpan + oy) * perspD + parY * 28.0 * waveZ;
                depthShade = Math.Max(0.44, Math.Min(1.28, 0.82 + waveZ * 0.36));
                return;
            }

            if (_kind == EasterEggShowKind.StarryDayArmillary)
            {
                if (p.Role == 5)
                {
                    double a = p.P0 + elapsed * ((p.P2 > 0.5) ? 0.32 : -0.45);
                    double pulse = (p.P2 > 0.5) ? (0.85 + 0.22 * Math.Sin(elapsed * 3.2 + p.P0 * 7.0)) : 1.0;
                    tx = cx + Math.Cos(a) * p.P1 * pulse * scale;
                    ty = cy + Math.Sin(a) * p.P1 * pulse * scale;
                    depthShade = (p.P2 > 0.5) ? 0.90 : 1.32;
                    return;
                }
                if (p.Role == 6)
                {
                    int pi = (int)p.P0;
                    double orbR = (pi % 2 == 0) ? 0.80 : 0.66;
                    double oa = elapsed * (0.42 + pi * 0.11) + pi * 1.05;
                    double bx = orbR * Math.Cos(oa), by = orbR * Math.Sin(oa), bz = 0.0;
                    double rx, ry, rz;
                    Rotate3D(bx, by, bz, 1.16 + parY, 0.22 * (pi - 2) + parX, -0.32 + pi * 0.28, out rx, out ry, out rz);
                    double perspP = 1.0 / (1.0 - rz * 0.34);
                    double pRad = 0.028 * scale * perspP * p.P2;
                    tx = cx + rx * scale * perspP + Math.Cos(p.P1) * pRad;
                    ty = cy + ry * scale * perspP + Math.Sin(p.P1) * pRad;
                    depthShade = 1.25;
                    return;
                }

                // 5 grand intersecting 3D rotating brass armillary bands
                double slow = elapsed * 0.52;
                double txA, tyA, tzA;
                if (p.Role == 0) { txA = 0.42 + Math.Sin(slow * 0.5) * 0.12; tyA = 0.38 + slow * 0.45; tzA = -0.22; }
                else if (p.Role == 1) { txA = 1.08 + Math.Cos(slow * 0.4) * 0.14; tyA = -0.35 - slow * 0.58; tzA = 0.54; }
                else if (p.Role == 2) { txA = 0.88; tyA = 0.92 + slow * 0.72; tzA = -0.62; }
                else if (p.Role == 3) { txA = 1.28; tyA = -0.82 - slow * 0.88; tzA = 0.18; }
                else { txA = 1.22; tyA = 0.18 + slow * 0.22; tzA = -0.26; }

                double aRing = p.P0 + slow * ((p.Role % 2 == 0) ? 0.35 : -0.45);
                double ux = Math.Cos(aRing) * p.P1;
                double uy = Math.Sin(aRing) * p.P1;
                double uz = p.P2;
                double rxx, ryy, rzz;
                Rotate3D(ux, uy, uz, txA + parY, tyA + parX, tzA, out rxx, out ryy, out rzz);
                double perspA = 1.0 / (1.0 - rzz * 0.36);
                tx = cx + rxx * scale * perspA;
                ty = cy + ryy * scale * perspA;
                depthShade = Math.Max(0.38, Math.Min(1.26, 0.78 + rzz * 0.52));
                return;
            }

            // StarryNightGalaxy
            if (p.Role == 0)
            {
                // Rotating tilted 4-arm logarithmic spiral galaxy
                double a = p.P0 + elapsed * (0.28 + (1.0 - p.P1) * 0.35);
                double gx = Math.Cos(a) * p.P1 * 1.48;
                double gy = Math.Sin(a) * p.P1 * 1.48;
                double gz = p.P2;
                double rx, ry, rz;
                Rotate3D(gx, gy, gz, 1.08 + parY, parX, -0.24, out rx, out ry, out rz);
                double perspG = 1.0 / (1.0 - rz * 0.30);
                tx = cx + rx * scale * perspG;
                ty = cy + ry * scale * perspG;
                depthShade = Math.Max(0.34, Math.Min(1.10, 0.64 + rz * 0.42));
            }
            else if (p.Role == 1)
            {
                // Giant faceted amethyst crystal crescent moon gently breathing & tilted
                double sway = Math.Sin(elapsed * 0.9) * 0.10;
                double bob = Math.Sin(elapsed * 1.35) * 10.0;
                double rx, ry, rz;
                Rotate3D(p.Sx, p.Sy, p.Sz, parY * 0.5, Math.Sin(elapsed * 0.65) * 0.22 + parX, -0.18 + sway, out rx, out ry, out rz);
                double perspM = 1.0 / (1.0 - rz * 0.32);
                tx = cx + rx * scale * 1.08 * perspM;
                ty = cy - 8.0 + bob + ry * scale * 1.08 * perspM;
                depthShade = 1.18;
            }
            else
            {
                // Twin flowing translucent silk nebula ribbons across full screen width
                double u = p.P0;
                double env = Math.Sin(u * Math.PI);
                double wave = Math.Sin(u * Math.PI * 4.5 + elapsed * 1.35 * p.P1) * 0.26 * env
                    + Math.Cos(u * Math.PI * 2.4 - elapsed * 0.9) * 0.12 * env;
                tx = _bw * (0.04 + u * 0.92);
                ty = cy + (wave + p.P2 + p.P1 * 0.08 * env) * scale * 1.25;
                depthShade = 0.72 * env + 0.15;
            }
        }

        // Helper for deterministic off-screen visual verification / thumbnails
        public static WriteableBitmap RenderPreviewFrame(EasterEggShowKind kind, int width, int height, double targetTimeSec)
        {
            ParticleShowEngine eng = new ParticleShowEngine(kind, width, height, 0.5, 0.62, 2026);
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
                try { cur.ForceFinishAndClose(); } catch { }
            }
        }

        public static void LaunchCreeperBlast(
            double originScreenXDip, double originScreenYDip,
            List<BlastIconSnapshot> snapshots,
            Action onRestoreIcons)
        {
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
            catch { }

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
                _particleWb = new WriteableBitmap(bw, bh, 96, 96, PixelFormats.Pbgra32, null);
                _particleEngine = new ParticleShowEngine(_kind, bw, bh, _originLocalX / _screenW, _originLocalY / _screenH, Environment.TickCount);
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

            // Subtle translucent bottom exit hint pill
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
                Child = new TextBlock
                {
                    Text = L.T("easter_exit_hint"),
                    FontSize = 12.0,
                    FontFamily = new MediaFontFamily("Microsoft YaHei UI"),
                    Foreground = new SolidColorBrush(MediaColor.FromArgb(232, 244, 246, 255))
                }
            };
            _root.Children.Add(_exitPill);

            Content = _root;
        }

        private void BuildCreeperPhysicsEntities()
        {
            // Brief local white-emerald radial flash + expanding shockwave ring (rest of desktop stays 100% transparent!)
            RadialGradientBrush flashBr = new RadialGradientBrush(
                MediaColor.FromArgb(230, 245, 255, 224),
                MediaColor.FromArgb(0, 118, 255, 96));
            flashBr.Freeze();
            _blastFlash = new Ellipse { Width = 320, Height = 320, Fill = flashBr, Opacity = 0.95 };
            Canvas.SetLeft(_blastFlash, _originLocalX - 160);
            Canvas.SetTop(_blastFlash, _originLocalY - 160);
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
            catch { }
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
            catch { }

            if (_kind == EasterEggShowKind.CreeperBlast) EasterEggSoundSynth.PlayCreeperBoom();
            else if (_kind == EasterEggShowKind.ChristmasTree) EasterEggSoundSynth.PlayChristmasChime();
            else if (_kind == EasterEggShowKind.SpringDragon) EasterEggSoundSynth.PlayDragonFirework();
            else if (_kind == EasterEggShowKind.StarryDayArmillary) EasterEggSoundSynth.PlayStarryDayChord();
            else EasterEggSoundSynth.PlayStarryNightChord();

            _sw = Stopwatch.StartNew();
            _lastSec = 0.0;
            _running = true;
            CompositionTarget.Rendering += OnRenderTick;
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
            if (dt < 0.005) return; // cap unnecessary duplicate WPF callbacks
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
            else if (elapsed >= _particleEngine.TotalDuration)
            {
                ForceFinishAndClose();
                return;
            }

            double vigIn = Math.Min(1.0, elapsed / 0.45);
            double vigOut = (elapsed > _particleEngine.ScatterStartTime)
                ? Math.Max(0.0, 1.0 - (elapsed - _particleEngine.ScatterStartTime) / Math.Max(0.2, _particleEngine.TotalDuration - _particleEngine.ScatterStartTime))
                : 1.0;
            if (_vignetteBg != null) _vignetteBg.Opacity = vigIn * vigOut * fade;
            if (_subtitleBanner != null)
            {
                double subIn = Math.Max(0.0, Math.Min(1.0, (elapsed - (_particleEngine.MorphStartTime + 0.55)) / 0.55));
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
                try { _onRestoreIcons(); } catch { }
            }
        }

        private void ForceFinishAndClose()
        {
            _running = false;
            CompositionTarget.Rendering -= OnRenderTick;
            RestoreHostIconsOnce();
            if (_active == this) _active = null;
            try { Close(); } catch { }
        }

        private void OnStageClosed(object sender, EventArgs e)
        {
            _running = false;
            CompositionTarget.Rendering -= OnRenderTick;
            RestoreHostIconsOnce();
            if (_active == this) _active = null;
        }
    }
}
