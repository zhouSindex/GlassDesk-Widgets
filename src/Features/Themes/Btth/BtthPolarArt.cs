using System;
using System.Threading;
using System.Threading.Tasks;

namespace GlassDesk
{
    /// <summary>
    /// Procedural polar-space mathematical texture generator (ported directly from LotusArt.cs).
    /// Zero external images; pre-baked asynchronously on a background thread and shared read-only.
    /// </summary>
    internal sealed class BtthPolarArt
    {
        public readonly int N;
        public readonly int[] Pixels;

        public static BtthPolarArt Gold;
        public static BtthPolarArt Ice;
        public static BtthPolarArt Rose;
        public static BtthPolarArt Seal;
        public static BtthPolarArt Sigil;
        public static BtthPolarArt Lower;
        public static BtthPolarArt Blue;
        public static BtthPolarArt Fire;

        private static readonly object _loadLock = new object();
        private static volatile bool _loaded = false;
        private static volatile bool _loading = false;

        public static bool IsReady { get { return _loaded; } }

        private BtthPolarArt(int size)
        {
            N = size;
            Pixels = new int[size * size];
        }

        public static void EnsureLoadedSync()
        {
            if (_loaded) return;
            lock (_loadLock)
            {
                if (_loaded) return;
                Gold = Make(640, 0, 12);
                Ice = Make(512, 1, 12);
                Rose = Make(448, 2, 12);
                Seal = Make(352, 3, 12);
                Sigil = Make(768, 4, 16);
                Lower = Make(640, 5, 12);
                Blue = Make(448, 6, 12);
                Fire = Make(480, 7, 16);
                _loaded = true;
            }
        }

