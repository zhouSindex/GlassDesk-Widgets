using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaFontFamily = System.Windows.Media.FontFamily;
using MediaImage = System.Windows.Controls.Image;
using MediaPoint = System.Windows.Point;

namespace GlassDesk
{
    // Full-screen monitor-scoped transparent stage window for flagship hero Easter eggs:
    //  - CreeperBlast: 100% transparent desktop + real app icon 2D rigid-body physics bounce + magnetic spring-back
    //  - ChristmasTree / SpringDragon / StarryDayArmillary / StarryNightGalaxy: ~55% soft vignette + 3D additive particle morph show
    // Supports auto-recovery AND instant graceful exit via Left-Click anywhere or Esc (even if unfocused).
    internal sealed class FestivalEasterEggStageWindow : Window
    {
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);
        private const int VK_ESCAPE = 0x1B;

        private sealed class BlastIconBody
        {
            public MediaImage Visual;
            public TranslateTransform Pos;
            public RotateTransform Rot;
            public ScaleTransform Scale;
            public double HomeX, HomeY;
            public double StartRetX, StartRetY, StartRetAngle;
            public double X, Y, W, H;
            public double Vx, Vy;
            public double Angle, Spin;
            public double SquashTimer;
        }

        private sealed class BlastDebris
        {
            public UIElement Visual;
            public TranslateTransform Pos;
            public RotateTransform Rot;
            public double X, Y, Vx, Vy, Angle, Spin, Life, MaxLife;
        }

        private static FestivalEasterEggStageWindow _active;

        private readonly EasterEggShowKind _kind;
        private readonly double _screenLeftDip, _screenTopDip, _screenW, _screenH;
        private readonly double _originLocalX, _originLocalY;
        private readonly Action _onRestoreIcons;
        private readonly List<BlastIconSnapshot> _iconSnaps;
        private readonly Random _rng = new Random();

        private Grid _root;
        private Border _vignetteBg;
        private MediaImage _particleImg;
        private WriteableBitmap _particleWb;
        private ParticleShowEngine _particleEngine;
        private Canvas _physicsCanvas;
        private TextBlock _subtitleBanner;
        private Border _exitPill;
        private TextBlock _exitPillText;
        private Ellipse _shockRing;
        private ScaleTransform _shockScale;
        private Ellipse _blastFlash;

        private readonly List<BlastIconBody> _bodies = new List<BlastIconBody>();
        private readonly List<BlastDebris> _debris = new List<BlastDebris>();

        private Stopwatch _sw;
        private double _lastSec = 0.0;
        private bool _running = false;
        private bool _exiting = false;
        private double _exitElapsed = 0.0;
        private double _exitDuration = 0.34;
        private bool _returnStarted = false;
        private double _returnElapsed = 0.0;
        private double _returnDuration = 0.72;
        private bool _restored = false;
        private bool _escWasDown = false;
        private bool _returnSoundPlayed = false;
        private double _mouseNormX = 0.5, _mouseNormY = 0.5;
        private bool _mouseActive = false;

        public static bool IsAnyActive { get { return _active != null; } }

