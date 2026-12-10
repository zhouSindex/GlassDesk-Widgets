using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GlassDesk
{
    /// <summary>
    /// Docked Fire Lotus crown + 4-stop gradient异火 Conveyor border + 0.55s long-press charge/release
    /// rendered procedurally via WPF DrawingContext at <= 20 Hz idle (<= 100 idle particles, <= 120 peak).
    /// Anchored strictly at visible Dock top-center (ox + D/2, oy), ignoring reflection strip height.
    /// </summary>
    public sealed class BtthDockedDecorElement : FrameworkElement
    {
        public const int IdleParticleCountL0 = 100; // 48 rim + 24 inner + 16 drift + 12 edge
        public const int MaxPeakParticlesL0  = 120; // idle + kindle(8) + seam(12) or hold(48) with yield

        private double _ox, _oy, _dockW, _dockH, _cornerR;
        private double _dockScale = 1.0;
        private double _decorScale = 1.0;
        private double _headroomDip = 120.0;
        private double _userOpacityScale = 1.0;
        private bool _isDock = true;

        private double _crownW = 144.0;
        private double _crownH = 60.0;
        private double _haloPad = 6.0;
        private bool _hideCrown = false;

        private double _crossfadeAlpha = 1.0;
        private double _clockSec = 0.0;
        private double _idleAccum = 0.0;
        private bool _reducedMotion = false;

        // Periodic gentle petal-tip re-kindle (every 7..11s for 0.36s, mutually exclusive with long-press)
        private double _nextKindleSec = 8.5;
        private double _kindleStartSec = -10.0;
        private int _kindleTipIndex = 0;

        // 0.55s long-press charge & 1.0s outward flame release state (+ 0.12s smooth cancel fade)
        private bool _holdActive = false;
        private double _holdElapsed = 0.0;
        private bool _releaseActive = false;
        private double _releaseElapsed = 0.0;
        private double _holdCancelFade = 0.0;

        // 0.70s two-stage post-landing ignition state:
        // < 0.0 = awaiting Fire Lotus landing (unlit relief only); 0..0.70 = active ignition; >= 0.70 = settled full state
        private double _ignitionSec = 99.0;
        private readonly BtthReliefBorderCache _reliefCache = new BtthReliefBorderCache();

        // Pre-sampled 192-point contour table around lotus crown silhouette (rebuilt ONLY on size change)
        private const int ContourSamples = 192;
        private readonly Point[] _contourPts = new Point[ContourSamples];
        private readonly Vector[] _contourNormals = new Vector[ContourSamples];
        private readonly Vector[] _contourTangents = new Vector[ContourSamples];
        private bool _contourValid = false;

        // Fixed deterministic random table for zero per-frame allocations
        private readonly double[] _seedA = new double[64];
        private readonly double[] _seedB = new double[64];
        private readonly double[] _seedC = new double[64];

        // Cached pixel-shaded volumetric Fire Lotus base (rebuilt ONLY on size change); ALL burning flames & wings animate LIVE at 30 FPS!
        private BitmapSource _cachedLotusBmp;
        private double _bmpPadX = 60.0;
        private double _bmpPadTop = 44.0;
        private double _bmpPadBot = 24.0;
        private double _builtCrownW = -1.0;
        private double _builtCrownH = -1.0;

        public double CrownWidthDip { get { return _crownW; } }
        public double CrownHeightDip { get { return _crownH; } }
        public bool IsCrownHidden { get { return _hideCrown; } }
        public double CrossfadeAlpha { get { return _crossfadeAlpha; } }
        public bool IsHoldOrReleaseActive { get { return _holdActive || _releaseActive; } }
        public double IgnitionElapsedSec { get { return _ignitionSec; } }
        public bool IsIgnitionSettled { get { return _ignitionSec >= 0.70; } }
        public int ReliefCacheRebuildCount { get { return _reliefCache.RebuildCount; } }

        public Point GetLotusAnchorLocal()
        {
            return new Point(_ox + _dockW * 0.5, _oy);
        }

        public void SetAwaitingLanding(bool awaiting)
        {
            _ignitionSec = awaiting ? -1.0 : 99.0;
            InvalidateVisual();
        }

        public void TriggerLandingIgnition()
        {
            if (_reducedMotion)
            {
                _ignitionSec = 99.0;
            }
            else
            {
                _ignitionSec = 0.0;
                // Align lotus breathing phase cleanly at landing contact!
                _clockSec = 0.0;
            }
            InvalidateVisual();
        }

        public void SetSettledFullState()
        {
            _ignitionSec = 99.0;
            InvalidateVisual();
        }

        public BtthDockedDecorElement()
        {
            IsHitTestVisible = false;
            Random rng = new Random(2026);
            for (int i = 0; i < 64; i++)
            {
                _seedA[i] = rng.NextDouble();
                _seedB[i] = rng.NextDouble();
                _seedC[i] = rng.NextDouble();
            }
        }

        /// <summary>
        /// Pure testable adaptive Fire Lotus sizing respecting 2.4:1 side-view aspect ratio,
        /// Conveyor scale (60%-150%), user DecorScalePercent, and top-edge headroom (NEVER moves Dock!).
        /// </summary>
        public static void ComputeAdaptiveCrownSize(
            double dockWidthDip,
            double dockScale,
            double decorScale,
            double availableHeadroomDip,
            out double crownW,
            out double crownH,
            out double haloPad,
            out bool hideCrown)
        {
            double dScale = Math.Max(0.65, Math.Min(1.45, dockScale));
            double uScale = Math.Max(0.75, Math.Min(1.30, decorScale));
            double combined = dScale * (0.55 + 0.45 * uScale);

            // Generous lush crown matching reference proportions (~38-46% of dock width, 2.4:1 side-profile)
            double baseW, baseH;
            if (dockWidthDip >= 560.0)
            {
                baseW = 224.0; baseH = 92.0;
            }
            else if (dockWidthDip >= 360.0)
            {
                baseW = 168.0; baseH = 70.0;
            }
            else
            {
                baseW = 112.0; baseH = 46.0;
            }

            crownW = Math.Round(baseW * combined);
            crownH = Math.Round(baseH * combined);
            double maxAllowedW = Math.Max(78.0, dockWidthDip * 0.56);
            if (crownW > maxAllowedW)
            {
                double ratio = maxAllowedW / crownW;
                crownW = Math.Round(maxAllowedW);
                crownH = Math.Round(crownH * ratio);
            }

            haloPad = 6.0;
            hideCrown = false;

            // Step down cleanly when Conveyor is near top edge of monitor work area (keep >= 2 DIP clearance!)
            double usable = Math.Max(0.0, availableHeadroomDip - 2.0);
            if (crownH + haloPad > usable)
            {
                haloPad = Math.Max(0.0, usable - crownH);
            }
            if (crownH > usable)
            {
                // Step down to Medium (144x60 * dScale)
                double medH = Math.Round(60.0 * dScale);
                double smlH = Math.Round(40.0 * dScale);
                double cmpH = 28.0;
                if (usable >= medH)
                {
                    crownH = medH;
                    crownW = Math.Round(medH * 2.4);
                    haloPad = Math.Min(6.0, Math.Max(0.0, usable - crownH));
                }
                else if (usable >= smlH)
                {
                    crownH = smlH;
                    crownW = Math.Round(smlH * 2.4);
                    haloPad = Math.Min(4.0, Math.Max(0.0, usable - crownH));
                }
                else if (usable >= cmpH)
                {
                    crownH = Math.Floor(usable);
                    crownW = Math.Round(crownH * 2.4);
                    haloPad = 0.0;
                }
                else
                {
                    // Insufficient headroom -> gracefully hide crown, keep glowing center top rim + menu replay!
                    crownW = 0.0;
                    crownH = 0.0;
                    haloPad = 0.0;
                    hideCrown = true;
                }
            }
        }

        public void Configure(
            double ox, double oy, double dockW, double dockH, double cornerR,
            double dockScale, double decorScale, double availableHeadroomDip,
            double userOpacityScale, bool isDock, bool reducedMotion)
        {
            _ox = ox;
            _oy = oy;
            _dockW = Math.Max(80.0, dockW);
            _dockH = Math.Max(36.0, dockH);
            _cornerR = Math.Max(4.0, Math.Min(Math.Min(_dockW, _dockH) * 0.5, cornerR));
            _dockScale = dockScale;
            _decorScale = decorScale;
            _headroomDip = availableHeadroomDip;
            _userOpacityScale = Math.Max(0.25, Math.Min(1.0, userOpacityScale));
            _isDock = isDock;
            _reducedMotion = reducedMotion;

            if (_isDock)
            {
                ComputeAdaptiveCrownSize(_dockW, _dockScale, _decorScale, _headroomDip, out _crownW, out _crownH, out _haloPad, out _hideCrown);
                if (!_hideCrown && (Math.Abs(_crownW - _builtCrownW) > 0.5 || Math.Abs(_crownH - _builtCrownH) > 0.5))
                {
                    RebuildPetalGeometriesAndContour();
                }
            }
            else
            {
                _hideCrown = true;
            }
            InvalidateVisual();
        }

        public void SetCrossfadeAlpha(double alpha)
        {
            double clamped = Math.Max(0.0, Math.Min(1.0, alpha));
            if (Math.Abs(clamped - _crossfadeAlpha) > 0.004)
            {
                _crossfadeAlpha = clamped;
                InvalidateVisual();
            }
        }

        /// <summary>
        /// Hit-test strictly inside the lotus heart ellipse (.32w x .50h) per spec Section 06.
        /// Never overlaps the Conveyor icon hitzone below oy!
        /// </summary>
        public bool HitTestLotusHeart(Point localPt)
        {
            if (!_isDock || _hideCrown || _crossfadeAlpha < 0.5 || _crownW < 24.0 || _crownH < 16.0) return false;
            if (localPt.Y > _oy - 2.0) return false; // Strictly above Dock top edge -> zero icon conflict!
            double cx = _ox + _dockW * 0.5;
            double cy = _oy - _crownH * 0.48;
            double rx = Math.Max(18.0, _crownW * 0.34);
            double ry = Math.Max(14.0, _crownH * 0.52);
            double nx = (localPt.X - cx) / rx;
            double ny = (localPt.Y - cy) / ry;
            return (nx * nx + ny * ny) <= 1.0;
        }

        public void BeginHoldCharge()
        {
            _holdActive = true;
            _holdElapsed = 0.0;
            _releaseActive = false;
            _kindleStartSec = -10.0; // Mutually exclusive with re-kindle
            InvalidateVisual();
        }

        public void UpdateHoldCharge(double holdSec)
        {
            _holdActive = true;
            _holdElapsed = Math.Max(0.0, holdSec);
            InvalidateVisual();
        }

        public void TriggerHoldRelease()
        {
            _holdActive = false;
            _releaseActive = true;
            _releaseElapsed = 0.0;
            InvalidateVisual();
        }

        public void CancelHoldCharge()
        {
            if (_holdActive || _releaseActive)
            {
                if (_holdActive && _holdElapsed > 0.04) _holdCancelFade = Math.Min(1.0, _holdElapsed / 0.55);
                _holdActive = false;
                _releaseActive = false;
                _holdElapsed = 0.0;
                _releaseElapsed = 0.0;
                InvalidateVisual();
            }
        }

        public void Step(double dt)
        {
            if (dt <= 0.0 || _reducedMotion) return;
            _clockSec += dt;

            // Advance 0.70s two-stage post-landing ignition at full refresh cadence!
            if (_ignitionSec >= 0.0 && _ignitionSec < 0.70)
            {
                _ignitionSec = Math.Min(0.75, _ignitionSec + dt);
                InvalidateVisual();
                return;
            }

            if (_holdCancelFade > 0.0)
            {
                _holdCancelFade = Math.Max(0.0, _holdCancelFade - dt / 0.12);
                InvalidateVisual();
            }

            if (_releaseActive)
            {
                _releaseElapsed += dt;
                if (_releaseElapsed >= 1.0)
                {
                    _releaseActive = false;
                    _releaseElapsed = 0.0;
                    _nextKindleSec = _clockSec + 7.5;
                }
                InvalidateVisual();
                return;
            }

            if (_holdActive)
            {
                InvalidateVisual();
                return;
            }

            // Periodic subtle tip re-kindle every 7..11s (0.36s duration)
            if (_clockSec >= _nextKindleSec && _crossfadeAlpha > 0.95)
            {
                _kindleStartSec = _clockSec;
                _kindleTipIndex = (_kindleTipIndex + 1) % 5;
                _nextKindleSec = _clockSec + 7.0 + 4.0 * _seedA[_kindleTipIndex % 64];
            }

            // Smooth 30 Hz burning flame & heterofire particle simulation
            _idleAccum += dt;
            if (_idleAccum >= 0.032)
            {
                _idleAccum = 0.0;
                InvalidateVisual();
            }
        }

        private void RebuildPetalGeometriesAndContour()
        {
            _builtCrownW = _crownW;
            _builtCrownH = _crownH;
            double hw = _crownW * 0.5;
            double h = _crownH;

            // Build 192-point smooth silhouette arc table (from left outer tip over crown crest to right outer tip)
            for (int i = 0; i < ContourSamples; i++)
            {
                double u = (double)i / (ContourSamples - 1);
                double theta = Math.PI * (1.0 - u);
                double petalWave = 1.0 + 0.14 * Math.Abs(Math.Sin(theta * 5.0));
                double px = Math.Cos(theta) * hw * 0.98 * petalWave;
                double py = -Math.Sin(theta) * h * 0.94 * (0.86 + 0.14 * Math.Sin(theta));
                _contourPts[i] = new Point(px, py);
            }
            for (int i = 0; i < ContourSamples; i++)
            {
                Point pPrev = _contourPts[Math.Max(0, i - 1)];
                Point pNext = _contourPts[Math.Min(ContourSamples - 1, i + 1)];
                Vector tan = pNext - pPrev;
                if (tan.Length > 0.0001) tan.Normalize();
                else tan = new Vector(1, 0);
                _contourTangents[i] = tan;
                _contourNormals[i] = new Vector(tan.Y, -tan.X);
            }
            _contourValid = true;

            // Pre-bake volumetric pixel-shaded side-profile Fire Lotus strictly matching reference artwork!
            _cachedLotusBmp = BtthArtisanFlamePainter.BakeVolumetricFireLotus(_crownW, _crownH, out _bmpPadX, out _bmpPadTop, out _bmpPadBot);
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (_dockW < 40.0 || _dockH < 20.0) return;

            double t = _clockSec;

            // Non-dock panels (FileBox & 9-grid Launchpad): exact same pixel-shaded braided ice-blue->molten-gold silk flame border!
            if (!_isDock)
            {
                DrawSilkFlameBorder(dc, t, false);
                return;
            }

            // 1) Pixel-shaded braided Left-Ice-Blue -> Right-Molten-Gold silk-flame border + animated living wisps!
            DrawSilkFlameBorder(dc, t, true);

            // 2) Docked Fire Lotus centered strictly at (ox + D/2, oy)
            if (_crossfadeAlpha <= 0.005) return;

            double ax = _ox + _dockW * 0.5;
            double ay = _oy;

            // Subtle glass downward dip during 0.55s long-press charge/release (0.40s tactile confirm + 120ms cancel fade!)
            double dipY = 0.0;
            double holdHeat = 0.0;
            if (_holdActive)
            {
                if (_holdElapsed < 0.12)
                {
                    holdHeat = 0.0;
                    dipY = 0.0;
                }
                else if (_holdElapsed < 0.40)
                {
                    double u = (_holdElapsed - 0.12) / 0.28;
                    holdHeat = 0.55 * u;
                    dipY = 0.70 * u;
                }
                else
                {
                    // 0.40s..0.55s tactile confirmation pulse before 0.55s replay threshold!
                    double u = Math.Min(1.0, (_holdElapsed - 0.40) / 0.15);
                    holdHeat = 0.55 + 0.45 * u;
                    dipY = 0.70 + 0.80 * u;
                }
            }
            else if (_releaseActive)
            {
                double u = Math.Min(1.0, _releaseElapsed);
                dipY = 1.5 * Math.Exp(-7.0 * u) * Math.Cos(11.0 * u);
            }
            else if (_holdCancelFade > 0.005)
            {
                holdHeat = _holdCancelFade * 0.45;
                dipY = 0.70 * _holdCancelFade;
            }

            // Warm golden contact illumination shining downward from the lotus heart onto the smoked glass behind center icons
            double haloW = Math.Round(135.0 * _dockScale);
            double haloH = Math.Round(24.0 * _dockScale);
            double haloAlpha = (0.34 + 0.14 * holdHeat) * _crossfadeAlpha * _userOpacityScale;
            RadialGradientBrush contactHalo = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.12),
                GradientOrigin = new Point(0.5, 0.12),
                RadiusX = 0.5,
                RadiusY = 0.85
            };
            contactHalo.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(haloAlpha * 255.0), 255, 224, 134), 0.0));
            contactHalo.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(haloAlpha * 165.0), 255, 134, 42), 0.45));
            contactHalo.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 106, 26), 1.0));
            contactHalo.Freeze();
            dc.DrawEllipse(contactHalo, null, new Point(ax, ay + 6.0 + dipY * 0.4), haloW * 0.5, haloH * 0.72);

            if (_hideCrown || !_contourValid || _cachedLotusBmp == null)
            {
                // Keep subtle glowing molten-gold center rim accent if headroom forced hiding crown
                Pen rimCorePen = new Pen(new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte((0.76 + 0.18 * holdHeat) * _crossfadeAlpha * 255.0), 255, 206, 112)), 1.8);
                dc.DrawLine(rimCorePen, new Point(ax - Math.Min(_dockW * 0.18, 46.0), ay + 0.5), new Point(ax + Math.Min(_dockW * 0.18, 46.0), ay + 0.5));
                return;
            }

            // Gentle organic living lotus breathing (scale + subtle radiant heart pulse)
            double breathPhase = _reducedMotion ? 0.0 : (t * (2.0 * Math.PI / 3.8));
            double breathScale = _reducedMotion ? 1.0 : (1.0 + 0.018 * Math.Sin(breathPhase));

            dc.PushOpacity(_crossfadeAlpha);

            // Transform into lotus anchor space (ax, ay + dipY)
            dc.PushTransform(new TranslateTransform(ax, ay + dipY));
            if (Math.Abs(breathScale - 1.0) > 0.0005)
            {
                dc.PushTransform(new ScaleTransform(breathScale, breathScale, 0.0, 0.0));
            }

            // Re-kindle pulse check
            double kindleEnv = 0.0;
            if (!_reducedMotion && _kindleStartSec > 0.0)
            {
                double ku = (t - _kindleStartSec) / 0.36;
                if (ku >= 0.0 && ku <= 1.0) kindleEnv = Math.Sin(Math.PI * ku);
            }

            // Ultra-fast single GPU draw of cached volumetric pixel-shaded Fire Lotus!
            double bmpW = _crownW + _bmpPadX * 2.0;
            double bmpH = _crownH + _bmpPadTop + _bmpPadBot;
            dc.DrawImage(_cachedLotusBmp, new Rect(-bmpW * 0.5, -(_crownH + _bmpPadTop), bmpW, bmpH));

            // Focused subtle breathing warm-gold pinpoint shimmer right at the base core (preserves rich molten-tangerine petal contrast!)
            double corePulse = _reducedMotion ? 0.12 : (0.10 + 0.08 * Math.Sin(breathPhase - 0.35) + holdHeat * 0.56 + kindleEnv * 0.28);
            if (corePulse > 0.02)
            {
                RadialGradientBrush boostHeart = new RadialGradientBrush();
                byte ba = BtthPalette.ClampByte(Math.Min(1.0, corePulse) * 215.0);
                boostHeart.GradientStops.Add(new GradientStop(Color.FromArgb(ba, 255, 240, 186), 0.0));
                boostHeart.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(ba * 4 / 9), 255, 138, 36), 0.52));
                boostHeart.GradientStops.Add(new GradientStop(Color.FromArgb(0, 232, 82, 16), 1.0));
                boostHeart.Freeze();
                dc.DrawEllipse(boostHeart, null, new Point(0.0, -_crownH * 0.04), _crownW * 0.12, _crownH * 0.14);
            }

            // Refined live embers, gently waving upper-right flame tendril glint, and long-press charge/release
            if (!_reducedMotion)
            {
                DrawLotusParticles(dc, t, holdHeat, kindleEnv);
            }
            else if (_holdActive)
            {
                Pen l3Pen = new Pen(new SolidColorBrush(Color.FromArgb(140, 255, 215, 160)), 1.4);
                dc.DrawLine(l3Pen, new Point(-12, -_crownH * 0.18), new Point(12, -_crownH * 0.18));
            }

            if (Math.Abs(breathScale - 1.0) > 0.0005) dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        private void DrawLotusParticles(DrawingContext dc, double t, double holdHeat, double kindleEnv)
        {
            double hw = _crownW * 0.5;
            double ch = _crownH;

            // 1) LIVE 30 FPS leaping flame tongues dancing upward off EVERY Fire Lotus petal tip (Cyan-Blue left, Crimson-Red right!)
            for (int i = 0; i < 18; i++)
            {
                double h1 = _seedA[i];
                double h2 = _seedB[i];
                double life = ((t * (1.35 + 0.85 * h1) + _seedC[i]) % 1.0);
                double env = Math.Sin(Math.PI * life);
                if (env < 0.08) continue;

                double u = 0.06 + 0.88 * ((double)i / 17.0);
                int cIdx = Math.Max(0, Math.Min(ContourSamples - 1, (int)Math.Round(u * (ContourSamples - 1))));
                Point pt = _contourPts[cIdx];
                double xNorm = Math.Max(0.0, Math.Min(1.0, u));
                double sway = Math.Sin(t * (6.8 + h2 * 3.5) + i * 2.1 + life * 4.2) * (5.2 * _dockScale);
                double fLen = (11.0 + 16.0 * h1) * _dockScale * (0.45 + 0.82 * env);
                double fHalfW = (3.8 + 3.2 * h2) * _dockScale * (1.0 - life * 0.45);
                double dx = (u - 0.5) * 0.42;
                double dy = -0.95;
                double dLen = Math.Sqrt(dx * dx + dy * dy);
                BtthDynamicFlameEngine.DrawLivingFlameTongue(
                    dc,
                    pt.X, pt.Y - life * (7.5 * _dockScale),
                    dx / dLen, dy / dLen,
                    fLen, fHalfW, sway,
                    xNorm, env * 0.96);
            }

            // 2) LIVE writhing signature tall upper-right Crimson-Red/Gold S-flame plume + far-left Cyan-Blue tail!
            double swR1 = Math.Sin(t * 5.2) * (7.5 * _dockScale);
            double swR2 = Math.Cos(t * 4.4 + 1.1) * (9.5 * _dockScale);
            double swL1 = Math.Cos(t * 5.6 + 0.4) * (6.2 * _dockScale);
            DrawLiveCurvedLotusTendril(dc,
                new Point(hw * 0.46, -ch * 0.84),
                new Point(hw * 0.70 + swR1 * 0.5, -ch * 1.06),
                new Point(hw * 0.86 + swR2, -ch * 1.28),
                new Point(hw * 0.52 + swR1, -ch * 1.46),
                6.8 * _dockScale,
                Color.FromArgb(228, 255, 42, 18), Color.FromArgb(245, 255, 206, 92));
            DrawLiveCurvedLotusTendril(dc,
                new Point(-hw * 1.06, -ch * 0.24),
                new Point(-hw * 1.28, -ch * 0.34 + swL1 * 0.4),
                new Point(-hw * 1.44 + swL1 * 0.5, -ch * 0.54 + swL1 * 0.6),
                new Point(-hw * 1.62 + swL1, -ch * 0.76),
                5.8 * _dockScale,
                Color.FromArgb(220, 0, 196, 255), Color.FromArgb(245, 210, 254, 255));

            // 3) Abundant 48 glowing multi-size swirling embers & streaking sparks soaring high above the lotus!
            if (!_holdActive && !_releaseActive)
            {
                for (int i = 0; i < 48; i++)
                {
                    double h1 = _seedA[i % 64];
                    double h2 = _seedB[i % 64];
                    double h3 = _seedC[i % 64];
                    double a = ((t * (0.58 + 0.68 * h1) + h2) % 1.0);
                    double env = Math.Sin(Math.PI * a) * (1.0 - Math.Max(0.0, (a - 0.76) / 0.24));
                    if (env < 0.06) continue;

                    double uNorm = h3;
                    double spread = (uNorm - 0.5) * 2.45;
                    double bx = spread * (hw * 1.05);
                    double by = -ch * (0.18 + 0.72 * h1);
                    double rise = (22.0 + 48.0 * h2) * a * _dockScale;
                    double driftX = (8.0 + 9.0 * h1) * Math.Sin(t * 2.6 + i * 1.6 + a * 6.0) * a;
                    Point ep = new Point(bx + driftX, by - rise);

                    double pa = Math.Max(0.0, a - 0.06);
                    double pRise = (22.0 + 48.0 * h2) * pa * _dockScale;
                    double pDrift = (8.0 + 9.0 * h1) * Math.Sin(t * 2.6 + i * 1.6 + pa * 6.0) * pa;
                    Point tailPt = new Point(bx + pDrift, by - pRise);

                    Color ec = BtthDynamicFlameEngine.SampleDualFlameColor(uNorm, 0.56 + 0.36 * (1.0 - a), BtthPalette.ClampByte(env * 250.0));
                    double rad = (1.0 + 1.85 * h2) * (0.48 + 0.52 * (1.0 - a)) * Math.Min(1.25, _dockScale);

                    if (rad >= 1.45)
                    {
                        RadialGradientBrush eg = new RadialGradientBrush(
                            Color.FromArgb(BtthPalette.ClampByte(env * 145.0), ec.R, ec.G, ec.B),
                            Color.FromArgb(0, ec.R, ec.G, ec.B));
                        eg.Freeze();
                        dc.DrawEllipse(eg, null, ep, rad * 3.0, rad * 3.0);
                    }
                    if (i % 2 == 0)
                    {
                        Pen trPen = new Pen(new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(env * 180.0), ec.R, ec.G, ec.B)), Math.Max(0.8, rad * 0.8)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                        dc.DrawLine(trPen, tailPt, ep);
                    }
                    dc.DrawEllipse(new SolidColorBrush(ec), null, ep, rad, rad);
                    if (rad >= 1.3)
                    {
                        Color hotC = BtthDynamicFlameEngine.SampleDualFlameColor(uNorm, 0.96, BtthPalette.ClampByte(env * 235.0));
                        dc.DrawEllipse(new SolidColorBrush(hotC), null, ep, rad * 0.45, rad * 0.45);
                    }
                }
            }

            // 48 long-press inward suction / outward burst flame points
            if (_holdActive)
            {
                if (_holdElapsed < 0.12)
                {
                    double la = (_holdElapsed / 0.12) * 0.26;
                    Pen p = new Pen(new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(la * 255.0), 255, 220, 134)), 1.5);
                    dc.DrawLine(p, new Point(-14, -_crownH * 0.14), new Point(14, -_crownH * 0.14));
                }
                else
                {
                    double k = BtthPolarArt.Smooth(0.12, 0.55, _holdElapsed);
                    double cy = -_crownH * 0.24;
                    for (int i = 0; i < 48; i++)
                    {
                        double ang = (i / 48.0) * Math.PI * 2.0 + _seedA[i] * 0.35;
                        double startR = 32.0 + 36.0 * _seedB[i];
                        double r = startR * (1.0 - k) + 7.0 * k;
                        double px = Math.Cos(ang) * r * 1.15;
                        double py = cy + Math.Sin(ang) * r * 0.68;
                        if (py > 2.0) py = 2.0;
                        double a = (0.45 + 0.55 * k);
                        double sz = 1.3 + 1.3 * k;
                        Color c = BtthDynamicFlameEngine.SampleDualFlameColor((Math.Cos(ang) + 1.0) * 0.5, 0.6 + 0.35 * k, BtthPalette.ClampByte(a * 255.0));
                        dc.DrawEllipse(new SolidColorBrush(c), null, new Point(px, py), sz, sz);
                    }
                }
            }
            else if (_releaseActive)
            {
                double u = Math.Min(1.0, _releaseElapsed);
                double ease = 1.0 - Math.Pow(1.0 - u, 3.0);
                double alpha = 0.95 * (1.0 - u) * (1.0 - u);
                double cy = -_crownH * 0.24;
                for (int i = 0; i < 48; i++)
                {
                    double ang = (i / 48.0) * Math.PI * 2.0 + _seedA[i] * 0.35;
                    double r = 7.0 + (29.0 + 57.0 * _seedB[i]) * ease;
                    double px = Math.Cos(ang) * r * 1.20;
                    double py = cy + Math.Sin(ang) * r * 0.72;
                    if (py > 1.0) continue;
                    Color c = BtthDynamicFlameEngine.SampleDualFlameColor((Math.Cos(ang) + 1.0) * 0.5, 0.85 - 0.35 * ease, BtthPalette.ClampByte(alpha * 255.0));
                    dc.DrawEllipse(new SolidColorBrush(c), null, new Point(px, py), 1.8 * (1.0 - 0.4 * u), 1.8 * (1.0 - 0.4 * u));
                }
            }
        }

        private static void DrawLiveCurvedLotusTendril(DrawingContext dc, Point p0, Point p1, Point p2, Point p3, double baseW, Color bodyCol, Color coreCol)
        {
            const int steps = 14;
            Point[] lPts = new Point[steps + 1];
            Point[] rPts = new Point[steps + 1];
            Point[] cPts = new Point[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                double u = (double)i / steps;
                double mt = 1.0 - u;
                double mt2 = mt * mt, u2 = u * u;
                double px = mt2 * mt * p0.X + 3.0 * mt2 * u * p1.X + 3.0 * mt * u2 * p2.X + u2 * u * p3.X;
                double py = mt2 * mt * p0.Y + 3.0 * mt2 * u * p1.Y + 3.0 * mt * u2 * p2.Y + u2 * u * p3.Y;
                double tx = 3.0 * mt2 * (p1.X - p0.X) + 6.0 * mt * u * (p2.X - p1.X) + 3.0 * u2 * (p3.X - p2.X);
                double ty = 3.0 * mt2 * (p1.Y - p0.Y) + 6.0 * mt * u * (p2.Y - p1.Y) + 3.0 * u2 * (p3.Y - p2.Y);
                double len = Math.Sqrt(tx * tx + ty * ty);
                double nx = (len > 1e-4) ? (-ty / len) : 0.0;
                double ny = (len > 1e-4) ? (tx / len) : -1.0;
                double hw = baseW * 0.5 * Math.Pow(1.0 - u, 0.78);
                cPts[i] = new Point(px, py);
                lPts[i] = new Point(px + nx * hw, py + ny * hw);
                rPts[i] = new Point(px - nx * hw, py - ny * hw);
            }
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                ctx.BeginFigure(lPts[0], true, true);
                for (int i = 1; i <= steps; i++) ctx.LineTo(lPts[i], true, false);
                for (int i = steps; i >= 0; i--) ctx.LineTo(rPts[i], true, false);
            }
            sg.Freeze();
            LinearGradientBrush br = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = p0, EndPoint = p3 };
            br.GradientStops.Add(new GradientStop(bodyCol, 0.0));
            br.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(bodyCol.A * 2 / 3), bodyCol.R, bodyCol.G, bodyCol.B), 0.55));
            br.GradientStops.Add(new GradientStop(Color.FromArgb(0, bodyCol.R, bodyCol.G, bodyCol.B), 1.0));
            br.Freeze();
            dc.DrawGeometry(br, new Pen(new SolidColorBrush(Color.FromArgb((byte)(bodyCol.A / 3), bodyCol.R, bodyCol.G, bodyCol.B)), baseW * 0.65), sg);

            StreamGeometry spine = new StreamGeometry();
            using (StreamGeometryContext ctx = spine.Open())
            {
                ctx.BeginFigure(cPts[0], false, false);
                for (int i = 1; i <= steps; i++) ctx.LineTo(cPts[i], true, false);
            }
            spine.Freeze();
            LinearGradientBrush sbr = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = p0, EndPoint = p3 };
            sbr.GradientStops.Add(new GradientStop(coreCol, 0.0));
            sbr.GradientStops.Add(new GradientStop(Color.FromArgb(0, coreCol.R, coreCol.G, coreCol.B), 1.0));
            sbr.Freeze();
            dc.DrawGeometry(null, new Pen(sbr, Math.Max(1.0, baseW * 0.25)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, spine);
        }

        private void DrawSilkFlameBorder(DrawingContext dc, double t, bool isDock)
        {
            double clearHalfW = (isDock && !_hideCrown) ? (_crownW * 0.34) : 0.0;
            BtthDynamicFlameEngine.DrawLiveDualFlameBorder(
                dc,
                _ox + 0.5, _oy + 0.5, _dockW - 1.0, _dockH - 1.0, _cornerR,
                t,
                _userOpacityScale,
                isDock,
                _reducedMotion,
                clearHalfW,
                isDock ? _dockScale : 1.0,
                isDock ? _ignitionSec : 99.0,
                isDock ? _reliefCache : null);
        }
    }
}
