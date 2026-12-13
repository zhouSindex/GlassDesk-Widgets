using System;

namespace GlassDesk
{
    public sealed partial class ParticleShowEngine
    {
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
    }
}
