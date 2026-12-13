using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace GlassDesk
{
    /// <summary>
    /// Clipped non-hit-testable BTTH Flame Lotus chrome overlay for FileBoxWindow (Section 07):
    /// - Strictly confined to y=0..25 title bar &amp; outer 3-4 DIP lower border hairlines (ZERO pixels enter the file list reading zone!)
    /// - Frozen cached geometry/brushes keyed by (width, height, opacityScale, dpiScale) -> 0 per-frame allocations at idle
    /// - Upper-left sculpted half-leaf bronze/gold corner relief (32x16 DIP, 1.6 DIP dark groove, 0.8 DIP gold catchlight bevel)
    /// - Upper-right compact 18x14 DIP 3-petal heterofire emblem (auto-hidden if width &lt; 270 DIP to guarantee &gt;= 8 DIP clearance)
    /// - Process-shared 0.36s opening fire seam (max 12 sparks along y=15..25, 0% idle CPU once settled).
    /// </summary>
    public sealed class BtthFileBoxDecorElement : FrameworkElement
    {
        public const int MaxSeamParticlesProcessWide = 12;

        private static bool _processSeamActive = false;

        private bool _enabled = false;
        private bool _reducedMotion = false;
        private double _opacityScale = 1.0;

        // Frozen static shallow-relief geometry cache
        private double _cacheW = -1.0;
        private double _cacheH = -1.0;
        private double _cacheOp = -1.0;
        private double _cacheDpi = -1.0;
        private int _staticCacheRebuildCount = 0;

        private StreamGeometry _halfLeafBodyGeo;
        private StreamGeometry _halfLeafCutoutGeo;
        private StreamGeometry _halfLeafGrooveGeo;
        private StreamGeometry _halfLeafBevelGeo;
        private StreamGeometry _upperCornerTrimGeo;
        private StreamGeometry _lowerHairlineGeo;
        private StreamGeometry _emblemGeo;
        private Point _emblemCorePt;
        private bool _hasEmblem;

        private Brush _leafBronzeBrush;
        private Brush _cutoutDarkBrush;
        private Pen _groovePen;
        private Pen _goldBevelPen;
        private Pen _upperTrimPen;
        private Pen _topRimPen;
        private Pen _lowerHairlinePen;
        private Brush _emblemFillBrush;
        private Pen _emblemOutlinePen;
        private Brush _emblemCoreBrush;

        // 0.36s opening fire seam animation state
        private bool _seamRunning = false;
        private double _seamSec = 0.0;
        private DispatcherTimer _seamTimer;
        private Stopwatch _seamSw;
        private readonly double[] _seedA = new double[MaxSeamParticlesProcessWide];
        private readonly double[] _seedB = new double[MaxSeamParticlesProcessWide];

        public int StaticCacheRebuildCount { get { return _staticCacheRebuildCount; } }
        public static bool IsProcessSeamActive { get { return _processSeamActive; } }

        public BtthFileBoxDecorElement()
        {
            IsHitTestVisible = false;
            Visibility = Visibility.Collapsed;
            Random rng = new Random(2026);
            for (int i = 0; i < MaxSeamParticlesProcessWide; i++)
            {
                _seedA[i] = rng.NextDouble();
                _seedB[i] = rng.NextDouble();
            }
        }

        public void SetThemeState(bool active, double opacityScale, bool reducedMotion)
        {
            _enabled = active;
            _opacityScale = Math.Max(0.35, Math.Min(1.0, opacityScale));
            _reducedMotion = reducedMotion;
            if (!active)
            {
                StopSeamImmediately();
                Visibility = Visibility.Collapsed;
            }
            else
            {
                Visibility = Visibility.Visible;
                InvalidateVisual();
            }
        }

        /// <summary>
        /// Triggers the 0.36s opening fire seam along y=15..25 (process-shared 12-slot budget;
        /// skipped automatically if another FileBox seam or the full-screen entrance stage is active).
        /// </summary>
        public void TriggerOpenSeam()
        {
            if (!_enabled || _reducedMotion) return;
            if (_processSeamActive || BtthStageWindow.IsAnyActive) return;

            _processSeamActive = true;
            _seamRunning = true;
            _seamSec = 0.0;

            if (_seamTimer == null)
            {
                _seamTimer = new DispatcherTimer(DispatcherPriority.Render);
                _seamTimer.Interval = TimeSpan.FromMilliseconds(16);
                _seamTimer.Tick += OnSeamTick;
            }
            if (_seamSw == null) _seamSw = Stopwatch.StartNew();
            else _seamSw.Restart();
            _seamTimer.Start();
            InvalidateVisual();
        }

        public void StopSeamImmediately()
        {
            if (_seamRunning)
            {
                _seamRunning = false;
                _processSeamActive = false;
            }
            _seamSec = 0.0;
            if (_seamTimer != null && _seamTimer.IsEnabled) _seamTimer.Stop();
            InvalidateVisual();
        }

        private void OnSeamTick(object sender, EventArgs e)
        {
            if (!_seamRunning || !_enabled)
            {
                StopSeamImmediately();
                return;
            }
            _seamSec = (_seamSw != null) ? _seamSw.Elapsed.TotalSeconds : 0.37;
            if (_seamSec >= 0.36)
            {
                StopSeamImmediately();
                return;
            }
            InvalidateVisual();
        }

        private double GetCurrentDpiScale()
        {
            try
            {
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    return Math.Round(src.CompositionTarget.TransformToDevice.M11 * 100.0) / 100.0;
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "BtthFileBoxDecorElement"); }
            return 1.0;
        }

        private void EnsureStaticCache(double w, double h)
        {
            double dpi = GetCurrentDpiScale();
            if (Math.Abs(w - _cacheW) < 0.5 && Math.Abs(h - _cacheH) < 0.5
                && Math.Abs(_opacityScale - _cacheOp) < 0.01 && Math.Abs(dpi - _cacheDpi) < 0.02
                && _halfLeafBodyGeo != null)
            {
                return;
            }

            _cacheW = w;
            _cacheH = h;
            _cacheOp = _opacityScale;
            _cacheDpi = dpi;
            _staticCacheRebuildCount++;

            double op = _opacityScale;

            // 1) Upper-left sculpted half-leaf bronze/gold corner bracket (32 x 16 DIP, strictly inside y=0..25 title bar!)
            //    Derived from Dock's main bronze leaf veins with 1.6 DIP dark groove and 0.8 DIP gold catchlight bevel.
            _halfLeafBodyGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = _halfLeafBodyGeo.Open())
            {
                ctx.BeginFigure(new Point(1.5, 17.5), true, true);
                ctx.BezierTo(new Point(1.5, 6.2), new Point(7.8, 1.4), new Point(19.2, 1.5), true, false);
                ctx.BezierTo(new Point(26.4, 1.5), new Point(31.2, 3.2), new Point(33.5, 6.4), true, false);
                ctx.BezierTo(new Point(27.5, 6.6), new Point(22.0, 8.2), new Point(16.6, 11.4), true, false);
                ctx.BezierTo(new Point(11.4, 14.5), new Point(6.6, 16.5), new Point(1.5, 17.5), true, false);
            }
            _halfLeafBodyGeo.Freeze();

            _halfLeafCutoutGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = _halfLeafCutoutGeo.Open())
            {
                // Tiny teardrop negative-space cutout along upper-left leaf spine
                ctx.BeginFigure(new Point(11.2, 5.2), true, true);
                ctx.BezierTo(new Point(14.8, 4.1), new Point(18.6, 4.2), new Point(21.2, 5.4), true, false);
                ctx.BezierTo(new Point(17.5, 7.2), new Point(13.8, 7.3), new Point(11.2, 5.2), true, false);
            }
            _halfLeafCutoutGeo.Freeze();

            _halfLeafGrooveGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = _halfLeafGrooveGeo.Open())
            {
                // 1.6 DIP dark engraved vein groove following main leaf sweep
                ctx.BeginFigure(new Point(3.8, 14.6), false, false);
                ctx.BezierTo(new Point(7.6, 7.6), new Point(15.2, 4.2), new Point(29.8, 5.2), true, false);
                // Secondary inner curl
                ctx.BeginFigure(new Point(4.6, 16.2), false, false);
                ctx.BezierTo(new Point(9.2, 12.6), new Point(14.0, 10.6), new Point(20.6, 8.8), true, false);
            }
            _halfLeafGrooveGeo.Freeze();

            _halfLeafBevelGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = _halfLeafBevelGeo.Open())
            {
                // 0.8 DIP segmented molten-gold catchlight bevel along outer sculpted ridge
                ctx.BeginFigure(new Point(2.4, 13.8), false, false);
                ctx.BezierTo(new Point(3.4, 6.2), new Point(9.4, 2.0), new Point(19.6, 2.0), true, false);
                ctx.BeginFigure(new Point(22.2, 2.2), false, false);
                ctx.BezierTo(new Point(27.0, 2.6), new Point(30.4, 3.8), new Point(32.8, 5.8), true, false);
                // Subtle lower edge rim catchlight
                ctx.BeginFigure(new Point(6.4, 15.6), false, false);
                ctx.BezierTo(new Point(11.6, 13.4), new Point(16.8, 10.8), new Point(22.4, 8.4), true, false);
            }
            _halfLeafBevelGeo.Freeze();

            LinearGradientBrush bronzeGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            bronzeGrad.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(226.0 * op), 35, 36, 45), 0.00));
            bronzeGrad.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(218.0 * op), 67, 55, 58), 0.48));
            bronzeGrad.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(204.0 * op), 146, 112, 78), 1.00));
            bronzeGrad.Freeze();
            _leafBronzeBrush = bronzeGrad;

            SolidColorBrush cutoutBr = new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(208.0 * op), 16, 20, 30));
            cutoutBr.Freeze();
            _cutoutDarkBrush = cutoutBr;

            SolidColorBrush grooveBr = new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(224.0 * op), 20, 19, 26));
            grooveBr.Freeze();
            Pen gPen = new Pen(grooveBr, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            gPen.Freeze();
            _groovePen = gPen;

            LinearGradientBrush bevelGrad = new LinearGradientBrush { StartPoint = new Point(0, 0.2), EndPoint = new Point(1, 0.8) };
            bevelGrad.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(205.0 * op), 106, 214, 240), 0.00));
            bevelGrad.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(232.0 * op), 241, 205, 144), 0.45));
            bevelGrad.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(185.0 * op), 216, 154, 88), 1.00));
            bevelGrad.Freeze();
            Pen bPen = new Pen(bevelGrad, 0.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            bPen.Freeze();
            _goldBevelPen = bPen;

            // 2) Restrained outer upper-corner trim (strictly within y=0..25 title bar outer edge)
            LinearGradientBrush topTrimGrad = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            byte trimA = BtthPalette.ClampByte(0.68 * op * 255.0);
            topTrimGrad.GradientStops.Add(new GradientStop(Color.FromArgb(trimA, 64, 198, 232), 0.00));
            topTrimGrad.GradientStops.Add(new GradientStop(Color.FromArgb(trimA, 224, 178, 112), 0.50));
            topTrimGrad.GradientStops.Add(new GradientStop(Color.FromArgb(trimA, 228, 108, 66), 1.00));
            topTrimGrad.Freeze();
            Pen uPen = new Pen(topTrimGrad, 1.05) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            uPen.Freeze();
            _upperTrimPen = uPen;

            _upperCornerTrimGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = _upperCornerTrimGeo.Open())
            {
                // Left outer title vertical cap ending cleanly at y=25
                ctx.BeginFigure(new Point(2.0, 25.0), false, false);
                ctx.LineTo(new Point(2.0, 17.5), true, false);
                // Right delicate outer corner bevel strictly inside y=2..25
                ctx.BeginFigure(new Point(w - 2.0, 25.0), false, false);
                ctx.LineTo(new Point(w - 2.0, 11.0), true, false);
                ctx.QuadraticBezierTo(new Point(w - 2.0, 2.5), new Point(w - 11.0, 2.0), true, false);
                ctx.LineTo(new Point(w - 24.0, 2.0), true, false);
            }
            _upperCornerTrimGeo.Freeze();

            LinearGradientBrush topRim = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            topRim.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(0.32 * op * 255.0), 100, 217, 228), 0.0));
            topRim.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(0.42 * op * 255.0), 241, 205, 144), 0.5));
            topRim.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(0.32 * op * 255.0), 238, 142, 108), 1.0));
            topRim.Freeze();
            Pen rimPen = new Pen(topRim, 1.0);
            rimPen.Freeze();
            _topRimPen = rimPen;

            // 3) Lower corners: ONLY delicate 3-4 DIP outer edge engraved hairlines (ZERO intrusion into reading zone!)
            byte botA = BtthPalette.ClampByte(0.36 * op * 255.0);
            LinearGradientBrush botGrad = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            botGrad.GradientStops.Add(new GradientStop(Color.FromArgb(botA, 120, 178, 226), 0.0));
            botGrad.GradientStops.Add(new GradientStop(Color.FromArgb(botA, 188, 152, 104), 0.5));
            botGrad.GradientStops.Add(new GradientStop(Color.FromArgb(botA, 186, 132, 116), 1.0));
            botGrad.Freeze();
            Pen botPen = new Pen(botGrad, 1.0) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            botPen.Freeze();
            _lowerHairlinePen = botPen;

            _lowerHairlineGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = _lowerHairlineGeo.Open())
            {
                // Strictly within outer 3.0 DIP edge strip
                ctx.BeginFigure(new Point(2.5, h - 26.0), false, false);
                ctx.LineTo(new Point(2.5, h - 10.0), true, false);
                ctx.QuadraticBezierTo(new Point(2.5, h - 2.5), new Point(10.0, h - 2.5), true, false);
                ctx.LineTo(new Point(28.0, h - 2.5), true, false);

                ctx.BeginFigure(new Point(w - 2.5, h - 26.0), false, false);
                ctx.LineTo(new Point(w - 2.5, h - 10.0), true, false);
                ctx.QuadraticBezierTo(new Point(w - 2.5, h - 2.5), new Point(w - 10.0, h - 2.5), true, false);
                ctx.LineTo(new Point(w - 28.0, h - 2.5), true, false);
            }
            _lowerHairlineGeo.Freeze();

            // 4) Compact 18x14 DIP 3-petal heterofire emblem on title right (auto-hidden if width < 270 -> >= 8 DIP clearance!)
            _hasEmblem = (w >= 270.0);
            if (_hasEmblem)
            {
                double ex = w - 106.0;
                double ey = 14.5; // strictly inside y=7.5..19.5 (26 DIP title bar)
                _emblemCorePt = new Point(ex, ey + 2.0);
                _emblemGeo = new StreamGeometry();
                using (StreamGeometryContext ctx = _emblemGeo.Open())
                {
                    // Center flame petal (height 12 DIP)
                    ctx.BeginFigure(new Point(ex, ey + 5.0), true, true);
                    ctx.QuadraticBezierTo(new Point(ex - 2.9, ey - 0.2), new Point(ex, ey - 6.8), true, false);
                    ctx.QuadraticBezierTo(new Point(ex + 2.9, ey - 0.2), new Point(ex, ey + 5.0), true, false);
                    // Left petal (outer reach -8.5 DIP)
                    ctx.BeginFigure(new Point(ex - 1.0, ey + 4.8), true, true);
                    ctx.QuadraticBezierTo(new Point(ex - 7.4, ey + 2.0), new Point(ex - 8.5, ey - 3.2), true, false);
                    ctx.QuadraticBezierTo(new Point(ex - 3.5, ey - 1.4), new Point(ex - 1.0, ey + 4.8), true, false);
                    // Right petal (outer reach +8.5 DIP)
                    ctx.BeginFigure(new Point(ex + 1.0, ey + 4.8), true, true);
                    ctx.QuadraticBezierTo(new Point(ex + 3.5, ey - 1.4), new Point(ex + 8.5, ey - 3.2), true, false);
                    ctx.QuadraticBezierTo(new Point(ex + 7.4, ey + 2.0), new Point(ex + 1.0, ey + 4.8), true, false);
                }
                _emblemGeo.Freeze();

                LinearGradientBrush eFill = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
                eFill.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(0.52 * op * 255.0), 86, 206, 232), 0.0));
                eFill.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(0.62 * op * 255.0), 248, 178, 92), 0.5));
                eFill.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(0.52 * op * 255.0), 232, 86, 62), 1.0));
                eFill.Freeze();
                _emblemFillBrush = eFill;

                SolidColorBrush eOutBr = new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(0.76 * op * 255.0), 241, 205, 144));
                eOutBr.Freeze();
                Pen eOutPen = new Pen(eOutBr, 0.85) { LineJoin = PenLineJoin.Round };
                eOutPen.Freeze();
                _emblemOutlinePen = eOutPen;

                SolidColorBrush eCoreBr = new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(0.86 * op * 255.0), 255, 242, 198));
                eCoreBr.Freeze();
                _emblemCoreBrush = eCoreBr;
            }
            else
            {
                _emblemGeo = null;
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (!_enabled) return;

            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 120.0 || h < 120.0) return;

            EnsureStaticCache(w, h);

            // 1) Frozen upper-left sculpted bronze/gold half-leaf corner relief (strictly y=0..25)
            dc.DrawGeometry(_leafBronzeBrush, null, _halfLeafBodyGeo);
            dc.DrawGeometry(_cutoutDarkBrush, null, _halfLeafCutoutGeo);
            dc.DrawGeometry(null, _groovePen, _halfLeafGrooveGeo);
            dc.DrawGeometry(null, _goldBevelPen, _halfLeafBevelGeo);

            // 2) Frozen restrained title outer trim & top rim sheen
            dc.DrawGeometry(null, _upperTrimPen, _upperCornerTrimGeo);
            dc.DrawLine(_topRimPen, new Point(34.0, 1.0), new Point(w - 24.0, 1.0));

            // 3) Frozen lower-corner 3-4 DIP outer edge hairlines (file list reading zone 100% untouched)
            dc.DrawGeometry(null, _lowerHairlinePen, _lowerHairlineGeo);

            // 4) Frozen 18x14 DIP 3-petal heterofire emblem (when >= 8 DIP clearance exists)
            if (_hasEmblem && _emblemGeo != null)
            {
                dc.DrawGeometry(_emblemFillBrush, _emblemOutlinePen, _emblemGeo);
                dc.DrawEllipse(_emblemCoreBrush, null, _emblemCorePt, 1.65, 1.65);
            }

            // 5) 0.36s opening heterofire seam strictly along y=15..25 (never enters file list reading zone!)
            if (_seamRunning && !_reducedMotion)
            {
                double t = _seamSec;
                double u = Math.Max(0.0, Math.Min(1.0, t / 0.36));
                if (t < 0.08)
                {
                    double a = (t / 0.08) * 0.68;
                    SolidColorBrush warmBr = new SolidColorBrush(BtthPalette.SampleHeterofireColor(0.06, BtthPalette.ClampByte(a * 255.0)));
                    warmBr.Freeze();
                    Pen warm = new Pen(warmBr, 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    dc.DrawLine(warm, new Point(16.0, 24.0), new Point(56.0, 24.0));
                }
                else
                {
                    double fadeOut = (t < 0.24) ? 1.0 : (1.0 - BtthPolarArt.Smooth(0.24, 0.36, t));
                    double cx = Math.Min(w - 36.0, 26.0 + 160.0 * u);
                    double halfSpan = 30.0 * Math.Sin(Math.PI * Math.Min(1.0, u));
                    SolidColorBrush glowBr = new SolidColorBrush(BtthPalette.SampleHeterofireColor(u * 0.85, BtthPalette.ClampByte(0.42 * fadeOut * 255.0)));
                    glowBr.Freeze();
                    SolidColorBrush coreBr = new SolidColorBrush(BtthPalette.SampleHeterofireColor(u * 0.85 + 0.14, BtthPalette.ClampByte(0.86 * fadeOut * 255.0)));
                    coreBr.Freeze();
                    Pen seamGlow = new Pen(glowBr, 3.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    Pen seamPen = new Pen(coreBr, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    Point p0 = new Point(Math.Max(14.0, cx - halfSpan), 24.0);
                    Point p1 = new Point(Math.Min(w - 14.0, cx + halfSpan), 24.0);
                    dc.DrawLine(seamGlow, p0, p1);
                    dc.DrawLine(seamPen, p0, p1);

                    // Up to 12 upward heterofire seam sparks strictly inside y=15..25 DIP
                    for (int i = 0; i < MaxSeamParticlesProcessWide; i++)
                    {
                        double age = Math.Max(0.0, Math.Min(1.0, (t - 0.05 - _seedA[i] * 0.10) / 0.23));
                        if (age <= 0.0 || age >= 1.0) continue;
                        double sx = Math.Min(w - 20.0, Math.Max(18.0, 24.0 + 148.0 * u + 52.0 * (_seedB[i] - 0.5)));
                        double sy = 25.0 - 9.5 * age; // strictly stays in [15.5..25.0]
                        byte sa = BtthPalette.ClampByte(Math.Sin(Math.PI * age) * 0.82 * fadeOut * 255.0);
                        SolidColorBrush scBr = new SolidColorBrush(BtthPalette.SampleHeterofireColor(_seedB[i] + age * 0.4, sa));
                        scBr.Freeze();
                        dc.DrawEllipse(scBr, null, new Point(sx, sy), 1.35, 1.35);
                    }
                }
            }
        }
    }
}
