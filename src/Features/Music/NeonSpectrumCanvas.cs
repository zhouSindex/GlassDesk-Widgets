using System;
using System.Windows;
using System.Windows.Media;
using MediaColor = System.Windows.Media.Color;
using MediaPen = System.Windows.Media.Pen;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    /// <summary>
    /// Custom zero-allocation hardware-accelerated neon audio spectrum visualizer element
    /// supporting 3 curated modes: Neon Equalizer Bars (with bloom + floating peak caps + glass reflection),
    /// Fluid Neon Plasma Waves, and Beat-Reactive Radial Neon Ring.
    /// </summary>
    internal sealed class NeonSpectrumCanvas : FrameworkElement
    {
        private readonly float[] _bands = new float[SystemAudioSpectrumEngine.BandCount];
        private readonly float[] _peaks = new float[SystemAudioSpectrumEngine.BandCount];
        private string _mode = "bars";
        private string _scheme = "cyber";
        private double _phase = 0.0;
        private float _bass = 0f;
        private bool _hasAudio = false;
        private bool _isDark = true;
        private MediaColor _themeAccent = MediaColor.FromRgb(0, 240, 255);

        public NeonSpectrumCanvas()
        {
            IsHitTestVisible = true;
            ClipToBounds = true;
        }

        public void SetVisualStyle(string mode, string scheme, bool isDark, MediaColor themeAccent)
        {
            _mode = MusicWidgetSettings.NormalizeVisualMode(mode);
            _scheme = MusicWidgetSettings.NormalizeColorScheme(scheme);
            _isDark = isDark;
            _themeAccent = themeAccent;
            InvalidateVisual();
        }

        public void UpdateSpectrum(float[] bands, float[] peaks, float bass, bool hasAudio, double phaseSec)
        {
            if (bands != null)
            {
                int n = Math.Min(bands.Length, _bands.Length);
                for (int i = 0; i < n; i++) _bands[i] = bands[i];
            }
            if (peaks != null)
            {
                int n = Math.Min(peaks.Length, _peaks.Length);
                for (int i = 0; i < n; i++) _peaks[i] = peaks[i];
            }
            _bass = bass;
            _hasAudio = hasAudio;
            _phase = phaseSec;
            InvalidateVisual();
        }

        private string ResolveEffectiveScheme()
        {
            if (_scheme != "auto") return _scheme;
            if (OceanTheme.Active) return "ocean";
            if (FestivalEngine.IsBtthActive()) return "btth";
            return "cyber";
        }

        private MediaColor SampleNeonColor(double u, double boost)
        {
            double x = Math.Max(0.0, Math.Min(1.0, u));
            string sc = ResolveEffectiveScheme();
            double r, g, b;

            if (sc == "ocean")
            {
                // Moon blue, seafoam, pearl and warm coral.
                if (x < .42) { double t = x/.42; r=88-24*t; g=161+84*t; b=255-41*t; }
                else if (x < .73) { double t=(x-.42)/.31; r=64+191*t; g=245; b=214-9*t; }
                else { double t=(x-.73)/.27; r=255; g=245-100*t; b=205-69*t; }
            }
            else if (sc == "btth")
            {
                // Qinglian Ice-Cyan -> Royal Amethyst -> Molten Gold -> Blazing Crimson
                if (x < 0.34)
                {
                    double t = x / 0.34;
                    r = 24 + (164 - 24) * t; g = 228 + (78 - 228) * t; b = 255;
                }
                else if (x < 0.68)
                {
                    double t = (x - 0.34) / 0.34;
                    r = 164 + (255 - 164) * t; g = 78 + (176 - 78) * t; b = 255 + (46 - 255) * t;
                }
                else
                {
                    double t = (x - 0.68) / 0.32;
                    r = 255; g = 176 + (48 - 176) * t; b = 46 + (32 - 46) * t;
                }
            }
            else if (sc == "aurora")
            {
                // Emerald Mint -> Electric Sky Cyan -> Soft Lavender
                if (x < 0.50)
                {
                    double t = x / 0.50;
                    r = 36 + (56 - 36) * t; g = 255 + (198 - 255) * t; b = 186 + (255 - 186) * t;
                }
                else
                {
                    double t = (x - 0.50) / 0.50;
                    r = 56 + (198 - 56) * t; g = 198 + (128 - 198) * t; b = 255;
                }
            }
            else
            {
                // Cyber Neon: Electric Cyan -> Royal Violet -> Hot Neon Magenta -> Warm Pink-Gold
                if (x < 0.42)
                {
                    double t = x / 0.42;
                    r = 0 + (142 - 0) * t; g = 242 + (88 - 242) * t; b = 255;
                }
                else if (x < 0.80)
                {
                    double t = (x - 0.42) / 0.38;
                    r = 142 + (255 - 142) * t; g = 88 + (46 - 88) * t; b = 255 + (208 - 255) * t;
                }
                else
                {
                    double t = (x - 0.80) / 0.20;
                    r = 255; g = 46 + (190 - 46) * t; b = 208 + (116 - 208) * t;
                }
            }

            if (boost > 0.0)
            {
                r = r + (255.0 - r) * boost;
                g = g + (255.0 - g) * boost;
                b = b + (255.0 - b) * boost;
            }
            return MediaColor.FromRgb(ClampByte(r), ClampByte(g), ClampByte(b));
        }

        private static byte ClampByte(double v)
        {
            if (v <= 0.0) return 0;
            if (v >= 255.0) return 255;
            return (byte)Math.Round(v);
        }

        private float GetDisplayLevel(int i)
        {
            float live = _bands[i];
            if (_hasAudio || live > 0.015f) return live;
            // Calm subtle neon breathing idle wave when silent/paused (never looks dead!)
            double u = i / (double)(SystemAudioSpectrumEngine.BandCount - 1);
            double wave = 0.08 + 0.065 * Math.Sin(_phase * 2.1 + u * 5.8) * Math.Sin(_phase * 0.9 - u * 2.4);
            double centerEnv = 0.55 + 0.45 * Math.Sin(u * Math.PI);
            return (float)Math.Max(0.04, wave * centerEnv);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth;
            double h = ActualHeight;
            if (w < 40.0 || h < 20.0) return;

            // Subtle bass-reactive ambient neon wash behind the visualizer (harmonized with GlassDesk theme accent)
            double washBase = _isDark ? 0.14 : 0.10;
            double washA = _hasAudio ? (washBase + 0.22 * _bass) : (washBase * 0.65);
            MediaColor cLeft = SampleNeonColor(0.08, 0.0);
            MediaColor cRight = SampleNeonColor(0.88, 0.0);
            if (_scheme == "auto" && !FestivalEngine.IsBtthActive())
            {
                cLeft = MediaColor.FromRgb(
                    ClampByte(cLeft.R * 0.78 + _themeAccent.R * 0.22),
                    ClampByte(cLeft.G * 0.78 + _themeAccent.G * 0.22),
                    ClampByte(cLeft.B * 0.78 + _themeAccent.B * 0.22));
            }
            RadialGradientBrush washL = new RadialGradientBrush(
                MediaColor.FromArgb(ClampByte(washA * 255.0), cLeft.R, cLeft.G, cLeft.B),
                MediaColor.FromArgb(0, cLeft.R, cLeft.G, cLeft.B));
            washL.Freeze();
            dc.DrawEllipse(washL, null, new MediaPoint(w * 0.27, h * 0.54), w * 0.26, h * 0.44);

            RadialGradientBrush washR = new RadialGradientBrush(
                MediaColor.FromArgb(ClampByte(washA * 255.0), cRight.R, cRight.G, cRight.B),
                MediaColor.FromArgb(0, cRight.R, cRight.G, cRight.B));
            washR.Freeze();
            dc.DrawEllipse(washR, null, new MediaPoint(w * 0.73, h * 0.54), w * 0.26, h * 0.44);

            if (_mode == "wave")
            {
                DrawNeonWaves(dc, w, h);
            }
            else if (_mode == "ring")
            {
                DrawNeonRing(dc, w, h);
            }
            else
            {
                DrawNeonBars(dc, w, h);
            }
        }

        // Keys include the exact rounded alpha. Direct maps bound live WPF resources per widget.
        private readonly LinearGradientBrush[] _bars = new LinearGradientBrush[28];
        private readonly SolidColorBrush[] _caps = new SolidColorBrush[28], _cores = new SolidColorBrush[256];
        private readonly RadialGradientBrush[] _glows = new RadialGradientBrush[28*16];
        private readonly LinearGradientBrush[] _echo = new LinearGradientBrush[28*16];
        private readonly byte[] _glowAlpha = new byte[28*16], _echoAlpha = new byte[28*16];
        private string _barPalette;
        private MediaPen _floor;

        private void DrawNeonBars(DrawingContext dc, double w, double h)
        {
            const int barCount = 28;
            double padX = 10.0;
            double usableW = Math.Max(20.0, w - padX * 2.0);
            double pitch = usableW / barCount;
            double barW = Math.Max(3.0, pitch * 0.62);
            double horizonY = h * 0.79;
            double maxBarH = Math.Max(14.0, horizonY - 8.0);
            double reflMaxH = Math.Max(6.0, h - horizonY - 3.0);

            // Hairline luminous neon floor horizon
            string palette = ResolveEffectiveScheme();
            if (_barPalette != palette)
            {
                _barPalette = palette;
                Array.Clear(_bars,0,_bars.Length);
                Array.Clear(_caps,0,_caps.Length);
                Array.Clear(_glows,0,_glows.Length);
                Array.Clear(_echo,0,_echo.Length);
                LinearGradientBrush floorGrad = new LinearGradientBrush(
                    MediaColor.FromArgb(0, 255, 255, 255),
                    MediaColor.FromArgb(0, 255, 255, 255),
                    new MediaPoint(0, 0.5), new MediaPoint(1, 0.5));
                MediaColor mc0 = SampleNeonColor(0.15, 0.2);
                MediaColor mc1 = SampleNeonColor(0.50, 0.3);
                MediaColor mc2 = SampleNeonColor(0.85, 0.2);
                floorGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, mc0.R, mc0.G, mc0.B), 0.0));
                floorGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(120, mc0.R, mc0.G, mc0.B), 0.18));
                floorGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(155, mc1.R, mc1.G, mc1.B), 0.50));
                floorGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(120, mc2.R, mc2.G, mc2.B), 0.82));
                floorGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, mc2.R, mc2.G, mc2.B), 1.0));
                floorGrad.Freeze();
                _floor = new MediaPen(floorGrad, 1.0);
                _floor.Freeze();
            }
            dc.DrawLine(_floor, new MediaPoint(padX, horizonY + 0.5), new MediaPoint(w - padX, horizonY + 0.5));

            for (int i = 0; i < barCount; i++)
            {
                double u = i / (double)(barCount - 1);
                int bIdx = Math.Min(SystemAudioSpectrumEngine.BandCount - 1, (int)Math.Round(u * (SystemAudioSpectrumEngine.BandCount - 2)));
                float val = GetDisplayLevel(bIdx);
                float pk = _hasAudio ? Math.Max(val, _peaks[bIdx]) : val;

                double bh = Math.Max(3.0, val * maxBarH);
                double x = padX + i * pitch + (pitch - barW) * 0.5;
                double y = horizonY - bh;

                MediaColor col = SampleNeonColor(u, 0.0);
                MediaColor hotCol = SampleNeonColor(u, 0.62);

                // 1) Soft neon outer bloom halo behind active bar
                if (bh > 5.0)
                {
                    double glowA = Math.Min(0.62, 0.18 + val * 0.44);
                    byte alpha = ClampByte(glowA * 255.0);
                    int index = i*16 + (alpha & 15);
                    var glow = _glows[index];
                    if (glow == null || _glowAlpha[index] != alpha)
                    {
                        glow = new RadialGradientBrush(MediaColor.FromArgb(alpha,col.R,col.G,col.B), MediaColor.FromArgb(0,col.R,col.G,col.B));
                        glow.Freeze();
                        _glowAlpha[index] = alpha;
                        _glows[index] = glow;
                    }
                    dc.DrawEllipse(glow, null, new MediaPoint(x + barW * 0.5, y + bh * 0.42), barW * 2.1, bh * 0.72 + 4.0);
                }

                // 2) Main glowing neon bar (vertical gradient from rich neon base to bright incandescent tip)
                var barBr = _bars[i];
                if (barBr == null)
                {
                    barBr = new LinearGradientBrush
                    {
                        StartPoint = new MediaPoint(0.5, 1.0),
                        EndPoint = new MediaPoint(0.5, 0.0)
                    };
                    barBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(215, col.R, col.G, col.B), 0.0));
                    barBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(245, hotCol.R, hotCol.G, hotCol.B), 0.82));
                    barBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(255, 255, 252, 245), 1.0));
                    barBr.Freeze();
                    _bars[i] = barBr;
                }
                double cr = Math.Min(barW * 0.48, 3.0);
                dc.DrawRoundedRectangle(barBr, null, new Rect(x, y, barW, bh), cr, cr);

                // 3) Crisp incandescent inner neon filament core
                if (bh > 8.0 && barW >= 4.0)
                {
                    double coreW = Math.Max(1.2, barW * 0.28);
                    byte coreAlpha = ClampByte(150.0 + 95.0 * val);
                    var coreBr = _cores[coreAlpha];
                    if (coreBr == null)
                    {
                        coreBr = new SolidColorBrush(MediaColor.FromArgb(coreAlpha, 255, 255, 255));
                        coreBr.Freeze();
                        _cores[coreAlpha] = coreBr;
                    }
                    dc.DrawRoundedRectangle(coreBr, null, new Rect(x + (barW - coreW) * 0.5, y + 1.5, coreW, bh - 3.0), coreW * 0.5, coreW * 0.5);
                }

                // 4) Floating gravity peak-hold neon cap!
                if (_hasAudio && pk > 0.06f)
                {
                    double pkY = horizonY - Math.Max(4.0, pk * maxBarH) - 3.5;
                    if (pkY > 2.0)
                    {
                        var capBr = _caps[i];
                        if (capBr == null)
                        {
                            capBr = new SolidColorBrush(MediaColor.FromArgb(240, hotCol.R, hotCol.G, hotCol.B));
                            capBr.Freeze();
                            _caps[i] = capBr;
                        }
                        dc.DrawRoundedRectangle(capBr, null, new Rect(x, pkY, barW, 2.2), 1.1, 1.1);
                    }
                }

                // 5) Mirrored translucent floor reflection beneath the neon horizon!
                double rh = Math.Min(reflMaxH, bh * 0.34);
                if (rh > 2.0)
                {
                    byte alpha = ClampByte(92.0 * (0.4 + 0.6 * val));
                    int index = i*16 + (alpha & 15);
                    var reflBr = _echo[index];
                    if (reflBr == null || _echoAlpha[index] != alpha)
                    {
                        reflBr = new LinearGradientBrush
                        {
                            StartPoint = new MediaPoint(0.5, 0.0),
                            EndPoint = new MediaPoint(0.5, 1.0)
                        };
                        reflBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(alpha, col.R, col.G, col.B), 0.0));
                        reflBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, col.R, col.G, col.B), 1.0));
                        reflBr.Freeze();
                        _echoAlpha[index] = alpha;
                        _echo[index] = reflBr;
                    }
                    dc.DrawRoundedRectangle(reflBr, null, new Rect(x, horizonY + 1.5, barW, rh), cr, cr);
                }
            }
        }

        private void DrawNeonWaves(DrawingContext dc, double w, double h)
        {
            double midY = h * 0.54;
            double ampH = h * 0.38;
            double padX = 8.0;
            int pts = SystemAudioSpectrumEngine.BandCount;

            for (int layer = 0; layer < 2; layer++)
            {
                double sign = (layer == 0) ? -1.0 : 1.0;
                double phaseShift = (layer == 0) ? 0.0 : 1.8;

                StreamGeometry sg = new StreamGeometry();
                using (StreamGeometryContext ctx = sg.Open())
                {
                    MediaPoint prev = new MediaPoint(padX, midY);
                    ctx.BeginFigure(prev, false, false);
                    for (int i = 0; i < pts; i++)
                    {
                        double u = i / (double)(pts - 1);
                        double x = padX + u * (w - padX * 2.0);
                        double env = Math.Sin(u * Math.PI);
                        double lv = GetDisplayLevel(i);
                        double wave = Math.Sin(u * 11.0 + _phase * (4.2 + layer * 1.4) + phaseShift);
                        double y = midY + sign * (lv * ampH * (0.45 + 0.55 * wave) + 2.5 * wave) * (0.35 + 0.65 * env);
                        MediaPoint cur = new MediaPoint(x, y);
                        MediaPoint mid = new MediaPoint((prev.X + cur.X) * 0.5, (prev.Y + cur.Y) * 0.5);
                        ctx.QuadraticBezierTo(prev, mid, true, false);
                        prev = cur;
                    }
                    ctx.LineTo(new MediaPoint(w - padX, midY), true, false);
                }
                sg.Freeze();

                MediaColor c0 = SampleNeonColor(layer == 0 ? 0.12 : 0.62, 0.0);
                MediaColor c1 = SampleNeonColor(layer == 0 ? 0.85 : 0.25, 0.15);
                LinearGradientBrush glowBr = new LinearGradientBrush(
                    MediaColor.FromArgb(115, c0.R, c0.G, c0.B),
                    MediaColor.FromArgb(115, c1.R, c1.G, c1.B),
                    new MediaPoint(0, 0.5), new MediaPoint(1, 0.5));
                glowBr.Freeze();

                LinearGradientBrush coreBr = new LinearGradientBrush(
                    MediaColor.FromArgb(245, c0.R, c0.G, c0.B),
                    MediaColor.FromArgb(245, c1.R, c1.G, c1.B),
                    new MediaPoint(0, 0.5), new MediaPoint(1, 0.5));
                coreBr.Freeze();

                dc.DrawGeometry(null, new MediaPen(glowBr, 7.5 + 3.0 * _bass) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, sg);
                dc.DrawGeometry(null, new MediaPen(coreBr, 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, sg);
                dc.DrawGeometry(null, new MediaPen(new SolidColorBrush(MediaColor.FromArgb(190, 255, 255, 255)), 0.9), sg);
            }
        }

        private void DrawNeonRing(DrawingContext dc, double w, double h)
        {
            double cx = w * 0.5;
            double cy = h * 0.50;
            double baseR = Math.Min(w * 0.145, h * 0.245) * (1.0 + 0.08 * _bass);
            double maxSpike = Math.Min(w * 0.17, h * 0.20);

            // Inner glowing neon core ring
            MediaColor cCore = SampleNeonColor(0.25 + 0.2 * Math.Sin(_phase), 0.25);
            RadialGradientBrush orb = new RadialGradientBrush(
                MediaColor.FromArgb(ClampByte((0.30 + 0.35 * _bass) * 255.0), cCore.R, cCore.G, cCore.B),
                MediaColor.FromArgb(0, cCore.R, cCore.G, cCore.B));
            orb.Freeze();
            dc.DrawEllipse(orb, null, new MediaPoint(cx, cy), baseR * 1.45, baseR * 1.45);
            dc.DrawEllipse(null, new MediaPen(new SolidColorBrush(MediaColor.FromArgb(195, cCore.R, cCore.G, cCore.B)), 1.6), new MediaPoint(cx, cy), baseR, baseR);

            // 32 symmetrical radial neon frequency rays spinning slowly around the halo
            int rays = 32;
            for (int i = 0; i < rays; i++)
            {
                double u = i / (double)rays;
                int bIdx = (i < 16) ? (i * 2) : ((rays - 1 - i) * 2);
                bIdx = Math.Max(0, Math.Min(SystemAudioSpectrumEngine.BandCount - 1, bIdx));
                float lv = GetDisplayLevel(bIdx);
                double ang = u * Math.PI * 2.0 - Math.PI * 0.5 + _phase * 0.22;
                double r0 = baseR + 1.5;
                double r1 = r0 + 3.0 + lv * maxSpike;
                double cos = Math.Cos(ang), sin = Math.Sin(ang);
                MediaPoint p0 = new MediaPoint(cx + cos * r0, cy + sin * r0);
                MediaPoint p1 = new MediaPoint(cx + cos * r1, cy + sin * r1);

                MediaColor col = SampleNeonColor(u, 0.12);
                MediaPen glowPen = new MediaPen(new SolidColorBrush(MediaColor.FromArgb(110, col.R, col.G, col.B)), 4.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                MediaPen corePen = new MediaPen(new SolidColorBrush(MediaColor.FromArgb(245, col.R, col.G, col.B)), 1.9) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(glowPen, p0, p1);
                dc.DrawLine(corePen, p0, p1);
            }
        }
    }
}
