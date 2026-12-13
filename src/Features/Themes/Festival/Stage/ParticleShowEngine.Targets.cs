using System;
using System.Windows.Shapes;

namespace GlassDesk
{
    public sealed partial class ParticleShowEngine
    {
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
    }
}
