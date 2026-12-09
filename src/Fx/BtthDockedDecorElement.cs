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

        // 0.55s long-press charge & 1.0s outward flame release state
        private bool _holdActive = false;
        private double _holdElapsed = 0.0;
        private bool _releaseActive = false;
        private double _releaseElapsed = 0.0;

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

        // Cached pixel-shaded volumetric Fire Lotus & braided silk-flame border (rebuilt ONLY on size change -> < 0.3ms draw!)
        private BitmapSource _cachedLotusBmp;
        private double _bmpPadX = 60.0;
        private double _bmpPadTop = 44.0;
        private double _bmpPadBot = 24.0;
        private double _builtCrownW = -1.0;
        private double _builtCrownH = -1.0;

        private BitmapSource _cachedBorderBmp;
        private double _borderPadL = 46.0;
        private double _borderPadR = 52.0;
        private double _borderPadT = 54.0;
        private double _borderPadB = 26.0;
        private double _builtBorderW = -1.0;
        private double _builtBorderH = -1.0;
        private double _builtBorderR = -1.0;
        private bool _builtBorderDock = true;

        public double CrownWidthDip { get { return _crownW; } }
        public double CrownHeightDip { get { return _crownH; } }
        public bool IsCrownHidden { get { return _hideCrown; } }
        public double CrossfadeAlpha { get { return _crossfadeAlpha; } }
        public bool IsHoldOrReleaseActive { get { return _holdActive || _releaseActive; } }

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

            if (_cachedBorderBmp == null ||
                Math.Abs(_dockW - _builtBorderW) > 1.0 ||
                Math.Abs(_dockH - _builtBorderH) > 1.0 ||
                Math.Abs(_cornerR - _builtBorderR) > 1.0 ||
                (_isDock != _builtBorderDock))
            {
                _builtBorderW = _dockW;
                _builtBorderH = _dockH;
                _builtBorderR = _cornerR;
                _builtBorderDock = _isDock;
                _cachedBorderBmp = BtthArtisanFlamePainter.BakeBraidedSilkFlameBorder(
                    _dockW, _dockH, _cornerR, _isDock,
                    out _borderPadL, out _borderPadR, out _borderPadT, out _borderPadB);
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

        public Point GetLotusAnchorLocal()
        {
            return new Point(_ox + _dockW * 0.5, _oy);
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

            // Subtle glass downward dip during 0.55s long-press charge/release (decorator-only, never moves window!)
            double dipY = 0.0;
            double holdHeat = 0.0;
            if (_holdActive)
            {
                holdHeat = BtthPolarArt.Smooth(0.12, 0.55, _holdElapsed);
                dipY = 1.5 * holdHeat;
            }
            else if (_releaseActive)
            {
                double u = Math.Min(1.0, _releaseElapsed);
                dipY = 1.5 * Math.Exp(-7.0 * u) * Math.Cos(11.0 * u);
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
            // Refined floating golden & faint sapphire embers lazily rising above the lotus petals (matching reference elegance!)
            if (!_holdActive && !_releaseActive)
            {
                for (int i = 0; i < 22; i++)
                {
                    double a = ((t * (0.42 + 0.38 * _seedA[i]) + _seedB[i]) % 1.0);
                    double spread = (_seedC[i] - 0.5) * 2.15; // across lotus span
                    double bx = spread * (_crownW * 0.54);
                    double by = -_crownH * (0.28 + 0.62 * _seedA[i]);
                    double rise = (14.0 + 26.0 * _seedB[i]) * a * _dockScale;
                    double driftX = (5.0 + 6.0 * _seedA[i]) * Math.Sin(t * 1.65 + i * 1.7) * a;
                    double env = Math.Sin(Math.PI * a) * (1.0 - Math.Max(0.0, (a - 0.72) / 0.28)) * 0.92;
                    Point ep = new Point(bx + driftX, by - rise);

                    // Left outer embers lean electric ice-blue; center & right embers shine warm molten gold!
                    bool isBlue = (spread < -0.58 && i % 2 == 0);
                    Color ec = isBlue
                        ? Color.FromArgb(BtthPalette.ClampByte(env * 235.0), 116, 198, 255)
                        : Color.FromArgb(BtthPalette.ClampByte(env * 245.0), 255, 194, 88);
                    double rad = (0.85 + 1.15 * _seedB[i]) * (0.55 + 0.45 * (1.0 - a));
                    if (rad >= 1.35)
                    {
                        RadialGradientBrush eg = new RadialGradientBrush(
                            Color.FromArgb(BtthPalette.ClampByte(env * 125.0), ec.R, ec.G, ec.B),
                            Color.FromArgb(0, ec.R, ec.G, ec.B));
                        eg.Freeze();
                        dc.DrawEllipse(eg, null, ep, rad * 2.8, rad * 2.8);
                    }
                    dc.DrawEllipse(new SolidColorBrush(ec), null, ep, rad, rad);
                    if (rad >= 1.15)
                    {
                        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(env * 215.0), 255, 250, 232)), null, ep, rad * 0.42, rad * 0.42);
                    }
                }
            }

            // Occasional subtle petal-tip shimmer pulse
            if (kindleEnv > 0.02 && !_holdActive && !_releaseActive)
            {
                for (int k = 0; k < 6; k++)
                {
                    double u = 0.18 + 0.16 * ((_kindleTipIndex + (k % 2)) % 5);
                    int cIdx = Math.Max(0, Math.Min(ContourSamples - 1, (int)Math.Round(u * (ContourSamples - 1))));
                    Point basePt = _contourPts[cIdx];
                    double spread = (k - 2.5) * 2.2;
                    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(kindleEnv * 190.0), 255, 214, 128)), null,
                        new Point(basePt.X + spread, basePt.Y - kindleEnv * (6.0 + k * 1.4)), 1.2, 1.2);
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
                    double q = 0.66 - 0.54 * k;
                    double cy = -_crownH * 0.24;
                    for (int i = 0; i < 48; i++)
                    {
                        double ang = (i / 48.0) * Math.PI * 2.0 + _seedA[i] * 0.35;
                        double startR = 32.0 + 36.0 * _seedB[i];
                        double r = startR * (1.0 - k) + 7.0 * k;
                        double px = Math.Cos(ang) * r * 1.15;
                        double py = cy + Math.Sin(ang) * r * 0.68;
                        if (py > 2.0) py = 2.0;
                        double a = (0.35 + 0.55 * k);
                        double sz = 1.2 + 1.2 * k;
                        dc.DrawEllipse(new SolidColorBrush(BtthPalette.SampleFlameColor(q, BtthPalette.ClampByte(a * 255.0))), null, new Point(px, py), sz, sz);
                    }
                }
            }
            else if (_releaseActive)
            {
                double u = Math.Min(1.0, _releaseElapsed);
                double ease = 1.0 - Math.Pow(1.0 - u, 3.0);
                double q = 0.12 + 0.54 * ease;
                double alpha = 0.93 * (1.0 - u) * (1.0 - u);
                double cy = -_crownH * 0.24;
                for (int i = 0; i < 48; i++)
                {
                    double ang = (i / 48.0) * Math.PI * 2.0 + _seedA[i] * 0.35;
                    double r = 7.0 + (29.0 + 57.0 * _seedB[i]) * ease;
                    double px = Math.Cos(ang) * r * 1.20;
                    double py = cy + Math.Sin(ang) * r * 0.72;
                    if (py > 1.0) continue;
                    dc.DrawEllipse(new SolidColorBrush(BtthPalette.SampleFlameColor(q, BtthPalette.ClampByte(alpha * 255.0))), null, new Point(px, py), 1.6 * (1.0 - 0.4 * u), 1.6 * (1.0 - 0.4 * u));
                }
            }
        }

        private void DrawSilkFlameBorder(DrawingContext dc, double t, bool isDock)
        {
            if (_cachedBorderBmp == null) return;
            double op = Math.Max(0.45, Math.Min(1.0, _userOpacityScale));
            double breath = _reducedMotion ? 1.0 : (0.94 + 0.06 * Math.Sin(t * 2.1));

            // 1. Single ultra-fast GPU draw of the cached pixel-shaded braided silk-flame border & asymmetric wings!
            dc.PushOpacity(op * breath);
            double bmpW = _dockW + _borderPadL + _borderPadR;
            double bmpH = _dockH + _borderPadT + _borderPadB;
            dc.DrawImage(_cachedBorderBmp, new Rect(_ox - _borderPadL, _oy - _borderPadT, bmpW, bmpH));
            dc.Pop();

            if (_reducedMotion) return;

            // 2. Soft atmospheric pulsing aura on left azure wing & right molten-amber crest (zero harsh vector sticks!)
            double wUnit = (isDock ? Math.Max(0.75, Math.Min(1.30, _dockH / 76.0)) : 0.78) * 44.0;
            double lPulse = 0.24 + 0.14 * Math.Sin(t * 2.5);
            RadialGradientBrush leftAura = new RadialGradientBrush(
                Color.FromArgb(BtthPalette.ClampByte(lPulse * op * 255.0), 48, 168, 255),
                Color.FromArgb(0, 24, 98, 245));
            leftAura.Freeze();
            dc.DrawEllipse(leftAura, null, new Point(_ox + 0.14 * wUnit, _oy + _dockH * 0.28), 0.72 * wUnit, 0.56 * wUnit);

            double rPulse = 0.26 + 0.14 * Math.Cos(t * 2.3 + 0.6);
            RadialGradientBrush rightAura = new RadialGradientBrush(
                Color.FromArgb(BtthPalette.ClampByte(rPulse * op * 255.0), 255, 134, 34),
                Color.FromArgb(0, 232, 86, 16));
            rightAura.Freeze();
            dc.DrawEllipse(rightAura, null, new Point(_ox + _dockW + 0.08 * wUnit, _oy + _dockH * 0.24), 0.78 * wUnit, 0.62 * wUnit);

            // 3. Delicate flowing pinpoint ember glints gliding gently along left-blue & right-amber top ribbons
            for (int i = 0; i < 12; i++)
            {
                bool rightSide = (i % 2 == 1);
                double u = ((t * (0.20 + 0.12 * _seedA[i]) + _seedB[i]) % 1.0);
                double fade = Math.Sin(Math.PI * u);
                double px = rightSide
                    ? (_ox + _dockW - u * (_dockW * 0.42))
                    : (_ox + u * (_dockW * 0.42));
                double py = _oy - 1.2 + Math.Sin(u * 6.5 + t * 2.2 + i) * 2.2 - (1.0 - u) * 2.8;
                byte sa = BtthPalette.ClampByte(fade * 175.0 * op);
                Color c = rightSide
                    ? Color.FromArgb(sa, 255, 182, 72)
                    : Color.FromArgb(sa, 96, 196, 255);
                double sr = 0.78 + 0.72 * _seedC[i];
                dc.DrawEllipse(new SolidColorBrush(c), null, new Point(px, py), sr, sr);
            }
        }
    }
}
