using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace GlassDesk
{
    /// <summary>
    /// Reference-faithful golden elliptical orbit halo, glowing flame droplet hover effect,
    /// and persistent single-active-slot golden cradle selected arc (Section 05.3):
    /// - Strictly zero idle CPU when settled (neither hovering, bursting, nor transitioning)
    /// - Hover: tilted golden orbit ring + molten-gold teardrop ember + rising dual-flame sparks
    /// - Selected (most-recently-activated slot, max 1 on screen): two symmetric 85 deg lower golden
    ///   cradle arcs (rx = 0.57w, ry = 0.42h, cy shifted +0.18h, stroke 1.25 DIP), 160ms enter ->
    ///   160ms bottom glint settle to steady A = 0.45 (timer stops!), 140ms fade-out on switch
    /// - Clipped strictly to its slot cell beneath icon, label, and focus frame (IsHitTestVisible=false).
    /// </summary>
    public sealed class BtthHoverRingElement : FrameworkElement
    {
        private bool _targetActive = false;
        private double _enterSec = 0.0;
        private double _elapsed = 0.0;
        private double _alpha = 0.0;
        private bool _reducedMotion = false;

        // Selected cradle arc state (Section 05.3)
        private bool _selected = false;
        private double _selectedSec = 0.0;
        private double _selectedAlpha = 0.0;
        private double _iconSizeDip = 40.0;
        private bool _hideNames = false;

        private bool _burstActive = false;
        private double _burstSec = 0.0;

        private DispatcherTimer _timer;
        private Stopwatch _sw;
        private double _lastSec = 0.0;

        private static readonly double[] SparkSeedsA = new double[] { 0.11, 0.24, 0.37, 0.48, 0.62, 0.74, 0.85, 0.93, 0.19, 0.56, 0.31, 0.79 };
        private static readonly double[] SparkSeedsB = new double[] { 0.72, 0.31, 0.89, 0.18, 0.54, 0.95, 0.41, 0.67, 0.27, 0.83, 0.61, 0.14 };

        public bool IsSelected { get { return _selected; } }
        public double SelectedAlpha { get { return _selectedAlpha; } }

        public BtthHoverRingElement()
        {
            IsHitTestVisible = false;
            ClipToBounds = true;
            Visibility = Visibility.Collapsed;
        }

        public void SetIconMetrics(double iconSizeDip, bool hideNames)
        {
            _iconSizeDip = Math.Max(20.0, Math.Min(96.0, iconSizeDip));
            _hideNames = hideNames;
        }

        public void SetSelected(bool selected, bool reducedMotion)
        {
            _reducedMotion = reducedMotion;
            if (_selected == selected)
            {
                if (selected && _reducedMotion && Math.Abs(_selectedAlpha - 0.45) > 0.01)
                {
                    _selectedAlpha = 0.45;
                    _selectedSec = 0.32;
                    Visibility = Visibility.Visible;
                    InvalidateVisual();
                }
                return;
            }
            _selected = selected;
            if (selected)
            {
                Visibility = Visibility.Visible;
                if (_reducedMotion)
                {
                    _selectedSec = 0.32;
                    _selectedAlpha = 0.45;
                    StopTimerIfIdle();
                    InvalidateVisual();
                    return;
                }
                _selectedSec = 0.0;
                EnsureTimerRunning();
            }
            else
            {
                if (_reducedMotion || _selectedAlpha <= 0.005)
                {
                    _selectedAlpha = 0.0;
                    _selectedSec = 0.0;
                    StopTimerIfIdle();
                    UpdateCollapsedIfFullyIdle();
                    InvalidateVisual();
                    return;
                }
                EnsureTimerRunning();
            }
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
                    _enterSec = 0.24;
                    _alpha = 1.0;
                    StopTimerIfIdle();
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
                    StopTimerIfIdle();
                    UpdateCollapsedIfFullyIdle();
                    InvalidateVisual();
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

        private bool NeedsAnimationTick()
        {
            if (_burstActive && !_reducedMotion) return true;
            if (_targetActive && !_reducedMotion) return true;
            if (!_targetActive && _alpha > 0.001) return true;
            if (_selected && !_reducedMotion && _selectedSec < 0.32) return true;
            if (!_selected && _selectedAlpha > 0.001) return true;
            return false;
        }

        private void UpdateCollapsedIfFullyIdle()
        {
            if (_alpha <= 0.001 && _selectedAlpha <= 0.001 && !_burstActive && !_targetActive && !_selected)
            {
                Visibility = Visibility.Collapsed;
            }
        }

        private void StopTimerIfIdle()
        {
            if (!NeedsAnimationTick())
            {
                StopTimer();
            }
        }

        private void EnsureTimerRunning()
        {
            if (_timer == null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Render);
                _timer.Interval = TimeSpan.FromMilliseconds(32);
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
                if (_burstSec >= 0.38)
                {
                    _burstActive = false;
                    _burstSec = 0.0;
                }
            }

            if (_targetActive)
            {
                _enterSec = Math.Min(0.24, _enterSec + dt);
                _alpha = Math.Min(1.0, _alpha + dt / 0.11);
            }
            else if (_alpha > 0.0)
            {
                _alpha = Math.Max(0.0, _alpha - dt / 0.14);
                if (_alpha <= 0.001)
                {
                    _alpha = 0.0;
                    _enterSec = 0.0;
                }
            }

            // Section 05.3: Selected arc timing: 160ms enter -> 160ms glint settle to A=0.45; 140ms fade-out
            if (_selected)
            {
                if (_reducedMotion)
                {
                    _selectedSec = 0.32;
                    _selectedAlpha = 0.45;
                }
                else
                {
                    _selectedSec = Math.Min(0.32, _selectedSec + dt);
                    if (_selectedSec <= 0.16)
                    {
                        double u = BtthPolarArt.Smooth(0.0, 0.16, _selectedSec);
                        _selectedAlpha = 0.72 * u;
                    }
                    else
                    {
                        double u = BtthPolarArt.Smooth(0.16, 0.32, _selectedSec);
                        _selectedAlpha = 0.72 + (0.45 - 0.72) * u;
                    }
                }
            }
            else if (_selectedAlpha > 0.0)
            {
                _selectedAlpha = Math.Max(0.0, _selectedAlpha - (0.45 * dt / 0.14));
                if (_selectedAlpha <= 0.001)
                {
                    _selectedAlpha = 0.0;
                    _selectedSec = 0.0;
                }
            }

            InvalidateVisual();

            if (!NeedsAnimationTick())
            {
                StopTimer();
                UpdateCollapsedIfFullyIdle();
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

        private static StreamGeometry BuildEllipticalArc(double cx, double cy, double rx, double ry, double startDeg, double endDeg)
        {
            double a0 = startDeg * Math.PI / 180.0;
            double a1 = endDeg * Math.PI / 180.0;
            Point p0 = new Point(cx + Math.Cos(a0) * rx, cy + Math.Sin(a0) * ry);
            Point p1 = new Point(cx + Math.Cos(a1) * rx, cy + Math.Sin(a1) * ry);
            bool isLarge = Math.Abs(endDeg - startDeg) > 180.0;

            StreamGeometry geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(p0, false, false);
                ctx.ArcTo(p1, new Size(rx, ry), 0.0, isLarge, SweepDirection.Clockwise, true, false);
            }
            geo.Freeze();
            return geo;
        }

        private void DrawSelectedCradleArcs(DrawingContext dc, double w, double h)
        {
            if (_selectedAlpha <= 0.004) return;

            double cx = w * 0.5;
            double iconRef = Math.Min(Math.Min(w, h) * 0.78, Math.Max(22.0, _iconSizeDip));
            double iconCenterY = _hideNames ? (h * 0.48) : (h * 0.40);

            // Section 05.3 exact geometry:
            // Center aligned with icon, shifted down +0.18 * iconH; semi-axes 0.57w & 0.42h; two symmetric 85 deg lower arcs; stroke 1.25 DIP
            double rx = Math.Min(w * 0.48, 0.57 * iconRef);
            double ry = Math.Min(h * 0.34, 0.42 * iconRef);
            double cy = Math.Min(h - ry - 2.5, iconCenterY + 0.18 * iconRef);

            // Subtle sweep-in during first 160ms
            double sweepFrac = _selected ? BtthPolarArt.Smooth(0.0, 0.16, _selectedSec) : 1.0;
            double spanDeg = 85.0 * (0.35 + 0.65 * sweepFrac);
            double rightStart = 87.5 - spanDeg;
            double rightEnd = 87.5;
            double leftStart = 92.5;
            double leftEnd = 92.5 + spanDeg;

            // If also hovered, softly brighten the cradle backing
            double hoverLift = (_alpha > 0.01) ? (1.0 + 0.25 * _alpha) : 1.0;
            double effA = Math.Min(0.88, _selectedAlpha * hoverLift);

            dc.PushOpacity(effA);

            // Two symmetric 85 deg lower golden cradle arcs
            StreamGeometry rightArc = BuildEllipticalArc(cx, cy, rx, ry, rightStart, rightEnd);
            StreamGeometry leftArc = BuildEllipticalArc(cx, cy, rx, ry, leftStart, leftEnd);

            LinearGradientBrush haloBr = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            haloBr.GradientStops.Add(new GradientStop(Color.FromArgb(95, 92, 198, 240), 0.0));
            haloBr.GradientStops.Add(new GradientStop(Color.FromArgb(148, 255, 196, 98), 0.5));
            haloBr.GradientStops.Add(new GradientStop(Color.FromArgb(95, 246, 114, 62), 1.0));
            haloBr.Freeze();
            Pen haloPen = MakePen(haloBr, 3.2);
            dc.DrawGeometry(null, haloPen, rightArc);
            dc.DrawGeometry(null, haloPen, leftArc);

            LinearGradientBrush coreBr = new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5) };
            coreBr.GradientStops.Add(new GradientStop(Color.FromArgb(208, 178, 232, 252), 0.0));
            coreBr.GradientStops.Add(new GradientStop(Color.FromArgb(255, 255, 228, 158), 0.5));
            coreBr.GradientStops.Add(new GradientStop(Color.FromArgb(208, 255, 168, 110), 1.0));
            coreBr.Freeze();
            Pen corePen = MakePen(coreBr, 1.25);
            dc.DrawGeometry(null, corePen, rightArc);
            dc.DrawGeometry(null, corePen, leftArc);

            // Bottom nadir glint during 0.10..0.32s enter-settle + subtle steady pinpoint anchor
            double glintPulse = 0.0;
            if (_selected && !_reducedMotion && _selectedSec > 0.06 && _selectedSec < 0.32)
            {
                double u = (_selectedSec - 0.06) / 0.26;
                glintPulse = Math.Sin(Math.PI * Math.Max(0.0, Math.Min(1.0, u)));
            }
            Point nadirPt = new Point(cx, cy + ry);
            if (glintPulse > 0.02)
            {
                RadialGradientBrush gHalo = new RadialGradientBrush(
                    Color.FromArgb(ClampByte(235.0 * glintPulse), 255, 244, 196),
                    Color.FromArgb(0, 255, 166, 62));
                gHalo.Freeze();
                dc.DrawEllipse(gHalo, null, nadirPt, 7.5 * glintPulse, 4.0 * glintPulse);

                // Section 08 Focus role: up to 4 tiny golden sparks near arc tips during enter glint
                for (int i = 0; i < 4; i++)
                {
                    double side = (i < 2) ? -1.0 : 1.0;
                    double age = Math.Max(0.0, Math.Min(1.0, (_selectedSec - 0.08 - (i % 2) * 0.04) / 0.20));
                    if (age <= 0.0 || age >= 1.0) continue;
                    double j = (1.0 - age) * (1.0 - age);
                    double fx = cx + side * rx * (0.86 + 0.14 * (i % 2)) + side * 6.0 * age;
                    double fy = cy + ry * 0.22 - 7.5 * age;
                    SolidColorBrush fBr = new SolidColorBrush(Color.FromArgb(ClampByte(165.0 * j), 255, 224, 138));
                    fBr.Freeze();
                    dc.DrawEllipse(fBr, null, new Point(fx, fy), 1.35 * (0.6 + 0.4 * j), 1.35 * (0.6 + 0.4 * j));
                }
            }
            SolidColorBrush nadirCore = new SolidColorBrush(Color.FromArgb(ClampByte(180.0 + 75.0 * glintPulse), 255, 244, 206));
            nadirCore.Freeze();
            dc.DrawEllipse(nadirCore, null, nadirPt, 1.4 + 0.8 * glintPulse, 1.4 + 0.8 * glintPulse);

            dc.Pop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (_alpha <= 0.005 && _selectedAlpha <= 0.004 && !_burstActive) return;

            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 20.0 || h < 20.0) return;

            double cx = w * 0.5;
            double t = _reducedMotion ? 0.0 : _elapsed;

            // 0. Selected icon lower golden cradle arcs (beneath icon, label, and hover ring)
            DrawSelectedCradleArcs(dc, w, h);

            if (_alpha > 0.005)
            {
                double enter = BtthPolarArt.Smooth(0.0, 0.20, _enterSec);
                double pulse = _reducedMotion ? 1.0 : (0.92 + 0.08 * Math.Sin(t * 3.0));

                // Exact placement matching hovered Edge icon in reference image:
                // Horizontal perspective-tilted golden orbit ring right around bottom of icon + glowing flame droplet underneath!
                double orbitY = h * 0.68;
                double rx = Math.Min(w * 0.43, Math.Max(18.0, w * 0.38)) * (0.72 + 0.28 * enter);
                double ry = Math.Min(h * 0.12, Math.Max(5.0, rx * 0.25));

                dc.PushOpacity(_alpha);

                // 1. Whisper-soft warm-gold ambient reflection on smoked glass beneath the hovered icon
                RadialGradientBrush backLift = new RadialGradientBrush
                {
                    Center = new Point(0.5, 0.55),
                    GradientOrigin = new Point(0.5, 0.65),
                    RadiusX = 0.68,
                    RadiusY = 0.65
                };
                backLift.GradientStops.Add(new GradientStop(Color.FromArgb(46, 255, 198, 92), 0.00));
                backLift.GradientStops.Add(new GradientStop(Color.FromArgb(18, 255, 132, 42), 0.55));
                backLift.GradientStops.Add(new GradientStop(Color.FromArgb(0, 64, 152, 255), 1.00));
                backLift.Freeze();
                dc.DrawEllipse(backLift, null, new Point(cx, orbitY + 1.5), rx * 1.18, ry * 2.4);

                // 2. Perspective-tilted golden elliptical orbit ring (rear half subtly softer, front half crisp luminous gold!)
                LinearGradientBrush ringHaloGrad = new LinearGradientBrush
                {
                    StartPoint = new Point(0.5, 0.0),
                    EndPoint = new Point(0.5, 1.0)
                };
                ringHaloGrad.GradientStops.Add(new GradientStop(Color.FromArgb(ClampByte(32.0 * pulse), 255, 198, 104), 0.00));
                ringHaloGrad.GradientStops.Add(new GradientStop(Color.FromArgb(ClampByte(92.0 * pulse), 255, 168, 62), 0.65));
                ringHaloGrad.GradientStops.Add(new GradientStop(Color.FromArgb(ClampByte(126.0 * pulse), 255, 214, 118), 1.00));
                ringHaloGrad.Freeze();

                LinearGradientBrush ringCoreGrad = new LinearGradientBrush
                {
                    StartPoint = new Point(0.5, 0.0),
                    EndPoint = new Point(0.5, 1.0)
                };
                ringCoreGrad.GradientStops.Add(new GradientStop(Color.FromArgb(ClampByte(78.0 * pulse), 255, 224, 162), 0.00));
                ringCoreGrad.GradientStops.Add(new GradientStop(Color.FromArgb(ClampByte(218.0 * pulse), 255, 214, 128), 0.55));
                ringCoreGrad.GradientStops.Add(new GradientStop(Color.FromArgb(ClampByte(252.0 * pulse), 255, 244, 204), 1.00));
                ringCoreGrad.Freeze();

                dc.DrawEllipse(null, MakePen(ringHaloGrad, 3.4), new Point(cx, orbitY), rx, ry);
                dc.DrawEllipse(null, MakePen(ringCoreGrad, 1.05), new Point(cx, orbitY), rx, ry);

                // Subtle secondary outer hairline gold shimmer hugging front-bottom edge
                LinearGradientBrush outerFine = new LinearGradientBrush
                {
                    StartPoint = new Point(0.0, 0.5),
                    EndPoint = new Point(1.0, 0.5)
                };
                outerFine.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 186, 84), 0.00));
                outerFine.GradientStops.Add(new GradientStop(Color.FromArgb(ClampByte(110.0 * pulse), 255, 218, 134), 0.50));
                outerFine.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 186, 84), 1.00));
                outerFine.Freeze();
                dc.DrawEllipse(null, MakePen(outerFine, 0.65), new Point(cx, orbitY + 0.6), rx * 1.09, ry * 1.15);

                // Delicate tiny orbiting golden starlight bead gliding gently along the ring
                if (!_reducedMotion)
                {
                    double ang = t * 1.9 + 0.85;
                    double bx = cx + Math.Cos(ang) * rx;
                    double by = orbitY + Math.Sin(ang) * ry;
                    double frontWeight = 0.45 + 0.55 * ((Math.Sin(ang) + 1.0) * 0.5);
                    RadialGradientBrush beadHalo = new RadialGradientBrush(
                        Color.FromArgb(ClampByte(175.0 * frontWeight), 255, 224, 132),
                        Color.FromArgb(0, 255, 152, 48));
                    beadHalo.Freeze();
                    dc.DrawEllipse(beadHalo, null, new Point(bx, by), 4.2, 4.2);
                    SolidColorBrush beadCore = new SolidColorBrush(Color.FromArgb(ClampByte(245.0 * frontWeight), 255, 252, 232));
                    beadCore.Freeze();
                    dc.DrawEllipse(beadCore, null, new Point(bx, by), 1.35, 1.35);
                }

                // 3. Signature glowing molten-gold flame droplet directly beneath front-center of the orbit ring!
                double dropX = cx;
                double dropY = Math.Min(h - 3.5, orbitY + ry + 4.8);
                double dropScale = (0.55 + 0.45 * enter) * pulse;
                double dropR = 3.2 * dropScale;

                RadialGradientBrush dropGlow = new RadialGradientBrush
                {
                    Center = new Point(0.5, 0.5),
                    GradientOrigin = new Point(0.5, 0.5),
                    RadiusX = 0.5,
                    RadiusY = 0.5
                };
                dropGlow.GradientStops.Add(new GradientStop(Color.FromArgb(ClampByte(210.0 * pulse), 255, 198, 86), 0.00));
                dropGlow.GradientStops.Add(new GradientStop(Color.FromArgb(ClampByte(115.0 * pulse), 255, 124, 34), 0.45));
                dropGlow.GradientStops.Add(new GradientStop(Color.FromArgb(0, 255, 96, 20), 1.00));
                dropGlow.Freeze();
                dc.DrawEllipse(dropGlow, null, new Point(dropX, dropY), dropR * 3.6, dropR * 2.8);

                StreamGeometry dropGeo = new StreamGeometry();
                using (StreamGeometryContext ctx = dropGeo.Open())
                {
                    ctx.BeginFigure(new Point(dropX, dropY - dropR * 1.45), true, true);
                    ctx.QuadraticBezierTo(new Point(dropX + dropR * 1.05, dropY + dropR * 0.25), new Point(dropX, dropY + dropR * 1.05), true, false);
                    ctx.QuadraticBezierTo(new Point(dropX - dropR * 1.05, dropY + dropR * 0.25), new Point(dropX, dropY - dropR * 1.45), true, false);
                }
                dropGeo.Freeze();
                LinearGradientBrush dropFill = new LinearGradientBrush
                {
                    StartPoint = new Point(0.5, 0.0),
                    EndPoint = new Point(0.5, 1.0)
                };
                dropFill.GradientStops.Add(new GradientStop(Color.FromArgb(255, 255, 248, 212), 0.00));
                dropFill.GradientStops.Add(new GradientStop(Color.FromArgb(255, 255, 186, 68), 0.58));
                dropFill.GradientStops.Add(new GradientStop(Color.FromArgb(240, 255, 118, 32), 1.00));
                dropFill.Freeze();
                dc.DrawGeometry(dropFill, null, dropGeo);

                SolidColorBrush hotPt = new SolidColorBrush(Color.FromArgb(250, 255, 254, 238));
                hotPt.Freeze();
                dc.DrawEllipse(hotPt, null, new Point(dropX, dropY + dropR * 0.12), Math.Max(0.9, dropR * 0.42), Math.Max(0.9, dropR * 0.42));

                // 4. Lively rising Cyan-Blue, Crimson-Red & Molten-Gold sparks around the hovered icon!
                if (!_reducedMotion)
                {
                    for (int i = 0; i < 10; i++)
                    {
                        double life = (SparkSeedsB[i] + t * (0.85 + 0.55 * SparkSeedsA[i])) % 1.0;
                        double fade = Math.Sin(Math.PI * life);
                        if (fade <= 0.06) continue;
                        double lane = (SparkSeedsA[i] - 0.5) * 2.0;
                        double sx = cx + lane * rx * 0.92 + Math.Sin(t * 4.2 + i * 2.1 + life * 5.0) * 3.2;
                        double sy = orbitY - life * (h * 0.52);
                        double sr = (0.95 + 0.95 * SparkSeedsB[i]) * (0.5 + 0.5 * (1.0 - life));
                        Color ec = BtthDynamicFlameEngine.SampleDualFlameColor((lane + 1.0) * 0.5, 0.72, ClampByte(235.0 * fade));
                        if (sr >= 1.3)
                        {
                            RadialGradientBrush eh = new RadialGradientBrush(
                                Color.FromArgb(ClampByte(120.0 * fade), ec.R, ec.G, ec.B),
                                Color.FromArgb(0, ec.R, ec.G, ec.B));
                            eh.Freeze();
                            dc.DrawEllipse(eh, null, new Point(sx, sy), sr * 2.6, sr * 2.6);
                        }
                        SolidColorBrush eb = new SolidColorBrush(ec);
                        eb.Freeze();
                        dc.DrawEllipse(eb, null, new Point(sx, sy), sr, sr);
                    }
                }

                dc.Pop();
            }

            // 5. Crisp click-burst molten-gold & ice-blue sparks!
            if (_burstActive && !_reducedMotion)
            {
                double u = Math.Max(0.0, Math.Min(1.0, _burstSec / 0.38));
                double ease = 1.0 - Math.Pow(1.0 - u, 2.3);
                double fade = (1.0 - u) * (1.0 - u * 0.45);
                double cy = h * 0.62;
                double maxDist = Math.Max(w, h) * 0.52;

                for (int i = 0; i < 12; i++)
                {
                    double ang = (i / 12.0) * Math.PI * 2.0 + SparkSeedsA[i] * 0.4;
                    double dist = (5.0 + maxDist * (0.58 + 0.48 * SparkSeedsB[i])) * ease;
                    double px = cx + Math.Cos(ang) * dist;
                    double py = cy + Math.Sin(ang) * dist * 0.76 - 9.0 * ease;
                    double sr = (1.25 + 1.35 * SparkSeedsB[i]) * (1.0 - 0.45 * u);
                    Color bc = BtthDynamicFlameEngine.SampleDualFlameColor((Math.Cos(ang) + 1.0) * 0.5, 0.72, ClampByte(248.0 * fade));
                    SolidColorBrush br = new SolidColorBrush(bc);
                    br.Freeze();
                    dc.DrawEllipse(br, null, new Point(px, py), sr, sr);
                }
            }
        }
    }
}
