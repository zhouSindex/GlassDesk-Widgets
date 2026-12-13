using System;

namespace GlassDesk
{
    internal static class TaskbarPalette
    {
        private static byte ClampByte(double v)
        {
            if (v < 0.0) return 0;
            if (v > 255.0) return 255;
            return (byte)Math.Round(v);
        }

        private static void ScaleRgbForContrast(byte r, byte g, byte b, double factor, double maxLuma, out byte or_, out byte og, out byte ob)
        {
            double sr = r * factor;
            double sg = g * factor;
            double sb = b * factor;
            double luma = 0.299 * sr + 0.587 * sg + 0.114 * sb;
            if (maxLuma > 0.0 && luma > maxLuma && luma > 0.01)
            {
                double k = maxLuma / luma;
                sr *= k;
                sg *= k;
                sb *= k;
            }
            or_ = ClampByte(sr);
            og = ClampByte(sg);
            ob = ClampByte(sb);
        }

        private static void LightenRgb(byte r, byte g, byte b, double amt, out byte or_, out byte og, out byte ob)
        {
            or_ = ClampByte(r + (255.0 - r) * amt);
            og = ClampByte(g + (255.0 - g) * amt);
            ob = ClampByte(b + (255.0 - b) * amt);
        }

        internal static byte[] Build(
            byte r, byte g, byte b, int opacityPct, byte[] origPalette,
            out uint accentMenuAbgr, out uint startMenuAbgr, out uint dwmColorArgb)
        {
            byte[] pal = new byte[32];
            if (origPalette != null && origPalette.Length >= 32)
            {
                Buffer.BlockCopy(origPalette, 0, pal, 0, 32);
            }
            else
            {
                pal[28] = 0xF7; pal[29] = 0x63; pal[30] = 0x0C; pal[31] = 0x00;
            }

            // Slight lightness nuance by opacity so low opacity feels airier and high opacity feels deeper
            double t = Math.Max(0.0, Math.Min(1.0, opacityPct / 100.0));
            double d1Factor = 0.88 - t * 0.06;
            double d2Factor = 0.80 - t * 0.10;
            double d3Factor = 0.58 - t * 0.08;

            byte l3r, l3g, l3b, l2r, l2g, l2b, l1r, l1g, l1b;
            byte d1r, d1g, d1b, d2r, d2g, d2b, d3r, d3g, d3b;
            LightenRgb(r, g, b, 0.55, out l3r, out l3g, out l3b);
            LightenRgb(r, g, b, 0.36, out l2r, out l2g, out l2b);
            LightenRgb(r, g, b, 0.18, out l1r, out l1g, out l1b);
            // Keep white taskbar icons & clock crisp even on very pale presets (cream_white / mist_gray)
            ScaleRgbForContrast(r, g, b, d1Factor, 182.0, out d1r, out d1g, out d1b);
            ScaleRgbForContrast(r, g, b, d2Factor, 168.0, out d2r, out d2g, out d2b);
            ScaleRgbForContrast(r, g, b, d3Factor, 130.0, out d3r, out d3g, out d3b);

            pal[0] = l3r; pal[1] = l3g; pal[2] = l3b; pal[3] = 0;
            pal[4] = l2r; pal[5] = l2g; pal[6] = l2b; pal[7] = 0;
            pal[8] = l1r; pal[9] = l1g; pal[10] = l1b; pal[11] = 0;
            pal[12] = r;  pal[13] = g;  pal[14] = b;  pal[15] = 0;
            pal[16] = d1r; pal[17] = d1g; pal[18] = d1b; pal[19] = 0;
            pal[20] = d2r; pal[21] = d2g; pal[22] = d2b; pal[23] = 0;
            pal[24] = d3r; pal[25] = d3g; pal[26] = d3b; pal[27] = 0;

            accentMenuAbgr = 0xFF000000u | ((uint)b << 16) | ((uint)g << 8) | r;
            startMenuAbgr = 0xFF000000u | ((uint)d1b << 16) | ((uint)d1g << 8) | d1r;
            dwmColorArgb = 0xC4000000u | ((uint)r << 16) | ((uint)g << 8) | b;
            return pal;
        }
    }
}
