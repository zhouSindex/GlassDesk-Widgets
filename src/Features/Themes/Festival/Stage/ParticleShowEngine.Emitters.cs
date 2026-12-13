using System;

namespace GlassDesk
{
    public sealed partial class ParticleShowEngine
    {
        // ==================== Zero-GC Generalized Burst, Firework & Meteor Pools (C2) ====================

        private void SpawnBurst(double cx, double cy, BurstSpec spec)
        {
            int count = spec.Count;
            if (_quality >= 2) count = Math.Max(12, count / 2);
            double startAng = spec.ConeDir - spec.ConeHalf;
            double spanAng = spec.ConeHalf * 2.0;

            for (int i = 0; i < count; i++)
            {
                if (_fwCount >= _fwPool.Length) break;
                double a = (spanAng >= Math.PI * 1.99)
                    ? ((i / (double)count) * Math.PI * 2.0 + (_rng.NextDouble() - 0.5) * 0.12)
                    : (startAng + _rng.NextDouble() * spanAng);
                double spd = spec.VMin + _rng.NextDouble() * (spec.VMax - spec.VMin);
                double life = spec.LifeMin + _rng.NextDouble() * (spec.LifeMax - spec.LifeMin);

                FireworkSpark s = new FireworkSpark();
                s.X = cx;
                s.Y = cy;
                s.Vx = Math.Cos(a) * spd;
                s.Vy = Math.Sin(a) * spd;
                s.Drag = spec.Drag;
                s.Gravity = spec.Gravity;
                s.R = spec.R;
                s.G = spec.G;
                s.B = spec.B;
                s.Life = life;
                s.MaxLife = Math.Max(0.1, life);
                s.Hdr0 = spec.Hdr0;
                s.IsRocket = false;
                s.IsWillow = spec.IsWillow;
                s.SizeKind = spec.SizeKind;
                _fwPool[_fwCount++] = s;
            }
        }

        private void SpawnFireworkBurst(double cx, double cy, bool goldTheme)
        {
            int[] pal = goldTheme
                ? FireworkPalettes[_rng.Next(0, 4)]
                : FireworkPalettes[_rng.Next(FireworkPalettes.Length)];
            bool willow = (_rng.NextDouble() < 0.42);
            BurstSpec spec = new BurstSpec();
            spec.Count = 86;
            spec.VMin = willow ? 130.0 : 160.0;
            spec.VMax = willow ? 220.0 : 265.0;
            spec.ConeDir = 0.0;
            spec.ConeHalf = Math.PI;
            spec.Drag = willow ? 2.1 : 1.8;
            spec.Gravity = willow ? 115.0 : 90.0;
            spec.LifeMin = 1.05;
            spec.LifeMax = 1.40;
            spec.Hdr0 = 2.6;
            spec.R = pal[0];
            spec.G = pal[1];
            spec.B = pal[2];
            spec.SizeKind = willow ? 1 : 0;
            spec.IsWillow = willow;
            SpawnBurst(cx, cy, spec);
        }

        private void SpawnFireworkRocket(bool avoidTextBand)
        {
            if (_fwCount >= _fwPool.Length - 20) return;
            double ty = _bh * (0.14 + _rng.NextDouble() * 0.28);
            if (avoidTextBand && ty >= _textTopY - 22.0 && ty <= _textBottomY + 22.0)
            {
                ty = Math.Max(_bh * 0.10, _textTopY - 32.0);
            }
            FireworkSpark r = new FireworkSpark();
            r.X = _bw * (0.12 + _rng.NextDouble() * 0.76);
            r.Y = _bh + 4.0;
            r.Vx = (_rng.NextDouble() - 0.5) * 48.0;
            r.Vy = -420.0 - _rng.NextDouble() * 140.0;
            r.Drag = 0.2;
            r.Gravity = 90.0;
            r.R = 255; r.G = 236; r.B = 152;
            r.Life = 1.25;
            r.MaxLife = 1.25;
            r.Hdr0 = 2.0;
            r.IsRocket = true;
            r.TargetY = ty;
            r.SizeKind = 2;
            _fwPool[_fwCount++] = r;
        }

        private void SpawnMeteor(bool isBolide, bool avoidTextBand)
        {
            if (_meteorCount >= _meteorPool.Length) return;
            bool leftToRight = isBolide || (_rng.NextDouble() < 0.78);
            double sx = isBolide ? (_bw * 0.04) : (leftToRight ? (_bw * (-0.04 + _rng.NextDouble() * 0.72)) : (_bw * (0.28 + _rng.NextDouble() * 0.72)));
            double sy = isBolide ? (_bh * 0.14) : (_bh * (-0.03 + _rng.NextDouble() * 0.34));
            if (avoidTextBand && !isBolide && sy >= _textTopY - 20.0 && sy <= _textBottomY + 20.0)
            {
                sy = Math.Max(8.0, _textTopY - 34.0);
            }
            double spd = isBolide ? 1280.0 : (900.0 + _rng.NextDouble() * 500.0);
            double ang = isBolide ? 0.34 : (leftToRight ? (0.36 + _rng.NextDouble() * 0.16) : (Math.PI - 0.36 - _rng.NextDouble() * 0.16));
            bool rose = (_rng.NextDouble() < 0.35);

            Meteor m = new Meteor();
            m.X = sx; m.Y = sy;
            m.Vx = Math.Cos(ang) * spd;
            m.Vy = Math.Sin(ang) * spd;
            m.R = isBolide ? 255 : (rose ? 255 : 196);
            m.G = isBolide ? 246 : (rose ? 174 : 232);
            m.B = isBolide ? 228 : 255;
            m.Life = isBolide ? 0.85 : (0.58 + _rng.NextDouble() * 0.34);
            m.MaxLife = m.Life;
            m.Hdr = isBolide ? (_reducedFlash ? 2.4 : 4.8) : 2.1;
            m.IsBolide = isBolide;
            _meteorPool[_meteorCount++] = m;
        }