        public static void EnsureLoadedAsync(Action onReady)
        {
            if (_loaded)
            {
                if (onReady != null) onReady();
                return;
            }
            bool shouldStart = false;
            lock (_loadLock)
            {
                if (!_loaded && !_loading)
                {
                    _loading = true;
                    shouldStart = true;
                }
            }
            if (shouldStart)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    try { EnsureLoadedSync(); }
                    catch (Exception ex) { AppLog.Warn("BtthPolarArt.Load", "Failed to generate procedural lotus art", ex); }
                    finally
                    {
                        _loading = false;
                        if (onReady != null)
                        {
                            try { onReady(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthPolarArt"); }
                        }
                    }
                });
            }
            else if (onReady != null)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    int spins = 0;
                    while (!_loaded && spins < 300) { Thread.Sleep(15); spins++; }
                    try { onReady(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthPolarArt"); }
                });
            }
        }

        internal static int Clamp255(double v) { return v < 0.0 ? 0 : (v >= 255.0 ? 255 : (int)v); }
        private static int Pack(double r, double g, double b, double a) { return (Clamp255(a) << 24) | (Clamp255(r) << 16) | (Clamp255(g) << 8) | Clamp255(b); }
        internal static double Clamp01(double u) { return u < 0.0 ? 0.0 : (u > 1.0 ? 1.0 : u); }
        internal static double Smooth(double a, double b, double t) { double u = Clamp01((t - a) / (b - a)); return u * u * (3.0 - 2.0 * u); }
        internal static double Gauss(double x, double s) { double v = x / s; return (v >= 4.0 || v <= -4.0) ? 0.0 : Math.Exp(-v * v); }

        private const double PI = Math.PI;
        private const double TAU = 2.0 * Math.PI;

        private static double Hash(int x, int y)
        {
            unchecked
            {
                uint a = (uint)(x * 73244475 ^ y * 19349663);
                a = (a ^ (a >> 16)) * 0x7feb352du;
                a = (a ^ (a >> 15)) * 0x846ca68bu;
                return ((a ^ (a >> 16)) & 65535u) / 32768.0 - 1.0;
            }
        }

        private static double Noise(double x, double y)
        {
            int i = (int)Math.Floor(x), j = (int)Math.Floor(y);
            double a = x - i, b = y - j;
            a = a * a * (3.0 - 2.0 * a);
            b = b * b * (3.0 - 2.0 * b);
            return (Hash(i, j) * (1.0 - a) + Hash(i + 1, j) * a) * (1.0 - b)
                 + (Hash(i, j + 1) * (1.0 - a) + Hash(i + 1, j + 1) * a) * b;
        }

        private static double Cloud(double x, double y, int octaves)
        {
            double p = 0.0, w = 1.0;
            for (int i = 0; i < octaves; i++)
            {
                p += Noise(x, y) * w;
                double xx = x * 1.72 + y * 1.06 + 27.0;
                y = -x * 1.06 + y * 1.72 + 12.0;
                x = xx;
                w *= 0.57;
            }
            return p;
        }

        private static BtthPolarArt Make(int n, int type, int num)
        {
            BtthPolarArt tex = new BtthPolarArt(n);
            Parallel.For(0, n, delegate(int j)
            {
                double y = (j + 0.5 - n * 0.5) * 2.14 / n;
                for (int i = 0; i < n; i++)
                {
                    double x = (i + 0.5 - n * 0.5) * 2.14 / n;
                    double r = Math.Sqrt(x * x + y * y);
                    if (r > 1.06) continue;
                    double a = Math.Atan2(y, x);
                    double t = a * num / TAU;
                    double idx = Math.Floor(t + 0.5);
                    double u = (t - idx) * 2.0;
                    double z = Math.Abs(u);
                    double f = Cloud(8.0 * x + 4.2 * type, 8.0 * y + 7.0, 5);
                    double m = Cloud(49.0 * x + 31.0, 47.0 * y + 13.0, 3);
                    double R = 0.0, V = 0.0, B = 0.0, alpha = 0.0;

                    if (type <= 2)
                    {
                        if (r < 0.126 || r > 1.017) continue;
                        double d = u + 0.072 * Math.Sin(r * 5.0 + idx * 0.9) * Math.Sin(PI * r) + 0.013 * f;
                        z = Math.Abs(d);
                        double w = Math.Min(1.17, Math.Pow(Math.Max(0.0001, Math.Sin(PI * Clamp01((r - 0.13) / 0.87))), 0.88) * (1.61 - 0.53 * r) * (0.97 - 0.24 * Smooth(0.77, 1.0, r)));
                        double b = z / (w + 0.0001);
                        double e = (z - w) * r;
                        double mask = Smooth(0.008, -0.006, e) * Smooth(0.13, 0.18, r) * Smooth(1.0, 0.985, r);
                        if (mask == 0.0 && e > 0.062) continue;
                        double ph = 0.3 * Math.Sin(5.0 * idx) + 2.7 * r + type;
                        double p = b + 0.041 * f + 0.022 * m;
                        double shine = Gauss(Math.Sin(3.4 * PI * p + 1.1 * Math.Sin(4.0 * r) + ph), 0.21) * (0.45 + 0.45 * r) + 0.76 * Gauss(z, 0.036) + Gauss(b - 0.86, 0.045);
                        double facet = 0.47 + 0.26 * Math.Cos(PI * p * 3.0 + ph) + 0.12 * Math.Cos(25.0 * r + 5.0 * d) + 0.08 * m;
                        double veins = Gauss(Math.Sin(PI * (5.2 * b + 1.1 * r + 0.086 * f + 0.35 * Math.Sin(6.0 * r + ph))), 0.20);
                        double edge = Gauss(e, 0.011) + 0.47 * Gauss(e, 0.026);
                        double rim = Gauss(b - 0.91, 0.021) + 0.37 * Gauss(b - 0.73, 0.015);
                        double bands = 0.65 * Gauss(r - 0.37 - 0.10 * Math.Cos(d * 3.0), 0.043) + 0.9 * Gauss(r - 0.78 - 0.05 * Math.Sin(idx * 3.0), 0.080);
                        double light = 0.45 + 0.53 * facet + 0.23 * r + 0.26 * f + 0.21 * Math.Sin(20.0 * r + 2.0 * idx);
                        double h = shine * 0.63 + veins * 0.51;
                        double l = 0.52 * rim + 1.03 * edge;
                        double k = bands + 0.39 * m;
                        double gl = Gauss(b - 0.48 - 0.16 * Math.Cos(r * 7.0), 0.12) * bands + 0.42 * Gauss(b - 0.77, 0.16);
                        if (type == 1)
                        {
                            // Inner ice-cold heterofire petals: deep velvety cobalt -> electric sapphire -> luminous cyan-white veins
                            R = 26 * light + 48 * k + 72 * h + 138 * l + 44 * gl;
                            V = 64 * light + 94 * k + 132 * h + 196 * l + 72 * gl;
                            B = 152 * light + 158 * k + 218 * h + 252 * l + 108 * gl;
                        }
                        else if (type == 2)
                        {
                            // Signature outer BTTH lotus petals: molten amber-gold base transitioning into deep sapphire-violet flame tips!
                            double tipBlue = Smooth(0.48, 0.94, r);
                            double rWarm = 162 * light + 114 * k + 156 * h + 236 * l + 106 * gl;
                            double gWarm = 76 * light + 62 * k + 108 * h + 178 * l + 72 * gl;
                            double bWarm = 22 * light + 36 * k + 46 * h + 74 * l + 38 * gl;
                            double rCool = 36 * light + 52 * k + 82 * h + 148 * l + 56 * gl;
                            double gCool = 58 * light + 74 * k + 118 * h + 186 * l + 68 * gl;
                            double bCool = 154 * light + 150 * k + 214 * h + 252 * l + 112 * gl;
                            R = rWarm * (1.0 - tipBlue) + rCool * tipBlue;
                            V = gWarm * (1.0 - tipBlue) + gCool * tipBlue;
                            B = bWarm * (1.0 - tipBlue) + bCool * tipBlue;
                        }
                        else
                        {
                            // Inner molten imperial-flame golden petals: deep burnt-sienna crevices -> blazing orange-gold -> white-gold veins!
                            R = 166 * light + 102 * k + 158 * h + 244 * l + 118 * gl;
                            V = 74 * light + 58 * k + 102 * h + 182 * l + 94 * gl;
                            B = 14 * light + 26 * k + 34 * h + 76 * l + 52 * gl;
                        }
                        double xg = (1.0 - mask) * edge * Smooth(0.15, 0.30, r);
                        R = R * mask + xg * (type == 1 ? 64.0 : (type == 2 ? 96.0 : 244.0));
                        V = V * mask + xg * (type == 1 ? 178.0 : (type == 2 ? 156.0 : 162.0));
                        B = B * mask + xg * (type == 1 ? 255.0 : (type == 2 ? 255.0 : 54.0));
                        alpha = 238.0 * mask;
                    }
                    else if (type == 3)
                    {
                        double q = 0.64 + 0.2 * Math.Cos(a * 12.0) + 0.23 * Math.Sin(r * 43.0 + 2.0 * a) + 0.15 * f;
                        double glow = 0.0, facet = 0.0;
                        for (int l = 0; l < 7; l++)
                        {
                            double rr = 0.191 + l * 0.121;
                            double amp = (l == 0) ? 0.023 : ((l % 2 == 0) ? 0.042 : 0.061);
                            double dd = r - rr - amp * Math.Cos(a * (l < 2 ? 8.0 : 12.0) + l * PI);
                            glow += 0.72 * Gauss(dd, 0.014) + 0.28 * Gauss(dd, 0.047) + 0.37 * Gauss(dd + 0.026, 0.008);
                            facet += 0.57 * Gauss(dd - 0.033, 0.012);
                        }
                        double g = Gauss(Math.Pow(Math.Abs((r - 0.72) / 0.12), 1.3) + Math.Pow(z * 1.47, 1.3) - 1.0, 0.17) + Gauss(r, 0.18) * 1.75;
                        double k = Smooth(0.99, 0.87, r);
                        R = (155 * q + 229 * glow + 113 * facet + 254 * g) * k;
                        V = (59 * q + 146 * glow + 72 * facet + 228 * g) * k;
                        B = (16 * q + 68 * glow + 44 * facet + 153 * g) * k;
                        alpha = 244.0 * k;
                    }
                    else if (type == 4 || type == 5)
                    {
                        double aa = Math.Cos(a * num);
                        double h = 1.98 / n;
                        double ed = r - (0.946 + 0.023 * aa + 0.006 * f);
                        double rr = r - 0.917 - 0.004 * f - 0.0019 * m;
                        double p = Gauss(rr, h * 1.5) + 0.69 * Gauss(rr + 0.012, h) + 0.6 * Gauss(r - 0.846, h) + 0.4 * Gauss(r - 0.80, h) + 0.71 * Gauss(r - 0.659, h) + 0.68 * Gauss(r - 0.639, h);
                        double v1 = Math.Pow(1.0 - z, 1.25), v2 = Math.Pow(z, 1.25);
                        p += 0.92 * Gauss(r - 0.746 - 0.143 * v1, h) + 0.78 * Gauss(r - 0.737 - 0.13 * v2, h) + 0.81 * Gauss(r - 0.674 - 0.142 * v2, h);
                        p += 0.91 * Gauss(r - 0.598 - 0.089 * aa, h) + 0.64 * Gauss(r - 0.564 - 0.089 * aa, h) + 0.53 * Gauss(r - 0.535 + 0.055 * aa, h);
                        p += Gauss(ed, h * 1.4) + 0.63 * Gauss(Math.Sin(a * num * 6.0), 0.24) * Smooth(0.916, 0.906, r) * Smooth(0.876, 0.887, r);
                        double b = Math.Sqrt((r - 0.77) * (r - 0.77) * 1.96 + (z - 0.5) * (z - 0.5) * 0.01877);
                        p += 0.95 * Gauss(b - 0.038, h) + 1.2 * Gauss(b, 0.011);
                        if (type == 5)
                        {
                            p += 0.6 * Gauss(r - 0.35 - 0.09 * aa, h) + 0.64 * Gauss(r - 0.32 - 0.09 * aa, h) + 0.82 * Gauss(r - 0.235, h) + 0.54 * Gauss(r - 0.215, h) + 0.6 * Gauss(r - 0.16 - 0.048 * Math.Cos(a * 8.0), h);
                        }
                        double fil = Gauss(ed, 0.022 + Math.Abs(0.024 * f + 0.009 * m)) * Math.Max(0.0, 0.44 + 0.48 * f + 0.31 * m) + 0.48 * Gauss(rr, 0.012) * Math.Max(0.0, 1.0 + 0.7 * f);
                        double ca = Gauss(ed + 0.012, 0.038) * Math.Max(0.0, 0.35 - 0.29 * f + 0.16 * m);
                        double film = Smooth(0.925, 0.81, r) * Smooth(0.3, 0.48, r) * (0.085 + 0.065 * f);
                        double energy = p + film + 0.28 * Gauss(rr, 0.030) + 0.13 * Gauss(r - 0.64, 0.04);
                        R = 249 * energy + 255 * fil + 127 * ca;
                        V = 166 * energy + 132 * fil + 80 * ca;
                        B = 71 * energy + 27 * fil + 197 * ca;
                    }
                    else
                    {
                        // Silky domain-warped swirling flame ribbons (replaces jagged lightning static with authentic liquid fire!)
                        double swirl = a + 1.55 * r + 0.24 * f + 0.06 * m;
                        double w1 = 0.5 + 0.5 * Math.Sin(9.0 * swirl - 2.6 * r + 1.4 * f);
                        double w2 = 0.5 + 0.5 * Math.Cos(17.0 * swirl + 1.8 * r - 1.1 * f);
                        double plume = Math.Pow(Math.Max(0.0, 0.58 * w1 + 0.42 * w2 + 0.26 * f), 2.1);
                        double env = Smooth(0.16, 0.36, r) * Smooth(1.00, 0.42, r);
                        double val = env * plume * 1.12;
                        double silk = Gauss(Math.Sin(13.0 * swirl + 2.2 * r), 0.19) * env * Smooth(0.24, 0.40, r) * Math.Max(0.0, 0.72 + 0.38 * f);
                        if (type == 6)
                        {
                            // Electric Cyan-Blue cold flame ribbons (青蓝色冷焰)
                            R = 14 * val + 72 * silk;
                            V = 186 * val + 236 * silk;
                            B = 252 * val + 255 * silk;
                        }
                        else
                        {
                            // Roaring Crimson-Red imperial flame tongues (炽红色烈焰)
                            R = 252 * val + 255 * silk;
                            V = 54 * val + 168 * silk;
                            B = 18 * val + 74 * silk;
                        }
                    }
                    tex.Pixels[j * n + i] = Pack(R, V, B, alpha);
                }
            });
            return tex;
        }
    }
}