        public static void CancelActiveImmediately()
        {
            if (_active != null)
            {
                FestivalEasterEggStageWindow cur = _active;
                _active = null;
                try { cur.ForceFinishAndClose(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
            }
        }

        private static DateTime _creeperArmExpiryUtc = DateTime.MinValue;

        public static void LaunchCreeperBlast(
            double originScreenXDip, double originScreenYDip,
            List<BlastIconSnapshot> snapshots,
            Action onRestoreIcons)
        {
            FestivalSettings fs = FestivalEngine.EffectiveSettings;
            if (fs != null && !fs.EasterEggsEnabled)
            {
                if (onRestoreIcons != null) { try { onRestoreIcons(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); } }
                return;
            }
            if (ShellNotificationGuard.IsUserBusyOrFullscreen())
            {
                if (onRestoreIcons != null) { try { onRestoreIcons(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); } }
                return;
            }
            // Group E3: First-click misclick confirmation (remembers user confirmation once accepted)
            if (fs != null && !fs.CreeperClickConfirmed)
            {
                DateTime now = DateTime.UtcNow;
                if (now > _creeperArmExpiryUtc)
                {
                    _creeperArmExpiryUtc = now.AddSeconds(6.0);
                    if (onRestoreIcons != null) { try { onRestoreIcons(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); } }
                    DesignTokens.ShowToast(L.T("creeper_confirm_toast"), null, null, 5500);
                    return;
                }
                fs.CreeperClickConfirmed = true;
                _creeperArmExpiryUtc = DateTime.MinValue;
            }
            if (BtthStageWindow.IsAnyActive) return;
            CancelActiveImmediately();
            FestivalEasterEggStageWindow win = new FestivalEasterEggStageWindow(
                EasterEggShowKind.CreeperBlast, originScreenXDip, originScreenYDip, snapshots, onRestoreIcons);
            _active = win;
            win.Show();
            win.TryFocusForEsc();
        }

        public static void LaunchParticleShow(
            EasterEggShowKind kind,
            double originScreenXDip, double originScreenYDip)
        {
            FestivalSettings fs = FestivalEngine.EffectiveSettings;
            if (fs != null && !fs.EasterEggsEnabled) return;
            if (ShellNotificationGuard.IsUserBusyOrFullscreen()) return;
            if (BtthStageWindow.IsAnyActive) return;
            CancelActiveImmediately();
            FestivalEasterEggStageWindow win = new FestivalEasterEggStageWindow(
                kind, originScreenXDip, originScreenYDip, null, null);
            _active = win;
            win.Show();
            win.TryFocusForEsc();
        }

        private FestivalEasterEggStageWindow(
            EasterEggShowKind kind,
            double originScreenXDip,
            double originScreenYDip,
            List<BlastIconSnapshot> snapshots,
            Action onRestoreIcons)
        {
            _kind = kind;
            _iconSnaps = snapshots;
            _onRestoreIcons = onRestoreIcons;

            double dpiX = 1.0, dpiY = 1.0;
            try
            {
                using (System.Drawing.Graphics g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero))
                {
                    dpiX = g.DpiX / 96.0;
                    dpiY = g.DpiY / 96.0;
                }
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }

            System.Drawing.Point ptPx = new System.Drawing.Point(
                (int)Math.Round(originScreenXDip * dpiX),
                (int)Math.Round(originScreenYDip * dpiY));
            Forms.Screen scr = Forms.Screen.FromPoint(ptPx);
            _screenLeftDip = scr.Bounds.Left / dpiX;
            _screenTopDip = scr.Bounds.Top / dpiY;
            _screenW = Math.Max(640.0, scr.Bounds.Width / dpiX);
            _screenH = Math.Max(400.0, scr.Bounds.Height / dpiY);
            _originLocalX = Math.Max(24.0, Math.Min(_screenW - 24.0, originScreenXDip - _screenLeftDip));
            _originLocalY = Math.Max(24.0, Math.Min(_screenH - 24.0, originScreenYDip - _screenTopDip));

            Title = "GlassDesk Easter Egg Stage";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = true;
            Focusable = true;
            Left = _screenLeftDip;
            Top = _screenTopDip;
            Width = _screenW;
            Height = _screenH;

            BuildStageVisuals();

            _escWasDown = ((GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0);
            PreviewMouseLeftButtonDown += OnStageLeftClick;
            PreviewKeyDown += OnStageKeyDown;
            MouseMove += OnStageMouseMove;
            MouseLeave += delegate { _mouseActive = false; };
            Loaded += OnStageLoaded;
            Closed += OnStageClosed;
        }

        private void BuildStageVisuals()
        {
            // Alpha=1 transparent catcher so left-click ANYWHERE on screen exits cleanly even in 100% transparent Creeper mode!
            _root = new Grid
            {
                Background = new SolidColorBrush(MediaColor.FromArgb(1, 0, 0, 0)),
                ClipToBounds = true,
                Cursor = Cursors.Arrow
            };

            if (_kind != EasterEggShowKind.CreeperBlast)
            {
                // Soft ~55% radial dark vignette so glowing 3D particles pop sharply on bright white wallpapers
                RadialGradientBrush vig = new RadialGradientBrush
                {
                    Center = new MediaPoint(0.5, 0.48),
                    GradientOrigin = new MediaPoint(0.5, 0.48),
                    RadiusX = 0.72,
                    RadiusY = 0.72
                };
                if (_kind == EasterEggShowKind.StarryNightGalaxy)
                {
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(128, 14, 9, 28), 0.0));
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(168, 7, 5, 16), 1.0));
                }
                else if (_kind == EasterEggShowKind.SpringDragon)
                {
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(126, 24, 9, 12), 0.0));
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(166, 10, 4, 7), 1.0));
                }
                else if (_kind == EasterEggShowKind.ChristmasTree)
                {
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(126, 8, 16, 26), 0.0));
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(166, 4, 8, 15), 1.0));
                }
                else
                {
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(128, 12, 12, 16), 0.0));
                    vig.GradientStops.Add(new GradientStop(MediaColor.FromArgb(168, 5, 6, 9), 1.0));
                }
                vig.Freeze();

                _vignetteBg = new Border { Background = vig, Opacity = 0.0, IsHitTestVisible = false };
                _root.Children.Add(_vignetteBg);

                // Lock ALL live Easter Egg shows to highest visual quality (L0) with zero battery/auto downgrade!
                int bw = (int)Math.Round(Math.Min(1152.0, Math.Max(768.0, _screenW * 0.64)));
                int bh = Math.Max(432, (int)Math.Round(bw * (_screenH / _screenW)));
                FestivalSettings festEff = FestivalEngine.EffectiveSettings;
                bool reducedFlash = (festEff != null && festEff.ReducedFlashMode);
                _particleWb = new WriteableBitmap(bw, bh, 96, 96, PixelFormats.Pbgra32, null);
                _particleEngine = new ParticleShowEngine(_kind, bw, bh, _originLocalX / _screenW, _originLocalY / _screenH,
                    Environment.TickCount, reducedFlash, true, 0);
                _particleEngine.InteractiveMode = true;
                _particleImg = new MediaImage
                {
                    Source = _particleWb,
                    Stretch = Stretch.Fill,
                    IsHitTestVisible = false
                };
                RenderOptions.SetBitmapScalingMode(_particleImg, BitmapScalingMode.Linear);
                _root.Children.Add(_particleImg);

                // Crisp letter-spaced glowing vector subtitle that fades in smoothly once morph headline settles
                string subLabel = (_kind == EasterEggShowKind.ChristmasTree) ? "★   M E R R Y   &   B R I G H T   ★"
                    : ((_kind == EasterEggShowKind.SpringDragon) ? "✦   H A P P Y   N E W   Y E A R   ✦"
                    : ((_kind == EasterEggShowKind.StarryDayArmillary) ? "✦   S E I Z E   T H E   S T A R S   ✦"
                    : "☾   D R E A M   A M O N G   T H E   S T A R S   ☽"));
                MediaColor subCol = (_kind == EasterEggShowKind.ChristmasTree) ? MediaColor.FromRgb(236, 255, 224)
                    : ((_kind == EasterEggShowKind.SpringDragon) ? MediaColor.FromRgb(255, 232, 168)
                    : ((_kind == EasterEggShowKind.StarryDayArmillary) ? MediaColor.FromRgb(255, 238, 192)
                    : MediaColor.FromRgb(238, 214, 255)));
                _subtitleBanner = new TextBlock
                {
                    Text = subLabel,
                    FontSize = Math.Max(14.0, Math.Min(24.0, _screenH * 0.024)),
                    FontWeight = FontWeights.SemiBold,
                    FontFamily = new MediaFontFamily("Segoe UI"),
                    Foreground = new SolidColorBrush(subCol),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, Math.Round(_screenH * 0.25), 0, 0),
                    Opacity = 0.0,
                    IsHitTestVisible = false,
                    Effect = new DropShadowEffect { Color = subCol, BlurRadius = 18, ShadowDepth = 0, Opacity = 0.85 }
                };
                _root.Children.Add(_subtitleBanner);
            }
            else
            {
                // 100% transparent desktop physics layer for Minecraft Creeper icon explosion!
                _physicsCanvas = new Canvas
                {
                    Width = _screenW,
                    Height = _screenH,
                    Background = null,
                    IsHitTestVisible = false,
                    ClipToBounds = true
                };
                BuildCreeperPhysicsEntities();
                _root.Children.Add(_physicsCanvas);
            }

            // Subtle translucent bottom hint pill (dynamically updates per interactive act)
            _exitPillText = new TextBlock
            {
                Text = (_kind == EasterEggShowKind.CreeperBlast)
                    ? L.T("egg_hint_creeper_esc")
                    : L.T("egg_hint_next_text"),
                FontSize = 12.0,
                FontFamily = L.GetUiFontFamily(),
                Foreground = new SolidColorBrush(MediaColor.FromArgb(232, 244, 246, 255))
            };
            _exitPill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 34),
                Padding = new Thickness(16, 7, 16, 7),
                CornerRadius = new CornerRadius(18),
                Background = new SolidColorBrush(MediaColor.FromArgb(148, 18, 20, 30)),
                BorderBrush = new SolidColorBrush(MediaColor.FromArgb(110, 255, 255, 255)),
                BorderThickness = new Thickness(1.0),
                Opacity = 0.0,
                IsHitTestVisible = false,
                Child = _exitPillText
            };
            _root.Children.Add(_exitPill);

            Content = _root;
        }

        private void BuildCreeperPhysicsEntities()
        {
            FestivalSettings festCfg = FestivalEngine.EffectiveSettings;
            bool softFlash = (festCfg != null && festCfg.ReducedFlashMode);
            // Brief local emerald radial flash (softened in ReducedFlashMode for photosensitivity safety)
            RadialGradientBrush flashBr = new RadialGradientBrush(
                MediaColor.FromArgb((byte)(softFlash ? 95 : 225), 245, 255, 224),
                MediaColor.FromArgb(0, 118, 255, 96));
            flashBr.Freeze();
            _blastFlash = new Ellipse { Width = softFlash ? 180 : 320, Height = softFlash ? 180 : 320, Fill = flashBr, Opacity = softFlash ? 0.55 : 0.95 };
            Canvas.SetLeft(_blastFlash, _originLocalX - _blastFlash.Width * 0.5);
            Canvas.SetTop(_blastFlash, _originLocalY - _blastFlash.Height * 0.5);
            _physicsCanvas.Children.Add(_blastFlash);

            _shockRing = new Ellipse
            {
                Width = 96,
                Height = 96,
                Stroke = new SolidColorBrush(MediaColor.FromArgb(225, 198, 255, 144)),
                StrokeThickness = 6.0,
                Fill = null
            };
            _shockScale = new ScaleTransform(0.3, 0.3, 48, 48);
            _shockRing.RenderTransform = _shockScale;
            Canvas.SetLeft(_shockRing, _originLocalX - 48);
            Canvas.SetTop(_shockRing, _originLocalY - 48);
            _physicsCanvas.Children.Add(_shockRing);

            // 54 blocky Minecraft pixel debris chunks + glowing lime/yellow XP orbs
            MediaColor[] blockCols = new MediaColor[]
            {
                MediaColor.FromRgb(102, 212, 74),  // creeper green
                MediaColor.FromRgb(64, 152, 52),   // dark creeper green
                MediaColor.FromRgb(220, 255, 98),  // xp lime
                MediaColor.FromRgb(255, 232, 92),  // xp gold
                MediaColor.FromRgb(76, 240, 255),  // diamond glint
                MediaColor.FromRgb(236, 240, 236), // puff smoke light
                MediaColor.FromRgb(152, 160, 152)  // puff smoke mid
            };
            for (int i = 0; i < 54; i++)
            {
                bool isXpOrb = (i % 4 == 0);
                double sz = isXpOrb ? (7.0 + _rng.NextDouble() * 5.0) : (6.0 + _rng.NextDouble() * 11.0);
                SolidColorBrush br = new SolidColorBrush(blockCols[i % blockCols.Length]);
                br.Freeze();
                UIElement vis;
                if (isXpOrb)
                {
                    vis = new Ellipse { Width = sz, Height = sz, Fill = br };
                }
                else
                {
                    vis = new Rectangle { Width = sz, Height = sz, Fill = br, RadiusX = 1.0, RadiusY = 1.0 };
                }
                TranslateTransform pos = new TranslateTransform(_originLocalX, _originLocalY);
                RotateTransform rot = new RotateTransform(_rng.NextDouble() * 360.0, sz * 0.5, sz * 0.5);
                TransformGroup tg = new TransformGroup();
                tg.Children.Add(rot);
                tg.Children.Add(pos);
                vis.RenderTransform = tg;
                _physicsCanvas.Children.Add(vis);

                double ang = _rng.NextDouble() * Math.PI * 2.0;
                double spd = 240.0 + _rng.NextDouble() * 880.0;
                double life = 1.2 + _rng.NextDouble() * 2.4;
                _debris.Add(new BlastDebris
                {
                    Visual = vis,
                    Pos = pos,
                    Rot = rot,
                    X = _originLocalX - sz * 0.5,
                    Y = _originLocalY - sz * 0.5,
                    Vx = Math.Cos(ang) * spd,
                    Vy = Math.Sin(ang) * spd - (140.0 + _rng.NextDouble() * 360.0),
                    Angle = rot.Angle,
                    Spin = (_rng.NextDouble() - 0.5) * 680.0,
                    Life = life,
                    MaxLife = life
                });
            }

            // Real captured desktop app icons flying off the conveyor / FileBox!
            if (_iconSnaps != null)
            {
                for (int i = 0; i < _iconSnaps.Count; i++)
                {
                    BlastIconSnapshot snap = _iconSnaps[i];
                    if (snap == null || snap.Image == null || snap.Width < 4 || snap.Height < 4) continue;

                    double lx = snap.ScreenX - _screenLeftDip;
                    double ly = snap.ScreenY - _screenTopDip;
                    double icx = lx + snap.Width * 0.5;
                    double icy = ly + snap.Height * 0.5;

                    double dx = icx - _originLocalX;
                    double dy = icy - _originLocalY;
                    double dist = Math.Sqrt(dx * dx + dy * dy);
                    if (dist < 6.0)
                    {
                        double ra = (i * 1.13) + 0.4;
                        dx = Math.Cos(ra) * 20.0;
                        dy = Math.Sin(ra) * 20.0;
                        dist = 20.0;
                    }

                    // Stronger impulse closer to Creeper + lively varied horizontal & vertical launch across whole desktop
                    double prox = Math.Max(0.42, 1.28 - dist / 650.0);
                    double speed = (480.0 + _rng.NextDouble() * 480.0) * prox;
                    double vx = (dx / dist) * speed + (_rng.NextDouble() - 0.5) * 280.0;
                    double vy = (dy / dist) * speed * 0.65 - (240.0 + _rng.NextDouble() * 440.0);
                    // If dock is very close to top screen edge, launch slightly downward-outward so icons bounce dramatically!
                    if (_originLocalY < _screenH * 0.22)
                    {
                        vy = 180.0 + _rng.NextDouble() * 420.0;
                        vx *= 1.18;
                    }

                    MediaImage img = new MediaImage
                    {
                        Source = snap.Image,
                        Width = snap.Width,
                        Height = snap.Height,
                        Stretch = Stretch.Fill
                    };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);

                    ScaleTransform sc = new ScaleTransform(1.0, 1.0, snap.Width * 0.5, snap.Height * 0.5);
                    RotateTransform rot = new RotateTransform(0.0, snap.Width * 0.5, snap.Height * 0.5);
                    TranslateTransform pos = new TranslateTransform(lx, ly);
                    TransformGroup tg = new TransformGroup();
                    tg.Children.Add(sc);
                    tg.Children.Add(rot);
                    tg.Children.Add(pos);
                    img.RenderTransform = tg;
                    _physicsCanvas.Children.Add(img);

                    _bodies.Add(new BlastIconBody
                    {
                        Visual = img,
                        Pos = pos,
                        Rot = rot,
                        Scale = sc,
                        HomeX = lx,
                        HomeY = ly,
                        X = lx,
                        Y = ly,
                        W = snap.Width,
                        H = snap.Height,
                        Vx = vx,
                        Vy = vy,
                        Angle = 0.0,
                        Spin = ((vx >= 0) ? 1.0 : -1.0) * (180.0 + _rng.NextDouble() * 460.0)
                    });
                }
            }
        }

        private void TryFocusForEsc()
        {
            try
            {
                Activate();
                Focus();
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
        }

        private void OnStageLoaded(object sender, RoutedEventArgs e)
        {
            // Keep out of Alt-Tab while remaining interactive for instant click / Esc exit
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                int ex = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                ex |= NativeMethods.WS_EX_TOOLWINDOW;
                ex &= ~NativeMethods.WS_EX_APPWINDOW;
                NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, ex);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }

            if (_kind == EasterEggShowKind.CreeperBlast) EasterEggSoundSynth.PlayCreeperBoom();
            else if (_kind == EasterEggShowKind.ChristmasTree) EasterEggSoundSynth.PlayChristmasChime();
            else if (_kind == EasterEggShowKind.SpringDragon) EasterEggSoundSynth.PlayDragonFirework();
            else if (_kind == EasterEggShowKind.StarryDayArmillary) EasterEggSoundSynth.PlayStarryDayChord();
            else EasterEggSoundSynth.PlayStarryNightChord();

            _sw = Stopwatch.StartNew();
            _lastSec = 0.0;
            _running = true;
            FrameClock.Request(this, OnRenderTick);
        }

        private void OnStageMouseMove(object sender, MouseEventArgs e)
        {
            MediaPoint pt = e.GetPosition(_root);
            _mouseNormX = Math.Max(0.0, Math.Min(1.0, pt.X / Math.Max(1.0, _screenW)));
            _mouseNormY = Math.Max(0.0, Math.Min(1.0, pt.Y / Math.Max(1.0, _screenH)));
            _mouseActive = true;
        }

        private void OnStageLeftClick(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            if (_kind == EasterEggShowKind.CreeperBlast)
            {
                RequestExit();
                return;
            }

            // Guard against stray opening double-clicks skipping Act 1 immediately
            double nowSec = (_sw != null) ? _sw.Elapsed.TotalSeconds : 0.0;
            if (nowSec < 0.28) return;

            if (_exiting)
            {
                ForceFinishAndClose();
                return;
            }

            if (_particleEngine != null && _particleEngine.InteractiveMode)
            {
                if (_particleEngine.AdvanceInteractiveAct(nowSec))
                {
                    if (_particleEngine.InteractiveAct == 1 && _exitPillText != null)
                    {
                        _exitPillText.Text = L.T("egg_hint_next_close");
                    }
                    return;
                }
            }
            RequestExit();
        }

        private void OnStageKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                RequestExit();
            }
        }

        private void RequestExit()
        {
            if (_kind == EasterEggShowKind.CreeperBlast)
            {
                if (_returnStarted)
                {
                    // Second click/Esc snaps home instantly
                    ForceFinishAndClose();
                    return;
                }
                BeginCreeperSpringBack(0.42);
            }
            else
            {
                if (_exiting)
                {
                    ForceFinishAndClose();
                    return;
                }
                _exiting = true;
                _exitElapsed = 0.0;
                _exitDuration = 0.30;
            }
        }

        private void BeginCreeperSpringBack(double durationSec)
        {
            _returnStarted = true;
            _returnElapsed = 0.0;
            _returnDuration = Math.Max(0.22, durationSec);
            for (int i = 0; i < _bodies.Count; i++)
            {
                BlastIconBody b = _bodies[i];
                b.StartRetX = b.X;
                b.StartRetY = b.Y;
                // Wrap angle to shortest path [-180, 180] so icons unwind neatly without dizzy spinning
                double a = b.Angle % 360.0;
                if (a > 180.0) a -= 360.0;
                if (a < -180.0) a += 360.0;
                b.StartRetAngle = a;
            }
        }

        private void OnRenderTick(object sender, EventArgs e)
        {
            if (!_running || _sw == null) return;

            // Reliable global Escape poll so Esc works even if another app grabbed focus!
            bool escDown = ((GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0);
            if (escDown && !_escWasDown)
            {
                _escWasDown = true;
                RequestExit();
                return;
            }
            _escWasDown = escDown;

            double now = _sw.Elapsed.TotalSeconds;
            double dt = now - _lastSec;
            // C7: Hard 60 FPS ceiling on Easter Egg Stage so uncapped/240Hz modes never burn a full CPU core!
            if (dt < (1.0 / 62.0)) return;
            if (dt > 0.05) dt = 0.05;
            _lastSec = now;

            if (_kind == EasterEggShowKind.CreeperBlast)
            {
                TickCreeperBlast(dt, now);
            }
            else
            {
                TickParticleShow(dt, now);
            }
        }

        private void TickParticleShow(double dt, double elapsed)
        {
            double fade = 1.0;
            if (_exiting)
            {
                _exitElapsed += dt;
                fade = Math.Max(0.0, 1.0 - _exitElapsed / _exitDuration);
                if (fade <= 0.001)
                {
                    ForceFinishAndClose();
                    return;
                }
            }
            else if (_particleEngine.InteractiveMode)
            {
                if (_particleEngine.IsScatterComplete)
                {
                    ForceFinishAndClose();
                    return;
                }
            }
            else if (elapsed >= _particleEngine.TotalDuration)
            {
                ForceFinishAndClose();
                return;
            }

            double vigIn = Math.Min(1.0, elapsed / 0.45);
            double vigOut = _particleEngine.GetInteractiveVignetteOutFactor(elapsed);
            if (_vignetteBg != null) _vignetteBg.Opacity = vigIn * vigOut * fade;
            if (_subtitleBanner != null)
            {
                double subIn = _particleEngine.GetInteractiveSubtitleAlpha(elapsed);
                _subtitleBanner.Opacity = subIn * vigOut * fade * 0.92;
            }
            if (_exitPill != null) _exitPill.Opacity = Math.Min(1.0, Math.Max(0.0, (elapsed - 0.45) / 0.40)) * vigOut * fade * 0.90;

            _particleEngine.StepAndRender(dt, elapsed, _mouseNormX, _mouseNormY, _mouseActive, fade, _particleWb);
        }

        private void TickCreeperBlast(double dt, double elapsed)
        {
            // Local flash & shockwave fade (0..0.46s)
            if (_blastFlash != null)
            {
                double fOp = Math.Max(0.0, 1.0 - elapsed / 0.34);
                _blastFlash.Opacity = fOp * fOp * 0.92;
                if (fOp <= 0.01 && _blastFlash.Visibility == Visibility.Visible) _blastFlash.Visibility = Visibility.Collapsed;
            }
            if (_shockRing != null && _shockScale != null)
            {
                double st = Math.Min(1.0, elapsed / 0.46);
                double sc = 0.3 + st * 5.8;
                _shockScale.ScaleX = sc;
                _shockScale.ScaleY = sc;
                _shockRing.Opacity = Math.Max(0.0, (1.0 - st) * (1.0 - st) * 0.92);
                if (st >= 1.0 && _shockRing.Visibility == Visibility.Visible) _shockRing.Visibility = Visibility.Collapsed;
            }

            // Update blocky Minecraft debris & XP orbs
            for (int i = _debris.Count - 1; i >= 0; i--)
            {
                BlastDebris d = _debris[i];
                d.Life -= dt;
                if (d.Life <= 0.0)
                {
                    _physicsCanvas.Children.Remove(d.Visual);
                    _debris.RemoveAt(i);
                    continue;
                }
                d.Vy += 1280.0 * dt;
                d.X += d.Vx * dt;
                d.Y += d.Vy * dt;
                if (d.Y > _screenH - 12.0) { d.Y = _screenH - 12.0; d.Vy = -Math.Abs(d.Vy) * 0.56; d.Vx *= 0.84; }
                if (d.X < 0.0) { d.X = 0.0; d.Vx = Math.Abs(d.Vx) * 0.65; }
                if (d.X > _screenW - 12.0) { d.X = _screenW - 12.0; d.Vx = -Math.Abs(d.Vx) * 0.65; }
                d.Angle += d.Spin * dt;
                d.Pos.X = d.X; d.Pos.Y = d.Y;
                d.Rot.Angle = d.Angle;
                double op = Math.Min(1.0, d.Life / (d.MaxLife * 0.35));
                if (_returnStarted) op *= Math.Max(0.0, 1.0 - _returnElapsed / _returnDuration);
                d.Visual.Opacity = op;
            }

            if (_exitPill != null)
            {
                double pillOp = Math.Min(1.0, Math.Max(0.0, (elapsed - 0.30) / 0.35)) * 0.92;
                if (_returnStarted) pillOp *= Math.Max(0.0, 1.0 - _returnElapsed / (_returnDuration * 0.6));
                _exitPill.Opacity = pillOp;
            }

            // Auto-begin magnetic spring-back after 5.2s of chaotic bouncing (or 1.6s if dock was empty)
            double bounceLimit = (_bodies.Count > 0) ? 5.2 : 1.6;
            if (!_returnStarted && elapsed >= bounceLimit)
            {
                BeginCreeperSpringBack(0.76);
            }

            if (!_returnStarted)
            {
                double gravity = 1580.0;
                double mx = _mouseNormX * _screenW;
                double my = _mouseNormY * _screenH;

                for (int i = 0; i < _bodies.Count; i++)
                {
                    BlastIconBody b = _bodies[i];
                    b.Vy += gravity * dt;
                    double air = Math.Exp(-0.18 * dt);
                    b.Vx *= air;
                    b.X += b.Vx * dt;
                    b.Y += b.Vy * dt;
                    b.Angle += b.Spin * dt;

                    // Playful mouse-cursor bat/nudge if user waves mouse near bouncing icons!
                    if (_mouseActive)
                    {
                        double bcx = b.X + b.W * 0.5;
                        double bcy = b.Y + b.H * 0.5;
                        double mdx = bcx - mx;
                        double mdy = bcy - my;
                        double hitR = Math.Max(b.W, b.H) * 0.62;
                        double md2 = mdx * mdx + mdy * mdy;
                        if (md2 < hitR * hitR && md2 > 1.0)
                        {
                            double md = Math.Sqrt(md2);
                            b.Vx += (mdx / md) * 920.0 * dt;
                            b.Vy += (mdy / md) * 920.0 * dt - 420.0 * dt;
                            b.Spin += ((mdx >= 0) ? 1.0 : -1.0) * 320.0 * dt;
                        }
                    }

                    // Screen edge elastic collisions with subtle squash-and-stretch impact!
                    double maxX = _screenW - b.W;
                    double maxY = _screenH - b.H - 2.0;
                    if (b.Y > maxY)
                    {
                        b.Y = maxY;
                        if (Math.Abs(b.Vy) > 130.0) b.SquashTimer = 0.14;
                        b.Vy = -Math.Abs(b.Vy) * 0.72;
                        b.Vx *= 0.89;
                        b.Spin = b.Vx * 0.52;
                    }
                    else if (b.Y < 0.0)
                    {
                        b.Y = 0.0;
                        b.Vy = Math.Abs(b.Vy) * 0.76;
                        b.SquashTimer = 0.10;
                    }
                    if (b.X < 0.0)
                    {
                        b.X = 0.0;
                        b.Vx = Math.Abs(b.Vx) * 0.78;
                        b.Spin = -b.Spin * 0.72;
                        b.SquashTimer = 0.10;
                    }
                    else if (b.X > maxX)
                    {
                        b.X = maxX;
                        b.Vx = -Math.Abs(b.Vx) * 0.78;
                        b.Spin = -b.Spin * 0.72;
                        b.SquashTimer = 0.10;
                    }
                }

                // Soft pairwise elastic bounce so icons collide with EACH OTHER cleanly!
                for (int i = 0; i < _bodies.Count; i++)
                {
                    BlastIconBody a = _bodies[i];
                    double ar = Math.Min(a.W, a.H) * 0.44;
                    double acx = a.X + a.W * 0.5;
                    double acy = a.Y + a.H * 0.5;
                    for (int j = i + 1; j < _bodies.Count; j++)
                    {
                        BlastIconBody b = _bodies[j];
                        double br = Math.Min(b.W, b.H) * 0.44;
                        double minD = ar + br;
                        double dx = (b.X + b.W * 0.5) - acx;
                        double dy = (b.Y + b.H * 0.5) - acy;
                        double d2 = dx * dx + dy * dy;
                        if (d2 >= minD * minD || d2 < 0.01) continue;
                        double d = Math.Sqrt(d2);
                        double nx = dx / d, ny = dy / d;
                        double overlap = (minD - d) * 0.52;
                        a.X -= nx * overlap; a.Y -= ny * overlap;
                        b.X += nx * overlap; b.Y += ny * overlap;
                        double rvx = b.Vx - a.Vx, rvy = b.Vy - a.Vy;
                        double vn = rvx * nx + rvy * ny;
                        if (vn < 0.0)
                        {
                            double imp = -0.84 * vn;
                            a.Vx -= imp * nx; a.Vy -= imp * ny;
                            b.Vx += imp * nx; b.Vy += imp * ny;
                        }
                    }
                }

                for (int i = 0; i < _bodies.Count; i++)
                {
                    BlastIconBody b = _bodies[i];
                    b.Pos.X = b.X;
                    b.Pos.Y = b.Y;
                    b.Rot.Angle = b.Angle;
                    if (b.SquashTimer > 0.0)
                    {
                        b.SquashTimer = Math.Max(0.0, b.SquashTimer - dt);
                        double sq = Math.Sin((b.SquashTimer / 0.14) * Math.PI) * 0.18;
                        b.Scale.ScaleX = 1.0 + sq;
                        b.Scale.ScaleY = Math.Max(0.78, 1.0 - sq);
                    }
                    else
                    {
                        b.Scale.ScaleX = 1.0;
                        b.Scale.ScaleY = 1.0;
                    }
                }
            }
            else
            {
                // Magnetic spring-back along EaseOutBack curve straight back into exact conveyor slots!
                _returnElapsed += dt;
                double t = Math.Min(1.0, _returnElapsed / _returnDuration);
                if (t >= 0.72 && !_returnSoundPlayed && _bodies.Count > 0)
                {
                    _returnSoundPlayed = true;
                    EasterEggSoundSynth.PlayIconReturnPop();
                }
                const double c1 = 1.35;
                double c3 = c1 + 1.0;
                double u = t - 1.0;
                double ease = 1.0 + c3 * u * u * u + c1 * u * u;
                double rotEase = 1.0 - Math.Pow(1.0 - t, 3.0);

                for (int i = 0; i < _bodies.Count; i++)
                {
                    BlastIconBody b = _bodies[i];
                    b.Pos.X = b.StartRetX + (b.HomeX - b.StartRetX) * ease;
                    b.Pos.Y = b.StartRetY + (b.HomeY - b.StartRetY) * ease;
                    b.Rot.Angle = b.StartRetAngle * (1.0 - rotEase);
                    b.Scale.ScaleX = 1.0;
                    b.Scale.ScaleY = 1.0;
                }

                if (t >= 1.0)
                {
                    ForceFinishAndClose();
                }
            }
        }

        private void RestoreHostIconsOnce()
        {
            if (_restored) return;
            _restored = true;
            if (_onRestoreIcons != null)
            {
                try { _onRestoreIcons(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
            }
        }

        private void ForceFinishAndClose()
        {
            _running = false;
            FrameClock.Release(this);
            RestoreHostIconsOnce();
            if (_active == this) _active = null;
            try { Close(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalEasterEggStageWindow"); }
        }

        private void OnStageClosed(object sender, EventArgs e)
        {
            _running = false;
            FrameClock.Release(this);
            RestoreHostIconsOnce();
            if (_active == this) _active = null;
        }
    }
}