        // ==================== Pooled Fireworks & Meteors ====================

        private void UpdateFireworkPool(double dt, double elapsed, double brightAll, double morphBlend, bool inScatter)
        {
            if (_kind == EasterEggShowKind.SpringDragon && !inScatter)
            {
                _fwCooldown -= dt;
                if (_fwCooldown <= 0.0)
                {
                    SpawnFireworkRocket(morphBlend > 0.1);
                    _fwCooldown = (morphBlend > 0.1) ? 1.35 : 1.05;
                }
            }

            for (int i = _fwCount - 1; i >= 0; i--)
            {
                FireworkSpark f = _fwPool[i];
                f.Life -= dt;
                if (f.Life <= 0.0)
                {
                    _fwPool[i] = _fwPool[--_fwCount];
                    continue;
                }

                double px = f.X, py = f.Y;
                f.X += f.Vx * dt;
                f.Y += f.Vy * dt;

                if (f.IsRocket)
                {
                    f.Vy += f.Gravity * dt;
                    double env = brightAll * f.Hdr0;
                    // Luminous rising comet tail (3 segments)
                    for (int s = 0; s < 3; s++)
                    {
                        double tf = s / 2.0;
                        double w = 0.45 + 0.55 * tf;
                        StampKernelHdr(px + (f.X - px) * tf, py + (f.Y - py) * tf,
                            (f.R / 255.0) * env * w, (f.G / 255.0) * env * w, (f.B / 255.0) * env * w, (s == 2) ? 2 : 0, 0, 0, 0);
                    }
                    if (f.Y <= f.TargetY || f.Vy >= -25.0)
                    {
                        double bx = f.X, by = f.Y;
                        _fwPool[i] = _fwPool[--_fwCount];
                        SpawnFireworkBurst(bx, by, (i % 2 == 0));
                        continue;
                    }
                }
                else
                {
                    f.Vy += f.Gravity * dt;
                    double fd = Math.Exp(-f.Drag * dt);
                    f.Vx *= fd; f.Vy *= fd;

                    double textAtten = 1.0;
                    if (morphBlend > 0.01)
                    {
                        int txI = (int)f.X, tyI = (int)f.Y;
                        if (txI >= 0 && txI < _bw && tyI >= 0 && tyI < _bh)
                            textAtten = 1.0 - 0.70 * (_textMask[tyI * _bw + txI] / 255.0) * morphBlend;
                    }
                    double env = Math.Min(1.0, f.Life / f.MaxLife) * f.Hdr0 * brightAll * textAtten;
                    StampKernelHdr(f.X, f.Y, (f.R / 255.0) * env, (f.G / 255.0) * env, (f.B / 255.0) * env, f.SizeKind, 0, 0, 0);
                }
                _fwPool[i] = f;
            }
        }

        private void UpdateMeteorPool(double dt, double elapsed, double brightAll, double morphBlend, bool inScatter)
        {
            if (_kind == EasterEggShowKind.StarryNightGalaxy && !inScatter)
            {
                _meteorCooldown -= dt;
                if (_meteorCooldown <= 0.0)
                {
                    SpawnMeteor(false, morphBlend > 0.1);
                    _meteorCooldown = 0.55 + _rng.NextDouble() * 0.45;
                }
            }

            int trailSegs = (_quality >= 2) ? 6 : 14;
            for (int i = _meteorCount - 1; i >= 0; i--)
            {
                Meteor m = _meteorPool[i];
                m.Life -= dt;
                if (m.Life <= 0.0)
                {
                    _meteorPool[i] = _meteorPool[--_meteorCount];
                    continue;
                }
                m.X += m.Vx * dt;
                m.Y += m.Vy * dt;

                double env = Math.Sin(Math.Min(1.0, m.Life / m.MaxLife) * Math.PI) * m.Hdr * brightAll;
                double textAtten = 1.0;
                if (morphBlend > 0.01 && !m.IsBolide)
                {
                    int txI = (int)m.X, tyI = (int)m.Y;
                    if (txI >= 0 && txI < _bw && tyI >= 0 && tyI < _bh)
                        textAtten = 1.0 - 0.70 * (_textMask[tyI * _bw + txI] / 255.0) * morphBlend;
                }
                env *= textAtten;

                double segStepDt = 0.011;
                double decay = 1.0;
                for (int s = 0; s < trailSegs; s++)
                {
                    double sx = m.X - m.Vx * (s * segStepDt);
                    double sy = m.Y - m.Vy * (s * segStepDt);
                    int sk = (s == 0) ? (m.IsBolide ? 3 : 2) : 0;
                    StampKernelHdr(sx, sy, (m.R / 255.0) * env * decay, (m.G / 255.0) * env * decay, (m.B / 255.0) * env * decay, sk, 0, 0, 0);
                    decay *= 0.82;
                }
                _meteorPool[i] = m;
            }
        }
    }
}
