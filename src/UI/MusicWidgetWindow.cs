using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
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
            if (FestivalEngine.IsBtthActive()) return "btth";
            return "cyber";
        }

        private MediaColor SampleNeonColor(double u, double boost)
        {
            double x = Math.Max(0.0, Math.Min(1.0, u));
            string sc = ResolveEffectiveScheme();
            double r, g, b;

            if (sc == "btth")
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
            dc.DrawLine(new MediaPen(floorGrad, 1.0), new MediaPoint(padX, horizonY + 0.5), new MediaPoint(w - padX, horizonY + 0.5));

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
                    RadialGradientBrush glow = new RadialGradientBrush(
                        MediaColor.FromArgb(ClampByte(glowA * 255.0), col.R, col.G, col.B),
                        MediaColor.FromArgb(0, col.R, col.G, col.B));
                    glow.Freeze();
                    dc.DrawEllipse(glow, null, new MediaPoint(x + barW * 0.5, y + bh * 0.42), barW * 2.1, bh * 0.72 + 4.0);
                }

                // 2) Main glowing neon bar (vertical gradient from rich neon base to bright incandescent tip)
                LinearGradientBrush barBr = new LinearGradientBrush
                {
                    StartPoint = new MediaPoint(0.5, 1.0),
                    EndPoint = new MediaPoint(0.5, 0.0)
                };
                barBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(215, col.R, col.G, col.B), 0.0));
                barBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(245, hotCol.R, hotCol.G, hotCol.B), 0.82));
                barBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(255, 255, 252, 245), 1.0));
                barBr.Freeze();
                double cr = Math.Min(barW * 0.48, 3.0);
                dc.DrawRoundedRectangle(barBr, null, new Rect(x, y, barW, bh), cr, cr);

                // 3) Crisp incandescent inner neon filament core
                if (bh > 8.0 && barW >= 4.0)
                {
                    double coreW = Math.Max(1.2, barW * 0.28);
                    SolidColorBrush coreBr = new SolidColorBrush(MediaColor.FromArgb(ClampByte(150.0 + 95.0 * val), 255, 255, 255));
                    coreBr.Freeze();
                    dc.DrawRoundedRectangle(coreBr, null, new Rect(x + (barW - coreW) * 0.5, y + 1.5, coreW, bh - 3.0), coreW * 0.5, coreW * 0.5);
                }

                // 4) Floating gravity peak-hold neon cap!
                if (_hasAudio && pk > 0.06f)
                {
                    double pkY = horizonY - Math.Max(4.0, pk * maxBarH) - 3.5;
                    if (pkY > 2.0)
                    {
                        SolidColorBrush capBr = new SolidColorBrush(MediaColor.FromArgb(240, hotCol.R, hotCol.G, hotCol.B));
                        capBr.Freeze();
                        dc.DrawRoundedRectangle(capBr, null, new Rect(x, pkY, barW, 2.2), 1.1, 1.1);
                    }
                }

                // 5) Mirrored translucent floor reflection beneath the neon horizon!
                double rh = Math.Min(reflMaxH, bh * 0.34);
                if (rh > 2.0)
                {
                    LinearGradientBrush reflBr = new LinearGradientBrush
                    {
                        StartPoint = new MediaPoint(0.5, 0.0),
                        EndPoint = new MediaPoint(0.5, 1.0)
                    };
                    reflBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(ClampByte(92.0 * (0.4 + 0.6 * val)), col.R, col.G, col.B), 0.0));
                    reflBr.GradientStops.Add(new GradientStop(MediaColor.FromArgb(0, col.R, col.G, col.B), 1.0));
                    reflBr.Freeze();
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

    /// <summary>
    /// Flagship floating GlassDesk Neon Music Visualizer &amp; Media Control Widget.
    /// Captures live system audio via zero-dependency WASAPI Loopback + FFT, follows GlassDesk theme &amp; glass blur,
    /// supports 3 visualizer styles, 4 neon palettes, universal media controls, drag-snap, and independent on/off switch.
    /// </summary>
    public sealed class MusicWidgetWindow : Window
    {
        private const double BaseWidth = 364.0;
        private const double BaseHeight = 132.0;

        private readonly GlassDeskHost _host;
        private readonly MusicWidgetSettings _cfg;
        private readonly SystemAudioSpectrumEngine _audio = new SystemAudioSpectrumEngine();
        private readonly float[] _bands = new float[SystemAudioSpectrumEngine.BandCount];
        private readonly float[] _peaks = new float[SystemAudioSpectrumEngine.BandCount];

        private IntPtr _hwnd;
        private HwndSource _hwndSource;
        private GlassWidgetChrome _chrome;
        private Border _beatDot;
        private TextBlock _titleLabel;
        private TextBlock _statusBadge;
        private NeonSpectrumCanvas _spectrumCanvas;
        private Button _btnPrev, _btnPlay, _btnNext;

        private bool _allowClose = false;
        private bool _isDragging = false;
        private bool _isFullscreenSuppressed = false;
        private bool _renderingHooked = false;
        private double _lastFrameSec = 0.0;
        private double _titlePollAccum = 9.0;
        private string _detectedTrack = "";
        private readonly Stopwatch _sw = Stopwatch.StartNew();
        private DispatcherTimer _zOrderTimer;

        public IntPtr WindowHandlePublic { get { return _hwnd; } }

        public MusicWidgetWindow(GlassDeskHost host)
        {
            _host = host;
            _cfg = (_host != null && _host.Config != null && _host.Config.MusicWidget != null)
                ? _host.Config.MusicWidget
                : MusicWidgetSettings.CreateDefault();

            Title = "GlassDesk Music Neon Widget";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = false;

            ApplyScaledDimensions();
            BuildUi();
            PositionFromConfig(false);

            SourceInitialized += OnSourceInitialized;
            Loaded += delegate
            {
                ApplyTheme();
                ApplyLanguage();
                SyncAudioAndRenderLoop();
            };
            IsVisibleChanged += delegate
            {
                if (_chrome != null) _chrome.OnVisibilityChanged(IsVisible);
                SyncAudioAndRenderLoop();
                if (IsVisible) ApplyTheme();
            };
            LocationChanged += delegate { if (_chrome != null && !_isDragging) _chrome.SyncPositionOnly(this); };
            MouseMove += delegate(object s, MouseEventArgs ev) { if (_chrome != null) _chrome.OnMouseMove(ev.GetPosition(this)); };
            MouseLeave += delegate { if (_chrome != null) _chrome.OnMouseLeave(); };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs ev)
            {
                if (!_allowClose)
                {
                    ev.Cancel = true;
                    if (_host != null) _host.SetMusicWidgetEnabled(false);
                }
            };
        }

        private void ApplyScaledDimensions()
        {
            double sc = Math.Max(0.75, Math.Min(1.40, _cfg.ScalePercent / 100.0));
            Width = Math.Round(BaseWidth * sc);
            Height = Math.Round(BaseHeight * sc);
        }

        private void BuildUi()
        {
            Grid root = new Grid { Margin = new Thickness(12, 9, 12, 8) };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Top header: glowing beat orb + track title + media controls
            Grid hdr = new Grid();
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _beatDot = new Border
            {
                Width = 10, Height = 10, CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(MediaColor.FromRgb(24, 232, 255)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 8, 0)
            };
            Grid.SetColumn(_beatDot, 0);
            hdr.Children.Add(_beatDot);

            StackPanel titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            _titleLabel = new TextBlock
            {
                Text = L.T("music_idle_title"),
                FontSize = 12.2,
                FontWeight = FontWeights.SemiBold,
                FontFamily = L.GetUiFontFamily(),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(244, 248, 255)),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _statusBadge = new TextBlock
            {
                Text = L.T("music_status_idle"),
                FontSize = 9.5,
                FontFamily = L.GetUiFontFamily(),
                Foreground = new SolidColorBrush(MediaColor.FromArgb(185, 166, 224, 255)),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            titleStack.Children.Add(_titleLabel);
            titleStack.Children.Add(_statusBadge);
            Grid.SetColumn(titleStack, 1);
            hdr.Children.Add(titleStack);

            StackPanel controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _btnPrev = CreateMediaBtn("M 1.8,2.2 L 3.4,2.2 L 3.4,9.8 L 1.8,9.8 Z M 9.8,2.2 L 4.0,6.0 L 9.8,9.8 Z", delegate { MediaControlHelper.SendPrevTrack(); });
            _btnPlay = CreateMediaBtn("M 1.4,2.2 L 6.4,6.0 L 1.4,9.8 Z M 7.4,2.4 L 8.9,2.4 L 8.9,9.6 L 7.4,9.6 Z M 9.9,2.4 L 11.4,2.4 L 11.4,9.6 L 9.9,9.6 Z", delegate { MediaControlHelper.SendPlayPause(); });
            _btnNext = CreateMediaBtn("M 2.2,2.2 L 8.0,6.0 L 2.2,9.8 Z M 8.6,2.2 L 10.2,2.2 L 10.2,9.8 L 8.6,9.8 Z", delegate { MediaControlHelper.SendNextTrack(); });
            controls.Children.Add(_btnPrev);
            controls.Children.Add(_btnPlay);
            controls.Children.Add(_btnNext);
            Grid.SetColumn(controls, 2);
            hdr.Children.Add(controls);

            Grid.SetRow(hdr, 0);
            root.Children.Add(hdr);

            // Live neon spectrum stage (click to cycle mode smoothly!)
            _spectrumCanvas = new NeonSpectrumCanvas { Margin = new Thickness(0, 4, 0, 0), Cursor = Cursors.Hand };
            _spectrumCanvas.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                if (ev.ClickCount == 2)
                {
                    CycleVisualMode();
                    ev.Handled = true;
                }
            };
            Grid.SetRow(_spectrumCanvas, 1);
            root.Children.Add(_spectrumCanvas);

            _chrome = new GlassWidgetChrome(root, 16.0);
            Content = _chrome.OuterBorder;

            MouseLeftButtonDown += OnWindowMouseLeftButtonDown;
            MouseRightButtonUp += OnWindowRightClick;
        }

        private Button CreateMediaBtn(string pathData, Action onClick)
        {
            System.Windows.Shapes.Path icon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(pathData),
                Fill = new SolidColorBrush(MediaColor.FromRgb(236, 244, 255)),
                Width = 12,
                Height = 12,
                Stretch = Stretch.Uniform,
                IsHitTestVisible = false
            };
            Button b = new Button
            {
                Content = icon,
                Width = 27, Height = 24,
                Margin = new Thickness(4, 0, 0, 0),
                Cursor = Cursors.Hand,
                Foreground = new SolidColorBrush(MediaColor.FromRgb(236, 244, 255)),
                Background = new SolidColorBrush(MediaColor.FromArgb(30, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(58, 255, 255, 255)),
                BorderThickness = new Thickness(0.85),
                Focusable = false
            };
            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            tpl.VisualTree = bd;
            b.Template = tpl;
            b.MouseEnter += delegate { b.Background = new SolidColorBrush(MediaColor.FromArgb(84, 56, 224, 255)); };
            b.MouseLeave += delegate { b.Background = new SolidColorBrush(MediaColor.FromArgb(36, 255, 255, 255)); };
            b.Click += delegate(object s, RoutedEventArgs ev) { ev.Handled = true; if (onClick != null) onClick(); };
            return b;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwndSource = PresentationSource.FromVisual(this) as HwndSource;
            if (_hwndSource != null)
            {
                _hwnd = _hwndSource.Handle;
                _hwndSource.AddHook(WndProc);
                int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
                exStyle |= NativeMethods.WS_EX_TOOLWINDOW;
                exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
                NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, exStyle);
                ApplyZOrder();
            }
            if (_zOrderTimer == null)
            {
                _zOrderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(950) };
                _zOrderTimer.Tick += delegate { if (IsVisible && !_isDragging && _cfg.PinToDesktop) ApplyZOrder(); };
                _zOrderTimer.Start();
            }
            ApplyTheme();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_WINDOWPOSCHANGING && _cfg.PinToDesktop)
            {
                NativeMethods.WINDOWPOS pos = (NativeMethods.WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(NativeMethods.WINDOWPOS));
                if ((pos.flags & NativeMethods.SWP_NOZORDER) == 0)
                {
                    IntPtr defHost = NativeMethods.GetDesktopDefViewHost();
                    IntPtr insertAfter = (defHost != IntPtr.Zero)
                        ? NativeMethods.GetWindow(defHost, NativeMethods.GW_HWNDPREV)
                        : NativeMethods.HWND_NOTOPMOST;
                    if (insertAfter == _hwnd || insertAfter == IntPtr.Zero) pos.flags |= NativeMethods.SWP_NOZORDER;
                    else pos.hwndInsertAfter = insertAfter;
                    Marshal.StructureToPtr(pos, lParam, true);
                }
            }
            else if (msg == NativeMethods.WM_SYSCOMMAND)
            {
                int cmd = wParam.ToInt32() & 0xFFF0;
                if (cmd == NativeMethods.SC_MINIMIZE) handled = true;
            }
            return IntPtr.Zero;
        }

        public void ApplyPinMode()
        {
            ApplyZOrder();
        }

        private void ApplyZOrder()
        {
            if (_hwnd == IntPtr.Zero) return;
            if (_cfg.PinToDesktop)
            {
                Topmost = false;
                IntPtr defHost = NativeMethods.GetDesktopDefViewHost();
                IntPtr insertAfter = (defHost != IntPtr.Zero)
                    ? NativeMethods.GetWindow(defHost, NativeMethods.GW_HWNDPREV)
                    : NativeMethods.HWND_NOTOPMOST;
                if (insertAfter == _hwnd || insertAfter == IntPtr.Zero) insertAfter = NativeMethods.HWND_NOTOPMOST;
                NativeMethods.SetWindowPos(_hwnd, insertAfter, 0, 0, 0, 0, NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }
            else
            {
                Topmost = true;
                NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0, NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }
        }

        private static bool IsInsideButton(DependencyObject src)
        {
            DependencyObject cur = src;
            while (cur != null)
            {
                if (cur is Button) return true;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        private void OnWindowMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || _cfg.Locked) return;
            if (IsInsideButton(e.OriginalSource as DependencyObject)) return;
            _isDragging = true;
            try
            {
                if (_chrome != null) _chrome.HideDecor();
                if (_hwnd != IntPtr.Zero) NativeMethods.ApplyBlurEffect(_hwnd, NativeMethods.AccentState.ACCENT_DISABLED, 0x00000000, false, NativeMethods.DWMWA_COLOR_NONE);
                DragMove();
                Rect wa = DisplayPositionHelper.GetWorkAreaForRectDip(Left, Top, Width, Height, this);
                bool shiftBypass = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                double sL, sT;
                DisplayPositionHelper.SnapToWorkAreaEdges(Left, Top, Width, Height, wa, shiftBypass, DisplayPositionHelper.IsTaskbarAutoHideEnabled(), out sL, out sT);
                Left = sL; Top = sT;
                _cfg.Left = Left; _cfg.Top = Top;
                double rx, ry;
                DisplayPositionHelper.ComputeRelativePosition(Left, Top, Width, Height, wa, out rx, out ry);
                _cfg.MonitorDeviceName = DisplayPositionHelper.GetMonitorDeviceNameForRect(Left, Top, Width, Height, this);
                _cfg.RelWorkX = rx; _cfg.RelWorkY = ry;
                if (_host != null) AppDataStore.SaveDeferred(_host.Config, 150);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "MusicWidgetWindow"); }
            finally
            {
                _isDragging = false;
                ApplyTheme();
            }
        }

        private void OnWindowRightClick(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            ContextMenu cm = new ContextMenu();

            MenuItem mBars = new MenuItem { Header = L.T("music_mode_bars"), IsChecked = (_cfg.VisualMode == "bars") };
            mBars.Click += delegate { SetVisualMode("bars"); };
            MenuItem mWave = new MenuItem { Header = L.T("music_mode_wave"), IsChecked = (_cfg.VisualMode == "wave") };
            mWave.Click += delegate { SetVisualMode("wave"); };
            MenuItem mRing = new MenuItem { Header = L.T("music_mode_ring"), IsChecked = (_cfg.VisualMode == "ring") };
            mRing.Click += delegate { SetVisualMode("ring"); };
            MenuItem modeSub = new MenuItem { Header = L.T("music_menu_mode") };
            modeSub.Items.Add(mBars); modeSub.Items.Add(mWave); modeSub.Items.Add(mRing);
            cm.Items.Add(modeSub);

            MenuItem colSub = new MenuItem { Header = L.T("music_menu_color") };
            string[] schemes = new string[] { "auto", "cyber", "btth", "aurora" };
            for (int i = 0; i < schemes.Length; i++)
            {
                string sc = schemes[i];
                MenuItem ci = new MenuItem { Header = L.T("music_color_" + sc), IsChecked = (_cfg.ColorScheme == sc) };
                ci.Click += delegate { SetColorScheme(sc); };
                colSub.Items.Add(ci);
            }
            cm.Items.Add(colSub);

            MenuItem scaleSub = new MenuItem { Header = L.T("widget_menu_scale") };
            int[] scales = new int[] { 80, 100, 120, 135 };
            for (int i = 0; i < scales.Length; i++)
            {
                int pct = scales[i];
                MenuItem si = new MenuItem { Header = pct + "%", IsChecked = (_cfg.ScalePercent == pct) };
                si.Click += delegate { SetScalePercent(pct); };
                scaleSub.Items.Add(si);
            }
            cm.Items.Add(scaleSub);

            cm.Items.Add(new Separator());
            MenuItem pinMi = new MenuItem { Header = L.T("pin_desktop"), IsChecked = _cfg.PinToDesktop };
            pinMi.Click += delegate
            {
                _cfg.PinToDesktop = !_cfg.PinToDesktop;
                ApplyZOrder();
                if (_host != null) AppDataStore.Save(_host.Config);
            };
            cm.Items.Add(pinMi);

            MenuItem lockMi = new MenuItem { Header = L.T("lock_pos"), IsChecked = _cfg.Locked };
            lockMi.Click += delegate
            {
                _cfg.Locked = !_cfg.Locked;
                if (_host != null) AppDataStore.Save(_host.Config);
            };
            cm.Items.Add(lockMi);

            MenuItem hideMi = new MenuItem { Header = L.T("music_menu_hide") };
            hideMi.Click += delegate { if (_host != null) _host.SetMusicWidgetEnabled(false); };
            cm.Items.Add(hideMi);

            MenuItem setMi = new MenuItem { Header = L.T("tray_open_settings") };
            setMi.Click += delegate { if (_host != null) _host.OpenSettingsWindow(0); };
            cm.Items.Add(setMi);

            cm.IsOpen = true;
        }

        public void CycleVisualMode()
        {
            string next = (_cfg.VisualMode == "bars") ? "wave" : ((_cfg.VisualMode == "wave") ? "ring" : "bars");
            SetVisualMode(next);
        }

        public void SetVisualMode(string mode)
        {
            _cfg.VisualMode = MusicWidgetSettings.NormalizeVisualMode(mode);
            ApplyTheme();
            if (_host != null) { AppDataStore.Save(_host.Config); _host.NotifySettingsChanged(); }
        }

        public void SetColorScheme(string scheme)
        {
            _cfg.ColorScheme = MusicWidgetSettings.NormalizeColorScheme(scheme);
            ApplyTheme();
            if (_host != null) { AppDataStore.Save(_host.Config); _host.NotifySettingsChanged(); }
        }

        public void SetScalePercent(int pct)
        {
            _cfg.ScalePercent = Math.Max(75, Math.Min(140, pct));
            ApplyScaledDimensions();
            EnsureVisibleOnConnectedMonitors(false);
            ApplyTheme();
            if (_host != null) { AppDataStore.Save(_host.Config); _host.NotifySettingsChanged(); }
        }

        public void PositionFromConfig(bool forceDefault)
        {
            Rect wa = NativeMethods.GetPrimaryWorkAreaDip(this);
            if (!forceDefault && _cfg.Left > -50000 && _cfg.Top > -50000)
            {
                Left = _cfg.Left;
                Top = _cfg.Top;
                EnsureVisibleOnConnectedMonitors(false);
            }
            else
            {
                // Default clean top-left stack directly beneath Clock Widget (zero overlap with bottom Dock or right FileBox!)
                Left = Math.Round(wa.Left + 28.0);
                Top = Math.Round(wa.Top + 168.0);
                _cfg.Left = Left;
                _cfg.Top = Top;
            }
        }

        public void EnsureVisibleOnConnectedMonitors(bool forcePrimary)
        {
            if (forcePrimary)
            {
                PositionFromConfig(true);
                return;
            }
            Rect clamped = NativeMethods.ClampRectToConnectedWorkArea(Left, Top, Width, Height, this, 64.0);
            if (Math.Abs(clamped.Left - Left) > 1.0 || Math.Abs(clamped.Top - Top) > 1.0)
            {
                Left = clamped.Left; Top = clamped.Top;
                _cfg.Left = Left; _cfg.Top = Top;
            }
        }

        public void SetFullscreenSuppressed(bool suppressed)
        {
            if (_isFullscreenSuppressed == suppressed) return;
            _isFullscreenSuppressed = suppressed;
            if (suppressed)
            {
                if (IsVisible) Hide();
            }
            else if (_cfg.Enabled && !IsVisible)
            {
                Show();
                ApplyTheme();
            }
            SyncAudioAndRenderLoop();
        }

        public void ApplyLanguage()
        {
            if (_titleLabel != null && string.IsNullOrEmpty(_detectedTrack))
            {
                _titleLabel.Text = L.T("music_idle_title");
            }
            if (_statusBadge != null)
            {
                _statusBadge.Text = _audio.HasLiveAudio ? L.T("music_status_live") : L.T("music_status_idle");
            }
        }

        private ThemeSettings _previewThemeDraft = null;

        private ThemeSettings ActiveTheme
        {
            get
            {
                if (_previewThemeDraft != null) return _previewThemeDraft;
                return (_host != null && _host.Config != null && _host.Config.GlobalTheme != null)
                    ? _host.Config.GlobalTheme
                    : ThemeSettings.CreateDefault();
            }
        }

        public void SetLivePreviewDraft(ThemeSettings draftTheme, bool fastDraft)
        {
            _previewThemeDraft = (draftTheme != null) ? draftTheme.Clone() : null;
            ApplyTheme();
        }

        public void ClearLivePreviewDraft()
        {
            _previewThemeDraft = null;
            ApplyTheme();
        }

        private double ResolveCornerRadius()
        {
            if (_host != null && _host.Config != null && _host.Config.Dock != null)
            {
                return Math.Max(0.0, Math.Min(22.0, _host.Config.Dock.CornerRadius));
            }
            return 16.0;
        }

        public void BeginLiveColorPreview() { if (_chrome != null) _chrome.BeginLiveColorPreview(ActiveTheme); }
        public void UpdateLiveColorPreview(byte r, byte g, byte b, byte previewAlpha, bool isDark) { if (_chrome != null) _chrome.UpdateLiveColorPreview(this, ActiveTheme, r, g, b, previewAlpha, isDark); }
        public void EndLiveColorPreview() { if (_chrome != null) _chrome.EndLiveColorPreview(); ApplyTheme(); }
        public void BeginLiveBorderPreview() { if (_chrome != null) _chrome.BeginLiveBorderPreview(ActiveTheme, _hwnd); }
        public void UpdateLiveBorderPreview(byte r, byte g, byte b) { if (_chrome != null) _chrome.UpdateLiveBorderPreview(this, ActiveTheme, r, g, b); }
        public void EndLiveBorderPreview() { if (_chrome != null) _chrome.EndLiveBorderPreview(); ApplyTheme(); }

        public void ApplyTheme()
        {
            if (_chrome == null) return;
            ThemeSettings active = ActiveTheme;
            bool isStarry, isStarryDay, btth;
            ResolvedGlassStyle style = _chrome.ApplyTheme(
                this, _hwnd, active, _cfg.PinToDesktop, ResolveCornerRadius(),
                _isDragging, true, false,
                out isStarry, out isStarryDay, out btth);

            bool isDefaultNormalBorder = !isStarry && !btth
                && string.Equals(active.BorderMode ?? "normal", "normal", StringComparison.OrdinalIgnoreCase)
                && !ThemeEngine.IsLiquidMaterial(active);
            if (isDefaultNormalBorder)
            {
                LinearGradientBrush borderGrad = new LinearGradientBrush { StartPoint = new MediaPoint(0, 0), EndPoint = new MediaPoint(1, 1) };
                if (_cfg.ColorScheme == "btth")
                {
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(195, 36, 224, 255), 0.0));
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(185, 240, 196, 104), 0.50));
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(195, 255, 78, 42), 1.0));
                }
                else if (_cfg.ColorScheme == "aurora")
                {
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(195, 36, 255, 186), 0.0));
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(180, 56, 198, 255), 0.52));
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(195, 198, 128, 255), 1.0));
                }
                else
                {
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(185, 32, 238, 255), 0.0));
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(165, 162, 92, 255), 0.52));
                    borderGrad.GradientStops.Add(new GradientStop(MediaColor.FromArgb(185, 255, 68, 212), 1.0));
                }
                borderGrad.Freeze();
                _chrome.OuterBorder.BorderBrush = borderGrad;
                _chrome.OuterBorder.BorderThickness = new Thickness(1.1);
            }

            if (_spectrumCanvas != null)
            {
                SolidColorBrush accBrush = style.AccentSolidBrush as SolidColorBrush;
                MediaColor accentCol = (accBrush != null) ? accBrush.Color : MediaColor.FromRgb(style.R, style.G, style.B);
                _spectrumCanvas.SetVisualStyle(_cfg.VisualMode, _cfg.ColorScheme, true, accentCol);
            }
        }

        private void SyncAudioAndRenderLoop()
        {
            bool active = IsVisible && _cfg.Enabled && !_isFullscreenSuppressed && !RenderPerformance.IsPausedForLock;
            if (active)
            {
                if (!_audio.IsRunning) _audio.Start();
                if (!_renderingHooked)
                {
                    _lastFrameSec = _sw.Elapsed.TotalSeconds;
                    FrameClock.Request(this, OnRenderTick);
                    _renderingHooked = true;
                }
            }
            else
            {
                if (_renderingHooked)
                {
                    FrameClock.Release(this);
                    _renderingHooked = false;
                }
                if (_audio.IsRunning) _audio.Stop();
            }
        }

        private void OnRenderTick(object sender, EventArgs e)
        {
            if (!IsVisible || _isDragging || RenderPerformance.IsPausedForLock) return;
            double now = _sw.Elapsed.TotalSeconds;
            double dt;
            if (!RenderPerformance.ShouldRenderFrame(now, ref _lastFrameSec, out dt)) return;

            if (_chrome != null) _chrome.Tick(dt, now, IsMouseOver);
            _audio.SampleVisualBands(dt, _bands, _peaks);
            if (_spectrumCanvas != null)
            {
                _spectrumCanvas.UpdateSpectrum(_bands, _peaks, _audio.BassEnergy, _audio.HasLiveAudio, now);
            }

            // Beat-reactive glowing indicator dot
            if (_beatDot != null)
            {
                double b = _audio.HasLiveAudio ? _audio.BassEnergy : (0.25 + 0.20 * Math.Sin(now * 2.4));
                double sc = 0.88 + 0.36 * b;
                _beatDot.RenderTransformOrigin = new MediaPoint(0.5, 0.5);
                _beatDot.RenderTransform = new ScaleTransform(sc, sc);
                _beatDot.Background = new SolidColorBrush(_audio.HasLiveAudio
                    ? MediaColor.FromRgb((byte)(40 + 215 * b), (byte)(238 - 40 * b), 255)
                    : MediaColor.FromArgb(165, 96, 198, 255));
            }

            // Refresh Now-Playing track title every 1.6 seconds cleanly
            _titlePollAccum += dt;
            if (_titlePollAccum >= 1.6)
            {
                _titlePollAccum = 0.0;
                bool live = _audio.HasLiveAudio;
                string track = MediaControlHelper.DetectNowPlayingTitle(live);
                _detectedTrack = track;
                if (_titleLabel != null)
                {
                    _titleLabel.Text = !string.IsNullOrEmpty(track)
                        ? track
                        : (live ? L.T("music_live_generic") : L.T("music_idle_title"));
                }
                if (_statusBadge != null)
                {
                    _statusBadge.Text = live ? L.T("music_status_live") : L.T("music_status_idle");
                }
            }
        }

        internal void SetSimulatedPreview(float[] bands, float[] peaks, float bass, string trackTitle, string visualMode, string colorScheme)
        {
            _cfg.VisualMode = MusicWidgetSettings.NormalizeVisualMode(visualMode);
            _cfg.ColorScheme = MusicWidgetSettings.NormalizeColorScheme(colorScheme);
            ApplyTheme();
            if (_titleLabel != null && !string.IsNullOrEmpty(trackTitle)) _titleLabel.Text = trackTitle;
            if (_statusBadge != null) _statusBadge.Text = L.T("music_status_live");
            if (_spectrumCanvas != null)
            {
                _spectrumCanvas.UpdateSpectrum(bands, peaks, bass, true, 1.85);
            }
        }

        public void ForceClose()
        {
            _allowClose = true;
            if (_renderingHooked) { FrameClock.Release(this); _renderingHooked = false; }
            if (_zOrderTimer != null) { _zOrderTimer.Stop(); _zOrderTimer = null; }
            if (_chrome != null) _chrome.Dispose();
            _audio.Dispose();
            try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "MusicWidgetWindow"); }
        }
    }
}
