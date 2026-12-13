using System;

namespace GlassDesk
{
    public sealed partial class ParticleShowEngine
    {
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
    }
}
