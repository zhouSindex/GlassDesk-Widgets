using System;
using System.Windows.Media;

namespace GlassDesk
{
    public enum BtthStagePhase
    {
        Enter = 0,
        Wait = 1,
        Transform = 2,
        Docked = 3
    }

    /// <summary>
    /// Shared 6-stop异火 flame color LUT, 4-stop Conveyor border LUT, and WCAG contrast utilities
    /// used consistently across the entrance stage, docked Fire Lotus, Conveyor border, and FileBox.
    /// </summary>
    public static class BtthPalette
    {
        private static readonly byte[] FlameR = new byte[256];
        private static readonly byte[] FlameG = new byte[256];
        private static readonly byte[] FlameB = new byte[256];

        private static readonly byte[] BorderR = new byte[256];
        private static readonly byte[] BorderG = new byte[256];
        private static readonly byte[] BorderB = new byte[256];

        // 4-color fused Heterofire cyclic LUT (BTTH 佛怒火莲):
        // Jade-Cyan (青莲地心火) -> Ice-Blue (骨灵冷火) -> Amethyst (陨落心炎) -> Rose-Lotus (净莲妖火) -> Blazing Gold (帝炎) -> Jade-Cyan
        private static readonly byte[] HeteroR = new byte[256];
        private static readonly byte[] HeteroG = new byte[256];
        private static readonly byte[] HeteroB = new byte[256];

        // Soft highlight compression LUT for m = max(R,G,B) in [0..1023]:
        // m <= 208 -> m; m > 208 -> 208 + 47 * (1 - exp(-(m - 208) / 47))
        // Stored as Q12 multiplier (m'/m * 4096) for branchless pixel writeout.
        internal static readonly ushort[] CompressRatioQ12 = new ushort[1024];

        static BtthPalette()
        {
            // 6 stops: #FFF8DC (0.00), #FFD16A (0.16), #FF7435 (0.39), #99A7FF (0.62), #5875FF (0.84), #9C4245 (1.00)
            double[] fq = new double[] { 0.00, 0.16, 0.39, 0.62, 0.84, 1.00 };
            int[] fr = new int[] { 0xFF, 0xFF, 0xFF, 0x99, 0x58, 0x9C };
            int[] fg = new int[] { 0xF8, 0xD1, 0x74, 0xA7, 0x75, 0x42 };
            int[] fb = new int[] { 0xDC, 0x6A, 0x35, 0xFF, 0xFF, 0x45 };
            BuildLut(fq, fr, fg, fb, FlameR, FlameG, FlameB);

            // 4 border stops: #64D9E4 (0.00), #ADA6F7 (0.33), #F6D29A (0.67), #F89E84 (1.00)
            double[] bq = new double[] { 0.00, 0.33, 0.67, 1.00 };
            int[] br = new int[] { 0x64, 0xAD, 0xF6, 0xF8 };
            int[] bg = new int[] { 0xD9, 0xA6, 0xD2, 0x9E };
            int[] bb = new int[] { 0xE4, 0xF7, 0x9A, 0x84 };
            BuildLut(bq, br, bg, bb, BorderR, BorderG, BorderB);

            // Seamless cyclic 4-color heterofire spectrum (wraps cleanly at 0.0 == 1.0)
            double[] hq = new double[] { 0.00, 0.18, 0.38, 0.56, 0.74, 0.88, 1.00 };
            int[] hr = new int[] { 0x3C, 0x66, 0xB5, 0xFF, 0xFF, 0xFF, 0x3C };
            int[] hg = new int[] { 0xE8, 0xBF, 0x78, 0x73, 0x9B, 0xE8, 0xE8 };
            int[] hb = new int[] { 0xD6, 0xFF, 0xFF, 0xC6, 0x3D, 0x9E, 0xD6 };
            BuildLut(hq, hr, hg, hb, HeteroR, HeteroG, HeteroB);

            CompressRatioQ12[0] = 4096;
            for (int m = 1; m < 1024; m++)
            {
                if (m <= 208)
                {
                    CompressRatioQ12[m] = 4096;
                }
                else
                {
                    double mp = 208.0 + 47.0 * (1.0 - Math.Exp(-(m - 208.0) / 47.0));
                    int q12 = (int)Math.Round((mp / m) * 4096.0);
                    if (q12 < 0) q12 = 0;
                    if (q12 > 4096) q12 = 4096;
                    CompressRatioQ12[m] = (ushort)q12;
                }
            }
        }

