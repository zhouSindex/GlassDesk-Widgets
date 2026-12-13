using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MediaImage = System.Windows.Controls.Image;

namespace GlassDesk
{
    public partial class FestivalVisualLayer
    {
        private class SwingGlowNode
        {
            public FrameworkElement Halo;
            public FrameworkElement InnerGlow;
            public FrameworkElement Core;
            public RotateTransform SwayTransform;
            public TranslateTransform BobTransform;
            public double Phase;
            public double Speed;
            public double BaseHaloOpacity;
            public double SwayAmp;
            public double BobAmp;
        }

        private class ParticleNode
        {
            public UIElement Visual;
            public TranslateTransform Translate;
            public RotateTransform Rotate;
            public ScaleTransform Scale;
            public double X;
            public double Y;
            public double Vx;
            public double Vy;
            public double DriftAmp;
            public double DriftFreq;
            public double DriftPhase;
            public double BaseX;
            public double RotSpeed;
            public double Angle;
            public double BaseOpacity;
            public double TwinklePhase;
            public double TwinkleSpeed;
            public double LifePhase;
            public double LifeSpeed;
            // 0=rotating vertical drift, 1=smooth vertical drift, 2=twinkle sparkle,
            // 3=blooming firework burst, 4=horizontal glider (bat/sleigh/butterfly/cloud), 5=fluttering confetti ribbon
            public int Kind;
        }

        public Canvas BgCanvas { get; private set; }
        public Canvas FgCanvas { get; private set; }
        public Canvas InteractiveCanvas { get; private set; }

        private List<SwingGlowNode> _nodes = new List<SwingGlowNode>();
        private List<ParticleNode> _particles = new List<ParticleNode>();
        private List<ParticleNode> _burstParticles = new List<ParticleNode>();
        private FrameworkElement _ambientGlow;
        private FrameworkElement _watermarkGlow;
        private double _watermarkBaseOp = 0.24;
        private RotateTransform _clockMinHand;
        private RotateTransform _clockSecHand;

        // Interactive Naiwa authentic sprite animation state
        private double _naiwaLaughTimer = 0.0;
        private ScaleTransform _naiwaScale;
        private TranslateTransform _naiwaShake;
        private MediaImage _naiwaSpriteImg;
        private bool _naiwaHovered = false;
        private int _naiwaLaughPoseToggle = 0;
        private FrameworkElement _naiwaLightningOverlay;
        private double _naiwaCenterX = 0;
        private double _naiwaCenterY = 0;

        private string _activeKey = "none";
        private bool _starryIsDay = false;
        internal OceanSurface Surface { get; set; }
        private OceanAmbient _ocean;
        private StarryAmbientHostElement _starryAmbient;
        private double _starryAmbientAccum = 0.0;
        private BtthAmbientFlameHostElement _btthAmbient;
        private double _btthAmbientAccum = 0.0;
        private double _width = 0;
        private double _height = 0;
        private double _cornerRadius = 10;
        private bool _isFeathered = false;
        private Random _rng = new Random(20261225);

        public bool IsActive
        {
            get { return !string.Equals(_activeKey, "none", StringComparison.OrdinalIgnoreCase); }
        }

        public FestivalVisualLayer()
        {
            BgCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true, Visibility = Visibility.Collapsed };
            FgCanvas = new Canvas { IsHitTestVisible = false, ClipToBounds = true, Visibility = Visibility.Collapsed };
            // Background = null allows empty space clicks to pass right through to app icons,
            // while clickable mascots (e.g. Naiwa) inside InteractiveCanvas still receive clicks!
            InteractiveCanvas = new Canvas { Background = null, ClipToBounds = true, Visibility = Visibility.Collapsed };
            NaiwaAudioPlayer.OnThunderLaughTriggered += HandleNaiwaThunderLaughEvent;
        }

