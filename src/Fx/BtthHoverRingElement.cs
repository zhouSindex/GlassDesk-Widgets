using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace GlassDesk
{
    /// <summary>
    /// Sleek pure-flame hover &amp; keyboard-focus halo ring for the BTTH Flame Lotus theme,
    /// mounted uniformly across Conveyor icon slots, 9-dot Launchpad button, AllIconsPopupWindow tiles,
    /// and FileBoxWindow file/folder cards:
    /// - Zero idle presence and zero idle CPU when not hovered/focused
    /// - Multi-pass flowing 4-color fused heterofire rounded flame frame (clean, zero cluttered brackets/wings)
    /// - Bottom-center glowing miniature 3-petal heterofire lotus + 4-point star glint
    /// - Delicate rising heterofire micro-embers + crisp click-burst ember flash!
    /// </summary>
    public sealed class BtthHoverRingElement : FrameworkElement
    {
        private bool _targetActive = false;
        private double _enterSec = 0.0;
        private double _elapsed = 0.0;
        private double _alpha = 0.0;
        private bool _reducedMotion = false;

        // Crisp 0.42s click spark burst (works independently even if cursor leaves right after click)
        private bool _burstActive = false;
        private double _burstSec = 0.0;

        private DispatcherTimer _timer;
        private Stopwatch _sw;
        private double _lastSec = 0.0;

        private static readonly double[] SparkSeedsA = new double[] { 0.11, 0.24, 0.37, 0.48, 0.62, 0.74, 0.85, 0.93, 0.19, 0.56, 0.31, 0.79 };
        private static readonly double[] SparkSeedsB = new double[] { 0.72, 0.31, 0.89, 0.18, 0.54, 0.95, 0.41, 0.67, 0.27, 0.83, 0.61, 0.14 };

        public BtthHoverRingElement()
        {
            IsHitTestVisible = false;
            Visibility = Visibility.Collapsed;
        }

        public void SetActive(bool active, bool reducedMotion)
        {
            _reducedMotion = reducedMotion;
            if (_targetActive == active && !active && _alpha <= 0.001 && !_burstActive)
            {
                return;
            }
            _targetActive = active;
            if (active)
            {
                Visibility = Visibility.Visible;
                if (_reducedMotion)
                {
                    _enterSec = 0.26;
                    _alpha = 1.0;
                    if (!_burstActive) StopTimer();
                    InvalidateVisual();
                    return;
                }
                if (_alpha <= 0.05) _enterSec = 0.0;
                EnsureTimerRunning();
            }
            else
            {
                if ((_reducedMotion || _alpha <= 0.01) && !_burstActive)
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

        public void TriggerClickBurst()
        {
            if (_reducedMotion) return;
            _burstActive = true;
            _burstSec = 0.0;
            Visibility = Visibility.Visible;
            EnsureTimerRunning();
        }

        private void EnsureTimerRunning()
        {
            if (_timer == null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Render);
                _timer.Interval = TimeSpan.FromMilliseconds(32); // Smooth 30 Hz while hovered/bursting
                _timer.Tick += OnTick;
            }
            if (_sw == null) _sw = Stopwatch.StartNew();
            if (!_timer.IsEnabled)
            {
                _lastSec = _sw.Elapsed.TotalSeconds;
                _timer.Start();
            }
            InvalidateVisual();
        }

        private void StopTimer()
        {
            if (_timer != null && _timer.IsEnabled) _timer.Stop();
        }

        private void OnTick(object sender, EventArgs e)
        {
            double now = (_sw != null) ? _sw.Elapsed.TotalSeconds : (_lastSec + 0.032);
            double dt = Math.Max(0.008, Math.Min(0.06, now - _lastSec));
            _lastSec = now;
            _elapsed += dt;

            if (_burstActive)
            {
                _burstSec += dt;
                if (_burstSec >= 0.42)
                {
                    _burstActive = false;
                    _burstSec = 0.0;
                }
            }

            if (_targetActive)
            {
                _enterSec = Math.Min(0.28, _enterSec + dt);
                _alpha = Math.Min(1.0, _alpha + dt / 0.11);
                InvalidateVisual();
                if (_reducedMotion && !_burstActive) StopTimer();
            }
            else
            {
                _alpha = Math.Max(0.0, _alpha - dt / 0.14);
                InvalidateVisual();
                if (_alpha <= 0.001 && !_burstActive)
                {
                    _enterSec = 0.0;
                    StopTimer();
                    Visibility = Visibility.Collapsed;
                }
            }
        }

        private static byte ClampByte(double v)
        {
            if (v <= 0.0) return 0;
            if (v >= 255.0) return 255;
            return (byte)Math.Round(v);
        }

        private static Pen MakePen(Brush b, double t)
        {
            Pen p = new Pen(b, t);
            p.StartLineCap = PenLineCap.Round;
            p.EndLineCap = PenLineCap.Round;
            p.LineJoin = PenLineJoin.Round;
            p.Freeze();
            return p;
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (_alpha <= 0.005 && !_burstActive) return;

            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 20.0 || h < 20.0) return;

            double cr = Math.Max(9.0, Math.Min(13.0, Math.Min(w, h) * 0.22));
            Rect r = new Rect(0.0, 0.0, w, h);
            double t = _reducedMotion ? 0.0 : _elapsed;
            double phase = t * 0.22;

            if (_alpha > 0.005)
            {
                double enterEase = BtthPolarArt.Smooth(0.0, 0.24, _enterSec);
                double pulse = _reducedMotion ? 1.0 : (0.90 + 0.10 * Math.Sin(t * 3.4));
                dc.PushOpacity(_alpha);

                // 1. Soft 4-color heterofire radial ambient glow illuminating behind the hovered tile
                RadialGradientBrush backGlow = new RadialGradientBrush
                {
                    Center = new Point(0.5, 0.56),
                    GradientOrigin = new Point(0.5, 0.78),
                    RadiusX = 0.80,
                    RadiusY = 0.80
                };
                backGlow.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.78, 108), 0.00));
                backGlow.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.36, 48), 0.58));
                backGlow.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.04, 18), 1.00));
                backGlow.Freeze();
                dc.DrawRoundedRectangle(backGlow, null, r, cr, cr);

                // 2. Multi-pass sleek flowing 4-color fused heterofire rounded flame frame (zero brackets/wings!)
                LinearGradientBrush outerGrad = BuildFlowGrad(phase, ClampByte(86.0 * pulse), 0.0, 0.0, 1.0, 1.0);
                LinearGradientBrush midGrad = BuildFlowGrad(phase + 0.12, ClampByte(176.0 * pulse), 1.0, 0.0, 0.0, 1.0);
                LinearGradientBrush coreGrad = BuildFlowGrad(phase + 0.24, 246, 0.0, 1.0, 1.0, 0.0);

                dc.DrawRoundedRectangle(null, MakePen(outerGrad, 5.8), r, cr, cr);
                dc.DrawRoundedRectangle(null, MakePen(midGrad, 2.7), r, cr, cr);
                dc.DrawRoundedRectangle(null, MakePen(coreGrad, 1.35), r, cr, cr);

                // Delicate recessed warm-white crystal bevel
                Rect rIn = new Rect(2.4, 2.4, Math.Max(4.0, w - 4.8), Math.Max(4.0, h - 4.8));
                double crIn = Math.Max(6.0, cr - 2.2);
                SolidColorBrush bevelBr = new SolidColorBrush(Color.FromArgb(105, 255, 244, 218));
                bevelBr.Freeze();
                dc.DrawRoundedRectangle(null, MakePen(bevelBr, 0.65), rIn, crIn, crIn);

                // 3. Bottom-center miniature blazing 异火莲心星芒 (mini 3-petal heterofire lotus + 4-point star glint!)
                double cx = w * 0.5;
                double by = h + 0.2;
                double starScale = (0.55 + 0.45 * enterEase) * pulse;
                double miniR = Math.Max(5.2, Math.Min(8.8, Math.Min(w, h) * 0.115)) * starScale;

                BtthFlameBorderRenderer.DrawMiniCornerLotusEmblem(dc, cx, by - 1.2, miniR, phase + 0.05, 0.96);

                double glintR = Math.Max(6.5, Math.Min(12.5, Math.Min(w, h) * 0.145)) * starScale;
                Color rimStarC = BtthPalette.SampleHeterofireColor(phase + 0.74, 228);
                StarryThemeRenderer.DrawFourPointStar(dc, cx, by - 0.5, glintR * 0.76, glintR * 1.02, 0.22,
                    Color.FromArgb(255, 255, 252, 236), rimStarC, 0.0, true);

                // 4. Rising delicate heterofire micro-embers along bottom & side rim while hovered
                if (!_reducedMotion)
                {
                    for (int i = 0; i < 8; i++)
                    {
                        double spd = 0.72 + 0.55 * SparkSeedsA[i];
                        double life = (SparkSeedsB[i] + t * spd) % 1.0;
                        double fade = Math.Sin(Math.PI * life);
                        if (fade <= 0.05) continue;

                        double lane = (SparkSeedsA[i] - 0.5) * 2.0; // -1..1 across bottom/sides
                        double sx = cx + lane * (w * 0.46) + Math.Sin(t * 3.4 + i * 2.1) * 3.2;
                        double sy = by - life * (h * 0.46 + 8.0 * SparkSeedsB[i]) - Math.Abs(lane) * 4.5;
                        double sr = (0.85 + 0.95 * SparkSeedsB[i]) * (0.55 + 0.45 * (1.0 - life));
                        Color ec = BtthPalette.SampleHeterofireColor(phase + SparkSeedsA[i] + life * 0.35, ClampByte(235.0 * fade));

                        if (sr >= 1.25)
                        {
                            RadialGradientBrush halo = new RadialGradientBrush(
                                Color.FromArgb(ClampByte(120.0 * fade), ec.R, ec.G, ec.B),
                                Color.FromArgb(0, ec.R, ec.G, ec.B));
                            halo.Freeze();
                            dc.DrawEllipse(halo, null, new Point(sx, sy), sr * 2.6, sr * 2.6);
                        }
                        SolidColorBrush eb = new SolidColorBrush(ec);
                        eb.Freeze();
                        dc.DrawEllipse(eb, null, new Point(sx, sy), sr, sr);
                    }
                }

                dc.Pop();
            }

            // 5. Crisp click-burst 4-color heterofire spark flash!
            if (_burstActive && !_reducedMotion)
            {
                double u = Math.Max(0.0, Math.Min(1.0, _burstSec / 0.42));
                double ease = 1.0 - Math.Pow(1.0 - u, 2.3);
                double fade = (1.0 - u) * (1.0 - u * 0.5);
                double cx = w * 0.5;
                double cy = h * 0.52;
                double maxDist = Math.Max(w, h) * 0.58;

                for (int i = 0; i < 12; i++)
                {
                    double ang = (i / 12.0) * Math.PI * 2.0 + SparkSeedsA[i] * 0.5;
                    double dist = (6.0 + maxDist * (0.55 + 0.45 * SparkSeedsB[i])) * ease;
                    double px = cx + Math.Cos(ang) * dist;
                    double py = cy + Math.Sin(ang) * dist - 8.0 * ease;
                    double sr = (1.2 + 1.4 * SparkSeedsB[i]) * (1.0 - 0.45 * u);
                    Color bc = BtthPalette.SampleHeterofireColor(phase + i / 12.0 + u * 0.3, ClampByte(245.0 * fade));
                    SolidColorBrush br = new SolidColorBrush(bc);
                    br.Freeze();
                    dc.DrawEllipse(br, null, new Point(px, py), sr, sr);
                }
            }
        }

        private static LinearGradientBrush BuildFlowGrad(double phase, byte alpha, double x0, double y0, double x1, double y1)
        {
            LinearGradientBrush br = new LinearGradientBrush
            {
                StartPoint = new Point(x0, y0),
                EndPoint = new Point(x1, y1)
            };
            br.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.00, alpha), 0.00));
            br.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.26, alpha), 0.28));
            br.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.52, alpha), 0.56));
            br.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.78, alpha), 0.82));
            br.GradientStops.Add(new GradientStop(BtthPalette.SampleHeterofireColor(phase + 0.96, alpha), 1.00));
            br.Freeze();
            return br;
        }
    }
}
