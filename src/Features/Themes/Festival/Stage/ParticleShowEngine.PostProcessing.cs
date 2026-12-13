using System;
using System.Windows;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    public sealed partial class ParticleShowEngine
    {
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
    }
}
