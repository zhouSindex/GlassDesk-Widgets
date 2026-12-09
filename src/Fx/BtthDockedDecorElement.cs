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

        // Cached high-detail painterly side-profile Fire Lotus bitmap (rebuilt ONLY on size change -> 0.03ms idle draw!)
        private BitmapSource _cachedLotusBmp;
        private double _bmpPadX = 34.0;
        private double _bmpPadTop = 26.0;
        private double _bmpPadBot = 14.0;
        private double _builtCrownW = -1.0;
        private double _builtCrownH = -1.0;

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

            // Base 3 tiers per spec Section 04: Large 192x80, Medium 144x60, Small 96x40
            double baseW, baseH;
            if (dockWidthDip >= 660.0 && decorScale >= 1.15)
            {
                baseW = 192.0; baseH = 80.0;
            }
            else if (dockWidthDip >= 360.0)
            {
                baseW = 144.0; baseH = 60.0;
            }
            else
            {
                baseW = 96.0; baseH = 40.0;
            }

            crownW = Math.Round(baseW * combined);
            crownH = Math.Round(baseH * combined);
            // Keep lotus cleanly narrower than dock top width so side corners remain balanced
            double maxAllowedW = Math.Max(72.0, dockWidthDip * 0.56);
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

            // Idle simulation runs strictly at <= 20 Hz (50ms interval) -> <= 0.2% CPU!
            _idleAccum += dt;
            if (_idleAccum >= 0.05)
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

            // Pre-bake painterly translucent flame-tipped side-profile Fire Lotus (2x supersampled!)
            _bmpPadX = Math.Round(_crownW * 0.28);
            _bmpPadTop = Math.Round(_crownH * 0.40);
            _bmpPadBot = Math.Round(_crownH * 0.24);
            _cachedLotusBmp = BakePainterlySideLotus(_crownW, _crownH, _bmpPadX, _bmpPadTop, _bmpPadBot);
        }

        private static BitmapSource BakePainterlySideLotus(double cw, double ch, double padX, double padTop, double padBot)
        {
            double totalW = cw + padX * 2.0;
            double totalH = ch + padTop + padBot;
            int pxW = Math.Max(64, (int)Math.Ceiling(totalW * 2.0));
            int pxH = Math.Max(40, (int)Math.Ceiling(totalH * 2.0));
            double ax = totalW * 0.5;
            double ay = ch + padTop;
            double hw = cw * 0.5;

            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                // 1) Wide layered atmospheric fire aura (indigo-blue outer wings + warm coral-amber heart)
                RadialGradientBrush auraBlue = new RadialGradientBrush
                {
                    Center = new Point(0.5, 0.58), GradientOrigin = new Point(0.5, 0.65), RadiusX = 0.52, RadiusY = 0.54
                };
                auraBlue.GradientStops.Add(new GradientStop(Color.FromArgb(135, 255, 134, 62), 0.0));
                auraBlue.GradientStops.Add(new GradientStop(Color.FromArgb(95, 148, 132, 255), 0.45));
                auraBlue.GradientStops.Add(new GradientStop(Color.FromArgb(45, 78, 145, 255), 0.72));
                auraBlue.GradientStops.Add(new GradientStop(Color.FromArgb(0, 48, 86, 220), 1.0));
                dc.DrawEllipse(auraBlue, null, new Point(ax, ay - ch * 0.42), hw * 1.24, ch * 0.78);

                dc.PushTransform(new TranslateTransform(ax, ay));

                // 2) Sweeping outer electric cyan-blue & violet flame-tipped petals (7 wide graceful S-curved petals!)
                double[] outerAng   = new double[] { -1.32, -1.04, -0.68, 0.0, 0.68, 1.04, 1.32 };
                double[] outerLen   = new double[] {  1.06,  1.02,  0.96, 1.06, 0.96, 1.02, 1.06 };
                double[] outerWid   = new double[] {  0.24,  0.27,  0.30, 0.34, 0.30, 0.27, 0.24 };
                double[] outerCurl  = new double[] { -0.42, -0.32, -0.18, 0.04, 0.18, 0.32, 0.42 };
                for (int i = 0; i < outerAng.Length; i++)
                {
                    DrawPainterlyFlamePetal(dc, hw, ch, outerAng[i], outerLen[i], outerWid[i], outerCurl[i], 0);
                }

                // 3) Middle rose-violet -> blazing orange translucent cupped petals (6 petals)
                double[] midAng  = new double[] { -1.10, -0.74, -0.32, 0.32, 0.74, 1.10 };
                double[] midLen  = new double[] {  0.84,  0.86,  0.90, 0.90, 0.86, 0.84 };
                double[] midWid  = new double[] {  0.23,  0.27,  0.29, 0.29, 0.27, 0.23 };
                double[] midCurl = new double[] { -0.22, -0.14, -0.06, 0.06, 0.14, 0.22 };
                for (int i = 0; i < midAng.Length; i++)
                {
                    DrawPainterlyFlamePetal(dc, hw, ch, midAng[i], midLen[i], midWid[i], midCurl[i], 1);
                }

                // 4) Inner glowing golden-peach & white-hot cupped heart petals (7 petals)
                double[] inAng  = new double[] { -0.82, -0.54, -0.26, 0.0, 0.26, 0.54, 0.82 };
                double[] inLen  = new double[] {  0.56,  0.64,  0.72, 0.78, 0.72, 0.64, 0.56 };
                double[] inWid  = new double[] {  0.19,  0.22,  0.24, 0.26, 0.24, 0.22, 0.19 };
                double[] inCurl = new double[] { -0.08, -0.05, -0.02, 0.0,  0.02, 0.05, 0.08 };
                for (int i = 0; i < inAng.Length; i++)
                {
                    DrawPainterlyFlamePetal(dc, hw, ch, inAng[i], inLen[i], inWid[i], inCurl[i], 2);
                }

                // 5) Delicate blazing flame wisps curling up off the lotus peak & side tips
                Pen wispGold = new Pen(new SolidColorBrush(Color.FromArgb(195, 255, 212, 120)), 1.15) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                Pen wispCyan = new Pen(new SolidColorBrush(Color.FromArgb(175, 108, 218, 255)), 1.05) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                StreamGeometry wisps = new StreamGeometry();
                using (StreamGeometryContext ctx = wisps.Open())
                {
                    // Apex dancing flame lick
                    ctx.BeginFigure(new Point(0, -ch * 0.96), false, false);
                    ctx.BezierTo(new Point(-hw * 0.06, -ch * 1.14), new Point(hw * 0.08, -ch * 1.24), new Point(hw * 0.03, -ch * 1.34), true, false);
                    // Left & right golden shoulder wisps
                    ctx.BeginFigure(new Point(-hw * 0.64, -ch * 0.68), false, false);
                    ctx.QuadraticBezierTo(new Point(-hw * 0.84, -ch * 0.82), new Point(-hw * 0.96, -ch * 0.90), true, false);
                    ctx.BeginFigure(new Point(hw * 0.64, -ch * 0.68), false, false);
                    ctx.QuadraticBezierTo(new Point(hw * 0.84, -ch * 0.82), new Point(hw * 0.96, -ch * 0.90), true, false);
                }
                wisps.Freeze();
                dc.DrawGeometry(null, wispGold, wisps);

                StreamGeometry cyanWisps = new StreamGeometry();
                using (StreamGeometryContext ctx = cyanWisps.Open())
                {
                    ctx.BeginFigure(new Point(-hw * 0.92, -ch * 0.34), false, false);
                    ctx.BezierTo(new Point(-hw * 1.10, -ch * 0.46), new Point(-hw * 1.14, -ch * 0.62), new Point(-hw * 1.20, -ch * 0.68), true, false);
                    ctx.BeginFigure(new Point(hw * 0.92, -ch * 0.34), false, false);
                    ctx.BezierTo(new Point(hw * 1.10, -ch * 0.46), new Point(hw * 1.14, -ch * 0.62), new Point(hw * 1.20, -ch * 0.68), true, false);
                }
                cyanWisps.Freeze();
                dc.DrawGeometry(null, wispCyan, cyanWisps);

                // 6) Incandescent lotus heart + soft golden base flare along Dock rim (<= 8% core area!)
                RadialGradientBrush baseFlare = new RadialGradientBrush();
                baseFlare.GradientStops.Add(new GradientStop(Color.FromArgb(245, 255, 248, 224), 0.0));
                baseFlare.GradientStops.Add(new GradientStop(Color.FromArgb(185, 255, 198, 96), 0.42));
                baseFlare.GradientStops.Add(new GradientStop(Color.FromArgb(80, 255, 122, 58), 0.72));
                baseFlare.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 116, 53), 1.0));
                dc.DrawEllipse(baseFlare, null, new Point(0.0, -ch * 0.16), hw * 0.34, ch * 0.28);

                RadialGradientBrush rimSpread = new RadialGradientBrush();
                rimSpread.GradientStops.Add(new GradientStop(Color.FromArgb(220, 255, 232, 165), 0.0));
                rimSpread.GradientStops.Add(new GradientStop(Color.FromArgb(110, 255, 152, 72), 0.55));
                rimSpread.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 120, 52), 1.0));
                dc.DrawEllipse(rimSpread, null, new Point(0.0, 0.5), hw * 0.85, ch * 0.11);

                dc.Pop();
            }

            RenderTargetBitmap rtb = new RenderTargetBitmap(pxW, pxH, 192, 192, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        private static void DrawPainterlyFlamePetal(DrawingContext dc, double hw, double h, double tiltAng, double lenScale, double widthScale, double curlOut, int layer)
        {
            double dirX = Math.Sin(tiltAng);
            double dirY = -Math.Cos(tiltAng);
            // Wide sweeping side-profile lotus tip with graceful S-curve flame curl!
            double tipX = dirX * hw * lenScale * 1.06 + curlOut * hw * 0.34;
            double tipY = dirY * h * lenScale * 0.96 - Math.Abs(curlOut) * h * 0.22;

            double sideX = -dirY;
            double sideY = dirX;
            double halfSpan = hw * widthScale * 0.68;

            Point baseL = new Point(sideX * halfSpan * 0.28, 1.0);
            Point baseR = new Point(-sideX * halfSpan * 0.28, 1.0);
            Point bellyL = new Point(tipX * 0.38 + sideX * halfSpan * 1.08, tipY * 0.44 + sideY * halfSpan * 0.28);
            Point bellyR = new Point(tipX * 0.38 - sideX * halfSpan * 1.08, tipY * 0.44 - sideY * halfSpan * 0.28);
            Point neckL = new Point(tipX * 0.78 + sideX * halfSpan * 0.36 - curlOut * hw * 0.08, tipY * 0.82 + sideY * halfSpan * 0.14);
            Point neckR = new Point(tipX * 0.78 - sideX * halfSpan * 0.36 - curlOut * hw * 0.08, tipY * 0.82 - sideY * halfSpan * 0.14);
            Point tip = new Point(tipX, tipY);

            StreamGeometry petal = new StreamGeometry();
            using (StreamGeometryContext ctx = petal.Open())
            {
                ctx.BeginFigure(baseL, true, true);
                ctx.BezierTo(bellyL, neckL, tip, true, false);
                ctx.BezierTo(neckR, bellyR, baseR, true, false);
            }
            petal.Freeze();

            // Layer-tuned luminous translucent flame gradients (matching 03-Preview.png electric cyan/violet/amber/white-gold!)
            LinearGradientBrush fill = new LinearGradientBrush { StartPoint = new Point(0.5, 1.0), EndPoint = new Point(0.5, 0.0) };
            Color rimCol, glowRimCol, veinCol;
            if (layer == 0)
            {
                // Outer petals: deep violet base -> magenta rose mid -> electric cyan-blue flame tips!
                fill.GradientStops.Add(new GradientStop(Color.FromArgb(185, 42, 32, 78), 0.0));
                fill.GradientStops.Add(new GradientStop(Color.FromArgb(165, 134, 82, 198), 0.46));
                fill.GradientStops.Add(new GradientStop(Color.FromArgb(180, 96, 152, 255), 0.78));
                fill.GradientStops.Add(new GradientStop(Color.FromArgb(200, 108, 224, 255), 1.0));
                rimCol = Color.FromArgb(225, 128, 226, 255);
                glowRimCol = Color.FromArgb(85, 104, 172, 255);
                veinCol = Color.FromArgb(115, 195, 226, 255);
            }
            else if (layer == 1)
            {
                // Middle petals: warm violet-crimson base -> fiery tangerine -> luminous rose-gold & violet tips!
                fill.GradientStops.Add(new GradientStop(Color.FromArgb(205, 148, 56, 84), 0.0));
                fill.GradientStops.Add(new GradientStop(Color.FromArgb(195, 244, 118, 68), 0.45));
                fill.GradientStops.Add(new GradientStop(Color.FromArgb(190, 232, 138, 168), 0.78));
                fill.GradientStops.Add(new GradientStop(Color.FromArgb(195, 156, 166, 255), 1.0));
                rimCol = Color.FromArgb(230, 255, 206, 142);
                glowRimCol = Color.FromArgb(95, 255, 136, 74);
                veinCol = Color.FromArgb(135, 255, 220, 158);
            }
            else
            {
                // Inner heart petals: incandescent ivory-gold core -> honey amber -> translucent warm orange edge!
                fill.GradientStops.Add(new GradientStop(Color.FromArgb(245, 255, 248, 218), 0.0));
                fill.GradientStops.Add(new GradientStop(Color.FromArgb(235, 255, 206, 108), 0.48));
                fill.GradientStops.Add(new GradientStop(Color.FromArgb(210, 255, 138, 68), 0.84));
                fill.GradientStops.Add(new GradientStop(Color.FromArgb(185, 255, 188, 134), 1.0));
                rimCol = Color.FromArgb(245, 255, 244, 198);
                glowRimCol = Color.FromArgb(115, 255, 194, 96);
                veinCol = Color.FromArgb(170, 255, 250, 224);
            }

            // Soft outer halo stroke + translucent gradient body + crisp luminous edge rim
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(glowRimCol), 3.2) { LineJoin = PenLineJoin.Round }, petal);
            dc.DrawGeometry(fill, new Pen(new SolidColorBrush(rimCol), 0.95) { LineJoin = PenLineJoin.Round }, petal);

            // Delicate glowing central & side translucent veins inside each petal!
            StreamGeometry veins = new StreamGeometry();
            using (StreamGeometryContext ctx = veins.Open())
            {
                ctx.BeginFigure(new Point(0, 0), false, false);
                ctx.QuadraticBezierTo(new Point(tipX * 0.45, tipY * 0.48), new Point(tipX * 0.88, tipY * 0.88), true, false);
                ctx.BeginFigure(new Point(sideX * halfSpan * 0.14, 0), false, false);
                ctx.QuadraticBezierTo(new Point(tipX * 0.36 + sideX * halfSpan * 0.46, tipY * 0.42), new Point(tipX * 0.72 + sideX * halfSpan * 0.20, tipY * 0.72), true, false);
                ctx.BeginFigure(new Point(-sideX * halfSpan * 0.14, 0), false, false);
                ctx.QuadraticBezierTo(new Point(tipX * 0.36 - sideX * halfSpan * 0.46, tipY * 0.42), new Point(tipX * 0.72 - sideX * halfSpan * 0.20, tipY * 0.72), true, false);
            }
            veins.Freeze();
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(veinCol), 0.75) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, veins);
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (!_isDock || _dockW < 40.0 || _dockH < 20.0) return;

            double t = _clockSec;

            // 1) 4-stop gradient异火 border along visible Conveyor rounded rect (subtle, never overpowers icons!)
            DrawGradientFlameBorder(dc, t);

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

            // Under-lotus warm contact light illuminating top edge of Conveyor glass (78x13 DIP * scale, A <= 0.24)
            double haloW = Math.Round(78.0 * _dockScale);
            double haloH = Math.Round(13.0 * _dockScale);
            double haloAlpha = (0.22 + 0.10 * holdHeat) * _crossfadeAlpha * _userOpacityScale;
            RadialGradientBrush contactHalo = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.15),
                GradientOrigin = new Point(0.5, 0.15),
                RadiusX = 0.5,
                RadiusY = 0.85
            };
            contactHalo.GradientStops.Add(new GradientStop(BtthPalette.SampleFlameColor(0.06, BtthPalette.ClampByte(haloAlpha * 255.0)), 0.0));
            contactHalo.GradientStops.Add(new GradientStop(BtthPalette.SampleFlameColor(0.32, BtthPalette.ClampByte(haloAlpha * 165.0)), 0.45));
            contactHalo.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 116, 53), 1.0));
            dc.DrawEllipse(contactHalo, null, new Point(ax, ay + 3.0 + dipY * 0.4), haloW * 0.5, haloH * 0.65);

            // Center top glowing rim accent (always retained even if headroom forces hideCrown!)
            Pen rimCorePen = new Pen(new SolidColorBrush(BtthPalette.SampleFlameColor(0.14, BtthPalette.ClampByte((0.68 + 0.20 * holdHeat) * _crossfadeAlpha * 255.0))), 1.6);
            dc.DrawLine(rimCorePen, new Point(ax - Math.Min(_dockW * 0.18, 42.0), ay + 0.5), new Point(ax + Math.Min(_dockW * 0.18, 42.0), ay + 0.5));

            if (_hideCrown || !_contourValid || _cachedLotusBmp == null) return;

            // Organic breathing: scale leads brightness slightly (spec Section 04)
            double breathPhase = _reducedMotion ? 0.0 : (t * (2.0 * Math.PI / 3.6));
            double breathScale = _reducedMotion ? 1.0 : (1.0 + 0.026 * Math.Sin(breathPhase));
            double breathBright = _reducedMotion ? 0.72 : (0.72 + 0.06 * Math.Sin(breathPhase - 0.42));

            dc.PushOpacity(_crossfadeAlpha);

            // Dual 56-degree delicate sigil base arcs hugging (ax, ay)
            DrawSigilBaseArcs(dc, ax, ay + dipY, _crownW * 0.36, breathBright);

            // Transform into lotus anchor space (ax, ay + dipY) with gentle breathScale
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

            // Single ultra-fast GPU draw of cached 2x-supersampled painterly Fire Lotus!
            double bmpW = _crownW + _bmpPadX * 2.0;
            double bmpH = _crownH + _bmpPadTop + _bmpPadBot;
            dc.DrawImage(_cachedLotusBmp, new Rect(-bmpW * 0.5, -(_crownH + _bmpPadTop), bmpW, bmpH));

            // Extra live golden pulse on core during 0.55s hold charge or re-kindle
            if (holdHeat > 0.01 || kindleEnv > 0.01)
            {
                RadialGradientBrush boostHeart = new RadialGradientBrush();
                byte ba = BtthPalette.ClampByte(Math.Min(1.0, holdHeat * 0.65 + kindleEnv * 0.35) * 255.0);
                boostHeart.GradientStops.Add(new GradientStop(Color.FromArgb(ba, 255, 248, 224), 0.0));
                boostHeart.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(ba / 2), 255, 198, 92), 0.55));
                boostHeart.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 116, 53), 1.0));
                dc.DrawEllipse(boostHeart, null, new Point(0.0, -_crownH * 0.18), _crownW * 0.18, _crownH * 0.26);
            }

            // Dynamic contour rim particles, inner flames, drifting embers, and long-press charge/release
            if (!_reducedMotion)
            {
                DrawLotusParticles(dc, t, holdHeat, kindleEnv);
            }
            else if (_holdActive)
            {
                // L3 subtle static golden core feedback line only
                Pen l3Pen = new Pen(new SolidColorBrush(Color.FromArgb(140, 255, 215, 160)), 1.4);
                dc.DrawLine(l3Pen, new Point(-12, -_crownH * 0.18), new Point(12, -_crownH * 0.18));
            }

            if (Math.Abs(breathScale - 1.0) > 0.0005) dc.Pop();
            dc.Pop();
            dc.Pop();
        }

        private void DrawSigilBaseArcs(DrawingContext dc, double ax, double ay, double r, double bright)
        {
            byte a = BtthPalette.ClampByte(bright * 0.72 * 255.0);
            Pen goldPen = new Pen(new SolidColorBrush(Color.FromArgb(a, 255, 215, 160)), 1.15);
            Pen bluePen = new Pen(new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(a * 0.65), 153, 167, 255)), 0.9);
            // Left and right delicate 56-degree ground flare arcs
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                ctx.BeginFigure(new Point(ax - r * 1.12, ay + 1.0), false, false);
                ctx.QuadraticBezierTo(new Point(ax - r * 0.56, ay - 4.2), new Point(ax - r * 0.16, ay + 0.2), true, false);
                ctx.BeginFigure(new Point(ax + r * 0.16, ay + 0.2), false, false);
                ctx.QuadraticBezierTo(new Point(ax + r * 0.56, ay - 4.2), new Point(ax + r * 1.12, ay + 1.0), true, false);
            }
            sg.Freeze();
            dc.DrawGeometry(null, goldPen, sg);
            dc.DrawEllipse(null, bluePen, new Point(ax, ay + 1.0), r * 0.68, 3.2);
        }

        private void DrawLotusParticles(DrawingContext dc, double t, double holdHeat, double kindleEnv)
        {
            // 1) 48 counter-flowing rim flame curls (left half curls up-right, right half curls up-left -> never a carousel!)
            for (int i = 0; i < 48; i++)
            {
                double baseU = (double)i / 48.0;
                double dir = (baseU < 0.5) ? 1.0 : -1.0; // Both halves flow upward toward crown apex!
                double speed = (0.045 + 0.045 * _seedA[i]) * dir;
                double life = ((t * (0.48 + 0.22 * _seedB[i]) + _seedC[i]) % 1.0);
                double u = baseU + speed * life;
                if (u < 0.02) u = 0.02;
                if (u > 0.98) u = 0.98;

                int cIdx = Math.Max(0, Math.Min(ContourSamples - 1, (int)Math.Round(u * (ContourSamples - 1))));
                Point pt = _contourPts[cIdx];
                Vector norm = _contourNormals[cIdx];
                Vector tan = _contourTangents[cIdx];
                double phi = u * Math.PI * 2.0;
                double nOff = 1.4 * Math.Sin(5.0 * phi + 3.2 * t) + 0.7 * Math.Sin(11.0 * phi - 4.1 * t);
                double tOff = 0.8 * Math.Cos(3.0 * phi + 2.4 * t);
                Point drawPt = new Point(pt.X + norm.X * nOff + tan.X * tOff, pt.Y + norm.Y * nOff + tan.Y * tOff);

                double q = Math.Max(0.04, Math.Min(0.84, 0.14 + 0.62 * Math.Abs(u - 0.5) * 2.0 + 0.06 * Math.Sin(0.7 * t + phi) - 0.18 * holdHeat + 0.08));
                double env = Math.Sin(Math.PI * life) * 0.64;
                double rad = 1.0 + 0.7 * _seedB[i];
                dc.DrawEllipse(new SolidColorBrush(BtthPalette.SampleFlameColor(q, BtthPalette.ClampByte(env * 255.0))), null, drawPt, rad, rad);
            }

            // 2) Inner edge flames (24 idle; yields half to 12 during long-press!)
            int innerCount = (_holdActive || _releaseActive) ? 12 : 24;
            for (int i = 0; i < innerCount; i++)
            {
                double u = 0.12 + 0.76 * ((double)i / Math.Max(1, innerCount - 1));
                int cIdx = Math.Max(0, Math.Min(ContourSamples - 1, (int)Math.Round(u * (ContourSamples - 1))));
                Point pt = _contourPts[cIdx];
                Vector norm = _contourNormals[cIdx];
                double a = ((t * (1.4 + 0.7 * _seedA[i]) + _seedC[i]) % 1.0);
                Point drawPt = new Point(pt.X - norm.X * (1.5 + 1.5 * _seedB[i]), pt.Y - norm.Y * 1.5 - (2.0 + 3.5 * a));
                double env = Math.Sin(Math.PI * a) * Math.Sin(Math.PI * a) * 0.66;
                double q = Math.Max(0.02, (0.14 + 0.52 * Math.Abs(u - 0.5) * 2.0) * 0.65 - 0.12 * holdHeat);
                double rad = 1.1 + 0.8 * _seedA[i];
                dc.DrawEllipse(new SolidColorBrush(BtthPalette.SampleFlameColor(q, BtthPalette.ClampByte(env * 255.0))), null, drawPt, rad, rad);
            }

            // 3) 16 rising drifting embers (yielded completely during long-press!)
            if (!_holdActive && !_releaseActive)
            {
                for (int i = 0; i < 16; i++)
                {
                    double a = ((t * (1.1 + 0.6 * _seedA[i]) + _seedB[i]) % 1.0);
                    double u = 0.15 + 0.70 * _seedC[i];
                    int cIdx = Math.Max(0, Math.Min(ContourSamples - 1, (int)Math.Round(u * (ContourSamples - 1))));
                    Point basePt = _contourPts[cIdx];
                    double rise = (7.0 + 9.0 * _seedA[i]) * a;
                    double driftX = 5.0 * Math.Sin(t * 2.1 + i * 1.3) * a;
                    double env = Math.Sin(Math.PI * a) * (1.0 - Math.Max(0.0, (a - 0.72) / 0.28)) * 0.58;
                    double q = 0.36 + 0.48 * a;
                    dc.DrawEllipse(new SolidColorBrush(BtthPalette.SampleFlameColor(q, BtthPalette.ClampByte(env * 255.0))), null,
                        new Point(basePt.X + driftX, basePt.Y - rise), 1.0, 1.0);
                }
            }

            // 4) Occasional 8 re-kindle tip sparks
            if (kindleEnv > 0.02 && !_holdActive && !_releaseActive)
            {
                for (int k = 0; k < 8; k++)
                {
                    double u = 0.18 + 0.16 * ((_kindleTipIndex + (k % 2)) % 5);
                    int cIdx = Math.Max(0, Math.Min(ContourSamples - 1, (int)Math.Round(u * (ContourSamples - 1))));
                    Point basePt = _contourPts[cIdx];
                    double spread = (k - 3.5) * 2.2;
                    dc.DrawEllipse(new SolidColorBrush(BtthPalette.SampleFlameColor(0.14 + 0.36 * (k / 8.0), BtthPalette.ClampByte(kindleEnv * 190.0))), null,
                        new Point(basePt.X + spread, basePt.Y - kindleEnv * (6.0 + k * 1.4)), 1.3, 1.3);
                }
            }

            // 5) 48 long-press inward suction / outward burst flame points (Section 06!)
            if (_holdActive)
            {
                if (_holdElapsed < 0.12)
                {
                    // 0..0.12s: delicate golden core ignition line
                    double la = (_holdElapsed / 0.12) * 0.22;
                    Pen p = new Pen(new SolidColorBrush(BtthPalette.SampleFlameColor(0.10, BtthPalette.ClampByte(la * 255.0))), 1.5);
                    dc.DrawLine(p, new Point(-14, -_crownH * 0.18), new Point(14, -_crownH * 0.18));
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
                        if (py > 2.0) py = 2.0; // Never intrude down into icon row!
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
                    if (py > 1.0) continue; // Soft-clip above Conveyor icon hitzone!
                    dc.DrawEllipse(new SolidColorBrush(BtthPalette.SampleFlameColor(q, BtthPalette.ClampByte(alpha * 255.0))), null, new Point(px, py), 1.6 * (1.0 - 0.4 * u), 1.6 * (1.0 - 0.4 * u));
                }
            }
        }

        private void DrawGradientFlameBorder(DrawingContext dc, double t)
        {
            double shift = _reducedMotion ? 0.0 : (0.022 * Math.Sin(0.8 * t));

            // 4-stop horizontal luminous gradient (#64D9E4 cyan-left -> #ADA6F7 mist-violet -> #F6D29A pale-gold -> #F89E84 coral-right)
            LinearGradientBrush haloBrush = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            haloBrush.GradientStops.Add(new GradientStop(BtthPalette.SampleBorderColor(0.00 + Math.Max(0, shift), BtthPalette.ClampByte(0.24 * _userOpacityScale * 255.0)), 0.00));
            haloBrush.GradientStops.Add(new GradientStop(BtthPalette.SampleBorderColor(0.33 + shift, BtthPalette.ClampByte(0.20 * _userOpacityScale * 255.0)), 0.34));
            haloBrush.GradientStops.Add(new GradientStop(BtthPalette.SampleBorderColor(0.67 + shift, BtthPalette.ClampByte(0.20 * _userOpacityScale * 255.0)), 0.68));
            haloBrush.GradientStops.Add(new GradientStop(BtthPalette.SampleBorderColor(1.00 - Math.Max(0, -shift), BtthPalette.ClampByte(0.24 * _userOpacityScale * 255.0)), 1.00));
            dc.DrawRoundedRectangle(null, new Pen(haloBrush, 5.2), new Rect(_ox + 0.5, _oy + 0.5, _dockW - 1.0, _dockH - 1.0), _cornerR, _cornerR);

            LinearGradientBrush topBrush = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            topBrush.GradientStops.Add(new GradientStop(BtthPalette.SampleBorderColor(0.00 + Math.Max(0, shift), BtthPalette.ClampByte(0.62 * _userOpacityScale * 255.0)), 0.00));
            topBrush.GradientStops.Add(new GradientStop(BtthPalette.SampleBorderColor(0.33 + shift, BtthPalette.ClampByte(0.56 * _userOpacityScale * 255.0)), 0.34));
            topBrush.GradientStops.Add(new GradientStop(BtthPalette.SampleBorderColor(0.67 + shift, BtthPalette.ClampByte(0.56 * _userOpacityScale * 255.0)), 0.68));
            topBrush.GradientStops.Add(new GradientStop(BtthPalette.SampleBorderColor(1.00 - Math.Max(0, -shift), BtthPalette.ClampByte(0.62 * _userOpacityScale * 255.0)), 1.00));

            Pen borderPen = new Pen(topBrush, 1.55);
            dc.DrawRoundedRectangle(null, borderPen, new Rect(_ox + 0.5, _oy + 0.5, _dockW - 1.0, _dockH - 1.0), _cornerR, _cornerR);

            // Subtle left cyan & right coral end-glow + graceful corner flame curls (matching 03-Preview.png!)
            byte endA = BtthPalette.ClampByte(0.18 * _userOpacityScale * 255.0);
            RadialGradientBrush leftGlow = new RadialGradientBrush(Color.FromArgb(endA, 100, 217, 228), Color.FromArgb(0, 100, 217, 228));
            dc.DrawEllipse(leftGlow, null, new Point(_ox + _cornerR * 0.42, _oy + _dockH * 0.5), 22.0, _dockH * 0.58);

            RadialGradientBrush rightGlow = new RadialGradientBrush(Color.FromArgb(endA, 248, 158, 132), Color.FromArgb(0, 248, 158, 132));
            dc.DrawEllipse(rightGlow, null, new Point(_ox + _dockW - _cornerR * 0.42, _oy + _dockH * 0.5), 22.0, _dockH * 0.58);

            if (_reducedMotion) return;

            // Delicate cyan left-corner & coral right-corner flame flick curls along top-outer shoulder
            double flickL = 2.0 * Math.Sin(2.2 * t);
            double flickR = 2.0 * Math.Cos(2.2 * t + 0.9);
            StreamGeometry cornerWisps = new StreamGeometry();
            using (StreamGeometryContext ctx = cornerWisps.Open())
            {
                ctx.BeginFigure(new Point(_ox + _cornerR * 0.25, _oy + 6.0), false, false);
                ctx.BezierTo(new Point(_ox + _cornerR * 0.55, _oy - 8.0 + flickL), new Point(_ox + _cornerR * 1.15, _oy - 10.0), new Point(_ox + _cornerR * 1.65, _oy - 4.0 + flickL * 0.5), true, false);
            }
            cornerWisps.Freeze();
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(0.55 * _userOpacityScale * 255.0), 100, 217, 228)), 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, cornerWisps);

            StreamGeometry cornerWispsR = new StreamGeometry();
            using (StreamGeometryContext ctx = cornerWispsR.Open())
            {
                ctx.BeginFigure(new Point(_ox + _dockW - _cornerR * 0.25, _oy + 6.0), false, false);
                ctx.BezierTo(new Point(_ox + _dockW - _cornerR * 0.55, _oy - 8.0 + flickR), new Point(_ox + _dockW - _cornerR * 1.15, _oy - 10.0), new Point(_ox + _dockW - _cornerR * 1.65, _oy - 4.0 + flickR * 0.5), true, false);
            }
            cornerWispsR.Freeze();
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(0.55 * _userOpacityScale * 255.0), 248, 158, 132)), 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, cornerWispsR);

            // 6 sculpted low-profile flame tongues along top edge & side curves (only 2 peak simultaneously, < 38% coverage!)
            double[] fracPos = new double[] { 0.08, 0.24, 0.40, 0.60, 0.76, 0.92 };
            int peakA = ((int)Math.Floor(t * 0.7)) % 6;
            int peakB = (peakA + 3) % 6;
            for (int i = 0; i < 6; i++)
            {
                double xCenter = _ox + _dockW * fracPos[i];
                // Never overlap the central lotus crown base
                if (!_hideCrown && Math.Abs(xCenter - (_ox + _dockW * 0.5)) < _crownW * 0.42) continue;

                double segW = 18.0 + 10.0 * _seedA[i];
                double weight = (i == peakA || i == peakB) ? 1.0 : 0.46;
                double wave = 0.72 + 0.28 * Math.Sin(3.0 * t + i * 1.1);
                double tipH = (2.2 + 3.8 * weight) * wave;
                double swayX = (i < 3 ? -1.0 : 1.0) * (1.2 + 2.2 * Math.Sin(2.4 * t + i));

                Color col = BtthPalette.SampleBorderColor(fracPos[i], BtthPalette.ClampByte((0.46 * weight) * _userOpacityScale * 255.0));
                StreamGeometry tongue = new StreamGeometry();
                using (StreamGeometryContext ctx = tongue.Open())
                {
                    ctx.BeginFigure(new Point(xCenter - segW * 0.5, _oy + 0.5), false, false);
                    ctx.QuadraticBezierTo(new Point(xCenter + swayX, _oy - tipH), new Point(xCenter + segW * 0.5, _oy + 0.5), true, false);
                }
                tongue.Freeze();
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(col), 1.35), tongue);

                // 2 subtle edge sparks per segment (6 * 2 = 12 total Role 13 Edge slots!)
                for (int sp = 0; sp < 2; sp++)
                {
                    double a = ((t * (1.3 + 0.5 * sp) + _seedB[i * 2 + sp]) % 1.0);
                    double sx = xCenter + (sp == 0 ? -segW * 0.25 : segW * 0.25) + swayX * a;
                    double sy = _oy - tipH * a - 1.5;
                    byte sa = BtthPalette.ClampByte(Math.Sin(Math.PI * a) * Math.Sin(Math.PI * a) * 0.48 * weight * 255.0);
                    dc.DrawEllipse(new SolidColorBrush(BtthPalette.SampleBorderColor(fracPos[i], sa)), null, new Point(sx, sy), 1.1, 1.1);
                }
            }
        }
    }
}