        private void HandleNaiwaThunderLaughEvent()
        {
            if (!string.Equals(_activeKey, "naiwa", StringComparison.OrdinalIgnoreCase)) return;
            if (BgCanvas.Visibility != Visibility.Visible) return;
            _naiwaLaughTimer = 4.2;
            _naiwaLaughPoseToggle = (_naiwaLaughPoseToggle + 1) % 2;
            UpdateNaiwaSpriteVisual();
            SpawnNaiwaLaughBurst();
        }

        private void UpdateNaiwaSpriteVisual()
        {
            if (_naiwaSpriteImg == null) return;
            string resName;
            if (_naiwaLaughTimer > 0.0)
            {
                resName = (_naiwaLaughPoseToggle == 0) ? "GlassDesk.naiwa_cut_belly.png" : "GlassDesk.naiwa_cut_laugh.png";
            }
            else if (_naiwaHovered)
            {
                resName = "GlassDesk.naiwa_cut_heart.png";
            }
            else
            {
                resName = "GlassDesk.naiwa_cut_idle.png";
            }
            BitmapSource bmp = NaiwaAudioPlayer.LoadEmbeddedSprite(resName);
            if (bmp != null) _naiwaSpriteImg.Source = bmp;
        }

        public void Configure(string festivalKey, int opacityPercent, double width, double height, double cornerRadius, bool isFeathered)
        {
            string key = string.IsNullOrEmpty(festivalKey) ? "none" : festivalKey;
            bool curStarryDay = StarryThemeRenderer.IsCurrentDay();
            bool needRebuild =
                !string.Equals(key, _activeKey, StringComparison.OrdinalIgnoreCase) ||
                (StarryThemeRenderer.IsStarryKey(key) && curStarryDay != _starryIsDay) ||
                Math.Abs(width - _width) > 3.0 ||
                Math.Abs(height - _height) > 3.0 ||
                Math.Abs(cornerRadius - _cornerRadius) > 3.0 ||
                (isFeathered != _isFeathered);

            _activeKey = key;
            _starryIsDay = curStarryDay;
            _width = width;
            _height = height;
            _cornerRadius = cornerRadius;
            _isFeathered = isFeathered;

            if (!IsActive || width < 40 || height < 40)
            {
                BgCanvas.Visibility = Visibility.Collapsed;
                FgCanvas.Visibility = Visibility.Collapsed;
                InteractiveCanvas.Visibility = Visibility.Collapsed;
                if (needRebuild) ClearAll();
                return;
            }

            if (needRebuild)
            {
                BuildScene(key, width, height, cornerRadius, isFeathered);
            }

            ApplyOpacityPercent(opacityPercent);
            BgCanvas.Visibility = Visibility.Visible;
            FgCanvas.Visibility = Visibility.Visible;
            InteractiveCanvas.Visibility = (InteractiveCanvas.Children.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
        }

        public void ApplyOpacityPercent(int opacityPercent)
        {
            double frac = Math.Max(0.0, Math.Min(100.0, opacityPercent)) / 100.0;
            // Smooth continuous scaling across 0%..100%
            BgCanvas.Opacity = OceanTheme.Is(_activeKey) ? .32 + .68 * frac : .16 + .84 * frac;
            FgCanvas.Opacity = 0.48 + 0.52 * frac;
            InteractiveCanvas.Opacity = 0.72 + 0.28 * frac;
        }

        private void ClearAll()
        {
            BgCanvas.Children.Clear();
            FgCanvas.Children.Clear();
            InteractiveCanvas.Children.Clear();
            _nodes.Clear();
            _particles.Clear();
            _burstParticles.Clear();
            _ambientGlow = null;
            _watermarkGlow = null;
            _clockMinHand = null;
            _clockSecHand = null;
            _naiwaScale = null;
            _naiwaShake = null;
            _naiwaSpriteImg = null;
            _naiwaHovered = false;
            _naiwaLightningOverlay = null;
            _naiwaLaughTimer = 0.0;
            _ocean = null;
            _starryAmbient = null;
            _starryAmbientAccum = 0.0;
            _btthAmbient = null;
            _btthAmbientAccum = 0.0;
        }

        private void BuildScene(string key, double w, double h, double cornerRadius, bool isFeathered)
        {
            ClearAll();
            if (OceanTheme.Is(key))
            {
                _ocean = new OceanAmbient(w, h, cornerRadius, Surface);
                BgCanvas.Children.Add(_ocean);
                return;
            }
            if (StarryThemeRenderer.IsStarryKey(key))
            {
                StarryAmbientHostElement host = new StarryAmbientHostElement();
                host.Configure(w, h, StarryThemeRenderer.IsCurrentDay());
                BgCanvas.Children.Add(host);
                _starryAmbient = host;
            }
            else if (FestivalEngine.IsBtthKey(key))
            {
                BtthAmbientFlameHostElement btthHost = new BtthAmbientFlameHostElement();
                FestivalSettings fset = FestivalEngine.EffectiveSettings;
                bool redM = (fset != null && fset.ReducedFlashMode);
                btthHost.Configure(w, h, redM);
                BgCanvas.Children.Add(btthHost);
                _btthAmbient = btthHost;
            }
            else if (string.Equals(key, "christmas", StringComparison.OrdinalIgnoreCase))
                BuildChristmasScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "spring_festival", StringComparison.OrdinalIgnoreCase))
                BuildSpringFestivalScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "new_year", StringComparison.OrdinalIgnoreCase))
                BuildNewYearScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "valentine", StringComparison.OrdinalIgnoreCase))
                BuildValentineScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "sakura", StringComparison.OrdinalIgnoreCase))
                BuildSakuraScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "mid_autumn", StringComparison.OrdinalIgnoreCase))
                BuildMidAutumnScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "halloween", StringComparison.OrdinalIgnoreCase))
                BuildHalloweenScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "naiwa", StringComparison.OrdinalIgnoreCase))
                BuildNaiwaScene(w, h, cornerRadius, isFeathered);
            else if (string.Equals(key, "minecraft", StringComparison.OrdinalIgnoreCase))
                BuildMinecraftScene(w, h, cornerRadius, isFeathered);
        }

        // ==================== 60FPS ANIMATION TICK ====================

        public void Tick(double dt, double elapsedSeconds)
        {
            if (!IsActive || BgCanvas.Visibility != Visibility.Visible) return;

            if (_ocean != null) { _ocean.Tick(dt, elapsedSeconds); return; }
            if (_starryAmbient != null)
            {
                _starryAmbientAccum += dt;
                if (_starryAmbientAccum >= 0.032)
                {
                    _starryAmbientAccum = 0.0;
                    _starryAmbient.UpdateFrame(elapsedSeconds);
                }
                return;
            }

            if (_btthAmbient != null)
            {
                _btthAmbientAccum += dt;
                if (_btthAmbientAccum >= 0.032)
                {
                    _btthAmbientAccum = 0.0;
                    FestivalSettings fset = FestivalEngine.EffectiveSettings;
                    bool redM = (fset != null && fset.ReducedFlashMode);
                    _btthAmbient.UpdateFrame(elapsedSeconds, redM);
                }
                return;
            }

            // Animate interactive Naiwa Thunder Laugh overdrive!
            if (_naiwaLaughTimer > 0.0)
            {
                _naiwaLaughTimer = Math.Max(0.0, _naiwaLaughTimer - dt);
                bool laughing = _naiwaLaughTimer > 0.0;

                if (laughing)
                {
                    double env = Math.Min(1.0, _naiwaLaughTimer / 0.65);
                    if (_naiwaScale != null)
                    {
                        double squash = Math.Sin(elapsedSeconds * 34.0) * 0.16 * env;
                        _naiwaScale.ScaleX = 1.14 - squash;
                        _naiwaScale.ScaleY = 1.14 + squash;
                    }
                    if (_naiwaShake != null)
                    {
                        _naiwaShake.X = Math.Sin(elapsedSeconds * 58.0) * 4.2 * env;
                        _naiwaShake.Y = -Math.Abs(Math.Sin(elapsedSeconds * 26.0)) * 5.5 * env;
                    }
                    if (_naiwaLightningOverlay != null)
                    {
                        double flash = Math.Pow(0.5 + 0.5 * Math.Sin(elapsedSeconds * 24.0), 4.0);
                        _naiwaLightningOverlay.Opacity = flash * 0.85 * env;
                    }
                }
                else
                {
                    UpdateNaiwaSpriteVisual();
                    if (_naiwaScale != null) { _naiwaScale.ScaleX = _naiwaHovered ? 1.12 : 1.0; _naiwaScale.ScaleY = _naiwaHovered ? 1.12 : 1.0; }
                    if (_naiwaShake != null) { _naiwaShake.X = 0; _naiwaShake.Y = 0; }
                    if (_naiwaLightningOverlay != null) _naiwaLightningOverlay.Opacity = 0.0;
                }
            }

            // Update temporary explosive comic laugh burst particles
            for (int i = _burstParticles.Count - 1; i >= 0; i--)
            {
                ParticleNode bp = _burstParticles[i];
                bp.LifePhase += bp.LifeSpeed * dt;
                if (bp.LifePhase >= 1.0)
                {
                    FgCanvas.Children.Remove(bp.Visual);
                    _burstParticles.RemoveAt(i);
                    continue;
                }
                bp.X += bp.Vx * dt;
                bp.Y += bp.Vy * dt;
                bp.Vy += 68.0 * dt; // subtle gravity arc
                bp.Translate.X = bp.X;
                bp.Translate.Y = bp.Y;
                bp.Visual.Opacity = bp.BaseOpacity * (1.0 - bp.LifePhase);
            }

            if (_ambientGlow != null)
            {
                _ambientGlow.Opacity = 0.80 + 0.20 * Math.Sin(elapsedSeconds * 1.45);
            }
            if (_watermarkGlow != null)
            {
                _watermarkGlow.Opacity = _watermarkBaseOp * (0.86 + 0.14 * Math.Sin(elapsedSeconds * 1.7 + 0.6));
            }
            if (_clockSecHand != null)
            {
                _clockSecHand.Angle = (elapsedSeconds * 24.0) % 360.0;
                if (_clockMinHand != null) _clockMinHand.Angle = -14.0 + Math.Sin(elapsedSeconds * 0.4) * 8.0;
            }

            for (int i = 0; i < _nodes.Count; i++)
            {
                SwingGlowNode b = _nodes[i];
                double wave = 0.5 + 0.5 * Math.Sin(elapsedSeconds * b.Speed + b.Phase);
                double sparkle = Math.Pow(wave, 1.5);
                if (b.Halo != null) b.Halo.Opacity = 0.22 + b.BaseHaloOpacity * sparkle;
                if (b.InnerGlow != null) b.InnerGlow.Opacity = 0.55 + 0.45 * sparkle;
                if (b.Core != null && b.SwayTransform == null && b.BobTransform == null) b.Core.Opacity = 0.72 + 0.28 * sparkle;
                if (b.SwayTransform != null) b.SwayTransform.Angle = Math.Sin(elapsedSeconds * 1.4 + b.Phase) * b.SwayAmp;
                if (b.BobTransform != null) b.BobTransform.Y = Math.Sin(elapsedSeconds * b.Speed + b.Phase) * b.BobAmp;
            }

            double w = _width;
            double h = _height;
            for (int i = 0; i < _particles.Count; i++)
            {
                ParticleNode p = _particles[i];
                if (p.Kind == 3)
                {
                    p.LifePhase += p.LifeSpeed * dt;
                    if (p.LifePhase >= 1.0)
                    {
                        p.LifePhase -= 1.0;
                        p.X = 22.0 + _rng.NextDouble() * Math.Max(20.0, w - 72.0);
                        p.Y = 10.0 + _rng.NextDouble() * Math.Max(16.0, h * 0.65 - 16.0);
                        p.Translate.X = p.X; p.Translate.Y = p.Y;
                    }
                    double ph = p.LifePhase;
                    double sc = 0.22 + 0.95 * (1.0 - Math.Pow(1.0 - ph, 2.2));
                    if (p.Scale != null) { p.Scale.ScaleX = sc; p.Scale.ScaleY = sc; }
                    double op = (ph < 0.22) ? (ph / 0.22) : Math.Max(0.0, 1.0 - (ph - 0.22) / 0.78);
                    p.Visual.Opacity = p.BaseOpacity * op;
                    continue;
                }
                if (p.Kind == 4)
                {
                    p.X += p.Vx * dt;
                    if (p.Vx > 0 && p.X > w + 38.0) p.X = -38.0;
                    else if (p.Vx < 0 && p.X < -38.0) p.X = w + 38.0;
                    double bob = Math.Sin(elapsedSeconds * p.DriftFreq + p.DriftPhase) * p.DriftAmp;
                    p.Translate.X = p.X; p.Translate.Y = p.BaseX + bob;
                    double edgeFade = 1.0;
                    if (p.X < 18.0) edgeFade = Math.Max(0.0, (p.X + 24.0) / 42.0);
                    else if (p.X > w - 22.0) edgeFade = Math.Max(0.0, (w + 22.0 - p.X) / 44.0);
                    p.Visual.Opacity = p.BaseOpacity * edgeFade;
                    continue;
                }

                p.Y += p.Vy * dt;
                if (Math.Abs(p.Vx) > 0.01)
                {
                    p.BaseX += p.Vx * dt;
                    if (p.BaseX > w + 14.0) p.BaseX = -14.0;
                    else if (p.BaseX < -14.0) p.BaseX = w + 14.0;
                }

                if (p.Vy > 0 && p.Y > h + 16.0)
                {
                    p.Y = -14.0;
                    p.BaseX = 8.0 + _rng.NextDouble() * Math.Max(20.0, w - 16.0);
                }
                else if (p.Vy < 0 && p.Y < -22.0)
                {
                    p.Y = h + 12.0;
                    p.BaseX = 8.0 + _rng.NextDouble() * Math.Max(20.0, w - 16.0);
                }

                double sway = Math.Sin(elapsedSeconds * p.DriftFreq + p.DriftPhase) * p.DriftAmp;
                p.Translate.X = p.BaseX + sway;
                p.Translate.Y = p.Y;

                if ((p.Kind == 0 || p.Kind == 5) && p.Rotate != null)
                {
                    p.Angle = (p.Angle + p.RotSpeed * dt) % 360.0;
                    p.Rotate.Angle = p.Angle;
                }
                if (p.Kind == 5 && p.Scale != null)
                {
                    // 3D-like fluttering confetti ribbon twist
                    p.Scale.ScaleY = 0.25 + 0.75 * Math.Abs(Math.Cos(elapsedSeconds * p.TwinkleSpeed + p.TwinklePhase));
                }

                if (p.Kind == 2)
                {
                    double tw = 0.28 + 0.72 * (0.5 + 0.5 * Math.Sin(elapsedSeconds * p.TwinkleSpeed + p.TwinklePhase));
                    p.Visual.Opacity = p.BaseOpacity * tw;
                }
                else
                {
                    double edgeFade = 1.0;
                    if (p.Y < 10.0) edgeFade = Math.Max(0.0, (p.Y + 12.0) / 22.0);
                    else if (p.Y > h - 14.0) edgeFade = Math.Max(0.0, (h + 8.0 - p.Y) / 22.0);
                    p.Visual.Opacity = p.BaseOpacity * edgeFade;
                }
            }
        }
    }
}