        private static void BuildLut(double[] qs, int[] rs, int[] gs, int[] bs, byte[] outR, byte[] outG, byte[] outB)
        {
            for (int i = 0; i < 256; i++)
            {
                double q = i / 255.0;
                int seg = 0;
                for (int k = 0; k < qs.Length - 1; k++)
                {
                    if (q >= qs[k]) seg = k;
                }
                double span = Math.Max(0.0001, qs[seg + 1] - qs[seg]);
                double u = Math.Max(0.0, Math.Min(1.0, (q - qs[seg]) / span));
                double v = u * u * (3.0 - 2.0 * u);
                outR[i] = ClampByte(rs[seg] + (rs[seg + 1] - rs[seg]) * v);
                outG[i] = ClampByte(gs[seg] + (gs[seg + 1] - gs[seg]) * v);
                outB[i] = ClampByte(bs[seg] + (bs[seg + 1] - bs[seg]) * v);
            }
        }

        internal static byte ClampByte(double v)
        {
            if (v <= 0.0) return 0;
            if (v >= 255.0) return 255;
            return (byte)Math.Round(v);
        }

        public static void SampleFlameRgb(double q, out byte r, out byte g, out byte b)
        {
            int idx = (int)Math.Round(Math.Max(0.0, Math.Min(1.0, q)) * 255.0);
            r = FlameR[idx];
            g = FlameG[idx];
            b = FlameB[idx];
        }

        public static int SampleFlameRgb24(double q)
        {
            int idx = (int)Math.Round(Math.Max(0.0, Math.Min(1.0, q)) * 255.0);
            return (FlameR[idx] << 16) | (FlameG[idx] << 8) | FlameB[idx];
        }

        public static void SampleBorderRgb(double q, out byte r, out byte g, out byte b)
        {
            int idx = (int)Math.Round(Math.Max(0.0, Math.Min(1.0, q)) * 255.0);
            r = BorderR[idx];
            g = BorderG[idx];
            b = BorderB[idx];
        }

        public static void SampleHeterofireRgb(double q, out byte r, out byte g, out byte b)
        {
            double w = q - Math.Floor(q);
            int idx = (int)Math.Round(w * 255.0) & 255;
            r = HeteroR[idx];
            g = HeteroG[idx];
            b = HeteroB[idx];
        }

        public static Color SampleHeterofireColor(double q, byte alpha)
        {
            byte r, g, b;
            SampleHeterofireRgb(q, out r, out g, out b);
            return Color.FromArgb(alpha, r, g, b);
        }

        private static double SrgbToLinear(byte ch)
        {
            double c = ch / 255.0;
            return (c <= 0.04045) ? (c / 12.92) : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        public static double RelativeLuminance(Color c)
        {
            return 0.2126 * SrgbToLinear(c.R) + 0.7152 * SrgbToLinear(c.G) + 0.0722 * SrgbToLinear(c.B);
        }

        public static Color BlendOverOpaque(Color fg, Color bg)
        {
            double a = fg.A / 255.0;
            double ia = 1.0 - a;
            return Color.FromArgb(
                255,
                ClampByte(fg.R * a + bg.R * ia),
                ClampByte(fg.G * a + bg.G * ia),
                ClampByte(fg.B * a + bg.B * ia));
        }

        public static double ComputeWcagContrast(Color fg, Color bgOpaque)
        {
            double y1 = RelativeLuminance(fg);
            double y2 = RelativeLuminance(bgOpaque);
            double hi = Math.Max(y1, y2);
            double lo = Math.Min(y1, y2);
            return (hi + 0.05) / (lo + 0.05);
        }

        /// <summary>
        /// Computes the minimum dark backing opacity (step 0.05) needed over a worst-case white wallpaper
        /// so filename text (#E8F0F8) over SurfaceDeep (#101926) strictly achieves CR >= targetContrast (4.5:1).
        /// </summary>
        public static double ComputeSafeBackingAlpha(Color textColor, Color backingRgb, double userBaseAlpha, double targetContrast)
        {
            double a = Math.Max(0.0, Math.Min(1.0, userBaseAlpha));
            Color whiteWall = Color.FromRgb(255, 255, 255);
            while (a < 1.0)
            {
                Color comp = BlendOverOpaque(Color.FromArgb(ClampByte(a * 255.0), backingRgb.R, backingRgb.G, backingRgb.B), whiteWall);
                if (ComputeWcagContrast(textColor, comp) >= targetContrast) return a;
                a = Math.Min(1.0, a + 0.05);
            }
            return 1.0;
        }
    }
}
