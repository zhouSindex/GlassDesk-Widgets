using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace GlassDesk
{
    /// <summary>
    /// On-demand golden lotus cradle ring shown ONLY while an icon is mouse-hovered or keyboard-focused
    /// under the BTTH Flame Lotus theme:
    /// - 0..160ms: two 85-deg elliptical golden/cyan cradle arcs unfurl symmetrically outward from bottom-center
    /// - 160..320ms: miniature 3-petal golden lotus bloom + 8 DIP horizontal flick tails settle at the base
    /// - On leave: 140ms smooth fade-out -> Collapsed (strictly zero idle CPU!).
    /// </summary>
    public sealed class BtthHoverRingElement : FrameworkElement
    {
        private bool _targetActive = false;
        private double _enterSec = 0.0; // 0..0.32s
        private double _alpha = 0.0;    // 0..1.0
        private bool _reducedMotion = false;
        private DispatcherTimer _timer;
        private Stopwatch _sw;
        private double _lastSec = 0.0;

        public BtthHoverRingElement()
        {
            IsHitTestVisible = false;
            Visibility = Visibility.Collapsed;
        }

        public void SetActive(bool active, bool reducedMotion)
        {
            _reducedMotion = reducedMotion;
            if (_targetActive == active && ((!active && _alpha <= 0.001) || (active && _alpha >= 0.999 && _enterSec >= 0.32)))
            {
                return;
            }
            _targetActive = active;
            if (active)
            {
                Visibility = Visibility.Visible;
                if (_reducedMotion)
                {
                    _enterSec = 0.32;
                    _alpha = 1.0;
                    StopTimer();
                    InvalidateVisual();
                    return;
                }
                if (_alpha <= 0.05) _enterSec = 0.0;
                EnsureTimerRunning();
            }
            else
            {
                if (_reducedMotion || _alpha <= 0.01)
                {
                    _alpha = 0.0;
                    _enterSec = 0.0;
                    StopTimer();
                    Visibility = Visibility.Collapsed;
                    return;
                }
                EnsureTimerRunning();
            }
        }

        private void EnsureTimerRunning()
        {
            if (_timer == null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Render);
                _timer.Interval = TimeSpan.FromMilliseconds(16);
                _timer.Tick += OnTick;
            }
            if (_sw == null) _sw = Stopwatch.StartNew();
            else _sw.Restart();
            _lastSec = 0.0;
            if (!_timer.IsEnabled) _timer.Start();
            InvalidateVisual();
        }

        private void StopTimer()
        {
            if (_timer != null && _timer.IsEnabled) _timer.Stop();
        }

        private void OnTick(object sender, EventArgs e)
        {
            double now = (_sw != null) ? _sw.Elapsed.TotalSeconds : 0.016;
            double dt = Math.Max(0.004, Math.Min(0.05, now - _lastSec));
            _lastSec = now;

            if (_targetActive)
            {
                _enterSec = Math.Min(0.32, _enterSec + dt);
                _alpha = Math.Min(1.0, _alpha + dt / 0.12);
                InvalidateVisual();
                if (_enterSec >= 0.32 && _alpha >= 1.0)
                {
                    StopTimer(); // Settled -> 0% steady-state CPU!
                }
            }
            else
            {
                _alpha = Math.Max(0.0, _alpha - dt / 0.14);
                InvalidateVisual();
                if (_alpha <= 0.001)
                {
                    _enterSec = 0.0;
                    StopTimer();
                    Visibility = Visibility.Collapsed;
                }
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (_alpha <= 0.005) return;
            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 20.0 || h < 20.0) return;

            double cx = w * 0.5;
            double iconY = h * 0.46;
            double cy = iconY + h * 0.08;
            double rx = Math.Min(w * 0.44, Math.Max(16.0, w * 0.40));
            double ry = Math.Min(h * 0.34, Math.Max(12.0, h * 0.28));

            double arcProg = BtthPolarArt.Smooth(0.0, 0.16, _enterSec);
            double starProg = BtthPolarArt.Smooth(0.14, 0.32, _enterSec);
            double settleBlend = BtthPolarArt.Smooth(0.24, 0.32, _enterSec);

            dc.PushOpacity(_alpha);

            // Subtle warm platinum hover lift behind icon (A <= 0.12)
            RadialGradientBrush lift = new RadialGradientBrush(
                Color.FromArgb(30, 255, 244, 214),
                Color.FromArgb(0, 153, 167, 255));
            dc.DrawEllipse(lift, null, new Point(cx, iconY), rx * 0.92, rx * 0.92);

            if (_reducedMotion)
            {
                // L3 static crisp golden cradle line + bottom dot
                Pen p = new Pen(new SolidColorBrush(Color.FromArgb(165, 255, 215, 160)), 1.25);
                dc.DrawLine(p, new Point(cx - rx * 0.62, cy + ry * 0.45), new Point(cx + rx * 0.62, cy + ry * 0.45));
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(215, 255, 232, 172)), null, new Point(cx, cy + ry * 0.45), 2.0, 2.0);
                dc.Pop();
                return;
            }

            // Two 85-deg elliptical cradle arcs expanding symmetrically outward from bottom-center (angle = PI/2)
            double halfSweep = (92.0 * Math.PI / 180.0) * arcProg;
            if (halfSweep > 0.04)
            {
                double goldA = (0.82 * (1.0 - 0.22 * settleBlend));
                double cyanA = (0.34 * (1.0 - 0.32 * settleBlend));
                Pen goldHalo = new Pen(new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(goldA * 0.38 * 255.0), 255, 198, 108)), 4.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                Pen cyanPen = new Pen(new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(cyanA * 255.0), 100, 217, 228)), 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                Pen goldPen = new Pen(new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(goldA * 255.0), 255, 228, 168)), 1.35) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };

                StreamGeometry arcs = BuildSymmetricCradleArcs(cx, cy, rx, ry, halfSweep);
                dc.DrawGeometry(null, goldHalo, arcs);
                dc.DrawGeometry(null, cyanPen, arcs);
                dc.DrawGeometry(null, goldPen, arcs);
            }

            // Bottom miniature 3-petal golden lotus bloom + 8 DIP transient flick tails (just like 03-Preview.png Edge ring!)
            if (starProg > 0.02)
            {
                double bx = cx;
                double by = cy + ry * 0.92;
                double bloomS = 0.45 + 0.55 * starProg;

                // Subtle 8 DIP side flick tails during arrival (fade softly as it settles into hold!)
                double tailAlpha = Math.Sin(starProg * Math.PI) * 0.78;
                if (tailAlpha > 0.02)
                {
                    double tailLen = 8.0 * starProg;
                    Pen tailPen = new Pen(new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte(tailAlpha * 255.0), 255, 220, 146)), 1.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                    dc.DrawLine(tailPen, new Point(bx - 3.0, by), new Point(bx - 3.0 - tailLen, by - 1.2));
                    dc.DrawLine(tailPen, new Point(bx + 3.0, by), new Point(bx + 3.0 + tailLen, by - 1.2));
                }

                // Miniature 3-petal golden lotus silhouette at base center
                double petalH = 6.6 * bloomS;
                double petalW = 4.6 * bloomS;
                StreamGeometry miniLotus = new StreamGeometry();
                using (StreamGeometryContext ctx = miniLotus.Open())
                {
                    // Center petal
                    ctx.BeginFigure(new Point(bx, by + 1.0), true, true);
                    ctx.QuadraticBezierTo(new Point(bx - petalW * 0.48, by - petalH * 0.45), new Point(bx, by - petalH), true, false);
                    ctx.QuadraticBezierTo(new Point(bx + petalW * 0.48, by - petalH * 0.45), new Point(bx, by + 1.0), true, false);
                    // Left wing petal
                    ctx.BeginFigure(new Point(bx - 0.6, by + 1.0), true, true);
                    ctx.QuadraticBezierTo(new Point(bx - petalW * 1.15, by - petalH * 0.15), new Point(bx - petalW * 1.25, by - petalH * 0.62), true, false);
                    ctx.QuadraticBezierTo(new Point(bx - petalW * 0.55, by - petalH * 0.62), new Point(bx - 0.6, by + 1.0), true, false);
                    // Right wing petal
                    ctx.BeginFigure(new Point(bx + 0.6, by + 1.0), true, true);
                    ctx.QuadraticBezierTo(new Point(bx + petalW * 0.55, by - petalH * 0.62), new Point(bx + petalW * 1.25, by - petalH * 0.62), true, false);
                    ctx.QuadraticBezierTo(new Point(bx + petalW * 1.15, by - petalH * 0.15), new Point(bx + 0.6, by + 1.0), true, false);
                }
                miniLotus.Freeze();
                SolidColorBrush lotusFill = new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte((0.86 * starProg) * 255.0), 255, 228, 152));
                Pen lotusRim = new Pen(new SolidColorBrush(Color.FromArgb(BtthPalette.ClampByte((0.92 * starProg) * 255.0), 255, 248, 220)), 0.7);
                dc.DrawGeometry(lotusFill, lotusRim, miniLotus);

                // Bright 2 DIP golden core gem
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(245, 255, 248, 220)), null, new Point(bx, by - 0.8), 1.9 * bloomS, 1.9 * bloomS);
            }

            dc.Pop();
        }

        private static StreamGeometry BuildSymmetricCradleArcs(double cx, double cy, double rx, double ry, double halfSweepRad)
        {
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                const int steps = 16;
                // Left arc: from bottom-center (PI/2 + 0.08) sweeping counter-clockwise upward to PI/2 + halfSweep
                double aStartL = Math.PI * 0.5 + 0.06;
                double aEndL = Math.PI * 0.5 + halfSweepRad;
                if (aEndL > aStartL)
                {
                    ctx.BeginFigure(new Point(cx + Math.Cos(aStartL) * rx, cy + Math.Sin(aStartL) * ry), false, false);
                    for (int i = 1; i <= steps; i++)
                    {
                        double ang = aStartL + (aEndL - aStartL) * ((double)i / steps);
                        ctx.LineTo(new Point(cx + Math.Cos(ang) * rx, cy + Math.Sin(ang) * ry), true, false);
                    }
                }
                // Right arc: from bottom-center (PI/2 - 0.08) sweeping clockwise upward to PI/2 - halfSweep
                double aStartR = Math.PI * 0.5 - 0.06;
                double aEndR = Math.PI * 0.5 - halfSweepRad;
                if (aStartR > aEndR)
                {
                    ctx.BeginFigure(new Point(cx + Math.Cos(aStartR) * rx, cy + Math.Sin(aStartR) * ry), false, false);
                    for (int i = 1; i <= steps; i++)
                    {
                        double ang = aStartR + (aEndR - aStartR) * ((double)i / steps);
                        ctx.LineTo(new Point(cx + Math.Cos(ang) * rx, cy + Math.Sin(ang) * ry), true, false);
                    }
                }
            }
            sg.Freeze();
            return sg;
        }
    }
}
