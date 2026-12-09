using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace GlassDesk
{
    /// <summary>
    /// Clipped non-hit-testable BTTH Flame Lotus chrome overlay for FileBoxWindow:
    /// - Strictly confined to y=0..25 title bar & outer 3 DIP border strips (ZERO pixels enter the file list!)
    /// - Upper-left & mirrored upper-right golden flame corner motifs + muted blue-violet lower corners
    /// - Compact 18x14 DIP 3-petal flame corner emblem (auto-hidden if < 8 DIP clearance)
    /// - Process-shared 0.36s opening fire seam (max 12 sparks along y=15..25, 0% idle CPU once settled).
    /// </summary>
    public sealed class BtthFileBoxDecorElement : FrameworkElement
    {
        public const int MaxSeamParticlesProcessWide = 12;

        private static bool _processSeamActive = false;

        private bool _enabled = false;
        private bool _reducedMotion = false;
        private double _opacityScale = 1.0;

        // 0.36s opening fire seam animation state
        private bool _seamRunning = false;
        private double _seamSec = 0.0;
        private DispatcherTimer _seamTimer;
        private Stopwatch _seamSw;
        private readonly double[] _seedA = new double[MaxSeamParticlesProcessWide];
        private readonly double[] _seedB = new double[MaxSeamParticlesProcessWide];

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

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (!_enabled) return;

            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 120.0 || h < 120.0) return;

            // 1) Delicate upper-left & mirrored upper-right 4-color heterofire flame trim along title strip
            LinearGradientBrush topTrimGrad = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            byte trimA = BtthPalette.ClampByte(0.76 * _opacityScale * 255.0);
            topTrimGrad.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(0.02, trimA), 0.00));
            topTrimGrad.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(0.38, trimA), 0.50));
            topTrimGrad.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(0.76, trimA), 1.00));
            topTrimGrad.Freeze();
            Pen goldCornerPen = new Pen(topTrimGrad, 1.25) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            StreamGeometry upperGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = upperGeo.Open())
            {
                // Left upper flame trim
                ctx.BeginFigure(new Point(2.0, 46.0), false, false);
                ctx.LineTo(new Point(2.0, 30.0), true, false);
                ctx.LineTo(new Point(11.0, 26.0), true, false);
                ctx.LineTo(new Point(18.0, 26.0), true, false);
                ctx.LineTo(new Point(22.0, 23.0), true, false);
                ctx.LineTo(new Point(29.0, 23.0), true, false);

                // Right mirrored flame trim
                ctx.BeginFigure(new Point(w - 2.0, 46.0), false, false);
                ctx.LineTo(new Point(w - 2.0, 30.0), true, false);
                ctx.LineTo(new Point(w - 11.0, 26.0), true, false);
                ctx.LineTo(new Point(w - 18.0, 26.0), true, false);
                ctx.LineTo(new Point(w - 22.0, 23.0), true, false);
                ctx.LineTo(new Point(w - 29.0, 23.0), true, false);
            }
            upperGeo.Freeze();
            dc.DrawGeometry(null, goldCornerPen, upperGeo);

            // Subtle warm top-rim sheen (y = 1.0, strictly inside title strip)
            LinearGradientBrush topRim = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            topRim.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(0.38 * _opacityScale * 255.0), 100, 217, 228), 0.0));
            topRim.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(0.45 * _opacityScale * 255.0), 255, 215, 160), 0.5));
            topRim.GradientStops.Add(new GradientStop(Color.FromArgb(BtthPalette.ClampByte(0.38 * _opacityScale * 255.0), 248, 158, 132), 1.0));
            dc.DrawLine(new Pen(topRim, 1.15), new Point(12.0, 1.0), new Point(w - 12.0, 1.0));

            // 2) Muted lower-left & lower-right blue-violet corner motifs (strictly outer 3 DIP edge; reading zone untouched!)
            byte botA = BtthPalette.ClampByte(0.32 * _opacityScale * 255.0);
            Pen botPen = new Pen(new SolidColorBrush(Color.FromArgb(botA, 153, 167, 255)), 1.0) { LineJoin = PenLineJoin.Round };
            StreamGeometry lowerGeo = new StreamGeometry();
            using (StreamGeometryContext ctx = lowerGeo.Open())
            {
                ctx.BeginFigure(new Point(3.0, h - 31.0), false, false);
                ctx.LineTo(new Point(3.0, h - 11.0), true, false);
                ctx.LineTo(new Point(10.0, h - 4.0), true, false);
                ctx.LineTo(new Point(33.0, h - 4.0), true, false);

                ctx.BeginFigure(new Point(w - 3.0, h - 31.0), false, false);
                ctx.LineTo(new Point(w - 3.0, h - 11.0), true, false);
                ctx.LineTo(new Point(w - 10.0, h - 4.0), true, false);
                ctx.LineTo(new Point(w - 33.0, h - 4.0), true, false);
            }
            lowerGeo.Freeze();
            dc.DrawGeometry(null, botPen, lowerGeo);

            // 3) Compact 18x14 DIP 3-petal flame corner emblem (only when width >= 270 gives >= 8px clearance!)
            if (w >= 270.0)
            {
                double ex = w - 106.0;
                double ey = 17.0;
                StreamGeometry emblem = new StreamGeometry();
                using (StreamGeometryContext ctx = emblem.Open())
                {
                    // Center flame tongue
                    ctx.BeginFigure(new Point(ex, ey + 5.0), true, true);
                    ctx.QuadraticBezierTo(new Point(ex - 3.0, ey), new Point(ex, ey - 7.0), true, false);
                    ctx.QuadraticBezierTo(new Point(ex + 3.0, ey), new Point(ex, ey + 5.0), true, false);
                    // Left & right side tongues
                    ctx.BeginFigure(new Point(ex - 1.0, ey + 5.0), true, true);
                    ctx.QuadraticBezierTo(new Point(ex - 7.5, ey + 2.0), new Point(ex - 8.5, ey - 3.5), true, false);
                    ctx.QuadraticBezierTo(new Point(ex - 3.5, ey - 1.5), new Point(ex - 1.0, ey + 5.0), true, false);
                    ctx.BeginFigure(new Point(ex + 1.0, ey + 5.0), true, true);
                    ctx.QuadraticBezierTo(new Point(ex + 3.5, ey - 1.5), new Point(ex + 8.5, ey - 3.5), true, false);
                    ctx.QuadraticBezierTo(new Point(ex + 7.5, ey + 2.0), new Point(ex + 1.0, ey + 5.0), true, false);
                }
                emblem.Freeze();
                dc.DrawGeometry(
                    new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(0.50 * _opacityScale * 255.0), 255, 153, 82)),
                    new Pen(new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(0.70 * _opacityScale * 255.0), 153, 167, 255)), 1.0),
                    emblem);
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(0.85 * _opacityScale * 255.0), 255, 240, 190)), null, new Point(ex, ey + 2.2), 1.8, 1.8);
            }

            // 4) 0.36s opening heterofire seam strictly along y=15..25 (4-color glowing ignition sparks!)
            if (_seamRunning && !_reducedMotion)
            {
                double t = _seamSec;
                double u = Math.Max(0.0, Math.Min(1.0, t / 0.36));
                if (t < 0.08)
                {
                    double a = (t / 0.08) * 0.68;
                    Pen warm = new Pen(new SolidColorBrush(BtthPalette.SampleHeterofireColor(0.06, BtthPalette.ClampByte(a * 255.0))), 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    dc.DrawLine(warm, new Point(22.0, 24.0), new Point(62.0, 24.0));
                }
                else
                {
                    double fadeOut = (t < 0.24) ? 1.0 : (1.0 - BtthPolarArt.Smooth(0.24, 0.36, t));
                    double cx = Math.Min(w - 36.0, 35.0 + 165.0 * u);
                    double halfSpan = 34.0 * Math.Sin(Math.PI * Math.Min(1.0, u));
                    Pen seamGlow = new Pen(new SolidColorBrush(BtthPalette.SampleHeterofireColor(u * 0.85, BtthPalette.ClampByte(0.45 * fadeOut * 255.0))), 4.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    Pen seamPen = new Pen(new SolidColorBrush(BtthPalette.SampleHeterofireColor(u * 0.85 + 0.14, BtthPalette.ClampByte(0.88 * fadeOut * 255.0))), 1.8) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    Point p0 = new Point(Math.Max(14.0, cx - halfSpan), 24.0);
                    Point p1 = new Point(Math.Min(w - 14.0, cx + halfSpan), 24.0);
                    dc.DrawLine(seamGlow, p0, p1);
                    dc.DrawLine(seamPen, p0, p1);

                    // Up to 12 upward 4-color heterofire seam sparks strictly inside y=13..25
                    for (int i = 0; i < MaxSeamParticlesProcessWide; i++)
                    {
                        double age = Math.Max(0.0, Math.Min(1.0, (t - 0.05 - _seedA[i] * 0.10) / 0.23));
                        if (age <= 0.0 || age >= 1.0) continue;
                        double sx = Math.Min(w - 20.0, Math.Max(18.0, 28.0 + 150.0 * u + 58.0 * (_seedB[i] - 0.5)));
                        double sy = 25.0 - 11.5 * age;
                        byte sa = BtthPalette.ClampByte(Math.Sin(Math.PI * age) * 0.85 * fadeOut * 255.0);
                        Color sc = BtthPalette.SampleHeterofireColor(_seedB[i] + age * 0.4, sa);
                        dc.DrawEllipse(new SolidColorBrush(sc), null, new Point(sx, sy), 1.45, 1.45);
                    }
                }
            }
        }
    }
}
