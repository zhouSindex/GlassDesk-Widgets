using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Forms = System.Windows.Forms;
using MediaColor = System.Windows.Media.Color;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaPoint = System.Windows.Point;
using MediaPath = System.Windows.Shapes.Path;
using MediaImage = System.Windows.Controls.Image;

namespace GlassDesk
{
    internal class FestivalBurstParticle
    {
        public UIElement Visual;
        public TranslateTransform Pos;
        public RotateTransform Rot;
        public ScaleTransform Scale;
        public double X;
        public double Y;
        public double Vx;
        public double Vy;
        public double Gravity;
        public double Drag;
        public double Angle;
        public double Spin;
        public double Life;
        public double MaxLife;
        public bool IsText;
        public bool IsRing;
    }

    internal static class FestivalEasterEggBurst
    {
        private static readonly Random Rng = new Random();

        public static string GetPrimaryEmblemResource(string festivalKey, bool secondary)
        {
            string k = (festivalKey ?? "").ToLowerInvariant();
            if (k == "spring_festival") return secondary ? "GlassDesk.fest.sf_pagoda.png" : "GlassDesk.fest.sf_lantern.png";
            if (k == "christmas")       return secondary ? "GlassDesk.fest.xmas_snowman.png" : "GlassDesk.fest.xmas_tree.png";
            if (k == "sakura")          return secondary ? "GlassDesk.fest.sakura_chime.png" : "GlassDesk.fest.sakura_branch.png";
            if (k == "mid_autumn")      return secondary ? "GlassDesk.fest.ma_rabbit.png" : "GlassDesk.fest.ma_moon.png";
            if (k == "valentine")       return secondary ? "GlassDesk.fest.val_balloon.png" : "GlassDesk.fest.val_rose.png";
            if (k == "new_year")        return secondary ? "GlassDesk.fest.ny_crown.png" : "GlassDesk.fest.ny_popper.png";
            if (k == "halloween")       return secondary ? "GlassDesk.fest.hw_cat.png" : "GlassDesk.fest.hw_pumpkin.png";
            if (k == "minecraft")       return secondary ? "GlassDesk.fest.mc_bee.png" : "GlassDesk.fest.mc_diamond.png";
            if (k == "naiwa")           return secondary ? "GlassDesk.naiwa_cut_laugh.png" : "GlassDesk.naiwa_cut_heart.png";
            return null;
        }

