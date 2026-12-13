using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace GlassDesk
{
    public sealed partial class ParticleShowEngine
    {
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
    }
}
