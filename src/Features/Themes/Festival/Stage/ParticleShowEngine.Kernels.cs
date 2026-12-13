using System;
using System.Windows.Media;

namespace GlassDesk
{
    public sealed partial class ParticleShowEngine
    {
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
    }
}