        public static void Spawn(
            Canvas hostCanvas,
            List<FestivalBurstParticle> pool,
            string festivalKey,
            double originX,
            double originY,
            string tagHint,
            bool compact)
        {
            if (hostCanvas == null || pool == null) return;
            string k = (festivalKey ?? "none").ToLowerInvariant();
            if (k == "naiwa")
            {
                NaiwaAudioPlayer.PlayThunderLaugh();
            }

            // Cap active particle pool so rapid spam-clicking stays silky smooth
            while (pool.Count > 75)
            {
                hostCanvas.Children.Remove(pool[0].Visual);
                pool.RemoveAt(0);
            }

            MediaColor[] colors;
            string[] words;
            string[] glyphs;
            double gravity = 165.0;

            if (k == "spring_festival")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 214, 72),
                    MediaColor.FromRgb(255, 76, 68),
                    MediaColor.FromRgb(255, 240, 148),
                    MediaColor.FromRgb(255, 148, 52)
                };
                words = new string[] { "福", "大吉", "旺!", "暴富", "如意" };
                glyphs = new string[] { "✦", "●", "◆", "福" };
            }
            else if (k == "christmas")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 255, 255),
                    MediaColor.FromRgb(142, 224, 255),
                    MediaColor.FromRgb(255, 216, 88),
                    MediaColor.FromRgb(255, 92, 108)
                };
                words = new string[] { "Merry!", "❄", "HoHo!", "Jingle♪" };
                glyphs = new string[] { "❄", "✦", "★", "●" };
                gravity = 88.0;
            }
            else if (k == "sakura")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 186, 212),
                    MediaColor.FromRgb(255, 224, 236),
                    MediaColor.FromRgb(255, 142, 184),
                    MediaColor.FromRgb(255, 244, 248)
                };
                words = new string[] { "满开 ✿", "叮铃♪", "春风", "❀" };
                glyphs = new string[] { "✿", "❀", "✦", "●" };
                gravity = 62.0;
            }
            else if (k == "mid_autumn")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 224, 112),
                    MediaColor.FromRgb(255, 246, 192),
                    MediaColor.FromRgb(255, 186, 142),
                    MediaColor.FromRgb(255, 162, 198)
                };
                words = new string[] { "团圆", "赏月✦", "玉兔♪", "桂香" };
                glyphs = new string[] { "✦", "★", "●", "✿" };
                gravity = 76.0;
            }
            else if (k == "valentine")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 86, 132),
                    MediaColor.FromRgb(255, 152, 186),
                    MediaColor.FromRgb(255, 220, 232),
                    MediaColor.FromRgb(255, 206, 118)
                };
                words = new string[] { "Love ♥", "Sweet!", "心动♥", "♥♥" };
                glyphs = new string[] { "♥", "♡", "✦", "✿" };
                gravity = 58.0;
            }
            else if (k == "new_year")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 220, 82),
                    MediaColor.FromRgb(108, 218, 255),
                    MediaColor.FromRgb(255, 118, 178),
                    MediaColor.FromRgb(168, 255, 132)
                };
                words = new string[] { "Happy!", "干杯✨", "好运+", "BOOM!" };
                glyphs = new string[] { "★", "✦", "◆", "●" };
                gravity = 148.0;
            }
            else if (k == "halloween")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 154, 42),
                    MediaColor.FromRgb(194, 128, 255),
                    MediaColor.FromRgb(112, 242, 218),
                    MediaColor.FromRgb(255, 224, 108)
                };
                words = new string[] { "Boo!", "Treat!", "喵~✦", "Trick!" };
                glyphs = new string[] { "✦", "★", "◆", "●" };
                gravity = 92.0;
            }
            else if (k == "minecraft")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(126, 255, 78),
                    MediaColor.FromRgb(238, 255, 96),
                    MediaColor.FromRgb(78, 240, 255),
                    MediaColor.FromRgb(92, 222, 118)
                };
                words = string.Equals(tagHint, "creeper", StringComparison.OrdinalIgnoreCase)
                    ? new string[] { "Tsss... +XP!", "SAFE BOOM!" }
                    : new string[] { "+10 XP", "Buzz♪", "Diamond!", "✦ +XP" };
                glyphs = new string[] { "■", "◆", "●", "✦" };
                gravity = 160.0;
            }
            else if (k == "btth")
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(60, 232, 214),
                    MediaColor.FromRgb(102, 191, 255),
                    MediaColor.FromRgb(181, 120, 255),
                    MediaColor.FromRgb(255, 115, 198),
                    MediaColor.FromRgb(255, 155, 61),
                    MediaColor.FromRgb(255, 232, 158)
                };
                words = new string[] { "异火!", "佛怒火莲", "青莲地心火", "帝炎 ✦" };
                glyphs = new string[] { "✦", "◆", "●", "✧" };
                gravity = -48.0; // Embers rise naturally!
            }
            else if (k == "starry")
            {
                bool isDay = StarryThemeRenderer.IsCurrentDay();
                if (isDay)
                {
                    colors = new MediaColor[]
                    {
                        MediaColor.FromRgb(255, 244, 204),
                        MediaColor.FromRgb(255, 212, 114),
                        MediaColor.FromRgb(224, 174, 78),
                        MediaColor.FromRgb(255, 252, 238)
                    };
                    words = new string[] { "✦", "Solstice", "Orbit ✦", "✧" };
                    glyphs = new string[] { "✦", "✧", "●", "◆" };
                    gravity = 42.0;
                }
                else
                {
                    colors = new MediaColor[]
                    {
                        MediaColor.FromRgb(255, 248, 255),
                        MediaColor.FromRgb(214, 152, 255),
                        MediaColor.FromRgb(252, 168, 242),
                        MediaColor.FromRgb(166, 198, 255)
                    };
                    words = new string[] { "✦", "Nebula", "Lunar ☾", "✧" };
                    glyphs = new string[] { "✦", "✧", "◆", "●" };
                    gravity = 36.0;
                }
            }
            else
            {
                colors = new MediaColor[]
                {
                    MediaColor.FromRgb(255, 234, 72),
                    MediaColor.FromRgb(82, 236, 255),
                    MediaColor.FromRgb(255, 148, 82)
                };
                words = new string[] { "哈哈哈⚡", "雷霆!", "嘎嘎嘎!" };
                glyphs = new string[] { "⚡", "★", "✦", "●" };
                gravity = 135.0;
            }

            int count = compact ? 11 : 16;
            double speedScale = compact ? 0.72 : 1.0;
            for (int i = 0; i < count; i++)
            {
                double ang = -Math.PI + (Rng.NextDouble() * Math.PI * 1.45 - Math.PI * 0.22);
                double spd = (55.0 + Rng.NextDouble() * 115.0) * speedScale;
                MediaColor col = colors[Rng.Next(colors.Length)];
                SolidColorBrush br = new SolidColorBrush(col);
                br.Freeze();

                UIElement vis;
                if (i % 3 == 0)
                {
                    double sz = compact ? (4.5 + Rng.NextDouble() * 3.0) : (5.0 + Rng.NextDouble() * 4.0);
                    vis = new Ellipse
                    {
                        Width = sz,
                        Height = sz,
                        Fill = br,
                        IsHitTestVisible = false
                    };
                }
                else
                {
                    string gl = glyphs[Rng.Next(glyphs.Length)];
                    vis = new TextBlock
                    {
                        Text = gl,
                        FontSize = (compact ? 9.5 : 11.5) + Rng.NextDouble() * 4.0,
                        FontWeight = FontWeights.Bold,
                        Foreground = br,
                        IsHitTestVisible = false
                    };
                }

                TranslateTransform pos = new TranslateTransform(originX, originY);
                RotateTransform rot = new RotateTransform(Rng.NextDouble() * 360.0, 5, 5);
                ScaleTransform sc = new ScaleTransform(1.0, 1.0, 5, 5);
                TransformGroup tg = new TransformGroup();
                tg.Children.Add(sc);
                tg.Children.Add(rot);
                tg.Children.Add(pos);
                vis.RenderTransform = tg;
                hostCanvas.Children.Add(vis);

                double maxLife = 0.78 + Rng.NextDouble() * 0.62;
                pool.Add(new FestivalBurstParticle
                {
                    Visual = vis,
                    Pos = pos,
                    Rot = rot,
                    Scale = sc,
                    X = originX,
                    Y = originY,
                    Vx = Math.Cos(ang) * spd,
                    Vy = Math.Sin(ang) * spd - (compact ? 18.0 : 32.0),
                    Gravity = gravity,
                    Drag = 0.96,
                    Angle = rot.Angle,
                    Spin = (Rng.NextDouble() - 0.5) * 320.0,
                    Life = maxLife,
                    MaxLife = maxLife,
                    IsText = false
                });
            }

            bool isFlagshipHero =
                (string.Equals(k, "christmas", StringComparison.OrdinalIgnoreCase) && string.Equals(tagHint, "tree", StringComparison.OrdinalIgnoreCase)) ||
                (string.Equals(k, "spring_festival", StringComparison.OrdinalIgnoreCase) && string.Equals(tagHint, "dragon", StringComparison.OrdinalIgnoreCase)) ||
                (string.Equals(k, "minecraft", StringComparison.OrdinalIgnoreCase) && string.Equals(tagHint, "creeper", StringComparison.OrdinalIgnoreCase)) ||
                string.Equals(k, "starry", StringComparison.OrdinalIgnoreCase);

            if (isFlagshipHero)
            {
                // Luminous expanding shockwave ring + extra glowing sparks (NO plain text pill bubble!)
                double ringSz = compact ? 38.0 : 54.0;
                MediaColor ringCol = colors[0];
                Ellipse ring = new Ellipse
                {
                    Width = ringSz,
                    Height = ringSz,
                    Stroke = new SolidColorBrush(MediaColor.FromArgb(230, ringCol.R, ringCol.G, ringCol.B)),
                    StrokeThickness = compact ? 2.2 : 3.0,
                    Fill = null,
                    IsHitTestVisible = false
                };
                TranslateTransform rPos = new TranslateTransform(originX - ringSz * 0.5, originY - ringSz * 0.5);
                ScaleTransform rSc = new ScaleTransform(0.28, 0.28, ringSz * 0.5, ringSz * 0.5);
                TransformGroup rTg = new TransformGroup();
                rTg.Children.Add(rSc);
                rTg.Children.Add(rPos);
                ring.RenderTransform = rTg;
                hostCanvas.Children.Add(ring);
                pool.Add(new FestivalBurstParticle
                {
                    Visual = ring,
                    Pos = rPos,
                    Scale = rSc,
                    X = originX - ringSz * 0.5,
                    Y = originY - ringSz * 0.5,
                    Life = 0.52,
                    MaxLife = 0.52,
                    IsRing = true
                });

                // Second delicate inner star-halo burst for richer visual flair
                int extra = compact ? 6 : 12;
                for (int e = 0; e < extra; e++)
                {
                    double ang = (e / (double)extra) * Math.PI * 2.0 + Rng.NextDouble() * 0.25;
                    double spd = (42.0 + Rng.NextDouble() * 98.0) * speedScale;
                    MediaColor ec = colors[e % colors.Length];
                    double rDot = 4.0 + Rng.NextDouble() * 4.5;
                    RadialGradientBrush orbBr = new RadialGradientBrush(
                        MediaColor.FromArgb(245, 255, 252, 246),
                        MediaColor.FromArgb(0, ec.R, ec.G, ec.B));
                    orbBr.Freeze();
                    Ellipse orb = new Ellipse { Width = rDot * 2.2, Height = rDot * 2.2, Fill = orbBr, IsHitTestVisible = false };
                    TranslateTransform ep = new TranslateTransform(originX - rDot, originY - rDot);
                    ScaleTransform es = new ScaleTransform(1.0, 1.0, rDot, rDot);
                    TransformGroup etg = new TransformGroup();
                    etg.Children.Add(es); etg.Children.Add(ep);
                    orb.RenderTransform = etg;
                    hostCanvas.Children.Add(orb);
                    double ml = 0.65 + Rng.NextDouble() * 0.45;
                    pool.Add(new FestivalBurstParticle
                    {
                        Visual = orb,
                        Pos = ep,
                        Scale = es,
                        X = originX - rDot,
                        Y = originY - rDot,
                        Vx = Math.Cos(ang) * spd,
                        Vy = Math.Sin(ang) * spd - 16.0,
                        Gravity = gravity * 0.45,
                        Drag = 0.95,
                        Life = ml,
                        MaxLife = ml
                    });
                }
                return;
            }

            // Cute rising floating caption toast for secondary/supporting props
            string caption = words[Rng.Next(words.Length)];
            MediaColor txtCol = colors[0];
            SolidColorBrush txtBr = new SolidColorBrush(txtCol);
            txtBr.Freeze();
            SolidColorBrush pillBg = new SolidColorBrush(MediaColor.FromArgb(165, 22, 18, 36));
            pillBg.Freeze();
            Border toast = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(6, 1.5, 6, 1.5),
                Background = pillBg,
                BorderBrush = txtBr,
                BorderThickness = new Thickness(0.9),
                IsHitTestVisible = false,
                Child = new TextBlock
                {
                    Text = caption,
                    FontSize = compact ? 10.0 : 11.0,
                    FontWeight = FontWeights.Bold,
                    FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                    Foreground = txtBr
                }
            };
            TranslateTransform tPos = new TranslateTransform(originX - 22.0, originY - 16.0);
            ScaleTransform tSc = new ScaleTransform(0.75, 0.75, 22, 10);
            TransformGroup tTg = new TransformGroup();
            tTg.Children.Add(tSc);
            tTg.Children.Add(tPos);
            toast.RenderTransform = tTg;
            hostCanvas.Children.Add(toast);

            pool.Add(new FestivalBurstParticle
            {
                Visual = toast,
                Pos = tPos,
                Rot = null,
                Scale = tSc,
                X = originX - 22.0,
                Y = originY - 16.0,
                Vx = (Rng.NextDouble() - 0.5) * 14.0,
                Vy = compact ? -28.0 : -36.0,
                Gravity = -6.0,
                Drag = 0.985,
                Life = 1.25,
                MaxLife = 1.25,
                IsText = true
            });
        }

        public static bool TickPool(Canvas hostCanvas, List<FestivalBurstParticle> pool, double dt)
        {
            if (pool == null || pool.Count == 0) return false;
            double dragStep = Math.Pow(0.96, dt * 60.0);
            for (int i = pool.Count - 1; i >= 0; i--)
            {
                FestivalBurstParticle p = pool[i];
                p.Life -= dt;
                if (p.Life <= 0.0)
                {
                    if (hostCanvas != null) hostCanvas.Children.Remove(p.Visual);
                    pool.RemoveAt(i);
                    continue;
                }
                double frac = p.Life / p.MaxLife;
                if (p.IsRing)
                {
                    double prog = 1.0 - frac;
                    double rs = 0.28 + (1.0 - (1.0 - prog) * (1.0 - prog)) * 2.15;
                    p.Scale.ScaleX = rs;
                    p.Scale.ScaleY = rs;
                    p.Visual.Opacity = frac * frac * 0.92;
                    continue;
                }
                p.Vy += p.Gravity * dt;
                if (!p.IsText)
                {
                    p.Vx *= dragStep;
                    p.Vy *= dragStep;
                }
                p.X += p.Vx * dt;
                p.Y += p.Vy * dt;
                p.Pos.X = p.X;
                p.Pos.Y = p.Y;

                if (p.Rot != null)
                {
                    p.Angle += p.Spin * dt;
                    p.Rot.Angle = p.Angle;
                }
                if (p.IsText)
                {
                    double pop = (frac > 0.82) ? (0.75 + (1.0 - frac) / 0.18 * 0.35) : 1.05;
                    p.Scale.ScaleX = pop;
                    p.Scale.ScaleY = pop;
                    p.Visual.Opacity = (frac < 0.35) ? (frac / 0.35) : 1.0;
                }
                else
                {
                    double s = 0.55 + 0.55 * Math.Min(1.0, frac * 1.4);
                    p.Scale.ScaleX = s;
                    p.Scale.ScaleY = s;
                    p.Visual.Opacity = (frac < 0.45) ? (frac / 0.45) : 1.0;
                }
            }
            return pool.Count > 0;
        }
    }

    public class FestivalFrameDecorWindow : Window
    {
        // Generous safety margins for 60%-150% scale, glow halos, charge rings, and Easter egg bursts
        public const double PadTop = 148.0;
        public const double PadLeft = 112.0;
        public const double PadRight = 112.0;
        public const double PadBottom = 96.0;

        private class AnimProp
        {
            public RotateTransform Sway;
            public TranslateTransform Bob;
            public ScaleTransform Scale;
            public UIElement GlowEl;
            public UIElement FlashOverlay;
            public double Phase;
            public double Speed;
            public double SwayAmp;
            public double BobAmp;
            public double BaseGlowOp;
            public bool IsHovered;
            public double CurScale = 1.0;
            public double BoostTimer = 0.0;
            public double BoostSwayDir = 1.0;
            public bool IsCreeper = false;
        }

        private Canvas _canvas;
        private Canvas _burstCanvas;
        private IntPtr _hwnd;
        private IntPtr _hostHwnd;
        private bool _pinToDesktop = true;
        private bool _allowClose = false;

        private string _activeKey = "none";
        private bool _starryIsDay = false;
        private StarryDecorHostElement _starryDecorHost;
        private BtthDockedDecorElement _btthDecorHost;
        private PanelMiniCharmElement _panelMiniCharm;
        private Action _onBtthReplayRequested;
        private double _btthDockScale = 1.0;
        private double _btthHeadroomDip = 120.0;
        private double _btthCrossfadeAlpha = 1.0;
        private bool _btthAwaitingLanding = false;
        private bool _forcePanelMode = false;
        private bool _btthHoldActive = false;
        private bool _btthHoldFired = false;
        private double _btthHoldElapsed = 0.0;
        private MediaPoint _btthHoldStartPt;
        private UIElement _btthHoldEl;
        private double _starryClickBoost = 0.0;
        private double _starryFrameAccum = 0.0;
        private double _hostW = 0;
        private double _hostH = 0;
        private double _hostCorner = 10;
        private bool _isFeathered = false;
        private double _topScale = 1.0;
        private double _userScale = 0.60;
        private int _opacityPercent = 32;

        // Flagship hero interactive callbacks (host provides icon capture/restore for Creeper blast!)
        private Func<List<BlastIconSnapshot>> _captureBlastIcons;
        private Action _restoreBlastIcons;
        private Action _wakeHostLoop;

        // Self-contained high-FPS timer active ONLY during 0.55s long-press charge or 0.70s Creeper fuse (0% idle CPU!)
        private System.Windows.Threading.DispatcherTimer _heroActionTimer;
        private System.Diagnostics.Stopwatch _heroActionSw;
        private double _heroActionLastSec = 0.0;

        // Long-press circular charge ring state (Christmas tree / Dragon / Starry Armillary / Starry Crescent)
        private const double HoldTriggerSeconds = 0.55;
        private bool _holdActive = false;
        private bool _holdFired = false;
        private double _holdElapsed = 0.0;
        private double _holdCx = 0.0, _holdCy = 0.0, _holdRadius = 28.0;
        private EasterEggShowKind _holdShowKind;
        private UIElement _holdSourceEl;
        private AnimProp _holdAnimProp;
        private MediaColor _holdRingColor;
        private Ellipse _chargeRingBg;
        private MediaPath _chargeRingArc;

        // Minecraft Creeper 0.70s hiss/flash/swell fuse state
        private const double CreeperFuseSeconds = 0.70;
        private bool _creeperFuseActive = false;
        private double _creeperFuseElapsed = 0.0;
        private double _creeperCx = 0.0, _creeperCy = 0.0;
        private AnimProp _creeperProp;

        internal void SetBlastTargetCallbacks(Func<List<BlastIconSnapshot>> captureCb, Action restoreCb, Action wakeHostLoop)
        {
            _captureBlastIcons = captureCb;
            _restoreBlastIcons = restoreCb;
            _wakeHostLoop = wakeHostLoop;
        }

        public void SetBtthHooks(double dockScale, Action onReplayRequested)
        {
            _btthDockScale = Math.Max(0.60, Math.Min(1.50, dockScale));
            _onBtthReplayRequested = onReplayRequested;
        }

        public void SetBtthCrossfadeAlpha(double alpha)
        {
            _btthCrossfadeAlpha = Math.Max(0.0, Math.Min(1.0, alpha));
            if (_btthDecorHost != null) _btthDecorHost.SetCrossfadeAlpha(_btthCrossfadeAlpha);
        }

        public Size GetBtthCrownSizeDip()
        {
            if (_btthDecorHost == null || _btthDecorHost.IsCrownHidden) return Size.Empty;
            return new Size(_btthDecorHost.CrownWidthDip, _btthDecorHost.CrownHeightDip);
        }

        public void SetBtthAwaitingLanding(bool awaiting)
        {
            _btthAwaitingLanding = awaiting;
            if (_btthDecorHost != null) _btthDecorHost.SetAwaitingLanding(awaiting);
        }

        public void TriggerBtthLandingIgnition()
        {
            _btthAwaitingLanding = false;
            if (_btthDecorHost != null) _btthDecorHost.TriggerLandingIgnition();
            if (_wakeHostLoop != null)
            {
                try { _wakeHostLoop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); }
            }
        }

        public void SetBtthSettledFullState()
        {
            _btthAwaitingLanding = false;
            if (_btthDecorHost != null) _btthDecorHost.SetSettledFullState();
        }

        public void SetForcePanelMode(bool forcePanel)
        {
            _forcePanelMode = forcePanel;
        }

        private List<AnimProp> _animProps = new List<AnimProp>();
        private List<FestivalBurstParticle> _burstParticles = new List<FestivalBurstParticle>();

        // Naiwa peeking frame prop animation
        private MediaImage _naiwaPeekImg;
        private TranslateTransform _naiwaPeekShake;
        private ScaleTransform _naiwaPeekScale;
        private FrameworkElement _naiwaBoltCrown;
        private double _naiwaBaseScale = 1.0;
        private double _naiwaLaughTimer = 0.0;
        private int _naiwaPoseToggle = 0;

        public IntPtr Handle { get { return _hwnd; } }
        public bool HasActiveBurst
        {
            get
            {
                return _burstParticles.Count > 0 || _starryClickBoost > 0.01 || _holdActive || _creeperFuseActive
                    || _btthHoldActive
                    || (_btthDecorHost != null && (_btthDecorHost.IsHoldOrReleaseActive
                        || (_btthDecorHost.IgnitionElapsedSec >= 0.0 && !_btthDecorHost.IsIgnitionSettled)));
            }
        }

        public FestivalFrameDecorWindow()
        {
            Title = "GlassDesk Festival Decor";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            AllowsTransparency = true;
            Background = MediaBrushes.Transparent;
            Focusable = false;
            Topmost = false;

            Grid root = new Grid { Background = null };
            // Background = null ensures 100% mouse click-through on all transparent pixels!
            // Only the discrete opaque 3D ornament sprites intercept clicks for interactive Easter eggs.
            _canvas = new Canvas
            {
                Background = null,
                ClipToBounds = false
            };
            _burstCanvas = new Canvas
            {
                Background = null,
                IsHitTestVisible = false,
                ClipToBounds = false
            };
            root.Children.Add(_canvas);
            root.Children.Add(_burstCanvas);
            Content = root;

            SourceInitialized += OnSourceInitialized;
            Closing += OnWindowClosing;
            NaiwaAudioPlayer.OnThunderLaughTriggered += HandleNaiwaLaugh;
        }

        private void OnSourceInitialized(object sender, EventArgs e)
        {
            _hwnd = new WindowInteropHelper(this).Handle;
            HwndSource src = HwndSource.FromHwnd(_hwnd);
            if (src != null)
            {
                src.AddHook(WndProc);
            }

            // NOTE: Intentionally omit WS_EX_TRANSPARENT so opaque protruding 3D figurines are clickable for Easter eggs,
            // while every alpha==0 pixel in a layered AllowsTransparency=true window passes clicks right through to desktop!
            int exStyle = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
            exStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
            exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
            exStyle &= ~NativeMethods.WS_EX_TRANSPARENT;
            NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE, exStyle);

            ApplyZOrder();
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                Hide();
            }
        }

        public void ForceClose()
        {
            CancelHoldCharge(false);
            CancelCreeperFuse();
            if (_heroActionTimer != null) { _heroActionTimer.Stop(); _heroActionTimer = null; }
            FestivalEasterEggStageWindow.CancelActiveImmediately();
            NaiwaAudioPlayer.OnThunderLaughTriggered -= HandleNaiwaLaugh;
            _allowClose = true;
            Close();
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_MOUSEACTIVATE)
            {
                handled = true;
                return new IntPtr(NativeMethods.MA_NOACTIVATE);
            }
            if (msg == NativeMethods.WM_WINDOWPOSCHANGING)
            {
                NativeMethods.WINDOWPOS pos = (NativeMethods.WINDOWPOS)Marshal.PtrToStructure(lParam, typeof(NativeMethods.WINDOWPOS));
                if ((pos.flags & NativeMethods.SWP_NOZORDER) == 0 && _hostHwnd != IntPtr.Zero)
                {
                    // Always keep FestivalFrameDecorWindow STRICTLY BEHIND its owner glass window
                    // so ornaments NEVER cover app icons while outer silhouettes stay 100% complete!
                    pos.hwndInsertAfter = _hostHwnd;
                    Marshal.StructureToPtr(pos, lParam, true);
                }
            }
            return IntPtr.Zero;
        }

        public void ApplyZOrder()
        {
            if (_hwnd == IntPtr.Zero)
            {
                Topmost = !_pinToDesktop;
                return;
            }
            Topmost = !_pinToDesktop;
            IntPtr insertAfter = _hostHwnd;
            if (insertAfter == IntPtr.Zero || insertAfter == _hwnd)
            {
                if (_pinToDesktop)
                {
                    IntPtr defHost = NativeMethods.GetDesktopDefViewHost();
                    insertAfter = (defHost != IntPtr.Zero)
                        ? NativeMethods.GetWindow(defHost, NativeMethods.GW_HWNDPREV)
                        : NativeMethods.HWND_NOTOPMOST;
                }
                else
                {
                    insertAfter = NativeMethods.HWND_TOPMOST;
                }
            }
            if (insertAfter != IntPtr.Zero && insertAfter != _hwnd)
            {
                NativeMethods.SetWindowPos(
                    _hwnd, insertAfter, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }
        }

        private double ComputeSafeTopScale(double hostLeft, double hostTop, double hostW)
        {
            try
            {
                double dpiX = 1.0, dpiY = 1.0;
                PresentationSource src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null)
                {
                    dpiX = src.CompositionTarget.TransformToDevice.M11;
                    dpiY = src.CompositionTarget.TransformToDevice.M22;
                }
                System.Drawing.Point pt = new System.Drawing.Point(
                    (int)Math.Round((hostLeft + hostW * 0.5) * dpiX),
                    (int)Math.Round((hostTop + 20.0) * dpiY));
                Forms.Screen scr = Forms.Screen.FromPoint(pt);
                double screenTopDip = scr.Bounds.Top / dpiY;
                double availTop = hostTop - screenTopDip;
                double userScale = FestivalEngine.GetDecorScaleFactor();
                double needTop = 86.0 * userScale;
                if (availTop >= needTop) return 1.0;
                if (availTop <= 14.0) return 0.0; // Dock flush against top edge: hide oversized top crown to prevent chopping!
                return Math.Max(0.28, Math.Min(1.0, (availTop - 2.0) / Math.Max(28.0, needTop - 6.0)));
            }
            catch
            {
                return 1.0;
            }
        }

        public void SyncToHost(
            double hostLeft,
            double hostTop,
            double hostW,
            double hostH,
            double hostCornerRadius,
            bool hostVisible,
            double hostOpacity,
            bool pinToDesktop,
            IntPtr hostHwnd,
            string festivalKey,
            int opacityPercent,
            bool isFeathered)
        {
            string key = string.IsNullOrEmpty(festivalKey) ? "none" : festivalKey;
            _hostHwnd = hostHwnd;
            _opacityPercent = Math.Max(0, Math.Min(100, opacityPercent));

            bool pinChanged = (_pinToDesktop != pinToDesktop);
            _pinToDesktop = pinToDesktop;

            bool shouldShow = hostVisible &&
                hostOpacity > 0.02 &&
                hostW >= 60 && hostH >= 40 &&
                !string.Equals(key, "none", StringComparison.OrdinalIgnoreCase);

            if (!shouldShow)
            {
                _activeKey = key;
                if (IsVisible) Hide();
                return;
            }

            double nextTopScale = Math.Round(ComputeSafeTopScale(hostLeft, hostTop, hostW) * 20.0) / 20.0;
            double nextUserScale = FestivalEngine.GetDecorScaleFactor();
            double nextHeadroom = ComputeExactTopHeadroomDip(hostLeft, hostTop, hostW);
            bool curStarryDay = StarryThemeRenderer.IsCurrentDay();
            bool needRebuild =
                !string.Equals(key, _activeKey, StringComparison.OrdinalIgnoreCase) ||
                (StarryThemeRenderer.IsStarryKey(key) && curStarryDay != _starryIsDay) ||
                (FestivalEngine.IsBtthKey(key) && Math.Abs(nextHeadroom - _btthHeadroomDip) > 2.0) ||
                Math.Abs(hostW - _hostW) > 3.0 ||
                Math.Abs(hostH - _hostH) > 3.0 ||
                Math.Abs(hostCornerRadius - _hostCorner) > 3.0 ||
                Math.Abs(nextTopScale - _topScale) > 0.04 ||
                Math.Abs(nextUserScale - _userScale) > 0.01 ||
                (_isFeathered != isFeathered) ||
                _canvas.Children.Count == 0;

            _activeKey = key;
            _starryIsDay = curStarryDay;
            _btthHeadroomDip = nextHeadroom;
            _hostW = hostW;
            _hostH = hostH;
            _hostCorner = hostCornerRadius;
            _isFeathered = isFeathered;
            _topScale = nextTopScale;
            _userScale = nextUserScale;

            double targetW = hostW + PadLeft + PadRight;
            double targetH = hostH + PadTop + PadBottom;
            double targetL = hostLeft - PadLeft;
            double targetT = hostTop - PadTop;

            if (Math.Abs(Width - targetW) > 0.5) Width = targetW;
            if (Math.Abs(Height - targetH) > 0.5) Height = targetH;
            if (Math.Abs(Left - targetL) > 0.5) Left = targetL;
            if (Math.Abs(Top - targetT) > 0.5) Top = targetT;

            if (needRebuild)
            {
                BuildDecorScene(key, hostW, hostH, hostCornerRadius, isFeathered);
            }

            double frac = _opacityPercent / 100.0;
            double opScale = 0.42 + 0.58 * frac;
            Opacity = Math.Max(0.0, Math.Min(1.0, opScale * hostOpacity));

            if (!IsVisible)
            {
                Show();
                ApplyZOrder();
            }
            else if (pinChanged)
            {
                ApplyZOrder();
            }
            else
            {
                ApplyZOrder();
            }
        }

        public void SyncPositionOnly(double hostLeft, double hostTop, bool hostVisible, double hostOpacity)
        {
            if (string.Equals(_activeKey, "none", StringComparison.OrdinalIgnoreCase) || !hostVisible || hostOpacity <= 0.02)
            {
                if (IsVisible) Hide();
                return;
            }
            double targetL = hostLeft - PadLeft;
            double targetT = hostTop - PadTop;
            if (Math.Abs(Left - targetL) > 0.4) Left = targetL;
            if (Math.Abs(Top - targetT) > 0.4) Top = targetT;

            double nextTopScale = Math.Round(ComputeSafeTopScale(hostLeft, hostTop, _hostW) * 20.0) / 20.0;
            double nextUserScale = FestivalEngine.GetDecorScaleFactor();
            if ((Math.Abs(nextTopScale - _topScale) > 0.05 || Math.Abs(nextUserScale - _userScale) > 0.01) && _hostW >= 60)
            {
                _topScale = nextTopScale;
                _userScale = nextUserScale;
                BuildDecorScene(_activeKey, _hostW, _hostH, _hostCorner, _isFeathered);
            }

            double frac = _opacityPercent / 100.0;
            Opacity = Math.Max(0.0, Math.Min(1.0, (0.42 + 0.58 * frac) * hostOpacity));

            if (!IsVisible)
            {
                Show();
                ApplyZOrder();
            }
        }

        public string ActiveFestivalKey { get { return _activeKey; } }

        public void HideDecor()
        {
            _activeKey = "none";
            _btthAwaitingLanding = false;
            ClearScene();
            if (IsVisible) Hide();
        }

        private void HandleNaiwaLaugh()
        {
            if (!string.Equals(_activeKey, "naiwa", StringComparison.OrdinalIgnoreCase)) return;
            if (!IsVisible) return;
            _naiwaLaughTimer = 4.0;
            _naiwaPoseToggle = (_naiwaPoseToggle + 1) % 2;
            UpdateNaiwaPeekSprite();
        }

        private void UpdateNaiwaPeekSprite()
        {
            if (_naiwaPeekImg == null) return;
            string res = (_naiwaLaughTimer > 0.0)
                ? (_naiwaPoseToggle == 0 ? "GlassDesk.naiwa_cut_laugh.png" : "GlassDesk.naiwa_cut_belly.png")
                : "GlassDesk.naiwa_cut_heart.png";
            BitmapSource bmp = NaiwaAudioPlayer.LoadEmbeddedSprite(res);
            if (bmp != null) _naiwaPeekImg.Source = bmp;
        }

        public void Tick(double dt, double elapsed)
        {
            if (!IsVisible || string.Equals(_activeKey, "none", StringComparison.OrdinalIgnoreCase)) return;

            double scaleLerp = 1.0 - Math.Exp(-14.0 * dt);
            for (int i = 0; i < _animProps.Count; i++)
            {
                AnimProp p = _animProps[i];
                double extraSway = 0.0;
                double extraBob = 0.0;
                double boostScale = 0.0;

                if (p.BoostTimer > 0.0)
                {
                    p.BoostTimer = Math.Max(0.0, p.BoostTimer - dt);
                    double env = p.BoostTimer / 0.85;
                    extraSway = Math.Sin(p.BoostTimer * 24.0) * 16.0 * env * p.BoostSwayDir;
                    extraBob = -Math.Abs(Math.Sin(p.BoostTimer * 16.0)) * 9.5 * env;
                    boostScale = 0.24 * Math.Sin(Math.Min(1.0, (0.85 - p.BoostTimer) / 0.28) * Math.PI) * Math.Max(0.0, env);
                    if (p.IsCreeper && p.FlashOverlay != null)
                    {
                        p.FlashOverlay.Opacity = (p.BoostTimer > 0.42) ? (0.72 * Math.Abs(Math.Sin(p.BoostTimer * 34.0))) : 0.0;
                    }
                }
                else if (p.FlashOverlay != null && p.FlashOverlay.Opacity > 0.0)
                {
                    p.FlashOverlay.Opacity = 0.0;
                }

                double wave = Math.Sin(elapsed * p.Speed + p.Phase);
                if (p.Sway != null)
                {
                    p.Sway.Angle = wave * p.SwayAmp + extraSway;
                }
                if (p.Bob != null)
                {
                    p.Bob.Y = Math.Sin(elapsed * (p.Speed * 0.9) + p.Phase) * p.BobAmp + extraBob;
                }
                if (p.Scale != null)
                {
                    double targetS = (p.IsHovered ? 1.15 : 1.0) + boostScale;
                    if (Math.Abs(targetS - p.CurScale) > 0.002)
                    {
                        p.CurScale += (targetS - p.CurScale) * scaleLerp;
                        p.Scale.ScaleX = p.CurScale;
                        p.Scale.ScaleY = p.CurScale;
                    }
                }
                if (p.GlowEl != null)
                {
                    double pulse = 0.68 + 0.32 * Math.Sin(elapsed * (p.Speed * 1.45) + p.Phase * 1.3);
                    p.GlowEl.Opacity = Math.Max(0.14, Math.Min(1.0, p.BaseGlowOp * pulse));
                }
            }

            if (_naiwaPeekImg != null && _naiwaPeekShake != null && _naiwaPeekScale != null)
            {
                if (_naiwaLaughTimer > 0.0)
                {
                    _naiwaLaughTimer = Math.Max(0.0, _naiwaLaughTimer - dt);
                    double intensity = Math.Min(1.0, _naiwaLaughTimer / 0.8);
                    _naiwaPeekShake.X = Math.Sin(elapsed * 42.0) * 3.8 * intensity;
                    _naiwaPeekShake.Y = -Math.Abs(Math.Sin(elapsed * 26.0)) * 5.5 * intensity;
                    double s = (1.0 + 0.14 * Math.Abs(Math.Sin(elapsed * 20.0)) * intensity) * _naiwaBaseScale;
                    _naiwaPeekScale.ScaleX = s;
                    _naiwaPeekScale.ScaleY = s;
                    if (_naiwaBoltCrown != null)
                    {
                        _naiwaBoltCrown.Opacity = 0.65 + 0.35 * Math.Abs(Math.Sin(elapsed * 32.0));
                    }
                    if (_naiwaLaughTimer <= 0.0)
                    {
                        _naiwaPeekShake.X = 0;
                        _naiwaPeekShake.Y = 0;
                        _naiwaPeekScale.ScaleX = _naiwaBaseScale;
                        _naiwaPeekScale.ScaleY = _naiwaBaseScale;
                        if (_naiwaBoltCrown != null) _naiwaBoltCrown.Opacity = 0.52;
                        UpdateNaiwaPeekSprite();
                    }
                }
                else
                {
                    _naiwaPeekShake.X = 0;
                    _naiwaPeekShake.Y = Math.Sin(elapsed * 2.4) * 1.8 * Math.Max(0.8, _naiwaBaseScale * 0.65);
                    double breathe = (1.0 + 0.025 * Math.Sin(elapsed * 2.4)) * _naiwaBaseScale;
                    _naiwaPeekScale.ScaleX = breathe;
                    _naiwaPeekScale.ScaleY = breathe;
                    if (_naiwaBoltCrown != null)
                    {
                        _naiwaBoltCrown.Opacity = 0.36 + 0.24 * Math.Sin(elapsed * 3.2);
                    }
                }
            }

            if (_starryDecorHost != null)
            {
                bool boosted = _starryClickBoost > 0.0;
                if (boosted)
                {
                    _starryClickBoost = Math.Max(0.0, _starryClickBoost - dt * 0.92);
                }
                _starryFrameAccum += dt;
                double minStep = boosted ? 0.016 : 0.024;
                if (_starryFrameAccum >= minStep || (boosted && _starryClickBoost <= 0.0))
                {
                    _starryFrameAccum = 0.0;
                    _starryDecorHost.UpdateFrame(elapsed, _starryClickBoost);
                }
            }

            if (_btthDecorHost != null)
            {
                _btthDecorHost.Step(dt);
            }

            if (_panelMiniCharm != null)
            {
                _panelMiniCharm.Step(dt);
            }

            FestivalEasterEggBurst.TickPool(_burstCanvas, _burstParticles, dt);
        }

        private double ComputeExactTopHeadroomDip(double hostLeft, double hostTop, double hostW)
        {
            try
            {
                Rect wa = DisplayPositionHelper.GetWorkAreaForRectDip(hostLeft, hostTop, Math.Max(60.0, hostW), 92.0, this);
                return Math.Max(0.0, hostTop - wa.Top);
            }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); return 120.0; }
        }

        private void ClearScene()
        {
            CancelHoldCharge(false);
            CancelBtthHoldCharge(false);
            CancelCreeperFuse();
            _canvas.Children.Clear();
            _burstCanvas.Children.Clear();
            _animProps.Clear();
            _burstParticles.Clear();
            _naiwaPeekImg = null;
            _naiwaPeekShake = null;
            _naiwaPeekScale = null;
            _naiwaBoltCrown = null;
            _starryDecorHost = null;
            _btthDecorHost = null;
            _panelMiniCharm = null;
            _starryClickBoost = 0.0;
            _starryFrameAccum = 0.0;
        }

        private void CancelBtthHoldCharge(bool releaseFired)
        {
            if (_btthHoldEl != null && _btthHoldEl.IsMouseCaptured)
            {
                try { _btthHoldEl.ReleaseMouseCapture(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); }
            }
            _btthHoldActive = false;
            _btthHoldElapsed = 0.0;
            _btthHoldEl = null;
            if (!releaseFired && _btthDecorHost != null)
            {
                _btthDecorHost.CancelHoldCharge();
            }
            StopHeroActionTimerIfIdle();
        }

        private void EnsureHeroActionTimerRunning()
        {
            if (_heroActionTimer == null)
            {
                _heroActionTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Render);
                _heroActionTimer.Interval = TimeSpan.FromMilliseconds(15);
                _heroActionTimer.Tick += OnHeroActionTimerTick;
            }
            if (_heroActionSw == null) _heroActionSw = System.Diagnostics.Stopwatch.StartNew();
            else _heroActionSw.Restart();
            _heroActionLastSec = 0.0;
            if (!_heroActionTimer.IsEnabled) _heroActionTimer.Start();
            if (_wakeHostLoop != null) { try { _wakeHostLoop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); } }
        }

        private void StopHeroActionTimerIfIdle()
        {
            if (!_holdActive && !_creeperFuseActive && !_btthHoldActive && _heroActionTimer != null && _heroActionTimer.IsEnabled)
            {
                _heroActionTimer.Stop();
            }
        }

        private void OnHeroActionTimerTick(object sender, EventArgs e)
        {
            if (_heroActionSw == null) return;
            double now = _heroActionSw.Elapsed.TotalSeconds;
            double dt = Math.Max(0.004, Math.Min(0.05, now - _heroActionLastSec));
            _heroActionLastSec = now;

            if (_holdActive)
            {
                _holdElapsed += dt;
                double prog = Math.Min(1.0, _holdElapsed / HoldTriggerSeconds);
                UpdateChargeRingVisual(prog);
                if (_holdAnimProp != null && _holdAnimProp.Scale != null)
                {
                    double pulse = 1.0 + prog * 0.22 + Math.Sin(now * 28.0) * 0.025 * prog;
                    _holdAnimProp.CurScale = pulse;
                    _holdAnimProp.Scale.ScaleX = pulse;
                    _holdAnimProp.Scale.ScaleY = pulse;
                }
                if (_holdShowKind == EasterEggShowKind.StarryDayArmillary || _holdShowKind == EasterEggShowKind.StarryNightGalaxy)
                {
                    _starryClickBoost = Math.Max(_starryClickBoost, 0.25 + prog * 0.95);
                }
                if (prog >= 1.0)
                {
                    EasterEggShowKind kind = _holdShowKind;
                    double cx = _holdCx, cy = _holdCy;
                    _holdFired = true;
                    CancelHoldCharge(true);
                    string tag = (kind == EasterEggShowKind.ChristmasTree) ? "tree"
                        : ((kind == EasterEggShowKind.SpringDragon) ? "dragon"
                        : ((kind == EasterEggShowKind.StarryDayArmillary) ? "armillary" : "crescent"));
                    FestivalEasterEggBurst.Spawn(_burstCanvas, _burstParticles, _activeKey, cx, cy, tag, false);
                    if (_wakeHostLoop != null) { try { _wakeHostLoop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); } }
                    FestivalEasterEggStageWindow.LaunchParticleShow(kind, Left + cx, Top + cy);
                }
            }

            if (_btthHoldActive)
            {
                _btthHoldElapsed += dt;
                if (_btthDecorHost != null) _btthDecorHost.UpdateHoldCharge(_btthHoldElapsed);
                if (_btthHoldElapsed >= HoldTriggerSeconds && !_btthHoldFired)
                {
                    _btthHoldFired = true;
                    CancelBtthHoldCharge(true);
                    if (_btthDecorHost != null) _btthDecorHost.TriggerHoldRelease();
                    if (_wakeHostLoop != null) { try { _wakeHostLoop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); } }
                    if (_onBtthReplayRequested != null)
                    {
                        try { _onBtthReplayRequested(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); }
                    }
                }
            }

            if (_creeperFuseActive)
            {
                _creeperFuseElapsed += dt;
                double prog = Math.Min(1.0, _creeperFuseElapsed / CreeperFuseSeconds);
                if (_creeperProp != null)
                {
                    double swell = 1.0 + prog * prog * 0.44 + Math.Sin(now * 44.0) * 0.04;
                    if (_creeperProp.Scale != null)
                    {
                        _creeperProp.CurScale = swell;
                        _creeperProp.Scale.ScaleX = swell;
                        _creeperProp.Scale.ScaleY = swell;
                    }
                    if (_creeperProp.Sway != null)
                    {
                        _creeperProp.Sway.Angle = Math.Sin(now * (36.0 + prog * 45.0)) * (4.0 + prog * 11.0);
                    }
                    if (_creeperProp.FlashOverlay != null)
                    {
                        // Authentic accelerating Minecraft Creeper white fuse blink!
                        double freq = 14.0 + prog * 34.0;
                        _creeperProp.FlashOverlay.Opacity = (Math.Sin(now * freq) > 0.0 || prog > 0.86) ? (0.55 + prog * 0.38) : 0.0;
                    }
                }
                if (prog >= 1.0)
                {
                    double bx = _creeperCx, by = _creeperCy;
                    CancelCreeperFuse();
                    TriggerCreeperExplosionNow(bx, by);
                }
            }

            StopHeroActionTimerIfIdle();
        }

        private void StartHoldCharge(UIElement sourceEl, AnimProp animProp, EasterEggShowKind kind, double cx, double cy, double radius, MediaColor ringColor)
        {
            if (FestivalEasterEggStageWindow.IsAnyActive) return;
            CancelHoldCharge(false);
            _holdActive = true;
            _holdFired = false;
            _holdElapsed = 0.0;
            _holdCx = cx;
            _holdCy = cy;
            _holdRadius = Math.Max(22.0, Math.Min(68.0, radius));
            _holdShowKind = kind;
            _holdSourceEl = sourceEl;
            _holdAnimProp = animProp;
            _holdRingColor = ringColor;
            try { if (sourceEl != null) sourceEl.CaptureMouse(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); }

            _chargeRingBg = new Ellipse
            {
                Width = _holdRadius * 2.0,
                Height = _holdRadius * 2.0,
                Stroke = new SolidColorBrush(MediaColor.FromArgb(125, 16, 18, 28)),
                StrokeThickness = 4.2,
                Fill = null,
                IsHitTestVisible = false
            };
            Canvas.SetLeft(_chargeRingBg, _holdCx - _holdRadius);
            Canvas.SetTop(_chargeRingBg, _holdCy - _holdRadius);
            _burstCanvas.Children.Add(_chargeRingBg);

            _chargeRingArc = new MediaPath
            {
                Stroke = new SolidColorBrush(MediaColor.FromArgb(245, _holdRingColor.R, _holdRingColor.G, _holdRingColor.B)),
                StrokeThickness = 3.2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                IsHitTestVisible = false
            };
            _burstCanvas.Children.Add(_chargeRingArc);
            UpdateChargeRingVisual(0.03);
            EnsureHeroActionTimerRunning();
        }

        private void UpdateChargeRingVisual(double progress)
        {
            if (_chargeRingArc == null) return;
            double p = Math.Max(0.01, Math.Min(0.999, progress));
            double startAng = -Math.PI * 0.5;
            double endAng = startAng + p * Math.PI * 2.0;
            double x0 = _holdCx + Math.Cos(startAng) * _holdRadius;
            double y0 = _holdCy + Math.Sin(startAng) * _holdRadius;
            double x1 = _holdCx + Math.Cos(endAng) * _holdRadius;
            double y1 = _holdCy + Math.Sin(endAng) * _holdRadius;
            StreamGeometry sg = new StreamGeometry();
            using (StreamGeometryContext ctx = sg.Open())
            {
                ctx.BeginFigure(new MediaPoint(x0, y0), false, false);
                ctx.ArcTo(new MediaPoint(x1, y1), new Size(_holdRadius, _holdRadius), 0.0, p > 0.5, SweepDirection.Clockwise, true, false);
            }
            sg.Freeze();
            _chargeRingArc.Data = sg;
        }

        private void CancelHoldCharge(bool keepFiredFlag)
        {
            if (_holdSourceEl != null)
            {
                try { if (_holdSourceEl.IsMouseCaptured) _holdSourceEl.ReleaseMouseCapture(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); }
            }
            if (_chargeRingBg != null) { _burstCanvas.Children.Remove(_chargeRingBg); _chargeRingBg = null; }
            if (_chargeRingArc != null) { _burstCanvas.Children.Remove(_chargeRingArc); _chargeRingArc = null; }
            if (_holdAnimProp != null && _holdAnimProp.Scale != null)
            {
                _holdAnimProp.CurScale = 1.0;
                _holdAnimProp.Scale.ScaleX = 1.0;
                _holdAnimProp.Scale.ScaleY = 1.0;
            }
            _holdActive = false;
            if (!keepFiredFlag) _holdFired = false;
            _holdSourceEl = null;
            _holdAnimProp = null;
            StopHeroActionTimerIfIdle();
        }

        private void StartCreeperFuse(AnimProp ap, double cx, double cy)
        {
            if (_creeperFuseActive || FestivalEasterEggStageWindow.IsAnyActive) return;
            _creeperFuseActive = true;
            _creeperFuseElapsed = 0.0;
            _creeperProp = ap;
            _creeperCx = cx;
            _creeperCy = cy;
            EasterEggSoundSynth.PlayCreeperHiss();
            EnsureHeroActionTimerRunning();
        }

        private void CancelCreeperFuse()
        {
            if (_creeperProp != null)
            {
                if (_creeperProp.FlashOverlay != null) _creeperProp.FlashOverlay.Opacity = 0.0;
                if (_creeperProp.Scale != null) { _creeperProp.CurScale = 1.0; _creeperProp.Scale.ScaleX = 1.0; _creeperProp.Scale.ScaleY = 1.0; }
                if (_creeperProp.Sway != null) _creeperProp.Sway.Angle = 0.0;
            }
            _creeperFuseActive = false;
            _creeperProp = null;
            StopHeroActionTimerIfIdle();
        }

        private void TriggerCreeperExplosionNow(double localCx, double localCy)
        {
            FestivalEasterEggBurst.Spawn(_burstCanvas, _burstParticles, "minecraft", localCx, localCy, "creeper", false);
            if (_wakeHostLoop != null) { try { _wakeHostLoop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); } }
            List<BlastIconSnapshot> snaps = null;
            if (_captureBlastIcons != null)
            {
                try { snaps = _captureBlastIcons(); } catch { snaps = null; }
            }
            FestivalEasterEggStageWindow.LaunchCreeperBlast(Left + localCx, Top + localCy, snaps, _restoreBlastIcons);
        }

        private double TopSz(double basePx)
        {
            return Math.Min(PadTop - 6.0, Math.Round(basePx * _userScale * _topScale));
        }

        private double SideSz(double basePx)
        {
            return Math.Min(PadLeft - 8.0, Math.Round(basePx * _userScale));
        }

        private MediaImage AddSpriteProp(
            string resName,
            double centerX,
            double bottomY,
            double drawW,
            double drawH,
            double baseTiltDeg,
            double swayAmp,
            double bobAmp,
            double speed,
            double phase,
            bool pivotTop,
            bool nearestPixel,
            string easterTag)
        {
            if (drawW < 6.0 || drawH < 6.0) return null;
            BitmapSource bmp = NaiwaAudioPlayer.LoadEmbeddedSprite(resName);
            if (bmp == null) return null;

            double px = drawW * 0.5;
            double py = pivotTop ? 2.0 : drawH * 0.88;

            bool isHeroHoldTree = string.Equals(_activeKey, "christmas", StringComparison.OrdinalIgnoreCase) && string.Equals(easterTag, "tree", StringComparison.OrdinalIgnoreCase);
            bool isHeroHoldDragon = string.Equals(_activeKey, "spring_festival", StringComparison.OrdinalIgnoreCase) && string.Equals(easterTag, "dragon", StringComparison.OrdinalIgnoreCase);
            bool isHeroCreeper = string.Equals(_activeKey, "minecraft", StringComparison.OrdinalIgnoreCase) && string.Equals(easterTag, "creeper", StringComparison.OrdinalIgnoreCase);
            string tipKey = isHeroCreeper ? "fest_creeper_tip" : ((isHeroHoldTree || isHeroHoldDragon) ? "fest_hero_hold_tip" : "fest_easter_tip");

            Grid holder = new Grid
            {
                Width = drawW,
                Height = drawH,
                Background = null,
                Cursor = Cursors.Hand,
                ToolTip = L.T(tipKey)
            };

            MediaImage img = new MediaImage
            {
                Source = bmp,
                Width = drawW,
                Height = drawH,
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(img, nearestPixel ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
            holder.Children.Add(img);

            Border flashOverlay = null;
            bool isCreeper = string.Equals(easterTag, "creeper", StringComparison.OrdinalIgnoreCase);
            if (isCreeper)
            {
                flashOverlay = new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Background = MediaBrushes.White,
                    Opacity = 0.0,
                    IsHitTestVisible = false
                };
                holder.Children.Add(flashOverlay);
            }

            ScaleTransform hoverScale = new ScaleTransform(1.0, 1.0, px, drawH * 0.55);
            RotateTransform sway = new RotateTransform(0, px, py);
            TranslateTransform bob = new TranslateTransform(0, 0);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(hoverScale);
            if (Math.Abs(baseTiltDeg) > 0.01)
            {
                tg.Children.Add(new RotateTransform(baseTiltDeg, px, py));
            }
            tg.Children.Add(sway);
            tg.Children.Add(bob);
            holder.RenderTransform = tg;

            double left = Math.Max(4.0, Math.Min(_canvas.Width - drawW - 4.0, centerX - drawW * 0.5));
            double top = Math.Max(4.0, Math.Min(_canvas.Height - drawH - 4.0, bottomY - drawH));
            Canvas.SetLeft(holder, left);
            Canvas.SetTop(holder, top);
            _canvas.Children.Add(holder);

            AnimProp ap = new AnimProp
            {
                Sway = sway,
                Bob = bob,
                Scale = hoverScale,
                FlashOverlay = flashOverlay,
                Phase = phase,
                Speed = speed,
                SwayAmp = swayAmp,
                BobAmp = bobAmp,
                IsCreeper = isCreeper
            };
            _animProps.Add(ap);

            double burstX = left + drawW * 0.5;
            double burstY = top + drawH * 0.42;
            string capturedTag = easterTag;
            holder.MouseEnter += delegate { ap.IsHovered = true; };
            holder.MouseLeave += delegate { ap.IsHovered = false; };
            if (isHeroCreeper)
            {
                holder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
                {
                    ev.Handled = true;
                    StartCreeperFuse(ap, burstX, burstY);
                };
                holder.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            }
            else if (isHeroHoldTree || isHeroHoldDragon)
            {
                EasterEggShowKind showKind = isHeroHoldTree ? EasterEggShowKind.ChristmasTree : EasterEggShowKind.SpringDragon;
                MediaColor ringCol = isHeroHoldTree ? MediaColor.FromRgb(118, 255, 178) : MediaColor.FromRgb(255, 212, 84);
                double ringRad = Math.Max(drawW, drawH) * 0.56;
                holder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
                {
                    ev.Handled = true;
                    StartHoldCharge(holder, ap, showKind, burstX, burstY, ringRad, ringCol);
                };
                holder.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
                {
                    ev.Handled = true;
                    bool alreadyFired = _holdFired;
                    CancelHoldCharge(false);
                    if (!alreadyFired)
                    {
                        ap.BoostTimer = 0.85;
                        ap.BoostSwayDir = -ap.BoostSwayDir;
                        EasterEggSoundSynth.PlayMiniSparkle();
                        FestivalEasterEggBurst.Spawn(_burstCanvas, _burstParticles, _activeKey, burstX, burstY, capturedTag, false);
                        if (_wakeHostLoop != null) { try { _wakeHostLoop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); } }
                    }
                };
                holder.LostMouseCapture += delegate
                {
                    if (_holdActive && _holdSourceEl == holder) CancelHoldCharge(false);
                };
            }
            else
            {
                holder.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
                holder.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
                {
                    ev.Handled = true;
                    ap.BoostTimer = 0.85;
                    ap.BoostSwayDir = -ap.BoostSwayDir;
                    FestivalEasterEggBurst.Spawn(_burstCanvas, _burstParticles, _activeKey, burstX, burstY, capturedTag, false);
                    if (_wakeHostLoop != null) { try { _wakeHostLoop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); } }
                };
            }
            return img;
        }

        private void AddRadialGlow(double centerX, double centerY, double size, MediaColor inner, MediaColor outer, double baseOp, double speed, double phase)
        {
            if (size < 6.0) return;
            RadialGradientBrush rg = new RadialGradientBrush(inner, outer);
            rg.Freeze();
            Ellipse halo = new Ellipse
            {
                Width = size,
                Height = size,
                Opacity = baseOp,
                Fill = rg,
                IsHitTestVisible = false
            };
            double left = Math.Max(1.0, Math.Min(_canvas.Width - size - 1.0, centerX - size * 0.5));
            double top = Math.Max(1.0, Math.Min(_canvas.Height - size - 1.0, centerY - size * 0.5));
            Canvas.SetLeft(halo, left);
            Canvas.SetTop(halo, top);
            _canvas.Children.Add(halo);
            _animProps.Add(new AnimProp { GlowEl = halo, BaseGlowOp = baseOp, Speed = speed, Phase = phase });
        }

        private void BuildDecorScene(string key, double w, double h, double cornerRadius, bool isFeathered)
        {
            ClearScene();
            _canvas.Width = w + PadLeft + PadRight;
            _canvas.Height = h + PadTop + PadBottom;
            _burstCanvas.Width = _canvas.Width;
            _burstCanvas.Height = _canvas.Height;

            double ox = PadLeft;
            double oy = PadTop;
            double inset = Math.Max(12.0, Math.Min(34.0, cornerRadius * 0.78));

            // Keep flagship Hero ornaments EXCLUSIVE to the Conveyor!
            // All other widgets (FileBox, AI Quota, Music, Clock) display lightweight MIT-style theme corner mini-charms.
            if (_forcePanelMode)
            {
                BuildPanelMiniCharmProps(key, ox, oy, w, h);
                return;
            }

            if (string.Equals(key, "christmas", StringComparison.OrdinalIgnoreCase))
                BuildChristmasFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "spring_festival", StringComparison.OrdinalIgnoreCase))
                BuildSpringFestivalFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "new_year", StringComparison.OrdinalIgnoreCase))
                BuildNewYearFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "valentine", StringComparison.OrdinalIgnoreCase))
                BuildValentineFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "sakura", StringComparison.OrdinalIgnoreCase))
                BuildSakuraFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "mid_autumn", StringComparison.OrdinalIgnoreCase))
                BuildMidAutumnFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "halloween", StringComparison.OrdinalIgnoreCase))
                BuildHalloweenFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "naiwa", StringComparison.OrdinalIgnoreCase))
                BuildNaiwaFrameProps(ox, oy, w, h, inset);
            else if (string.Equals(key, "minecraft", StringComparison.OrdinalIgnoreCase))
                BuildMinecraftFrameProps(ox, oy, w, h, inset);
            else if (StarryThemeRenderer.IsStarryKey(key))
                BuildStarryFrameProps(ox, oy, w, h, cornerRadius);
            else if (FestivalEngine.IsBtthKey(key))
                BuildBtthFrameProps(ox, oy, w, h, cornerRadius);

            if (h > 220.0 && !StarryThemeRenderer.IsStarryKey(key) && !FestivalEngine.IsBtthKey(key))
            {
                BuildTallSideProps(key, ox, oy, w, h);
            }
        }

        private void BuildPanelMiniCharmProps(string key, double ox, double oy, double w, double h)
        {
            if (string.Equals(key, "none", StringComparison.OrdinalIgnoreCase)) return;
            FestivalSettings fs = FestivalEngine.EffectiveSettings;
            bool reducedMotion = (fs != null && fs.ReducedFlashMode);
            try { if (!SystemParameters.ClientAreaAnimation) reducedMotion = true; }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); }

            double opScale = Math.Max(0.40, Math.Min(1.0, 0.48 + 0.52 * (_opacityPercent / 100.0)));
            PanelMiniCharmElement charm = new PanelMiniCharmElement();
            charm.Width = _canvas.Width;
            charm.Height = _canvas.Height;
            charm.Configure(key, ox, oy, w, h, opScale, StarryThemeRenderer.IsCurrentDay(), reducedMotion);
            Canvas.SetLeft(charm, 0);
            Canvas.SetTop(charm, 0);
            _canvas.Children.Add(charm);
            _panelMiniCharm = charm;

            // Interactive mini-charm sparkle burst on click (top-left corner charm)
            Ellipse clickDot = new Ellipse
            {
                Width = 22, Height = 22,
                Fill = new SolidColorBrush(MediaColor.FromArgb(1, 0, 0, 0)),
                Cursor = Cursors.Hand
            };
            Canvas.SetLeft(clickDot, ox - 6.0);
            Canvas.SetTop(clickDot, oy - 7.0);
            string capturedKey = key;
            clickDot.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                FestivalEasterEggBurst.Spawn(_burstCanvas, _burstParticles, capturedKey, ox + 5.0, oy + 4.0, "charm", true);
                if (_wakeHostLoop != null) { try { _wakeHostLoop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); } }
            };
            _canvas.Children.Add(clickDot);
        }

        private void BuildBtthFrameProps(double ox, double oy, double w, double h, double cornerRadius)
        {
            bool isDockPanel = !_forcePanelMode && h <= 210.0;

            // Warm procedural polar art asynchronously in the background so entrance & replay start instantly!
            if (isDockPanel) BtthPolarArt.EnsureLoadedAsync(null);

            FestivalSettings fs = FestivalEngine.EffectiveSettings;
            bool reducedMotion = (fs != null && fs.ReducedFlashMode);
            try { if (!SystemParameters.ClientAreaAnimation) reducedMotion = true; }
            catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); }

            double opScale = Math.Max(0.35, Math.Min(1.0, 0.45 + 0.55 * (_opacityPercent / 100.0)));
            BtthDockedDecorElement host = new BtthDockedDecorElement();
            host.Configure(ox, oy, w, h, cornerRadius, _btthDockScale, _userScale, _btthHeadroomDip, opScale, isDockPanel, reducedMotion);
            host.SetCrossfadeAlpha(_btthCrossfadeAlpha);
            if (_btthAwaitingLanding) host.SetAwaitingLanding(true);
            Canvas.SetLeft(host, 0);
            Canvas.SetTop(host, 0);
            _canvas.Children.Add(host);
            _btthDecorHost = host;

            if (!isDockPanel) return;
            if (host.IsCrownHidden || host.CrownWidthDip < 24.0 || host.CrownHeightDip < 16.0) return;

            // Elliptical long-press hit target strictly over the lotus heart (.34w x .52h, strictly above oy - 2 DIP!)
            double hitW = Math.Max(36.0, host.CrownWidthDip * 0.68);
            double hitH = Math.Max(24.0, Math.Min(host.CrownHeightDip * 0.92, host.CrownHeightDip - 2.0));
            double hitCx = ox + w * 0.5;
            double hitCy = oy - hitH * 0.5 - 2.0;

            Ellipse hitTarget = new Ellipse
            {
                Width = hitW,
                Height = hitH,
                Fill = new SolidColorBrush(MediaColor.FromArgb(1, 0, 0, 0)),
                Cursor = Cursors.Hand,
                ToolTip = L.T("btth_desc")
            };
            Canvas.SetLeft(hitTarget, hitCx - hitW * 0.5);
            Canvas.SetTop(hitTarget, hitCy - hitH * 0.5);

            hitTarget.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                if (_btthDecorHost == null || BtthStageWindow.IsAnyActive || FestivalEasterEggStageWindow.IsAnyActive) return;
                FestivalSettings fset = FestivalEngine.EffectiveSettings;
                if (fset != null && !fset.EasterEggsEnabled) return;
                MediaPoint pt = ev.GetPosition(_canvas);
                if (!_btthDecorHost.HitTestLotusHeart(pt)) return;

                _btthHoldActive = true;
                _btthHoldFired = false;
                _btthHoldElapsed = 0.0;
                _btthHoldStartPt = pt;
                _btthHoldEl = hitTarget;
                try { hitTarget.CaptureMouse(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); }
                _btthDecorHost.BeginHoldCharge();
                EnsureHeroActionTimerRunning();
            };
            hitTarget.MouseMove += delegate(object s, MouseEventArgs ev)
            {
                if (!_btthHoldActive || _btthHoldEl != hitTarget) return;
                MediaPoint pt = ev.GetPosition(_canvas);
                double dx = pt.X - _btthHoldStartPt.X;
                double dy = pt.Y - _btthHoldStartPt.Y;
                // Section 06: cancel immediately if pointer moves > 6 DIP or enters icon hitzone below oy!
                if ((dx * dx + dy * dy) > 36.0 || pt.Y > oy - 2.0)
                {
                    CancelBtthHoldCharge(false);
                }
            };
            hitTarget.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                bool fired = _btthHoldFired;
                CancelBtthHoldCharge(fired);
            };
            hitTarget.LostMouseCapture += delegate
            {
                if (_btthHoldActive && _btthHoldEl == hitTarget) CancelBtthHoldCharge(false);
            };
            _canvas.Children.Add(hitTarget);
        }

        private void BuildStarryFrameProps(double ox, double oy, double w, double h, double cornerRadius)
        {
            bool isDay = StarryThemeRenderer.IsCurrentDay();
            bool isBox = h > 210.0;

            StarryDecorHostElement host = new StarryDecorHostElement();
            host.Configure(ox, oy, w, h, cornerRadius, isDay, _topScale, isBox, _userScale);
            Canvas.SetLeft(host, 0);
            Canvas.SetTop(host, 0);
            _canvas.Children.Add(host);
            _starryDecorHost = host;

            // Invisible alpha=1 clickable hit target over the hero 3D Armillary Sphere / Crystal Crescent Moon (short-click sparkle / long-press 3D show!)
            if (!isBox && _topScale <= 0.05) return;
            double hitCx, hitCy, hitD, heroR;
            if (!isBox)
            {
                double heroScale = Math.Max(0.38, _topScale) * _userScale;
                heroR = isDay ? Math.Min(60.0, 38.0 * heroScale) : Math.Min(56.0, 35.0 * heroScale);
                hitD = Math.Max(36.0, heroR * 2.3);
                hitCx = isDay ? (ox + 46.0) : (ox + 34.0);
                hitCy = isDay ? (oy - heroR * 0.40) : (oy - heroR * 0.38);
            }
            else
            {
                heroR = isDay ? Math.Min(48.0, 30.0 * _userScale) : Math.Min(48.0, 31.0 * _userScale);
                hitD = Math.Max(42.0, heroR * 2.3);
                hitCx = ox + w - 1.0;
                hitCy = isDay ? (oy + h - 1.0) : (oy + h - 3.0);
            }

            Ellipse hitTarget = new Ellipse
            {
                Width = hitD,
                Height = hitD,
                Fill = new SolidColorBrush(MediaColor.FromArgb(1, 0, 0, 0)),
                Cursor = Cursors.Hand,
                ToolTip = L.T("fest_hero_hold_tip")
            };
            Canvas.SetLeft(hitTarget, hitCx - hitD * 0.5);
            Canvas.SetTop(hitTarget, hitCy - hitD * 0.5);
            EasterEggShowKind starryKind = isDay ? EasterEggShowKind.StarryDayArmillary : EasterEggShowKind.StarryNightGalaxy;
            MediaColor starryRingCol = isDay ? MediaColor.FromRgb(255, 224, 128) : MediaColor.FromRgb(218, 154, 255);
            hitTarget.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                StartHoldCharge(hitTarget, null, starryKind, hitCx, hitCy, Math.Max(24.0, heroR * 1.18), starryRingCol);
            };
            hitTarget.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                bool alreadyFired = _holdFired;
                CancelHoldCharge(false);
                if (!alreadyFired)
                {
                    _starryClickBoost = 1.0;
                    EasterEggSoundSynth.PlayMiniSparkle();
                    FestivalEasterEggBurst.Spawn(_burstCanvas, _burstParticles, "starry", hitCx, hitCy, isDay ? "armillary" : "crescent", false);
                    if (_wakeHostLoop != null) { try { _wakeHostLoop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); } }
                }
            };
            hitTarget.LostMouseCapture += delegate
            {
                if (_holdActive && _holdSourceEl == hitTarget) CancelHoldCharge(false);
            };
            _canvas.Children.Add(hitTarget);
        }

        private void BuildTallSideProps(string key, double ox, double oy, double w, double h)
        {
            double lx = ox - SideSz(26);
            double rx = ox + w + SideSz(26);
            double y1 = oy + h * 0.26;
            double y2 = oy + h * 0.54;
            double y3 = oy + h * 0.80;

            if (string.Equals(key, "christmas", StringComparison.OrdinalIgnoreCase))
            {
                AddVerticalFairyLights(ox - 5.0, oy + 42.0, oy + h - 40.0, 6, MediaColor.FromRgb(255, 224, 112), MediaColor.FromRgb(255, 92, 102));
                AddVerticalFairyLights(ox + w + 5.0, oy + 42.0, oy + h - 40.0, 6, MediaColor.FromRgb(120, 228, 255), MediaColor.FromRgb(255, 224, 112));

                AddSpriteProp("GlassDesk.fest.xmas_snowflake.png", lx, y1 + 8.0, SideSz(30), SideSz(30), 0, 10.0, 3.0, 1.5, 0.4, false, false, "snow");
                AddSpriteProp("GlassDesk.fest.xmas_stocking.png", lx, y2 + 16.0, SideSz(34), SideSz(34), -8, 6.5, 0, 2.1, 1.2, true, false, "stocking");
                AddSpriteProp("GlassDesk.fest.xmas_gift.png", lx + 2.0, y3 + 18.0, SideSz(34), SideSz(34), -6, 2.2, 0, 1.8, 2.1, false, false, "gift");
                AddSpriteProp("GlassDesk.fest.xmas_candy.png", lx + 2.0, oy + h + 8.0, SideSz(32), SideSz(32), -16, 3.5, 0, 1.7, 0.9, false, false, "candy");

                AddSpriteProp("GlassDesk.fest.xmas_ball.png", rx, y1 + 14.0, SideSz(32), SideSz(32), 8, 7.0, 0, 2.3, 1.9, true, false, "ball");
                AddSpriteProp("GlassDesk.fest.xmas_bell.png", rx, y2 + 14.0, SideSz(32), SideSz(32), 10, 6.5, 0, 2.0, 2.5, true, false, "bell");
                AddSpriteProp("GlassDesk.fest.xmas_house.png", rx, y3 + 18.0, SideSz(38), SideSz(38), 3, 2.0, 0.8, 1.8, 0.7, false, false, "house");
                AddSpriteProp("GlassDesk.fest.xmas_snowflake.png", rx - 2.0, oy + h + 6.0, SideSz(28), SideSz(28), 0, 9.0, 2.5, 1.6, 1.4, false, false, "snow");
            }
            else if (string.Equals(key, "spring_festival", StringComparison.OrdinalIgnoreCase))
            {
                // Positioned strictly below upper palace lanterns & festive couplet strips (zero overlap at any height/scale!)
                double cs = Math.Max(0.65, Math.Min(1.35, _userScale));
                double coupletTop = oy + Math.Min(h * 0.34, 10.0 + SideSz(68));
                double coupletBot = coupletTop + Math.Round(58.0 * cs);
                double spanStart = coupletBot + 10.0;
                double spanEnd = oy + h + 8.0;
                double avail = spanEnd - spanStart;
                double propH = SideSz(34);

                if (avail >= propH * 3.0 + 12.0)
                {
                    double step = (avail - propH) / 2.0;
                    double r1 = spanStart + propH;
                    double r2 = r1 + step;
                    double r3 = spanEnd;
                    AddSpriteProp("GlassDesk.fest.sf_bamboo.png", lx, r1, SideSz(34), SideSz(34), -6, 2.8, 0, 1.7, 0.3, false, false, "bamboo");
                    AddSpriteProp("GlassDesk.fest.sf_firework.png", lx, r2, SideSz(34), SideSz(34), -10, 4.5, 0, 2.3, 0.8, false, false, "firework");
                    AddSpriteProp("GlassDesk.fest.sf_coins.png", lx + 2.0, r3, SideSz(32), SideSz(32), -6, 2.0, 0, 1.9, 2.2, false, false, "coins");

                    AddSpriteProp("GlassDesk.fest.sf_envelope.png", rx, r1, SideSz(32), SideSz(32), 10, 3.2, 0, 1.8, 1.3, false, false, "envelope");
                    AddSpriteProp("GlassDesk.fest.sf_gold.png", rx, r2, SideSz(34), SideSz(34), 5, 2.0, 0, 1.9, 0.9, false, false, "gold");
                    AddSpriteProp("GlassDesk.fest.sf_firecracker.png", rx, r3, SideSz(34), SideSz(34), 8, 4.5, 0, 2.4, 0.5, true, false, "firecracker");
                }
                else
                {
                    double r1 = Math.Max(spanStart + propH, spanEnd - propH - 10.0);
                    double r2 = spanEnd;
                    AddSpriteProp("GlassDesk.fest.sf_firework.png", lx, r1, SideSz(34), SideSz(34), -10, 4.5, 0, 2.3, 0.8, false, false, "firework");
                    AddSpriteProp("GlassDesk.fest.sf_coins.png", lx + 2.0, r2, SideSz(32), SideSz(32), -6, 2.0, 0, 1.9, 2.2, false, false, "coins");

                    AddSpriteProp("GlassDesk.fest.sf_gold.png", rx, r1, SideSz(34), SideSz(34), 5, 2.0, 0, 1.9, 0.9, false, false, "gold");
                    AddSpriteProp("GlassDesk.fest.sf_firecracker.png", rx, r2, SideSz(34), SideSz(34), 8, 4.5, 0, 2.4, 0.5, true, false, "firecracker");
                }
            }
            else if (string.Equals(key, "new_year", StringComparison.OrdinalIgnoreCase))
            {
                AddVerticalFairyLights(ox - 5.0, oy + 48.0, oy + h - 44.0, 5, MediaColor.FromRgb(255, 220, 96), MediaColor.FromRgb(255, 134, 186));
                AddVerticalFairyLights(ox + w + 5.0, oy + 48.0, oy + h - 44.0, 5, MediaColor.FromRgb(120, 212, 255), MediaColor.FromRgb(255, 220, 96));

                AddSpriteProp("GlassDesk.fest.ny_balloon.png", lx, y1 + 16.0, SideSz(38), SideSz(38), -8, 4.5, 3.2, 1.8, 0.5, false, false, "balloon");
                AddSpriteProp("GlassDesk.fest.ny_sparkles.png", lx, y2 + 12.0, SideSz(32), SideSz(32), 0, 5.0, 2.4, 2.3, 1.6, false, false, "sparkle");
                AddSpriteProp("GlassDesk.fest.ny_champagne.png", lx, y3 + 18.0, SideSz(36), SideSz(36), -10, 3.5, 0, 2.0, 2.4, false, false, "champagne");

                AddSpriteProp("GlassDesk.fest.ny_sparkles.png", rx, y1 + 14.0, SideSz(30), SideSz(30), 0, 5.0, 2.6, 2.2, 1.2, false, false, "sparkle");
                AddSpriteProp("GlassDesk.fest.sf_firework.png", rx, y2 + 16.0, SideSz(34), SideSz(34), 12, 4.0, 2.0, 2.0, 2.0, false, false, "firework");
                AddSpriteProp("GlassDesk.fest.ny_popper.png", rx, y3 + 18.0, SideSz(36), SideSz(36), 12, 4.0, 0, 2.1, 0.9, false, false, "popper");
            }
            else if (string.Equals(key, "valentine", StringComparison.OrdinalIgnoreCase))
            {
                AddSpriteProp("GlassDesk.fest.val_balloon.png", lx, y1 + 14.0, SideSz(36), SideSz(36), -8, 4.5, 3.0, 1.8, 0.4, false, false, "balloon");
                AddSpriteProp("GlassDesk.fest.val_letter.png", lx, y2 + 14.0, SideSz(34), SideSz(34), -10, 3.0, 0, 1.9, 1.3, false, false, "letter");
                AddSpriteProp("GlassDesk.fest.val_bear.png", lx, y3 + 20.0, SideSz(38), SideSz(38), -4, 2.5, 1.2, 1.7, 2.1, false, false, "bear");

                AddSpriteProp("GlassDesk.fest.val_rose.png", rx, y1 + 14.0, SideSz(34), SideSz(34), 12, 3.5, 0, 1.9, 1.1, false, false, "rose");
                AddSpriteProp("GlassDesk.fest.val_ring.png", rx, y2 + 14.0, SideSz(30), SideSz(30), 8, 3.0, 2.2, 2.1, 1.9, false, false, "ring");
                AddSpriteProp("GlassDesk.fest.val_gift.png", rx, y3 + 18.0, SideSz(36), SideSz(36), 6, 2.5, 0, 1.8, 0.6, false, false, "gift");
            }
            else if (string.Equals(key, "sakura", StringComparison.OrdinalIgnoreCase))
            {
                AddSpriteProp("GlassDesk.fest.sakura_flower.png", lx, y1 + 12.0, SideSz(32), SideSz(32), -12, 5.5, 2.2, 1.7, 0.3, false, false, "flower");
                AddSpriteProp("GlassDesk.fest.sakura_butterfly.png", lx, y2 + 12.0, SideSz(32), SideSz(32), -8, 6.0, 4.0, 2.5, 1.4, false, false, "butterfly");
                AddSpriteProp("GlassDesk.fest.ma_lotus.png", lx, y3 + 16.0, SideSz(36), SideSz(36), -4, 2.5, 1.6, 1.6, 2.2, false, false, "lotus");

                AddSpriteProp("GlassDesk.fest.sakura_chime.png", rx, y1 + 20.0, SideSz(38), SideSz(38), 0, 7.5, 0, 2.0, 0.8, true, false, "chime");
                AddSpriteProp("GlassDesk.fest.sakura_origami.png", rx, y2 + 14.0, SideSz(30), SideSz(30), 10, 4.5, 2.8, 2.1, 1.8, false, false, "origami");
                AddSpriteProp("GlassDesk.fest.sakura_flower.png", rx, y3 + 16.0, SideSz(30), SideSz(30), 14, 5.0, 2.0, 1.8, 2.7, false, false, "flower");
            }
            else if (string.Equals(key, "mid_autumn", StringComparison.OrdinalIgnoreCase))
            {
                AddSpriteProp("GlassDesk.fest.ma_star.png", lx, y1 + 10.0, SideSz(28), SideSz(28), -8, 4.0, 2.4, 2.0, 0.5, false, false, "star");
                AddSpriteProp("GlassDesk.fest.ma_cloud.png", lx, y2 + 14.0, SideSz(36), SideSz(36), 0, 1.8, 2.6, 1.4, 1.2, false, false, "cloud");
                AddSpriteProp("GlassDesk.fest.ma_lotus.png", lx, y3 + 18.0, SideSz(38), SideSz(38), -4, 2.5, 1.8, 1.6, 2.0, false, false, "lotus");

                AddSpriteProp("GlassDesk.fest.ma_mooncake.png", rx, y2 + 18.0, SideSz(32), SideSz(32), 8, 2.2, 0, 1.7, 1.8, false, false, "mooncake");
                AddSpriteProp("GlassDesk.fest.ma_star.png", rx, y3 + 12.0, SideSz(26), SideSz(26), 10, 4.5, 2.2, 2.2, 2.5, false, false, "star");
            }
            else if (string.Equals(key, "halloween", StringComparison.OrdinalIgnoreCase))
            {
                AddSpriteProp("GlassDesk.fest.hw_bat.png", lx, y1 + 12.0, SideSz(36), SideSz(36), -10, 7.5, 3.8, 2.8, 0.4, false, false, "bat");
                AddSpriteProp("GlassDesk.fest.hw_ghost.png", lx, y2 + 16.0, SideSz(38), SideSz(38), -6, 4.0, 4.4, 2.2, 1.3, false, false, "ghost");
                AddSpriteProp("GlassDesk.fest.hw_crystal.png", lx, y3 + 18.0, SideSz(34), SideSz(34), 0, 2.0, 1.6, 1.9, 2.1, false, false, "crystal");

                AddSpriteProp("GlassDesk.fest.hw_owl.png", rx, y1 + 16.0, SideSz(36), SideSz(36), 4, 2.5, 1.0, 1.8, 0.9, false, false, "owl");
                AddSpriteProp("GlassDesk.fest.hw_candy.png", rx, y2 + 12.0, SideSz(30), SideSz(30), 14, 5.0, 2.4, 2.1, 1.7, false, false, "candy");
                AddSpriteProp("GlassDesk.fest.hw_cat.png", rx, y3 + 20.0, SideSz(38), SideSz(38), 0, 2.2, 0, 1.6, 2.4, false, false, "cat");
            }
            else if (string.Equals(key, "minecraft", StringComparison.OrdinalIgnoreCase))
            {
                AddRadialGlow(lx, y1 - 4.0, SideSz(40), MediaColor.FromArgb(165, 255, 192, 54), MediaColor.FromArgb(0, 255, 110, 10), 0.85, 4.6, 0.6);
                AddSpriteProp("GlassDesk.fest.mc_torch.png", lx, y1 + 16.0, SideSz(32), SideSz(32), -12, 0, 0, 1.0, 0, false, true, "torch");
                AddSpriteProp("GlassDesk.fest.mc_grass.png", lx, y2 + 16.0, SideSz(30), SideSz(30), 0, 0, 0, 1.0, 0, false, false, "grass");
                AddSpriteProp("GlassDesk.fest.mc_poppy.png", lx, y2 - SideSz(14), SideSz(24), SideSz(24), 0, 3.0, 0, 2.0, 1.3, false, true, "poppy");
                AddSpriteProp("GlassDesk.fest.mc_bee.png", lx - 2.0, y3 + 8.0, SideSz(36), SideSz(36), 6, 4.5, 5.0, 2.7, 1.9, false, false, "bee");
                AddSpriteProp("GlassDesk.fest.mc_diamond.png", lx, oy + h - 2.0, SideSz(28), SideSz(28), -10, 0, 2.4, 2.3, 0.8, false, true, "diamond");

                AddSpriteProp("GlassDesk.fest.mc_bee.png", rx + 2.0, y1 + 14.0, SideSz(34), SideSz(34), -8, 4.5, 4.8, 2.6, 0.9, false, false, "bee");
                AddRadialGlow(rx, y2 - 4.0, SideSz(40), MediaColor.FromArgb(165, 255, 192, 54), MediaColor.FromArgb(0, 255, 110, 10), 0.85, 4.4, 1.8);
                AddSpriteProp("GlassDesk.fest.mc_torch.png", rx, y2 + 16.0, SideSz(32), SideSz(32), 12, 0, 0, 1.0, 0, false, true, "torch");
                AddSpriteProp("GlassDesk.fest.mc_grass.png", rx, y3 + 12.0, SideSz(30), SideSz(30), 0, 0, 0, 1.0, 0, false, false, "grass");
                AddSpriteProp("GlassDesk.fest.mc_creeper.png", rx, oy + h + 8.0, SideSz(30), SideSz(60), 0, 2.2, 1.0, 1.9, 2.1, false, false, "creeper");
            }
        }

        private void AddVerticalFairyLights(double x, double yStart, double yEnd, int count, MediaColor c1, MediaColor c2)
        {
            if (count < 2 || yEnd <= yStart + 20) return;
            Line wire = new Line
            {
                X1 = x, Y1 = yStart, X2 = x, Y2 = yEnd,
                Stroke = new SolidColorBrush(MediaColor.FromArgb(115, 255, 242, 198)),
                StrokeThickness = 1.0,
                IsHitTestVisible = false
            };
            _canvas.Children.Add(wire);

            double step = (yEnd - yStart) / (count - 1);
            for (int i = 0; i < count; i++)
            {
                double py = yStart + i * step;
                MediaColor col = (i % 2 == 0) ? c1 : c2;
                AddRadialGlow(x, py, 18, MediaColor.FromArgb(180, col.R, col.G, col.B), MediaColor.FromArgb(0, col.R, col.G, col.B), 0.86, 2.8 + (i % 3) * 0.5, i * 0.9);
                Ellipse bulb = new Ellipse { Width = 5.5, Height = 5.5, Fill = new SolidColorBrush(col), IsHitTestVisible = false };
                Canvas.SetLeft(bulb, x - 2.75); Canvas.SetTop(bulb, py - 2.75);
                _canvas.Children.Add(bulb);
            }
        }

        // =========================================================================
        // 1. CHRISTMAS — Hero Tree (~1.4x, hold 0.55s -> 3D particle show!) + compact Snowman/House/Gifts
        // =========================================================================
        private void BuildChristmasFrameProps(double ox, double oy, double w, double h, double inset)
        {
            bool isTall = h > 220;
            bool showTop = (_topScale > 0.1);

            if (showTop)
            {
                double snowStart = ox + inset;
                double snowEnd = ox + w - inset;
                double span = Math.Max(40, snowEnd - snowStart);
                int puffs = Math.Max(6, Math.Min(22, (int)(span / 34.0)));
                double step = span / puffs;
                for (int i = 0; i <= puffs; i++)
                {
                    double cx = snowStart + i * step;
                    double pw = step * (1.28 + ((i % 3) * 0.12));
                    double ph = (10.5 + ((i % 2) * 3.8)) * Math.Max(0.55, _topScale) * Math.Min(1.20, 0.5 + 0.5 * _userScale);
                    Ellipse puff = new Ellipse
                    {
                        Width = pw,
                        Height = ph,
                        Fill = new LinearGradientBrush(MediaColor.FromArgb(242, 255, 255, 255), MediaColor.FromArgb(216, 218, 240, 255), 90),
                        IsHitTestVisible = false
                    };
                    Canvas.SetLeft(puff, cx - pw * 0.5);
                    Canvas.SetTop(puff, oy - ph * 0.62);
                    _canvas.Children.Add(puff);
                }

                double snowmanX = isTall ? (ox + w * 0.24) : (ox + Math.Min(156.0, w * 0.20));
                AddSpriteProp("GlassDesk.fest.xmas_snowman.png", snowmanX, oy + 4.0, TopSz(48), TopSz(48), 0, 3.8, 1.0, 2.0, 0.3, false, false, "snowman");

                if (!isTall && w >= 500)
                {
                    double houseX = ox + w * 0.50;
                    AddRadialGlow(houseX, oy - TopSz(18), TopSz(52), MediaColor.FromArgb(140, 255, 214, 128), MediaColor.FromArgb(0, 255, 178, 72), 0.82, 1.9, 0.7);
                    AddSpriteProp("GlassDesk.fest.xmas_house.png", houseX, oy + 4.0, TopSz(42), TopSz(42), 0, 1.6, 0, 1.5, 1.1, false, false, "house");
                    AddSpriteProp("GlassDesk.fest.xmas_candy.png", houseX + TopSz(30), oy + 4.0, TopSz(26), TopSz(26), 14, 3.2, 0, 2.1, 1.8, false, false, "candy");
                }

                // HERO centerpiece: Christmas Tree (56 -> 80px, ~1.43x!)
                double treeX = isTall ? (ox + w * 0.75) : (ox + w - Math.Min(144.0, w * 0.19));
                AddRadialGlow(treeX, oy - TopSz(46), TopSz(72), MediaColor.FromArgb(175, 255, 228, 110), MediaColor.FromArgb(0, 255, 196, 40), 0.88, 2.2, 1.1);
                AddSpriteProp("GlassDesk.fest.xmas_tree.png", treeX, oy + 4.0, TopSz(80), TopSz(80), 0, 2.4, 0, 1.8, 1.4, false, false, "tree");
                AddSpriteProp("GlassDesk.fest.xmas_gift.png", treeX - TopSz(44), oy + 4.0, TopSz(28), TopSz(28), -6, 2.0, 0, 1.6, 0.5, false, false, "gift");
                AddSpriteProp("GlassDesk.fest.xmas_star.png", snowmanX - TopSz(34), oy - TopSz(8), TopSz(22), TopSz(22), -10, 6.0, 2.4, 2.3, 2.0, false, false, "star");
            }

            AddSpriteProp("GlassDesk.fest.xmas_bell.png", ox - SideSz(24), oy + Math.Min(48.0, h * 0.55), SideSz(32), SideSz(32), -10, 7.5, 0, 2.3, 0.8, true, false, "bell");
            AddSpriteProp("GlassDesk.fest.xmas_ball.png", ox + w + SideSz(24), oy + Math.Min(50.0, h * 0.58), SideSz(32), SideSz(32), 8, 6.5, 0, 2.1, 1.6, true, false, "ball");
            AddSpriteProp("GlassDesk.fest.xmas_snowflake.png", ox - SideSz(26), oy + Math.Min(h + 2.0, 88.0), SideSz(26), SideSz(26), 0, 10.0, 2.8, 1.5, 2.4, false, false, "snow");
            AddSpriteProp("GlassDesk.fest.xmas_stocking.png", ox + w + SideSz(26), oy + Math.Min(h + 6.0, 92.0), SideSz(28), SideSz(28), 10, 5.5, 0, 1.9, 0.4, true, false, "stocking");
        }

        // =========================================================================
        // 2. SPRING FESTIVAL — Hero Dragon (~1.44x, hold 0.55s -> Golden Dragon & Fireworks show!) + compact Lanterns/Pagoda
        // =========================================================================
        private void BuildSpringFestivalFrameProps(double ox, double oy, double w, double h, double inset)
        {
            bool isTall = h > 220;
            bool showTop = (_topScale > 0.1);

            BuildHanging3DLantern(ox - SideSz(26), oy + 4.0, 0.2);
            BuildHanging3DLantern(ox + w + SideSz(26), oy + 4.0, 2.0);

            if (showTop)
            {
                // HERO centerpiece: Imperial Golden Dragon (54 -> 78px, ~1.44x!)
                AddRadialGlow(ox + w * 0.5, oy - TopSz(34), TopSz(96), MediaColor.FromArgb(156, 255, 206, 82), MediaColor.FromArgb(0, 255, 96, 30), 0.88, 2.0, 0.4);
                AddSpriteProp("GlassDesk.fest.sf_dragon.png", ox + w * 0.5, oy + 5.0, TopSz(78), TopSz(78), 0, 2.6, 1.6, 1.9, 0.6, false, false, "dragon");

                if (!isTall && w >= 480)
                {
                    AddSpriteProp("GlassDesk.fest.sf_pagoda.png", ox + inset + TopSz(48), oy + 4.0, TopSz(48), TopSz(48), 0, 1.4, 0, 1.5, 0.2, false, false, "pagoda");
                    AddSpriteProp("GlassDesk.fest.sf_coins.png", ox + inset + TopSz(84), oy + 4.0, TopSz(26), TopSz(26), -6, 2.0, 0, 1.8, 1.2, false, false, "coins");
                    AddSpriteProp("GlassDesk.fest.sf_gold.png", ox + w - inset - TopSz(74), oy + 4.0, TopSz(28), TopSz(28), 4, 1.8, 0, 1.7, 2.1, false, false, "gold");
                }
                AddSpriteProp("GlassDesk.fest.sf_envelope.png", ox + inset + TopSz(14), oy + 4.0, TopSz(30), TopSz(30), -12, 3.2, 0, 1.8, 1.1, false, false, "envelope");
                AddSpriteProp("GlassDesk.fest.sf_firework.png", ox + w - inset - TopSz(32), oy + 4.0, TopSz(38), TopSz(38), 10, 4.2, 0, 2.4, 1.7, false, false, "firework");
            }

            if (isTall)
            {
                double coupletY = oy + Math.Min(h * 0.34, 10.0 + SideSz(68));
                BuildMiniCoupletStrip(ox - SideSz(24), coupletY, "迎\n春\n纳\n福");
                BuildMiniCoupletStrip(ox + w + 6.0, coupletY, "吉\n祥\n如\n意");
            }
        }

        private void BuildHanging3DLantern(double anchorX, double anchorY, double phase)
        {
            double ls = Math.Min((PadLeft - 12.0) / 44.0, _userScale);
            double cw = Math.Round(44.0 * ls);
            double ch = Math.Round(68.0 * ls);
            double cx = cw * 0.5;
            double bodySz = Math.Round(40.0 * ls);

            AddRadialGlow(anchorX, anchorY + 32.0 * ls, 58.0 * ls, MediaColor.FromArgb(160, 255, 138, 42), MediaColor.FromArgb(0, 255, 76, 18), 0.84, 1.9, phase);

            Canvas g = new Canvas
            {
                Width = cw,
                Height = ch,
                Background = null,
                Cursor = Cursors.Hand,
                ToolTip = L.T("fest_easter_tip")
            };
            ScaleTransform sc = new ScaleTransform(1.0, 1.0, cx, 28.0 * ls);
            RotateTransform sway = new RotateTransform(0, cx, 2.0 * ls);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(sc);
            tg.Children.Add(sway);
            g.RenderTransform = tg;

            Line cord = new Line { X1 = cx, Y1 = 0, X2 = cx, Y2 = 10.0 * ls, Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 212, 88)), StrokeThickness = Math.Max(1.1, 1.6 * ls), IsHitTestVisible = false };
            g.Children.Add(cord);

            BitmapSource bmp = NaiwaAudioPlayer.LoadEmbeddedSprite("GlassDesk.fest.sf_lantern.png");
            if (bmp != null)
            {
                MediaImage img = new MediaImage { Source = bmp, Width = bodySz, Height = bodySz, Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                Canvas.SetLeft(img, (cw - bodySz) * 0.5); Canvas.SetTop(img, 8.0 * ls);
                g.Children.Add(img);
            }

            for (int t = -1; t <= 1; t++)
            {
                Line tas = new Line
                {
                    X1 = cx + t * 2.2 * ls, Y1 = 44.0 * ls,
                    X2 = cx + t * 3.2 * ls, Y2 = (62.0 - Math.Abs(t) * 2.5) * ls,
                    Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 198, 66)),
                    StrokeThickness = Math.Max(1.0, 1.4 * ls),
                    IsHitTestVisible = false
                };
                g.Children.Add(tas);
            }

            double left = Math.Max(4.0, Math.Min(_canvas.Width - cw - 4.0, anchorX - cx));
            double top = Math.Max(4.0, Math.Min(_canvas.Height - ch - 4.0, anchorY));
            Canvas.SetLeft(g, left);
            Canvas.SetTop(g, top);
            _canvas.Children.Add(g);

            AnimProp ap = new AnimProp { Sway = sway, Scale = sc, Phase = phase, Speed = 1.7, SwayAmp = 5.5 };
            _animProps.Add(ap);
            g.MouseEnter += delegate { ap.IsHovered = true; };
            g.MouseLeave += delegate { ap.IsHovered = false; };
            g.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            g.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                ap.BoostTimer = 0.85;
                ap.BoostSwayDir = -ap.BoostSwayDir;
                FestivalEasterEggBurst.Spawn(_burstCanvas, _burstParticles, _activeKey, left + cx, top + 28.0 * ls, "lantern", false);
                if (_wakeHostLoop != null) { try { _wakeHostLoop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); } }
            };
        }

        private void BuildMiniCoupletStrip(double x, double y, string verticalText)
        {
            double cs = Math.Max(0.65, Math.Min(1.35, _userScale));
            double stripW = Math.Round(17.0 * cs);
            Border strip = new Border
            {
                Width = stripW,
                Padding = new Thickness(0, Math.Round(3.5 * cs), 0, Math.Round(3.5 * cs)),
                CornerRadius = new CornerRadius(2.5 * cs),
                Background = new LinearGradientBrush(MediaColor.FromRgb(210, 22, 32), MediaColor.FromRgb(158, 12, 20), 90),
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(255, 212, 92)),
                BorderThickness = new Thickness(Math.Max(0.9, 1.0 * cs)),
                Cursor = Cursors.Hand,
                ToolTip = L.T("fest_easter_tip")
            };
            strip.Child = new TextBlock
            {
                Text = verticalText,
                FontSize = Math.Max(7.0, Math.Round(9.5 * cs * 10.0) / 10.0),
                LineHeight = Math.Max(9.0, Math.Round(12.0 * cs)),
                FontWeight = FontWeights.Bold,
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI"),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(255, 228, 128)),
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            double clampedX = Math.Max(4.0, Math.Min(_canvas.Width - stripW - 4.0, x));
            Canvas.SetLeft(strip, clampedX); Canvas.SetTop(strip, y);
            _canvas.Children.Add(strip);
            strip.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs ev) { ev.Handled = true; };
            strip.MouseLeftButtonUp += delegate(object s, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                FestivalEasterEggBurst.Spawn(_burstCanvas, _burstParticles, _activeKey, clampedX + stripW * 0.5, y + 24.0 * cs, "couplet", false);
                if (_wakeHostLoop != null) { try { _wakeHostLoop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); } }
            };
        }

        // =========================================================================
        // 3. NEW YEAR — Hero Crown (~1.43x) + compact Popper/Champagne/Balloons
        // =========================================================================
        private void BuildNewYearFrameProps(double ox, double oy, double w, double h, double inset)
        {
            if (_topScale > 0.1)
            {
                AddRadialGlow(ox + w * 0.5, oy - TopSz(30), TopSz(82), MediaColor.FromArgb(165, 255, 226, 120), MediaColor.FromArgb(0, 255, 195, 60), 0.88, 2.4, 0.5);
                AddSpriteProp("GlassDesk.fest.ny_crown.png", ox + w * 0.5, oy + 4.0, TopSz(66), TopSz(66), 0, 3.0, 1.8, 2.0, 0.4, false, false, "crown");
                AddSpriteProp("GlassDesk.fest.ny_popper.png", ox + inset + TopSz(32), oy + 4.0, TopSz(42), TopSz(42), -6, 4.5, 0, 2.0, 1.0, false, false, "popper");
                AddSpriteProp("GlassDesk.fest.ny_champagne.png", ox + w - inset - TopSz(36), oy + 4.0, TopSz(42), TopSz(42), 10, 3.8, 0, 1.9, 1.8, false, false, "champagne");
                if (w >= 520)
                {
                    AddSpriteProp("GlassDesk.fest.ny_sparkles.png", ox + w * 0.28, oy - TopSz(4), TopSz(30), TopSz(30), 0, 5.0, 2.6, 2.4, 0.9, false, false, "sparkle");
                    AddSpriteProp("GlassDesk.fest.sf_firework.png", ox + w * 0.72, oy + 4.0, TopSz(34), TopSz(34), 12, 4.2, 1.5, 2.2, 2.1, false, false, "firework");
                }
            }

            AddSpriteProp("GlassDesk.fest.ny_balloon.png", ox - SideSz(26), oy + Math.Min(60.0, h * 0.65), SideSz(38), SideSz(38), -8, 4.8, 3.4, 1.8, 0.6, false, false, "balloon");
            AddSpriteProp("GlassDesk.fest.ny_sparkles.png", ox + w + SideSz(26), oy + Math.Min(54.0, h * 0.60), SideSz(32), SideSz(32), 8, 5.2, 2.8, 2.2, 1.9, false, false, "sparkle");
        }

        // =========================================================================
        // 4. VALENTINE — Hero Bouquet (~1.42x) + compact Bear/Letter/Rose/Balloons
        // =========================================================================
        private void BuildValentineFrameProps(double ox, double oy, double w, double h, double inset)
        {
            if (_topScale > 0.1)
            {
                AddRadialGlow(ox + w * 0.5, oy - TopSz(18), TopSz(56), MediaColor.FromArgb(145, 255, 118, 162), MediaColor.FromArgb(0, 255, 86, 132), 0.82, 1.8, 0.5);
                AddSpriteProp("GlassDesk.fest.val_bear.png", ox + inset + TopSz(34), oy + 5.0, TopSz(44), TopSz(44), -4, 3.0, 1.0, 1.9, 0.3, false, false, "bear");
                AddSpriteProp("GlassDesk.fest.val_letter.png", ox + w * 0.5, oy + 4.0, TopSz(38), TopSz(38), 6, 3.5, 1.8, 2.0, 1.4, false, false, "letter");
                AddSpriteProp("GlassDesk.fest.val_bouquet.png", ox + w - inset - TopSz(42), oy + 4.0, TopSz(68), TopSz(68), 6, 3.0, 0, 1.7, 2.1, false, false, "bouquet");
                if (w >= 540)
                {
                    AddSpriteProp("GlassDesk.fest.val_rose.png", ox + w * 0.30, oy + 4.0, TopSz(32), TopSz(32), -12, 3.5, 0, 2.1, 0.9, false, false, "rose");
                    AddSpriteProp("GlassDesk.fest.val_gift.png", ox + w * 0.70, oy + 4.0, TopSz(32), TopSz(32), 6, 2.4, 0, 1.8, 1.7, false, false, "gift");
                }
            }

            AddSpriteProp("GlassDesk.fest.val_balloon.png", ox - SideSz(26), oy + Math.Min(58.0, h * 0.65), SideSz(38), SideSz(38), -8, 4.5, 3.4, 1.9, 0.8, false, false, "balloon");
            AddSpriteProp("GlassDesk.fest.val_heart.png", ox + w + SideSz(26), oy + Math.Min(52.0, h * 0.60), SideSz(30), SideSz(30), 10, 4.8, 2.8, 2.2, 1.5, false, false, "heart");
        }

        // =========================================================================
        // 5. SAKURA — Hero Blooming Cherry Branch (~1.38x) + compact Torii/Butterfly/Chime
        // =========================================================================
        private void BuildSakuraFrameProps(double ox, double oy, double w, double h, double inset)
        {
            if (_topScale > 0.1)
            {
                AddSpriteProp("GlassDesk.fest.sakura_branch.png", ox + inset + TopSz(42), oy + 6.0, TopSz(80), TopSz(80), -6, 2.8, 0, 1.6, 0.2, false, false, "branch");
                AddSpriteProp("GlassDesk.fest.sakura_torii.png", ox + w - inset - TopSz(38), oy + 4.0, TopSz(46), TopSz(46), 0, 1.2, 0, 1.5, 1.4, false, false, "torii");
                if (w >= 480)
                {
                    AddSpriteProp("GlassDesk.fest.sakura_butterfly.png", ox + w * 0.44, oy - TopSz(10), TopSz(32), TopSz(32), -8, 6.5, 4.2, 2.6, 0.9, false, false, "butterfly");
                    AddSpriteProp("GlassDesk.fest.sakura_flower.png", ox + w * 0.58, oy + 4.0, TopSz(30), TopSz(30), 10, 4.8, 1.4, 1.9, 2.1, false, false, "flower");
                }
            }

            AddSpriteProp("GlassDesk.fest.ma_lotus.png", ox - SideSz(26), oy + Math.Min(64.0, h * 0.72), SideSz(36), SideSz(36), -6, 2.8, 2.0, 1.7, 0.6, false, false, "lotus");
            AddSpriteProp("GlassDesk.fest.sakura_chime.png", ox + w + SideSz(24), oy + Math.Min(58.0, h * 0.66), SideSz(44), SideSz(44), 0, 7.8, 0, 2.0, 1.1, true, false, "chime");
        }

        // =========================================================================
        // 6. MID-AUTUMN — Hero Full Moon (~1.44x) + compact Rabbit/Cloud/Mooncake/Lantern
        // =========================================================================
        private void BuildMidAutumnFrameProps(double ox, double oy, double w, double h, double inset)
        {
            if (_topScale > 0.1)
            {
                double moonCx = ox + w - inset - TopSz(42);
                AddRadialGlow(moonCx, oy - TopSz(34), TopSz(104), MediaColor.FromArgb(175, 255, 228, 128), MediaColor.FromArgb(0, 255, 192, 66), 0.90, 1.5, 0.4);
                AddSpriteProp("GlassDesk.fest.ma_moon.png", moonCx, oy + 4.0, TopSz(72), TopSz(72), 0, 0, 1.6, 1.3, 0.4, false, false, "moon");
                AddSpriteProp("GlassDesk.fest.ma_cloud.png", moonCx - TopSz(44), oy + 4.0, TopSz(32), TopSz(32), 0, 1.5, 2.2, 1.4, 1.1, false, false, "cloud");

                double rabX = ox + Math.Min(w * 0.28, 152.0);
                AddSpriteProp("GlassDesk.fest.ma_rabbit.png", rabX, oy + 5.0, TopSz(46), TopSz(46), 0, 2.4, 1.8, 2.1, 1.2, false, false, "rabbit");
                AddSpriteProp("GlassDesk.fest.ma_mooncake.png", rabX + TopSz(40), oy + 4.0, TopSz(30), TopSz(30), 0, 1.8, 0, 1.6, 0.7, false, false, "mooncake");

                if (w >= 540)
                {
                    AddSpriteProp("GlassDesk.fest.ma_star.png", ox + w * 0.54, oy - TopSz(12), TopSz(24), TopSz(24), 8, 5.0, 2.6, 2.2, 2.0, false, false, "star");
                }
            }

            AddSpriteProp("GlassDesk.fest.ma_lotus.png", ox - SideSz(26), oy + Math.Min(64.0, h * 0.72), SideSz(38), SideSz(38), -4, 2.6, 1.8, 1.6, 0.5, false, false, "lotus");
            BuildHanging3DLantern(ox + w + SideSz(26), oy + 4.0, 1.9);
        }

        // =========================================================================
        // 7. HALLOWEEN — Hero Jack-o'-Lantern (~1.42x) + compact Cat/Crystal/Bat/Ghost
        // =========================================================================
        private void BuildHalloweenFrameProps(double ox, double oy, double w, double h, double inset)
        {
            if (_topScale > 0.1)
            {
                double pumpX = ox + inset + TopSz(40);
                AddRadialGlow(pumpX, oy - TopSz(30), TopSz(88), MediaColor.FromArgb(170, 255, 138, 22), MediaColor.FromArgb(0, 255, 92, 0), 0.90, 3.4, 0.2);
                AddSpriteProp("GlassDesk.fest.hw_pumpkin.png", pumpX, oy + 4.0, TopSz(68), TopSz(68), -4, 3.0, 0, 2.0, 0.3, false, false, "pumpkin");

                if (w >= 500)
                {
                    double catX = ox + w * 0.50;
                    AddSpriteProp("GlassDesk.fest.hw_cat.png", catX, oy + 4.0, TopSz(42), TopSz(42), 0, 2.0, 0, 1.6, 1.0, false, false, "cat");
                    AddRadialGlow(catX + TopSz(34), oy - TopSz(14), TopSz(38), MediaColor.FromArgb(145, 92, 232, 255), MediaColor.FromArgb(0, 138, 92, 255), 0.85, 2.4, 1.8);
                    AddSpriteProp("GlassDesk.fest.hw_crystal.png", catX + TopSz(34), oy + 4.0, TopSz(28), TopSz(28), 0, 1.8, 1.2, 2.0, 1.8, false, false, "crystal");
                    AddSpriteProp("GlassDesk.fest.hw_witch.png", ox + w * 0.28, oy + 4.0, TopSz(32), TopSz(32), -10, 3.5, 0, 1.9, 0.7, false, false, "witch");
                }

                AddSpriteProp("GlassDesk.fest.hw_bat.png", ox + w - inset - TopSz(34), oy - TopSz(2), TopSz(42), TopSz(42), 10, 8.0, 3.8, 3.0, 1.1, false, false, "bat");
            }

            AddSpriteProp("GlassDesk.fest.hw_ghost.png", ox - SideSz(26), oy + Math.Min(68.0, h * 0.68), SideSz(40), SideSz(40), -6, 4.0, 4.5, 2.2, 0.8, false, false, "ghost");
            AddSpriteProp("GlassDesk.fest.hw_web.png", ox + w + SideSz(20), oy + 32.0, SideSz(34), SideSz(34), 0, 0, 0, 1.0, 0, false, false, "web");
            AddSpriteProp("GlassDesk.fest.hw_spider.png", ox + w + SideSz(26), oy + Math.Min(68.0, h * 0.74), SideSz(28), SideSz(28), 0, 8.5, 0, 1.9, 2.0, true, false, "spider");
        }

        // =========================================================================
        // 8. NAIWA — Hero Peeking Naiwa (~1.32x) gripping TOP border + Thunder Crown
        // =========================================================================
        private void BuildNaiwaFrameProps(double ox, double oy, double w, double h, double inset)
        {
            double s = (_topScale > 0.1) ? _topScale : 0.78;
            double maxFit = (PadTop - 10.0) / 54.0;
            _naiwaBaseScale = Math.Min(maxFit, s * _userScale * 1.32);
            double peekCx = (_topScale > 0.1) ? (ox + Math.Min(w * 0.28, 175.0)) : (ox - SideSz(34));
            if (_topScale > 0.1 && w < 420) peekCx = ox + w * 0.50;

            Canvas holder = new Canvas
            {
                Width = 68,
                Height = 54,
                Background = null,
                Cursor = Cursors.Hand,
                ToolTip = L.T("fest_naiwa_tip")
            };
            // Pivot at paws (34, 46) so her grip stays seated right on the top rim across all scales (60%-150%)!
            _naiwaPeekScale = new ScaleTransform(_naiwaBaseScale, _naiwaBaseScale, 34, 46);
            _naiwaPeekShake = new TranslateTransform(0, 0);
            TransformGroup tg = new TransformGroup();
            tg.Children.Add(_naiwaPeekScale);
            tg.Children.Add(_naiwaPeekShake);
            holder.RenderTransform = tg;

            Canvas bolts = new Canvas { Width = 68, Height = 54, Opacity = 0.52, IsHitTestVisible = false };
            Ellipse thunderHalo = new Ellipse
            {
                Width = 64, Height = 44,
                Fill = new RadialGradientBrush(MediaColor.FromArgb(165, 255, 232, 82), MediaColor.FromArgb(0, 62, 224, 255)),
                IsHitTestVisible = false
            };
            Canvas.SetLeft(thunderHalo, 2); Canvas.SetTop(thunderHalo, 2);
            bolts.Children.Add(thunderHalo);

            MediaPath boltL = new MediaPath
            {
                Data = Geometry.Parse("M 10,8 L 4,18 L 9,18 L 5,28"),
                Stroke = new SolidColorBrush(MediaColor.FromRgb(255, 232, 72)),
                StrokeThickness = 2.2, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false
            };
            MediaPath boltR = new MediaPath
            {
                Data = Geometry.Parse("M 58,8 L 64,18 L 59,18 L 63,28"),
                Stroke = new SolidColorBrush(MediaColor.FromRgb(82, 236, 255)),
                StrokeThickness = 2.2, StrokeLineJoin = PenLineJoin.Round, IsHitTestVisible = false
            };
            bolts.Children.Add(boltL); bolts.Children.Add(boltR);
            _naiwaBoltCrown = bolts;
            holder.Children.Add(bolts);

            BitmapSource bmp = NaiwaAudioPlayer.LoadEmbeddedSprite("GlassDesk.naiwa_cut_heart.png")
                ?? NaiwaAudioPlayer.LoadEmbeddedSprite("GlassDesk.naiwa_cut_idle.png");
            _naiwaPeekImg = new MediaImage { Source = bmp, Width = 48, Height = 48, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(_naiwaPeekImg, BitmapScalingMode.HighQuality);
            Canvas.SetLeft(_naiwaPeekImg, 10); Canvas.SetTop(_naiwaPeekImg, 4);
            holder.Children.Add(_naiwaPeekImg);

            SolidColorBrush pawFill = new SolidColorBrush(MediaColor.FromRgb(248, 224, 136));
            SolidColorBrush pawStroke = new SolidColorBrush(MediaColor.FromRgb(126, 98, 42));
            Ellipse pawL = new Ellipse { Width = 12, Height = 7.5, Fill = pawFill, Stroke = pawStroke, StrokeThickness = 1.0, IsHitTestVisible = false };
            Ellipse pawR = new Ellipse { Width = 12, Height = 7.5, Fill = pawFill, Stroke = pawStroke, StrokeThickness = 1.0, IsHitTestVisible = false };
            Canvas.SetLeft(pawL, 12); Canvas.SetTop(pawL, 42);
            Canvas.SetLeft(pawR, 44); Canvas.SetTop(pawR, 42);
            holder.Children.Add(pawL); holder.Children.Add(pawR);

            double leftPos = Math.Max(4.0, peekCx - 34.0);
            double topPos = (_topScale > 0.1) ? (oy - 44.0) : (oy + 18.0);
            Canvas.SetLeft(holder, leftPos);
            Canvas.SetTop(holder, topPos);
            _canvas.Children.Add(holder);

            double burstCx = leftPos + 34.0;
            double burstCy = topPos + 46.0 - 24.0 * _naiwaBaseScale;
            holder.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs ev) { ev.Handled = true; };
            holder.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs ev)
            {
                ev.Handled = true;
                FestivalEasterEggBurst.Spawn(_burstCanvas, _burstParticles, "naiwa", burstCx, burstCy, "naiwa", false);
                if (_wakeHostLoop != null) { try { _wakeHostLoop(); } catch (Exception _swEx) { AppLog.Swallow(_swEx, "FestivalFrameDecorWindow"); } }
            };
        }

        // =========================================================================
        // 9. MINECRAFT — Hero Creeper (~1.4x, click -> hiss & blast icons across desktop!) + compact Oak/Torch/Blocks
        // =========================================================================
        private void BuildMinecraftFrameProps(double ox, double oy, double w, double h, double inset)
        {
            if (_topScale > 0.1)
            {
                // HERO centerpiece: Creeper (30x60 -> 42x84, 1.4x!)
                double creeperX = ox + inset + TopSz(42);
                AddSpriteProp("GlassDesk.fest.mc_creeper.png", creeperX, oy + 5.0, TopSz(42), TopSz(84), 0, 2.2, 1.0, 1.8, 0.4, false, false, "creeper");
                AddSpriteProp("GlassDesk.fest.mc_grass.png", creeperX - TopSz(32), oy + 5.0, TopSz(28), TopSz(28), 0, 0, 0, 1.0, 0, false, false, "grass");
                AddSpriteProp("GlassDesk.fest.mc_poppy.png", creeperX + TopSz(32), oy + 3.0, TopSz(26), TopSz(26), 0, 3.0, 0, 2.0, 1.1, false, true, "poppy");

                double torchX = ox + w * 0.50;
                AddRadialGlow(torchX, oy - TopSz(22), TopSz(44), MediaColor.FromArgb(185, 255, 192, 54), MediaColor.FromArgb(0, 255, 110, 10), 0.9, 4.8, 1.3);
                AddSpriteProp("GlassDesk.fest.mc_torch.png", torchX, oy + 4.0, TopSz(32), TopSz(32), 0, 0, 0, 1.0, 0, false, true, "torch");

                double oakX = ox + w - inset - TopSz(38);
                AddSpriteProp("GlassDesk.fest.mc_oak.png", oakX, oy + 6.0, TopSz(54), TopSz(54), 0, 1.5, 0, 1.4, 2.0, false, false, "oak");
                AddRadialGlow(oakX - TopSz(36), oy - TopSz(14), TopSz(30), MediaColor.FromArgb(145, 76, 242, 255), MediaColor.FromArgb(0, 42, 180, 255), 0.85, 2.8, 0.7);
                AddSpriteProp("GlassDesk.fest.mc_diamond.png", oakX - TopSz(36), oy + 3.0, TopSz(26), TopSz(26), -8, 0, 2.2, 2.4, 0.7, false, true, "diamond");
            }

            AddSpriteProp("GlassDesk.fest.mc_diamond.png", ox - SideSz(24), oy + Math.Min(56.0, h * 0.62), SideSz(28), SideSz(28), -8, 3.0, 2.8, 2.2, 0.4, false, true, "diamond");
            AddSpriteProp("GlassDesk.fest.mc_bee.png", ox + w + SideSz(26), oy + Math.Min(52.0, h * 0.58), SideSz(36), SideSz(36), -6, 4.2, 5.2, 2.8, 1.6, false, false, "bee");
        }
    }
}
